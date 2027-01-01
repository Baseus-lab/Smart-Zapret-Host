"""Interaction tests on a disposable Android 15 emulator."""
import re
from pathlib import Path
import subprocess as sp
import time
from xml.etree import ElementTree as ET

package = "io.github.baseuslab.smartzapret.preview33"
screen = package + "/io.github.dovecoteescapee.byedpi.MainActivity"
output = Path("screens")
output.mkdir(exist_ok=True)

def adb(*args, timeout=30):
    return sp.check_output(["adb", *args], timeout=timeout).decode().strip()

def shell(*args):
    return adb("shell", *args)

def snap(label):
    (output / (label + ".png")).write_bytes(sp.check_output(["adb","exec-out","screencap","-p"],timeout=20))

def ui():
    shell("uiautomator","dump","/sdcard/smart.xml")
    root = ET.fromstring(adb("exec-out","cat","/sdcard/smart.xml"))
    return [node.attrib for node in root.iter("node")]

def wait(*names, duration=38):
    deadline = time.monotonic()+duration
    seen = []
    while time.monotonic() < deadline:
        try:
            view = ui()
        except (ET.ParseError, sp.CalledProcessError):
            time.sleep(.8)
            continue
        seen = [(n.get("text"), n.get("content-desc"), n.get("resource-id")) for n in view]
        for key in names:
            for n in view:
                if key.casefold() in [n.get(k, "").casefold() for k in ("text","content-desc","resource-id")]:
                    return n
        time.sleep(.6)
    raise RuntimeError(f"Expected {names}. UI: {seen}")

