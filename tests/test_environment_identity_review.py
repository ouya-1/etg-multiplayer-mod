"""Independently bind typed environment identity to compiled source and counterexamples."""
import argparse
import copy
from pathlib import Path
import shutil

import test_player_shot_lease_review as base
import test_recovery_client_namespace_review as namespace
import test_recovery_commit_review as common
import test_recovery_handshake_review as source_tools

PROJECT = base.PROJECT
ENVIRONMENT = "EtgMultiplayerEnvironment.cs"
PRODUCT = (ENVIRONMENT,)
SUPPORT = ("EnvironmentIdentityTests.cs", "test_environment_identity.ps1")
GENERATED = "EnvironmentProductMembers.cs"
VERIFIER = PROJECT / "tests/verify_environment_identity_spans.ps1"
CASES = (
    "missing-candle-does-not-resolve-neighbor missing-id-does-not-alias-index neighbor-retains-own-identity "
    "list-only-missing-id-refuses-neighbor rebuild-cannot-alias-neighbor zero-id-cannot-select-native-object "
    "negative-id-cannot-select-native-object frozen-identity-survives-native-drift exact-drifted-object-beats-neighbor "
    "exact-object-seeds-index exact-live-index-does-not-require-list disabled-exact-object-still-has-identity "
    "broken-exact-object-remains-terminal-target stale-index-cannot-rebind-wrong-object stale-index-is-retired "
    "destroyed-list-entry-is-pruned cold-list-is-not-authoritative negative-cache-respects-backoff "
    "late-exact-target-recovers-after-cache-expiry recovered-target-clears-negative-cache "
    "budget-deferral-cannot-select-neighbor budget-deferral-does-not-poison-negative-cache "
    "next-budget-admission-resolves-exact-target unready-world-cannot-use-old-index "
    "kickable-binding-remains-authoritative kickable-identity-resolves-exact-object "
    "superseded-authored-id-cannot-select-kickable wrong-kind-cannot-select-minor major-exact-path-unchanged "
    "major-missing-path-unchanged breakable-object-exact-path-unchanged table-exact-drift-path-unchanged "
    "table-missing-path-unchanged zero-id-does-not-touch-lookup negative-id-does-not-touch-lookup "
    "cached-minor-exact-kind cached-minor-wrong-kind cached-major-exact-kind cached-major-wrong-kind "
    "cached-object-exact-kind cached-object-wrong-kind cached-table-exact-kind cached-table-wrong-kind "
    "cached-trap-exact-kind cached-trap-wrong-kind cached-hanging-exact-kind cached-hanging-wrong-kind "
    "refreeze-cannot-change-live-identity removed-native-instance-retires-frozen-id "
    "reclaimed-instance-uses-new-authored-identity"
).split()
BEFORE_FAILURES = [CASES[i] for i in (0, 1, 3, 4, 5, 6, 13, 14, 26, 27, 33, 34, 36, 38, 40, 42, 44, 46)]
SUMMARY = "ENVIRONMENT-IDENTITY checks=50 failures={} nativeUnityExecution=false sceneScan=fixture transport=fixture"


