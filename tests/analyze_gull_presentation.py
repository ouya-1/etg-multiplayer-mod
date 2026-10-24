#!/usr/bin/env python3
"""#80 Gatling Gull presentation receipt analyzer (independent re-computation).

Reads the wrapper-level receipt.json produced by tests/test_bossintro_gull_native.ps1 (or a single
<Out>/runs/rNN-* dir with case-result.json) plus the two native peer receipts
(A|B/projectile-instance.json) and re-computes the verdict from the receipts alone. It does not run
the game, deploy anything, or trust the wrapper's own status field.

Usage:
  python tests/analyze_gull_presentation.py --run build/lane-80-a1/native-.../runs/r01-performance
  python tests/analyze_gull_presentation.py --receipt build/lane-80-a1/native-.../receipt.json
  python tests/analyze_gull_presentation.py --self-test

Exit code 0 = all checked repeats pass; 1 = a repeat fails or is incomplete; 2 = input problem.
"""
import argparse
import json
import os
import sys

GROUPS = ("objectExists", "screenVisible", "peersSync", "performance")
# The two former product gaps (gull-landing-shake / gull-script-direct-audio) are replayed by the
# product now and are asserted below instead of disclosed. Only the ticket's own U/U cell remains.
UNCOVERED_REQUIRED = ("N3",)
# Script-direct PostEvents inside decompiled/GatlingGullIntroDoer.cs (449, 461, 474, 501, 517, 542).
SCRIPT_AUDIO_EVENTS = (
    "Play_ANM_Gull_Shadow_01",
    "Play_ANM_Gull_Intro_01",
    "Play_ANM_Gull_Lift_01",
    "Play_ANM_Gull_Descend_01",
    "Play_ANM_Gull_Flex_01",
    "Play_UI_boss_intro_01",
)
BOSS_MUSIC_EVENT = "Play_MUS_Boss_Theme_Gull"
BOSS_MUSIC_STOP = "Stop_MUS_Boss_Theme"


OBSERVATION_FIELDS = ("N1", "N2", "N3", "N4", "N5")


def check_observation(peer, problems):
    """Named-fixture observation block (roomEntry.observation). Arena receipts carry none, so a
    missing roomEntry stays silent; once the block exists every field must hold a measured value or
    an explicit phase-absent marker, and a sample-only status can never count as a pass."""
    role = peer.get("role", "?")
    room_entry = peer.get("roomEntry")
    if not isinstance(room_entry, dict):
        return
    observation = room_entry.get("observation")
    if not isinstance(observation, dict):
        problems.append("peer %s: roomEntry.observation missing -> INCOMPLETE" % role)
        return
    status = str(observation.get("status") or "")
    missing = []
    stubbed = []
    for field in OBSERVATION_FIELDS:
        value = str(observation.get(field) or "")
        if not value or value.startswith("unobserved"):
            missing.append("%s=%s" % (field, value or "<empty>"))
        if "not-implemented" in value:
            stubbed.append(field)
    if missing:
        problems.append("peer %s: observation %s -> INCOMPLETE" % (role, ", ".join(missing)))
    if stubbed:
        problems.append("peer %s: observation %s is the template stub (not-implemented)"
                        % (role, ",".join(stubbed)))
    if not status or status.startswith("unobserved"):
        problems.append("peer %s: observation status=%r -> INCOMPLETE" % (role, status))
    elif status.startswith("INCOMPLETE"):
        problems.append("peer %s: observation status=%r is sample-only, not a pass" % (role, status))
    elif not status.startswith("PASS"):
        problems.append("peer %s: observation status=%r is not a verdict" % (role, status))


def audio_events(peer):
    return [str(row.get("event")) for row in (peer.get("audio") or [])]


def load(path):
    with open(path, "r", encoding="utf-8-sig") as handle:
        return json.load(handle)


