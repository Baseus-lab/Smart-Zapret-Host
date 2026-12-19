# Smart-Zapret-Host v2.6.1 (Windows 11 Edition)

Комплексный центр управления обходом DPI (`winws2.exe`), быстрыми маршрутами `Smart Hosts`, менеджером DNS и локальным туннелем `TgWsProxy v1.12.0`.

---

## Основные возможности v2.6.1

- **Голосовая связь в Discord:** добавлено правило `Discord Media` (обход WebRTC-сигнализации `discord.media` по TCP-портам `2053, 2083, 2087, 2096, 8443`) в связке с UDP-обходом `Discord Voice`.
- **Быстрый старт профилей:** убран принудительный сброс системного DNS-кэша (`ipconfig /flushdns`) при запуске, оптимизирован опрос сетевых адаптеров.
- **Отключение кастомного DNS в 1 клик:** во вкладке **DNS Manager** добавлена кнопка возврата к стандартному DNS провайдера (DHCP / Авто) без сброса маршрутов `hosts`.
- **Защита от дубликатов:** встроена проверка на одиночный экземпляр (`Mutex`), исключающая повторный запуск в трее.

---

## Доступные профили (`winws2.exe`)

- **ALT16 Optimized** — универсальный профиль для YouTube, Discord и сайтов.
- **TURBO (Fast Start)** — облегчённая стратегия с `repeats=2` для минимальной задержки.
- **ALT17 (BadSeq + Split2)** — смещение TCP sequence и multisplit.
- **ALT18 (Disorder + Fake)** — изменение порядка пакетов и TTL.
- **Twitch & Media** — целевой профиль для Twitch и голоса Discord.
- **Свой профиль** — возможность добавить любые свои аргументы стратегии `winws2.exe` прямо в интерфейсе.

---

## Установка и запуск

1. Скачайте архив **`Smart-Zapret-Host-v2.6.1.rar`** из раздела **Releases**.
2. Распакуйте архив в любую удобную папку.
3. Запустите **`Smart-Zapret-Host.exe`** от имени администратора.
4. Выберите профиль (рекомендуются **`ALT16 Optimized`** или **`ALT17`**) и нажмите **Запустить**.

---

## Сборка из исходников (CSC .NET 4.x)

```cmd
C:\Windows\Microsoft.NET\Framework64\v4.\(0.30319\csc.\)exe /target:winexe /out:Smart-Zapret-Host.exe /win32icon:src\app.ico /lib:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF" /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll src\*.cs
```
