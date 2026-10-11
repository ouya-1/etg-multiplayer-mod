"""Verify exact product extraction, raw regressions and compiled lifecycle mutations."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from review import reliable_lifecycle_state, blank_admission_state

COUNT = 245


def cases_from(log, failures):
    cases = re.findall(r"^(PASS|FAIL) (\S+)", log, re.MULTILINE)
    assert len(cases) == len({name for _, name in cases}) == COUNT
    assert sum(state == "FAIL" for state, _ in cases) == failures
    assert f"CHECKS={COUNT} FAILURES={failures}" in log
    assert ("PASS", "existing-r2-contracts") in cases
    return cases


def read_run(directory, source, failures):
    result = json.loads((directory / "result.json").read_text(encoding="utf-8-sig"))
    assert result["compileExit"] == 0 and result["testExit"] == bool(failures)
    assert result["gameLaunched"] is False and result["deployed"] is False
    assert Path(result["source"]).resolve() == source.resolve()
    for row in [*result["inputs"], *result["artifacts"], result["compiler"]]:
        verify(row)
    for row in result["inputs"]:
        assert identity(directory / Path(row["path"]).name)["sha256"] == row["sha256"]
    cases = cases_from((directory / "tests.log").read_text(encoding="utf-8-sig"), failures)
    manifest_path = directory / "ReliableIdentityCallers.cs.identity.json"
    manifest = json.loads(manifest_path.read_text(encoding="utf-8-sig"))
    for row in [manifest["extractor"], manifest["output"], *manifest["parser"]]:
        verify(row)
    spans = []
    for row in manifest["members"]:
        path = Path(row["source"])
        assert path.resolve() == (source / path.name).resolve()
        assert identity(path)["sha256"] == row["sha256"]
        with path.open(encoding="utf-8-sig", newline="") as stream:
            text = stream.read().encode("utf-16-le")
        spans.append(text[row["start"] * 2:(row["start"] + row["length"]) * 2].decode("utf-16-le"))
    with Path(manifest["output"]["path"]).open(encoding="utf-8-sig", newline="") as stream:
        actual = stream.read()
    prefix = "using System;\nusing System.Collections.Generic;\nusing System.Text;\nusing UnityEngine;\nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {\n"
    assert actual == prefix + "\n".join(spans) + "\n} }\n"
    assert {"HandleBlankUsed", "HandleBlankRelay", "OfferDeathPacketToStream",
            "ConsumeDeathHoldInOrder", "TickDeathStreamGap"}.issubset(
                {row["member"] for row in manifest["members"]})
    expected = {"EtgMultiplayerProtocol.cs", "EtgMultiplayerReliableStream.cs",
                "EtgMultiplayerRecoveryReadiness.cs", "EtgMultiplayerDeathStreamWire.cs",
                "ReliableIdentityTests.cs", "ReliableIdentityCallerTests.cs", "R2ContractTests.cs",
                "R2LegacyV17Reference.cs", "ReliableIdentityCallers.cs", "BlankPayloadTests.cs",
                "ReliableLifecycleTests.cs"}
    command = result["compileCommand"]
    assert {Path(arg).name for arg in command if arg.endswith(".cs")} == expected
    assert all(Path(arg).parent == directory.resolve() for arg in command if arg.endswith(".cs"))
    assert "-define:RELIABLE_LIFECYCLE" in command
    return {"manifest": identity(directory / "result.json"), "raw": result, "cases": cases,
            "extraction": identity(manifest_path)}


def mutations(result, out):
    command = result["compileCommand"]
    source = next(Path(arg) for arg in command if arg.endswith("\\EtgMultiplayerReliableStream.cs"))
    text = source.read_text(encoding="utf-8-sig")
    changes = [
        ("window-addition-overflow", "seq - terminalPrefix >= (ulong)GapWindow",
         "seq >= terminalPrefix + (ulong)GapWindow", "window-head-18446744073709551605"),
        ("maximum-sequence-admitted", "seq == ulong.MaxValue || ", "", "window-no-zero-prefix"),
        ("maximum-hole-abandoned", "if (seq == ulong.MaxValue) return false;", "", "window-no-zero-prefix"),
        ("caller-capacity-ignored", "!canAdmit || slots.Count >= MaxTracked", "slots.Count >= MaxTracked",
         "queue-host-full-refusal"),
        ("terminal-rewritten", "TxnState.IsTerminal(previous) || ", "", "terminal-False-rewrite-1-immutable"),
        ("same-state-repeated", " || previous == state", "", "indeterminate-never-reexecutes"),
        ("indeterminate-reexecutes",
         "|| (previous == TxnState.Indeterminate && state == TxnState.Executing)", "",
         "indeterminate-never-reexecutes"),
    ]
    variants = [(source, text, change) for change in changes]
    callers = next(Path(arg) for arg in command if arg.endswith("\\ReliableIdentityCallers.cs"))
    caller_text = callers.read_text(encoding="utf-8-sig")
    changes = [
        ("host-global-capacity-ignored",
         "pendingBlankReplays.Count < PendingBlankCapacity && ledger.TrackedCount < BlankRequestsPerConnection",
         "ledger.TrackedCount < BlankRequestsPerConnection", "queue-host-full-refusal"),
        ("host-peer-capacity-ignored",
         "pendingBlankReplays.Count < PendingBlankCapacity && ledger.TrackedCount < BlankRequestsPerConnection",
         "pendingBlankReplays.Count < PendingBlankCapacity", "queue-host-peer-limit-refusal"),
        ("relay-capacity-ignored", "bool canAdmit = ownEcho || pendingBlankReplays.Count < PendingBlankCapacity;",
         "bool canAdmit = true;", "queue-relay-full-refusal-7"),
        ("refused-relay-binds-base", "if (relayLedger.IsFresh && canAdmit)", "if (relayLedger.IsFresh)",
         "queue-relay-full-refusal-1000"),
        ("own-echo-needs-queue", "bool canAdmit = ownEcho || pendingBlankReplays.Count < PendingBlankCapacity;",
         "bool canAdmit = pendingBlankReplays.Count < PendingBlankCapacity;", "queue-relay-full-own-echo-exception"),
    ]
    variants += [(callers, caller_text, change) for change in changes]
    for label, start, end, case in (
        ("host-nan-duration", "private void HandleBlankUsed(", "private void HandleBlankRelay(", "duration-False-0"),
        ("relay-nan-duration", "private void HandleBlankRelay(", None, "duration-True-0"),
    ):
        first = caller_text.index(start)
        last = caller_text.index(end, first) if end else len(caller_text)
        body = caller_text[first:last]
        old = "!IsFinite(timeAtMaxRadius) || "
        assert body.count(old) == 1
        variants.append((callers, caller_text, (label, body, body.replace(old, ""), case)))
    rows = []
    for source, text, (label, old, new, expected) in variants:
        assert text.count(old) == 1, (label, text.count(old))
        directory = out / label
        directory.mkdir()
        changed = directory / source.name
        changed.write_text(text.replace(old, new), encoding="utf-8")
        artifact = directory / "ReliableLifecycleMutation.exe"
        compile_command = [str(changed) if arg == str(source) else "-out:" + str(artifact)
                           if arg.startswith("-out:") else arg for arg in command]
        compile_command.insert(1, "-utf8output")
        compiled = subprocess.run(compile_command, capture_output=True, timeout=60)
        stdout = directory / "compile.stdout.bin"
        stderr = directory / "compile.stderr.bin"
        stdout.write_bytes(compiled.stdout)
        stderr.write_bytes(compiled.stderr)
        compile_log = directory / "compile.log"
        compile_log.write_text((compiled.stdout + compiled.stderr).decode("utf-8-sig"), encoding="utf-8")
        assert compiled.returncode == 0, (label, compile_log.read_text(encoding="utf-8"))
        run_command = [str(artifact), str(directory)]
        run = subprocess.run(run_command, capture_output=True, timeout=60)
        run_stdout = directory / "tests.stdout.bin"
        run_stderr = directory / "tests.stderr.bin"
        run_stdout.write_bytes(run.stdout)
        run_stderr.write_bytes(run.stderr)
        log = directory / "tests.log"
        log.write_text((run.stdout + run.stderr).decode("utf-8-sig"), encoding="utf-8")
        failures = len(re.findall(r"^FAIL ", log.read_text(encoding="utf-8"), re.MULTILINE))
        cases = cases_from(log.read_text(encoding="utf-8"), failures)
        assert run.returncode == 1 and ("FAIL", expected) in cases, (label, expected)
        rows.append({"label": label, "command": compile_command, "compileExit": compiled.returncode,
                     "runCommand": run_command, "testExit": run.returncode, "failures": failures,
                     "expectedFailure": expected, "source": identity(changed), "artifact": identity(artifact),
                     "compileLog": identity(compile_log), "testLog": identity(log),
                     "compileStdout": identity(stdout), "compileStderr": identity(stderr),
                     "testStdout": identity(run_stdout), "testStderr": identity(run_stderr)})
    return rows


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "current", "before-run", "after-run", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=False)
    report = {"passed": False, "command": sys.argv, "nativeExecuted": False, "deployed": False,
              "itemsClosed": 0, "script": identity(__file__),
              "helper": identity(project / "tests/test_authored_audio_review.py"),
              "rule": identity(project / "tools/sync_audit/review.py")}
    report["frozenTools"] = []
    for key in ("script", "helper", "rule"):
        path = Path(report[key]["path"])
        frozen = args.out / path.name
        shutil.copyfile(path, frozen)
        report["frozenTools"].append(identity(frozen))
    try:
        for field, name, rule, old, new in (
            ("receiver", "EtgMultiplayerReliableStream.cs", reliable_lifecycle_state,
             "original_unbounded_terminal_rewrite", "bounded_immutable_lifecycle_only"),
            ("blank", "EtgMultiplayerBlanks.cs", blank_admission_state,
             "original_admit_before_queue_refusal", "retry_safe_blank_admission_only"),
        ):
            before = rule((args.before / name).read_text(encoding="utf-8-sig"))
            current = rule((args.current / name).read_text(encoding="utf-8-sig"))
            assert before["state"] == old and current["state"] == new
            assert current["verificationCeiling"] == "source_evidence"
            report[field] = {"before": before, "current": current}
        runs = [read_run(args.before_run.resolve(), args.before, 42),
                read_run(args.after_run.resolve(), args.current, 0)]
        assert [name for _, name in runs[0]["cases"]] == [name for _, name in runs[1]["cases"]]
        before_inputs, after_inputs = [
            {Path(row["path"]).name: row["sha256"] for row in run["raw"]["inputs"]} for run in runs]
        changed = {"EtgMultiplayerReliableStream.cs", "EtgMultiplayerBlanks.cs"}
        assert before_inputs.keys() == after_inputs.keys()
        assert {name for name in before_inputs if before_inputs[name] != after_inputs[name]} == changed
        before_sources = {path.name: identity(path) for path in args.before.glob("*.cs")}
        after_sources = {path.name: identity(path) for path in args.current.glob("*.cs")}
        assert before_sources.keys() == after_sources.keys() and len(after_sources) == 277
        assert {name for name in before_sources if before_sources[name]["sha256"] !=
                after_sources[name]["sha256"]} == changed
        build = json.loads(args.build.read_text(encoding="utf-8-sig"))
        assert build["compileExit"] == 0 and len(build["sources"]) == 277
        for row in [*build["sources"], *build["references"], build["compiler"],
                    build["response"], build["artifact"], build["log"]]:
            verify(row)
        assert {Path(row["path"]).resolve() for row in build["sources"]} == set((project / "src").glob("*.cs"))
        report.update(runs=runs, build=identity(args.build), checks=COUNT, beforeFailures=42,
                      afterFailures=0, protocol=125, protocolUnchanged=True, productSourceCount=277,
                      beforeSources=before_sources, afterSources=after_sources)
        report["compiledMutations"] = mutations(runs[1]["raw"], args.out)
        report["passed"] = True
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        with (args.out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
        print(json.dumps({key: report.get(key) for key in ("passed", "checks", "beforeFailures", "afterFailures", "error")}))


if __name__ == "__main__":
    main()
