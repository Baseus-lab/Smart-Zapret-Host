"""Linux system tray controller using an isolated helper process.

Supports (in priority order):
  1. GTK3 + AyatanaAppIndicator3 / AppIndicator3 (Wayland SNI + X11)
  2. PyQt6 / PyQt5 / PySide6 QSystemTrayIcon (KDE / Wayland SNI + X11)
  3. GTK3 Gtk.StatusIcon (classic X11 trays)
  4. pystray + Pillow (fallback)

Running the tray toolkit in its own process avoids event-loop conflicts
with Tkinter and guarantees the main GUI never crashes if no tray is present.
"""
import json
import os
from pathlib import Path
import struct
import subprocess
import sys
import threading
import zlib

import core

ICON_COLORS = {
    "active": "#72e0af",
    "failed": "#ff9d98",
    "inactive": "#8a94a6",
    "unknown": "#8a94a6",
    "missing": "#8a94a6",
}


def _hex_to_rgb(color):
    c = (color or "#8a94a6").lstrip("#")
    if len(c) != 6:
        return (138, 148, 166)
    return int(c[0:2], 16), int(c[2:4], 16), int(c[4:6], 16)


def _shield_svg(color, update_dot=False):
    dot = '<circle cx="52" cy="14" r="9" fill="#89deef" stroke="#101113" stroke-width="3"/>' if update_dot else ""
    return (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64" width="64" height="64">'
        '<rect x="4" y="4" width="56" height="56" rx="14" fill="#191b1e" stroke="#292c32" stroke-width="2"/>'
        f'<path d="M32 14 L48 20 L46 39 C45 45 39 50 32 53 C25 50 19 45 18 39 L16 20 Z" '
        f'fill="{color}" fill-opacity="0.22" stroke="{color}" stroke-width="3.5" stroke-linejoin="round"/>'
        f'<circle cx="32" cy="33" r="5" fill="{color}"/>'
        f"{dot}"
        "</svg>"
    )


def _write_png_shield(path, color, update_dot=False, size=48):
    """Generate a crisp RGBA PNG shield icon using only stdlib zlib (zero PIL dependency)."""
    r_c, g_c, b_c = _hex_to_rgb(color)
    bg = (25, 27, 30, 255)
    border = (41, 44, 50, 255)
    fill = (r_c, g_c, b_c, 255)
    inner = (
        int(bg[0] * 0.72 + r_c * 0.28),
        int(bg[1] * 0.72 + g_c * 0.28),
        int(bg[2] * 0.72 + b_c * 0.28),
        255,
    )
    dot_col = (137, 222, 239, 255)

    rows = []
    half = size / 2.0
    for y in range(size):
        row = bytearray([0])  # filter type 0
        ny = y / float(size)
        for x in range(size):
            nx = x / float(size)
            # Rounded square background
            dx = max(abs(x - half + 0.5) - (size * 0.36), 0.0)
            dy = max(abs(y - half + 0.5) - (size * 0.36), 0.0)
            dist = (dx * dx + dy * dy) ** 0.5
            rad = size * 0.12
            if dist > rad:
                px = (0, 0, 0, 0)
            else:
                px = border if dist > rad - 1.5 else bg
                # Shield shape in normalized [0..1] coords
                sx = abs(nx - 0.5)
                if 0.20 <= ny <= 0.82:
                    if ny < 0.30:
                        max_x = 0.26 * ((ny - 0.20) / 0.10 * 0.25 + 0.75)
                    elif ny < 0.60:
                        max_x = 0.26 - (ny - 0.30) * 0.12
                    else:
                        t = (ny - 0.60) / 0.22
                        max_x = max(0.0, 0.224 * (1.0 - t * t))
                    if sx <= max_x:
                        edge = (max_x - sx) < 0.055 or ny < 0.245 or (ny > 0.77 and sx <= max_x)
                        px = fill if edge else inner
                # Center status dot
                cd = ((nx - 0.5) ** 2 + (ny - 0.51) ** 2) ** 0.5
                if cd <= 0.085:
                    px = fill
                # Update notification dot in top-right
                if update_dot:
                    ud = ((nx - 0.78) ** 2 + (ny - 0.22) ** 2) ** 0.5
                    if ud <= 0.13:
                        px = dot_col if ud <= 0.10 else (16, 17, 19, 255)
            row.extend(px)
        rows.append(bytes(row))

    raw = b"".join(rows)

    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)

    ihdr = struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0)
    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b"")
    Path(path).write_bytes(png)


