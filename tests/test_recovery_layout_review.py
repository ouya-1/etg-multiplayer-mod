"""Bind connection-owned layout retirement to compiled source and exact counterexamples."""
import argparse
import copy
from pathlib import Path
import re
import shutil

import test_player_shot_lease_review as base
import test_recovery_client_namespace_review as namespace
import test_recovery_commit_review as post
import test_recovery_completion_review as completion
import test_recovery_handshake_review as nonce

PROJECT = base.PROJECT
SESSION = "EtgMultiplayerSession.cs"
PRODUCT = (SESSION, "EtgMultiplayerGenerationAuthority.cs", "EtgMultiplayerMod.cs",
           "EtgMultiplayerIdentity.cs", "EtgMultiplayerProtocol.cs",
           "EtgMultiplayerMeterWire.cs", "EtgMultiplayerReliableStream.cs")
SUPPORT = ("RecoveryLayoutReceiptTests.cs", "test_recovery_layout_receipt.ps1")
GENERATED = "LayoutProductMembers.cs"
VERIFIER = PROJECT / "tests/verify_recovery_layout_spans.ps1"
CASES = (
    "discard-null clear-loaded-floor clear-layout-floor clear-layout-hash clear-layout-judgement "
    "clear-generation-cursor clear-transport-pending retire-origin clear-blank-ledger "
    "clear-environment-ledger clear-environment-inflight retire-exact-transaction-namespace "
    "retire-death-and-pose abandon-exact-baseline discard-existing-queues retain-participant-process-seat "
    "retain-authoritative-world other-peer-untouched discard-idempotent optional-baseline "
    "unbound-origin-no-stream-drop client-discards-hit-queue offline-retains-existing-hit-policy "
    "same-process-reattach-resends new-process-reattach-resends legacy-reattach-resends "
    "current-receipt-suppresses-send resend-current-wire-packet resend-budget-bounded "
    "resend-tail-without-wrap-burst resend-repair-cooldown resend-repairs-packet-loss "
    "new-current-receipt-stops-resend send-failure-retains-zero-cursor transport-acceptance-advances-cursor "
    "expired-connection-cannot-send old-epoch-cannot-send old-floor-cannot-send inactive-session-cannot-send "
    "nonhost-cannot-send client-cannot-send"
).split()
BEFORE_FAILURES = [CASES[i] for i in (1, 2, 3, 4, 5, 18, 23, 24, 25, 27, 28, 29, 30, 31, 32, 33, 34)]
SUMMARY = "RECOVERY-LAYOUT checks=41 failures={} native=0 admission=fixture transport=fixture cleanup=product scheduler=product"


def read_run(directory, source, failure, *, result=None, manifest=None, lines=None):
    result = base.load(directory / "result.json") if result is None else result
    manifest = base.load(directory / "inputs.json") if manifest is None else manifest
    inputs = directory / "inputs"
    names = PRODUCT + SUPPORT + ("extract_product_members.ps1",)
    base.require(len(manifest) == len(names) and
                 [Path(row["snapshot"]["path"]).name for row in manifest] == list(names),
                 "Exact frozen layout input set")
    for row, name in zip(manifest, names):
        root = PROJECT / "tests" if name in SUPPORT else (
            PROJECT / "tools" if name == "extract_product_members.ps1" else source)
        base.require(row["original"] == nonce.sized_identity(root / name) and
                     row["snapshot"] == nonce.sized_identity(inputs / name) and
                     row["original"]["sha256"] == row["snapshot"]["sha256"],
                     "Original and frozen layout identity: " + name)
    base.require(result["status"] == ("COUNTEREXAMPLES" if failure else "PASS_OFFLINE_NOT_NATIVE") and
                 result["compileExit"] == 0 and result["testExit"] == int(failure) and
                 result["nativeUnityExecution"] is False and result["admissionExecution"] == "fixture" and
                 result["transportExecution"] == "fixture" and result["cleanupExecution"] == "projected-product" and
                 result["schedulerExecution"] == "projected-product", "Layout execution and explicit boundaries")
    compiled = (GENERATED, "EtgMultiplayerProtocol.cs", "EtgMultiplayerMeterWire.cs",
                "EtgMultiplayerReliableStream.cs", "RecoveryLayoutReceiptTests.cs")
    exe = directory / "RecoveryLayoutReceiptTests.exe"
    command = [str(nonce.COMPILER), "/nologo", "/utf8output", "/langversion:5", "/out:" + str(exe)]
    command += [str(inputs / name) for name in compiled]
    base.require(result["compileCommand"] == command and result["compiler"] == nonce.sized_identity(nonce.COMPILER) and
                 result["compiledInputs"] == [nonce.sized_identity(inputs / name) for name in compiled],
                 "Exact layout compiler, command and compiled input identities")
    base.require(result["testCommand"] == [str(exe)] and result["executable"] == nonce.sized_identity(exe) and
                 result["compileLog"] == nonce.sized_identity(directory / "compile.log") and
                 result["testLog"] == nonce.sized_identity(directory / "tests.log"), "Exact layout execution outputs")
    protocol = (inputs / "EtgMultiplayerProtocol.cs").read_text(encoding="utf-8-sig")
    base.require(re.findall(r"public const byte Revision = (\d+);", protocol) == ["131"], "Layout wire revision")
    lines = (directory / "tests.log").read_text(encoding="utf-8-sig").splitlines() if lines is None else lines
    cases = [line.split(" ", 2)[:2] for line in lines if line.startswith(("PASS ", "FAIL "))]
    failures = [name for status, name in cases if status == "FAIL"]
    base.require(len(CASES) == 41 and [name for _, name in cases] == CASES and result["checks"] == 41 and
                 result["failures"] == len(failures) and bool(failures) is failure and
                 [line for line in lines if line.startswith("RECOVERY-LAYOUT ")] == [SUMMARY.format(len(failures))],
                 "Complete ordered layout cases and unique exact summary")
    return {"result": base.identity(directory / "result.json"), "manifest": base.identity(directory / "inputs.json"),
            "log": base.identity(directory / "tests.log"), "executable": result["executable"], "checks": 41,
            "failures": failures, "inputs": {name: base.digest(inputs / name) for name in names}}


