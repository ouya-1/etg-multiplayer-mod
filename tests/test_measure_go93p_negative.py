# measure_go93p.py 的负控：喂它「什么都没采到」的窗口，断言它**不判 PASS**。
#
# 存在的理由：这份量具的第一版会把「读不到」当成 0，于是
#   - 缺 player.log  ⇒ NRE=0 ⇒ 判据 ③ PASS
#   - 只有 A/ 没有 B/ ⇒ max 只统计 A ⇒ 判据 ③ PASS
#   - 帧表被截断 ⇒ p95 偏低 ⇒ 判据 ① 偏向 PASS
# 这三条都会让一个根本没跑成的窗口看起来通过。本测试把它们钉死。
#
# 用法：python -I tests/test_measure_go93p_negative.py
import json
import os
import shutil
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
SCRIPT = os.path.join(HERE, "measure_go93p.py")


def run(script, window, baseline=""):
    cmd = [sys.executable, "-I", script, "--window", window]
    if baseline:
        cmd += ["--baseline", baseline]
    # Windows 控制台默认 cp936，量具输出含中文，必须强制 UTF-8 才不会解码失败。
    env = dict(os.environ, PYTHONIOENCODING="utf-8")
    done = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8",
                          errors="replace", env=env)
    if done.returncode != 0:
        return None, (done.stdout or "") + (done.stderr or "")
    try:
        return json.loads(done.stdout), ""
    except Exception as error:
        return None, "输出不是 JSON: " + str(error) + " :: " + (done.stdout or "")[:200]


