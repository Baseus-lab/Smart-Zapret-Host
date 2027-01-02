"""Linux DNS benchmarking/switching and Smart Hosts (TLS/SNI) management."""
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime
import json
import os
from pathlib import Path
import random
import re
import shutil
import socket
import ssl
import struct
import sys
import tempfile
import time

import core

HOSTS_BEGIN = "# >>> SMART-ZAPRET-HOST >>>"
HOSTS_END = "# <<< SMART-ZAPRET-HOST <<<"

DNS_PRESETS = (
    {"id": "cloudflare", "name": "Cloudflare", "servers": ("1.1.1.1", "1.0.0.1")},
    {"id": "google", "name": "Google", "servers": ("8.8.8.8", "8.8.4.4")},
    {"id": "quad9", "name": "Quad9", "servers": ("9.9.9.9", "149.112.112.112")},
    {"id": "adguard", "name": "AdGuard", "servers": ("94.140.14.14", "94.140.15.15")},
    {"id": "dnssb", "name": "DNS.SB", "servers": ("185.222.222.222", "45.11.45.11")},
    {"id": "auto", "name": "Авто (DHCP)", "servers": ()},
)

_DNS_PRESET_MAP = {p["id"]: p for p in DNS_PRESETS}

SMART_HOST_POOLS = (
    {
        "group": "YT",
        "sni": "i.ytimg.com",
        "ips": (
            "142.250.74.46",
            "142.250.74.142",
            "142.250.186.46",
            "172.217.22.14",
            "142.251.39.110",
        ),
        "hosts": (
            "ytimg.com",
            "i.ytimg.com",
            "i1.ytimg.com",
            "i2.ytimg.com",
            "ggpht.com",
            "yt3.ggpht.com",
            "yt4.ggpht.com",
            "yt3.googleusercontent.com",
            "lh3.googleusercontent.com",
        ),
    },
    {
        "group": "DC",
        "sni": "cdn.discordapp.com",
        "ips": (
            "162.159.136.232",
            "162.159.128.233",
            "162.159.133.233",
        ),
        "hosts": (
            "discordapp.com",
            "cdn.discordapp.com",
            "media.discordapp.net",
            "images-ext-1.discordapp.net",
        ),
    },
    {
        "group": "GH",
        "sni": "release-assets.githubusercontent.com",
        "ips": (
            "185.199.110.133",
            "185.199.108.133",
            "185.199.109.133",
        ),
        "hosts": (
            "release-assets.githubusercontent.com",
            "objects.githubusercontent.com",
        ),
    },
)


def list_dns_presets():
    return [
        {"id": p["id"], "name": p["name"], "servers": list(p["servers"])}
        for p in DNS_PRESETS
    ]


def current_dns():
    """Return currently configured DNS server IPs."""
    try:
        items = Path("/etc/resolv.conf").read_text(encoding="utf-8", errors="replace").splitlines()
        servers = [line.split()[1] for line in items if re.match(r"^\s*nameserver\s+\S+", line)]
        if servers:
            return servers
    except OSError:
        pass
    return []


def _build_dns_query(domain, txid):
    header = struct.pack("!HHHHHH", txid, 0x0100, 1, 0, 0, 0)
    labels = b"".join(
        bytes([len(part)]) + part.encode("ascii") for part in domain.strip(".").split(".")
    ) + b"\x00"
    question = struct.pack("!HH", 1, 1)  # QTYPE=A, QCLASS=IN
    return header + labels + question


def _ping_dns_server(server, timeout=2.0, domain="example.com"):
    """Send a raw UDP:53 DNS A-record query and verify valid RCODE=0 response. Returns (ok, ms)."""
    txid = random.randint(1, 65534)
    packet = _build_dns_query(domain, txid)
    family = socket.AF_INET6 if ":" in server else socket.AF_INET
    sock = socket.socket(family, socket.SOCK_DGRAM)
    try:
        sock.settimeout(timeout)
        t0 = time.monotonic()
        sock.sendto(packet, (server, 53))
        resp, _ = sock.recvfrom(512)
        ms = int(round((time.monotonic() - t0) * 1000))
        if len(resp) < 12:
            return False, None
        resp_id, flags, _qd, ancount, _ns, _ar = struct.unpack("!HHHHHH", resp[:12])
        qr = (flags >> 15) & 1
        rcode = flags & 0x0F
        if resp_id == txid and qr == 1 and rcode == 0 and ancount >= 1:
            return True, ms
        return False, None
    except OSError:
        return False, None
    finally:
        try:
            sock.close()
        except OSError:
            pass


