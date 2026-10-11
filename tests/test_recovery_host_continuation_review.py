"""Bind checkpoint native preparation and failure receipts to compiled counterexamples."""
import argparse
import copy
from pathlib import Path
import shutil

import test_player_shot_lease_review as base
import test_recovery_client_namespace_review as namespace
import test_recovery_commit_review as post
import test_recovery_handshake_review as nonce
import test_recovery_protection_review as protection

PROJECT = base.PROJECT
HOST = "EtgMultiplayerHostContinuation.cs"
PRODUCT = post.PRODUCT + (post.COMMIT,)
VERIFIER = post.SPAN_VERIFIER
RETIRE = ("player", "epoch", "participant", "checkpoint", "stopped")
CLIENT_RETIRE = (
    "wire", "run", "binding", "role", "inventory", "consumables", "health", "dungeon", "data",
    "descriptor", "loading", "floor", "host-floor", "followed-floor", "checkpoint-bytes",
    "saved-owner", "saved-slot", "transport", "transport-binding", "transport-generation",
    "identity", "identity-binding", "identity-generation", "manual-peer",
)
CASES = []
for fault in ("checkpoint-stats", "checkpoint-context", "next-level", "floor-load"):
    CASES += ["host-continuation-" + fault + "-" + suffix for suffix in (
        "observed-after-real-inventory", "failed-attempt-cannot-replay-or-release")]
CASES += ["host-continuation-native-callback-reentry-is-inert"]
CASES += ["host-continuation-retired-" + name + "-stops-native-work" for name in RETIRE]
CASES += [
    "host-continuation-success-publishes-once",
    "host-continuation-release-failure-is-protected-unpublished-and-inert",
    "host-continuation-release-callback-reentry-sees-staged-state",
]
CASES += ["host-continuation-release-retired-" + name + "-cannot-publish" for name in RETIRE]
for follows in ("False", "True"):
    CASES += ["client-checkpoint-" + follows + "-" + fault + "-cannot-replay"
              for fault in ("checkpoint-stats", "checkpoint-context", "floor-entry", "coop-floor")
              if follows != "True" or fault != "floor-entry"]
    CASES += ["client-checkpoint-" + follows + "-success-publishes-once"]
CASES += ["client-checkpoint-retired-" + name + "-stops-native-work" for name in CLIENT_RETIRE]
CASES += [
    "client-checkpoint-empty-client-run-id-remains-supported",
    "client-checkpoint-decoded-duplicate-cannot-replay-completed-native-restore",
    "client-checkpoint-distinct-completed-checkpoint-remains-restorable",
    "client-checkpoint-conflicting-duplicate-uses-captured-semantic-identity",
    "client-checkpoint-mutated-old-id-uses-captured-semantic-identity",
    "client-checkpoint-new-epoch-uses-captured-semantic-identity",
    "host-continuation-failed-actor-capacity-is-bounded-before-native-work",
    "host-continuation-destroyed-actor-reclaims-capacity-without-replaying-live-owner",
]
BEFORE_FAILURES = [name for name in CASES if not (
    name.endswith("-observed-after-real-inventory") or name.endswith("-success-publishes-once") or name in (
        "client-checkpoint-empty-client-run-id-remains-supported",
        "client-checkpoint-distinct-completed-checkpoint-remains-restorable",
        "client-checkpoint-new-epoch-uses-captured-semantic-identity"))]


def read_run(directory, source, failure, **kwargs):
    return post.read_run(directory, "checkpoint-native", source, failure, True, post=False,
                         host=True, cases=CASES, revision=131, **kwargs)


