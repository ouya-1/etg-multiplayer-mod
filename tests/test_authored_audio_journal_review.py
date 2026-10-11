"""Bind the actual hooked capture path, journal and compiled negative controls."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from review import audio_journal_state

COUNT = 216
CAPTURE = "EtgMultiplayerAuthoredAudioCapture.cs"
JOURNAL = "EtgMultiplayerAuthoredAudioJournal.cs"


def cases_from(log, failures):
    cases = re.findall(r"^(PASS|FAIL) (\S+)", log, re.MULTILINE)
    assert len(cases) == len({name for _, name in cases}) == COUNT
    assert sum(state == "FAIL" for state, _ in cases) == failures
    assert f"SUMMARY checks={COUNT} failures={failures} nativeUnityExecution=false" in log
    return cases


def read_run(directory, source, failures):
    result = json.loads((directory / "result.json").read_text(encoding="utf-8-sig"))
    assert result["compileExit"] == result["nativeCompileExit"] == result["nativeExit"] == 0
    assert result["testExit"] == bool(failures) and result["nativeUnityExecution"] is False
    assert Path(result["source"]).resolve() == source.resolve()
    for row in result["hashes"]:
        verify(row)
    cases = cases_from((directory / "run.log").read_text(encoding="utf-8-sig"), failures)
    assert all(state == "PASS" for state, name in cases if not name.startswith("journal-"))
    il = (directory / "native-il.log").read_text(encoding="utf-8-sig")
    assert "SUMMARY sites=4 failures=0 nativeUnityExecution=false" in il and "FAIL " not in il
    assert all(f"PASS native-site-{site} " in il for site in range(1, 5))
    assert "PASS native-listener-start-binding delegates=1 directCalls=1" in il
    for path in (directory / "inputs").glob("EtgMultiplayer*.cs"):
        assert identity(path)["sha256"] == identity(source / path.name)["sha256"]
    for path in (directory / "inputs").glob("AuthoredAudio*Tests.cs"):
        assert identity(path)["sha256"] == identity(project / "tests" / path.name)["sha256"]
    assert identity(directory / "inputs/test_authored_audio_capture.ps1")["sha256"] == identity(
        project / "tests/test_authored_audio_capture.ps1")["sha256"]
    manifest = json.loads((directory / "inputs/ProductHook.cs.identity.json").read_text(encoding="utf-8-sig"))
    assert len(manifest["members"]) == 1
    for row in [manifest["extractor"], manifest["output"], *manifest["parser"]]:
        verify(row)
    member = manifest["members"][0]
    assert member["member"] == "EnemyEnableHook"
    assert identity(member["source"])["sha256"] == member["sha256"]
    assert Path(member["source"]).resolve() == (directory / "inputs/EtgMultiplayerMod.cs").resolve()
    with Path(member["source"]).open(encoding="utf-8-sig", newline="") as stream:
        text = stream.read().encode("utf-16-le")
    span = text[member["start"] * 2:(member["start"] + member["length"]) * 2].decode("utf-16-le")
    prefix = ("using System;\nusing System.Collections.Generic;\nusing System.Text;\nusing UnityEngine;\n"
              "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {\n")
    with Path(manifest["output"]["path"]).open(encoding="utf-8-sig", newline="") as stream:
        assert stream.read() == prefix + span + "\n} }\n"
    compiled = [Path(arg).resolve() for arg in result["command"] if arg.endswith(".cs")]
    names = {CAPTURE, "EtgMultiplayerAuthoredAudioEmitterLease.cs", "ProductHook.cs",
             "AuthoredAudioCaptureTests.cs", "AuthoredAudioEmitterTests.cs", "AuthoredAudioQuarantineTests.cs",
             "AuthoredAudioListenerTests.cs", "AuthoredAudioOrderTests.cs", "AuthoredAudioJournalTests.cs"}
    if (source / JOURNAL).exists():
        names.add(JOURNAL)
    assert len(compiled) == len(names) and {path.name for path in compiled} == names
    assert all(path.parent == (directory / "inputs").resolve() for path in compiled)
    assert "-define:AUTHORED_AUDIO_JOURNAL" in result["command"]
    return {"manifest": identity(directory / "result.json"), "raw": result, "cases": cases,
            "extraction": identity(directory / "inputs/ProductHook.cs.identity.json")}


def mutations(result, out):
    changes = [
        ("no-reservation", CAPTURE, "journal.Reserve(sequence);", "journal.Count.ToString();",
         "journal-native-records-survive-ring-overwrite-1"),
        ("no-completion", CAPTURE, "authoredAudioJournal.Complete(sequence, observation);",
         "authoredAudioJournal.Count.ToString();", "journal-native-records-survive-ring-overwrite-1"),
        ("no-finally-cancel", CAPTURE, "if (journal != null) journal.Cancel(sequence);", "",
         "journal-native-exception-cancels-reservation-not-inner"),
        ("unbound-owner-admitted", CAPTURE, "journal != null && owner.state != null && emitterOwner.lease != null",
         "journal != null", "journal-explicit-nonadmission-unbound"),
        ("no-old-scope-invalidation", CAPTURE, "authoredAudioJournal.Invalidate();", "",
         "journal-namespace-renewal-fences-inflight-completion-clear"),
        ("too-small-ring", JOURNAL, "Capacity = 1024", "Capacity = 256",
         "journal-native-records-survive-ring-overwrite-257"),
        ("no-overflow-gap", JOURNAL, "if (!NeedsBaseline) FirstMissingSequence = sequence;",
         "if (false) FirstMissingSequence = sequence;", "journal-overflow-retains-prefix-and-latches-exact-gap"),
        ("replace-first-gap", JOURNAL, "if (!NeedsBaseline) FirstMissingSequence = sequence;",
         "FirstMissingSequence = sequence;", "journal-overflow-retains-prefix-and-latches-exact-gap"),
        ("no-exhaustion-flag", JOURNAL, "SequenceExhausted = true;", "",
         "journal-sequence-exhaustion-does-not-wrap-or-hide-gap"),
        ("complete-rewrite", JOURNAL, "if (invalidated || !positions.TryGetValue(sequence, out index) || entries[index].State != 1)\n                return false;\n            entries[index].Value",
         "if (invalidated || !positions.TryGetValue(sequence, out index))\n                return false;\n            entries[index].Value",
         "journal-ack-cannot-skip-head-or-rewrite-committed-record"),
        ("cancel-completed", JOURNAL, "if (invalidated || !positions.TryGetValue(sequence, out index) || entries[index].State != 1)\n                return false;\n            entries[index].State = 3;",
         "if (invalidated || !positions.TryGetValue(sequence, out index))\n                return false;\n            entries[index].State = 3;",
         "journal-ack-cannot-skip-head-or-rewrite-committed-record"),
        ("expose-reserved", JOURNAL, "if (invalidated || count == 0 || entries[head].State != 2) return false;",
         "if (invalidated || count == 0) return false;", "journal-reserve-before-native-preserves-nested-prefix-1"),
        ("ack-wrong-head", JOURNAL, "|| entries[head].Sequence != sequence", "|| false",
         "journal-ack-cannot-skip-head-or-rewrite-committed-record"),
        ("ack-reserved", JOURNAL, "if (invalidated || count == 0 || entries[head].State != 2\n",
         "if (invalidated || count == 0\n", "journal-reserved-head-cannot-be-acknowledged"),
        ("skip-next-complete", JOURNAL, "while (count > 0 && entries[head].State == 3)",
         "while (count > 0 && entries[head].State != 1)", "journal-native-records-survive-ring-overwrite-256"),
    ]
    rows = []
    for label, name, old, new, expected in changes:
        source = next(Path(arg) for arg in result["command"] if arg.endswith("\\" + name))
        text = source.read_text(encoding="utf-8-sig")
        assert text.count(old) == 1, (label, text.count(old))
        directory = out / label
        directory.mkdir()
        changed = directory / name
        changed.write_text(text.replace(old, new), encoding="utf-8")
        dependencies = []
        for dependency in source.parent.parent.glob("*.dll"):
            target = directory / dependency.name
            shutil.copy2(dependency, target)
            dependencies.append(identity(target))
        artifact = directory / "AudioJournalMutation.exe"
        command = [str(changed) if arg == str(source) else "-out:" + str(artifact)
                   if arg.startswith("-out:") else arg for arg in result["command"]]
        compiled = subprocess.run(command, capture_output=True, timeout=60)
        compile_log = directory / "compile.log"
        compile_log.write_bytes(compiled.stdout + compiled.stderr)
        assert compiled.returncode == 0, (label, compiled.stdout, compiled.stderr)
        run = subprocess.run([str(artifact)], capture_output=True, timeout=60)
        stdout, stderr = directory / "stdout.bin", directory / "stderr.bin"
        stdout.write_bytes(run.stdout)
        stderr.write_bytes(run.stderr)
        log = directory / "run.log"
        log.write_bytes(run.stdout + run.stderr)
        output = run.stdout.decode("utf-8-sig")
        failures = len(re.findall(r"^FAIL ", output, re.MULTILINE))
        assert run.returncode == 1 and failures > 0, (label, output)
        cases = cases_from(output, failures)
        assert ("FAIL", expected) in cases, (label, expected, output)
        rows.append({"label": label, "command": command, "compileExit": compiled.returncode,
                     "runCommand": [str(artifact)], "testExit": run.returncode, "failures": failures,
                     "expectedFailure": expected, "source": identity(changed), "artifact": identity(artifact),
                     "compileLog": identity(compile_log), "testLog": identity(log), "dependencies": dependencies,
                     "stdout": identity(stdout), "stderr": identity(stderr)})
    return rows


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "current", "before-run", "after-run", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    args.out = args.out.resolve()
    args.out.mkdir(parents=True, exist_ok=False)
    report = {"passed": False, "command": sys.argv, "nativeUnityExecution": False, "deployed": False,
              "audioItemsClosed": 0, "script": identity(__file__),
              "helper": identity(project / "tests/test_authored_audio_review.py"),
              "rule": identity(project / "tools/sync_audit/review.py")}
    for key in ("script", "helper", "rule"):
        shutil.copyfile(report[key]["path"], args.out / Path(report[key]["path"]).name)
    try:
        report["before"] = audio_journal_state((args.before / CAPTURE).read_text(encoding="utf-8-sig"), "")
        report["current"] = audio_journal_state((args.current / CAPTURE).read_text(encoding="utf-8-sig"),
                                               (args.current / JOURNAL).read_text(encoding="utf-8-sig"))
        assert report["before"]["state"] == "original_lossy_observation_ring_only"
        assert report["current"]["state"] == "bounded_capture_handoff_only_transport_open"
        assert report["current"]["verificationCeiling"] == "source_evidence"
        runs = [read_run(args.before_run, args.before, 27), read_run(args.after_run, args.current, 0)]
        assert [name for _, name in runs[0]["cases"]] == [name for _, name in runs[1]["cases"]]
        protocol = "EtgMultiplayerProtocol.cs"
        assert (args.before / protocol).read_bytes() == (args.current / protocol).read_bytes()
        assert re.search(r"Revision\s*=\s*125\s*;", (args.current / protocol).read_text(encoding="utf-8-sig"))
        build = json.loads(args.build.read_text(encoding="utf-8-sig"))
        assert build["compileExit"] == 0 and len(build["sources"]) == 278
        for row in build["sources"] + build["references"]:
            verify(row)
        for name in ("compiler", "response", "artifact", "log"):
            verify(build[name])
        assert {Path(row["path"]).resolve() for row in build["sources"]} == set((project / "src").glob("*.cs"))
        before = {p.name: identity(p) for p in args.before.glob("*.cs")}
        current = {p.name: identity(p) for p in args.current.glob("*.cs")}
        assert len(before) == 277 and len(current) == 278
        assert set(current) - set(before) == {JOURNAL} and not set(before) - set(current)
        assert {name for name in before if before[name]["sha256"] != current[name]["sha256"]} == {CAPTURE}
        report.update(runs=runs, build=identity(args.build), checks=COUNT, beforeFailures=27,
                      afterFailures=0, protocol=125, protocolUnchanged=True, productSourceCount=278,
                      beforeSources=list(before.values()), currentSources=list(current.values()),
                      nativeIlSites=4, nativeControls=5, nativeListenerStartBinding=True)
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
