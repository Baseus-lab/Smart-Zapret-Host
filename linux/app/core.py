"""Linux service adapter. No shell command strings or user-supplied service paths."""
import hashlib
import json
import os
from pathlib import Path
import platform
import re
import signal
import socket
import subprocess
import sys
import tempfile
import time
import urllib.request
from datetime import datetime

VERSION = "2.9.7"
NAMES = ("zapret2", "zapret")
ACTIONS = ("start", "stop", "restart")
POLKIT_RULE_PATH = Path("/etc/polkit-1/rules.d/50-smart-zapret-host.rules")
POLKIT_RULE_TEXT = """// Smart Zapret Host: allow passwordless start/stop/restart for zapret services only.
polkit.addRule(function(action, subject) {
    if (action.id == "org.freedesktop.systemd1.manage-units" &&
        (action.lookup("unit") == "zapret2.service" || action.lookup("unit") == "zapret.service") &&
        (subject.isInGroup("wheel") || subject.isInGroup("sudo"))) {
        return polkit.Result.YES;
    }
});
"""
TG_PROXY_TAG = "v1.12.0"
TG_PROXY_ASSET = "TgWsProxy_linux_amd64"
TG_PROXY_URL = "https://github.com/Flowseal/tg-ws-proxy/releases/download/v1.12.0/TgWsProxy_linux_amd64"
TG_PROXY_SIZE = 57387040
TG_PROXY_SHA256 = "abbd37b12cf0acadeacc893a2d5b2612545b6aa4637863f2008c8503dda29e87"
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
                if isinstance(data.get(key), str) and (
                        data[key] in allowed or (key == "accent" and re.fullmatch(r"#[a-fA-F0-9]{6}", data[key]))):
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


def polkit_rule_installed():
    return POLKIT_RULE_PATH.is_file()


def install_polkit_rule(gui=False):
    if not Path("/run/systemd/system").is_dir():
        return False, "Правило polkit поддерживается только на системах с systemd."
    elevator = None if os.geteuid() == 0 else binary("pkexec" if gui else "sudo")
    install_bin = binary("install")
    if not install_bin:
        return False, "Утилита install не найдена."
    if os.geteuid() != 0 and (not elevator or (not gui and not sys.stdin.isatty())):
        return False, "Нужны права администратора (pkexec или sudo)."
    tmp_path = None
    try:
        with tempfile.NamedTemporaryFile("w", encoding="utf-8", delete=False) as tmp:
            tmp.write(POLKIT_RULE_TEXT)
            tmp_path = tmp.name
        os.chmod(tmp_path, 0o644)
        cmd = [install_bin, "-D", "-m", "644", tmp_path, str(POLKIT_RULE_PATH)]
        if elevator:
            cmd.insert(0, elevator)
        code, out, err = run(cmd, timeout=90)
        if code:
            return False, err or out or "Не удалось установить правило polkit."
        return True, "Правило polkit установлено: пароль для zapret больше не требуется."
    finally:
        if tmp_path and os.path.exists(tmp_path):
            try:
                os.unlink(tmp_path)
            except OSError:
                pass


def remove_polkit_rule(gui=False):
    if not polkit_rule_installed():
        return True, "Правило polkit уже удалено."
    elevator = None if os.geteuid() == 0 else binary("pkexec" if gui else "sudo")
    rm_bin = binary("rm")
    if not rm_bin:
        return False, "Утилита rm не найдена."
    if os.geteuid() != 0 and (not elevator or (not gui and not sys.stdin.isatty())):
        return False, "Нужны права администратора (pkexec или sudo)."
    cmd = [rm_bin, "-f", str(POLKIT_RULE_PATH)]
    if elevator:
        cmd.insert(0, elevator)
    code, out, err = run(cmd, timeout=90)
    if code:
        return False, err or out or "Не удалось удалить правило polkit."
    return True, "Правило polkit удалено."


def data_dir():
    root = Path(os.environ.get("XDG_DATA_HOME") or Path.home() / ".local" / "share")
    if not root.is_absolute():
        root = Path.home() / ".local" / "share"
    return root / "smart-zapret-host"


def tg_proxy_path():
    return data_dir() / TG_PROXY_ASSET


def tg_proxy_pid_path():
    return data_dir() / "tgwsproxy.pid"


def _file_sha256(path):
    digest = hashlib.sha256()
    with open(path, "rb") as handle:
        while True:
            chunk = handle.read(65536)
            if not chunk:
                break
            digest.update(chunk)
    return digest.hexdigest().lower()


