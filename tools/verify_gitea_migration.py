"""只读下载 Gitea 归档和发行附件，核对 Git 对象及本地文件的原始字节。"""

import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import stat
import subprocess
import tempfile
import urllib.error
import urllib.parse
import urllib.request
import zipfile

import gitea_sync as sync


BASE = "http://192.168.5.4:51873"
API = "/api/v1/repos/admin/etg-multiplayer-mod"
TAG = "v0.9.6-p131-v47"
PACKAGE = "EtG-Multiplayer-v0.9.6-p131-V47-20261011-210731-268.zip"
RELEASE_HASHES = {
    PACKAGE: "81D7F345754C1ADC5265B95E2FDFB4F950578641B1FA9926EEAA0E9D0FA5D683",
    PACKAGE + ".sha256": "E8C6197800B4755B05FA18D9C0B6239C3C5EC2B92EFEC335AEB4072E61F8066C",
}
MAX_ARCHIVE_BYTES = 128 * 1024 * 1024


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


def allowed_url(url):
    parsed = urllib.parse.urlsplit(url)
    path = urllib.parse.unquote(parsed.path)
    return (
        parsed.scheme == "http" and parsed.netloc == "192.168.5.4:51873"
        and not parsed.fragment
        and "\\" not in path and not any(ord(c) < 32 for c in path)
        and not any(part in (".", "..") for part in path.split("/"))
        and (
            parsed.path == API or parsed.path.startswith(API + "/")
            or parsed.path.startswith("/admin/etg-multiplayer-mod/releases/download/")
            or parsed.path.startswith("/attachments/")
        )
    )


class NasClient:
    def __init__(self, root):
        environment = dict(os.environ, GIT_TERMINAL_PROMPT="0", GCM_INTERACTIVE="never")
        result = subprocess.run(
            ["git", "credential", "fill"], cwd=str(root), env=environment,
            input=(b"protocol=http\nhost=192.168.5.4:51873\n"
                   b"path=admin/etg-multiplayer-mod.git\nusername=admin\n\n"),
            stdout=subprocess.PIPE, stderr=subprocess.PIPE, check=False,
        )
        values = dict(line.split("=", 1) for line in
                      result.stdout.decode("utf-8").splitlines() if "=" in line)
        if result.returncode or not values.get("password"):
            raise sync.SyncError("无法从安全存储读取本项目凭据。")
        self.token = values["password"]
        self.opener = urllib.request.build_opener(NoRedirect())

    def open(self, path):
        url = path if path.startswith("http") else BASE + path
        for _ in range(4):
            if not allowed_url(url):
                raise sync.SyncError("下载地址或重定向离开了已授权的 NAS 项目。")
            request = urllib.request.Request(
                url, headers={"Authorization": "token " + self.token})
            try:
                return self.opener.open(request, timeout=90)
            except urllib.error.HTTPError as error:
                if error.code not in (301, 302, 303, 307, 308):
                    raise sync.SyncError("Gitea 下载失败，HTTP {}。".format(error.code))
                location = error.headers.get("Location")
                error.close()
                if not location:
                    raise sync.SyncError("重定向缺少目标地址。")
                url = urllib.parse.urljoin(url, location)
        raise sync.SyncError("Gitea 下载重定向次数超限。")

    def json(self, path):
        with self.open(path) as response:
            data = response.read(8 * 1024 * 1024 + 1)
        if len(data) > 8 * 1024 * 1024:
            raise sync.SyncError("API JSON 响应超出预期大小。")
        return json.loads(data.decode("utf-8"))


def digest_stream(stream, limit):
    digest = hashlib.sha256()
    count = 0
    while True:
        block = stream.read(1024 * 1024)
        if not block:
            break
        count += len(block)
        if count > limit:
            raise sync.SyncError("下载或文件大小超出已审核范围。")
        digest.update(block)
    return digest.hexdigest().upper(), count


def verify_archive(archive, expected, local_root=None):
    seen = set()
    roots = set()
    records = []
    for info in archive.infolist():
        if info.is_dir():
            continue
        raw_name = info.orig_filename
        parts = raw_name.split("/")
        if (len(parts) < 2 or any(p in ("", ".", "..") for p in parts)
                or raw_name != info.filename or "\\" in raw_name
                or stat.S_ISLNK(info.external_attr >> 16)):
            raise sync.SyncError("归档包含非法路径或符号链接。")
        roots.add(parts[0])
        path = "/".join(parts[1:])
        if path not in expected or path in seen or len(roots) != 1:
            raise sync.SyncError("归档文件清单与本地提交不同：" + path)
        if info.file_size > sync.MAX_BLOB_BYTES:
            raise sync.SyncError("归档条目大小超出审查上限。")
        git_hash = hashlib.sha1(
            b"blob " + str(info.file_size).encode("ascii") + b"\0")
        sha256 = hashlib.sha256()
        size = 0
        with archive.open(info) as stream:
            while True:
                block = stream.read(1024 * 1024)
                if not block:
                    break
                size += len(block)
                if size > info.file_size:
                    raise sync.SyncError("归档条目的实际大小与声明不符。")
                git_hash.update(block)
                sha256.update(block)
        if size != info.file_size or git_hash.hexdigest() != expected[path]:
            raise sync.SyncError("远端归档字节与 Git blob 不同：" + path)
        digest = sha256.hexdigest().upper()
        if local_root is not None:
            local_path = (local_root / path).resolve()
            if local_root not in local_path.parents:
                raise sync.SyncError("本地文件解析后离开项目目录。")
            with local_path.open("rb") as stream:
                local_digest, local_size = digest_stream(stream, sync.MAX_BLOB_BYTES)
            if digest != local_digest or size != local_size:
                raise sync.SyncError("远端归档字节与当前本地文件不同：" + path)
        seen.add(path)
        records.append({"path": path, "gitBlob": expected[path],
                        "sha256": digest, "bytes": size})
    if seen != set(expected):
        raise sync.SyncError("远端归档缺少本地提交中的文件。")
    return records


