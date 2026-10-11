import hashlib
import io
from pathlib import Path
import sys
import unittest
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
import gitea_sync
import verify_gitea_migration as verifier


def blob(data):
    return hashlib.sha1(b"blob " + str(len(data)).encode("ascii") + b"\0" + data).hexdigest()


def check(files, expected):
    data = io.BytesIO()
    with zipfile.ZipFile(data, "w") as archive:
        for name, content in files:
            info = zipfile.ZipInfo(name)
            # Keep the intentionally malformed name on the wire on Windows.
            info.filename = name
            archive.writestr(info, content)
    data.seek(0)
    with zipfile.ZipFile(data) as archive:
        return verifier.verify_archive(archive, expected)


class ArchiveTests(unittest.TestCase):
    def test_exact_crlf_bytes(self):
        content = b"source\r\nsecond line\r\n"
        result = check([("repo/src/example.cs", content)], {"src/example.cs": blob(content)})
        self.assertEqual(result[0]["sha256"], hashlib.sha256(content).hexdigest().upper())
        self.assertEqual(result[0]["bytes"], len(content))

    def test_different_bytes_are_rejected(self):
        with self.assertRaises(gitea_sync.SyncError):
            check([("repo/a.md", b"a\n")], {"a.md": blob(b"a\r\n")})

    def test_missing_and_extra_files_are_rejected(self):
        for files, expected in [
            ([], {"a.md": blob(b"a")}),
            ([("repo/a.md", b"a")], {}),
        ]:
            with self.subTest(files=files), self.assertRaises(gitea_sync.SyncError):
                check(files, expected)

    def test_duplicate_and_mixed_roots_are_rejected(self):
        for files in [
            [("repo/a.md", b"a"), ("repo/a.md", b"a")],
            [("repo/a.md", b"a"), ("other/b.md", b"b")],
        ]:
            with self.subTest(files=files), self.assertRaises(gitea_sync.SyncError):
                check(files, {"a.md": blob(b"a"), "b.md": blob(b"b")})

    def test_unsafe_paths_are_rejected(self):
        for name in ("repo/../a.md", "/repo/a.md", "repo/./a.md", "repo\\a.md"):
            with self.subTest(name=name), self.assertRaises(gitea_sync.SyncError):
                check([(name, b"a")], {"a.md": blob(b"a")})

    def test_authenticated_redirect_scope(self):
        self.assertTrue(verifier.allowed_url(verifier.BASE + verifier.API + "/archive/main.zip"))
        self.assertTrue(verifier.allowed_url(verifier.BASE + "/attachments/example"))
        for url in (
            "http://example.org/attachments/example",
            "http://192.168.5.4:51873.evil/attachments/example",
            "http://" + "admin:password" + "@192.168.5.4:51873/attachments/example",
            verifier.BASE + "/api/v1/repos/admin/unrelated",
            verifier.BASE + "/user/login",
            verifier.BASE + "/attachments/%2e%2e/user/login",
            verifier.BASE + "/attachments/../user/login",
        ):
            with self.subTest(url=url):
                self.assertFalse(verifier.allowed_url(url))


if __name__ == "__main__":
    unittest.main(verbosity=2)
