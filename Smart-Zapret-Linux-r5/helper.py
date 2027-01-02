#!/usr/bin/python3 -I
"""Scoped privileged helper for Smart Zapret Host Linux.

Installed as /usr/local/libexec/smart-zapret-host-helper (root:root, 0755)
and authorized via polkit action io.github.baseuslab.smartzaprethost.helper.

Pure Python 3.8+ stdlib only. Strictly allowlisted subcommands, paths, and
arguments — no arbitrary shell execution and no arbitrary file paths.
"""
from datetime import datetime
import ipaddress
import json
import os
from pathlib import Path
import re
import socket
import subprocess
import sys
import tempfile

SAFE_PATH = "/usr/sbin:/usr/bin:/sbin:/bin:/usr/local/sbin:/usr/local/bin"

ALLOWED_SERVICES = ("zapret2", "zapret")

ALLOWED_PROFILE_IDS = (
    "flowseal-general",
    "flowseal-yt-ws-fake",
    "flowseal-fake-tls-auto",
    "flowseal-alt-fakedsplit",
    "flowseal-alt3-hostfakesplit",
    "flowseal-alt11-badseq-multisplit",
    "flowseal-alt18-disorder-ttl",
    "flowseal-alt7-pure-multisplit",
)

ALLOWED_LIST_FILES = (
    "list-google.txt",
    "list-general.txt",
    "list-exclude.txt",
    "ipset-exclude.txt",
    "list-general-user.txt",
    "list-exclude-user.txt",
)

ALLOWED_LUA_FILES = (
    "wssize-retry.lua",
)

ALLOWED_CONFIG_KEYS = frozenset((
    "FWTYPE",
    "NFQWS2_ENABLE",
    "NFQWS2_PORTS_TCP",
    "NFQWS2_PORTS_UDP",
    "NFQWS2_TCP_PKT_OUT",
    "NFQWS2_TCP_PKT_IN",
    "NFQWS2_UDP_PKT_OUT",
    "NFQWS2_UDP_PKT_IN",
    "NFQWS2_OPT",
    "NFQWS_ENABLE",
    "NFQWS_PORTS_TCP",
    "NFQWS_PORTS_UDP",
    "NFQWS_TCP_PKT_OUT",
    "NFQWS_TCP_PKT_IN",
    "NFQWS_UDP_PKT_OUT",
    "NFQWS_UDP_PKT_IN",
    "NFQWS_OPT",
    "MODE_FILTER",
    "FLOWOFFLOAD",
    "INIT_APPLY_FW",
    "DISABLE_IPV6",
    "FILTER_TTL_EXPIRED_ICMP",
))

DNS_PRESETS = {
    "cloudflare": ("Cloudflare", ("1.1.1.1", "1.0.0.1")),
    "google": ("Google", ("8.8.8.8", "8.8.4.4")),
    "quad9": ("Quad9", ("9.9.9.9", "149.112.112.112")),
    "adguard": ("AdGuard", ("94.140.14.14", "94.140.15.15")),
    "dnssb": ("DNS.SB", ("185.222.222.222", "45.11.45.11")),
    "auto": ("Авто (DHCP)", ()),
}

HOSTS_BEGIN = "# >>> SMART-ZAPRET-HOST >>>"
HOSTS_END = "# <<< SMART-ZAPRET-HOST <<<"

SYSCTL_CONF_PATH = Path("/etc/sysctl.d/99-zapret.conf")
SYSCTL_CONF_TEXT = """# Managed by Smart Zapret Host
# Required for tcp_ts=-600000 (bad TCP timestamp fooling) to work reliably
net.ipv4.tcp_timestamps = 1

# Prevent NFQUEUE packet drops under high YouTube/Discord throughput bursts
net.core.rmem_max = 16777216
net.core.wmem_max = 16777216
net.core.netdev_max_backlog = 4096

# Ensure conntrack table doesn't fill up and silently drop bypass rules
net.netfilter.nf_conntrack_max = 262144
"""

BACKUP_ROOT = Path("/var/lib/smart-zapret-host/backups")

_SAFE_CONFIG_VAL_RE = re.compile(r"^[A-Za-z0-9_.,:=@/+ \t\r\n-]+$")
_GROUP_RE = re.compile(r"^[A-Za-z0-9_-]{1,32}$")
_HOST_RE = re.compile(
    r"^[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?"
    r"(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?)*$"
)
_DISALLOWED_HOSTS = frozenset(("localhost", "localhost.localdomain", "ip6-localhost", "ip6-loopback"))

