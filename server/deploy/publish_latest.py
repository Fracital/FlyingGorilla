#!/usr/bin/env python3
"""Latest-only publisher. No network operations without both confirmation flags."""

import argparse
import fcntl
import os
from pathlib import Path
import re
import shlex
import shutil
import stat
import subprocess
import sys
import tempfile

TARGET = Path("/var/www/pages.eli.gift/fg")
STAGING = Path("/var/lib/fg-publish")
RECEIVER = "/opt/fg-api/publish_latest.py"
MARKER = ".fg-publish-root"
MARKER_CONTENT = "fg-static-only-v1\n"
MAX_FILES = 100000
MAX_BYTES = 8 * 1024 * 1024 * 1024


def require_binary(name):
    if shutil.which(name) is None:
        raise ValueError(f"Required binary is missing: {name}")


def safe_path(path, trusted=False):
    path = Path(path)
    if not path.is_absolute() or ".." in path.parts:
        raise ValueError("An absolute path without traversal is required")
    for component in [*reversed(path.parents), path]:
        info = component.lstat()
        if stat.S_ISLNK(info.st_mode) or not stat.S_ISDIR(info.st_mode):
            raise ValueError(f"Symlink or non-directory path component: {component}")
        if trusted and (info.st_uid not in (0, os.getuid()) or info.st_mode & 0o022):
            raise ValueError(f"Publish path must be owned by root/publisher and not writable by others: {component}")
    return path


def mount_paths():
    def unescape(value):
        return re.sub(r"\\([0-7]{3})", lambda match: chr(int(match[1], 8)), value)
    with open("/proc/self/mountinfo", encoding="utf-8") as stream:
        return [Path(unescape(line.split()[4])) for line in stream]


def validate_tree(root, destination=False):
    def fail_walk(error):
        raise error

    root = safe_path(root)
    if any(mount == root or root in mount.parents for mount in mount_paths()):
        raise ValueError("Build and target trees cannot contain mount points")
    count = 0
    total = 0
    for directory, dirs, files in os.walk(root, followlinks=False, onerror=fail_walk):
        for name in dirs + files:
            path = Path(directory) / name
            relative = path.relative_to(root)
            if any(ord(char) < 32 or ord(char) == 127 for char in name) or "\\" in name:
                raise ValueError("Control characters/backslashes are not allowed in build names")
            info = path.lstat()
            if stat.S_ISLNK(info.st_mode) or not (stat.S_ISDIR(info.st_mode) or stat.S_ISREG(info.st_mode)):
                raise ValueError(f"Only regular files and directories are allowed: {relative}")
            if stat.S_ISREG(info.st_mode) and info.st_nlink != 1:
                raise ValueError(f"Hard links are not allowed: {relative}")
            if relative.parts[0].lower() == "api" or name.lower().endswith((".db", ".sqlite", ".sqlite3", ".db-wal", ".db-shm")):
                raise ValueError(f"API/database files do not belong in a static build: {relative}")
            if name.startswith(".") and not (destination and relative == Path(MARKER)):
                raise ValueError(f"Hidden files are not allowed: {relative}")
            if destination and (info.st_uid not in (0, os.getuid()) or info.st_mode & 0o022):
                raise ValueError(f"Target contains files writable by untrusted users: {relative}")
            count += 1
            total += info.st_size if stat.S_ISREG(info.st_mode) else 0
            if count > MAX_FILES or total > MAX_BYTES:
                raise ValueError("Build exceeds 100000 entries or 8 GiB")
    if not (root / "index.html").is_file() or not (root / "Build").is_dir():
        raise ValueError("Build must contain index.html and a Build directory")
    if not any(path.is_file() for path in (root / "Build").rglob("*")):
        raise ValueError("Build directory is empty")
    return root


def select_build(source):
    if ".." in Path(os.path.expanduser(source)).parts:
        raise ValueError("Source traversal is not allowed")
    source = safe_path(Path(os.path.abspath(os.path.expanduser(source))))
    candidates = []
    current = source
    for _ in range(5):
        if (current / "index.html").is_file() and (current / "Build").is_dir():
            candidates.append(current)
        nested = current / "meal"
        if not nested.exists() and not nested.is_symlink():
            break
        current = safe_path(nested)
    if len(candidates) != 1:
        raise ValueError("Expected exactly one build at source or nested meal/ (maximum depth 4)")
    return validate_tree(candidates[0])


def validate_target():
    safe_path(TARGET, trusted=True)
    marker = TARGET / MARKER
    info = marker.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_nlink != 1 or marker.read_text() != MARKER_CONTENT:
        raise ValueError("Target is not explicitly marked as a dedicated static-only publish root")
    validate_tree(TARGET, destination=True)


