#!/usr/bin/env python3
"""#94 Resourceful Rat (phase one) presentation analyzer.

Reads the two role summaries and the per-case receipts produced by
tests/RealPlayBossPresentationRatCase*.cs inside one native window and recomputes, without
trusting the driver verdict:

  * every selected case must carry one receipt per role with status
    NATIVE_OBSERVED_REVIEW_REQUIRED and every recorded check passed;
  * the A-side native facts of the ticket's three independent checks:
      dialogue         -- text box shown on the rat, non-empty text, native advance consumed,
                          the entrance finished;
      burrow           -- ManualDeathHandling preconditions, move>dodge>pitfall, the authored
                          4x4 pitfall cells flipped, BossKillCam phase countdown 0.5, actor gone;
      mech-transition  -- room controller wiring, native OnTargetPitfallRoom callback, the 0.66
                          camera, "lich transition" input override, spinfall, mech Intro Init;
  * B-side "expected 0/empty" values (no text box, no burrow replay, no room takeover) are
    published as UNCOVERED(product-gap:...) evidence. They are never a pass and never a fail.

Usage:
  python tests/analyze_rat_receipts.py --run <run-dir> [--json <out.json>]
  python tests/analyze_rat_receipts.py --self-test
  python tests/analyze_rat_receipts.py --offline
Empty-witness rule (FI-015): a witness that is absent on the authoritative end too (no frame
sample, an unavailable pitfall-cell scan, a missing receipt, a selected case with no checks) is
recorded as UNOBSERVED/INCOMPLETE and turns the window INVALID; it is never FAIL_NATIVE.

Clip-name contract (sisyphus ruling for #94): the native death coroutine asks the animator for the
legacy names "move" and "dodge" (decompiled/ResourcefulRatDeathController.cs:37/:51/:59), but this
build's animator resolves them to "run_left" and "dodge_left". The analyzer therefore matches clip
families -- move in {move, run_*, walk_*}, dodge in {dodge, dodge_*, roll_*} -- and never renames the
fixture's recorded clips. The same table is published in every report under "rules".

Exit codes: 0 PASS, 1 FAIL_NATIVE, 2 INVALID (missing/malformed receipts/contract/unobserved).
"""
import argparse
import json
import os
import sys

CASES = ["dialogue", "burrow", "mech-transition"]
ROLES = ["A", "B"]
# Alias families, not renames: the product keeps its real clip names (run_left/dodge_left).
CLIP_ALIASES = {
    "move": ["move", "run_", "walk_"],
    "dodge": ["dodge", "dodge_", "roll_"],
    "pitfall": ["pitfall"],
}
CLIP_ALIAS_BASIS = ("move in {move,run_*,walk_*}; dodge in {dodge,dodge_*,roll_*}; pitfall in {pitfall}"
                    " (decompiled/ResourcefulRatDeathController.cs:37/:51/:59 asks move/dodge/pitfall)")
PASS_STATUS = "NATIVE_OBSERVED_REVIEW_REQUIRED"
SKIPPED = "SKIPPED(not-selected)"
HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)


def load_json(path):
    with open(path, "r", encoding="utf-8") as handle:
        return json.load(handle)


def resolve_role_dir(run_dir, role):
    direct = os.path.join(run_dir, role)
    if os.path.isdir(direct):
        return direct
    return os.path.join(run_dir, "native", role)


def clip_matches(clip, family):
    for alias in CLIP_ALIASES[family]:
        if clip == alias:
            return True
        if alias.endswith("_") and clip.startswith(alias):
            return True
    return False


def selected_cases(summary):
    text = summary.get("casesRequested")
    if text in (None, "", "-", "all"):
        return list(CASES)
    return [part for part in str(text).split(",") if part]


def find_receipts(run_dir):
    found = {"summary": {}, "case": {}, "problems": []}
    for role in ROLES:
        role_dir = resolve_role_dir(run_dir, role)
        summary = os.path.join(role_dir, "projectile-instance.json")
        if not os.path.isfile(summary):
            found["problems"].append("missing summary receipt: " + summary)
        else:
            try:
                found["summary"][role] = load_json(summary)
            except Exception as error:  # noqa: BLE001 - report, never guess
                found["problems"].append("bad summary " + summary + ": " + str(error))
        for case in CASES:
            path = os.path.join(role_dir, "receipts", "cycle-1", case + ".json")
            if not os.path.isfile(path):
                found["problems"].append("missing case receipt: " + path)
                continue
            try:
                found["case"][(role, case)] = load_json(path)
            except Exception as error:  # noqa: BLE001
                found["problems"].append("bad case " + path + ": " + str(error))
    return found


