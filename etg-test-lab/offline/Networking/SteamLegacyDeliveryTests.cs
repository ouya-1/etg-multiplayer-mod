using System;
using System.Collections.Generic;
using Steamworks;

// Only the external SDK / Unity seams are fake. The runner compiles the unchanged
// SteamP2PTransport class and ProbeSendPolicy method extracted from product source.
namespace UnityEngine
{
    public static class Time { public static float realtimeSinceStartup { get { return 0f; } } }
}

namespace Steamworks
{
    public struct CSteamID
    {
        public ulong m_SteamID;
        public CSteamID(ulong value) { m_SteamID = value; }
    }

    // ISteamNetworking EP2PSend: Reliable (2) has no Nagle buffering;
    // ReliableWithBuffering (3) permits MTU / ~200ms coalescing.
    public enum EP2PSend
    {
        k_EP2PSendUnreliable = 0,
        k_EP2PSendUnreliableNoDelay = 1,
        k_EP2PSendReliable = 2,
        k_EP2PSendReliableWithBuffering = 3,
    }

    public struct P2PSessionState_t
    {
        public byte m_bConnectionActive, m_bConnecting, m_bUsingRelay, m_eP2PSessionError;
        public int m_nBytesQueuedForSend, m_nPacketsQueuedForSend;
        public uint m_nRemoteIP;
        public ushort m_nRemotePort;
    }

    public static class SteamNetworking
    {
        public sealed class SendCall
        {
            public ulong Target;
            public byte[] Buffer, Payload;
            public uint Count;
            public EP2PSend SendType;
            public int Channel;
        }

        public static readonly List<SendCall> Sends = new List<SendCall>();
        public static bool AcceptSend = true;
        public static bool ThrowOnSend;
        public sealed class Incoming
        {
            public CSteamID Peer;
            public byte[] Payload;
        }
        public static readonly Queue<Incoming>[] Inbox = {
            new Queue<Incoming>(), new Queue<Incoming>(), new Queue<Incoming>(), new Queue<Incoming>()
        };
        public static readonly List<ulong> Closed = new List<ulong>();
        public static int AvailableCalls, ReadCalls;

        public static void Reset()
        {
            Sends.Clear();
            AcceptSend = true;
            ThrowOnSend = false;
            foreach (Queue<Incoming> channel in Inbox) channel.Clear();
            Closed.Clear();
            AvailableCalls = ReadCalls = 0;
        }

        public static bool SendP2PPacket(CSteamID target, byte[] payload, uint count,
            EP2PSend sendType, int channel)
        {
            SendCall call = new SendCall();
            call.Target = target.m_SteamID;
            call.Buffer = payload;
            call.Payload = new byte[count];
            Array.Copy(payload, call.Payload, (int)count);
            call.Count = count;
            call.SendType = sendType;
            call.Channel = channel;
            Sends.Add(call);
            if (ThrowOnSend) throw new InvalidOperationException("fake-sdk-send");
            return AcceptSend;
        }

        public static bool AcceptP2PSessionWithUser(CSteamID peer) { return true; }
        public static bool CloseP2PSessionWithUser(CSteamID peer) { Closed.Add(peer.m_SteamID); return true; }
        public static bool IsP2PPacketAvailable(out uint size, int channel)
        {
            AvailableCalls++;
            size = Inbox[channel].Count == 0 ? 0u : (uint)Inbox[channel].Peek().Payload.Length;
            return Inbox[channel].Count > 0;
        }
        public static bool ReadP2PPacket(byte[] buffer, uint size, out uint count, out CSteamID peer, int channel)
        {
            ReadCalls++;
            count = 0;
            peer = default(CSteamID);
            if (Inbox[channel].Count == 0 || Inbox[channel].Peek().Payload.Length > size) return false;
            Incoming incoming = Inbox[channel].Dequeue();
            count = (uint)incoming.Payload.Length;
            peer = incoming.Peer;
            Array.Copy(incoming.Payload, buffer, incoming.Payload.Length);
            return true;
        }
        public static bool GetP2PSessionState(CSteamID peer, out P2PSessionState_t state)
        { throw new NotSupportedException("native session readings are outside this test"); }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const ulong TestPeer = 76561198000000002UL;
        private static int passed, failed;

