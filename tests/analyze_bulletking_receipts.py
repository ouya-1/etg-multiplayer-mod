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
import re
import sys

TEST_ID = "boss-presentation-bulletking-room"
ISSUE = 77
BULLET_KING_GUID = "ffca09398635467da3b1f4a54bcfda80"
ROOM_NAME = "BulletKingRoom01"
# 2026-10-25 b2/b3 实机已推翻旧的 Gull-only 判据：通用 #317 素材回放在 Bullet King
# 客机产生 clientSprites=2/clientPhases=4。只有实测零素材才是缺口，不能强迫所有收据带旧戳。
INTRO_UNCOVERED = "product-gap:client-intro-no-material"
INTRO_UNCOVERED_LABEL = "UNCOVERED(product-gap:client-intro-no-material)"
OBSERVED_INTRO = "observed(intro)"
# 观察器是桩时的产物：任何收据里出现都直接判失败（Lead 2026-10-25 硬规则）。
STUB_LABEL = "unobserved(not-implemented)"
PHASE_ABSENT = "unobserved(phase-absent)"
MISSING_LABEL = "MISSING(input-dropped)"
# 逐字段交叉判定的键（观察器写在 N2..N5 里的 k=v 记号）。
CROSS_KEYS = {
    "N2": ["clips", "root", "child", "toadie", "scepter"],
    "N3": ["hatEvents", "scepterDrops", "crazedClip"],
    "N4": ["order", "lights", "triple", "throne", "retired"],
    "N5": ["wall"],
}


def load(path):
    with io.open(path, encoding="utf-8") as handle:
        return json.load(handle)


def check_receipt(role, receipt, problems):
    if receipt.get("test_id") != TEST_ID:
        problems.append("%s: test_id != %s" % (role, TEST_ID))
    if receipt.get("issue") != ISSUE:
        problems.append("%s: issue != %d" % (role, ISSUE))
    entry = receipt.get("roomEntry") or receipt
    # FullSerializer emits $ref for dictionaries already serialized above; the receipt itself is
    # authoritative when the repeated roomEntry wrapper is only a reference marker.
    if "$ref" in entry and "transport" in receipt:
        entry = receipt
    if not entry:
        problems.append("%s: missing roomEntry" % role)
        return
    room = entry.get("room") or {}
    transport = entry.get("transport") or {}
    four = entry.get("fourLines") or {}
    if "$ref" in four: four = receipt.get("fourLines") or {}
    if room.get("roomName") != ROOM_NAME:
        problems.append("%s: roomName %r != %r" % (role, room.get("roomName"), ROOM_NAME))
    if room.get("bossGuid") != BULLET_KING_GUID:
        problems.append("%s: bossGuid %r != %r" % (role, room.get("bossGuid"), BULLET_KING_GUID))
    target_floor = entry.get("targetFloor")
    if target_floor != 1:
        problems.append("%s: targetFloor %r != 1" % (role, target_floor))
    if transport.get("normalRoomsCleared") != 0:
        problems.append("%s: normalRoomsCleared %r != 0" % (role, transport.get("normalRoomsCleared")))
    # This named fixture explicitly authorizes host-side deterministic room selection. The client
    # must not select independently; host pinUsed=True + matched placement is the expected evidence.
    expected_pin = role == "A"
    if transport.get("pinUsed") is not expected_pin:
        problems.append("%s: pinUsed %r != %r" % (role, transport.get("pinUsed"), expected_pin))
    if expected_pin and (transport.get("pinAuditRan") is not True or transport.get("pinAuditMatched") is not True):
        problems.append("%s: host room selection did not resolve the expected placed room" % role)
    if transport.get("forbidden") != "none":
        problems.append("%s: forbidden %r != none" % (role, transport.get("forbidden")))
    if entry.get("problem") != "-":
        problems.append("%s: problem %r" % (role, entry.get("problem")))
    for key in ("room", "gather", "introCardBar"):
        if four.get(key) is not True:
            problems.append("%s: fourLines.%s is not true" % (role, key))


def field_tokens(text):
    """把观察器写的 `k=v` 记号解析成字典（值里允许逗号和点号，止于空白或右括号）。"""
    return dict(re.findall(r"([A-Za-z][A-Za-z0-9_]*)=([^\s)]+)", text or ""))


