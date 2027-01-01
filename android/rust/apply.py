from pathlib import Path
import sys,shutil
src=Path(__file__).resolve().parent
app=Path(sys.argv[1])/'app'
cpp=app/'src/main/cpp'
k=app/'src/main/java/io/github/dovecoteescapee/byedpi'
def edit(path,a,b):
    s=path.read_text()
    assert a in s,(path,a)
    path.write_text(s.replace(a,b))
(cpp/'rust').mkdir(exist_ok=True)
for f in ['lib.rs','rust.cmake','abi.c','handshake.py']:
    shutil.copyfile(src/f,cpp/'rust'/f)
for f in ['build-rust.sh','A35-RU.md']:
    shutil.copyfile(src/f,app.parent/f)
p=cpp/'CMakeLists.txt'
if 'rust/rust.cmake' not in p.read_text():
    with p.open('a') as f:f.write('\ninclude(rust/rust.cmake)\n')
# Keep the C implementation in host-only legacy tests, compile Rust on Android.
p=cpp/'byedpi/packets.c'
s=p.read_text()
if 'SMART_TLS_RUST' not in s:
    start=s.index('int part_tls(')
    end=s.index('\n}',start)+2
    p.write_text(s[:start]+'#ifndef ANDROID_APP /* SMART_TLS_RUST */\n'+s[start:end]+'\n#endif'+s[end:])
p=cpp/'byedpi/desync.c'
s=p.read_text()
if 'A34 checked' not in s:
    edit(p,'if (!part_tls(buffer + lp,','if (lp < 0 || lp > n || (size_t)lp > bfsize || /* A34 checked */\n                !part_tls(buffer + lp,')
for p in (app/'build.gradle.kts',k/'MainActivity.kt'):
    for a,b in [('2090733','2090735'),('android.33','android.35'),('preview33','preview35'),('A33','A35 Rust')]:
        if a in p.read_text():edit(p,a,b)
p=k/'StrategyStore.kt'
if 'ALT12 · Совместимость' in p.read_text():
    edit(p,'ALT12 · Совместимость','ALT12 · Rust TLS')
if 'ALT12 · Rust TLS' not in p.read_text():raise RuntimeError('Unexpected profiles')
