"""Linux auto-updater mirroring Windows Engine.Update.cs with SHA-256 verification and atomic rollback."""
import hashlib
import json
import os
from pathlib import Path
import py_compile
import re
import shutil
import subprocess
import sys
import tarfile
import tempfile
import urllib.error
import urllib.parse
import urllib.request

import core

REPO = "Baseus-lab/Smart-Zapret-Host"
RELEASES_API_URL = "https://api.github.com/repos/" + REPO + "/releases/latest"
MAX_ARCHIVE_SIZE = 150 * 1024 * 1024
REQUIRED_FILES = ("smart-zapret-host", "main.py", "core.py", "ui.py", "session.py")
EXECUTABLE_FILES = ("smart-zapret-host", "install.sh")
_SHA256_RE = re.compile(r"^sha256:([0-9a-fA-F]{64})$")


class UpdateError(RuntimeError):
    """Raised when checking, downloading, verifying, or applying an update fails."""


class ReleaseInfo:
    def __init__(self, tag_name, asset_name="", download_url="", size=0, sha256="", html_url="", body=""):
        self.tag_name = tag_name
        self.asset_name = asset_name
        self.download_url = download_url
        self.size = int(size or 0)
        self.sha256 = (sha256 or "").lower()
        self.html_url = html_url or ""
        self.body = body or ""


def app_dir():
    return Path(__file__).resolve().parent


def parse_version(tag):
    """Parse version tag like 'v3.1.0' or 'v3.1.0-linux.2' into a comparable tuple."""
    text = (tag or "").strip()
    if text.lower().startswith("v"):
        text = text[1:]
    main_part, _, suffix = text.partition("-")
    nums = [int(x) for x in re.findall(r"\d+", main_part)]
    while len(nums) < 3:
        nums.append(0)
    rev = 0
    if suffix:
        match = re.search(r"(?:linux|r)[._-]?(\d+)", suffix, re.IGNORECASE)
        if match:
            rev = int(match.group(1))
    return tuple(nums[:4]) + (rev,)


def is_newer_version(remote_tag, current_version=None):
    current = current_version if current_version is not None else core.VERSION
    return parse_version(remote_tag) > parse_version(current)


def is_allowed_download_url(url, allow_local=False):
    try:
        parsed = urllib.parse.urlparse(url or "")
    except ValueError:
        return False
    host = (parsed.hostname or "").lower()
    if allow_local and parsed.scheme == "http" and host in ("127.0.0.1", "localhost"):
        return True
    if parsed.scheme != "https":
        return False
    return host == "github.com" or host.endswith(".githubusercontent.com")


def select_linux_asset(assets):
    if not isinstance(assets, list):
        return None
    for asset in assets:
        if not isinstance(asset, dict):
            continue
        name = str(asset.get("name") or "")
        url = str(asset.get("browser_download_url") or "")
        low = name.lower()
        if not url or not (low.endswith(".tar.gz") or low.endswith(".tgz")):
            continue
        if "linux" not in low:
            continue
        if any(bad in low for bad in ("source", "android", "win64", "windows", "installer", "macos")):
            continue
        sha256 = ""
        digest = str(asset.get("digest") or "")
        match = _SHA256_RE.match(digest)
        if match:
            sha256 = match.group(1).lower()
        return {
            "name": name,
            "download_url": url,
            "size": int(asset.get("size") or 0),
            "sha256": sha256,
        }
    return None


def get_latest_release(current_version=None, allow_same=False, api_url=RELEASES_API_URL, timeout=9):
    """Query GitHub latest release API. Returns ReleaseInfo if update available, else None."""
    req = urllib.request.Request(
        api_url,
        headers={
            "User-Agent": "Smart-Zapret-Host-Linux/" + core.VERSION,
            "Accept": "application/vnd.github+json",
            "X-GitHub-Api-Version": "2022-11-28",
        },
    )
    try:
        with urllib.request.urlopen(req, timeout=timeout) as resp:
            payload = resp.read(4 * 1024 * 1024).decode("utf-8", errors="replace")
    except (urllib.error.URLError, TimeoutError, OSError) as exc:
        raise UpdateError("Не удалось проверить обновления: " + str(exc)) from exc

    try:
        release = json.loads(payload)
    except ValueError as exc:
        raise UpdateError("Некорректный ответ GitHub API.") from exc

    if not isinstance(release, dict) or not release.get("tag_name"):
        return None

    tag = str(release["tag_name"])
    cur = current_version if current_version is not None else core.VERSION
    if not allow_same and not is_newer_version(tag, cur):
        return None

    asset = select_linux_asset(release.get("assets"))
    info = ReleaseInfo(
        tag_name=tag,
        html_url=str(release.get("html_url") or ""),
        body=str(release.get("body") or ""),
    )
    if asset:
        info.asset_name = asset["name"]
        info.download_url = asset["download_url"]
        info.size = asset["size"]
        info.sha256 = asset["sha256"]
    return info


