#!/usr/bin/env python3
"""#95 MetalGearRat named-fixture offline analyzer (read-only, no game launch).

This lane is tests-only and the boss room is not reachable through the named
fixture channel (entry capability missing), so this analyzer never claims a
native observation and never emits a PASS status.

What it does:
  1) validates the identity binding file (MetalGearRat / MetalGearRatRoom01);
  2) recomputes the binding from the local discovery tables when they exist
     (resources / matrix / source-signals) and checks the pinned source hashes;
  3) verifies the line-level evidence rows against the repo / local decompiled;
  4) verifies the BLOCKED PREREG plan document markers and its measured
     offline gate readings;
  5) fails closed when a runnable-looking fixture artifact exists.

Exit codes:
  0  NEEDS_NATIVE  - all offline checks pass, native entry still blocked
  2  INVALID       - fixture/binding/plan mismatch
  1  FAIL_NATIVE   - reserved; only with --receipts and a failed native receipt
"""

import argparse
import hashlib
import json
import os
import sys

FIXTURE_ID = "boss-presentation-metal-gear-rat-room"
BINDING_REL = "tests/fixtures/boss-presentation-metal-gear-rat-room/identity-binding.json"
PLAN_REL = "docs/current/issue95-metal-gear-rat-plan.md"
FORBIDDEN = ("fixture.json", "run.ps1", "RealPlayBossPresentationMetalGearRat.cs")
ENTRY_IDS = ("E1", "E2", "E3", "E4", "E5")
STATUS_NEEDS_NATIVE = "NEEDS_NATIVE"
STATUS_INVALID = "INVALID"
STATUS_FAIL_NATIVE = "FAIL_NATIVE"


def sha256_file(path):
    digest = hashlib.sha256()
    with open(path, "rb") as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest().upper()


def read_json(path):
    with open(path, "r", encoding="utf-8") as handle:
        return json.load(handle)


def read_lines(path):
    with open(path, "r", encoding="utf-8") as handle:
        return handle.read().splitlines()


def walk_find(node, predicate):
    if isinstance(node, dict):
        if predicate(node):
            return node
        for value in node.values():
            found = walk_find(value, predicate)
            if found is not None:
                return found
    elif isinstance(node, list):
        for value in node:
            found = walk_find(value, predicate)
            if found is not None:
                return found
    return None


class Checker(object):
    def __init__(self):
        self.rows = []
        self.failed = []

    def add(self, name, ok, detail=""):
        self.rows.append({"name": name, "pass": bool(ok), "detail": str(detail)})
        if not ok:
            self.failed.append(name)

    def skip(self, name, detail):
        self.rows.append({"name": name, "pass": True, "skipped": True, "detail": str(detail)})


def near(left, right, tolerance=0.000001):
    try:
        return abs(float(left) - float(right)) <= tolerance
    except (TypeError, ValueError):
        return False