def read_run(directory, source, failure, *, result=None, manifest=None, lines=None):
    result = base.load(directory / "result.json") if result is None else result
    manifest = base.load(directory / "inputs.json") if manifest is None else manifest
    inputs = directory / "inputs"
    names = PRODUCT + SUPPORT + ("extract_product_members.ps1",)
    base.require(len(manifest) == len(names) and
                 [Path(row["snapshot"]["path"]).name for row in manifest] == list(names),
                 "Exact frozen environment identity input set")
    for row, name in zip(manifest, names):
        root = PROJECT / "tests" if name in SUPPORT else (
            PROJECT / "tools" if name == "extract_product_members.ps1" else source)
        base.require(row["original"] == source_tools.sized_identity(root / name) and
                     row["snapshot"] == source_tools.sized_identity(inputs / name) and
                     row["original"]["sha256"] == row["snapshot"]["sha256"],
                     "Original and frozen environment identity: " + name)
    base.require(result["status"] == ("COUNTEREXAMPLES" if failure else "PASS_OFFLINE_NOT_NATIVE") and
                 result["compileExit"] == 0 and result["testExit"] == int(failure) and
                 result["nativeUnityExecution"] is False and result["identityExecution"] == "projected-product" and
                 all(result[name] == "fixture" for name in (
                     "nativeExecution", "sceneScanExecution", "kickableBindingExecution", "transportExecution")),
                 "Environment identity execution and explicit fixture boundaries")
    compiled = (GENERATED, "EnvironmentIdentityTests.cs")
    exe = directory / "EnvironmentIdentityTests.exe"
    command = [str(source_tools.COMPILER), "/nologo", "/utf8output", "/langversion:5", "/out:" + str(exe)]
    command += [str(inputs / name) for name in compiled]
    base.require(result["compileCommand"] == command and
                 result["compiler"] == source_tools.sized_identity(source_tools.COMPILER) and
                 result["compiledInputs"] == [source_tools.sized_identity(inputs / name) for name in compiled],
                 "Exact identity compiler, command and compiled inputs")
    base.require(result["testCommand"] == [str(exe)] and result["executable"] == source_tools.sized_identity(exe) and
                 result["compileLog"] == source_tools.sized_identity(directory / "compile.log") and
                 result["testLog"] == source_tools.sized_identity(directory / "tests.log") and
                 result["projection"] == source_tools.sized_identity(inputs / (GENERATED + ".identity.json")),
                 "Exact identity execution artifacts")
    lines = (directory / "tests.log").read_text(encoding="utf-8-sig").splitlines() if lines is None else lines
    cases = [line.split(" ", 2)[:2] for line in lines if line.startswith(("PASS ", "FAIL "))]
    failures = [name for status, name in cases if status == "FAIL"]
    base.require(len(CASES) == 50 and [name for _, name in cases] == CASES and result["checks"] == 50 and
                 result["failures"] == len(failures) and bool(failures) is failure and
                 [line for line in lines if line.startswith("ENVIRONMENT-IDENTITY ")] == [SUMMARY.format(len(failures))],
                 "Complete ordered identity cases and unique exact summary")
    return {"result": base.identity(directory / "result.json"), "manifest": base.identity(directory / "inputs.json"),
            "log": base.identity(directory / "tests.log"), "executable": result["executable"], "checks": 50,
            "failures": failures, "inputs": {name: base.digest(inputs / name) for name in names}}


def verify_spans(directory, out, label, manifest=None, rejected=False):
    target = out / (label + "-spans.json")
    arguments = ["-Run", directory, "-Out", target]
    if manifest is not None:
        arguments += ["-Manifest", manifest]
    receipt = base.shell(VERIFIER, arguments, out / (label + "-spans.log"), expected=int(rejected))
    if rejected:
        base.require(not target.exists(), "Rejected corruption cannot publish source projection")
        return receipt
    data = base.load(target)
    base.require(data["status"] == "PASS_EXACT_SOURCE_PROJECTION_NOT_NATIVE" and data["contractVersion"] == 1 and
                 data["memberCount"] == len(data["members"]) == 21 and data["verifier"] == base.identity(VERIFIER) and
                 data["manifest"] == base.identity(directory / "inputs" / (GENERATED + ".identity.json")) and
                 data["generated"] == base.identity(directory / "inputs" / GENERATED), "Complete identity projection")
    return {"result": base.identity(target), "receipt": receipt, "members": data["members"]}