MAX_STDIN_BYTES = 4 * 1024 * 1024
MAX_LIST_BYTES = 2 * 1024 * 1024
MAX_LUA_BYTES = 256 * 1024
MAX_HOSTS_ENTRIES = 500


class ValidationError(ValueError):
    """Raised when a helper argument or payload violates strict allowlist rules."""


def _binary(name):
    for directory in SAFE_PATH.split(":"):
        item = Path(directory) / name
        if item.is_file() and os.access(str(item), os.X_OK):
            return str(item)
    return None


def _run(cmd, timeout=45):
    env = {
        "PATH": SAFE_PATH,
        "LC_ALL": "C",
        "LANG": "C",
        "SYSTEMD_COLORS": "0",
        "SYSTEMD_PAGER": "cat",
    }
    try:
        res = subprocess.run(
            cmd,
            stdout=subprocess.PIPE,
            stderr=subprocess.PIPE,
            encoding="utf-8",
            errors="replace",
            timeout=timeout,
            env=env,
        )
        return res.returncode, res.stdout.strip(), res.stderr.strip()
    except subprocess.TimeoutExpired:
        return 124, "", "Command timed out."
    except OSError as exc:
        return 126, "", str(exc)


def _atomic_write(dest_path, content, mode=0o644):
    dest = Path(dest_path)
    dest.parent.mkdir(parents=True, exist_ok=True)
    tmp_path = None
    try:
        with tempfile.NamedTemporaryFile(
            "w", dir=str(dest.parent), encoding="utf-8", delete=False
        ) as tmp:
            tmp.write(content)
            tmp_path = tmp.name
        os.chmod(tmp_path, mode)
        os.replace(tmp_path, dest)
        tmp_path = None
    finally:
        if tmp_path and os.path.exists(tmp_path):
            try:
                os.unlink(tmp_path)
            except OSError:
                pass


def _watchdog_override_text(service_name):
    if service_name not in ALLOWED_SERVICES:
        raise ValidationError(f"Unsupported service: {service_name}")
    return (
        "[Unit]\n"
        "After=network-online.target nss-lookup.target\n"
        "Wants=network-online.target\n"
        "StartLimitIntervalSec=0\n"
        "\n"
        "[Service]\n"
        "Restart=always\n"
        "RestartSec=2\n"
        f"ExecStartPre=-/opt/{service_name}/init.d/sysv/{service_name} stop\n"
        "OOMScoreAdjust=-500\n"
    )


def _format_config_value(key, value):
    if "\n" in value:
        return f'{key}="\n{value.strip()}\n"'
    return f"{key}={value}"


def _update_shell_config(existing_text, updates):
    lines = existing_text.splitlines() if existing_text else []
    result = []
    seen = set()
    key_re = re.compile(r"^([A-Za-z_][A-Za-z0-9_]*)=(.*)$")
    i = 0
    while i < len(lines):
        line = lines[i]
        match = key_re.match(line)
        if not match:
            result.append(line)
            i += 1
            continue
        key, rest = match.group(1), match.group(2)
        if key not in updates:
            result.append(line)
            i += 1
            continue
        stripped = rest.lstrip()
        if stripped and stripped[0] in ('"', "'"):
            quote = stripped[0]
            if stripped.count(quote) == 1:
                i += 1
                while i < len(lines):
                    if quote in lines[i]:
                        break
                    i += 1
        if key not in seen:
            result.append(_format_config_value(key, updates[key]))
            seen.add(key)
        i += 1
    for key, value in updates.items():
        if key not in seen:
            result.append(_format_config_value(key, value))
    return "\n".join(result).rstrip("\n") + "\n"


def validate_service_unit(unit):
    if not isinstance(unit, str) or unit not in ALLOWED_SERVICES:
        raise ValidationError(f"Service must be one of {ALLOWED_SERVICES}, got: {unit!r}")
    return unit


def validate_dns_preset(preset_id):
    if not isinstance(preset_id, str) or preset_id not in DNS_PRESETS:
        raise ValidationError(f"DNS preset must be one of {tuple(DNS_PRESETS)}, got: {preset_id!r}")
    return preset_id