def check_update_quiet(current_version=None, api_url=RELEASES_API_URL):
    """Silent background check for startup. Returns ReleaseInfo or None."""
    try:
        return get_latest_release(current_version=current_version, api_url=api_url)
    except UpdateError:
        return None


def _file_sha256(path):
    digest = hashlib.sha256()
    with open(path, "rb") as handle:
        while True:
            chunk = handle.read(65536)
            if not chunk:
                break
            digest.update(chunk)
    return digest.hexdigest().lower()


def _report(progress, message):
    if progress is not None:
        progress(message)


def _safe_extract_tar(archive_path, dest_dir):
    dest_root = Path(dest_dir).resolve()
    dest_root.mkdir(parents=True, exist_ok=True)
    try:
        with tarfile.open(archive_path, "r:gz") as tar:
            for member in tar.getmembers():
                if member.issym() or member.islnk() or member.isdev():
                    raise UpdateError("Архив обновления содержит недопустимую ссылку или спецфайл: " + member.name)
                if not (member.isfile() or member.isdir()):
                    continue
                target = (dest_root / member.name).resolve()
                try:
                    target.relative_to(dest_root)
                except ValueError as exc:
                    raise UpdateError("Небезопасный путь в архиве обновления: " + member.name) from exc
                if member.isdir():
                    target.mkdir(parents=True, exist_ok=True)
                else:
                    target.parent.mkdir(parents=True, exist_ok=True)
                    src_f = tar.extractfile(member)
                    if src_f is None:
                        continue
                    with src_f, open(target, "wb") as out_f:
                        shutil.copyfileobj(src_f, out_f, 65536)
                    if member.mode & 0o111:
                        os.chmod(target, 0o755)
                    else:
                        os.chmod(target, 0o644)
    except tarfile.TarError as exc:
        raise UpdateError("Не удалось распаковать архив обновления: " + str(exc)) from exc


def _find_extracted_root(ext_dir):
    ext_path = Path(ext_dir)
    if all((ext_path / req).is_file() for req in REQUIRED_FILES):
        return ext_path
    subdirs = [p for p in ext_path.iterdir() if p.is_dir()]
    if len(subdirs) == 1 and all((subdirs[0] / req).is_file() for req in REQUIRED_FILES):
        return subdirs[0]
    raise UpdateError("В архиве обновления отсутствуют обязательные файлы Linux-сборки.")


def _validate_extracted_python(src_root, scratch_dir):
    cache_dir = Path(scratch_dir) / "pyc_check"
    cache_dir.mkdir(parents=True, exist_ok=True)
    for py_file in sorted(Path(src_root).rglob("*.py")):
        try:
            cfile = cache_dir / (py_file.name + ".pyc")
            py_compile.compile(str(py_file), cfile=str(cfile), doraise=True)
        except py_compile.PyCompileError as exc:
            raise UpdateError("Ошибка синтаксиса в файле обновления " + py_file.name + ": " + str(exc)) from exc


def _is_dir_writable(path):
    target = Path(path)
    if not target.is_dir():
        return False
    if not os.access(str(target), os.W_OK | os.X_OK):
        return False
    for name in REQUIRED_FILES:
        item = target / name
        if item.exists() and not os.access(str(item), os.W_OK):
            return False
    return True


def _collect_relative_files(src_root):
    src_path = Path(src_root)
    files = []
    for item in sorted(src_path.rglob("*")):
        if not item.is_file():
            continue
        rel = item.relative_to(src_path)
        if "__pycache__" in rel.parts or item.suffix == ".pyc":
            continue
        files.append(rel.as_posix())
    return files


def _files_identical(path_a, path_b):
    if not path_a.is_file() or not path_b.is_file():
        return False
    if path_a.stat().st_size != path_b.stat().st_size:
        return False
    with open(path_a, "rb") as fa, open(path_b, "rb") as fb:
        while True:
            ca = fa.read(65536)
            cb = fb.read(65536)
            if ca != cb:
                return False
            if not ca:
                return True


