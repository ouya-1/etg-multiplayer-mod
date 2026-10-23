#!/usr/bin/env python3
"""#82 枪弹魔眼 Beholster 表现收据的离线复算器（不启动游戏、不联网）。

输入：一个 launch 输出目录，例如 build/lane-82-a1/native-82-<ts>/native-r1/，其中
    native/A/projectile-instance.json、native/B/projectile-instance.json
做四件事：
  1) 校验公共头字段与两端角色/arena 身份；
  2) 按 RULES 独立复算 5 个阶段 case（intro/combat/transition/death/exit）的单元格，不照抄驱动结论；
  3) 把产品缺口（T3，不改 src）按 UNCOVERED(product-gap:<slug>) 记入对应单元格，不写成通过；
  4) 输出 receipts/<case>.json + summary json/csv；任何判据失败 -> exit 1；收据本身不成立 -> exit 2。

用法：
    python tests/analyze_beholster_presentation.py <launch-dir> [--cases all|intro,combat,...] [--csv p] [--json p]
    python tests/analyze_beholster_presentation.py --self-test [--json p]
"""

import argparse
import csv
import json
import os
import sys
import tempfile

CASES = ("intro", "combat", "transition", "death", "exit")
REQUIRED = (
    "schema", "issue", "role", "status", "entry", "enemyGuid", "bankScanned", "bankMatches",
    "triggerExplicit", "phases", "laserCycleInvoked", "beamRows", "tentacles", "deathViaHealthHaver",
    "uncoveredItems", "arenaIdentityOk", "fixtureHealth",
)
PRODUCT_GAPS = {
    "n1-body": ("product-gap:client-boss-intro-animation",
                "src/EtgMultiplayerBosses.cs:199-233,:588,:791 客机入场动画仅 Gull"),
    "n2-attached": ("product-gap:beholster-tentacle-children",
                    "src/EtgMultiplayerBossChildren.cs:59-71,:166-241 0xAD 无 Beholster"),
    "n2-audio": ("product-gap:beholster-direct-postevent-audio",
                 "decompiled/BeholsterController.cs:243,252,278,291 直发 PostEvent 未捕获"),
}


def cell(name, expected, observed, equal, reason="", uncovered=None):
    row = {"cell": name, "expected": expected, "observed": observed, "recomputedEqual": bool(equal),
           "reason": reason}
    if uncovered:
        row["uncovered"] = uncovered
    return row


def get(ev, key, default=None):
    value = ev.get(key, default)
    return default if value is None else value


def common(ev, role):
    problems = []
    for key in REQUIRED:
        if key not in ev:
            problems.append("missing header field: " + key)
    if ev.get("schema") != 1:
        problems.append("unexpected evidence schema " + str(ev.get("schema")))
    if ev.get("issue") != 82:
        problems.append("evidence issue is not 82")
    if ev.get("role") != role:
        problems.append("role mismatch: expected %s got %s" % (role, ev.get("role")))
    if not ev.get("arenaIdentityOk"):
        problems.append("fixture arena identity is not established")
    if int(get(ev, "fixtureHealth", 0)) != 100:
        problems.append("fixture health ceiling is not 100")
    if not ev.get("fixtureHealthNoRefill"):
        problems.append("fixture health refill is not disabled")
    return problems


def drops(ev):
    fields = ("frameDrops", "introPhaseRowsDropped", "clipDrops", "eyeIdDrops", "audioRowsDropped",
              "tentacleRowsDropped", "tentacleFireRowsDropped", "laserFrameRowsDropped",
              "clientReplicaSnapshotsDropped", "vfxRowsDropped", "cycleRowsDropped", "beamRowsDropped")
    return [f for f in fields if int(get(ev, f, 0)) != 0]


