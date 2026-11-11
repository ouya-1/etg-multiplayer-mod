"""Compile the two real input prefixes against fake targets and real Harmony; no game assemblies."""

import argparse
import json
import os
from pathlib import Path
import re
import runpy
import shutil
import subprocess


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--output-directory", type=Path, required=True)
parser.add_argument("--core-directory", type=Path, required=True)
options = parser.parse_args()
output = options.output_directory.resolve()
temp_root = Path(os.environ["TEMP"]).resolve()
if output.parent != temp_root or output.exists():
    raise SystemExit("Output must be a fresh direct child of TEMP")
core = options.core_directory.resolve()
compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
contracts = runpy.run_path(str(Path(__file__).with_name("test_personal_pause_static.py")))
source = contracts["SOURCE"]
methods = []
for name in ("PersonalPauseConversationInputPrefix", "PersonalPauseDialogueAdvancePrefix"):
    signature = re.search(r"public static bool " + name + r"\([^;{}]*\)\s*\{", source)
    if signature is None:
        raise SystemExit("Missing product method: " + name)
    methods.append(signature.group(0) + contracts["method_body"](name) + "}")
output.mkdir()
product = output / "ProductInputPrefixes.cs"
product.write_text("public partial class EtgMultiplayerPlugin {\n" + "\n".join(methods) + "\n}", encoding="utf-8")
for filename in ("0Harmony.dll", "Mono.Cecil.dll", "MonoMod.Utils.dll", "MonoMod.RuntimeDetour.dll"):
    shutil.copyfile(core / filename, output / filename)
executable = output / "PersonalPauseInputHookTests.exe"
build = subprocess.run([str(compiler), "/nologo", "/optimize+", "/target:exe", "/out:" + str(executable),
                        "/r:" + str(output / "0Harmony.dll"), str(product),
                        str(Path(__file__).with_name("PersonalPauseInputHookTests.cs"))],
                       cwd=output, capture_output=True, text=True, timeout=60)
print(build.stdout, end="")
print(build.stderr, end="")
result = {"compileExit": build.returncode, "cases": [], "scope": "fake targets, two source-projected prefixes, real Harmony"}
passed = build.returncode == 0
if passed:
    for mode in ("", "HandleOptionHover", "HandleOptionClick", "advance"):
        case = subprocess.run([str(executable)] + ([mode] if mode else []), cwd=output,
                              capture_output=True, text=True, timeout=30)
        expected_exit = 1 if mode else 0
        expected_text = {"": "checks=14 failures=0", "HandleOptionHover": "FAIL: personal menu blocks private hover",
                         "HandleOptionClick": "FAIL: personal menu blocks private click",
                         "advance": "FAIL: personal menu blocks advance and writes false out"}[mode]
        accepted = case.returncode == expected_exit and expected_text in case.stdout
        result["cases"].append({"mode": mode or "candidate", "exit": case.returncode,
                                "expectedExit": expected_exit, "expectedFailureObserved": accepted if mode else None,
                                "stdout": case.stdout, "stderr": case.stderr})
        passed = passed and accepted
        print(mode or "candidate", "exit=" + str(case.returncode), "expected=" + str(expected_exit))
        print(case.stdout, end="")
        print(case.stderr, end="")
result["passed"] = passed
(output / "result.json").write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
raise SystemExit(0 if passed else 1)
