import argparse
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile


DOTNET = Path(r"C:\Program Files\dotnet\dotnet.exe")
CSC = Path(r"C:\Program Files\dotnet\sdk\8.0.423\Roslyn\bincore\csc.dll")
FRAMEWORK = Path(r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319")
DEPENDENCIES = ("0Harmony.dll", "MonoMod.RuntimeDetour.dll", "MonoMod.Utils.dll", "Mono.Cecil.dll")
EXPECTED_CHECKS = 10
EXPECTED_RED = {
    "registration-exposes-private-choose-spawn-location",
    "fresh-remote-viewport-selects-legal-radius-cell",
    "multifire-followup-excludes-used-cell",
}


def read_text(path):
    return path.read_text(encoding="utf-8-sig")


def brace_member(text, signature):
    signature_at = text.index(signature)
    line_start = text.rfind("\n", 0, signature_at) + 1
    brace_at = text.find("{", signature_at + len(signature))
    if brace_at < 0:
        raise ValueError("No body for " + signature)
    depth = 0
    mode = "code"
    index = brace_at
    while index < len(text):
        char = text[index]
        following = text[index + 1] if index + 1 < len(text) else ""
        if mode == "code":
            if char == '"':
                mode = "string"
            elif char == "'":
                mode = "char"
            elif char == "/" and following == "/":
                mode = "line"
                index += 1
            elif char == "/" and following == "*":
                mode = "block"
                index += 1
            elif char == "{":
                depth += 1
            elif char == "}":
                depth -= 1
                if depth == 0:
                    return text[line_start:index + 1]
        elif mode == "string":
            if char == "\\":
                index += 1
            elif char == '"':
                mode = "code"
        elif mode == "char":
            if char == "\\":
                index += 1
            elif char == "'":
                mode = "code"
        elif mode == "line":
            if char == "\n":
                mode = "code"
        elif mode == "block" and char == "*" and following == "/":
            mode = "code"
            index += 1
        index += 1
    raise ValueError("Unclosed body for " + signature)


def field_member(text, signature, attribute=None):
    signature_at = text.index(signature)
    line_start = text.rfind("\n", 0, signature_at) + 1
    if attribute is not None:
        attribute_at = text.rfind(attribute, 0, signature_at)
        if attribute_at < 0:
            raise ValueError("Missing attribute for " + signature)
        attribute_start = text.rfind("\n", 0, attribute_at) + 1
        attribute_end = text.find("\n", attribute_at)
        if text[attribute_end + 1:line_start].strip():
            raise ValueError("Attribute is not attached to " + signature)
        line_start = attribute_start
    end = text.index(";", signature_at) + 1
    return text[line_start:end]


def extract_product(targets, views):
    viewport = re.search(r"private (?:sealed class|struct) PlayerViewport\b", views)
    members = [
        ("remoteTargetBodies",
         field_member(targets, "private readonly Dictionary<int, SpeculativeRigidbody> remoteTargetBodies =")),
        ("PlayerViewport", brace_member(views, viewport.group())),
        ("EnemyViewportScope", brace_member(views, "private sealed class EnemyViewportScope")),
        ("enemyViewportScope",
         field_member(views, "private static EnemyViewportScope enemyViewportScope;", "[ThreadStatic]")),
        ("NativeBehaviorActor",
         field_member(views, "private static readonly FieldInfo NativeBehaviorActor =")),
        ("playerViewportAccepted/remoteEnemyViewportScopes",
         field_member(views, "private long playerViewportAccepted, remoteEnemyViewportScopes;")),
        ("TryRemoteViewport", brace_member(views, "private bool TryRemoteViewport(")),
        ("InstallTargetHooks", brace_member(targets, "private void InstallTargetHooks(")),
        ("InstallEnemyViewportHooks", brace_member(views, "private void InstallEnemyViewportHooks(")),
        ("EnemyViewportPrefix", brace_member(views, "public static void EnemyViewportPrefix(")),
        ("EnemyViewportFinalizer", brace_member(views, "public static Exception EnemyViewportFinalizer(")),
        ("EnemyViewportQueryPrefix", brace_member(views, "public static bool EnemyViewportQueryPrefix(")),
    ]
    return members


def product_source(members):
    header = (
        "using System;\n"
        "using System.Collections.Generic;\n"
        "using System.Reflection;\n"
        "using Dungeonator;\n"
        "using HarmonyLib;\n"
        "using UnityEngine;\n\n"
        "namespace EtgMultiplayer\n"
        "{\n"
        "    public partial class EtgMultiplayerPlugin\n"
        "    {\n"
    )
    body = "\n\n".join(member[1] for member in members)
    return header + body + "\n    }\n}\n"


def native_source(method):
    return (
        "using Dungeonator;\n"
        "using UnityEngine;\n\n"
        "public partial class RemoteShootBehavior\n"
        "{\n"
        + method
        + "\n}\n"
    )


def remove_registration(text):
    marker = 'harmony.Patch(AccessTools.Method(typeof(RemoteShootBehavior), "ChooseSpawnLocation"),'
    patch_at = text.index(marker)
    start = text.rfind("\n", 0, patch_at) + 1
    end = text.index(");", patch_at) + 2
    line_end = text.find("\n", end)
    if line_end < 0:
        line_end = len(text)
    return text[:start] + text[line_end + 1:]


def git_show(repo, revision, relative):
    result = subprocess.run(
        ["git", "-C", str(repo), "show", revision + ":" + relative],
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        check=False,
    )
    if result.returncode != 0:
        raise RuntimeError(result.stderr.decode("utf-8", errors="replace"))
    return result.stdout.decode("utf-8-sig")


def reparse_point(path):
    if os.path.islink(path):
        return True
    attributes = getattr(os.lstat(path), "st_file_attributes", 0)
    return bool(attributes & 0x400)


def prepare_output(value):
    raw = Path(value).expanduser()
    if not raw.is_absolute():
        raise ValueError("Output must be absolute")
    temp_root = Path(tempfile.gettempdir()).resolve(strict=True)
    parent = raw.parent.resolve(strict=True)
    if parent != temp_root and temp_root not in parent.parents:
        raise ValueError("Output must be under TEMP")
    output = parent / raw.name
    output.mkdir(exist_ok=False)
    if reparse_point(output):
        raise ValueError("Output root is a reparse point: " + str(output))
    return output.resolve(strict=True)


def write_text(path, text):
    with path.open("w", encoding="utf-8", newline="") as stream:
        stream.write(text)


def write_bytes(path, data):
    with path.open("wb") as stream:
        stream.write(data)


def compile_and_run(output, label, product_text, native_text, harness, dependencies):
    run_dir = output / label
    run_dir.mkdir()
    product = run_dir / "ProductHooks.cs"
    native = run_dir / "NativeChooseSpawnLocation.cs"
    write_text(product, product_text)
    write_text(native, native_text)
    for dependency in dependencies:
        shutil.copy2(dependency, run_dir / dependency.name)
    executable = run_dir / "RemoteShootViewportTests.exe"
    command = [
        str(DOTNET),
        str(CSC),
        "-nologo",
        "-noconfig",
        "-nostdlib+",
        "-utf8output",
        "-codepage:65001",
        "-langversion:7.3",
        "-platform:x64",
        "-target:exe",
        "-out:" + str(executable),
        "-r:" + str(FRAMEWORK / "mscorlib.dll"),
        "-r:" + str(FRAMEWORK / "System.dll"),
        "-r:" + str(FRAMEWORK / "System.Core.dll"),
        "-r:" + str(run_dir / "0Harmony.dll"),
        str(product),
        str(native),
        str(harness),
    ]
    compiled = subprocess.run(
        command,
        cwd=str(run_dir),
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        timeout=120,
        check=False,
    )
    write_bytes(run_dir / "compile.log", compiled.stdout + compiled.stderr)
    record = {
        "label": label,
        "command": command,
        "compileExit": compiled.returncode,
        "executionExit": None,
        "checks": 0,
        "failureCount": 0,
        "failedChecks": [],
        "failureDetails": [],
        "caseNames": [],
        "summary": None,
        "compileLog": str(run_dir / "compile.log"),
        "runLog": str(run_dir / "run.log"),
        "compileStdout": "",
        "compileStderr": "",
        "executionStdout": "",
        "executionStderr": "",
        "error": None,
    }
    compile_stdout = compiled.stdout.decode("utf-8-sig", errors="replace")
    compile_stderr = compiled.stderr.decode("utf-8-sig", errors="replace")
    record["compileStdout"] = compile_stdout.replace("\r\n", "\n").replace("\r", "\n")
    record["compileStderr"] = compile_stderr.replace("\r\n", "\n").replace("\r", "\n")
    if compiled.returncode != 0:
        record["error"] = "compile exit " + str(compiled.returncode)
        return record
    executed = subprocess.run(
        [str(executable)],
        cwd=str(run_dir),
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        timeout=120,
        check=False,
    )
    write_bytes(run_dir / "run.log", executed.stdout + executed.stderr)
    output_text = executed.stdout.decode("utf-8-sig", errors="replace")
    output_text = output_text.replace("\r\n", "\n").replace("\r", "\n")
    error_text = executed.stderr.decode("utf-8-sig", errors="replace")
    error_text = error_text.replace("\r\n", "\n").replace("\r", "\n")
    record["executionStdout"] = output_text
    record["executionStderr"] = error_text
    cases = re.findall(r"^(PASS|FAIL) ([A-Za-z0-9_.-]+)(?: (.*))?$", output_text, re.MULTILINE)
    summary = re.search(
        r"^SUMMARY checks=(\d+) failures=(\d+) nativeExecuted=false usedWindow=false "
        r"scope=CLR_HARMONY_NATIVE_CHOOSE_MODEL_ROOM$",
        output_text,
        re.MULTILINE,
    )
    record["executionExit"] = executed.returncode
    record["checks"] = len(cases)
    record["caseNames"] = [name for state, name, detail in cases]
    record["failedChecks"] = [name for state, name, detail in cases if state == "FAIL"]
    record["failureDetails"] = [
        name + (": " + detail if detail else "")
        for state, name, detail in cases if state == "FAIL"
    ]
    record["failureCount"] = len(record["failedChecks"])
    record["summary"] = summary.group(0) if summary else None
    record["summaryChecks"] = int(summary.group(1)) if summary else None
    record["summaryFailures"] = int(summary.group(2)) if summary else None
    if summary is None:
        record["error"] = "missing test summary"
    return record


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--source-directory", type=Path, required=True)
    parser.add_argument("--native-directory", type=Path, required=True)
    parser.add_argument("--output-directory", type=Path, required=True)
    parser.add_argument("--revision", default="c3649ce0")
    parser.add_argument("--bepinex-core", type=Path)
    parser.add_argument("--case", choices=("baseline", "candidate", "omit-hook"), required=True)
    args = parser.parse_args()

    output = prepare_output(args.output_directory)
    report = {
        "schema": 1,
        "case": args.case,
        "status": "ERROR",
        "expectedOutcomeMet": False,
        "error": None,
        "command": sys.argv,
        "outputRoot": str(output),
        "baselineRevision": args.revision,
        "sourceDirectory": str(args.source_directory),
        "nativeDirectory": str(args.native_directory),
        "compiler": str(CSC),
        "dependencies": [],
        "nativeExecuted": False,
        "usedWindow": False,
        "scope": "CLR_HARMONY_NATIVE_CHOOSE_MODEL_ROOM",
        "checks": 0,
        "failures": 0,
        "failedChecks": [],
        "failureDetails": [],
        "extractedMembers": [],
        "runs": {},
        "compilerExit": None,
        "executionExit": None,
        "limitations": [
            "Harmony, product callbacks and ChooseSpawnLocation are executed in CLR; no Unity or game process is loaded.",
            "RoomHandler selection, room membership, occupancy and RNG are finite-cell ports; native room selection did not execute.",
            "Target selection, LocalVitalsReady, Unity object lifetime and clock are ports, not runtime acceptance.",
            "Update and ContinuousUpdate wiring is not extracted; both call the same private ChooseSpawnLocation, invoked as initial then follow-up.",
            "No WINDOW pairing is used; all checks are synchronous in one process.",
            "One stage runs per invocation; an external Get-Process check immediately before this compile is required, and this report makes no concurrency guarantee.",
        ],
    }
    try:
        repo = Path(__file__).resolve().parents[1]
        source_directory = args.source_directory.resolve(strict=True)
        native_directory = args.native_directory.resolve(strict=True)
        bepinex_core = (args.bepinex_core or (repo.parent / "BepInEx" / "core")).resolve(strict=True)
        harness = repo / "tests" / "RemoteShootViewportTests.cs"
        dependencies = [bepinex_core / name for name in DEPENDENCIES]
        for required in dependencies + [harness, DOTNET, CSC]:
            if not required.is_file():
                raise FileNotFoundError(str(required))
        report["sourceDirectory"] = str(source_directory)
        report["nativeDirectory"] = str(native_directory)
        report["dependencies"] = [str(path) for path in dependencies]

        baseline_targets = git_show(repo, args.revision, "src/EtgMultiplayerTargets.cs")
        baseline_views = git_show(repo, args.revision, "src/EtgMultiplayerEnemyViews.cs")
        candidate_targets = read_text(source_directory / "EtgMultiplayerTargets.cs")
        candidate_views = read_text(source_directory / "EtgMultiplayerEnemyViews.cs")
        native_text = read_text(native_directory / "RemoteShootBehavior.cs")

        if args.case == "baseline":
            selected_members = extract_product(baseline_targets, baseline_views)
            selected_product = product_source(selected_members)
        else:
            selected_members = extract_product(candidate_targets, candidate_views)
            selected_product = product_source(selected_members)
            if args.case == "omit-hook":
                selected_product = remove_registration(selected_product)
        choose_method = brace_member(native_text, "private void ChooseSpawnLocation()")
        report["extractedMembers"] = [name for name, source in selected_members] + ["ChooseSpawnLocation"]
        generated_native = native_source(choose_method)

        run = compile_and_run(
            output, args.case, selected_product, generated_native, harness, dependencies)
        report["runs"][args.case] = run
        report["checks"] = run["checks"]
        report["failures"] = run["failureCount"]
        report["failedChecks"] = run["failedChecks"]
        report["failureDetails"] = run["failureDetails"]
        report["compilerExit"] = run["compileExit"]
        report["executionExit"] = run["executionExit"]

        if run["compileExit"] != 0:
            raise RuntimeError("compile failed: " + str(run["error"]))
        if run["executionExit"] is None:
            raise RuntimeError("test did not execute")
        if run["checks"] != EXPECTED_CHECKS or run["summaryChecks"] != EXPECTED_CHECKS:
            raise RuntimeError("check count mismatch")
        if len(set(run["caseNames"])) != EXPECTED_CHECKS:
            raise RuntimeError("check names are not unique")
        if run["summaryFailures"] != run["failureCount"]:
            raise RuntimeError("summary failure count mismatch")
        if args.case == "candidate":
            if run["executionExit"] != 0 or run["failureCount"] != 0 or run["summaryFailures"] != 0:
                raise RuntimeError("candidate did not turn green")
            report["status"] = "GREEN"
        else:
            if run["executionExit"] != 1:
                raise RuntimeError(args.case + " did not execute red")
            if set(run["failedChecks"]) != EXPECTED_RED:
                raise RuntimeError(args.case + " failure set mismatch")
            report["status"] = "RED"
        report["expectedOutcomeMet"] = True
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        with (output / "result.json").open("w", encoding="utf-8") as stream:
            json.dump(report, stream, indent=2, ensure_ascii=False)
        print(json.dumps({
            "case": report["case"],
            "status": report["status"],
            "expectedOutcomeMet": report["expectedOutcomeMet"],
            "checks": report["checks"],
            "failures": report["failures"],
            "nativeExecuted": report["nativeExecuted"],
            "usedWindow": report["usedWindow"],
            "outputRoot": report["outputRoot"],
            "error": report["error"],
        }, ensure_ascii=False))


if __name__ == "__main__":
    main()
