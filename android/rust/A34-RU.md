# Smart Zapret A34 Rust · исходники прототипа

Основа — Android A33. Сборка debug имеет отдельный идентификатор io.github.baseuslab.smartzapret.preview34. В этой версии нет Windows-драйвера, поддержки Lua и импорта команд winws2. APK в архив не входит.

## Что изменилось

В Android-сборке функция part_tls реализована в app/src/main/cpp/rust/lib.rs. Rust получает буфер одной записи через C ABI, проверяет границы и делит запись без изменения содержимого handshake. При недостатке места или некорректной позиции возвращает 0 без записи в буфер. Вызов общий для всех профилей с TLSRec. VPN, выбор стратегии, сетевые сокеты, туннель, UDP и QUIC работают по прежней схеме A33. Профиль ALT12 · Rust TLS позволяет проверить этот путь отдельно. Нельзя считать доступность сайтов подтверждённой до проверки в реальной сети.

## Сборка

В Linux с JDK 17, gcc, rustup stable и Android SDK настройте ANDROID_HOME. Установите platforms;android-35, build-tools;35.0.0, ndk;28.2.13676358 и cmake;3.22.1. Для Gradle потребуется интернет. Точные действия есть в .github/workflows/android-rust.yml.

```sh
rustup target add aarch64-linux-android armv7-linux-androideabi i686-linux-android x86_64-linux-android
bash build-rust.sh
```

Сценарий запускает тесты Rust и вызова из C, Gradle и проверку debug APK для четырёх ABI. Результат — Smart-Zapret-A34.apk и SHA256SUMS. Отдельная проверка модуля без Android SDK выполняется из корня проекта.

```sh
rustc --edition=2021 --test app/src/main/cpp/rust/lib.rs -o /tmp/smart-tls-test
/tmp/smart-tls-test
```

## Сравнение

Сравните ALT12 на A33 и A34 при одинаковых DNS, режиме VPN и сети. Одновременно запускайте только одну версию. Проверьте открытие обычных HTTPS-страниц, видео и Telegram отдельно на Wi-Fi и мобильной сети. Если ухудшилось, отключите A34 и вернитесь к A33. Сохраните время запуска, число ошибок, версии Android и приложения. Личные данные из отчёта удалите.

Лицензия и сведения об исходных проектах находятся в LICENSE, REVISIONS.txt и SMART-ZAPRET.md. Документация A33 описывает базовую версию.
