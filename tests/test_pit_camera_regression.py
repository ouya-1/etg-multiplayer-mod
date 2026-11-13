"""离线行为回归：显式 SourceRoot；仅原方法和 Clear 的租约释放块，不执行游戏程序集。"""
import argparse
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile

TOKENS = re.compile(r'//[^\n]*|/\*[\s\S]*?\*/|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\'|[{}]')


def extract(text, marker):
    start = text.index(marker)
    depth = 0
    for token in TOKENS.finditer(text, start):
        if token.group() == "{":
            depth += 1
        elif token.group() == "}":
            depth -= 1
            if depth == 0:
                return text[start:token.end()]
    raise ValueError("Unclosed source block: " + marker)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--SourceRoot", required=True, type=Path)
    parser.add_argument("--OutputDirectory", required=True, type=Path)
    parser.add_argument("--CscPath", type=Path, default=Path(os.environ.get("WINDIR", "C:/Windows")) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe")
    args = parser.parse_args()
    output = args.OutputDirectory.resolve()
    temp = Path(tempfile.gettempdir()).resolve()
    if output == temp or not output.is_relative_to(temp):
        parser.error("OutputDirectory must be a new child directory of TEMP")
    root = args.SourceRoot.resolve()
    life = (root / "src/EtgMultiplayerLifecycle.cs").read_text(encoding="utf-8-sig")
    bosses = (root / "src/EtgMultiplayerBosses.cs").read_text(encoding="utf-8-sig")
    parts = [extract(life, "private void RecoverCoopPitFall("), extract(life, "private void ProtectCoopPlayer("),
             extract(bosses, "private void TickBossCameraLease("),
             extract(bosses, "if (bossCameraLeaseApplied && GameManager.HasInstance && GameManager.Instance.MainCameraController != null)")]
    template = Path(__file__).with_name("pit_camera_regression.cs.txt").read_text(encoding="utf-8")
    # 内存负控，不修改 SourceRoot；只有实际行为失败才算负控命中，编译失败不算。
    missing_others = parts.copy()
    missing_others[0] = parts[0].replace("player.specRigidbody.CollideWithOthers = true;", "")
    nested_tracking = parts.copy()
    pattern = r"if \(camera.ManualControl\)\s+camera\.SetManualControl\(bossCameraLeaseSavedManual, false\);\s+if \(!bossCameraLeaseSavedManual\) camera\.StartTrackingPlayer\(\);"
    old = "if (camera.ManualControl) { camera.SetManualControl(bossCameraLeaseSavedManual, false); if (!bossCameraLeaseSavedManual) camera.StartTrackingPlayer(); }"
    for index in (2, 3):
        nested_tracking[index] = re.sub(pattern, old, parts[index])
    variants = [("candidate", parts, []), ("missing-others", missing_others, ["pit/snapshot-restores-collisions"]),
                ("nested-tracking", nested_tracking, ["tick/native-manual-false", "clear/native-manual-false"])]
    output.mkdir(parents=True, exist_ok=False)
    results, stdout, compiler_stdout = [], [], []
    for name, methods, expected_failures in variants:
        source = template
        for token, method in zip(("@@RECOVER@@", "@@PROTECT@@", "@@TICK@@", "@@CLEAR_BLOCK@@"), methods):
            source = source.replace(token, method)
        cs, exe = output / (name + ".cs"), output / (name + ".exe")
        cs.write_text(source, encoding="utf-8-sig")
        compiled = subprocess.run([str(args.CscPath), "/nologo", "/langversion:5", "/target:exe", "/out:" + str(exe), str(cs)], capture_output=True, text=True, errors="replace", timeout=60)
        compiler_stdout.append("=== " + name + " ===\n" + compiled.stdout + compiled.stderr)
        code, text = None, "NOT RUN: compilation failed\n"
        if compiled.returncode == 0:
            run = subprocess.run([str(exe)], capture_output=True, text=True, errors="replace", timeout=60)
            code, text = run.returncode, run.stdout + run.stderr
        passed = code == 0 if not expected_failures else code == 1 and all("FAIL " + label + " " in text for label in expected_failures)
        results.append({"case": name, "passed": passed, "compile_returncode": compiled.returncode, "returncode": code, "expected_behavior_failures": expected_failures})
        stdout.append("=== " + name + " ===\n" + text)
    (output / "stdout.txt").write_text("\n".join(stdout), encoding="utf-8")
    (output / "compile.stdout.txt").write_text("\n".join(compiler_stdout), encoding="utf-8")
    passed = all(item["passed"] for item in results)
    report = {"status": "PASS" if passed else "FAIL", "source_root": str(root), "scope": "RecoverCoopPitFall, ProtectCoopPlayer, TickBossCameraLease; ClearBossState lease-release block only, NOT complete ClearBossState; native stubs, no gameplay validation", "cases": results}
    (output / "result.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(report["status"] + " " + str(output / "result.json"))
    return 0 if passed else 1


if __name__ == "__main__":
    raise SystemExit(main())
