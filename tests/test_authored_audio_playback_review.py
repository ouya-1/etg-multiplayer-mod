"""Verify the exact playback product, frozen counterexamples and compiled mutations."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from test_authored_audio_transport_review import cases_from, read_route

sys.path.insert(0, str(project / "tools/sync_audit"))
from review import AUDIO_PLAYBACK_FILES, audio_playback_state

COUNT = 303
DELIVERY = "EtgMultiplayerAuthoredAudioDelivery.cs"
TRANSPORT = "EtgMultiplayerAuthoredAudioTransport.cs"
PLAYBACK = "EtgMultiplayerAuthoredAudioPlayback.cs"


def load(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"))


def read_run(directory, source, failures, recorded_source=None):
    result = load(directory / "result.json")
    assert result["compileExit"] == result["nativeCompileExit"] == result["nativeExit"] == 0
    assert result["testExit"] == bool(failures) and result["nativeUnityExecution"] is False
    assert Path(result["source"]).resolve() == (recorded_source or source).resolve()
    for row in result["hashes"]:
        verify(row)
    cases = cases_from((directory / "run.log").read_text(encoding="utf-8-sig"), failures, COUNT)
    assert all(state == "PASS" for state, name in cases if not name.startswith("playback-"))
    native = (directory / "native-il.log").read_text(encoding="utf-8-sig")
    assert "SUMMARY sites=4 failures=0 nativeUnityExecution=false" in native and "FAIL " not in native
    assert all(f"PASS native-site-{site} " in native for site in range(1, 5))
    assert "PASS native-listener-start-binding delegates=1 directCalls=1" in native
    for path in (directory / "inputs").glob("EtgMultiplayer*.cs"):
        assert identity(path)["sha256"] == identity(source / path.name)["sha256"]
    for path in (directory / "inputs").glob("AuthoredAudio*.cs"):
        assert identity(path)["sha256"] == identity(project / "tests" / path.name)["sha256"]
    runner = "test_authored_audio_capture.ps1"
    assert identity(directory / "inputs" / runner)["sha256"] == identity(project / "tests" / runner)["sha256"]
    manifest = load(directory / "inputs/ProductHook.cs.identity.json")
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
    names = {"EtgMultiplayerAuthoredAudioCapture.cs", "EtgMultiplayerAuthoredAudioEmitterLease.cs",
             "EtgMultiplayerAuthoredAudioJournal.cs", DELIVERY, TRANSPORT, "ProductHook.cs",
             "AuthoredAudioCaptureTests.cs", "AuthoredAudioEmitterTests.cs", "AuthoredAudioQuarantineTests.cs",
             "AuthoredAudioListenerTests.cs", "AuthoredAudioOrderTests.cs", "AuthoredAudioJournalTests.cs",
             "AuthoredAudioTransportTests.cs", "AuthoredAudioPlaybackTests.cs", "AuthoredAudioPlaybackNativeFixture.cs"}
    if (source / PLAYBACK).exists():
        names.add(PLAYBACK)
    compiled = [Path(arg).resolve() for arg in result["command"] if arg.endswith(".cs")]
    assert len(compiled) == len(names) and {path.name for path in compiled} == names
    assert all(path.parent == (directory / "inputs").resolve() for path in compiled)
    assert {"-define:AUTHORED_AUDIO_JOURNAL", "-define:AUTHORED_AUDIO_TRANSPORT",
            "-define:AUTHORED_AUDIO_PLAYBACK"} <= set(result["command"])
    return {"manifest": identity(directory / "result.json"), "raw": result, "cases": cases,
            "extraction": identity(directory / "inputs/ProductHook.cs.identity.json")}


def mutations(result, out):
    changes = [
        ("no-client-consumer", TRANSPORT, "if (IsClient) { TickAuthoredAudioPlayback(); return; }",
         "if (IsClient) { return; }", "playback-live-client-tick-consumes-without-replaying-ai"),
        ("unbounded-retry-span", DELIVERY, "nextSequence - first < (ulong)Capacity", "true",
         "playback-sender-retains-span-for-old-lost-ack"),
        ("forget-retired-identity", DELIVERY, "|| retired.TryGetValue(f.Sequence, out existing)", "",
         "playback-retired-exact-duplicate-acks-without-replay"),
        ("retired-cache-unbounded", DELIVERY, "retired.Count > AuthoredAudioDeliverySender.Capacity", "false",
         "playback-progresses-beyond-original-inbox-capacity"),
        ("peek-aliases-storage", DELIVERY, "packet = (byte[])value.Clone();", "packet = value;",
         "playback-immutable-peek-and-exact-head-retirement"),
        ("retire-wrong-stream", DELIVERY, "if (expectedStream != stream) return false;", "",
         "playback-immutable-peek-and-exact-head-retirement"),
        ("retire-wrong-head", DELIVERY, "if (first == 0 || first != sequence) return false;",
         "if (first == 0) return false;", "playback-immutable-peek-and-exact-head-retirement"),
        ("retire-after-native", PLAYBACK,
         "if (!authoredAudioInbox.Retire(stream, frame.Sequence)) break;\n"
         "                    emitter.postAttempted = true;\n"
         "                    AkSoundEngine.PostEvent(frame.Name, emitter.gameObject);",
         "emitter.postAttempted = true;\n"
         "                    AkSoundEngine.PostEvent(frame.Name, emitter.gameObject);\n"
         "                    if (!authoredAudioInbox.Retire(stream, frame.Sequence)) break;",
         "playback-native-exception-is-indeterminate-not-replayed"),
        ("registration-failure-ignored", PLAYBACK,
         "emitter.registered = AkSoundEngine.RegisterGameObj(emitter.gameObject) == AKRESULT.AK_Success;",
         "AkSoundEngine.RegisterGameObj(emitter.gameObject); emitter.registered = true;",
         "playback-register-failure-preserves-head-for-retry"),
        ("position-failure-ignored", PLAYBACK,
         "0f, 0f, 1f, 0f, 1f, 0f) != AKRESULT.AK_Success) break;",
         "0f, 0f, 1f, 0f, 1f, 0f) != AKRESULT.AK_Success) { }",
         "playback-position-failure-preserves-head-for-retry"),
        ("wrong-2d-projection", PLAYBACK, "frame.X, frame.Y, frame.Y,", "frame.X, frame.Y, frame.Z,",
         "playback-same-emitter-lease-reuses-identity-and-updates-position"),
        ("owner-lease-check-removed", PLAYBACK, "|| emitter.ownerLease != frame.OwnerLease", "",
         "playback-conflicting-emitter-owner-does-not-post"),
        ("playback-budget-exceeded", PLAYBACK, "AuthoredAudioPlaybackBudget = 32", "AuthoredAudioPlaybackBudget = 33",
         "playback-budget-is-thirty-two-per-tick"),
        ("emitter-cap-exceeded", PLAYBACK, "AuthoredAudioPlaybackEmitterLimit = 128",
         "AuthoredAudioPlaybackEmitterLimit = 129",
         "playback-emitter-capacity-backpressures-without-evicting-sounds"),
        ("scope-cleanup-omitted", TRANSPORT, "            ClearAuthoredAudioPlayback();", "",
         "playback-owned-emitter-cleanup-clear"),
        ("new-stream-cleanup-omitted", TRANSPORT,
         "if (oldStream != authoredAudioInbox.Stream) ClearAuthoredAudioPlayback();", "",
         "playback-owned-emitter-cleanup-stream"),
        ("scope-instance-fence-removed", TRANSPORT, "!object.ReferenceEquals(Instance, this) || ", "",
         "playback-instance-replaced-during-register-cleans-old-owner"),
        ("ack-scope-recheck-removed", TRANSPORT,
         "if (EnsureAuthoredAudioDeliveryScope() && IsClient\n"
         "                    && object.ReferenceEquals(scope, authoredAudioDeliveryLease)\n"
         "                    && acceptedStream == authoredAudioInbox.Stream)",
         "if (true)", "playback-stream-cleanup-scope-change-cannot-send-stale-ack"),
        ("cleanup-stop-omitted", PLAYBACK, "AkSoundEngine.StopAll(emitter.gameObject);", "",
         "playback-owned-emitter-cleanup-clear"),
        ("cleanup-unregister-failure-ignored", PLAYBACK,
         "if (AkSoundEngine.UnregisterGameObj(emitter.gameObject) != AKRESULT.AK_Success)\n"
         "                                    continue;",
         "AkSoundEngine.UnregisterGameObj(emitter.gameObject);",
         "playback-failed-cleanup-retains-owned-object-for-retry"),
        ("cleanup-destroy-omitted", PLAYBACK, "UnityEngine.Object.Destroy(emitter.gameObject);", "",
         "playback-owned-emitter-cleanup-clear"),
        ("uncertain-register-leaked", PLAYBACK, "emitter.registrationAttempted = true;",
         "emitter.registrationAttempted = false;",
         "playback-register-exception-keeps-head-and-cleans-uncertain-registration"),
        ("stop-without-post", PLAYBACK, "emitter.registered && emitter.postAttempted && !emitter.stopped",
         "emitter.registrationAttempted && !emitter.stopped",
         "playback-register-exception-keeps-head-and-cleans-uncertain-registration"),
    ]
    rows = []
    for label, name, old, new, expected in changes:
        source = next(Path(arg) for arg in result["command"] if Path(arg).name == name)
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
        artifact = directory / "AudioPlaybackMutation.exe"
        command = [str(changed) if arg == str(source) else "-out:" + str(artifact)
                   if arg.startswith("-out:") else arg for arg in result["command"]]
        compiled = subprocess.run(command, capture_output=True, timeout=60)
        compile_log = directory / "compile.log"
        compile_log.write_bytes(compiled.stdout + compiled.stderr)
        assert compiled.returncode == 0, (label, str(compile_log))
        run = subprocess.run([str(artifact)], capture_output=True, timeout=60)
        stdout, stderr = directory / "stdout.bin", directory / "stderr.bin"
        stdout.write_bytes(run.stdout)
        stderr.write_bytes(run.stderr)
        log = directory / "run.log"
        log.write_bytes(run.stdout + run.stderr)
        output = run.stdout.decode("utf-8-sig")
        failures = len(re.findall(r"^FAIL ", output, re.MULTILINE))
        assert run.returncode == 1 and failures > 0, (label, run.returncode, failures, str(log))
        assert ("FAIL", expected) in cases_from(output, failures, COUNT), (label, expected, str(log))
        rows.append({"label": label, "command": command, "compileExit": compiled.returncode,
                     "runCommand": [str(artifact)], "testExit": run.returncode, "failures": failures,
                     "expectedFailure": expected, "source": identity(changed), "artifact": identity(artifact),
                     "compileLog": identity(compile_log), "testLog": identity(log), "dependencies": dependencies,
                     "stdout": identity(stdout), "stderr": identity(stderr)})
    return rows


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "scope-before", "current", "before-run", "scope-run", "after-run", "build", "route", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    args.out = args.out.resolve()
    args.out.mkdir(parents=True, exist_ok=False)
    report = {"passed": False, "command": sys.argv, "nativeUnityExecution": False, "deployed": False,
              "audioItemsClosed": 0, "script": identity(__file__),
              "helper": identity(project / "tests/test_authored_audio_review.py"),
              "routeHelper": identity(project / "tests/test_authored_audio_transport_review.py"),
              "rule": identity(project / "tools/sync_audit/review.py")}
    for key in ("script", "helper", "routeHelper", "rule"):
        shutil.copyfile(report[key]["path"], args.out / Path(report[key]["path"]).name)
    try:
        runs = [read_run(args.before_run, args.before, 34),
                read_run(args.scope_run, args.scope_before, 4, project / "src"),
                read_run(args.after_run, args.current, 0)]
        assert all([name for _, name in run["cases"]] == [name for _, name in runs[0]["cases"]] for run in runs)
        sources = [{p.name: identity(p) for p in directory.glob("*.cs")}
                   for directory in (args.before, args.scope_before, args.current)]
        before, middle, current = sources
        assert len(before) == 280 and len(middle) == len(current) == 281
        assert set(current) - set(before) == {PLAYBACK} and not set(before) - set(current)
        assert {n for n in before if before[n]["sha256"] != current[n]["sha256"]} == {DELIVERY, TRANSPORT}
        assert set(middle) == set(current)
        assert {n for n in middle if middle[n]["sha256"] != current[n]["sha256"]} == {TRANSPORT}
        inputs = [{p.name: identity(p)["sha256"] for p in (directory / "inputs").iterdir()
                   if p.suffix in (".cs", ".ps1") and p.name != "ProductHook.cs"}
                  for directory in (args.before_run, args.scope_run, args.after_run)]
        assert set(inputs[2]) - set(inputs[0]) == {PLAYBACK}
        assert {n for n in inputs[0] if inputs[0][n] != inputs[2][n]} == {DELIVERY, TRANSPORT}
        assert set(inputs[1]) == set(inputs[2])
        assert {n for n in inputs[1] if inputs[1][n] != inputs[2][n]} == {TRANSPORT}
        protocol = "EtgMultiplayerProtocol.cs"
        assert before[protocol]["sha256"] == middle[protocol]["sha256"] == current[protocol]["sha256"]
        assert re.search(r"Revision\s*=\s*126\s*;", (args.current / protocol).read_text(encoding="utf-8-sig"))
        states = [audio_playback_state({
            key: (directory / name).read_text(encoding="utf-8-sig") if (directory / name).exists() else ""
            for key, name in AUDIO_PLAYBACK_FILES.items()})
            for directory in (args.before, args.scope_before, args.current)]
        assert [state["state"] for state in states] == [
            "original_peer_storage_without_playback", "playback_without_reentrant_scope_fences",
            "bounded_playback_native_acceptance_open"]
        assert all(state["verificationCeiling"] == "source_evidence" for state in states)
        report.update(before=states[0], scopeBefore=states[1], current=states[2])
        build = load(args.build)
        assert build["compileExit"] == 0 and len(build["sources"]) == 281
        for row in [*build["references"], *build["sources"], *(build[n] for n in ("compiler", "response", "artifact", "log"))]:
            verify(row)
        assert {Path(row["path"]).resolve() for row in build["sources"]} == set((project / "src").glob("*.cs"))
        assert {Path(row["path"]).name: row["sha256"] for row in build["sources"]} == {
            n: row["sha256"] for n, row in current.items()}
        report.update(runs=runs, route=read_route(args.route, args.build, 0), build=identity(args.build),
                      checks=COUNT, beforeFailures=34, scopeBeforeFailures=4, afterFailures=0,
                      routeChecks=42, protocol=126, protocolUnchanged=True, productSourceCount=281,
                      beforeSources=list(before.values()), scopeBeforeSources=list(middle.values()),
                      currentSources=list(current.values()), nativeIlSites=4, nativeListenerStartBinding=True,
                      scope="Actual hooked product with managed Unity/Wwise/socket fixtures. Full DLL static route only; no native playback acceptance, live emitter tracking or playing baseline.")
        report["compiledMutations"] = mutations(runs[2]["raw"], args.out)
        report["passed"] = True
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        with (args.out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
        print(json.dumps({key: report.get(key) for key in
                          ("passed", "checks", "beforeFailures", "scopeBeforeFailures", "afterFailures", "error")}))


if __name__ == "__main__":
    main()