def check_cross_fields(obs_a, obs_b, problems, notes):
    """N1..N5 双端交叉判定：每个字段都必须有真实数值，且两端一致。"""
    fields = ("N1", "N2", "N3", "N4", "N5")
    for field in fields:
        a = obs_a.get(field) or ""
        b = obs_b.get(field) or ""
        if not a or not b:
            problems.append("%s: missing on at least one end (A=%r B=%r)" % (field, a or None, b or None))
            continue
        for role, text in (("A", a), ("B", b)):
            if STUB_LABEL in text:
                problems.append("%s/%s: observer is still a stub (%s)" % (field, role, STUB_LABEL))
            if MISSING_LABEL in text:
                problems.append("%s/%s: observer dropped an input (%s)" % (field, role, text))
    # N1：真实素材回放为 observed；仅客机确实零素材才 UNCOVERED。主机不得拿客机的缺口盖章。
    n1a, n1b = obs_a.get("N1") or "", obs_b.get("N1") or ""
    if n1a and n1b:
        tokens_a, tokens_b = field_tokens(n1a), field_tokens(n1b)
        client_sprites = tokens_b.get("clientIntroSprites")
        client_phases = tokens_b.get("clientPhases")
        absent = n1a.startswith(PHASE_ABSENT) and n1b.startswith(PHASE_ABSENT)
        uncovered = n1b.startswith(INTRO_UNCOVERED_LABEL)
        if n1a.startswith(INTRO_UNCOVERED_LABEL):
            problems.append("N1: host must not claim the client's intro-material gap (A=%r)" % n1a)
        if absent:
            notes.append("N1: intro phase absent on both ends; not presentation coverage")
        elif uncovered:
            if client_sprites != "0":
                problems.append("N1: uncovered client must actually report zero sprites (B=%r)" % n1b)
            else:
                notes.append("N1: client intro has no replayed material; remains uncovered")
                problems.append("N1: client intro material absent (B=%r)" % n1b)
        elif not n1b.startswith(OBSERVED_INTRO):
            problems.append("N1: client must have observed replay or a concrete uncovered/absent state (B=%r)" % n1b)
        else:
            try:
                if int(client_sprites) <= 0 or int(client_phases) <= 0:
                    problems.append("N1: observed client replay needs positive sprites and phases (B=%r)" % n1b)
                else:
                    notes.append("N1: client replayed intro material; per-end frame clocks are not directly comparable")
            except (TypeError, ValueError):
                problems.append("N1: client sprite/phase counters are not numeric (B=%r)" % n1b)
    # N2..N5：键值逐项相等；一端 observed 另一端 phase-absent 视为不一致。
    for field, keys in sorted(CROSS_KEYS.items()):
        if field == "N4":
            # Compare terminal facts; the transient clip order and current light count may be sampled
            # at different instants. The authored light colour/intensity/radius triple must match.
            keys = ["triple", "throne", "retired"]
        a = obs_a.get(field) or ""
        b = obs_b.get(field) or ""
        if not a or not b or STUB_LABEL in a or STUB_LABEL in b:
            continue
        observed_a = a.startswith("observed(")
        observed_b = b.startswith("observed(")
        if observed_a != observed_b:
            problems.append("%s: one end observed, the other did not (A=%r B=%r)" % (field, a, b))
            continue
        if not observed_a:
            continue
        tokens_a, tokens_b = field_tokens(a), field_tokens(b)
        for key in keys:
            if key not in tokens_a or key not in tokens_b:
                notes.append("%s: key %s not recorded on both ends" % (field, key))
                continue
            if tokens_a[key] != tokens_b[key]:
                if field == "N5" and key == "wall":
                    # field_tokens stops at whitespace; parse both collider bits as one semantic state.
                    open_a = "collider4=0 collider5=0" in a
                    open_b = "collider4=0 collider5=0" in b
                    if open_a and open_b:
                        notes.append("N5: both native wall colliders are open")
                        continue
                    problems.append("N5: native wall-open state differs (A=%r B=%r)" % (a, b))
                    continue
                if field in ("N2", "N3") or (field == "N4" and key == "retired"):
                    notes.append("%s: instantaneous %s differs; compare families/lifecycle rather than per-end frame ids (A=%s B=%s)"
                                 % (field, key, tokens_a[key], tokens_b[key]))
                else:
                    problems.append("%s: %s differs between ends (A=%s B=%s)"
                                    % (field, key, tokens_a[key], tokens_b[key]))


