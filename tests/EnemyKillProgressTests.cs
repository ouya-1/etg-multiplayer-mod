using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using EtgMultiplayer;
using HarmonyLib;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
}

public class PlayerController
{
    public bool CharacterUsesRandomGuns, downed;
    private int mastery;
    public int leadGodChecks;
    public int MasteryTokensCollectedThisRun
    {
        get { return mastery; }
        set { mastery = value; if (mastery >= 5) leadGodChecks++; }
    }
}
public class Dungeon
{
    public int BossMasteryTokenItemId = 123;
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer = new PlayerController();
    public Dungeon Dungeon = new Dungeon();
    public PlatformInterface platformInterface = new PlatformInterface();
}

public enum TrackedStats
{
    BULLETS_FIRED = 0, NUMBER_DEATHS = 3, ENEMIES_KILLED = 22,
    TIMES_CLEARED_CASTLE = 65, TIMES_CLEARED_GUNGEON = 66, TIMES_CLEARED_MINES = 67,
    TIMES_CLEARED_CATACOMBS = 68, TIMES_CLEARED_FORGE = 69, TIMES_CLEARED_BULLET_HELL = 70,
    TIMES_CLEARED_SEWERS = 71, TIMES_CLEARED_CATHEDRAL = 72, TIMES_CLEARED_WEST = 73,
    TIMES_CLEARED_FUTURE = 74, TIMES_CLEARED_NAKATOMI = 75, TIMES_CLEARED_JUNGLE = 76,
    TIMES_CLEARED_BELLY = 77, TIMES_CLEARED_PHOBOS = 78, KEYBULLETMEN_KILLED = 80,
    MASTERY_TOKENS_RECEIVED = 94
}

public enum GungeonFlags { ACHIEVEMENT_GUNGAME_COMPLETE = 300006, BOSSKILLED_OLDKING = 10180, SHOP_HAS_MET_BEETLE = 45602 }
public enum Achievement { COMPLETE_GAME_WITH_ENCHANTED_GUN = 10 }
public class PlatformInterface
{
    public readonly List<Achievement> achievements = new List<Achievement>();
    public readonly List<float> forgeCountsAtUnlock = new List<float>();
    public void AchievementUnlock(Achievement achievement, int playerIndex = 0)
    {
        GameStatsManager.Instance.flags.Add(GungeonFlags.ACHIEVEMENT_GUNGAME_COMPLETE);
        achievements.Add(achievement);
        forgeCountsAtUnlock.Add(GameStatsManager.Instance.session.GetStatValue(TrackedStats.TIMES_CLEARED_FORGE));
    }
}

public class GameStats
{
    public readonly Dictionary<TrackedStats, float> values = new Dictionary<TrackedStats, float>();
    public int increments;
    public void IncrementStat(TrackedStats stat, float value)
    {
        float current;
        values.TryGetValue(stat, out current);
        values[stat] = current + value;
        increments++;
    }
    public float GetStatValue(TrackedStats stat)
    {
        float value;
        values.TryGetValue(stat, out value);
        return value;
    }
    public void AddStats(GameStats other)
    {
        foreach (KeyValuePair<TrackedStats, float> stat in other.values) IncrementStat(stat.Key, stat.Value);
    }
}

public class GameStatsManager
{
    public static GameStatsManager Instance;
    public GameStats session = new GameStats();
    public int subsequentCalls;
    public readonly List<float> sourceValues = new List<float>();
    public readonly HashSet<GungeonFlags> flags = new HashSet<GungeonFlags>();
    public HashSet<GungeonFlags> m_flags { get { return flags; } }
    public float AccumulatedBeetleMerchantChance, AccumulatedUsedBeetleMerchantChance;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void RegisterStatChange(TrackedStats stat, float value)
    {
        if (session != null && !float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) <= 10000f)
        {
            session.IncrementStat(stat, value);
            sourceValues.Add(session.GetStatValue(stat));
            subsequentCalls++;
        }
    }
}

public class FakeEnemy
{
    public bool alreadyRewarded, transformed;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Rewards(GameStatsManager manager)
    {
        if (alreadyRewarded || transformed) return;
        manager.RegisterStatChange(TrackedStats.ENEMIES_KILLED, 1f);
        alreadyRewarded = true;
    }
    public void ForceDeath(GameStatsManager manager) { Rewards(manager); }
    public void EraseWithRewards(GameStatsManager manager) { Rewards(manager); }
}

public class FakeFloor
{
    public int clears, subsequentEffects;
    public TrackedStats stat;
    public bool ordinary = true;
    public void Clear(GameStatsManager manager)
    {
        if (!ordinary) return;
        manager.RegisterStatChange(stat, 1f);
        clears++;
        subsequentEffects++;
        if (stat == TrackedStats.TIMES_CLEARED_FORGE && GameManager.Instance.PrimaryPlayer.CharacterUsesRandomGuns)
            GameManager.Instance.platformInterface.AchievementUnlock(Achievement.COMPLETE_GAME_WITH_ENCHANTED_GUN);
    }
}

public class FakeKeyController
{
    public int lookPickupId;
    public bool alreadyRewarded;
    public void ForceHandleRewards(GameStatsManager manager) { OnHandleRewards(manager); }
    public void OnHandleRewards(GameStatsManager manager)
    {
        if (lookPickupId == 67) manager.RegisterStatChange(TrackedStats.KEYBULLETMEN_KILLED, 1f);
    }
    public void OrdinaryRewards(GameStatsManager manager)
    {
        if (alreadyRewarded) return;
        manager.RegisterStatChange(TrackedStats.ENEMIES_KILLED, 1f);
        OnHandleRewards(manager);
        alreadyRewarded = true;
    }
}

public class FakeMasterReward
{
    public bool excludedRoute, hasChest, roomDamaged, hasGiven;
    public bool hasPedestal = true;
    public int tokenId, runCount, spawned, pickedUp;
    public float valueBeforeRun;
    public void Generate(GameStatsManager manager)
    {
        if (excludedRoute || hasChest || !hasPedestal || roomDamaged || tokenId < 0 || hasGiven) return;
        manager.RegisterStatChange(TrackedStats.MASTERY_TOKENS_RECEIVED, 1f);
        valueBeforeRun = manager.session.GetStatValue(TrackedStats.MASTERY_TOKENS_RECEIVED);
        runCount++;
        spawned++;
        hasGiven = true;
    }
    public void Pickup() { pickedUp++; }
}

