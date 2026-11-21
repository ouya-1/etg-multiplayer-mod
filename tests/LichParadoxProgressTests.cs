using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using EtgMultiplayer;
using HarmonyLib;

internal sealed class FakeLichParadoxEnding
{
    public bool clockhairComplete;

    public IEnumerator OnDeathExplosionsCR()
    {
        while (!clockhairComplete) yield return null;
        PlayerController primary = GameManager.Instance.PrimaryPlayer;
        GameStatsManager stats = GameStatsManager.Instance;
        stats.SetCharacterSpecificFlag(CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL, true);
        if (primary.characterIdentity == PlayableCharacters.Eevee && !stats.flags.Contains(GungeonFlags.GUNSLINGER_UNLOCKED))
            yield break;
        if (GameManager.Instance.CurrentGameMode == GameManager.GameMode.SUPERBOSSRUSH)
        {
            stats.SetFlag(GungeonFlags.BOSSKILLED_SUPERBOSSRUSH, true);
            yield break;
        }
        if (primary.IsTemporaryEeveeForUnlock) stats.SetFlag(GungeonFlags.FLAG_EEVEE_UNLOCKED, true);
    }
}

internal static class LichParadoxProgressTests
{
    private const byte Progress = 0xE9, Ack = 0xEA, HellClearKind = 2, UnlockKind = 11;
    private const int UnlockPayload = 130001;
    private const GungeonFlags UnlockFlag = GungeonFlags.FLAG_EEVEE_UNLOCKED;
    private static int checks, failures;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }

    private static void CheckClient(EtgMultiplayerPlugin host, int peer, uint binding, byte[] clear, byte[] unlock,
        PlayerController local, PlayerController eligible)
    {
        bool expectsUnlock = local.IsTemporaryEeveeForUnlock;
        string role = expectsUnlock ? "eligible" : "ineligible";
        GameManager.Instance.PrimaryPlayer = local;
        GameStatsManager stats = new GameStatsManager { sessionCharacter = local.characterIdentity };
        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        client.Activate(stats);
        client.Client(binding);
        client.Receive(clear);
        HashSet<CharacterSpecificGungeonFlags> characterFlags;
        Check(stats.characterFlags.TryGetValue(local.characterIdentity, out characterFlags)
            && characterFlags.SetEquals(new[] { CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL })
            && stats.writes.Count == 0, role + "-kind2-keeps-old-personal-clear-without-unlock");
        client.Receive(unlock);
        Check(stats.flags.Contains(UnlockFlag) == expectsUnlock && stats.writes.Count == (expectsUnlock ? 1 : 0),
            role + "-kind11-uses-local-eligibility");
        GameManager.Instance.PrimaryPlayer = eligible;
        client.Receive(unlock);
        Check(stats.writes.Count == (expectsUnlock ? 1 : 0) && client.Applied() == 2,
            role + "-repeat-does-not-write-even-if-now-eligible");
        Check(client.sent.Count == 3 && client.sent.Skip(1).All(ack => EtgMultiplayerPlugin.Valid(ack)
            && ack[4] == Ack && ack[5] == UnlockKind && BitConverter.ToUInt32(ack, 8) == BitConverter.ToUInt32(unlock, 8)),
            role + "-both-kind11-deliveries-acknowledged");
        foreach (byte[] ack in client.sent) host.Ack(ack, peer, binding);
    }

    public static int Main()
    {
        Check(WireProtocol.CompatibilityRevision == 335 && WireProtocol.Revision == 255
            && WireProtocol.ScopeOf(Progress) == WireProtocol.ScopeRun && WireProtocol.ScopeOf(Ack) == WireProtocol.ScopeRun,
            "compat335-wire255-existing-run-scoped-e9-ea");

        PropertyInfo eligibility = typeof(PlayerController).GetProperty("IsTemporaryEeveeForUnlock");
        MethodInfo replacement = typeof(EtgMultiplayerPlugin).GetMethod("ReadLichParadoxEligibility", new[] { typeof(PlayerController) });
        MethodInfo writer = typeof(GameStatsManager).GetMethod("SetFlag");
        CodeInstruction[] rewritten = EtgMultiplayerPlugin.LichParadoxProgressTranspiler(new[] {
            new CodeInstruction(OpCodes.Callvirt, eligibility.GetGetMethod()),
            new CodeInstruction(OpCodes.Callvirt, eligibility.GetSetMethod()),
            new CodeInstruction(OpCodes.Callvirt, writer)
        }).ToArray();
        Check(replacement != null && replacement.IsStatic && replacement.ReturnType == typeof(bool)
            && rewritten.Length == 3 && rewritten[0].opcode == OpCodes.Call && rewritten[0].Calls(replacement)
            && rewritten[1].opcode == OpCodes.Callvirt && rewritten[1].Calls(eligibility.GetSetMethod())
            && rewritten[2].opcode == OpCodes.Callvirt && rewritten[2].Calls(writer), "only-eligibility-getter-becomes-static-call");

        MethodInfo moveNext = AccessTools.EnumeratorMoveNext(typeof(FakeLichParadoxEnding).GetMethod("OnDeathExplosionsCR"));
        Harmony harmony = new Harmony("etgm.1372.clr.lich-paradox");
        harmony.Patch(moveNext, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PersonalCharacterProgressTranspiler"));
        harmony.Patch(moveNext, transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "LichParadoxProgressTranspiler"));

        PlayerController eligible = new PlayerController { IsTemporaryEeveeForUnlock = true };
        PlayerController ineligible = new PlayerController();
        GameManager.Instance = new GameManager { PrimaryPlayer = ineligible };
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
        GameStatsManager hostStats = new GameStatsManager();
        host.Activate(hostStats);
        host.AddPeer(1, 1, 101u, 0f, true);
        host.AddPeer(2, 2, 102u, 0f, true);

        FakeLichParadoxEnding ending = new FakeLichParadoxEnding();
        IEnumerator death = ending.OnDeathExplosionsCR();
        Check(death.MoveNext() && host.sent.Count == 0 && hostStats.writes.Count == 0,
            "waiting-for-clockhair-does-not-publish-or-write");
        ending.clockhairComplete = true;
        Check(!death.MoveNext() && hostStats.writes.Count == 0 && !ineligible.IsTemporaryEeveeForUnlock,
            "ineligible-host-keeps-native-false-branch");
        byte[][] unlocks = host.sent.Where(packet => packet[5] == UnlockKind).ToArray();
        byte[][] clears = host.sent.Where(packet => packet[5] == HellClearKind).ToArray();
        Check(host.sent.Count == 4 && host.Pending() == 2 && unlocks.Length == 2 && clears.Length == 2
            && unlocks.All(packet => EtgMultiplayerPlugin.Valid(packet) && packet[4] == Progress
                && BitConverter.ToInt32(packet, 16) == UnlockPayload)
            && clears.All(packet => EtgMultiplayerPlugin.Valid(packet) && packet[4] == Progress
                && BitConverter.ToInt32(packet, 16) == (int)CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL),
            "ineligible-host-publishes-exact-kind11-to-both-peers-alongside-unchanged-kind2");
        if (unlocks.Length != 2 || clears.Length != 2) return 1;

        byte[] invalid = (byte[])unlocks[0].Clone();
        foreach (int payload in new[] { UnlockPayload - 1, UnlockPayload + 1, (int)CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL })
        {
            Array.Copy(BitConverter.GetBytes(payload), 0, invalid, 16, 4);
            Check(!EtgMultiplayerPlugin.Valid(invalid), "kind11-rejects-payload-" + payload);
        }
        invalid = (byte[])unlocks[0].Clone();
        invalid[5] = 0;
        Check(!EtgMultiplayerPlugin.Valid(invalid), "paradox-unlock-not-a-shared-world-flag");

        for (int peer = 1; peer <= 2; peer++)
        {
            uint binding = 100u + (uint)peer;
            CheckClient(host, peer, binding, clears.Single(packet => BitConverter.ToUInt32(packet, 12) == binding),
                unlocks.Single(packet => BitConverter.ToUInt32(packet, 12) == binding), peer == 1 ? eligible : ineligible, eligible);
        }
        Check(host.Pending() == 0, "acks-retire-the-host-events");

        GameManager.Instance.PrimaryPlayer = eligible;
        host.Activate(hostStats);
        host.ClearSent();
        Check(!ending.OnDeathExplosionsCR().MoveNext() && hostStats.writes.SequenceEqual(new[] { UnlockFlag })
            && eligible.IsTemporaryEeveeForUnlock && host.sent.Count(packet => packet[5] == UnlockKind) == 2,
            "eligible-host-keeps-native-true-branch-and-single-writer");

        foreach (bool relay in new[] { true, false })
        {
            hostStats = new GameStatsManager();
            host.Activate(hostStats);
            host.ClearSent();
            eligible.characterIdentity = relay ? PlayableCharacters.Eevee : PlayableCharacters.Pilot;
            GameManager.Instance.CurrentGameMode = relay ? GameManager.GameMode.NORMAL : GameManager.GameMode.SUPERBOSSRUSH;
            Check(!ending.OnDeathExplosionsCR().MoveNext() && host.sent.Select(packet => packet[5]).SequenceEqual(new[] { HellClearKind, HellClearKind })
                && hostStats.writes.SequenceEqual(relay ? new GungeonFlags[0] : new[] { GungeonFlags.BOSSKILLED_SUPERBOSSRUSH }),
                relay ? "relay-branch-does-not-publish-or-write-paradox" : "super-branch-does-not-publish-or-write-paradox");
        }

        Console.WriteLine("LICH_PARADOX_PROGRESS checks={0} failures={1}", checks, failures);
        return failures == 0 ? 0 : 1;
    }
}
