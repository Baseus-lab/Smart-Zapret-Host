"""Interaction tests on a disposable Android 15 emulator."""
import re
from pathlib import Path
import subprocess as sp
import time
from xml.etree import ElementTree as ET

package = "io.github.baseuslab.smartzapret.rc310"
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
            for n in sorted(view,key=lambda item: 0 if item.get("text")==key else 1):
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
    print(adb("install","-r","Smart-Zapret-Host-3.1.0-android.apk",timeout=120))
    shell("logcat","-c")
    print(shell("am","start","-W","-n",screen))
    wait("Отключено")
    snap("overview")
    time.sleep(3)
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
    tap("Диагностика")
    time.sleep(2)
    snap("diagnostics")
    for _ in range(10):
        if any(n.get("text")=="История HTTPS и сравнение" for n in ui()):
            break
        shell("input","swipe","500","1450","500","820","450")
        time.sleep(.5)
    tap("История HTTPS и сравнение")
    wait("История HTTPS · 0/20")
    snap("history")
    tap("Закрыть","android:id/button2")
    shell("am","force-stop",package)
    shell("am","start","-W","-n",screen)
    wait("Отключено")
    tap("Автоподбор")
    wait("Автоподбор стратегии")
    snap("autotune-v2")
    tap("Отмена","android:id/button2")

except Exception:
    snap("failure")
    print(shell("dumpsys","connectivity")[:2600])
    raise
finally:
    print(adb("logcat","-d","-s","SmartVPN:I","SmartDiag:I","AndroidRuntime:E","libc:F","Vpn:E")[-5500:])