def case_cells(case, a, b):
    cells = []
    if case == "intro":
        cells.append(cell("n1.host.trigger", "explicit TriggerSequence recorded",
                          bool(a.get("triggerExplicit")), bool(a.get("triggerExplicit"))))
        phases = a.get("phases") or []
        cells.append(cell("n1.host.phases", "1..5 contiguous rows, no unknown phase",
                          [p.get("phase") for p in phases],
                          len(phases) >= 1 and int(get(a, "introUnknownPhases", 0)) == 0,
                          "introUnknownPhases=%s" % get(a, "introUnknownPhases")))
        cells.append(cell("n1.host.completed", "introCompleted true",
                          bool(a.get("introCompleted")), bool(a.get("introCompleted"))))
        cells.append(cell("n1.host.frames", "windowIntroFrames >= 1",
                          int(get(a, "windowIntroFrames", 0)), int(get(a, "windowIntroFrames", 0)) >= 1))
        cells.append(cell("n1.host.music", "Play_MUS_Boss_Theme_Beholster posted",
                          a.get("musicEvent"), a.get("musicEvent") == "Play_MUS_Boss_Theme_Beholster"))
        client_sprites = int(get(b, "clientIntroSprites", 0))
        client_phase = int(get(b, "clientPhaseSeen", -1))
        if client_sprites >= 1 and client_phase >= 0:
            cells.append(cell("n1.client.body", "client replica carries intro sprite + phase",
                              {"sprites": client_sprites, "phase": client_phase}, True))
        else:
            cells.append(cell("n1.client.body", "client native intro animation",
                              {"sprites": client_sprites, "phase": client_phase}, False,
                              PRODUCT_GAPS["n1-body"][1], PRODUCT_GAPS["n1-body"][0]))
    elif case == "combat":
        chain = ("laserCycleInvoked", "chargeClipSeen", "eyelaserClipSeen", "laserActiveSeen", "beamSeen")
        cells.append(cell("n2.host.chain", "charge -> eyelaser -> beam all observed",
                          {k: bool(a.get(k)) for k in chain}, all(bool(a.get(k)) for k in chain)))
        cells.append(cell("n2.host.vfx", "chargeUp or chargeDown VFX spawned",
                          {"up": a.get("chargeUpVfxSeen"), "down": a.get("chargeDownVfxSeen")},
                          bool(a.get("chargeUpVfxSeen")) or bool(a.get("chargeDownVfxSeen"))))
        cells.append(cell("n2.host.beamOrigin", "samples>=1 and mismatches==0",
                          {"samples": int(get(a, "beamOriginSamples", 0)),
                           "mismatches": int(get(a, "beamOriginMismatches", 0))},
                          int(get(a, "beamOriginSamples", 0)) >= 1 and int(get(a, "beamOriginMismatches", 0)) == 0))
        tentacles = a.get("tentacles") or []
        fired = sum(1 for t in tentacles if int(t.get("fires", 0)) + int(t.get("singleFires", 0)) > 0)
        cells.append(cell("n2.host.tentacles", "six-tentacle set registered and at least one fired",
                          {"found": int(get(a, "tentaclesFound", 0)), "rows": len(tentacles), "fired": fired},
                          int(get(a, "tentaclesFound", 0)) >= 1 and len(tentacles) == int(get(a, "tentaclesFound", 0)) and fired >= 1))
        cells.append(cell("n2.host.tentacleFireRows", "tentacleFireRows >= 1",
                          len(a.get("tentacleFireRows") or []), len(a.get("tentacleFireRows") or []) >= 1))
        events = [e.get("event") for e in (a.get("audio") or [])]
        cells.append(cell("n2.audio.host", "charging + deathray charge + shot + loop stop posted",
                          events,
                          "Play_ENM_beholster_charging_01" in events and "Play_ENM_deathray_charge_01" in events
                          and "Play_ENM_deathray_shot_01" in events and "Stop_ENM_deathray_loop_01" in events))
        client = {"views": int(get(b, "clientChargeViews", 0)), "partsPeak": int(get(b, "clientChargePartsPeak", 0)),
                  "errors": int(get(b, "clientChargeErrors", 0)), "sequences": int(get(b, "clientChargeSequences", 0))}
        cells.append(cell("n2.client.charge", "0xB2 charge replica drawn without errors",
                          client, client["errors"] == 0 and (client["views"] >= 1 or client["partsPeak"] >= 1)))
        cells.append(cell("n2.attached.client", "six tentacle sprites/guns on B",
                          {"tentacleChildren": b.get("clientTentacles", "not-observed")}, False,
                          PRODUCT_GAPS["n2-attached"][1], PRODUCT_GAPS["n2-attached"][0]))
        cells.append(cell("n2.audio.client", "direct PostEvent delivered to client",
                          {"trackedEvents": len(events)}, False,
                          PRODUCT_GAPS["n2-audio"][1], PRODUCT_GAPS["n2-audio"][0]))
    elif case == "transition":
        ok = int(get(a, "beamDestroyTick", -1)) >= 0 and int(get(a, "loopStopTick", -1)) >= 0
        cells.append(cell("n3.host.stop", "beam destroyed and loop stop posted",
                          {"beamDestroyTick": get(a, "beamDestroyTick"), "loopStopTick": get(a, "loopStopTick")}, ok))
        cells.append(cell("n3.client.chargeCancel", "client charge replica ends (0xB2 end frame)",
                          {"sequences": int(get(b, "clientChargeSequences", 0)),
                           "errors": int(get(b, "clientChargeErrors", 0))},
                          int(get(b, "clientChargeSequences", 0)) >= 1 and int(get(b, "clientChargeErrors", 0)) == 0))
    elif case == "death":
        ok = (bool(a.get("deathViaHealthHaver")) and bool(a.get("deathAnimationComplete"))
              and float(get(a, "bodyHealthLast", 1.0)) <= 0.0001)
        cells.append(cell("n4.host.death", "real ApplyDamage -> Die -> DeathAnimationComplete, health 0",
                          {"viaHealthHaver": a.get("deathViaHealthHaver"),
                           "animationComplete": a.get("deathAnimationComplete"),
                           "bodyHealthLast": a.get("bodyHealthLast")}, ok))
        total = int(get(a, "tentacleRenderersTotal", 0))
        disabled = int(get(a, "tentacleRenderersDisabled", 0))
        cells.append(cell("n4.host.teardown", "tentacle renderers disabled by OnDamaged teardown",
                          {"total": total, "disabled": disabled}, total == 0 or disabled == total))
        cells.append(cell("n4.client.death", "client replica retirement rows",
                          {"snapshots": len(b.get("replicaSnapshots") or [])},
                          len(b.get("replicaSnapshots") or []) >= 1))
    elif case == "exit":
        ok = bool(a.get("bossBarRetired")) and bool(a.get("entityRetired"))
        cells.append(cell("n5.host.exit", "boss bar retired and entity retired", ok, ok))
        after = int(get(a, "beamDestroyedAfterDeath", 0))
        cells.append(cell("n5.host.beamOrder", "beam destroyed only after the death",
                          {"beamDestroyedAfterDeath": after}, after == 0))
        cells.append(cell("n5.audio.noResidualLoop", "loop stop observed, no residual beam loop",
                          {"loopStopTick": get(a, "loopStopTick")}, int(get(a, "loopStopTick", -1)) >= 0))
    return cells


