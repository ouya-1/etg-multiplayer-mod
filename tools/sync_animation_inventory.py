"""Refine authored animation frames into effect items in the existing inventory."""
import argparse
from collections import Counter
from datetime import datetime
import json
from pathlib import Path
import sqlite3
import sys

from sync_inventory import canonical, identity, rows, write_json

sys.path.insert(0, str(Path(__file__).resolve().parent / "sync_audit"))
from resources import has_authored_frame_event


def effects(frame):
    trigger = bool(frame.get("triggerEvent"))
    if trigger:
        yield "callback", "triggerEvent && AnimationEventTriggered != null", "authority-idempotent-execution"
    for field, kind, predicate in (
        ("eventAudio", "audio", "triggerEvent && !IsNullOrEmpty(eventAudio) && !MuteAudio"),
        ("eventVfx", "vfx-start", "!IsNullOrEmpty(eventVfx) && aiAnimator"),
        ("eventStopVfx", "vfx-stop", "!IsNullOrEmpty(eventStopVfx) && aiAnimator"),
        ("eventLerpEmissive", "emissive", "eventLerpEmissive; material property checked by coroutine"),
    ):
        if frame.get(field):
            yield kind, predicate, "event-channel"
    known = {"triggerEvent", "eventAudio", "eventVfx", "eventStopVfx", "eventLerpEmissive",
             "eventLerpEmissiveTime", "eventLerpEmissivePower", "eventInfo", "eventInt", "eventFloat"}
    if not trigger and any(frame.get(k) for k in ("eventInfo", "eventInt", "eventFloat")):
        yield "dormant-callback-payload", "triggerEvent is false; other consumers need review", "pending"
    for field, value in sorted(frame.items()):
        if field.startswith("event") and field not in known and value:
            yield "unclassified-" + field, "consumer not established; do not exclude", "pending"


def native_paths(project, kind):
    root = Path(project) / "decompiled"

    def path(file, symbol, start, end, predicate, entry, target, registration=()):
        return {"path": str(root / file), "symbol": symbol, "startLine": start, "endLine": end,
                "predicate": predicate, "entryGate": entry, "target": target,
                "registration": [{"path": str(root / file), "line": line} for line in registration],
                "ownerMappingRequired": True}

    crossed = "start != last && Sign(last - start) == Sign(direction); each crossed frame"
    callback = "AnimationEventTriggered subscription invoked by ProcessEvents or WarpClipToLocalTime"
    if kind == "unclassified-eventOutline":
        return [
            path("tk2dSpriteAnimator.cs", "WarpClipToLocalTime", 927, 957,
                 "triggerEvent && !skipEvents && !aiActor && eventOutline != 0",
                 "selected frame", "SpriteOutlineManager; existing outline presence checked"),
            path("AIActor.cs", "HandleAnimationEvent", 2155, 2177,
                 "procedurallyOutlined && eventOutline != 0",
                 callback, "SetOutlines; TurnOn/TurnOff only", (2126,)),
            path("TalkDoerLite.cs", "HandleAnimationEvent", 822, 835,
                 "eventOutline != 0", callback, "ShowOutlines; TurnOn/TurnOff only", (420,)),
        ]
    specs = {
        "callback": ("AnimationEventTriggered != null", "AnimationEventTriggered delegate; do not replay"),
        "audio": ("!IsNullOrEmpty(eventAudio) && !MuteAudio", "AkSoundEngine.PostEvent(eventAudio, AudioBaseObject)"),
        "vfx-start": ("!IsNullOrEmpty(eventVfx) && aiAnimator", "aiAnimator.PlayVfx"),
        "vfx-stop": ("!IsNullOrEmpty(eventStopVfx) && aiAnimator", "aiAnimator.StopVfx"),
        "emissive": ("eventLerpEmissive", "HandleEmissivePowerLerp; material property checked by coroutine"),
    }
    if kind not in specs:
        return []
    predicate, target = specs[kind]
    process_predicate = ("triggerEvent && " if kind in ("callback", "audio") else "") + predicate
    return [
        path("tk2dSpriteAnimator.cs", "ProcessEvents", 1005, 1038, process_predicate, crossed, target),
        path("tk2dSpriteAnimator.cs", "WarpClipToLocalTime", 927, 981,
             "triggerEvent && !skipEvents && " + predicate, "selected frame", target),
    ]


