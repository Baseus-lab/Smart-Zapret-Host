#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
: "${ANDROID_HOME:?Set ANDROID_HOME}"
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
cpp=app/src/main/cpp
rustc --edition=2021 --test "$cpp/rust/lib.rs" -o "$tmp/tests"
"$tmp/tests"
rustc --edition=2021 --crate-name smart_tls --crate-type staticlib -C panic=abort -C opt-level=s "$cpp/rust/lib.rs" -o "$tmp/libsmart_tls.a"
gcc -O2 -I"$cpp/byedpi" "$cpp/rust/abi.c" "$tmp/libsmart_tls.a" -ldl -lpthread -lm -o "$tmp/abi"
"$tmp/abi"
rustc --edition=2021 --crate-name smart_tls --crate-type cdylib -C panic=abort -C opt-level=s "$cpp/rust/lib.rs" -o "$tmp/rust.so"
openssl req -x509 -newkey rsa:2048 -nodes -days 1 -subj /CN=example.org -addext subjectAltName=DNS:example.org -keyout "$tmp/test.key" -out "$tmp/test.pem" 2>/dev/null
python3 "$cpp/rust/handshake.py" "$tmp/rust.so" "$tmp/test.pem" "$tmp/test.key"
bash gradlew --no-daemon --max-workers=3 :app:testDebugUnitTest :app:assembleDebug
cp app/build/outputs/apk/debug/app-debug.apk Smart-Zapret-A36.apk
tools="$ANDROID_HOME/build-tools/35.0.0"
"$tools/apksigner" verify --verbose Smart-Zapret-A36.apk
"$tools/zipalign" -c -P 16 4 Smart-Zapret-A36.apk
for arch in arm64-v8a armeabi-v7a x86 x86_64; do
  for lib in libbyedpi.so libhev-socks5-tunnel.so; do
    unzip -l Smart-Zapret-A36.apk "lib/$arch/$lib"
  done
done
sha256sum Smart-Zapret-A36.apk > SHA256SUMS
