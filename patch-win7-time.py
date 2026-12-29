import os
import sys

target_dir = sys.argv[1]
pairs = [
    (
        b"GetSystemTimePreciseAsFileTime",
        b"GetSystemTimeAsFileTime\x00\x00\x00\x00\x00\x00\x00",
    ),
    (
        "GetSystemTimePreciseAsFileTime".encode("utf-16le"),
        ("GetSystemTimeAsFileTime" + "\x00" * 7).encode("utf-16le"),
    ),
]

for root, _, files in os.walk(target_dir):
    for name in sorted(files):
        if not name.lower().endswith((".exe", ".dll")):
            continue
        path = os.path.join(root, name)
        with open(path, "rb") as f:
            data = f.read()
        changed = 0
        for old, new in pairs:
            count = data.count(old)
            if count:
                data = data.replace(old, new)
                changed += count
        if changed:
            with open(path, "wb") as f:
                f.write(data)
            print(f"[win7-patch] {path}: {changed}")