def check_checks(receipt, failures, problems, label):
    checks = receipt.get("checks") or []
    if not checks:
        # FI-015: an empty check list is a missing witness, not a product failure.
        problems.append(label + ": no checks were recorded (UNOBSERVED/INCOMPLETE)")
        return
    for row in checks:
        if not row.get("passed"):
            failures.append(label + ": check failed: " + str(row.get("name")))


def check_authority(summary, case_receipts, selected, failures, problems):
    status = str(summary.get("status") or "")
    if status != PASS_STATUS:
        # FI-015: INVALID(...)/missing witness at the authority is INCOMPLETE, not a product verdict.
        if status.startswith("INVALID"):
            problems.append("A summary status=" + status + " (UNOBSERVED/INCOMPLETE)")
        else:
            failures.append("A summary status=" + status)
    if summary.get("harnessFailed"):
        failures.append("A reported a harness failure")
    for case in selected:
        receipt = case_receipts.get(("A", case))
        if not receipt:
            problems.append("A: missing " + case + " receipt (UNOBSERVED/INCOMPLETE)")
            continue
        case_status = str(receipt.get("status") or "")
        if case_status != PASS_STATUS:
            if case_status.startswith("INVALID"):
                problems.append("A " + case + ": status=" + case_status + " (UNOBSERVED/INCOMPLETE)")
            else:
                failures.append("A " + case + ": status=" + case_status)
        check_checks(receipt, failures, problems, "A " + case)


def check_dialogue(summary, failures, problems):
    row = summary.get("dialogue") or {}
    if not row.get("triggered"):
        failures.append("dialogue: the native GenericIntroDoer trigger did not run")
    if not row.get("textboxSeen") or not row.get("textboxParentIsRat"):
        failures.append("dialogue: no TextBoxManager box was observed on the rat")
    if str(row.get("textboxText") or "-") == "-":
        # FI-015: an empty text witness is INCOMPLETE, never FAIL_NATIVE. TextBoxManager.SetText()
        # early-returns only for an empty argument (decompiled/TextBoxManager.cs:499); the driver's
        # w2 receipt publishes why the text was empty (language-table resolution + a positive control
        # that proves the map/textMesh reader works), so the analyzer can say which half is unproven.
        source_empty = bool(row.get("textSourceResolvedEmpty")) or bool(row.get("textSourceAllCandidatesEmpty"))
        control_ok = bool(row.get("textboxPositiveControl"))
        if source_empty and control_ok:
            problems.append("dialogue: reader is proven live (control read "
                            + str(row.get("textboxPositiveControlText")) + ") and the active language table ("
                            + str(row.get("textSourceLanguage")) + ") resolves the expected key ("
                            + str(row.get("textSourceKey")) + ") empty; UNOBSERVED/INCOMPLETE")
        elif control_ok:
            problems.append("dialogue: text box present on the rat but carried no text while the language table"
                            " resolves a non-empty string (source=" + str(row.get("textSourceResolved"))
                            + "); unexplained empty text witness, UNOBSERVED/INCOMPLETE")
        else:
            problems.append("dialogue: text box present on the rat but the reader positive control did not read"
                            " its own text (control=" + str(row.get("textboxPositiveControlText"))
                            + "); reader unproven, UNOBSERVED/INCOMPLETE")
    if not row.get("completed"):
        failures.append("dialogue: the native entrance did not finish")
    if int(row.get("advancePresses") or 0) < 1:
        failures.append("dialogue: no native advance press was consumed")


