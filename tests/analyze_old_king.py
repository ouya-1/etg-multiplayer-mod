#!/usr/bin/env python3
"""#78 旧王 Old King 表现收据的离线复算器（不启动游戏、不联网）。

输入：一个 native 输出目录，例如 build/lane-78-a3/native-78-<ts>/。runner 的真实布局是
    <root>/A|B/receipts/cycle-<n>/<case>.json
    <root>/A|B/projectile-instance.json（cycle 1 的规范证据，作为存在性检查）
（tests/RealPlayProbe.cs:103：每端 output 就是 <runner OutputDirectory>/<role>）。
为兼容把两端 staging 到 native/ 的旧 wrapper，<root>/native/<role>/... 仍被接受（direct 优先）。

做三件事：
  1) 校验每份收据的公共头字段齐全（票面/入口/身份/窗口/血量/输入恢复/drops/uncovered/cells）。
  2) 对单元格独立复算 equal：按 RULES 里的规则从 observed 重算，而不是照抄收据里的 equal。
  3) 输出 CSV（逐项 expected/observed/recomputed/reason）与 summary JSON；任何不一致 -> exit 1。

用法：
    python tests/analyze_old_king.py <native-out-dir> [--csv <path>] [--json <path>]
失败分类：INVALID(夹具/收据本身不成立) 与 FAIL_NATIVE（收据成立但判据不成立）分开报。
"""

import argparse
import contextlib
import csv
import io
import json
import os
import re
import shutil
import sys
import tempfile

CASES = ("n1", "n2", "n4", "n5")
REQUIRED = (
    "schema", "issue", "testId", "instanceId", "case", "cycle", "repeatsPlanned",
    "casesRequested", "boss", "selected", "status", "role", "runId", "argv",
    "productSha256", "productPath", "cameraView", "observationMode", "window",
    "fixtureHealth", "fixtureHealthNoRefill", "fixtureHealthArmed",
    "fixtureHealthRestored", "inputRestored", "externalMonitoring", "drops",
    "cells", "checks", "uncovered",
)
UNCOVERED_CELLS = {
    ("n1", "particles.lights"): "ticket-U",
}
# Zero-good counters: the receipt publishes equal=(count == 0) for these columns (driver
# RealPlayBossPresentationOldKing.cs:2791-2796). truth() maps a count to count > 0, so the generic
# branch would invert them; w2 produced exactly 6 false FAIL_NATIVE cells this way (B/n1 rxInvalid
# and nativeIntro in all three cycles).
ZERO_IS_PASS_COLUMNS = {"client.rxInvalid", "client.nativeIntro"}
# Lead 通则（2026-10-24）「空见证不得作判据」：跨端判据的关键见证量如果在权威端（A 侧）也是 0
# 或缺失，必须记 UNOBSERVED，严禁记 FAIL_NATIVE。本 analyzer 只有 B 侧这 5 列是跨端判据。
#   client.frames      <- A window.frames（主机是否真的产出了 boss 帧）
#   client.rxInvalid   <- B 自己的 client.frames（客机是否真的收到过帧）
#   client.nativeIntro <- B 自己的 client.frames
#   client.deathShow   <- A death.entry（主机是否真实进入死亡链）
#   children.mirror    <- A attachments.animators peak（主机是否有可镜像的子动画体）
CROSS_END_WITNESS = {
    "client.frames": ("A", "window.frames"),
    "client.rxInvalid": ("B", "client.frames"),
    "client.nativeIntro": ("B", "client.frames"),
    "client.deathShow": ("A", "death.entry"),
    "children.mirror": ("A", "attachments.animators"),
}


def truth(observed):
    if isinstance(observed, bool):
        return observed
    if isinstance(observed, (int, float)):
        return observed > 0
    if isinstance(observed, str):
        low = observed.strip().lower()
        if low in ("true", "1"):
            return True
        if low in ("false", "0", ""):
            return False
        if "/" in low:
            left, right = low.split("/", 1)
            return left.strip() == "true" and right.strip() == "true"
    return None


