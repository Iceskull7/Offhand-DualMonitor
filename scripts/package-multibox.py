"""Package a freshly compiled fork Companion for a portable Windows release."""

import argparse
import hashlib
import re
import zipfile
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("tag", help="Stable fork release tag, e.g. v1.0.0")
    parser.add_argument("executable", type=Path, help="Output of Companion/build.bat")
    parser.add_argument("destination", type=Path)
    args = parser.parse_args()
    component = r"(?:0|[1-9][0-9]*)"
    if not re.fullmatch(rf"v{component}\.{component}\.{component}", args.tag):
        parser.error("Expected a stable vMAJOR.MINOR.PATCH tag without leading zeroes")

    args.destination.mkdir(parents=True, exist_ok=True)
    archive = args.destination / f"Offhand-Companion-{args.tag[1:]}.zip"
    with zipfile.ZipFile(archive, "w", compression=zipfile.ZIP_DEFLATED) as package:
        package.write(args.executable, "Offhand.exe")
        package.write(ROOT / "Companion/LICENSE", "LICENSE")
        package.write(ROOT / "Companion/MULTIBOX.md", "README.md")

    with zipfile.ZipFile(archive) as package:
        if package.read("Offhand.exe") != args.executable.read_bytes() or package.testzip():
            raise RuntimeError("The portable archive failed verification")

    digest = hashlib.sha256(archive.read_bytes()).hexdigest()
    (archive.parent / "checksums-sha256.txt").write_text(
        f"{digest}  {archive.name}\n", encoding="ascii"
    )


if __name__ == "__main__":
    main()
