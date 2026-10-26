#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""#83 故障宝箱双魔眼 Glitch Beholsters：原生收据离线复算。

读 <run>/{A,B}/receipts/cycle-<n>/<case>.json 与每端的 canonical
  （旧 native/<role>/ 布局也接受：该层级是本 lane 最初的错误假设，
  真实驱动写的是 <output>/<role>/receipts/...，见 wrapper 同一条修正）
projectile-instance.json，复算：
  * 每周期每 case 两端都有收据、role/case/cycle/instance 与路径一致；
  * canonical 证据 validated=true、harnessFailed=false、unobserved=false、
    conclusions 五组全过、checks 全过；
  * A 端不得出现 product gap；B 端只在 pair/single 登记
    UNCOVERED(product-gap:client-glitch-material)，control 不得有 gap；
  * 两端同一 cycle/case 的 body.count 一致。

退出码：0 = PASS 或 PRODUCT_GAP；1 = FAIL_NATIVE；2 = INVALID（夹具/收据不成立）。
"""
import json
import sys
from pathlib import Path

ISSUE = 83
INSTANCE = "bossintro-glitchbeholster"
TEST_ID = "boss-presentation/beholster-glitch-pair"
GAP_ID = "client-glitch-material"
CASES = ("control", "single", "pair")
GROUPS = ("objectExists", "screenVisible", "peersSync", "performance", "glitchMaterial")
ALLOWED = {
    "NATIVE_OBSERVED_REVIEW_REQUIRED",
    "NATIVE_OBSERVED_PRODUCT_GAP",
    "FAIL_NATIVE",
}


def load(path):
    with path.open("r", encoding="utf-8") as handle:
        return json.load(handle)


def role_root(root, role):
    """Real layout is <run>/<role>/...; legacy <run>/native/<role>/ is still readable.

    The real window writes the former (driver: Path.Combine(output, "receipts")); both the wrapper
    and this analyzer used to look only under native/, so a fully observed window read as
    INVALID(missing-receipts). Never merge both layouts: a stale duplicate would silently override
    the current run, so two populated layouts are refused instead.
    """
    plain = root / role
    legacy = root / "native" / role
    if (plain / "receipts").is_dir() and (legacy / "receipts").is_dir():
        raise ValueError("ambiguous evidence layout for role " + role
                         + ": both <role>/receipts and native/<role>/receipts exist")
    if (legacy / "receipts").is_dir() and not (plain / "receipts").is_dir():
        return legacy
    return plain


def find_receipts(root):
    receipts = {}
    for role in ("A", "B"):
        base = role_root(root, role) / "receipts"
        if not base.is_dir():
            continue
        for path in sorted(base.glob("cycle-*/*.json")):
            try:
                cycle = int(path.parent.name.split("cycle-", 1)[1])
            except (IndexError, ValueError):
                receipts[(role, "?", path.stem)] = (path, None)
                continue
            receipts[(role, cycle, path.stem)] = (path, load(path))
    return receipts


def canonical_evidence(root, role):
    path = role_root(root, role) / "projectile-instance.json"
    if not path.is_file():
        return None
    try:
        return load(path)
    except json.JSONDecodeError:
        return None


def check_evidence(role, evidence, problems):
    if evidence is None:
        problems.append("INVALID missing canonical evidence: " + role)
        return
    if evidence.get("schema") != 1:
        problems.append("INVALID evidence schema: " + role)
    if evidence.get("issue") != ISSUE:
        problems.append("INVALID evidence issue: " + role)
    if evidence.get("instanceId") != INSTANCE:
        problems.append("INVALID evidence instanceId: " + role)
    if evidence.get("testId") != TEST_ID:
        problems.append("INVALID evidence testId: " + role)
    if evidence.get("role") != role:
        problems.append("INVALID evidence role: " + role)
    if evidence.get("harnessFailed"):
        problems.append("INVALID(harness) evidence harnessFailed: " + role + " " + str(evidence.get("harnessReason")))
    if evidence.get("validated") is not True:
        problems.append("INVALID evidence not validated: " + role)
    if evidence.get("unobserved") is not False:
        problems.append("INVALID evidence unobserved: " + role)
    checks = evidence.get("checks") or []
    if not checks:
        problems.append("INVALID evidence has no checks: " + role)
    for item in checks:
        if item.get("passed") is not True:
            problems.append("FAIL check: " + role + " " + str(item.get("case")) + " " + str(item.get("name")))
    conclusions = evidence.get("conclusions") or {}
    for group in GROUPS:
        row = conclusions.get(group)
        if not isinstance(row, dict):
            problems.append("INVALID missing group: " + role + " " + group)
            continue
        if row.get("passed") is not True:
            problems.append("FAIL group: " + role + " " + group)
        if not row.get("checks"):
            problems.append("INVALID empty group: " + role + " " + group)
    status = evidence.get("status")
    if status not in ALLOWED and status != "FAIL_HARNESS":
        problems.append("INVALID evidence status: " + role + " " + str(status))


def main(argv):
    if len(argv) < 2:
        print("usage: analyze_glitchbeholster.py <run-root> [--csv PATH] [--json PATH]", file=sys.stderr)
        return 2
    root = Path(argv[1])
    csv_path = None
    json_path = None
    index = 2
    while index < len(argv):
        if argv[index] == "--csv" and index + 1 < len(argv):
            csv_path = Path(argv[index + 1]); index += 2
        elif argv[index] == "--json" and index + 1 < len(argv):
            json_path = Path(argv[index + 1]); index += 2
        else:
            print("unknown argument: " + argv[index], file=sys.stderr)
            return 2
    if not root.is_dir():
        print("run root is missing: " + str(root), file=sys.stderr)
        return 2

    problems = []
    rows = []
    try:
        receipts = find_receipts(root)
        evidence = {role: canonical_evidence(root, role) for role in ("A", "B")}
    except ValueError as error:
        summary = {"schema": 1, "issue": ISSUE, "instanceId": INSTANCE, "testId": TEST_ID,
                   "verdict": "INVALID", "rows": [], "productGap": [],
                   "problems": ["INVALID " + str(error)], "receipts": 0}
        if json_path is not None:
            with json_path.open("w", encoding="utf-8") as handle:
                json.dump(summary, handle, ensure_ascii=False, indent=2)
        print("INVALID " + str(error), file=sys.stderr)
        return 2
    for role in ("A", "B"):
        if not any(key[0] == role for key in receipts):
            problems.append("INVALID no receipts for role: " + role)
    for role in ("A", "B"):
        check_evidence(role, evidence[role], problems)

    selected = {}
    for (role, cycle, case), (path, receipt) in receipts.items():
        if receipt is None:
            problems.append("INVALID unreadable receipt: " + str(path))
            continue
        if receipt.get("schema") != 1 or receipt.get("issue") != ISSUE:
            problems.append("INVALID receipt header: " + str(path))
        if receipt.get("instanceId") != INSTANCE:
            problems.append("INVALID receipt instanceId: " + str(path))
        if receipt.get("role") != role:
            problems.append("INVALID receipt role: " + str(path))
        if receipt.get("case") != case:
            problems.append("INVALID receipt case: " + str(path))
        if receipt.get("cycle") != cycle:
            problems.append("INVALID receipt cycle: " + str(path))
        if receipt.get("testId") != TEST_ID:
            problems.append("INVALID receipt testId: " + str(path))
        is_selected = receipt.get("selected") is True
        status = receipt.get("status")
        if is_selected:
            selected[(role, case)] = True
            if status not in ALLOWED:
                problems.append("INVALID selected receipt status: " + str(path) + " " + str(status))
        else:
            if status != "SKIPPED(not-selected)":
                problems.append("INVALID unselected receipt status: " + str(path) + " " + str(status))
        cells = receipt.get("cells") or []
        body_count = None
        dungeon_flag = None
        for cell in cells:
            if cell.get("key") == "body.count":
                body_count = cell.get("observed")
            if cell.get("key") == "material.dungeonFlag":
                dungeon_flag = cell.get("observed")
        rows.append({
            "role": role,
            "cycle": cycle,
            "case": case,
            "selected": is_selected,
            "status": status,
            "bodies": body_count,
            "isGlitchDungeon": dungeon_flag,
            "gaps": [gap.get("id") for gap in (receipt.get("productGaps") or []) if isinstance(gap, dict)],
        })

    # The same case/cycle must exist on both peers and carry the same body count.
    for (role, case) in list(selected.keys()):
        for cycle in range(1, 6):
            mine = receipts.get((role, cycle, case))
            if mine is None:
                continue
            other = "B" if role == "A" else "A"
            peer = receipts.get((other, cycle, case))
            if peer is None:
                problems.append("INVALID missing peer receipt: " + other + " cycle=" + str(cycle) + " case=" + case)
                continue
            mine_count = None
            peer_count = None
            for cell in (mine[1].get("cells") or []):
                if cell.get("key") == "body.count":
                    mine_count = cell.get("observed")
            for cell in (peer[1].get("cells") or []):
                if cell.get("key") == "body.count":
                    peer_count = cell.get("observed")
            if mine_count != peer_count:
                problems.append("FAIL body count parity: cycle=" + str(cycle) + " case=" + case
                                + " A=" + str(peer_count) + " B=" + str(mine_count))

    # Product gap bookkeeping: only the client side, only pair/single.
    gap_cases = set()
    for row in rows:
        if row["gaps"]:
            if row["role"] != "B":
                problems.append("INVALID product gap on authority: " + row["case"])
            for gap in row["gaps"]:
                if gap != GAP_ID:
                    problems.append("INVALID unknown product gap: " + str(gap))
            if row["role"] == "B" and row["case"] in ("pair", "single"):
                gap_cases.add(row["case"])
            else:
                problems.append("INVALID product gap outside pair/single: " + row["case"])
    if gap_cases and gap_cases != {"pair", "single"}:
        problems.append("INVALID partial product gap coverage: " + ",".join(sorted(gap_cases)))
    fail_native = [row for row in rows if row["status"] == "FAIL_NATIVE"]

    if problems:
        verdict = "INVALID" if any(item.startswith("INVALID") for item in problems) else "FAIL"
    elif fail_native:
        verdict = "FAIL"
    elif gap_cases:
        verdict = "PRODUCT_GAP"
    else:
        verdict = "PASS"

    summary = {
        "schema": 1,
        "issue": ISSUE,
        "instanceId": INSTANCE,
        "testId": TEST_ID,
        "verdict": verdict,
        "rows": rows,
        "productGap": sorted(gap_cases),
        "problems": problems,
        "receipts": len(rows),
    }
    if csv_path is not None:
        csv_path.parent.mkdir(parents=True, exist_ok=True)
        with csv_path.open("w", encoding="utf-8", newline="") as handle:
            handle.write("role,cycle,case,selected,status,bodies,isGlitchDungeon,gaps\n")
            for row in rows:
                handle.write(",".join([
                    row["role"], str(row["cycle"]), row["case"], str(row["selected"]),
                    str(row["status"]), str(row["bodies"]), str(row["isGlitchDungeon"]),
                    "|".join(row["gaps"]),
                ]) + "\n")
    if json_path is not None:
        json_path.parent.mkdir(parents=True, exist_ok=True)
        with json_path.open("w", encoding="utf-8") as handle:
            json.dump(summary, handle, ensure_ascii=False, indent=2)
    print("GLITCH-BEHOLSTER-ANALYSIS verdict=" + verdict + " receipts=" + str(len(rows))
          + " gaps=" + ",".join(sorted(gap_cases)))
    for item in problems:
        print("PROBLEM " + item)
    if verdict == "PASS":
        return 0
    if verdict == "PRODUCT_GAP":
        return 0
    if verdict == "FAIL":
        return 1
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv))
