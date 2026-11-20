"""Verify exact receive-pump source extraction, matched regressions and compiled mutants."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from test_recovery_journal_income_review import exact, load

COUNT = 38
FULL = {
    "EtgMultiplayerTransport.cs", "EtgMultiplayerTransportPolicy.cs", "EtgMultiplayerProtocol.cs", "EtgMultiplayerProjectileWire.cs",
    "EtgMultiplayerDeathStreamWire.cs", "EtgMultiplayerGoopWire.cs", "EtgMultiplayerEnemyLaserWire.cs",
    "EtgMultiplayerDaggerReticleWire.cs", "EtgMultiplayerBeholsterChargeWire.cs",
    "EtgMultiplayerEnemyExplosionWire.cs", "EtgMultiplayerStatueEyeWire.cs", "EtgMultiplayerStatueTrailWire.cs",
    "EtgMultiplayerGullOutroWire.cs", "EtgMultiplayerRoomLightingWire.cs", "EtgMultiplayerBashelliskDeathWire.cs",
    "EtgMultiplayerMimicBeamWire.cs", "EtgMultiplayerDragunIntroWire.cs", "EtgMultiplayerBossChildrenWire.cs",
    "EtgMultiplayerAuthoredAudioDelivery.cs", "EtgMultiplayerReliableStream.cs",
}


def cases(path, failures, count=COUNT):
    text = exact(path).replace("\r\n", "\n")
    rows = re.findall(r"^(PASS|FAIL) (\S+)(?: Exception: assertion failed)?$", text, re.M)
    assert len(rows) == count and len({name for _, name in rows}) == count
    assert sum(status == "FAIL" for status, _ in rows) == failures
    assert f"SUMMARY checks={count} failures={failures}\n" in text
    return rows


def read_run(directory, source, failures, count=COUNT):
    row = load(directory / "result.json")
    for descriptor in row["hashes"]:
        verify(descriptor)
    assert row["compileExit"] == 0 and row["testExit"] == (1 if failures else 0)
    assert row["nativeUnityExecution"] is False and row["nativeTransport"] is False
    assert row["deterministicClock"] is True
    inputs = {Path(item["path"]).name: item for item in row["inputs"]}
    assert len(inputs) == 29 and FULL <= inputs.keys()
    for name, descriptor in inputs.items():
        assert identity(directory / "inputs" / name)["sha256"] == descriptor["sha256"]
        current = source / name if name.startswith("EtgMultiplayer") else Path(descriptor["path"])
        assert identity(current)["sha256"] == descriptor["sha256"]
    command = row["command"]
    assert {Path(arg).name for arg in command if arg.endswith(".cs")} == FULL | {
        "ProductMembers.cs", "ReceiveFairnessTests.cs"}
    assert command[1:6] == ["-nologo", "-noconfig", "-utf8output", "-langversion:5", "-optimize+"]
    assert len(command) == 30
    references = [identity(arg[3:]) for arg in command if arg.startswith("-r:")]
    assert {Path(item["path"]).name for item in references} == {"System.dll", "System.Core.dll"}
    extraction = load(directory / "ProductMembers.cs.identity.json")
    for item in [extraction["output"], extraction["extractor"], *extraction["parser"]]:
        verify(item)
    blocks = {}
    for item in extraction["members"]:
        path = Path(item["source"])
        assert path.parent == directory / "inputs"
        assert identity(path)["sha256"] == item["sha256"]
        encoded = exact(path).encode("utf-16-le")
        assert item["member"] not in blocks
        blocks[item["member"]] = encoded[item["start"] * 2:
            (item["start"] + item["length"]) * 2].decode("utf-16-le")
    expected = ("using System.Net.Sockets;\nusing System;\nusing System.Collections.Generic;\n"
                "using System.Text;\nusing UnityEngine;\n"
                "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {\n"
                + "\n".join(blocks.values()) + "\n} }\n")
    assert exact(directory / "ProductMembers.cs") == expected
    assert {"PumpReceive", "IsBudgetExemptDatagram", "SteamInboundStillAuthorized",
            "PacketReceivedTicks", "DropDeferredPacketsFrom"} <= blocks.keys()
    return {"descriptor": identity(directory / "result.json"), "raw": row,
            "references": references, "cases": cases(directory / "run.log", failures, count)}, blocks


def mutations(run, blocks, out):
    source = Path(next(arg for arg in run["command"] if arg.endswith("ProductMembers.cs")))
    text = exact(source)
    changes = [
        ("always-old-first", "PumpReceive", "(receivePreferDeferred || !nativeReady)", "true",
         "fresh-critical-not-starved-10"),
        ("forget-cross-frame-turn", "PumpReceive", "bool nativeUnavailable = false;",
         "receivePreferDeferred = false; bool nativeUnavailable = false;",
         "native-expensive-cannot-starve-old-across-frames"),
        ("never-yield-native", "PumpReceive", "receivePreferDeferred = true;", "receivePreferDeferred = false;",
         "two-lanes-share-200-attempt-cap"),
        ("ordinary-overtakes-fifo", "PumpReceive", "(pastSoft || deferredDatagrams.Count > 0)", "pastSoft",
         "ordinary-new-packet-keeps-backlog-fifo"),
        ("no-control-priority", "IsBudgetExemptDatagram",
         "receivePolicy.Channel == ChannelId.Control", "false", "critical-still-dispatched-past-soft-0D"),
        ("all-opcodes-priority", "IsBudgetExemptDatagram",
         "if (data == null || data.Length < 8) return false;",
         "if (data != null && data.Length >= 8) return true;",
         "unknown-opcode-not-promoted-to-control"),
        ("empty-abandons-buffered", "PumpReceive",
         "nativeUnavailable = true;\n                        continue;",
         "break;", "empty-native-still-drains-old-this-frame"),
        ("skip-buffered-authorization", "PumpReceive",
         "if (!SteamInboundStillAuthorized(bufferedFrom, buffered)) continue;",
         "", "steam-authorization-rechecked-after-other-lane"),
        ("ignore-byte-cap", "PumpReceive",
         "deferredQueueBytes + data.Length > DeferredQueueByteCapacity",
         "false", "queue-byte-cap-remains-enforced"),
        ("ignore-count-cap", "PumpReceive", "deferredDatagrams.Count >= DeferredQueueCapacity",
         "false", "queue-overflow-reports-loss-intolerant"),
        ("renew-buffered-arrival", "PumpReceive",
         "ProfileSeconds(bufferedStart - bufferedReceived)", "0.0",
         "old-received-time-survives-fair-dispatch"),
        ("ignore-rejected-attempt-budget", "PumpReceive",
         "while (processed < MaxDatagramsPerFrame && attempts < MaxDatagramsPerFrame)",
         "while (processed < MaxDatagramsPerFrame)", "invalid-native-attempts-share-total-budget"),
        ("omit-loss-escalation", "PumpReceive",
         'NoteUntoleratedDrop(overflowPeer, droppedType, "receive-backlog-overflow");',
         "", "queue-overflow-reports-loss-intolerant"),
    ]
    runtime = out / "mutants"
    runtime.mkdir()
    rows = []
    for label, member, old, new, expected in changes:
        block = blocks[member]
        # Preserve original CRLF exactly when replacing a multiline statement.
        if "\r\n" in block:
            old, new = old.replace("\n", "\r\n"), new.replace("\n", "\r\n")
        assert block.count(old) == text.count(block) == 1, label
        target, exe = runtime / (label + ".cs"), runtime / (label + ".exe")
        target.write_text(text.replace(block, block.replace(old, new)), encoding="utf-8", newline="")
        command = [str(target) if arg == str(source) else "-out:" + str(exe)
                   if arg.startswith("-out:") else arg for arg in run["command"]]
        compiled = subprocess.run(command, capture_output=True, timeout=60)
        log = runtime / (label + "-compile.log")
        log.write_bytes(compiled.stdout + compiled.stderr)
        row = {"label": label, "command": command, "compileExit": compiled.returncode,
               "source": identity(target), "original": identity(source), "compileLog": identity(log),
               "expectedFailure": expected}
        rows.append(row)
        if compiled.returncode == 0:
            tested = subprocess.run([str(exe)], capture_output=True, timeout=60)
            log = runtime / (label + "-run.log")
            log.write_bytes(tested.stdout + tested.stderr)
            row.update(testExit=tested.returncode, testCommand=[str(exe)], testLog=identity(log),
                       artifact=identity(exe), failures=len(re.findall(r"^FAIL ", exact(log), re.M)))
        (out / "mutations.json").write_text(json.dumps(rows, indent=2) + "\n", encoding="utf-8")
        assert compiled.returncode == 0 and row["testExit"] == 1, label
        assert ("FAIL", expected) in cases(log, row["failures"]), label
        print("KILLED", label, flush=True)
    return rows


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("before-source", "before-run", "after-run", "previous-build", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    for key, value in vars(args).items():
        setattr(args, key, value.resolve())
    args.out.mkdir(parents=True, exist_ok=False)
    report = {"passed": False, "command": [sys.executable, *sys.argv], "nativeUnityExecution": False,
              "nativeTransport": False, "deployed": False, "terminalItems": 0, "semanticDenominator": None,
              "open": ["per-peer fairness and socket/native staging performance",
                       "full message application, loss/reorder/wrap/recovery per item",
                       "full audio pose/baseline and remaining work in all eight groups",
                       "formal protection drift, incremental audit and isolated two-end acceptance"]}
    helpers = [Path(__file__), project / "tests/test_authored_audio_review.py",
               project / "tests/test_recovery_journal_income_review.py"]
    report["tools"] = [identity(path) for path in helpers]
    for path in helpers:
        shutil.copy2(path, args.out / path.name)
    try:
        before, _ = read_run(args.before_run, args.before_source, 26)
        after, blocks = read_run(args.after_run, project / "src", 0)
        assert [name for _, name in before["cases"]] == [name for _, name in after["cases"]]
        maps = [{p.name: identity(p) for p in root.glob("*.cs")} for root in (args.before_source, project / "src")]
        assert len(maps[0]) == len(maps[1]) == 281 and maps[0].keys() == maps[1].keys()
        assert {name for name in maps[0] if maps[0][name]["sha256"] != maps[1][name]["sha256"]} == {"EtgMultiplayerMod.cs"}
        for source_map, path in zip(maps, (args.previous_build, args.build)):
            build = load(path)
            assert build["compileExit"] == 0 and len(build["sources"]) == 281
            for descriptor in [*build["references"], *(build[key] for key in ("compiler", "response", "artifact", "log", "runner"))]:
                verify(descriptor)
            assert {Path(row["path"]).name: row["sha256"] for row in build["sources"]} == {
                name: row["sha256"] for name, row in source_map.items()}
        report.update(before=before, after=after, sources=maps, previousBuild=identity(args.previous_build),
                      build=identity(args.build), checks=COUNT, beforeFailures=26, afterFailures=0)
        report["mutations"] = mutations(after["raw"], blocks, args.out)
        report["passed"] = True
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        (args.out / "result.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print("PASS receive fairness: 38 matched checks, 26 before failures, 13 compiled mutants")


if __name__ == "__main__":
    main()