def _apply_files_in_process(src_root, target_dir, backup_dir):
    src_path = Path(src_root)
    dst_path = Path(target_dir)
    bak_path = Path(backup_dir)
    bak_path.mkdir(parents=True, exist_ok=True)
    rel_files = _collect_relative_files(src_path)
    backed_up = []
    created_new = []

    try:
        for rel in rel_files:
            src_file = src_path / rel
            dst_file = dst_path / rel
            dst_file.parent.mkdir(parents=True, exist_ok=True)

            if dst_file.exists():
                if _files_identical(src_file, dst_file):
                    continue
                bak_file = bak_path / rel
                bak_file.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(str(dst_file), str(bak_file))
                backed_up.append(rel)
            else:
                created_new.append(rel)

            with tempfile.NamedTemporaryFile(dir=str(dst_file.parent), delete=False) as tmp:
                tmp_name = tmp.name
            try:
                shutil.copyfile(str(src_file), tmp_name)
                is_exec = rel in EXECUTABLE_FILES or bool(src_file.stat().st_mode & 0o111)
                os.chmod(tmp_name, 0o755 if is_exec else 0o644)
                os.replace(tmp_name, str(dst_file))
            except Exception:
                if os.path.exists(tmp_name):
                    try:
                        os.unlink(tmp_name)
                    except OSError:
                        pass
                raise
    except Exception as exc:
        # Atomic rollback
        for rel in backed_up:
            bak_file = bak_path / rel
            dst_file = dst_path / rel
            try:
                if bak_file.is_file():
                    shutil.copy2(str(bak_file), str(dst_file))
            except OSError:
                pass
        for rel in created_new:
            dst_file = dst_path / rel
            try:
                if dst_file.exists():
                    dst_file.unlink()
            except OSError:
                pass
        raise UpdateError("Обновление не установлено, выполнен откат: " + str(exc)) from exc


_ELEVATED_APPLY_SCRIPT = """import os, shutil, sys, tempfile
from pathlib import Path

src_path = Path(sys.argv[1]).resolve()
dst_path = Path(sys.argv[2]).resolve()
bak_path = Path(sys.argv[3]).resolve()
exec_names = {'smart-zapret-host', 'install.sh'}
bak_path.mkdir(parents=True, exist_ok=True)
backed_up = []
created_new = []

def same(a, b):
    if not a.is_file() or not b.is_file() or a.stat().st_size != b.stat().st_size:
        return False
    with open(a, 'rb') as fa, open(b, 'rb') as fb:
        while True:
            ca, cb = fa.read(65536), fb.read(65536)
            if ca != cb:
                return False
            if not ca:
                return True

try:
    for item in sorted(src_path.rglob('*')):
        if not item.is_file():
            continue
        rel = item.relative_to(src_path)
        if '__pycache__' in rel.parts or item.suffix == '.pyc':
            continue
        rel_s = rel.as_posix()
        dst_file = dst_path / rel_s
        dst_file.parent.mkdir(parents=True, exist_ok=True)
        if dst_file.exists():
            if same(item, dst_file):
                continue
            bak_file = bak_path / rel_s
            bak_file.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(str(dst_file), str(bak_file))
            backed_up.append(rel_s)
        else:
            created_new.append(rel_s)
        with tempfile.NamedTemporaryFile(dir=str(dst_file.parent), delete=False) as tmp:
            tmp_name = tmp.name
        try:
            shutil.copyfile(str(item), tmp_name)
            is_exec = rel_s in exec_names or bool(item.stat().st_mode & 0o111)
            os.chmod(tmp_name, 0o755 if is_exec else 0o644)
            os.replace(tmp_name, str(dst_file))
        except Exception:
            if os.path.exists(tmp_name):
                os.unlink(tmp_name)
            raise
except Exception as exc:
    for rel_s in backed_up:
        try:
            shutil.copy2(str(bak_path / rel_s), str(dst_path / rel_s))
        except OSError:
            pass
    for rel_s in created_new:
        try:
            (dst_path / rel_s).unlink()
        except OSError:
            pass
    sys.stderr.write(str(exc))
    sys.exit(1)
"""


def _apply_files_elevated(src_root, target_dir, backup_dir, gui=False):
    elevator = core.binary("pkexec" if gui else "sudo")
    python_bin = core.binary("python3") or sys.executable
    if not elevator or (not gui and not sys.stdin.isatty()):
        raise UpdateError("Каталог приложения защищён от записи. Нужны права администратора (pkexec или sudo).")
    os.chmod(str(src_root), 0o755)
    cmd = [elevator, python_bin, "-I", "-S", "-B", "-c", _ELEVATED_APPLY_SCRIPT,
           str(src_root), str(target_dir), str(backup_dir)]
    code, out, err = core.run(cmd, timeout=90)
    if code:
        raise UpdateError(err or out or "Не удалось применить обновление с правами администратора.")


