# Smart-Zapret-Host v2.7.1 (Windows 11 Edition)

Независимый графический центр управления обходом DPI (`winws2`), маршрутизацией `hosts`, DNS-серверами и локальным прокси Telegram с нативным тёмным интерфейсом Control Center для Windows 11.

---

## ? Ключевые возможности v2.7.1

- **Мгновенный автоподбор настроек в 1 клик (`< 1 сек`):** кнопка **«? Автоподбор настроек (IP + DNS + ALT)»** на главном экране автоматически замеряет пинг DNS (`Yandex` / `Comss`), подбирает самые быстрые IP для YouTube (видео 1080p/4K + аватарки и шапки каналов), Discord, Roblox и GitHub и запускает выбранный профиль без обрыва активных сессий.
- **14 встроенных профилей обхода DPI (`Zapret & Alts`):** оптимизированные пресеты **`ALT16 Optimized`**, **`TURBO (Fast Start)`**, **`Twitch & Media`**, а также полная коллекция стратегий **`Flowseal General`**, **`Flowseal ALT1–ALT9`** и **`Flowseal Fake TLS Auto`** поверх скоростного конвейера.
- **Полноценная голосовая связь и демонстрация экрана в Discord:** связка UDP-обхода `Discord Voice` (порты `19294–19344, 50000–65535`) и целевого TCP-правила `Discord Media` (`2053, 2083, 2087, 2096, 8443`) с высоким приоритетом процесса `AboveNormal`.
- **Совместимость с играми, античитами и лаунчерами:** встроенные исключения для локальных сетей/VPN (`10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`, `100.64.0.0/10`), античитов (`EasyAntiCheat`, `BattlEye`, `Vanguard`), российских сервисов, а также поддержка **`Modrinth`** и **`CurseForge`** для Prism Launcher.
- **Интеграция с док-панелями и автозапуск:** при клике на иконку в **Glass Dock** окно мгновенно разворачивается из трея без всплывающих уведомлений, а встроенный планировщик автозапуска тихо стартует программу в трей вместе с Windows.

---

## ?? Установка и запуск

1. Скачайте архив **`Smart-Zapret-Host-v2.7.1.rar`** (или `.zip`) из раздела **Releases** и распакуйте его в любую удобную папку.
2. Запустите **`Smart-Zapret-Host.exe`** от имени администратора.
3. На главном экране (**Overview**) нажмите зелёную кнопку **«? Автоподбор настроек (IP + DNS + ALT)»** — программа сама настроит DNS, маршруты `hosts` и запустит обход.
4. *(Опционально)* Выберите любой другой профиль из 14 доступных во вкладке **Zapret & Alts** или запустите **Telegram Proxy** (`TgWsProxy_windows.exe`).

---

## ?? Самостоятельная сборка из исходников

```cmd
C:\Windows\Microsoft.NET\Framework64\v4.\(0.30319\csc.\)exe /target:winexe /out:Smart-Zapret-Host.exe /win32icon:src\app.ico /lib:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF" /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll src\*.cs
```

---

## ?? Благодарности

- **bol-van / zapret** — ядро фильтрации и десинхронизации сетевых пакетов (`winws2`).
- **Flowseal / zapret-discord-youtube** — база стратегий обхода DPI.