def verify_spans(directory, out, label, manifest=None, rejected=False):
    target = out / (label + "-spans.json")
    args = ["-Run", directory, "-Out", target]
    if manifest is not None:
        args += ["-Manifest", manifest]
    receipt = base.shell(VERIFIER, args, out / (label + "-spans.log"), expected=int(rejected))
    if rejected:
        base.require(not target.exists(), "Rejected span corruption cannot publish successful projection")
        return receipt
    data = base.load(target)
    base.require(data["status"] == "PASS_EXACT_SOURCE_PROJECTION_NOT_NATIVE" and data["contractVersion"] == 1 and
                 data["memberCount"] == len(data["members"]) == 13 and data["verifier"] == base.identity(VERIFIER) and
                 data["manifest"] == base.identity(directory / "inputs" / (GENERATED + ".identity.json")) and
                 data["generated"] == base.identity(directory / "inputs" / GENERATED), "Complete Roslyn layout projection")
    return {"result": base.identity(target), "receipt": receipt, "members": data["members"]}


def verify_corruptions(directory, out):
    original = base.load(directory / "result.json")
    manifest = base.load(directory / "inputs.json")
    lines = (directory / "tests.log").read_text(encoding="utf-8-sig").splitlines()
    changes = (
        ("native", lambda d, m, l: d.update(nativeUnityExecution=True)),
        ("admission", lambda d, m, l: d.update(admissionExecution="product")),
        ("transport", lambda d, m, l: d.update(transportExecution="product")),
        ("cleanup", lambda d, m, l: d.update(cleanupExecution="fixture")),
        ("scheduler", lambda d, m, l: d.update(schedulerExecution="fixture")),
        ("status", lambda d, m, l: d.update(status="COUNTEREXAMPLES")),
        ("compiler", lambda d, m, l: d["compiler"].update(sha256="0" * 64)),
        ("arguments", lambda d, m, l: d["compileCommand"].append("/unsafe")),
        ("compiled-input", lambda d, m, l: d["compiledInputs"].pop()),
        ("source-omission", lambda d, m, l: m.pop()),
        ("source-duplicate", lambda d, m, l: m.append(copy.deepcopy(m[0]))),
        ("source-hash", lambda d, m, l: m[0]["snapshot"].update(sha256="0" * 64)),
        ("executable", lambda d, m, l: d["executable"].update(sha256="0" * 64)),
        ("command", lambda d, m, l: d["testCommand"].append("--skip")),
        ("case-omission", lambda d, m, l: l.pop(0)),
        ("case-duplicate", lambda d, m, l: l.insert(0, l[0])),
        ("summary", lambda d, m, l: l.append(l[-1])),
        ("count", lambda d, m, l: d.update(checks=1)),
    )
    rejected = []
    for name, mutate in changes:
        d, m, l = copy.deepcopy(original), copy.deepcopy(manifest), list(lines)
        mutate(d, m, l)
        try:
            read_run(directory, PROJECT / "src", False, result=d, manifest=m, lines=l)
        except (ValueError, KeyError, OSError) as error:
            rejected.append({"name": name, "error": str(error)})
        else:
            raise ValueError("Layout evidence corruption accepted: " + name)
    spans = base.load(directory / "inputs" / (GENERATED + ".identity.json"))
    span_results = []
    for index, mutate in enumerate((
        lambda d: d["members"].pop(),
        lambda d: d["members"].append(copy.deepcopy(d["members"][0])),
        lambda d: d["members"][0].update(start=d["members"][0]["start"] + 1),
        lambda d: d["members"][0].update(sha256="0" * 64),
    )):
        corrupted = copy.deepcopy(spans)
        mutate(corrupted)
        path = out / ("c%02d.json" % index)
        base.write_json(path, corrupted)
        span_results.append(verify_spans(directory, out, "c%02d" % index, path, True))
    return {"evidence": rejected, "spans": span_results}


