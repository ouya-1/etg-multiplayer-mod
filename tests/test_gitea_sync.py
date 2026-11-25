"""Offline regression tests; no NAS or personal credentials are used."""

import importlib.util
from pathlib import Path
import stat
import subprocess
import tempfile
import unittest
from unittest import mock


WORKSPACE = Path(__file__).resolve().parent.parent
SPEC = importlib.util.spec_from_file_location(
    "gitea_sync", str(WORKSPACE / "tools" / "gitea_sync.py"))
sync = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(sync)


class PolicyTests(unittest.TestCase):
    def test_approved_code_and_receipts(self):
        for path in ("src/example.cs", "docs/current/PROJECT_STATUS.md",
                     "tests/fixture.json", "native/steamnet_bridge/src/bridge.cpp",
                     sync.LEDGER + "/matrix-v47.json",
                     sync.PROPOSAL + "/player-shot-owner-transfer.patch"):
            self.assertIsNone(sync.path_problem(path), path)

    def test_private_generated_and_game_files_rejected(self):
        for path in ("src/game.dll", "tests/bin/result.cs", "docs/a.zip",
                     ".env", "tools/credentials.dpapi", "tools/nas.json",
                     "native/steamnet_bridge/include/steam/isteamuser.h",
                     "native/_sdk_probe/steam_api_common.h",
                     "native/_sdk_probe/steamnetworkingtypes.cpp",
                     "native/_SDK_PROBE/steamtypes.h",
                     "native/steamnet_bridge/testhost480/README.md",
                     "decompiled/AIActor.cs", "save_backup/file.txt",
                     sync.LEDGER + "/before.json",
                     sync.LEDGER + "/run/raw.json", "../outside.md",
                     "src\\escape.cs", "src/new\nline.cs"):
            self.assertIsNotNone(sync.path_problem(path), path)

    def test_secret_patterns(self):
        private_key = b"-----BEGIN " + b"OPENSSH PRIVATE KEY-----"
        credentials_url = b"http://" + b"account:secret@example.test"
        password = b'password = "' + b"real-looking-password" + b'"'
        for data in (private_key, credentials_url, password):
            self.assertIsNotNone(sync.content_problem(data))
        self.assertIsNotNone(sync.content_problem(b"abc sensitive xyz", (b"sensitive",)))
        self.assertIsNone(sync.content_problem(b"public const int Protocol = 131;"))


