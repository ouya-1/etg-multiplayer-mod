"""Bind lifecycle counterexamples, real API compilation, routes and compiled mutants."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from test_authored_audio_transport_review import cases_from

COUNT = 332
DELIVERY = "EtgMultiplayerAuthoredAudioDelivery.cs"
TRANSPORT = "EtgMultiplayerAuthoredAudioTransport.cs"
PLAYBACK = "EtgMultiplayerAuthoredAudioPlayback.cs"
PROTOCOL = "EtgMultiplayerProtocol.cs"
CHANGED = {DELIVERY, TRANSPORT, PLAYBACK, PROTOCOL}


def load(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"))


def exact(path):
    with Path(path).open(encoding="utf-8-sig", newline="") as stream:
        return stream.read()


def span(row):
    assert identity(row["source"])["sha256"] == row["sha256"]
    data = exact(row["source"]).encode("utf-16-le")
    return data[2 * row["start"]:2 * (row["start"] + row["length"])].decode("utf-16-le")


def read_run(directory, source, failures, count=COUNT):
    result = load(directory / "result.json")
    assert result["compileExit"] == result["nativeCompileExit"] == result["nativeExit"] == 0
    assert result["testExit"] == bool(failures) and result["nativeUnityExecution"] is False
    assert Path(result["source"]).resolve() == source.resolve()
    for row in result["hashes"]:
        verify(row)
    log = exact(directory / "run.log")
    cases = cases_from(log, failures, count)
    assert all(state == "PASS" for state, name in cases if not name.startswith("lifecycle-"))
    assert all("Exception: assertion failed" in line for line in log.splitlines() if line.startswith("FAIL "))
    native = exact(directory / "native-il.log")
    assert "SUMMARY sites=4 failures=0 nativeUnityExecution=false" in native and "FAIL " not in native
    assert all(f"PASS native-site-{site} " in native for site in range(1, 5))
    assert "PASS native-listener-start-binding delegates=1 directCalls=1" in native
    inputs = directory / "inputs"
    for path in inputs.glob("EtgMultiplayer*.cs"):
        assert identity(path)["sha256"] == identity(source / path.name)["sha256"]
    for path in [*inputs.glob("AuthoredAudio*.cs"), inputs / "test_authored_audio_capture.ps1"]:
        assert identity(path)["sha256"] == identity(project / "tests" / path.name)["sha256"]
    manifest = load(inputs / "ProductHook.cs.identity.json")
    assert len(manifest["members"]) == 1
    for row in [manifest["extractor"], manifest["output"], *manifest["parser"]]:
        verify(row)
    member = manifest["members"][0]
    assert member["member"] == "EnemyEnableHook"
    assert Path(member["source"]).resolve() == (inputs / "EtgMultiplayerMod.cs").resolve()
    prefix = ("using System;\nusing System.Collections.Generic;\nusing System.Text;\nusing UnityEngine;\n"
              "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {\n")
    assert exact(manifest["output"]["path"]) == prefix + span(member) + "\n} }\n"
    revision = load(inputs / "AudioFixtureProtocol.cs.identity.json")
    assert Path(revision["source"]).resolve() == (inputs / PROTOCOL).resolve()
    assert identity(revision["output"])["sha256"] == revision["outputSha256"]
    assert exact(revision["output"]) == (
        "namespace EtgMultiplayer { internal static class AudioFixtureProtocol {\n" + span(revision) + "\n} }\n")
    names = {"EtgMultiplayerAuthoredAudioCapture.cs", "EtgMultiplayerAuthoredAudioEmitterLease.cs",
             "EtgMultiplayerAuthoredAudioJournal.cs", DELIVERY, TRANSPORT, PLAYBACK, "ProductHook.cs",
             "AudioFixtureProtocol.cs", "AuthoredAudioCaptureTests.cs", "AuthoredAudioEmitterTests.cs",
             "AuthoredAudioQuarantineTests.cs", "AuthoredAudioListenerTests.cs", "AuthoredAudioOrderTests.cs",
             "AuthoredAudioJournalTests.cs", "AuthoredAudioTransportTests.cs", "AuthoredAudioPlaybackTests.cs",
             "AuthoredAudioPlaybackNativeFixture.cs", "AuthoredAudioLifecycleTests.cs"}
    compiled = [Path(arg).resolve() for arg in result["command"] if arg.endswith(".cs")]
    assert len(compiled) == len(names) and {path.name for path in compiled} == names
    assert all(path.parent == inputs.resolve() for path in compiled)
    assert {"-define:AUTHORED_AUDIO_JOURNAL", "-define:AUTHORED_AUDIO_TRANSPORT",
            "-define:AUTHORED_AUDIO_PLAYBACK"} <= set(result["command"])
    return {"manifest": identity(directory / "result.json"), "raw": result, "cases": cases,
            "hookExtraction": identity(inputs / "ProductHook.cs.identity.json"),
            "protocolExtraction": identity(inputs / "AudioFixtureProtocol.cs.identity.json")}


def mutations(result, out):
    changes = [
        ("skip-lifecycle", TRANSPORT, "                TickAuthoredAudioEmitterLifecycle(peer);", "                ;",
         "lifecycle-move-without-event-updates-native-position-only"),
        ("ignore-owner-end", TRANSPORT,
         "!AuthoredAudioEnemyOwnerCurrent(tracked.owner, tracked.owner.actor, 3)", "false",
         "lifecycle-terminal-owner-gone"),
        ("ignore-emitter-end", TRANSPORT,
         "!AuthoredAudioEmitterOwnerCurrent(tracked.emitter, tracked.emitter.emitter)", "false",
         "lifecycle-terminal-emitter-disabled"),
        ("ignore-movement", TRANSPORT,
         "changed = frame.X != position.x || frame.Y != position.y || frame.Z != position.z;", "changed = false;",
         "lifecycle-move-without-event-updates-native-position-only"),
        ("lose-fair-queue", TRANSPORT, "else peer.lifecycle.Enqueue(id);", "else { }",
         "lifecycle-budget-fair-scan-thirty-two-and-send-eight"),
        ("exceed-scan-budget", TRANSPORT, "Math.Min(32, peer.lifecycle.Count)", "Math.Min(33, peer.lifecycle.Count)",
         "lifecycle-budget-fair-scan-thirty-two-and-send-eight"),
        ("exceed-host-cap", TRANSPORT, "peer.emitters.Count >= AuthoredAudioPlaybackEmitterLimit",
         "peer.emitters.Count > AuthoredAudioPlaybackEmitterLimit",
         "lifecycle-emitter-cap-allows-terminal-before-waiting-new-event"),
        ("merge-owner-identity", TRANSPORT, "owner = observation.owner.lease, emitter = observation.emitterOwner.lease",
         "owner = null, emitter = observation.emitterOwner.lease",
         "lifecycle-shared-emitter-has-distinct-owner-leases"),
        ("replay-position", PLAYBACK, "if (frame.Kind == AuthoredAudioDeliveryWire.Position) continue;", "",
         "lifecycle-move-without-event-updates-native-position-only"),
        ("ignore-end", PLAYBACK, "if (frame.Kind == AuthoredAudioDeliveryWire.End)", "if (false)",
         "lifecycle-terminal-owner-gone"),
        ("allocate-unknown", PLAYBACK, "if (frame.Kind != AuthoredAudioDeliveryWire.Event)", "if (false)",
         "lifecycle-unknown-position-and-end-never-allocate-or-post"),
        ("ignore-position-failure", PLAYBACK, "0f, 0f, 1f, 0f, 1f, 0f) != AKRESULT.AK_Success) break;",
         "0f, 0f, 1f, 0f, 1f, 0f) != AKRESULT.AK_Success) { }",
         "lifecycle-position-native-failure-retries-without-repost"),
        ("omit-stop", PLAYBACK, "AkSoundEngine.StopAll(emitter.gameObject);", "",
         "lifecycle-terminal-owner-gone"),
        ("ignore-unregister-failure", PLAYBACK,
         "if (AkSoundEngine.UnregisterGameObj(emitter.gameObject) != AKRESULT.AK_Success)\n"
         "                                    continue;", "AkSoundEngine.UnregisterGameObj(emitter.gameObject);",
         "lifecycle-terminal-unregister-failure-retains-cleanup"),
        ("forget-retired-identity", DELIVERY, "|| retired.TryGetValue(f.Sequence, out existing)", "",
         "lifecycle-lost-terminal-retries-identical-and-duplicate-does-not-stop-twice"),
        ("no-host-reentry-fence", TRANSPORT, "if (authoredAudioHostDeliveryBusy) return;", "",
         "lifecycle-host-send-reentry-does-not-duplicate"),
        ("omit-stream-cleanup", TRANSPORT, "if (oldStream != authoredAudioInbox.Stream) ClearAuthoredAudioPlayback();",
         "", "playback-owned-emitter-cleanup-stream"),
        ("unbounded-retry-span", DELIVERY, "nextSequence - first < (ulong)Capacity", "true",
         "playback-sender-retains-span-for-old-lost-ack"),
    ]
    runtime = out / "runtime"
    runtime.mkdir()
    dependencies = []
    for source in Path(result["runCommand"]).parent.glob("*.dll"):
        target = runtime / source.name
        shutil.copy2(source, target)
        dependencies.append(identity(target))
    rows = []
    for label, name, old, new, expected in changes:
        source = next(Path(arg) for arg in result["command"] if Path(arg).name == name)
        text = exact(source)
        assert text.count(old) == 1, (label, text.count(old))
        directory = out / label
        directory.mkdir()
        changed = directory / name
        changed.write_text(text.replace(old, new), encoding="utf-8", newline="")
        artifact = runtime / (label + ".exe")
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
        output = run.stdout.decode("utf-8-sig")
        failures = len(re.findall(r"^FAIL ", output, re.MULTILINE))
        assert run.returncode == 1 and failures > 0, (label, run.returncode, failures)
        rows.append({"label": label, "command": command, "compileExit": compiled.returncode,
                     "testExit": run.returncode, "failures": failures, "expectedFailure": expected,
                     "source": identity(changed), "original": identity(source), "artifact": identity(artifact),
                     "compileLog": identity(compile_log), "stdout": identity(stdout), "stderr": identity(stderr)})
        (out / "mutations.json").write_text(
            json.dumps({"rows": rows, "sharedRuntimeDependencies": dependencies}, indent=2) + "\n",
            encoding="utf-8")
        assert ("FAIL", expected) in cases_from(output, failures, COUNT), (label, expected)
        print("KILLED", label, flush=True)
    return {"rows": rows, "sharedRuntimeDependencies": dependencies}


def main():
    parser = argparse.ArgumentParser()
    for name in ("before-source", "before-run", "after-run", "build", "route", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    args.out = args.out.resolve()
    args.out.mkdir(parents=True, exist_ok=False)
    report = {"passed": False, "command": sys.argv, "nativeUnityExecution": False, "deployed": False,
              "semanticDenominator": None, "terminalItems": 0,
              "open": ["native pose offset/orientation", "RTPC and event-specific playing semantics",
                       "live-playing overflow/reconnect baseline", "isolated native two-peer acceptance",
                       "full inventory item mappings and all eight groups"]}
    helpers = [Path(__file__), project / "tests/test_authored_audio_review.py",
               project / "tests/test_authored_audio_transport_review.py"]
    report["tools"] = [identity(path) for path in helpers]
    for path in helpers:
        shutil.copy2(path, args.out / path.name)
    try:
        before = read_run(args.before_run, args.before_source, 27)
        after = read_run(args.after_run, project / "src", 0)
        assert [name for _, name in before["cases"]] == [name for _, name in after["cases"]]
        maps = [{path.name: identity(path) for path in source.glob("*.cs")}
                for source in (args.before_source, project / "src")]
        assert len(maps[0]) == len(maps[1]) == 281 and set(maps[0]) == set(maps[1])
        assert {name for name in maps[0] if maps[0][name]["sha256"] != maps[1][name]["sha256"]} == CHANGED
        inputs = [{path.name: identity(path)["sha256"] for path in (directory / "inputs").iterdir()
                   if path.suffix in (".cs", ".ps1")} for directory in (args.before_run, args.after_run)]
        assert set(inputs[0]) == set(inputs[1])
        assert {name for name in inputs[0] if inputs[0][name] != inputs[1][name]} == CHANGED | {"AudioFixtureProtocol.cs"}
        assert re.search(r"Revision\s*=\s*126\s*;", exact(args.before_source / PROTOCOL))
        assert re.search(r"Revision\s*=\s*127\s*;", exact(project / "src" / PROTOCOL))
        build = load(args.build)
        assert build["compileExit"] == 0 and len(build["sources"]) == 281
        for row in [*build["references"], *build["sources"],
                    *(build[name] for name in ("compiler", "response", "artifact", "log", "runner"))]:
            verify(row)
        assert {Path(row["path"]).name: row["sha256"] for row in build["sources"]} == {
            name: row["sha256"] for name, row in maps[1].items()}
        route = load(args.route / "result.json")
        assert route["compileExit"] == route["testExit"] == 0
        assert route["nativeUnityExecution"] is False and route["deployed"] is False
        verify(route["build"])
        assert route["build"]["sha256"] == identity(args.build)["sha256"]
        for row in [*route["hashes"], *route["loadedAssemblies"]]:
            verify(row)
        assert identity(args.route / "EtgMultiplayerMod.dll")["sha256"] == build["artifact"]["sha256"]
        route_cases = cases_from(exact(args.route / "run.log"), 0, 69)
        report.update(before=before, after=after, sources=maps, build=identity(args.build),
                      route=identity(args.route / "result.json"), routeCases=route_cases)
        report["mutations"] = mutations(after["raw"], args.out)
        report["passed"] = True
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        (args.out / "result.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print("PASS lifecycle review: 332 matched checks, 27 before failures, 18 compiled mutants, 69 DLL routes")


if __name__ == "__main__":
    main()