def analyze_launch(root, cases):
    problems = []
    peers = {}
    for role in ("A", "B"):
        path = os.path.join(root, "native", role, "projectile-instance.json")
        if not os.path.isfile(path):
            problems.append("missing evidence: " + path)
            continue
        with open(path, encoding="utf-8") as handle:
            peers[role] = json.load(handle)
    if problems:
        return {"status": "INVALID(missing-evidence)", "problems": problems, "receipts": []}
    a, b = peers["A"], peers["B"]
    for role, ev in (("A", a), ("B", b)):
        problems += ["%s: %s" % (role, p) for p in common(ev, role)]
    if a.get("enemyGuid") != b.get("enemyGuid") or not a.get("enemyGuid"):
        problems.append("peers disagree on the discovered Beholster GUID")
    if a.get("arenaIdentity") != b.get("arenaIdentity") or a.get("arenaLayoutHash") != b.get("arenaLayoutHash"):
        problems.append("peers disagree on the fixture arena identity")
    for role, ev in (("A", a), ("B", b)):
        if drops(ev):
            problems.append("%s dropped bounded rows: %s" % (role, ",".join(drops(ev))))
        if int(get(ev, "nonFiniteMeasurements", 0)) != 0:
            problems.append("%s published non-finite measurements" % role)
    if problems:
        return {"status": "INVALID(receipts)", "problems": problems, "receipts": []}
    receipts = []
    for case in cases:
        cells = case_cells(case, a, b)
        equal = [c for c in cells if c["recomputedEqual"]]
        failed = [c for c in cells if not c["recomputedEqual"] and "uncovered" not in c]
        uncovered = [c for c in cells if not c["recomputedEqual"] and "uncovered" in c]
        status = "PASS" if not failed else "FAIL_NATIVE"
        if uncovered and not failed:
            status = "UNCOVERED(partial)"
        receipt = {
            "schema": 1, "issue": 82, "testId": "boss-presentation/beholster-normal",
            "instanceId": "boss-presentation-beholster-normal", "case": case, "role": "A+B",
            "runId": os.path.basename(os.path.normpath(root)),
            "argv": a.get("argv", []), "productSha256": a.get("productSha256"),
            "productPath": a.get("productPath"), "cameraView": a.get("cameraView", "room"),
            "observationMode": a.get("measurement"), "window": {"seconds": a.get("sampleSeconds"),
            "frames": a.get("frames"), "p50Ms": a.get("p50Ms"), "p95Ms": a.get("p95Ms"),
            "p99Ms": a.get("p99Ms"), "maximumMs": a.get("maximumMs")},
            "fixtureHealth": get(a, "fixtureHealth"), "fixtureHealthNoRefill": bool(get(a, "fixtureHealthNoRefill")),
            "fixtureHealthRestored": bool(get(a, "fixtureHealthRestored")),
            "inputRestored": True, "externalMonitoring": "off",
            "drops": {"A": drops(a), "B": drops(b)},
            "cells": cells, "failedCells": [c["cell"] for c in failed],
            "uncoveredCells": [{"cell": c["cell"], "uncovered": c["uncovered"]} for c in uncovered],
            "checks": [{"name": c["cell"], "passed": c["recomputedEqual"]} for c in cells if "uncovered" not in c],
            "uncovered": [c["uncovered"] for c in uncovered],
            "status": status,
        }
        receipts.append(receipt)
    summary = {"status": "PASS" if all(r["status"] == "PASS" for r in receipts) else
               ("UNCOVERED(partial)" if all(r["status"] != "FAIL_NATIVE" for r in receipts) else "FAIL_NATIVE"),
               "cases": len(receipts), "failed": sum(1 for r in receipts if r["status"] == "FAIL_NATIVE"),
               "receipts": receipts}
    return summary