def check_peer(peer, measurement, problems):
    role = peer.get("role", "?")
    if peer.get("schema") != 1 or peer.get("issue") != 80 or peer.get("instanceId") != "bossintro-gull":
        problems.append("peer %s: unexpected receipt identity (%s/%s/%s)"
                        % (role, peer.get("schema"), peer.get("issue"), peer.get("instanceId")))
    perf = peer.get("performance") or {}
    if perf.get("measurement") != measurement:
        problems.append("peer %s: measurement %r != %r" % (role, perf.get("measurement"), measurement))
    if not peer.get("validated") or not peer.get("passed") or peer.get("harnessFailed"):
        problems.append("peer %s: validated=%r passed=%r harness=%r"
                        % (role, peer.get("validated"), peer.get("passed"), peer.get("harnessFailed")))
    if not (peer.get("arenaRequested") and peer.get("arenaIdentityOk") and peer.get("arenaEntrance")):
        problems.append("peer %s: fixture arena identity is not established" % role)
    groups = peer.get("groups") or {}
    for name in GROUPS:
        group = groups.get(name)
        if group is None:
            problems.append("peer %s: missing conclusion group %s" % (role, name))
            continue
        if not group.get("passed") or not group.get("checks"):
            problems.append("peer %s: group %s passed=%r checks=%d"
                            % (role, name, group.get("passed"), len(group.get("checks") or [])))
    if peer.get("unobserved"):
        problems.append("peer %s: unobserved=%r" % (role, peer.get("unobserved")))
    if int(perf.get("frameDrops") or 0) != 0:
        problems.append("peer %s: frameDrops=%s" % (role, perf.get("frameDrops")))
    if peer.get("capturesTruncated"):
        problems.append("peer %s: capture budget exhausted" % role)
    landed = [row for row in (peer.get("captures") or []) if row.get("landed")]
    if not landed:
        problems.append("peer %s: no landed screenshot" % role)
    if int(peer.get("introPhaseRowsDropped") or 0) != 0 or int(peer.get("introUnknownPhase") or 0) != 0:
        problems.append("peer %s: phase rows dropped/unknown" % role)
    uncovered = " ".join(peer.get("uncovered") or [])
    for token in UNCOVERED_REQUIRED:
        if token not in uncovered:
            problems.append("peer %s: uncovered lacks %s" % (role, token))
    check_observation(peer, problems)
    if role == "A":
        if not peer.get("triggerExplicit"):
            problems.append("peer A: no explicit entrance trigger recorded")
        if int(peer.get("introPhaseMax") if peer.get("introPhaseMax") is not None else -1) < 14:
            problems.append("peer A: intro phase max %r < 14" % peer.get("introPhaseMax"))
        phases = [int(row.get("phase", -1)) for row in (peer.get("phases") or [])]
        if sorted(phases) != list(range(15)):
            problems.append("peer A: phase rows %r are not 0..14" % sorted(phases))
        if not peer.get("deathSeen") or not peer.get("deathViaHealthHaver"):
            problems.append("peer A: real HealthHaver death not observed")
        if int(peer.get("crowSpawned") or 0) != 100:
            problems.append("peer A: crowSpawned=%r != 100" % peer.get("crowSpawned"))
        if not peer.get("outroTriggered") or not peer.get("outroPresent"):
            problems.append("peer A: original outro entry/corpse not observed")
        source = peer.get("outroTriggerSource")
        if source not in ("native-killcam", "explicit"):
            problems.append("peer A: outroTriggerSource=%r is not native-killcam/explicit" % source)
        if peer.get("outroTriggeredByNative") and peer.get("outroTriggerExplicit"):
            problems.append("peer A: outro was triggered twice (native + explicit)")
        if len(peer.get("phases") or []) != 15:
            problems.append("peer A: %d entrance phase rows (expected 15)" % len(peer.get("phases") or []))
        if not peer.get("outroEnded") or not peer.get("outroBodyHidden"):
            problems.append("peer A: outro did not end with a hidden body")
        if not peer.get("landingShakeSeen") or not peer.get("featherShakeSeen"):
            problems.append("peer A: landing/feather screen shake not both observed")
        audio = " ".join(audio_events(peer))
        if "Play_ANM_Gull_Outro_01" not in audio:
            problems.append("peer A: outro audio event not observed")
        for event in SCRIPT_AUDIO_EVENTS:
            if event not in audio:
                problems.append("peer A: script-direct entrance audio %s not observed" % event)
        if BOSS_MUSIC_EVENT not in audio:
            problems.append("peer A: boss theme %s not started" % BOSS_MUSIC_EVENT)
        if int(peer.get("hostBossFramesProduced") or 0) < 1:
            problems.append("peer A: no boss state frames produced")
        if int(peer.get("hostOutroFramesProduced") or 0) < 1:
            problems.append("peer A: no gull outro frames produced")
    else:
        if int(peer.get("clientNativeRunningFrames") or 0) != 0:
            problems.append("peer B: client ran the native intro itself")
        if int(peer.get("clientBossFrames") or 0) < 1 or int(peer.get("clientOutroFrames") or 0) < 1:
            problems.append("peer B: no client boss/outro frames")
        if int(peer.get("clientBirdsPeak") or 0) < 1:
            problems.append("peer B: crow replica never drawn")
        if not peer.get("clientBodyHidden"):
            problems.append("peer B: body never hidden")
        # The driver's own peersSync verdict already requires clientLifetimeEnded or a drained replica
        # table; the finished flag can be missed when the product removes the replica in the same tick,
        # so only "no outro frames at all" is an independent failure here.
        if int(peer.get("clientOutroFrames") or 0) < 1:
            problems.append("peer B: outro replica never produced frames")
        if int(peer.get("clientOutroErrors") or 0) != 0:
            problems.append("peer B: outro decoder errors")
        # #80 client replay: the phase 9 landing shake, the six script-direct PostEvents, the boss
        # theme start/end and the feather burst are replayed from the replicated phase stream.
        if not peer.get("clientReplayBound"):
            problems.append("peer B: the client replica's own GatlingGullIntroDoer was never bound")
        if not peer.get("landingShakeSeen") or not peer.get("featherShakeSeen"):
            problems.append("peer B: client landing/feather screen shake not both replayed")
        missing = [str(item) for item in (peer.get("scriptAudioMissing") or [])]
        if missing:
            problems.append("peer B: script-direct audio not replayed: %r" % missing)
        if not peer.get("musicStartSeen") or not peer.get("musicEndSeen"):
            problems.append("peer B: boss theme start/end not both replayed")
        expected_feathers = int(peer.get("expectedFeathers") or 0)
        if int(peer.get("featherSpawnCount") or 0) < 1:
            problems.append("peer B: feather VFX was never replayed")
        if expected_feathers <= 0:
            problems.append("peer B: expectedFeathers=%r (the replica's numFeathersToSpawn)" % expected_feathers)
        elif int(peer.get("debrisSpawnCount") or 0) < expected_feathers:
            problems.append("peer B: debris replayed %r < expected %r"
                            % (peer.get("debrisSpawnCount"), expected_feathers))