def verify_spans(directory, out, label, has_receipt, *, manifest=None, rejected=False):
    target = out / (label + "-spans.json")
    arguments = ["-Run", directory, "-Out", target, "-HostContinuation", "-IncludeCommitLease"]
    if manifest:
        arguments += ["-Manifest", manifest]
    receipt = base.shell(VERIFIER, arguments, out / (label + "-spans.log"), expected=int(rejected))
    if rejected:
        base.require(not target.exists(), "Rejected checkpoint span cannot publish a successful receipt")
        return receipt
    spans = base.load(target)
    projected = 83 if has_receipt else 74
    base.require(spans["status"] == "PASS_EXACT_SOURCE_PROJECTION_NOT_NATIVE"
                 and spans["contractVersion"] == 1 and spans["projectionMemberCount"] == projected
                 and spans["memberCount"] == len(spans["members"]) == projected + 2
                 and spans["hostContinuationIncluded"] is True and spans["commitLeaseIncluded"] is True
                 and spans["verifier"] == base.identity(VERIFIER)
                 and spans["manifest"] == base.identity(directory / "inputs" / (post.GENERATED + ".identity.json"))
                 and spans["generated"] == base.identity(directory / "inputs" / post.GENERATED),
                 "Exact checkpoint-native Roslyn projection")
    return {"result": base.identity(target), "receipt": receipt, "members": spans["members"]}


def corruptions(directory, out):
    original = base.load(directory / "result.json")
    lines = (directory / "run.log").read_text(encoding="utf-8-sig").splitlines()
    changes = (
        ("native", lambda d, l: d.update(nativeExecution=True)),
        ("harmony", lambda d, l: d.update(harmonyExecution=True)),
        ("identity", lambda d, l: d.update(identityExecution="product")),
        ("boundary", lambda d, l: d.update(boundary="complete-native-recovery")),
        ("status", lambda d, l: d.update(status="FAIL")),
        ("mode", lambda d, l: d.update(hostContinuationFixture=False)),
        ("compiler", lambda d, l: d.update(compilerSha256="0" * 64)),
        ("arguments", lambda d, l: d["arguments"].append("-unsafe")),
        ("source-missing", lambda d, l: d["inputs"].pop()),
        ("source-duplicate", lambda d, l: d["inputs"].append(copy.deepcopy(d["inputs"][0]))),
        ("source-hash", lambda d, l: d["inputs"][0].update(sha256="0" * 64)),
        ("output-hash", lambda d, l: d["outputHashes"][0].update(sha256="0" * 64)),
        ("member-missing", lambda d, l: d["productMethods"][HOST].pop()),
        ("case-missing", lambda d, l: l.pop(0)),
        ("case-duplicate", lambda d, l: l.insert(0, l[0])),
        ("case-name", lambda d, l: l.__setitem__(0, "PASS unrelated")),
        ("summary", lambda d, l: l.append(l[-1])),
    )
    evidence = []
    for name, mutate in changes:
        data, log = copy.deepcopy(original), list(lines)
        mutate(data, log)
        try:
            read_run(directory, PROJECT / "src", False, result=data, lines=log)
        except (ValueError, KeyError, OSError) as error:
            evidence.append({"name": name, "error": str(error)})
        else:
            raise ValueError("Checkpoint evidence corruption accepted: " + name)
    manifest = base.load(directory / "inputs" / (post.GENERATED + ".identity.json"))
    span_results = []
    edits = (
        lambda d: d["members"].pop(),
        lambda d: d["members"].append(copy.deepcopy(d["members"][0])),
        lambda d: d["members"][0].update(start=d["members"][0]["start"] + 1),
        lambda d: d["members"][0].update(length=d["members"][0]["length"] - 1),
        lambda d: d["members"][0].update(sha256="0" * 64),
        lambda d: d["output"].update(sha256="0" * 64),
        lambda d: d["parser"][0].update(sha256="0" * 64),
        lambda d: d["extractor"].update(sha256="0" * 64),
    )
    for index, mutate in enumerate(edits):
        data = copy.deepcopy(manifest)
        mutate(data)
        path = out / ("c%02d.json" % index)
        base.write_json(path, data)
        span_results.append(verify_spans(directory, out, "c%02d" % index, True, manifest=path, rejected=True))
    return {"evidence": evidence, "spans": span_results}