def recompute(cell):
    case = cell.get("case") or cell.get("stage")
    column = cell.get("column")
    observed = cell.get("observed")
    if (case, column) in UNCOVERED_CELLS:
        return None, "UNCOVERED(%s)" % UNCOVERED_CELLS[(case, column)]
    if cell.get("equal") is None:
        reason = cell.get("reason") or "other-role"
        return None, "not-asserted(%s)" % reason
    if column == "client.introSpritePhase":
        generic = re.search(r"genericPeak=(\d+)", str(observed))
        child = re.search(r"kingIntroFrames=(\d+)", str(observed))
        if not generic or not child:
            return None, "INCOMPLETE(intro-counts-missing)"
        return int(generic.group(1)) > 0 or int(child.group(1)) > 0, "recomputed actual intro materials"
    if column == "death.explosions":
        match = re.fullmatch(r"authored=(\d+)/(\d+) big=(\d+)", str(observed))
        if not match:
            return None, "INCOMPLETE(authored-explosion-counts-missing)"
        actual, authored, big = [int(value) for value in match.groups()]
        return authored > 0 and actual == authored and big == 1, "recomputed authored VFX counts"
    if column == "client.deathShow":
        fields = dict(re.findall(r"(deathShows|kingDieFrames|throne|light)=([^ ]+)", str(observed)))
        if len(fields) != 4:
            return None, "INCOMPLETE(client-death-show-evidence-missing)"
        positive = (fields["deathShows"].isdigit() and int(fields["deathShows"]) > 0
                    and fields["kingDieFrames"].isdigit() and int(fields["kingDieFrames"]) > 0
                    and fields["throne"] == "True" and fields["light"] == "True")
        return positive, "recomputed client native death chain"
    if column in ZERO_IS_PASS_COLUMNS:
        raw = truth(observed)
        if raw is None:
            return None, "unparseable observed=%r" % (observed,)
        return (not raw), "recomputed: zero is the passing value for this column"
    if column in ("client.frames", "client.rxInvalid", "client.nativeIntro",
                  "client.deathShow", "children.mirror", "bar",
                  "death.explosions", "bar.retirement", "exit.actorGone",
                  "exit.actorGoneFrame", "exit.corpse", "body.aiActor"):
        value = truth(observed)
        if value is None:
            if isinstance(observed, str) and observed.startswith("authored="):
                return None, "composite: see receipt checks"
            return None, "unparseable observed=%r" % (observed,)
        return value, "recomputed from observed"
    value = truth(observed)
    if value is None:
        return None, "composite: see receipt checks"
    return value, "recomputed from observed"


def resolve_role_dir(root, role):
    """Runner layout is <root>/<role>; keep <root>/native/<role> for wrapper-staged runs."""
    direct = os.path.join(root, role)
    if os.path.isdir(direct):
        return direct
    return os.path.join(root, "native", role)


def _number(value):
    if isinstance(value, bool):
        return 1 if value else 0
    if isinstance(value, (int, float)):
        return value
    if isinstance(value, str) and value.strip().isdigit():
        return int(value.strip())
    return None


def _cell_observed(receipt, column):
    for cell in receipt.get("cells") or []:
        if cell.get("column") == column:
            return cell.get("observed")
    return None


def witness_number(spec, role, cycle, case, receipt, receipts_by_role):
    """返回权威端见证量；缺失或 0 表示空见证。"""
    spec_role, key = spec
    source = receipt if spec_role == role else receipts_by_role.get((spec_role, str(cycle), case))
    if source is None:
        return None
    if key == "window.frames":
        return _number((source.get("window") or {}).get("frames"))
    observed = _cell_observed(source, key)
    if key == "death.entry":
        match = re.search(r"onBossDeath=(True|False) frame=(-?\d+)", str(observed))
        if not match:
            return None
        return 1 if match.group(1) == "True" and int(match.group(2)) >= 0 else 0
    if key == "attachments.animators":
        match = re.search(r"peak=(\d+)", str(observed))
        return int(match.group(1)) if match else None
    return _number(observed)


def find_receipts(root):
    found = []
    for role in ("A", "B"):
        base = os.path.join(resolve_role_dir(root, role), "receipts")
        if not os.path.isdir(base):
            continue
        for cycle_dir in sorted(os.listdir(base)):
            if not cycle_dir.startswith("cycle-"):
                continue
            cycle = cycle_dir[len("cycle-"):]
            for name in sorted(os.listdir(os.path.join(base, cycle_dir))):
                if not name.endswith(".json"):
                    continue
                case = name[:-5]
                if case not in CASES:
                    continue
                path = os.path.join(base, cycle_dir, name)
                found.append((role, cycle, case, path))
    return found