def stage_path(identifier):
    if not re.fullmatch(r"upload-[a-z0-9_]{8,32}", identifier):
        raise ValueError("Invalid staging identifier")
    safe_path(STAGING, trusted=True)
    path = safe_path(STAGING / identifier, trusted=True)
    if path.stat().st_uid != os.getuid() or stat.S_IMODE(path.stat().st_mode) != 0o700:
        raise ValueError("Staging directory must be private and owned by the publisher")
    return path


def prepare():
    require_binary("rsync")
    safe_path(STAGING, trusted=True)
    validate_target()
    path = Path(tempfile.mkdtemp(prefix="upload-", dir=STAGING))
    (path / "build").mkdir(mode=0o700)
    return path.name


def publish(identifier):
    require_binary("rsync")
    staging = stage_path(identifier)
    source = validate_tree(staging / "build")
    lock_flags = os.O_CREAT | os.O_RDWR | os.O_NOFOLLOW
    lock = os.open(STAGING / ".publish.lock", lock_flags, 0o600)
    try:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        validate_target()
        maintenance = STAGING / "maintenance"
        descriptor = os.open(maintenance, os.O_CREAT | os.O_EXCL | os.O_WRONLY | os.O_NOFOLLOW, 0o644)
        os.close(descriptor)
        try:
            subprocess.run([
            "rsync", "-rtc", "--delete-delay", "--delay-updates",
            "--chmod=Du=rwx,Dgo=rx,Fu=rw,Fgo=r", "--no-owner", "--no-group",
            f"--filter=P /{MARKER}", f"--exclude=/{MARKER}",
            "--", str(source) + "/", str(TARGET) + "/",
            ], check=True)
        finally:
            maintenance.unlink()
        validate_target()
        shutil.rmtree(staging)
    finally:
        os.close(lock)


def ssh_command(host, *arguments):
    remote = shlex.join(["setpriv", "--reuid=1000", "--regid=1000", "--clear-groups", "python3", RECEIVER, *arguments, "--deploy", "--confirm-latest-only"])
    return ["ssh", "-oBatchMode=yes", "-oStrictHostKeyChecking=yes", host, remote]


def deploy(source, host):
    for binary in ("ssh", "rsync", "node"):
        require_binary(binary)
    with tempfile.TemporaryDirectory(prefix="fg-build-") as directory:
        snapshot = Path(directory) / "build"
        shutil.copytree(source, snapshot, symlinks=True, ignore=shutil.ignore_patterns("*BurstDebugInformation_DoNotShip*"))
        validate_tree(snapshot)
        subprocess.run(["node", str(Path(__file__).with_name("prepare_build.cjs")), str(snapshot)], check=True)
        validate_tree(snapshot)
        prepared = subprocess.run(ssh_command(host, "--receive-prepare"), check=True, text=True, capture_output=True)
        identifier = prepared.stdout.strip()
        if not re.fullmatch(r"upload-[a-z0-9_]{8,32}", identifier):
            raise ValueError("Receiver returned an invalid staging identifier")
        destination = f"{host}:{STAGING}/{identifier}/build/"
        subprocess.run([
            "rsync", "-rt", "--protect-args", "--chmod=Du=rwx,Dgo=,Fu=rw,Fgo=",
            "--rsync-path=setpriv --reuid=1000 --regid=1000 --clear-groups rsync",
            "-e", "ssh -oBatchMode=yes -oStrictHostKeyChecking=yes",
            "--", str(snapshot) + "/", destination,
        ], check=True)
        subprocess.run(ssh_command(host, "--receive-publish", identifier), check=True)


def main(arguments=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", default="~/Downloads/gorillagame/meal")
    parser.add_argument("--host", default="giftshop")
    parser.add_argument("--deploy", action="store_true")
    parser.add_argument("--confirm-latest-only", action="store_true")
    receiver = parser.add_mutually_exclusive_group()
    receiver.add_argument("--receive-prepare", action="store_true")
    receiver.add_argument("--receive-publish")
    args = parser.parse_args(arguments)
    if args.deploy != args.confirm_latest_only:
        parser.error("Both --deploy and --confirm-latest-only are required for remote changes")
    if not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9_.@-]*", args.host):
        parser.error("Invalid SSH host alias")
    if args.receive_prepare or args.receive_publish:
        if not args.deploy:
            parser.error("Receiver operations require both confirmation flags")
        if args.receive_prepare:
            print(prepare())
        else:
            publish(args.receive_publish)
        return 0
    source = select_build(args.source)
    if not args.deploy:
        print(f"DRY RUN: validated {source}; target {args.host}:{TARGET}; no network operations")
        return 0
    deploy(source, args.host)
    print("Published latest build only; no build archive retained")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (ValueError, OSError, subprocess.CalledProcessError) as error:
        print(f"Publish stopped: {error}. No automatic retry; inspect staging manually before cleanup.", file=sys.stderr)
        sys.exit(1)