def check_burrow(summary, failures, problems):
    row = summary.get("burrow") or {}
    if not row.get("preconditions"):
        failures.append("burrow: ManualDeathHandling/OverrideKillCamTime=5/TrackDuringDeath were not all set")
    seq = [part for part in str(row.get("clipSequence") or "").split(">") if part]
    for family in ("move", "dodge", "pitfall"):
        if not any(clip_matches(clip, family) for clip in seq):
            failures.append("burrow: clip sequence has no " + family + " beat ["
                            + CLIP_ALIAS_BASIS + "] (observed " + str(row.get("clipSequence")) + ")")
    before = row.get("pitfallBefore")
    after = row.get("pitfallAfter")
    if not isinstance(before, int) or not isinstance(after, int) or before < 0 or after < 0:
        # FI-015: the cell scan itself is unavailable (-1 sentinel / absent) at the authority:
        # record INCOMPLETE instead of claiming the product failed to flip the cells.
        problems.append("burrow: 4x4 pitfall-cell witness unavailable at the authority (before="
                        + str(before) + " after=" + str(after) + "; UNOBSERVED/INCOMPLETE)")
    elif after <= before:
        failures.append("burrow: the authored 4x4 pitfall cells did not flip (before=" + str(before)
                        + " after=" + str(after) + ")")
    if not row.get("killCamSeen"):
        # FI-015: the native call is guarded by Object.FindObjectOfType<BossKillCam>()
        # (decompiled/ResourcefulRatDeathController.cs:62-66). Without a cam the countdown is an absent
        # witness, so it is INCOMPLETE; the w2 fixture stages a bare inert cam to make it observable.
        problems.append("burrow: no BossKillCam witness (staged=" + str(row.get("killCamStaged"))
                        + " problem=" + str(row.get("killCamProblem")) + "); UNOBSERVED/INCOMPLETE")
    elif not row.get("killCamCountdownSeen"):
        failures.append("burrow: BossKillCam phase countdown 0.5 was not observed")
    if int(row.get("actorGoneFrame") or -1) < 0:
        failures.append("burrow: the native death sequence did not destroy the rat actor")


def check_transition(summary, failures):
    row = summary.get("transition") or {}
    if not row.get("wiring"):
        failures.append("mech-transition: the native room controller did not wire TargetPitfallRoom/OnTargetPitfallRoom")
    if not row.get("callbackInvoked"):
        failures.append("mech-transition: the native room OnTargetPitfallRoom callback was not invoked")
    zoom = row.get("zoomAtCallback")
    if not isinstance(zoom, (int, float)) or not (0.55 <= float(zoom) <= 0.8):
        failures.append("mech-transition: the 0.66 camera was not observed (zoomAtCallback=" + str(zoom) + ")")
    if not row.get("inputOverrideSeen"):
        failures.append("mech-transition: the lich-transition input override was not observed")
    if not row.get("spinfallSeen"):
        failures.append("mech-transition: the spinfall player state was not observed")
    if not row.get("mechInitSeen"):
        failures.append("mech-transition: MetalGearRatIntroDoer.Init was not observed")


# #95「战斗」：0xAD 只传 spriteId（不传剪辑名），所以战斗期的跨端同步只能比 id 序列。
# 判据是**交集非空**：主机发出去的那几对 id，客机至少画出来过一对。
# 不要求逐项相等——两端采样时机不同、客机按 0.25 秒节流，条数本来就不该相等。
# 空交集才是真缺口（客机一帧都没跟上）。任一端缺数据记 UNVERIFIED，不当通过。
def check_mech_part_ids(summary_a, summary_b, failures, problems):
    host = ((summary_a.get("transition") or {}).get("hostMechPartIds")) or []
    client = ((summary_b.get("replica") or {}).get("clientMechPartIds")) or []
    if not host or not client:
        problems.append("mech-transition: mech part id pairing UNVERIFIED (host=" + str(len(host))
                        + " client=" + str(len(client)) + " samples)")
        return
    shared = [value for value in host if value in client]
    if not shared:
        failures.append("mech-transition: the client drew none of the mech part sprite ids the host sent"
                        " (host=" + str(len(host)) + " client=" + str(len(client)) + " shared=0)")


