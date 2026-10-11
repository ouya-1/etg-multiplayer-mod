"""Exercise the actual Roslyn span verifier, not the game or product algorithms."""
import argparse
import json
from pathlib import Path
import shutil
import subprocess
import sys

from test_floor_deadline_review import PROJECT, PWSH, digest, identity, load, require

VERIFIER = PROJECT / "tests/verify_floor_product_spans.ps1"
FILES = (
    "EtgMultiplayerFloors.cs", "EtgMultiplayerLayoutBarrier.cs",
    "EtgMultiplayerGenerationAuthority.cs", "EtgMultiplayerReconnect.cs",
    "EtgMultiplayerMod.cs", "GameManager.cs", "EtgMultiplayerProtocol.cs",
    "FloorProductPaths.cs", "NativeRouteBoundary.cs", "inputs.json", "result.json",
)


def check(run, out, name, expected_error=None):
    output = out / (name + "-spans.json")
    log = out / (name + ".log")
    command = [str(PWSH), "-NoProfile", "-File", str(VERIFIER), "-Run", str(run), "-Out", str(output)]
    with log.open("wb") as stream:
        process = subprocess.run(command, cwd=PROJECT, stdout=stream, stderr=subprocess.STDOUT)
    require(digest(VERIFIER) == digest(out / VERIFIER.name), "Span verifier changed during contract tests")
    if expected_error:
        require(process.returncode == 1 and not output.exists()
                and expected_error in log.read_text(encoding="utf-8-sig"),
                f"{name}: intended verifier rejection")
    else:
        require(process.returncode == 0, f"{name}: valid extraction rejected: {log}")
    return {"name": name, "command": command, "exit": process.returncode, "log": identity(log),
            "spans": identity(output) if output.exists() else None, "expectedError": expected_error}


def change_member(run, spans, member, replacement):
    matches = [row for row in spans["members"] if row["member"] == member]
    require(len(matches) == 1, f"Unique member for negative contract: {member}")
    row = matches[0]
    path = run / Path(row["generated"]["path"]).name
    encoded = path.read_text(encoding="utf-8-sig", newline="").encode("utf-16-le")
    start, end = row["generatedStart"] * 2, (row["generatedStart"] + row["length"]) * 2
    body = encoded[start:end].decode("utf-16-le")
    changed = encoded[:start] + replacement(body).encode("utf-16-le") + encoded[end:]
    path.write_text(changed.decode("utf-16-le"), encoding="utf-8", newline="")
    return identity(path)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--before", type=Path, required=True)
    parser.add_argument("--after", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    before, after, out = args.before.resolve(), args.after.resolve(), args.out.resolve()
    out.mkdir()
    for path in (Path(__file__), VERIFIER, PROJECT / "tests/test_floor_deadline_review.py"):
        shutil.copy2(path, out / path.name)
    result = {"status": "INCOMPLETE", "productExecution": False, "nativeUnityExecution": False,
              "invocation": sys.argv, "before": str(before), "after": str(after), "checks": [],
              "frozenTools": [identity(out / name) for name in
                              (Path(__file__).name, VERIFIER.name, "test_floor_deadline_review.py")]}
    try:
        for name, run, count in (("before", before, 68), ("after", after, 80)):
            result["checks"].append(check(run, out, name))
            spans = load(out / (name + "-spans.json"))
            require(spans["contractVersion"] == 2 and spans["expectedMemberCount"] == count
                    and len(spans["members"]) == count and spans["protocolLiterals"] == 1,
                    f"{name}: full version-specific member coverage")
        spans = load(out / "after-spans.json")
        missing = "Floor product extraction differs from exact member contract."
        cases = (
            ("missing-required", "TickExplicitFloor", lambda body: "", missing),
            ("missing-native", "LoadNextLevel", lambda body: "", missing),
            ("missing-optional", "ClientFloorWaitMatches", lambda body: "", missing),
            ("missing-declaration", "FloorDescriptor", lambda body: "", missing),
            ("duplicate-member", "TickExplicitFloor", lambda body: body + "\n" + body,
             "Duplicate generated member:"),
            ("changed-body", "TickExplicitFloor",
             lambda body: body.replace("{", '{ throw new Exception("changed");', 1),
             "Generated member is not one exact original:"),
        )
        for name, member, replacement, error in cases:
            run = out / name
            run.mkdir()
            for filename in FILES:
                shutil.copy2(after / filename, run / filename)
            mutation = change_member(run, spans, member, replacement)
            receipt = check(run, out, name, error)
            receipt["changedInput"] = mutation
            result["checks"].append(receipt)
        literal = "private const byte ProtocolRevision = 127;"
        for name, replacement, error in (
            ("wrong-protocol", "private const byte ProtocolRevision = 128;",
             "Generated protocol literal differs from frozen source."),
            ("missing-protocol", "", "Expected exactly one generated protocol literal."),
            ("duplicate-protocol", literal + "\n" + literal,
             "Expected exactly one generated protocol literal."),
        ):
            run = out / name
            run.mkdir()
            for filename in FILES:
                shutil.copy2(after / filename, run / filename)
            path = run / "FloorProductPaths.cs"
            text = path.read_text(encoding="utf-8-sig", newline="")
            require(text.count(literal) == 1, f"{name}: unique protocol literal")
            path.write_text(text.replace(literal, replacement), encoding="utf-8", newline="")
            receipt = check(run, out, name, error)
            receipt["changedInput"] = identity(path)
            result["checks"].append(receipt)
        result["status"] = "PASS_VERIFIER_CONTRACT_NOT_PRODUCT_OR_NATIVE"
    except Exception as error:
        result["error"] = repr(error)
        raise
    finally:
        (out / "result.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(f"FLOOR-SPAN-CONTRACT checks={len(result['checks'])} out={out}", flush=True)


if __name__ == "__main__":
    main()
