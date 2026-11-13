using System;
using System.Collections.Generic;
using System.Text;
using EtgMultiplayer;

namespace UnityEngine
{
    public static class Time
    {
        public static float unscaledTime;
    }
}

public class AIActor
{
    public string EnemyGuid;
}

public class MonsterHuntQuest
{
    public readonly List<string> targets = new List<string>();
    public int NumberKillsRequired;
    public bool ContainsEnemy(string enemyGuid)
    {
        return targets.Contains(enemyGuid);
    }
}

public class MonsterHuntProgress
{
    public MonsterHuntQuest ActiveQuest;
    public int CurrentActiveMonsterHuntProgress;
    public int completions;
    public void ForceIncrementKillCount()
    {
        if (ActiveQuest != null && CurrentActiveMonsterHuntProgress < ActiveQuest.NumberKillsRequired)
        {
            CurrentActiveMonsterHuntProgress++;
            if (CurrentActiveMonsterHuntProgress >= ActiveQuest.NumberKillsRequired) completions++;
        }
    }
}

public class GameStatsManager
{
    public static GameStatsManager Instance;
    public MonsterHuntProgress huntProgress = new MonsterHuntProgress();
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
        private uint localOriginBinding;
        private uint currentEnvelopeBinding;
        private int hostFloorCounter = 1;
        private PeerHandle manualPeer = new PeerHandle(0);
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        public readonly List<byte[]> sent = new List<byte[]>();
        public readonly List<PeerHandle> destinations = new List<PeerHandle>();
        private bool PeerSendable(PeerHandle target) { return peers[target].connected; }
        private void SendWorldPacket(byte[] packet, PeerHandle target)
        {
            sent.Add(packet);
            destinations.Add(target);
        }
        public void Activate(GameStatsManager manager)
        {
            Instance = this;
            GameStatsManager.Instance = manager;
        }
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
        public void Receive(byte[] packet) { HandleHuntProgress(packet); }
        public void Ack(byte[] packet, int handle, uint binding)
        {
            currentEnvelopeBinding = binding;
            HandleHuntProgressAck(packet, peers[new PeerHandle(handle)]);
        }
        public void Tick() { TickHuntProgress(); }
        public void Floor(int floor) { hostFloorCounter = floor; }
        public void Epoch(uint epoch) { sessionEpoch = epoch; }
        public void Wire(Guid wire) { wireSessionId = wire; }
        public int Pending() { return pendingHuntProgress.Count; }
        public int Applied() { return appliedHuntProgress.Count; }
        public void ClearSent() { sent.Clear(); destinations.Clear(); }
        public static bool Valid(byte[] packet)
        {
            return packet != null && packet.Length >= 8 && BitConverter.ToUInt32(packet, 0) == Magic
                && (packet[4] == MsgHuntProgress || packet[4] == MsgHuntProgressAck)
                && HuntProgressPacketValid(packet);
        }
        public static byte[] Event(uint eventId, uint binding, string guid)
        {
            byte[] packet = new byte[48];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            packet[4] = MsgHuntProgress;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(eventId), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(binding), 0, packet, 12, 4);
            Encoding.ASCII.GetBytes(guid, 0, 32, packet, 16);
            return packet;
        }
        public static byte[] AckPacket(uint eventId)
        {
            byte[] packet = new byte[12];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            packet[4] = MsgHuntProgressAck;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(eventId), 0, packet, 8, 4);
            return packet;
        }
    }
}