FIELDS = (
    ("loadedFloor", "0", "clear-loaded-floor"), ("layoutFloor", "0", "clear-layout-floor"),
    ("layoutHash", "0", "clear-layout-hash"), ("layoutJudgedFloor", "0", "clear-layout-judgement"),
    ("genAuthoritySend", "null", "clear-generation-cursor"),
)


def edit(old, new=""):
    return SESSION, "DiscardConnectionWork", old, new, 1


MUTANTS = [(field, case, [edit("connection.%s = %s;" % (field, value))]) for field, value, case in FIELDS]
MUTANTS += [
    ("all-receipts", "new-process-reattach-resends",
     [edit("connection.%s = %s;" % (field, value)) for field, value, _ in FIELDS]),
    ("other-peer", "other-peer-untouched", [edit("connection.layoutHash = 0;",
        "foreach (Peer other in peers.Values) other.layoutHash = 0;")]),
    ("participant", "retain-participant-process-seat", [edit("connection.loadedFloor = 0;",
        "connection.loadedFloor = 0; connection.participantId = Guid.Empty;")]),
    ("origin", "retire-origin", [edit("ReleasePeerOrigin(connection);")]),
]


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "after", "source-before", "build", "completion", "out"):
        parser.add_argument("--" + name, type=lambda value: Path(value).resolve(), required=True)
    args = parser.parse_args()
    out = args.out
    layouts = [post.mutant_layout(out, index) for index in range(len(MUTANTS))]
    base.require(not out.exists(), "Refusing to overwrite layout review evidence")
    out.mkdir()
    tools = [Path(__file__).resolve(), Path(base.__file__), Path(namespace.__file__),
             Path(post.__file__), Path(completion.__file__), Path(nonce.__file__), VERIFIER]
    for tool in tools:
        shutil.copy2(tool, out / tool.name)
    result = {"status": "INCOMPLETE", "nativeUnityExecution": False, "protocol": 131,
              "scope": "retire only connection-owned layout readiness and generation sender",
              "tools": [base.identity(tool) for tool in tools], "mutations": [], "mutationFailures": [],
              "pathContract": {"limitExclusive": 260, "units": max(row["longestPathUnits"] for row in layouts)}}
    try:
        result["baseline"] = namespace.verify_baseline(args.source_before)
        result["before"] = read_run(args.before, args.source_before, True)
        base.require(result["before"]["failures"] == BEFORE_FAILURES, "Exact baseline layout counterexamples")
        result["after"] = read_run(args.after, PROJECT / "src", False)
        result["beforeSpans"] = verify_spans(args.before, out, "before")
        result["afterSpans"] = verify_spans(args.after, out, "after")
        result["corruptions"] = verify_corruptions(args.after, out)
        result["completion"] = completion.read_run(args.completion, PROJECT / "src", True, False)
        result["wholeBuild"] = base.verify_whole_build(
            args.build, args.source_before, result["after"], out, expected_count=287, baseline_count=287,
            added=None, changed={SESSION}, tested=PRODUCT)
        for layout, (name, expected, edits) in zip(layouts, MUTANTS):
            label, source = layout["label"], layout["source"]
            try:
                nonce.mutated_source(PROJECT / "src", source, result["afterSpans"]["members"], edits, names=PRODUCT)
                receipt = base.shell(PROJECT / "tests/test_recovery_layout_receipt.ps1",
                    ["-SourceDirectory", source, "-OutputRoot", out, "-Label", label], out / (label + ".log"), expected=1)
                runs = list(out.glob("lr-" + label + "-*"))
                base.require(len(runs) == 1, "One exact layout mutation run")
                proof = read_run(runs[0], source, True)
                base.require(expected in proof["failures"], "Intended layout counterexample: " + name)
                spans = verify_spans(runs[0], out, label)
                result["mutations"].append({"name": name, "label": label, "expected": expected, "edits": edits,
                                             "receipt": receipt, "proof": proof, "spans": spans})
                print("RECOVERY_LAYOUT MUTATION REJECTED " + name, flush=True)
            except Exception as error:
                result["mutationFailures"].append({"name": name, "label": label, "error": repr(error)})
                print("RECOVERY_LAYOUT MUTATION UNVERIFIED " + name + ": " + str(error), flush=True)
        base.require(not result["mutationFailures"] and len(result["mutations"]) == len(MUTANTS),
                     "All declared layout mutants compile and fail their intended cases")
        for tool in tools:
            base.require(base.digest(tool) == base.digest(out / tool.name), "Layout verifier changed during review")
        read_run(args.after, PROJECT / "src", False)
        result["status"] = "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
    except Exception as error:
        result["error"] = repr(error)
        raise
    finally:
        base.write_json(out / "result.json", result)
    print("RECOVERY_LAYOUT_REVIEW PASS checks=41 controls=237 mutants=%d nativeUnityExecution=false" % len(MUTANTS))


if __name__ == "__main__":
    main()