def verify(root, output):
    sync.check_remote(root)
    head = sync.text(sync.git(root, "rev-parse", "HEAD"))
    if sync.remote_tip(root) != head:
        raise sync.SyncError("本地 HEAD 与远端 main 不一致。")
    if sync.text(sync.git(root, "rev-parse", "--show-object-format")) != "sha1":
        raise sync.SyncError("此归档校验器要求 SHA1 Git 对象格式。")
    sync.check_tree(root, "HEAD")
    client = NasClient(root)
    repo = client.json(API)
    if repo.get("private") is not True or repo.get("default_branch") != "main":
        raise sync.SyncError("仓库私有性或默认分支发生变化。")
    archive_digest = hashlib.sha256()
    archive_size = 0
    local = (root / "local").resolve()
    if local.parent != root or not local.is_dir():
        raise sync.SyncError("临时下载目录必须位于本项目 local 下。")
    with tempfile.SpooledTemporaryFile(max_size=8 * 1024 * 1024, dir=str(local)) as data:
        with client.open(API + "/archive/" + head + ".zip") as response:
            while True:
                block = response.read(1024 * 1024)
                if not block:
                    break
                archive_size += len(block)
                if archive_size > MAX_ARCHIVE_BYTES:
                    raise sync.SyncError("仓库归档大小超出预期。")
                archive_digest.update(block)
                data.write(block)
        data.seek(0)
        with zipfile.ZipFile(data) as archive:
            records = verify_archive(archive, dict(sync.entries(root, head)), root)
    release = client.json(API + "/releases/tags/" + TAG)
    assets = release.get("assets", [])
    if release.get("draft") or not release.get("prerelease"):
        raise sync.SyncError("V47 必须保持已发布测试版，而不是完整终验版本。")
    if len(assets) != 2 or {a["name"] for a in assets} != set(RELEASE_HASHES):
        raise sync.SyncError("V47 发行附件清单与审核结果不一致。")
    verified_assets = []
    for asset in assets:
        with client.open(asset["browser_download_url"]) as response:
            digest, size = digest_stream(response, 8 * 1024 * 1024)
        with (root / "dist" / asset["name"]).open("rb") as stream:
            local_digest, local_size = digest_stream(stream, 8 * 1024 * 1024)
        if (digest != RELEASE_HASHES[asset["name"]] or digest != local_digest
                or size != local_size or size != asset["size"]):
            raise sync.SyncError("发行附件字节核对失败：" + asset["name"])
        verified_assets.append({"name": asset["name"], "id": asset["id"],
                                "sha256": digest, "bytes": size,
                                "url": asset["browser_download_url"]})
    if sync.remote_tip(root) != head or sync.text(sync.git(root, "rev-parse", "HEAD")) != head:
        raise sync.SyncError("核验期间提交发生变化，需要重新核验。")
    result = {
        "status": "PASS_GITEA_BYTE_ROUNDTRIP",
        "createdUtc": datetime.now(timezone.utc).isoformat(),
        "commit": head, "private": True, "defaultBranch": "main",
        "fileCount": len(records), "fileBytes": sum(r["bytes"] for r in records),
        "sourceCount": sum(r["path"].startswith("src/") for r in records),
        "archiveBytes": archive_size, "archiveSha256": archive_digest.hexdigest().upper(),
        "releaseTag": TAG, "releaseAssets": verified_assets, "files": records,
        "productBuilt": False, "newNativeTest": False, "formalPluginDeployed": False,
    }
    with output.open("x", encoding="utf-8", newline="\n") as stream:
        json.dump(result, stream, ensure_ascii=False, indent=2)
        stream.write("\n")
    print("通过：{} 个文件逐字节核对，{} 个源码，2 个发行附件；提交 {}。".format(
        result["fileCount"], result["sourceCount"], head))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", required=True, help="本项目 local 内的新结果文件")
    args = parser.parse_args()
    root = sync.repository_root()
    output = Path(args.output).resolve()
    local = (root / "local").resolve()
    if local not in output.parents or output.exists() or not output.parent.is_dir():
        raise sync.SyncError("结果文件必须是本项目 local 下未占用的新路径。")
    verify(root, output)


if __name__ == "__main__":
    main()
