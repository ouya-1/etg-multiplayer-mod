"""Review-scoped Git synchronization with an outgoing-history safety check."""

import argparse
import os
from pathlib import Path, PurePosixPath
import re
import subprocess
import sys


REMOTE = "origin"
BRANCH = "main"
REMOTE_URLS = {
    "http://192.168.5.4:51873/admin/etg-multiplayer-mod.git",
    "ssh://git@192.168.5.4:51874/admin/etg-multiplayer-mod.git",
}
LEDGER = "local/sync-implementation-20261009-084000"
PROPOSAL = LEDGER + "/pi-shot-next-20261011-190935-083"
ROOT_FILES = {
    ".gitignore", ".gitattributes", "build_and_run.ps1", "codegraph.json",
    "refactor_v2.py", "refactor_v3.py",
}
ROOT_DIRS = {"src", "tools", "docs", "native", "assets", "img",
             "solutionSpace", "etg-test-lab"}
BLOCKED_DIRS = {
    "bin", "obj", "build", "__pycache__", "node_modules", ".codegraph", ".zcode",
    "decompiled", "save_backup", "dist", "\u539f\u7248\u6e38\u620f\u903b\u8f91",
}
BLOCKED_SUFFIXES = {
    ".dll", ".exe", ".pdb", ".lib", ".obj", ".pyc", ".cache", ".sqlite",
    ".sqlite3", ".db", ".zip", ".7z", ".rar", ".tar", ".gz", ".log", ".dmp",
    ".tmp", ".bak", ".dpapi", ".key", ".pem", ".pfx", ".p12", ".sav", ".save",
}
BLOCKED_PREFIXES = (
    "native/_sdk_probe/",
    "native/steamnet_bridge/include/steam/",
    "native/steamnet_bridge/testhost480/",
    "tools/steam-nas/relay-package/",
)
MAX_BLOB_BYTES = 12 * 1024 * 1024
DOCUMENT_LIMITS = {
    "docs/current/NEXT_GOAL.md": 4096,
    "docs/current/PROJECT_STATUS.md": 8192,
}
SECRET_PATTERNS = (
    re.compile(rb"-----BEGIN (?:RSA |EC |OPENSSH |DSA )?PRIVATE KEY-----"),
    re.compile(rb"https?://[^\s/:@]+:[^\s/@]+@"),
    re.compile(
        rb"""(?im)^\s*["']?(?:GITEA_API_TOKEN|GITEA_TOKEN|GITHUB_TOKEN|"""
        rb"""NAS_PASSWORD|api_token|access_token|password|passwd)["']?"""
        rb"""\s*[:=]\s*["']([^"'\r\n]{8,})["']"""
    ),
)


class SyncError(RuntimeError):
    pass


def git(root, *args, allowed=(0,)):
    result = subprocess.run(
        ["git", "--literal-pathspecs"] + list(args), cwd=str(root),
        stdout=subprocess.PIPE, stderr=subprocess.PIPE, check=False,
    )
    if result.returncode not in allowed:
        # Git authentication failures can echo transport URLs; those are checked
        # before any network call. Never print scanned blob contents.
        raise SyncError("git {} failed ({}): {}".format(
            args[0], result.returncode,
            result.stderr.decode("utf-8", "replace").strip()))
    return result


def text(result):
    return result.stdout.decode("utf-8", "strict").strip()


def repository_root():
    root = Path(__file__).resolve().parent.parent
    actual = Path(text(git(root, "rev-parse", "--show-toplevel"))).resolve()
    if root != actual:
        raise SyncError("The Git root must be multiplayer_mod, not its parent.")
    return root


def check_remote(root):
    for option in ("get-url", "get-url --push"):
        urls = text(git(root, "remote", *option.split(), "--all", REMOTE)).splitlines()
        if len(urls) != 1 or urls[0] not in REMOTE_URLS:
            raise SyncError("Unexpected fetch/push URL; review origin manually.")
    if text(git(root, "symbolic-ref", "--short", "HEAD")) != BRANCH:
        raise SyncError("This helper only publishes main; use a reviewed PR for branches.")


