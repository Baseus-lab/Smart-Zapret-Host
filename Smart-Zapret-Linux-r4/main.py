import argparse
import os
import sys

if sys.version_info < (3, 8):
    sys.exit("Требуется Python 3.8 или новее")

import core


def main():
    parser = argparse.ArgumentParser(description="Smart Zapret Host для Linux")
    parser.add_argument("--version", action="version", version="Smart Zapret Host " + core.VERSION + " Linux r4")
    parser.add_argument("--service", choices=("auto",) + core.NAMES, help="служба для этого запуска")
    parser.add_argument("command", nargs="?", choices=(
        "autotune", "socks", "gui", "status", "doctor", "dns", "logs",
        "tg-start", "tg-stop", "tg-status", "install-polkit", "remove-polkit", "setup", "disable-autostart", "enable-autostart"
    ) + core.ACTIONS)
    parser.add_argument("--mode",choices=("fast","standard","deep"),default="fast")
    args = parser.parse_args()
    settings = core.load()
    selected = args.service or settings["service"]
    cmd = args.command
    if cmd is None:
        cmd = "gui" if os.environ.get("DISPLAY") or os.environ.get("WAYLAND_DISPLAY") else "status"
        if cmd == "status":
            print("Нет графического дисплея. Список команд: ./smart-zapret-host --help")
    if cmd in ("autotune","socks"):
        import threading, tune, signal
        stop=threading.Event()
        signal.signal(signal.SIGTERM,lambda *_:stop.set())
        try:
            if cmd=="autotune":tune.tune(args.mode,stop,print)
            else:tune.serve(stop,print)
        except KeyboardInterrupt:return 130
        except Exception as e:print(e,file=sys.stderr);return 1
        return 0
    if cmd == "gui":
        try:
            import tkinter as tk
            import ui
        except ImportError:
            print("Для окна нужен Tk (python3-tk, python3-tkinter или tk). Доступны команды --help.", file=sys.stderr)
            return 2
        try:
            root = tk.Tk()
        except tk.TclError as exc:
            print("Не удалось открыть окно. Проверьте X11 или XWayland:", exc, file=sys.stderr)
            return 2
        ui.Panel(root, settings, args.service)
        root.mainloop()
        return 0
    if cmd == "dns":
        ok, message = core.check_dns()
        print(message)
        return int(not ok)
    if cmd == "tg-start":
        ok, message = core.start_tg_proxy()
        print(message)
        return int(not ok)
    if cmd == "tg-stop":
        ok, message = core.stop_tg_proxy()
        print(message)
        return int(not ok)
    if cmd == "tg-status":
        running = core.tg_proxy_running()
        print("TG WS Proxy: " + ("работает (127.0.0.1:1080)" if running else "выключен"))
        return 0 if running else 3
    operations={"install-polkit":"install","remove-polkit":"remove","setup":"setup",
                "disable-autostart":"disable","enable-autostart":"enable"}
    if cmd in operations:
        name = core.detect(selected)[0]
        ok,message=core.access.configure(core,name,operations[cmd])
        print(message)
        return int(not ok)
    name, manager, state, detail = core.detect(selected)
    if cmd in core.ACTIONS:
        ok, message = core.change(name, cmd)
        print(name + ": " + message)
        return int(not ok)
    if cmd == "logs":
        print(core.logs(name))
        return 0
    print("{} · {} · {}".format("zapret2 / zapret" if selected == "auto" and state == "missing" else name,
                                manager, core.STATE[state]))
    if detail:
        print(detail)
    if cmd == "doctor":
        devices, servers, records = core.network()
        print(core.metadata())
        if manager=="systemd" and state!="missing":
            print(core.run([core.binary("systemctl"), "show",name+".service","-p","UnitFileState","-p","SubState","-p","Result","-p","ExecMainStatus"])[1])
        print("pkexec:",core.binary("pkexec") or "—")
        print("Интерфейсы:", ", ".join(devices) or "—")
        print("DNS:", ", ".join(servers) or "—")
        print("/etc/hosts:", len(records) if records is not None else "нет доступа")
        return 0
    return {"active": 0, "inactive": 3, "missing": 4}.get(state, 1)


if __name__ == "__main__":
    sys.exit(main())
