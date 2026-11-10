"""Check #520 source text contracts, not compiled C#/Harmony or behavior.

Run with --source <candidate-src> --before <baseline-src> --decompiled <native-src>
and --static-only. The optional --out must name a fresh GUID directory in TEMP.
No compiler, game, network, process management or cleanup runs here.
"""

import argparse
import json
import re
import sys
import tempfile
from pathlib import Path


def require(value, message):
    if not value:
        raise ValueError(message)


def read(path):
    return path.read_text(encoding="utf-8-sig")


def member(text, marker):
    start = text.index(marker)
    opening = text.index("{", start)
    depth = 0
    for position in range(opening, len(text)):
        if text[position] == "{":
            depth += 1
        elif text[position] == "}":
            depth -= 1
            if depth == 0:
                return text[start:position + 1]
    raise ValueError("unbalanced member: " + marker)


def contains(text, pieces, label):
    normalized = re.sub(r"\s+", " ", text)
    for piece in pieces:
        require(piece in normalized, label + " missing: " + piece)


def consumer_contract(world):
    body = member(world, "public static float RoomRewardCoolness(")
    contains(body, (
        "float value = stats.GetStatValue(stat);",
        "plugin == null || !plugin.sessionStarted || !plugin.hosting || plugin.IsClient",
        "|| stats != GameManager.Instance.PrimaryPlayer.stats) return value;",
        "for (int slot = 1; slot <= MaxPeers; slot++)",
        "if (!plugin.CoopSlotConnected(slot)) continue;",
        "float[] values = plugin.statsTable.ValuesFor(slot);",
        "if (values != null) value += values[4];",
        "return value;",
    ), "consumer")
    require("SecondaryPlayer" not in body, "Secondary must keep its own native value")