class RepositoryTests(unittest.TestCase):
    def setUp(self):
        self.scratch_parent = Path(tempfile.gettempdir()).resolve()
        self.temp = tempfile.TemporaryDirectory(
            prefix="gitea-sync-test-", dir=str(self.scratch_parent))
        self.scratch = Path(self.temp.name).resolve()
        self.assertEqual(self.scratch.parent, self.scratch_parent)
        self.root = self.scratch / "repo"
        self.remote = self.scratch / "remote.git"
        self.root.mkdir()
        self.run_git(self.root, "init", "-b", "main")
        self.run_git(self.scratch, "init", "--bare", str(self.remote))
        self.configure(self.root)
        self.run_git(self.root, "remote", "add", "origin", str(self.remote))
        self.allow_remote = mock.patch.object(sync, "REMOTE_URLS", {str(self.remote)})
        self.allow_remote.start()

    def tearDown(self):
        self.allow_remote.stop()
        resolved = Path(self.temp.name).resolve()
        self.assertEqual(resolved.parent, self.scratch_parent)
        self.assertTrue(resolved.name.startswith("gitea-sync-test-"))
        # Git objects are read-only on Windows; Python 3.7 does not clear this.
        for item in resolved.rglob("*"):
            item.resolve().relative_to(resolved)
            self.assertFalse(item.is_symlink())
            if item.is_file():
                item.chmod(stat.S_IREAD | stat.S_IWRITE)
        self.temp.cleanup()

    def run_git(self, root, *args):
        return sync.git(root, *args).stdout

    def configure(self, root):
        self.run_git(root, "config", "user.name", "Offline Test")
        self.run_git(root, "config", "user.email", "offline@example.invalid")
        self.run_git(root, "config", "core.autocrlf", "false")

    def write(self, path, data=b"safe\r\n", root=None):
        target = (root or self.root) / path
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data)

    def commit(self, message="test", root=None):
        root = root or self.root
        self.run_git(root, "add", "-A")
        self.run_git(root, "commit", "-m", message)

    def test_index_and_head_have_same_entries(self):
        self.write("src/example.cs")
        self.run_git(self.root, "add", "src/example.cs")
        self.assertEqual(sync.check_tree(self.root), (1, 6))
        self.commit()
        self.assertEqual(sync.check_tree(self.root, "HEAD"), (1, 6))

    def test_scoped_commit_and_push_preserves_unrelated_work(self):
        self.write("src/reviewed.cs")
        self.write("src/unrelated.cs", b"leave this alone")
        head, count = sync.sync(self.root, "reviewed refs #1", ["src/reviewed.cs"])
        self.assertEqual(count, 1)
        self.assertEqual(sync.remote_tip(self.root), head)
        self.assertIn(b"?? src/unrelated.cs", self.run_git(self.root, "status", "--porcelain"))
        self.assertEqual((self.root / "src/unrelated.cs").read_bytes(), b"leave this alone")

    def test_existing_staged_change_is_not_committed(self):
        self.write("src/base.cs")
        self.commit()
        old = self.run_git(self.root, "rev-parse", "HEAD")
        self.write("src/other.cs")
        self.run_git(self.root, "add", "src/other.cs")
        with self.assertRaisesRegex(sync.SyncError, "Pre-existing staged"):
            sync.sync(self.root, "must not commit", ["src/base.cs"])
        self.assertEqual(self.run_git(self.root, "rev-parse", "HEAD"), old)
        self.assertEqual(self.run_git(self.root, "diff", "--cached", "--name-only").strip(),
                         b"src/other.cs")

    def test_no_whole_workspace_or_glob_staging(self):
        for paths in ([], ["."], [".."], ["src/../docs"], ["src/*.cs"],
                      [str(self.scratch)], ["C:/outside"]):
            with self.assertRaises(sync.SyncError):
                sync.reviewed_paths(self.root, paths)

    def test_remote_url_and_branch_guard(self):
        self.run_git(self.root, "remote", "set-url", "origin", "https://example.invalid/r.git")
        with self.assertRaisesRegex(sync.SyncError, "Unexpected"):
            sync.check_remote(self.root)
        self.run_git(self.root, "remote", "set-url", "origin", str(self.remote))
        self.run_git(self.root, "checkout", "-b", "not-main")
        with self.assertRaisesRegex(sync.SyncError, "only publishes main"):
            sync.check_remote(self.root)

    def test_push_url_guard(self):
        self.run_git(self.root, "remote", "set-url", "--push", "origin",
                     "https://example.invalid/other.git")
        with self.assertRaisesRegex(sync.SyncError, "Unexpected"):
            sync.check_remote(self.root)

    def test_secret_removed_in_later_commit_still_blocks_push(self):
        self.write("src/example.cs", b"unsafe unique value")
        self.commit("earlier secret")
        self.write("src/example.cs", b"now clean")
        self.commit("removed secret")
        with self.assertRaisesRegex(sync.SyncError, "explicitly forbidden"):
            sync.push(self.root, forbidden=(b"unsafe unique value",))
        self.assertIsNone(sync.remote_tip(self.root))

    def test_binary_removed_in_later_commit_still_blocks_push(self):
        self.write("src/game.dll")
        self.commit("binary accidentally committed")
        (self.root / "src/game.dll").unlink()
        self.write("src/example.cs")
        self.commit("removed binary")
        with self.assertRaisesRegex(sync.SyncError, "excluded binary"):
            sync.push(self.root)
        self.assertIsNone(sync.remote_tip(self.root))

    def test_no_force_push_over_remote_work(self):
        self.write("src/base.cs")
        self.commit("base")
        sync.push(self.root)
        peer = self.scratch / "peer"
        self.run_git(self.scratch, "clone", "--branch", "main", str(self.remote), str(peer))
        self.configure(peer)
        self.write("src/peer.cs", root=peer)
        self.commit("someone else's work", root=peer)
        self.run_git(peer, "push", "origin", "main")
        remote_before = sync.remote_tip(self.root)
        self.write("src/local.cs")
        self.commit("local diverged")
        with self.assertRaisesRegex(sync.SyncError, "reconcile manually"):
            sync.push(self.root)
        self.assertEqual(sync.remote_tip(self.root), remote_before)

    def test_large_blob_rejected(self):
        self.write("src/oversized.cs", b"x" * 129)
        self.commit()
        with mock.patch.object(sync, "MAX_BLOB_BYTES", 128):
            with self.assertRaisesRegex(sync.SyncError, "large evidence"):
                sync.check_tree(self.root, "HEAD")

    def test_crlf_source_bytes_survive_push(self):
        self.write("src/exact.cs", b"first\r\nsecond\r\n")
        sync.sync(self.root, "preserve bytes", ["src/exact.cs"])
        result = subprocess.run(
            ["git", "--git-dir=" + str(self.remote), "show", "main:src/exact.cs"],
            stdout=subprocess.PIPE, stderr=subprocess.PIPE, check=True)
        self.assertEqual(result.stdout, b"first\r\nsecond\r\n")

    def test_already_synchronized_push_is_verified(self):
        self.write("src/example.cs")
        first, _ = sync.sync(self.root, "baseline", ["src/example.cs"])
        second, count = sync.push(self.root)
        self.assertEqual(first, second)
        self.assertEqual(count, 0)


if __name__ == "__main__":
    unittest.main(verbosity=2)