        private static void Check(bool condition, string name)
        {
            if (condition) passed++; else failed++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }

        private static TransportSendPolicy Policy(ChannelId channel, DeliveryKind delivery)
        {
            TransportSendPolicy policy = new TransportSendPolicy();
            policy.Channel = channel;
            policy.Delivery = delivery;
            return policy;
        }

        private static bool EqualBytes(byte[] actual, byte[] expected)
        {
            if (actual.Length != expected.Length) return false;
            for (int index = 0; index < actual.Length; index++)
                if (actual[index] != expected[index]) return false;
            return true;
        }

        private static void SendAndObserve(TransportSendPolicy policy, EP2PSend expectedType,
            byte[] buffer, int offset, int count, byte[] expectedPayload, string name)
        {
            SteamNetworking.Reset();
            using (SteamP2PTransport transport = new SteamP2PTransport())
            {
                PeerHandle peer = transport.HandleFor(new CSteamID(TestPeer));
                SendResult result = transport.TrySend(peer, policy, buffer, offset, count);
                SteamNetworking.SendCall call = SteamNetworking.Sends.Count == 1 ? SteamNetworking.Sends[0] : null;
                bool wholeBuffer = offset == 0 && count == buffer.Length;
                Check(result == SendResult.Sent && call != null && call.Target == TestPeer
                    && call.SendType == expectedType && call.Channel == (int)policy.Channel
                    && call.Count == count && EqualBytes(call.Payload, expectedPayload)
                    && object.ReferenceEquals(call.Buffer, buffer) == wholeBuffer
                    && transport.SendsAttempted == 1 && transport.SendsSent == 1
                    && transport.SendsFailed == 0 && transport.LastError == "",
                    name);
            }
        }

        private static void DeliveryMatrix()
        {
            ChannelId[] channels = { ChannelId.Control, ChannelId.State, ChannelId.Event, ChannelId.Bulk };
            DeliveryKind[] deliveries = { DeliveryKind.Unreliable, DeliveryKind.UnreliableNoDelay,
                DeliveryKind.Reliable, DeliveryKind.ReliableNoNagle };
            EP2PSend[] expected = { EP2PSend.k_EP2PSendUnreliable, EP2PSend.k_EP2PSendUnreliableNoDelay,
                EP2PSend.k_EP2PSendReliableWithBuffering, EP2PSend.k_EP2PSendReliable };
            byte[] payload = { 0x45, 0x54, 0x47, 0x4D, 0xDA, 0x00, 0xFF };
            foreach (bool probeMode in new bool[] { false, true })
            {
                SteamTransportPolicy.ReliableMode = probeMode;
                foreach (ChannelId channel in channels)
                    for (int index = 0; index < deliveries.Length; index++)
                        SendAndObserve(Policy(channel, deliveries[index]), expected[index], payload, 0,
                            payload.Length, payload, "delivery " + deliveries[index] + " channel=" + channel
                            + " probeMode=" + probeMode);
            }
            SteamTransportPolicy.ReliableMode = false;
        }