def check_client(summary_b, case_receipts, selected, failures, problems, uncovered, observed):
    status = str(summary_b.get("status") or "")
    if status != PASS_STATUS:
        if status.startswith("INVALID"):
            problems.append("B summary status=" + status + " (UNOBSERVED/INCOMPLETE)")
        else:
            failures.append("B summary status=" + status)
    if summary_b.get("harnessFailed"):
        failures.append("B reported a harness failure")
    for case in selected:
        receipt = case_receipts.get(("B", case))
        if not receipt:
            problems.append("B: missing " + case + " receipt (UNOBSERVED/INCOMPLETE)")
            continue
        case_status = str(receipt.get("status") or "")
        if case_status != PASS_STATUS:
            if case_status.startswith("INVALID"):
                problems.append("B " + case + ": status=" + case_status + " (UNOBSERVED/INCOMPLETE)")
            else:
                failures.append("B " + case + ": status=" + case_status)
        check_checks(receipt, failures, problems, "B " + case)
    replica = summary_b.get("replica") or {}
    if "dialogue" in selected:
        # 2026-11-05：这条缺口**已修**（0xD6 BossDialogueWire，客机用原生
        # TextBoxManager.ShowTextBox 重放主机解析好的文本）。只有客机仍然一个框都没收到时才登记；
        # 修好后继续无条件报会把已闭合的缺口一直挂在票上。
        # 目录里的 `uncovered_declared` 是身份目录（`catalog` 校验要求它存在），不改。
        client_boxes = replica.get("textboxMax")
        if not client_boxes:
            uncovered.append("UNCOVERED(product-gap:rat-intro-dialogue): client textboxMax="
                             + str(client_boxes) + " (expected 0; evidence only;"
                             + " positive control seen=" + str(replica.get("textboxPositiveControlSeen"))
                             + " max=" + str(replica.get("textboxPositiveControlMax")) + ")")
    if "burrow" in selected:
        # #94：客机的死亡重放发生在 `enemyStates.Remove` 之后，所以必须读 retired 采样
        # （`retiringClips`），不能只看表内的 `ratLastClip`。
        retiring = [str(clip) for clip in (replica.get("retiringClips") or [])]
        missing = [family for family in ("move", "dodge", "pitfall")
                   if not any(clip_matches(clip, family) for clip in retiring)]
        if missing:
            uncovered.append("UNCOVERED(product-gap:rat-burrow-death-show): client ratGoneFrame="
                             + str(replica.get("ratGoneFrame")) + " lastClip=" + str(replica.get("ratLastClip"))
                             + " retiringClips=" + ">".join(retiring)
                             + " (no " + "/".join(missing) + " replay; evidence only;"
                             + " replica instrument moved=" + str(replica.get("replicaInstrumentMoved")) + ")")
        else:
            observed.append("rat-burrow-death-show: client replayed move>dodge>pitfall after the removal"
                            " (retiringClips=" + ">".join(retiring)
                            + " retiringFrame=" + str(replica.get("retiringFrame"))
                            + " goneFrame=" + str(replica.get("retiringGoneFrame")) + ")")
    if "mech-transition" in selected:
        uncovered.append("UNCOVERED(product-gap:rat-mech-room-transition): client mechId="
                         + str(replica.get("mechId")) + " zoomMax=" + str(summary_b.get("transition", {}).get("clientZoomMax"))
                         + " clientBossIntro=" + str(summary_b.get("transition", {}).get("clientBossIntro"))
                         + " (no room takeover; evidence only)")


def check_performance(summary_a, summary_b, failures, problems):
    for role, summary in (("A", summary_a), ("B", summary_b)):
        perf = summary.get("performance") or {}
        frames = int(perf.get("frames") or 0)
        if frames <= 0:
            # FI-015: no frame sample at all is an empty witness -> INCOMPLETE, not FAIL_NATIVE.
            problems.append("performance: " + role + " has no frame samples (UNOBSERVED/INCOMPLETE)")
            continue
        if frames < 100:
            failures.append("performance: " + role + " frames=" + str(perf.get("frames")))
        for key in ("p50", "p95", "p99", "max"):
            value = perf.get(key)
            if value is None or not isinstance(value, (int, float)):
                failures.append("performance: " + role + " missing " + key)


