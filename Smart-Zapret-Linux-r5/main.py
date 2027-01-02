import argparse
import os
import sys

if sys.version_info < (3, 8):
    sys.exit("Требуется Python 3.8 или новее")

import core
import nettools
import profiles
import updater


def main():
    parser = argparse.ArgumentParser(description="Smart Zapret Host для Linux r5")
    parser.add_argument("--version", action="version", version="Smart Zapret Host " + core.VERSION + " Linux r5")
    parser.add_argument("--service", choices=("auto",) + core.NAMES, help="служба для этого запуска")
    parser.add_argument("--profile", help="ID профиля для команды apply-profile")
    parser.add_argument("--force", action="store_true", help="принудительно переустановить текущий релиз при команде update")
    parser.add_argument("--minimized", action="store_true", help="запустить окно сразу свёрнутым в системный трей")
    parser.add_argument("command", nargs="?", choices=(
        "autotune", "socks", "gui", "status", "doctor", "dns", "logs",
        "profiles", "apply-profile", "auto-profile", "probe",
        "smart-hosts-apply", "smart-hosts-remove",
        "autostart-on", "autostart-off",
        "service-autostart-on", "service-autostart-off", "user-lists",
        "tg-start", "tg-stop", "tg-status", "install-polkit", "remove-polkit",
        "check-update", "update"
    ) + core.ACTIONS)
    parser.add_argument("target", nargs="?", help="аргумент команды (например, ID профиля для apply-profile)")
    parser.add_argument("--mode",choices=("fast","standard","deep"),default="fast")
    args = parser.parse_args()
    settings = core.load()
    selected = args.service or "auto"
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
        ui.Panel(root, settings, args.service, minimized=args.minimized)
        root.mainloop()
        return 0
    if cmd == "profiles":
        cur = settings.get("profile", profiles.DEFAULT_PROFILE)
        for p in profiles.list_profiles():
            mark = "*" if p["id"] == cur else " "
            print("{} {:34s} {} — {}".format(mark, p["id"], p["title"], p["desc"]))
        return 0
    if cmd == "apply-profile":
        pid = args.target or args.profile or settings.get("profile", profiles.DEFAULT_PROFILE)
        if not profiles.get_profile(pid):
            print("Неизвестный профиль: {}. Доступные: {}".format(
                pid, ", ".join(profiles.PROFILE_IDS)), file=sys.stderr)
            return 2
        name, _mgr, _state, _detail = core.detect(selected)
        svc_name = name if name in core.NAMES else "zapret2"
        ok, message = profiles.apply_profile(pid, service_name=svc_name, gui=False)
        if ok:
            settings["profile"] = pid
            try:
                core.save(settings)
            except OSError:
                pass
        print(message)
        return int(not ok)
    if cmd == "auto-profile":
        name, _mgr, _state, _detail = core.detect(selected)
        svc_name = name if name in core.NAMES else "zapret2"
        ok, best_id, message = profiles.auto_select_profile(service_name=svc_name, gui=False, progress=print)
        if ok and best_id:
            settings["profile"] = best_id
            try:
                core.save(settings)
            except OSError:
                pass
        print(message)
        return int(not ok)
    if cmd == "probe":
        results = profiles.run_service_probes()
        for item in results:
            status_str = "OK  " if item.get("ok") else "FAIL"
            print("{}  {:15s}  {:4d} мс  ({})".format(
                status_str, item.get("name", ""), item.get("ms", 0), item.get("detail", "")))
        return 0 if all(item.get("ok") for item in results) else 1
    if cmd == "smart-hosts-apply":
        ok, message = nettools.apply_smart_hosts(gui=False)
        print(message)
        return int(not ok)
    if cmd == "smart-hosts-remove":
        ok, message = nettools.remove_smart_hosts(gui=False)
        print(message)
        return int(not ok)
    if cmd == "autostart-on":
        ok, message = core.set_autostart(True)
        print(message)
        return int(not ok)
    if cmd == "autostart-off":
        ok, message = core.set_autostart(False)
        print(message)
        return int(not ok)
    if cmd in ("service-autostart-on", "service-autostart-off"):
        name, _mgr, _state, _detail = core.detect(selected)
        svc_name = name if name in core.NAMES else "zapret2"
        ok, message = core.set_service_autostart(
            svc_name, enabled=(cmd == "service-autostart-on"), gui=False
        )
        print(message)
        return int(not ok)
    if cmd == "user-lists":
        lists = core.load_user_lists()
        inc = lists.get(core.USER_GENERAL_LIST, "").strip()
        exc = lists.get(core.USER_EXCLUDE_LIST, "").strip()
        print("=== Включить ({}) ===".format(core.user_list_path(core.USER_GENERAL_LIST)))
        print(inc if inc else "(пусто)")
        print()
        print("=== Исключить ({}) ===".format(core.user_list_path(core.USER_EXCLUDE_LIST)))
        print(exc if exc else "(пусто)")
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
    if cmd == "install-polkit":
        ok, message = core.install_polkit_rule(gui=False)
        print(message)
        return int(not ok)
    if cmd == "remove-polkit":
        ok, message = core.remove_polkit_rule(gui=False)
        print(message)
        return int(not ok)
    if cmd == "check-update":
        try:
            release = updater.get_latest_release()
        except updater.UpdateError as exc:
            print(str(exc), file=sys.stderr)
            return 1
        if not release:
            print("Установлена последняя версия: v" + core.VERSION)
            return 0
        print("Доступно обновление: {} (текущая: v{})".format(release.tag_name, core.VERSION))
        if release.asset_name:
            print("Архив: " + release.asset_name)
        return 0
    if cmd == "update":
        try:
            release = updater.get_latest_release(allow_same=args.force)
            if not release:
                print("Установлена последняя версия: v" + core.VERSION + " (для переустановки используйте --force)")
                return 0
            updater.download_and_apply_update(release, gui=False, progress=print)
            print("Обновление до " + release.tag_name + " установлено.")
            return 0
        except updater.UpdateError as exc:
            print(str(exc), file=sys.stderr)
            return 1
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
        sh = nettools.smart_hosts_status()
        print(core.metadata())
        print("Профиль:", settings.get("profile", profiles.DEFAULT_PROFILE))
        print("Интерфейсы:", ", ".join(devices) or "—")
        print("DNS:", ", ".join(servers) or "—")
        print("Smart Hosts:", f"активен ({sh['count']} записей)" if sh.get("active") else "выключен")
        print("/etc/hosts:", len(records) if records is not None else "нет доступа")
        return 0
    return {"active": 0, "inactive": 3, "missing": 4}.get(state, 1)


if __name__ == "__main__":
    sys.exit(main())