def validate_apply_profile_payload(payload):
    if not isinstance(payload, dict):
        raise ValidationError("apply-profile payload must be a JSON object.")

    service_name = payload.get("service_name", "zapret2")
    validate_service_unit(service_name)

    profile_id = payload.get("profile_id")
    if not isinstance(profile_id, str) or profile_id not in ALLOWED_PROFILE_IDS:
        raise ValidationError(f"Unknown or disallowed profile_id: {profile_id!r}")

    config_updates = payload.get("config_updates", {})
    if not isinstance(config_updates, dict):
        raise ValidationError("config_updates must be a JSON object.")
    validated_updates = {}
    for key, val in config_updates.items():
        if not isinstance(key, str) or key not in ALLOWED_CONFIG_KEYS:
            raise ValidationError(f"Disallowed config key: {key!r}")
        if not isinstance(val, str) or not val:
            raise ValidationError(f"Config value for {key} must be a non-empty string.")
        if "\x00" in val or ".." in val or not _SAFE_CONFIG_VAL_RE.match(val):
            raise ValidationError(f"Unsafe characters in config value for {key}.")
        validated_updates[key] = val

    lists_raw = payload.get("lists", {})
    if not isinstance(lists_raw, dict):
        raise ValidationError("lists must be a JSON object.")
    validated_lists = {}
    for filename, content in lists_raw.items():
        if not isinstance(filename, str) or filename not in ALLOWED_LIST_FILES:
            raise ValidationError(f"Disallowed list filename: {filename!r}")
        if "/" in filename or "\\" in filename or ".." in filename:
            raise ValidationError(f"Invalid list filename: {filename!r}")
        if not isinstance(content, str):
            raise ValidationError(f"List content for {filename} must be a string.")
        if "\x00" in content or len(content.encode("utf-8")) > MAX_LIST_BYTES:
            raise ValidationError(f"List content for {filename} is invalid or too large.")
        validated_lists[filename] = content

    lua_raw = payload.get("lua_files", {})
    if not isinstance(lua_raw, dict):
        raise ValidationError("lua_files must be a JSON object.")
    validated_lua = {}
    for filename, content in lua_raw.items():
        if not isinstance(filename, str) or filename not in ALLOWED_LUA_FILES:
            raise ValidationError(f"Disallowed lua filename: {filename!r}")
        if "/" in filename or "\\" in filename or ".." in filename:
            raise ValidationError(f"Invalid lua filename: {filename!r}")
        if not isinstance(content, str):
            raise ValidationError(f"Lua content for {filename} must be a string.")
        if "\x00" in content or len(content.encode("utf-8")) > MAX_LUA_BYTES:
            raise ValidationError(f"Lua content for {filename} is invalid or too large.")
        validated_lua[filename] = content

    install_watchdog = payload.get("install_watchdog", True)
    restart = payload.get("restart", True)
    if not isinstance(install_watchdog, bool) or not isinstance(restart, bool):
        raise ValidationError("install_watchdog and restart must be booleans.")

    return {
        "service_name": service_name,
        "profile_id": profile_id,
        "config_updates": validated_updates,
        "lists": validated_lists,
        "lua_files": validated_lua,
        "install_watchdog": install_watchdog,
        "restart": restart,
    }