        private static void OpcodePolicies()
        {
            // Use actual table rows, including the one-shot events from #828, periodic
            // State/heartbeat, and Bulk Reliable. No copied opcode->delivery decisions.
            byte[] opcodes = { 0xDA, 0xE1, 0x01, 0x02, 0x0E };
            ChannelId[] channels = { ChannelId.Event, ChannelId.Event, ChannelId.State, ChannelId.Control, ChannelId.Bulk };
            DeliveryKind[] deliveries = { DeliveryKind.ReliableNoNagle, DeliveryKind.ReliableNoNagle,
                DeliveryKind.UnreliableNoDelay, DeliveryKind.UnreliableNoDelay, DeliveryKind.Reliable };
            EP2PSend[] sendTypes = { EP2PSend.k_EP2PSendReliable, EP2PSend.k_EP2PSendReliable,
                EP2PSend.k_EP2PSendUnreliableNoDelay, EP2PSend.k_EP2PSendUnreliableNoDelay,
                EP2PSend.k_EP2PSendReliableWithBuffering };
            for (int index = 0; index < opcodes.Length; index++)
            {
                byte opcode = opcodes[index];
                TransportOpcodePolicy row;
                bool found = EtgMultiplayerTransportPolicy.TryGet(opcode, out row);
                Check(found && row.Channel == channels[index] && row.Delivery == deliveries[index],
                    "table row 0x" + opcode.ToString("X2"));
                if (!found) continue;
                byte[] padded = { 0xEE, 0x45, 0x54, 0x47, 0x4D, opcode, 0x00, 0xFF, 0xEE };
                byte[] expectedPayload = { 0x45, 0x54, 0x47, 0x4D, opcode, 0x00, 0xFF };
                SendAndObserve(Policy(row.Channel, row.Delivery), sendTypes[index], padded, 1, 7,
                    expectedPayload, "table TrySend 0x" + opcode.ToString("X2") + " sliced payload");
            }
        }

        private static void ProbeAndDiagnostics()
        {
            foreach (bool reliable in new bool[] { false, true })
            {
                SteamTransportPolicy.ReliableMode = reliable;
                foreach (ChannelId channel in new ChannelId[] { ChannelId.Control, ChannelId.State, ChannelId.Event, ChannelId.Bulk })
                {
                    TransportSendPolicy policy = ProbeSendPolicy(channel);
                    Check(policy.Channel == channel && policy.Delivery == (reliable ? DeliveryKind.ReliableNoNagle
                        : DeliveryKind.UnreliableNoDelay), "probe request " + channel + " reliable=" + reliable);
                    byte[] payload = { 1, 2, 3 };
                    SendAndObserve(policy, reliable ? EP2PSend.k_EP2PSendReliable : EP2PSend.k_EP2PSendUnreliableNoDelay,
                        payload, 0, payload.Length, payload, "probe TrySend " + channel + " reliable=" + reliable);
                }
                using (SteamP2PTransport transport = new SteamP2PTransport())
                    Check(transport.Diagnostics().Contains(":mode=per-policy")
                        && !transport.Diagnostics().Contains(":mode=unreliable")
                        && !transport.Diagnostics().Contains(":mode=reliable"), "diagnostics per-policy probeMode=" + reliable);
            }
            SteamTransportPolicy.ReliableMode = false;
        }

        private static void RejectWithoutSdk(TransportSendPolicy policy, byte[] buffer, int offset, int count,
            bool knownPeer, SendResult expectedResult, string error, long invalid, long oversize, string name)
        {
            SteamNetworking.Reset();
            using (SteamP2PTransport transport = new SteamP2PTransport())
            {
                PeerHandle peer = knownPeer ? transport.HandleFor(new CSteamID(TestPeer)) : default(PeerHandle);
                SendResult result = transport.TrySend(peer, policy, buffer, offset, count);
                Check(result == expectedResult && SteamNetworking.Sends.Count == 0 && transport.LastError == error
                    && transport.SendsAttempted == 1 && transport.SendsSent == 0 && transport.SendsFailed == 0
                    && transport.SendsNotConnected == (knownPeer ? 0 : 1)
                    && transport.SendsInvalidPackets == invalid && transport.SendsRefusedOversize == oversize,
                    name);
            }
        }

