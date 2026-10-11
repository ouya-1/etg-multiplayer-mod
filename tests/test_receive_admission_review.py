"""Bind receive capacity admission to pump and real managed adapter regressions."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

from test_receive_fairness_review import FULL, cases, exact, identity, load, project, read_run, verify


def read_adapter(directory, source, failures):
    row = load(directory / "result.json")
    assert row["actualManagedAdapter"] is True and row["nativeTransport"] is False
    assert row["compileExit"] == 0 and row["testExit"] == (1 if failures else 0)
    for descriptor in row["hashes"]:
        verify(descriptor)
    inputs = {Path(item["path"]).name: item for item in row["inputs"]}
    assert len(inputs) == 39
    for name, descriptor in inputs.items():
        assert identity(directory / "inputs" / name)["sha256"] == descriptor["sha256"]
        current = source / name if name.startswith("EtgMultiplayer") else Path(descriptor["path"])
        assert identity(current)["sha256"] == descriptor["sha256"]
    command = row["command"]
    assert len(command) == 39 and command[1:6] == [
        "-nologo", "-noconfig", "-utf8output", "-langversion:5", "-optimize+"]
    assert "-main:EtgMultiplayer.ReceiveAdapterEntry" in command and "-define:FULL_SUITE" in command
    assert {Path(arg).name for arg in command if arg.endswith(".cs")} == FULL | {
        "EtgMultiplayerSteamSocketsTransport.cs", "EtgMultiplayerSteamSocketsNative.cs",
        "EtgMultiplayerWorkScheduler.cs", "EtgMultiplayerBaselineTransfer.cs",
        "ProductMembers.cs", "SendBoundaryFixture.cs", "ReceiveAdapterTests.cs",
        "V01RecoveryTests.cs", "FakeBridgeExports.cs"}
    fixture = exact(directory / "inputs/SendBoundaryTests.cs")
    assert exact(directory / "SendBoundaryFixture.cs") == fixture.replace(
        "internal static class Time", "internal static partial class Time").replace(
        "internal sealed class Peer", "internal sealed partial class Peer")
    extraction = load(directory / "ProductMembers.cs.identity.json")
    for item in [extraction["output"], extraction["extractor"], *extraction["parser"]]:
        verify(item)
    blocks = []
    for item in extraction["members"]:
        path = Path(item["source"])
        assert path.parent == directory / "inputs" and identity(path)["sha256"] == item["sha256"]
        encoded = exact(path).encode("utf-16-le")
        blocks.append(encoded[item["start"] * 2:(item["start"] + item["length"]) * 2].decode("utf-16-le"))
    expected = ("using System.Net.Sockets;\nusing System;\nusing System.Collections.Generic;\n"
                "using System.Text;\nusing UnityEngine;\n"
                "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {\n"
                + "\n".join(blocks) + "\n} }\n")
    assert exact(directory / "ProductMembers.cs") == expected
    return {"descriptor": identity(directory / "result.json"), "raw": row,
            "cases": cases(directory / "run.log", failures, 8)}


def mutations(run, adapter, blocks, out):
    source = Path(next(arg for arg in run["command"] if arg.endswith("ProductMembers.cs")))
    adapter_source = Path(next(arg for arg in adapter["command"] if arg.endswith("ProductMembers.cs")))
    text, adapter_text = exact(source), exact(adapter_source)
    block = blocks["PumpReceive"]
    changes = [
        ("no-count-reservation", "deferredDatagrams.Count < DeferredQueueCapacity", "true",
         "full-count-reserves-before-read-0E"),
        ("no-byte-reservation", "deferredQueueBytes <= DeferredQueueByteCapacity - nativeMaximum", "true",
         "reserve-whole-adapter-maximum-1200"),
        ("reserve-small-packet-only", "DeferredQueueByteCapacity - nativeMaximum", "DeferredQueueByteCapacity - 16",
         "reserve-whole-adapter-maximum-65535"),
        ("reject-exact-byte-room", "deferredQueueBytes <= DeferredQueueByteCapacity - nativeMaximum",
         "deferredQueueBytes < DeferredQueueByteCapacity - nativeMaximum", "exact-byte-reservation-allows-read-1200"),
        ("invalid-zero-maximum", "nativeMaximum > 0", "nativeMaximum >= 0", "invalid-adapter-maximum-cannot-read-0"),
        ("pressure-stops-without-drain", "receivePreferDeferred || !nativeReady || !nativeRoom",
         "receivePreferDeferred || !nativeReady", "full-count-reserves-before-read-0E"),
        ("read-without-reservation", "if (!nativeReady || !nativeRoom)", "if (!nativeReady)",
         "invalid-adapter-maximum-cannot-read-0"),
    ]
    runtime = out / "mutants"
    runtime.mkdir()
    rows = []
    for label, old, new, expected in changes:
        assert block.count(old) == text.count(block) == adapter_text.count(block) == 1, label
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
        assert ("FAIL", expected) in cases(log, row["failures"], 51), label
        if label == "no-count-reservation":
            target = runtime / "adapter-no-count-reservation.cs"
            target.write_text(adapter_text.replace(block, block.replace(old, new)), encoding="utf-8", newline="")
            exe = runtime / "adapter-no-count-reservation.exe"
            command = [str(target) if arg == str(adapter_source) else "-out:" + str(exe)
                       if arg.startswith("-out:") else arg for arg in adapter["command"]]
            compiled = subprocess.run(command, capture_output=True, timeout=60)
            log = runtime / "adapter-no-count-compile.log"
            log.write_bytes(compiled.stdout + compiled.stderr)
            row["adapter"] = {"command": command, "source": identity(target),
                              "compileExit": compiled.returncode, "compileLog": identity(log)}
            assert compiled.returncode == 0
            tested = subprocess.run([str(exe)], capture_output=True, timeout=60)
            log = runtime / "adapter-no-count-run.log"
            log.write_bytes(tested.stdout + tested.stderr)
            failures = len(re.findall(r"^FAIL ", exact(log), re.M))
            row["adapter"].update(testCommand=[str(exe)], testExit=tested.returncode,
                                  testLog=identity(log), artifact=identity(exe), failures=failures)
            assert tested.returncode == 1 and ("FAIL", "actual-adapter-full-count-0E") in cases(log, failures, 8)
        (out / "mutations.json").write_text(json.dumps(rows, indent=2) + "\n", encoding="utf-8")
        print("KILLED", label, flush=True)
    return rows


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("before-source", "before-run", "after-run", "adapter-before", "adapter-after",
                 "previous-build", "build", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    for key, value in vars(args).items():
        setattr(args, key, value.resolve())
    args.out.mkdir(parents=True, exist_ok=False)
    report = {"passed": False, "command": [sys.executable, *sys.argv], "nativeUnityExecution": False,
              "nativeTransport": False, "deployed": False, "terminalItems": 0, "semanticDenominator": None,
              "open": ["per-peer fairness and native performance; adapter contract/reentry violations",
                       "all message application faults and remaining work across all eight groups",
                       "full audio pose/baseline, formal drift, incremental audit and two-end acceptance"]}
    tools = [Path(__file__), project / "tests/test_receive_fairness_review.py",
             project / "tests/test_authored_audio_review.py", project / "tests/test_recovery_journal_income_review.py"]
    report["tools"] = [identity(path) for path in tools]
    for path in tools:
        shutil.copy2(path, args.out / path.name)
    try:
        before, _ = read_run(args.before_run, args.before_source, 11, 51)
        after, blocks = read_run(args.after_run, project / "src", 0, 51)
        adapter_before = read_adapter(args.adapter_before, args.before_source, 5)
        adapter_after = read_adapter(args.adapter_after, project / "src", 0)
        for left, right in ((before, after), (adapter_before, adapter_after)):
            assert [name for _, name in left["cases"]] == [name for _, name in right["cases"]]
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
        report.update(before=before, after=after, adapterBefore=adapter_before, adapterAfter=adapter_after,
                      sources=maps, previousBuild=identity(args.previous_build), build=identity(args.build),
                      checks=51, beforeFailures=11, afterFailures=0, adapterChecks=8, adapterBeforeFailures=5)
        report["mutations"] = mutations(after["raw"], adapter_after["raw"], blocks, args.out)
        report["passed"] = True
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        (args.out / "result.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print("PASS admission: 51 matched checks; 8 actual adapter checks; 7 pump plus 1 adapter mutants")


if __name__ == "__main__":
    main()