def validate_smart_hosts_payload(payload):
    if not isinstance(payload, dict):
        raise ValidationError("apply-smart-hosts payload must be a JSON object.")
    entries = payload.get("entries")
    if not isinstance(entries, list) or not entries:
        raise ValidationError("entries must be a non-empty list.")
    if len(entries) > 32:
        raise ValidationError("Too many Smart Hosts groups.")

    validated = []
    total_hosts = 0
    for item in entries:
        if not isinstance(item, dict):
            raise ValidationError("Each entry must be a JSON object.")
        group = item.get("group", "")
        if not isinstance(group, str) or not _GROUP_RE.match(group):
            raise ValidationError(f"Invalid group name: {group!r}")
        sni = item.get("sni", "")
        if sni != "" and (not isinstance(sni, str) or len(sni) > 253 or not _HOST_RE.match(sni)):
            raise ValidationError(f"Invalid SNI hostname: {sni!r}")
        ip_raw = item.get("ip", "")
        if not isinstance(ip_raw, str):
            raise ValidationError(f"Invalid IP address: {ip_raw!r}")
        try:
            ip_obj = ipaddress.ip_address(ip_raw.strip())
        except ValueError as exc:
            raise ValidationError(f"Invalid IP address: {ip_raw!r}") from exc
        if ip_obj.is_loopback or ip_obj.is_unspecified or ip_obj.is_multicast:
            raise ValidationError(f"Disallowed IP address: {ip_raw!r}")

        hosts = item.get("hosts")
        if not isinstance(hosts, list) or not hosts:
            raise ValidationError(f"hosts for group {group} must be a non-empty list.")
        clean_hosts = []
        for host in hosts:
            if not isinstance(host, str) or len(host) > 253 or not _HOST_RE.match(host):
                raise ValidationError(f"Invalid hostname: {host!r}")
            if host.lower() in _DISALLOWED_HOSTS:
                raise ValidationError(f"Disallowed hostname: {host!r}")
            clean_hosts.append(host)
            total_hosts += 1
            if total_hosts > MAX_HOSTS_ENTRIES:
                raise ValidationError("Too many total hostnames in Smart Hosts payload.")

        validated.append({
            "group": group,
            "sni": sni,
            "ip": str(ip_obj),
            "hosts": clean_hosts,
        })
    return validated


def _read_json_stdin():
    raw = sys.stdin.read(MAX_STDIN_BYTES + 1)
    if len(raw.encode("utf-8")) > MAX_STDIN_BYTES:
        raise ValidationError("Input payload exceeds maximum allowed size.")
    if not raw.strip():
        raise ValidationError("Expected JSON payload on stdin.")
    try:
        return json.loads(raw)
    except ValueError as exc:
        raise ValidationError(f"Invalid JSON on stdin: {exc}") from exc


def cmd_apply_profile(args):
    if args:
        raise ValidationError("apply-profile takes no positional arguments (pass JSON on stdin).")
    data = validate_apply_profile_payload(_read_json_stdin())
    service_name = data["service_name"]
    base_dir = Path("/opt") / service_name
    config_path = base_dir / "config"

    if data["config_updates"]:
        try:
            existing_cfg = config_path.read_text(encoding="utf-8", errors="replace") if config_path.is_file() else ""
        except OSError:
            existing_cfg = ""
        updated_cfg = _update_shell_config(existing_cfg, data["config_updates"])
        _atomic_write(config_path, updated_cfg, mode=0o644)

    lists_dir = base_dir / "lists"
    for filename, content in data["lists"].items():
        _atomic_write(lists_dir / filename, content, mode=0o644)

    if service_name == "zapret2" and data["lua_files"]:
        lua_dir = base_dir / "lua"
        for filename, content in data["lua_files"].items():
            _atomic_write(lua_dir / filename, content, mode=0o644)

    has_systemd = Path("/run/systemd/system").is_dir()
    if data["install_watchdog"]:
        override_path = Path(f"/etc/systemd/system/{service_name}.service.d/override.conf")
        _atomic_write(override_path, _watchdog_override_text(service_name), mode=0o644)
        _atomic_write(SYSCTL_CONF_PATH, SYSCTL_CONF_TEXT, mode=0o644)
        sysctl_bin = _binary("sysctl")
        if sysctl_bin:
            _run([sysctl_bin, "-p", str(SYSCTL_CONF_PATH)], timeout=10)

    if has_systemd:
        ctl = _binary("systemctl")
        if ctl:
            if data["install_watchdog"]:
                _run([ctl, "daemon-reload"], timeout=20)
            if data["restart"]:
                code, out, err = _run([ctl, "restart", service_name + ".service"], timeout=45)
                if code != 0:
                    sys.stderr.write((err or out or f"systemctl restart failed ({code})") + "\n")
                    return code
    elif data["restart"]:
        init_script = Path("/etc/init.d") / service_name
        if init_script.is_file() and os.access(str(init_script), os.X_OK):
            code, out, err = _run([str(init_script), "restart"], timeout=45)
            if code != 0:
                sys.stderr.write((err or out or f"init restart failed ({code})") + "\n")
                return code

    print(f"OK apply-profile {data['profile_id']} ({service_name})")
    return 0