def ensure_icons(icon_dir=None):
    """Create SVG and PNG tray icons for all states and return the icon directory."""
    target = Path(icon_dir) if icon_dir else (core.data_dir() / "icons")
    target.mkdir(parents=True, exist_ok=True, mode=0o755)
    for key, color in (("active", "#72e0af"), ("inactive", "#8a94a6"), ("failed", "#ff9d98")):
        for suffix, has_dot in (("", False), ("-upd", True)):
            name = f"smart-zapret-{key}{suffix}"
            svg_path = target / (name + ".svg")
            png_path = target / (name + ".png")
            if not svg_path.is_file():
                svg_path.write_text(_shield_svg(color, has_dot), encoding="utf-8")
            if not png_path.is_file():
                _write_png_shield(png_path, color, has_dot)
    return target


def icon_name_for(state, has_update=False):
    key = "active" if state == "active" else ("failed" if state == "failed" else "inactive")
    return f"smart-zapret-{key}" + ("-upd" if has_update else "")


_HELPER_SCRIPT = r'''
import json
import os
import sys
import threading

ICON_DIR = sys.argv[1]


def emit(event, value=None):
    msg = {"event": event}
    if value is not None:
        msg["value"] = value
    try:
        sys.stdout.write(json.dumps(msg, ensure_ascii=False) + "\n")
        sys.stdout.flush()
    except OSError:
        pass


def icon_png(state):
    st = state.get("service_state", "unknown")
    key = "active" if st == "active" else ("failed" if st == "failed" else "inactive")
    suf = "-upd" if state.get("update_tag") else ""
    return os.path.join(ICON_DIR, f"smart-zapret-{key}{suf}.png")


def icon_theme_name(state):
    st = state.get("service_state", "unknown")
    key = "active" if st == "active" else ("failed" if st == "failed" else "inactive")
    suf = "-upd" if state.get("update_tag") else ""
    return f"smart-zapret-{key}{suf}"


def tooltip_text(state):
    prof = state.get("profile_title") or state.get("service_name", "zapret2")
    st_label = state.get("state_label", "Статус недоступен")
    tg = "Вкл" if state.get("tg_on") else "Выкл"
    ver = state.get("version", "")
    line = f"Smart Zapret Host {ver} — {st_label} ({prof}) | TG Proxy: {tg}"
    if state.get("update_tag"):
        line += f" | Доступно {state['update_tag']}"
    return line


def run_gtk_backend():
    import gi
    gi.require_version("Gtk", "3.0")
    from gi.repository import GLib, Gtk

    indicator_mod = None
    backend_name = None
    for mod_name in ("AyatanaAppIndicator3", "AppIndicator3"):
        try:
            gi.require_version(mod_name, "0.1")
            indicator_mod = __import__("gi.repository." + mod_name, fromlist=[mod_name])
            backend_name = mod_name
            break
        except (ValueError, ImportError):
            continue

    state = {
        "version": "",
        "service_name": "zapret2",
        "service_state": "unknown",
        "state_label": "Обновление…",
        "profile_id": "flowseal-general",
        "profile_title": "Flowseal General",
        "profiles": [],
        "tg_on": False,
        "update_tag": "",
        "window_visible": True,
        "busy": False,
    }

    indicator = None
    status_icon = None

    def build_menu():
        menu = Gtk.Menu()
        busy = bool(state.get("busy"))
        visible = bool(state.get("window_visible", True))
        svc = state.get("service_name", "zapret2")
        st = state.get("service_state", "unknown")
        prof_title = state.get("profile_title") or svc
        is_active = st == "active"
        can_control = st in ("active", "inactive", "failed") and not busy

        item_open = Gtk.MenuItem(label="Свернуть в трей" if visible else "Открыть Smart-Zapret")
        item_open.connect("activate", lambda *_: emit("hide" if visible else "restore"))
        menu.append(item_open)
        menu.append(Gtk.SeparatorMenuItem())

        status_text = (
            f"● Активен: {prof_title}"
            if is_active
            else f"○ {state.get('state_label', 'Остановлена')} ({svc})"
        )
        item_status = Gtk.MenuItem(label=status_text)
        item_status.set_sensitive(False)
        menu.append(item_status)

        if is_active:
            item_stop = Gtk.MenuItem(label=f"Остановить {svc}")
            item_stop.set_sensitive(can_control)
            item_stop.connect("activate", lambda *_: emit("action", "stop"))
            menu.append(item_stop)

            item_restart = Gtk.MenuItem(label=f"Перезапустить {svc}")
            item_restart.set_sensitive(can_control)
            item_restart.connect("activate", lambda *_: emit("action", "restart"))
            menu.append(item_restart)
        else:
            item_start = Gtk.MenuItem(label=f"Запустить {svc}")
            item_start.set_sensitive(can_control)
            item_start.connect("activate", lambda *_: emit("action", "start"))
            menu.append(item_start)

        sub_item = Gtk.MenuItem(label="Переключить профиль")
        sub_menu = Gtk.Menu()
        active_pid = state.get("profile_id", "")
        prof_list = state.get("profiles") or []
        for item in prof_list:
            pid = item.get("id", "")
            title = item.get("title", pid)
            lbl = ("✓ " if pid == active_pid else "   ") + title
            si = Gtk.MenuItem(label=lbl)
            si.set_sensitive(not busy)
            si.connect("activate", lambda _w, k=pid: emit("profile", k))
            sub_menu.append(si)
        if not prof_list:
            empty_item = Gtk.MenuItem(label="Нет профилей")
            empty_item.set_sensitive(False)
            sub_menu.append(empty_item)
        sub_item.set_submenu(sub_menu)
        menu.append(sub_item)

        menu.append(Gtk.SeparatorMenuItem())

        item_hosts = Gtk.MenuItem(label="Обновить Smart Hosts")
        item_hosts.set_sensitive(not busy)
        item_hosts.connect("activate", lambda *_: emit("action", "smart_hosts_apply"))
        menu.append(item_hosts)

        tg_lbl = "Остановить TG Proxy" if state.get("tg_on") else "Запустить TG Proxy"
        item_tg = Gtk.MenuItem(label=tg_lbl)
        item_tg.set_sensitive(not busy)
        item_tg.connect("activate", lambda *_: emit("action", "tg_toggle"))
        menu.append(item_tg)

        if state.get("update_tag"):
            item_upd = Gtk.MenuItem(label=f"Обновить до {state['update_tag']}")
            item_upd.set_sensitive(not busy)
            item_upd.connect("activate", lambda *_: emit("action", "update_install"))
            menu.append(item_upd)

        menu.append(Gtk.SeparatorMenuItem())

        item_quit_keep = Gtk.MenuItem(label="Выход (оставить службу)")
        item_quit_keep.connect("activate", lambda *_: emit("quit_keep"))
        menu.append(item_quit_keep)

        item_quit_stop = Gtk.MenuItem(label="Выход и остановить всё")
        item_quit_stop.connect("activate", lambda *_: emit("quit_stop_all"))
        menu.append(item_quit_stop)

        menu.show_all()
        return menu

    def apply_state():
        menu = build_menu()
        if indicator is not None:
            try:
                indicator.set_icon_full(icon_theme_name(state), tooltip_text(state))
            except Exception:
                indicator.set_icon(icon_theme_name(state))
            indicator.set_menu(menu)
        elif status_icon is not None:
            status_icon.set_from_file(icon_png(state))
            status_icon.set_tooltip_text(tooltip_text(state))
            status_icon._menu = menu
        return False

    if indicator_mod is not None:
        indicator = indicator_mod.Indicator.new(
            "smart-zapret-host",
            icon_theme_name(state),
            indicator_mod.IndicatorCategory.APPLICATION_STATUS,
        )
        indicator.set_icon_theme_path(ICON_DIR)
        indicator.set_status(indicator_mod.IndicatorStatus.ACTIVE)
        apply_state()
    else:
        backend_name = "GtkStatusIcon"
        status_icon = Gtk.StatusIcon.new_from_file(icon_png(state))
        status_icon.set_visible(True)
        status_icon.connect("activate", lambda *_: emit("toggle_window"))

        def on_popup(icon, button, activate_time):
            menu = getattr(icon, "_menu", None) or build_menu()
            menu.popup(None, None, Gtk.StatusIcon.position_menu, icon, button, activate_time)

        status_icon.connect("popup-menu", on_popup)
        apply_state()

    def reader():
        for raw in sys.stdin:
            raw = raw.strip()
            if not raw:
                continue
            try:
                msg = json.loads(raw)
            except ValueError:
                continue
            cmd = msg.get("cmd")
            if cmd == "quit":
                GLib.idle_add(Gtk.main_quit)
                return
            if cmd == "state" and isinstance(msg.get("data"), dict):
                state.update(msg["data"])
                GLib.idle_add(apply_state)
        GLib.idle_add(Gtk.main_quit)

    threading.Thread(target=reader, daemon=True).start()
    emit("ready", backend_name)
    Gtk.main()


def run_qt_backend():
    qt_name = None
    for mod in ("PyQt6", "PyQt5", "PySide6"):
        try:
            QtCore = __import__(mod + ".QtCore", fromlist=["QtCore"])
            QtGui = __import__(mod + ".QtGui", fromlist=["QtGui"])
            QtWidgets = __import__(mod + ".QtWidgets", fromlist=["QtWidgets"])
            qt_name = mod
            break
        except ImportError:
            continue
    if qt_name is None:
        raise ImportError("No Qt binding")

    app = QtWidgets.QApplication(sys.argv[:1])
    app.setQuitOnLastWindowClosed(False)
    if not QtWidgets.QSystemTrayIcon.isSystemTrayAvailable():
        raise RuntimeError("System tray unavailable in Qt")

    state = {
        "version": "",
        "service_name": "zapret2",
        "service_state": "unknown",
        "state_label": "Обновление…",
        "profile_id": "flowseal-general",
        "profile_title": "Flowseal General",
        "profiles": [],
        "tg_on": False,
        "update_tag": "",
        "window_visible": True,
        "busy": False,
    }

    tray = QtWidgets.QSystemTrayIcon(QtGui.QIcon(icon_png(state)))
    menu = QtWidgets.QMenu()
    tray.setContextMenu(menu)

    def rebuild():
        menu.clear()
        busy = bool(state.get("busy"))
        visible = bool(state.get("window_visible", True))
        svc = state.get("service_name", "zapret2")
        st = state.get("service_state", "unknown")
        prof_title = state.get("profile_title") or svc
        is_active = st == "active"
        can_control = st in ("active", "inactive", "failed") and not busy

        act_open = menu.addAction("Свернуть в трей" if visible else "Открыть Smart-Zapret")
        act_open.triggered.connect(lambda *_: emit("hide" if visible else "restore"))
        menu.addSeparator()

        st_act = menu.addAction(
            f"● Активен: {prof_title}"
            if is_active
            else f"○ {state.get('state_label', 'Остановлена')} ({svc})"
        )
        st_act.setEnabled(False)

        if is_active:
            a_stop = menu.addAction(f"Остановить {svc}")
            a_stop.setEnabled(can_control)
            a_stop.triggered.connect(lambda *_: emit("action", "stop"))
            a_rst = menu.addAction(f"Перезапустить {svc}")
            a_rst.setEnabled(can_control)
            a_rst.triggered.connect(lambda *_: emit("action", "restart"))
        else:
            a_start = menu.addAction(f"Запустить {svc}")
            a_start.setEnabled(can_control)
            a_start.triggered.connect(lambda *_: emit("action", "start"))

        sub = menu.addMenu("Переключить профиль")
        active_pid = state.get("profile_id", "")
        prof_list = state.get("profiles") or []
        for item in prof_list:
            pid = item.get("id", "")
            title = item.get("title", pid)
            a = sub.addAction(("✓ " if pid == active_pid else "   ") + title)
            a.setEnabled(not busy)
            a.triggered.connect(lambda _=False, k=pid: emit("profile", k))
        if not prof_list:
            empty_a = sub.addAction("Нет профилей")
            empty_a.setEnabled(False)

        menu.addSeparator()
        a_hosts = menu.addAction("Обновить Smart Hosts")
        a_hosts.setEnabled(not busy)
        a_hosts.triggered.connect(lambda *_: emit("action", "smart_hosts_apply"))

        a_tg = menu.addAction("Остановить TG Proxy" if state.get("tg_on") else "Запустить TG Proxy")
        a_tg.setEnabled(not busy)
        a_tg.triggered.connect(lambda *_: emit("action", "tg_toggle"))

        if state.get("update_tag"):
            a_upd = menu.addAction(f"Обновить до {state['update_tag']}")
            a_upd.setEnabled(not busy)
            a_upd.triggered.connect(lambda *_: emit("action", "update_install"))

        menu.addSeparator()
        a_qk = menu.addAction("Выход (оставить службу)")
        a_qk.triggered.connect(lambda *_: emit("quit_keep"))
        a_qs = menu.addAction("Выход и остановить всё")
        a_qs.triggered.connect(lambda *_: emit("quit_stop_all"))

        tray.setIcon(QtGui.QIcon(icon_png(state)))
        tray.setToolTip(tooltip_text(state))

    def on_activated(reason):
        trigger = getattr(QtWidgets.QSystemTrayIcon, "Trigger", None)
        if trigger is None:
            trigger = QtWidgets.QSystemTrayIcon.ActivationReason.Trigger
        if reason == trigger:
            emit("toggle_window")

    tray.activated.connect(on_activated)
    rebuild()
    tray.show()

    pending = []
    lock = threading.Lock()
    stop_flag = [False]

    def reader():
        for raw in sys.stdin:
            raw = raw.strip()
            if not raw:
                continue
            try:
                msg = json.loads(raw)
            except ValueError:
                continue
            with lock:
                if msg.get("cmd") == "quit":
                    break
                if msg.get("cmd") == "state" and isinstance(msg.get("data"), dict):
                    pending.append(msg["data"])
            wake.changed.emit()
        with lock:
            stop_flag[0] = True
        wake.changed.emit()

    class Wake(QtCore.QObject):
        changed = (getattr(QtCore,"pyqtSignal",None) or QtCore.Signal)()
        def deliver(self):
            poll()
    wake=Wake()

    def poll():
        with lock:
            if stop_flag[0]:
                tray.hide()
                app.quit()
                return
            items = list(pending)
            pending.clear()
        if items:
            for item in items:
                state.update(item)
            rebuild()

    wake.changed.connect(wake.deliver)
    threading.Thread(target=reader, daemon=True).start()
    emit("ready", qt_name)
    exec_fn = getattr(app, "exec", None) or getattr(app, "exec_")
    exec_fn()


def main():
    errors = []
    for runner in (run_gtk_backend, run_qt_backend):
        try:
            runner()
            return 0
        except Exception as exc:
            errors.append(f"{runner.__name__}: {exc}")
    emit("unavailable", "; ".join(errors))
    return 1


if __name__ == "__main__":
    sys.exit(main())
'''


