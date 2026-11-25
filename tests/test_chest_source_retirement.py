"""Execute the #474 product carry/source methods against explicit CLR world ports.

This does not load game assemblies or execute Unity, Wwise, Steam, or native
DoEffect. The carry, source, wire, and ledger files are compiled unchanged;
the named environment methods are extracted unchanged into a partial class.
World clear and periodic publication entry wiring are checked statically.
"""

import argparse
import json
import os
from pathlib import Path
import re
import subprocess
import sys


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source-directory", type=Path, required=True)
    parser.add_argument("--output-directory", type=Path, required=True)
    parser.add_argument("--mutation", choices=("none", "pending", "same-floor", "neighbor", "forget-placement", "client-quality", "cache-writeback"), default="none")
    arguments = parser.parse_args()
    source = arguments.source_directory.resolve(strict=True)
    output = arguments.output_directory.resolve()
    output.relative_to(Path(os.environ["TEMP"]).resolve())
    output.mkdir(exist_ok=False)
    environment = (source / "EtgMultiplayerEnvironment.cs").read_text(encoding="utf-8-sig")

    def member(name):
        declaration = r"private sealed class EnvironmentState\s*" if name == "EnvironmentState" else (
            r"(?:private|public|internal) [^\r\n]*\b" + re.escape(name) + r"\s*\([^;{}]*\)\s*"
        )
        found = re.findall(
            r"(?ms)^        " + declaration + r"\{.*?^        \}", environment,
        )
        if len(found) != 1:
            raise ValueError(f"Environment member {name}: expected one, got {len(found)}")
        return found[0]

    names = (
        "EnvironmentState", "ComputeEnvironmentId", "PublishEnvironmentState", "BuildEnvironmentStatePacket", "HandleEnvironmentState",
        "TryReplayEnvironmentState", "EnvironmentReplayAllowed", "DeferEnvironmentReplay",
        "EnvironmentReplayEpisodeExhausted", "EnvironmentReplayEpisodeClear", "ClearPendingEnvironmentReplay",
        "DrainEnvironmentReplays", "ChestOpenPrefix", "ChestOpenPostfix", "ClearReplayChestLock", "OpenChestForClient",
        "TryReplayChestOpen", "EnvironmentRequestAnswersWithoutWork", "ReplyEnvironmentTerminalState",
        "ApplyEnvironmentRequest", "MajorBreakPrefix", "MajorBreakPostfix",
    )
    methods = "\n".join(member(name) for name in names)
    birth_result = re.search(
        r"(?ms)^    public sealed class ShrineChestResult\s*\{.*?^    \}",
        (source / "EtgMultiplayerShrineRules.cs").read_text(encoding="utf-8-sig"),
    ).group(0)
    birth_packet_size = re.search(
        r"(?m)^        private const int BossRewardChestPacketSize\s*=\s*[^;\r\n]+;",
        (source / "EtgMultiplayerBossRewardChest.cs").read_text(encoding="utf-8-sig"),
    ).group(0)
    curse_pot_constant = re.search(
        r"(?m)^        private const byte EnvironmentCursePot\s*=\s*[^;\r\n]+;",
        (source / "EtgMultiplayerCursePots.cs").read_text(encoding="utf-8-sig"),
    ).group(0)
    generated = output / "EnvironmentMethods.cs"
    generated.write_text(
        "using System; using System.Collections.Generic; using UnityEngine; using Dungeonator; using HarmonyLib;\n"
        "namespace EtgMultiplayer {\n" + birth_result + "\npublic partial class EtgMultiplayerPlugin {\n"
        + curse_pot_constant + "\n" + birth_packet_size + "\n" + methods + "\n} }\n",
        encoding="utf-8",
    )
    carry = (source / "EtgMultiplayerChestCarry.cs").read_text(encoding="utf-8-sig")
    source_methods = (source / "EtgMultiplayerChestCarrySource.cs").read_text(encoding="utf-8-sig")
    if arguments.mutation == "pending":
        needle = "            if (pending.sourceId != 0 && !pending.sourceAccepted)\n                return pending.records[0].sourceFloor < myFloor\n                    || (pending.source != null && !pending.source.IsOpen);\n"
        if carry.count(needle) != 1:
            raise ValueError("pending mutation target changed")
        carry = carry.replace(needle, "")
    elif arguments.mutation == "client-quality":
        needle = "                sourceRecord.quality = authoritative.quality;\n                sourceRecord.flags = authoritative.flags;\n"
        if carry.count(needle) != 1:
            raise ValueError("authority mutation target changed")
        carry = carry.replace(needle, "")
    elif arguments.mutation == "cache-writeback":
        needle = "                    pending.chests[index].Deserialize(ChestCarryWire.Serialize(record.quality, record.flags));\n"
        if carry.count(needle) != 1:
            raise ValueError("cache writeback mutation target changed")
        carry = carry.replace(needle, "")
    elif arguments.mutation == "same-floor":
        needle = "                if (hostFloorCounter <= entry.floorReceived) { i++; continue; }\n"
        if carry.count(needle) != 1:
            raise ValueError("floor mutation target changed")
        carry = carry.replace(needle, "")
    elif arguments.mutation == "neighbor":
        start = source_methods.index("        private Chest FindChestCarrySource(")
        end = source_methods.index("        private static void RetireChestCarrySource(", start)
        source_methods = source_methods[:start] + (
            "        private Chest FindChestCarrySource(int id, Vector2 position)\n        {\n"
            "            foreach (Chest candidate in StaticReferenceManager.AllChests)\n"
            "                if (candidate != null) return candidate;\n            return null;\n        }\n\n"
        ) + source_methods[end:]
    elif arguments.mutation == "forget-placement":
        needle = "            chestCarryLedgers.Clear();"
        if source_methods.count(needle) != 1:
            raise ValueError("placement history mutation target changed")
        source_methods = source_methods.replace(needle, needle + "\n"
            "            hostCarryResolvedTokens.Clear();\n            hostCarryResolvePackets.Clear();")
    carry_path = output / "EtgMultiplayerChestCarry.cs"
    source_path = output / "EtgMultiplayerChestCarrySource.cs"
    carry_path.write_text(carry, encoding="utf-8")
    source_path.write_text(source_methods, encoding="utf-8")
    wiring = {
        "floor_clear_calls_source_clear": "ClearChestCarrySources();" in member("ClearEnvironmentState"),
        "floor_clear_removes_environment_states": "environmentStates.Clear();" in member("ClearEnvironmentState"),
        "periodic_terminal_publication": "state.lastStatus == EnvironmentChestCarried" in member("TickEnvironment")
        and "PublishEnvironmentState(state, state.lastStatus, state.switchDirection);" in member("TickEnvironment"),
        "admission_uses_terminal_classification": "EnvironmentRequestAnswersWithoutWork(id, kind)" in member("HandleEnvironmentRequest"),
    }
    fixture = Path(__file__).with_name("ChestSourceRetirementTests.cs")
    executable = output / "ChestSourceRetirementTests.exe"
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    command = [str(compiler), "-nologo", "-utf8output", "-langversion:5", "-target:exe",
               "-main:EtgMultiplayer.EtgMultiplayerPlugin", f"-out:{executable}", str(fixture), str(generated),
               str(carry_path), str(source_path)]
    for name in ("ChestCarryWire", "TransactionLedger", "Protocol", "ReliableStream", "TorchWire", "TrapAndFuseRules"):
        command.append(str(source / f"EtgMultiplayer{name}.cs"))
    compiled = subprocess.run(command, capture_output=True, text=True, encoding="utf-8", errors="replace")
    print(compiled.stdout, end="")
    print(compiled.stderr, end="", file=sys.stderr)
    execution = None
    if compiled.returncode == 0:
        execution = subprocess.run([str(executable)], capture_output=True, text=True, encoding="utf-8")
        print(execution.stdout, end="")
        print(execution.stderr, end="", file=sys.stderr)
    verdict = re.search(r"CHEST_SOURCE checks=(\d+) failures=(\d+)", execution.stdout) if execution else None
    report = {
        "issue": 474, "scope": "CLR_PRODUCT_METHODS_WITH_EXPLICIT_WORLD_PORTS",
        "sourceDirectory": str(source), "mutation": arguments.mutation,
        "sourceHead": subprocess.run(["git", "-C", str(source), "rev-parse", "HEAD"],
                                     check=True, capture_output=True, text=True).stdout.strip(),
        "compilerExit": compiled.returncode, "compilerOutput": compiled.stdout + compiled.stderr,
        "executionExit": execution.returncode if execution else None,
        "checks": int(verdict[1]) if verdict else None, "failures": int(verdict[2]) if verdict else None,
        "output": execution.stdout.splitlines() if execution else [],
        "staticWiring": wiring, "environmentMembers": names,
        "nativeExecuted": False, "window": "NOT_USED",
        "limits": "World objects, transport, timing, spawn, sound and VFX are ports; boss reward birth rejects birth-bearing states and spawning query returns false for non-Boss cases; no boss birth or native Harmony/Unity/Steam acceptance.",
    }
    (output / "result.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    if compiled.returncode != 0 or verdict is None:
        return 2
    return 0 if execution.returncode == 0 and all(wiring.values()) else 1


if __name__ == "__main__":
    sys.exit(main())