def check_run(run_dir, problems):
    # Runner layout: <run_dir>/A, <run_dir>/B, <run_dir>/result.json, <run_dir>/inputs.
    a_path = os.path.join(run_dir, "A", "projectile-instance.json")
    b_path = os.path.join(run_dir, "B", "projectile-instance.json")
    case_path = os.path.join(run_dir, "case-result.json")
    for path in (a_path, b_path, case_path):
        if not os.path.isfile(path):
            problems.append("missing receipt: %s" % path)
            return None
    case = load(case_path)
    a = load(a_path)
    b = load(b_path)
    measurement = case.get("measurement")
    if a.get("role") != "A" or b.get("role") != "B":
        problems.append("peer roles are not A/B")
    if a.get("arenaLayoutHash") != b.get("arenaLayoutHash") or a.get("arenaIdentity") != b.get("arenaIdentity") \
            or a.get("arenaRoomIndex") != b.get("arenaRoomIndex"):
        problems.append("peer arena identities differ")
    check_peer(a, measurement, problems)
    check_peer(b, measurement, problems)
    # Cross-peer set check: every script-direct entrance event the authority actually posted in this
    # window must be present in the client's own audio rows (both peers hook AkSoundEngine.PostEvent).
    a_audio = set(audio_events(a))
    b_audio = set(audio_events(b))
    absent = [event for event in SCRIPT_AUDIO_EVENTS if event in a_audio and event not in b_audio]
    if absent:
        problems.append("client is missing authority script-direct audio: %r" % absent)
    if BOSS_MUSIC_EVENT in a_audio and BOSS_MUSIC_EVENT not in b_audio:
        problems.append("client is missing the authority's boss theme start")
    try:
        delta = abs(int(a.get("introPhaseMax", -1)) - int(b.get("clientPhaseSeen", -1)))
        if delta > 1:
            problems.append("client phase %r is more than one behind authority %r"
                            % (b.get("clientPhaseSeen"), a.get("introPhaseMax")))
    except (TypeError, ValueError):
        problems.append("phase values are not integers")
    return {"measurement": measurement, "case": case, "a": a, "b": b}