def _self_test_receipt(role, cycle, case, cells):
    receipt = {name: 0 for name in REQUIRED}
    receipt.update({"schema": 1, "issue": 78, "testId": "self-test", "instanceId": "self-test",
                    "case": case, "cycle": cycle, "role": role, "runId": role,
                    "casesRequested": "n1", "status": "PASS", "window": {"frames": 0},
                    "drops": {}, "cells": cells, "checks": [], "uncovered": []})
    return receipt


def _self_test_site(root, authority_frames, client_frames, rx_observed, rx_equal):
    for role in ("A", "B"):
        os.makedirs(os.path.join(root, role, "receipts", "cycle-1"), exist_ok=True)
        with open(os.path.join(root, role, "projectile-instance.json"), "w", encoding="utf-8") as handle:
            json.dump({}, handle)
    authority = _self_test_receipt("A", 1, "n1", [])
    authority["window"] = {"frames": authority_frames}
    client = _self_test_receipt("B", 1, "n1", [
        {"stage": "n1", "column": "client.frames", "expected": "client received boss frames",
         "observed": client_frames, "equal": True, "reason": None},
        {"stage": "n1", "column": "client.rxInvalid", "expected": "client rejected no boss frame",
         "observed": rx_observed, "equal": rx_equal, "reason": None},
        {"stage": "n1", "column": "client.nativeIntro", "expected": "client never runs native entrance",
         "observed": 0, "equal": True, "reason": None},
    ])
    with open(os.path.join(root, "A", "receipts", "cycle-1", "n1.json"), "w", encoding="utf-8") as handle:
        json.dump(authority, handle)
    with open(os.path.join(root, "B", "receipts", "cycle-1", "n1.json"), "w", encoding="utf-8") as handle:
        json.dump(client, handle)


def run_matrix_self_test():
    """Positive and negative controls for the real Old King presentation fields."""
    controls = [
        ("intro-generic", "n1", "client.introSpritePhase",
         "genericPeak=1 kingIntroFrames=0 phaseSeen=4", True),
        ("intro-child", "n1", "client.introSpritePhase",
         "genericPeak=0 kingIntroFrames=17 phaseSeen=4", True),
        ("intro-missing", "n1", "client.introSpritePhase",
         "genericPeak=0 kingIntroFrames=0 phaseSeen=4", False),
        ("explosions-complete", "n4", "death.explosions", "authored=15/15 big=1", True),
        ("explosions-short", "n4", "death.explosions", "authored=1/15 big=0", False),
        ("explosions-big-missing", "n4", "death.explosions", "authored=15/15 big=0", False),
        ("client-death-complete", "n4", "client.deathShow",
         "deathShows=1 kingDieFrames=7 throne=True light=True", True),
        ("client-king-die-missing", "n4", "client.deathShow",
         "deathShows=1 kingDieFrames=0 throne=True light=True", False),
        ("client-throne-missing", "n4", "client.deathShow",
         "deathShows=1 kingDieFrames=7 throne=False light=True", False),
        ("client-light-missing", "n4", "client.deathShow",
         "deathShows=1 kingDieFrames=7 throne=True light=False", False),
    ]
    failures = []
    for name, case, column, observed, expected in controls:
        actual, reason = recompute({"stage": case, "column": column, "observed": observed,
                                    "equal": expected, "reason": None})
        ok = actual is expected
        print("%s %s recomputed=%r expected=%r" % ("OK  " if ok else "BAD ", name, actual, expected))
        if not ok:
            failures.append(name)
    return failures