def _verify_tg_proxy_file(path):
    if not path.is_file():
        return False, "Файл TgWsProxy_linux_amd64 не найден."
    if path.stat().st_size != TG_PROXY_SIZE:
        return False, "Размер файла не совпадает с официальным релизом " + TG_PROXY_TAG
    with open(path, "rb") as handle:
        if handle.read(4) != b"\x7fELF":
            return False, "Файл не является корректным Linux ELF-бинарником."
    if _file_sha256(path) != TG_PROXY_SHA256:
        return False, "SHA-256 файла не совпадает с официальным релизом " + TG_PROXY_TAG
    return True, ""


def _pid_is_tg_proxy(pid):
    try:
        cmdline = Path(f"/proc/{pid}/cmdline").read_bytes()
        return TG_PROXY_ASSET.encode("utf-8") in cmdline
    except OSError:
        return False


def tg_proxy_pid():
    pid_file = tg_proxy_pid_path()
    try:
        pid = int(pid_file.read_text(encoding="utf-8").strip())
        if pid > 0 and _pid_is_tg_proxy(pid):
            return pid
    except (OSError, ValueError):
        pass
    try:
        for entry in os.listdir("/proc"):
            if entry.isdigit() and _pid_is_tg_proxy(int(entry)):
                return int(entry)
    except OSError:
        pass
    return None


def tg_proxy_running():
    return tg_proxy_pid() is not None


def download_tg_proxy():
    if platform.machine().lower() not in ("x86_64", "amd64"):
        return False, "Официальный TgWsProxy для Linux собран только под x86_64."
    target = tg_proxy_path()
    if target.is_file():
        ok, _ = _verify_tg_proxy_file(target)
        if ok:
            os.chmod(target, 0o755)
            return True, "TgWsProxy " + TG_PROXY_TAG + " уже проверен (SHA-256 OK)."
    target.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
    tmp_path = target.with_suffix(".download")
    try:
        req = urllib.request.Request(
            TG_PROXY_URL,
            headers={"User-Agent": "Smart-Zapret-Host-Linux/" + VERSION},
        )
        with urllib.request.urlopen(req, timeout=30) as resp, open(tmp_path, "wb") as out:
            total = 0
            while True:
                chunk = resp.read(65536)
                if not chunk:
                    break
                total += len(chunk)
                if total > TG_PROXY_SIZE:
                    raise ValueError("Загружаемый файл превышает ожидаемый размер.")
                out.write(chunk)
        ok, err = _verify_tg_proxy_file(tmp_path)
        if not ok:
            raise ValueError(err)
        os.chmod(tmp_path, 0o755)
        os.replace(tmp_path, target)
        return True, "TgWsProxy " + TG_PROXY_TAG + " загружен и проверен по SHA-256."
    except Exception as exc:
        if tmp_path.exists():
            try:
                tmp_path.unlink()
            except OSError:
                pass
        return False, "Не удалось скачать TgWsProxy: " + str(exc)


def start_tg_proxy():
    if tg_proxy_running():
        return True, "TG WS Proxy уже запущен (127.0.0.1:1080)."
    target = tg_proxy_path()
    ok, err = _verify_tg_proxy_file(target)
    if not ok:
        ok, msg = download_tg_proxy()
        if not ok:
            return False, msg
    try:
        os.chmod(target, 0o755)
        proc = subprocess.Popen(
            [str(target)],
            cwd=str(target.parent),
            stdin=subprocess.DEVNULL,
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
            start_new_session=True,
            close_fds=True,
        )
        time.sleep(0.5)
        if proc.poll() is not None:
            return False, "TgWsProxy завершился сразу (код " + str(proc.returncode) + ")."
        tg_proxy_pid_path().write_text(str(proc.pid), encoding="utf-8")
        return True, "TG WS Proxy запущен (PID " + str(proc.pid) + ", порт 1080)."
    except OSError as exc:
        return False, "Ошибка запуска TgWsProxy: " + str(exc)


def stop_tg_proxy():
    pid = tg_proxy_pid()
    if pid is None:
        try:
            tg_proxy_pid_path().unlink()
        except OSError:
            pass
        return True, "TG WS Proxy не был запущен."
    try:
        os.kill(pid, signal.SIGTERM)
        for _ in range(25):
            time.sleep(0.1)
            if not _pid_is_tg_proxy(pid):
                break
        if _pid_is_tg_proxy(pid):
            os.kill(pid, signal.SIGKILL)
    except OSError:
        pass
    try:
        tg_proxy_pid_path().unlink()
    except OSError:
        pass
    return True, "TG WS Proxy остановлен."