        private static void ExistingBoundaries()
        {
            TransportSendPolicy policy = Policy(ChannelId.Event, DeliveryKind.ReliableNoNagle);
            byte[] bytes = { 1, 2, 3 };
            RejectWithoutSdk(policy, bytes, 0, 3, false, SendResult.NotConnected, "unknown-peer:0", 0, 0, "unknown peer");
            RejectWithoutSdk(policy, null, -1, 1201, false, SendResult.NotConnected, "unknown-peer:0", 0, 0, "peer checked before size/buffer");
            foreach (int channel in new int[] { -1, 4, 7 })
                RejectWithoutSdk(Policy((ChannelId)channel, DeliveryKind.ReliableNoNagle), bytes, 0, 3, true,
                    SendResult.InvalidPacket, "bad-channel", 1, 0, "invalid channel " + channel);
            RejectWithoutSdk(Policy((ChannelId)4, DeliveryKind.ReliableNoNagle), null, -1, 1201, true,
                SendResult.InvalidPacket, "bad-channel", 1, 0, "channel checked before size/buffer");
            RejectWithoutSdk(policy, new byte[1201], 0, 1201, true, SendResult.InvalidPacket,
                "oversize-datagram:1201", 0, 1, "oversize is refused, not truncated");
            RejectWithoutSdk(policy, bytes, 0, -1, true, SendResult.InvalidPacket,
                "bad-length:-1", 0, 1, "negative length keeps existing size counter");
            RejectWithoutSdk(policy, null, 0, 1, true, SendResult.InvalidPacket, "bad-buffer", 1, 0, "null buffer");
            RejectWithoutSdk(policy, bytes, -1, 1, true, SendResult.InvalidPacket, "bad-buffer", 1, 0, "negative offset");
            RejectWithoutSdk(policy, bytes, 2, 2, true, SendResult.InvalidPacket, "bad-buffer", 1, 0, "offset overrun");
            RejectWithoutSdk(policy, bytes, 0, 4, true, SendResult.InvalidPacket, "bad-buffer", 1, 0, "length overrun");
            RejectWithoutSdk(Policy(ChannelId.Event, (DeliveryKind)99), bytes, 0, 3, true,
                SendResult.InvalidPacket, "bad-delivery", 1, 0, "unknown delivery never silently downgrades");
            byte[] limit = new byte[1200];
            limit[0] = 0xA5; limit[1199] = 0x5A;
            SendAndObserve(policy, EP2PSend.k_EP2PSendReliable, limit, 0, limit.Length, limit, "exact size limit");
            SendAndObserve(policy, EP2PSend.k_EP2PSendReliable, new byte[0], 0, 0, new byte[0], "zero length keeps existing behavior");
            SteamNetworking.Reset();
            using (SteamP2PTransport transport = new SteamP2PTransport())
            {
                PeerHandle peer = transport.HandleFor(new CSteamID(TestPeer));
                transport.Close(peer, DisconnectReason.LocalClose);
                Check(transport.TrySend(peer, policy, bytes, 0, 3) == SendResult.NotConnected
                    && SteamNetworking.Sends.Count == 0 && transport.SendsNotConnected == 1,
                    "closed peer cannot send");
            }
        }

