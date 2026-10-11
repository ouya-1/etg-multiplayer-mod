"""Bind hooked audio storage transport and the complete candidate's world entry."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
sys.path.insert(0, str(project / "tools/sync_audit"))
from review import AUDIO_TRANSPORT_FILES, audio_transport_state

COUNT = 269
DELIVERY = "EtgMultiplayerAuthoredAudioDelivery.cs"
TRANSPORT = "EtgMultiplayerAuthoredAudioTransport.cs"
CAPTURE = "EtgMultiplayerAuthoredAudioCapture.cs"
CHANGED = {CAPTURE, "EtgMultiplayerMod.cs", "EtgMultiplayerWorld.cs",
           "EtgMultiplayerProtocol.cs", "EtgMultiplayerTransportPolicy.cs"}


def load(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"))


def cases_from(log, failures, count=COUNT):
    cases = re.findall(r"^(PASS|FAIL) (\S+)", log, re.MULTILINE)
    assert len(cases) == len({name for _, name in cases}) == count
    assert sum(state == "FAIL" for state, _ in cases) == failures
    assert f"SUMMARY checks={count} failures={failures} nativeUnityExecution=false" in log
    return cases


def read_run(directory, source, failures):
    result = load(directory / "result.json")
    assert result["compileExit"] == result["nativeCompileExit"] == result["nativeExit"] == 0
    assert result["testExit"] == bool(failures) and result["nativeUnityExecution"] is False
    assert Path(result["source"]).resolve() == source.resolve()
    for row in result["hashes"]:
        verify(row)
    cases = cases_from((directory / "run.log").read_text(encoding="utf-8-sig"), failures)
    assert all(state == "PASS" for state, name in cases if not name.startswith("delivery-"))
    il = (directory / "native-il.log").read_text(encoding="utf-8-sig")
    assert "SUMMARY sites=4 failures=0 nativeUnityExecution=false" in il and "FAIL " not in il
    assert all(f"PASS native-site-{site} " in il for site in range(1, 5))
    assert "PASS native-listener-start-binding delegates=1 directCalls=1" in il
    for path in (directory / "inputs").glob("EtgMultiplayer*.cs"):
        assert identity(path)["sha256"] == identity(source / path.name)["sha256"]
    for path in (directory / "inputs").glob("AuthoredAudio*Tests.cs"):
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
    names = {CAPTURE, "EtgMultiplayerAuthoredAudioEmitterLease.cs", "EtgMultiplayerAuthoredAudioJournal.cs",
             "ProductHook.cs", "AuthoredAudioCaptureTests.cs", "AuthoredAudioEmitterTests.cs",
             "AuthoredAudioQuarantineTests.cs", "AuthoredAudioListenerTests.cs", "AuthoredAudioOrderTests.cs",
             "AuthoredAudioJournalTests.cs", "AuthoredAudioTransportTests.cs"}
    names.update(name for name in (DELIVERY, TRANSPORT) if (source / name).exists())
    compiled = [Path(arg).resolve() for arg in result["command"] if arg.endswith(".cs")]
    assert len(compiled) == len(names) and {path.name for path in compiled} == names
    assert all(path.parent == (directory / "inputs").resolve() for path in compiled)
    assert {"-define:AUTHORED_AUDIO_JOURNAL", "-define:AUTHORED_AUDIO_TRANSPORT"} <= set(result["command"])
    return {"manifest": identity(directory / "result.json"), "raw": result, "cases": cases,
            "extraction": identity(directory / "inputs/ProductHook.cs.identity.json")}


def read_route(directory, build_path, failures):
    result, build = load(directory / "result.json"), load(build_path)
    assert result["compileExit"] == 0 and result["testExit"] == bool(failures)
    assert result["nativeUnityExecution"] is False and result["deployed"] is False
    verify(result["build"])
    assert Path(result["build"]["path"]).resolve() == build_path.resolve()
    for row in result["hashes"] + result["loadedAssemblies"]:
        verify(row)
    assert identity(directory / "build-result.json")["sha256"] == identity(build_path)["sha256"]
    assert identity(directory / "EtgMultiplayerMod.dll")["sha256"] == build["artifact"]["sha256"]
    for name in ("AuthoredAudioWorldRouteTests.cs", "test_authored_audio_world_route.ps1"):
        assert identity(directory / name)["sha256"] == identity(project / "tests" / name)["sha256"]
    log = (directory / "run.log").read_text(encoding="utf-8-sig")
    cases = cases_from(log, failures, 42)
    loaded = [{"path": path, "sha256": sha} for sha, path in
              re.findall(r"^ASSEMBLY ([A-F0-9]{64}) (.+)$", log, re.MULTILINE)]
    assert loaded == result["loadedAssemblies"] and len(loaded) >= 10
    assert any(Path(row["path"]).name == "EtgMultiplayerMod.dll"
               and row["sha256"] == build["artifact"]["sha256"] for row in loaded)
    assert [Path(arg).resolve() for arg in result["command"] if arg.endswith(".cs")] == [
        (directory / "AuthoredAudioWorldRouteTests.cs").resolve()]
    assert Path(result["runCommand"][1]).resolve() == (directory / "EtgMultiplayerMod.dll").resolve()
    return {"manifest": identity(directory / "result.json"), "raw": result, "cases": cases}


def mutations(result, out):
    changes = [
        ("no-live-journal-handoff", TRANSPORT, "authoredAudioJournal.TryPeek(out sequence, out observation)",
         "(authoredAudioJournal.TryPeek(out sequence, out observation) && false)",
         "delivery-live-hook-drains-to-peer-outbox-not-native-playback"),
        ("no-reentrant-fence", TRANSPORT, "if (authoredAudioPostsInFlight == 0)", "if (true)",
         "delivery-native-reentrancy-cannot-handoff-unfinished-prefix"),
        ("no-owner-validation", TRANSPORT,
         "!AuthoredAudioEnemyOwnerCurrent(observation.owner, observation.source, observation.site)",
         "false", "delivery-owner-or-emitter-reuse-drops-stale-journal"),
        ("no-emitter-validation", TRANSPORT,
         "!AuthoredAudioEmitterOwnerCurrent(observation.emitterOwner, observation.emitter)",
         "false", "delivery-owner-or-emitter-reuse-drops-stale-journal"),
        ("no-wire-fence", TRANSPORT, "authoredAudioDeliveryWire != wireSessionId", "false",
         "delivery-scope-fences-pending-wire"),
        ("no-epoch-fence", TRANSPORT, "authoredAudioDeliveryEpoch != sessionEpoch", "false",
         "delivery-scope-fences-pending-epoch"),
        ("no-capture-fence", TRANSPORT,
         "!object.ReferenceEquals(authoredAudioDeliveryCaptureLease, authoredAudioCaptureLease)", "false",
         "delivery-scope-fences-pending-capture"),
        ("no-peer-identity", TRANSPORT, "!object.ReferenceEquals(current, connection)", "false",
         "delivery-old-connection-object-cannot-ack-current-sender"),
        ("no-handoff-budget", TRANSPORT, "i < 32", "i < 33",
         "delivery-handoff-and-send-budgets-are-independent"),
        ("no-send-budget", TRANSPORT, "i < 8", "i < 9",
         "delivery-handoff-and-send-budgets-are-independent"),
        ("sdk-failure-as-success", TRANSPORT, "result == SendResult.Sent", "true",
         "delivery-sdk-failure-cannot-be-acknowledged"),
        ("no-outbox-capacity", DELIVERY, "Capacity = 64", "Capacity = 65",
         "delivery-two-peers-handoff-is-atomic-on-saturation"),
        ("no-retry-interval", DELIVERY, "now - p.LastAttempt >= RetrySeconds", "true",
         "delivery-open-loss-retries-same-stream"),
        ("no-open-send-proof", DELIVERY, "if (!open.Sent) return false;", "",
         "delivery-open-sdk-refusal-WouldBlock"),
        ("no-event-send-proof", DELIVERY, "|| !p.Sent", "",
         "delivery-sdk-failure-cannot-be-acknowledged"),
        ("no-ack-stream-check", DELIVERY, "if (stream != Stream) return false;", "",
         "delivery-foreign-stream-and-future-ack-refused"),
        ("old-open-admitted", DELIVERY, "if (f.Stream < stream) return false;", "",
         "delivery-peer-replacement-requires-new-open"),
        ("repeat-open-clears", DELIVERY, "if (f.Stream != stream)\n", "if (true)\n",
         "delivery-repeat-open-does-not-discard-stored-events"),
        ("conflicting-payload-ack", DELIVERY, "!AuthoredAudioDeliveryWire.Equal(existing, packet)", "false",
         "delivery-conflicting-duplicate-does-not-ack"),
        ("hole-admitted", DELIVERY, "f.Sequence != nextSequence || packets.Count >= Capacity",
         "packets.Count >= Capacity", "delivery-reorder-refuses-hole-and-retries"),
        ("inbox-overflow", DELIVERY, "packets.Count >= Capacity", "packets.Count > Capacity",
         "delivery-inbox-full-keeps-duplicates-and-refuses-new-admission"),
        ("inbox-aliases-caller", DELIVERY, "packets.Add(f.Sequence, (byte[])packet.Clone());",
         "packets.Add(f.Sequence, packet);", "delivery-received-and-sent-packets-have-independent-storage"),
        ("nonfinite-clock-send", DELIVERY, "if (!AuthoredAudioDeliveryWire.Finite(now)) return false;", "",
         "delivery-clock-rewind-retries-but-nonfinite-clock-does-not-send"),
        ("event-reserved-accepted", DELIVERY, "|| packet[59] != 0", "",
         "delivery-wire-refuses-reserved-event"),
        ("nonfinite-position-accepted", DELIVERY, "&& Finite(f.X) && Finite(f.Y) && Finite(f.Z)", "",
         "delivery-wire-refuses-nan-x"),
        ("missing-owner-lease-accepted", DELIVERY, "&& f.OwnerLease != 0", "",
         "delivery-wire-refuses-zero-owner-lease"),
        ("nul-text-accepted", DELIVERY, "|| value.IndexOf('\\0') >= 0", "",
         "delivery-wire-refuses-nul-guid"),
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
        artifact = directory / "AudioTransportMutation.exe"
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
        assert run.returncode == 1 and failures > 0, (label, run.returncode, failures, str(log))
        assert ("FAIL", expected) in cases_from(output, failures), (label, expected, str(log))
        rows.append({"label": label, "command": command, "compileExit": compiled.returncode,
                     "runCommand": [str(artifact)], "testExit": run.returncode, "failures": failures,
                     "expectedFailure": expected, "source": identity(changed), "artifact": identity(artifact),
                     "compileLog": identity(compile_log), "testLog": identity(log), "dependencies": dependencies,
                     "stdout": identity(stdout), "stderr": identity(stderr)})
    return rows


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "current", "before-run", "after-run", "route-before-source",
                 "route-before", "route-after", "route-before-build", "build", "out"):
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
        runs = [read_run(args.before_run, args.before, 53), read_run(args.after_run, args.current, 0)]
        assert [name for _, name in runs[0]["cases"]] == [name for _, name in runs[1]["cases"]]
        routes = [read_route(args.route_before, args.route_before_build, 12),
                  read_route(args.route_after, args.build, 0)]
        assert [name for _, name in routes[0]["cases"]] == [name for _, name in routes[1]["cases"]]
        before = {p.name: identity(p) for p in args.before.glob("*.cs")}
        current = {p.name: identity(p) for p in args.current.glob("*.cs")}
        route_before = {p.name: identity(p) for p in args.route_before_source.glob("*.cs")}
        assert len(before) == 278 and len(current) == len(route_before) == 280
        assert set(current) - set(before) == {DELIVERY, TRANSPORT} and not set(before) - set(current)
        assert {name for name in before if before[name]["sha256"] != current[name]["sha256"]} == CHANGED
        assert set(route_before) == set(current)
        assert {name for name in current if route_before[name]["sha256"] != current[name]["sha256"]} == {
            "EtgMultiplayerWorld.cs"}
        route_line = "                || type == AuthoredAudioDeliveryWire.Message || type == AuthoredAudioDeliveryWire.AckMessage\n"
        old_world = (args.route_before_source / "EtgMultiplayerWorld.cs").read_text(encoding="utf-8-sig")
        new_world = (args.current / "EtgMultiplayerWorld.cs").read_text(encoding="utf-8-sig")
        assert new_world.count(route_line) == 1 and new_world.replace(route_line, "") == old_world
        states = []
        for directory in (args.before, args.route_before_source, args.current):
            states.append(audio_transport_state({
                key: (directory / name).read_text(encoding="utf-8-sig") if (directory / name).exists() else ""
                for key, name in AUDIO_TRANSPORT_FILES.items()}))
        assert [state["state"] for state in states] == [
            "original_journal_without_peer_delivery", "unrecognized", "bounded_peer_storage_only_playback_open"]
        assert all(state["verificationCeiling"] == "source_evidence" for state in states)
        report["sourceStates"] = states
        for path, revision in ((args.before, 125), (args.current, 126)):
            assert re.search(rf"Revision\s*=\s*{revision}\s*;",
                             (path / "EtgMultiplayerProtocol.cs").read_text(encoding="utf-8-sig"))
        for path, expected, verify_sources in ((args.build, current, True),
                                                (args.route_before_build, route_before, False)):
            build = load(path)
            assert build["compileExit"] == 0 and len(build["sources"]) == 280
            for row in build["references"]:
                verify(row)
            for name in ("compiler", "response", "artifact", "log"):
                verify(build[name])
            assert {Path(row["path"]).name: row["sha256"] for row in build["sources"]} == {
                name: row["sha256"] for name, row in expected.items()}
            if verify_sources:
                assert {Path(row["path"]).resolve() for row in build["sources"]} == set((project / "src").glob("*.cs"))
                for row in build["sources"]:
                    verify(row)
        report.update(runs=runs, routes=routes, build=identity(args.build),
                      routeBeforeBuild=identity(args.route_before_build), checks=COUNT, beforeFailures=53,
                      afterFailures=0, routeChecks=42, routeBeforeFailures=12, routeAfterFailures=0,
                      protocol=126, previousProtocol=125, productSourceCount=280,
                      beforeSources=list(before.values()), currentSources=list(current.values()),
                      routeBeforeSources=list(route_before.values()), nativeIlSites=4,
                      nativeListenerStartBinding=True,
                      scope="Receiver storage ACK only. Unity/Wwise/socket services are fixtures; full DLL route checks execute static encoding and completeness, not dispatch or playback.")
        report["compiledMutations"] = mutations(runs[1]["raw"], args.out)
        report["passed"] = True
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        with (args.out / "result.json").open("x", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2)
        print(json.dumps({key: report.get(key) for key in
                          ("passed", "checks", "beforeFailures", "afterFailures", "routeChecks", "error")}))


if __name__ == "__main__":
    main()
