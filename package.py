"""Build a reproducible Thunderstore ZIP from the five release files."""
from hashlib import sha256
from io import BytesIO
import json
from pathlib import Path
from struct import unpack_from
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED

root = Path(__file__).resolve().parent
name = "OathforgeBetterChest"
version = "1.0.0"
expected = {
    "name": name,
    "version_number": version,
    "website_url": "https://github.com/valoathbrothers/Oathforge-Better-Chest",
    "dependencies": ["denikson-BepInExPack_Valheim-5.4.2360"],
}
files = {
    "manifest.json": (root / "manifest.json").read_bytes(),
    "README.md": (root / "THUNDERSTORE.md").read_bytes(),
    "CHANGELOG.md": (root / "CHANGELOG.md").read_bytes(),
    "icon.png": (root / "icon.png").read_bytes(),
    f"plugins/{name}.dll": (root / "build" / f"{name}.dll").read_bytes(),
}
for path, data in files.items():
    if path.endswith((".md", ".json")):
        text = data.decode("utf-8")
        if not text.strip() or text.startswith("\ufeff"):
            raise ValueError(f"Invalid text in {path}")
info = json.loads(files["manifest.json"])
description = info.pop("description")
if info != expected or not isinstance(description, str) or not 1 <= len(description) <= 250 or len(description.splitlines()) != 1:
    raise ValueError("Unexpected manifest")
icon = files["icon.png"]
if not icon.startswith(b"\x89PNG\r\n\x1a\n") or unpack_from(">II", icon, 16) != (256, 256):
    raise ValueError("Expected a 256 by 256 PNG icon")
dll = files[f"plugins/{name}.dll"]
if not dll.startswith(b"MZ") or any(marker in dll for marker in (b"OfflineChecks", b"\\Users\\", b"Mono.Cecil")):
    raise ValueError("Unexpected plugin contents")

stream = BytesIO()
with ZipFile(stream, "w") as archive:
    for path, data in files.items():
        entry = ZipInfo(path, (2026, 12, 27, 0, 0, 0))
        entry.create_system = 3
        entry.external_attr = 0o100644 << 16
        archive.writestr(entry, data, compress_type=ZIP_DEFLATED, compresslevel=9)
target = root / "dist" / f"{name}-{version}.zip"
target.parent.mkdir(exist_ok=True)
target.write_bytes(stream.getvalue())
with ZipFile(target) as archive:
    if archive.testzip() or archive.namelist() != list(files) or any(archive.read(k) != v for k, v in files.items()):
        raise ValueError("ZIP readback failed")
print("Verified", target.name, sha256(target.read_bytes()).hexdigest().upper())
