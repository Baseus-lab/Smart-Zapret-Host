"""Apply the public APK signing block made offline on the owner's machine."""
import base64
import hashlib
import json
from pathlib import Path
import struct

stamp = json.loads(Path("android-check/signature.json").read_text())
raw = Path("unsigned.apk").read_bytes()
source = Path("Smart-Zapret-Host-v2.9.6-android-source.zip").read_bytes()
assert hashlib.sha256(raw).hexdigest() == stamp["unsigned"]
assert hashlib.sha256(source).hexdigest() == stamp["source"]
assert raw[-22:-18] == b"PK\x05\x06"
start = struct.unpack_from("<I",raw,len(raw)-6)[0]
block = base64.b64decode(stamp["block"],validate=True)
apk = raw[:start] + block + raw[start:-6] + struct.pack("<I", start+len(block)) + raw[-2:]
assert hashlib.sha256(apk).hexdigest() == stamp["signed"]
Path("Smart-Zapret-Host-v2.9.6-android.apk").write_bytes(apk)

# The Windows updater considers every non-installer ZIP a Windows update.
import io
import tarfile
import zipfile
from pathlib import PurePosixPath
with zipfile.ZipFile(io.BytesIO(source)) as z, tarfile.open(
        "Smart-Zapret-Host-v2.9.6-android-source.tar.gz","w:gz") as tar:
    for item in z.infolist():
        path = PurePosixPath(item.filename)
        assert not path.is_absolute() and ".." not in path.parts
        if not item.is_dir():
            entry = tarfile.TarInfo(item.filename)
            entry.mode = 0o755 if item.external_attr >> 16 & 0o111 else 0o644
            entry.size = item.file_size
            with z.open(item) as f:
                tar.addfile(entry, f)

