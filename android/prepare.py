"""Assemble a clean, source-only Android tree from a pinned GPL upstream."""
from pathlib import Path
import shutil
import subprocess
import sys
import zipfile

BASE = "43db0955de687d43f9473374dc7c5548eaa55359"
HERE = Path(__file__).resolve().parent
dst = Path(sys.argv[1]).resolve()
if dst.exists():
    raise SystemExit("Pass a new output directory")
subprocess.run(["git", "clone", "--no-checkout", "https://github.com/dovecoteescapee/ByeDPIAndroid.git", str(dst)], check=True)
def git(*args):
    subprocess.run(["git", "-C", str(dst), *args], check=True)

git("checkout", "--detach", BASE)
git("-c", "protocol.allow=never", "-c", "protocol.https.allow=always",
    "submodule", "update", "--init", "--recursive", "--jobs", "4")
app = dst / "app"
main = app / "src/main"
k = main / "java/io/github/dovecoteescapee/byedpi"
def replace(path, old, new):
    text = path.read_text(encoding="utf-8")
    if old not in text:
        raise ValueError(f"{path}: missing {old}")
    path.write_text(text.replace(old, new), encoding="utf-8")

# Drop upstream screens, resources and other service entry points.
for part in ("activities", "services", "fragments"):
    shutil.rmtree(k / part)
for name in ("NotificationUtils.kt", "ValidateUtils.kt"):
    (k / "utility" / name).unlink()
for sub in (main / "res", app / "src/test", app / "src/androidTest"):
    shutil.rmtree(sub)
(main / "res/drawable").mkdir(parents=True)
tests = app / "src/test/java/io/github/dovecoteescapee/byedpi"
tests.mkdir(parents=True)
shutil.copyfile(HERE / "RankingTest.kt.in", tests / "RankingTest.kt")
for path in HERE.glob("*.kt"):
    shutil.copyfile(path, k / path.name)
shutil.copyfile(HERE / "AndroidManifest.xml", main / "AndroidManifest.xml")
shutil.copyfile(HERE / "shield.xml", main / "res/drawable/shield.xml")
shutil.copyfile(HERE / "README.md", dst / "SMART-ZAPRET.md")
# Keep the JNI package names stable. Only the installed application ID changes.
replace(k / "core/ByeDpiProxy.kt", "startProxy(preferences: ByeDpiProxyPreferences)",
        "startProxy(preferences: ByeDpiProxyPreferences, ready: () -> Unit)")
replace(k / "core/ByeDpiProxy.kt", "return jniStartProxy(fd)", "ready()\n        return jniStartProxy(fd)")
build = app / "build.gradle.kts"
replace(build, 'applicationId = "io.github.dovecoteescapee.byedpi"', 'applicationId = "io.github.baseuslab.smartzapret"')
replace(build, 'compileSdk = 34', 'compileSdk = 35\n    ndkVersion = "28.2.13676358"')
replace(build, 'targetSdk = 34', 'targetSdk = 35')
replace(build, 'minSdk = 21', 'minSdk = 26')
replace(build, 'versionCode = 10', 'versionCode = 2090706')
replace(build, 'versionName = "1.2.0"', 'versionName = "2.9.7-android.6"')
replace(build, '    implementation("com.takisoft.preferencex:preferencex:1.1.0")', '')
replace(build, '        debug {', '        debug {\n            applicationIdSuffix = ".preview6"\n            resValue("string", "app_name", "Smart Zapret A6")')
native = main / "cpp/byedpi"
shutil.copyfile(HERE / "media.h", native / "media.h")
replace(native / "extend.c", "ssize_t udp_hook(", '#include "media.h"\nssize_t udp_hook(')
replace(native / "extend.c", "struct sockaddr_ina *dst)\n{\n    if (val->recv_count)",
        """struct sockaddr_ina *dst)
{
    if (__atomic_load_n(&smart_tcp, __ATOMIC_RELAXED) &&
        smart_initial((const unsigned char *)buffer, n, ntohs(dst->in6.sin6_port)))
        return n;
    if (val->recv_count)""")
replace(build, '        release {', '        release {\n            resValue("string", "app_name", "Smart Zapret Host")')
replace(dst / "build.gradle.kts", 'version "8.3.0"', 'version "8.7.3"')
replace(dst / "gradle/wrapper/gradle-wrapper.properties", "gradle-8.4-bin.zip",
        "gradle-8.9-bin.zip\ndistributionSha256Sum=d725d707bfabd4dfdc958c624003b3c80accc03f7037b5122c4b1d0ef15cecab")
# Bundle complete buildable sources including all pinned native submodules.
revs = subprocess.check_output(["git","-C", str(dst),"submodule","status","--recursive"], text=True)
(dst / "REVISIONS.txt").write_text(BASE + " ByeDPIAndroid\n" + revs)
with zipfile.ZipFile(dst.parent / "Smart-Zapret-Host-v2.9.7-android-source.zip","w",zipfile.ZIP_DEFLATED) as z:
    for path in sorted(dst.rglob("*")):
        rel = path.relative_to(dst)
        if path.is_file() and ".git" not in rel.parts and ".github" not in rel.parts:
            z.write(path, "Smart-Zapret-Android/" + rel.as_posix())
    for path in HERE.iterdir():
        if path.is_file():
            z.write(path, "overlay/" + path.name)