def source_contracts(source, before, native):
    world = read(source / "EtgMultiplayerWorldLoot.cs")
    wire = read(source / "EtgMultiplayerStatsWire.cs")
    stats = read(source / "EtgMultiplayerStats.cs")
    session = read(source / "EtgMultiplayerSession.cs")
    room = read(native / "Dungeonator" / "RoomHandler.cs")
    player = read(native / "PlayerStats.cs")
    item = read(native / "SpawnObjectPlayerItem.cs")
    enum_body = member(player, "public enum StatType")
    names = re.findall(r"\b([A-Za-z_]\w*)\b", enum_body.split("{", 1)[1])
    require(names.index("Coolness") == 4 and names.index("Curse") == 14, "native stat indexes")
    contains(member(player, "public float GetStatValue(StatType stat)"),
             ("StatValues[(int)stat]",), "native getter")
    contains(member(item, "protected override void DoEffect(PlayerController user)"), (
        "if (IsCigarettes)", "statModifier.statToBoost = PlayerStats.StatType.Coolness;",
        "statModifier.amount = 1f;", "user.ownerlessStatModifiers.Add(statModifier);",
        "user.stats.RecalculateStats(user);",
    ), "Cigarettes producer")
    reward = member(room, "public virtual void HandleRoomClearReward()")
    contains(reward, (
        "float num = GameManager.Instance.PrimaryPlayer.stats.GetStatValue(PlayerStats.StatType.Coolness) / 100f;",
        "float num2 = 0f - GameManager.Instance.PrimaryPlayer.stats.GetStatValue(PlayerStats.StatType.Curse) / 100f;",
        "num += GameManager.Instance.SecondaryPlayer.stats.GetStatValue(PlayerStats.StatType.Coolness) / 100f;",
        "num2 -= GameManager.Instance.SecondaryPlayer.stats.GetStatValue(PlayerStats.StatType.Curse) / 100f;",
        "+ num + num2",
    ), "native reward")
    calls = re.findall(
        r"(PrimaryPlayer|SecondaryPlayer)\.stats\.GetStatValue\(PlayerStats\.StatType\.(\w+)\)", reward)
    require(calls == [("PrimaryPlayer", "Coolness"), ("PrimaryPlayer", "Curse"),
                      ("SecondaryPlayer", "Coolness"), ("SecondaryPlayer", "Curse")], "native calls")
    consumer_contract(world)
    contains(member(world, "public static IEnumerable<CodeInstruction> RoomRewardCoolnessTranspiler("), (
        'MethodInfo getter = AccessTools.Method(typeof(PlayerStats), "GetStatValue");',
        'MethodInfo replacement = AccessTools.Method(typeof(EtgMultiplayerPlugin), "RoomRewardCoolness");',
        "instructions[index].Calls(getter) && instructions[index - 1].opcode == OpCodes.Ldc_I4_4",
        "instructions[index].opcode = OpCodes.Call;",
        "instructions[index].operand = replacement;",
    ), "transpiler")
    installation = member(world, "private void InstallWorldLootHooks(Harmony harmony)")
    patch = installation[installation.index('harmony.Patch(typeof(RoomHandler).GetMethod("HandleRoomClearReward")'):]
    patch = patch[:patch.index("harmony.Patch(AccessTools.Method(typeof(RewardPedestal)")]
    contains(patch, (
        'prefix: new HarmonyMethod(hooks.GetMethod("ClientWorldRewardGuard")),',
        'transpiler: new HarmonyMethod(hooks.GetMethod("RoomRewardCoolnessTranspiler"))',
    ), "installation")
    contains(member(wire, "public void Remove(int slot)"),
             ("if (bySlot.Remove(slot)) Revision++;",), "single-row removal")
    contains(member(session, "private void ReleaseDepartedSeat(Peer seat, string reason)"),
             ("playerVitals.Remove(slot); statsTable.Remove(slot);",), "seat release")
    contains(member(stats, "private byte[] BuildPlayerStatsPacket("),
             ("PlayerStatsWire.Build(Magic, slot, values, ProtocolRevision)",), "stats builder")
    contains(member(stats, "private void AcceptPlayerStats("), (
        "PlayerStatsWire.Read(packet, ProtocolRevision, out declaredSlot, out values)",
        "statsTable.Apply(slot, values)",
    ), "stats landing")
    indices_text = re.search(r"byte\[\] indices = new byte\[\]\s*\{([^}]*)\}", wire, re.S).group(1)
    indices_text = re.sub(r"//[^\n]*", "", indices_text)
    indices = [int(value) for value in indices_text.split(",") if value.strip()]
    require(len(indices) == 19 and indices[4] == 4, "wire Coolness position")
    old_world = read(before / "EtgMultiplayerWorldLoot.cs")
    require("RoomRewardCoolness" not in old_world and "ClientWorldRewardGuard" in old_world,
            "BASELINE_ABSENT_CONSUMER not established")
    mutation = world.replace("if (values != null) value += values[4];", "")
    rejected = False
    try:
        consumer_contract(mutation)
    except ValueError:
        rejected = True
    require(rejected, "consumer source mutation not rejected")
    return {"baseline": "BASELINE_ABSENT_CONSUMER",
            "negativeControl": "CLIENT_SUM_SOURCE_LINE_REMOVAL_REJECTED",
            "nativeCalls": calls, "contracts": "native producer/getter/reward, consumer, transpiler, installation, wire landing, seat removal"}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, required=True)
    parser.add_argument("--before", type=Path, required=True)
    parser.add_argument("--decompiled", type=Path, required=True)
    parser.add_argument("--static-only", action="store_true", required=True)
    parser.add_argument("--out", type=Path)
    options = parser.parse_args()
    output = options.out.resolve() if options.out else None
    if output:
        require(output.parent == Path(tempfile.gettempdir()).resolve()
                and re.fullmatch(r"[0-9a-f]{32}", output.name), "--out must be a fresh TEMP GUID")
        require(not output.exists(), "--out already exists")
        output.mkdir()
    try:
        result = {"status": "STATIC_SOURCE_TEXT_CONTRACT_NOT_BEHAVIOR",
                  "compilerInvoked": False, "nativeUnityExecution": False,
                  "source": str(options.source.resolve()), "before": str(options.before.resolve()),
                  "decompiled": str(options.decompiled.resolve()),
                  "sourceContracts": source_contracts(options.source, options.before, options.decompiled),
                  "boundary": "source text contracts only; stat table behavior/C#/Harmony/CLR not executed"}
        if output:
            (output / "result.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
        print("ROOM-REWARD-COOLNESS SOURCE TEXT CONTRACT PASS behaviorTested=false nativeUnityExecution=false")
        return 0
    except (OSError, ValueError) as error:
        if output:
            (output / "result.json").write_text(json.dumps({"status": "STATIC_FAIL", "error": str(error)}) + "\n",
                                               encoding="utf-8")
        print("ROOM-REWARD-COOLNESS STATIC FAIL: " + str(error))
        return 1


if __name__ == "__main__":
    sys.exit(main())