def run_self_test():
    """负控：权威端 0 / 客端 0 必须 UNOBSERVED；见证缺失必须 INCOMPLETE；真例外才 FAIL_NATIVE。"""
    scenarios = [
        ("empty-witness", 0, 0, 0, True, 0, "PASS_OFFLINE", 0),
        ("witness-present-pass", 100, 1, 0, True, 0, "PASS_OFFLINE", 0),
        ("real-mismatch", 100, 1, 0, False, 1, "FAIL_NATIVE", 1),
        ("missing-observed", 100, 1, None, True, 2, "INCOMPLETE", 0),
    ]
    failures = run_matrix_self_test()
    temp_root = tempfile.mkdtemp(prefix="oldking-selftest-")
    try:
        for name, authority_frames, client_frames, rx_observed, rx_equal, want_exit, want_status, want_failed in scenarios:
            root = os.path.join(temp_root, name)
            _self_test_site(root, authority_frames, client_frames, rx_observed, rx_equal)
            json_path = os.path.join(temp_root, name + ".json")
            csv_path = os.path.join(temp_root, name + ".csv")
            with contextlib.redirect_stdout(io.StringIO()):
                code = main([root, "--json", json_path, "--csv", csv_path])
            with open(json_path, "r", encoding="utf-8") as handle:
                summary = json.load(handle)
            with open(csv_path, "r", encoding="utf-8", newline="") as handle:
                rows = list(csv.DictReader(handle))
            ok = (code == want_exit and summary["status"] == want_status
                  and summary["failed"] == want_failed)
            if name == "empty-witness":
                ok = ok and any(row["reason"].startswith("UNOBSERVED(empty-witness") for row in rows)
            if name == "missing-observed":
                ok = ok and any(row["reason"].startswith("INCOMPLETE(") for row in rows)
            print("%s %s exit=%d status=%s failed=%d uncovered=%d"
                  % ("OK  " if ok else "BAD ", name, code, summary["status"],
                     summary["failed"], summary["uncovered"]))
            if not ok:
                failures.append(name)
    finally:
        shutil.rmtree(temp_root, ignore_errors=True)
    print("SELF_TEST=" + ("PASS" if not failures else "FAIL " + ",".join(failures)))
    return 0 if not failures else 1