def benchmark_dns(timeout=2.0):
    """Benchmark all 6 DNS presets in parallel via pure-Python UDP:53 queries."""
    sys_servers = current_dns()

    def _bench_one(preset):
        servers = list(preset["servers"])
        targets = servers if servers else sys_servers[:1]
        for srv in targets:
            ok, ms = _ping_dns_server(srv, timeout=timeout)
            if ok:
                return {
                    "id": preset["id"],
                    "name": preset["name"],
                    "servers": servers,
                    "ms": ms,
                    "ok": True,
                }
        return {
            "id": preset["id"],
            "name": preset["name"],
            "servers": servers,
            "ms": None,
            "ok": False,
        }

    with ThreadPoolExecutor(max_workers=len(DNS_PRESETS)) as pool:
        futures = [pool.submit(_bench_one, preset) for preset in DNS_PRESETS]
        return [fut.result() for fut in futures]


def _detect_nm_connection():
    nmcli = core.binary("nmcli")
    if not nmcli:
        return None, None
    code, out, _ = core.run([nmcli, "-t", "-f", "NAME,TYPE,DEVICE", "connection", "show", "--active"], timeout=5)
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
    ip_bin = core.binary("ip")
    if ip_bin:
        code, out, _ = core.run([ip_bin, "route", "show", "default"], timeout=5)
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


def _run_elevated_commands(commands, gui=False, timeout=60):
    """Run one or more argv command lists in a single elevated Python invocation if not root."""
    if os.geteuid() == 0:
        for cmd in commands:
            code, out, err = core.run(cmd, timeout=timeout)
            if code != 0:
                return False, err or out or f"Команда завершилась с кодом {code}."
        return True, ""

    elevator = core.binary("pkexec" if gui else "sudo")
    if not elevator or (not gui and not sys.stdin.isatty()):
        return False, "Нужны права администратора (pkexec или sudo)."

    import json
    helper = (
        "import json, os, subprocess, sys\n"
        "env = dict(os.environ, PATH='/usr/sbin:/usr/bin:/sbin:/bin:/usr/local/sbin:/usr/local/bin', LC_ALL='C')\n"
        "for cmd in json.loads(sys.argv[1]):\n"
        "    r = subprocess.run(cmd, env=env, stdout=subprocess.PIPE, stderr=subprocess.PIPE, encoding='utf-8', errors='replace')\n"
        "    if r.returncode != 0:\n"
        "        sys.stderr.write((r.stderr or r.stdout or f'exit {r.returncode}').strip() + '\\n')\n"
        "        sys.exit(r.returncode)\n"
    )
    python_bin = sys.executable or core.binary("python3") or "/usr/bin/python3"
    code, out, err = core.run([elevator, python_bin, "-I", "-c", helper, json.dumps(commands)], timeout=timeout)
    if code != 0:
        return False, err or out or f"Команда завершилась с кодом {code}."
    return True, ""


def _write_system_file(target_path, content, gui=False):
    """Atomically write a file directly if writable/root, otherwise via a single elevated install call."""
    target = Path(target_path)
    can_write = (os.geteuid() == 0) or (
        target.exists() and os.access(str(target), os.W_OK)
    ) or (
        not target.exists() and target.parent.exists() and os.access(str(target.parent), os.W_OK)
    )
    if can_write:
        target.parent.mkdir(parents=True, exist_ok=True)
        tmp_path = None
        try:
            with tempfile.NamedTemporaryFile(
                "w", dir=str(target.parent), encoding="utf-8", delete=False
            ) as tmp:
                tmp.write(content)
                tmp_path = tmp.name
            os.chmod(tmp_path, 0o644)
            os.replace(tmp_path, target)
            tmp_path = None
            return True, ""
        except OSError as exc:
            return False, str(exc)
        finally:
            if tmp_path and os.path.exists(tmp_path):
                try:
                    os.unlink(tmp_path)
                except OSError:
                    pass

    install_bin = core.binary("install")
    if not install_bin:
        return False, "Утилита install не найдена."
    tmp_path = None
    try:
        with tempfile.NamedTemporaryFile("w", encoding="utf-8", delete=False) as tmp:
            tmp.write(content)
            tmp_path = tmp.name
        os.chmod(tmp_path, 0o644)
        return _run_elevated_commands([[install_bin, "-D", "-m", "644", tmp_path, str(target)]], gui=gui)
    except OSError as exc:
        return False, str(exc)
    finally:
        if tmp_path and os.path.exists(tmp_path):
            try:
                os.unlink(tmp_path)
            except OSError:
                pass