def analyze(receipt_path, problems):
    receipt = load(receipt_path)
    runs = receipt.get("runs") or []
    if receipt.get("issue") != 80 or receipt.get("case") != "bossintro-gull":
        problems.append("wrapper receipt identity is wrong")
    if receipt.get("status") != "NATIVE_OBSERVED_REVIEW_REQUIRED":
        problems.append("wrapper status %r" % receipt.get("status"))
    instrumented = receipt.get("instrumented") or []
    if not instrumented or not any("not product behavior" in str(item) for item in instrumented):
        problems.append("wrapper receipt does not publish its harness-side instrumented ledger")
    expected = int(receipt.get("repeats") or 0) + int(receipt.get("motionRepeats") or 0)
    if not runs:
        problems.append("no repeat receipts")
    elif receipt.get("status") != "NATIVE_OBSERVED_REVIEW_REQUIRED":
        # An aborted window legitimately has fewer runs than planned; it still fails, but the message
        # must not read as missing data.
        problems.append("window ended with status %r after %d of %d planned run(s)"
                        % (receipt.get("status"), len(runs), expected))
    elif len(runs) != expected:
        problems.append("wrapper published %d run(s), expected %d" % (len(runs), expected))
    if int(receipt.get("repeats") or 0) == 0:
        uncovered = " ".join(receipt.get("uncovered") or [])
        if "UNCOVERED(performance-axis:not-run-this-batch)" not in uncovered:
            problems.append("Motion-only window does not publish the missing performance axis")
    summary = []
    for run in runs:
        run_problems = []
        peer_summaries = run.get("peerSummaries") or []
        roles = {row.get("role") for row in peer_summaries}
        if roles != {"A", "B"}:
            run_problems.append("peerSummaries roles %r" % sorted(roles))
        if int((run.get("drops") or {}).get("A") or 0) != 0 or int((run.get("drops") or {}).get("B") or 0) != 0:
            run_problems.append("drops %r" % run.get("drops"))
        if run.get("inputRestored") is not True:
            run_problems.append("inputRestored=%r" % run.get("inputRestored"))
        read_back = run.get("readBack") or {}
        if int(read_back.get("peerSummaries") or 0) != 2:
            run_problems.append("readBack.peerSummaries=%r (expected 2)" % read_back.get("peerSummaries"))
        run_dir = os.path.dirname(os.path.abspath(receipt_path))
        # The wrapper writes repeat dirs next to its receipt under runs/.
        candidate = os.path.join(run_dir, "runs")
        if not os.path.isdir(candidate):
            candidate = run_dir
        match = None
        for name in sorted(os.listdir(candidate)) if os.path.isdir(candidate) else []:
            path = os.path.join(candidate, name)
            case_path = os.path.join(path, "case-result.json")
            if not os.path.isfile(case_path):
                continue
            try:
                case = load(case_path)
            except ValueError:
                continue
            if case.get("runId") == run.get("runId"):
                match = path
                break
        if match is None:
            run_problems.append("no repeat directory matches runId %s" % run.get("runId"))
        else:
            check_run(match, run_problems)
        if run_problems:
            problems.extend("run %s: %s" % (run.get("runId", "?"), item) for item in run_problems)
        summary.append({"runId": run.get("runId"), "measurement": run.get("measurement"),
                        "ok": not run_problems, "problems": run_problems})
    return {"schema": 1, "issue": 80, "runs": summary, "passed": not problems, "problems": problems}