class TrayController:
    """Manages the isolated tray subprocess and delivers tray events to a callback."""

    def __init__(self, on_event, icon_dir=None, helper_cmd=None):
        self.on_event = on_event
        self.icon_dir = ensure_icons(icon_dir)
        self._helper_cmd = helper_cmd
        self._proc = None
        self._lock = threading.Lock()
        self.available = False
        self.backend = ""
        self.reason = ""
        self._ready_event = threading.Event()

    def start(self, timeout=2.0):
        cmd = self._helper_cmd or [sys.executable, "-B", "-c", _HELPER_SCRIPT, str(self.icon_dir)]
        try:
            self._proc = subprocess.Popen(
                cmd,
                stdin=subprocess.PIPE,
                stdout=subprocess.PIPE,
                stderr=subprocess.DEVNULL,
                text=True,
                encoding="utf-8",
                bufsize=1,
                close_fds=True,
            )
        except OSError as exc:
            self.reason = str(exc)
            return False

        threading.Thread(target=self._read_loop, daemon=True).start()
        self._ready_event.wait(timeout=timeout)
        return self.available

    def _read_loop(self):
        proc = self._proc
        if not proc or not proc.stdout:
            self._ready_event.set()
            return
        try:
            for line in proc.stdout:
                line = line.strip()
                if not line:
                    continue
                try:
                    msg = json.loads(line)
                except ValueError:
                    continue
                ev = msg.get("event")
                val = msg.get("value")
                if ev == "ready":
                    self.available = True
                    self.backend = str(val or "")
                    self._ready_event.set()
                elif ev == "unavailable":
                    self.available = False
                    self.reason = str(val or "")
                    self._ready_event.set()
                elif ev:
                    self.on_event(ev, val)
        finally:
            self.available = False
            self._ready_event.set()

    def update(self, data):
        with self._lock:
            proc = self._proc
            if not proc or proc.poll() is not None or not self.available:
                return False
            try:
                proc.stdin.write(json.dumps({"cmd": "state", "data": data}, ensure_ascii=False) + "\n")
                proc.stdin.flush()
                return True
            except OSError:
                self.available = False
                return False

    def stop(self):
        with self._lock:
            proc, self._proc = self._proc, None
            self.available = False
        if not proc:
            return
        try:
            if proc.stdin:
                proc.stdin.write(json.dumps({"cmd": "quit"}) + "\n")
                proc.stdin.flush()
                proc.stdin.close()
        except OSError:
            pass
        try:
            proc.wait(timeout=1.5)
        except subprocess.TimeoutExpired:
            try:
                proc.terminate()
                proc.wait(timeout=0.5)
            except (OSError, subprocess.TimeoutExpired):
                try:
                    proc.kill()
                except OSError:
                    pass