def apply_dns(preset_id, gui=False):
    """Apply a DNS preset (or reset to DHCP) via nmcli, resolvectl, or /etc/resolv.conf fallback."""
    preset = _DNS_PRESET_MAP.get(preset_id)
    if preset is None:
        return False, "Неизвестный DNS-профиль: " + str(preset_id)

    servers = list(preset["servers"])
    label = preset["name"]

    if os.geteuid() != 0 and core.helper_installed():
        code, out, err = core.run_helper("apply-dns", args=(preset_id,), gui=gui, timeout=60)
        if code == 0:
            return True, out or f"DNS переключён на {label}."
        return False, err or out or f"Не удалось применить DNS (код {code})."

    # 1. NetworkManager (nmcli)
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
        # Try unprivileged first (NM polkit often permits active session user).
        direct_ok = True
        direct_err = ""
        for cmd in cmds:
            code, out, err = core.run(cmd, timeout=20)
            if code != 0:
                direct_ok = False
                direct_err = err or out
                break
        if direct_ok:
            return True, f"DNS переключён на {label} (NetworkManager: {conn})."
        if any(tok in direct_err.lower() for tok in ("not authorized", "permission", "denied", "privilege")):
            ok, err = _run_elevated_commands(cmds, gui=gui, timeout=60)
            if ok:
                return True, f"DNS переключён на {label} (NetworkManager: {conn})."
            return False, "Не удалось применить DNS через nmcli: " + err
        return False, "Не удалось применить DNS через nmcli: " + (direct_err or "ошибка")

    # 2. systemd-resolved (resolvectl)
    resolvectl = core.binary("resolvectl")
    iface = _detect_default_iface()
    if resolvectl and iface:
        if servers:
            cmds = [[resolvectl, "dns", iface] + servers, [resolvectl, "flush-caches"]]
        else:
            cmds = [[resolvectl, "revert", iface], [resolvectl, "flush-caches"]]
        ok, err = _run_elevated_commands(cmds, gui=gui, timeout=45)
        if ok:
            return True, f"DNS переключён на {label} (systemd-resolved: {iface})."
        return False, "Не удалось применить DNS через resolvectl: " + err

    # 3. Fallback: /etc/resolv.conf
    backup_path = core.data_dir() / "backups" / "resolv.conf.bak"
    resolv_path = Path("/etc/resolv.conf")
    if not servers:
        if backup_path.is_file():
            content = backup_path.read_text(encoding="utf-8", errors="replace")
            ok, err = _write_system_file(resolv_path, content, gui=gui)
            if ok:
                return True, "Восстановлен исходный /etc/resolv.conf из резервной копии."
            return False, "Не удалось восстановить /etc/resolv.conf: " + err
        return False, "Сброс на DHCP требует NetworkManager (nmcli) или systemd-resolved (resolvectl)."

    if resolv_path.is_file() and not backup_path.exists():
        try:
            backup_path.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
            backup_path.write_text(resolv_path.read_text(encoding="utf-8", errors="replace"), encoding="utf-8")
        except OSError:
            pass

    body = "# Managed by Smart Zapret Host (" + label + ")\n" + "".join(
        f"nameserver {srv}\n" for srv in servers
    )
    ok, err = _write_system_file(resolv_path, body, gui=gui)
    if ok:
        return True, f"DNS переключён на {label} (/etc/resolv.conf)."
    return False, "Не удалось обновить /etc/resolv.conf: " + err


def _parse_hosts_sections(text):
    """Split hosts text into (before_lines, managed_lines, after_lines, has_block)."""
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