def mutations():
    def edit(member, old, new=""):
        return HOST, member, old, new, 1

    matches = "CheckpointNativeRestoreMatches"
    begin = "BeginCheckpointNativeRestore"
    release_failure = "host-continuation-release-failure-is-protected-unpublished-and-inert"
    mutations = [
        ("failed-receipt", release_failure, [
            edit("FailCheckpointNativeRestore", "finally { if (restore != null) restore.failed = true; }",
                 "finally { }")]),
        ("capacity", "host-continuation-failed-actor-capacity-is-bounded-before-native-work", [
            edit("CheckpointNativeRestoreCapacity", "CheckpointNativeRestoreCapacity = 8",
                 "CheckpointNativeRestoreCapacity = 9")]),
        ("retired-capacity", "host-continuation-destroyed-actor-reclaims-capacity-without-replaying-live-owner", [
            edit(begin, "if (owner == null) retired.Add(owner);", "if (false) retired.Add(owner);")]),
        ("decoded-duplicate", "client-checkpoint-decoded-duplicate-cannot-replay-completed-native-restore", [
            edit(begin, "previous.checkpointId != restore.checkpointId", "true")]),
        ("frozen-checkpoint-id", "client-checkpoint-mutated-old-id-uses-captured-semantic-identity", [
            edit(begin, "previous.checkpointId != restore.checkpointId", "previous.checkpoint.id != restore.checkpointId")]),
        ("new-epoch", "client-checkpoint-new-epoch-uses-captured-semantic-identity", [
            edit(begin, "previous.epoch != restore.epoch", "false")]),
        ("publication-order", "host-continuation-release-callback-reentry-sees-staged-state", [
            edit("TickHostContinuation", "ReleaseCheckpointRecoveryProtection(completion);",
                 "hostContinuationPending = false; hostContinuationRestores++; ReleaseCheckpointRecoveryProtection(completion);")]),
        ("release-reentry", "host-continuation-release-callback-reentry-sees-staged-state", [
            edit("TickHostContinuation", "activeCheckpointNativeRestore = completion;",
                 "activeCheckpointNativeRestore = null;")]),
    ]
    guards = (
        ("wire", "|| wireSessionId != restore.wire "),
        ("run", "|| runId != restore.run "),
        ("binding", "|| localOriginBinding != restore.binding"),
        ("inventory", "|| !ReferenceEquals(restore.player.inventory, restore.inventory)"),
        ("consumables", "|| !ReferenceEquals(restore.player.carriedConsumables, restore.consumables)"),
        ("health", "|| !ReferenceEquals(restore.player.healthHaver, restore.health)"),
        ("dungeon", "|| !ReferenceEquals(restore.manager.Dungeon, restore.dungeon)"),
        ("data", "|| !ReferenceEquals(restore.manager.Dungeon == null ? null : restore.manager.Dungeon.data, restore.data)"),
        ("descriptor", "|| !ReferenceEquals(currentFloorDescriptor, restore.descriptor)"),
        ("loading", "|| !ReferenceEquals(clientLoadingFloor, restore.loading)"),
        ("floor", "|| myFloor != restore.floor"),
        ("checkpoint-bytes", "|| !RecoveryBytesSame(EncodeHostCheckpoint(restore.checkpoint), restore.bytes)"),
        ("transport-generation", "&& current.connectionGeneration == restore.transportGeneration"),
        ("identity-generation", "&& current.connectionGeneration == restore.identityGeneration"),
    )
    for name, guard in guards:
        mutations.append(("lease-" + name, "client-checkpoint-retired-" + name + "-stops-native-work",
                          [edit(matches, guard)]))
    return mutations


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "after", "source-before", "build", "equipment", "post", "completion", "out"):
        parser.add_argument("--" + name, type=lambda value: Path(value).resolve(), required=True)
    args = parser.parse_args()
    out = args.out
    mutants = mutations()
    layouts = [post.mutant_layout(out, i) for i in range(len(mutants))]
    base.require(not out.exists(), "Refusing to overwrite checkpoint-native review")
    base.require(len(CASES) == len(set(CASES)) == 63 and len(BEFORE_FAILURES) == 53,
                 "Exact checkpoint-native case contract")
    out.mkdir()
    tools = [Path(__file__).resolve(), Path(base.__file__), Path(namespace.__file__), Path(post.__file__),
             Path(nonce.__file__), Path(protection.__file__), Path(protection.completion.__file__), VERIFIER]
    for tool in tools:
        shutil.copy2(tool, out / tool.name)
    result = {"status": "INCOMPLETE", "nativeUnityExecution": False, "protocol": 131,
              "scope": "checkpoint-native preparation, failure quarantine, exact leases and staged host release",
              "boundary": "projected product; native/NPC/checkpoint codec/admission fixtures, not native process restart",
              "tools": [base.identity(tool) for tool in tools], "mutations": [], "mutationFailures": [],
              "pathContract": {"limitExclusive": 260, "units": max(row["longestPathUnits"] for row in layouts)}}
    try:
        result["baseline"] = namespace.verify_baseline(args.source_before)
        result["before"] = read_run(args.before, args.source_before, True)
        result["after"] = read_run(args.after, PROJECT / "src", False)
        base.require(result["before"]["failureNames"] == BEFORE_FAILURES, "Exact checkpoint-native baseline failures")
        result["beforeSpans"] = verify_spans(args.before, out, "before", False)
        result["afterSpans"] = verify_spans(args.after, out, "after", True)
        result["corruptions"] = corruptions(args.after, out)
        result["equipment"] = post.read_run(args.equipment, "equipment", PROJECT / "src", False, True,
                                             post=False, revision=131)
        result["post"] = post.read_run(args.post, "post", PROJECT / "src", False, True, revision=131)
        result["completion"] = protection.read_run(args.completion, PROJECT / "src", False)
        result["wholeBuild"] = base.verify_whole_build(
            args.build, args.source_before, result["after"], out, expected_count=287, baseline_count=287,
            added=None, changed={HOST}, tested=PRODUCT)
        for layout, (name, expected, edits) in zip(layouts, mutants):
            label, source = layout["label"], layout["source"]
            try:
                nonce.mutated_source(PROJECT / "src", source, result["afterSpans"]["members"], edits, names=PRODUCT)
                receipt = base.shell(PROJECT / "tests/test_recovery_journal_income.ps1",
                                     ["-HostContinuation", "-SourceDirectory", source, "-OutputRoot", out, "-Label", label],
                                     out / (label + ".log"), expected=1)
                runs = list(out.glob(layout["runPrefix"] + "*"))
                base.require(len(runs) == 1, "One exact checkpoint-native mutation run")
                proof = read_run(runs[0], source, True)
                base.require(expected in proof["failureNames"], "Intended checkpoint-native counterexample: " + expected)
                spans = verify_spans(runs[0], out, label, True)
                result["mutations"].append({"name": name, "expected": expected, "edits": edits,
                                            "receipt": receipt, "proof": proof, "spans": spans})
                print("CHECKPOINT_NATIVE MUTATION REJECTED " + name, flush=True)
            except Exception as error:
                result["mutationFailures"].append({"name": name, "error": repr(error)})
                print("CHECKPOINT_NATIVE MUTATION UNVERIFIED " + name + ": " + str(error), flush=True)
        base.require(not result["mutationFailures"] and len(result["mutations"]) == len(mutants),
                     "All checkpoint-native mutants compile and fail their intended cases")
        for tool in tools:
            base.require(base.digest(tool) == base.digest(out / tool.name), "Checkpoint verifier changed during review")
        read_run(args.after, PROJECT / "src", False)
        result["status"] = "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
    except Exception as error:
        result["error"] = repr(error)
        raise
    finally:
        base.write_json(out / "result.json", result)
    print("CHECKPOINT_NATIVE_REVIEW PASS checks=63 controls=479+90+244 mutants=%d nativeUnityExecution=false"
          % len(mutants))


if __name__ == "__main__":
    main()
