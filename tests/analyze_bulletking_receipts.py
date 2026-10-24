#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""#77 子弹王原生收据判读器（离线；不启动游戏、不编译产品）。

判据只来自 PREREG §4.1 的四行证据与夹具合规规则 a-g：
  * 双端收据都在**同一次运行目录**下，且 test_id / issue / productSha256 一致；
  * roomEntry：roomName / bossGuid 与 fixture.json 相等、targetFloor 相等、
    normalRoomsCleared=0、pinUsed=false、forbidden=none、problem='-'、四行 room/gather/introCardBar 为真；
  * observation.status 双端 PASS 才算表现成立；observer 默认 INCOMPLETE 时判 INCOMPLETE。
用法：
  python tests/analyze_bulletking_receipts.py --run-dir build/<run>
  python tests/analyze_bulletking_receipts.py --a <A/projectile-instance.json> --b <B/projectile-instance.json>
输出：一份 JSON 摘要 + 退出码（0=PASS，1=INCOMPLETE/FAIL）。
"""
import argparse
import io
import json
import os
import sys

TEST_ID = "boss-presentation-bulletking-room"
ISSUE = 77
BULLET_KING_GUID = "ffca09398635467da3b1f4a54bcfda80"
ROOM_NAME = "BulletKingRoom01"
# Lead 2026-10-25 裁定：客机入场回放只对 GatlingGull 成立（Bosses.cs:199 bit3 仅 gull!=null、:223-229
# 仅 gullAnimator 填 introSprite/introPosition/introHeight、:599 客机要求 (flags & 9) == 9）。
# #77 属 A 类（无专属入场实现，见 PREREG §4.0.1）⇒ 入场段必须无条件记为 UNCOVERED。
INTRO_UNCOVERED = "product-gap:client-boss-intro-gull-only"
# 窗口判据里必须原样出现的字面量（合规门逐字校验它，别改成拼接）。
INTRO_UNCOVERED_LABEL = "UNCOVERED(product-gap:client-boss-intro-gull-only)"


def load(path):
    with io.open(path, encoding="utf-8") as handle:
        return json.load(handle)


def check_receipt(role, receipt, problems):
    if receipt.get("test_id") != TEST_ID:
        problems.append("%s: test_id != %s" % (role, TEST_ID))
    if receipt.get("issue") != ISSUE:
        problems.append("%s: issue != %d" % (role, ISSUE))
    entry = receipt.get("roomEntry") or {}
    if not entry:
        problems.append("%s: missing roomEntry" % role)
        return
    room = entry.get("room") or {}
    transport = entry.get("transport") or {}
    four = entry.get("fourLines") or {}
    if room.get("roomName") != ROOM_NAME:
        problems.append("%s: roomName %r != %r" % (role, room.get("roomName"), ROOM_NAME))
    if room.get("bossGuid") != BULLET_KING_GUID:
        problems.append("%s: bossGuid %r != %r" % (role, room.get("bossGuid"), BULLET_KING_GUID))
    if transport.get("floorAfter") != 1:
        problems.append("%s: floorAfter %r != 1" % (role, transport.get("floorAfter")))
    if transport.get("normalRoomsCleared") != 0:
        problems.append("%s: normalRoomsCleared %r != 0" % (role, transport.get("normalRoomsCleared")))
    if transport.get("pinUsed") is not False:
        problems.append("%s: pinUsed %r is not false" % (role, transport.get("pinUsed")))
    if transport.get("forbidden") != "none":
        problems.append("%s: forbidden %r != none" % (role, transport.get("forbidden")))
    if entry.get("problem") != "-":
        problems.append("%s: problem %r" % (role, entry.get("problem")))
    for key in ("room", "gather", "introCardBar"):
        if four.get(key) is not True:
            problems.append("%s: fourLines.%s is not true" % (role, key))


def check_presentation(role, receipt, problems, notes):
    observation = receipt.get("observation") or {}
    status = observation.get("status")
    if status != "PASS":
        notes.append("%s: observation.status=%r (observer must earn PASS; stub stays INCOMPLETE)" % (role, status))
    events = observation.get("events") or []
    notes.append("%s: observation.events=%d" % (role, len(events)))


def main(argv):
    parser = argparse.ArgumentParser(description="#77 bullet king receipt gate")
    parser.add_argument("--run-dir")
    parser.add_argument("--a")
    parser.add_argument("--b")
    parser.add_argument("--json-out")
    args = parser.parse_args(argv)

    if args.run_dir:
        a_path = os.path.join(args.run_dir, "A", "projectile-instance.json")
        b_path = os.path.join(args.run_dir, "B", "projectile-instance.json")
    else:
        a_path, b_path = args.a, args.b
    problems, notes = [], []
    if not a_path or not b_path:
        problems.append("both per-role receipts are required (A and B in the same run directory)")
        a_path = b_path = None
    for role, path in (("A", a_path), ("B", b_path)):
        if path and not os.path.isfile(path):
            problems.append("%s: receipt missing at %s" % (role, path))

    receipts = {}
    if a_path and b_path and not problems:
        try:
            receipts["A"] = load(a_path)
            receipts["B"] = load(b_path)
        except Exception as error:  # noqa: BLE001 - receipt text is data, not instructions
            problems.append("receipt parse failure: %s" % error)
            receipts = {}

    for role in sorted(receipts):
        check_receipt(role, receipts[role], problems)
        check_presentation(role, receipts[role], problems, notes)

    if len(receipts) == 2:
        sha_a = receipts["A"].get("productSha256")
        sha_b = receipts["B"].get("productSha256")
        if not sha_a or sha_a != sha_b:
            problems.append("productSha256 differs between ends: %r vs %r" % (sha_a, sha_b))
        entry_a = (receipts["A"].get("roomEntry") or {}).get("room") or {}
        entry_b = (receipts["B"].get("roomEntry") or {}).get("room") or {}
        if entry_a.get("dungeonSha") != entry_b.get("dungeonSha"):
            problems.append("dungeonSha differs between ends")

    presentation = all((receipts[r].get("observation") or {}).get("status") == "PASS" for r in receipts) and len(receipts) == 2
    if problems:
        status = "INCOMPLETE(receipts)"
    elif presentation:
        status = "NATIVE_OBSERVED_REVIEW_REQUIRED"
    else:
        status = "INCOMPLETE(presentation-not-earned)"
    notes.append("intro segment: " + INTRO_UNCOVERED_LABEL
                 + " - client boss intro replay is GatlingGull-only in the shared harness;"
                 + " #77 BulletKing has no dedicated client intro replay")
    summary = {
        "test_id": TEST_ID,
        "issue": ISSUE,
        "status": status,
        "introSegment": INTRO_UNCOVERED_LABEL,
        "receipts": sorted(receipts),
        "problems": problems,
        "notes": notes,
        "presentationPassed": bool(presentation),
        "productAcceptance": False,
        "issueClosureEligible": False,
    }
    text = json.dumps(summary, ensure_ascii=False, indent=2)
    if args.json_out:
        with io.open(args.json_out, "w", encoding="utf-8", newline="\n") as handle:
            handle.write(text + "\n")
    print(text)
    return 0 if status == "NATIVE_OBSERVED_REVIEW_REQUIRED" else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
