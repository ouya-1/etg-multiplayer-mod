# analyze_go93p_projectiles.py 的负控：缺数据不得判 PASS。
#
# 用法：python -I tests/test_analyze_go93p_projectiles_negative.py
import json
import os
import shutil
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
SCRIPT = os.path.join(HERE, "analyze_go93p_projectiles.py")


def run(window):
    env = dict(os.environ, PYTHONIOENCODING="utf-8")
    done = subprocess.run([sys.executable, "-I", SCRIPT, "--window", window],
                          capture_output=True, text=True, encoding="utf-8",
                          errors="replace", env=env)
    if done.returncode != 0:
        return None
    try:
        return json.loads(done.stdout)
    except Exception:
        return None


def write_role(root, role, lines):
    d = os.path.join(root, role)
    os.makedirs(d, exist_ok=True)
    with open(os.path.join(d, "realplay.log"), "w", encoding="utf-8", newline="\n") as handle:
        handle.write("\n".join(lines) + "\n")


def series(values):
    return ["1.00 BOSS-FIXTURE ADVDRAGUN-PROJ t=" + str(float(i)) + " n=" + str(v)
            for i, v in enumerate(values)]


def check(label, result, allowed):
    got = (result or {}).get("verdict")
    ok = got in allowed
    print(("PASS " if ok else "FAIL ") + label + ": verdict=" + str(got)
          + " (allowed " + "/".join(allowed) + ")")
    return ok


def main():
    base = tempfile.mkdtemp(prefix="go93p-proj-")
    ok = True
    try:
        # 只有主机有序列
        root = os.path.join(base, "host-only")
        write_role(root, "A", series([10, 20, 30]))
        write_role(root, "B", ["no data here"])
        ok &= check("host-only", run(root), ["UNVERIFIED"])

        # 两端都没序列
        root = os.path.join(base, "empty")
        write_role(root, "A", ["nothing"])
        write_role(root, "B", ["nothing"])
        ok &= check("empty", run(root), ["UNVERIFIED"])

        # 客机系统性少弹（中位数只有主机的 30%）—— 必须 FAIL
        root = os.path.join(base, "reduced")
        write_role(root, "A", series([100] * 20))
        write_role(root, "B", series([30] * 20))
        ok &= check("reduced", run(root), ["FAIL"])

        # 两端一致 —— 应 PASS
        root = os.path.join(base, "equal")
        write_role(root, "A", series([50] * 20))
        write_role(root, "B", series([50] * 20))
        ok &= check("equal", run(root), ["PASS"])

        # 客机略少但在阈值内（85%）—— 应 PASS
        root = os.path.join(base, "slightly-less")
        write_role(root, "A", series([100] * 20))
        write_role(root, "B", series([85] * 20))
        ok &= check("slightly-less", run(root), ["PASS"])

        # 主机全 0（基线不可用）—— 必须 UNVERIFIED，不能拿来做比例
        root = os.path.join(base, "zero-baseline")
        write_role(root, "A", series([0] * 20))
        write_role(root, "B", series([0] * 20))
        ok &= check("zero-baseline", run(root), ["UNVERIFIED"])
    finally:
        shutil.rmtree(base, ignore_errors=True)
    print("PROJ-NEGATIVE-CONTROLS " + ("PASS" if ok else "FAIL"))
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