def verify_corruptions(directory, out):
    original = base.load(directory / "result.json")
    manifest = base.load(directory / "inputs.json")
    lines = (directory / "tests.log").read_text(encoding="utf-8-sig").splitlines()
    changes = (
        ("native", lambda d, m, l: d.update(nativeUnityExecution=True)),
        ("native-boundary", lambda d, m, l: d.update(nativeExecution="product")),
        ("scan", lambda d, m, l: d.update(sceneScanExecution="product")),
        ("kickable", lambda d, m, l: d.update(kickableBindingExecution="product")),
        ("transport", lambda d, m, l: d.update(transportExecution="product")),
        ("identity", lambda d, m, l: d.update(identityExecution="fixture")),
        ("status", lambda d, m, l: d.update(status="COUNTEREXAMPLES")),
        ("compiler", lambda d, m, l: d["compiler"].update(sha256="0" * 64)),
        ("arguments", lambda d, m, l: d["compileCommand"].append("/unsafe")),
        ("compiled-input", lambda d, m, l: d["compiledInputs"].pop()),
        ("source-omission", lambda d, m, l: m.pop()),
        ("source-duplicate", lambda d, m, l: m.append(copy.deepcopy(m[0]))),
        ("source-hash", lambda d, m, l: m[0]["snapshot"].update(sha256="0" * 64)),
        ("executable", lambda d, m, l: d["executable"].update(sha256="0" * 64)),
        ("command", lambda d, m, l: d["testCommand"].append("--skip")),
        ("projection", lambda d, m, l: d["projection"].update(sha256="0" * 64)),
        ("case-omission", lambda d, m, l: l.pop(0)),
        ("case-duplicate", lambda d, m, l: l.insert(0, l[0])),
        ("summary", lambda d, m, l: l.append(l[-1])),
        ("count", lambda d, m, l: d.update(checks=1)),
    )
    evidence = []
    for name, mutate in changes:
        d, m, text = copy.deepcopy(original), copy.deepcopy(manifest), list(lines)
        mutate(d, m, text)
        try:
            read_run(directory, PROJECT / "src", False, result=d, manifest=m, lines=text)
        except (ValueError, KeyError, OSError) as error:
            evidence.append({"name": name, "error": str(error)})
        else:
            raise ValueError("Identity evidence corruption accepted: " + name)
    original_spans = base.load(directory / "inputs" / (GENERATED + ".identity.json"))
    spans = []
    for index, mutate in enumerate((
        lambda d: d["members"].pop(),
        lambda d: d["members"].append(copy.deepcopy(d["members"][0])),
        lambda d: d["members"][0].update(start=d["members"][0]["start"] + 1),
        lambda d: d["members"][0].update(length=d["members"][0]["length"] - 1),
        lambda d: d["members"][0].update(firstLine=0),
        lambda d: d["members"][0].update(sha256="0" * 64),
        lambda d: d["output"].update(sha256="0" * 64),
        lambda d: d["parser"][0].update(sha256="0" * 64),
    )):
        data = copy.deepcopy(original_spans)
        mutate(data)
        path = out / ("c%02d.json" % index)
        base.write_json(path, data)
        spans.append(verify_spans(directory, out, "c%02d" % index, path, True))
    return {"evidence": evidence, "spans": spans}


def edit(member, old, new="", count=1):
    return ENVIRONMENT, member, old, new, count


MUTANTS = [
    ("positive-id", "zero-id-does-not-touch-lookup",
     [edit("FindEnvironmentObject", "id <= 0 || ")]),
    ("cached-identity", "stale-index-cannot-rebind-wrong-object",
     [edit("FindEnvironmentObject", "IsLiveEnvironmentTarget(indexed, id, kind)", "indexed != null")]),
    ("missing-neighbor", "missing-candle-does-not-resolve-neighbor",
     [edit("SearchEnvironmentLists", "                return null;\n            }\n            if (kind == EnvironmentMajor)",
           "                return minorList.Count > 0 ? minorList[0] : null;\n            }\n            if (kind == EnvironmentMajor)")]),
]
for name, kind, expression in (
    ("minor", "EnvironmentMinor", "EnvironmentId(EnvironmentMinor, minor)"),
    ("major", "EnvironmentMajor", "EnvironmentId(EnvironmentMajor, major)"),
    ("object", "EnvironmentObject", "EnvironmentId(EnvironmentObject, obj)"),
    ("table", "EnvironmentTableSpawn", "TableId(cover)"),
    ("trap", "EnvironmentTrap", "EnvironmentId(EnvironmentTrap, trap)"),
    ("hanging", "EnvironmentTrap", "EnvironmentId(EnvironmentTrap, hanging)"),
):
    MUTANTS.append(("kind-" + name, "cached-" + name + "-wrong-kind",
                    [edit("IsLiveEnvironmentTarget", "kind == " + kind + " && " + expression, expression)]))