def write(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(text)


def expect(label, result, key, allowed):
    got = (result.get(key) or {}).get("verdict")
    ok = got in allowed
    print(("PASS " if ok else "FAIL ") + label + ": " + key + " verdict=" + str(got)
          + " (allowed " + "/".join(allowed) + ")")
    return ok


def case_empty_window(root):
    """什么日志都没有：只有两个空角色目录。"""
    for role in ("A", "B"):
        os.makedirs(os.path.join(root, role), exist_ok=True)
    return root


def case_no_client(root):
    """只有主机目录，客机根本没产出。"""
    os.makedirs(os.path.join(root, "A"), exist_ok=True)
    return root


def case_truncated_frames(root):
    """帧表格式完好但采集被截断（closeReason 不是 probe-close）。"""
    for role in ("A", "B"):
        d = os.path.join(root, role)
        os.makedirs(d, exist_ok=True)
        write(os.path.join(d, "frame-times.tsv"),
              "seconds\tdeltaMs\tframe\tloading\twallClock\tclockText\tgc0\tgc1\tgc2\theapBytes\theapSizeBytes\n"
              "1.0\t8.0\t1\tFalse\tt\t00:00\t0\t0\t0\t1\t1\n"
              "2.0\t9.0\t2\tFalse\tt\t00:00\t0\t0\t0\t1\t1\n")
        write(os.path.join(d, "frame-times-status.json"),
              json.dumps({"enabled": True, "rows": 999, "closeReason": "heartbeat"}))
    return root


def case_reaped_only(root):
    """读得到的日志是全零，但死亡后 COMPANION 行被静默 —— ② 仍不可判 PASS。"""
    for role in ("A", "B"):
        d = os.path.join(root, role)
        os.makedirs(os.path.join(d, "BepInEx", "plugins", "etgm_logs"), exist_ok=True)
        write(os.path.join(d, "player.log"), "no exceptions here\n")
        write(os.path.join(d, "frame-times.tsv"),
              "seconds\tdeltaMs\tframe\tloading\n1.0\t8.0\t1\tFalse\n")
        write(os.path.join(d, "frame-times-status.json"),
              json.dumps({"enabled": True, "rows": 1, "closeReason": "probe-close"}))
        write(os.path.join(d, "BepInEx", "plugins", "etgm_logs", "etgm_pid1.log"),
              "boss children death retained id=87 replica=True advanced=1\n"
              "enemy tick: driving 0 frozen enemies\n")
    return root


def case_no_drop(root):
    """死亡后计数一行都没回落 —— 这是真泄漏，必须判 FAIL 而不是 PASS。"""
    for role in ("A", "B"):
        d = os.path.join(root, role)
        os.makedirs(os.path.join(d, "BepInEx", "plugins", "etgm_logs"), exist_ok=True)
        write(os.path.join(d, "player.log"), "no exceptions here\n")
        write(os.path.join(d, "frame-times.tsv"),
              "seconds\tdeltaMs\tframe\tloading\n1.0\t8.0\t1\tFalse\n")
        write(os.path.join(d, "frame-times-status.json"),
              json.dumps({"enabled": True, "rows": 1, "closeReason": "probe-close"}))
        write(os.path.join(d, "BepInEx", "plugins", "etgm_logs", "etgm_pid1.log"),
              "enemy tick: driving 65 frozen enemies\n"
              "boss children death retained id=87 replica=True advanced=1\n"
              "COMPANION: local=0 proxies=0 sent=0\n"
              "enemy tick: driving 65 frozen enemies\n"
              "enemy tick: driving 65 frozen enemies\n")
    return root


def case_clean(root):
    """正控：两端日志齐全、死亡后两个计数器都读到 0。这一例应当允许 PASS。"""
    for role in ("A", "B"):
        d = os.path.join(root, role)
        os.makedirs(os.path.join(d, "BepInEx", "plugins", "etgm_logs"), exist_ok=True)
        write(os.path.join(d, "player.log"), "no exceptions here\n")
        write(os.path.join(d, "frame-times.tsv"),
              "seconds\tdeltaMs\tframe\tloading\n1.0\t20.0\t1\tFalse\n2.0\t21.0\t2\tFalse\n")
        write(os.path.join(d, "frame-times-status.json"),
              json.dumps({"enabled": True, "rows": 2, "closeReason": "probe-close"}))
        write(os.path.join(d, "BepInEx", "plugins", "etgm_logs", "etgm_pid1.log"),
              "enemy tick: driving 65 frozen enemies\n"
              "boss children death retained id=87 replica=True advanced=1\n"
              "enemy tick: driving 62 frozen enemies\n"
              "enemy tick: driving 62 frozen enemies\n"
              "COMPANION: local=0 proxies=0 sent=0\n")
    return root


def main():
    base = tempfile.mkdtemp(prefix="go93p-negative-")
    ok = True
    try:
        scenarios = [
            ("empty", case_empty_window, {"criterion3_logFlood": ["UNVERIFIED"]}),
            ("no-client", case_no_client, {"criterion3_logFlood": ["UNVERIFIED"]}),
            ("truncated-frames", case_truncated_frames, {"criterion1_frameDrop": ["UNVERIFIED"]}),
            ("reaped-only", case_reaped_only, {"criterion2_leaks": ["UNVERIFIED"]}),
            # 死亡后计数一行都没回落 = 真泄漏，必须 FAIL。判 PASS 就是假通过。
            ("no-drop", case_no_drop, {"criterion2_leaks": ["FAIL"]}),
            ("clean", case_clean, {"criterion2_leaks": ["PASS"], "criterion3_logFlood": ["PASS"]}),
        ]
        for name, build, checks in scenarios:
            root = os.path.join(base, name)
            build(root)
            result, err = run(SCRIPT, root)
            if result is None:
                print("FAIL " + name + ": 脚本报错 " + err.strip()[:200])
                ok = False
                continue
            for key, allowed in checks.items():
                if not expect(name, result, key, allowed):
                    ok = False
        # 正控反向：clean 窗口的 ② 必须真的读出「回落 + proxies=0」，
        # 而不是靠"读不到"蒙混。
        clean_result, _ = run(SCRIPT, os.path.join(base, "clean"))
        after = (clean_result or {}).get("criterion2_leaks") or {}
        before = after.get("enemyStatesBeforeDeath")
        dropped = after.get("enemyStatesAfterDeath")
        proxies = after.get("companionProxiesAfterDeath")
        if before is None or dropped is None or dropped >= before or proxies != 0:
            print("FAIL clean: ② 应读到 65→62 且 proxies=0，实际 "
                  + repr(before) + "→" + repr(dropped) + " proxies=" + repr(proxies))
            ok = False
        else:
            print("PASS clean: ② 读到 enemyStates " + str(before) + "→" + str(dropped) + " proxies=0")
    finally:
        shutil.rmtree(base, ignore_errors=True)
    print("NEGATIVE-CONTROLS " + ("PASS" if ok else "FAIL"))
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
