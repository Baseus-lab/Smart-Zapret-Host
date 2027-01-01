"""One-time systemd setup. Only the isolated constant below runs elevated."""
import os

WORKER = r'''
import json, os, pwd, re, subprocess, sys, tempfile
from pathlib import Path
action, service, uid = sys.argv[1:]
if action not in ('setup','remove','install','disable','enable') or service not in ('zapret','zapret2'):
    sys.exit('Недопустимый запрос')
if os.geteuid() or int(uid) <= 0 or int(os.getenv('PKEXEC_UID',os.getenv('SUDO_UID','-1'))) != int(uid):
    sys.exit('Запустите настройку от обычного пользователя')
user = pwd.getpwuid(int(uid)).pw_name
if not re.fullmatch(r'[A-Za-z_][A-Za-z0-9_.-]*[$]?',user):
    sys.exit('Необычный формат имени пользователя')
unit = service+'.service'
path = Path('/etc/polkit-1/rules.d/50-smart-zapret-host.rules')
marker = '// Smart Zapret Host r3 uid='+uid+' '
rule = marker+unit+'\n'+"""polkit.addRule(function(action, subject) {
    if (action.id !== "org.freedesktop.systemd1.manage-units" ||
        !subject.local || !subject.active || subject.user !== %s ||
        action.lookup("unit") !== %s) return;
    var verb = action.lookup("verb");
    if (verb === "start" || verb === "stop" || verb === "restart")
        return polkit.Result.YES;
});
""" % (json.dumps(user), json.dumps(unit))
def ctl(*args):
    return subprocess.run(['/usr/bin/systemctl','--no-ask-password',*args,unit],
                          stdout=subprocess.PIPE,text=True,timeout=25).stdout.strip()
if action in ('setup','install','remove'):
    if not path.parent.is_dir() or path.is_symlink():
        sys.exit('Проверьте установку polkit и путь rules.d')
    old = path.read_text() if path.exists() else ''
    if path.exists() and not (old.startswith(marker) or old.startswith('// Smart Zapret Host: allow passwordless start/stop/restart for zapret services only.\n')):
        sys.exit('Существующее правило другого пользователя или приложения сохранено')
    if action == 'remove':
        path.unlink(missing_ok=True)
        print('Правило удалено')
        sys.exit(0)
if ctl('show','-p','LoadState','--value') != 'loaded':
    sys.exit('Установленная служба не найдена: '+unit)
if action in ('setup','disable','enable'):
    state = ctl('is-enabled')
    desired = 'enabled' if action=='enable' else 'disabled'
    if state != desired:
        if state not in ('enabled','disabled','enabled-runtime'):
            sys.exit('Автозапуск не изменён: '+state)
        option = ['--runtime'] if state=='enabled-runtime' and desired=='disabled' else []
        ctl(*option, 'enable' if desired=='enabled' else 'disable')
        if ctl('is-enabled') != desired:
            sys.exit('Не удалось подтвердить автозапуск: '+unit)
    print('Автозапуск '+unit+(' включён' if desired=='enabled' else ' выключен'))
if action in ('setup','install'):
    with tempfile.NamedTemporaryFile('w',dir=path.parent,delete=False) as f:
        tmp = Path(f.name)
        try:
            f.write(rule)
            f.flush()
            os.fchmod(f.fileno(),0o644)
            os.replace(tmp,path)
        finally:
            tmp.unlink(missing_ok=True)
    print('Правило polkit установлено для '+user+' и '+unit)
'''

def configure(core, name, action, gui=False):
    if name not in core.NAMES or action not in ('setup','install','remove','disable','enable'):
        raise ValueError('Недопустимая команда')
    if os.getuid()==0:
        return False, 'Запускайте панель без sudo'
    if action!='remove':
        manager,state,_=core.probe(name)
        if manager!='systemd' or state in ('unknown','missing'):
            return False, 'Нужна установленная служба systemd '+name+'.service'
    auth = core.binary('pkexec' if gui else 'sudo') or core.binary('pkexec')
    if not auth:
        return False,'Установите pkexec или sudo'
    cmd=[auth,'/usr/bin/python3','-I','-S','-B','-c',WORKER,action,name,str(os.getuid())]
    rc,out,err=core.run(cmd,timeout=150)
    return not rc, ' · '.join(filter(None,[out,err if rc else ''])) or 'Доступ не получен'
