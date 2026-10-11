"""Verify matched product executions and bounded source review, not native acceptance."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools/sync_audit"))
from review import GOOP_ALLOCATION_SHAPES, anchor, goop_allocation_state


def identity(path):
    path = Path(path).resolve()
    return dict(path=str(path), sha256=hashlib.sha256(path.read_bytes()).hexdigest().upper())


def verify(entry):
    assert identity(entry["path"])["sha256"] == entry["sha256"], entry["path"]


def execution(path, failures):
    data = json.loads((path / "result.json").read_text(encoding="utf-8-sig"))
    assert data["compileExit"] == 0 and data["testExit"] == (1 if failures else 0)
    assert data["nativeRuntime"] is False
    for entry in data["sources"] + data["references"] + [
            data["compiler"], data["runner"], data["response"], data["log"], data["artifact"], data["testLog"]]:
        verify(entry)
    extraction = json.loads((path / "GoopDefinitionProductMembers.cs.identity.json").read_text(encoding="utf-8-sig"))
    for entry in extraction["members"]:
        verify(dict(path=entry["source"], sha256=entry["sha256"]))
    log = Path(data["testLog"]["path"]).read_text(encoding="utf-8-sig")
    cases = re.findall(r"^(PASS|FAIL) (.+)$", log, re.MULTILINE)
    assert len(cases) == 47 and sum(state == "FAIL" for state, _ in cases) == failures
    assert "SUMMARY checks=47 failures=%d nativeUnityExecution=false" % failures in log
    assert all(name.startswith("bounded-allocation-") for state, name in cases if state == "FAIL")
    vectors = dict(re.findall(r"^FINGERPRINT ([^=]+)=(.+)$", log, re.MULTILINE))
    metrics = {name: dict(calls=int(calls), bytes=int(size), elapsedTicks=int(ticks), frequency=int(frequency))
               for name, calls, size, ticks, frequency in re.findall(
                   r"^ALLOCATION name=(\S+) calls=(\d+) bytes=(\d+) elapsedTicks=(\d+) frequency=(\d+)$",
                   log, re.MULTILINE)}
    assert len(vectors) == 11 and len(metrics) == 8
    return data, vectors, metrics


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "current", "before-run", "after-run", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    before_path, current_path = args.before / "EtgMultiplayerGoop.cs", args.current / "EtgMultiplayerGoop.cs"
    old, source = (path.read_text(encoding="utf-8-sig") for path in (before_path, current_path))
    assert goop_allocation_state(old)["state"] == "original_allocation_shape"
    assert goop_allocation_state(source)["state"] == "candidate_handled"
    assert goop_allocation_state("")["state"] == "unrecognized"
    mutations = []
    baseline = {str(current_path.resolve()): identity(current_path)["sha256"]}
    for marker in GOOP_ALLOCATION_SHAPES:
        assert goop_allocation_state(source.replace(marker, "REMOVED"))["state"] == "unrecognized", marker
        mutations.append(dict(marker=marker, rejected=True,
            anchor=anchor(args.current.resolve().parent, baseline, args.current.name + "/" + current_path.name, marker)))
    before, old_vectors, old_metrics = execution(args.before_run, 7)
    after, vectors, metrics = execution(args.after_run, 0)
    assert vectors == old_vectors
    for name in ("EtgMultiplayerProtocol.cs", "EtgMultiplayerGoopWire.cs", "EtgMultiplayerGoopBaseline.cs"):
        assert (args.before / name).read_bytes() == (args.current / name).read_bytes(), name
    fixture = "GoopDefinitionTests.cs"
    assert next(row["sha256"] for row in before["sources"] if row["path"].endswith(fixture)) == next(
        row["sha256"] for row in after["sources"] if row["path"].endswith(fixture))
    build = json.loads(args.build.read_text(encoding="utf-8-sig"))
    assert build["compileExit"] == 0 and build["nativeRuntime"] is False
    for entry in build["sources"] + build["references"] + [build["compiler"], build["artifact"], build["log"]]:
        verify(entry)
    assert any(row["path"] == str(current_path.resolve()) for row in build["sources"])
    faults = {
        "reorder": "Pure hash is call-order independent; reordered table indices also remain rejected by the product fixture.",
        "loss": "No packets in hash calculation; missing definition keeps its table slot and later resolution retries in the fixture.",
        "conflicting-duplicate": "Same-name/different-content and conflicting table remap tests retained.",
        "wrap": "No sequence or clock in this bounded hash; float bit patterns including signed zero and distinct NaN payloads preserved.",
        "expiry": "No time-based cache introduced; mutated resolved reference must fail its old content identity.",
        "saturation": "64-node graph and 64 interactions per definition measured; 65-node graph still rejected.",
        "pool-reuse": "No retained scratch references added; mutable-reference revalidation tests retained.",
        "owner-disappearance": "Hash has no actor owner; null input allocates zero and missing native definition does not substitute another slot.",
        "floor-change": "Hash contains content, not floor state; full floor/namespace channel validation remains a separate open obligation.",
        "recovery": "Late catalog resolution and definition-table arrival after baseline parts retain repair behavior.",
    }
    report = dict(command=sys.argv, exit=0, status="PASS", scope=goop_allocation_state(source),
        before=identity(args.before_run / "result.json"), after=identity(args.after_run / "result.json"),
        build=identity(args.build), classifier=identity(Path(__file__).resolve().parents[1] / "tools/sync_audit/review.py"),
        verifier=identity(__file__), source=identity(current_path),
        checks=47, beforeFailures=7, afterFailures=0, mutations=mutations,
        unchangedContentVectors=vectors, beforeAllocation=old_metrics, afterAllocation=metrics,
        protocol=122, protocolAndDefinitionWireBytesUnchanged=True, faults=faults,
        nativeRuntime=False, remaining="Native Mono allocation/CPU probe; complete Goop rules and all individual definitions.",
        nativePlan="Freeze build/API/content and rollback point in authorized isolated copies; separate saves/config; measure host capture and client lookup counters during harmless/harmful/cyclic definition workloads, missing-catalog recovery and floor change. Compare identities and terrain effects; restore candidate on failure. Do not resume stopped research.")
    with args.out.open("x", encoding="utf-8") as stream:
        json.dump(report, stream, indent=2)
    print(json.dumps(dict(status="PASS", checks=47, mutations=len(mutations), vectors=len(vectors))))


if __name__ == "__main__":
    main()
