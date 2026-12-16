#!/usr/bin/env python3
"""Lists a FastDL folder for Eternal Sync.

Writes eternal-sync.json at the root of the folder, with the size and SHA-256 of every file
players download, and a .zst copy next to the bigger ones. The .bz2 files the game uses stay
as they are.

    eternal-sync.py /path/to/fastdl --name "My server"
    eternal-sync.py --check https://fastdl.example.com/

Only new and changed files are read again. Python 3.9 or newer; zstd is optional.
"""
import argparse
import bz2
import concurrent.futures
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path

LIST = "eternal-sync.json"
CACHE = ".eternal-sync-cache.json"
# What the launcher accepts. Anything else in the folder is left out of the list.
TYPES = {
    "maps": {".bsp"},
    "materials": {".vmt", ".vtf"},
    "models": {".mdl", ".vvd", ".vtx", ".phy", ".ani"},
    "particles": {".pcf"},
    "sound": {".wav", ".mp3", ".ogg"},
}
MAX_FILE = 2 * 1024 ** 3
MAX_FILES = 50_000
ZSTD_FROM = 256 * 1024
CHUNK = 1024 * 1024


def accepted(rel):
    parts = rel.split("/")
    return (len(parts) > 1
            and len(rel) < 200
            and os.path.splitext(rel)[1].lower() in TYPES.get(parts[0], ())
            and not re.search(r'[\x00-\x1f<>:"|?*\\]', rel)
            and all(p == p.strip(" .") and p for p in parts))


def sources(root):
    """Path in the game -> file on the FastDL. The .bz2 wins: it's what the game asks for first."""
    found, skipped = {}, []
    for folder, _, names in os.walk(root):
        for name in names:
            file = Path(folder, name)
            rel = file.relative_to(root).as_posix()
            if rel.endswith(".zst") or rel.startswith(".") or rel == LIST:
                continue
            packed = rel.endswith(".bz2")
            target = rel[:-4] if packed else rel
            if not accepted(target):
                if target.split("/")[0] in TYPES:
                    skipped.append(rel)
            elif packed or target not in found:
                found[target] = file
    return found, skipped


def read(file):
    return bz2.open(file, "rb") if file.suffix == ".bz2" else open(file, "rb")


def describe(root, rel, source, level):
    digest, size = hashlib.sha256(), 0
    copy = root / (rel + ".zst")
    part = root / (rel + ".zst.part")
    with read(source) as data:
        chunk = data.read(CHUNK)
        packer = None
        if level and len(chunk) >= ZSTD_FROM:
            packer = subprocess.Popen(["zstd", "-q", "-f", f"-{level}", "-o", str(part)], stdin=subprocess.PIPE)
        try:
            while chunk:
                digest.update(chunk)
                size += len(chunk)
                if size > MAX_FILE:
                    raise ValueError("bigger than 2 GB")
                if packer:
                    packer.stdin.write(chunk)
                chunk = data.read(CHUNK)
        finally:
            if packer:
                packer.stdin.close()
                code = packer.wait()
    entry = {"path": rel, "size": size, "sha256": digest.hexdigest()}
    if packer and code == 0:
        os.chmod(part, source.stat().st_mode & 0o777)
        os.replace(part, copy)
        entry.update(pack="zst", bytes=copy.stat().st_size)
    else:
        part.unlink(missing_ok=True)
        entry.update(pack="bz2" if source.suffix == ".bz2" else "", bytes=source.stat().st_size)
    return entry


