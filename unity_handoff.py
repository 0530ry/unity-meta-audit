"""Verify the bytes of a Unity project handoff, without opening Unity or extracting ZIPs."""
import argparse
import hashlib
import json
import os
import re
import stat
import sys
import unicodedata
import zipfile
from pathlib import Path

VERSION = "0.6.0"
ROOTS = {"Assets", "Packages", "ProjectSettings"}
REQUIRED = {"Packages/manifest.json", "ProjectSettings/ProjectVersion.txt"}
CHUNK = 1024 * 1024
DEFAULT_LIMIT = 20 * 1024**3

def parts(name):
    if not isinstance(name, str) or "\\" in name or "\x00" in name:
        raise ValueError("Unsupported path in inventory")
    p = name.split("/")
    if any(not x or x in (".", "..") or ":" in x for x in p):
        raise ValueError("Unsafe or unsupported path: " + repr(name))
    return p

def portable_key(name):
    return "/".join(unicodedata.normalize("NFC", x).casefold() for x in parts(name))

def check_names(names):
    seen = {}
    for name in sorted(names):
        p = parts(name)
        for i in range(1, len(p) + 1):
            prefix = "/".join(p[:i])
            key = portable_key(prefix)
            if key in seen and seen[key] != prefix:
                raise ValueError("Case/Unicode path collision: " + repr(seen[key]) + " / " + repr(prefix))
            seen[key] = prefix

def digest(stream, budget):
    h, count = hashlib.sha256(), 0
    while True:
        data = stream.read(CHUNK)
        if not data:
            break
        count += len(data)
        if count > budget:
            raise ValueError("Uncompressed byte limit exceeded")
        h.update(data)
    return {"bytes": count, "sha256": h.hexdigest()}

def linked(path):
    s = path.lstat()
    return stat.S_ISLNK(s.st_mode) or bool(getattr(s, "st_file_attributes", 0) & 0x400)

def snapshot(root, limit=DEFAULT_LIMIT):
    root = Path(root)
    if linked(root) or not root.is_dir():
        raise ValueError("Project root must be a real directory")
    files = {}
    remaining = limit
    def walk_error(exc):
        raise exc
    for section in sorted(ROOTS):
        base = root / section
        if linked(base) or not base.is_dir():
            raise ValueError("Missing or linked project directory: " + section)
        for folder, dirs, names in os.walk(base, followlinks=False, onerror=walk_error):
            for name in sorted(dirs + names):
                path = Path(folder) / name
                if linked(path):
                    raise ValueError("Linked entry: " + path.relative_to(root).as_posix())
            for name in sorted(names):
                path = Path(folder) / name
                rel = path.relative_to(root).as_posix()
                parts(rel)
                before = path.stat()
                if not stat.S_ISREG(before.st_mode):
                    raise ValueError("Not a regular file: " + rel)
                if before.st_size > remaining:
                    raise ValueError("Source byte limit exceeded")
                with path.open("rb") as stream:
                    result = digest(stream, remaining)
                after = path.stat()
                if (before.st_size, before.st_mtime_ns) != (after.st_size, after.st_mtime_ns) or result["bytes"] != before.st_size:
                    raise ValueError("File changed during snapshot: " + rel)
                files[rel] = result
                remaining -= result["bytes"]
    check_names(files)
    if not REQUIRED.issubset(files):
        raise ValueError("ProjectVersion.txt or manifest.json missing")
    return {"schema": 1, "files": dict(sorted(files.items()))}

def load_manifest(path):
    with open(path, encoding="utf-8-sig") as stream:
        data = json.load(stream)
    if not isinstance(data, dict) or data.get("schema") != 1 or not isinstance(data.get("files"), dict):
        raise ValueError("Unsupported manifest schema")
    files = data["files"]
    for name, record in files.items():
        if parts(name)[0] not in ROOTS or "/" not in name or not isinstance(record, dict):
            raise ValueError("Invalid manifest entry")
        if type(record.get("bytes")) is not int or record["bytes"] < 0 or not isinstance(record.get("sha256"), str) or not re.fullmatch(r"[a-f0-9]{64}", record["sha256"]):
            raise ValueError("Invalid manifest digest or length")
    check_names(files)
    if not REQUIRED.issubset(files):
        raise ValueError("Incomplete manifest")
    return files

def verify(archive, expected, limit=DEFAULT_LIMIT):
    """Compare core project files with trusted sender manifest; never extract."""
    with zipfile.ZipFile(archive) as z:
        entries, names, file_names = {}, set(), set()
        for info in z.infolist():
            name = info.filename.rstrip("/") if info.is_dir() else info.filename
            parts(name)
            if name in names:
                raise ValueError("Duplicate ZIP entry: " + repr(name))
            names.add(name)
            if stat.S_ISLNK(info.external_attr >> 16):
                raise ValueError("ZIP contains a symbolic link: " + repr(name))
            if not info.is_dir():
                file_names.add(name)
                entries[name] = info
        check_names(names)
        for name in names:
            p = parts(name)
            if any("/".join(p[:i]) in file_names for i in range(1, len(p))):
                raise ValueError("ZIP file/directory conflict: " + repr(name))
        marker = "ProjectSettings/ProjectVersion.txt"
        candidates = [n[:-len(marker)] for n in entries if n == marker or n.endswith("/" + marker)]
        if len(candidates) != 1:
            raise ValueError("ZIP must contain exactly one identifiable Unity project")
        prefix = candidates[0]
        selected = {n[len(prefix):]: v for n, v in entries.items()
                    if n.startswith(prefix) and n[len(prefix):].split("/")[0] in ROOTS
                    and "/" in n[len(prefix):]}
        missing = sorted(set(expected) - set(selected))
        extra = sorted(set(selected) - set(expected))
        changed, matched = [], 0
        remaining = limit
        for name in sorted(set(expected) & set(selected)):
            info = selected[name]
            record = expected[name]
            if info.file_size != record["bytes"]:
                changed.append(name)
                continue
            if info.file_size > remaining:
                raise ValueError("Verification byte limit exceeded")
            with z.open(info) as stream:
                actual = digest(stream, remaining)
            remaining -= actual["bytes"]
            if actual == record:
                matched += 1
            else:
                changed.append(name)
        return {"ok": not (missing or extra or changed), "matched": matched,
                "missing": missing, "extra": extra, "changed": changed,
                "ignored_outside_core": len(entries) - len(selected)}

def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--version", action="version", version=VERSION)
    sub = parser.add_subparsers(dest="command", required=True)
    for cmd in ("snapshot", "verify"):
        p = sub.add_parser(cmd)
        p.add_argument("path", type=Path)
        p.add_argument("--max-bytes", type=int, default=DEFAULT_LIMIT)
        if cmd == "verify":
            p.add_argument("manifest", type=Path)
    args = parser.parse_args(argv)
    try:
        if args.max_bytes <= 0:
            raise ValueError("--max-bytes must be positive")
        if args.command == "snapshot":
            data = snapshot(args.path, args.max_bytes)
            code = 0
        else:
            data = verify(args.path, load_manifest(args.manifest), args.max_bytes)
            code = 0 if data["ok"] else 1
        print(json.dumps(data, ensure_ascii=True, indent=2, sort_keys=True))
        return code
    except (OSError, ValueError, RuntimeError, zipfile.BadZipFile, NotImplementedError) as exc:
        print("Handoff check failed: " + str(exc), file=sys.stderr)
        return 2

if __name__ == "__main__":
    raise SystemExit(main())