        private static void SdkFailures()
        {
            foreach (bool throws in new bool[] { false, true })
            {
                SteamNetworking.Reset();
                using (SteamP2PTransport transport = new SteamP2PTransport())
                {
                    PeerHandle peer = transport.HandleFor(new CSteamID(TestPeer));
                    TransportSendPolicy policy = Policy(ChannelId.Event, DeliveryKind.ReliableNoNagle);
                    byte[] payload = { 0xDA, 3, 4 };
                    SteamNetworking.AcceptSend = false;
                    SteamNetworking.ThrowOnSend = throws;
                    SendResult result = transport.TrySend(peer, policy, payload, 0, payload.Length);
                    Check(result == SendResult.Failed && SteamNetworking.Sends.Count == 1
                        && SteamNetworking.Sends[0].SendType == EP2PSend.k_EP2PSendReliable
                        && SteamNetworking.Sends[0].Channel == (int)ChannelId.Event
                        && SteamNetworking.Sends[0].Target == TestPeer
                        && EqualBytes(SteamNetworking.Sends[0].Payload, payload)
                        && transport.SendsAttempted == 1 && transport.SendsSent == 0 && transport.SendsFailed == 1
                        && transport.SendsNotConnected == 0 && transport.SendsInvalidPackets == 0
                        && transport.LastError == (throws ? "send-exception:fake-sdk-send" : "send-refused"),
                        "SDK failure returned without adapter retry throws=" + throws);
                    SteamNetworking.AcceptSend = true;
                    SteamNetworking.ThrowOnSend = false;
                    result = transport.TrySend(peer, Policy(ChannelId.State, DeliveryKind.UnreliableNoDelay), payload, 0, payload.Length);
                    Check(result == SendResult.Sent && SteamNetworking.Sends.Count == 2
                        && SteamNetworking.Sends[1].SendType == EP2PSend.k_EP2PSendUnreliableNoDelay
                        && SteamNetworking.Sends[1].Channel == (int)ChannelId.State
                        && transport.SendsAttempted == 2 && transport.SendsSent == 1 && transport.SendsFailed == 1
                        && transport.LastError == "", "next State request is independent of failed event throws=" + throws);
                }
            }
        }

        private sealed class SdkBufferingModel : IDisposable
        {
            private sealed class PendingDelivery
            {
                internal byte[] Packet;
                internal int DueMs;
            }

            internal const int LinkMs = 40;
            private readonly bool sockets;
            private readonly int bufferingMs;
            private readonly SteamP2PTransport legacy = new SteamP2PTransport();
            private readonly PeerHandle peer;
            private readonly List<PendingDelivery> pending = new List<PendingDelivery>();

            internal SdkBufferingModel(bool sockets, int bufferingMs)
            {
                this.sockets = sockets;
                this.bufferingMs = bufferingMs;
                peer = legacy.HandleFor(new CSteamID(TestPeer));
            }

            internal SendResult Send(byte[] packet, int nowMs)
            {
                TransportOpcodePolicy row;
                if (!EtgMultiplayerTransportPolicy.TryGet(packet[4], out row))
                    throw new InvalidOperationException("model packet has no product policy");
                bool buffered;
                byte[] payload;
                if (sockets)
                {
                    int flags = SteamSocketsSendFlags.For(row.Delivery);
                    buffered = (flags & SteamSocketsSendFlags.ReliableNoNagle) == SteamSocketsSendFlags.Reliable;
                    payload = (byte[])packet.Clone();
                }
                else
                {
                    SendResult result = legacy.TrySend(peer, Policy(row.Channel, row.Delivery), packet, 0, packet.Length);
                    if (result != SendResult.Sent) return result;
                    SteamNetworking.SendCall call = SteamNetworking.Sends[SteamNetworking.Sends.Count - 1];
                    buffered = call.SendType == EP2PSend.k_EP2PSendReliableWithBuffering;
                    payload = call.Payload;
                }
                pending.Add(new PendingDelivery { Packet = payload,
                    DueMs = nowMs + LinkMs + (buffered ? bufferingMs : 0) });
                return SendResult.Sent;
            }

            internal bool Receive(int nowMs, out byte[] packet)
            {
                for (int index = 0; index < pending.Count; index++)
                {
                    if (pending[index].DueMs > nowMs) continue;
                    packet = pending[index].Packet;
                    pending.RemoveAt(index);
                    return true;
                }
                packet = null;
                return false;
            }

            public void Dispose() { legacy.Dispose(); }
        }

