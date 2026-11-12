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

        public static void Reset()
        {
            Sends.Clear();
            AcceptSend = true;
            ThrowOnSend = false;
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
        public static bool CloseP2PSessionWithUser(CSteamID peer) { return true; }
        public static bool IsP2PPacketAvailable(out uint size, int channel)
        { throw new NotSupportedException("receive is outside this send test"); }
        public static bool ReadP2PPacket(byte[] buffer, uint size, out uint count, out CSteamID peer, int channel)
        { throw new NotSupportedException("receive is outside this send test"); }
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
                    && transport.SendsFailed == 0 && transport.LastError == ""
                    && transport.LastSendTarget == TestPeer + "/ch" + (int)policy.Channel + "/" + count + "B",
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
                        && transport.LastSendTarget == ""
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

        public static int Main()
        {
            DeliveryMatrix();
            OpcodePolicies();
            ProbeAndDiagnostics();
            ExistingBoundaries();
            SdkFailures();
            Console.WriteLine("STEAM_LEGACY_DELIVERY_RESULT pass=" + passed + " fail=" + failed);
            Console.WriteLine("BOUNDARY exact product adapter / policy table to fake SDK; no Steam runtime, network delivery or timing acceptance");
            return failed == 0 ? 0 : 1;
        }
    }
}