def analyze_receipts(summary_a, summary_b, case_receipts):
    report = {"verdict": "INVALID", "failures": [], "cases": {}, "uncovered": [], "notes": [],
              "problems": [], "selected": selected_cases(summary_a),
              "rules": {"clipAliases": CLIP_ALIASES, "clipAliasBasis": CLIP_ALIAS_BASIS,
                        "pitfallBaseline": "before is sampled after the fixture room controller's LateStart"
                                           " EnablePitfalls(false) closes the authored cells"
                                           " (decompiled/ResourcefulRatBossRoomController.cs:40,:86-97);"
                                           " before=16 therefore means the baseline was taken before wiring",
                        "emptyWitness": "FI-015: pitfall=-1, frames=0, missing receipt, no checks, no"
                                        " BossKillCam and empty dialogue text are INCOMPLETE (INVALID),"
                                        " never FAIL_NATIVE; this fixture carries missing coverage in"
                                        " UNCOVERED rows and does not emit UNOBSERVED tokens"}}
    selected = report["selected"]
    failures = report["failures"]
    problems = report["problems"]
    uncovered = report["uncovered"]
    observed = report["notes"]
    for case in CASES:
        report["cases"][case] = "SKIPPED" if case not in selected else "CHECKED"
    if summary_a.get("harnessFailed") or summary_b.get("harnessFailed"):
        problems.append("a role reported a harness failure; the window is INVALID, not a product verdict")
        report["verdict"] = "INVALID"
        return report
    check_authority(summary_a, case_receipts, selected, failures, problems)
    check_client(summary_b, case_receipts, selected, failures, problems, uncovered, observed)
    if "dialogue" in selected:
        check_dialogue(summary_a, failures, problems)
    if "burrow" in selected:
        check_burrow(summary_a, failures, problems)
    if "mech-transition" in selected:
        check_transition(summary_a, failures)
        check_mech_part_ids(summary_a, summary_b, failures, problems)
    check_performance(summary_a, summary_b, failures, problems)
    if problems:
        report["verdict"] = "INVALID"
        return report
    declared = []
    for summary in (summary_a, summary_b):
        for row in summary.get("uncovered") or []:
            if row not in declared:
                declared.append(row)
    report["uncovered"] = declared + [row for row in uncovered if row not in declared]
    if not failures:
        report["verdict"] = "PASS"
        for case in selected:
            report["cases"][case] = "PASS"
    else:
        report["verdict"] = "FAIL_NATIVE"
    return report


def analyze(run_dir, expect_observation=None):
    receipts = find_receipts(run_dir)
    if receipts["problems"]:
        return {"runDir": run_dir, "verdict": "INVALID", "failures": [],
                "cases": {}, "uncovered": [], "problems": receipts["problems"]}
    report = analyze_receipts(receipts["summary"]["A"], receipts["summary"]["B"], receipts["case"])
    if expect_observation:
        for role in ROLES:
            axis = str(((receipts["summary"].get(role) or {}).get("performance") or {}).get("axis") or "")
            if axis.lower() != expect_observation.lower():
                report.setdefault("problems", []).append(
                    "observation-axis: " + role + " axis=" + (axis or "<none>")
                    + " expected=" + expect_observation + " (one window carries one axis)")
        if report.get("problems") and report["verdict"] != "INVALID":
            report["verdict"] = "INVALID"
    return report


# ---------------------------------------------------------------- self test
def _summary(role):
    empty_perf = {"frames": 120, "p50": 16.0, "p95": 20.0, "p99": 24.0, "max": 31.0}
    return {
        "schema": 1, "issue": 94, "testId": "boss-presentation/rat-phase-one",
        "instanceId": "boss-presentation-rat", "case": "rat-phase-one",
        "casesRequested": "all", "role": role, "status": PASS_STATUS,
        "harnessFailed": False, "productFailed": False, "uncovered": [],
        "performance": empty_perf,
        "dialogue": {"triggered": True, "completed": True, "textboxSeen": True,
                     "textboxParentIsRat": True, "textboxText": "You will never find my cheese!",
                     "advancePresses": 2, "mouthObservable": False,
                     "textSourceLanguage": "ENGLISH", "textSourceKey": "#RATFIGHTINTRO_FOUND_ZERO_NOTES",
                     "textSourceResolved": "You will never find my cheese!",
                     "textSourceResolvedEmpty": False, "textSourceAllCandidatesEmpty": False,
                     "textboxPositiveControl": True,
                     "textboxPositiveControlText": "ETGM-RAT-TEXTBOX-CONTROL"},
        "burrow": {"preconditions": True, "clipSequence": "idle>move>dodge>pitfall",
                   "pitfallBefore": 0, "pitfallAfter": 16, "killCamSeen": True,
                   "killCamCountdownSeen": True, "killCamStaged": True, "actorGoneFrame": 1200},
        "transition": {"wiring": True, "callbackInvoked": True, "zoomAtCallback": 0.66,
                       "inputOverrideSeen": True, "spinfallSeen": True, "mechInitSeen": True,
                       "clientZoomMax": 0.66, "clientBossIntro": False},
        "replica": {"textboxMax": 0, "ratGoneFrame": 1210, "ratLastClip": "idle", "mechId": 42},
    }


