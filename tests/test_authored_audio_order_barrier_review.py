"""Verify the actual lifecycle ordering barrier, matched failures and compiled faults."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys

from test_authored_audio_lifecycle_review import exact, load, read_run, TRANSPORT
from test_authored_audio_review import identity, verify, project
from test_authored_audio_transport_review import cases_from

COUNT = 338
BEFORE_FAILURES = {
    "lifecycle-position-follows-older-journal-event",
    "lifecycle-position-waits-through-partial-journal-drain",
    "lifecycle-position-waits-for-native-post-reserved",
    "lifecycle-position-waits-for-native-post-unreserved",
    "lifecycle-position-waits-for-every-required-peer",
}
BARRIER = "authoredAudioPostsInFlight != 0 || authoredAudioJournal.Count != 0"


def mutations(result, out):
    changes = [
        ("no-journal-barrier", BARRIER, "authoredAudioPostsInFlight != 0",
         "lifecycle-position-follows-older-journal-event"),
        ("no-inflight-barrier", BARRIER, "authoredAudioJournal.Count != 0",
         "lifecycle-position-waits-for-native-post-unreserved"),
        ("both-required", BARRIER, BARRIER.replace("||", "&&"),
         "lifecycle-position-waits-through-partial-journal-drain"),
        ("only-over-budget", BARRIER, BARRIER.replace("Count != 0", "Count > 32"),
         "lifecycle-position-waits-through-partial-journal-drain"),
        ("local-outbox-only", BARRIER, BARRIER.replace("authoredAudioJournal.Count", "peer.sender.Count"),
         "lifecycle-position-waits-for-every-required-peer"),
        ("forget-deferred-emitter", "{ peer.lifecycle.Enqueue(id); continue; }", "{ continue; }",
         "lifecycle-position-follows-older-journal-event"),
        ("block-terminal", "int budget = Math.Min(32, peer.lifecycle.Count);",
         "if (" + BARRIER + ") return;\n            int budget = Math.Min(32, peer.lifecycle.Count);",
         "lifecycle-terminal-remains-available-during-native-post"),
    ]
    runtime = out / "runtime"
    runtime.mkdir()
    dependencies = []
    for path in Path(result["runCommand"]).parent.glob("*.dll"):
        target = runtime / path.name
        shutil.copy2(path, target)
        dependencies.append(identity(target))
    source = next(Path(arg) for arg in result["command"] if Path(arg).name == TRANSPORT)
    text = exact(source)
    rows = []
    for label, old, new, expected in changes:
        assert text.count(old) == 1, (label, text.count(old))
        directory = out / label
        directory.mkdir()
        changed = directory / TRANSPORT
        changed.write_text(text.replace(old, new), encoding="utf-8", newline="")
        exe = runtime / (label + ".exe")
        command = [str(changed) if arg == str(source) else "-out:" + str(exe)
                   if arg.startswith("-out:") else arg for arg in result["command"]]
        compile_result = subprocess.run(command, capture_output=True, timeout=60)
        compile_log = directory / "compile.log"
        compile_log.write_bytes(compile_result.stdout + compile_result.stderr)
        row = {"label": label, "command": command, "compileExit": compile_result.returncode,
               "source": identity(changed), "original": identity(source),
               "compileLog": identity(compile_log), "expectedFailure": expected}
        rows.append(row)
        if compile_result.returncode == 0:
            run = subprocess.run([str(exe)], capture_output=True, timeout=60)
            stdout, stderr = directory / "stdout.bin", directory / "stderr.bin"
            stdout.write_bytes(run.stdout)
            stderr.write_bytes(run.stderr)
            output = run.stdout.decode("utf-8-sig")
            failures = len(re.findall(r"^FAIL ", output, re.MULTILINE))
            row.update(testExit=run.returncode, failures=failures, artifact=identity(exe),
                       stdout=identity(stdout), stderr=identity(stderr))
        (out / "mutations.json").write_text(json.dumps(
            {"rows": rows, "sharedRuntimeDependencies": dependencies}, indent=2) + "\n", encoding="utf-8")
        assert compile_result.returncode == 0, (label, str(compile_log))
        assert row["testExit"] == 1 and row["failures"] > 0, label
        assert ("FAIL", expected) in cases_from(output, failures, COUNT), (label, expected)
        print("KILLED", label, flush=True)
    return {"rows": rows, "sharedRuntimeDependencies": dependencies}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("before-source", "before-run", "after-run", "build", "route", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    args.out = args.out.resolve()
    args.out.mkdir(parents=True, exist_ok=False)
    report = {"passed": False, "command": [sys.executable, *sys.argv],
              "nativeUnityExecution": False, "deployed": False, "terminalItems": 0,
              "semanticDenominator": None,
              "open": ["native command-space pose including offset/orientation",
                       "RTPC and event-specific one-shot/loop/stop semantics",
                       "live-playing overflow/reconnect baseline",
                       "native first-write protection and isolated two-end acceptance",
                       "all eight groups and complete per-item mappings"]}
    helpers = [Path(__file__), *(project / "tests" / name for name in (
        "test_authored_audio_lifecycle_review.py", "test_authored_audio_review.py",
        "test_authored_audio_transport_review.py"))]
    report["tools"] = [identity(path) for path in helpers]
    for path in helpers:
        shutil.copy2(path, args.out / path.name)
    try:
        before = read_run(args.before_run, args.before_source, 5, COUNT)
        after = read_run(args.after_run, project / "src", 0, COUNT)
        assert {name for status, name in before["cases"] if status == "FAIL"} == BEFORE_FAILURES
        assert [name for _, name in before["cases"]] == [name for _, name in after["cases"]]
        maps = [{path.name: identity(path) for path in root.glob("*.cs")}
                for root in (args.before_source, project / "src")]
        assert len(maps[0]) == len(maps[1]) == 281 and set(maps[0]) == set(maps[1])
        assert {name for name in maps[0] if maps[0][name]["sha256"] != maps[1][name]["sha256"]} == {TRANSPORT}
        matrix_path = project / "local/sync-implementation-20261009-084000/matrix-v44.json"
        assert identity(matrix_path)["sha256"] == "99DD04FAC8B9C2A054A4FE8815C3D4F3F246076555AFE3BFB28EE621B311C05E"
        matrix = load(matrix_path)
        assert {Path(row["path"]).name: row["sha256"] for row in matrix["checkpoint"]["currentSources"]} == {
            name: row["sha256"] for name, row in maps[0].items()}
        inputs = [{path.name: identity(path)["sha256"] for path in (root / "inputs").iterdir()
                   if path.suffix in (".cs", ".ps1")} for root in (args.before_run, args.after_run)]
        assert set(inputs[0]) == set(inputs[1])
        assert {name for name in inputs[0] if inputs[0][name] != inputs[1][name]} == {TRANSPORT}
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
        for row in [route["build"], *route["hashes"], *route["loadedAssemblies"]]:
            verify(row)
        assert route["build"]["sha256"] == identity(args.build)["sha256"]
        assert identity(args.route / "EtgMultiplayerMod.dll")["sha256"] == build["artifact"]["sha256"]
        route_cases = cases_from(exact(args.route / "run.log"), 0, 69)
        report.update(before=before, after=after, sources=maps, previousMatrix=identity(matrix_path),
                      build=identity(args.build), route=identity(args.route / "result.json"), routeCases=route_cases)
        report["mutations"] = mutations(after["raw"], args.out)
        report["passed"] = True
    except Exception as error:
        report["error"] = repr(error)
        raise
    finally:
        (args.out / "result.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print("PASS order barrier: 338 matched checks, 5 before failures, 7 compiled mutants, 69 DLL routes")


if __name__ == "__main__":
    main()
