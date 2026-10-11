"""Verify the two client run-identity preconditions without weakening their leases."""
import argparse
from pathlib import Path
import shutil

import test_player_shot_lease_review as base
import test_recovery_commit_review as post
import test_recovery_completion_review as completion
import test_recovery_handshake_review as nonce

PROJECT = base.PROJECT
COMMIT = post.COMMIT
RECONNECT = nonce.RECONNECT
EXPECTED = {
    "post": ["post-client-empty-run-id"],
    "nonce": ["nonce-client-empty-run-id-journal", "nonce-client-empty-run-id-checkpoint"],
    "completion": ["completion-client-empty-run-id-journal", "completion-client-empty-run-id-checkpoint"],
}
PRODUCT = {
    "post": post.PRODUCT + (COMMIT,),
    "nonce": nonce.PRODUCT,
    "completion": completion.PRODUCT + (completion.COMPLETION,),
}
RUNNER = {
    "post": PROJECT / "tests/test_recovery_journal_income.ps1",
    "nonce": PROJECT / "tests/test_recovery_handshake.ps1",
    "completion": PROJECT / "tests/test_recovery_completion.ps1",
}
PREFIX = {"post": "recovery-journal-income-", "nonce": "hn-", "completion": "tc-"}


def read_run(kind, directory, source, failure):
    if kind == "post":
        result = post.read_run(directory, kind, source, failure, True, revision=131)
        result["failures"] = result["failureNames"]
        return result
    if kind == "nonce":
        return nonce.read_run(directory, source, True, failure)
    return completion.read_run(directory, source, True, failure)


def verify_spans(kind, directory, out, label):
    if kind == "post":
        return post.verify_spans(directory, out, label, include_commit_lease=True)
    if kind == "nonce":
        return nonce.verify_spans(directory, out, label, True)
    return completion.verify_spans(directory, out, label, True)


def edit(file, member, old, new=""):
    return file, member, old, new, 1


OLD_NONCE_GUARD = edit(RECONNECT, "RecoveryHandshakeOwnerReady",
                       "|| participantId == Guid.Empty", "|| runId == Guid.Empty || participantId == Guid.Empty")
MUTANTS = [
    ("old-capture-precondition", "post", EXPECTED["post"], [edit(COMMIT, "CaptureClientJournalRestore",
        "&& wireSessionId != Guid.Empty && participantId != Guid.Empty && localOriginBinding != 0",
        "&& wireSessionId != Guid.Empty && runId != Guid.Empty && localOriginBinding != 0")]),
    ("old-nonce-precondition", "nonce", EXPECTED["nonce"], [OLD_NONCE_GUARD]),
    ("old-completion-precondition", "completion", EXPECTED["completion"], [OLD_NONCE_GUARD]),
    ("journal-run-lease", "post", ["post-run-retired"],
     [edit(COMMIT, "ClientJournalRestoreCurrent", "|| runId != restore.run")]),
    ("journal-wire-lease", "post", ["post-wire-retired"],
     [edit(COMMIT, "ClientJournalRestoreCurrent", "|| wireSessionId != restore.wire")]),
    ("nonce-run-lease", "nonce", ["nonce-retire-run"],
     [edit(RECONNECT, "ClientRecoveryHandshakeCurrent", "runId != pending.run || ")]),
    ("nonce-wire-lease", "nonce", ["nonce-retire-wire"],
     [edit(RECONNECT, "ClientRecoveryHandshakeCurrent", "wireSessionId != pending.wire || ")]),
    ("nonce-participant-lease", "nonce", ["nonce-retire-participant"],
     [edit(RECONNECT, "ClientRecoveryHandshakeCurrent", "|| participantId != pending.participant")]),
    ("completion-run-lease", "completion", ["completion-retire-run"],
     [edit(RECONNECT, "ClientRecoveryHandshakeCurrent", "runId != pending.run || ")]),
]


def verify_baseline(source):
    review = base.load(source.parent / "result.json")
    manifest = source / "inputs.json"
    base.require(review["status"] == "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
                 and review["wholeBuild"]["sourceFreeze"] == base.identity(manifest),
                 "Previously reviewed exact source baseline")
    rows = base.load(manifest)
    base.require(len(rows) == 287 and len({Path(row["snapshot"]["path"]).name for row in rows}) == 287,
                 "Complete baseline source set")
    for row in rows:
        path = source / Path(row["snapshot"]["path"]).name
        base.require(row["snapshot"] == base.identity(path)
                     and row["source"]["sha256"] == base.digest(path), "Frozen baseline source identity")
    return {"review": base.identity(source.parent / "result.json"), "sources": base.identity(manifest)}


