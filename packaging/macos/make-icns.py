#!/usr/bin/env python3
"""Builds YAPA2.icns from the PNG icons in YAPA.Avalonia/Assets, with nothing but the standard library.

An .icns file is a header ('icns', total length) and a list of (type, length, PNG bytes) entries; macOS reads
PNG data for every type below. Run it again after changing the icons:  python3 packaging/macos/make-icns.py
"""
import struct
from pathlib import Path

repo = Path(__file__).resolve().parents[2]
assets = repo / "YAPA.Avalonia" / "Assets"
# (icns type, source PNG size): the 1x and 2x slots macOS looks for, from the sizes we have.
entries = [
    (b"icp4", 16), (b"icp5", 32), (b"ic11", 32),   # 16, 32, 16@2x
    (b"ic07", 128), (b"ic08", 256), (b"ic13", 256),  # 128, 256, 128@2x
    (b"ic09", 512), (b"ic14", 512),                 # 512, 256@2x
]
body = b""
for kind, size in entries:
    data = (assets / f"yapa2_{size}.png").read_bytes()
    body += kind + struct.pack(">I", len(data) + 8) + data
out = repo / "packaging" / "macos" / "YAPA2.icns"
out.write_bytes(b"icns" + struct.pack(">I", len(body) + 8) + body)
print(f"wrote {out.relative_to(repo)} ({out.stat().st_size} bytes)")
