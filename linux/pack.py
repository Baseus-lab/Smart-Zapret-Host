"""Build the portable Linux archive using the standard library only."""
import gzip
import hashlib
import io
from pathlib import Path
import sys
import tarfile

SOURCE = Path(__file__).resolve().parent / "app"
FILES = ("smart-zapret-host", "install.sh", "main.py", "core.py", "ui.py", "session.py", "README.md")
NAME = "Smart-Zapret-Host-v2.9.6-linux-r2"


def build(dest):
    dest.mkdir(exist_ok=True, parents=True)
    path = dest / (NAME + ".tar.gz")
    with path.open("wb") as stream, gzip.GzipFile(filename="", mode="wb", fileobj=stream, mtime=0) as zipped:
        with tarfile.open(fileobj=zipped, mode="w", format=tarfile.USTAR_FORMAT) as tar:
            for filename in FILES:
                data = (SOURCE / filename).read_text(encoding="utf-8").encode("utf-8")
                info = tarfile.TarInfo(NAME + "/" + filename)
                info.mode = 0o755 if filename in ("smart-zapret-host", "install.sh") else 0o644
                info.size = len(data)
                tar.addfile(info, io.BytesIO(data))
    print(hashlib.sha256(path.read_bytes()).hexdigest(), path)
    return path


if __name__ == "__main__":
    build(Path(sys.argv[1] if len(sys.argv) > 1 else "dist"))
