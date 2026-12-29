"""Offline verification of the four public Untypo 0.9.0 downloads. Python 3.9+."""
import argparse
from hashlib import sha256
from pathlib import Path
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[1]
COMMIT = "167b7b756dbd7f1524d9ca8613aafa689a43321f"
MANIFEST = "46d0649bda6aaa565e3d1f5de540e31167c4fec4239cb0b85f1b50a7b68244fe"
BROWSER = "Untypo-Browser-0.9.0.zip"
PORTABLE = "Untypo-Portable-0.9.0-x64.zip"
SETUP = "Untypo-Setup-0.9.0-x64.exe"


def require(condition, description):
    if not condition:
        raise SystemExit("FAIL " + description)
    print("OK", description)


def verify(folder, source):
    manifest = (folder / "SHA256SUMS.txt").read_bytes()
    require(sha256(manifest).hexdigest() == MANIFEST, "SHA256SUMS.txt " + MANIFEST)
    lines = manifest.decode("ascii").splitlines()
    for name in (BROWSER, PORTABLE, SETUP):
        digest = sha256((folder / name).read_bytes()).hexdigest()
        require(digest + "  " + name in lines, name + " " + digest)

    # Do not execute downloaded programs or extract the archives.
    require((folder / PORTABLE).read_bytes() in (folder / SETUP).read_bytes(),
            "Setup embeds the exact Portable ZIP")
    with ZipFile(folder / PORTABLE) as archive:
        require(archive.testzip() is None, "Portable CRC")
        require(("0.9.0+" + COMMIT).encode("utf-16-le") in archive.read("untypo.exe"),
                "Desktop version metadata references " + COMMIT)
    with ZipFile(folder / BROWSER) as archive:
        files = {f.name: f for f in (source / "browser").iterdir() if f.is_file()}
        for name in ("LICENSE", "NOTICE", "RELEASE_NOTES.md", "RELEASE_NOTES.ru.md", "THIRD_PARTY_NOTICES.md"):
            files[name] = source / name
        require(sorted(archive.namelist()) == sorted(files), "Browser file list")
        for name, path in sorted(files.items()):
            require(archive.read(name) == path.read_bytes(), "Browser matches source: " + name)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path, help="Directory with all four downloaded files")
    parser.add_argument("--source", type=Path, default=ROOT, help="Untypo v0.9.0 source directory")
    args = parser.parse_args()
    verify(args.folder, args.source)
