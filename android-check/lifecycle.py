"""Regression smoke test for A43 tab replacement and paused animation callbacks."""
from pathlib import Path
import re, subprocess, time, xml.etree.ElementTree as ET
app='io.github.baseuslab.smartzapret.rc310'
component=app+'/io.github.dovecoteescapee.byedpi.MainActivity'
def adb(*args):
    return subprocess.check_output(['adb',*args],text=True,timeout=45).strip()
def shell(*args):return adb('shell',*args)
assert 'Success' in adb('install','-r','Smart-Zapret-Host-3.1.0-android.apk')
adb('logcat','-c')
shell('settings','put','global','animator_duration_scale','1')
shell('am','start','-W','-n',component)
time.sleep(3)
pid=shell('pidof',app)
assert pid
shell('uiautomator','dump','/sdcard/home.xml')
view=ET.fromstring(shell('cat','/sdcard/home.xml'))
def tab(name):
    item=next(n for n in view.iter() if n.get('text')==name)
    x,y,a,b=map(int,re.findall(r'\d+',item.get('bounds')))
    return 'input tap %d %d'%((x+a)//2,(y+b)//2)
tabs=[tab(x) for x in ('Диагностика','Оформление','Обзор')]
for i in range(3):
    shell('; '.join(tabs*2+['input keyevent HOME']))
    time.sleep(2)
    assert shell('pidof',app)==pid
    print('Paused',i,shell('dumpsys','meminfo',app).split('TOTAL PSS:')[-1][:80])
    shell('am','start','-W','-n',component)
    time.sleep(1)
    assert shell('pidof',app)==pid
errors=adb('logcat','-d','--pid='+pid,'-s','AndroidRuntime:E','libc:F')
assert 'FATAL EXCEPTION' not in errors and 'Fatal signal' not in errors,errors
print('PASS: 18 tab taps, three pause/resume cycles, original process alive')
shell('am','force-stop',app)
