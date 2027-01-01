"""Smart Zapret Host, Linux desktop."""
import queue, subprocess, os
from pathlib import Path
from tkinter import messagebox
import threading
import time
import tkinter as tk
from tkinter import colorchooser
import tkinter.font as tkfont

import core
import session

WHITE = "#f2f4fa"
DIM = "#adb6c6"
PAGES = ("Обзор", "Сеть и hosts", "Журнал", "Настройки")
ICONS = (
    ((0, 7), (8, 0), (16, 7), (16, 16), (10, 16), (10, 10), (6, 10), (6, 16), (0, 16), (0, 7)),
    ((0, 9), (4, 9), (7, 1), (10, 16), (13, 9), (17, 9)),
    ((0, 2), (16, 2), None, (0, 8), (13, 8), None, (0, 14), (8, 14)),
    ((3, 0), (3, 16), None, (9, 0), (9, 16), None, (15, 0), (15, 16),
     None, (1, 5), (5, 5), None, (7, 11), (11, 11), None, (13, 5), (17, 5)),
)


def blend(a, b, amount):
    values = (round(int(a[i:i+2], 16)*(1-amount) + int(b[i:i+2], 16)*amount) for i in (1, 3, 5))
    return "#%02x%02x%02x" % tuple(values)


def ui_scale(value, width, height):
    return max(.7, min(width / 960, height / 570, int(value[:-1]) / 100))