def verify_terminal_control(directory):
    result = base.load(directory / "result.json")
    manifest = base.load(directory / "manifest.json")
    names = (ENVIRONMENT, "EtgMultiplayerEnvironmentColumns.cs", "EnvironmentTerminalReplayTests.cs",
             "test_environment_terminal_replay.ps1", "extract_product_members.ps1")
    base.require(len(manifest) == len(names) and [Path(row["snapshot"]).name for row in manifest] == list(names),
                 "Terminal control exact frozen inputs")
    for row, name in zip(manifest, names):
        root = PROJECT / ("tools" if name == "extract_product_members.ps1" else
                          "src" if name.startswith("EtgMultiplayer") else "tests")
        base.require(Path(row["path"]) == root / name and
                     row["sha256"] == base.digest(root / name) == base.digest(Path(row["snapshot"])),
                     "Terminal control current input identity: " + name)
    expected = ["checks=41 failures=0 nativeUnityExecution=false"]
    base.require(result["mutation"] == "None" and result["originalDrop"] is False and
                 result["expectRegression"] is False and result["exitCode"] == 0 and
                 result["nativeUnityExecution"] is False and result["output"] == expected and
                 (directory / "result.txt").read_text(encoding="utf-8-sig").splitlines() == expected and
                 result["columnDependencies"] == base.identity(
                     directory / "inputs/ColumnReplayDependencies.cs.identity.json"),
                 "Terminal control reports only its explicit fixture result")
    return {"result": base.identity(directory / "result.json"), "manifest": base.identity(directory / "manifest.json"),
            "compiledSource": base.identity(directory / "Harness.cs"), "executable": base.identity(directory / "Harness.exe"),
            "checks": 41, "nativeUnityExecution": False,
            "projectionBoundary": "historical terminal substring fixture plus four exact Roslyn column dependencies"}


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "after", "source-before", "build", "terminal", "out"):
        parser.add_argument("--" + name, type=lambda value: Path(value).resolve(), required=True)
    args = parser.parse_args()
    out = args.out
    layouts = [common.mutant_layout(out, index) for index in range(len(MUTANTS))]
    base.require(not out.exists(), "Refusing to overwrite environment identity review evidence")
    out.mkdir()
    tools = [Path(__file__).resolve(), Path(base.__file__), Path(namespace.__file__),
             Path(common.__file__), Path(source_tools.__file__), VERIFIER]
    for tool in tools:
        shutil.copy2(tool, out / tool.name)
    result = {"status": "INCOMPLETE", "nativeUnityExecution": False, "protocol": 131,
              "scope": "exact typed environment identity; no nearest-neighbor fallback for missing minor breakables",
              "tools": [base.identity(tool) for tool in tools], "mutations": [], "mutationFailures": [],
              "pathContract": {"limitExclusive": 260, "units": max(row["longestPathUnits"] for row in layouts)}}
    try:
        result["baseline"] = namespace.verify_baseline(args.source_before)
        result["before"] = read_run(args.before, args.source_before, True)
        base.require(result["before"]["failures"] == BEFORE_FAILURES, "Exact baseline identity counterexamples")
        result["after"] = read_run(args.after, PROJECT / "src", False)
        result["beforeSpans"] = verify_spans(args.before, out, "before")
        result["afterSpans"] = verify_spans(args.after, out, "after")
        result["corruptions"] = verify_corruptions(args.after, out)
        result["terminalControl"] = verify_terminal_control(args.terminal)
        result["wholeBuild"] = base.verify_whole_build(
            args.build, args.source_before, result["after"], out, expected_count=287, baseline_count=287,
            added=None, changed={ENVIRONMENT}, tested=PRODUCT)
        for layout, (name, expected, edits) in zip(layouts, MUTANTS):
            label, source = layout["label"], layout["source"]
            try:
                source_tools.mutated_source(PROJECT / "src", source, result["afterSpans"]["members"], edits, names=PRODUCT)
                receipt = base.shell(PROJECT / "tests/test_environment_identity.ps1",
                    ["-SourceDirectory", source, "-OutputRoot", out, "-Label", label], out / (label + ".log"), expected=1)
                runs = list(out.glob("ei-" + label + "-*"))
                base.require(len(runs) == 1, "One exact environment identity mutation run")
                proof = read_run(runs[0], source, True)
                base.require(expected in proof["failures"], "Intended identity counterexample: " + name)
                spans = verify_spans(runs[0], out, label)
                result["mutations"].append({"name": name, "label": label, "expected": expected, "edits": edits,
                                            "receipt": receipt, "proof": proof, "spans": spans})
                print("ENVIRONMENT_IDENTITY MUTATION REJECTED " + name, flush=True)
            except Exception as error:
                result["mutationFailures"].append({"name": name, "label": label, "error": repr(error)})
                print("ENVIRONMENT_IDENTITY MUTATION UNVERIFIED " + name + ": " + str(error), flush=True)
        base.require(not result["mutationFailures"] and len(result["mutations"]) == len(MUTANTS),
                     "All declared identity mutants compile and fail their intended cases")
        for tool in tools:
            base.require(base.digest(tool) == base.digest(out / tool.name), "Identity verifier changed during review")
        read_run(args.after, PROJECT / "src", False)
        result["status"] = "PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE"
    except Exception as error:
        result["error"] = repr(error)
        raise
    finally:
        base.write_json(out / "result.json", result)
    print("ENVIRONMENT_IDENTITY_REVIEW PASS checks=50 controls=41 mutants=%d nativeUnityExecution=false" % len(MUTANTS))


if __name__ == "__main__":
    main()