def build(project, run, audit, base, out):
    project, run, audit, base, out = [Path(p).resolve() for p in (project, run, audit, base, out)]
    if run.parent != project / "local" or not (run / "before.json").is_file():
        raise ValueError("Use the existing initialized implementation run.")
    if out.parent != run or not out.name.startswith("animation-items-"):
        raise ValueError("Use a fresh timestamped slice inside the same implementation run.")
    if base.parent.parent != run:
        raise ValueError("Base inventory must belong to this implementation run.")
    base_data = json.loads(base.read_text(encoding="utf-8-sig"))
    inputs = json.loads((audit / "inputs.json").read_text(encoding="utf-8-sig"))
    native = [r for r in inputs["files"] if r["role"] in ("managed_assembly", "resource_container",
                                                         "reused_decompilation")]
    for entry in native:
        if identity(entry["path"])["sha256"] != entry["sha256"]:
            raise ValueError("Native input drift: " + entry["path"])
    libraries = {}
    for line, record in rows(audit / "resource-inventory.jsonl"):
        if record["kind"] == "resource_object" and (record.get("script") or {}).get("class") == "tk2dSpriteAnimation":
            libraries[record["id"]] = line
    source_paths = [base, base.parent / "inventory-index.sqlite",
                    audit / "inputs.json", audit / "resource-inventory.jsonl",
                    audit / "resource-details.jsonl", Path(__file__),
                    project / "tools/sync_audit/resources.py", project / "decompiled/tk2dSpriteAnimator.cs",
                    project / "decompiled/AIActor.cs", project / "decompiled/TalkDoerLite.cs"]
    frozen = [identity(p) for p in source_paths]
    out.mkdir(exist_ok=False)
    db = sqlite3.connect((base.parent / "inventory-index.sqlite").as_uri() + "?mode=ro", uri=True)
    kinds, states = Counter(), Counter()
    all_frames = authored_frames = missing_base = trigger_frames = 0
    distinct_audio, seen_libraries, seen_ids = set(), set(), set()
    chunks, pending = [], []
    faults = ("reorder", "loss", "conflicting-duplicate", "wrap", "expiry", "saturation",
              "pool-reuse", "owner-disappearance", "floor-change", "recovery")

    def flush():
        if not pending:
            return
        path = out / ("items-%04d.jsonl" % (len(chunks) + 1))
        with path.open("x", encoding="utf-8", newline="\n") as stream:
            for item in pending:
                stream.write(canonical(item) + "\n")
        chunks.append({**identity(path), "count": len(pending),
                       "firstId": pending[0]["id"], "lastId": pending[-1]["id"]})
        pending.clear()

    try:
        for line, detail in rows(audit / "resource-details.jsonl"):
            owner = detail["id"]
            if owner not in libraries:
                continue
            if owner in seen_libraries:
                raise ValueError("Duplicate library: " + owner)
            seen_libraries.add(owner)
            for ci, clip in enumerate(detail["tree"].get("clips", [])):
                for fi, frame in enumerate(clip.get("frames", [])):
                    all_frames += 1
                    if not has_authored_frame_event(frame):
                        continue
                    authored_frames += 1
                    trigger_frames += bool(frame.get("triggerEvent"))
                    fid = owner + ":clip:" + str(ci) + ":event:" + str(fi)
                    linked = db.execute("SELECT 1 FROM items WHERE id=?", (fid,)).fetchone() is not None
                    missing_base += not linked
                    if frame.get("eventAudio"):
                        distinct_audio.add(frame["eventAudio"])
                    operations = list(effects(frame))
                    if not operations:
                        raise ValueError("Authored frame silently lacks effect items: " + fid)
                    for kind, predicate, method in operations:
                        execution_paths = native_paths(project, kind)
                        key = fid + ":effect:" + kind
                        if key in seen_ids:
                            raise ValueError("Duplicate effect item: " + key)
                        seen_ids.add(key)
                        state = "pending-callback-side-effects" if kind == "callback" else "pending-item-implementation"
                        item = {
                            "id": key, "family": "authored-animation-" + kind, "kind": kind,
                            "name": (clip.get("name") or "") + "/" + str(fi) + "/" + kind,
                            "baseFrameId": fid, "baseFramePresent": linked, "ownerLibrary": owner,
                            "initialState": state, "currentState": state, "terminal": False,
                            "source": {"path": str(audit / "resource-details.jsonl"), "line": line,
                                       "evidence": detail["evidence"], "property": "$.clips[%d].frames[%d]" % (ci, fi)},
                            "authoredFrame": {k: v for k, v in frame.items()
                                              if k.startswith("event") or k == "triggerEvent"},
                            "nativePredicate": execution_paths[0]["predicate"] if execution_paths else predicate,
                            "nativeCallPath": execution_paths[0] if execution_paths else None,
                            "nativeExecutionPaths": execution_paths,
                            "consumerReview": "known entrypoints; owner mapping pending" if execution_paths else "pending",
                            "sync": {"required": True, "method": method, "decision": "proposed; owner and implementation review pending"},
                            "authority": "host observes actual execution; clients receive controlled presentation; never replay arbitrary callback",
                            "dependencies": [owner, owner + ":clip:" + str(ci), fid],
                            "regressions": [], "highRiskVariant": None, "explicitException": None,
                            "faultApplicability": {f: "pending-item-decision" for f in faults},
                            "localIndependent": {"proposed": False, "reason": None, "userConfirmed": False},
                        }
                        pending.append(item)
                        kinds[kind] += 1
                        states[state] += 1
                        if len(pending) == 500:
                            flush()
        flush()
    finally:
        db.close()
    if seen_libraries != set(libraries):
        raise ValueError("Animation libraries missing parsed details.")
    if frozen != [identity(p) for p in source_paths]:
        raise ValueError("Frozen slice input drift.")
    index = {
        "schema": 2, "created": datetime.now().astimezone().isoformat(), "command": sys.argv, "exit": 0,
        "scope": "Authored animation effect refinement only; not a separate Goal or the full semantic denominator.",
        "baseInventory": frozen[0], "baseRecords": base_data["records"], "inputs": frozen,
        "nativeInputsVerified": len(native), "libraries": len(libraries), "allFrames": all_frames,
        "authoredFrames": authored_frames, "triggerFrames": trigger_frames,
        "missingBaseFrames": missing_base, "distinctAudioStrings": len(distinct_audio),
        "records": sum(kinds.values()), "terminal": 0, "byKind": dict(kinds), "states": dict(states),
        "chunks": chunks, "scopeComplete": False, "nativeExecution": False,
        "note": "Facet items refine base records and must not be added to the base denominator as disjoint mechanisms.",
    }
    write_json(out / "index.json", index)
    print(canonical({"index": str(out / "index.json"), "records": index["records"], "terminal": 0,
                     "byKind": dict(kinds), "libraries": len(libraries), "allFrames": all_frames,
                     "missingBaseFrames": missing_base}))
    return index


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for flag in ("project", "run", "audit", "base", "out"):
        parser.add_argument("--" + flag, type=Path, required=True)
    args = parser.parse_args()
    build(args.project, args.run, args.audit, args.base, args.out)
