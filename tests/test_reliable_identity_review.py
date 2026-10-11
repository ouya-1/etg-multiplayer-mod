"""Bind receiver/caller regressions to full sources and compiled counterexamples."""
import argparse
import json
from pathlib import Path
import re
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from review import reliable_identity_state, blank_payload_state

COUNT = 165


def read_run(directory, source, failures):
    result = json.loads((directory / "result.json").read_text(encoding="utf-8-sig"))
    assert result["compileExit"] == 0 and result["testExit"] == bool(failures)
    assert result["gameLaunched"] is False and result["deployed"] is False
    assert Path(result["source"]).resolve() == source.resolve()
    for row in [*result["inputs"], *result["artifacts"], result["compiler"]]:
        verify(row)
    for row in result["inputs"]:
        assert identity(directory / Path(row["path"]).name)["sha256"] == row["sha256"]
    log = (directory / "tests.log").read_text(encoding="utf-8-sig")
    cases = re.findall(r"^(PASS|FAIL) (\S+)", log, re.MULTILINE)
    assert len(cases) == len({name for _, name in cases}) == COUNT
    assert sum(state == "FAIL" for state, _ in cases) == failures
    assert f"CHECKS={COUNT} FAILURES={failures}" in log
    assert ("PASS", "existing-r2-contracts") in cases
    manifest = json.loads((directory / "ReliableIdentityCallers.cs.identity.json").read_text(encoding="utf-8-sig"))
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
    command = result["compileCommand"]
    expected = {"EtgMultiplayerProtocol.cs", "EtgMultiplayerReliableStream.cs",
                "EtgMultiplayerRecoveryReadiness.cs", "EtgMultiplayerDeathStreamWire.cs",
                "ReliableIdentityTests.cs", "ReliableIdentityCallerTests.cs", "R2ContractTests.cs",
                "R2LegacyV17Reference.cs", "ReliableIdentityCallers.cs", "BlankPayloadTests.cs"}
    assert {Path(arg).name for arg in command if arg.endswith(".cs")} == expected
    assert all(Path(arg).parent == directory.resolve() for arg in command if arg.endswith(".cs"))
    return {"manifest": identity(directory / "result.json"), "raw": result, "cases": cases,
            "extraction": identity(directory / "ReliableIdentityCallers.cs.identity.json")}