def synthetic_peer(role, measurement="Performance"):
    def group(ok=True):
        return {"passed": ok, "checks": [{"name": "synthetic", "passed": ok}]}
    peer = {
        "schema": 1, "issue": 80, "instanceId": "bossintro-gull", "role": role,
        "validated": True, "passed": True, "harnessFailed": False,
        "arenaRequested": True, "arenaIdentityOk": True, "arenaEntrance": True,
        "groups": {name: group() for name in GROUPS},
        "unobserved": [], "capturesTruncated": False,
        "captures": [{"file": "synthetic.png", "landed": True, "bytes": 10}],
        "introPhaseRowsDropped": 0, "introUnknownPhase": 0,
        "uncovered": ["the ticket's N3 phases"],
        "performance": {"measurement": measurement, "frameDrops": 0, "p95": 18.0, "max": 30.0},
        "arenaLayoutHash": "ABCD1234", "arenaIdentity": "synthetic", "arenaRoomIndex": 1,
        "clientNativeRunningFrames": 0, "clientBirdsPeak": 100, "clientBirdsFinal": 0,
        "clientBodyHidden": True, "clientLifetimeEnded": True, "clientOutroErrors": 0,
        "clientBossFrames": 90, "clientOutroFrames": 40, "clientPhaseSeen": 14,
        "introPhaseMax": 14, "phases": [{"phase": i, "frames": 3} for i in range(15)],
        "triggerExplicit": True, "deathSeen": True, "deathViaHealthHaver": True,
        "crowSpawned": 100, "outroTriggered": True, "outroPresent": True,
        "outroTriggerSource": "explicit", "outroTriggerExplicit": True, "outroTriggeredByNative": False,
        "outroEnded": True, "outroBodyHidden": True,
        "landingShakeSeen": True, "featherShakeSeen": True,
        "clientReplayBound": True, "musicStartSeen": True, "musicEndSeen": True,
        "scriptAudioMissing": [], "featherSpawnCount": 1, "debrisSpawnCount": 15, "expectedFeathers": 15,
        "audio": [{"event": event} for event in SCRIPT_AUDIO_EVENTS]
                 + [{"event": BOSS_MUSIC_EVENT}, {"event": BOSS_MUSIC_STOP},
                    {"event": "Play_ANM_Gull_Outro_01"}],
        "hostBossFramesProduced": 10, "hostOutroFramesProduced": 12,
        "clientIntroFrames": 30,
    }
    return peer


