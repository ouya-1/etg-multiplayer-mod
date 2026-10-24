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
import csv
import json
import os
import sys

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
    ("n1", "client.introSpritePhase"): "product-gap:client-boss-intro-gull-only",
    ("n1", "particles.lights"): "ticket-U",
}
# Zero-good counters: the receipt publishes equal=(count == 0) for these columns (driver
# RealPlayBossPresentationOldKing.cs:2791-2796). truth() maps a count to count > 0, so the generic
# branch would invert them; w2 produced exactly 6 false FAIL_NATIVE cells this way (B/n1 rxInvalid
# and nativeIntro in all three cycles).
ZERO_IS_PASS_COLUMNS = {"client.rxInvalid", "client.nativeIntro"}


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


def main(argv):
    parser = argparse.ArgumentParser()
    parser.add_argument("native_out")
    parser.add_argument("--csv", default=None)
    parser.add_argument("--json", default=None)
    args = parser.parse_args(argv)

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
    for role, cycle, case, path in receipts:
        try:
            with open(path, "r", encoding="utf-8") as handle:
                receipt = json.load(handle)
        except Exception as error:  # noqa: BLE001 - report the concrete error
            problems.append("INVALID(unreadable-receipt) %s %s" % (path, error))
            continue
        missing = [name for name in REQUIRED if name not in receipt]
        if missing:
            problems.append("INVALID(missing-fields) %s missing=%s" % (path, ",".join(missing)))
        summary["receipts"] += 1
        summary["roles"].setdefault(role, 0)
        summary["roles"][role] += 1
        for cell in receipt.get("cells") or []:
            summary["cells"] += 1
            recomputed, reason = recompute(cell)
            declared = cell.get("equal")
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
    if invalid_problems:
        summary["status"] = "INVALID"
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