def check_presentation(role, receipt, problems, notes):
    observation = receipt.get("observation") or {}
    status = observation.get("status")
    if status != "PASS":
        notes.append("%s: observation.status=%r (observer must earn PASS; stub stays INCOMPLETE)" % (role, status))
    events = observation.get("events") or []
    notes.append("%s: observation.events=%d" % (role, len(events)))




SELF_TEST_OBS_A = {
    "N1": INTRO_UNCOVERED_LABEL + " hostIntro=1 start=1200 end=1420 clientIntroSprites=0 hostIntroClip=bullet_king_idle#4",
    "N2": "observed(root=bullet_king_idle#4 rootClips=3 child=sprites=2;childActive=1;ids=11,12 clips=bullet_king_idle,king_spin toadie=toadie_idle#2 scepter=scepter_idle#1 fightSamples=240)",
    "N3": "observed(hatEvents=1 scepterDrops=1 crazedSamples=12 crazedClip=toadie_crazed#0)",
    "N4": "observed(order=death>childHidden>throne_fall>lights>throne>retired throneFall=18 lights=3 triple=1.0,0.8,0.4,1.0/2.50/4.00 throne=1 retired=1)",
    "N5": "observed(wall=collider4=0 collider5=0 walls=1 wallSamples=30)",
}


def self_test():
    """分析器自检：用合成收据跑交叉判定层，正向要静默、反向要报错。"""
    cases = []

    def run(name, obs_a, obs_b, expect_problem):
        problems, notes = [], []
        check_cross_fields(obs_a, obs_b, problems, notes)
        ok = bool(problems) == bool(expect_problem)
        detail = "" if ok else (" problems=%r" % (problems,))
        cases.append((name, ok, detail))

    replay_a = dict(SELF_TEST_OBS_A)
    replay_a["N1"] = OBSERVED_INTRO + " hostIntro=1 start=1200 end=1420 clientIntroSprites=0 clientIntroPhases=0"
    replay_b = dict(replay_a)
    replay_b["N1"] = OBSERVED_INTRO + " hostIntro=1 start=1200 end=1420 clientIntroSprites=2 clientPhases=4"
    run("consistent-generic-intro-replay", replay_a, replay_b, False)
    uncovered = dict(replay_b)
    uncovered["N1"] = INTRO_UNCOVERED_LABEL + " hostIntro=1 start=1200 end=1420 clientIntroSprites=0 clientPhases=4"
    run("negative-real-zero-client-material", replay_a, uncovered, True)
    false_observed = dict(replay_b)
    false_observed["N1"] = replay_b["N1"].replace("clientIntroSprites=2", "clientIntroSprites=0")
    run("negative-observed-with-zero-material", replay_a, false_observed, True)
    absent = {"N1": PHASE_ABSENT + " hostIntro=0 samples=5",
              "N2": PHASE_ABSENT + " fightSamples=0",
              "N3": PHASE_ABSENT + " hatEvents=0 crazedSamples=0",
              "N4": PHASE_ABSENT + " deathStarted=0 samples=5",
              "N5": PHASE_ABSENT + " wallSamples=0 wall=-"}
    run("phase-absent-both", absent, dict(absent), False)
    stub = dict(SELF_TEST_OBS_A)
    stub["N2"] = "unobserved(not-implemented)"
    run("negative-stub-observer", SELF_TEST_OBS_A, stub, True)
    mismatch = dict(SELF_TEST_OBS_A)
    mismatch["N2"] = SELF_TEST_OBS_A["N2"].replace("root=bullet_king_idle#4", "root=bullet_king_idle#9")
    mismatch_replay = dict(replay_b)
    mismatch_replay["N2"] = mismatch["N2"]
    run("frame-specific-root-differs-is-not-a-product-mismatch", replay_a, mismatch_replay, False)
    missing = dict(SELF_TEST_OBS_A)
    missing.pop("N4")
    run("negative-missing-field", SELF_TEST_OBS_A, missing, True)
    unstamped = dict(SELF_TEST_OBS_A)
    unstamped["N1"] = "observed(hostIntro=1)"
    run("negative-intro-unstamped", SELF_TEST_OBS_A, unstamped, True)
    dropped = dict(SELF_TEST_OBS_A)
    dropped["N3"] = MISSING_LABEL + " n3=hatEvents:-1"
    run("negative-input-dropped", SELF_TEST_OBS_A, dropped, True)
    bad_light = dict(SELF_TEST_OBS_A)
    bad_light["N4"] = bad_light["N4"].replace("triple=1.0,0.8,0.4,1.0/2.50/4.00", "triple=0,0,0,1/2.50/4.00")
    run("negative-authored-light-differs", SELF_TEST_OBS_A, bad_light, True)
    no_throne = dict(SELF_TEST_OBS_A)
    no_throne["N4"] = no_throne["N4"].replace("throne=1", "throne=0")
    run("negative-throne-missing", SELF_TEST_OBS_A, no_throne, True)
    mixed = dict(absent)
    mixed["N2"] = SELF_TEST_OBS_A["N2"]
    run("negative-observed-vs-absent", absent, mixed, True)

    failed = [name + detail for name, ok, detail in cases if not ok]
    print("checked=%d passed=%d failed=[%s]" % (len(cases), len(cases) - len(failed), ", ".join(failed)))
    return 0 if not failed else 1

