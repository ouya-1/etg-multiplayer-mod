"""Bind goop write-site regressions to actual product spans, native IL and mutants."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

from test_authored_audio_review import identity, verify, project
from test_recovery_journal_income_review import exact, load

COUNT = 33
MEMBERS = ["InstallGoopHooks", "GoopEffectPostfix", "GoopIgniteCellPostfix",
           "GoopEffectAllowed", "GoopEffectPrefix", "GoopProcessActorPrefix",
           "GoopPlayerStepAllowed", "GoopPlayerStepTranspiler"]
DEPENDENCIES = ["0Harmony.dll", "Mono.Cecil.dll", "MonoMod.RuntimeDetour.dll", "MonoMod.Utils.dll"]


def cases(path, count, failures):
    text = exact(path).replace("\r\n", "\n")
    rows = re.findall(r"^(PASS|FAIL) ([^\r\n:]+)(?:: assertion failed)?$", text, re.MULTILINE)
    assert len(rows) == count and len({name for _, name in rows}) == count
    assert sum(status == "FAIL" for status, _ in rows) == failures
    assert f"SUMMARY checks={count} failures={failures} " in text
    return rows


def read_run(directory, source, failures):
    row = load(directory / "result.json")
    for descriptor in row["hashes"]:
        verify(descriptor)
    assert row["compileExit"] == 0 and row["testExit"] == (1 if failures else 0)
    assert row["actualHarmony"] is True and row["nativeUnityExecution"] is False
    inputs = {Path(item["path"]).name: item for item in row["inputs"]}
    assert set(inputs) == {"EtgMultiplayerGoop.cs", "GoopStepAuthorityTests.cs",
                           "test_goop_step_authority.ps1", "extract_product_members.ps1"}
    for name, descriptor in inputs.items():
        assert identity(directory / "inputs" / name)["sha256"] == descriptor["sha256"]
        current = source / name if name == "EtgMultiplayerGoop.cs" else Path(descriptor["path"])
        assert identity(current)["sha256"] == descriptor["sha256"]
    command = row["command"]
    assert {Path(arg).name for arg in command if arg.endswith(".cs")} == {
        "ProductMembers.cs", "GoopStepAuthorityTests.cs"}
    assert command[1:6] == ["-nologo", "-noconfig", "-utf8output", "-langversion:5", "-optimize+"]
    assert len(command) == 12 and len([arg for arg in command if arg.startswith("-r:")]) == 3
    for argument in command:
        if argument.startswith("-r:"):
            path = Path(argument[3:])
            assert path.is_file()
    extraction = load(directory / "ProductMembers.cs.identity.json")
    for item in [extraction["output"], extraction["extractor"], *extraction["parser"]]:
        verify(item)
    names = [item["member"] for item in extraction["members"]]
    assert names == MEMBERS[:6 if failures else 8]
    blocks = {}
    for item in extraction["members"]:
        path = Path(item["source"])
        assert path == directory / "inputs/EtgMultiplayerGoop.cs"
        assert identity(path)["sha256"] == item["sha256"]
        encoded = exact(path).encode("utf-16-le")
        blocks[item["member"]] = encoded[item["start"] * 2:
            (item["start"] + item["length"]) * 2].decode("utf-16-le")
    expected = ("using HarmonyLib;\nusing System.Reflection;\nusing System.Reflection.Emit;\n"
                "using System;\nusing System.Collections.Generic;\nusing System.Text;\nusing UnityEngine;\n"
                "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {\n"
                + "\n".join(blocks.values()) + "\n} }\n")
    assert exact(directory / "ProductMembers.cs") == expected
    return {"descriptor": identity(directory / "result.json"), "raw": row,
            "cases": cases(directory / "run.log", COUNT, failures)}, blocks


def mutations(run, blocks, out):
    source = Path(next(arg for arg in run["command"] if arg.endswith("ProductMembers.cs")))
    text = exact(source)
    changes = [
        ("client-may-write", "GoopPlayerStepAllowed", "plugin.hosting &&", "true &&", "native-step-client"),
        ("host-cannot-write", "GoopPlayerStepAllowed", "plugin.hosting &&", "false &&", "native-step-host"),
        ("install-may-write", "GoopPlayerStepAllowed", "!plugin.goopNativeInstalling", "true", "write-site-authority-host-install"),
        ("replay-may-write", "GoopPlayerStepAllowed", "!plugin.applyingNetworkGoop", "true", "write-site-authority-host-replay"),
        ("invert-write-branch", "GoopPlayerStepTranspiler", "OpCodes.Brtrue, write", "OpCodes.Brfalse, write", "native-step-client"),
        ("accept-wrong-method", "GoopPlayerStepTranspiler", "!Equals(__originalMethod, process)", "false", "reject-native-shape-wrong-method"),
        ("accept-multiple-stores", "GoopPlayerStepTranspiler", "stores != 1", "stores == 0", "reject-native-shape-duplicate"),
        ("accept-exception-region", "GoopPlayerStepTranspiler", "instruction.blocks.Count != 0", "false", "reject-native-shape-exception-block"),
        ("lose-incoming-label", "GoopPlayerStepTranspiler", "gate.labels.AddRange(store.labels);", "", "transpiler-preserves-input-and-incoming-label"),
        ("mutate-original-body", "GoopPlayerStepTranspiler", "body.Add(new CodeInstruction(instruction));",
         "body.Add(instruction);", "transpiler-preserves-input-and-incoming-label"),
        ("omit-victim-prefix", "InstallGoopHooks", 'prefix: new HarmonyMethod(GetType().GetMethod("GoopProcessActorPrefix"))',
         "prefix: null", "native-step-remote"),
        ("omit-installed-transpiler", "InstallGoopHooks", 'transpiler: new HarmonyMethod(GetType().GetMethod("GoopPlayerStepTranspiler"))',
         "transpiler: null", "actual-installer-registers-step-transpiler"),
    ]
    runtime = out / "runtime"
    runtime.mkdir()
    for name in DEPENDENCIES:
        shutil.copy2(source.parent / name, runtime / name)
    rows = []
    for label, member, old, new, expected in changes:
        block = blocks[member]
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
            command = [str(exe), run["runCommand"][1]]
            tested = subprocess.run(command, capture_output=True, timeout=60)
            log = runtime / (label + "-run.log")
            log.write_bytes(tested.stdout + tested.stderr)
            row.update(testExit=tested.returncode, testCommand=command, testLog=identity(log),
                       artifact=identity(exe), failures=len(re.findall(r"^FAIL ", exact(log), re.MULTILINE)))
        (out / "mutations.json").write_text(json.dumps(rows, indent=2) + "\n", encoding="utf-8")
        assert compiled.returncode == 0 and row["testExit"] == 1, label
        assert ("FAIL", expected) in cases(log, COUNT, row["failures"]), label
        print("KILLED", label, flush=True)
    return rows


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("before-source", "before-run", "after-run", "previous-build", "build", "native-il", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    for key, value in vars(args).items():
        setattr(args, key, value.resolve())
    args.out.mkdir(parents=True, exist_ok=False)
    report = {"passed": False, "command": [sys.executable, *sys.argv], "nativeUnityExecution": False,
              "deployed": False, "terminalItems": 0, "semanticDenominator": None,
              "open": ["client-authored goop shape/transform requests and host result installation",
                       "autonomous cell dynamics and authoritative victim-effect causes",
                       "per-resource native acceptance, all eight groups and full audio pose/baseline",
                       "formal protection drift, incremental audit and isolated two-end acceptance"]}
    helpers = [Path(__file__), project / "tests/test_authored_audio_review.py",
               project / "tests/test_recovery_journal_income_review.py"]
    report["tools"] = [identity(path) for path in helpers]
    for path in helpers:
        shutil.copy2(path, args.out / path.name)
    try:
        before, _ = read_run(args.before_run, args.before_source, 17)
        after, blocks = read_run(args.after_run, project / "src", 0)
        assert [name for _, name in before["cases"]] == [name for _, name in after["cases"]]
        maps = [{p.name: identity(p) for p in root.glob("*.cs")} for root in (args.before_source, project / "src")]
        assert len(maps[0]) == len(maps[1]) == 281 and maps[0].keys() == maps[1].keys()
        assert {name for name in maps[0] if maps[0][name]["sha256"] != maps[1][name]["sha256"]} == {"EtgMultiplayerGoop.cs"}
        for source_map, path in zip(maps, (args.previous_build, args.build)):
            build = load(path)
            assert build["compileExit"] == 0 and len(build["sources"]) == 281
            for descriptor in [*build["references"], *(build[key] for key in ("compiler", "response", "artifact", "log", "runner"))]:
                verify(descriptor)
            assert {Path(row["path"]).name: row["sha256"] for row in build["sources"]} == {
                name: row["sha256"] for name, row in source_map.items()}
        native = load(args.native_il / "result.json")
        assert native["status"] == "PASS" and native["compileExit"] == native["testExit"] == 0
        assert native["nativeUnityExecution"] is False
        for row in native["hashes"]:
            verify(row)
        assert Path(native["runCommand"][1]).resolve() == Path(build["artifact"]["path"]).resolve()
        for name in ("GoopStepNativeIlTests.cs", "test_goop_step_native_il.ps1"):
            assert identity(project / "tests" / name)["sha256"] == identity(args.native_il / name)["sha256"]
        report.update(before=before, after=after, sources=maps, previousBuild=identity(args.previous_build),
                      build=identity(args.build), nativeIl=identity(args.native_il / "result.json"),
                      nativeCases=cases(args.native_il / "run.log", 12, 0), checks=COUNT, beforeFailures=17, afterFailures=0)
        report["mutations"] = mutations(after["raw"], blocks, args.out)
        report["runtimeDependencies"] = [identity(args.out / "runtime" / name) for name in DEPENDENCIES]
        report["passed"] = True
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        (args.out / "result.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print("PASS goop write-site: 33 matched checks, 17 before failures, 12 compiled mutants, 12 native IL checks")


if __name__ == "__main__":
    main()