def tap(*names):
    node = wait(*names)
    print("Tap", node.get("text") or node.get("content-desc") or node.get("resource-id"),flush=True)
    x,y,a,b = map(int,re.findall(r"\d+", node["bounds"]))
    shell("input","tap",str((x+a)//2),str((y+b)//2))
    time.sleep(.7)

try:
    print(adb("install","-r","Smart-Zapret-Preview.apk",timeout=120))
    shell("logcat","-c")
    print(shell("am","start","-W","-n",screen))
    wait("Отключено")
    snap("overview")
    tap("Оформление")
    tap("Хвоя")
    tap("Мята")
    wait("Акцент  ·  Мята")
    snap("appearance")
    shell("input","swipe","540","1550","540","550","350")
    tap("＋  Свой цвет")
    wait("Красный")
    snap("custom")
    tap("Применить")
    tap("Мята")
    wait("Акцент  ·  Мята")
    shell("input","swipe","540","500","540","1800","250")
    time.sleep(1)
    tap("Обзор")
    tap("Подключить")
    tap("Продолжить", "android:id/button1")
    node = wait("android:id/button1", "OK", "Allow", "ОК")
    assert node["package"] != package, node
    time.sleep(1.5)
    tap("android:id/button1","OK","Allow","ОК")
    node = wait("com.android.permissioncontroller:id/permission_allow_button","Allow","Подключено","Ошибка подключения")
    if node.get("package") != package:
        tap("com.android.permissioncontroller:id/permission_allow_button","Allow")
    wait("Подключено")
    time.sleep(2)
    snap("connected")
    shell("input","swipe","540","1600","540","1000","400")
    tap("Подключить Telegram")
    wait("Telegram · SOCKS5")
    tg = next(n["text"] for n in ui() if "127.0.0.1:" in n["text"])
    port = re.search(r"127\.0\.0\.1:(\d+)", tg).group(1)
    print("Telegram local SOCKS5 link configured",flush=True)
    snap("telegram")
    tap("Закрыть")
    shell("input","swipe","540","500","540","2000","250")
    time.sleep(1)
    tap("Диагностика")
    assert wait("Видео через TCP")["checked"] == "false"
    tap("Активно · Все приложения  ▾","Активно · Все приложения ▾")
    wait("Только YouTube · TCP")
    wait("Только YouTube · Авто")
    tap("Все приложения · резерв 600 мс")
    time.sleep(3)
    tap("Активно · Все приложения · резерв 600 мс  ▾","Активно · Все приложения · резерв 600 мс ▾")
    print("A32 early retry mode passed",flush=True)
    tap("Все приложения · резерв TCP")
    time.sleep(3)
    wait("Активно · Все приложения · резерв TCP  ▾","Активно · Все приложения · резерв TCP ▾")
    switch = wait("Видео через TCP")
    assert switch["checked"]=="false" and switch["enabled"]=="false",switch
    snap("reserve")
    tap("Активно · Все приложения · резерв TCP  ▾","Активно · Все приложения · резерв TCP ▾")
    tap("Все приложения")
    time.sleep(3)
    wait("Активно · Все приложения  ▾","Активно · Все приложения ▾")
    assert wait("Видео через TCP")["enabled"]=="true"
    print("A28 all-app delayed fallback and restore passed",flush=True)
    tap("DNS и IP · Системный")
    wait("Сравнить DNS")
    tap("История DNS")
    wait("Для этого подключения замеров пока нет.")
    tap("Закрыть")
    print("DNS history dialog passed",flush=True)
    tap("Составить пару DNS")
    tap("Cloudflare · 1.1.1.1")
    wait("Второй DNS к 1.1.1.1")
    assert all(n.get('text') != 'Cloudflare · 1.1.1.1' for n in ui())
    tap("Google · 8.8.8.8")
    wait("Выбрать пару DNS?")
    tap("Отмена","android:id/button2")
    print("DNS combination and cancel passed",flush=True)
    tap("Свой DNS · один или два IPv4")
    wait("Адреса DNS через запятую")
    tap("Отмена","android:id/button2")
    wait("DNS и IP · Системный")
    print("DNS dialog and custom IPv4 cancel passed",flush=True)
    tap("Проверить видео")
    wait("Открыть YouTube")
    tap("Отмена","android:id/button2")
    print("Active scope and playback check dialogs passed",flush=True)
    tap("Видео через TCP")
    time.sleep(3)
    assert wait("Видео через TCP")["checked"] == "true"
    tap("Видео через TCP")
    time.sleep(3)
    assert wait("Видео через TCP")["checked"] == "false"
    shell("input","swipe","540","1550","540","800","400")
    wait("Видео не запускается")
    assert any("Googlevideo TCP" in n["text"] for n in ui())
    assert any("UDP/443 · первых" in n["text"] or "первых ответов" in n["text"] for n in ui())
    tap("Видео не запускается")
    time.sleep(3)
    wait("Проверенных замен нет")
    wait("Найти замену")
    tap("Закрыть")
    print("No untested backup allowed", flush=True)
    snap("diagnostics")
    shell("input","swipe","540","450","540","2000","300")
    time.sleep(1)
    tap("Обзор")
    wait("Подключено")
    assert re.search(r"Transports:[^\n]*VPN|TRANSPORT_VPN|type: VPN", shell("dumpsys","connectivity"))
    print("VPN network registered",flush=True)
    tap("Диагностика")
    tap("Приоритет · Баланс  ▾","Приоритет · Баланс ▾")
    tap("YouTube + Telegram")
    tap("Приоритет · YouTube + Telegram  ▾","Приоритет · YouTube + Telegram ▾")
    tap("YouTube")
    tap("Подобрать стратегию (Авто)")
    tap("Начать")
    shell("input","keyevent","KEYCODE_HOME")
    time.sleep(6)
    shell("am","start","-W","--activity-single-top","-n",screen)
    wait("Результат автоподбора",duration=300)
    report = " ".join(n.get("text","") for n in ui())
    print("Autopick result",report[:1650],flush=True)
    assert "Автоподбор прерван" not in report and "ALT" in report, report
    assert "оба узла Telegram вместе" in report and "Видео и лента не проверены" in report and "YouTube · HTTPS" in report and "Кандидат по HTTPS" in report, report
    assert "HTTPS 3/3" in report or "HTTPS 2/3" in report, report
    snap("autopick")
    tap("ОК","OK","android:id/button1")
    time.sleep(3)
    if "YT 3/3" in report:
        tap("Следующий профиль")
        time.sleep(3)
        print("Switched to backup",flush=True)
    shell("input","swipe","540","500","540","2000","250")
    time.sleep(1)
    tap("Обзор")
    wait("Подключено")
    shell("input","swipe","540","1600","540","1000","400")
    tap("Подключить Telegram")
    wait("Telegram · SOCKS5")
    assert any("127.0.0.1:"+port in n.get("text","") for n in ui())
    tap("Закрыть")
    shell("input","swipe","540","500","540","2000","250")
    time.sleep(1)
    tap("Диагностика")
    tap("Обзор")
    tap("Отключить")
    wait("Отключено")
    tap("Подключить")
    wait("Подключено")
    tap("Отключить")
    wait("Отключено")
    shell("am","force-stop",package)
    shell("am","start","-W","-n",screen)
    wait("Отключено")
    tap("Оформление")
    wait("Акцент  ·  Мята")
    tap("Диагностика")
    assert any(n["checked"] == "false" and "Switch" in n["class"] for n in ui())
    tap("Режим VPN · Все приложения  ▾","Режим VPN · Все приложения ▾")
    tap("Только YouTube · TCP")
    wait("Режим VPN · Только YouTube · TCP  ▾","Режим VPN · Только YouTube · TCP ▾")
    shell("am","force-stop",package)
    shell("am","start","-W","-n",screen)
    wait("Отключено")
    tap("Диагностика")
    wait("Режим VPN · Только YouTube · TCP  ▾","Режим VPN · Только YouTube · TCP ▾")
    assert wait("Видео через TCP")["checked"]=="true"
    print("Scope persisted across process restart, connect/disconnect twice passed",flush=True)
    # A27. Exercise a named slot and protection under the current Android connection.
    def reveal(name):
        for _ in range(7):
            if any(n.get("text")==name and int(re.findall(r"\d+",n["bounds"])[-1]) < 2260 for n in ui()):
                return
            shell("input","swipe","540","1620","540","1000","400")
            time.sleep(.8)
        wait(name)
    reveal("Сравнить профили")
    tap("Сравнить профили")
    wait("Сравнение профилей")
    tap("Закрыть")
    reveal("Рабочие настройки")
    tap("Рабочие настройки")
    tap("Закрепить профиль")
    time.sleep(3)
    tap("Рабочие настройки")
    wait("Профиль закреплён")
    tap("Сохранить набор")
    tap("Место 1 · свободно")
    tap("Сохранить","android:id/button1")
    time.sleep(3)
    tap("Рабочие настройки")
    tap("Снять защиту")
    time.sleep(3)
    tap("Рабочие настройки")
    wait("Закрепить профиль")
    label = next(n["text"] for n in ui() if n["text"].startswith("Набор 1 · ALT"))
    tap(label)
    tap("Применить","android:id/button1")
    time.sleep(3)
    reveal("Рабочие настройки")
    tap("Рабочие настройки")
    wait("Снять защиту")
    tap("Закрыть")
    print("A27 comparison, profile lock and saved settings restore passed",flush=True)
    reveal("Режим IP · Авто")
    tap("Режим IP · Авто")
    wait("Только IPv4")
    snap("ip-mode")
    tap("IPv4 и IPv6")
    time.sleep(2)
    reveal("Режим IP · IPv4 и IPv6")
    tap("Режим IP · IPv4 и IPv6")
    tap("Авто")
    time.sleep(2)
    reveal("Режим IP · Авто")
    print("A28 IP mode selection passed",flush=True)
except Exception:
    snap("failure")
    print(shell("dumpsys","connectivity")[:2600])
    raise
finally:
    print(adb("logcat","-d","-s","SmartVPN:I","SmartDiag:I","AndroidRuntime:E","libc:F","Vpn:E")[-5500:])

