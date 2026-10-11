"""Independently bind the recovery nonce increment to exact compiled product paths."""
import argparse
import copy
import os
from pathlib import Path
import re
import shutil

import test_player_shot_lease_review as base
import test_recovery_commit_review as recovery

PROJECT = base.PROJECT
RECONNECT = "EtgMultiplayerReconnect.cs"
CONTINUATION = "EtgMultiplayerHostContinuation.cs"
PRODUCT = (RECONNECT, CONTINUATION, "EtgMultiplayerVitals.cs", "EtgMultiplayerProtocol.cs",
           "EtgMultiplayerMeterWire.cs", "EtgMultiplayerReliableStream.cs",
           "EtgMultiplayerMod.cs", "EtgMultiplayerIdentity.cs")
SUPPORT = ("RecoveryHandshakeTests.cs", "test_recovery_handshake.ps1")
GENERATED = "HandshakeProductMembers.cs"
VERIFIER = PROJECT / "tests/verify_recovery_handshake_spans.ps1"
COMPILER = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
RETIREMENTS = (
    "instance session runtime wire run participant binding host connection transport-object "
    "transport-generation transport-binding transport-participant transport-handle transport-slot "
    "transport-pending identity-object identity-generation identity-binding identity-handle identity-slot "
    "admission manager player inventory consumables health dungeon data descriptor foyer native-loading "
    "loading followed-floor life journal receipt restore-active applied checkpoint checkpoint-id "
    "checkpoint-epoch checkpoint-layout checkpoint-transfer checkpoint-prepared"
).split()
CASES = [
    "nonce-wire-layout", "nonce-retry-stable",
    "nonce-client-empty-run-id-journal", "nonce-client-empty-run-id-checkpoint",
    "nonce-current-journal", "nonce-tick-journal",
    "nonce-current-checkpoint", "nonce-tick-checkpoint", "nonce-unsolicited", "nonce-reset-same-player",
    "nonce-reconnect-same-handles", "nonce-context-rotation", "nonce-empty-vitals-control",
    "nonce-wrong-nonce", "nonce-empty-nonce",
] + ["nonce-invalid-header-" + str(i) for i in (0, 4, 5, 6, 7, 8, 12, 16)]
CASES += ["nonce-invalid-length-" + str(i) for i in (0, 31, 107, 108, 123, 125)]
CASES += ["nonce-null-packet", "nonce-wrong-source", "nonce-invalid-source"]
CASES += ["nonce-retire-" + item for item in RETIREMENTS]
CASES += ["nonce-host-echo"] + ["nonce-host-reject-" + item for item in ("slot", "nonce", "transport", "process", "unknown")]
SUMMARY = "RECOVERY-HANDSHAKE checks=83 failures={} native=fixture unity=0 admission=fixture journal=boundary lifecycle=boundary"


def sized_identity(path):
    return {"path": str(path), "sha256": base.digest(path), "size": path.stat().st_size}