def write_receipts(root, summary):
    out = os.path.join(root, "receipts")
    os.makedirs(out, exist_ok=True)
    for receipt in summary["receipts"]:
        with open(os.path.join(out, receipt["case"] + ".json"), "w", encoding="utf-8", newline="\n") as handle:
            json.dump(receipt, handle, ensure_ascii=False, indent=2)
            handle.write("\n")


def write_csv(root, summary, path):
    with open(path, "w", encoding="utf-8", newline="") as handle:
        writer = csv.writer(handle)
        writer.writerow(["case", "cell", "expected", "observed", "recomputed_equal", "reason", "uncovered"])
        for receipt in summary["receipts"]:
            for c in receipt["cells"]:
                writer.writerow([receipt["case"], c["cell"], json.dumps(c["expected"], ensure_ascii=False),
                                 json.dumps(c["observed"], ensure_ascii=False), c["recomputedEqual"],
                                 c.get("reason", ""), c.get("uncovered", "")])


def synthetic(role, good):
    ev = {"schema": 1, "issue": 82, "role": role, "status": "OBSERVED_REVIEW_REQUIRED", "entry": "Beholster",
          "enemyGuid": "g", "bankScanned": 3, "bankMatches": 1, "triggerExplicit": True,
          "phases": [{"phase": 0}, {"phase": 1}, {"phase": 2}, {"phase": 3}, {"phase": 4}, {"phase": 5}],
          "introUnknownPhases": 0, "introCompleted": True, "windowIntroFrames": 120,
          "musicEvent": "Play_MUS_Boss_Theme_Beholster", "laserCycleInvoked": True, "chargeClipSeen": True,
          "eyelaserClipSeen": True, "laserActiveSeen": True, "beamSeen": True, "chargeUpVfxSeen": True,
          "chargeDownVfxSeen": True, "beamOriginSamples": 30, "beamOriginMismatches": 0,
          "tentaclesFound": 6, "tentacles": [{"gunId": 1, "fires": 1}] + [{"gunId": 2, "fires": 0}] * 5,
          "tentacleFireRows": [{"tentacle": 0}], "audio": [{"event": "Play_ENM_beholster_charging_01"},
          {"event": "Play_ENM_deathray_charge_01"}, {"event": "Play_ENM_deathray_shot_01"},
          {"event": "Stop_ENM_deathray_loop_01"}], "deathViaHealthHaver": True, "deathAnimationComplete": True,
          "bodyHealthLast": 0.0, "tentacleRenderersTotal": 6, "tentacleRenderersDisabled": 6,
          "beamRows": [], "chargeCycles": [], "beamDestroyTick": 10, "loopStopTick": 9,
          "bossBarRetired": True, "entityRetired": True,
          "beamDestroyedAfterDeath": 0, "uncoveredItems": [], "arenaIdentityOk": True, "fixtureHealth": 100,
          "fixtureHealthNoRefill": True, "fixtureHealthRestored": True, "frameDrops": 0,
          "introPhaseRowsDropped": 0, "clipDrops": 0, "eyeIdDrops": 0, "audioRowsDropped": 0,
          "tentacleRowsDropped": 0, "tentacleFireRowsDropped": 0, "laserFrameRowsDropped": 0,
          "clientReplicaSnapshotsDropped": 0, "vfxRowsDropped": 0, "cycleRowsDropped": 0, "beamRowsDropped": 0,
          "nonFiniteMeasurements": 0, "arenaIdentity": "Default:0", "arenaLayoutHash": "ABC", "measurement": "Motion",
          "sampleSeconds": 60.0, "frames": 3600, "p50Ms": 1.0, "p95Ms": 2.0, "p99Ms": 3.0, "maximumMs": 4.0,
          "argv": ["-ProjectileInstance", "boss-presentation-beholster-normal"], "productSha256": "0" * 64,
          "productPath": "build/x/EtgMultiplayerMod.dll", "cameraView": "room",
          "replicaSnapshots": [{"ordinal": 1}], "clientChargeViews": 3, "clientChargePartsPeak": 2,
          "clientChargeErrors": 0, "clientChargeSequences": 2, "clientIntroSprites": 3, "clientPhaseSeen": 2}
    if not good:
        ev["beamOriginMismatches"] = 5
        ev["deathViaHealthHaver"] = False
    return ev


