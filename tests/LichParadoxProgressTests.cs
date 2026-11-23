using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using EtgMultiplayer;
using HarmonyLib;

namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero { get { return new Vector3(); } }
    }
}

public partial class GameManager
{
    public static bool HasInstance { get { return Instance != null; } }
    public bool IsLoadingLevel { get; set; }
    public bool IsFoyer { get; set; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool hosting { get { return !IsClient; } }
        private bool HasManualPeer = true;
        private byte mySlot { get { return IsClient ? (byte)1 : (byte)0; } }
        private byte[] broadcastReturn;
        private void LogBoth(string text) { }
        private void RetireFoyerRecovery() { }
        private void EnterFoyerRestart() { Started(false); Leave(); }
        private void BroadcastPacket(byte[] packet) { broadcastReturn = packet; }

        internal byte[] SendFoyerReturn()
        {
            broadcastReturn = null;
            RestartToFoyer();
            return broadcastReturn;
        }

        internal void ReceiveFoyerReturn(byte[] packet, bool fromHost = true)
        {
            HandleRestartFoyerPacket(packet, fromHost ? manualPeer : new PeerHandle(9));
        }

        internal bool FoyerReturnPending { get { return pendingFoyerRestart; } }
    }
}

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
    private const byte Progress = 0xE9, Ack = 0xEA, FoyerReturn = 0x83, HellClearKind = 2, UnlockKind = 11;
    private const int UnlockPayload = 130001;
    private const GungeonFlags UnlockFlag = GungeonFlags.FLAG_EEVEE_UNLOCKED;
    private static int checks, failures;
    private enum ProgressOrder { Dropped, ReturnFirst, ProgressFirst }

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

    private static bool MatchesUnlock(GameStatsManager stats, bool expectsUnlock)
    {
        return stats.flags.Contains(UnlockFlag) == expectsUnlock && stats.writes.Count == (expectsUnlock ? 1 : 0);
    }

    private static void CheckReturnClients(byte[] packet, byte[] unlock, uint epoch, uint binding)
    {
        foreach (ProgressOrder order in new[] { ProgressOrder.Dropped, ProgressOrder.ReturnFirst, ProgressOrder.ProgressFirst })
        foreach (bool eligible in new[] { true, false })
        {
            string name = (eligible ? "eligible-" : "ineligible-") + order;
            PlayerController local = new PlayerController { IsTemporaryEeveeForUnlock = eligible };
            GameManager.Instance.PrimaryPlayer = local;
            GameStatsManager stats = new GameStatsManager();
            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
            client.Activate(stats);
            client.Client(binding);
            client.Epoch(epoch);

            if (order == ProgressOrder.Dropped && eligible)
            {
                client.ReceiveFoyerReturn(packet, fromHost: false);
                Check(!client.FoyerReturnPending && MatchesUnlock(stats, false), "marked-return-from-non-host-is-ignored");
            }
            if (order == ProgressOrder.ProgressFirst)
            {
                client.Receive(unlock);
                Check(MatchesUnlock(stats, eligible), name + "-e9-before-return-writes");
                local.IsTemporaryEeveeForUnlock = true;
            }

            client.ReceiveFoyerReturn(packet);
            int priorProgress = order == ProgressOrder.ProgressFirst ? 1 : 0;
            Check(client.FoyerReturnPending && client.Applied() == priorProgress && client.sent.Count == priorProgress
                && MatchesUnlock(stats, eligible), name + "-return");

            if (order == ProgressOrder.ReturnFirst)
            {
                local.IsTemporaryEeveeForUnlock = true;
                client.Receive(unlock);
                Check(client.Applied() == 1 && client.sent.Count == 1 && client.sent[0][4] == Ack
                    && MatchesUnlock(stats, eligible), name + "-late-e9-acks-without-recheck");
            }
        }
    }

    private static void CheckReturnWithoutFact(byte[] packet, uint epoch, string name)
    {
        GameManager.Instance.PrimaryPlayer = new PlayerController { IsTemporaryEeveeForUnlock = true };
        GameStatsManager stats = new GameStatsManager();
        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        client.Activate(stats);
        client.Client(101u);
        client.Epoch(epoch);
        client.ReceiveFoyerReturn(packet);
        Check(client.FoyerReturnPending && MatchesUnlock(stats, false), name);
    }

    private static void CheckFoyerReturn(FakeLichParadoxEnding ending)
    {
        const uint endingEpoch = 11u, nextEpoch = 12u, binding = 101u;
        GameManager.Instance = new GameManager();
        EtgMultiplayerPlugin ordinaryHost = new EtgMultiplayerPlugin();
        ordinaryHost.Epoch(endingEpoch);
        byte[] ordinaryReturn = ordinaryHost.SendFoyerReturn();
        Check(ordinaryReturn[4] == FoyerReturn && BitConverter.ToUInt32(ordinaryReturn, 8) == 0u,
            "ordinary-return-leaves-epoch-word-empty");

        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
        host.Activate(new GameStatsManager());
        host.AddPeer(1, 1, binding, 0f, true);
        host.Epoch(endingEpoch);
        ending.OnDeathExplosionsCR().MoveNext();
        byte[] unlock = host.sent.Single(packet => packet[4] == Progress && packet[5] == UnlockKind);
        byte[] markedReturn = host.SendFoyerReturn();
        Check(markedReturn[4] == FoyerReturn && BitConverter.ToUInt32(markedReturn, 8) == endingEpoch,
            "lich-return-encodes-current-epoch");

        host.Epoch(nextEpoch);
        host.Started(true);
        byte[] nextReturn = host.SendFoyerReturn();
        Check(nextReturn[4] == FoyerReturn && BitConverter.ToUInt32(nextReturn, 8) == 0u,
            "host-does-not-mark-return-from-next-epoch");

        CheckReturnClients(markedReturn, unlock, endingEpoch, binding);
        CheckReturnWithoutFact(ordinaryReturn, endingEpoch, "ordinary-return-queues-without-paradox-fact");
        CheckReturnWithoutFact(markedReturn, nextEpoch, "old-epoch-mark-queues-return-without-paradox-fact");
    }

    public static int Main()
    {
        Check(WireProtocol.CompatibilityRevision == 336 && WireProtocol.Revision == 255
            && WireProtocol.ScopeOf(Progress) == WireProtocol.ScopeRun && WireProtocol.ScopeOf(Ack) == WireProtocol.ScopeRun
            && WireProtocol.ScopeOf(FoyerReturn) == WireProtocol.ScopeControl,
            "compat336-wire255-existing-run-scoped-e9-ea-and-control-scoped-return");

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

        CheckFoyerReturn(ending);
        Console.WriteLine("LICH_PARADOX_PROGRESS checks={0} failures={1}", checks, failures);
        return failures == 0 ? 0 : 1;
    }
}