def read_run(directory, source, has_nonce, failure, *, result=None, manifest=None, lines=None):
    result = base.load(directory / "result.json") if result is None else result
    manifest = base.load(directory / "inputs.json") if manifest is None else manifest
    inputs = directory / "inputs"
    names = PRODUCT + SUPPORT + ("extract_product_members.ps1",)
    base.require(len(manifest) == len(names)
                 and [Path(row["snapshot"]["path"]).name for row in manifest] == list(names),
                 "Exact frozen handshake input set")
    for row, name in zip(manifest, names):
        root = PROJECT / "tests" if name in SUPPORT else (
            PROJECT / "tools" if name == "extract_product_members.ps1" else source)
        base.require(row["original"] == sized_identity(root / name)
                     and row["snapshot"] == sized_identity(inputs / name)
                     and row["original"]["sha256"] == row["snapshot"]["sha256"],
                     "Original and frozen identity: " + name)
    base.require(result["status"] == ("COUNTEREXAMPLES" if failure else "PASS_OFFLINE_NOT_NATIVE")
                 and result["compileExit"] == 0 and result["testExit"] == int(failure)
                 and result["hasNonce"] is has_nonce and result["nativeUnityExecution"] is False
                 and result["nativeExecution"] == "fixture" and result["admissionExecution"] == "fixture"
                 and result["journalExecution"] == "boundary" and result["lifecycleExecution"] == "boundary",
                 "Execution status and explicit fixture boundaries")
    compiled = (GENERATED, "EtgMultiplayerProtocol.cs", "EtgMultiplayerMeterWire.cs",
                "EtgMultiplayerReliableStream.cs", "RecoveryHandshakeTests.cs")
    executable = directory / "RecoveryHandshakeTests.exe"
    command = [str(COMPILER), "/nologo", "/utf8output", "/langversion:5", "/out:" + str(executable)]
    command += [str(inputs / name) for name in compiled]
    if has_nonce:
        command += ["/define:RECOVERY_NONCE"]
    base.require(result["compileCommand"] == command and result["compiler"] == sized_identity(COMPILER)
                 and result["compiledInputs"] == [sized_identity(inputs / name) for name in compiled],
                 "Exact compiler, arguments and compiled inputs")
    base.require(result["testCommand"] == [str(executable)]
                 and result["executable"] == sized_identity(executable)
                 and result["compileLog"] == sized_identity(directory / "compile.log")
                 and result["testLog"] == sized_identity(directory / "tests.log"), "Exact execution outputs")
    protocol = (inputs / "EtgMultiplayerProtocol.cs").read_text(encoding="utf-8-sig")
    base.require(re.findall(r"public const byte Revision = (\d+);", protocol) == [
        "131" if has_nonce else "130"], "Exact wire revision")
    lines = (directory / "tests.log").read_text(encoding="utf-8-sig").splitlines() if lines is None else lines
    cases = [line.split(" ", 2)[:2] for line in lines if line.startswith(("PASS ", "FAIL "))]
    failures = [name for status, name in cases if status == "FAIL"]
    base.require(len(CASES) == 83 and [name for _, name in cases] == CASES,
                 "Complete ordered handshake counterexample set")
    base.require(result["checks"] == 83 and result["failures"] == len(failures)
                 and bool(failures) is failure
                 and [line for line in lines if line.startswith("RECOVERY-HANDSHAKE ")] == [
                     SUMMARY.format(len(failures))], "Exact handshake summary")
    return {"result": base.identity(directory / "result.json"), "manifest": base.identity(directory / "inputs.json"),
            "log": base.identity(directory / "tests.log"), "compiler": result["compiler"],
            "executable": result["executable"], "compiledInputs": result["compiledInputs"], "checks": 83,
            "failures": failures, "inputs": {name: base.digest(inputs / name) for name in names}}


def verify_spans(directory, out, label, has_nonce):
    target = out / (label + "-spans.json")
    receipt = base.shell(VERIFIER, ["-Run", directory, "-Out", target], out / (label + "-spans.log"))
    spans = base.load(target)
    base.require(spans["status"] == "PASS_EXACT_SOURCE_PROJECTION_NOT_NATIVE"
                 and spans["contractVersion"] == 1 and spans["memberCount"] == (25 if has_nonce else 18)
                 and spans["memberCount"] == len(spans["members"])
                 and spans["verifier"] == base.identity(VERIFIER)
                 and spans["manifest"] == base.identity(directory / "inputs" / (GENERATED + ".identity.json"))
                 and spans["generated"] == base.identity(directory / "inputs" / GENERATED), "Exact Roslyn projection")
    return {"result": base.identity(target), "receipt": receipt, "members": spans["members"]}


