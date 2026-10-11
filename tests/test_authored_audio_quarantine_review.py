"""Bind quarantine suppression to actual compiled hooks and counterexamples."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from review import AUDIO_QUARANTINE_SHAPES, audio_quarantine_state


def read_run(directory, source, failures):
    result = json.loads((directory / "result.json").read_text(encoding="utf-8-sig"))
    assert result["compileExit"] == result["nativeCompileExit"] == result["nativeExit"] == 0
    assert result["testExit"] == (1 if failures else 0) and result["nativeUnityExecution"] is False
    assert Path(result["source"]).resolve() == source.resolve()
    for record in result["hashes"]:
        verify(record)
    log = (directory / "run.log").read_text(encoding="utf-8-sig")
    cases = re.findall(r"^(PASS|FAIL) (\S+)", log, re.MULTILINE)
    assert len(cases) == len({name for _, name in cases}) == 128
    assert sum(state == "FAIL" for state, _ in cases) == failures
    assert f"SUMMARY checks=128 failures={failures} nativeUnityExecution=false" in log
    assert "CASE_ERROR" not in log and "HOOK_ERROR" not in log
    assert sum(name.startswith("control-") and state == "PASS" for state, name in cases) == 5
    il = (directory / "native-il.log").read_text(encoding="utf-8-sig")
    assert "SUMMARY sites=3 failures=0 nativeUnityExecution=false" in il and "FAIL " not in il
    for site in range(1, 4):
        assert "PASS native-site-" + str(site) in il
    for path in (directory / "inputs").glob("EtgMultiplayer*.cs"):
        assert identity(path)["sha256"] == identity(source / path.name)["sha256"], path.name
    for name in ("AuthoredAudioCaptureTests.cs", "AuthoredAudioEmitterTests.cs", "AuthoredAudioQuarantineTests.cs",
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
    guard = AUDIO_QUARANTINE_SHAPES[0][2]
    native = "uint playingId = AkSoundEngine.PostEvent(eventName, emitter);"
    changes = [
        ("missing-gate", guard, "", "quarantine-installed-site-1-root"),
        ("all-roles-muted", "plugin != null && plugin.IsClient &&", "plugin != null &&",
         "quarantine-exception-host"),
        ("session-only", "plugin != null && plugin.IsClient &&",
         "plugin != null && plugin.IsClient && plugin.sessionStarted &&", "quarantine-before-session-start"),
        ("root-only", "owner = owner.parent)", "owner = null)", "quarantine-installed-site-1-child"),
        ("skip-source-root", "Transform owner = component.transform;", "Transform owner = component.transform.parent;",
         "quarantine-installed-site-1-root"),
        ("emitter-is-authority", "IsQuarantinedAuthoredAudioSource(source))",
         "IsQuarantinedAuthoredAudioSource(emitter.transform))", "quarantine-source-not-emitter-authority"),
        ("disabled-marker-ignored", "owner.GetComponent<NativeEnemyQuarantine>() != null",
         "owner.GetComponent<NativeEnemyQuarantine>() != null && owner.GetComponent<NativeEnemyQuarantine>().enabled",
         "quarantine-disabled-marker-still-owns-suppression"),
        ("false-playing-id", guard, guard.replace("return 0;", "return 42;"),
         "quarantine-invalid-playing-id-without-native"),
        ("unmarked-muted", "return true;\n            return false;", "return true;\n            return true;",
         "quarantine-unmarked-enemy-unchanged"),
        ("null-plugin-dereference", "plugin != null && plugin.IsClient &&", "plugin.IsClient &&",
         "quarantine-exception-no-plugin"),
    ]
    text = capture.read_text(encoding="utf-8-sig")
    variants = []
    for label, old, new, expected in changes:
        assert text.count(old) == 1, (label, text.count(old))
        variants.append((label, text.replace(old, new), expected))
    assert text.count(guard) == text.count(native) == 1
    variants.append(("gate-after-native", text.replace(guard, "").replace(native, native + "\n            " + guard),
                     "quarantine-installed-site-1-root"))
    rows = []
    for label, changed_text, expected in variants:
        directory = out / label
        directory.mkdir()
        changed = directory / capture.name
        changed.write_text(changed_text, encoding="utf-8")
        dependencies = []
        for dependency in capture.parent.parent.glob("*.dll"):
            target = directory / dependency.name
            shutil.copy2(dependency, target)
            dependencies.append(identity(target))
        artifact = directory / "AuthoredAudioQuarantineMutation.exe"
        assert command.count(str(capture)) == 1
        compile_command = [str(changed) if arg == str(capture) else "-out:" + str(artifact)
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
        assert run.returncode == 1 and len(cases) == len({name for _, name in cases}) == 128, (label, run.stdout)
        assert ("FAIL", expected) in cases, (label, expected, run.stdout)
        assert f"SUMMARY checks=128 failures={failures} nativeUnityExecution=false" in run.stdout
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
        report["before"] = audio_quarantine_state((args.before / name).read_text(encoding="utf-8-sig"))
        report["current"] = audio_quarantine_state((args.current / name).read_text(encoding="utf-8-sig"))
        assert report["before"]["state"] == "original_quarantined_source_posts_native_audio"
        assert report["current"]["state"] == "client_quarantine_source_suppression_only"
        assert report["current"]["verificationCeiling"] == "source_evidence"
        runs = [read_run(args.before_run, args.before, 13), read_run(args.after_run, args.current, 0)]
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
        assert before_names == after_names
        assert {name for name in before_names if (args.before / name).read_bytes() !=
                (args.current / name).read_bytes()} == {"EtgMultiplayerAuthoredAudioCapture.cs"}
        report.update(runs=runs, build=identity(args.build), checks=128, beforeFailures=13,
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