internal static class HuntProgressTests
{
    private const string targetGuid = "01972dee89fc4404a5c408d50007dad5";
    private const string otherGuid = "ffdc8680bdaa487f8f31995539f74265";
    private static int checks;
    private static int failures;
    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }
    private static GameStatsManager Task(string guid, int count, int required)
    {
        GameStatsManager manager = new GameStatsManager();
        manager.huntProgress.ActiveQuest = new MonsterHuntQuest { NumberKillsRequired = required };
        manager.huntProgress.ActiveQuest.targets.Add(guid);
        manager.huntProgress.CurrentActiveMonsterHuntProgress = count;
        return manager;
    }
    public static int Main()
    {
        UnityEngine.Time.unscaledTime = 0f;
        EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
        GameStatsManager hostTask = Task(otherGuid, 0, 3);
        host.Activate(hostTask);
        host.AddPeer(1, 1, 101u, 0f, true);
        host.AddPeer(2, 2, 102u, 0f, true);
        host.AddPeer(3, 0, 103u, 0f, true);
        host.AddPeer(4, 3, 104u, 8f, true);
        host.AddPeer(5, 3, 105u, 0f, false);
        EtgMultiplayerPlugin.HuntProgressPostfix(new AIActor { EnemyGuid = string.Empty });
        Check(host.sent.Count == 0 && host.Pending() == 0,
            "actual-statue-empty-guid-does-not-enter-ordinary-hunt-wire");
        EtgMultiplayerPlugin.HuntProgressPostfix(new AIActor { EnemyGuid = targetGuid });
        Check(host.sent.Count == 2 && host.destinations[0].id == 1 && host.destinations[1].id == 2,
            "event-audience-excludes-unassigned-timeout-disconnected");
        Check(hostTask.huntProgress.CurrentActiveMonsterHuntProgress == 0 && host.Pending() == 1,
            "host-different-task-still-broadcasts-without-second-write");
        byte[] first = host.sent[0];
        Check(EtgMultiplayerPlugin.Valid(first) && first.Length == 48
            && BitConverter.ToUInt32(first, 8) == 1u && BitConverter.ToUInt32(first, 12) == 101u
            && Encoding.ASCII.GetString(first, 16, 32) == targetGuid,
            "source-packet-carries-exact-guid-event-and-recipient-binding");

        EtgMultiplayerPlugin client = new EtgMultiplayerPlugin();
        GameStatsManager clientTask = Task(targetGuid, 1, 2);
        client.Client(101u); client.Activate(clientTask); client.Receive(first);
        Check(clientTask.huntProgress.CurrentActiveMonsterHuntProgress == 2 && clientTask.huntProgress.completions == 1,
            "client-own-task-increments-and-completes-at-original-limit");
        Check(client.sent.Count == 1 && EtgMultiplayerPlugin.Valid(client.sent[0]) && client.sent[0].Length == 12,
            "consumed-event-emits-valid-ack");
        client.Receive(first);
        Check(clientTask.huntProgress.CurrentActiveMonsterHuntProgress == 2 && clientTask.huntProgress.completions == 1
            && client.sent.Count == 2, "duplicate-event-only-reacknowledges");
        client.Floor(2); client.Receive(first);
        Check(client.Applied() == 1 && clientTask.huntProgress.completions == 1,
            "same-run-floor-change-keeps-event-dedup");
        client.Client(777u); client.ClearSent(); client.Receive(first);
        Check(client.sent.Count == 0 && clientTask.huntProgress.completions == 1,
            "late-or-rebound-client-cannot-consume-old-recipient-event");

        EtgMultiplayerPlugin nonmatch = new EtgMultiplayerPlugin();
        GameStatsManager differentTask = Task(otherGuid, 0, 4);
        nonmatch.Client(101u); nonmatch.Activate(differentTask); nonmatch.Receive(first);
        Check(differentTask.huntProgress.CurrentActiveMonsterHuntProgress == 0 && nonmatch.Applied() == 1,
            "nonmatching-task-consumes-without-progress");
        differentTask.huntProgress.ActiveQuest.targets.Add(targetGuid); nonmatch.Receive(first);
        Check(differentTask.huntProgress.CurrentActiveMonsterHuntProgress == 0,
            "task-change-does-not-earn-retransmitted-history");
        differentTask.huntProgress.ActiveQuest = null;
        nonmatch.Receive(EtgMultiplayerPlugin.Event(2u, 101u, targetGuid));
        Check(nonmatch.Applied() == 2 && differentTask.huntProgress.CurrentActiveMonsterHuntProgress == 0,
            "no-active-task-is-a-valid-no-award");

        client.Client(101u); client.Activate(clientTask);
        client.Receive(EtgMultiplayerPlugin.Event(2u, 101u, targetGuid));
        Check(clientTask.huntProgress.CurrentActiveMonsterHuntProgress == 2 && clientTask.huntProgress.completions == 1,
            "already-full-task-remains-at-original-cap");
        clientTask.huntProgress.CurrentActiveMonsterHuntProgress = 0;
        client.Epoch(12u); client.Receive(first);
        Check(client.Applied() == 1 && clientTask.huntProgress.CurrentActiveMonsterHuntProgress == 1,
            "new-epoch-resets-delivery-not-personal-task");
        clientTask.huntProgress.CurrentActiveMonsterHuntProgress = 0;
        client.Wire(new Guid("02000000000000000000000000000000")); client.Receive(first);
        Check(client.Applied() == 1 && clientTask.huntProgress.CurrentActiveMonsterHuntProgress == 1,
            "new-wire-session-resets-delivery-namespace");

        host.Activate(hostTask); host.ClearSent();
        host.AddPeer(6, 3, 106u, 0f, true);
        UnityEngine.Time.unscaledTime = 0.2f; host.Tick();
        Check(host.sent.Count == 0, "retry-keeps-original-cadence");
        UnityEngine.Time.unscaledTime = 0.36f; host.Tick();
        Check(host.sent.Count == 2 && host.destinations[0].id == 1 && host.destinations[1].id == 2,
            "retry-uses-event-time-audience-not-late-joiners");
        Check(object.ReferenceEquals(first, host.sent[0]), "retry-reuses-same-event-packet");
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 1, 999u);
        host.ClearSent(); UnityEngine.Time.unscaledTime = 0.8f; host.Tick();
        Check(host.sent.Count == 2, "wrong-envelope-binding-does-not-retire-recipient");
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 1, 101u);
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 1, 101u);
        host.ClearSent(); UnityEngine.Time.unscaledTime = 1.2f; host.Tick();
        Check(host.sent.Count == 1 && host.destinations[0].id == 2,
            "ack-removes-only-own-recipient-and-duplicate-is-idempotent");
        host.Ack(EtgMultiplayerPlugin.AckPacket(1u), 2, 102u);
        Check(host.Pending() == 0, "all-recipient-acks-retire-event");

        hostTask.huntProgress.CurrentActiveMonsterHuntProgress = 3;
        hostTask.huntProgress.ActiveQuest.targets.Add(targetGuid);
        host.ClearSent(); EtgMultiplayerPlugin.HuntProgressPostfix(new AIActor { EnemyGuid = targetGuid });
        Check(host.sent.Count == 3 && hostTask.huntProgress.CurrentActiveMonsterHuntProgress == 3,
            "host-full-task-does-not-filter-world-qualification");
        host.Rebind(1, 201u); host.RemovePeer(2); host.ClearSent();
        UnityEngine.Time.unscaledTime = 1.6f; host.Tick();
        Check(host.sent.Count == 1 && host.destinations[0].id == 6,
            "rebound-and-departed-connections-lose-old-audience");
        host.Ack(EtgMultiplayerPlugin.AckPacket(2u), 6, 106u);
        Check(host.Pending() == 0, "remaining-current-recipient-ack-closes-event");

        host.ClearSent(); host.Floor(3);
        EtgMultiplayerPlugin.HuntProgressPostfix(new AIActor { EnemyGuid = targetGuid });
        EtgMultiplayerPlugin.HuntProgressPostfix(new AIActor { EnemyGuid = targetGuid });
        Check(BitConverter.ToUInt32(host.sent[0], 8) == 3u && BitConverter.ToUInt32(host.sent[2], 8) == 4u,
            "same-guid-distinct-qualifications-keep-distinct-events");
        host.Epoch(12u); host.Tick();
        Check(host.Pending() == 0, "new-run-clears-old-delivery-audience");
        host.ClearSent(); EtgMultiplayerPlugin.HuntProgressPostfix(new AIActor { EnemyGuid = targetGuid });
        Check(BitConverter.ToUInt32(host.sent[0], 8) == 1u, "new-run-source-event-sequence-starts-fresh");
        host.ClearSent(); host.Started(false); EtgMultiplayerPlugin.HuntProgressPostfix(new AIActor { EnemyGuid = targetGuid });
        Check(host.sent.Count == 0, "outside-network-run-preserves-native-only-path");
        client.Activate(clientTask); client.ClearSent();
        EtgMultiplayerPlugin.HuntProgressPostfix(new AIActor { EnemyGuid = targetGuid });
        Check(client.sent.Count == 0, "client-replica-never-produces-authority-event");

        byte[] valid = EtgMultiplayerPlugin.Event(9u, 101u, targetGuid);
        bool allTruncatedRejected = true;
        for (int length = 0; length < valid.Length; length++)
        {
            byte[] truncated = new byte[length]; Array.Copy(valid, truncated, length);
            allTruncatedRejected &= !EtgMultiplayerPlugin.Valid(truncated);
        }
        Check(allTruncatedRejected, "all-truncated-event-lengths-rejected-at-boundary");
        byte[] extra = new byte[49]; Array.Copy(valid, extra, valid.Length);
        Check(!EtgMultiplayerPlugin.Valid(extra), "trailing-event-bytes-rejected");
        byte[] bad = (byte[])valid.Clone(); bad[7] = 151;
        Check(!EtgMultiplayerPlugin.Valid(bad), "old-revision-event-rejected");
        bad = (byte[])valid.Clone(); bad[5] = 1;
        Check(!EtgMultiplayerPlugin.Valid(bad), "invalid-header-slot-rejected");
        bad = (byte[])valid.Clone(); Array.Clear(bad, 8, 4);
        Check(!EtgMultiplayerPlugin.Valid(bad), "zero-event-id-rejected");
        bad = (byte[])valid.Clone(); Array.Clear(bad, 12, 4);
        Check(!EtgMultiplayerPlugin.Valid(bad), "zero-recipient-binding-rejected");
        bad = (byte[])valid.Clone(); bad[16] = (byte)'g';
        Check(!EtgMultiplayerPlugin.Valid(bad), "non-guid-target-bytes-rejected");
        Check(EtgMultiplayerPlugin.Valid(valid) && EtgMultiplayerPlugin.Valid(EtgMultiplayerPlugin.AckPacket(9u)),
            "valid-event-and-ack-accepted");
        Check(WireProtocol.ScopeOf(0xE5) == WireProtocol.ScopeRun && WireProtocol.ScopeOf(0xE6) == WireProtocol.ScopeRun,
            "event-and-ack-are-run-scoped");
        Check(WireProtocol.Revision == 255, "hunt-candidate-wire-byte-is-255");
        TransportOpcodePolicy policy;
        Check(EtgMultiplayerTransportPolicy.TryGet(0xE5, out policy) && policy.Channel == ChannelId.Event
            && policy.Delivery == DeliveryKind.ReliableNoNagle, "event-policy-is-reliable-no-nagle");
        Check(EtgMultiplayerTransportPolicy.TryGet(0xE6, out policy) && policy.Channel == ChannelId.Event
            && policy.Delivery == DeliveryKind.ReliableNoNagle, "ack-policy-is-reliable-no-nagle");
        Console.WriteLine("HUNT_PROGRESS checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