def mutations(result, out):
    command = result["compileCommand"]
    source = next(Path(arg) for arg in command if arg.endswith("\\EtgMultiplayerReliableStream.cs"))
    text = source.read_text(encoding="utf-8-sig")
    changes = [
        ("terminal-key-ignored", "!decidedSlot.Key.Equals(key) || decidedSlot.PayloadHash != payloadHash",
         "decidedSlot.PayloadHash != payloadHash", "cached-Executed-conflict-0"),
        ("terminal-hash-ignored", "!decidedSlot.Key.Equals(key) || decidedSlot.PayloadHash != payloadHash",
         "!decidedSlot.Key.Equals(key)", "caller-host-terminal-conflict"),
        ("live-key-ignored", "!existing.Key.Equals(key) || existing.PayloadHash != payloadHash",
         "existing.PayloadHash != payloadHash", "slot-Accepted-conflict-3"),
        ("live-hash-ignored", "!existing.Key.Equals(key) || existing.PayloadHash != payloadHash",
         "!existing.Key.Equals(key)", "caller-host-live-conflict"),
        ("cache-identity-discarded", "decided[seq] = slot;",
         "decided[seq] = new Slot { State = slot.State };", "cached-Executed-exact-retry"),
        ("unbound-hole-duplicate", "decided.TryGetValue(seq, out decidedSlot) && decidedSlot.Key.IsValid",
         "decided.TryGetValue(seq, out decidedSlot)", "missing-head-has-no-request-identity"),
        ("terminal-identity-guard-bypassed",
         "!decidedSlot.Key.Equals(key) || decidedSlot.PayloadHash != payloadHash", "false",
         "caller-death-terminal-conflict"),
        ("duplicate-state-lost", "result.State = decidedSlot.State;", "result.State = TxnState.Unknown;",
         "caller-host-terminal-exact-retry"),
        ("cache-too-small", "public const int RecentResults = 256;", "public const int RecentResults = 255;",
         "retained-oldest-retry"),
        ("clear-keeps-identity", "            decided.Clear();", "",
         "clear-releases-identity"),
    ]
    start = text.index("            // An occupied sequence")
    middle = text.index("            // Business de-duplication", start)
    end = text.index("            // 4) Window", middle)
    changes.append(("business-index-first", text[start:end], text[middle:end] + text[start:middle],
                    "slot-Accepted-crossed-known-key"))
    variants = [(source, text, change) for change in changes]
    callers = next(Path(arg) for arg in command if arg.endswith("\\ReliableIdentityCallers.cs"))
    caller_text = callers.read_text(encoding="utf-8-sig")
    blank_changes = [
        ("capability-revision-omitted", "int i = BlankCapabilityRevisionOffset;", "int i = BlankCapabilityCountOffset;",
         "blank-host-Executed-capability-28"),
        ("capability-count-omitted", "i <= BlankCapabilityCountOffset;", "i < BlankCapabilityCountOffset;",
         "blank-hash-field-32"),
        ("capability-ids-omitted", "i < BlankCapabilityIdsOffset + count * 4;", "i < BlankCapabilityIdsOffset;",
         "blank-host-Accepted-capability-36"),
        ("last-capability-omitted", "(BlankDatagramSize - BlankCapabilityIdsOffset) / 4);", "3);",
         "blank-host-Aborted-capability-48"),
        ("unused-capabilities-hashed", "i < BlankCapabilityIdsOffset + count * 4;", "i < BlankDatagramSize;",
         "blank-hash-unused-capability-slots"),
        ("reserved-bytes-hashed", "i <= BlankCapabilityCountOffset;", "i < BlankCapabilityIdsOffset;",
         "blank-hash-nonpayload-exceptions"),
        ("request-slot-hashed", "if ((packet[6] & BlankFlagRelay) != 0) hash =", "hash =",
         "blank-hash-nonpayload-exceptions"),
        ("relay-slot-omitted", "if ((packet[6] & BlankFlagRelay) != 0) hash =", "if (false) hash =",
         "blank-relay-terminal-origin-conflict"),
        ("trailing-bytes-hashed", "return hash == 0u ? 1u : hash;",
         "for (int i = BlankDatagramSize; i < packet.Length; i++) hash = (hash ^ packet[i]) * 16777619u;\n"
         "            return hash == 0u ? 1u : hash;", "blank-hash-trailing-exception"),
    ]
    variants += [(callers, caller_text, change) for change in blank_changes]
    rows = []
    for source, text, (label, old, new, expected) in variants:
        assert text.count(old) == 1, (label, text.count(old))
        directory = out / label
        directory.mkdir()
        changed = directory / source.name
        changed.write_text(text.replace(old, new), encoding="utf-8")
        artifact = directory / "ReliableIdentityMutation.exe"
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
        run = subprocess.run(run_command, capture_output=True, text=True, encoding="utf-8", timeout=60)
        log = directory / "tests.log"
        log.write_text(run.stdout + run.stderr, encoding="utf-8")
        cases = re.findall(r"^(PASS|FAIL) (\S+)", run.stdout, re.MULTILINE)
        failures = sum(state == "FAIL" for state, _ in cases)
        assert run.returncode == 1 and len(cases) == len({name for _, name in cases}) == COUNT, (label, run.stdout)
        assert ("FAIL", expected) in cases, (label, expected, run.stdout)
        rows.append({"label": label, "command": compile_command, "compileExit": compiled.returncode,
                     "runCommand": run_command, "testExit": run.returncode, "failures": failures,
                     "expectedFailure": expected, "source": identity(changed), "artifact": identity(artifact),
                     "compileLog": identity(compile_log), "testLog": identity(log),
                     "compileStdout": identity(stdout), "compileStderr": identity(stderr)})
    return rows


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "blank-before", "current", "before-run", "blank-before-run", "after-run", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=False)
    report = {"passed": False, "command": sys.argv, "nativeExecuted": False, "deployed": False,
              "itemsClosed": 0, "script": identity(__file__),
              "helper": identity(project / "tests/test_authored_audio_review.py"),
              "rule": identity(project / "tools/sync_audit/review.py")}
    try:
        name = "EtgMultiplayerReliableStream.cs"
        report["before"] = reliable_identity_state((args.before / name).read_text(encoding="utf-8-sig"))
        report["current"] = reliable_identity_state((args.current / name).read_text(encoding="utf-8-sig"))
        assert report["before"]["state"] == "original_sequence_only_terminal_identity"
        assert report["current"]["state"] == "retained_request_identity_only"
        assert report["current"]["verificationCeiling"] == "source_evidence"
        blank_name = "EtgMultiplayerBlanks.cs"
        report["blankBefore"] = blank_payload_state((args.blank_before / blank_name).read_text(encoding="utf-8-sig"))
        report["blankCurrent"] = blank_payload_state((args.current / blank_name).read_text(encoding="utf-8-sig"))
        assert report["blankBefore"]["state"] == "original_blank_capability_hash_omission"
        assert report["blankCurrent"]["state"] == "blank_semantic_payload_hash_only"
        assert report["blankCurrent"]["verificationCeiling"] == "source_evidence"
        runs = [read_run(args.before_run.resolve(), args.before, 103),
                read_run(args.blank_before_run.resolve(), args.blank_before, 50),
                read_run(args.after_run.resolve(), args.current, 0)]
        assert all([name for _, name in run["cases"]] == [name for _, name in runs[0]["cases"]] for run in runs)
        frozen_inputs = {Path(row["path"]).name: row["sha256"] for row in runs[0]["raw"]["inputs"]}
        middle_inputs = {Path(row["path"]).name: row["sha256"] for row in runs[1]["raw"]["inputs"]}
        current_inputs = {Path(row["path"]).name: row["sha256"] for row in runs[2]["raw"]["inputs"]}
        assert {name for name in frozen_inputs if frozen_inputs[name] != current_inputs[name]} == {
            "EtgMultiplayerReliableStream.cs", "EtgMultiplayerBlanks.cs"}
        assert {name for name in middle_inputs if middle_inputs[name] != current_inputs[name]} == {blank_name}
        assert all(state == "PASS" for state, name in runs[1]["cases"] if not name.startswith("blank-"))
        protocol = "EtgMultiplayerProtocol.cs"
        assert (args.before / protocol).read_bytes() == (args.current / protocol).read_bytes()
        build = json.loads(args.build.read_text(encoding="utf-8-sig"))
        assert build["compileExit"] == 0 and len(build["sources"]) == 277
        for row in [*build["sources"], *build["references"], build["compiler"],
                    build["response"], build["artifact"], build["log"]]:
            verify(row)
        assert {Path(row["path"]).resolve() for row in build["sources"]} == set((project / "src").glob("*.cs"))
        names = {path.name for path in args.before.glob("*.cs")}
        assert names == {path.name for path in args.current.glob("*.cs")}
        assert {name for name in names if (args.before / name).read_bytes() !=
                (args.current / name).read_bytes()} == {"EtgMultiplayerReliableStream.cs", blank_name}
        assert names == {path.name for path in args.blank_before.glob("*.cs")}
        assert {name for name in names if (args.blank_before / name).read_bytes() !=
                (args.current / name).read_bytes()} == {blank_name}
        report.update(runs=runs, build=identity(args.build), checks=COUNT, beforeFailures=103,
                      blankBeforeFailures=50,
                      afterFailures=0, protocol=125, protocolUnchanged=True, productSourceCount=277)
        report["compiledMutations"] = mutations(runs[2]["raw"], args.out)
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