def download_and_apply_update(*args, **kwargs):
    raise UpdateError("Для Linux скачайте новый архив или обновите пакет через pacman. Стабильный архив не заменяет 3.1.0 автоматически.")

def _stable_download_and_apply_update(release, target_dir=None, gui=False, progress=None, allow_local=False):
    """Download, verify SHA-256, extract, validate, and atomically install a Linux release."""
    if release is None or not release.download_url:
        raise UpdateError("В релизе на GitHub не найден Linux-архив (.tar.gz) для автообновления.")
    if not is_allowed_download_url(release.download_url, allow_local=allow_local):
        raise UpdateError("Недопустимый источник обновления: " + release.download_url)
    if not release.sha256:
        raise UpdateError("GitHub не передал SHA-256 архива, обновление отменено.")

    dst_dir = Path(target_dir).resolve() if target_dir else app_dir()
    work_dir = Path(tempfile.mkdtemp(prefix="smart_zapret_update_"))
    os.chmod(str(work_dir), 0o755)
    archive_path = work_dir / "update.tar.gz"
    ext_dir = work_dir / "extracted"
    backup_dir = work_dir / "backup"

    try:
        _report(progress, "Скачивание " + release.tag_name + "…")
        req = urllib.request.Request(
            release.download_url,
            headers={"User-Agent": "Smart-Zapret-Host-Linux/" + core.VERSION},
        )
        try:
            with urllib.request.urlopen(req, timeout=30) as resp, open(archive_path, "wb") as out:
                header_len = resp.headers.get("Content-Length")
                total_expected = release.size if release.size > 0 else (int(header_len) if header_len and header_len.isdigit() else 0)
                downloaded = 0
                last_pct = -1
                while True:
                    chunk = resp.read(65536)
                    if not chunk:
                        break
                    downloaded += len(chunk)
                    if downloaded > MAX_ARCHIVE_SIZE:
                        raise UpdateError("Архив обновления превышает лимит 150 МБ.")
                    out.write(chunk)
                    if total_expected > 0:
                        pct = int((downloaded * 100) / total_expected)
                        if pct != last_pct and pct % 10 == 0:
                            last_pct = pct
                            _report(progress, "Скачивание " + release.tag_name + "… " + str(pct) + "%")
        except UpdateError:
            raise
        except (urllib.error.URLError, TimeoutError, OSError) as exc:
            raise UpdateError("Ошибка скачивания обновления: " + str(exc)) from exc

        with open(archive_path, "rb") as handle:
            if handle.read(2) != b"\x1f\x8b":
                raise UpdateError("Скачанный файл не является корректным .tar.gz архивом.")

        _report(progress, "Проверка SHA-256 архива…")
        actual_sha = _file_sha256(archive_path)
        if actual_sha != release.sha256.lower():
            raise UpdateError("Контрольная сумма SHA-256 обновления не совпала.")

        _report(progress, "Распаковка и проверка файлов…")
        _safe_extract_tar(archive_path, ext_dir)
        src_root = _find_extracted_root(ext_dir)
        _validate_extracted_python(src_root, work_dir)

        _report(progress, "Установка обновления " + release.tag_name + "…")
        if _is_dir_writable(dst_dir):
            _apply_files_in_process(src_root, dst_dir, backup_dir)
        else:
            _apply_files_elevated(src_root, dst_dir, backup_dir, gui=gui)

        return True
    finally:
        shutil.rmtree(str(work_dir), ignore_errors=True)


def restart_gui(target_dir=None):
    """Launch the updated GUI process detached so the current process can exit."""
    dst_dir = Path(target_dir).resolve() if target_dir else app_dir()
    launcher = dst_dir / "smart-zapret-host"
    if launcher.is_file() and os.access(str(launcher), os.X_OK):
        cmd = [str(launcher), "gui"]
    else:
        cmd = [sys.executable, "-E", "-s", "-B", str(dst_dir / "main.py"), "gui"]
    subprocess.Popen(
        cmd,
        cwd=str(dst_dir),
        stdin=subprocess.DEVNULL,
        stdout=subprocess.DEVNULL,
        stderr=subprocess.DEVNULL,
        start_new_session=True,
        close_fds=True,
    )