        private static void AudioBufferingScenario(bool sockets, int bufferingMs)
        {
            SteamNetworking.Reset();
            string name = "model-" + (sockets ? "sockets" : "legacy") + "-buffer" + bufferingMs;
            byte revision = WireProtocol.Revision;
            AuthoredAudioDeliverySender sender = new AuthoredAudioDeliverySender(1, revision);
            AuthoredAudioDeliveryInbox inbox = new AuthoredAudioDeliveryInbox();
            byte[] kinds = { AuthoredAudioDeliveryWire.Event, AuthoredAudioDeliveryWire.Position,
                AuthoredAudioDeliveryWire.Switch, AuthoredAudioDeliveryWire.End };
            foreach (byte kind in kinds)
            {
                byte[] encoded = AuthoredAudioDeliveryWire.Encode(new AuthoredAudioDeliveryWire.Frame {
                    Kind = kind, Stream = sender.Stream, Sequence = sender.NextSequence,
                    CaptureSequence = sender.NextSequence, OwnerLease = 1, EmitterLease = 1,
                    Site = 1, OwnerId = 1, Guid = "audio-owner", Name = "Play_test_audio" }, revision);
                if (!sender.Enqueue(encoded)) throw new InvalidOperationException("real sender refused fixture frame");
            }
            int heartbeatMs = -1, openMs = -1, firstEventMs = -1, pendingBeforeAck = -1;
            List<byte> playedKinds = new List<byte>();
            List<ulong> playedSequences = new List<ulong>();
            using (SdkBufferingModel forward = new SdkBufferingModel(sockets, bufferingMs))
            using (SdkBufferingModel reverse = new SdkBufferingModel(sockets, bufferingMs))
            {
                byte[] heartbeat = new byte[8];
                BitConverter.GetBytes(WireProtocol.Magic).CopyTo(heartbeat, 0);
                heartbeat[4] = 0x02; heartbeat[7] = revision;
                for (int nowMs = 0; nowMs <= 1500; nowMs++)
                {
                    ulong sequence;
                    byte[] packet;
                    float now = nowMs / 1000f;
                    if (nowMs == 0) forward.Send(heartbeat, nowMs);
                    for (int budget = 0; budget < 8 && sender.TrySend(now, out sequence, out packet); budget++)
                        sender.Sent(sequence, now, forward.Send(packet, nowMs) == SendResult.Sent);
                    while (forward.Receive(nowMs, out packet))
                    {
                        if (packet[4] == 0x02) { heartbeatMs = nowMs; continue; }
                        AuthoredAudioDeliveryWire.Frame frame;
                        if (!AuthoredAudioDeliveryWire.TryRead(packet, revision, out frame))
                            throw new InvalidOperationException("real codec refused model delivery");
                        if (frame.Kind == AuthoredAudioDeliveryWire.Open && openMs < 0) openMs = nowMs;
                        if (frame.Kind == AuthoredAudioDeliveryWire.Event && firstEventMs < 0)
                        { firstEventMs = nowMs; pendingBeforeAck = sender.Count; }
                        byte[] ack;
                        if (inbox.Receive(packet, revision, out ack)) reverse.Send(ack, nowMs);
                    }
                    while (reverse.Receive(nowMs, out packet))
                    {
                        AuthoredAudioDeliveryWire.Frame ack;
                        if (!AuthoredAudioDeliveryWire.TryRead(packet, revision, out ack)
                            || ack.Kind != AuthoredAudioDeliveryWire.Ack)
                            throw new InvalidOperationException("real codec refused model ACK");
                        sender.Acknowledge(ack.Stream, ack.Sequence);
                    }
                    while (inbox.TryPeek(out packet))
                    {
                        AuthoredAudioDeliveryWire.Frame frame;
                        if (!AuthoredAudioDeliveryWire.TryRead(packet, revision, out frame)
                            || !inbox.Retire(frame.Stream, frame.Sequence))
                            throw new InvalidOperationException("real inbox refused ordered retirement");
                        playedKinds.Add(frame.Kind);
                        playedSequences.Add(frame.Sequence);
                    }
                }
            }
            Check(heartbeatMs == SdkBufferingModel.LinkMs, name + "-heartbeat-link-only");
            Check(openMs == SdkBufferingModel.LinkMs, name + "-open-no-optional-wait");
            Check(firstEventMs == SdkBufferingModel.LinkMs * 3 + 1, name + "-event-no-optional-wait");
            bool ordered = playedKinds.Count == kinds.Length;
            for (int index = 0; ordered && index < kinds.Length; index++)
                ordered = playedKinds[index] == kinds[index] && playedSequences[index] == (ulong)index + 1;
            Check(ordered, name + "-event-position-switch-end-order");
            Check(sender.Count == 0 && inbox.Count == 0 && inbox.RetiredCount == kinds.Length,
                name + "-real-ack-drains-sender");
            Check(pendingBeforeAck == kinds.Length, name + "-sent-is-not-ack");
            Console.WriteLine("STEAM_AUDIO_MODEL backend=" + (sockets ? "sockets-flags" : "legacy-adapter")
                + " linkMs=" + SdkBufferingModel.LinkMs + " optionalBufferMs=" + bufferingMs
                + " heartbeatMs=" + heartbeatMs + " openMs=" + openMs + " firstEventMs=" + firstEventMs
                + " orderedFrames=" + playedKinds.Count + " pending=" + sender.Count);
        }

