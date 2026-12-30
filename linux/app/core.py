"""Linux service adapter. No shell command strings or user-supplied service paths."""
import json
import os
from pathlib import Path
import re
import socket
import subprocess
import sys
import tempfile
import time
from datetime import datetime

VERSION = "2.9.6"
NAMES = ("zapret2", "zapret")
ACTIONS = ("start", "stop", "restart")
PATH = "/usr/sbin:/usr/bin:/sbin:/bin:/usr/local/sbin:/usr/local/bin"
THEMES = {
    "Графит": ("#101113", "#191b1e", "#292c32"),
    "Полночь": ("#0d111a", "#171e2d", "#29354a"),
    "Хвоя": ("#0c1615", "#162522", "#284039"),
    "Слива": ("#161019", "#241b2a", "#3b2b45"),
}
ACCENTS = dict(zip(("Лёд", "Небо", "Лаванда", "Роза", "Персик", "Мёд", "Мята", "Белый"),
                   ("#89deef", "#9dbeff", "#c2adff", "#ffa9c9", "#ffb896", "#f5d284", "#86e2bc", "#ffffff")))
SCALES = ("80%", "90%", "100%", "110%")
DEFAULTS = {"theme": "Графит", "accent": "Лёд", "service": "auto", "scale": "90%"}
STATE = {"active": "Работает", "inactive": "Остановлена", "failed": "Ошибка службы",
         "activating": "Запуск…", "deactivating": "Остановка…", "reloading": "Перезапуск…",
         "missing": "Служба не найдена", "unknown": "Статус недоступен"}


def config_path():
    root = Path(os.environ.get("XDG_CONFIG_HOME") or Path.home() / ".config")
    if not root.is_absolute():
        root = Path.home() / ".config"
    return root / "smart-zapret-host" / "settings.json"


def load():
    settings = DEFAULTS.copy()
    try:
        data = json.loads(config_path().read_text(encoding="utf-8"))
        if isinstance(data, dict):
            for key, allowed in (("theme", THEMES), ("accent", ACCENTS), ("scale", SCALES),
                                 ("service", ("auto",) + NAMES)):
                if isinstance(data.get(key), str) and data[key] in allowed:
                    settings[key] = data[key]
    except (ValueError, OSError):
        pass
    return settings


def save(settings):
    target = config_path()
    target.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
    with tempfile.NamedTemporaryFile("w", dir=str(target.parent), encoding="utf-8", delete=False) as tmp:
        json.dump(settings, tmp, ensure_ascii=False)
    try:
        os.replace(tmp.name, target)
    finally:
        if os.path.exists(tmp.name):
            os.unlink(tmp.name)


def binary(name):
    for directory in PATH.split(":"):
        item = Path(directory) / name
        if item.is_file() and os.access(str(item), os.X_OK):
            return str(item)
    return None


def run(cmd, timeout=6):
    env = dict(os.environ, PATH=PATH, LC_ALL="C", SYSTEMD_COLORS="0", SYSTEMD_PAGER="cat")
    try:
        result = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                                encoding="utf-8", errors="replace", timeout=timeout, env=env)
        return result.returncode, result.stdout.strip(), result.stderr.strip()
    except subprocess.TimeoutExpired:
        return 124, "", "Время ожидания истекло."
    except OSError as exc:
        return 126, "", str(exc)


def metadata():
    try:
        lines = Path("/etc/os-release").read_text(encoding="utf-8").splitlines()
        return next(x.split("=", 1)[1].strip('"\'') for x in lines if x.startswith("PRETTY_NAME="))
    except (OSError, ValueError, StopIteration):
        return "Linux"


def network():
    try:
        devices = [name for _, name in socket.if_nameindex() if name != "lo"]
    except OSError:
        devices = []
    try:
        items = Path("/etc/resolv.conf").read_text(errors="replace").splitlines()
        servers = [line.split()[1] for line in items if re.match(r"^\s*nameserver\s+\S+", line)]
    except OSError:
        servers = []
    try:
        hosts = [ln.split("#", 1)[0].strip() for ln in Path("/etc/hosts").read_text(errors="replace").splitlines()]
        records = [ln for ln in hosts if len(ln.split()) >= 2]
    except OSError:
        records = None
    return devices, servers, records


def runit_path(name):
    for directory in ("/var/service", "/etc/service", "/service"):
        item = Path(directory) / name
        if item.is_dir():
            return str(item)
    return None