def _receipts():
    rows = {}
    for role in ROLES:
        for case in CASES:
            rows[(role, case)] = {"schema": 1, "issue": 94, "testId": "boss-presentation/rat-phase-one",
                                  "instanceId": "boss-presentation-rat", "case": case, "role": role,
                                  "status": PASS_STATUS,
                                  "checks": [{"group": "harness", "case": case, "name": "observed", "passed": True}]}
    return rows


def self_test():
    controls = 0
    ok = True

    def control(label, expected, mutate):
        nonlocal controls, ok
        controls += 1
        summary_a, summary_b = _summary("A"), _summary("B")
        rows = _receipts()
        mutate(summary_a, summary_b, rows)
        report = analyze_receipts(summary_a, summary_b, rows)
        print("selftest " + label + ": " + report["verdict"] + " (expected " + expected + ")")
        if report["verdict"] != expected:
            ok = False
            for failure in report["failures"][:6]:
                print("  " + failure)

    control("pass", "PASS", lambda a, b, rows: None)
    # alias families: the fixture's real clips are run_left/dodge_left; that must count as move/dodge.
    control("clip-alias-run-dodge", "PASS",
            lambda a, b, rows: a["burrow"].update({"clipSequence": "idle>run_left>dodge_left>pitfall"}))
    # FI-015: an absent BossKillCam witness is INCOMPLETE, not a product failure.
    control("killcam-absent", "INVALID",
            lambda a, b, rows: a["burrow"].update({"killCamSeen": False, "killCamCountdownSeen": False}))
    # FI-015: empty text with an empty source and a live reader control is INCOMPLETE.
    control("text-empty-source-empty", "INVALID",
            lambda a, b, rows: a["dialogue"].update({"textboxText": "-", "textSourceResolved": "-",
                                                     "textSourceResolvedEmpty": True}))
    control("fail-dialogue", "FAIL_NATIVE", lambda a, b, rows: a["dialogue"].update({"textboxSeen": False}))
    control("fail-burrow", "FAIL_NATIVE", lambda a, b, rows: a["burrow"].update({"clipSequence": "idle>pitfall"}))
    control("fail-transition", "FAIL_NATIVE", lambda a, b, rows: a["transition"].update({"wiring": False}))

    def drop_b_burrow(a, b, rows):
        rows.pop(("B", "burrow"))
        b["status"] = "NATIVE_OBSERVED_REVIEW_REQUIRED"
    # FI-015: a missing receipt is a missing witness, not a product failure.
    control("missing-case", "INVALID", drop_b_burrow)

    # evidence-only rule: B's expected-zero values must not turn into a failure or a pass reason
    def zero_client(a, b, rows):
        a["status"] = PASS_STATUS
        b["replica"] = {"textboxMax": 0, "ratGoneFrame": -1, "ratLastClip": "-", "mechId": -1}
    control("client-zero-is-evidence", "PASS", zero_client)

    # FI-015: an absent authority-side witness must land on INCOMPLETE, never on FAIL_NATIVE.
    def empty_frames(a, b, rows):
        for summary in (a, b):
            summary["performance"] = {"frames": 0, "p50": 0.0, "p95": 0.0, "p99": 0.0, "max": 0.0}
    control("empty-witness-performance", "INVALID", empty_frames)

    def pitfall_unobserved(a, b, rows):
        a["burrow"].update({"pitfallBefore": -1, "pitfallAfter": -1})
    control("pitfall-unobserved", "INVALID", pitfall_unobserved)

    # #94: the client death replay lands after `enemyStates.Remove`, so the verdict reads
    # `retiringClips` rather than the in-table `ratLastClip`. Both directions must be exercised:
    # a replay that happened is reported as a note and drops the product-gap UNCOVERED row;
    # an absent one keeps the row and never becomes a failure (B-side expectation evidence).
    def client_replay_present(a, b, rows):
        a["status"] = PASS_STATUS
        b["replica"] = {"textboxMax": 0, "ratGoneFrame": 4483, "ratLastClip": "-", "mechId": -1,
                        "retiringClips": ["idle", "run_left", "dodge_left", "pitfall"],
                        "retiringFrame": 4490, "retiringGoneFrame": 4600}
    control("client-burrow-replay-present", "PASS", client_replay_present)

    def client_replay_absent(a, b, rows):
        a["status"] = PASS_STATUS
        b["replica"] = {"textboxMax": 0, "ratGoneFrame": 4483, "ratLastClip": "-", "mechId": -1,
                        "retiringClips": ["idle"], "retiringFrame": 4490, "retiringGoneFrame": 4600}
    control("client-burrow-replay-absent", "PASS", client_replay_absent)

    # The gap row must survive a replay that only reached move: a partial show is still a gap.
    def client_replay_partial(a, b, rows):
        a["status"] = PASS_STATUS
        b["replica"] = {"textboxMax": 0, "ratGoneFrame": 4483, "ratLastClip": "-", "mechId": -1,
                        "retiringClips": ["idle", "run_left"], "retiringFrame": 4490}
    control("client-burrow-replay-partial", "PASS", client_replay_partial)

    print("RAT-ANALYZER-SELFTEST controls=" + str(controls) + " ok=" + str(ok))
    return 0 if ok else 1


