"""Exercise the real shrine prefix and occupancy methods with real Harmony; native IL is read-only."""

import argparse
import json
import os
from pathlib import Path
import re
import shutil
import subprocess


def method_source(source, name):
    matches = list(re.finditer(r"(?m)^        (?:public|private) (?:static )?[^\r\n]*\b"
                              + re.escape(name) + r"\([^;{}]*\)\s*\{", source))
    if len(matches) != 1:
        raise ValueError("Expected one method: " + name)
    match = matches[0]
    depth = 1
    for index in range(match.end(), len(source)):
        if source[index] == "{":
            depth += 1
        elif source[index] == "}":
            depth -= 1
            if depth == 0:
                return source[match.start():index + 1]
    raise ValueError("Unclosed method: " + name)


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--output-directory", type=Path, required=True)
parser.add_argument("--core-directory", type=Path, required=True)
parser.add_argument("--game-assembly", type=Path, required=True)
options = parser.parse_args()
root = Path(__file__).resolve().parent.parent
output = options.output_directory.resolve()
if output.parent != Path(os.environ["TEMP"]).resolve() or output.exists():
    raise SystemExit("Output must be a fresh direct child of TEMP")
core = options.core_directory.resolve()
rooms = (root / "src/EtgMultiplayerRooms.cs").read_text(encoding="utf-8-sig")
installation = re.findall(r'harmony\.Patch\(AccessTools\.Method\(typeof\(ChallengeShrineController\), "Update"\),\s*'
                          r'prefix: new HarmonyMethod\(hooks\.GetMethod\("ChallengeShrineUpdatePrefix"\)\)\);', rooms)
if len(installation) != 1 or installation[0] not in method_source(rooms, "InstallNetworkRoomHooks"):
    raise SystemExit("Expected the real Update prefix installation once in room initialization")
pieces = []
for filename, name in (("EtgMultiplayerShrines.cs", "ShrineAuthorityOn"),
                       ("EtgMultiplayerRoomAdmission.cs", "IsLivingLocalRoomOccupant"),
                       ("EtgMultiplayerRooms.cs", "ResolveRemoteRoom")):
    source = (root / "src" / filename).read_text(encoding="utf-8-sig")
    pieces.append(method_source(source, name))
pieces.append("public static void InstallProjectedChallengeShrine(Harmony harmony) { "
              "Type hooks = typeof(EtgMultiplayerPlugin); " + installation[0] + " }")
output.mkdir()
projection = output / "ChallengeShrineProjection.cs"
projection.write_text("using System; using Dungeonator; using HarmonyLib; using UnityEngine; "
                      "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {\n"
                      + "\n".join(pieces) + "\n} }\n", encoding="utf-8")
for filename in ("0Harmony.dll", "Mono.Cecil.dll", "MonoMod.Utils.dll", "MonoMod.RuntimeDetour.dll"):
    shutil.copyfile(core / filename, output / filename)
compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
executable = output / "ChallengeShrineTests.exe"
build = subprocess.run([str(compiler), "/nologo", "/utf8output", "/codepage:65001", "/langversion:5",
                        "/optimize+", "/target:exe", "/out:" + str(executable),
                        "/r:" + str(output / "0Harmony.dll"), "/r:" + str(output / "Mono.Cecil.dll"),
                        str(projection), str(root / "src/EtgMultiplayerChallengeShrine.cs"),
                        str(root / "tests/ChallengeShrineTests.cs")], cwd=output,
                       capture_output=True, text=True, encoding="utf-8", timeout=60)
print(build.stdout, end="")
print(build.stderr, end="")
result = {"compileExit": build.returncode, "compileOutput": build.stdout + build.stderr,
          "scope": "real prefix and three source-projected methods; fake game types and room geometry; real Harmony",
          "nativeExecution": False, "cases": []}
passed = build.returncode == 0
if passed:
    for mode, arguments, expected_exit in (("candidate", [], 0), ("missing-hook", ["missing-hook"], 1),
                                          ("native-il", ["native-contract", str(options.game_assembly.resolve())], 0)):
        case = subprocess.run([str(executable)] + arguments, cwd=output, capture_output=True,
                              text=True, encoding="utf-8", timeout=30)
        summary = re.search(r"CHALLENGE-SHRINE (?:HOOKS|NATIVE-IL) checks=(\d+) failures=(\d+)", case.stdout)
        accepted = case.returncode == expected_exit and summary is not None
        if mode == "missing-hook":
            accepted = accepted and int(summary[2]) > 0 and "FAIL: over three seconds advances" in case.stdout
        else:
            accepted = accepted and int(summary[2]) == 0
        result["cases"].append({"mode": mode, "exit": case.returncode, "expectedExit": expected_exit,
                                "accepted": accepted, "stdout": case.stdout, "stderr": case.stderr})
        passed = passed and accepted
        print(mode, "exit=" + str(case.returncode), "expected=" + str(expected_exit))
        print(case.stdout, end="")
        print(case.stderr, end="")
result["passed"] = passed
(output / "result.json").write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
raise SystemExit(0 if passed else 1)