def path_problem(path):
    p = PurePosixPath(path)
    parts = p.parts
    if (not parts or p.is_absolute() or ".." in parts or "\\" in path
            or any(ord(c) < 32 for c in path)):
        return "unsafe path"
    if (len(parts) == 3 and parts[:2] == ("原版游戏逻辑", "音效")
            and p.suffix == ".md"):
        return None
    if any(part.lower() in BLOCKED_DIRS for part in parts):
        return "excluded generated/game directory"
    name = p.name.lower()
    if p.suffix.lower() in BLOCKED_SUFFIXES:
        return "excluded binary, archive, cache or personal state"
    if (name == "nas.json" or name == ".env" or name.startswith(
            (".env.", "credentials", "known_hosts", "id_rsa", "id_ed25519"))):
        return "credential or machine-local configuration"
    if path.lower().startswith(BLOCKED_PREFIXES):
        return "third-party SDK or machine-local payload"
    if len(parts) == 1:
        return None if path in ROOT_FILES or p.suffix == ".md" else "unreviewed root file"
    if parts[0] in ROOT_DIRS:
        return None
    if str(p.parent) == LEDGER and p.suffix in {".md", ".txt", ".json", ".ps1", ".py"}:
        return "heavyweight baseline stays local" if p.name == "before.json" else None
    if str(p.parent) == PROPOSAL and p.name in {
            "REPORT.md", "OWNERSHIP.md", "player-shot-owner-transfer.patch"}:
        return None
    return "outside reviewed repository scope"


def entries(root, revision):
    if revision == ":index":
        records = git(root, "ls-files", "--stage", "-z").stdout.split(b"\0")
    else:
        commit = text(git(root, "rev-parse", "--verify", revision + "^{commit}"))
        records = git(root, "ls-tree", "-r", "-z", "--full-tree", commit).stdout.split(b"\0")
    found = []
    for record in records:
        if not record:
            continue
        meta, name = record.split(b"\t", 1)
        if revision == ":index":
            mode, oid, stage = meta.split()
            if stage != b"0":
                raise SyncError("Resolve index conflicts before synchronization.")
        else:
            mode, kind, oid = meta.split()
            if kind != b"blob":
                raise SyncError("Only ordinary files may be published.")
        if mode not in (b"100644", b"100755"):
            raise SyncError("Symlinks and submodules require a separate review.")
        found.append((name.decode("utf-8", "strict"), oid.decode("ascii")))
    return found


def content_problem(data, forbidden=()):
    if any(value and value in data for value in forbidden):
        return "explicitly forbidden secret"
    if any(pattern.search(data) for pattern in SECRET_PATTERNS):
        return "possible credential/private key; review without printing the value"
    return None


def check_tree(root, revision=":index", forbidden=(), checked=None):
    tree = entries(root, revision)
    checked = set() if checked is None else checked
    for path, oid in tree:
        problem = path_problem(path)
        if problem:
            raise SyncError("{}: {}".format(path, problem))
        if path in DOCUMENT_LIMITS:
            limit = DOCUMENT_LIMITS[path]
            size = int(git(root, "cat-file", "-s", oid).stdout)
            if size > limit:
                raise SyncError(f"{path}: {size} bytes exceeds {limit} byte budget")
    proc = subprocess.Popen(
        ["git", "cat-file", "--batch"], cwd=str(root), stdin=subprocess.PIPE,
        stdout=subprocess.PIPE, stderr=subprocess.PIPE,
    )
    total = 0
    try:
        for path, oid in tree:
            if oid in checked:
                continue
            proc.stdin.write((oid + "\n").encode("ascii"))
            proc.stdin.flush()
            header = proc.stdout.readline().split()
            if len(header) != 3 or header[1] != b"blob":
                raise SyncError("Unable to read Git blob for " + path)
            size = int(header[2])
            if size > MAX_BLOB_BYTES:
                raise SyncError(path + ": large evidence belongs outside Git")
            data = proc.stdout.read(size)
            if len(data) != size or proc.stdout.read(1) != b"\n":
                raise SyncError("Incomplete Git blob for " + path)
            problem = content_problem(data, forbidden)
            if problem:
                raise SyncError("{}: {}".format(path, problem))
            total += size
            checked.add(oid)
        proc.stdin.close()
        if proc.wait(timeout=30) != 0:
            raise SyncError("git cat-file failed")
    finally:
        if proc.poll() is None:
            proc.kill()
            proc.wait()
        proc.stdin.close()
        proc.stdout.close()
        proc.stderr.close()
    return len(tree), total


