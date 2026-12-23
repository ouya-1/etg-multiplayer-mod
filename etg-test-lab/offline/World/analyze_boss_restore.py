#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""#298 Boss 房回卷/Intro/装饰恢复夹具：收据复算分析器（tests-only，仅标准库）。

职责
  1. 校验 suite/cycle 收据的 v1 必填字段与硬性不变量（schema/身份/cameraView/productAcceptance/
     inputRestored=NA/uncovered[]/externalMonitoring/负控）。
  2. 从 snapshots/*.json 独立重算装饰 diff（不复用夹具自己的 diffs 输出），与收据逐项对账。
  3. 校验 Path V 前置（reset-preconditions 仪器行）与 Intro 三路径（off/on/mid）相位不变量。
  4. 校验 N>=3 重复、suite 汇总与每份 cycle 收据的 sha 对应。
  5. 输出 analysis JSON + 退出码；--self-test 用合成收据做正控与多类负控。

边界
  - 收据结构以共享 DTO 为准（#297 tests/RoomSnapshotReceipt.cs，namespace EtgMultiplayer.Tests，v1 冻结）。
    本文件不复制 DTO 代码，只按字段名读取 JSON。
  - Path V 前置与 Intro skip 注入没有 DTO 专用字段，按 v1 SnapshotDiffV1 仪器行记录（见 contract.instrumentItems）。
  - productAcceptance=false 是硬约束：分析通过只代表“可复算的观测收据”，不是产品通过。
"""
import argparse
import copy
import hashlib
import json
import shutil
import sys
import tempfile
import uuid
from datetime import datetime, timezone
from pathlib import Path

HERE = Path(__file__).resolve().parent
DEFAULT_FIXTURES = HERE / "fixtures" / "boss-room-restore"
DEFAULT_CONTRACT = DEFAULT_FIXTURES / "receipt-contract.json"
DEFAULT_CASES = DEFAULT_FIXTURES / "cases.json"
ISSUE = 298


# ----------------------------------------------------------------------------- helpers

def resolve_role_dir(root, role="A"):
    """角色树：canonical = `<root>/<role>`（Lead 2026-10-24 定）；旧窗 `<root>/native/<role>` 兜底。"""
    base = Path(root)
    direct = base / role
    if direct.is_dir():
        return direct
    native = base / "native" / role
    if native.is_dir():
        return native
    return direct


def load_json(path):
    with open(path, "r", encoding="utf-8-sig") as handle:
        return json.load(handle)


def sha256_bytes(data):
    return hashlib.sha256(data).hexdigest().upper()


def sha256_file(path):
    with open(path, "rb") as handle:
        return sha256_bytes(handle.read())


def is_hex64(value):
    if not isinstance(value, str) or len(value) != 64:
        return False
    return all(ch in "0123456789abcdefABCDEF" for ch in value)


def now_utc():
    return datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def resolve_relative(base_file, raw):
    if not raw:
        return None
    candidate = Path(raw)
    if not candidate.is_absolute():
        candidate = Path(base_file).parent / candidate
    return candidate


def parse_kv(text):
    """解析 'a=1;b=two' 形式的仪器行 observed 字段。"""
    values = {}
    for part in str(text or "").split(";"):
        part = part.strip()
        if not part or "=" not in part:
            continue
        key, value = part.split("=", 1)
        values[key.strip()] = value.strip()
    return values


def load_snapshot(reference, receipt_path, problems, expected_kind=None):
    resolved = resolve_relative(receipt_path, reference.get("path"))
    if resolved is None or not resolved.exists():
        problems.append("snapshot missing: %r" % (reference.get("path"),))
        return None
    actual = sha256_file(resolved)
    if str(reference.get("sha256", "")).upper() != actual:
        problems.append("snapshot sha256 mismatch: %s" % resolved.name)
    try:
        snapshot = load_json(resolved)
    except Exception as error:  # noqa: BLE001
        problems.append("snapshot unreadable: %s (%s)" % (resolved.name, error))
        return None
    if expected_kind and reference.get("kind") != expected_kind:
        problems.append("snapshot kind mismatch: expected %s got %r" % (
            expected_kind, reference.get("kind")))
    return snapshot


# ----------------------------------------------------------------------------- catalog / suite

def validate_catalog(contract, cases):
    problems = []
    if contract.get("schema") != 1:
        problems.append("contract.schema != 1")
    if cases.get("schema") != 1:
        problems.append("cases.schema != 1")
    if int(cases.get("issue", 0)) != ISSUE or int(contract.get("issue", 0)) != ISSUE:
        problems.append("issue != 298")
    seen = set()
    for case in cases.get("cases", []):
        case_id = case.get("id")
        if not case_id or case_id in seen:
            problems.append("case id missing/duplicate: %r" % (case_id,))
        seen.add(case_id)
        if case.get("skipPath") not in contract.get("introPaths", []):
            problems.append("case %s skipPath not admitted" % case_id)
        if int(case.get("repeats", 0)) < int(contract.get("minRepeats", 3)):
            problems.append("case %s repeats < minRepeats" % case_id)
    for name in ("injection", "resetPreconditions", "bossSelection", "decorationDamage", "introTrigger"):
        if name not in contract.get("instrumentItems", {}):
            problems.append("instrumentItems.%s missing" % name)
    if cases.get("action") not in contract.get("actions", {}):
        problems.append("cases.action not admitted")
    return problems


def validate_suite(suite, suite_path, contract, receipts, receipt_base=None):
    problems = []
    for field in contract["suiteRequired"]:
        if field not in suite:
            problems.append("suite missing-field:%s" % field)
    if problems:
        return problems
    if int(suite.get("schema", 0)) != 1 or int(suite.get("issue", 0)) != ISSUE:
        problems.append("suite schema/issue invalid")
    if suite.get("cameraView") != "room":
        problems.append("suite cameraView != room")
    if suite.get("productAcceptance") is not False:
        problems.append("suite productAcceptance must be false")
    if suite.get("inputRestored") != "NA":
        problems.append("suite inputRestored must be NA")
    if str(suite.get("status", "")).split("(")[0] != "SNAPSHOT_OBSERVED":
        problems.append("suite status not SNAPSHOT_OBSERVED: %r" % (suite.get("status"),))
    if not str(suite.get("suiteRunId") or "").strip():
        problems.append("suite suiteRunId empty")
    by_run_id = {receipt.get("runId"): receipt for receipt in receipts}
    suite_run_ids = {receipt.get("suiteRunId") for receipt in receipts}
    if suite_run_ids and suite.get("suiteRunId") not in suite_run_ids:
        problems.append("suite suiteRunId differs from cycle receipts")
    entries = suite.get("cases")
    if not isinstance(entries, list) or not entries:
        return problems + ["suite cases empty"]
    seen = set()
    for entry in entries:
        run_id = entry.get("runId") if isinstance(entry, dict) else None
        for field in ("caseId", "action", "repeatIndex", "status", "receiptPath", "receiptSha256",
                      "snapshotCount", "diffCount", "unequalDiffs", "uncoveredCount"):
            if isinstance(entry, dict) and field not in entry:
                problems.append("suite.cases[] missing %s" % field)
        if receipt_base is not None:
            base_file = Path(receipt_base) / "suite-part.json"
        else:
            base_file = suite_path
        resolved = resolve_relative(base_file, entry.get("receiptPath"))
        if resolved is None or not resolved.exists():
            problems.append("suite receipt missing: %r" % (entry.get("receiptPath"),))
            continue
        if sha256_file(resolved).upper() != str(entry.get("receiptSha256", "")).upper():
            problems.append("suite receipt sha mismatch: %s" % resolved.name)
        key = (entry.get("caseId"), entry.get("repeatIndex"))
        if key in seen:
            problems.append("suite duplicate case/repeat: %r" % (key,))
        seen.add(key)
    expected = {(receipt.get("caseId"), receipt.get("repeatIndex")) for receipt in receipts}
    if seen != expected:
        problems.append("suite entries do not match cycle receipts (suite=%d receipts=%d)" % (
            len(seen), len(expected)))
    return problems


# ----------------------------------------------------------------------------- receipt checks

def validate_receipt(receipt, contract, receipt_path):
    problems = []
    for field in contract["receiptRequired"]:
        if field not in receipt:
            problems.append("missing-field:%s" % field)
    if problems:
        return problems
    if int(receipt.get("schema", 0)) != 1:
        problems.append("receipt.schema != 1")
    if int(receipt.get("issue", 0)) != ISSUE:
        problems.append("receipt.issue != 298")
    for field in ("runId", "suiteRunId", "caseId", "action", "status"):
        if not isinstance(receipt.get(field), str) or not receipt[field].strip():
            problems.append("%s empty" % field)
    if receipt.get("action") not in contract.get("actions", {}):
        problems.append("action not admitted")
    if not isinstance(receipt.get("repeatIndex"), int) or receipt["repeatIndex"] < 0:
        problems.append("repeatIndex invalid")
    if not isinstance(receipt.get("repeatsRequested"), int) or receipt["repeatsRequested"] < contract.get("minRepeats", 3):
        problems.append("repeatsRequested < minRepeats")
    if not isinstance(receipt.get("observeFrames"), int) or receipt["observeFrames"] <= 0:
        problems.append("observeFrames invalid")
    if receipt.get("cameraView") != "room":
        problems.append("cameraView != room")
    for field in ("candidateSha256", "fixtureSha256", "deployedSha256"):
        if not is_hex64(receipt.get(field)):
            problems.append("not-sha256:%s" % field)
    if receipt.get("roleMode") not in ("actor", "observer"):
        problems.append("roleMode invalid")
    if receipt.get("roleA") != "A":
        problems.append("roleA != A")
    if receipt.get("roleB") is not None:
        if contract.get("singleProcessV1"):
            problems.append("roleB must be null in the v1 single-process window")
        elif receipt.get("roleB") != "B":
            problems.append("roleB must be null or B")
    if receipt.get("roleB") is None:
        if not any("B_SIDE_NOT_OBSERVED" in str(item) for item in receipt.get("uncovered") or []):
            problems.append("roleB null without uncovered(B_SIDE_NOT_OBSERVED)")
    if receipt.get("productAcceptance") is not False:
        problems.append("productAcceptance must be false")
    if receipt.get("nativeUnityExecution") is not True:
        problems.append("nativeUnityExecution must be true for native receipts")
    if int(receipt.get("observationDrops", -1)) != 0:
        problems.append("observationDrops != 0")
    if receipt.get("inputRestored") != "NA":
        problems.append("inputRestored must be NA (v1)")
    if "fixture-injects-no-input" not in str(receipt.get("inputRestoredNote") or ""):
        problems.append("inputRestoredNote must record fixture-injects-no-input")
    if not isinstance(receipt.get("argv"), list) or not receipt["argv"]:
        problems.append("argv empty")
    if not str(receipt.get("launchStartUtc") or "").strip() or not str(receipt.get("launchEndUtc") or "").strip():
        problems.append("launch utc missing")
    if not isinstance(receipt.get("launchSeconds"), (int, float)) or receipt["launchSeconds"] < 0:
        problems.append("launchSeconds invalid")
    if not all(isinstance(receipt.get(field), int) for field in ("windowStartFrame", "windowEndFrame", "windowFrames")):
        problems.append("window frames invalid")
    monitoring = receipt.get("externalMonitoring")
    if not isinstance(monitoring, dict):
        problems.append("externalMonitoring missing")
    else:
        for field in ("tool", "attached", "startedBeforeTargetFrame", "durationSeconds",
                      "samples", "coverageFrames", "covered", "note"):
            if field not in monitoring:
                problems.append("externalMonitoring.%s missing" % field)
        if not bool(monitoring.get("covered")):
            if not any("no-coverage" in str(item) for item in receipt.get("uncovered") or []):
                problems.append("externalMonitoring not covered without uncovered(no-coverage)")
    controls = receipt.get("negativeControls")
    if not isinstance(controls, list) or not controls:
        problems.append("negativeControls missing")
    else:
        by_name = {}
        for control in controls:
            if isinstance(control, dict) and control.get("name"):
                by_name[control["name"]] = control
        for name in contract["negativeControlNames"]:
            control = by_name.get(name)
            if control is None:
                problems.append("negative-control missing: %s" % name)
            elif control.get("passed") is not True:
                problems.append("negative-control not passed: %s" % name)
    diffs = receipt.get("diffs")
    if not isinstance(diffs, list) or not diffs:
        problems.append("diffs empty")
    else:
        for index, row in enumerate(diffs):
            if not isinstance(row, dict):
                problems.append("diffs[%d] not object" % index)
                continue
            missing = [field for field in contract["diffRequired"] if field not in row]
            if missing:
                problems.append("diffs[%d] missing %s" % (index, missing[0]))
                continue
            if row.get("equal") is False:
                reason = str(row.get("reason") or "").strip()
                if not reason:
                    problems.append("diffs[%d] unequal without reason" % index)
                elif reason not in contract["diffReasons"]:
                    if not all(ch.islower() or ch.isdigit() or ch == "-" for ch in reason):
                        problems.append("diffs[%d] reason is not a slug: %s" % (index, reason))
    for required in contract.get("requiredUncovered", []):
        if not any(required in str(item) for item in receipt.get("uncovered") or []):
            problems.append("uncovered missing %s" % required)
    return problems


def instrument_rows(receipt, contract):
    """返回 instrumentItems 的 item -> row 映射。"""
    names = contract.get("instrumentItems", {})
    wanted = {value: key for key, value in names.items()}
    rows = {}
    for row in receipt.get("diffs") or []:
        item = str(row.get("item") or "")
        if item in wanted:
            rows[wanted[item]] = row
    return rows


def check_reset_preconditions(receipt, contract):
    problems = []
    row = instrument_rows(receipt, contract).get("resetPreconditions")
    if row is None:
        return ["instrument row missing: reset-preconditions"]
    values = parse_kv(row.get("observed"))
    if values.get("playerNotInRoom") not in ("true", "True", "1"):
        problems.append("reset precondition playerNotInRoom is not true")
    if values.get("visibility") in ("OBSCURED", "CURRENT", ""):
        problems.append("reset precondition visibility=%r does not admit a reset" % values.get("visibility"))
    if values.get("hasGivenReward") not in ("false", "False", "0"):
        problems.append("reset precondition hasGivenReward is not false (boss reward already given)")
    if receipt.get("action") == "rewind" and row.get("equal") is not True:
        problems.append("reset precondition instrument row is marked unequal")
    return problems


def check_injection(receipt, case, contract):
    problems = []
    rows = instrument_rows(receipt, contract)
    row = rows.get("injection")
    if row is None:
        return ["instrument row missing: intro-skip-injection"]
    values = parse_kv(row.get("observed"))
    requested = values.get("requested")
    if requested != case.get("skipPath"):
        problems.append("injection requested=%r but case skipPath=%r" % (requested, case.get("skipPath")))
    try:
        inject_frame = int(values.get("injectFrame", "-1"))
        phase_at = int(values.get("phaseAtInject", "-1"))
    except ValueError:
        return problems + ["injection frame/phase not numeric"]
    if case.get("skipPath") == "off":
        if inject_frame >= 0:
            problems.append("off path recorded an injection")
    else:
        if inject_frame < 0:
            problems.append("%s path did not record an injection" % case.get("skipPath"))
    return problems


# ----------------------------------------------------------------------------- decoration diff

def decoration_key(row):
    return (
        str(row.get("kind")),
        str(row.get("name")),
        int(row.get("cellX", 0)),
        int(row.get("cellY", 0)),
    )


def same_position(want, have, tolerance):
    dx = float(have.get("posX", 0.0)) - float(want.get("posX", 0.0))
    dy = float(have.get("posY", 0.0)) - float(want.get("posY", 0.0))
    return (dx * dx + dy * dy) ** 0.5 <= tolerance


def decoration_rows(snapshot, problems, label):
    rows = []
    if not isinstance(snapshot, dict):
        problems.append("%s snapshot not an object" % label)
        return rows
    for field in ("decorations",):
        if field not in snapshot:
            problems.append("%s snapshot missing %s" % (label, field))
    decorations = snapshot.get("decorations")
    if not isinstance(decorations, list) or not decorations:
        problems.append("%s decorations empty" % label)
        return rows
    for index, row in enumerate(decorations):
        if not isinstance(row, dict):
            problems.append("%s decorations[%d] not object" % (label, index))
            continue
        rows.append(row)
    return rows


def recompute_decoration_diffs(baseline_rows, after_rows, tolerance):
    diffs = []
    after_left = list(after_rows)
    for want in baseline_rows:
        want_key = decoration_key(want)
        match = None
        for have in after_left:
            if decoration_key(have) != want_key:
                continue
            if same_position(want, have, tolerance):
                match = have
                break
        item = "decor[%s]:%s#%d,%d" % (want.get("kind"), want.get("name"),
                                       int(want.get("cellX", 0)), int(want.get("cellY", 0)))
        if match is None:
            diffs.append({"item": item, "expected": "present", "observed": "missing",
                          "equal": False, "reason": "missing-after-reset"})
            continue
        after_left.remove(match)
        equal = (
            bool(want.get("present")) == bool(match.get("present"))
            and bool(want.get("visible")) == bool(match.get("visible"))
            and bool(want.get("broken")) == bool(match.get("broken"))
            and str(want.get("materialState")) == str(match.get("materialState"))
            and same_position(want, match, tolerance)
        )
        if equal:
            reason = "match"
        elif str(want.get("materialState")) != str(match.get("materialState")):
            reason = "light-state-reset" if str(want.get("kind")) == "Light" else "material-state-unknown"
        elif bool(want.get("broken")) != bool(match.get("broken")) or bool(want.get("present")) != bool(match.get("present")):
            reason = "vanilla-reset-does-not-reinstantiate-nonenemy-placed-objects"
        else:
            reason = "position-mismatch"
        diffs.append({
            "item": item,
            "expected": "present=%s visible=%s broken=%s material=%s" % (
                want.get("present"), want.get("visible"), want.get("broken"), want.get("materialState")),
            "observed": "present=%s visible=%s broken=%s material=%s" % (
                match.get("present"), match.get("visible"), match.get("broken"), match.get("materialState")),
            "equal": equal,
            "reason": reason,
        })
    for extra in after_left:
        diffs.append({
            "item": "decor-extra[%s]:%s#%d,%d" % (extra.get("kind"), extra.get("name"),
                                                  int(extra.get("cellX", 0)), int(extra.get("cellY", 0))),
            "expected": "absent", "observed": "present", "equal": False,
            "reason": "duplicate-after-reset",
        })
    return diffs


def compare_diff_sets(receipt, recomputed):
    problems = []
    declared_unequal = [row for row in receipt.get("diffs") or [] if row.get("equal") is False
                        and str(row.get("item", "")).startswith("decor")]
    recomputed_unequal = [row for row in recomputed if row.get("equal") is False]
    if len(declared_unequal) != len(recomputed_unequal):
        problems.append("diff-count-mismatch declared=%d recomputed=%d" % (
            len(declared_unequal), len(recomputed_unequal)))
    for row in recomputed_unequal:
        item = row["item"]
        key = item.split("]", 1)[0].replace("decor[", "").replace("decor-extra[", "")
        if not any(key in str(declared.get("item", "")) for declared in declared_unequal):
            problems.append("recomputed-unequal-not-declared:%s" % item)
    return problems


# ----------------------------------------------------------------------------- intro

def load_intro_snapshot(receipt, receipt_path, contract, problems):
    for reference in receipt.get("snapshots") or []:
        if reference.get("kind") == "intro":
            snapshot = load_snapshot(reference, receipt_path, problems, expected_kind="intro")
            return snapshot
    problems.append("intro snapshot absent")
    return None


def check_intro(receipt, case, contract, intro_snapshot):
    problems = []
    if intro_snapshot is None:
        return ["intro snapshot missing"]
    boss = intro_snapshot.get("boss")
    if not isinstance(boss, dict):
        return ["intro snapshot boss missing"]
    for field in contract["introRequired"]:
        if field not in boss:
            problems.append("bossIntro.%s missing" % field)
    if problems:
        return problems
    doer = str(boss.get("introDoer"))
    alternates = contract.get("introDoerAlternates", {})
    if doer != "GenericIntroDoer":
        required = alternates.get(doer)
        if required is None:
            problems.append("introDoer not admitted: %r" % doer)
        elif declared_uncovered(receipt, required):
            return problems  # 独立相位机（GatlingGullIntroDoer 等）按 UNCOVERED 记录，不判相位不变量
        else:
            problems.append("introDoer %r recorded without uncovered(%s)" % (doer, required))
        return problems
    if boss.get("skipPath") != case.get("skipPath"):
        problems.append("intro snapshot skipPath=%r but case=%r" % (boss.get("skipPath"), case.get("skipPath")))
    phases_raw = boss.get("phases")
    frames = boss.get("phaseFrames")
    if not isinstance(phases_raw, list) or not isinstance(frames, list) or len(phases_raw) != len(frames):
        return problems + ["intro phases/phaseFrames malformed"]
    if not phases_raw:
        return problems + ["intro phases empty"]
    try:
        phases = [int(str(value)) for value in phases_raw]
        frames = [int(value) for value in frames]
    except (TypeError, ValueError):
        return problems + ["intro phases/phaseFrames not numeric"]
    invariants = case.get("invariants") or {}
    for phase in invariants.get("mustContainPhases") or []:
        if int(phase) not in phases:
            problems.append("intro missing required phase %s" % phase)
    if invariants.get("monotonic") and phases != sorted(phases):
        problems.append("intro phases not monotonic: %s" % phases)
    jump_frames = int(contract.get("tolerances", {}).get("introJumpFrames", 8))
    rows = instrument_rows(receipt, contract)
    injection = rows.get("injection")
    values = parse_kv(injection.get("observed")) if injection else {}
    try:
        inject_frame = int(values.get("injectFrame", "-1"))
        phase_at = int(values.get("phaseAtInject", "-1"))
    except ValueError:
        inject_frame, phase_at = -1, -1
    if case.get("skipPath") != "off":
        camera_outro_frames = [frame for phase, frame in zip(phases, frames) if phase == 4]
        if not camera_outro_frames:
            problems.append("%s path never reached CameraOutro(4)" % case.get("skipPath"))
        elif inject_frame >= 0 and camera_outro_frames[0] - inject_frame > jump_frames:
            problems.append("%s path jump to phase 4 took %d frames (> %d)" % (
                case.get("skipPath"), camera_outro_frames[0] - inject_frame, jump_frames))
        if invariants.get("injectBeforeFirstPhase") and inject_frame >= 0:
            if inject_frame > min(frames):
                problems.append("on path injected after first phase (inject=%d first=%d)" % (
                    inject_frame, min(frames)))
        if invariants.get("injectAtOrAfterPhase") is not None:
            if phase_at < int(invariants["injectAtOrAfterPhase"]):
                problems.append("mid path injected at phase %d (< %s)" % (
                    phase_at, invariants["injectAtOrAfterPhase"]))
    if not isinstance(boss.get("musicEvents"), list):
        problems.append("intro musicEvents not a list")
    if not isinstance(boss.get("clips"), list):
        problems.append("intro clips not a list")
    return problems


def declared_uncovered(receipt, needle):
    return any(needle in str(item) for item in receipt.get("uncovered") or [])


# ----------------------------------------------------------------------------- trigger / pristine

def check_trigger(receipt, contract):
    """intro-trigger 仪器行：repeat 0 必须是 natural，repeat>0 必须是 fixture-replay。"""
    problems = []
    row = instrument_rows(receipt, contract).get("introTrigger")
    if row is None:
        return ["instrument row missing: intro-trigger"]
    values = parse_kv(row.get("observed"))
    repeat = receipt.get("repeatIndex")
    spec = contract.get("introTrigger", {})
    expected = spec.get("repeat0", "natural") if repeat == 0 else spec.get("repeatN", "fixture-replay")
    actual = str(values.get("trigger") or "")
    if actual == spec.get("unavailable"):
        problems.append("intro replay unavailable on repeat %s; not analysable as intro evidence" % (repeat,))
    elif actual != expected:
        problems.append("intro-trigger=%r on repeat %s (expected %r)" % (actual, repeat, expected))
    if row.get("equal") is not True:
        problems.append("intro-trigger instrument row marked unequal")
    return problems


def check_pristine(receipt, contract):
    """decoration-damage 仪器行：只有 pristin e repeat 0 参与装饰恢复保真度判定。"""
    problems = []
    row = instrument_rows(receipt, contract).get("decorationDamage")
    if row is None:
        return ["instrument row missing: decoration-damage"]
    values = parse_kv(row.get("observed"))
    repeat = receipt.get("repeatIndex")
    spec = contract.get("pristine", {})
    pristine_index = int(spec.get("repeatIndex", 0))
    marker = spec.get("uncoveredMarker", "decoration-baseline-not-pristine")
    uncovered = [str(item) for item in receipt.get("uncovered") or []]
    try:
        damaged = int(values.get("damaged", "-1"))
    except ValueError:
        return problems + ["decoration-damage damaged value not numeric"]
    expected_pristine = repeat == pristine_index
    reported = str(values.get("pristine", "")).lower()
    if reported != ("true" if expected_pristine else "false"):
        problems.append("decoration-damage pristine=%r on repeat %s" % (reported, repeat))
    if expected_pristine:
        required = int(spec.get("damageRequired", 1))
        if damaged < required:
            problems.append("pristine repeat 0 damaged=%d (< %d)" % (damaged, required))
        if any(marker in item for item in uncovered):
            problems.append("pristine repeat 0 declared uncovered(%s)" % marker)
    else:
        if damaged != 0:
            problems.append("non-pristine repeat %s damaged=%d (!= 0)" % (repeat, damaged))
        if not any(marker in item for item in uncovered):
            problems.append("non-pristine repeat %s missing uncovered(%s)" % (repeat, marker))
    if row.get("equal") is not True:
        problems.append("decoration-damage instrument row marked unequal")
    return problems


# ----------------------------------------------------------------------------- analysis

def collect_receipts(root):
    return sorted(Path(root).rglob("cycle-*.json"))


def collect_suite_parts(root):
    """每个启动一份 suite 片段：<root>/suites/*.json；兼容单 suite 的旧布局。"""
    suites_dir = Path(root) / "suites"
    parts = sorted(suites_dir.glob("*.json")) if suites_dir.is_dir() else []
    if not parts:
        single = Path(root) / "suite-result.json"
        if single.exists():
            parts = [single]
    return parts


def suite_case_ids(suite):
    return sorted({str(entry.get("caseId")) for entry in suite.get("cases") or []
                   if isinstance(entry, dict)})


def analyze(root, contract_path, cases_path, out_path, suite_path=None):
    contract = load_json(contract_path)
    cases = load_json(cases_path)
    violations = []
    for problem in validate_catalog(contract, cases):
        violations.append({"scope": "catalog", "detail": problem})
    index = {case["id"]: case for case in cases.get("cases", [])}
    tolerance = float(cases.get("decorations", {}).get("positionToleranceWorld", 1.0))
    min_rows = int(cases.get("decorations", {}).get("minRows", 1))
    pristine_index = int(contract.get("pristine", {}).get("repeatIndex", 0))
    receipt_base = resolve_role_dir(root)
    receipt_paths = collect_receipts(root)
    if not receipt_paths:
        violations.append({"scope": "root", "detail": "no cycle-*.json receipts under %s" % root})
    receipts = []
    per_receipt = []
    counts = {}
    pristine_counts = {}
    run_ids = {}
    uncovered_union = set()
    for path in receipt_paths:
        try:
            receipt = load_json(path)
        except Exception as error:  # noqa: BLE001
            violations.append({"scope": str(path), "detail": "receipt unreadable: %s" % error})
            continue
        receipts.append(receipt)
        problems = validate_receipt(receipt, contract, path)
        case = index.get(receipt.get("caseId"))
        if case is None:
            problems.append("unknown caseId: %r" % (receipt.get("caseId"),))
        status = str(receipt.get("status") or "")
        if not status.startswith("SNAPSHOT_OBSERVED"):
            problems.append("receipt status not analyzable: %s" % status)
        if receipt.get("action") != cases.get("action"):
            problems.append("receipt action %r != catalog action %r" % (
                receipt.get("action"), cases.get("action")))
        run_id = receipt.get("runId")
        if run_id in run_ids:
            problems.append("duplicate runId: %s" % run_id)
        run_ids[run_id] = path
        for item in receipt.get("uncovered") or []:
            uncovered_union.add(str(item))
        if case is not None:
            counts[receipt["caseId"]] = counts.get(receipt["caseId"], 0) + 1
            if receipt.get("repeatIndex") == pristine_index:
                pristine_counts[receipt["caseId"]] = pristine_counts.get(receipt["caseId"], 0) + 1
            problems.extend(check_reset_preconditions(receipt, contract))
            problems.extend(check_injection(receipt, case, contract))
            problems.extend(check_trigger(receipt, contract))
            problems.extend(check_pristine(receipt, contract))
            intro_snapshot = load_intro_snapshot(receipt, path, contract, problems)
            problems.extend(check_intro(receipt, case, contract, intro_snapshot))
        baseline_rows = None
        after_rows = None
        for reference in receipt.get("snapshots") or []:
            kind = reference.get("kind")
            if kind not in ("baseline", "after-rewind"):
                continue
            snapshot = load_snapshot(reference, path, problems, expected_kind=kind)
            if snapshot is None:
                continue
            rows = decoration_rows(snapshot, problems, kind)
            if kind == "baseline":
                baseline_rows = rows
            else:
                after_rows = rows
        if baseline_rows is None:
            problems.append("baseline snapshot absent")
        elif len(baseline_rows) < min_rows:
            problems.append("baseline decoration rows %d < %d" % (len(baseline_rows), min_rows))
        if after_rows is None:
            problems.append("after-rewind snapshot absent")
        if baseline_rows is not None and after_rows is not None:
            recomputed = recompute_decoration_diffs(baseline_rows, after_rows, tolerance)
            problems.extend(compare_diff_sets(receipt, recomputed))
        ok = not problems
        per_receipt.append({"path": str(path), "runId": run_id, "caseId": receipt.get("caseId"),
                            "repeatIndex": receipt.get("repeatIndex"), "ok": ok,
                            "violations": problems})
        for problem in problems:
            violations.append({"scope": str(path), "detail": problem})
    # ---------------------------------------------------------------- suite parts
    parts_min = int(contract.get("windowShape", {}).get("suitePartsMin", 1))
    if suite_path is not None:
        part_paths = [Path(suite_path)]
    else:
        part_paths = collect_suite_parts(root)
    if not part_paths:
        violations.append({"scope": "suite", "detail": "no suite parts under %s/suites" % root})
    elif len(part_paths) < parts_min:
        violations.append({"scope": "suite", "detail": "suite parts %d < %d (window requires one launch per intro path)" % (
            len(part_paths), parts_min)})
    suite_results = []
    covered_cases = {}
    for part_path in part_paths:
        try:
            suite = load_json(part_path)
        except Exception as error:  # noqa: BLE001
            violations.append({"scope": str(part_path), "detail": "suite unreadable: %s" % error})
            continue
        part_receipts = [receipt for receipt in receipts
                         if receipt.get("suiteRunId") == suite.get("suiteRunId")]
        suite_problems = validate_suite(suite, part_path, contract, part_receipts, receipt_base)
        ids = suite_case_ids(suite)
        if len(ids) != 1:
            suite_problems.append("each launch must cover exactly one case, got %r" % (ids,))
        for case_id in ids:
            if case_id in covered_cases:
                suite_problems.append("case %s appears in more than one launch part" % case_id)
            covered_cases[case_id] = str(part_path)
        for problem in suite_problems:
            violations.append({"scope": str(part_path), "detail": problem})
        suite_results.append({
            "path": str(part_path),
            "sha256": sha256_file(part_path),
            "status": suite.get("status"),
            "suiteRunId": suite.get("suiteRunId"),
            "cases": ids,
            "entries": len(suite.get("cases") or []),
            "problems": suite_problems,
        })
    for case_id in index:
        if case_id not in covered_cases:
            violations.append({"scope": "coverage", "detail": "case %s has no launch suite part" % case_id})
    # ---------------------------------------------------------------- coverage
    repeats_required = int(contract.get("minRepeats", 3))
    repeat_seen = {}
    for receipt in receipts:
        key = (receipt.get("caseId"), receipt.get("repeatIndex"))
        repeat_seen[key] = repeat_seen.get(key, 0) + 1
    for key, count in repeat_seen.items():
        if count > 1:
            violations.append({"scope": "coverage", "detail": "duplicate case/repeat: %r" % (key,)})
    for case_id, case in index.items():
        needed = max(int(case.get("repeats", repeats_required)), repeats_required)
        have = counts.get(case_id, 0)
        if have < needed:
            violations.append({"scope": "coverage", "detail": "case %s receipts %d < %d" % (
                case_id, have, needed)})
        if pristine_counts.get(case_id, 0) < 1:
            violations.append({"scope": "coverage", "detail": "case %s missing pristine repeat %d (no-pristine-sample)" % (
                case_id, pristine_index)})
    for required in contract.get("requiredUncovered", []):
        if not any(required in item for item in uncovered_union):
            violations.append({"scope": "coverage", "detail": "required uncovered absent: %s" % required})
    result = {
        "schema": 1,
        "issue": ISSUE,
        "generatedUtc": now_utc(),
        "root": str(Path(root).resolve()),
        "contract": str(Path(contract_path).resolve()),
        "contractSha256": sha256_file(contract_path),
        "cases": str(Path(cases_path).resolve()),
        "casesSha256": sha256_file(cases_path),
        "status": "ANALYZED_REVIEW_REQUIRED" if not violations else "ANALYSIS_VIOLATIONS",
        "productAcceptance": False,
        "receiptCount": len(receipts),
        "coverage": counts,
        "pristineCoverage": pristine_counts,
        "evidenceRates": contract.get("evidenceRates", {}),
        "suites": suite_results,
        "uncovered": sorted(uncovered_union),
        "receipts": per_receipt,
        "violations": violations,
    }
    if out_path:
        out_path = Path(out_path)
        out_path.parent.mkdir(parents=True, exist_ok=True)
        out_path.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    return result

# ----------------------------------------------------------------------------- self-test

def _decoration_rows():
    return [
        {"kind": "FlippableCover", "name": "Table_01", "cellX": 12, "cellY": 22,
         "posX": 12.5, "posY": 22.5, "present": True, "visible": True, "broken": False,
         "materialState": "table-mat", "note": ""},
        {"kind": "MinorBreakable", "name": "Pot_01", "cellX": 13, "cellY": 23,
         "posX": 13.5, "posY": 23.5, "present": True, "visible": True, "broken": False,
         "materialState": "pot-mat", "note": ""},
        {"kind": "Light", "name": "Light_01", "cellX": 14, "cellY": 24,
         "posX": 14.5, "posY": 24.5, "present": True, "visible": True, "broken": False,
         "materialState": "intensity=1.200", "note": ""},
        {"kind": "Door", "name": "Door_N", "cellX": 10, "cellY": 21,
         "posX": 10.5, "posY": 21.5, "present": True, "visible": True, "broken": False,
         "materialState": "open", "note": ""},
    ]


def _intro_boss(skip_path, replay):
    if skip_path == "off":
        phases, frames = ["0", "1", "2", "3", "4", "5"], [100, 150, 180, 260, 300, 320]
    elif skip_path == "on":
        phases, frames = ["0", "4", "5"], [100, 103, 140]
    else:
        phases, frames = ["0", "1", "2", "3", "4", "5"], [100, 130, 150, 152, 156, 190]
    return {"introDoer": "GenericIntroDoer", "phases": phases, "phaseFrames": frames,
            "clips": ["preintro", "intro"], "musicEvents": ["Play_MUS_Boss_Theme_Beholster"],
            "bossCardSeen": True, "skipPath": skip_path}


def _snapshot(ids, kind, rows=None, boss=None):
    return {
        "schema": 1, "lane": "298-a1", "issue": ISSUE, "runId": ids["runId"],
        "suiteRunId": ids["suiteRunId"], "caseId": ids["caseId"], "repeatIndex": ids["repeatIndex"],
        "mode": "rewind",
        "room": {"name": "Bullet King's Tomb", "guid": "abc123", "category": "BOSS",
                 "baseX": 10, "baseY": 20, "width": 20, "height": 12, "procedural": False,
                 "visibilityCurrent": False, "visibility": "REOBSCURED"},
        "camera": {"view": "room", "zoom": 1.0, "width": 320, "height": 180},
        "entry": {"frame": 100, "seconds": 10.0, "phase": kind},
        "enemies": [], "decorations": copy.deepcopy(rows or []),
        "boss": boss or {"introDoer": "none"},
    }


def _damage_row(pristine):
    if pristine:
        return {"item": "decoration-damage", "expected": "pristine=true;damaged>=1",
                "observed": "pristine=true;damaged=1", "equal": True, "reason": "match"}
    return {"item": "decoration-damage", "expected": "pristine=false;damaged=0",
            "observed": "pristine=false;damaged=0", "equal": True, "reason": "match"}


def _trigger_row(repeat_index):
    trigger = "natural" if repeat_index == 0 else "fixture-replay"
    expected = "phase=repeat0;trigger=natural" if repeat_index == 0 else "phase=repeatN;trigger=fixture-replay"
    return {"item": "intro-trigger", "expected": expected,
            "observed": "repeat=%d;trigger=%s" % (repeat_index, trigger),
            "equal": True, "reason": "match"}


def _write_cycle(root, case, repeat_index, suite_run_id, mutate_receipt=None, mutate_snapshot=None):
    root = Path(root)
    run_id = "%s-%d-%s" % (case["id"], repeat_index, uuid.uuid4().hex[:6])
    ids = {"runId": run_id, "suiteRunId": suite_run_id, "caseId": case["id"],
           "repeatIndex": repeat_index}
    cycles = root / "A" / "cycles"
    snap_dir = cycles / "snapshots"
    snap_dir.mkdir(parents=True, exist_ok=True)
    pristine = repeat_index == 0
    rows = _decoration_rows()
    after_rows = copy.deepcopy(rows)
    if pristine:
        for row in after_rows:
            if row["kind"] == "MinorBreakable":
                row["present"] = False
                row["visible"] = False
                row["broken"] = True
    else:
        for row in rows:
            if row["kind"] == "MinorBreakable":
                row["present"] = False
                row["visible"] = False
                row["broken"] = True
        after_rows = copy.deepcopy(rows)
    snapshots = {}
    for kind, data in (
        ("baseline", _snapshot(ids, "baseline", rows)),
        ("after-rewind", _snapshot(ids, "after-rewind", after_rows)),
        ("intro", _snapshot(ids, "intro", rows, _intro_boss(case["skipPath"], not pristine))),
    ):
        name = "%s-%d-%s.json" % (case["id"], repeat_index, kind)
        path = snap_dir / name
        path.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")
        snapshots[kind] = {"path": "snapshots/" + name, "sha256": sha256_file(path), "kind": kind}
    if mutate_snapshot is not None:
        mutate_snapshot(snapshots, snap_dir, case, repeat_index)
    diffs = recompute_decoration_diffs(rows, after_rows, 1.0)
    diffs.append({"item": "reset-preconditions",
                  "expected": "playerNotInRoom=true;visibility!=OBSCURED;hasGivenReward=false",
                  "observed": "playerNotInRoom=true;visibility=REOBSCURED;hasGivenReward=false",
                  "equal": True, "reason": "match"})
    if case["skipPath"] == "off":
        observed = "requested=off;injectFrame=-1;phaseAtInject=-1"
    elif case["skipPath"] == "on":
        observed = "requested=on;injectFrame=100;phaseAtInject=0"
    else:
        observed = "requested=mid;injectFrame=152;phaseAtInject=2"
    diffs.append({"item": "intro-skip-injection", "expected": "requested=%s" % case["skipPath"],
                  "observed": observed, "equal": True, "reason": "match"})
    diffs.append(_damage_row(pristine))
    diffs.append(_trigger_row(repeat_index))
    uncovered = ["B_SIDE_NOT_OBSERVED", "DECORATION_RESTORE_FIDELITY_UNPROVEN", "no-coverage"]
    if not pristine:
        uncovered.append("decoration-baseline-not-pristine")
    receipt = {
        "schema": 1, "issue": ISSUE, "runId": run_id, "suiteRunId": suite_run_id,
        "caseId": case["id"], "action": "rewind", "repeatIndex": repeat_index,
        "repeatsRequested": int(case.get("repeats", 3)), "observeFrames": 300,
        "status": "SNAPSHOT_OBSERVED", "error": "",
        "argv": ["-etgm-boss-root", "<root>", "-etgm-boss-case", case["id"]],
        "candidateSha256": "A" * 64, "fixtureSha256": "B" * 64, "deployedSha256": "C" * 64,
        "cameraView": "room", "cameraZoom": 1.0, "roleMode": "actor",
        "roleA": "A", "roleB": None,
        "launchStartUtc": "2026-10-24T04:00:00.000", "launchEndUtc": "2026-10-24T04:00:30.000",
        "launchSeconds": 30.0, "windowStartFrame": 100, "windowEndFrame": 900,
        "windowFrames": 800, "observationDrops": 0,
        "inputRestored": "NA", "inputRestoredNote": "fixture-injects-no-input",
        "nativeUnityExecution": True, "productAcceptance": False,
        "snapshots": [snapshots["baseline"], snapshots["after-rewind"], snapshots["intro"]],
        "diffs": diffs,
        "negativeControls": [
            {"name": "schema-missing-candidate-sha", "passed": True, "detail": "failed-as-expected"},
            {"name": "schema-missing-run-id", "passed": True, "detail": "failed-as-expected"},
            {"name": "diff-detects-perturbation", "passed": True, "detail": "failed-as-expected"},
        ],
        "externalMonitoring": {"tool": "none", "attached": False, "startedBeforeTargetFrame": False,
                               "durationSeconds": 0.0, "samples": 0, "coverageFrames": 0,
                               "covered": False, "note": "extmon off (v1 no sampler)"},
        "uncovered": uncovered,
    }
    if mutate_receipt is not None:
        mutate_receipt(receipt)
    receipt_path = cycles / ("cycle-%s-%d.json" % (case["id"], repeat_index))
    receipt_path.write_text(json.dumps(receipt, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    return receipt_path


def _suite_for(root, case, suite_run_id):
    root = Path(root)
    entries = []
    for path in sorted((root / "A" / "cycles").glob("cycle-%s-*.json" % case["id"])):
        receipt = load_json(path)
        entries.append({
            "runId": receipt["runId"], "caseId": receipt["caseId"], "action": receipt["action"],
            "repeatIndex": receipt["repeatIndex"], "status": receipt["status"],
            "receiptPath": "cycles/" + path.name, "receiptSha256": sha256_file(path),
            "snapshotCount": len(receipt["snapshots"]), "diffCount": len(receipt["diffs"]),
            "unequalDiffs": len([row for row in receipt["diffs"] if row.get("equal") is False]),
            "uncoveredCount": len(receipt["uncovered"]),
        })
    suite = {
        "schema": 1, "lane": "298-a1", "issue": ISSUE, "suiteRunId": suite_run_id,
        "status": "SNAPSHOT_OBSERVED", "error": "", "argv": ["-etgm-boss-root", "<root>"],
        "mode": "native", "roleMode": "actor", "roleA": "A", "roleB": None, "cameraView": "room",
        "candidateSha256": "A" * 64, "fixtureSha256": "B" * 64, "deployedSha256": "C" * 64,
        "launchStartUtc": "2026-10-24T04:00:00.000", "launchEndUtc": "2026-10-24T04:10:00.000",
        "launchSeconds": 600.0, "wallClockSeconds": 610.0,
        "windowStartFrame": 100, "windowEndFrame": 9000, "windowFrames": 8900,
        "repeatsRequested": 3, "observeFrames": 3000,
        "inputRestored": "NA", "inputRestoredNote": "fixture-injects-no-input",
        "nativeUnityExecution": True, "productAcceptance": False,
        "externalMonitoring": {"tool": "none", "attached": False, "startedBeforeTargetFrame": False,
                               "durationSeconds": 0.0, "samples": 0, "coverageFrames": 0,
                               "covered": False, "note": "extmon off (v1 no sampler)"},
        "cases": entries,
        "uncovered": ["B_SIDE_NOT_OBSERVED", "DECORATION_RESTORE_FIDELITY_UNPROVEN", "no-coverage"],
    }
    suites_dir = root / "suites"
    suites_dir.mkdir(parents=True, exist_ok=True)
    (suites_dir / ("%s.json" % case["id"])).write_text(
        json.dumps(suite, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def _build_root(root, cases, repeats=None):
    root = Path(root)
    root.mkdir(parents=True, exist_ok=True)
    for case in cases["cases"]:
        count = int(case.get("repeats", 3)) if repeats is None else repeats
        suite_id = "suite-%s" % case["id"]
        for repeat_index in range(count):
            _write_cycle(root, case, repeat_index, suite_id)
        _suite_for(root, case, suite_id)


def _rebuild_suite_parts(root, cases):
    for case in cases["cases"]:
        _suite_for(root, case, "suite-%s" % case["id"])


def _violations(root, contract_path, cases_path):
    return analyze(root, contract_path, cases_path, None)["violations"]


def _first_receipt(root, case):
    return sorted((resolve_role_dir(root) / "cycles").glob("cycle-%s-*.json" % case["id"]))[0]


def _mutate_snapshot(snapshots, snap_dir, kind, mutate):
    reference = snapshots[kind]
    path = snap_dir / Path(reference["path"]).name
    data = load_json(path)
    mutate(data)
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")
    reference["sha256"] = sha256_file(path)


def _mutate_receipt(path, mutate):
    receipt = load_json(path)
    mutate(receipt)
    Path(path).write_text(json.dumps(receipt, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def self_test(contract_path, cases_path):
    cases = load_json(cases_path)
    temp_root = Path(tempfile.mkdtemp(prefix="boss-restore-selftest-"))
    try:
        positive = temp_root / "positive"
        _build_root(positive, cases)
        violations = _violations(positive, contract_path, cases_path)
        if violations:
            print("SELFTEST FAIL positive control reported %d violation(s)" % len(violations))
            for row in violations[:12]:
                print("  -", row)
            return 1
        print("SELFTEST PASS positive: 9 synthetic cycle receipts + 3 launch suites, no violations")

        first_case = cases["cases"][0]

        def _negative(name, mutate_root=None, repeats=None, rebuild=True):
            root = temp_root / ("mutate-" + name)
            _build_root(root, cases, repeats=repeats)
            if mutate_root is not None:
                mutate_root(root)
                if rebuild:
                    _rebuild_suite_parts(root, cases)
            violations = _violations(root, contract_path, cases_path)
            if not violations:
                print("SELFTEST FAIL negative control not detected:", name)
                return False
            print("SELFTEST PASS negative:", name, "->", violations[0]["detail"])
            return True

        def _receipt_mutation(mutate):
            def apply(root):
                _mutate_receipt(_first_receipt(root, first_case), mutate)
            return apply

        ok = _negative("missing-candidate-sha",
                       _receipt_mutation(lambda receipt: receipt.pop("candidateSha256", None)))
        ok = ok and _negative("product-acceptance-true",
                              _receipt_mutation(lambda receipt: receipt.__setitem__("productAcceptance", True)))
        ok = ok and _negative("roleb-claimed",
                              _receipt_mutation(lambda receipt: receipt.__setitem__("roleB", "B")))
        ok = ok and _negative("status-invalid",
                              _receipt_mutation(lambda receipt: receipt.__setitem__("status", "INVALID(no-exit)")))
        ok = ok and _negative("input-restored-not-na",
                              _receipt_mutation(lambda receipt: receipt.__setitem__("inputRestored", True)))
        ok = ok and _negative("observation-drops",
                              _receipt_mutation(lambda receipt: receipt.__setitem__("observationDrops", 2)))

        def _reverse_phases(root):
            snap_dir = resolve_role_dir(root) / "cycles" / "snapshots"
            path = snap_dir / ("%s-0-intro.json" % first_case["id"])
            data = load_json(path)
            data["boss"]["phases"] = ["4", "0"]
            path.write_text(json.dumps(data, indent=2), encoding="utf-8")
            receipt_path = _first_receipt(root, first_case)
            receipt = load_json(receipt_path)
            for reference in receipt["snapshots"]:
                if reference.get("kind") == "intro":
                    reference["sha256"] = sha256_file(path)
            Path(receipt_path).write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")

        ok = ok and _negative("intro-phases-reversed", _reverse_phases)

        def _perturb_after(root):
            snap_dir = resolve_role_dir(root) / "cycles" / "snapshots"
            path = snap_dir / ("%s-0-after-rewind.json" % first_case["id"])
            data = load_json(path)
            for row in data["decorations"]:
                if row["kind"] == "Light":
                    row["posX"] = row["posX"] + 50.0
            path.write_text(json.dumps(data, indent=2), encoding="utf-8")

        ok = ok and _negative("snapshot-perturbation", _perturb_after)
        ok = ok and _negative("insufficient-repeats", repeats=2)

        def _pristine_without_damage(root):
            path = _first_receipt(root, first_case)
            receipt = load_json(path)
            for row in receipt["diffs"]:
                if row["item"] == "decoration-damage":
                    row["observed"] = "pristine=true;damaged=0"
            Path(path).write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")

        ok = ok and _negative("pristine-missing-damage", _pristine_without_damage)

        def _replay_claimed_natural(root):
            path = sorted((resolve_role_dir(root) / "cycles").glob("cycle-%s-*.json" % first_case["id"]))[1]
            receipt = load_json(path)
            for row in receipt["diffs"]:
                if row["item"] == "intro-trigger":
                    row["observed"] = "repeat=1;trigger=natural"
            Path(path).write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")

        ok = ok and _negative("replay-claimed-natural", _replay_claimed_natural)

        def _drop_suite_part(root):
            target = Path(root) / "suites" / ("%s.json" % first_case["id"])
            if target.exists():
                target.unlink()

        ok = ok and _negative("missing-suite-part", _drop_suite_part, rebuild=False)
        if not ok:
            return 1

        print("SELFTEST OK contractSchema=%s cases=%d suitePartsMin=%s" % (
            load_json(contract_path).get("schema"), len(cases.get("cases", [])),
            load_json(contract_path).get("windowShape", {}).get("suitePartsMin")))
        return 0
    finally:
        shutil.rmtree(temp_root, ignore_errors=True)


# ----------------------------------------------------------------------------- cli

def main(argv):
    parser = argparse.ArgumentParser(description="#298 boss room restore receipt analyzer")
    parser.add_argument("--root", help="native run root containing A/cycles/cycle-*.json + suites/*.json")
    parser.add_argument("--contract", default=str(DEFAULT_CONTRACT))
    parser.add_argument("--cases", default=str(DEFAULT_CASES))
    parser.add_argument("--suite", default=None, help="optional single suite part override")
    parser.add_argument("--out", default=None, help="analysis JSON output path")
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args(argv)
    if args.self_test:
        return self_test(Path(args.contract), Path(args.cases))
    if not args.root:
        parser.error("--root is required unless --self-test")
    result = analyze(Path(args.root), Path(args.contract), Path(args.cases), args.out,
                     Path(args.suite) if args.suite else None)
    summary = {"status": result["status"], "receiptCount": result["receiptCount"],
               "coverage": result["coverage"], "pristineCoverage": result["pristineCoverage"],
               "violations": len(result["violations"])}
    print(json.dumps(summary, ensure_ascii=False))
    for violation in result["violations"][:20]:
        print("VIOLATION", violation["scope"], ":", violation["detail"])
    return 0 if result["status"] == "ANALYZED_REVIEW_REQUIRED" else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