def self_test():
    import tempfile
    failures = []
    with tempfile.TemporaryDirectory() as root:
        def write(path, value):
            os.makedirs(os.path.dirname(path), exist_ok=True)
            with open(path, "w", encoding="utf-8") as handle:
                json.dump(value, handle)
        def build(name, mutate_a=None, mutate_b=None, mutate_run=None, measurement="Performance",
                  repeats=1, motion_repeats=0, uncovered=None):
            out = os.path.join(root, name)
            run = os.path.join(out, "runs", "r01-" + measurement.lower())
            a = synthetic_peer("A", measurement)
            b = synthetic_peer("B", measurement)
            if mutate_a:
                mutate_a(a)
            if mutate_b:
                mutate_b(b)
            write(os.path.join(run, "A", "projectile-instance.json"), a)
            write(os.path.join(run, "B", "projectile-instance.json"), b)
            case = {"runId": "synthetic-run", "measurement": measurement,
                    "status": "NATIVE_OBSERVED_REVIEW_REQUIRED"}
            write(os.path.join(run, "case-result.json"), case)
            receipt = {"schema": 1, "issue": 80, "case": "bossintro-gull", "repeats": repeats, "motionRepeats": motion_repeats,
                       "status": "NATIVE_OBSERVED_REVIEW_REQUIRED",
                       "instrumented": ["synthetic harness accommodation; not product behavior"],
                       "uncovered": list(uncovered or []),
                       "runs": [{"runId": "synthetic-run", "measurement": measurement,
                                 "inputRestored": True, "drops": {"A": 0, "B": 0},
                                 "readBack": {"peerSummaries": 2},
                                 "peerSummaries": [{"role": "A"}, {"role": "B"}]}]}
            if mutate_run:
                mutate_run(receipt)
            write(os.path.join(out, "receipt.json"), receipt)
            problems = []
            analyze(os.path.join(out, "receipt.json"), problems)
            return name, problems
        positive = build("positive")
        if positive[1]:
            failures.append("positive control rejected: %r" % positive[1])
        motion = build("motion-only", measurement="Motion", repeats=0, motion_repeats=1,
                      uncovered=["UNCOVERED(performance-axis:not-run-this-batch)"])
        if motion[1]:
            failures.append("Motion-only positive rejected: %r" % motion[1])
        negatives = [
            build("no-crow", mutate_a=lambda p: p.update(crowSpawned=99)),
            build("landing-shake", mutate_a=lambda p: p.update(landingShakeSeen=False)),
            build("client-behind", mutate_b=lambda p: p.update(clientPhaseSeen=10)),
            build("unobserved", mutate_b=lambda p: p.update(unobserved=["peersSync: x -- y"])),
            build("observation-unobserved", mutate_a=lambda p: p.update(roomEntry={"observation": {
                "status": "INCOMPLETE(read-only-sample-only)",
                "N1": "unobserved(phase-absent:no-samples)", "N2": "sampled(combat): samples=3",
                "N3": "sampled(transition): phases=0..2",
                "N4": "unobserved(phase-absent:retirement-not-reached)",
                "N5": "unobserved(phase-absent:no-crow-data)"}})),
            build("observation-sample-only-status", mutate_b=lambda p: p.update(roomEntry={"observation": {
                "status": "INCOMPLETE(read-only-sample-only)",
                "N1": "sampled(intro): phases=0..14", "N2": "sampled(combat): samples=3",
                "N3": "sampled(transition): phases=0..14", "N4": "sampled(death): bossRetired=1",
                "N5": "sampled(retirement): crowMax=100"}})),
            build("observation-stub-marker", mutate_a=lambda p: p.update(roomEntry={"observation": {
                "status": "PASS(issue-80-window)",
                "N1": "unobserved(not-implemented)", "N2": "sampled(combat): samples=3",
                "N3": "sampled(transition): phases=0..14", "N4": "sampled(death): bossRetired=1",
                "N5": "sampled(retirement): crowMax=100"}})),
            build("frame-drops", mutate_a=lambda p: p["performance"].update(frameDrops=4)),
            build("uncovered", mutate_a=lambda p: p.update(uncovered=[])),
            build("client-landing-shake", mutate_b=lambda p: p.update(landingShakeSeen=False)),
            build("client-script-audio", mutate_b=lambda p: p.update(scriptAudioMissing=["Play_ANM_Gull_Lift_01"])),
            build("client-music-end", mutate_b=lambda p: p.update(musicEndSeen=False)),
            build("client-feathers", mutate_b=lambda p: p.update(debrisSpawnCount=0)),
            build("client-replay-unbound", mutate_b=lambda p: p.update(clientReplayBound=False)),
            build("client-audio-rows", mutate_b=lambda p: p.update(audio=[{"event": "Play_ANM_Gull_Outro_01"}])),
            build("bad-status", mutate_run=lambda r: r.update(status="INVALID")),
            build("no-trigger-source", mutate_a=lambda p: p.update(outroTriggerSource=None)),
            build("double-trigger", mutate_a=lambda p: p.update(outroTriggeredByNative=True)),
            build("missing-summaries", mutate_run=lambda r: r["runs"][0].pop("peerSummaries")),
            build("motion-no-axis-token", measurement="Motion", repeats=0, motion_repeats=1),
        ]
        for name, problems in negatives:
            if not problems:
                failures.append("negative control %s was accepted" % name)
    if failures:
        for failure in failures:
            print("SELFTEST-FAIL " + failure)
        return False
    print("SELFTEST-PASS positives=2 negatives=%d" % len(negatives))
    return True


def main(argv):
    parser = argparse.ArgumentParser(description="Recompute the #80 Gull presentation verdict from receipts.")
    parser.add_argument("--run")
    parser.add_argument("--receipt")
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args(argv)
    if args.self_test:
        return 0 if self_test() else 1
    problems = []
    if args.run:
        result = check_run(os.path.abspath(args.run), problems)
        out = {"schema": 1, "issue": 80, "passed": not problems, "problems": problems,
               "run": None if result is None else {"measurement": result["measurement"]}}
        target = os.path.join(os.path.abspath(args.run), "analysis.json")
    elif args.receipt:
        out = analyze(os.path.abspath(args.receipt), problems)
        target = os.path.join(os.path.dirname(os.path.abspath(args.receipt)), "analysis.json")
    else:
        parser.print_help()
        return 2
    with open(target, "w", encoding="utf-8") as handle:
        json.dump(out, handle, indent=2)
    print(json.dumps({"passed": out["passed"], "problems": problems}, indent=2))
    return 0 if out["passed"] else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
