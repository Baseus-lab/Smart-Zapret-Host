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
import threading
import time
import urllib.request
from datetime import datetime

VERSION = "3.1.0"
NAMES = ("zapret2", "zapret")
ACTIONS = ("start", "stop", "restart")
PROFILE_IDS = (
    "flowseal-general",
    "flowseal-yt-ws-fake",
    "flowseal-fake-tls-auto",
    "flowseal-alt-fakedsplit",
    "flowseal-alt3-hostfakesplit",
    "flowseal-alt11-badseq-multisplit",
    "flowseal-alt18-disorder-ttl",
    "flowseal-alt7-pure-multisplit",
)
HELPER_PATH = Path("/usr/local/libexec/smart-zapret-host-helper")
SYSTEM_HELPER_PATH = Path("/usr/lib/smart-zapret-host/smart-zapret-host-helper")
POLKIT_ACTION_ID = "io.github.baseuslab.smartzaprethost.helper"
POLKIT_POLICY_PATH = Path("/usr/share/polkit-1/actions/io.github.baseuslab.smartzaprethost.policy")
POLKIT_POLICY_TEXT = """<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE policyconfig PUBLIC
 "-//freedesktop//DTD PolicyKit Policy Configuration 1.0//EN"
 "http://www.freedesktop.org/standards/PolicyKit/1/policyconfig.dtd">
<policyconfig>
  <vendor>Smart Zapret Host</vendor>
  <vendor_url>https://github.com/Baseus-lab/Smart-Zapret-Host</vendor_url>
  <action id="io.github.baseuslab.smartzaprethost.helper">
    <description>Run Smart Zapret Host privileged helper</description>
    <message>Authentication is required to apply Smart Zapret Host settings</message>
    <defaults>
      <allow_any>auth_admin</allow_any>
      <allow_inactive>auth_admin</allow_inactive>
      <allow_active>auth_admin_keep</allow_active>
    </defaults>
    <annotate key="org.freedesktop.policykit.exec.path">/usr/local/libexec/smart-zapret-host-helper</annotate>
  </action>
</policyconfig>
"""
POLKIT_RULE_PATH = Path("/etc/polkit-1/rules.d/50-smart-zapret-host.rules")
SYSTEM_POLKIT_RULE_PATH = Path("/usr/share/polkit-1/rules.d/50-smart-zapret-host.rules")
POLKIT_RULE_TEXT = """// Smart Zapret Host: allow passwordless control of zapret services and the scoped helper.
polkit.addRule(function(action, subject) {
    var isAdmin = subject.isInGroup("wheel") || subject.isInGroup("sudo") || subject.isInGroup("admin");
    if (!isAdmin || !subject.active || !subject.local) {
        return;
    }
    var verb = action.lookup("verb");
    if (action.id == "org.freedesktop.systemd1.manage-units" &&
        (verb == "start" || verb == "stop" || verb == "restart") &&
        (action.lookup("unit") == "zapret2.service" || action.lookup("unit") == "zapret.service")) {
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
    "Обсидиан": ("#0b0e14", "#151a24", "#222b38"),
    "Океан": ("#071723", "#102838", "#16384c"),
    "Аметист": ("#160f24", "#241933", "#362748"),
    "Графит": ("#101113", "#191b1e", "#292c32"),
    "Полночь": ("#0d111a", "#171e2d", "#29354a"),
    "Хвоя": ("#0c1615", "#162522", "#284039"),
    "Слива": ("#161019", "#241b2a", "#3b2b45"),
}
ACCENTS = dict(zip(("Лёд", "Небо", "Лаванда", "Роза", "Персик", "Мёд", "Мята", "Белый"),
                   ("#89deef", "#9dbeff", "#c2adff", "#ffa9c9", "#ffb896", "#f5d284", "#86e2bc", "#ffffff")))
SCALES = ("80%", "90%", "100%", "110%")
DEFAULTS = {
    "reduce_motion": False,
    "theme": "Графит",
    "accent": "Лёд",
    "service": "auto",
    "scale": "90%",
    "close_to_tray": True,
    "tg_autostart": False,
    "profile": "flowseal-general",
}
USER_GENERAL_LIST = "list-general-user.txt"
USER_EXCLUDE_LIST = "list-exclude-user.txt"
_USER_LIST_FILES = (USER_GENERAL_LIST, USER_EXCLUDE_LIST)
_USER_DOMAIN_RE = re.compile(
    r"^\^?[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?"
    r"(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?)*$"
)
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
                                 ("service", ("auto",) + NAMES), ("profile", PROFILE_IDS)):
                if isinstance(data.get(key), str) and data[key] in allowed:
                    settings[key] = data[key]
            if isinstance(data.get("accent"), str) and re.fullmatch(r"#[a-fA-F0-9]{6}", data["accent"]):
                settings["accent"] = data["accent"]
            for bool_key in ("reduce_motion", "close_to_tray", "tg_autostart"):
                if isinstance(data.get(bool_key), bool):
                    settings[bool_key] = data[bool_key]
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


def user_list_path(filename):
    if filename not in _USER_LIST_FILES:
        raise ValueError(f"Недопустимый файл пользовательского списка: {filename!r}")
    return config_path().parent / filename


def _normalize_user_list(text):
    if not isinstance(text, str):
        return ""
    lines = []
    seen = set()
    for raw in text.splitlines():
        line = raw.strip()
        if not line or "\x00" in line:
            continue
        if line.startswith("#"):
            lines.append(line)
            continue
        lower = line.lower()
        if len(lower) <= 254 and _USER_DOMAIN_RE.match(lower):
            if lower not in seen:
                seen.add(lower)
                lines.append(lower)
    return ("\n".join(lines) + "\n") if lines else ""


def load_user_lists():
    result = {}
    for filename in _USER_LIST_FILES:
        path = user_list_path(filename)
        try:
            result[filename] = path.read_text(encoding="utf-8", errors="replace") if path.is_file() else ""
        except OSError:
            result[filename] = ""
    return result


def save_user_lists(general_text, exclude_text):
    normalized = {
        USER_GENERAL_LIST: _normalize_user_list(general_text),
        USER_EXCLUDE_LIST: _normalize_user_list(exclude_text),
    }
    config_dir = config_path().parent
    config_dir.mkdir(parents=True, exist_ok=True, mode=0o700)
    for filename, content in normalized.items():
        target = user_list_path(filename)
        tmp_path = None
        try:
            with tempfile.NamedTemporaryFile(
                "w", dir=str(config_dir), encoding="utf-8", delete=False
            ) as tmp:
                tmp.write(content)
                tmp_path = tmp.name
            os.chmod(tmp_path, 0o644)
            os.replace(tmp_path, target)
            tmp_path = None
        finally:
            if tmp_path and os.path.exists(tmp_path):
                try:
                    os.unlink(tmp_path)
                except OSError:
                    pass
    return normalized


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


def service_autostart_enabled(name="zapret2"):
    if name not in NAMES:
        raise ValueError("Неизвестная служба")
    ctl = binary("systemctl")
    if not ctl or not Path("/run/systemd/system").is_dir():
        return False
    code, out, _err = run([ctl, "is-enabled", name + ".service"])
    return code == 0 and out.strip() == "enabled"


def set_service_autostart(name="zapret2", enabled=True, gui=False):
    if name not in NAMES:
        raise ValueError("Неизвестная служба")
    ctl = binary("systemctl")
    if not ctl or not Path("/run/systemd/system").is_dir():
        return False, "Автозапуск службы поддерживается только на системах с systemd."
    action = "enable" if enabled else "disable"
    if helper_installed():
        code, out, err = run_helper("service-enable" if enabled else "service-disable", (name,), gui=gui)
    else:
        cmd = [ctl, action, name + ".service"]
        if os.geteuid() != 0:
            elevator = binary("pkexec" if gui else "sudo")
            if not elevator or (not gui and not sys.stdin.isatty()):
                return False, "Нужны права администратора (pkexec или sudo)."
            cmd.insert(0, elevator)
        code, out, err = run(cmd, timeout=45)
    if code:
        return False, err or out or f"Не удалось {'включить' if enabled else 'отключить'} автозапуск {name}."
    return True, f"Автозапуск службы {name} {'включён' if enabled else 'отключён'}."


def service_uptime_seconds(name="zapret2"):
    if name not in NAMES:
        raise ValueError("Неизвестная служба")
    ctl = binary("systemctl")
    if not ctl or not Path("/run/systemd/system").is_dir():
        return None
    code, out, _err = run([
        ctl, "show", name + ".service",
        "-p", "ActiveState",
        "-p", "ActiveEnterTimestampMonotonic",
    ])
    if code or not out:
        return None
    fields = dict(x.split("=", 1) for x in out.splitlines() if "=" in x)
    if fields.get("ActiveState") != "active":
        return None
    try:
        enter_us = int(fields.get("ActiveEnterTimestampMonotonic", "").strip())
    except ValueError:
        return None
    if enter_us <= 0:
        return None
    now_us = int(time.clock_gettime(time.CLOCK_MONOTONIC) * 1_000_000)
    elapsed = (now_us - enter_us) // 1_000_000
    return max(0, elapsed)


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


def polkit_marker_path():
    return data_dir() / "polkit.installed"


def polkit_rule_installed():
    for path in (SYSTEM_POLKIT_RULE_PATH, POLKIT_RULE_PATH):
        try:
            if path.is_file():
                return True
        except OSError:
            continue
    try:
        return polkit_marker_path().is_file()
    except OSError:
        return False


def active_helper_path():
    for candidate in (SYSTEM_HELPER_PATH, HELPER_PATH):
        try:
            if candidate.is_file() and os.access(str(candidate), os.X_OK):
                return candidate
        except OSError:
            continue
    return None


def helper_installed():
    try:
        return active_helper_path() is not None and POLKIT_POLICY_PATH.is_file()
    except OSError:
        return False


def run_helper(subcmd, args=(), stdin_text=None, gui=False, timeout=90):
    helper = active_helper_path()
    if helper is None or not POLKIT_POLICY_PATH.is_file():
        return 127, "", "Привилегированный помощник не установлен."
    cmd = [str(helper), str(subcmd)] + [str(a) for a in args]
    if os.geteuid() != 0:
        pkexec = binary("pkexec")
        if pkexec:
            cmd.insert(0, pkexec)
        else:
            sudo = binary("sudo")
            if not sudo or gui or not sys.stdin.isatty():
                return 126, "", "Утилита pkexec не найдена."
            cmd.insert(0, sudo)
    env = dict(os.environ, PATH=PATH, LC_ALL="C", SYSTEMD_COLORS="0", SYSTEMD_PAGER="cat")
    try:
        result = subprocess.run(
            cmd,
            input=stdin_text,
            stdout=subprocess.PIPE,
            stderr=subprocess.PIPE,
            encoding="utf-8",
            errors="replace",
            timeout=timeout,
            env=env,
        )
        return result.returncode, result.stdout.strip(), result.stderr.strip()
    except subprocess.TimeoutExpired:
        return 124, "", "Время ожидания помощника истекло."
    except OSError as exc:
        return 126, "", str(exc)


_POLKIT_INSTALL_SNIPPET = (
    "import os, shutil, sys\n"
    "from pathlib import Path\n"
    "pairs = [\n"
    "    (sys.argv[1], sys.argv[4], 0o755),\n"
    "    (sys.argv[2], sys.argv[5], 0o644),\n"
    "    (sys.argv[3], sys.argv[6], 0o644),\n"
    "]\n"
    "for src, dst, mode in pairs:\n"
    "    d = Path(dst)\n"
    "    d.parent.mkdir(parents=True, exist_ok=True)\n"
    "    tmp = d.parent / (d.name + '.szh.tmp')\n"
    "    shutil.copyfile(src, str(tmp))\n"
    "    os.chown(str(tmp), 0, 0)\n"
    "    os.chmod(str(tmp), mode)\n"
    "    os.replace(str(tmp), str(d))\n"
)


def install_polkit_rule(gui=False):
    if not Path("/run/systemd/system").is_dir():
        return False, "Правило polkit поддерживается только на системах с systemd."
    helper_src = Path(__file__).resolve().parent / "helper.py"
    if not helper_src.is_file():
        return False, "Файл helper.py не найден рядом с core.py."
    elevator = None if os.geteuid() == 0 else binary("pkexec" if gui else "sudo")
    if os.geteuid() != 0 and (not elevator or (not gui and not sys.stdin.isatty())):
        return False, "Нужны права администратора (pkexec или sudo)."
    tmp_policy = None
    tmp_rule = None
    try:
        with tempfile.NamedTemporaryFile("w", encoding="utf-8", delete=False) as tf_pol:
            tf_pol.write(POLKIT_POLICY_TEXT)
            tmp_policy = tf_pol.name
        os.chmod(tmp_policy, 0o644)
        with tempfile.NamedTemporaryFile("w", encoding="utf-8", delete=False) as tf_rule:
            tf_rule.write(POLKIT_RULE_TEXT)
            tmp_rule = tf_rule.name
        os.chmod(tmp_rule, 0o644)

        python_bin = sys.executable or binary("python3") or "/usr/bin/python3"
        cmd = [
            python_bin, "-I", "-c", _POLKIT_INSTALL_SNIPPET,
            str(helper_src), tmp_policy, tmp_rule,
            str(HELPER_PATH), str(POLKIT_POLICY_PATH), str(POLKIT_RULE_PATH),
        ]
        if elevator:
            cmd.insert(0, elevator)
        code, out, err = run(cmd, timeout=90)
        if code:
            return False, err or out or "Не удалось установить помощник и правила polkit."
        try:
            marker = polkit_marker_path()
            marker.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
            marker.touch()
        except OSError:
            pass
        return True, "Помощник и правила polkit установлены: без пароля доступны запуск, остановка и перезапуск служб."
    finally:
        for path in (tmp_policy, tmp_rule):
            if path and os.path.exists(path):
                try:
                    os.unlink(path)
                except OSError:
                    pass


def remove_polkit_rule(gui=False):
    elevator = None if os.geteuid() == 0 else binary("pkexec" if gui else "sudo")
    rm_bin = binary("rm")
    if not rm_bin:
        return False, "Утилита rm не найдена."
    if os.geteuid() != 0 and (not elevator or (not gui and not sys.stdin.isatty())):
        return False, "Нужны права администратора (pkexec или sudo)."
    cmd = [rm_bin, "-f", str(POLKIT_RULE_PATH), str(POLKIT_POLICY_PATH), str(HELPER_PATH)]
    if elevator:
        cmd.insert(0, elevator)
    code, out, err = run(cmd, timeout=90)
    if code:
        return False, err or out or "Не удалось удалить помощник и правила polkit."
    try:
        polkit_marker_path().unlink()
    except OSError:
        pass
    return True, "Помощник и правила polkit удалены."


def data_dir():
    root = Path(os.environ.get("XDG_DATA_HOME") or Path.home() / ".local" / "share")
    if not root.is_absolute():
        root = Path.home() / ".local" / "share"
    return root / "smart-zapret-host"


def autostart_path():
    root = Path(os.environ.get("XDG_CONFIG_HOME") or Path.home() / ".config")
    if not root.is_absolute():
        root = Path.home() / ".config"
    return root / "autostart" / "smart-zapret-host.desktop"


def _launcher_path():
    installed = data_dir() / "app" / "smart-zapret-host"
    if installed.is_file() and os.access(str(installed), os.X_OK):
        return installed
    local = Path(__file__).resolve().parent / "smart-zapret-host"
    if local.is_file():
        return local
    return Path("smart-zapret-host")


def autostart_enabled():
    target = autostart_path()
    try:
        if not target.is_file():
            return False
        lines = target.read_text(encoding="utf-8", errors="replace").splitlines()
        for line in lines:
            if line.strip().lower() == "hidden=true":
                return False
        return True
    except OSError:
        return False


def set_autostart(enabled):
    target = autostart_path()
    if not enabled:
        try:
            if target.exists() or target.is_symlink():
                target.unlink()
        except OSError as exc:
            return False, "Не удалось отключить автозапуск: " + str(exc)
        return True, "Автозапуск отключён."
    launcher = _launcher_path()
    exec_cmd = f'"{launcher}" gui --minimized' if launcher.is_absolute() else "smart-zapret-host gui --minimized"
    content = (
        "[Desktop Entry]\n"
        "Type=Application\n"
        "Name=Smart Zapret Host\n"
        "Comment=Управление zapret2 и Telegram WS Proxy\n"
        f"Exec={exec_cmd}\n"
        "Icon=smart-zapret-host\n"
        "Terminal=false\n"
        "StartupNotify=false\n"
        "X-GNOME-Autostart-enabled=true\n"
    )
    tmp_path = None
    try:
        target.parent.mkdir(parents=True, exist_ok=True, mode=0o755)
        with tempfile.NamedTemporaryFile("w", dir=str(target.parent), encoding="utf-8", delete=False) as tmp:
            tmp.write(content)
            tmp_path = tmp.name
        os.chmod(tmp_path, 0o644)
        os.replace(tmp_path, target)
        tmp_path = None
        return True, "Автозапуск включён."
    except OSError as exc:
        return False, "Не удалось включить автозапуск: " + str(exc)
    finally:
        if tmp_path and os.path.exists(tmp_path):
            try:
                os.unlink(tmp_path)
            except OSError:
                pass


def tg_proxy_path():
    return data_dir() / TG_PROXY_ASSET


def tg_proxy_pid_path():
    return data_dir() / "tgwsproxy.pid"


def tg_proxy_log_path():
    return data_dir() / "tgwsproxy.log"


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
        stat = Path(f"/proc/{pid}/stat").read_text(encoding="utf-8", errors="replace")
        rparen = stat.rfind(")")
        if rparen != -1:
            fields = stat[rparen + 2:].split()
            if fields and fields[0] == "Z":
                return False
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


def _read_tg_proxy_log_tail(max_chars=240):
    try:
        text = tg_proxy_log_path().read_text(encoding="utf-8", errors="replace").strip()
        if not text:
            return ""
        lines = [ln.strip() for ln in text.splitlines() if ln.strip()]
        snippet = " | ".join(lines[-3:])
        return snippet[-max_chars:]
    except OSError:
        return ""


def start_tg_proxy():
    if tg_proxy_running():
        return True, "TG WS Proxy уже запущен (127.0.0.1:1080)."
    target = tg_proxy_path()
    ok, err = _verify_tg_proxy_file(target)
    if not ok:
        ok, msg = download_tg_proxy()
        if not ok:
            return False, msg
    log_path = tg_proxy_log_path()
    log_path.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
    log_handle = None
    try:
        os.chmod(target, 0o755)
        log_handle = open(log_path, "wb")
        proc = subprocess.Popen(
            [str(target)],
            cwd=str(target.parent),
            stdin=subprocess.DEVNULL,
            stdout=log_handle,
            stderr=log_handle,
            start_new_session=True,
            close_fds=True,
        )
        log_handle.close()
        log_handle = None
        time.sleep(0.5)
        if proc.poll() is not None:
            detail = _read_tg_proxy_log_tail()
            msg = "TgWsProxy завершился сразу (код " + str(proc.returncode) + ")"
            return False, (msg + ": " + detail) if detail else (msg + ".")
        threading.Thread(target=proc.wait, name="tgwsproxy-reaper", daemon=True).start()
        tg_proxy_pid_path().write_text(str(proc.pid), encoding="utf-8")
        return True, "TG WS Proxy запущен (PID " + str(proc.pid) + ", порт 1080)."
    except OSError as exc:
        return False, "Ошибка запуска TgWsProxy: " + str(exc)
    finally:
        if log_handle is not None:
            try:
                log_handle.close()
            except OSError:
                pass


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
            for _ in range(10):
                time.sleep(0.05)
                if not _pid_is_tg_proxy(pid):
                    break
    except OSError:
        pass
    try:
        tg_proxy_pid_path().unlink()
    except OSError:
        pass
    return True, "TG WS Proxy остановлен."