def main(argv):
    parser = argparse.ArgumentParser()
    parser.add_argument("native_out", nargs="?", default=None)
    parser.add_argument("--csv", default=None)
    parser.add_argument("--json", default=None)
    parser.add_argument("--self-test", action="store_true", dest="self_test",
                        help="run the empty-witness negative controls and exit")
    args = parser.parse_args(argv)
    if args.self_test:
        return run_self_test()
    if not args.native_out:
        parser.error("native_out is required unless --self-test is used")

    root = os.path.abspath(args.native_out)
    rows = []
    problems = []
    summary = {"schema": 1, "issue": 78, "testId": "boss-presentation/old-king-abbey",
               "nativeOut": root, "roles": {}, "receipts": 0, "cells": 0,
               "failed": 0, "uncovered": 0, "invalid": [], "status": "INVALID(no-receipts)"}
    if not os.path.isdir(root):
        print("INVALID missing native output directory: %s" % root)
        return 2
    receipts = find_receipts(root)
    if not receipts:
        print("INVALID no receipts under %s/<role>/receipts/cycle-*/<case>.json"
              " (native/<role> also accepted)" % root)
        return 2
    loaded = []
    for role, cycle, case, path in receipts:
        try:
            with open(path, "r", encoding="utf-8") as handle:
                receipt = json.load(handle)
        except Exception as error:  # noqa: BLE001 - report the concrete error
            problems.append("INVALID(unreadable-receipt) %s %s" % (path, error))
            continue
        loaded.append((role, cycle, case, path, receipt))
    receipts_by_role = {(role, str(cycle), case): receipt for role, cycle, case, _path, receipt in loaded}
    for role, cycle, case, path, receipt in loaded:
        missing = [name for name in REQUIRED if name not in receipt]
        if missing:
            problems.append("INVALID(missing-fields) %s missing=%s" % (path, ",".join(missing)))
        summary["receipts"] += 1
        summary["roles"].setdefault(role, 0)
        summary["roles"][role] += 1
        for cell in receipt.get("cells") or []:
            summary["cells"] += 1
            declared = cell.get("equal")
            observed = cell.get("observed")
            # Lead 通则 ①：被判据但见证缺失 -> INCOMPLETE（exit 2），不许落到 FAIL_NATIVE。
            if declared is not None and (observed is None or observed == ""):
                summary["uncovered"] += 1
                problems.append("INCOMPLETE(missing-observed) %s %s/%s"
                                % (path, cell.get("stage"), cell.get("column")))
                rows.append({
                    "role": role, "cycle": cycle, "case": case,
                    "stage": cell.get("stage"), "column": cell.get("column"),
                    "expected": cell.get("expected"), "observed": observed,
                    "declared": declared, "recomputed": None,
                    "reason": "INCOMPLETE(missing-observed)",
                    "receipt": os.path.relpath(path, root).replace("\\", "/"),
                })
                continue
            # Lead 通则 ②：跨端判据的权威端见证为 0/缺失 -> UNOBSERVED，不许判 FAIL_NATIVE。
            witness_spec = CROSS_END_WITNESS.get(cell.get("column")) if (role == "B" and declared is not None) else None
            if witness_spec is not None:
                witness = witness_number(witness_spec, role, cycle, case, receipt, receipts_by_role)
                if witness is None or witness == 0:
                    summary["uncovered"] += 1
                    rows.append({
                        "role": role, "cycle": cycle, "case": case,
                        "stage": cell.get("stage"), "column": cell.get("column"),
                        "expected": cell.get("expected"), "observed": observed,
                        "declared": declared, "recomputed": None,
                        "reason": "UNOBSERVED(empty-witness: authority %s/%s=%r)"
                                  % (witness_spec[0], witness_spec[1], witness),
                        "receipt": os.path.relpath(path, root).replace("\\", "/"),
                    })
                    continue
            recomputed, reason = recompute(cell)
            if recomputed is None:
                summary["uncovered"] += 1
            elif declared is None or bool(declared) != recomputed:
                summary["failed"] += 1
                problems.append("FAIL_NATIVE(recompute-mismatch) %s %s/%s declared=%r recomputed=%r"
                                % (path, cell.get("stage"), cell.get("column"), declared, recomputed))
            rows.append({
                "role": role, "cycle": cycle, "case": case,
                "stage": cell.get("stage"), "column": cell.get("column"),
                "expected": cell.get("expected"), "observed": cell.get("observed"),
                "declared": declared, "recomputed": recomputed, "reason": reason,
                "receipt": os.path.relpath(path, root).replace("\\", "/"),
            })
        for item in receipt.get("uncovered") or []:
            rows.append({"role": role, "cycle": cycle, "case": case, "stage": "uncovered",
                         "column": "", "expected": "", "observed": item, "declared": None,
                         "recomputed": None, "reason": "declared-uncovered",
                         "receipt": os.path.relpath(path, root).replace("\\", "/")})
    for role in ("A", "B"):
        canonical = os.path.join(resolve_role_dir(root, role), "projectile-instance.json")
        if not os.path.isfile(canonical):
            problems.append("INVALID(missing-canonical-evidence) %s" % canonical)
    summary["invalid"] = problems
    # Lead 统一口径：聚合状态由 invalid / failed 计数决定，不再拿问题字符串的先后顺序碰运气。
    #   INVALID 优先（证据/夹具本身不成立时不许被 FAIL_NATIVE 盖掉）> failed>0 才是 FAIL_NATIVE > PASS_OFFLINE。
    invalid_problems = [problem for problem in problems if problem.startswith("INVALID")]
    incomplete_problems = [problem for problem in problems if problem.startswith("INCOMPLETE")]
    if invalid_problems or (incomplete_problems and summary["failed"] > 0):
        summary["status"] = "INVALID"
    elif incomplete_problems:
        summary["status"] = "INCOMPLETE"
    elif summary["failed"] > 0:
        summary["status"] = "FAIL_NATIVE"
    else:
        summary["status"] = "PASS_OFFLINE"
    if args.csv:
        with open(args.csv, "w", newline="", encoding="utf-8") as handle:
            writer = csv.DictWriter(handle, fieldnames=list(rows[0].keys()) if rows else
                                    ["role", "cycle", "case", "stage", "column", "expected",
                                     "observed", "declared", "recomputed", "reason", "receipt"])
            writer.writeheader()
            for row in rows:
                writer.writerow(row)
    if args.json:
        with open(args.json, "w", encoding="utf-8") as handle:
            json.dump(summary, handle, ensure_ascii=False, indent=2)
            handle.write("\n")
    print(json.dumps({k: summary[k] for k in ("status", "receipts", "cells", "failed", "uncovered")},
                     ensure_ascii=False))
    for problem in problems:
        print(problem)
    # Exit codes follow the aggregate status (0=PASS_OFFLINE, 1=FAIL_NATIVE, 2=INVALID).
    if summary["status"] == "PASS_OFFLINE":
        return 0
    if summary["status"] == "FAIL_NATIVE":
        return 1
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