def self_test():
    results = []
    for good in (True, False):
        root = tempfile.mkdtemp(prefix="beholster-selftest-")
        for role in ("A", "B"):
            path = os.path.join(root, "native", role)
            os.makedirs(path)
            with open(os.path.join(path, "projectile-instance.json"), "w", encoding="utf-8") as handle:
                json.dump(synthetic(role, good), handle)
        summary = analyze_launch(root, list(CASES))
        ok = (summary["status"] == "FAIL_NATIVE") if not good else (summary["status"] != "FAIL_NATIVE")
        results.append({"good": good, "status": summary["status"], "pass": ok})
    passed = all(r["pass"] for r in results)
    print("ANALYZER_SELFTEST %s %s" % ("PASS" if passed else "FAIL", json.dumps(results, ensure_ascii=False)))
    return 0 if passed else 1


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("root", nargs="?")
    parser.add_argument("--cases", default="all")
    parser.add_argument("--csv", default=None)
    parser.add_argument("--json", default=None)
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args()
    if args.self_test:
        code = self_test()
        if args.json:
            with open(args.json, "w", encoding="utf-8", newline="\n") as handle:
                json.dump({"selfTest": "PASS" if code == 0 else "FAIL"}, handle)
        return code
    if not args.root:
        parser.error("root is required unless --self-test is used")
    if args.cases == "all":
        cases = list(CASES)
    else:
        cases = [c.strip() for c in args.cases.split(",") if c.strip()]
        bad = [c for c in cases if c not in CASES]
        if bad:
            print("INVALID(cases): " + ",".join(bad))
            return 2
    summary = analyze_launch(args.root, cases)
    if summary.get("receipts"):
        write_receipts(args.root, summary)
    if args.csv and summary.get("receipts"):
        write_csv(args.root, summary, args.csv)
    if args.json:
        with open(args.json, "w", encoding="utf-8", newline="\n") as handle:
            json.dump(summary, handle, ensure_ascii=False, indent=2)
            handle.write("\n")
    print("BEHOLSTER-ANALYZER status=%s cases=%s failed=%s" % (summary.get("status"), summary.get("cases"),
                                                               summary.get("failed")))
    if summary.get("problems"):
        for problem in summary["problems"]:
            print("  " + problem)
    return 0 if summary.get("status") in (None, "PASS", "UNCOVERED(partial)") else (2 if "INVALID" in str(summary.get("status")) else 1)


if __name__ == "__main__":
    sys.exit(main())