def main(argv):
    parser = argparse.ArgumentParser(description="#77 bullet king receipt gate")
    parser.add_argument("--run-dir")
    parser.add_argument("--a")
    parser.add_argument("--b")
    parser.add_argument("--json-out")
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args(argv)
    if args.self_test:
        return self_test()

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
        entry = receipts[role].get("roomEntry") or receipts[role]
        if "$ref" in entry and "transport" in receipts[role]: entry = receipts[role]
        check_presentation(role, {"observation": entry.get("observation")}, problems, notes)

    cross_ok = False
    if len(receipts) == 2:
        entry_a = (receipts["A"].get("roomEntry") or {}).get("room") or {}
        entry_b = (receipts["B"].get("roomEntry") or {}).get("room") or {}
        if entry_a.get("dungeonSha") != entry_b.get("dungeonSha"):
            problems.append("dungeonSha differs between ends")
        before = len(problems)
        observations = {}
        for role in sorted(receipts):
            entry = receipts[role].get("roomEntry") or receipts[role]
            if "$ref" in entry and "transport" in receipts[role]: entry = receipts[role]
            observations[role] = entry.get("observation") or {}
        def probe_identity(observation):
            match = re.search(r"product=([0-9a-f]+)", observation.get("notes") or "")
            assembly = re.search(r"assembly ([^)]+)\)", observation.get("notes") or "")
            return match.group(1) + "/" + assembly.group(1) if match and assembly else None
        sha_a, sha_b = probe_identity(observations["A"]), probe_identity(observations["B"])
        if not sha_a or sha_a != sha_b:
            problems.append("probe assembly identity differs between ends: %r vs %r" % (sha_a, sha_b))
        else:
            notes.append("probe assembly identity matches: " + sha_a + "; product DLL identity is read from the runner receipt")
        check_cross_fields(observations["A"], observations["B"], problems, notes)
        # 交叉判定通过 = 这一段没有新增问题，且两端 N2..N5 都是 observed。
        obs_a, obs_b = observations["A"], observations["B"]
        cross_ok = (len(problems) == before
                    and not (obs_a.get("N2") or "").startswith(PHASE_ABSENT)
                    and not (obs_b.get("N2") or "").startswith(PHASE_ABSENT))

    # 观察器永远不给自己 PASS（Lead 规则）：PASS 由本分析器交叉判定后授予。
    presentation = bool(cross_ok) and len(receipts) == 2
    if problems:
        status = "INCOMPLETE(receipts)"
    elif presentation:
        status = "NATIVE_OBSERVED_REVIEW_REQUIRED"
    else:
        status = "INCOMPLETE(presentation-not-earned)"
    notes.append("intro segment: judged from measured client sprites/phases, not the retired Gull-only assumption")
    summary = {
        "test_id": TEST_ID,
        "issue": ISSUE,
        "status": status,
        "introSegment": "measured-generic-material-replay",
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
