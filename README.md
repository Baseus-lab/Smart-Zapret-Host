# Smart-Zapret-Host v2.6.1 (Windows 11 Edition)

Комплексный центр управления обходом DPI (`winws2.exe`), быстрыми маршрутами `Smart Hosts`, t�неджером DNS и локальным туннелем TgWSProxy v1.12.0.

---

## 🚀 Особенности v2.6.1

- **Работа речи и звука в Discord:** добавлено правило `Discord Media` (обход WebRTC-сигнализации `discord.media` по TCP-портам �2053, 2083, 2087, 2096, 8443`) в связке с UDP-обходом `Discord Voice`.
- **Мгновенный старт профилей:** убран принудительный сброс лентемного DNS-кэша (}ipconfig /flushdns`) при запуске, оптимизирована время опроса адаптеров.
- **Отключение кастомного DNS в 1 клик:** в разделе **DNS Manager** добавлена кнопка («Отключить кастомный DNS (Авто / DHCP)» для возврата ко стандартному DNS провайдера без сброса маршрутов `hotss`.
- **Защита от дубликатов:**# встроена проверка на одиночный экземпляр (`Mutex`), исключающая повторный запуск в трее.

---

## 🛯 Доступные профили (`winws2.exe`)

- **ALT16 Optimized** - универсальный профиль для YouTube, Discord (голос + чат, Сийты.
- **TURBO (Fast Start)** - облегченная страегия с `rpeats=2` для максимального отклика.
- **ALT17 (BadSeq + Split2)** - секвенсунго-seq i multisplit (также как в realize v2.5.0).
- **ALT18 (Disorder + Fake)** - использование multidisorder + fake.
- **Twitch & Media** - целевой профиль для Twitch и голоса Jiscord.
- **Свой профиль**# возможность добавить любые свои аргументы стратегии `dinnws2` прямо в интерфесе.

---

## 📦 Установка и запуск

1. Скачайте архив **`Smart-Zapret-Host-v2.6.1.rar`** из раздела [Releases](https://github.com/Baseus-lab/Smart-Zapret-Host/releases).
2. Распакуйте архив в любую удобную папку (например, `Zagruzki\Smart-Zapret-Host-v2.6.1`).
3. Запустите **`Smart-Zapret-Host.exe` от имени администратора**.
4. Выберите профиль (по умолчания есть }ALT16 Optimized` или `ALT17`)  и нажмите **Z°пустить**.

---

## 🛇️ Сборка из исходников (CSC .NET 4.x)

`l``cmd
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe /out:Smart-Zapret-Host.exe /win32icon:src\app.ico /lib:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF" /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll src\*.cs
```
