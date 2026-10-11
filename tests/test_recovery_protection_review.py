"""Verify immediate recovery failure protection against exact compiled product paths."""
import argparse
from pathlib import Path
import shutil

import test_player_shot_lease_review as base
import test_recovery_client_namespace_review as namespace
import test_recovery_commit_review as post
import test_recovery_completion_review as completion
import test_recovery_handshake_review as nonce

PROJECT = base.PROJECT
PRODUCT = completion.PRODUCT + (completion.COMPLETION,)
EXTRA = [
    "completion-retire-player-after-input-release",
    "completion-retire-health-after-input-release",
    "completion-retire-owner-after-input-release",
    "completion-retire-floor-after-input-release",
    "completion-failure-protection-reentry",
    "completion-failure-protection-retired-during-input",
    "completion-failure-protection-failed",
]
SPLIT = completion.CASES.index("completion-retire-ticket")
CASES = completion.CASES[:SPLIT] + EXTRA + completion.CASES[SPLIT:]
BEFORE_FAILURES = [
    "completion-fault-down-clear:etgm-reconnect-after",
    "completion-fault-revive-damage-protection-after",
] + ["completion-fault-revive-" + point + "-" + when
     for point in completion.REVIVE[4:] for when in ("before", "after")] + EXTRA[4:]


def read_run(directory, source, failure, **kwargs):
    return completion.read_run(directory, source, True, failure, cases=CASES, **kwargs)


def mutations():
    raw = (PROJECT / "src" / completion.COMPLETION).read_bytes()
    line = "\r\n" if b"\r\n" in raw else "\n"
    require = "RequireClientRecoveryCompletion(completion);"
    protect = "completion.player.SetInputOverride(RecoveryInput);"
    damage = "completion.health.PreventAllDamage = true;"
    join = line + " " * 24

    def edit(old, new=""):
        return completion.COMPLETION, completion.COMPLETE, old, new, 1

    return [
        ("input-protection", "completion-fault-down-clear:etgm-reconnect-after", [edit(protect)]),
        ("damage-protection", "completion-fault-revive-damage-protection-after", [edit(damage)]),
        ("lease-before-protection", EXTRA[0], [edit(require + join + protect, protect)]),
        ("lease-after-input", EXTRA[5], [edit(protect + join + require, protect)]),
        ("protection-reentry", EXTRA[4], [edit(protect, "clientRecoveryCompletionActive = false; " + protect)]),
        ("failed-receipt", "completion-fault-down-health-before",
         [edit("finally { completion.failed = true; }", "finally { }")]),
        ("receipt-retention", "completion-fault-down-health-before",
         [edit("finally { completion.failed = true; }",
               "finally { completion.failed = true; clientRecoveryCompletions.Remove(completion.player); }")]),
        ("secondary-error", EXTRA[6],
         [edit('catch (Exception protectionError) { failure += "; recovery protection: " + protectionError.Message; }',
               "catch (Exception) { }")]),
        ("original-error", EXTRA[6], [edit("string failure = error.Message;", 'string failure = "";')]),
    ]


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "after", "source-before", "build", "equipment", "post", "nonce", "out"):
        parser.add_argument("--" + name, type=lambda value: Path(value).resolve(), required=True)
    args = parser.parse_args()
    out = args.out
    longest = out / "tc-m00-20000101-000000-000/inputs/CompletionProductMembers.cs.identity.json"
    units = len(str(longest).encode("utf-16-le")) // 2
    mutants = mutations()
    base.require(units < 260, "Legacy Windows path limit exceeded")
    base.require(not out.exists(), "Refusing to overwrite protection review evidence")
    base.require(len(CASES) == len(set(CASES)) == 244 and len(BEFORE_FAILURES) == 31,
                 "Exact protection case contract")
    base.require(len(mutants) == len({row[0] for row in mutants}), "Unique named protection mutants")
    out.mkdir()
    tools = [Path(__file__).resolve(), Path(base.__file__), Path(namespace.__file__), Path(post.__file__),
             Path(completion.__file__), Path(nonce.__file__), completion.VERIFIER]
    for tool in tools:
        shutil.copy2(tool, out / tool.name)
    result = {
        "status": "INCOMPLETE", "nativeUnityExecution": False, "protocol": 131,
        "scope": "same-lease immediate input/damage protection after native completion failure",
        "boundary": "projected completion/lifecycle; native and admission fixture; journal/persistence boundary",
        "tools": [base.identity(tool) for tool in tools],
        "mutations": [], "mutationFailures": [], "pathContract": {"limitExclusive": 260, "units": units},
    }
    try:
        result["baseline"] = namespace.verify_baseline(args.source_before)
        result["before"] = read_run(args.before, args.source_before, True)
        result["after"] = read_run(args.after, PROJECT / "src", False)
        base.require(result["before"]["failures"] == BEFORE_FAILURES, "Exact baseline protection counterexamples")
        result["beforeSpans"] = completion.verify_spans(args.before, out, "before", True)
        result["afterSpans"] = completion.verify_spans(args.after, out, "after", True)
        result["evidenceCorruptions"] = completion.evidence_counterexamples(args.after, cases=CASES)
        result["spanCorruptions"] = completion.span_counterexamples(args.after, out)
        result["equipment"] = post.read_run(args.equipment, "equipment", PROJECT / "src",
                                             False, True, post=False, revision=131)
        result["post"] = post.read_run(args.post, "post", PROJECT / "src", False, True, revision=131)
        result["nonce"] = nonce.read_run(args.nonce, PROJECT / "src", True, False)
        result["wholeBuild"] = base.verify_whole_build(
            args.build, args.source_before, result["after"], out, expected_count=287, baseline_count=287,
            added=None, changed={completion.COMPLETION}, tested=PRODUCT)
        for index, (name, expected, edits) in enumerate(mutants):
            label = "m%02d" % index
            source = out / (label + "s")
            try:
                nonce.mutated_source(PROJECT / "src", source, result["afterSpans"]["members"], edits, names=PRODUCT)
                receipt = base.shell(PROJECT / "tests/test_recovery_completion.ps1",
                                     ["-SourceDirectory", source, "-OutputRoot", out, "-Label", label],
                                     out / (label + ".log"), expected=1)
                runs = list(out.glob("tc-" + label + "-*"))
                base.require(len(runs) == 1, "One exact protection mutation run")
                proof = read_run(runs[0], source, True)
                base.require(expected in proof["failures"], "Intended protection counterexample: " + expected)
                spans = completion.verify_spans(runs[0], out, label, True)
                result["mutations"].append({"name": name, "label": label, "expected": expected, "edits": edits,
                                            "receipt": receipt, "proof": proof, "spans": spans})
                print("RECOVERY_PROTECTION MUTATION REJECTED " + name, flush=True)
            except Exception as error:
                result["mutationFailures"].append({"name": name, "label": label, "error": repr(error)})
                print("RECOVERY_PROTECTION MUTATION UNVERIFIED " + name + ": " + str(error), flush=True)
        base.require(not result["mutationFailures"] and len(result["mutations"]) == len(mutants),
                     "All protection mutants compile and fail their intended cases")
        for tool in tools:
            base.require(base.digest(tool) == base.digest(out / tool.name), "Protection verifier changed during review")
        read_run(args.after, PROJECT / "src", False)
        result["status"] = "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
    except Exception as error:
        result["error"] = repr(error)
        raise
    finally:
        base.write_json(out / "result.json", result)
    print("RECOVERY_PROTECTION_REVIEW PASS checks=244 controls=479+90+83 mutants=%d nativeUnityExecution=false"
          % len(mutants))


if __name__ == "__main__":
    main()
