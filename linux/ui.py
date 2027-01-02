"""Smart Zapret Host, Linux desktop."""
import gc, socket
from tkinter import colorchooser, simpledialog
import re
import queue
import signal
import subprocess
import threading
import time
import tkinter as tk
import tkinter.font as tkfont

import core
import nettools
import profiles
import tray
import updater
import tune_ui

WHITE = "#f2f4fa"
DIM = "#adb6c6"
OK_COLOR = "#72e0af"
ERR_COLOR = "#ff9d98"
TG_PROXY_URL = "tg://socks?server=127.0.0.1&port=1080"
PAGES = ("Обзор", "Сеть и hosts", "Журнал", "Настройки")
ICONS = (
    ((0, 7), (8, 0), (16, 7), (16, 16), (10, 16), (10, 10), (6, 10), (6, 16), (0, 16), (0, 7)),
    ((0, 9), (4, 9), (7, 1), (10, 16), (13, 9), (17, 9)),
    ((0, 2), (16, 2), None, (0, 8), (13, 8), None, (0, 14), (8, 14)),
    ((3, 0), (3, 16), None, (9, 0), (9, 16), None, (15, 0), (15, 16),
     None, (1, 5), (5, 5), None, (7, 11), (11, 11), None, (13, 5), (17, 5)),
)
DEFAULT_PROBES = (
    {"id": "youtube", "name": "YouTube", "ok": None, "ms": 0, "detail": ""},
    {"id": "youtube_video", "name": "YouTube Видео", "ok": None, "ms": 0, "detail": ""},
    {"id": "soundcloud", "name": "SoundCloud", "ok": None, "ms": 0, "detail": ""},
    {"id": "discord", "name": "Discord", "ok": None, "ms": 0, "detail": ""},
    {"id": "telegram", "name": "Telegram", "ok": None, "ms": 0, "detail": ""},
)


def blend(a, b, amount):
    values = (round(int(a[i:i+2], 16)*(1-amount) + int(b[i:i+2], 16)*amount) for i in (1, 3, 5))
    return "#%02x%02x%02x" % tuple(values)


def ui_scale(value, width, height):
    return max(.7, min(width / 960, height / 570, int(value[:-1]) / 100))


def format_uptime(seconds):
    total = max(0, int(seconds))
    hours, rem = divmod(total, 3600)
    minutes, secs = divmod(rem, 60)
    return f"{hours:02d}:{minutes:02d}:{secs:02d}"


class UiQueue(queue.SimpleQueue):
    """Linux Tk file event. Worker threads never access Tk."""
    def __init__(self, sink):
        super().__init__()
        self.sink=sink
    def put(self, item):
        super().put(item)
        try: self.sink.send(b"x")
        except OSError: pass