class Panel:
    def __init__(self, root, settings, override=None):
        self.root, self.settings, self.override = root, settings, override
        root.title("Smart Zapret Host  •  Linux")
        root.minsize(672, 399)
        self.size_window()
        self.access = session.Session()
        self.tray_ready = self.hidden = False
        self.tray = None
        self.events = queue.Queue()
        root.protocol("WM_DELETE_WINDOW", self.hide_or_close)
        root.bind("<Control-q>",lambda event:self.close())
        self.canvas = tk.Canvas(root, highlightthickness=0, bg=self.colors()[0], takefocus=True)
        self.canvas.pack(fill="both", expand=True)
        self.family = tkfont.nametofont("TkDefaultFont").actual("family")
        self.output = tk.Text(root, wrap="word", borderwidth=0, padx=14, pady=12,
                              highlightthickness=0, spacing3=4, state="disabled", takefocus=False)
        self.scroll = tk.Scrollbar(root, command=self.output.yview, takefocus=False)
        self.output.configure(yscrollcommand=self.scroll.set)
        self.page, self.focus, self.targets = 0, -1, []
        self.marker, self.motion_timer = 0.0, None
        self.palette, self.timer = self.colors(), None
        self.service = ("—", "—", "unknown", "")
        self.net = ([], [], None)
        self.tg_on = False
        self.os_name = core.metadata()
        self.updated, self.notice, self.busy = "—", "", ""
        self.results = queue.Queue()
        self.canvas.bind("<Configure>", self.draw)
        self.canvas.bind("<Motion>", self.motion)
        self.canvas.bind("<Button-1>", self.click)
        for key in ("<Tab>", "<Shift-Tab>", "<ISO_Left_Tab>", "<Return>", "<space>"):
            root.bind(key, self.key)
        root.bind("<F5>", lambda _: self.refresh(log=self.page == 2))
        root.bind("<Escape>", lambda _: self.navigate(0))
        self.canvas.focus_set()
        self.refresh()
        self.poll()
        self.auto_refresh()
        self.init_tray()
        self.tick()

    def size_window(self):
        scale = int(self.settings["scale"][:-1])/100
        width = min(round(960*scale), max(672, self.root.winfo_screenwidth()-40))
        height = min(round(580*scale), max(399, self.root.winfo_screenheight()-80))
        self.root.geometry("%dx%d" % (width, height))

    def init_tray(self):
        try:
            self.tray = subprocess.Popen(["/usr/bin/python3","-I","-B",str(Path(__file__).with_name("tray.py"))],
                stdin=subprocess.PIPE,stdout=subprocess.PIPE,bufsize=0)
        except OSError:
            return
        def read():
            for line in self.tray.stdout:
                self.events.put(line.strip().decode("ascii","ignore"))
            self.events.put("lost")
        threading.Thread(target=read,daemon=True).start()

    def hide_or_close(self):
        if self.tray_ready:
            self.hidden=True
            self.root.withdraw()
        else:
            self.close()

    def show(self):
        self.hidden=False
        self.root.deiconify()
        self.root.lift()

    def configure_access(self):
        win=tk.Toplevel(self.root)
        win.title("Автозапуск и доступ")
        win.transient(self.root)
        win.grab_set()
        name=self.service[0]
        tk.Label(win,text="Выбрана служба "+name+".service",pady=10).pack()
        tk.Label(win,text="Быстрая настройка отключит автозапуск и заменит старое правило.\n"
            "Все программы вашего активного локального сеанса смогут запускать,\n"
            "останавливать и перезапускать эту службу без пароля.\n"
            "Текущее подключение останется как есть.",padx=18,pady=8).pack()
        def choose(op):
            win.destroy()
            if name==self.service[0] and not self.busy:
                self.refresh(op)
            else:
                messagebox.showinfo("Smart Zapret","Состояние изменилось. Повторите выбор.")
        for op,label in [("setup","Быстрая настройка"),("disable","Отключить автозапуск"),
                         ("enable","Включить автозапуск"),("install","Настроить доступ без пароля"),
                         ("remove","Удалить правило Smart Zapret")]:
            tk.Button(win,text=label,command=lambda x=op:choose(x),
                state="normal" if op=="remove" or (self.service[1]=="systemd" and self.service[2] not in ("unknown","missing")) else "disabled").pack(fill="x",padx=18,pady=4)
        tk.Button(win,text="Отмена",command=win.destroy).pack(pady=10)

    def close(self):
        if hasattr(self,"tune_stop"): self.tune_stop.set()
        if self.tray:
            self.tray.stdin.close()
        self.access.close()
        self.root.destroy()

    def lock(self):
        self.access.close()
        self.notice = "Временный доступ закрыт"
        self.focus = -1
        self.draw()

    def tick(self):
        if not self.busy and self.access.process:
            if not self.access.remaining(self.service[0]):
                self.lock()
            elif self.page == 0:
                self.draw()
        self.root.after(1000, self.tick)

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

    def preferred(self):
        return self.override or self.settings["service"]

    def choose(self, key, value):
        if key == "service":
            if self.busy:
                return
            self.access.close()
            self.override = None
        self.settings[key] = value
        self.notice = ""
        try:
            core.save(self.settings)
        except OSError as exc:
            self.notice = "Не удалось сохранить: " + str(exc)
        if key == "service":
            self.refresh()
            return
        if key == "scale":
            self.size_window()
            self.draw()
            return
        if self.timer:
            self.root.after_cancel(self.timer)
        start, end, t = self.palette, self.colors(), time.monotonic()

        def fade():
            p = min(1.0, (time.monotonic()-t)/0.31)
            self.palette = tuple(blend(a, b, p*p*(3-2*p)) for a, b in zip(start, end))
            self.draw()
            self.timer = self.root.after(16, fade) if p < 1 else None
        fade()

    def navigate(self, page):
        if self.motion_timer is not None:
            self.root.after_cancel(self.motion_timer)
        origin, start = self.marker, time.monotonic()
        def glide():
            t = min(1., (time.monotonic()-start)/.22)
            self.marker = page + (origin-page)*(1-t)**3
            self.canvas.coords("nav_mark", 16*self.s, (104+50*self.marker)*self.s,
                               16*self.s, (123+50*self.marker)*self.s)
            self.motion_timer = self.root.after(16, glide) if t < 1 else None
        self.page, self.focus = page, -1
        self.motion_timer = self.root.after(16, glide)
        self.notice = ""
        self.draw()
        if page == 2:
            self.set_text("Чтение журнала…")
            if not self.busy:
                self.refresh(log=True)

    def refresh(self, action=None, log=False):
        if self.busy:
            return
        self.focus = -1
        self.busy = "Выполняется…" if action else "Обновление…"
        pref, name = self.preferred(), self.service[0]
        self.draw()

        def work():
            try:
                msg = None
                if action == "dns":
                    msg = core.check_dns()[1]
                elif action == "tg_toggle":
                    ok, msg = core.stop_tg_proxy() if core.tg_proxy_running() else core.start_tg_proxy()
                elif action in ("setup","install","remove","enable","disable"):
                    self.access.close()
                    ok,msg=core.access.configure(core,name,action,gui=True)
                elif action == "unlock":
                    ok, msg = self.access.unlock(name)
                elif action and self.access.remaining(name):
                    ok, info = core.change(name, action, gui=True, session=self.access)
                    msg = name + " · " + info
                elif action:
                    ok, info = core.change(name, action, gui=True)
                    msg = name + " · " + info
                service = core.detect(pref)
                journal = core.logs(service[0]) if log else None
                self.results.put((service, core.network(), core.tg_proxy_running(), msg, journal))
            except Exception as exc:
                self.results.put((None, None, None, str(exc), "Ошибка чтения данных"))
        threading.Thread(target=work, daemon=True).start()

    def poll(self):
        while not self.events.empty():
            event=self.events.get_nowait()
            if event=="quit":
                self.close()
                return
            if event in ("ready","lost"):
                self.tray_ready=event=="ready"
                if self.hidden and not self.tray_ready:
                    self.show()
                self.draw()
            elif event=="show":
                self.show()
            elif event in core.ACTIONS:
                self.show()
                self.refresh(event)
        if self.tray_ready and self.tray:
            code=b"B" if self.busy else {"active":b"A","inactive":b"I","failed":b"F"}.get(self.service[2],b"?")
            if code!=getattr(self,"last_code",None):
                try:
                    self.tray.stdin.write(code)
                    self.last_code=code
                except OSError:
                    self.events.put("lost")
        try:
            service, net, tg_on, msg, journal = self.results.get_nowait()
        except queue.Empty:
            pass
        else:
            self.focus = -1
            self.busy = ""
            if service:
                self.service, self.net, self.updated = service, net, core.stamp()
                self.tg_on = bool(tg_on)
                if self.access.process and (service[1] != "systemd" or
                                            service[2] == "missing" or
                                            not self.access.remaining(service[0])):
                    self.access.close()
                    msg = "Временный доступ закрыт"
            if msg:
                self.notice = msg
            if self.page == 2:
                if journal is None:
                    self.refresh(log=True)
                else:
                    self.set_text(journal)
            self.draw()
        self.root.after(80, self.poll)

    def auto_refresh(self):
        if (self.hidden or self.page in (0, 1)) and not self.busy:
            self.refresh()
        self.root.after(10000, self.auto_refresh)

    def set_text(self, value):
        if value == self.output.get("1.0", "end-1c"):
            return
        self.output.config(state="normal")
        self.output.delete("1.0", "end")
        self.output.insert("1.0", value)
        self.output.config(state="disabled")

    def hit(self, event):
        x, y = event.x/self.s, event.y/self.s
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
            self.canvas.create_rectangle((x-2)*self.s, (y-2)*self.s, (x+w+2)*self.s,
                                         (y+h+2)*self.s, outline=self.accent, dash=(3, 2))
        self.targets.append((x, y, x+w, y+h, fn))

    def rect(self, x, y, w, h, color, radius=10):
        r = min(radius, h/2, w/2)
        pts = [x+r,y, x+w-r,y, x+w,y, x+w,y+r, x+w,y+h-r, x+w,y+h,
               x+w-r,y+h, x+r,y+h, x,y+h, x,y+h-r, x,y+r, x,y]
        self.canvas.create_polygon([a*self.s for a in pts], smooth=True, fill=color, outline="")

    def label(self, x, y, value, size=14, color=WHITE, bold=False, anchor="w", limit=None):
        font = (self.family, -round(size*self.s), "bold" if bold else "normal")
        value = " ".join(str(value).split())
        if limit:
            measure = lambda v: self.root.tk.call("font", "measure", font, v)
            value = value[:240]
            if measure(value) > limit*self.s:
                while value and measure(value+"…") > limit*self.s:
                    value = value[:-1]
                value += "…"
        self.canvas.create_text(x*self.s, y*self.s, text=value, anchor=anchor, font=font, fill=color)

    def circle(self, x, y, r, color, outline=""):
        self.canvas.create_oval((x-r)*self.s, (y-r)*self.s, (x+r)*self.s, (y+r)*self.s,
                                fill=color, outline=outline, width=2)

    def line(self, points, color, width=1.5):
        self.canvas.create_line([a*self.s for pt in points for a in pt], fill=color,
                                width=width*self.s, joinstyle="round", capstyle="round")

    def button(self, x, y, w, title, fn, enabled=True, selected=False):
        self.rect(x, y, w, 38, self.accent if selected else self.raised, 8)
        self.label(x+w/2, y+19, title, 13, self.bg if selected else WHITE if enabled else DIM,
                   True, "center", w-12)
        if enabled:
            self.target(x, y, w, 38, fn)

    def draw(self, event=None):
        c = self.canvas
        self.s = ui_scale(self.settings["scale"], c.winfo_width(), c.winfo_height())
        w, h = max(960, c.winfo_width()/self.s), max(570, c.winfo_height()/self.s)
        self.bg, self.card, self.raised, self.accent = self.palette
        self.targets = []
        c.delete("all")
        c.config(bg=self.bg)
        self.rect(0, 0, 210, h, blend(self.bg, "#000000", .18), 0)
        self.rect(209, 0, 1, h, self.raised, 0)
        self.rect(18, 22, 36, 36, self.raised)
        self.line([(28,33),(36,30),(44,33),(43,43),(36,49),(29,43),(28,33)], self.accent, 2)
        self.label(66, 31, "Smart Zapret", 16, WHITE, True)
        self.label(66, 51, "v" + core.VERSION + "  ·  Linux r4", 12, DIM)
        for i, title in enumerate(PAGES):
            y = 93 + 50*i
            color = self.accent if i == self.page else DIM
            if i == self.page:
                self.rect(14, y, 182, 41, blend(self.bg, color, .13))
                c.create_line(16*self.s, (104+50*self.marker)*self.s, 16*self.s,
                              (123+50*self.marker)*self.s, width=3*self.s, fill=color,
                              capstyle="round", tags="nav_mark")
            seg = []
            for point in ICONS[i] + (None,):
                if point:
                    seg.append((29+point[0], y+12+point[1]))
                else:
                    self.line(seg, color)
                    seg = []
            self.label(60, y+20, title, 14, color, i == self.page)
            self.target(14, y, 182, 41, lambda index=i: self.navigate(index))
        if self.tray_ready:
            self.button(24,h-140,160,"В трей",self.hide_or_close)
        self.button(24,h-90,160,"Выход",self.close)
        name, manager, state, detail = self.service
        dot = {"active": "#72e0af", "failed": "#ff9d98"}.get(state, DIM)
        self.circle(27, h-33, 4, dot)
        self.label(41, h-33, core.STATE[state], 12, DIM, limit=157)
        self.label(239, 42, PAGES[self.page], 25, WHITE, True)
        if self.page == 0 and manager == "systemd" and state not in ("missing", "unknown") and session.available():
            left = self.access.remaining(name)
            title = "Закрыть доступ  %02d:%02d" % divmod(left, 60) if left else "Доступ на 15 мин"
            self.button(w-397, 24, 215, title, self.lock if left else lambda: self.refresh("unlock"),
                        not self.busy, bool(left))
        if self.page != 3:
            self.button(w-168, 24, 140, self.busy or "Обновить", lambda: self.refresh(log=self.page == 2), not self.busy)
        self.label(239, h-24, self.notice or "Обновлено в " + self.updated, 13,
                   self.accent if self.notice else DIM, limit=w-266)
        if self.page not in (1, 2):
            self.output.place_forget()
            self.scroll.place_forget()
        if self.page == 0:
            self.dashboard(w, h, name, manager, state, detail, dot)
        elif self.page == 3:
            self.preferences(w)
        else:
            y = 86
            if self.page == 1:
                dev, dns, hosts = self.net
                self.label(239, 104, "DNS  ·  " + (", ".join(dns) or "—"), 15, limit=w-450)
                self.button(w-200, 85, 172, "Тест example.org", lambda: self.refresh("dns"), not self.busy)
                self.button(w-200, 130, 172, "AutoTune V2", lambda: __import__("tune_ui").show(self), not self.busy)
                self.label(239, 150, "/etc/hosts   ·   только чтение", 14, DIM)
                self.set_text("\n".join(hosts) if hosts is not None else "Нет доступа к /etc/hosts")
                y = 173
            self.output.config(bg=self.card, fg=WHITE, selectbackground=self.raised,
                               font=("monospace", -round(14*self.s)))
            self.output.place(x=239*self.s, y=y*self.s, width=(w-267)*self.s-16, height=(h-y-52)*self.s)
            self.scroll.place(x=(w-28)*self.s-16, y=y*self.s, width=16, height=(h-y-52)*self.s)

    def dashboard(self, w, h, name, manager, state, detail, dot):
        on = state == "active"
        self.rect(238, 86, w-266, 176, self.card, 17)
        self.circle(269, 131, 5, dot)
        self.label(285, 130, core.STATE[state], 23, WHITE, True)
        subtitle = name + "   ·   " + manager
        if state == "missing":
            subtitle = "Нужна установленная служба " + ("zapret2 или zapret" if self.preferred()=="auto" else name)
        self.label(264, 166, detail or subtitle, 14, DIM, limit=w-480)
        self.button(264, 200, 155, "Выбрать службу", lambda: self.navigate(3))
        tg_label = "TG Proxy: Вкл" if self.tg_on else "TG Proxy: Выкл"
        self.button(429, 200, 165, tg_label, lambda: self.refresh("tg_toggle"), not self.busy, self.tg_on)
        if on:
            self.button(604, 200, 145, "Перезапустить", lambda: self.refresh("restart"), not self.busy)
        x, y = w-126, 158
        available = state in ("active", "inactive", "failed") and not self.busy
        fill, ink = (self.accent, self.bg) if available else (self.raised, DIM)
        self.circle(x, y, 48, "", self.raised)
        self.circle(x, y, 41, fill)
        self.canvas.create_arc((x-14)*self.s, (y-12)*self.s, (x+14)*self.s, (y+16)*self.s,
                               start=125, extent=290, style="arc", outline=ink, width=3*self.s)
        self.line([(x,y-17),(x,y+1)], ink, 3)
        self.label(x, 227, ("Остановить" if on else "Запустить") if available else self.busy or "Недоступно",
                   13, WHITE if available else DIM, True, "center")
        if available:
            self.target(x-61, y-49, 122, 128, lambda: self.refresh("stop" if on else "start"))
        self.label(239, 298, "Состояние системы", 17, WHITE, True)
        dev, dns, hosts = self.net
        tg_state = "Работает (127.0.0.1:1080)" if self.tg_on else "Выключен"
        for i, (key, value) in enumerate((("Система", self.os_name), ("Интерфейсы", ", ".join(dev)),
                                           ("DNS", ", ".join(dns)), ("Telegram Proxy", tg_state),
                                           ("Записей в hosts", len(hosts) if hosts is not None else "—"))):
            y = 338 + i*38
            self.label(240, y, key, 14, DIM)
            self.label(w-29, y, str(value) or "—", 14, WHITE, False, "e", w-430)
            self.rect(239, y+18, w-267, 1, self.raised, 0)

    def preferences(self, w):
        self.label(w-449, 43, "Масштаб", 14, DIM)
        for i, value in enumerate(core.SCALES):
            self.button(w-345+81*i, 24, 74, value, lambda v=value: self.choose("scale", v),
                        selected=value == self.settings["scale"])
        self.label(239, 102, "Тема окна", 16, WHITE, True)
        width = (w-300)/4
        for i, (key, (base, card, raised)) in enumerate(core.THEMES.items()):
            x, y = 239+i*(width+11), 129
            chosen = key == self.settings["theme"]
            self.rect(x, y, width, 133, self.accent if chosen else self.raised, 12)
            self.rect(x+2, y+2, width-4, 129, base, 11)
            self.rect(x+10, y+12, 31, 78, card, 5)
            for k in range(4):
                self.rect(x+15, y+24+11*k, 20, 4, self.accent if k==0 else raised)
            self.rect(x+47, y+12, width-58, 46, card, 6)
            self.circle(x+width-32, y+35, 10, self.accent)
            for k in range(3):
                self.rect(x+48, y+65+k*10, width-60, 4, raised)
            self.label(x+13, y+110, key, 13, self.accent if chosen else WHITE, True)
            if chosen:
                self.line([(x+width-31,y+110),(x+width-27,y+114),(x+width-20,y+105)], self.accent, 2)
            self.target(x, y, width, 133, lambda value=key: self.choose("theme", value))
        self.label(239, 303, "Акцент   ·   " + self.settings["accent"], 16, WHITE, True)
        for i, (key, color) in enumerate(core.ACCENTS.items()):
            x = 263 + 63*i
            if key == self.settings["accent"]:
                self.circle(x, 357, 23, "", color)
                self.circle(x, 357, 17, color)
                self.line([(x-7,357),(x-2,362),(x+7,352)], self.bg, 2)
            else:
                self.circle(x, 357, 17, color)
            self.target(x-23, 334, 46, 46, lambda value=key: self.choose("accent", value))
        self.button(746, 338, 182, "＋  Свой цвет", self.custom_color,
                    selected=self.settings["accent"].startswith("#"))
        self.label(746, 390, self.accent.upper() + "  ·  на экране", 12, self.accent)
        self.label(239, 427, "Служба Linux и доступ", 16, WHITE, True)
        for i, key in enumerate(("auto",) + core.NAMES):
            self.button(239+153*i, 455, 143, "Авто" if i==0 else key,
                        lambda value=key: self.choose("service", value), not self.busy, self.preferred()==key)
        self.button(698, 455, 230, "Автозапуск и доступ", self.configure_access, not self.busy)