def reviewed_paths(root, paths):
    if not paths:
        raise SyncError("Supply explicit reviewed paths; whole-repository staging is disabled.")
    result = []
    for value in paths:
        normalized = value.replace("\\", "/").rstrip("/")
        parts = PurePosixPath(normalized).parts
        if (not parts or normalized == "." or ".." in parts
                or PurePosixPath(normalized).is_absolute()
                or re.match(r"^[A-Za-z]:", normalized)
                or any(char in normalized for char in "*?[")):
            raise SyncError("Only literal repository-relative paths are allowed.")
        candidate = (root / normalized).resolve()
        try:
            candidate.relative_to(root.resolve())
        except ValueError:
            raise SyncError("Reviewed path escapes the repository.")
        if any((root / Path(*parts[:i])).is_symlink() for i in range(1, len(parts) + 1)):
            raise SyncError("Do not stage through symlinks.")
        result.append(normalized)
    return result


def remote_tip(root):
    lines = text(git(root, "ls-remote", "--heads", REMOTE, "refs/heads/" + BRANCH))
    if not lines:
        return None
    rows = lines.splitlines()
    if len(rows) != 1:
        raise SyncError("Unexpected remote branch response.")
    return rows[0].split()[0]


def push(root, forbidden=()):
    check_remote(root)
    head = text(git(root, "rev-parse", "HEAD"))
    tip = remote_tip(root)
    if tip:
        git(root, "fetch", "--no-tags", REMOTE,
            "refs/heads/{0}:refs/remotes/{1}/{0}".format(BRANCH, REMOTE))
        fetched = text(git(root, "rev-parse", "refs/remotes/" + REMOTE + "/" + BRANCH))
        if git(root, "merge-base", "--is-ancestor", fetched, head, allowed=(0, 1)).returncode:
            raise SyncError("Remote has work not contained in HEAD; reconcile manually.")
        revisions = text(git(root, "rev-list", fetched + ".." + head)).splitlines()
    else:
        revisions = text(git(root, "rev-list", head)).splitlines()
    checked = set()
    for revision in revisions or [head]:
        check_tree(root, revision, forbidden, checked)
    git(root, "push", "--set-upstream", REMOTE, "HEAD:refs/heads/" + BRANCH)
    if remote_tip(root) != head:
        raise SyncError("Remote HEAD did not match after push; synchronization is unverified.")
    return head, len(revisions)


def sync(root, message, paths, forbidden=()):
    check_remote(root)
    if not message.strip():
        raise SyncError("A nonempty commit message is required.")
    if git(root, "diff", "--cached", "--quiet", allowed=(0, 1)).returncode:
        raise SyncError("Pre-existing staged changes found; review them separately.")
    selected = reviewed_paths(root, paths)
    git(root, "add", "-A", "--", *selected)
    check_tree(root, forbidden=forbidden)
    staged = git(root, "diff", "--cached", "--name-only", "-z").stdout.split(b"\0")
    for item in filter(None, staged):
        name = item.decode("utf-8", "strict")
        if not any(name == p or name.startswith(p + "/") for p in selected):
            raise SyncError("Index changed outside the reviewed paths; inspect it manually.")
    if any(staged):
        git(root, "commit", "-m", message)
    return push(root, forbidden)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    check = commands.add_parser("check", help="Check staged files or a committed tree.")
    check.add_argument("--revision", default=":index")
    commit = commands.add_parser("sync", help="Stage only named paths, commit and push.")
    commit.add_argument("--message", required=True)
    commit.add_argument("--paths", nargs="+", required=True)
    commands.add_parser("push", help="Validate and push already committed work.")
    args = parser.parse_args()
    try:
        root = repository_root()
        forbidden = tuple(value.encode("utf-8") for value in
                          os.environ.get("GITEA_IMPORT_FORBIDDEN", "").splitlines() if value)
        if args.command == "check":
            count, size = check_tree(root, args.revision, forbidden)
            print("PASS: {} files; {} unique blob bytes checked".format(count, size))
        else:
            if args.command == "sync":
                head, count = sync(root, args.message, args.paths, forbidden)
            else:
                head, count = push(root, forbidden)
            print("SYNCED: {} ({} outgoing commits checked)".format(head, count))
        return 0
    except (SyncError, OSError, UnicodeError, ValueError) as exc:
        print("UNSYNCED: " + str(exc), file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