class Panel:
    def __init__(self, root, settings, override=None, minimized=False):
        self.root, self.settings, self.override = root, settings, override
        if not profiles.get_profile(self.settings.get("profile", "")):
            self.settings["profile"] = profiles.DEFAULT_PROFILE
        root.title("Smart Zapret Host  •  Linux")
        root.minsize(672, 399)
        self.size_window()
        self.window_visible = True
        self._closing = False
        self.read_end,self.write_end = socket.socketpair()
        for sock in (self.read_end,self.write_end): sock.setblocking(False)
        self.tray_events = UiQueue(self.write_end)
        self.tray = tray.TrayController(lambda ev, val: self.tray_events.put((ev, val)))
        self._icon_photo = None
        self._profile_menu = None
        try:
            self._icon_photo = tk.PhotoImage(file=str(self.tray.icon_dir / "smart-zapret-inactive.png"))
            root.iconphoto(True, self._icon_photo)
        except (tk.TclError, OSError):
            pass
        root.protocol("WM_DELETE_WINDOW", self.close)
        self.canvas = tk.Canvas(root, highlightthickness=0, bg=self.colors()[0], takefocus=True)
        self.canvas.pack(fill="both", expand=True)
        self.family = tkfont.nametofont("TkDefaultFont").actual("family")
        self.output = tk.Text(root, wrap="word", borderwidth=0, padx=14, pady=12,
                              highlightthickness=0, spacing3=4, state="disabled", takefocus=False)
        self.scroll = tk.Scrollbar(root, command=self.output.yview, takefocus=False)
        self.output.configure(yscrollcommand=self.scroll.set)
        self.page, self.focus, self.targets = 0, -1, []
        self.palette, self.timer = self.colors(), None
        self.s = 1.0
        self.bg, self.card, self.raised, self.accent = self.palette
        self.service = ("—", "—", "unknown", "")
        self.net = ([], [], None)
        self.profiles = profiles.list_profiles()
        self.dns_servers = nettools.current_dns()
        self.dns_presets = nettools.list_dns_presets()
        self.dns_bench = {}
        self.smart_hosts = nettools.smart_hosts_status()
        self.probes = [dict(p) for p in DEFAULT_PROBES]
        self.tg_on = False
        self.polkit_ok = False
        self.autostart_on = core.autostart_enabled()
        self.svc_autostart_on = False
        self.uptime_base = None
        self.log_raw = ""
        self.log_filter = "all"
        self._user_lists_win = None
        self.pending_update = None
        self.os_name = core.metadata()
        self.updated, self.notice, self.busy = "—", "", ""
        self.results = UiQueue(self.write_end)
        self.progress_queue = UiQueue(self.write_end)
        self.update_events = UiQueue(self.write_end)
        self.canvas.bind("<Configure>", self.draw)
        self.canvas.bind("<Motion>", self.motion)
        self.canvas.bind("<Button-1>", self.click)
        for key in ("<Tab>", "<Shift-Tab>", "<ISO_Left_Tab>", "<Return>", "<space>"):
            root.bind(key, self.key)
        root.bind("<F5>", lambda _: self.refresh(log=self.page == 2))
        root.bind("<Escape>", lambda _: self.navigate(0))
        self.canvas.focus_set()
        self.tray.start()
        for sig in (signal.SIGTERM, signal.SIGINT):
            try:
                signal.signal(sig, lambda *_: self.tray_events.put(("quit_keep", None)))
            except (ValueError, OSError):
                pass
        if minimized and self.tray.available:
            self.hide_to_tray()
        self.refresh()
        self.refresh_id=self.tick_id=None
        root.createfilehandler(self.read_end,tk.READABLE,self.wake)
        root.bind("<Map>",self.visibility,add="+")
        root.bind("<Unmap>",self.visibility,add="+")
        root.bind("<Destroy>",self.release,add="+")
        self.poll()
        self.root.after(1500, self.check_update_startup)
        if self.settings.get("tg_autostart"):
            self.root.after(400, self._autostart_tg_proxy_once)

    def wake(self, *_):
        try: self.read_end.recv(65536)
        except BlockingIOError: pass
        self.poll()

    def release(self,event):
        if event.widget is self.root:
            self.root.deletefilehandler(self.read_end)
            self.read_end.close()
            self.write_end.close()

    def visibility(self,event):
        if event.widget is not self.root: return
        for key in ("refresh_id","tick_id","timer"):
            job=getattr(self,key,None)
            if job: self.root.after_cancel(job)
            setattr(self,key,None)
        self.palette=self.colors()
        if event.type==tk.EventType.Map and not self._closing:
            self.refresh_id=self.root.after(10000,self.auto_refresh)
            self.tick_id=self.root.after(1000,self.tick)
            self.draw()

    def size_window(self):
        scale = int(self.settings["scale"][:-1]) / 100
        width = min(round(960 * scale), max(672, self.root.winfo_screenwidth() - 40))
        height = min(round(580 * scale), max(399, self.root.winfo_screenheight() - 80))
        self.root.geometry("%dx%d" % (width, height))

    def current_profile_id(self):
        pid = self.settings.get("profile") or profiles.DEFAULT_PROFILE
        return pid if profiles.get_profile(pid) else profiles.DEFAULT_PROFILE

    def profile_title(self, pid=None):
        prof = profiles.get_profile(pid or self.current_profile_id())
        return prof["title"] if prof else profiles.DEFAULT_PROFILE

    def sync_tray(self):
        if not self.tray.available:
            return
        name, _mgr, state, _detail = self.service
        pid = self.current_profile_id()
        self.tray.update({
            "version": "v" + core.VERSION,
            "service_name": name,
            "service_state": state,
            "state_label": core.STATE.get(state, "Статус недоступен"),
            "profile_id": pid,
            "profile_title": self.profile_title(pid),
            "profiles": [{"id": p["id"], "title": p["title"]} for p in self.profiles],
            "tg_on": self.tg_on,
            "update_tag": self.pending_update.tag_name if self.pending_update else "",
            "window_visible": self.window_visible,
            "busy": bool(self.busy),
        })

    def hide_to_tray(self):
        if not self.tray.available:
            return
        self.window_visible = False
        self.root.withdraw()
        self.sync_tray()
        gc.collect()

    def restore_from_tray(self):
        self.window_visible = True
        self.root.deiconify()
        try:
            self.root.lift()
            self.root.focus_force()
        except tk.TclError:
            pass
        self.sync_tray()
        self.draw()
        if not self.busy:
            self.refresh(log=self.page == 2)

    def close(self):
        if self.settings.get("close_to_tray", True) and self.tray.available:
            self.hide_to_tray()
            return
        self.quit_app(stop_services=False)

    def quit_app(self, stop_services=False):
        if self._closing:
            return
        self._closing = True
        if hasattr(self, "tune_stop"):
            self.tune_stop.set()
        if not stop_services:
            self._destroy_now()
            return
        self.busy = "Остановка служб…"
        self.sync_tray()
        if self.window_visible:
            self.draw()
        name, _mgr, state, _detail = self.service

        def shutdown_work():
            try:
                if state == "active" and name in core.NAMES:
                    core.change(name, "stop", gui=True)
                if core.tg_proxy_running():
                    core.stop_tg_proxy()
            except Exception:
                pass
            self.tray_events.put(("_destroy", None))

        threading.Thread(target=shutdown_work, daemon=True).start()

    def _destroy_now(self):
        self.tray.stop()
        try:
            self.root.destroy()
        except tk.TclError:
            pass

    def colors(self):
        raw = self.settings["accent"]
        ink = core.ACCENTS.get(raw, raw)
        while sum(int(ink[i:i+2],16)*w for i,w in ((1,.213),(3,.715),(5,.072))) < 162:
            ink = blend(ink, "#ffffff", .12)
        return core.THEMES[self.settings["theme"]] + (ink,)

    def custom_color(self):
        raw = self.settings["accent"]
        _, color = colorchooser.askcolor(color=core.ACCENTS.get(raw, raw),
                                        title="Свой цвет", parent=self.root)
        if color:
            self.choose("accent", color.upper())

    def hex_color(self):
        value = simpledialog.askstring("Свой цвет", "#RRGGBB", parent=self.root, initialvalue=self.colors()[-1])
        if value and re.fullmatch("#[0-9A-Fa-f]{6}", value):
            self.choose("accent",value.upper())

    def choose(self, key, value):
        self.settings[key] = value
        self.notice = ""
        try:
            core.save(self.settings)
        except OSError as exc:
            self.notice = "Не удалось сохранить: " + str(exc)
        if key in ("close_to_tray", "tg_autostart"):
            if self.window_visible:
                self.draw()
            return
        if key == "scale":
            self.size_window()
            if self.window_visible:
                self.draw()
            return
        if self.timer:
            self.root.after_cancel(self.timer)
        self.timer = None
        if self.settings["reduce_motion"] or not self.window_visible:
            self.palette = self.colors()
            if self.window_visible: self.draw()
            return
        start, end, t = self.palette, self.colors(), time.monotonic()

        def fade():
            p = min(1.0, (time.monotonic() - t) / 0.20)
            self.palette = tuple(blend(a, b, p * p * (3 - 2 * p)) for a, b in zip(start, end))
            self.draw()
            self.timer = self.root.after(16, fade) if p < 1 else None
        fade()

    def _autostart_tg_proxy_once(self):
        def work():
            try:
                if not core.tg_proxy_running():
                    ok, _msg = core.start_tg_proxy()
                    if ok:
                        self.progress_queue.put("TG Proxy запущен автоматически")
                        self.tray_events.put(("_tg_started", True))
            except Exception:
                pass
        threading.Thread(target=work, daemon=True).start()

    def open_tg_proxy(self):
        try:
            subprocess.Popen(
                ["xdg-open", TG_PROXY_URL],
                stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL,
                start_new_session=True,
            )
            self.notice = "Открытие Telegram Proxy…"
        except OSError as exc:
            self.notice = "Не удалось открыть ссылку TG: " + str(exc)
        if self.window_visible:
            self.draw()

    def copy_tg_proxy_link(self):
        try:
            self.root.clipboard_clear()
            self.root.clipboard_append(TG_PROXY_URL)
            self.root.update_idletasks()
            self.notice = "Ссылка TG Proxy скопирована"
        except tk.TclError as exc:
            self.notice = "Не удалось скопировать: " + str(exc)
        if self.window_visible:
            self.draw()

    def open_user_lists_dialog(self):
        if self._user_lists_win is not None:
            try:
                if self._user_lists_win.winfo_exists():
                    self._user_lists_win.lift()
                    self._user_lists_win.focus_force()
                    return
            except tk.TclError:
                self._user_lists_win = None

        bg, card, raised, accent = self.palette
        win = tk.Toplevel(self.root)
        self._user_lists_win = win
        win.title("Свои домены  ·  Smart Zapret")
        win.configure(bg=bg)
        win.geometry("760x480")
        win.minsize(560, 380)
        win.transient(self.root)

        def close_win(_event=None):
            self._user_lists_win = None
            try:
                win.destroy()
            except tk.TclError:
                pass

        win.protocol("WM_DELETE_WINDOW", close_win)
        win.bind("<Escape>", close_win)

        header = tk.Frame(win, bg=bg, padx=16, pady=12)
        header.pack(fill="x")
        tk.Label(
            header,
            text="Свои домены",
            bg=bg,
            fg=WHITE,
            font=(self.family, 15, "bold"),
            anchor="w",
        ).pack(fill="x")
        tk.Label(
            header,
            text="По одному домену на строку (например, example.com). Строки с # игнорируются.",
            bg=bg,
            fg=DIM,
            font=(self.family, 10),
            anchor="w",
        ).pack(fill="x", pady=(3, 0))

        body = tk.Frame(win, bg=bg, padx=16, pady=4)
        body.pack(fill="both", expand=True)
        body.columnconfigure(0, weight=1, uniform="lists")
        body.columnconfigure(1, weight=1, uniform="lists")
        body.rowconfigure(0, weight=1)

        lists = core.load_user_lists()

        def make_editor(col, title_text, initial_text):
            pane = tk.Frame(body, bg=bg)
            pane.grid(row=0, column=col, sticky="nsew", padx=(0, 8) if col == 0 else (8, 0))
            tk.Label(
                pane,
                text=title_text,
                bg=bg,
                fg=WHITE,
                font=(self.family, 10, "bold"),
                anchor="w",
            ).pack(fill="x", pady=(0, 6))
            box = tk.Frame(pane, bg=raised, bd=0, highlightthickness=1, highlightbackground=raised)
            box.pack(fill="both", expand=True)
            txt = tk.Text(
                box,
                bg=card,
                fg=WHITE,
                insertbackground=WHITE,
                selectbackground=accent,
                selectforeground=bg,
                borderwidth=0,
                highlightthickness=0,
                padx=10,
                pady=8,
                wrap="none",
                undo=True,
                font=("monospace", 11),
            )
            sb = tk.Scrollbar(box, command=txt.yview)
            txt.configure(yscrollcommand=sb.set)
            sb.pack(side="right", fill="y")
            txt.pack(side="left", fill="both", expand=True)
            if initial_text:
                txt.insert("1.0", initial_text)
            return txt

        general_txt = make_editor(
            0,
            f"Обходить ({core.USER_GENERAL_LIST})",
            lists.get(core.USER_GENERAL_LIST, ""),
        )
        exclude_txt = make_editor(
            1,
            f"Исключить ({core.USER_EXCLUDE_LIST})",
            lists.get(core.USER_EXCLUDE_LIST, ""),
        )

        footer = tk.Frame(win, bg=bg, padx=16, pady=12)
        footer.pack(fill="x")
        status_lbl = tk.Label(footer, text="", bg=bg, fg=ERR_COLOR, font=(self.family, 10), anchor="w")
        status_lbl.pack(side="left", fill="x", expand=True)

        def save_action(apply_now=False):
            g_val = general_txt.get("1.0", "end-1c")
            e_val = exclude_txt.get("1.0", "end-1c")
            try:
                core.save_user_lists(g_val, e_val)
            except OSError as exc:
                status_lbl.config(text="Ошибка сохранения: " + str(exc))
                return
            close_win()
            if apply_now and not self.busy:
                self.refresh("profile_apply")
            else:
                self.notice = "Свои домены сохранены"
                if self.window_visible:
                    self.draw()

        btn_opts = {
            "relief": "flat",
            "bd": 0,
            "padx": 14,
            "pady": 7,
            "cursor": "hand2",
            "font": (self.family, 10, "bold"),
            "highlightthickness": 0,
        }
        tk.Button(
            footer,
            text="Сохранить и применить",
            bg=accent,
            fg=bg,
            activebackground=accent,
            activeforeground=bg,
            command=lambda: save_action(apply_now=True),
            **btn_opts,
        ).pack(side="right", padx=(8, 0))
        tk.Button(
            footer,
            text="Сохранить",
            bg=raised,
            fg=WHITE,
            activebackground=card,
            activeforeground=WHITE,
            command=lambda: save_action(apply_now=False),
            **btn_opts,
        ).pack(side="right", padx=(8, 0))
        tk.Button(
            footer,
            text="Закрыть",
            bg=card,
            fg=DIM,
            activebackground=raised,
            activeforeground=WHITE,
            command=close_win,
            **btn_opts,
        ).pack(side="right")

    def filtered_log(self):
        if self.log_filter == "all":
            return self.log_raw
        lines = self.log_raw.splitlines()
        if self.log_filter == "error":
            keys = ("error", "err", "fail", "fatal", "crit", "traceback", "ошибк", "denied", "refused", "exception")
        else:
            keys = ("warn", "warning", "предупреж", "deprecated", "timeout", "retry", "notice")
        matched = [line for line in lines if any(k in line.lower() for k in keys)]
        if not matched and self.log_raw.strip():
            return "Нет записей по выбранному фильтру."
        return "\n".join(matched)

    def set_log_filter(self, mode):
        self.log_filter = mode
        self.set_text(self.filtered_log())
        if self.window_visible:
            self.draw()

    def copy_log(self):
        text = self.filtered_log() if self.log_raw else self.output.get("1.0", "end-1c")
        try:
            self.root.clipboard_clear()
            self.root.clipboard_append(text)
            self.root.update_idletasks()
            self.notice = "Журнал скопирован"
        except tk.TclError as exc:
            self.notice = "Не удалось скопировать: " + str(exc)
        if self.window_visible:
            self.draw()

    def tick(self):
        if self.page == 0 and self.window_visible and not self.busy and self.uptime_base is not None and not self._closing:
            self.draw()
        if not self._closing:
            self.tick_id=self.root.after(1000, self.tick)

    def toggle_autostart(self):
        if self.busy:
            return
        ok, msg = core.set_autostart(not self.autostart_on)
        self.autostart_on = core.autostart_enabled()
        self.notice = msg
        if self.window_visible:
            self.draw()

    def select_profile(self, profile_id):
        if self.busy or not profiles.get_profile(profile_id):
            return
        self.settings["profile"] = profile_id
        try:
            core.save(self.settings)
        except OSError as exc:
            self.notice = "Не удалось сохранить профиль: " + str(exc)
        self.sync_tray()
        self.refresh("apply_profile", arg=profile_id)

    def open_profile_menu(self, lx, ly):
        if self.busy:
            return
        if self._profile_menu is not None:
            try:
                self._profile_menu.destroy()
            except tk.TclError:
                pass
        menu = tk.Menu(
            self.root,
            tearoff=0,
            bg=self.card,
            fg=WHITE,
            activebackground=self.accent,
            activeforeground=self.bg,
            activeborderwidth=0,
            bd=1,
            relief="flat",
            font=(self.family, -max(11, round(13 * self.s))),
        )
        cur = self.current_profile_id()
        for p in self.profiles:
            pid = p["id"]
            prefix = "✓ " if pid == cur else "   "
            menu.add_command(
                label=prefix + p["title"],
                command=lambda target=pid: self.select_profile(target),
            )
        self._profile_menu = menu
        sx = self.canvas.winfo_rootx() + round(lx * self.s)
        sy = self.canvas.winfo_rooty() + round(ly * self.s)
        try:
            menu.tk_popup(sx, sy)
        finally:
            try:
                menu.grab_release()
            except tk.TclError:
                pass

    def open_diagnostics(self):
        self.navigate(1)
        if not self.busy:
            self.refresh("probe")

    def navigate(self, page):
        self.page, self.focus = page, -1
        self.notice = ""
        self.draw()
        if page == 2:
            self.set_text("Чтение журнала…")
            if not self.busy:
                self.refresh(log=True)

    def check_update_startup(self):
        def work():
            rel = updater.check_update_quiet()
            if rel:
                self.update_events.put(rel)
        threading.Thread(target=work, daemon=True).start()

    def refresh(self, action=None, log=False, arg=None):
        if getattr(self, "tune_busy", False):
            self.notice = "Сначала остановите AutoTune V2"
            self.draw()
            return
        if self.busy:
            return
        self.focus = -1
        busy_labels = {
            "apply_profile": "Применение…",
            "profile_apply": "Применение…",
            "auto_profile": "Подбор…",
            "probe": "Проверка…",
            "dns_bench": "Замер DNS…",
            "dns_apply": "Смена DNS…",
            "smart_hosts_apply": "Smart Hosts…",
            "smart_hosts_remove": "Сброс Hosts…",
            "service_autostart_toggle": "Автозапуск…",
        }
        self.busy = busy_labels.get(action, "Выполняется…" if action else "Обновление…")
        name = self.service[0]
        pending = self.pending_update
        target_profile = arg or self.current_profile_id()
        svc_auto_prev = self.svc_autostart_on
        self.sync_tray()
        if self.window_visible:
            self.draw()

        def work():
            try:
                msg = None
                found_update = False
                new_release = None
                restart_needed = False
                best_profile = None
                probe_res = None
                dns_bench_res = None
                svc_name = name if name in core.NAMES else "zapret2"

                if action in ("apply_profile", "profile_apply"):
                    self.progress_queue.put("Применение профиля " + self.profile_title(target_profile) + "…")
                    _ok, msg = profiles.apply_profile(target_profile, service_name=svc_name, gui=True, restart=True)
                elif action == "auto_profile":
                    self.progress_queue.put("Автоподбор профиля…")
                    ok, best_id, msg = profiles.auto_select_profile(
                        service_name=svc_name,
                        gui=True,
                        progress=lambda text: self.progress_queue.put(text),
                    )
                    if ok and best_id:
                        best_profile = best_id
                elif action == "probe":
                    self.progress_queue.put("Проверка доступности сервисов…")
                    probe_res = profiles.run_service_probes()
                    ok_cnt = sum(1 for item in probe_res if item.get("ok"))
                    msg = f"Диагностика: доступно {ok_cnt} из {len(probe_res)}"
                elif action == "dns_bench":
                    self.progress_queue.put("Замер скорости DNS…")
                    dns_bench_res = nettools.benchmark_dns()
                    valid = [item for item in dns_bench_res if item.get("ok") and item.get("ms") is not None]
                    if valid:
                        fastest = min(valid, key=lambda item: item["ms"])
                        msg = f"Самый быстрый DNS: {fastest['name']} ({fastest['ms']} мс)"
                    else:
                        msg = "Не удалось замерить DNS-серверы"
                elif action == "dns_apply":
                    self.progress_queue.put("Применение DNS…")
                    _ok, msg = nettools.apply_dns(arg, gui=True)
                elif action == "smart_hosts_apply":
                    self.progress_queue.put("Проверка TLS/SNI и обновление Smart Hosts…")
                    _ok, msg = nettools.apply_smart_hosts(gui=True)
                elif action == "smart_hosts_remove":
                    self.progress_queue.put("Сброс Smart Hosts…")
                    _ok, msg = nettools.remove_smart_hosts(gui=True)
                elif action == "tg_toggle":
                    _ok, msg = core.stop_tg_proxy() if core.tg_proxy_running() else core.start_tg_proxy()
                elif action == "polkit_toggle":
                    _ok, msg = (
                        core.remove_polkit_rule(gui=True)
                        if core.polkit_rule_installed()
                        else core.install_polkit_rule(gui=True)
                    )
                elif action == "service_autostart_toggle":
                    _ok, msg = core.set_service_autostart(svc_name, not svc_auto_prev, gui=True)
                elif action == "update_check":
                    self.progress_queue.put("Проверка обновлений…")
                    found_update = True
                    new_release = updater.get_latest_release()
                    if new_release:
                        msg = "Доступно обновление: " + new_release.tag_name
                    else:
                        msg = "Установлена последняя версия (v" + core.VERSION + ")"
                elif action == "update_install":
                    rel = pending or updater.get_latest_release()
                    if not rel:
                        msg = "Установлена последняя версия (v" + core.VERSION + ")"
                    else:
                        updater.download_and_apply_update(
                            rel,
                            gui=True,
                            progress=lambda text: self.progress_queue.put(text),
                        )
                        msg = "Обновление " + rel.tag_name + " установлено. Перезапуск…"
                        restart_needed = True
                elif action in core.ACTIONS:
                    _ok, info = core.change(name, action, gui=True)
                    msg = name + " · " + info

                service = core.detect("auto")
                svc_query = service[0] if service[0] in core.NAMES else "zapret2"
                uptime = core.service_uptime_seconds(service[0]) if service[2] == "active" and service[0] in core.NAMES else None
                svc_autostart_on = core.service_autostart_enabled(svc_query)
                journal = core.logs(service[0]) if log else None
                self.results.put({
                    "service": service,
                    "uptime": uptime,
                    "net": core.network(),
                    "dns_servers": nettools.current_dns(),
                    "smart_hosts": nettools.smart_hosts_status(),
                    "tg_on": core.tg_proxy_running(),
                    "polkit_ok": core.polkit_rule_installed(),
                    "autostart_on": core.autostart_enabled(),
                    "svc_autostart_on": svc_autostart_on,
                    "msg": msg,
                    "journal": journal,
                    "found_update": found_update,
                    "new_release": new_release,
                    "restart_needed": restart_needed,
                    "best_profile": best_profile,
                    "probes": probe_res,
                    "dns_bench": dns_bench_res,
                })
            except Exception as exc:
                self.results.put({"error": str(exc)})

        threading.Thread(target=work, daemon=True).start()

    def poll(self):
        redraw = False
        while True:
            try:
                ev, val = self.tray_events.get_nowait()
            except queue.Empty:
                break
            if ev == "_destroy":
                self._destroy_now()
                return
            if ev == "_tg_started":
                self.tg_on = True
                self.sync_tray()
                redraw = True
            elif ev == "restore":
                self.restore_from_tray()
            elif ev == "hide":
                self.hide_to_tray()
            elif ev == "toggle_window":
                if self.window_visible:
                    self.hide_to_tray()
                else:
                    self.restore_from_tray()
            elif ev == "profile" and isinstance(val, str):
                self.select_profile(val)
            elif ev == "action" and val in ("start", "stop", "restart", "tg_toggle", "update_install", "smart_hosts_apply"):
                if val == "update_install" and not self.window_visible:
                    self.restore_from_tray()
                self.refresh(val)
            elif ev == "quit_keep":
                self.quit_app(stop_services=False)
                return
            elif ev == "quit_stop_all":
                self.quit_app(stop_services=True)
        while True:
            try:
                rel = self.update_events.get_nowait()
            except queue.Empty:
                break
            self.pending_update = rel
            if not self.notice:
                self.notice = "Доступно обновление: " + rel.tag_name
            self.sync_tray()
            redraw = True
        while True:
            try:
                step = self.progress_queue.get_nowait()
            except queue.Empty:
                break
            self.notice = step
            redraw = True
        try:
            res = self.results.get_nowait()
        except queue.Empty:
            if redraw and self.window_visible:
                self.draw()
        else:
            self.focus = -1
            self.busy = ""
            if "error" in res:
                self.notice = res["error"]
            else:
                if res.get("found_update"):
                    self.pending_update = res.get("new_release")
                if res.get("best_profile") and profiles.get_profile(res["best_profile"]):
                    self.settings["profile"] = res["best_profile"]
                    try:
                        core.save(self.settings)
                    except OSError:
                        pass
                if res.get("probes") is not None:
                    self.probes = res["probes"]
                if res.get("dns_bench") is not None:
                    self.dns_bench = {item["id"]: item for item in res["dns_bench"]}
                if res.get("service"):
                    self.service = res["service"]
                    uptime = res.get("uptime")
                    if self.service[2] == "active" and uptime is not None:
                        self.uptime_base = (int(uptime), time.monotonic())
                    else:
                        self.uptime_base = None
                    self.net = res["net"]
                    self.dns_servers = res["dns_servers"]
                    self.smart_hosts = res["smart_hosts"]
                    self.tg_on = bool(res["tg_on"])
                    self.polkit_ok = bool(res["polkit_ok"])
                    self.autostart_on = bool(res["autostart_on"])
                    self.svc_autostart_on = bool(res.get("svc_autostart_on", False))
                    self.updated = core.stamp()
                if res.get("msg"):
                    self.notice = res["msg"]
                self.sync_tray()
                if res.get("restart_needed"):
                    if self.window_visible:
                        self.draw()
                    self.root.after(250, self._finish_update_restart)
                    return
                if self.page == 2 and self.window_visible:
                    if res.get("journal") is None:
                        self.refresh(log=True)
                    else:
                        self.log_raw = res["journal"]
                        self.set_text(self.filtered_log())
            if self.window_visible:
                self.draw()
        if not self.results.empty(): self.root.after_idle(self.poll)

    def _finish_update_restart(self):
        self.tray.stop()
        try:
            updater.restart_gui()
        except OSError:
            pass
        try:
            self.root.destroy()
        except tk.TclError:
            pass

    def auto_refresh(self):
        if (self.page in (0, 1) and self.window_visible) and not self.busy and not self._closing:
            self.refresh()
        self.refresh_id=self.root.after(10000, self.auto_refresh)

    def set_text(self, value):
        if value == self.output.get("1.0", "end-1c"):
            return
        self.output.config(state="normal")
        self.output.delete("1.0", "end")
        self.output.insert("1.0", value)
        self.output.config(state="disabled")

    def hit(self, event):
        x, y = event.x / self.s, event.y / self.s
        return next((i for i, (l, t, r, b, fn) in enumerate(self.targets)
                     if l <= x <= r and t <= y <= b), -1)

    def motion(self, event):
        self.canvas.config(cursor="hand2" if self.hit(event) >= 0 else "")

    def click(self, event):
        self.canvas.focus_set()
        self.focus = -1
        i = self.hit(event)
        if i >= 0:
            self.targets[i][-1]()

    def key(self, event):
        if not self.targets:
            return
        if event.keysym in ("Return", "space"):
            if 0 <= self.focus < len(self.targets):
                self.targets[self.focus][-1]()
        else:
            reverse = event.state & 1 or event.keysym == "ISO_Left_Tab"
            self.focus = (self.focus + (-1 if reverse else 1)) % len(self.targets)
            self.draw()
        return "break"

    def target(self, x, y, w, h, fn):
        if len(self.targets) == self.focus:
            self.canvas.create_rectangle((x - 2) * self.s, (y - 2) * self.s, (x + w + 2) * self.s,
                                         (y + h + 2) * self.s, outline=self.accent, dash=(3, 2))
        self.targets.append((x, y, x + w, y + h, fn))

    def rect(self, x, y, w, h, color, radius=10):
        r = min(radius, h / 2, w / 2)
        pts = [x+r, y, x+w-r, y, x+w, y, x+w, y+r, x+w, y+h-r, x+w, y+h,
               x+w-r, y+h, x+r, y+h, x, y+h, x, y+h-r, x, y+r, x, y]
        self.canvas.create_polygon([a * self.s for a in pts], smooth=True, fill=color, outline="")

    def label(self, x, y, value, size=14, color=WHITE, bold=False, anchor="w", limit=None):
        font = (self.family, -round(size * self.s), "bold" if bold else "normal")
        value = " ".join(str(value).split())
        if limit:
            measure = lambda v: self.root.tk.call("font", "measure", font, v)
            value = value[:240]
            if measure(value) > limit * self.s:
                while value and measure(value + "…") > limit * self.s:
                    value = value[:-1]
                value += "…"
        self.canvas.create_text(x * self.s, y * self.s, text=value, anchor=anchor, font=font, fill=color)

    def circle(self, x, y, r, color, outline=""):
        self.canvas.create_oval((x - r) * self.s, (y - r) * self.s, (x + r) * self.s, (y + r) * self.s,
                                fill=color, outline=outline, width=2)

    def line(self, points, color, width=1.5):
        self.canvas.create_line([a * self.s for pt in points for a in pt], fill=color,
                                width=width * self.s, joinstyle="round", capstyle="round")

    def button(self, x, y, w, title, fn, enabled=True, selected=False, h=38, size=13):
        self.rect(x, y, w, h, self.accent if selected else self.raised, 8)
        self.label(x + w / 2, y + h / 2, title, size, self.bg if selected else WHITE if enabled else DIM,
                   True, "center", w - 12)
        if enabled:
            self.target(x, y, w, h, fn)

    def draw(self, event=None):
        c = self.canvas
        self.s = ui_scale(self.settings["scale"], c.winfo_width(), c.winfo_height())
        w, h = max(960, c.winfo_width() / self.s), max(570, c.winfo_height() / self.s)
        self.bg, self.card, self.raised, self.accent = self.palette
        self.targets = []
        c.delete("all")
        c.config(bg=self.bg)
        self.rect(0, 0, 210, h, blend(self.bg, "#000000", .18), 0)
        self.rect(209, 0, 1, h, self.raised, 0)
        self.rect(18, 22, 36, 36, self.raised)
        self.line([(28, 33), (36, 30), (44, 33), (43, 43), (36, 49), (29, 43), (28, 33)], self.accent, 2)
        self.label(66, 31, "Smart Zapret", 16, WHITE, True)
        self.label(66, 51, "v" + core.VERSION + "  ·  Linux", 12, DIM)
        for i, title in enumerate(PAGES):
            y = 93 + 50 * i
            color = self.accent if i == self.page else DIM
            if i == self.page:
                self.rect(14, y, 182, 41, blend(self.bg, color, .13))
                self.rect(14, y + 11, 3, 19, color)
            seg = []
            for point in ICONS[i] + (None,):
                if point:
                    seg.append((29 + point[0], y + 12 + point[1]))
                else:
                    self.line(seg, color)
                    seg = []
            self.label(60, y + 20, title, 14, color, i == self.page)
            self.target(14, y, 182, 41, lambda index=i: self.navigate(index))
        self.button(14, 310, 182, "AutoTune V2", lambda: tune_ui.show(self), not self.busy)
        if self.pending_update:
            self.button(14, h - 92, 182, "Обновить до " + self.pending_update.tag_name,
                        lambda: self.refresh("update_install"), not self.busy, True)
        name, manager, state, detail = self.service
        dot = {"active": OK_COLOR, "failed": ERR_COLOR}.get(state, DIM)
        self.circle(27, h - 33, 4, dot)
        self.label(41, h - 33, core.STATE[state], 12, DIM, limit=157)
        self.label(239, 42, PAGES[self.page], 25, WHITE, True)
        if self.page != 3:
            self.button(w - 168, 24, 140, self.busy or "Обновить",
                        lambda: self.refresh(log=self.page == 2), not self.busy)
        self.label(239, h - 24, self.notice or "Обновлено в " + self.updated, 13,
                   self.accent if self.notice else DIM, limit=w - 266)
        if self.page != 2:
            self.output.place_forget()
            self.scroll.place_forget()
        if self.page == 0:
            self.dashboard(w, h, name, manager, state, detail, dot)
        elif self.page == 1:
            self.network_page(w, h)
        elif self.page == 3:
            self.preferences(w)
        else:
            # Page 2: Log filter pills + Copy button
            self.button(239, 82, 72, "Все", lambda: self.set_log_filter("all"),
                        True, self.log_filter == "all", h=30, size=12)
            self.button(319, 82, 96, "Ошибки", lambda: self.set_log_filter("error"),
                        True, self.log_filter == "error", h=30, size=12)
            self.button(423, 82, 150, "Предупреждения", lambda: self.set_log_filter("warn"),
                        True, self.log_filter == "warn", h=30, size=12)
            self.button(w - 178, 82, 150, "Копировать лог", self.copy_log,
                        True, False, h=30, size=12)
            y = 122
            self.output.config(bg=self.card, fg=WHITE, selectbackground=self.raised,
                               font=("monospace", -round(14 * self.s)))
            self.output.place(x=239 * self.s, y=y * self.s, width=(w - 267) * self.s - 16, height=(h - y - 52) * self.s)
            self.scroll.place(x=(w - 28) * self.s - 16, y=y * self.s, width=16, height=(h - y - 52) * self.s)

    def dashboard(self, w, h, name, manager, state, detail, dot):
        on = state == "active"
        self.rect(238, 86, w - 266, 194, self.card, 17)
        self.circle(269, 124, 5, dot)
        status_title = core.STATE[state]
        if on and self.uptime_base is not None:
            base_sec, base_ts = self.uptime_base
            elapsed = base_sec + int(time.monotonic() - base_ts)
            status_title = f"{status_title}  ·  {format_uptime(elapsed)}"
        self.label(285, 123, status_title, 23, WHITE, True, limit=w - 490)
        subtitle = name + "   ·   " + manager
        if state == "missing":
            subtitle = "Нужна установленная служба zapret2 или zapret"
        self.label(264, 152, detail or subtitle, 13, DIM, limit=w - 480)

        # Row 2: Profile dropdown + Auto-pick
        prof_w = max(220, w - 620)
        self.button(
            264, 176, prof_w,
            "Профиль: " + self.profile_title() + "  ▾",
            lambda x=264, y=214: self.open_profile_menu(x, y),
            not self.busy,
        )
        self.button(
            264 + prof_w + 10, 176, 140,
            "Автоподбор",
            lambda: self.refresh("auto_profile"),
            not self.busy,
        )

        # Row 3: Quick actions
        tg_label = "TG Proxy: Вкл" if self.tg_on else "TG Proxy: Выкл"
        self.button(264, 224, 165, tg_label, lambda: self.refresh("tg_toggle"), not self.busy, self.tg_on)
        if on:
            self.button(439, 224, 155, "Перезапустить", lambda: self.refresh("restart"), not self.busy)
            self.button(604, 224, 150, "Диагностика", self.open_diagnostics, not self.busy)
        else:
            self.button(439, 224, 155, "Диагностика", self.open_diagnostics, not self.busy)

        # Power orb
        x, y = w - 126, 166
        available = state in ("active", "inactive", "failed") and not self.busy
        fill, ink = (self.accent, self.bg) if available else (self.raised, DIM)
        self.circle(x, y, 48, "", self.raised)
        self.circle(x, y, 41, fill)
        self.canvas.create_arc((x - 14) * self.s, (y - 12) * self.s, (x + 14) * self.s, (y + 16) * self.s,
                               start=125, extent=290, style="arc", outline=ink, width=3 * self.s)
        self.line([(x, y - 17), (x, y + 1)], ink, 3)
        self.label(x, 235, ("Остановить" if on else "Запустить") if available else self.busy or "Недоступно",
                   13, WHITE if available else DIM, True, "center")
        if available:
            self.target(x - 61, y - 49, 122, 128, lambda: self.refresh("stop" if on else "start"))

        # System State table
        self.label(239, 302, "Состояние системы", 17, WHITE, True)
        sh = self.smart_hosts or {}
        sh_state = f"Активен ({sh.get('count', 0)} записей)" if sh.get("active") else "Выключен"
        tg_state = "Работает (127.0.0.1:1080)" if self.tg_on else "Выключен"
        rows = (
            ("Профиль", self.profile_title()),
            ("Система", self.os_name),
            ("DNS", ", ".join(self.dns_servers) or "—"),
            ("Smart Hosts", sh_state),
            ("Telegram Proxy", tg_state),
        )
        for i, (key, value) in enumerate(rows):
            ry = 338 + i * 36
            self.label(240, ry, key, 14, DIM)
            if key == "Telegram Proxy":
                self.label(w - 257, ry, str(value) or "—", 14, WHITE, False, "e", w - 630)
                self.button(w - 245, ry - 13, 108, "Открыть в TG", self.open_tg_proxy, True, False, h=26, size=11)
                self.button(w - 129, ry - 13, 100, "Ссылка TG", self.copy_tg_proxy_link, True, False, h=26, size=11)
            else:
                self.label(w - 29, ry, str(value) or "—", 14, WHITE, False, "e", w - 430)
            self.rect(239, ry + 17, w - 267, 1, self.raised, 0)

    def network_page(self, w, h):
        card_w = w - 266
        inner_w = card_w - 40
        col_w = (inner_w - 20) / 3

        # --- Card 1: Service Diagnostics ---
        self.rect(238, 86, card_w, 136, self.card, 14)
        self.label(258, 108, "Диагностика сервисов", 15, WHITE, True)
        tested = any(item.get("ok") is not None for item in self.probes)
        if tested:
            ok_cnt = sum(1 for item in self.probes if item.get("ok"))
            badge_col = OK_COLOR if ok_cnt == len(self.probes) else (self.accent if ok_cnt > 0 else ERR_COLOR)
            self.label(445, 108, f"Доступно: {ok_cnt}/{len(self.probes)}", 13, badge_col, True)
        self.button(w - 216, 92, 172, "Проверить сервисы", lambda: self.refresh("probe"),
                    not self.busy, h=32, size=12)

        for idx, item in enumerate(self.probes[:6]):
            row, col = divmod(idx, 3)
            cx = 258 + col * (col_w + 10)
            cy = 136 + row * 38
            ok = item.get("ok")
            dot_col = OK_COLOR if ok is True else (ERR_COLOR if ok is False else DIM)
            self.rect(cx, cy, col_w, 30, self.raised, 7)
            self.circle(cx + 12, cy + 15, 4, dot_col)
            self.label(cx + 22, cy + 15, item.get("name", ""), 12, WHITE, False, "w", col_w - 102)
            if ok is True:
                status_txt = f"OK {item.get('ms', 0)} мс"
            elif ok is False:
                status_txt = "Ошибка"
            else:
                status_txt = "—"
            self.label(cx + col_w - 10, cy + 15, status_txt, 11, dot_col, True, "e")

        # --- Card 2: DNS Manager ---
        self.rect(238, 234, card_w, 158, self.card, 14)
        dns_label = ", ".join(self.dns_servers) if self.dns_servers else "системный"
        self.label(258, 256, "DNS  ·  " + dns_label, 15, WHITE, True, limit=card_w - 190)
        self.button(w - 184, 240, 140, "Тест DNS", lambda: self.refresh("dns_bench"),
                    not self.busy, h=32, size=12)

        for idx, preset in enumerate(self.dns_presets[:6]):
            row, col = divmod(idx, 3)
            px = 258 + col * (col_w + 10)
            py = 284 + row * 50
            pid = preset["id"]
            servers = preset.get("servers") or []
            is_active = bool(servers) and bool(self.dns_servers) and self.dns_servers[0] == servers[0]
            self.rect(px, py, col_w, 42, self.accent if is_active else self.raised, 8)
            title_col = self.bg if is_active else (WHITE if not self.busy else DIM)
            sub_col = blend(self.bg, "#000000", 0.15) if is_active else DIM
            self.label(px + 11, py + 14, preset["name"], 13, title_col, True, "w", col_w - 74)
            sub_txt = servers[0] if servers else "сброс на DHCP"
            self.label(px + 11, py + 31, sub_txt, 11, sub_col, False, "w", col_w - 74)
            bench = self.dns_bench.get(pid)
            if bench is not None:
                if bench.get("ok") and bench.get("ms") is not None:
                    b_txt = f"{bench['ms']} мс"
                    b_col = self.bg if is_active else OK_COLOR
                else:
                    b_txt = "таймаут"
                    b_col = self.bg if is_active else ERR_COLOR
                self.label(px + col_w - 10, py + 21, b_txt, 11, b_col, True, "e")
            if not self.busy:
                self.target(px, py, col_w, 42, lambda target=pid: self.refresh("dns_apply", arg=target))

        # --- Card 3: Smart Hosts & User Lists ---
        self.rect(238, 404, card_w, 118, self.card, 14)
        sh = self.smart_hosts or {}
        sh_active = bool(sh.get("active"))
        self.label(258, 426, "Smart Hosts (TLS/SNI)", 15, WHITE, True)
        sh_pill = f"● Активен ({sh.get('count', 0)} записей)" if sh_active else "○ Выключен"
        self.label(w - 48, 426, sh_pill, 13, OK_COLOR if sh_active else DIM, True, "e")
        pinned = sh.get("pinned") or {}
        if sh_active and pinned:
            sub_hosts = "  ·  ".join(f"{k}: {v}" for k, v in pinned.items())
        else:
            sub_hosts = "Ускоряет YouTube, Discord и GitHub CDN через проверенные TLS/SNI IP"
        self.label(258, 452, sub_hosts, 12, DIM, limit=inner_w)
        self.button(258, 472, 220, "Применить Smart Hosts",
                    lambda: self.refresh("smart_hosts_apply"), not self.busy, h=36, size=13)
        self.button(488, 472, 200, "Сбросить Smart Hosts",
                    lambda: self.refresh("smart_hosts_remove"), not self.busy and sh_active, h=36, size=13)
        self.button(w - 208, 472, 160, "Свои домены",
                    self.open_user_lists_dialog, not self.busy, h=36, size=13)

    def preferences(self, w):
        self.label(w - 449, 43, "Масштаб", 14, DIM)
        for i, value in enumerate(core.SCALES):
            self.button(w - 345 + 81 * i, 24, 74, value, lambda v=value: self.choose("scale", v),
                        selected=value == self.settings["scale"])
        self.label(239, 82, "Тема окна", 16, WHITE, True)
        width = (w - 340) / 7
        for i, (key, (base, card, raised)) in enumerate(core.THEMES.items()):
            x, y = 239 + i * (width + 11), 100
            chosen = key == self.settings["theme"]
            self.rect(x, y, width, 116, self.accent if chosen else self.raised, 12)
            self.rect(x + 2, y + 2, width - 4, 112, base, 11)
            self.rect(x + 10, y + 10, 31, 68, card, 5)
            for k in range(4):
                self.rect(x + 15, y + 20 + 10 * k, 20, 4, self.accent if k == 0 else raised)
            self.rect(x + 47, y + 10, width - 58, 40, card, 6)
            self.circle(x + width - 32, y + 30, 9, self.accent)
            for k in range(3):
                self.rect(x + 48, y + 56 + k * 9, width - 60, 4, raised)
            self.label(x + 5, y + 96, key, 11, self.accent if chosen else WHITE, True)
            if chosen:
                self.line([(x + width - 31, y + 73), (x + width - 27, y + 77), (x + width - 20, y + 68)], self.accent, 2)
            self.target(x, y, width, 116, lambda value=key: self.choose("theme", value))
        self.label(239, 236, "Акцент   ·   " + self.settings["accent"], 16, WHITE, True)
        for i, (key, color) in enumerate(core.ACCENTS.items()):
            x = 263 + 63 * i
            if key == self.settings["accent"]:
                self.circle(x, 274, 23, "", color)
                self.circle(x, 274, 17, color)
                self.line([(x - 7, 274), (x - 2, 279), (x + 7, 269)], self.bg, 2)
            else:
                self.circle(x, 274, 17, color)
            self.target(x - 23, 251, 46, 46, lambda value=key: self.choose("accent", value))

        self.button(w-185,253,73,"RGB",self.custom_color)
        self.button(w-104,253,75,"HEX",self.hex_color)
        reduced=self.settings.get("reduce_motion",False)
        self.button(w-265,219,235,"Уменьшить анимации",lambda:self.choose("reduce_motion",not reduced),True,reduced,h=30)
        # System & Access toggles (5 independent controls in a 3+2 grid)
        self.label(239, 318, "Система и доступ", 16, WHITE, True)
        btn_w = (w - 267 - 20) / 3
        pk_label = "Без пароля (polkit): Вкл" if self.polkit_ok else "Без пароля (polkit)"
        self.button(239, 336, btn_w, pk_label,
                    lambda: self.refresh("polkit_toggle"), not self.busy, self.polkit_ok, h=36, size=12)
        auto_label = "Автозапуск панели: Вкл" if self.autostart_on else "Автозапуск панели: Выкл"
        self.button(239 + btn_w + 10, 336, btn_w, auto_label,
                    self.toggle_autostart, not self.busy, self.autostart_on, h=36, size=12)
        svc_name = self.service[0] if self.service[0] in core.NAMES else "zapret2"
        svc_auto_label = f"Автозапуск {svc_name}: Вкл" if self.svc_autostart_on else f"Автозапуск {svc_name}: Выкл"
        self.button(239 + 2 * (btn_w + 10), 336, btn_w, svc_auto_label,
                    lambda: self.refresh("service_autostart_toggle"), not self.busy, self.svc_autostart_on, h=36, size=12)

        tg_auto = bool(self.settings.get("tg_autostart", False))
        tg_auto_label = "Автозапуск TG Proxy: Вкл" if tg_auto else "Автозапуск TG Proxy: Выкл"
        self.button(239, 382, btn_w, tg_auto_label,
                    lambda: self.choose("tg_autostart", not tg_auto), True, tg_auto, h=36, size=12)
        tray_on = bool(self.settings.get("close_to_tray", True))
        tray_label = "В трей при закрытии: Вкл" if tray_on else "В трей при закрытии: Выкл"
        self.button(239 + btn_w + 10, 382, btn_w, tray_label,
                    lambda: self.choose("close_to_tray", not tray_on), True, tray_on, h=36, size=12)

        # Updates row
        upd_title = "Обновления   ·   v" + core.VERSION
        if self.pending_update:
            upd_title += "  →  " + self.pending_update.tag_name
        self.label(239, 446, upd_title, 16, WHITE, True)
        self.button(239, 466, 224, "Проверить обновления",
                    lambda: self.refresh("update_check"), not self.busy)
        if self.pending_update:
            self.button(473, 466, 224, "Установить " + self.pending_update.tag_name,
                        lambda: self.refresh("update_install"), not self.busy, True)