def main():
    parser = argparse.ArgumentParser(add_help=True)
    parser.add_argument("--root", default="")
    parser.add_argument("--json", default="")
    parser.add_argument("--receipts", default="")
    args = parser.parse_args()

    root = os.path.abspath(args.root) if args.root else os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    checks = Checker()
    binding_path = os.path.join(root, BINDING_REL)
    plan_path = os.path.join(root, PLAN_REL)
    decompiled_available = 0
    decompiled_missing = 0

    if not os.path.isfile(binding_path):
        checks.add("binding-file-exists", False, binding_path)
        return finish(checks, root, args, STATUS_INVALID)
    binding = read_json(binding_path)
    checks.add("binding-file-exists", True, BINDING_REL)

    # ---------- 1) header / fail-closed declaration ----------
    expected_header = {
        "schema": 1,
        "testId": FIXTURE_ID,
        "issue": 95,
        "lane": "tests-only",
        "artifactKind": "identity-binding",
        "nativeStatus": "NEEDS_NATIVE",
        "blockedBy": "entry-capability",
        "runnable": False,
        "productAcceptance": False,
        "issueClosureEligible": False,
        "zeroNativeConclusions": True,
    }
    for key, value in expected_header.items():
        checks.add("header:" + key, binding.get(key) == value,
                   "expected=%r actual=%r" % (value, binding.get(key)))
    checks.add("route-not-declarable",
               str(binding.get("route", "")).startswith("not-declarable (entry capability missing)"),
               binding.get("route"))
    checks.add("route-has-no-steps", "steps" not in json.dumps(binding.get("route")))

    # ---------- 2) no runnable-looking fixture artifact ----------
    fixture_dir = os.path.dirname(binding_path)
    present = sorted(os.listdir(fixture_dir))
    checks.add("fixture-dir-only-binding", present == ["identity-binding.json"], ",".join(present))
    for name in FORBIDDEN:
        checks.add("forbidden-absent:" + name, not os.path.exists(os.path.join(fixture_dir, name)))

    # ---------- 3) tracked myGuid cross-check ----------
    beam_rel = "src/EtgMultiplayerEnemyBeamHold.cs"
    beam_path = os.path.join(root, beam_rel)
    if os.path.isfile(beam_path):
        token = binding["boss"]["myGuid"]
        lines = read_lines(beam_path)
        hits = [index + 1 for index, text in enumerate(lines) if token in text]
        checks.add("tracked-mygid", bool(hits), beam_rel + " lines=" + repr(hits))
    else:
        checks.add("tracked-mygid", False, "missing " + beam_rel)

    # ---------- 4) line-level evidence ----------
    for row in binding.get("lineChecks", []):
        rel = row.get("path", "")
        path = os.path.join(root, rel)
        if os.path.isfile(path):
            lines = read_lines(path)
            line = int(row.get("line", 0))
            ok = 0 < line <= len(lines) and str(row.get("contains", "")) in lines[line - 1]
            checks.add("line:" + rel + ":" + str(line), ok,
                       "" if ok else "missing token at line")
            continue
        if rel.startswith("decompiled/"):
            decompiled_missing += 1
            checks.skip("line:" + rel + ":" + str(row.get("line", 0)), "decompiled-not-present")
        else:
            checks.add("line:" + rel + ":" + str(row.get("line", 0)), False, "missing file " + rel)
    if decompiled_missing:
        decompiled_available = 0

    # ---------- 5) pinned source hashes ----------
    for source in binding.get("sources", []):
        rel = source.get("path", "")
        path = os.path.join(root, rel)
        availability = source.get("availability", "")
        if not os.path.isfile(path):
            if availability == "local-untracked":
                checks.skip("source:" + rel, "local-untracked-not-present")
            else:
                checks.add("source:" + rel, False, "missing committed source")
            continue
        size = os.path.getsize(path)
        digest = sha256_file(path)
        checks.add("source:" + rel,
                   size == int(source.get("bytes", -1)) and digest == str(source.get("sha256", "")).upper(),
                   "bytes=%d sha256=%s" % (size, digest))

    # ---------- 6) recompute boss identity from discovery tables ----------
    resources_rel = "docs/current/enemy-presentation-discovery-20261016-resources.json"
    resources_path = os.path.join(root, resources_rel)
    if os.path.isfile(resources_path):
        data = read_json(resources_path)
        entry = walk_find(data, lambda node: node.get("name") == "MetalGearRat" and node.get("myGuid"))
        checks.add("resources:entry-found", entry is not None, resources_rel)
        if entry is not None:
            boss = binding["boss"]
            pairs = (
                ("myGuid", "myGuid"),
                ("unityGuid", "unityGuid"),
                ("path", "prefabPath"),
                ("databaseAsset", "databaseAsset"),
                ("databasePathId", "databasePathId"),
                ("entryIndex", "entryIndex"),
                ("encounterGuid", "encounterGuid"),
                ("isInBossTab", "isInBossTab"),
                ("isNormalEnemy", "isNormalEnemy"),
            )
            for entry_key, binding_key in pairs:
                checks.add("resources:" + entry_key, entry.get(entry_key) == boss.get(binding_key),
                           "entry=%r binding=%r" % (entry.get(entry_key), boss.get(binding_key)))
    else:
        checks.skip("resources:entry-found", "local-untracked-not-present")

    matrix_rel = "docs/current/enemy-presentation-discovery-20261016-matrix.json"
    matrix_path = os.path.join(root, matrix_rel)
    if os.path.isfile(matrix_path):
        data = read_json(matrix_path)
        node = walk_find(data, lambda item: item.get("name") == "MetalGearRat" and item.get("guid"))
        card = node.get("card") if node else None
        checks.add("matrix:card-found", card is not None, matrix_rel)
        if card is not None:
            boss = binding["boss"]
            checks.add("matrix:prefab", card.get("prefab") == boss.get("prefabPath"), card.get("prefab"))
            checks.add("matrix:asset", card.get("asset") == boss.get("databaseAsset"), card.get("asset"))
            checks.add("matrix:registry-index", card.get("registryIndex") == boss.get("entryIndex"), card.get("registryIndex"))
            hierarchy = card.get("hierarchy") or []
            by_path_id = {}
            for row in hierarchy:
                by_path_id[str(row.get("pathId"))] = row
            for cls_name, component in (boss.get("components") or {}).items():
                path_id = str(component.get("pathId"))
                hit = by_path_id.get(path_id)
                checks.add("matrix:component:" + cls_name, hit is not None and hit.get("class") == cls_name,
                           "%s -> %r" % (path_id, hit.get("class") if hit else None))
            for child in boss.get("childObjects") or []:
                for cls_name, path_id in (child.get("classes") or {}).items():
                    hit = by_path_id.get(str(path_id))
                    checks.add("matrix:child:" + child.get("path", ""),
                               hit is not None and hit.get("class") == cls_name,
                               "%s -> %r" % (path_id, hit.get("class") if hit else None))
                    break
            configs = {}
            for row in card.get("configurations") or []:
                configs[(row.get("class"), str(row.get("pathId")))] = row.get("fields") or {}
            death = configs.get(("MetalGearRatDeathController", "8871724987195455610"), {})
            checks.add("matrix:death:punchout-prefab",
                       str((death.get("PunchoutMinigamePrefab") or {}).get("m_PathID")) == "-5148421683303063611",
                       death.get("PunchoutMinigamePrefab"))
            checks.add("matrix:death:explosion-count", death.get("explosionCount") == 30, death.get("explosionCount"))
            checks.add("matrix:death:mid-delay", near(death.get("explosionMidDelay"), 0.1), death.get("explosionMidDelay"))
            controller = configs.get(("MetalGearRatController", "-4453435712165081060"), {})
            for part in ("Tailgun", "Radome"):
                fields = controller.get(part) or {}
                checks.add("matrix:controller:" + part,
                           near(fields.get("HealthPercentage"), 0.18) and near(fields.get("BodyDamageOnDeath"), 0.075),
                           "health=%r body=%r" % (fields.get("HealthPercentage"), fields.get("BodyDamageOnDeath")))
            placements = card.get("placements") or []
            room = binding["room"]
            room_hit = None
            for row in placements:
                if row.get("name") == room.get("prototypeName"):
                    room_hit = row
                    break
            checks.add("matrix:room-found", room_hit is not None, room.get("prototypeName"))
            if room_hit is not None:
                conditions = room_hit.get("conditions") or {}
                checks.add("matrix:room-asset", room_hit.get("asset") == room.get("asset"), room_hit.get("asset"))
                checks.add("matrix:room-path-id", str(room_hit.get("pathId")) == str(room.get("pathId")), room_hit.get("pathId"))
                checks.add("matrix:room-category", conditions.get("category") == room.get("category"), conditions.get("category"))
                checks.add("matrix:room-boss-sub", conditions.get("subCategoryBoss") == room.get("subCategoryBoss"), conditions.get("subCategoryBoss"))
                routes = room_hit.get("routes") or []
                checks.add("matrix:room-route", room.get("route") in routes, ",".join(routes))
    else:
        checks.skip("matrix:card-found", "local-untracked-not-present")

    signals_rel = "docs/current/enemy-presentation-discovery-20261016-source-signals.json"
    signals_path = os.path.join(root, signals_rel)
    if os.path.isfile(signals_path):
        data = read_json(signals_path)
        node = walk_find(data, lambda item: item.get("name") == "MetalGearRat" and item.get("asset"))
        checks.add("signals:entry-found", node is not None, signals_rel)
        if node is not None:
            boss = binding["boss"]
            libraries = node.get("animationLibraries") or []
            library = libraries[0] if libraries else {}
            checks.add("signals:library-asset", library.get("asset") == boss["animationLibrary"]["asset"], library.get("asset"))
            checks.add("signals:library-path-id",
                       str(library.get("pathId")) == str(boss["animationLibrary"]["pathId"]),
                       library.get("pathId"))
            clips = library.get("clips") or []
            checks.add("signals:clip-count", len(clips) == int(boss["animationLibrary"]["clipCount"]), len(clips))
            names = set(str(clip.get("name")) for clip in clips)
            for name in ("idle", "intro", "death", "blank", "intro_light", "intro_idle"):
                checks.add("signals:clip:" + name, name in names)
            intro = next((clip for clip in clips if clip.get("name") == "intro"), {})
            intro_audio = [event.get("eventAudio") for event in (intro.get("events") or []) if event.get("eventAudio")]
            checks.add("signals:intro-kneel", "Play_BOSS_RatMech_Kneel_01" in intro_audio, ",".join(intro_audio))
            light = next((clip for clip in clips if clip.get("name") == "intro_light"), {})
            light_audio = [event.get("eventAudio") for event in (light.get("events") or []) if event.get("eventAudio")]
            checks.add("signals:intro-light-audio", "Play_BOSS_RatMech_Lights_01" in light_audio, ",".join(light_audio))
            component_signals = node.get("componentSignals") or []
            guid_ok = False
            for component in component_signals:
                for signal in component.get("signals") or []:
                    if signal.get("path") == "$.EnemyGuid" and signal.get("guid") == boss["myGuid"]:
                        guid_ok = True
            checks.add("signals:enemy-guid", guid_ok, boss["myGuid"])
    else:
        checks.skip("signals:entry-found", "local-untracked-not-present")

    # ---------- 7) binding internals ----------
    anchors = binding.get("presentationAnchors") or []
    checks.add("binding:anchor-count", len(anchors) == 4, len(anchors))
    for anchor in anchors:
        checks.add("binding:anchor:" + str(anchor.get("id")),
                   str(anchor.get("status", "")).startswith("UNOBSERVED(") and not anchor.get("status", "").startswith("PASS"),
                   anchor.get("status"))
    chain = binding.get("entryChain") or []
    checks.add("binding:entry-chain-ids", [row.get("id") for row in chain] == list(ENTRY_IDS),
               ",".join(str(row.get("id")) for row in chain))
    for row in chain:
        status = str(row.get("status", ""))
        if row.get("id") == "E5":
            checks.add("binding:entry:" + row.get("id"), status.startswith("BOUND_UNOBSERVED("), status)
        else:
            checks.add("binding:entry:" + row.get("id"), status.startswith("UNCOVERED("), status)
    needs = binding.get("routeCapabilityNeeds") or []
    checks.add("binding:route-capability-needs", len(needs) >= 6, len(needs))

    # ---------- 8) plan / PREREG ----------
    if not os.path.isfile(plan_path):
        checks.add("plan-exists", False, PLAN_REL)
    else:
        with open(plan_path, "r", encoding="utf-8") as handle:
            plan = handle.read()
        checks.add("plan-exists", True, PLAN_REL)
        markers = (
            "BLOCKED(entry-capability)",
            "NEEDS_NATIVE(route:rat-lair-entry-not-instrumented)",
            "route: not-declarable (entry capability missing)",
            "需要 route 能力清单",
            "productAcceptance=false",
            "issueClosureEligible=false",
            "COMPILE_ONLY_SOURCES=132",
            "COMPILE_ONLY_FIXTURE_INCLUDED=false",
            "CSC_EXIT=0",
            "BUILD_EXIT=0",
            "EtG.exe",
        )
        for marker in markers:
            checks.add("plan:marker:" + marker, marker in plan)
        headers = ("① 允许路径", "② write_files", "③ watch_files", "④ 验收映射", "⑤ 原生免除", "⑥ 依赖自检")
        for header in headers:
            checks.add("plan:field:" + header, header in plan)
        uncovered = plan.count("UNCOVERED(")
        checks.add("plan:uncovered-count", uncovered >= 5, uncovered)
        forbidden_claims = ("原生已通过", "NATIVE_PASS", "status=PASS", "PASS_OFFLINE")
        for claim in forbidden_claims:
            checks.add("plan:no-claim:" + claim, claim not in plan)

    # ---------- 9) optional native receipts (fail-closed only) ----------
    if args.receipts:
        directory = os.path.abspath(args.receipts)
        if not os.path.isdir(directory):
            checks.add("receipts:dir", False, directory)
        else:
            names = sorted(os.listdir(directory))
            checks.add("receipts:dir", True, ",".join(names))
            for name in names:
                if not name.endswith(".json"):
                    continue
                try:
                    payload = read_json(os.path.join(directory, name))
                except ValueError:
                    checks.add("receipts:" + name, False, "invalid json")
                    continue
                checks.add("receipts:" + name,
                           str(payload.get("status", "")).startswith(("INCOMPLETE", "INVALID")),
                           payload.get("status"))

    if checks.failed and args.receipts:
        return finish(checks, root, args, STATUS_FAIL_NATIVE)
    return finish(checks, root, args, STATUS_NEEDS_NATIVE if not checks.failed else STATUS_INVALID)


def finish(checks, root, args, status):
    payload = {
        "schema": 1,
        "report": "issue95-metal-gear-rat-offline",
        "testId": FIXTURE_ID,
        "status": status,
        "nativeExecution": False,
        "gameLaunched": False,
        "nativeObserved": False,
        "productAcceptance": False,
        "issueClosureEligible": False,
        "blockedBy": "entry-capability",
        "route": "not-declarable (entry capability missing)",
        "root": root,
        "checks": len(checks.rows),
        "failed": list(checks.failed),
        "rows": checks.rows,
    }
    text = json.dumps(payload, indent=2, ensure_ascii=False)
    if args.json:
        target = os.path.abspath(args.json)
        parent = os.path.dirname(target)
        if parent and not os.path.isdir(parent):
            os.makedirs(parent)
        with open(target, "w", encoding="utf-8") as handle:
            handle.write(text + "\n")
    print(text)
    if status == STATUS_INVALID:
        return 2
    if status == STATUS_FAIL_NATIVE:
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