def _detect_nm_connection():
    nmcli = _binary("nmcli")
    if not nmcli:
        return None, None
    code, out, _ = _run([nmcli, "-t", "-f", "NAME,TYPE,DEVICE", "connection", "show", "--active"], timeout=5)
    if code != 0 or not out:
        return nmcli, None
    preferred = []
    fallback = []
    for line in out.splitlines():
        parts = line.split(":")
        if len(parts) < 3:
            continue
        name, ctype, dev = parts[0], parts[1], parts[2]
        if not name or dev in ("", "lo") or ctype == "loopback":
            continue
        if ctype in ("802-3-ethernet", "802-11-wireless"):
            preferred.append(name)
        elif ctype not in ("bridge", "tun", "tap", "dummy"):
            fallback.append(name)
    chosen = preferred[0] if preferred else (fallback[0] if fallback else None)
    return nmcli, chosen


def _detect_default_iface():
    ip_bin = _binary("ip")
    if ip_bin:
        code, out, _ = _run([ip_bin, "route", "show", "default"], timeout=5)
        if code == 0 and out:
            match = re.search(r"\bdev\s+(\S+)", out)
            if match:
                return match.group(1)
    try:
        for _, name in socket.if_nameindex():
            if name != "lo":
                return name
    except OSError:
        pass
    return None


def cmd_apply_dns(args):
    if len(args) != 1:
        raise ValidationError("apply-dns requires exactly 1 argument: <preset_id>.")
    preset_id = validate_dns_preset(args[0])
    label, servers = DNS_PRESETS[preset_id]
    servers = list(servers)

    nmcli, conn = _detect_nm_connection()
    if nmcli and conn:
        if servers:
            cmds = [
                [nmcli, "connection", "modify", conn, "ipv4.dns", " ".join(servers), "ipv4.ignore-auto-dns", "yes"],
                [nmcli, "connection", "up", conn],
            ]
        else:
            cmds = [
                [nmcli, "connection", "modify", conn, "ipv4.dns", "", "ipv4.ignore-auto-dns", "no"],
                [nmcli, "connection", "up", conn],
            ]
        for cmd in cmds:
            code, out, err = _run(cmd, timeout=25)
            if code != 0:
                sys.stderr.write((err or out or f"nmcli failed ({code})") + "\n")
                return code
        print(f"DNS переключён на {label} (NetworkManager: {conn}).")
        return 0

    resolvectl = _binary("resolvectl")
    iface = _detect_default_iface()
    if resolvectl and iface:
        if servers:
            cmds = [[resolvectl, "dns", iface] + servers, [resolvectl, "flush-caches"]]
        else:
            cmds = [[resolvectl, "revert", iface], [resolvectl, "flush-caches"]]
        for cmd in cmds:
            code, out, err = _run(cmd, timeout=25)
            if code != 0:
                sys.stderr.write((err or out or f"resolvectl failed ({code})") + "\n")
                return code
        print(f"DNS переключён на {label} (systemd-resolved: {iface}).")
        return 0

    resolv_path = Path("/etc/resolv.conf")
    backup_path = BACKUP_ROOT / "resolv.conf.bak"
    if not servers:
        if backup_path.is_file():
            content = backup_path.read_text(encoding="utf-8", errors="replace")
            _atomic_write(resolv_path, content, mode=0o644)
            print("Восстановлен исходный /etc/resolv.conf из резервной копии.")
            return 0
        sys.stderr.write("Сброс на DHCP требует NetworkManager (nmcli) или systemd-resolved (resolvectl).\n")
        return 1

    if resolv_path.is_file() and not backup_path.exists():
        try:
            backup_path.parent.mkdir(parents=True, exist_ok=True, mode=0o755)
            _atomic_write(backup_path, resolv_path.read_text(encoding="utf-8", errors="replace"), mode=0o644)
        except OSError:
            pass

    body = "# Managed by Smart Zapret Host (" + label + ")\n" + "".join(
        f"nameserver {srv}\n" for srv in servers
    )
    _atomic_write(resolv_path, body, mode=0o644)
    print(f"DNS переключён на {label} (/etc/resolv.conf).")
    return 0


def _parse_hosts_sections(text):
    lines = text.splitlines()
    start_idx = None
    end_idx = None
    for idx, line in enumerate(lines):
        stripped = line.strip()
        if stripped == HOSTS_BEGIN and start_idx is None:
            start_idx = idx
        elif stripped == HOSTS_END and start_idx is not None:
            end_idx = idx
            break
    if start_idx is not None and end_idx is not None:
        return lines[:start_idx], lines[start_idx + 1:end_idx], lines[end_idx + 1:], True
    return lines, [], [], False


