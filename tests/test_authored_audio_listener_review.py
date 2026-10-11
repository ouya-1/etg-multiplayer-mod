"""Bind listener capture to compiled hooks, matched cases and native metadata."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from review import audio_listener_state


def read_run(directory, source, failures):
    result = json.loads((directory / "result.json").read_text(encoding="utf-8-sig"))
    assert result["compileExit"] == result["nativeCompileExit"] == result["nativeExit"] == 0
    assert result["testExit"] == (1 if failures else 0) and result["nativeUnityExecution"] is False
    assert Path(result["source"]).resolve() == source.resolve()
    for record in result["hashes"]:
        verify(record)
    log = (directory / "run.log").read_text(encoding="utf-8-sig")
    cases = re.findall(r"^(PASS|FAIL) (\S+)", log, re.MULTILINE)
    assert len(cases) == len({name for _, name in cases}) == 163
    assert sum(state == "FAIL" for state, _ in cases) == failures
    assert f"SUMMARY checks=163 failures={failures} nativeUnityExecution=false" in log
    assert "CASE_ERROR" not in log and "HOOK_ERROR" not in log
    assert sum(name.startswith("control-") and state == "PASS" for state, name in cases) == 5
    il = (directory / "native-il.log").read_text(encoding="utf-8-sig")
    assert "SUMMARY sites=4 failures=0 nativeUnityExecution=false" in il and "FAIL " not in il
    for site in range(1, 5):
        assert "PASS native-site-" + str(site) in il
    assert "PASS native-listener-start-binding delegates=1 directCalls=1" in il
    for path in (directory / "inputs").glob("EtgMultiplayer*.cs"):
        assert identity(path)["sha256"] == identity(source / path.name)["sha256"], path.name
    for name in ("AuthoredAudioCaptureTests.cs", "AuthoredAudioEmitterTests.cs", "AuthoredAudioQuarantineTests.cs",
                 "AuthoredAudioListenerTests.cs", "AuthoredAudioNativeIlTests.cs", "test_authored_audio_capture.ps1"):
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
    changes = [
        ("listener-not-installed", "site <= 4; site++)\n                harmony.Patch",
         "site <= 3; site++)\n                harmony.Patch", "listener-installed-fourth-site"),
        ("listener-tagged-as-actor", "(OpCodes.Ldc_I4, (int)site)",
         "(OpCodes.Ldc_I4, site == 4 ? 3 : (int)site)", "listener-installed-fourth-site"),
        ("callback-animator-is-source", "new CodeInstruction(OpCodes.Ldarg_0)",
         "new CodeInstruction(site == 4 ? OpCodes.Ldarg_1 : OpCodes.Ldarg_0)",
         "listener-owner-bound-to-listener-not-callback-animator"),
        ("listener-owner-unbound", "return listener != null ? listener.aiActor : null;", "return null;",
         "listener-owner-bound-to-listener-not-callback-animator"),
        ("fourth-site-refused", "site < 1 || site > 4", "site < 1 || site > 3",
         "listener-installed-fourth-site"),
        ("actor-accepted-as-listener", ": !(source is AudioAnimatorListener))",
         ": !(source is AudioAnimatorListener) && !(source is AIActor))", "listener-source-type-gate-retained"),
        ("listener-quarantine-bypass", "plugin.IsClient && IsQuarantinedAuthoredAudioSource(source)",
         "plugin.IsClient && site != 4 && IsQuarantinedAuthoredAudioSource(source)", "listener-quarantine-root"),
        ("listener-native-muted-on-host", "uint playingId = AkSoundEngine.PostEvent(eventName, emitter);",
         "if (site == 4) return 0;\n            uint playingId = AkSoundEngine.PostEvent(eventName, emitter);",
         "listener-native-exception-host"),
        ("listener-native-double-post", "uint playingId = AkSoundEngine.PostEvent(eventName, emitter);",
         "if (site == 4) AkSoundEngine.PostEvent(eventName, emitter);\n            uint playingId = AkSoundEngine.PostEvent(eventName, emitter);",
         "listener-duplicate-tag-posts-each-native-row"),
        ("listener-post-owner-not-revalidated",
         "|| (owner.state != null && !AuthoredAudioEnemyOwnerCurrent(owner, source, site))",
         "|| (site != 4 && owner.state != null && !AuthoredAudioEnemyOwnerCurrent(owner, source, site))",
         "listener-reentrant-revocation-enable"),
        ("listener-retained-owner-not-revalidated",
         "&& AuthoredAudioEnemyOwnerCurrent(copy[i].owner, copy[i].source, copy[i].site)",
         "&& (copy[i].site == 4 || AuthoredAudioEnemyOwnerCurrent(copy[i].owner, copy[i].source, copy[i].site))",
         "listener-retained-revocation-enable"),
        ("listener-retained-emitter-not-revalidated",
         "if (AuthoredAudioEmitterOwnerCurrent(copy[i].emitterOwner, copy[i].emitter)",
         "if ((copy[i].site == 4 || AuthoredAudioEmitterOwnerCurrent(copy[i].emitterOwner, copy[i].emitter))",
         "listener-retained-revocation-emitter"),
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
        artifact = directory / "AuthoredAudioListenerMutation.exe"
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
        assert run.returncode == 1 and len(cases) == len({name for _, name in cases}) == 163, (label, run.stdout)
        assert ("FAIL", expected) in cases, (label, expected, run.stdout)
        assert f"SUMMARY checks=163 failures={failures} nativeUnityExecution=false" in run.stdout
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
        report["before"] = audio_listener_state((args.before / name).read_text(encoding="utf-8-sig"))
        report["current"] = audio_listener_state((args.current / name).read_text(encoding="utf-8-sig"))
        assert report["before"]["state"] == "original_listener_bypasses_authored_audio_boundary"
        assert report["current"]["state"] == "listener_callback_audio_boundary_only_transport_open"
        assert report["current"]["verificationCeiling"] == "source_evidence"
        runs = [read_run(args.before_run, args.before, 28), read_run(args.after_run, args.current, 0)]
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
        report.update(runs=runs, build=identity(args.build), checks=163, beforeFailures=28,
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
