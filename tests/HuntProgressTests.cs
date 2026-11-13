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
    public int QuestFlag;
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
    public int statueCalls;
    public void ForceIncrementKillCount()
    {
        if (ActiveQuest != null && CurrentActiveMonsterHuntProgress < ActiveQuest.NumberKillsRequired)
        {
            CurrentActiveMonsterHuntProgress++;
            if (CurrentActiveMonsterHuntProgress >= ActiveQuest.NumberKillsRequired) completions++;
        }
    }
    public void ProcessStatuesKill()
    {
        statueCalls++;
        if (ActiveQuest != null && ActiveQuest.QuestFlag == 35114
            && CurrentActiveMonsterHuntProgress < ActiveQuest.NumberKillsRequired)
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
        public static byte[] StatueEvent(uint eventId, uint binding)
        {
            byte[] packet = new byte[16];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            packet[4] = MsgHuntProgress;
            packet[6] = 1;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(eventId), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(binding), 0, packet, 12, 4);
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

        UnityEngine.Time.unscaledTime = 10f;
        EtgMultiplayerPlugin statueHost = new EtgMultiplayerPlugin();
        GameStatsManager statueHostTask = Task(otherGuid, 0, 3);
        statueHost.Activate(statueHostTask);
        statueHost.AddPeer(1, 1, 301u, 0f, true);
        statueHost.AddPeer(2, 2, 302u, 0f, true);
        statueHost.AddPeer(3, 0, 303u, 0f, true);
        statueHost.AddPeer(4, 3, 304u, 8f, true);
        statueHost.AddPeer(5, 3, 305u, 0f, false);
        for (int statueIndex = 0; statueIndex < 4; statueIndex++)
            EtgMultiplayerPlugin.HuntProgressPostfix(new AIActor { EnemyGuid = string.Empty });
        Check(statueHost.sent.Count == 0 && statueHost.Pending() == 0,
            "four-native-empty-statue-actors-do-not-produce-group-or-ordinary-events");
        EtgMultiplayerPlugin.StatueHuntProgressPostfix();
        Check(statueHost.sent.Count == 2 && statueHost.destinations[0].id == 1 && statueHost.destinations[1].id == 2,
            "group-source-keeps-event-time-eligible-audience");
        byte[] statueFirst = statueHost.sent[0];
        Check(EtgMultiplayerPlugin.Valid(statueFirst) && statueFirst.Length == 16 && statueFirst[6] == 1
            && BitConverter.ToUInt32(statueFirst, 8) == 1u && BitConverter.ToUInt32(statueFirst, 12) == 301u,
            "group-source-packet-has-kind-event-binding-without-guid");
        Check(statueHostTask.huntProgress.CurrentActiveMonsterHuntProgress == 0
            && statueHostTask.huntProgress.statueCalls == 0 && statueHost.Pending() == 1,
            "group-source-broadcasts-with-different-host-task-without-rewriting-host");
        statueHost.ClearSent();
        EtgMultiplayerPlugin.HuntProgressPostfix(new AIActor { EnemyGuid = targetGuid });
        Check(statueHost.sent.Count == 2 && statueHost.sent[0].Length == 48 && statueHost.sent[0][6] == 0
            && BitConverter.ToUInt32(statueHost.sent[0], 8) == 2u,
            "ordinary-and-group-sources-share-one-event-sequence");
        statueHost.Ack(EtgMultiplayerPlugin.AckPacket(2u), 1, 301u);
        statueHost.Ack(EtgMultiplayerPlugin.AckPacket(2u), 2, 302u);
        Check(statueHost.Pending() == 1, "ordinary-ack-does-not-retire-distinct-group-event");

        EtgMultiplayerPlugin statueClient = new EtgMultiplayerPlugin();
        GameStatsManager statueTask = Task(otherGuid, 0, 3);
        statueTask.huntProgress.ActiveQuest.QuestFlag = 35114;
        statueTask.huntProgress.ActiveQuest.targets.Clear();
        statueClient.Client(301u); statueClient.Activate(statueTask); statueClient.Receive(statueFirst);
        Check(statueTask.huntProgress.CurrentActiveMonsterHuntProgress == 1 && statueTask.huntProgress.statueCalls == 1
            && statueTask.huntProgress.completions == 0, "qualified-group-calls-own-native-statue-method-once");
        Check(statueClient.sent.Count == 1 && EtgMultiplayerPlugin.Valid(statueClient.sent[0])
            && statueClient.sent[0].Length == 12 && statueClient.sent[0][6] == 0
            && BitConverter.ToUInt32(statueClient.sent[0], 8) == 1u,
            "group-consumption-normalizes-copied-header-to-valid-kind-zero-ack");
        statueClient.Receive(statueFirst);
        Check(statueTask.huntProgress.CurrentActiveMonsterHuntProgress == 1 && statueTask.huntProgress.statueCalls == 1
            && statueClient.sent.Count == 2, "group-retransmission-only-reacknowledges");
        statueClient.Floor(2); statueClient.Receive(statueFirst);
        Check(statueClient.Applied() == 1 && statueTask.huntProgress.statueCalls == 1,
            "group-dedup-survives-same-run-floor-change");
        statueClient.Receive(EtgMultiplayerPlugin.Event(2u, 301u, targetGuid));
        Check(statueTask.huntProgress.CurrentActiveMonsterHuntProgress == 1 && statueTask.huntProgress.statueCalls == 1
            && statueClient.Applied() == 2, "ordinary-event-does-not-increment-empty-guid-statue-task");
        statueClient.Receive(EtgMultiplayerPlugin.StatueEvent(3u, 301u));
        Check(statueTask.huntProgress.CurrentActiveMonsterHuntProgress == 2 && statueTask.huntProgress.completions == 0,
            "second-distinct-group-is-not-premature-completion");
        statueClient.Receive(EtgMultiplayerPlugin.StatueEvent(4u, 301u));
        Check(statueTask.huntProgress.CurrentActiveMonsterHuntProgress == 3 && statueTask.huntProgress.completions == 1,
            "third-distinct-group-completes-at-original-three-group-limit");
        statueClient.Receive(EtgMultiplayerPlugin.StatueEvent(5u, 301u));
        Check(statueTask.huntProgress.CurrentActiveMonsterHuntProgress == 3 && statueTask.huntProgress.completions == 1
            && statueTask.huntProgress.statueCalls == 4, "full-statue-task-keeps-original-cap-and-completion");

        EtgMultiplayerPlugin differentStatueClient = new EtgMultiplayerPlugin();
        GameStatsManager nonStatueTask = Task(targetGuid, 0, 3);
        differentStatueClient.Client(301u); differentStatueClient.Activate(nonStatueTask);
        differentStatueClient.Receive(statueFirst);
        Check(nonStatueTask.huntProgress.CurrentActiveMonsterHuntProgress == 0 && nonStatueTask.huntProgress.statueCalls == 1
            && differentStatueClient.Applied() == 1, "different-own-task-consumes-group-without-award");
        nonStatueTask.huntProgress.ActiveQuest.QuestFlag = 35114;
        differentStatueClient.Receive(statueFirst);
        Check(nonStatueTask.huntProgress.CurrentActiveMonsterHuntProgress == 0 && nonStatueTask.huntProgress.statueCalls == 1,
            "switching-to-statue-task-does-not-earn-retransmitted-history");
        nonStatueTask.huntProgress.ActiveQuest = null;
        differentStatueClient.Receive(EtgMultiplayerPlugin.StatueEvent(2u, 301u));
        Check(nonStatueTask.huntProgress.CurrentActiveMonsterHuntProgress == 0 && nonStatueTask.huntProgress.statueCalls == 2
            && differentStatueClient.Applied() == 2, "no-active-task-still-consumes-group-once");
        differentStatueClient.Client(999u); differentStatueClient.ClearSent();
        differentStatueClient.Receive(EtgMultiplayerPlugin.StatueEvent(3u, 301u));
        Check(differentStatueClient.sent.Count == 0 && nonStatueTask.huntProgress.statueCalls == 2,
            "group-for-old-binding-is-not-consumed-by-rebound-client");

        statueHost.Activate(statueHostTask); statueHost.ClearSent();
        statueHost.AddPeer(6, 3, 306u, 0f, true);
        UnityEngine.Time.unscaledTime = 10.2f; statueHost.Tick();
        Check(statueHost.sent.Count == 0, "group-retry-respects-existing-cadence");
        UnityEngine.Time.unscaledTime = 10.36f; statueHost.Tick();
        Check(statueHost.sent.Count == 2 && statueHost.destinations[0].id == 1 && statueHost.destinations[1].id == 2
            && object.ReferenceEquals(statueFirst, statueHost.sent[0]), "group-retry-keeps-packet-and-excludes-late-joiner");
        statueHost.Ack(statueClient.sent[0], 1, 999u); statueHost.ClearSent();
        UnityEngine.Time.unscaledTime = 10.8f; statueHost.Tick();
        Check(statueHost.sent.Count == 2, "group-ack-wrong-envelope-binding-keeps-delivery");
        statueHost.Ack(statueClient.sent[0], 1, 301u); statueHost.Ack(statueClient.sent[0], 1, 301u);
        statueHost.ClearSent(); UnityEngine.Time.unscaledTime = 11.2f; statueHost.Tick();
        Check(statueHost.sent.Count == 1 && statueHost.destinations[0].id == 2,
            "group-ack-retires-only-own-recipient-and-duplicate-is-idempotent");
        statueHost.Ack(EtgMultiplayerPlugin.AckPacket(1u), 2, 302u);
        Check(statueHost.Pending() == 0, "all-group-acks-retire-group-event");
        statueHostTask.huntProgress.ActiveQuest = null; statueHost.ClearSent();
        EtgMultiplayerPlugin.StatueHuntProgressPostfix();
        Check(statueHost.sent.Count == 3 && statueHostTask.huntProgress.statueCalls == 0,
            "host-without-active-task-still-broadcasts-qualified-group");
        statueHost.Rebind(1, 401u); statueHost.RemovePeer(2); statueHost.ClearSent();
        UnityEngine.Time.unscaledTime = 11.6f; statueHost.Tick();
        Check(statueHost.sent.Count == 1 && statueHost.destinations[0].id == 6,
            "rebound-and-departed-group-audience-do-not-receive-history");
        statueHost.Ack(EtgMultiplayerPlugin.AckPacket(3u), 6, 306u);
        Check(statueHost.Pending() == 0, "remaining-group-audience-ack-retires-event");
        statueHostTask.huntProgress.ActiveQuest = new MonsterHuntQuest { QuestFlag = 35114, NumberKillsRequired = 3 };
        statueHostTask.huntProgress.CurrentActiveMonsterHuntProgress = 3;
        statueHost.ClearSent(); EtgMultiplayerPlugin.StatueHuntProgressPostfix();
        Check(statueHost.sent.Count == 2 && statueHostTask.huntProgress.CurrentActiveMonsterHuntProgress == 3
            && statueHostTask.huntProgress.statueCalls == 0, "host-full-statue-task-still-broadcasts-without-second-write");
        statueHost.Epoch(12u); statueHost.Tick();
        Check(statueHost.Pending() == 0, "new-run-clears-old-group-deliveries");
        statueHost.ClearSent(); EtgMultiplayerPlugin.StatueHuntProgressPostfix();
        Check(BitConverter.ToUInt32(statueHost.sent[0], 8) == 1u, "new-run-group-source-sequence-starts-fresh");
        statueHost.ClearSent(); statueHost.Started(false); EtgMultiplayerPlugin.StatueHuntProgressPostfix();
        Check(statueHost.sent.Count == 0, "non-network-statue-source-keeps-native-only-path");
        statueClient.Activate(statueTask); statueClient.ClearSent(); EtgMultiplayerPlugin.StatueHuntProgressPostfix();
        Check(statueClient.sent.Count == 0, "client-statue-method-does-not-republish-authority-event");
        statueTask.huntProgress.CurrentActiveMonsterHuntProgress = 0;
        statueClient.Epoch(12u); statueClient.Receive(statueFirst);
        Check(statueClient.Applied() == 1 && statueTask.huntProgress.CurrentActiveMonsterHuntProgress == 1,
            "new-epoch-resets-group-delivery-namespace-not-personal-task");
        statueTask.huntProgress.CurrentActiveMonsterHuntProgress = 0;
        statueClient.Wire(new Guid("03000000000000000000000000000000")); statueClient.Receive(statueFirst);
        Check(statueClient.Applied() == 1 && statueTask.huntProgress.CurrentActiveMonsterHuntProgress == 1,
            "new-wire-session-resets-group-delivery-namespace");

        byte[] groupValid = EtgMultiplayerPlugin.StatueEvent(9u, 301u);
        bool allGroupTruncatedRejected = true;
        for (int length = 0; length < groupValid.Length; length++)
        {
            byte[] truncated = new byte[length]; Array.Copy(groupValid, truncated, length);
            allGroupTruncatedRejected &= !EtgMultiplayerPlugin.Valid(truncated);
        }
        Check(allGroupTruncatedRejected, "all-truncated-group-lengths-rejected-at-boundary");
        byte[] groupExtra = new byte[17]; Array.Copy(groupValid, groupExtra, groupValid.Length);
        Check(!EtgMultiplayerPlugin.Valid(groupExtra), "trailing-group-bytes-rejected");
        bad = (byte[])groupValid.Clone(); bad[6] = 0;
        Check(!EtgMultiplayerPlugin.Valid(bad), "group-size-with-ordinary-kind-rejected");
        bad = (byte[])valid.Clone(); bad[6] = 1;
        Check(!EtgMultiplayerPlugin.Valid(bad), "ordinary-size-with-group-kind-rejected");
        bad = (byte[])groupValid.Clone(); bad[6] = 2;
        Check(!EtgMultiplayerPlugin.Valid(bad), "unknown-hunt-kind-rejected");
        bad = (byte[])groupValid.Clone(); bad[7] = 176;
        Check(!EtgMultiplayerPlugin.Valid(bad), "parent-revision-group-packet-rejected");
        bad = (byte[])groupValid.Clone(); Array.Clear(bad, 8, 4);
        Check(!EtgMultiplayerPlugin.Valid(bad), "zero-group-event-id-rejected");
        bad = (byte[])groupValid.Clone(); Array.Clear(bad, 12, 4);
        Check(!EtgMultiplayerPlugin.Valid(bad), "zero-group-recipient-binding-rejected");
        bad = EtgMultiplayerPlugin.AckPacket(9u); bad[6] = 1;
        Check(!EtgMultiplayerPlugin.Valid(bad), "group-kind-is-not-valid-on-twelve-byte-ack");
        Check(EtgMultiplayerPlugin.Valid(groupValid), "valid-group-packet-accepted-without-guid");
        Console.WriteLine("HUNT_PROGRESS checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