def main():
    parser = argparse.ArgumentParser()
    for argument in ("post-before", "post-after", "nonce-before", "nonce-after",
                     "completion-before", "completion-after", "source-before", "equipment", "build", "out"):
        parser.add_argument("--" + argument, type=lambda value: Path(value).resolve(), required=True)
    args = parser.parse_args()
    out = args.out
    layouts = [post.mutant_layout(out, index) for index in range(len(MUTANTS))]
    base.require(not out.exists(), "Refusing to overwrite namespace review evidence")
    out.mkdir()
    tools = [Path(__file__).resolve(), Path(base.__file__), Path(post.__file__),
             Path(nonce.__file__), Path(completion.__file__), post.SPAN_VERIFIER,
             nonce.VERIFIER, completion.VERIFIER]
    for path in tools:
        shutil.copy2(path, out / path.name)
    result = {
        "status": "INCOMPLETE", "nativeUnityExecution": False, "protocol": 131,
        "scope": "client host-local run ID may be empty; exact captured namespaces must remain current",
        "tools": [base.identity(path) for path in tools], "pairs": {}, "mutations": [], "mutationFailures": [],
        "pathContract": {"limitExclusive": 260, "units": max(row["longestPathUnits"] for row in layouts)},
    }
    try:
        result["baseline"] = verify_baseline(args.source_before)
        result["defaultJournalProjection"] = post.verify_spans(args.post_after, out, "post-default")
        result["journalSpanCorruptions"] = post.verify_span_corruptions(args.post_after, out)
        after_spans = {}
        for kind in EXPECTED:
            before = getattr(args, kind + "_before")
            after = getattr(args, kind + "_after")
            first = read_run(kind, before, args.source_before, True)
            second = read_run(kind, after, PROJECT / "src", False)
            base.require(first["failures"] == EXPECTED[kind], "Only exact new baseline counterexamples: " + kind)
            before_spans = verify_spans(kind, before, out, kind + "-before")
            after_spans[kind] = verify_spans(kind, after, out, kind + "-after")
            result["pairs"][kind] = {"before": first, "after": second,
                                     "spans": {"before": before_spans, "after": after_spans[kind]}}
        result["equipment"] = post.read_run(args.equipment, "equipment", PROJECT / "src",
                                            False, True, post=False, revision=131)
        result["evidenceCorruptions"] = {
            "nonce": nonce.evidence_counterexamples(args.nonce_after),
            "completion": completion.evidence_counterexamples(args.completion_after),
        }
        tested = {}
        for pair in result["pairs"].values():
            for name, digest in pair["after"]["inputs"].items():
                base.require(name not in tested or tested[name] == digest, "Matched shared input: " + name)
                tested[name] = digest
        names = tuple(sorted(set().union(*map(set, PRODUCT.values()))))
        result["wholeBuild"] = base.verify_whole_build(
            args.build, args.source_before, {"inputs": tested}, out,
            expected_count=287, baseline_count=287, added=None,
            changed={COMMIT, RECONNECT}, tested=names)
        for layout, (name, kind, expected, edits) in zip(layouts, MUTANTS):
            label, source = layout["label"], layout["source"]
            try:
                nonce.mutated_source(PROJECT / "src", source, after_spans[kind]["members"],
                                     edits, names=PRODUCT[kind])
                arguments = ["-SourceDirectory", source, "-OutputRoot", out, "-Label", label]
                if kind == "post":
                    arguments.append("-PostInventory")
                receipt = base.shell(RUNNER[kind], arguments, out / (label + ".log"), expected=1)
                runs = list(out.glob(PREFIX[kind] + label + "-*"))
                base.require(len(runs) == 1, "One exact namespace mutation run")
                proof = read_run(kind, runs[0], source, True)
                base.require(set(expected).issubset(proof["failures"]), "Intended namespace counterexample: " + name)
                spans = verify_spans(kind, runs[0], out, label)
                result["mutations"].append({"name": name, "label": label, "suite": kind, "expected": expected,
                                            "edits": edits, "receipt": receipt, "proof": proof, "spans": spans})
                print("CLIENT_NAMESPACE MUTATION REJECTED " + name, flush=True)
            except Exception as error:
                result["mutationFailures"].append({"name": name, "label": label, "error": repr(error)})
                print("CLIENT_NAMESPACE MUTATION UNVERIFIED " + name + ": " + str(error), flush=True)
        base.require(not result["mutationFailures"] and len(result["mutations"]) == len(MUTANTS),
                     "All declared namespace mutants must compile and fail their intended cases")
        for path in tools:
            base.require(base.digest(path) == base.digest(out / path.name), "Namespace verifier changed during review")
        for kind in EXPECTED:
            read_run(kind, getattr(args, kind + "_after"), PROJECT / "src", False)
        result["status"] = "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
    except Exception as error:
        result["error"] = repr(error)
        raise
    finally:
        base.write_json(out / "result.json", result)
    print("CLIENT_NAMESPACE_REVIEW PASS checks=90+83+237+479 mutants=%d nativeUnityExecution=false" % len(MUTANTS))


if __name__ == "__main__":
    main()
