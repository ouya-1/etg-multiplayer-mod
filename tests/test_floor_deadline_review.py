"""Verify actual extracted floor paths and compiled counterexamples, not native execution."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys

PROJECT = Path(__file__).resolve().parents[1]
PWSH = Path(r"C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe")
INPUTS = {
    "EtgMultiplayerFloors.cs", "EtgMultiplayerBossRushFloors.cs", "BossRushRoutes.cs",
    "EtgMultiplayerFloorTransitionTrace.cs", "EtgMultiplayerLayoutBarrier.cs",
    "EtgMultiplayerGenerationAuthority.cs", "EtgMultiplayerReconnect.cs",
    "EtgMultiplayerProtocol.cs", "EtgMultiplayerLobbyRules.cs", "EtgMultiplayerMod.cs",
    "GameManager.cs", "FloorReadinessProductRegression.cs", "test_floor_readiness_product.ps1",
    "FloorDeadlineTests.cs",
}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest().upper()


def identity(path):
    return {"path": str(path.resolve()), "sha256": digest(path)}


def shell(script, args, log):
    command = [str(PWSH), "-NoProfile", "-File", str(script), *map(str, args)]
    with log.open("wb") as stream:
        result = subprocess.run(command, cwd=PROJECT, stdout=stream, stderr=subprocess.STDOUT)
    require(result.returncode == 0, f"Command failed ({result.returncode}): {log}")
    return {"command": command, "exit": result.returncode, "log": identity(log)}


def verify_compilation(directory, result, name):
    names = ["FloorProductPaths.cs", "NativeRouteBoundary.cs", "EtgMultiplayerBossRushFloors.cs",
             "BossRushRoutes.cs", "EtgMultiplayerFloorTransitionTrace.cs", "EtgMultiplayerLobbyRules.cs",
             "FloorReadinessProductRegression.cs", "FloorDeadlineTests.cs"]
    # Match the runner's WINDIR spelling without normalizing any compiler arguments.
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    exe = directory / "FloorReadinessProductRegression.exe"
    command = [str(compiler), "/nologo", "/utf8output", "/langversion:5", f"/out:{exe}",
               *(str(directory / filename) for filename in names),
               "/define:RECOVERY_FLOOR_INTEGRATION;FLOOR_DEADLINE_PROBE"]
    require(result["compileCommand"] == command, f"{name}: exact compiler command")
    require(result["compiler"] == {"path": str(compiler), "sha256": digest(compiler)},
            f"{name}: compiler identity")
    require(result["compiledInputs"] == [identity(directory / filename) for filename in names],
            f"{name}: compiled input identities")
    require(digest(exe) == result["executableSha256"], f"{name}: executable identity")
    return identity(compiler)


def read_run(directory, out, name, failure, source):
    result = load(directory / "result.json")
    manifest = load(directory / "inputs.json")
    require(len(manifest) == len(INPUTS) and {Path(row["snapshot"]).name for row in manifest} == INPUTS,
            f"{name}: frozen input set")
    for row in manifest:
        path = Path(row["snapshot"])
        require(path.parent == directory and digest(path) == row["sha256"], f"{name}: input identity {path}")
    require(digest(directory / "EtgMultiplayerFloors.cs") == digest(source), f"{name}: actual floor source")
    require(result["passed"] and result["compileExit"] == 0 and result["testExit"] == int(failure)
            and result["expectedFailure"] == failure and result["protocol"] == 127
            and result["recoveryProbe"] and result["deadlineProbe"]
            and not result["nativeUnityExecution"] and not result["harmonyExecution"], f"{name}: run status")
    compiler = verify_compilation(directory, result, name)
    lines = (directory / "test.log").read_text(encoding="utf-8-sig").splitlines()
    require(lines == result["output"], f"{name}: raw output identity")
    cases = [line for line in lines if line.startswith(("PASS ", "FAIL "))]
    failures = [line for line in cases if line.startswith("FAIL ")]
    summary = [line for line in lines if line.startswith("FLOOR-READINESS checks=")]
    require(len(cases) == 232 and len(summary) == 1, f"{name}: complete 232 checks")
    require(re.fullmatch(r"FLOOR-READINESS checks=232 failures=" + str(len(failures))
                        + r" .*", summary[0]) is not None, f"{name}: exact summary")
    require(failures == result["failures"] and bool(failures) == failure, f"{name}: counterexamples")
    spans_path = out / (name + "-spans.json")
    span_verifier = PROJECT / "tests/verify_floor_product_spans.ps1"
    span_receipt = shell(span_verifier, ["-Run", directory, "-Out", spans_path],
                         out / (name + "-spans.log"))
    spans = load(spans_path)
    require(spans["passed"] and spans["contractVersion"] == 2
            and spans["expectedMemberCount"] == len(spans["members"])
            and spans["protocolLiterals"] == 1, f"{name}: exact member extraction contract")
    require(spans["verifier"] == identity(span_verifier)
            and digest(span_verifier) == digest(out / span_verifier.name),
            f"{name}: frozen span verifier identity")
    parser_names = {"Microsoft.CodeAnalysis.dll", "Microsoft.CodeAnalysis.CSharp.dll"}
    require(len(spans["parser"]) == 2 and {Path(row["path"]).name for row in spans["parser"]} == parser_names,
            f"{name}: exact parser assembly set")
    for row in spans["parser"]:
        require(row == identity(Path(row["path"])), f"{name}: parser assembly identity")
    encoded = {}
    for row in spans["members"]:
        for key in ("source", "generated"):
            path = Path(row[key]["path"])
            require(digest(path) == row[key]["sha256"], f"{name}: span file")
            encoded[str(path)] = path.read_text(encoding="utf-8-sig", newline="").encode("utf-16-le")
        a = encoded[row["source"]["path"]]
        b = encoded[row["generated"]["path"]]
        start, other, length = row["sourceStart"], row["generatedStart"], row["length"]
        require(a[start * 2:(start + length) * 2] == b[other * 2:(other + length) * 2],
                f"{name}: verbatim UTF-16 member {row['member']}")
    members = {row["member"] for row in spans["members"]}
    require({"AcceptFloorDescriptor", "TickExplicitFloor", "TickLobbyLoadBarrier",
             "ExplicitFloorRecoveryReady", "RecoveryBaselineReady", "NativePlayerInputReady",
             "LoadCustomLevel", "LoadNextLevel", "GetLevelDefinitionFromName"} <= members,
            f"{name}: required actual product/native route methods")
    return {"result": identity(directory / "result.json"), "manifest": identity(directory / "inputs.json"),
            "log": identity(directory / "test.log"), "spans": identity(spans_path),
            "spanReceipt": span_receipt, "spanVerifier": identity(span_verifier),
            "parser": spans["parser"], "memberCount": len(spans["members"]),
            "checks": len(cases), "failures": failures, "compiler": compiler,
            "inputs": {path.name: digest(path) for path in (directory / x for x in INPUTS)},
            "caseNames": [line[5:] for line in cases]}


MUTANTS = (
    ("unbounded", "elapsed >= ClientFloorWaitSeconds;", "elapsed >= float.MaxValue;",
     "deadline finite native failure tt5"),
    ("strict-boundary", "elapsed >= ClientFloorWaitSeconds;", "elapsed > ClientFloorWaitSeconds;",
     "deadline equality cannot publish late ready"),
    ("retry-renews", "if (!clientFloorNativeWaitStarted)", "if (true)",
     "deadline repeated native exceptions do not renew attempt"),
    ("recovery-bypass", "return ClientFloorWaitAllowsReady()", "return true",
     "deadline recovery cannot bypass expiry before tick"),
    ("wire", "clientFloorWaitWire == wireSessionId && ", "",
     "deadline stale owner cannot settle or ready wire"),
    ("host", "clientFloorWaitHost.Equals(manualPeer)", "true",
     "deadline stale owner cannot settle or ready host"),
    ("slot", "clientFloorWaitSlot == mySlot;", "true;",
     "deadline stale owner cannot settle or ready slot"),
    ("no-disarm", "clientFloorWait = null;\n                pendingStartSeen = false;",
     "pendingStartSeen = false;", "deadline successful attempt disarms timer"),
    ("no-latch", "clientFloorWaitFailed = true;", "clientFloorWaitFailed = false;",
     "deadline late native completion cannot become ready tt5"),
    ("no-lobby-return", "if (!sessionStarted || currentFloorDescriptor == null) return;", "",
     "deadline lobby teardown cannot fall through into cleared descriptor"),
    ("no-admit", "BeginClientFloorWait(floor);", "",
     "deadline finite native failure tt5"),
    ("wrong-clock", "float elapsed = Time.realtimeSinceStartup - clientFloorWaitStartedAt;",
     "float elapsed = Time.unscaledTime - clientFloorWaitStartedAt;",
     "deadline realtime expiry independent of frame delta and scaled clock"),
)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--before", type=Path, required=True)
    parser.add_argument("--after", type=Path, required=True)
    parser.add_argument("--source-before", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    out = args.out.resolve()
    out.mkdir()
    shutil.copy2(__file__, out / Path(__file__).name)
    span_verifier = PROJECT / "tests/verify_floor_product_spans.ps1"
    shutil.copy2(span_verifier, out / span_verifier.name)
    results = {"status": "INCOMPLETE", "nativeUnityExecution": False, "mutations": [],
               "verifier": identity(out / Path(__file__).name),
               "spanVerifier": identity(out / span_verifier.name),
               "invocation": {"argv": sys.argv, "cwd": str(Path.cwd()),
                              "python": identity(Path(sys.executable)), "windir": os.environ["WINDIR"],
                              "before": str(args.before.resolve()), "after": str(args.after.resolve()),
                              "sourceBefore": str(args.source_before.resolve()), "out": str(out)}}
    try:
        before = read_run(args.before.resolve(), out, "before", True, args.source_before.resolve())
        after = read_run(args.after.resolve(), out, "after", False, PROJECT / "src/EtgMultiplayerFloors.cs")
        results.update(before=before, after=after)
        require(before["compiler"] == after["compiler"], "Before/after compiler identity")
        require(before["caseNames"] == after["caseNames"], "Before/after run the same ordered checks")
        require([name for name in INPUTS if before["inputs"][name] != after["inputs"][name]]
                == ["EtgMultiplayerFloors.cs"], "Only actual floor product changed")
        original = (args.after / "EtgMultiplayerFloors.cs").read_text(encoding="utf-8-sig")
        for name, old, new, expected in MUTANTS:
            require(original.count(old) == 1, f"Unique mutation: {name}")
            source = out / (name + "-src")
            source.mkdir()
            for filename in ("EtgMultiplayerFloors.cs", "EtgMultiplayerBossRushFloors.cs",
                             "BossRushRoutes.cs", "EtgMultiplayerFloorTransitionTrace.cs"):
                shutil.copy2(args.after / filename, source / filename)
            changed = source / "EtgMultiplayerFloors.cs"
            changed.write_text(original.replace(old, new), encoding="utf-8", newline="\n")
            run = out / name
            receipt = shell(PROJECT / "tests/test_floor_readiness_product.ps1",
                            ["-FloorSource", source, "-FrozenCommon", args.after.resolve(), "-Out", run,
                             "-RecoveryProbe", "-DeadlineProbe", "-ExpectFailure"], out / (name + ".log"))
            proof = read_run(run, out, name, True, changed)
            require(proof["compiler"] == after["compiler"], f"{name}: unchanged compiler")
            require(proof["caseNames"] == after["caseNames"], f"{name}: unchanged ordered checks")
            require([filename for filename in INPUTS if proof["inputs"][filename] != after["inputs"][filename]]
                    == ["EtgMultiplayerFloors.cs"], f"{name}: only actual floor product mutated")
            require("FAIL " + expected in proof["failures"], f"Mutant must detect intended fault: {name}")
            results["mutations"].append({"name": name, "old": old, "new": new,
                                         "expected": expected, "source": identity(changed),
                                         "receipt": receipt, "proof": proof})
            print(f"DETECTED {name}", flush=True)
        results["status"] = "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
    except Exception as error:
        results["error"] = repr(error)
        raise
    finally:
        (out / "result.json").write_text(json.dumps(results, indent=2) + "\n", encoding="utf-8")
    print(f"FLOOR-DEADLINE-REVIEW mutations={len(results['mutations'])} out={out}", flush=True)


if __name__ == "__main__":
    main()