        private static void AudioNaglePolicies()
        {
            TransportOpcodePolicy audio, ack;
            bool found = EtgMultiplayerTransportPolicy.TryGet(0xBF, out audio);
            Check(found && audio.Channel == ChannelId.Event && audio.Lane == TransportLane.Event
                && audio.Delivery == DeliveryKind.ReliableNoNagle, "audio-table-no-nagle");
            byte[] payload = { 0x45, 0x54, 0x47, 0x4D, 0xBF, 0, 0, WireProtocol.Revision };
            SendAndObserve(Policy(audio.Channel, audio.Delivery), EP2PSend.k_EP2PSendReliable,
                payload, 0, payload.Length, payload, "audio-legacy-no-buffering");
            Check(SteamSocketsSendFlags.For(audio.Delivery) == 9, "audio-sockets-reliable-no-nagle");
            Check(!EtgMultiplayerTransportPolicy.IsLossTolerant(0xBF)
                && !EtgMultiplayerTransportPolicy.IsLossTolerant(0xC0)
                && EtgMultiplayerTransportPolicy.TryGet(0xC0, out ack)
                && ack.Channel == ChannelId.Control && ack.Delivery == DeliveryKind.ReliableNoNagle,
                "audio-and-ack-remain-reliable");
            AudioBufferingScenario(false, 0);
            AudioBufferingScenario(false, 200);
            AudioBufferingScenario(true, 0);
            AudioBufferingScenario(true, 5);
        }

        public static int Main()
        {
            DeliveryMatrix();
            OpcodePolicies();
            ProbeAndDiagnostics();
            ExistingBoundaries();
            SdkFailures();
            Console.WriteLine("STEAM_LEGACY_DELIVERY_RESULT pass=" + passed + " fail=" + failed);
            int baselinePassed = passed, baselineFailed = failed;
            AudioNaglePolicies();
            Console.WriteLine("STEAM_AUDIO_NAGLE_RESULT pass=" + (passed - baselinePassed)
                + " fail=" + (failed - baselineFailed));
            Console.WriteLine("BOUNDARY fixed-link optional-delay model: heartbeat precedes isolated audio, no later forward flush; no MTU/loss/congestion simulation; real audio sender/inbox/ACK and Legacy adapter/Sockets flags; no Steam timing measurement or Wwise playback");
            Console.WriteLine("BOUNDARY exact product adapter / policy table to fake SDK; no Steam runtime, network delivery or timing acceptance");
            return failed == 0 ? 0 : 1;
        }
    }
}
