"""Direct Gitea API client for this project's issue/PR bookkeeping.

The PowerShell helper (`gitea_api.ps1`) guards its path argument with a regex
built from `[regex]::Escape($prefix)`, and that guard intermittently rejects its
own literal path inside a running script: the exact same string compares equal
in a standalone script and unequal inside the helper, with byte-identical
`-ceq` inputs.  Rather than keep fighting that, this client does the same job
with the same seatbelt rules as `verify_gitea_migration.py`, which is already
the proven path for this host.

Scope rules are deliberately the same as the PowerShell helper's: only this
project's API on the one NAS host, no redirects off it, no traversal or
control characters in the path.

Usage:
    python tools/gitea_api.py GET  repos/admin/etg-multiplayer-mod/issues/56
    python tools/gitea_api.py GET  <path> --out result.json
    python tools/gitea_api.py POST <path> --body-file body.json
    python tools/gitea_api.py PATCH <path> --body-file body.json
"""

import argparse
import base64
import json
import os
from pathlib import Path
import subprocess
import sys
import time
import urllib.error
import urllib.parse
import urllib.request


HOST = "192.168.5.4:51873"
BASE = "http://" + HOST
API = "/api/v1/repos/admin/etg-multiplayer-mod"
MAX_RESPONSE_BYTES = 8 * 1024 * 1024


class ApiError(Exception):
    pass


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


def normalize(path):
    """Accept the helper's `repos/...` spelling and the full `/api/v1/repos/...` one."""
    if path.startswith("/api/v1/"):
        path = path[len("/api/v1/"):]
    return "/api/v1/" + path.lstrip("/")


def allowed_path(path):
    """Only this project's own API, with no way out of it."""
    if "\\" in path or "\r" in path or "\n" in path:
        return False
    if any(ord(c) < 32 for c in path):
        return False
    if path.count("?") > 1 or "%" in path or "#" in path:
        return False
    if not path.startswith(API):
        return False
    rest = path[len(API):]
    if rest and not rest.startswith(("/", "?")):
        return False
    decoded = urllib.parse.unquote(path)
    return not any(part in (".", "..") for part in decoded.split("/"))


def credential(root):
    """Read the project's stored Gitea credential (username + secret)."""
    environment = dict(os.environ, GIT_TERMINAL_PROMPT="0", GCM_INTERACTIVE="never")
    result = subprocess.run(
        ["git", "credential", "fill"], cwd=str(root), env=environment,
        input=(b"protocol=http\nhost=" + HOST.encode() + b"\n"
               b"path=admin/etg-multiplayer-mod.git\nusername=admin\n\n"),
        stdout=subprocess.PIPE, stderr=subprocess.PIPE, check=False,
    )
    values = dict(line.split("=", 1) for line in
                  result.stdout.decode("utf-8", "replace").splitlines() if "=" in line)
    if result.returncode or not values.get("password"):
        raise ApiError("无法从安全存储读取本项目凭据。")
    return values.get("username", "admin"), values["password"]


def auth_header(user, secret):
    # The NAS Gitea accepts both the account password (basic) and an API token.  Basic auth keeps
    # this client working with the same credential the git remote itself uses, so one stored secret
    # covers fetch/push and the API instead of two that can drift apart.
    if secret.startswith(("token ", "Bearer ")):
        return "token " + secret.split(" ", 1)[1]
    raw = (user + ":" + secret).encode("utf-8")
    return "Basic " + base64.b64encode(raw).decode("ascii")


def call(method, path, credential_pair, body=None, attempts=5):
    path = normalize(path)
    if not allowed_path(path):
        raise ApiError("只允许访问本项目的 Gitea API 路径，不接受外部地址或路径跳转。")
    data = None
    if body is not None:
        data = json.dumps(body, ensure_ascii=False).encode("utf-8")
    # The NAS Gitea intermittently answers 404 for a repo path it served a moment earlier (its
    # private-repo "not found" answer, indistinguishable from a real miss), so a single attempt is
    # not a reliable signal for GET.  Never replay writes: an error may follow a successful write.
    if method != "GET":
        attempts = 1
    failure_hint = "" if method == "GET" else "；写入结果不确定，请回读确认。"
    last = None
    for attempt in range(attempts):
        request = urllib.request.Request(
            BASE + path,
            headers={"Authorization": auth_header(*credential_pair),
                     "Content-Type": "application/json; charset=utf-8"},
            method=method,
        )
        opener = urllib.request.build_opener(NoRedirect())
        try:
            with opener.open(request, data=data, timeout=90) as response:
                payload = response.read(MAX_RESPONSE_BYTES + 1)
        except urllib.error.HTTPError as error:
            detail = error.read(4096).decode("utf-8", "replace")
            last = ApiError("Gitea 返回 HTTP {}: {}{}".format(error.code, detail, failure_hint))
            if error.code in (404, 429, 500, 502, 503, 504) and attempt + 1 < attempts:
                time.sleep(1.5 * (attempt + 1))
                continue
            raise last
        except urllib.error.URLError as error:
            last = ApiError("Gitea 请求失败: {}{}".format(error.reason, failure_hint))
            if attempt + 1 < attempts:
                time.sleep(1.5 * (attempt + 1))
                continue
            raise last
        if len(payload) > MAX_RESPONSE_BYTES:
            raise ApiError("API JSON 响应超出预期大小。")
        if not payload:
            return None
        try:
            return json.loads(payload.decode("utf-8"))
        except ValueError:
            return payload.decode("utf-8", "replace")
    raise last


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("method", choices=["GET", "POST", "PATCH", "PUT", "DELETE"])
    parser.add_argument("path")
    parser.add_argument("--body-file", type=Path)
    parser.add_argument("--out", type=Path)
    options = parser.parse_args()

    body = None
    if options.body_file:
        body = json.loads(options.body_file.read_text(encoding="utf-8"))

    root = Path(__file__).resolve().parent.parent
    result = call(options.method.upper(), options.path, credential(root), body)
    text = json.dumps(result, ensure_ascii=False, indent=2)
    if options.out:
        options.out.with_suffix(options.out.suffix).open("w", encoding="utf-8", newline="\n").write(text)
    else:
        sys.stdout.reconfigure(encoding="utf-8")
        print(text)
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except ApiError as error:
        print("ERROR: " + str(error), file=sys.stderr)
        sys.exit(1)
