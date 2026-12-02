using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
namespace UnityEngine { public static class Time { public static float realtimeSinceStartup, unscaledTime; } }
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal enum TransportKind { Udp, Steam, Hybrid }
        internal enum PeerTransportOrigin { Unknown, Lan, Steam }
        private sealed class HybridTransport
        {
            internal PeerTransportOrigin GetPeerOrigin(PeerHandle peer) { return PeerTransportOrigin.Steam; }
        }
        private HybridTransport hybridHostTransport;
        internal sealed class Clock
        {
            internal double seconds;
            internal long ElapsedTicks { get { return (long)(seconds * Stopwatch.Frequency); } }
            internal TimeSpan Elapsed { get { return TimeSpan.FromTicks((long)(seconds * TimeSpan.TicksPerSecond)); } }
        }
        internal class FixtureTransport : ITransport, IReceiveBacklogProbe
        {
            internal readonly Queue<ReceivedPacket> incoming = new Queue<ReceivedPacket>();
            public bool HasPendingReceive { get { return incoming.Count != 0; } }
            internal TransportState State = TransportState.Connected;
            internal ReceiveResult result = ReceiveResult.Packet;
            internal int calls, rejectRemaining;
            internal int MaxDatagramBytes = WireProtocol.DatagramBudget;
            internal Action onReceive;
            TransportState ITransport.State { get { return State; } }
            int ITransport.MaxDatagramBytes { get { return MaxDatagramBytes; } }
            ReceiveResult ITransport.Receive(out ReceivedPacket packet) { return Receive(out packet); }
            public SendResult TrySend(PeerHandle peer, TransportSendPolicy policy, byte[] buffer, int offset, int count)
            { throw new NotSupportedException(); }
            public void Close(PeerHandle peer, DisconnectReason reason) { }
            public void Dispose() { }
            internal virtual ReceiveResult Receive(out ReceivedPacket packet)
            {
                calls++;
                if (onReceive != null) onReceive();
                packet = null;
                if (rejectRemaining-- > 0) return ReceiveResult.Rejected;
                if (result != ReceiveResult.Packet) return result;
                if (incoming.Count == 0) return ReceiveResult.Empty;
                packet = incoming.Dequeue();
                return ReceiveResult.Packet;
            }
        }
        internal sealed class SteamSocketsTransport : FixtureTransport
        {
            internal long ReceiveMessagesReceived;
            internal int StagedCount, StagingCapacity = 32, batchLimit, maxBatchLimit;
            internal int queuedOwnershipChecks;
            internal Func<ReceivedPacket, bool> queuedOwnership;
            internal bool IsCurrentReceivedPacket(ReceivedPacket packet)
            {
                queuedOwnershipChecks++;
                return queuedOwnership == null || queuedOwnership(packet);
            }
            internal void SetReceiveBatchLimit(int limit) { batchLimit = limit; maxBatchLimit = Math.Max(maxBatchLimit, limit); }
            internal override ReceiveResult Receive(out ReceivedPacket packet)
            {
                if (StagedCount == 0 && incoming.Count != 0)
                {
                    StagedCount = Math.Min(batchLimit, incoming.Count);
                    ReceiveMessagesReceived += StagedCount;
                }
                ReceiveResult value = base.Receive(out packet);
                if (StagedCount > 0 && value != ReceiveResult.Empty) StagedCount--;
                return value;
            }
        }
        internal sealed class UdpTransport { internal int PendingBytes; internal long DeferredDrains; }
        internal sealed class Peer { }
        private bool TransportReady = true;
        private readonly Clock profileClock = new Clock();
        private FixtureTransport activeTransport = new FixtureTransport();
        private SteamSocketsTransport steamSocketsTransport;
        private UdpTransport udpTransport;
        private TransportKind activeTransportKind;
        private object steamLobby = new object();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private long deferredQueueBytes, deferredDrainedPackets, deferredDrainedBytes;
        private long pumpUnattributed, steamUnexpectedPeers, pumpHardStop, receiveFatal, receiveRejected;
        private long packetsIn, goopChunkReadFromSocket, snapReadFromSocket, pumpOverflow, pumpOverflowBytes;
        private long goopChunkBacklogDrops, goopBaselineBacklogDrops, goopOpBacklogDrops, pumpDeferred, goopChunkPumpDeferred;
        private long goopChunkHandedToPacket, receivePhys, receiveStaged, receiveStagedFrames, pumpFramesWithLeftover;
        private long pumpLeftoverPeak, pumpLeftoverEpochPeak, goopChunkPumpLeftover, perfSlowReceiveFrames;
        private double pendingDatagramQueueDelay, perfWorstHandlerMs;
        private byte perfWorstHandlerType;
        private readonly List<string> slowHandlerSamples = new List<string>();
        private float slowPacketLogAt;
        private readonly List<byte[]> handled = new List<byte[]>();
        private readonly List<PeerHandle> handledFrom = new List<PeerHandle>();
        private readonly List<double> delays = new List<double>();
        private Action<byte[]> duringHandle;
        private Action<double> duringProfile;
        private Action<PeerHandle, byte[], int, int> duringAuthorization;
        private bool authorized = true, profileEnabled = true;
        private int authorizedBytes, profiledBytes, physicalBytes;
        private int dropped, profileItems;
        private double nativeCost, deferredCost;
        private static PeerHandle Address(int port) { return new PeerHandle { id = port, endpoint = new IPEndPoint(IPAddress.Loopback, port) }; }
        private string SteamIdOfPeer(PeerHandle peer) { return authorized ? "123" : ""; }
        private bool SteamPacketAuthorized(string sender, byte[] bytes) { return authorized; }
        private bool SteamPeerPacketAuthorized(PeerHandle peer, byte[] bytes, int offset, int count)
        {
            if (duringAuthorization != null) duringAuthorization(peer, bytes, offset, count);
            authorizedBytes += count;
            return authorized;
        }
        private static double ProfileSeconds(long ticks) { return (double)ticks / Stopwatch.Frequency; }
        private static byte InnerMessageType(byte[] bytes) { return InnerTypeOf(bytes); }
        private void LogBoth(string value) { }
        private void ProfileKernelPendingBytes(long bytes) { }
        private void PerfReceiveBytes(int bytes) { physicalBytes += bytes; }
        private void ProfileDeferred() { }
        private void PerfReceive(double ms) { }
        private void PerfFrameItem(double ms) { profileItems++; }
        private void ProfileDatagram(byte[] bytes, int offset, int count, long start, long received) { profiledBytes += count; if (duringProfile != null) duringProfile(received); }
        private void NoteUntoleratedDrop(Peer peer, byte type, string reason) { dropped++; }
        private void HandlePacket(byte[] data, int offset, int count, PeerHandle from)
        {
            byte[] bytes = new byte[count];
            Buffer.BlockCopy(data, offset, bytes, 0, count);
            handled.Add(bytes); handledFrom.Add(from); delays.Add(pendingDatagramQueueDelay);
            profileClock.seconds += bytes[7] == 1 ? deferredCost : nativeCost;
            if (duringHandle != null) duringHandle(bytes);
        }
        private static byte[] Packet(byte type, int id, bool old)
        {
            byte[] bytes = new byte[16]; bytes[4] = type; bytes[6] = (byte)id; bytes[7] = old ? (byte)1 : (byte)0;
            return bytes;
        }
        private void Backlog(int count, byte type)
        {
            for (int i = 0; i < count; i++) Park(Packet(type, i, true), Address(12345), 0);
        }
        private void Park(byte[] bytes, PeerHandle peer, long ticks)
        {
            Park(new ReceivedPacket { buffer = bytes, peer = peer, count = bytes.Length }, ticks);
        }
        private void Park(ReceivedPacket packet, long ticks)
        {
            deferredDatagrams.Enqueue(new DeferredDatagram(packet, ticks));
            deferredQueueBytes += packet.count;
        }
        private void Fresh(int count, byte type)
        {
            for (int i = 0; i < count; i++) activeTransport.incoming.Enqueue(new ReceivedPacket {
                buffer = Packet(type, i, false), peer = Address(12346), receivedAt = 0, count = 16 });
        }
        private void Steam()
        {
            steamSocketsTransport = new SteamSocketsTransport(); activeTransport = steamSocketsTransport;
            activeTransportKind = TransportKind.Steam;
        }
        private static int failures, checks;
        private static void Check(bool value) { if (!value) throw new Exception("assertion failed"); }
        private static void Case(string name, Action body)
        {
            checks++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + " " + error.GetType().Name + ": " + error.Message); }
        }
        public static int Main()
        {
            byte[] critical = { 0x0D, 0x02, 0x0B, 0x0C, 0x10, 0x4E, 0xBF, 0xC0 };
            foreach (byte opcode in critical)
            {
                byte type = opcode;
                Case("fresh-critical-not-starved-" + type.ToString("X2"), delegate {
                    var p = new EtgMultiplayerPlugin(); p.Backlog(1000, 0x22); p.deferredCost = .004;
                    p.Fresh(1, type); p.PumpReceive();
                    Check(p.handled.Exists(b => b[4] == type && b[7] == 0)); Check(p.deferredDrainedPackets <= 1);
                });
                Case("critical-still-dispatched-past-soft-" + type.ToString("X2"), delegate {
                    var p = new EtgMultiplayerPlugin(); p.Backlog(10, 0x22); p.deferredCost = .0021;
                    p.Fresh(2, type); p.PumpReceive();
                    Check(p.handled.FindAll(b => b[7] == 0).Count == 2);
                });
            }
            Case("audio-delivery-and-ack-bypass-soft-budget", delegate {
                var p = new EtgMultiplayerPlugin(); p.Backlog(10, 0x22); p.deferredCost = .0021;
                p.Fresh(1, 0xBF); p.Fresh(1, 0xC0); p.PumpReceive();
                Check(p.handled.Exists(b => b[4] == 0xBF));
                Check(p.handled.Exists(b => b[4] == 0xC0));
                Check(p.pumpDeferred == 0 && p.pumpOverflow == 0 && p.dropped == 0);
            });
            Case("audio-window-acks-before-retry-with-unrelated-backlog", delegate {
                var receiver = new EtgMultiplayerPlugin();
                var ackReceiver = new EtgMultiplayerPlugin();
                receiver.Backlog(1000, 0x22); ackReceiver.Backlog(1000, 0x22);
                receiver.deferredCost = ackReceiver.deferredCost = .00035;
                var sender = new AuthoredAudioDeliverySender(2077UL, WireProtocol.Revision);
                var inbox = new AuthoredAudioDeliveryInbox();
                byte[] packet, acknowledgement; ulong sequence;
                Check(sender.TryBorrowSend(-1f, out sequence, out packet));
                sender.Sent(sequence, -1f, true);
                Check(inbox.Receive(packet, WireProtocol.Revision, out acknowledgement));
                Check(sender.Acknowledge(2077UL, 0UL));
                for (int index = 0; index < AuthoredAudioDeliverySender.Capacity; index++)
                {
                    packet = AuthoredAudioDeliveryWire.Encode(new AuthoredAudioDeliveryWire.Frame {
                        Kind = AuthoredAudioDeliveryWire.Event, Stream = 2077UL, Sequence = sender.NextSequence,
                        CaptureSequence = (ulong)index + 1, OwnerLease = 1, EmitterLease = 1, OwnerId = 1,
                        Site = 1, Guid = "fixture-enemy", Name = "Play_fixture" }, WireProtocol.Revision);
                    Check(sender.EnqueueOwned(packet));
                }
                receiver.duringHandle = delegate(byte[] incoming) {
                    if (incoming[4] != AuthoredAudioDeliveryWire.Message) return;
                    byte[] ack;
                    Check(inbox.Receive(incoming, WireProtocol.Revision, out ack));
                    ackReceiver.activeTransport.incoming.Enqueue(new ReceivedPacket { buffer = ack, peer = Address(12346), count = ack.Length });
                };
                ackReceiver.duringHandle = delegate(byte[] incoming) {
                    if (incoming[4] != AuthoredAudioDeliveryWire.AckMessage) return;
                    AuthoredAudioDeliveryWire.Frame frame;
                    Check(AuthoredAudioDeliveryWire.TryRead(incoming, WireProtocol.Revision, out frame));
                    Check(sender.Acknowledge(frame.Stream, frame.Sequence));
                };
                int sends = 0;
                for (int tick = 0; tick < 90; tick++)
                {
                    float now = tick / 60f;
                    for (int budget = 0; budget < 8 && sender.TryBorrowSend(now, out sequence, out packet); budget++)
                    {
                        sends++;
                        sender.Sent(sequence, now, true);
                        receiver.activeTransport.incoming.Enqueue(new ReceivedPacket { buffer = packet, peer = Address(12346), count = packet.Length });
                    }
                    receiver.PumpReceive(); ackReceiver.PumpReceive();
                }
                Check(sends == 64 && sender.Count == 0 && inbox.Count == 64);
                Check(receiver.deferredDatagrams.Count > 0 && ackReceiver.deferredDatagrams.Count > 0);
                Check(receiver.pumpDeferred == 0 && ackReceiver.pumpDeferred == 0);
                Check(receiver.pumpOverflow == 0 && ackReceiver.pumpOverflow == 0 && receiver.dropped == 0 && ackReceiver.dropped == 0);
                Console.WriteLine("AUDIO_PUMP_BACKLOG unique=64 sends=" + sends + " pending=" + sender.Count
                    + " inbox=" + inbox.Count + " playbackTicks=0 deferredAudio=0 untoleratedDrops=0");
            });
            Case("retired-floor-sync-does-not-claim-control-priority", delegate {
                TransportOpcodePolicy policy;
                Check(!EtgMultiplayerTransportPolicy.TryGet(0x05, out policy));
                Check(!IsBudgetExemptDatagram(Packet(0x05, 0, false), 0, 16));
            });
            Case("native-expensive-cannot-starve-old-across-frames", delegate {
                var p = new EtgMultiplayerPlugin(); p.Backlog(10, 0x22); p.Fresh(10, 0x10);
                p.nativeCost = .004; p.deferredCost = .004;
                p.PumpReceive(); p.PumpReceive();
                Check(p.handled.Count == 2 && p.handled[0][7] == 0 && p.handled[1][7] == 1);
            });
            Case("slow-final-packet-only-counts-confirmed-backlog", delegate {
                var last = new EtgMultiplayerPlugin(); last.nativeCost = .004; last.Fresh(1, 0x10); last.PumpReceive();
                Check(last.handled.Count == 1 && last.pumpHardStop == 0);
                var native = new EtgMultiplayerPlugin(); native.nativeCost = .004; native.Fresh(2, 0x10); native.PumpReceive();
                Check(native.handled.Count == 1 && native.pumpHardStop == 1);
                var deferred = new EtgMultiplayerPlugin(); deferred.nativeCost = .004; deferred.Backlog(1, 0x22); deferred.Fresh(1, 0x10); deferred.PumpReceive();
                Check(deferred.handled.Count == 1 && deferred.pumpHardStop == 1);
            });
            Case("old-expensive-cannot-starve-new-across-frames", delegate {
                var p = new EtgMultiplayerPlugin(); p.Backlog(10, 0x22); p.Fresh(10, 0x10);
                p.nativeCost = .004; p.deferredCost = .004;
                for (int i = 0; i < 6; i++) p.PumpReceive();
                Check(p.handled.FindAll(b => b[7] == 1).Count == 3 && p.handled.FindAll(b => b[7] == 0).Count == 3);
            });
            Case("ordinary-new-packet-keeps-backlog-fifo", delegate {
                var p = new EtgMultiplayerPlugin(); p.Backlog(3, 0x22); p.Fresh(3, 0x22); p.PumpReceive();
                Check(p.handled.Count == 6);
                for (int i = 0; i < 6; i++) Check(p.handled[i][7] == (i < 3 ? 1 : 0) && p.handled[i][6] == i % 3);
                Check(p.deferredQueueBytes == 0);
            });
            Case("invalid-native-attempts-share-total-budget", delegate {
                var p = new EtgMultiplayerPlugin(); p.Backlog(1000, 0x22); p.activeTransport.rejectRemaining = 1000;
                p.PumpReceive(); Check(p.activeTransport.calls > 0 && p.deferredDrainedPackets > 0);
                Check(p.activeTransport.calls + p.deferredDrainedPackets == MaxDatagramsPerFrame);
            });
            Case("unauthorized-deferred-cannot-starve-new-poll", delegate {
                var p = new EtgMultiplayerPlugin(); p.Steam(); p.authorized = false;
                p.Backlog(1000, 0x22); p.Fresh(1000, 0x10); p.PumpReceive();
                Check(p.activeTransport.calls > 0 && p.deferredDrainedPackets > 0 && p.handled.Count == 0);
                Check(p.activeTransport.calls + p.deferredDrainedPackets == MaxDatagramsPerFrame);
            });
            Case("empty-native-still-drains-old-this-frame", delegate {
                var p = new EtgMultiplayerPlugin(); p.Backlog(4, 0x22); p.PumpReceive();
                Check(p.handled.Count == 4 && p.activeTransport.calls == 1 && p.deferredQueueBytes == 0);
            });
            foreach (TransportState state in new[] { TransportState.Closed, TransportState.Failed })
            {
                TransportState target = state;
                Case("terminal-native-state-drains-old-" + target, delegate {
                    var p = new EtgMultiplayerPlugin(); p.activeTransport.State = target; p.Backlog(3, 0x22); p.PumpReceive();
                    Check(p.handled.Count == 3 && p.activeTransport.calls == 0);
                });
            }
            Case("fatal-native-stops-whole-pump", delegate {
                var p = new EtgMultiplayerPlugin(); p.activeTransport.result = ReceiveResult.Fatal;
                p.Fresh(10, 0x10); p.PumpReceive(); Check(p.receiveFatal == 1 && p.activeTransport.calls == 1);
            });
            Case("rejected-native-followed-by-valid", delegate {
                var p = new EtgMultiplayerPlugin(); p.activeTransport.rejectRemaining = 3; p.Fresh(1, 0x10);
                p.PumpReceive(); Check(p.receiveRejected == 3 && p.handled.Count == 1);
            });
            Case("native-only-200-attempt-cap", delegate {
                var p = new EtgMultiplayerPlugin(); p.Fresh(1000, 0x10); p.PumpReceive();
                Check(p.handled.Count == 200 && p.activeTransport.calls == 200 && p.packetsIn == 200);
            });
            Case("two-lanes-share-200-attempt-cap", delegate {
                var p = new EtgMultiplayerPlugin(); p.Backlog(1000, 0x22); p.Fresh(1000, 0x10); p.PumpReceive();
                Check(p.handled.Count == 200 && p.deferredDrainedPackets == 100 && p.activeTransport.calls == 100);
            });
            Case("native-batch-budget-and-staging-remain-bounded", delegate {
                var p = new EtgMultiplayerPlugin(); p.Steam(); p.Backlog(1000, 0x22); p.Fresh(1000, 0x10); p.PumpReceive();
                Check(p.steamSocketsTransport.ReceiveMessagesReceived <= 200 && p.steamSocketsTransport.maxBatchLimit <= 32);
                Check(p.receivePhys == p.steamSocketsTransport.ReceiveMessagesReceived && p.receiveStaged == 28);
                Check(p.packetsIn == 100 && p.deferredDrainedPackets == 100);
            });
            Case("old-received-time-survives-fair-dispatch", delegate {
                var p = new EtgMultiplayerPlugin(); p.profileClock.seconds = 50; p.Backlog(1, 0x22); p.Fresh(1, 0x10);
                p.PumpReceive(); Check(p.handled[0][7] == 0 && p.handled[1][7] == 1 && p.delays[1] >= 50);
            });
            Case("native-received-time-survives-deferral", delegate {
                var p = new EtgMultiplayerPlugin(); p.Steam(); p.profileClock.seconds = 50; p.Backlog(1, 0x22);
                p.Fresh(1, 0x22); p.PumpReceive(); Check(p.handled.Count == 2 && p.delays[1] >= 50);
            });
            Case("steam-authorization-rechecked-after-other-lane", delegate {
                var p = new EtgMultiplayerPlugin(); p.Steam(); p.Backlog(3, 0x22); p.Fresh(1, 0x10);
                p.duringHandle = delegate { p.authorized = false; }; p.PumpReceive();
                Check(p.handled.Count == 1 && p.handled[0][7] == 0 && p.steamUnexpectedPeers == 3);
            });
            Case("departed-peer-purge-keeps-survivor-fifo-and-bytes", delegate {
                var p = new EtgMultiplayerPlugin(); p.Backlog(5, 0x22);
                p.Park(Packet(0x22, 99, true), Address(9999), 0);
                p.DropDeferredPacketsFrom(Address(12345)); p.PumpReceive();
                Check(p.handled.Count == 1 && p.handled[0][6] == 99 && p.handledFrom[0].Equals(Address(9999)) && p.deferredQueueBytes == 0);
            });
            Case("queue-overflow-reports-loss-intolerant", delegate {
                var p = new EtgMultiplayerPlugin(); p.Fresh(1, 0x0E);
                p.activeTransport.onReceive = delegate { p.Backlog(DeferredQueueCapacity, 0x22); };
                p.PumpReceive(); Check(p.pumpOverflow == 1 && p.dropped == 1 && p.deferredDatagrams.Count == DeferredQueueCapacity);
            });
            Case("queue-overflow-loss-tolerant-does-not-escalate", delegate {
                var p = new EtgMultiplayerPlugin(); p.Fresh(1, 0x22);
                p.activeTransport.onReceive = delegate { p.Backlog(DeferredQueueCapacity, 0x22); };
                p.PumpReceive(); Check(p.pumpOverflow == 1 && p.dropped == 0);
            });
            Case("queue-byte-cap-remains-enforced", delegate {
                var p = new EtgMultiplayerPlugin();
                p.activeTransport.onReceive = delegate { p.Park(new byte[DeferredQueueByteCapacity], Address(12345), 0); };
                p.Fresh(1, 0x22); p.PumpReceive(); Check(p.pumpOverflow == 1 && p.deferredQueueBytes == DeferredQueueByteCapacity);
            });
            Case("null-transport-drains-old", delegate {
                var p = new EtgMultiplayerPlugin(); p.activeTransport = null; p.Backlog(3, 0x22);
                p.PumpReceive(); Check(p.handled.Count == 3);
            });
            Case("not-ready-does-no-work", delegate {
                var p = new EtgMultiplayerPlugin(); p.TransportReady = false; p.Backlog(3, 0x22); p.Fresh(3, 0x10);
                p.PumpReceive(); Check(p.handled.Count == 0 && p.activeTransport.calls == 0);
            });
            Case("unknown-opcode-not-promoted-to-control", delegate { Check(!IsBudgetExemptDatagram(Packet(0xFF, 0, false), 0, 16)); });
            Case("world-wrapped-control-uses-inner-policy", delegate {
                byte[] packet = new byte[WorldEnvelopeSize + 16]; packet[4] = MsgWorldEnvelope; packet[WorldEnvelopeSize + 4] = 0x0D;
                Check(IsBudgetExemptDatagram(packet, 0, packet.Length));
            });
            AdmissionCases();
            LeaseCases();
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }

        private static void LeaseCases()
        {
            Case("slice-tail-and-deferred-exact-byte-count", delegate {
                var plugin = new EtgMultiplayerPlugin(); plugin.Steam();
                var pool = new ReceivedPacketPool();
                ReceivedPacket packet = pool.Rent(53);
                packet.peer = new PeerHandle { id = 77 };
                packet.offset = 5;
                packet.count = 35;
                packet.buffer[packet.offset + 4] = MsgWorldEnvelope;
                packet.buffer[packet.offset + WorldEnvelopeSize + 4] = 0x0D;
                packet.buffer[packet.offset + 34] = 99;
                PeerHandle peer = packet.peer;
                byte[] original = packet.buffer;
                int sliceAuthorizations = 0;
                plugin.duringAuthorization = delegate(PeerHandle from, byte[] buffer, int offset, int count) {
                    if (!from.Equals(peer)) return;
                    Check(ReferenceEquals(buffer, original) && offset == 5 && count == 35);
                    sliceAuthorizations++;
                };
                plugin.activeTransport.incoming.Enqueue(packet);
                plugin.activeTransport.onReceive = delegate {
                    plugin.Park(Packet(0x22, 0, true), Address(12345), 0);
                };
                plugin.deferredCost = .004;
                plugin.PumpReceive();
                Check(plugin.deferredDatagrams.Count == 1 && plugin.deferredQueueBytes == 35
                    && plugin.packetsIn == 1 && plugin.physicalBytes == 35 && packet.Owner == pool);
                Check(sliceAuthorizations == 1 && plugin.profiledBytes == 16);
                ReceivedPacket second = pool.Rent(33);
                Check(second != packet && second.buffer != packet.buffer);
                second.Release();
                plugin.activeTransport.onReceive = null;
                plugin.PumpReceive();
                Check(plugin.handled.Count == 2 && plugin.handled[1].Length == 35 && plugin.handled[1][34] == 99
                    && sliceAuthorizations == 2 && plugin.authorizedBytes == 86 && plugin.profiledBytes == 51
                    && plugin.deferredDrainedBytes == 51 && plugin.deferredQueueBytes == 0 && packet.Owner == null);
            });
            Case("drop-and-teardown-return-only-owned-leases", delegate {
                var plugin = new EtgMultiplayerPlugin();
                var first = new ReceivedPacketPool(); var second = new ReceivedPacketPool();
                ReceivedPacket old = first.Rent(70), live = second.Rent(72);
                old.peer = Address(99); live.peer = Address(100);
                plugin.Park(old, 1); plugin.Park(live, 2);
                plugin.DropDeferredPacketsFrom(old.peer);
                Check(old.Owner == null && live.Owner == second && plugin.deferredQueueBytes == 72
                    && plugin.deferredDatagrams.Peek().Packet == live && plugin.deferredDatagrams.Peek().ReceivedTicks == 2);
                ReceivedPacket again = first.Rent(80);
                Check(ReferenceEquals(again, old));
                again.Release();
                plugin.TransportReady = false;
                plugin.PumpReceive();
                Check(live.Owner == null && plugin.deferredQueueBytes == 0 && plugin.deferredDatagrams.Count == 0);
            });
            Case("closed-origin-and-rejected-slice-return", delegate {
                var plugin = new EtgMultiplayerPlugin();
                var pool = new ReceivedPacketPool();
                ReceivedPacket stale = pool.Rent(31);
                stale.peer = Address(12345);
                plugin.Park(stale, 0);
                pool.Close();
                var activePool = new ReceivedPacketPool();
                ReceivedPacket bad = activePool.Rent(62);
                bad.offset = 3;
                bad.peer = Address(12346);
                plugin.activeTransport.incoming.Enqueue(bad);
                plugin.PumpReceive();
                Check(stale.Owner == null && bad.Owner == null && plugin.handled.Count == 0
                    && plugin.deferredQueueBytes == 0 && plugin.receiveRejected == 1);
            });
            Case("authorization-and-handler-exception-release", delegate {
                var plugin = new EtgMultiplayerPlugin(); plugin.Steam(); plugin.authorized = false;
                var pool = new ReceivedPacketPool();
                var packet = pool.Rent(65);
                packet.peer = new PeerHandle { id = 77 };
                plugin.activeTransport.incoming.Enqueue(packet);
                plugin.PumpReceive();
                Check(packet.Owner == null && plugin.handled.Count == 0 && plugin.steamUnexpectedPeers == 1);
                packet = pool.Rent(65);
                packet.peer = new PeerHandle { id = 77 };
                plugin.authorized = true;
                plugin.activeTransport.incoming.Enqueue(packet);
                plugin.duringHandle = delegate { throw new InvalidOperationException("handler fixture"); };
                bool failed = false;
                try { plugin.PumpReceive(); }
                catch (InvalidOperationException error) { failed = error.Message == "handler fixture"; }
                Check(failed && packet.Owner == null);
            });
            Case("deferred-sockets-ownership-loss-releases-lease-without-delivery", delegate {
                var plugin = new EtgMultiplayerPlugin(); plugin.Steam();
                var pool = new ReceivedPacketPool();
                var stale = pool.Rent(96);
                stale.peer = new PeerHandle { id = 77 };
                stale.connectionToken = 5;
                var fresh = pool.Rent(96);
                fresh.peer = new PeerHandle { id = 78 };
                fresh.connectionToken = 6;
                fresh.buffer[4] = 0x0D;
                plugin.Park(stale, 0);
                plugin.activeTransport.incoming.Enqueue(fresh);
                plugin.steamSocketsTransport.queuedOwnership = delegate { return false; };
                plugin.PumpReceive();
                Check(plugin.handled.Count == 1 && plugin.handledFrom[0].id == 78
                    && plugin.steamSocketsTransport.queuedOwnershipChecks == 1 && plugin.deferredQueueBytes == 0
                    && stale.Owner == null && fresh.Owner == null);
            });
#if QUEUE_AUDIT
            Case("actual-adapter-deferred-rejects-vanished-owner-and-returns-leases", delegate {
                var fake = new SteamSocketsTests.FakeBridge();
                double now = 0;
                using (var adapter = new global::EtgMultiplayer.SteamSocketsTransport(fake.Exports,
                    SteamSocketsTests.FakeBridge.Token, delegate { return now; }))
                {
                    PeerHandle peer;
                    string error;
                    Check(adapter.BeginConnect(76561198000000001UL, 17, 1, 1, out peer, out error));
                    var connection = fake.LastConnection();
                    fake.MakeConnected(connection);
                    adapter.PumpEvents();
                    for (int index = 0; index < 3; index++)
                        fake.PushMessage(fake.LastPollGroup(), connection.Handle, Packet(0x22, index, true), 0, 0);
                    ReceivedPacket first, second;
                    Check(adapter.Receive(out first) == ReceiveResult.Packet);
                    Check(adapter.Receive(out second) == ReceiveResult.Packet);
                    var plugin = new EtgMultiplayerPlugin(); plugin.Steam();
                    plugin.steamSocketsTransport.queuedOwnership = adapter.IsCurrentReceivedPacket;
                    plugin.Park(first, 0);
                    plugin.Park(second, 0);
                    Check(adapter.StagedCount == 1 && plugin.deferredQueueBytes == first.count + second.count);
                    fake.VanishConnection(connection.Handle);
                    now = 0.02;
                    int queries = fake.GetConnectionInfoCalls;
                    adapter.PumpEvents();
                    Check(fake.GetConnectionInfoCalls == queries && adapter.IsPeerConnected(peer));
                    plugin.PumpReceive();
                    Check(fake.GetConnectionInfoCalls == queries + 1 && plugin.handled.Count == 0
                        && plugin.steamSocketsTransport.queuedOwnershipChecks == 2 && adapter.StagedCount == 0
                        && plugin.deferredQueueBytes == 0 && first.Owner == null && second.Owner == null);
                }
            });
#endif
        }

        private static void AdmissionCases()
        {
            foreach (byte opcode in new byte[] { 0x0E, 0x22, 0x0D })
            {
                byte type = opcode;
                Case("full-count-reserves-before-read-" + type.ToString("X2"), delegate {
                    var p = new EtgMultiplayerPlugin(); p.Backlog(DeferredQueueCapacity, 0x22);
                    p.deferredCost = .004; p.Fresh(1, type); p.PumpReceive();
                    Check(p.activeTransport.calls == 0 && p.activeTransport.incoming.Count == 1);
                    Check(p.deferredDrainedPackets == 1 && p.pumpOverflow == 0 && p.dropped == 0);
                    p.deferredCost = 0;
                    for (int i = 0; i < 8; i++) p.PumpReceive();
                    Check(p.handled.Count == DeferredQueueCapacity + 1 && p.deferredQueueBytes == 0);
                    Check(p.packetsIn == 1 && p.pumpOverflow == 0 && p.dropped == 0);
                });
            }
            Case("full-count-steam-does-not-consume-native-batch", delegate {
                var p = new EtgMultiplayerPlugin(); p.Steam(); p.Backlog(DeferredQueueCapacity, 0x22);
                p.deferredCost = .004; p.Fresh(100, 0x0E); p.PumpReceive();
                Check(p.steamSocketsTransport.calls == 0 && p.receivePhys == 0
                    && p.steamSocketsTransport.ReceiveMessagesReceived == 0 && p.receiveStaged == 0);
                Check(p.activeTransport.incoming.Count == 100 && p.deferredDrainedPackets == 1);
            });
            foreach (int maximum in new[] { 1200, 65535 })
            {
                int bound = maximum;
                Case("reserve-whole-adapter-maximum-" + bound, delegate {
                    var p = new EtgMultiplayerPlugin(); p.activeTransport.MaxDatagramBytes = bound;
                    byte[] old = new byte[(int)DeferredQueueByteCapacity - bound + 1];
                    old[4] = 0x22; old[7] = 1; p.Park(old, Address(12345), 0); p.deferredCost = .004;
                    p.Fresh(1, 0x0E); p.PumpReceive();
                    Check(p.activeTransport.calls == 0 && p.handled.Count == 1 && p.deferredQueueBytes == 0);
                    p.PumpReceive(); Check(p.packetsIn == 1 && p.handled.Count == 2 && p.pumpOverflow == 0);
                });
                Case("exact-byte-reservation-allows-read-" + bound, delegate {
                    var p = new EtgMultiplayerPlugin(); p.activeTransport.MaxDatagramBytes = bound;
                    byte[] old = new byte[(int)DeferredQueueByteCapacity - bound];
                    old[4] = 0x22; old[7] = 1; p.Park(old, Address(12345), 0); p.deferredCost = .004;
                    p.Fresh(1, 0x0E); p.PumpReceive();
                    Check(p.activeTransport.calls == 1 && p.packetsIn == 1 && p.pumpOverflow == 0);
                    Check(p.deferredDatagrams.Count == 1 && p.deferredQueueBytes == 16);
                });
            }
            foreach (int maximum in new[] { 0, -1, int.MaxValue })
            {
                int bound = maximum;
                Case("invalid-adapter-maximum-cannot-read-" + bound, delegate {
                    var p = new EtgMultiplayerPlugin(); p.activeTransport.MaxDatagramBytes = bound;
                    p.Backlog(2, 0x22); p.Fresh(1, 0x0E); p.PumpReceive();
                    Check(p.handled.Count == 2 && p.activeTransport.calls == 0 && p.activeTransport.incoming.Count == 1);
                    p.activeTransport.MaxDatagramBytes = WireProtocol.DatagramBudget; p.PumpReceive();
                    Check(p.handled.Count == 3 && p.packetsIn == 1);
                });
            }
            Case("pressure-work-shares-200-attempt-budget", delegate {
                var p = new EtgMultiplayerPlugin(); p.Backlog(DeferredQueueCapacity, 0x22); p.Fresh(1000, 0x0E);
                p.PumpReceive(); Check(p.activeTransport.calls + p.deferredDrainedPackets == MaxDatagramsPerFrame);
                Check(p.pumpOverflow == 0 && p.dropped == 0 && p.deferredDatagrams.Count <= DeferredQueueCapacity);
            });
            Case("pressure-does-not-renew-arrival-time", delegate {
                var p = new EtgMultiplayerPlugin(); p.profileClock.seconds = 60;
                p.Backlog(DeferredQueueCapacity, 0x22); p.deferredCost = .004; p.Fresh(1, 0x0D);
                p.PumpReceive(); Check(p.activeTransport.calls == 0 && p.delays.Count == 1 && p.delays[0] >= 60);
                p.PumpReceive(); Check(p.handled.Count >= 2 && p.handled[1][7] == 0
                    && p.handled[1][4] == 0x0D && p.pumpOverflow == 0);
            });
        }
    }
}
