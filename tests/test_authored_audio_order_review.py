"""Verify matched actual-hook regressions and compiled ordering counterexamples."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from review import audio_order_state

COUNT = 187


def read_run(directory, source, failures):
    result = json.loads((directory / "result.json").read_text(encoding="utf-8-sig"))
    assert result["compileExit"] == result["nativeCompileExit"] == result["nativeExit"] == 0
    assert result["testExit"] == bool(failures) and result["nativeUnityExecution"] is False
    assert Path(result["source"]).resolve() == source.resolve()
    for row in result["hashes"]:
        verify(row)
    log = (directory / "run.log").read_text(encoding="utf-8-sig")
    cases = re.findall(r"^(PASS|FAIL) (\S+)", log, re.MULTILINE)
    assert len(cases) == len({name for _, name in cases}) == COUNT
    assert sum(state == "FAIL" for state, _ in cases) == failures
    assert f"SUMMARY checks={COUNT} failures={failures} nativeUnityExecution=false" in log
    assert all(state == "PASS" for state, name in cases if not name.startswith("order-"))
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
    with Path(manifest["output"]["path"]).open(encoding="utf-8-sig", newline="") as stream:
        assert span in stream.read()
    return {"manifest": identity(directory / "result.json"), "raw": result, "cases": cases,
            "extraction": identity(directory / "inputs/ProductHook.cs.identity.json")}


def mutations(result, out):
    command = result["command"]
    capture = next(Path(arg) for arg in command if arg.endswith("\\EtgMultiplayerAuthoredAudioCapture.cs"))
    changes = [
        ("return-order-number", "new AuthoredAudioObservation { sequence = sequence,",
         "new AuthoredAudioObservation { sequence = ++authoredAudioSequence,", "order-hook-entry-before-nested-return-1"),
        ("append-without-order", "while (position > 0)", "while (false)", "order-three-deep-entry-not-unwind"),
        ("reversed-comparison", "authoredAudioObservations[previous].sequence < sequence",
         "authoredAudioObservations[previous].sequence > sequence", "order-ring-head-nested-insert-254"),
        ("late-outer-evicts-newer", "if (sequence < authoredAudioObservations[authoredAudioObservationHead].sequence) return;",
         "if (false) return;", "order-late-outer-keeps-newest-invocations-300"),
        ("inflight-copy-visible", "if (authoredAudioPostsInFlight != 0) return new AuthoredAudioObservation[0];",
         "", "order-copy-does-not-expose-unsettled-prefix"),
        ("inflight-not-released", "origin.plugin.authoredAudioPostsInFlight--;",
         "origin.plugin.authoredAudioPostsInFlight += 0;", "order-native-exception-reserves-id-and-unblocks-copy"),
        ("clear-active-stack", "authoredAudioObservationHead = authoredAudioObservationCount = 0;",
         "authoredAudioObservationHead = authoredAudioObservationCount = 0;\n            authoredAudioPostsInFlight = 0;",
         "order-nested-namespace-revokes-outer-clear"),
        ("clear-sequence-reuse", "authoredAudioObservationHead = authoredAudioObservationCount = 0;",
         "authoredAudioObservationHead = authoredAudioObservationCount = 0;\n            authoredAudioSequence = 0;",
         "order-nested-namespace-revokes-outer-clear"),
        ("last-reservation-refused", "|| sequence == 0)", "|| sequence == 0 || authoredAudioSequence == ulong.MaxValue)",
         "order-last-sequence-belongs-to-outer-reservation"),
        ("revoked-origin-accepted", "|| !object.ReferenceEquals(origin.lease, authoredAudioCaptureLease)",
         "", "order-nested-namespace-revokes-outer-clear"),
    ]
    text = capture.read_text(encoding="utf-8-sig")
    rows = []
    for label, old, new, expected in changes:
        assert text.count(old) == 1, (label, text.count(old))
        directory = out / label
        directory.mkdir()
        changed = directory / capture.name
        changed.write_text(text.replace(old, new), encoding="utf-8")
        dependencies = []
        for dependency in capture.parent.parent.glob("*.dll"):
            target = directory / dependency.name
            shutil.copy2(dependency, target)
            dependencies.append(identity(target))
        artifact = directory / "AudioOrderMutation.exe"
        assert command.count(str(capture)) == 1
        compile_command = [str(changed) if arg == str(capture) else "-out:" + str(artifact)
                           if arg.startswith("-out:") else arg for arg in command]
        compiled = subprocess.run(compile_command, capture_output=True, text=True, encoding="utf-8", timeout=60)
        compile_log = directory / "compile.log"
        compile_log.write_text(compiled.stdout + compiled.stderr, encoding="utf-8")
        assert compiled.returncode == 0, (label, compiled.stdout, compiled.stderr)
        run = subprocess.run([str(artifact)], capture_output=True, text=True, encoding="utf-8", timeout=60)
        log = directory / "run.log"
        log.write_text(run.stdout + run.stderr, encoding="utf-8")
        cases = re.findall(r"^(PASS|FAIL) (\S+)", run.stdout, re.MULTILINE)
        failures = sum(state == "FAIL" for state, _ in cases)
        assert run.returncode == 1 and len(cases) == len({name for _, name in cases}) == COUNT, (label, run.stdout)
        assert ("FAIL", expected) in cases, (label, expected, run.stdout)
        assert f"SUMMARY checks={COUNT} failures={failures} nativeUnityExecution=false" in run.stdout
        rows.append({"label": label, "command": compile_command, "compileExit": compiled.returncode,
                     "runCommand": [str(artifact)], "testExit": run.returncode, "failures": failures,
                     "expectedFailure": expected, "source": identity(changed), "artifact": identity(artifact),
                     "compileLog": identity(compile_log), "testLog": identity(log), "dependencies": dependencies})
    return rows


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "current", "before-run", "after-run", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    args.out.mkdir(parents=True, exist_ok=False)
    report = {"passed": False, "command": sys.argv, "nativeUnityExecution": False, "deployed": False,
              "audioItemsClosed": 0, "script": identity(__file__),
              "helper": identity(project / "tests/test_authored_audio_review.py"),
              "rule": identity(project / "tools/sync_audit/review.py")}
    try:
        name = "EtgMultiplayerAuthoredAudioCapture.cs"
        report["before"] = audio_order_state((args.before / name).read_text(encoding="utf-8-sig"))
        report["current"] = audio_order_state((args.current / name).read_text(encoding="utf-8-sig"))
        assert report["before"]["state"] == "original_native_return_order"
        assert report["current"]["state"] == "invocation_ordered_observations_only_transport_open"
        assert report["current"]["verificationCeiling"] == "source_evidence"
        runs = [read_run(args.before_run, args.before, 23), read_run(args.after_run, args.current, 0)]
        assert [name for _, name in runs[0]["cases"]] == [name for _, name in runs[1]["cases"]]
        protocol = "EtgMultiplayerProtocol.cs"
        assert (args.before / protocol).read_bytes() == (args.current / protocol).read_bytes()
        assert re.search(r"Revision\s*=\s*125\s*;", (args.current / protocol).read_text(encoding="utf-8-sig"))
        build = json.loads(args.build.read_text(encoding="utf-8-sig"))
        assert build["compileExit"] == 0 and len(build["sources"]) == 277
        for row in build["sources"] + build["references"]:
            verify(row)
        for name in ("compiler", "response", "artifact", "log"):
            verify(build[name])
        assert {Path(row["path"]).resolve() for row in build["sources"]} == set((project / "src").glob("*.cs"))
        before_names = {path.name for path in args.before.glob("*.cs")}
        assert before_names == {path.name for path in args.current.glob("*.cs")}
        assert {name for name in before_names if (args.before / name).read_bytes() !=
                (args.current / name).read_bytes()} == {"EtgMultiplayerAuthoredAudioCapture.cs"}
        report.update(runs=runs, build=identity(args.build), checks=COUNT, beforeFailures=23,
                      afterFailures=0, protocol=125, protocolUnchanged=True, productSourceCount=277,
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