def service_cmd(manager, name, action):
    if name not in NAMES or action not in ACTIONS + ("status",):
        raise ValueError("Неизвестная служба или действие")
    if manager == "systemd":
        tool = binary("systemctl")
        args = [action, name + ".service"]
    elif manager == "OpenRC":
        tool = binary("rc-service")
        args = [name, action]
    elif manager == "SysV":
        tool = "/etc/init.d/" + name
        args = [action]
    elif manager == "runit":
        tool = binary("sv")
        service = runit_path(name)
        if not service:
            raise ValueError("Каталог службы не найден")
        args = [action, service]
    else:
        raise ValueError("Менеджер служб недоступен")
    if not tool:
        raise ValueError("Системная утилита недоступна")
    return [tool] + args


def probe(name):
    if name not in NAMES:
        raise ValueError("Неизвестная служба")
    ctl = binary("systemctl")
    if ctl and Path("/run/systemd/system").is_dir():
        code, out, err = run([ctl, "show", name + ".service", "-p", "LoadState", "-p", "ActiveState"])
        fields = dict(x.split("=", 1) for x in out.splitlines() if "=" in x)
        if fields.get("LoadState") == "not-found":
            return "systemd", "missing", ""
        if code or fields.get("LoadState") != "loaded":
            return "systemd", "unknown", err or fields.get("LoadState", "")
        state = fields.get("ActiveState", "")
        return "systemd", state if state in STATE else "unknown", ""
    script = "/etc/init.d/" + name
    if binary("sv") and runit_path(name):
        code, out, err = run(service_cmd("runit", name, "status"))
        if out.startswith("run:"):
            return "runit", "active", ""
        if out.startswith("down:"):
            return "runit", "inactive", ""
        return "runit", "unknown", err or out
    if os.access(script, os.X_OK) and Path(script).is_file():
        manager = "OpenRC" if binary("rc-service") else "SysV"
        code, out, err = run(service_cmd(manager, name, "status"))
        if code == 0:
            return manager, "active", ""
        if code == 3 or (manager == "OpenRC" and "stopped" in out.lower()):
            return manager, "inactive", ""
        return manager, "unknown", err or out
    return "—", "missing", ""


def detect(preference="auto"):
    choices = NAMES if preference == "auto" else (preference,)
    entries = [(name,) + probe(name) for name in choices]
    order = ("active", "activating", "deactivating", "reloading", "failed", "inactive", "unknown", "missing")
    return min(entries, key=lambda x: order.index(x[2]))


def change(name, action, gui=False, session=None):
    if action not in ACTIONS:
        raise ValueError("Неизвестное действие")
    manager, state, detail = probe(name)
    if state not in ("active", "inactive", "failed"):
        return False, detail or STATE[state]
    cmd = service_cmd(manager, name, action)
    if manager != "systemd" and os.geteuid() != 0:
        sudo = binary("pkexec" if gui else "sudo")
        if not sudo or (not gui and not sys.stdin.isatty()):
            return False, "Для управления этой службой нужны права администратора"
        cmd.insert(0, sudo)
    if session is not None:
        if manager != "systemd":
            return False, "Менеджер службы изменился. Откройте доступ снова."
        code, out, err = session.command(name, action)
    else:
        code, out, err = run(cmd, timeout=75)
    if code:
        return False, err or out or "Код ошибки " + str(code)
    _, state, detail = probe(name)
    return state == ("inactive" if action == "stop" else "active"), detail or STATE[state]


def logs(name):
    if name not in NAMES:
        raise ValueError("Неизвестная служба")
    tool = binary("journalctl")
    if not tool or not Path("/run/systemd/system").is_dir():
        return "Системный журнал доступен только на системах с journalctl."
    code, out, err = run([tool, "-u", name + ".service", "-n", "80", "--no-pager", "-o", "short-iso"])
    return "\n".join(x for x in (err, out) if x) or "Нет доступных событий"


def check_dns():
    # Bound DNS lookups in a separate process even with a stalled resolver.
    start = time.monotonic()
    code, out, err = run([sys.executable, "-I", "-c",
        "import socket; print(socket.getaddrinfo('example.org', 443, type=socket.SOCK_STREAM)[0][4][0])"], 8)
    if code:
        return False, "DNS · " + (err.splitlines() or ["Нет ответа"])[-1]
    return True, "example.org → {} · {:.0f} мс".format(out, 1000 * (time.monotonic() - start))


def stamp():
    return datetime.now().strftime("%H:%M:%S")