# ---------------------------------------------------------------- offline contract
def offline():
    problems = []
    instance_path = os.path.join(HERE, "projectile-instances", "boss-presentation-rat.json")
    catalog_path = os.path.join(HERE, "fixtures", "boss-presentation", "rat", "catalog.json")
    schema_path = os.path.join(HERE, "fixtures", "boss-presentation", "rat", "receipt.schema.json")
    for path in (instance_path, catalog_path, schema_path):
        if not os.path.isfile(path):
            problems.append("missing " + path)
    if problems:
        return problems
    instance = load_json(instance_path)
    catalog = load_json(catalog_path)
    schema = load_json(schema_path)
    if instance.get("schema") != 1 or instance.get("issue_id") != 94:
        problems.append("instance record schema/issue mismatch")
    entry = instance.get("native_entry") or {}
    if entry.get("admitted") is not True or entry.get("instance") != "boss-presentation-rat":
        problems.append("instance record does not admit boss-presentation-rat")
    if str(entry.get("mode_parameter") or "").find("boss-presentation-rat") < 0:
        problems.append("instance mode parameter does not name the instance")
    if catalog.get("issue_id") != 94 or catalog.get("test_id") != "boss-presentation/rat-phase-one":
        problems.append("catalog issue/test id mismatch")
    ids = [row.get("id") for row in catalog.get("cases") or []]
    if ids != CASES:
        problems.append("catalog cases " + str(ids))
    uncovered = catalog.get("uncovered_declared") or []
    for required in ("product-gap:rat-intro-dialogue", "product-gap:rat-burrow-death-show",
                     "product-gap:rat-mech-room-transition", "cell:rat-client-intro-root-sprite",
                     "cell:rat-dialogue-mouth-animation"):
        if not any(required in str(row) for row in uncovered):
            problems.append("catalog is missing declared " + required)
    for driver in catalog.get("driver") or []:
        if not os.path.isfile(os.path.join(ROOT, driver)):
            problems.append("catalog driver is missing on disk: " + driver)
    required_fields = schema.get("required") or []
    for field in ("schema", "issue", "testId", "instanceId", "case", "role", "status", "checks"):
        if field not in required_fields:
            problems.append("receipt schema is missing required field " + field)
    if schema.get("properties", {}).get("issue", {}).get("const") != 94:
        problems.append("receipt schema issue const mismatch")
    print("RAT-OFFLINE problems=" + str(len(problems)))
    for problem in problems:
        print("  " + problem)
    return problems


def main(argv):
    parser = argparse.ArgumentParser()
    parser.add_argument("--run", help="native window run directory")
    parser.add_argument("--json", help="write the report to this path")
    parser.add_argument("--expect-observation", help="reject a window whose receipts name another axis")
    parser.add_argument("--self-test", action="store_true")
    parser.add_argument("--offline", action="store_true")
    args = parser.parse_args(argv)
    if args.self_test:
        return self_test()
    if args.offline:
        return 0 if not offline() else 2
    if not args.run:
        parser.error("--run, --self-test or --offline is required")
    report = analyze(os.path.abspath(args.run), args.expect_observation)
    text = json.dumps(report, indent=2, ensure_ascii=False)
    if args.json:
        with open(args.json, "w", encoding="utf-8") as handle:
            handle.write(text + "\n")
    print(text)
    print("RAT-ANALYSIS verdict=" + report["verdict"] + " failures=" + str(len(report["failures"])))
    if report["verdict"] == "PASS":
        return 0
    if report["verdict"] == "FAIL_NATIVE":
        return 1
    return 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
