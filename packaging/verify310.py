"""Verify RC content before creating a draft. No activation of packaged binaries."""
import hashlib, json, os, struct, subprocess, tarfile, zipfile
from pathlib import Path
from itertools import product

base='Smart-Zapret-Host-3.1.0-'
out=Path('out')
def digest(p):
    return hashlib.sha256(Path(p).read_bytes()).hexdigest()

names={base+suffix for suffix in ('android.apk','android-source.zip','win-x64.zip','Installer-win-x64.zip','linux-x86_64.tar.gz')}
names.update(['README.md','CHANGELOG.md','smart-zapret-host-3.1.0-1-x86_64.pkg.tar.zst'])
assert {p.name for p in out.iterdir()}==names
for name in sorted(names):
    path=out/name
    assert path.is_file() and path.stat().st_size>100
    if name.endswith(('.zip','.apk')):
        with zipfile.ZipFile(path) as z:
            assert z.testzip() is None
            if name.endswith('source.zip'):
                assert 'Smart-Zapret-Android/REVISIONS.txt' in z.namelist()
                assert z.read('overlay/Release310.kt')==Path('android/Release310.kt').read_bytes()
                assert not any(n.lower().endswith(('.keystore','.jks')) for n in z.namelist())
            elif name.endswith('.apk'):
                assert 'AndroidManifest.xml' in z.namelist()
                assert all(any(n.startswith('lib/'+abi+'/') for n in z.namelist()) for abi in ('x86_64','x86','arm64-v8a','armeabi-v7a'))
            elif 'Installer' in name:
                assert len(z.namelist())==1 and z.read(z.namelist()[0]).startswith(b'MZ')
            else:
                exe=z.read('Smart-Zapret-Host.exe')
                pe=struct.unpack_from('<I',exe,60)[0]
                assert exe[pe:pe+6]==b'PE\0\0\x64\x86'
                for f in ('bin/WinDivert64.sys','bin/winws2.exe','bin/WinDivert.dll','bin/cygwin1.dll'):
                    assert z.read(f).startswith(b'MZ')
                for f in ('shared/catalog.json','shared/probe-targets.json','lists/list-exclude.txt','README.md','CHANGELOG.md'):
                    assert z.read(f)==Path(f).read_bytes()
                for f in Path('lua').glob('*.lua'):
                    assert z.read(str(f))==f.read_bytes()
    if name.endswith('.tar.gz'):
        with tarfile.open(path) as t:
            for n in ('smart-zapret-host','install.sh','score','ciadpi'):
                assert t.getmember('linux/'+n).mode & 0o111
            for n in ('tune_ui.py','tune.py','ui.py','core.py','catalog.json'):
                assert t.extractfile('linux/'+n).read()==Path('linux/'+n).read_bytes()
    print(name,digest(path))

def lum(h):
    x=[int(h[i:i+2],16)/255 for i in (0,2,4)]
    return sum(k*(c/12.92 if c<=.04045 else ((c+.055)/1.055)**2.4) for k,c in zip((.2126,.7152,.0722),x))

surfaces='0b0e14 151a24 222b38 071723 102838 16384c 160f24 241933 362748'.split()
for p in ['src/UiKit.cs','android/MainActivity.kt','linux/core.py']:
    text=Path(p).read_text().lower()
    assert all(color in text for color in surfaces)
worst=min((lum(fg)+.05)/(lum(bg)+.05) for bg,fg in product(surfaces,'eef0f4 b9bfca f1f5fb adb8c9 f2f4fa adb6c6'.split()))
print('Core text contrast, minimum ratio:',worst)
assert worst>=4.5