def evidence_counterexamples(directory):
    original = base.load(directory / "result.json")
    original_manifest = base.load(directory / "inputs.json")
    original_lines = (directory / "tests.log").read_text(encoding="utf-8-sig").splitlines()
    mutations = (
        ("native", lambda data, rows, lines: data.update(nativeUnityExecution=True)),
        ("native-boundary", lambda data, rows, lines: data.update(nativeExecution="product")),
        ("admission-boundary", lambda data, rows, lines: data.update(admissionExecution="product")),
        ("journal-boundary", lambda data, rows, lines: data.update(journalExecution="product")),
        ("lifecycle-boundary", lambda data, rows, lines: data.update(lifecycleExecution="product")),
        ("status", lambda data, rows, lines: data.update(status="COUNTEREXAMPLES")),
        ("compiler", lambda data, rows, lines: data["compiler"].update(sha256="0" * 64)),
        ("compiler-argument", lambda data, rows, lines: data["compileCommand"].append("/unsafe")),
        ("compiled-input", lambda data, rows, lines: data["compiledInputs"].pop()),
        ("input-omission", lambda data, rows, lines: rows.pop()),
        ("input-duplicate", lambda data, rows, lines: rows.append(copy.deepcopy(rows[0]))),
        ("input-hash", lambda data, rows, lines: rows[0]["snapshot"].update(sha256="0" * 64)),
        ("input-path", lambda data, rows, lines: rows[0]["original"].update(path="C:\\wrong.cs")),
        ("output-hash", lambda data, rows, lines: data["executable"].update(sha256="0" * 64)),
        ("test-command", lambda data, rows, lines: data["testCommand"].append("--skip")),
        ("log-hash", lambda data, rows, lines: data["testLog"].update(sha256="0" * 64)),
        ("case-omission", lambda data, rows, lines: lines.pop(0)),
        ("case-duplicate", lambda data, rows, lines: lines.insert(0, lines[0])),
        ("summary-duplicate", lambda data, rows, lines: lines.append(lines[-1])),
        ("count", lambda data, rows, lines: data.update(checks=1)),
    )
    rejected = []
    for name, mutate in mutations:
        data, rows, lines = copy.deepcopy(original), copy.deepcopy(original_manifest), list(original_lines)
        mutate(data, rows, lines)
        try:
            read_run(directory, PROJECT / "src", True, False, result=data, manifest=rows, lines=lines)
        except (ValueError, KeyError, OSError) as error:
            rejected.append({"name": name, "error": str(error)})
        else:
            raise ValueError("Evidence corruption accepted: " + name)
    return rejected


def edit(member, old, new="", count=1, file=RECONNECT):
    return (file, member, old, new, count)


CURRENT = "ClientRecoveryHandshakeCurrent"
OWNER = "RecoveryHandshakeOwnerReady"
HANDLER = "HandleRecoveryHandshake"
MUTANTS = [
    ("nonce-match", "nonce-wrong-nonce", [edit("ClientRecoveryHandshakeMatches",
        "ReadParticipantId(packet, RecoveryHandshakeNonceOffset) == clientRecoveryHandshake.nonce", "true")]),
    ("nonce-source", "nonce-wrong-source", [edit("ClientRecoveryHandshakeMatches", "source.Equals(manualPeer) && ")]),
    ("nonce-echo", "nonce-host-echo", [edit(HANDLER,
        "Array.Copy(packet, RecoveryHandshakeNonceOffset, ack, RecoveryHandshakeNonceOffset, 16);",
        "Array.Copy(Guid.NewGuid().ToByteArray(), 0, ack, RecoveryHandshakeNonceOffset, 16);")]),
    ("nonce-empty", "nonce-host-reject-nonce", [edit(HANDLER,
        "|| ReadParticipantId(packet, RecoveryHandshakeNonceOffset) == Guid.Empty")]),
    ("nonce-retry", "nonce-retry-stable", [edit("SendClientRecoveryHandshake",
        "clientRecoveryHandshake.nonce.ToByteArray()", "Guid.NewGuid().ToByteArray()")]),
    ("reset", "nonce-reset-same-player", [edit("ResetClientHostContinuation",
        "clientRecoveryHandshake = null;", file=CONTINUATION)]),
    ("reconnect", "nonce-reconnect-same-handles", [edit("ResetCurrentClientForReconnect",
        "clientRecoveryHandshake = null;")]),
    ("host-slot", "nonce-host-reject-slot", [edit(HANDLER, "|| packet[5] != peer.assignedSlot")]),
    ("host-transport", "nonce-host-reject-transport", [edit(HANDLER, "|| peer.transportRecoveryPending")]),
    ("host-identity", "nonce-retire-host", [
        edit(CURRENT, "|| ParticipantForSlot(0) != pending.host"),
        edit(CURRENT, "&& current.participantId == pending.host")]),
]
for name, old in (
    ("instance", "Instance != this || "), ("runtime", "!recoveryRuntimeEnabled || "),
    ("restore-active", "clientJournalRestoreActive || "), ("followed-floor", "|| lastFollowedFloor != myFloor"),
    ("foyer", "manager.IsFoyer || "), ("native-loading", "manager.IsLoadingLevel || "),
    ("loading", "clientLoadingFloor != null || "), ("receipt", "&& ClientJournalRestoreCommitted(pendingClientJournal)"),
    ("checkpoint-prepared", "&& clientHostResumePrepared"),
):
    MUTANTS.append((name, "nonce-retire-" + name, [edit(OWNER, old)]))