def _extract_pinned_ips(managed_lines):
    """Parse currently pinned IP per pool group from the managed hosts block."""
    host_to_group = {}
    for pool in SMART_HOST_POOLS:
        for host in pool["hosts"]:
            host_to_group[host.lower()] = pool["group"]
    pinned = {}
    for line in managed_lines:
        stripped = line.split("#", 1)[0].strip()
        parts = stripped.split()
        if len(parts) < 2:
            continue
        ip = parts[0]
        for host in parts[1:]:
            grp = host_to_group.get(host.lower())
            if grp and grp not in pinned:
                pinned[grp] = ip
    return pinned


def smart_hosts_status(hosts_path="/etc/hosts"):
    """Inspect managed Smart Hosts block in hosts_path."""
    path = Path(hosts_path)
    try:
        text = path.read_text(encoding="utf-8", errors="replace") if path.is_file() else ""
    except OSError:
        return {"active": False, "count": 0, "total_hosts": 0, "pinned": {}}

    _, managed, _, has_block = _parse_hosts_sections(text)
    managed_count = 0
    for line in managed:
        clean = line.split("#", 1)[0].strip()
        parts = clean.split()
        if len(parts) >= 2:
            managed_count += len(parts) - 1

    total_hosts = 0
    for line in text.splitlines():
        clean = line.split("#", 1)[0].strip()
        parts = clean.split()
        if len(parts) >= 2:
            total_hosts += 1

    pinned = _extract_pinned_ips(managed) if has_block else {}
    return {
        "active": bool(has_block and managed_count > 0),
        "count": managed_count,
        "total_hosts": total_hosts,
        "pinned": pinned,
    }


def _probe_tls_ip(ip, sni, timeout=1.8):
    """Perform a real TLS/SNI handshake + X.509 cert check against ip:443. Returns latency ms or None."""
    ctx = ssl.create_default_context()
    ctx.check_hostname = True
    ctx.verify_mode = ssl.CERT_REQUIRED
    t0 = time.monotonic()
    raw = None
    tls = None
    try:
        raw = socket.create_connection((ip, 443), timeout=timeout)
        raw.settimeout(timeout)
        tls = ctx.wrap_socket(raw, server_hostname=sni)
        tls.do_handshake()
        return int(round((time.monotonic() - t0) * 1000))
    except OSError:
        return None
    finally:
        for sock in (tls, raw):
            if sock is not None:
                try:
                    sock.close()
                except OSError:
                    pass


def _select_best_ips(existing_pinned, probe=True, timeout=1.8):
    """Select the best TLS/SNI-verified IP per pool with stability hysteresis."""
    if not probe:
        return {pool["group"]: (pool["ips"][0], 0) for pool in SMART_HOST_POOLS}

    jobs = []
    for pool in SMART_HOST_POOLS:
        candidates = list(pool["ips"])
        prev = existing_pinned.get(pool["group"])
        if prev and prev not in candidates:
            candidates.insert(0, prev)
        for ip in candidates:
            jobs.append((pool["group"], pool["sni"], ip))

    results = {}
    with ThreadPoolExecutor(max_workers=min(12, max(1, len(jobs)))) as pool_exec:
        future_map = {
            pool_exec.submit(_probe_tls_ip, ip, sni, timeout): (grp, ip)
            for grp, sni, ip in jobs
        }
        for fut, (grp, ip) in future_map.items():
            ms = fut.result()
            if ms is not None:
                results.setdefault(grp, {})[ip] = ms

    selected = {}
    for pool in SMART_HOST_POOLS:
        grp = pool["group"]
        ok_map = results.get(grp, {})
        if not ok_map:
            continue
        best_ip, best_ms = min(ok_map.items(), key=lambda kv: kv[1])
        prev_ip = existing_pinned.get(grp)
        if prev_ip and prev_ip in ok_map:
            prev_ms = ok_map[prev_ip]
            threshold = max(25.0, 0.20 * prev_ms)
            if (prev_ms - best_ms) < threshold:
                best_ip, best_ms = prev_ip, prev_ms
        selected[grp] = (best_ip, best_ms)
    return selected