def write_json(file, value):
    part = file.with_name(file.name + ".part")
    part.write_text(json.dumps(value, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
    os.replace(part, file)


def build(args):
    root = Path(args.folder).resolve()
    if not root.is_dir():
        sys.exit(f"{root} is not a folder")
    found, skipped = sources(root)
    if not found:
        sys.exit(f"nothing to list in {root}: it needs maps/, materials/, models/, sound/ or particles/ inside")
    if len(found) > MAX_FILES:
        sys.exit(f"{len(found)} files, and the launcher takes up to {MAX_FILES}")
    lower = {}
    for rel in found:
        if (other := lower.setdefault(rel.lower(), rel)) != rel:
            sys.exit(f"{other} and {rel} are the same file on Windows: keep one of them")

    level = 0 if args.no_zstd or not shutil.which("zstd") else args.level
    if not level and not args.no_zstd:
        print("zstd isn't installed: the list uses the files as they are, which takes players longer to unpack")
    try:
        cache = json.loads((root / CACHE).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        cache = {}

    entries, stamps, work = {}, {}, {}
    for rel, source in found.items():
        info = source.stat()
        stamps[rel] = [source.name, info.st_size, info.st_mtime_ns, bool(level)]
        old = cache.get(rel)
        if old and old["stamp"] == stamps[rel] and (old["entry"]["pack"] != "zst" or (root / (rel + ".zst")).is_file()):
            entries[rel] = old["entry"]
        else:
            work[rel] = source

    failed = []
    with concurrent.futures.ThreadPoolExecutor(args.jobs) as pool:
        jobs = {pool.submit(describe, root, rel, source, level): rel for rel, source in work.items()}
        for done, job in enumerate(concurrent.futures.as_completed(jobs), 1):
            rel = jobs[job]
            try:
                entries[rel] = job.result()
            except (OSError, EOFError, ValueError) as error:
                failed.append(rel)
                print(f"left out {rel}: {error}", file=sys.stderr)
            if sys.stdout.isatty():
                print(f"\r{done}/{len(jobs)}", end="", flush=True)
    if work and sys.stdout.isatty():
        print()

    files = [entries[rel] for rel in sorted(entries)]
    write_json(root / CACHE, {rel: {"stamp": stamps[rel], "entry": entries[rel]} for rel in entries})
    write_json(root / LIST, {"format": 1, "name": args.name, "files": files})
    for copy in root.rglob("*.zst"):
        rel = copy.relative_to(root).as_posix()[:-4]
        if rel.split("/")[0] in TYPES and entries.get(rel, {}).get("pack") != "zst":
            copy.unlink()

    for rel in skipped[:10]:
        print(f"not listed, the game doesn't take this type from servers: {rel}")
    if len(skipped) > 10:
        print(f"... and {len(skipped) - 10} more")
    print(f"{LIST}: {len(files)} files ({len(work) - len(failed)} read now), "
          f"{sum(f['size'] for f in files) / 2 ** 30:.2f} GB in the game, "
          f"{sum(f['bytes'] for f in files) / 2 ** 30:.2f} GB to download")
    return 1 if failed else 0


class _NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        raise urllib.error.HTTPError(req.full_url, code, f"redirects aren't followed ({code} -> {newurl})", headers, fp)


def check(args):
    base = args.check if args.check.endswith("/") else args.check + "/"
    parts = urllib.parse.urlsplit(base)
    if parts.scheme != "https" or ":" in parts.netloc or not re.search(r"\.[a-z]{2,}$", parts.hostname or "", re.I):
        sys.exit("the address has to be https://<domain>/ without a port or raw IP")
    opener = urllib.request.build_opener(_NoRedirect)

    def ask(url, method="GET"):
        request = urllib.request.Request(url, method=method, headers={"User-Agent": "eternal-sync-check"})
        return opener.open(request, timeout=20)

    try:
        with ask(base + LIST) as answer:
            files = json.load(answer)["files"]
    except (OSError, ValueError, KeyError) as error:
        sys.exit(f"{base + LIST}: {error}")

    def look(entry):
        suffix = "." + entry["pack"] if entry["pack"] else ""
        url = base + urllib.parse.quote(entry["path"]) + suffix + "?v=" + entry["sha256"][:12]
        for attempt in range(3):
            try:
                with ask(url, "HEAD") as answer:
                    size = answer.headers.get("Content-Length")
                    return None if size in (None, str(entry["bytes"])) else f"{size} bytes, the list says {entry['bytes']}"
            except urllib.error.HTTPError as error:
                return f"HTTP {error.code}"
            except OSError as error:
                problem = str(error)
        return problem

    bad = 0
    with concurrent.futures.ThreadPoolExecutor(16) as pool:
        for entry, problem in zip(files, pool.map(look, files)):
            if problem:
                bad += 1
                print(f"{entry['path']}: {problem}")
    print(f"{len(files) - bad} of {len(files)} files are ready to download")
    return 1 if bad else 0


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("folder", nargs="?", help="the FastDL folder, the one with maps/ and materials/ inside")
    parser.add_argument("--name", default="", help="your server's name, shown while it downloads")
    parser.add_argument("--jobs", type=int, default=max(1, (os.cpu_count() or 2) // 2), help="files read at the same time")
    parser.add_argument("--level", type=int, default=12, choices=range(1, 20), metavar="1-19", help="zstd level (default 12)")
    parser.add_argument("--no-zstd", action="store_true", help="don't make .zst copies")
    parser.add_argument("--check", metavar="URL", help="check that everything in the published list downloads")
    args = parser.parse_args()
    if args.check:
        return check(args)
    if not args.folder:
        parser.error("give the FastDL folder, or --check with its address")
    return build(args)


if __name__ == "__main__":
    sys.exit(main())