namespace EtgMultiplayer
{
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id;
        public PeerHandle(int value) { id = value; }
        public bool Equals(PeerHandle other) { return id == other.id; }
        public override bool Equals(object value) { return value is PeerHandle && Equals((PeerHandle)value); }
        public override int GetHashCode() { return id; }
    }
    public enum ChannelId { Control, State, Event, Bulk }
    public enum DeliveryKind { Unreliable, UnreliableNoDelay, Reliable, ReliableNoNagle }

    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const float PeerTimeout = 8f;
        private sealed class Peer
        {
            public PeerHandle handle;
            public int assignedSlot;
            public float lastRx;
            public uint originBinding;
            public bool connected = true;
        }
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true;
        private bool IsClient;
        private Guid wireSessionId = new Guid("01000000000000000000000000000000");
        private uint sessionEpoch = 11u;
        private uint localOriginBinding, currentEnvelopeBinding;
        private int hostFloorCounter = 1;
        private PeerHandle manualPeer = new PeerHandle(0);
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        public readonly List<byte[]> sent = new List<byte[]>();
        public readonly List<PeerHandle> destinations = new List<PeerHandle>();
        public readonly List<float> valuesAtSend = new List<float>();
        public readonly List<int> callbacksAtSend = new List<int>();
        private bool PeerSendable(PeerHandle target) { return peers[target].connected; }
        private void SendWorldPacket(byte[] packet, PeerHandle target)
        {
            sent.Add(packet);
            destinations.Add(target);
            valuesAtSend.Add(GameStatsManager.Instance.session.GetStatValue(TrackedStats.ENEMIES_KILLED));
            callbacksAtSend.Add(GameStatsManager.Instance.subsequentCalls);
        }
        private long masteryTokensCounted;
        private void LogBoth(string message) { }
        public void PickupMaster(PlayerController player) { CountMasteryTokenPickup(player, new PickupState { pickupId = 123, kind = 2 }); }
        public long MasterPickupCount { get { return masteryTokensCounted; } }
        public void Activate(GameStatsManager manager) { Instance = this; GameStatsManager.Instance = manager; GameManager.Instance = new GameManager(); }
        public void Client(uint binding) { IsClient = true; localOriginBinding = binding; }
        public void Started(bool started) { sessionStarted = started; }
        public void AddPeer(int handle, int slot, uint binding, float silence, bool connected)
        {
            PeerHandle target = new PeerHandle(handle);
            peers[target] = new Peer { handle = target, assignedSlot = slot, originBinding = binding,
                lastRx = silence, connected = connected };
        }
        public void Rebind(int handle, uint binding) { peers[new PeerHandle(handle)].originBinding = binding; }
        public void RemovePeer(int handle) { peers.Remove(new PeerHandle(handle)); }
        public void Receive(byte[] packet) { HandleEnemyKillProgress(packet); }
        public void Ack(byte[] packet, int handle, uint binding)
        {
            currentEnvelopeBinding = binding;
            HandleEnemyKillProgressAck(packet, peers[new PeerHandle(handle)]);
        }
        public void Tick() { TickEnemyKillProgress(); }
        public void Floor(int floor) { hostFloorCounter = floor; }
        public void Epoch(uint epoch) { sessionEpoch = epoch; }
        public void Wire(Guid wire) { wireSessionId = wire; }
        public void Leave() { sessionEpoch = 0u; RefreshEnemyKillProgressRun(); }
        public int Pending() { return pendingEnemyKillProgress.Count; }
        public int Applied() { return appliedEnemyKillProgress.Count; }
        public void ClearSent() { sent.Clear(); destinations.Clear(); valuesAtSend.Clear(); callbacksAtSend.Clear(); }
        public static bool Valid(byte[] packet)
        {
            return packet != null && packet.Length >= 8 && BitConverter.ToUInt32(packet, 0) == Magic
                && (packet[4] == MsgEnemyKillProgress || packet[4] == MsgEnemyKillProgressAck)
                && EnemyKillProgressPacketValid(packet);
        }
        public static byte[] Event(uint eventId, uint binding, TrackedStats stat = TrackedStats.ENEMIES_KILLED)
        {
            byte[] packet = new byte[20];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            packet[4] = MsgEnemyKillProgress;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(eventId), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(binding), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes((int)stat), 0, packet, 16, 4);
            return packet;
        }
        public static byte[] AckPacket(uint eventId)
        {
            byte[] packet = new byte[12];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            packet[4] = MsgEnemyKillProgressAck;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(eventId), 0, packet, 8, 4);
            return packet;
        }
    }
}