def _backup_hosts_file(text):
    try:
        backup_dir = core.data_dir() / "backups" / "hosts"
        backup_dir.mkdir(parents=True, exist_ok=True, mode=0o700)
        ts = datetime.now().strftime("%Y%m%d-%H%M%S")
        backup_file = backup_dir / f"hosts.{ts}.bak"
        backup_file.write_text(text, encoding="utf-8")
        # Keep only the 20 most recent backups.
        backups = sorted(backup_dir.glob("hosts.*.bak"))
        for old in backups[:-20]:
            try:
                old.unlink()
            except OSError:
                pass
    except OSError:
        pass


def apply_smart_hosts(gui=False, hosts_path="/etc/hosts", probe=True):
    """Probe TLS/SNI CDN IPs, back up hosts_path, and atomically write the managed Smart Hosts block."""
    path = Path(hosts_path)
    try:
        existing_text = path.read_text(encoding="utf-8", errors="replace") if path.is_file() else ""
    except OSError as exc:
        return False, f"Не удалось прочитать {hosts_path}: {exc}"

    before, managed, after, _ = _parse_hosts_sections(existing_text)
    existing_pinned = _extract_pinned_ips(managed)
    selected = _select_best_ips(existing_pinned, probe=probe)
    if not selected:
        return False, "Не удалось найти доступные IP через TLS/SNI."

    _backup_hosts_file(existing_text)

    block = [HOSTS_BEGIN]
    entries = []
    summary_parts = []
    mapped_count = 0
    for pool in SMART_HOST_POOLS:
        grp = pool["group"]
        if grp not in selected:
            continue
        ip, ms = selected[grp]
        entries.append({
            "group": grp,
            "sni": pool["sni"],
            "ip": ip,
            "hosts": list(pool["hosts"]),
        })
        block.append(f"# {grp} ({pool['sni']})")
        for host in pool["hosts"]:
            block.append(f"{ip} {host}")
            mapped_count += 1
        summary_parts.append(f"{grp}: {ip}" + (f" ({ms} мс)" if probe else ""))
    block.append(HOSTS_END)

    if str(path) == "/etc/hosts" and os.geteuid() != 0 and core.helper_installed():
        code, out, err = core.run_helper(
            "apply-smart-hosts",
            stdin_text=json.dumps({"entries": entries}),
            gui=gui,
            timeout=60,
        )
        if code != 0:
            return False, f"Не удалось записать {hosts_path}: {err or out or f'код {code}'}"
        return True, f"Smart Hosts обновлены ({mapped_count} записей): " + ", ".join(summary_parts)

    kept = list(before) + list(after)
    while kept and kept[-1].strip() == "":
        kept.pop()
    new_lines = kept + ([""] if kept else []) + block
    new_text = "\n".join(new_lines) + "\n"

    ok, err = _write_system_file(path, new_text, gui=gui)
    if not ok:
        return False, f"Не удалось записать {hosts_path}: {err}"
    return True, f"Smart Hosts обновлены ({mapped_count} записей): " + ", ".join(summary_parts)


def remove_smart_hosts(gui=False, hosts_path="/etc/hosts"):
    """Remove the managed Smart Hosts block from hosts_path (with backup)."""
    path = Path(hosts_path)
    try:
        existing_text = path.read_text(encoding="utf-8", errors="replace") if path.is_file() else ""
    except OSError as exc:
        return False, f"Не удалось прочитать {hosts_path}: {exc}"

    before, _, after, has_block = _parse_hosts_sections(existing_text)
    if not has_block:
        return True, "Smart Hosts уже отключены."

    _backup_hosts_file(existing_text)

    if str(path) == "/etc/hosts" and os.geteuid() != 0 and core.helper_installed():
        code, out, err = core.run_helper("remove-smart-hosts", gui=gui, timeout=60)
        if code != 0:
            return False, f"Не удалось обновить {hosts_path}: {err or out or f'код {code}'}"
        return True, "Smart Hosts удалены из hosts."

    kept = list(before) + list(after)
    while kept and kept[-1].strip() == "":
        kept.pop()
    new_text = ("\n".join(kept) + "\n") if kept else ""

    ok, err = _write_system_file(path, new_text, gui=gui)
    if not ok:
        return False, f"Не удалось обновить {hosts_path}: {err}"
    return True, "Smart Hosts удалены из hosts."
