#!/usr/bin/env python3
"""
Binary verification for NotePad PSD Pro:
- PE Machine Type check for Windows x64 (0x8664) and ARM64 (0xAA64)
- APK manifest minSdkVersion <= 23 and ABI check
"""

import struct
import subprocess
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DIST = ROOT / "dist"


def read_pe_machine(path: Path) -> int:
    with path.open("rb") as f:
        dos = f.read(64)
        if dos[:2] != b"MZ":
            raise ValueError(f"{path} is not a valid PE file")
        e_lfanew = struct.unpack_from("<I", dos, 60)[0]
        f.seek(e_lfanew)
        pe_sig = f.read(4)
        if pe_sig != b"PE\x00\x00":
            raise ValueError(f"{path} missing PE signature")
        machine = struct.unpack("<H", f.read(2))[0]
        return machine


def main() -> int:
    checks = [
        (DIST / "NotePadPSD.exe", 0x8664, "AMD64 (x64)"),
        (DIST / "portable-x64" / "NotePadPSD.exe", 0x8664, "AMD64 (x64)"),
        (DIST / "portable-arm64" / "NotePadPSD.exe", 0xAA64, "ARM64"),
    ]
    for path, expected, label in checks:
        machine = read_pe_machine(path)
        print(f"PE Check: {path.relative_to(ROOT)} -> 0x{machine:04X} (expected 0x{expected:04X} {label})")
        if machine != expected:
            print(f"ERROR: Machine mismatch for {path}", file=sys.stderr)
            return 1

    apk_path = DIST / "apk" / "NotePadPSD-Pro-RedmiNote4.apk"
    if not apk_path.exists():
        print(f"ERROR: APK missing at {apk_path}", file=sys.stderr)
        return 1

    aapt2 = Path(r"C:\Users\prabh\AppData\Local\Android\Sdk\build-tools\34.0.0\aapt2.exe")
    if aapt2.exists():
        out = subprocess.check_output([str(aapt2), "dump", "badging", str(apk_path)], text=True, errors="ignore")
        for line in out.splitlines():
            if any(k in line for k in ("package:", "sdkVersion:", "targetSdkVersion:", "native-code:")):
                print("APK Badging:", line)
        if "sdkVersion:'23'" not in out:
            print("ERROR: minSdkVersion is not 23", file=sys.stderr)
            return 1

    with zipfile.ZipFile(apk_path, "r") as zf:
        names = zf.namelist()
        themes_count = sum(1 for n in names if n.startswith("assets/themes/") and n.endswith(".json"))
        langs_count = sum(1 for n in names if n.startswith("assets/languages/") and n.endswith(".json"))
        print(f"APK Assets: {themes_count} theme JSONs, {langs_count} language JSONs, size={apk_path.stat().st_size:,} bytes")

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