internal static class EnemyKillProgressTests
{
    private static int checks, failures;
    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }
    public static int Main()
    {
        MethodInfo increment = typeof(GameStats).GetMethod("IncrementStat");
        MethodInfo recorded = typeof(EtgMultiplayerPlugin).GetMethod("EnemyKillStatRecorded");
        CodeInstruction[] input = { new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Callvirt, increment),
            new CodeInstruction(OpCodes.Ret) };
        CodeInstruction[] output = EtgMultiplayerPlugin.EnemyKillStatTranspiler(input).ToArray();
        Check(output.Length == 5 && object.ReferenceEquals(output[1], input[1])
            && output[2].opcode == OpCodes.Ldarg_1 && output[3].Calls(recorded),
            "transpiler-preserves-native-increment-and-inserts-stat-observer-immediately-after");
        CodeInstruction[] unrelated = { new CodeInstruction(OpCodes.Ret) };
        Check(EtgMultiplayerPlugin.EnemyKillStatTranspiler(unrelated).Single() == unrelated[0],
            "transpiler-does-not-replace-unrelated-instructions");

        Harmony harmony = new Harmony("etgm.506.clr.standins");
        harmony.Patch(typeof(GameStatsManager).GetMethod("RegisterStatChange"),
            transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyKillStatTranspiler"));
        UnityEngine.Time.unscaledTime = 0f;
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
        GameStatsManager hostStats = new GameStatsManager();
        hostStats.session.values[TrackedStats.ENEMIES_KILLED] = 40f;
        host.Activate(hostStats);
        host.AddPeer(1, 1, 101u, 0f, true); host.AddPeer(2, 2, 102u, 0f, true);
        host.AddPeer(3, 0, 103u, 0f, true); host.AddPeer(4, 3, 104u, 8f, true);
        host.AddPeer(5, 3, 105u, 0f, false);
        FakeEnemy ordinary = new FakeEnemy(); ordinary.Rewards(hostStats);
        Check(hostStats.session.GetStatValue(TrackedStats.ENEMIES_KILLED) == 41f && hostStats.session.increments == 1,
            "source-keeps-original-host-increment-once");
        Check(host.sent.Count == 2 && host.destinations[0].id == 1 && host.destinations[1].id == 2,
            "source-fixes-eligible-event-time-audience");
        Check(host.valuesAtSend.All(value => value == 41f) && host.callbacksAtSend.All(value => value == 0)
            && hostStats.subsequentCalls == 1, "observer-runs-after-counter-write-before-subsequent-native-callbacks");
        byte[] first = host.sent[0];
        Check(EtgMultiplayerPlugin.Valid(first) && first.Length == 20 && first[4] == 0xE7
            && BitConverter.ToUInt32(first, 8) == 1u && BitConverter.ToUInt32(first, 12) == 101u,
            "source-packet-is-dedicated-event-and-recipient-not-historical-total");
        host.ClearSent(); ordinary.Rewards(hostStats);
        Check(host.sent.Count == 0 && hostStats.session.GetStatValue(TrackedStats.ENEMIES_KILLED) == 41f,
            "already-rewarded-model-does-not-reach-native-writer-or-publish");
        new FakeEnemy { transformed = true }.Rewards(hostStats);
        Check(host.sent.Count == 0 && hostStats.session.GetStatValue(TrackedStats.ENEMIES_KILLED) == 41f,
            "new-transformed-model-does-not-reach-native-writer");
        new FakeEnemy().ForceDeath(hostStats);
        Check(host.sent.Count == 2 && hostStats.session.GetStatValue(TrackedStats.ENEMIES_KILLED) == 42f,
            "qualified-force-model-keeps-native-increment-and-event");
        host.ClearSent(); new FakeEnemy().EraseWithRewards(hostStats);
        Check(host.sent.Count == 2 && hostStats.session.GetStatValue(TrackedStats.ENEMIES_KILLED) == 43f,
            "qualified-erase-model-keeps-native-increment-and-event");
        host.ClearSent(); new FakeEnemy().Rewards(hostStats);
        Check(host.sent.Count == 2 && hostStats.session.GetStatValue(TrackedStats.ENEMIES_KILLED) == 44f,
            "qualified-original-transformation-model-is-not-filtered-by-guid");
        host.ClearSent(); hostStats.RegisterStatChange(TrackedStats.BULLETS_FIRED, 1f);
        Check(host.sent.Count == 0 && hostStats.session.GetStatValue(TrackedStats.BULLETS_FIRED) == 1f,
            "other-native-stats-keep-original-write-without-enemy-event");
        GameStats saved = new GameStats(); saved.values[TrackedStats.ENEMIES_KILLED] = 7f;
        hostStats.session.AddStats(saved);
        Check(host.sent.Count == 0 && hostStats.session.GetStatValue(TrackedStats.ENEMIES_KILLED) == 51f,
            "historical-addstats-merge-does-not-enter-live-gsm-observer");
        GameStats previous = hostStats.session; hostStats.session = null;
        hostStats.RegisterStatChange(TrackedStats.ENEMIES_KILLED, 1f);
        Check(host.sent.Count == 0, "native-no-session-branch-never-reaches-observer");
        hostStats.session = previous;
        hostStats.RegisterStatChange(TrackedStats.ENEMIES_KILLED, float.NaN);
        hostStats.RegisterStatChange(TrackedStats.ENEMIES_KILLED, float.PositiveInfinity);
        hostStats.RegisterStatChange(TrackedStats.ENEMIES_KILLED, 10001f);
        Check(host.sent.Count == 0 && hostStats.session.GetStatValue(TrackedStats.ENEMIES_KILLED) == 51f,
            "native-invalid-value-branches-never-reach-observer");

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        GameStatsManager clientStats = new GameStatsManager();
        clientStats.session.values[TrackedStats.ENEMIES_KILLED] = 200f;
        client.Client(101u); client.Activate(clientStats); client.Receive(first);
        Check(clientStats.session.GetStatValue(TrackedStats.ENEMIES_KILLED) == 201f && clientStats.session.increments == 1
            && client.Applied() == 1, "client-increments-own-old-stat-by-original-one");
        Check(client.sent.Count == 1 && EtgMultiplayerPlugin.Valid(client.sent[0]) && client.sent[0][4] == 0xE8
            && client.sent[0].Length == 12 && BitConverter.ToUInt32(client.sent[0], 8) == 1u,
            "client-emits-only-dedicated-ack-not-source-loop");
        client.Receive(first);
        Check(clientStats.session.GetStatValue(TrackedStats.ENEMIES_KILLED) == 201f && clientStats.session.increments == 1
            && client.sent.Count == 2, "duplicate-event-only-reacknowledges");
        client.Floor(2); client.Receive(first);
        Check(client.Applied() == 1 && clientStats.session.increments == 1,
            "same-run-floor-change-keeps-applied-event");
        client.Receive(EtgMultiplayerPlugin.Event(2u, 101u));
        Check(clientStats.session.GetStatValue(TrackedStats.ENEMIES_KILLED) == 202f && client.Applied() == 2,
            "separate-live-event-increments-own-stat-again");
        client.Client(999u); client.ClearSent(); client.Receive(first);
        Check(client.sent.Count == 0 && clientStats.session.GetStatValue(TrackedStats.ENEMIES_KILLED) == 202f,
            "old-recipient-binding-does-not-award-rebound-client");
        client.Client(101u); client.Epoch(12u); client.Receive(first);
        Check(client.Applied() == 1 && clientStats.session.GetStatValue(TrackedStats.ENEMIES_KILLED) == 203f,
            "new-epoch-resets-event-namespace-not-personal-stat");
        client.Wire(new Guid("02000000000000000000000000000000")); client.Receive(first);
        Check(client.Applied() == 1 && clientStats.session.GetStatValue(TrackedStats.ENEMIES_KILLED) == 204f,
            "new-wire-resets-event-namespace-not-personal-stat");
        client.Leave(); Check(client.Applied() == 0, "explicit-leave-clears-old-applied-events");

        host.Activate(hostStats); host.ClearSent(); host.AddPeer(6, 3, 106u, 0f, true);
        UnityEngine.Time.unscaledTime = 0.2f; host.Tick();
        Check(host.sent.Count == 0, "retry-respects-existing-cadence");
        UnityEngine.Time.unscaledTime = 0.36f; host.Tick();
        Check(host.sent.Count == 8 && host.destinations.All(target => target.id == 1 || target.id == 2)
            && object.ReferenceEquals(first, host.sent[0]), "retry-keeps-original-four-event-audiences-not-late-joiner");
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 1, 999u); host.ClearSent();
        UnityEngine.Time.unscaledTime = 0.8f; host.Tick();
        Check(host.sent.Count == 8, "wrong-envelope-binding-does-not-retire-recipient");
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 1, 101u);
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 1, 101u);
        host.ClearSent(); UnityEngine.Time.unscaledTime = 1.2f; host.Tick();
        Check(host.sent.Count == 7 && host.Pending() == 4, "ack-retires-only-own-event-recipient-and-duplicate-is-idempotent");
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 2, 102u);
        Check(host.Pending() == 3, "both-recipient-acks-retire-only-matching-event");
        host.Rebind(1, 201u); host.RemovePeer(2); host.ClearSent();
        UnityEngine.Time.unscaledTime = 1.6f; host.Tick();
        Check(host.Pending() == 0 && host.sent.Count == 0, "rebound-and-departed-connections-drop-old-pending-events");
        hostStats.RegisterStatChange(TrackedStats.ENEMIES_KILLED, 1f);
        Check(host.sent.Count == 2 && BitConverter.ToUInt32(host.sent[0], 8) == 5u,
            "next-live-qualification-uses-fresh-current-audience-and-event");
        host.Epoch(12u); host.Tick();
        Check(host.Pending() == 0, "new-run-clears-old-pending-delivery");
        host.ClearSent(); hostStats.RegisterStatChange(TrackedStats.ENEMIES_KILLED, 1f);
        Check(BitConverter.ToUInt32(host.sent[0], 8) == 1u, "new-run-source-event-counter-starts-fresh");
        host.Leave(); Check(host.Pending() == 0, "explicit-leave-clears-pending-events");
        host.ClearSent(); host.Started(false); hostStats.RegisterStatChange(TrackedStats.ENEMIES_KILLED, 1f);
        Check(host.sent.Count == 0 && hostStats.session.GetStatValue(TrackedStats.ENEMIES_KILLED) == 54f,
            "non-network-run-keeps-native-only-stat-write");

        byte[] valid = EtgMultiplayerPlugin.Event(9u, 101u);
        bool truncatedRejected = true;
        for (int length = 0; length < valid.Length; length++)
        {
            byte[] truncated = new byte[length]; Array.Copy(valid, truncated, length);
            truncatedRejected &= !EtgMultiplayerPlugin.Valid(truncated);
        }
        Check(truncatedRejected, "all-truncated-event-lengths-rejected-at-boundary");
        byte[] extra = new byte[21]; Array.Copy(valid, extra, valid.Length);
        Check(!EtgMultiplayerPlugin.Valid(extra), "trailing-event-bytes-rejected");
        byte[] bad = (byte[])valid.Clone(); bad[7] = 254;
        Check(!EtgMultiplayerPlugin.Valid(bad), "prior-revision-event-rejected");
        bad = (byte[])valid.Clone(); bad[5] = 1;
        Check(!EtgMultiplayerPlugin.Valid(bad), "nonzero-header-slot-rejected");
        bad = (byte[])valid.Clone(); bad[6] = 1;
        Check(!EtgMultiplayerPlugin.Valid(bad), "nonzero-header-kind-rejected");
        bad = (byte[])valid.Clone(); Array.Clear(bad, 8, 4);
        Check(!EtgMultiplayerPlugin.Valid(bad), "zero-event-id-rejected");
        bad = (byte[])valid.Clone(); Array.Clear(bad, 12, 4);
        Check(!EtgMultiplayerPlugin.Valid(bad), "zero-recipient-binding-rejected");
        bad = (byte[])valid.Clone(); bad[4] = 0xE5;
        Check(!EtgMultiplayerPlugin.Valid(bad), "hunt-opcode-is-not-accepted-by-enemy-stat-contract");
        Check(EtgMultiplayerPlugin.Valid(valid) && EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(9u)),
            "valid-event-and-ack-accepted");
        Check(WireProtocol.ScopeOf(0xE7) == WireProtocol.ScopeRun && WireProtocol.ScopeOf(0xE8) == WireProtocol.ScopeRun,
            "dedicated-event-and-ack-are-run-scoped");
        Check(WireProtocol.Revision == 255 && WireProtocol.CompatibilityRevision == 281, "candidate-protocol-is-281");
        TransportOpcodePolicy policy;
        Check(EtgMultiplayerTransportPolicy.TryGet(0xE7, out policy) && policy.Channel == ChannelId.Event
            && policy.Delivery == DeliveryKind.ReliableNoNagle, "event-policy-is-reliable-no-nagle");
        Check(EtgMultiplayerTransportPolicy.TryGet(0xE8, out policy) && policy.Channel == ChannelId.Event
            && policy.Delivery == DeliveryKind.ReliableNoNagle, "ack-policy-is-reliable-no-nagle");

        TrackedStats[] floorStats = { TrackedStats.TIMES_CLEARED_CASTLE, TrackedStats.TIMES_CLEARED_GUNGEON,
            TrackedStats.TIMES_CLEARED_MINES, TrackedStats.TIMES_CLEARED_CATACOMBS, TrackedStats.TIMES_CLEARED_FORGE,
            TrackedStats.TIMES_CLEARED_BULLET_HELL, TrackedStats.TIMES_CLEARED_SEWERS, TrackedStats.TIMES_CLEARED_CATHEDRAL,
            TrackedStats.TIMES_CLEARED_WEST, TrackedStats.TIMES_CLEARED_FUTURE, TrackedStats.TIMES_CLEARED_NAKATOMI,
            TrackedStats.TIMES_CLEARED_JUNGLE, TrackedStats.TIMES_CLEARED_BELLY, TrackedStats.TIMES_CLEARED_PHOBOS };
        EtgMultiplayerPlugin floorHost = new EtgMultiplayerPlugin(); GameStatsManager floorHostStats = new GameStatsManager();
        floorHost.AddPeer(1, 1, 301u, 0f, true); floorHost.Activate(floorHostStats);
        uint floorEvent = 0u;
        foreach (TrackedStats stat in floorStats)
        {
            floorHost.ClearSent(); FakeFloor floor = new FakeFloor { stat = stat }; floor.Clear(floorHostStats);
            Check(floorHost.sent.Count == 1 && EtgMultiplayerPlugin.Valid(floorHost.sent[0])
                && BitConverter.ToInt32(floorHost.sent[0], 16) == (int)stat
                && BitConverter.ToUInt32(floorHost.sent[0], 8) == ++floorEvent
                && floorHostStats.session.GetStatValue(stat) == 1f, "true-counter-source-keeps-original-one-" + stat);
            EtgMultiplayerPlugin floorClient = new EtgMultiplayerPlugin(); GameStatsManager floorClientStats = new GameStatsManager();
            floorClientStats.session.values[stat] = 100f;
            floorClient.Client(301u); floorClient.Activate(floorClientStats); floorClient.Receive(floorHost.sent[0]);
            Check(floorClientStats.session.GetStatValue(stat) == 101f && floorClientStats.session.increments == 1,
                "client-own-old-floor-total-increments-by-one-" + stat);
            floorClient.Receive(floorHost.sent[0]);
            Check(floorClientStats.session.GetStatValue(stat) == 101f && floorClientStats.session.increments == 1,
                "floor-event-retransmission-does-not-increment-again-" + stat);
            floorHost.Activate(floorHostStats);
        }
        floorHost.ClearSent(); FakeFloor nonOrdinary = new FakeFloor { stat = TrackedStats.TIMES_CLEARED_FORGE, ordinary = false };
        nonOrdinary.Clear(floorHostStats);
        Check(floorHost.sent.Count == 0 && nonOrdinary.clears == 0, "nonordinary-floor-model-does-not-reach-writer");
        GameStats historicalFloor = new GameStats(); historicalFloor.values[TrackedStats.TIMES_CLEARED_CASTLE] = 7f;
        floorHostStats.session.AddStats(historicalFloor);
        Check(floorHost.sent.Count == 0 && floorHostStats.session.GetStatValue(TrackedStats.TIMES_CLEARED_CASTLE) == 8f,
            "historical-floor-merge-does-not-publish-live-event");
        floorHostStats.RegisterStatChange(TrackedStats.NUMBER_DEATHS, 1f);
        Check(floorHost.sent.Count == 0 && floorHostStats.session.GetStatValue(TrackedStats.NUMBER_DEATHS) == 1f,
            "death-stat-remains-outside-shared-kill-contract");
        floorHostStats.RegisterStatChange(TrackedStats.ENEMIES_KILLED, 1f);
        Check(floorHost.sent.Count == 1 && BitConverter.ToUInt32(floorHost.sent[0], 8) == 15u
            && BitConverter.ToInt32(floorHost.sent[0], 16) == 22, "enemy-and-floor-facts-share-one-event-number-space");
        Check(!EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(9u, 301u, TrackedStats.NUMBER_DEATHS)),
            "unrelated-stat-is-rejected-at-single-receive-boundary");
        byte[] oldSize = new byte[16]; Array.Copy(valid, oldSize, oldSize.Length);
        Check(!EtgMultiplayerPlugin.Valid(oldSize), "parent-sixteen-byte-layout-is-rejected");
        Check(floorHostStats.session.GetStatValue(TrackedStats.ENEMIES_KILLED) == 1f,
            "floor-events-do-not-increment-native-enemy-stat");

        EtgMultiplayerPlugin keyHost = new EtgMultiplayerPlugin(); GameStatsManager keyHostStats = new GameStatsManager();
        keyHost.AddPeer(1, 1, 701u, 0f, true); keyHost.Activate(keyHostStats);
        FakeKeyController key = new FakeKeyController { lookPickupId = 67 };
        key.ForceHandleRewards(keyHostStats);
        Check(keyHost.sent.Count == 1 && BitConverter.ToInt32(keyHost.sent[0], 16) == 80
            && keyHostStats.session.GetStatValue(TrackedStats.KEYBULLETMEN_KILLED) == 1f && !key.alreadyRewarded,
            "forced-key-writer-publishes-original-one-without-marking-actor-rewarded");
        byte[] keyFirst = keyHost.sent[0];
        key.OrdinaryRewards(keyHostStats);
        Check(keyHost.sent.Count == 3 && keyHostStats.session.GetStatValue(TrackedStats.KEYBULLETMEN_KILLED) == 2f
            && keyHostStats.session.GetStatValue(TrackedStats.ENEMIES_KILLED) == 1f,
            "force-then-ordinary-model-keeps-two-key-writes-and-separate-enemy-write");
        Check(BitConverter.ToUInt32(keyHost.sent[0], 8) == 1u && BitConverter.ToUInt32(keyHost.sent[1], 8) == 2u
            && BitConverter.ToUInt32(keyHost.sent[2], 8) == 3u && BitConverter.ToInt32(keyHost.sent[2], 16) == 80,
            "two-key-writers-get-distinct-event-ids-not-actor-dedup");
        keyHost.ClearSent(); key.OrdinaryRewards(keyHostStats);
        Check(keyHost.sent.Count == 0 && keyHostStats.session.GetStatValue(TrackedStats.KEYBULLETMEN_KILLED) == 2f,
            "original-already-rewarded-model-does-not-invent-another-key-writer");
        FakeKeyController chance = new FakeKeyController { lookPickupId = -1 };
        chance.ForceHandleRewards(keyHostStats); chance.OrdinaryRewards(keyHostStats);
        Check(keyHostStats.session.GetStatValue(TrackedStats.KEYBULLETMEN_KILLED) == 2f
            && keyHost.sent.Count == 1 && BitConverter.ToInt32(keyHost.sent[0], 16) == 22,
            "chance-negative-pickup-id-keeps-enemy-only-not-key-stat");
        EtgMultiplayerPlugin keyClient = new EtgMultiplayerPlugin(); GameStatsManager keyClientStats = new GameStatsManager();
        keyClientStats.session.values[TrackedStats.KEYBULLETMEN_KILLED] = 13f;
        keyClient.Client(701u); keyClient.Activate(keyClientStats); keyClient.Receive(keyFirst);
        Check(keyClientStats.session.GetStatValue(TrackedStats.KEYBULLETMEN_KILLED) == 14f
            && keyClientStats.session.GetStatValue(TrackedStats.ENEMIES_KILLED) == 0f,
            "client-key-event-keeps-own-old-total-and-separate-enemy-stat");
        keyClient.Receive(keyFirst);
        Check(keyClientStats.session.GetStatValue(TrackedStats.KEYBULLETMEN_KILLED) == 14f
            && keyClientStats.session.increments == 1, "same-key-event-retransmission-does-not-increment-again");
        keyClient.Receive(EtgMultiplayerPlugin.Event(3u, 701u, TrackedStats.KEYBULLETMEN_KILLED));
        Check(keyClientStats.session.GetStatValue(TrackedStats.KEYBULLETMEN_KILLED) == 15f
            && keyClientStats.session.increments == 2, "second-real-key-event-keeps-original-increment-without-changing-threshold");
        Check(EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(9u, 701u, TrackedStats.KEYBULLETMEN_KILLED)),
            "key-stat-is-in-finite-receive-boundary");
        keyHost.Activate(keyHostStats); keyHost.ClearSent();
        GameStats savedKey = new GameStats(); savedKey.values[TrackedStats.KEYBULLETMEN_KILLED] = 8f;
        keyHostStats.session.AddStats(savedKey);
        Check(keyHost.sent.Count == 0 && keyHostStats.session.GetStatValue(TrackedStats.KEYBULLETMEN_KILLED) == 10f,
            "historical-key-stat-merge-is-not-new-reward-event");

        EtgMultiplayerPlugin masteryHost = new EtgMultiplayerPlugin(); GameStatsManager masteryHostStats = new GameStatsManager();
        masteryHostStats.session.values[TrackedStats.MASTERY_TOKENS_RECEIVED] = 40f;
        masteryHost.AddPeer(1, 1, 901u, 0f, true); masteryHost.Activate(masteryHostStats);
        FakeMasterReward mastery = new FakeMasterReward(); mastery.Generate(masteryHostStats);
        Check(masteryHost.sent.Count == 1 && BitConverter.ToInt32(masteryHost.sent[0], 16) == 94
            && masteryHostStats.session.GetStatValue(TrackedStats.MASTERY_TOKENS_RECEIVED) == 41f,
            "master-generation-model-publishes-original-stat-ninety-four-one");
        Check(mastery.valueBeforeRun == 41f && mastery.runCount == 1 && mastery.spawned == 1 && mastery.hasGiven,
            "master-generation-model-keeps-stat-before-run-and-pedestal");
        byte[] masteryFirst = masteryHost.sent[0]; masteryHost.ClearSent(); mastery.Pickup();
        Check(masteryHost.sent.Count == 0 && mastery.pickedUp == 1
            && masteryHostStats.session.GetStatValue(TrackedStats.MASTERY_TOKENS_RECEIVED) == 41f,
            "master-pickup-model-is-not-another-permanent-stat-writer");
        mastery.Generate(masteryHostStats);
        Check(masteryHost.sent.Count == 0 && mastery.runCount == 1, "already-given-master-model-does-not-reach-writer");
        FakeMasterReward[] masteryNegative = new FakeMasterReward[] {
            new FakeMasterReward { excludedRoute = true }, new FakeMasterReward { hasChest = true },
            new FakeMasterReward { hasPedestal = false }, new FakeMasterReward { roomDamaged = true },
            new FakeMasterReward { tokenId = -1 }, new FakeMasterReward { hasGiven = true }
        };
        foreach (FakeMasterReward negative in masteryNegative)
        {
            negative.Generate(masteryHostStats);
            Check(masteryHost.sent.Count == 0 && negative.spawned == 0 && negative.runCount == 0
                && masteryHostStats.session.GetStatValue(TrackedStats.MASTERY_TOKENS_RECEIVED) == 41f,
                "original-master-negative-model-does-not-reach-stat-writer");
        }
        FakeMasterReward secondMastery = new FakeMasterReward(); secondMastery.Generate(masteryHostStats);
        Check(masteryHost.sent.Count == 1 && BitConverter.ToUInt32(masteryHost.sent[0], 8) == 2u
            && BitConverter.ToInt32(masteryHost.sent[0], 16) == 94
            && masteryHostStats.session.GetStatValue(TrackedStats.MASTERY_TOKENS_RECEIVED) == 42f,
            "two-real-master-generation-writers-have-distinct-events");
        EtgMultiplayerPlugin masteryClient = new EtgMultiplayerPlugin(); GameStatsManager masteryClientStats = new GameStatsManager();
        masteryClientStats.session.values[TrackedStats.MASTERY_TOKENS_RECEIVED] = 3f;
        masteryClient.Client(901u); masteryClient.Activate(masteryClientStats); masteryClient.Receive(masteryFirst);
        Check(masteryClientStats.session.GetStatValue(TrackedStats.MASTERY_TOKENS_RECEIVED) == 4f,
            "master-client-keeps-own-old-total-not-host-total");
        masteryClient.Receive(masteryFirst);
        Check(masteryClientStats.session.GetStatValue(TrackedStats.MASTERY_TOKENS_RECEIVED) == 4f
            && masteryClientStats.session.increments == 1, "same-master-event-retransmission-does-not-increment-again");
        masteryClient.Receive(masteryHost.sent[0]);
        Check(masteryClientStats.session.GetStatValue(TrackedStats.MASTERY_TOKENS_RECEIVED) == 5f
            && masteryClientStats.session.increments == 2, "second-real-master-event-preserves-original-one");
        Check(masteryClientStats.session.GetStatValue(TrackedStats.ENEMIES_KILLED) == 0f
            && masteryClientStats.session.GetStatValue(TrackedStats.KEYBULLETMEN_KILLED) == 0f,
            "master-permanent-stat-does-not-increment-enemy-or-key");
        Check(EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.Event(9u, 901u, TrackedStats.MASTERY_TOKENS_RECEIVED)),
            "master-stat-is-in-finite-receive-boundary");
        masteryHost.Activate(masteryHostStats); masteryHost.ClearSent();
        GameStats savedMastery = new GameStats(); savedMastery.values[TrackedStats.MASTERY_TOKENS_RECEIVED] = 7f;
        masteryHostStats.session.AddStats(savedMastery);
        Check(masteryHost.sent.Count == 0 && masteryHostStats.session.GetStatValue(TrackedStats.MASTERY_TOKENS_RECEIVED) == 49f,
            "historical-master-stat-merge-is-not-new-generation-event");
        masteryHostStats.RegisterStatChange(TrackedStats.KEYBULLETMEN_KILLED, 1f);
        masteryHostStats.RegisterStatChange(TrackedStats.ENEMIES_KILLED, 1f);
        Check(masteryHost.sent.Count == 2 && BitConverter.ToInt32(masteryHost.sent[0], 16) == 80
            && BitConverter.ToInt32(masteryHost.sent[1], 16) == 22
            && BitConverter.ToUInt32(masteryHost.sent[0], 8) == 3u && BitConverter.ToUInt32(masteryHost.sent[1], 8) == 4u,
            "master-key-and-enemy-stats-keep-one-independent-event-number-space");

        EtgMultiplayerPlugin runHost = new EtgMultiplayerPlugin(); GameStatsManager runHostStats = new GameStatsManager();
        runHost.AddPeer(1, 1, 1001u, 0f, true); runHost.Activate(runHostStats);
        PlayerController hostPlayer = GameManager.Instance.PrimaryPlayer;
        hostPlayer.MasteryTokensCollectedThisRun = 2;
        FakeMasterReward runMaster = new FakeMasterReward(); runMaster.Generate(runHostStats);
        hostPlayer.MasteryTokensCollectedThisRun++;
        Check(hostPlayer.MasteryTokensCollectedThisRun == 3 && runHost.sent.Count == 1,
            "host-source-keeps-native-generation-run-write-only");
        runHost.PickupMaster(hostPlayer);
        Check(hostPlayer.MasteryTokensCollectedThisRun == 3 && runHost.MasterPickupCount == 1,
            "host-master-pickup-keeps-diagnostic-without-second-run-write");
        byte[] runFirst = runHost.sent[0];
        EtgMultiplayerPlugin runClient = new EtgMultiplayerPlugin(); GameStatsManager runClientStats = new GameStatsManager();
        runClient.Client(1001u); runClient.Activate(runClientStats);
        PlayerController clientPlayer = GameManager.Instance.PrimaryPlayer;
        clientPlayer.MasteryTokensCollectedThisRun = 3;
        runClient.Receive(runFirst);
        Check(clientPlayer.MasteryTokensCollectedThisRun == 4 && runClient.MasterPickupCount == 0,
            "client-generation-run-increments-before-any-pickup");
        runClient.Receive(runFirst);
        Check(clientPlayer.MasteryTokensCollectedThisRun == 4 && runClientStats.session.increments == 1,
            "same-generation-event-keeps-run-and-permanent-stat-once");
        runClient.PickupMaster(clientPlayer);
        Check(clientPlayer.MasteryTokensCollectedThisRun == 4 && runClient.MasterPickupCount == 1,
            "client-master-pickup-does-not-recount-generated-run");
        runClient.Receive(EtgMultiplayerPlugin.Event(2u, 1001u, TrackedStats.MASTERY_TOKENS_RECEIVED));
        Check(clientPlayer.MasteryTokensCollectedThisRun == 5 && clientPlayer.leadGodChecks == 1
            && runClientStats.session.GetStatValue(TrackedStats.MASTERY_TOKENS_RECEIVED) == 2f,
            "second-real-generation-keeps-original-five-run-setter-semantics");
        runClient.PickupMaster(clientPlayer);
        Check(clientPlayer.MasteryTokensCollectedThisRun == 5 && clientPlayer.leadGodChecks == 1
            && runClient.MasterPickupCount == 2, "another-master-pickup-does-not-retrigger-run-achievement-setter");
        runClient.Receive(EtgMultiplayerPlugin.Event(3u, 1001u, TrackedStats.ENEMIES_KILLED));
        runClient.Receive(EtgMultiplayerPlugin.Event(4u, 1001u, TrackedStats.KEYBULLETMEN_KILLED));
        runClient.Receive(EtgMultiplayerPlugin.Event(5u, 1001u, TrackedStats.TIMES_CLEARED_CASTLE));
        Check(clientPlayer.MasteryTokensCollectedThisRun == 5 && clientPlayer.leadGodChecks == 1,
            "enemy-key-floor-events-do-not-write-master-run");
        GameStats savedRunStat = new GameStats(); savedRunStat.values[TrackedStats.MASTERY_TOKENS_RECEIVED] = 9f;
        runClientStats.session.AddStats(savedRunStat);
        Check(clientPlayer.MasteryTokensCollectedThisRun == 5,
            "historical-permanent-stat-merge-is-not-a-new-run-generation");
        runClient.Receive(EtgMultiplayerPlugin.Event(6u, 2001u, TrackedStats.MASTERY_TOKENS_RECEIVED));
        Check(clientPlayer.MasteryTokensCollectedThisRun == 5 && clientPlayer.leadGodChecks == 1,
            "wrong-origin-generation-event-does-not-write-run");
        runClient.Epoch(12u); runClient.Activate(runClientStats);
        PlayerController nextRunPlayer = GameManager.Instance.PrimaryPlayer;
        runClient.Receive(EtgMultiplayerPlugin.Event(1u, 1001u, TrackedStats.MASTERY_TOKENS_RECEIVED));
        Check(nextRunPlayer.MasteryTokensCollectedThisRun == 1 && clientPlayer.MasteryTokensCollectedThisRun == 5,
            "new-run-event-space-writes-new-local-player-not-previous-run");
        byte[] oldGunGame = EtgMultiplayerPlugin.Event(1u, 801u, TrackedStats.TIMES_CLEARED_FORGE);
        oldGunGame[7] = 184;
        Check(!EtgMultiplayerPlugin.Valid(oldGunGame), "parent-revision-cannot-silently-drop-personal-gungame-consumer");
        foreach (bool hostBlessed in new[] { false, true })
        {
            foreach (bool clientBlessed in new[] { false, true })
            {
                UnityEngine.Time.unscaledTime = 0f;
                EtgMultiplayerPlugin gunHost = new EtgMultiplayerPlugin(); GameStatsManager gunHostStats = new GameStatsManager();
                gunHost.Activate(gunHostStats); gunHost.AddPeer(1, 1, 801u, 0f, true);
                GameManager.Instance.PrimaryPlayer.CharacterUsesRandomGuns = hostBlessed;
                GameManager.Instance.PrimaryPlayer.downed = false;
                FakeFloor forge = new FakeFloor { stat = TrackedStats.TIMES_CLEARED_FORGE }; forge.Clear(gunHostStats);
                string context = hostBlessed + "-" + clientBlessed;
                Check(gunHost.sent.Count == 1 && gunHostStats.session.GetStatValue(TrackedStats.TIMES_CLEARED_FORGE) == 1f
                    && GameManager.Instance.platformInterface.achievements.Count == (hostBlessed ? 1 : 0),
                    "real-forge-stat-event-is-independent-of-host-blessing-" + context);
                byte[] completion = gunHost.sent[0];
                EtgMultiplayerPlugin gunClient = new EtgMultiplayerPlugin(); GameStatsManager ownStats = new GameStatsManager();
                ownStats.session.values[TrackedStats.TIMES_CLEARED_FORGE] = 37f;
                ownStats.flags.Add(GungeonFlags.BOSSKILLED_OLDKING);
                gunClient.Client(801u); gunClient.Activate(ownStats);
                GameManager.Instance.PrimaryPlayer.CharacterUsesRandomGuns = clientBlessed;
                GameManager.Instance.PrimaryPlayer.downed = true;
                gunClient.Receive(completion);
                Check(ownStats.session.GetStatValue(TrackedStats.TIMES_CLEARED_FORGE) == 38f
                    && ownStats.flags.Contains(GungeonFlags.BOSSKILLED_OLDKING)
                    && ownStats.flags.Contains(GungeonFlags.ACHIEVEMENT_GUNGAME_COMPLETE) == clientBlessed,
                    "personal-gungame-uses-own-blessing-not-host-and-keeps-own-history-" + context);
                Check(GameManager.Instance.platformInterface.achievements.SequenceEqual(clientBlessed
                        ? new[] { Achievement.COMPLETE_GAME_WITH_ENCHANTED_GUN } : new Achievement[0])
                    && GameManager.Instance.platformInterface.forgeCountsAtUnlock.SequenceEqual(clientBlessed ? new[] { 38f } : new float[0]),
                    "personal-forge-stat-write-precedes-original-achievement-api-" + context);
                Check(gunClient.sent.Count == 1 && EtgMultiplayerPlugin.Valid(gunClient.sent[0]) && gunClient.sent[0][4] == 0xE8,
                    "personal-gungame-keeps-original-event-ack-" + context);
                gunClient.Receive(completion); gunClient.Floor(2); gunClient.Receive(completion);
                Check(ownStats.session.GetStatValue(TrackedStats.TIMES_CLEARED_FORGE) == 38f
                    && GameManager.Instance.platformInterface.achievements.Count == (clientBlessed ? 1 : 0) && gunClient.sent.Count == 3,
                    "duplicate-and-floor-change-do-not-repeat-gungame-platform-side-effect-" + context);
                gunClient.Client(999u); gunClient.ClearSent(); gunClient.Receive(completion);
                Check(ownStats.session.GetStatValue(TrackedStats.TIMES_CLEARED_FORGE) == 38f && gunClient.sent.Count == 0,
                    "rebound-account-does-not-consume-old-personal-forge-event-" + context);
                gunHost.Activate(gunHostStats); gunHost.AddPeer(2, 2, 802u, 0f, true); gunHost.ClearSent();
                UnityEngine.Time.unscaledTime = 0.36f; gunHost.Tick();
                Check(gunHost.sent.Count == 1 && gunHost.destinations.All(target => target.id == 1),
                    "late-joiner-does-not-receive-old-personal-gungame-eligibility-" + context);
                gunHost.Ack(EtgMultiplayerPlugin.AckPacket(1u), 1, 801u);
                Check(gunHost.Pending() == 0 && gunHostStats.session.GetStatValue(TrackedStats.TIMES_CLEARED_FORGE) == 1f,
                    "personal-gungame-ack-retires-original-stat-delivery-" + context);
            }
        }
        foreach (TrackedStats stat in new[] { TrackedStats.ENEMIES_KILLED, TrackedStats.TIMES_CLEARED_CASTLE, TrackedStats.KEYBULLETMEN_KILLED })
        {
            EtgMultiplayerPlugin otherClient = new EtgMultiplayerPlugin(); GameStatsManager otherStats = new GameStatsManager();
            otherClient.Client(901u); otherClient.Activate(otherStats); GameManager.Instance.PrimaryPlayer.CharacterUsesRandomGuns = true;
            otherClient.Receive(EtgMultiplayerPlugin.Event(1u, 901u, stat));
            Check(otherStats.session.GetStatValue(stat) == 1f && GameManager.Instance.platformInterface.achievements.Count == 0,
                "other-valid-stat-does-not-invent-gungame-completion-" + stat);
        }
        EtgMultiplayerPlugin oldClient = new EtgMultiplayerPlugin(); GameStatsManager oldStats = new GameStatsManager();
        oldStats.flags.Add(GungeonFlags.ACHIEVEMENT_GUNGAME_COMPLETE);
        oldClient.Client(1001u); oldClient.Activate(oldStats); GameManager.Instance.PrimaryPlayer.CharacterUsesRandomGuns = true;
        oldClient.Receive(EtgMultiplayerPlugin.Event(1u, 1001u, TrackedStats.TIMES_CLEARED_FORGE));
        Check(oldStats.flags.Contains(GungeonFlags.ACHIEVEMENT_GUNGAME_COMPLETE) && GameManager.Instance.platformInterface.achievements.Count == 1,
            "own-old-gungame-flag-does-not-suppress-new-original-achievement-call");
        foreach (bool blessed in new[] { false, true })
        {
            EtgMultiplayerPlugin offline = new EtgMultiplayerPlugin(); GameStatsManager offlineStats = new GameStatsManager();
            offline.Activate(offlineStats); offline.Started(false); GameManager.Instance.PrimaryPlayer.CharacterUsesRandomGuns = blessed;
            new FakeFloor { stat = TrackedStats.TIMES_CLEARED_FORGE }.Clear(offlineStats);
            Check(offlineStats.session.GetStatValue(TrackedStats.TIMES_CLEARED_FORGE) == 1f && offline.sent.Count == 0
                && GameManager.Instance.platformInterface.achievements.Count == (blessed ? 1 : 0),
                "offline-forge-keeps-original-personal-gungame-path-" + blessed);
        }
        EtgMultiplayerPlugin nonordinaryHost = new EtgMultiplayerPlugin(); GameStatsManager nonordinaryStats = new GameStatsManager();
        nonordinaryHost.Activate(nonordinaryStats); GameManager.Instance.PrimaryPlayer.CharacterUsesRandomGuns = true;
        new FakeFloor { stat = TrackedStats.TIMES_CLEARED_FORGE, ordinary = false }.Clear(nonordinaryStats);
        Check(nonordinaryHost.sent.Count == 0 && nonordinaryStats.session.increments == 0
            && GameManager.Instance.platformInterface.achievements.Count == 0,
            "nonordinary-forge-model-keeps-original-no-stat-and-no-gungame");
        Console.WriteLine("ENEMY_KILL_PROGRESS checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