for name, old in (
    ("wire", "wireSessionId != pending.wire || "), ("run", "runId != pending.run || "),
    ("participant", "|| participantId != pending.participant"), ("binding", "|| localOriginBinding != pending.binding"),
    ("manager", "|| !ReferenceEquals(GameManager.Instance, pending.manager)"),
    ("player", "|| !ReferenceEquals(GameManager.Instance.PrimaryPlayer, pending.player)"),
    ("inventory", "|| !ReferenceEquals(pending.player.inventory, pending.inventory)"),
    ("consumables", "|| !ReferenceEquals(pending.player.carriedConsumables, pending.consumables)"),
    ("health", "|| !ReferenceEquals(pending.player.healthHaver, pending.health)"),
    ("dungeon", "|| !ReferenceEquals(GameManager.Instance.Dungeon, pending.dungeon)"),
    ("data", "|| !ReferenceEquals(GameManager.Instance.Dungeon.data, pending.data)"),
    ("descriptor", "|| !ReferenceEquals(currentFloorDescriptor, pending.descriptor)"),
    ("journal", "|| !ReferenceEquals(pendingClientJournal, pending.journal)"),
    ("checkpoint", "|| !ReferenceEquals(clientHostCheckpoint, pending.checkpoint)"),
    ("checkpoint-transfer", "|| clientHostTransfer != pending.transfer"),
    ("checkpoint-epoch", "|| pending.checkpoint.epoch != pending.checkpointEpoch"),
    ("checkpoint-layout", "|| pending.checkpoint.layout != pending.checkpointLayout"),
    ("transport-object", "&& ReferenceEquals(current, pending.transport)"),
    ("transport-generation", "&& current.connectionGeneration == pending.transportGeneration"),
    ("transport-binding", "&& current.originBinding == pending.transportBinding"),
    ("transport-participant", "&& current.participantId == pending.transportParticipant"),
    ("transport-pending", "&& !current.transportRecoveryPending"),
    ("identity-object", "&& ReferenceEquals(current, pending.identity)"),
    ("identity-generation", "&& current.connectionGeneration == pending.identityGeneration"),
    ("identity-binding", "&& current.originBinding == pending.identityBinding"),
    ("admission", "&& RemoteIdentityAdmitted(0, pending.identityBinding, current)"),
):
    edits = [edit(CURRENT, old)]
    if name == "identity-binding":
        edits.append(edit(CURRENT, "RemoteIdentityAdmitted(0, pending.identityBinding, current)",
                          "RemoteIdentityAdmitted(0, current.originBinding, current)"))
    MUTANTS.append((name, "nonce-retire-" + name, edits))
MUTANTS += [
    ("checkpoint-id", "nonce-retire-checkpoint-id", [edit(CURRENT,
        "pending.checkpoint.id != pending.checkpointId", "false")]),
    ("peer-handles", "nonce-retire-transport-handle", [edit(CURRENT,
        "&& current.handle.Equals(pending.connection)", count=2)]),
    ("peer-slots", "nonce-retire-identity-slot", [edit(CURRENT, "&& current.assignedSlot == 0", count=2)]),
]


def mutated_source(source, target, spans, edits, *, names=PRODUCT):
    target.mkdir()
    for name in names:
        shutil.copy2(source / name, target / name)
    by_member = {}
    for file, member, old, new, count in edits:
        by_member.setdefault((file, member), []).append((old, new, count))
    replacements = {}
    for (file, member), changes in by_member.items():
        selected = [row for row in spans if Path(row["source"]).name == file and row["member"] == member]
        base.require(len(selected) == 1, "Mutation targets one complete Roslyn member")
        row = selected[0]
        text = (source / file).read_bytes().decode("utf-8-sig").encode("utf-16-le")
        start, end = row["start"] * 2, (row["start"] + row["length"]) * 2
        fragment = text[start:end].decode("utf-16-le")
        for old, new, count in changes:
            base.require(fragment.count(old) == count, "Exact mutation occurrence: " + member + " " + old)
            fragment = fragment.replace(old, new)
        replacements.setdefault(file, []).append((start, end, fragment.encode("utf-16-le")))
    for file, changes in replacements.items():
        raw = (source / file).read_bytes()
        text = raw.decode("utf-8-sig").encode("utf-16-le")
        for start, end, replacement in sorted(changes, reverse=True):
            text = text[:start] + replacement + text[end:]
        output = text.decode("utf-16-le").encode("utf-8")
        (target / file).write_bytes((b"\xef\xbb\xbf" if raw.startswith(b"\xef\xbb\xbf") else b"") + output)


