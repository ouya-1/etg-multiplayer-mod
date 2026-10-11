"""Verify actual emitter capture and compiled counterexamples, not playback."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from review import AUDIO_CAPTURE_SHAPES, AUDIO_OWNER_SHAPES, AUDIO_EMITTER_SHAPES, audio_emitter_state


def read_sources(directory):
    return {name: (directory / name).read_text(encoding="utf-8-sig")
            for name in set(AUDIO_CAPTURE_SHAPES) | set(AUDIO_OWNER_SHAPES) | set(AUDIO_EMITTER_SHAPES)
            if (directory / name).exists()}


def read_run(directory, source, failures):
    path = directory / "result.json"
    result = json.loads(path.read_text(encoding="utf-8-sig"))
    assert result["compileExit"] == result["nativeCompileExit"] == result["nativeExit"] == 0
    assert result["testExit"] == (1 if failures else 0) and result["nativeUnityExecution"] is False
    assert Path(result["source"]).resolve() == source.resolve()
    for record in result["hashes"]:
        verify(record)
    log = (directory / "run.log").read_text(encoding="utf-8-sig")
    assert f"SUMMARY checks=108 failures={failures} nativeUnityExecution=false" in log
    assert "CASE_ERROR" not in log and "HOOK_ERROR" not in log
    cases = re.findall(r"^(PASS|FAIL) (\S+)", log, re.MULTILINE)
    assert len(cases) == len({name for _, name in cases}) == 108
    assert sum(state == "FAIL" for state, _ in cases) == failures
    assert sum(name.startswith("control-") and state == "PASS" for state, name in cases) == 5
    il = (directory / "native-il.log").read_text(encoding="utf-8-sig")
    assert "SUMMARY sites=3 failures=0 nativeUnityExecution=false" in il and "FAIL " not in il
    for site in range(1, 4):
        assert "PASS native-site-" + str(site) in il
    for path in (directory / "inputs").glob("EtgMultiplayer*.cs"):
        assert identity(path)["sha256"] == identity(source / path.name)["sha256"], path.name
    for name in ("AuthoredAudioCaptureTests.cs", "AuthoredAudioEmitterTests.cs",
                 "AuthoredAudioNativeIlTests.cs", "test_authored_audio_capture.ps1"):
        assert identity(directory / "inputs" / name)["sha256"] == identity(project / "tests" / name)["sha256"]
    manifest = json.loads((directory / "inputs/ProductHook.cs.identity.json").read_text(encoding="utf-8-sig"))
    assert len(manifest["members"]) == 1
    for record in [manifest["extractor"], manifest["output"], *manifest["parser"]]:
        verify(record)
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
    tracker = next(Path(arg) for arg in command if arg.endswith("\\EtgMultiplayerAuthoredAudioEmitterLease.cs"))
    block = ("AuthoredAudioEmitterOwner emitterOwner = owner.state == null ? default(AuthoredAudioEmitterOwner)\n"
             "                : CaptureAuthoredAudioEmitterOwner(emitter);")
    native = "uint playingId = AkSoundEngine.PostEvent(eventName, emitter);"
    changes = [
        ("capture-after-native", capture, block + "\n            " + native,
         native + "\n            " + block, "emitter-during-cycle"),
        ("post-return-ignores-lifetime", capture,
         "|| (emitterOwner.lease != null && !AuthoredAudioEmitterOwnerCurrent(emitterOwner, emitter))", "",
         "emitter-during-cycle"),
        ("retained-copy-ignores-lifetime", capture,
         "AuthoredAudioEmitterOwnerCurrent(copy[i].emitterOwner, copy[i].emitter)", "true",
         "emitter-retained-cycle"),
        ("ignore-token", capture, "object.ReferenceEquals(owner.tracker.CurrentLease, owner.lease)", "true",
         "emitter-during-cycle"),
        ("inactive-token-still-valid", tracker, "isActiveAndEnabled ? lease : null", "lease",
         "emitter-disabled-component-cannot-capture-new-post"),
        ("reparent-keeps-token", tracker, "private void OnTransformParentChanged() { lease = new object(); }",
         "private void OnTransformParentChanged() { }", "emitter-during-reparent"),
        ("pool-cycle-keeps-token", tracker,
         "private void OnEnable() { lease = new object(); }\n        private void OnDisable() { lease = new object(); }",
         "private void OnEnable() { }\n        private void OnDisable() { }", "emitter-new-lease-same-object-same-playing-id"),
        ("instrument-unregistered-source", capture, "emitterOwner = owner.state == null ?", "emitterOwner = false ?",
         "emitter-no-instrumentation-unregistered"),
        ("forget-frozen-token", capture, "emitterOwner = emitterOwner };",
         "emitterOwner = default(AuthoredAudioEmitterOwner) };", "emitter-new-lease-same-object-same-playing-id"),
        ("track-other-emitter", capture, ": CaptureAuthoredAudioEmitterOwner(emitter);",
         ": CaptureAuthoredAudioEmitterOwner(new GameObject());", "emitter-new-lease-same-object-same-playing-id"),
        ("attachment-error-blocks-native", capture, "catch (Exception) { return default(AuthoredAudioEmitterOwner); }",
         "catch (Exception) { throw; }", "emitter-unavailable-attachment-failure"),
        ("never-attach-tracker", capture, "tracker = emitter.AddComponent<AuthoredAudioEmitterLease>();",
         "tracker = null;", "emitter-new-lease-same-object-same-playing-id"),
    ]
    rows = []
    for label, path, old, new, expected in changes:
        text = path.read_text(encoding="utf-8-sig")
        assert text.count(old) == 1, (label, text.count(old))
        directory = out / label
        directory.mkdir()
        changed = directory / path.name
        changed.write_text(text.replace(old, new), encoding="utf-8")
        dependencies = []
        for dependency in path.parent.parent.glob("*.dll"):
            target = directory / dependency.name
            shutil.copy2(dependency, target)
            dependencies.append(identity(target))
        artifact = directory / "AuthoredAudioEmitterMutation.exe"
        assert command.count(str(path)) == 1
        compile_command = [str(changed) if arg == str(path) else "-out:" + str(artifact)
                           if arg.startswith("-out:") else arg for arg in command]
        compiled = subprocess.run(compile_command, capture_output=True, text=True, encoding="utf-8", check=False)
        compile_log = directory / "compile.log"
        compile_log.write_text(compiled.stdout + compiled.stderr, encoding="utf-8")
        assert compiled.returncode == 0, (label, compiled.stdout, compiled.stderr)
        run = subprocess.run([str(artifact)], capture_output=True, text=True, encoding="utf-8", check=False)
        log = directory / "run.log"
        log.write_text(run.stdout + run.stderr, encoding="utf-8")
        cases = re.findall(r"^(PASS|FAIL) (\S+)", run.stdout, re.MULTILINE)
        failures = sum(state == "FAIL" for state, _ in cases)
        assert run.returncode == 1 and len(cases) == len({name for _, name in cases}) == 108, (label, run.stdout)
        assert ("FAIL", expected) in cases, (label, expected, run.stdout)
        assert f"SUMMARY checks=108 failures={failures} nativeUnityExecution=false" in run.stdout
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
        before, current = read_sources(args.before), read_sources(args.current)
        report["before"] = audio_emitter_state(before)
        report["current"] = audio_emitter_state(current)
        assert report["before"]["state"] == "original_roster_without_emitter_lease"
        assert report["current"]["state"] == "emitter_lifetime_lease_only_transport_open"
        assert report["current"]["verificationCeiling"] == "source_evidence"
        runs = [read_run(args.before_run, args.before, 20), read_run(args.after_run, args.current, 0)]
        assert [name for _, name in runs[0]["cases"]] == [name for _, name in runs[1]["cases"]]
        protocol = "EtgMultiplayerProtocol.cs"
        assert (args.before / protocol).read_bytes() == (args.current / protocol).read_bytes()
        assert re.search(r"Revision\s*=\s*125\s*;", (args.current / protocol).read_text(encoding="utf-8-sig"))
        build = json.loads(args.build.read_text(encoding="utf-8-sig"))
        assert build["compileExit"] == 0 and len(build["sources"]) == 277
        for record in build["sources"] + build["references"]:
            verify(record)
        for name in ("compiler", "response", "artifact", "log"):
            verify(build[name])
        assert {Path(row["path"]).resolve() for row in build["sources"]} == set((project / "src").glob("*.cs"))
        before_names = {path.name for path in args.before.glob("*.cs")}
        after_names = {path.name for path in args.current.glob("*.cs")}
        assert after_names - before_names == {"EtgMultiplayerAuthoredAudioEmitterLease.cs"}
        assert before_names - after_names == set()
        assert {name for name in before_names if (args.before / name).read_bytes() !=
                (args.current / name).read_bytes()} == {"EtgMultiplayerAuthoredAudioCapture.cs"}
        report.update(runs=runs, build=identity(args.build), checks=108, beforeFailures=20,
                      afterFailures=0, protocol=125, protocolUnchanged=True, productSourceCount=277,
                      nativeIlSites=3, nativeControls=5)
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
