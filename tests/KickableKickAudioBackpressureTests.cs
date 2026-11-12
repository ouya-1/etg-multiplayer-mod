using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// #859: AUDIO 整类、WORLD 包装/逐peer入口与 BroadcastPacket 均由 runner 从真源切片。
// Protocol 的 scope/constants/EnvelopeCodec 与完整 KickAudioWire 也来自真源。
// TrySendTo/SendTo 是 SDK 接受边界桩，不是 SteamSockets/native bridge。
// Unity/Wwise 最小桩复用 origin fixture 的声明；播放计数不证明实际音频。
namespace EtgMultiplayer
{
    // @@SENDRESULT@@
    public struct PeerHandle { public int id; public bool IsValid { get { return id > 0; } } }
    public static class GunSoulResetWire { public const byte Message = 0xA1, AckMessage = 0xA2; }
    public static class EtgMultiplayerTransportPolicy { public static bool IsLossTolerant(byte type) { return false; } }

    public partial class EtgMultiplayerPlugin
    {
        // @@AUDIO@@
        // @@WORLD@@
        private const byte ProtocolRevision = WireProtocol.Revision;
        private bool hosting = true, IsClient, sessionStarted = true;
        private uint sessionEpoch = 1;
        private Guid wireSessionId = new Guid("11111111-2222-3333-4444-555555555555");
        private int hostFloorCounter = 1, myFloor = 1;
        private const float PeerTimeout = 8f;
        private bool TransportReady = true, HasManualPeer;
        private PeerHandle manualPeer;
        private long worldPacketsDroppedNoSession, broadcastPeerSends, broadcastPeerSkips;
        // BroadcastPacket 的诊断依赖为桩；本fixture有效目标走真正SendTo边界，不测其它类型丢弃策略。
        private bool broadcastSkipLogged;
        private const byte MsgEnemySnap = 0x10;
        private byte InnerTypeOf(byte[] packet) { return packet[WireProtocol.EnvelopeSize + 4]; }
        private void NoteUntoleratedDrop(Peer peer, byte kind, string reason) { }
        private sealed class KickableBinding { public int id; }
        private sealed class Peer
        {
            public int assignedSlot;
            public float lastRx;
            public bool hasPos = true, sendable = true;
            public Vector3 netPos;
        }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private sealed class GunSoulPlan
        {
            public bool worldStarted = true;
            public GunSoulFrame frame = new GunSoulFrame { phase = 2 };
            public readonly List<byte[]> worldPackets = new List<byte[]>();
        }
        private sealed class GunSoulFrame { public byte phase; }
        private GunSoulPlan gunSoulReset;
        private readonly Dictionary<int, SendResult> outcomes = new Dictionary<int, SendResult>();
        private readonly Dictionary<int, EtgMultiplayerPlugin> clients = new Dictionary<int, EtgMultiplayerPlugin>();
        private sealed class Attempt
        {
            public int target;
            public SendResult result;
            public uint[] sequences;
            public ushort floor;
        }
        private readonly List<Attempt> attempts = new List<Attempt>();
        private long acceptedPackets;
        private void EnsureWireSession() { }
        private uint LocalOriginBinding() { return 1; }
        private bool PeerSendable(PeerHandle handle)
        {
            Peer peer;
            return peers.TryGetValue(handle, out peer) && peer.sendable;
        }
        private void LogBoth(string text) { }
        private SendResult SendTo(byte[] packet, PeerHandle target) { return TrySendTo(packet, target); }
        private SendResult TrySendTo(byte[] packet, PeerHandle target)
        {
            WireEnvelope envelope;
            string error;
            if (!EnvelopeCodec.TryRead(packet, packet.Length, out envelope, out error))
                throw new Exception("fixture rejected actual envelope: " + error);
            byte[] inner = new byte[envelope.InnerLength];
            Array.Copy(packet, envelope.InnerOffset, inner, 0, inner.Length);
            byte owner;
            KickableKickAudioWire.Record[] records;
            if (!KickableKickAudioWire.TryRead(inner, ProtocolRevision, out owner, out records))
                throw new Exception("fixture rejected actual kick audio wire");
            SendResult result;
            if (!outcomes.TryGetValue(target.id, out result)) result = SendResult.Sent;
            uint[] sequences = new uint[records.Length];
            for (int i = 0; i < records.Length; i++) sequences[i] = records[i].eventSeq;
            attempts.Add(new Attempt { target = target.id, result = result, sequences = sequences, floor = envelope.Floor });
            if (result == SendResult.Sent || result == SendResult.BufferConsumed)
            {
                acceptedPackets++;
                clients[target.id].HandleKickableKickAudio(inner);
            }
            return result;
        }
        private static int checks;
        private static readonly List<string> failures = new List<string>();
        private static void Check(bool condition, string label)
        {
            checks++;
            if (!condition) throw new Exception(label);
        }
        private long Metric(string name)
        {
            FieldInfo field = GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            return field == null ? 0 : Convert.ToInt64(field.GetValue(this));
        }
        private int PendingCount()
        {
            FieldInfo field = GetType().GetField("kickableKickAudioPending", BindingFlags.Instance | BindingFlags.NonPublic);
            object pending = field == null ? null : field.GetValue(this);
            return pending == null ? 0 : (int)pending.GetType().GetField("count").GetValue(pending);
        }
        private static EtgMultiplayerPlugin Host(int count)
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            for (int i = 1; i <= count; i++)
            {
                host.peers[new PeerHandle { id = i }] = new Peer { assignedSlot = i };
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { hosting = false, IsClient = true };
                client.remotePlayers[0] = new Peer { netPos = new Vector3(3, 4, 0) };
                host.clients[i] = client;
            }
            return host;
        }
        private void Capture(int count)
        {
            for (int i = 0; i < count; i++) CaptureKickableKickAudio(new KickableBinding { id = 41 }, 2);
        }
        private int AttemptsTo(int target)
        {
            int count = 0;
            foreach (Attempt attempt in attempts) if (attempt.target == target) count++;
            return count;
        }
        private uint LastSequence(int target)
        {
            uint last = 0;
            foreach (Attempt attempt in attempts)
                if (attempt.target == target) last = attempt.sequences[attempt.sequences.Length - 1];
            return last;
        }
        private static void PartialAndOrder()
        {
            EtgMultiplayerPlugin host = Host(3);
            host.outcomes[1] = SendResult.Sent;
            host.outcomes[2] = SendResult.WouldBlock;
            host.outcomes[3] = SendResult.BufferConsumed;
            host.Capture(2);
            host.TickKickableKickAudio();
            Check(host.clients[1].kickableKickAudioReplayed == 2 && host.clients[2].kickableKickAudioReplayed == 0
                && host.clients[3].kickableKickAudioReplayed == 2, "stable three peers expose accepted / WouldBlock / BufferConsumed");
            Check(host.PendingCount() == 2, "WouldBlock event retained after partial SDK acceptance");
            Check(host.kickableKickAudioSent == 4 && host.Metric("kickableKickAudioSendAttempts") == 6
                && host.acceptedPackets == 2, "metrics count events x accepted targets, not wrap success or attempts");
            host.Capture(1);
            host.TickKickableKickAudio();
            Check(host.AttemptsTo(1) == 1 && host.AttemptsTo(3) == 1 && host.LastSequence(2) == 2,
                "accepted peers never retry and newer batch waits behind refused sequence");
            host.outcomes[2] = SendResult.Sent;
            host.TickKickableKickAudio();
            Check(host.clients[2].kickableKickAudioReplayed == 2 && host.clients[2].kickableKickAudioDuplicate == 0
                && host.PendingCount() == 0 && host.AttemptsTo(1) == 1 && host.AttemptsTo(3) == 1,
                "recovery sends old batch only to unsent target");
            host.TickKickableKickAudio();
            for (int i = 1; i <= 3; i++)
                Check(host.LastSequence(i) == 3 && host.clients[i].kickableKickAudioReplayed == 3
                    && host.clients[i].kickableKickAudioDuplicate == 0, "new batch stays in receiver order peer " + i);
            Check(host.kickableKickAudioSent == 9 && host.Metric("kickableKickAudioSendAttempts") == 13,
                "accepted event-target count and attempt count diverge accurately");
            byte[] duplicate = KickableKickAudioWire.Build(0, new[] { new KickableKickAudioWire.Record {
                kickId = 41, eventSeq = 3, requesterSlot = 2 } }, 0, 1, ProtocolRevision);
            host.clients[2].HandleKickableKickAudio(duplicate);
            Check(host.clients[2].kickableKickAudioDuplicate == 1 && host.clients[2].kickableKickAudioReplayed == 3,
                "actual receiver high watermark still rejects a repeated sequence");
        }
        private static void Capacity()
        {
            EtgMultiplayerPlugin host = Host(3);
            host.outcomes[2] = SendResult.WouldBlock;
            host.Capture(32);
            host.TickKickableKickAudio();
            host.Capture(1);
            Check(host.PendingCount() + host.kickableKickAudioQueue.Count == 32 && host.kickableKickAudioQueueFull == 1,
                "pending and queue share original capacity32 oldest eviction");
            host.outcomes[2] = SendResult.BufferConsumed;
            host.TickKickableKickAudio();
            Attempt recovered = host.attempts[host.attempts.Count - 1];
            Check(recovered.target == 2 && recovered.sequences.Length == 31 && recovered.sequences[0] == 2
                && host.AttemptsTo(1) == 1 && host.AttemptsTo(3) == 1,
                "capacity retires oldest refused event, never replays accepted peers");
            host.TickKickableKickAudio();
            Check(host.LastSequence(2) == 33 && host.clients[2].kickableKickAudioReplayed == 32,
                "capacity recovery and next batch preserve remaining sequence order");
            EtgMultiplayerPlugin queued = Host(1);
            queued.Capture(33);
            Check(queued.kickableKickAudioQueue.Count == 32 && queued.kickableKickAudioQueueFull == 1,
                "uncaptured batch retains original queue capacity");
        }
        private static void ScopeAndConnectivity()
        {
            EtgMultiplayerPlugin host = Host(1);
            host.outcomes[1] = SendResult.WouldBlock;
            host.Capture(1); host.TickKickableKickAudio();
            host.Capture(1);
            host.sessionStarted = false; host.sessionEpoch = 0; host.wireSessionId = Guid.Empty;
            host.TickKickableKickAudio();
            Check(host.PendingCount() == 0 && host.kickableKickAudioQueue.Count == 0
                && host.kickableKickAudioSendNotConnected == 2, "End/reset clears pending and queue without sent");
            host.sessionStarted = true; host.sessionEpoch = 2; host.wireSessionId = Guid.NewGuid();
            host.outcomes[1] = SendResult.Sent; host.Capture(1); host.TickKickableKickAudio();
            Check(host.LastSequence(1) == 3 && host.kickableKickAudioSent == 1, "new session never sends retired old events");
            EtgMultiplayerPlugin floor = Host(1);
            floor.outcomes[1] = SendResult.WouldBlock; floor.Capture(1); floor.TickKickableKickAudio();
            floor.hostFloorCounter = 2; floor.outcomes[1] = SendResult.Sent;
            floor.Capture(1); floor.TickKickableKickAudio();
            Check(floor.attempts.Count == 2 && floor.attempts[1].floor == 2 && floor.LastSequence(1) == 2
                && floor.kickableKickAudioSendNotConnected == 1, "old floor pending is not rewrapped as current floor");
            EtgMultiplayerPlugin none = Host(0); none.Capture(1); none.TickKickableKickAudio();
            Check(none.kickableKickAudioSent == 0 && none.kickableKickAudioSendNotConnected == 1,
                "no recipients never counts sent");
            EtgMultiplayerPlugin disconnected = Host(1); disconnected.TransportReady = false;
            disconnected.Capture(1); disconnected.TickKickableKickAudio();
            Check(disconnected.attempts.Count == 0 && disconnected.kickableKickAudioSent == 0,
                "no transport gate makes no SDK attempt");
            EtgMultiplayerPlugin expired = Host(1); expired.outcomes[1] = SendResult.WouldBlock;
            expired.Capture(1); expired.TickKickableKickAudio(); expired.peers.Clear(); expired.TickKickableKickAudio();
            Check(expired.PendingCount() == 0 && expired.kickableKickAudioSendNotConnected == 1,
                "departed target retires instead of blocking future batches");
        }
        private static void GunSoul()
        {
            EtgMultiplayerPlugin host = Host(1); host.gunSoulReset = new GunSoulPlan();
            host.Capture(1); host.TickKickableKickAudio();
            Check(host.gunSoulReset.worldPackets.Count == 1 && host.attempts.Count == 0
                && host.kickableKickAudioSent == 0 && host.Metric("kickableKickAudioBuffered") == 1,
                "GunSoul retains original worldPackets handoff, buffered is not SDK accepted");
            // 原生 reset 协程/ready 状态是边界桩；仅按产品原 flush 调用原 WORLD 广播成员。
            host.gunSoulReset.frame.phase = 3;
            foreach (byte[] packet in host.gunSoulReset.worldPackets) host.BroadcastWorldPacket(packet);
            host.gunSoulReset.worldPackets.Clear();
            Check(host.clients[1].kickableKickAudioReplayed == 1, "original GunSoul flush consumes actual audio wire");
            EtgMultiplayerPlugin pending = Host(3); pending.outcomes[2] = SendResult.WouldBlock;
            pending.Capture(1); pending.TickKickableKickAudio(); pending.gunSoulReset = new GunSoulPlan();
            pending.Capture(1); pending.TickKickableKickAudio();
            Check(pending.attempts.Count == 3 && pending.gunSoulReset.worldPackets.Count == 0,
                "partial old batch and newer batch cannot bypass reset barrier");
            pending.gunSoulReset.frame.phase = 3; pending.outcomes[2] = SendResult.Sent;
            pending.TickKickableKickAudio(); pending.TickKickableKickAudio();
            for (int i = 1; i <= 3; i++) Check(pending.clients[i].kickableKickAudioReplayed == 2
                && pending.clients[i].kickableKickAudioDuplicate == 0, "GunSoul resumed pending order peer " + i);
        }
        private static void Case(string name, Action action)
        {
            try { action(); Console.WriteLine("PASS " + name); }
            catch (Exception error) { failures.Add(name + ": " + error.Message); Console.WriteLine("FAIL " + name + ": " + error.Message); }
        }
        public static int Main()
        {
            Case("partial-order-metrics", PartialAndOrder);
            Case("capacity", Capacity);
            Case("scope-connectivity", ScopeAndConnectivity);
            Case("GunSoul", GunSoul);
            Console.WriteLine("checks=" + checks + " failed=" + failures.Count + "; SDK/native/Wwise STUBBED");
            return failures.Count == 0 ? 0 : 1;
        }
    }
}