def _backup_hosts(text):
    try:
        backup_dir = BACKUP_ROOT / "hosts"
        backup_dir.mkdir(parents=True, exist_ok=True, mode=0o755)
        ts = datetime.now().strftime("%Y%m%d-%H%M%S")
        backup_file = backup_dir / f"hosts.{ts}.bak"
        _atomic_write(backup_file, text, mode=0o644)
        backups = sorted(backup_dir.glob("hosts.*.bak"))
        for old in backups[:-20]:
            try:
                old.unlink()
            except OSError:
                pass
    except OSError:
        pass


def render_smart_hosts_block(entries):
    block = [HOSTS_BEGIN]
    for item in entries:
        header = f"# {item['group']} ({item['sni']})" if item["sni"] else f"# {item['group']}"
        block.append(header)
        for host in item["hosts"]:
            block.append(f"{item['ip']} {host}")
    block.append(HOSTS_END)
    return block


def cmd_apply_smart_hosts(args):
    if args:
        raise ValidationError("apply-smart-hosts takes no positional arguments (pass JSON on stdin).")
    entries = validate_smart_hosts_payload(_read_json_stdin())
    hosts_path = Path("/etc/hosts")
    existing_text = hosts_path.read_text(encoding="utf-8", errors="replace") if hosts_path.is_file() else ""
    before, _, after, _ = _parse_hosts_sections(existing_text)
    _backup_hosts(existing_text)

    kept = list(before) + list(after)
    while kept and kept[-1].strip() == "":
        kept.pop()
    block = render_smart_hosts_block(entries)
    new_lines = kept + ([""] if kept else []) + block
    new_text = "\n".join(new_lines) + "\n"
    _atomic_write(hosts_path, new_text, mode=0o644)
    print("OK apply-smart-hosts")
    return 0


def cmd_remove_smart_hosts(args):
    if args:
        raise ValidationError("remove-smart-hosts takes no arguments.")
    hosts_path = Path("/etc/hosts")
    existing_text = hosts_path.read_text(encoding="utf-8", errors="replace") if hosts_path.is_file() else ""
    before, _, after, has_block = _parse_hosts_sections(existing_text)
    if not has_block:
        print("OK remove-smart-hosts (already absent)")
        return 0
    _backup_hosts(existing_text)
    kept = list(before) + list(after)
    while kept and kept[-1].strip() == "":
        kept.pop()
    new_text = ("\n".join(kept) + "\n") if kept else ""
    _atomic_write(hosts_path, new_text, mode=0o644)
    print("OK remove-smart-hosts")
    return 0


def cmd_service_toggle(args, enable):
    action = "enable" if enable else "disable"
    if len(args) != 1:
        raise ValidationError(f"service-{action} requires exactly 1 argument: <zapret2|zapret>.")
    unit = validate_service_unit(args[0])
    ctl = _binary("systemctl")
    if not ctl or not Path("/run/systemd/system").is_dir():
        sys.stderr.write("systemctl / systemd is not available.\n")
        return 1
    code, out, err = _run([ctl, action, unit + ".service"], timeout=30)
    if code != 0:
        sys.stderr.write((err or out or f"systemctl {action} failed ({code})") + "\n")
        return code
    print(f"OK service-{action} {unit}.service")
    return 0


DISPATCH = {
    "apply-profile": cmd_apply_profile,
    "apply-dns": cmd_apply_dns,
    "apply-smart-hosts": cmd_apply_smart_hosts,
    "remove-smart-hosts": cmd_remove_smart_hosts,
    "service-enable": lambda args: cmd_service_toggle(args, True),
    "service-disable": lambda args: cmd_service_toggle(args, False),
}


def main(argv=None):
    args = list(sys.argv[1:] if argv is None else argv)
    if not args:
        sys.stderr.write("Usage: smart-zapret-host-helper <subcommand> [args...]\n")
        return 2
    subcmd = args[0]
    handler = DISPATCH.get(subcmd)
    if handler is None:
        sys.stderr.write(f"Disallowed subcommand: {subcmd!r}\n")
        return 2
    try:
        return int(handler(args[1:]))
    except ValidationError as exc:
        sys.stderr.write(f"Validation error: {exc}\n")
        return 2
    except OSError as exc:
        sys.stderr.write(f"OS error: {exc}\n")
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