def main():
    parser = argparse.ArgumentParser()
    for argument in ("before", "after", "source-before", "build", "equipment", "post", "out"):
        parser.add_argument("--" + argument, type=lambda value: Path(value).resolve(), required=True)
    args = parser.parse_args()
    out = args.out.resolve()
    longest = out / "hn-m00-20000101-000000-000/inputs/HandshakeProductMembers.cs.identity.json"
    base.require(len(str(longest).encode("utf-16-le")) // 2 < 260, "Legacy Windows path limit exceeded")
    base.require(not out.exists(), "Refusing to overwrite review evidence")
    out.mkdir()
    tools = [Path(__file__), VERIFIER, Path(base.__file__), Path(recovery.__file__)]
    for path in tools:
        shutil.copy2(path, out / path.name)
    result = {"status": "INCOMPLETE", "nativeUnityExecution": False, "mutations": [], "mutationFailures": [],
              "tools": [base.identity(path) for path in tools],
              "boundary": "projected product handshake/vitals; fixture native, admission, journal receipt and lifecycle"}
    try:
        result["before"] = read_run(args.before, args.source_before, False, True)
        result["after"] = read_run(args.after, PROJECT / "src", True, False)
        base.require(len(result["before"]["failures"]) == 69, "Matched pre-change counterexamples")
        before_spans = verify_spans(args.before, out, "before", False)
        after_spans = verify_spans(args.after, out, "after", True)
        result["sourceProjection"] = {"before": before_spans, "after": after_spans}
        result["evidenceCounterexamples"] = evidence_counterexamples(args.after)
        result["equipment"] = recovery.read_run(args.equipment, "equipment", PROJECT / "src",
                                                 False, True, post=False, revision=131)
        result["post"] = recovery.read_run(args.post, "post", PROJECT / "src", False, True, revision=131)
        result["wholeBuild"] = base.verify_whole_build(
            args.build, args.source_before, result["after"], out, expected_count=286, baseline_count=286,
            added=None, changed={RECONNECT, CONTINUATION, "EtgMultiplayerProtocol.cs"}, tested=PRODUCT)
        for index, (name, expected, edits) in enumerate(MUTANTS):
            label = "m%02d" % index
            source = out / (label + "s")
            try:
                mutated_source(PROJECT / "src", source, after_spans["members"], edits)
                receipt = base.shell(PROJECT / "tests" / SUPPORT[1],
                                     ["-SourceDirectory", source, "-OutputRoot", out, "-Label", label],
                                     out / (label + ".log"), expected=1)
                runs = list(out.glob("hn-" + label + "-*"))
                base.require(len(runs) == 1, "One exact mutation run")
                probe = read_run(runs[0], source, True, True)
                base.require(expected in probe["failures"], "Intended mutation counterexample: " + expected)
                projection = verify_spans(runs[0], out, label, True)
                result["mutations"].append({"name": name, "label": label, "expected": expected,
                                             "edits": edits, "receipt": receipt, "proof": probe, "spans": projection})
                print("RECOVERY_HANDSHAKE MUTATION REJECTED " + name, flush=True)
            except Exception as error:
                result["mutationFailures"].append({"name": name, "label": label, "error": repr(error)})
                print("RECOVERY_HANDSHAKE MUTATION UNVERIFIED " + name + ": " + str(error), flush=True)
        base.require(not result["mutationFailures"], "Incomplete compiled mutation verification")
        base.require(len(result["mutations"]) == len(MUTANTS), "All declared mutants rejected")
        for path in tools:
            base.require(base.digest(path) == base.digest(out / path.name), "Verifier changed during review")
        read_run(args.after, PROJECT / "src", True, False)
        result["status"] = "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
    except Exception as error:
        result["error"] = repr(error)
        raise
    finally:
        base.write_json(out / "result.json", result)
    print("RECOVERY_HANDSHAKE_REVIEW PASS checks=83 mutants=%d nativeUnityExecution=false" % len(MUTANTS))


if __name__ == "__main__":
    main()
