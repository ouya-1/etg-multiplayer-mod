using System;
using System.Collections.Generic;
using System.Globalization;
using Steamworks;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void Incoming(ulong sender, int channel, byte value)
        {
            SteamNetworking.Inbox[channel].Enqueue(new SteamNetworking.Incoming {
                Peer = new CSteamID(sender), Payload = new byte[] { value }
            });
        }

        public static int RunReceiveReview()
        {
            SteamNetworking.Reset();
            int beforePassed = passed, beforeFailed = failed;
            using (SteamP2PTransport transport = new SteamP2PTransport())
            {
                transport.Listen();
                string firstText = TestPeer.ToString(CultureInfo.InvariantCulture);
                ulong secondId = TestPeer + 1;
                string secondText = secondId.ToString(CultureInfo.InvariantCulture);
                HashSet<string> allowed = new HashSet<string> { firstText, secondText };
                int authorizations = 0;
                string observed = null;
                transport.Authorize = delegate(string sender) {
                    authorizations++;
                    observed = sender;
                    return allowed.Contains(sender);
                };
                Incoming(TestPeer, 0, 11);
                ReceivedPacket first;
                Check(transport.Receive(out first) == ReceiveResult.Packet && first.peer.IsValid,
                    "receive-first-numeric-peer");
                PeerHandle firstPeer = first.peer;
                string cached = transport.SteamIdOf(firstPeer);
                Check(object.ReferenceEquals(cached, observed)
                    && object.ReferenceEquals(cached, transport.SteamIdOf(firstPeer)),
                    "receive-peer-text-reused");
                CSteamID numeric;
                Check(transport.TryPeerId(firstPeer, out numeric) && numeric.m_SteamID == TestPeer,
                    "receive-numeric-identity-preserved");
                Incoming(secondId, 1, 22);
                ReceivedPacket second;
                Check(transport.Receive(out second) == ReceiveResult.Packet
                    && !second.peer.Equals(firstPeer) && transport.SteamIdOf(second.peer) == secondText,
                    "receive-multiple-peers");
                int beforeCalls = authorizations;
                int availableBefore = SteamNetworking.AvailableCalls;
                int readsBefore = SteamNetworking.ReadCalls;
                bool sameIdentity = true;
                bool sameText = true;
                for (int index = 0; index < 200; index++)
                {
                    Incoming(TestPeer, (index + 2) % 4, (byte)index);
                    ReceivedPacket packet;
                    sameIdentity &= transport.Receive(out packet) == ReceiveResult.Packet
                        && packet.peer.Equals(firstPeer);
                    sameText &= object.ReferenceEquals(cached, observed)
                        && object.ReferenceEquals(cached, transport.SteamIdOf(packet.peer));
                }
                Check(sameIdentity && transport.PeerCount == 2, "receive-stable-handles");
                Check(sameText, "receive-no-per-packet-identity-text-allocation");
                Check(authorizations - beforeCalls == 200, "receive-authorization-per-packet");
                Check(SteamNetworking.ReadCalls - readsBefore == 200
                    && SteamNetworking.AvailableCalls - availableBefore == 200,
                    "receive-round-robin-sdk-call-budget");
                Console.WriteLine("RECEIVE_BUDGET packets=200 authorizationCalls=" + (authorizations - beforeCalls)
                    + " reads=" + (SteamNetworking.ReadCalls - readsBefore)
                    + " available=" + (SteamNetworking.AvailableCalls - availableBefore)
                    + " identityTextReused=" + sameText);
                Check(first.buffer[0] == 11 && second.buffer[0] == 22,
                    "receive-retained-payloads-not-overwritten");
                allowed.Remove(firstText);
                Incoming(TestPeer, 2, 30);
                ReceivedPacket refused;
                Check(transport.Receive(out refused) == ReceiveResult.Rejected && refused == null
                    && SteamNetworking.Closed.Contains(TestPeer), "receive-live-authorization-revoked");
                int peerCount = transport.PeerCount;
                Incoming(TestPeer + 20, 3, 31);
                Check(transport.Receive(out refused) == ReceiveResult.Rejected
                    && transport.PeerCount == peerCount, "receive-unknown-denied-peer-not-registered");
                allowed.Add(firstText);
                Incoming(TestPeer, 0, 32);
                Check(transport.Receive(out first) == ReceiveResult.Packet && first.peer.Equals(firstPeer),
                    "receive-live-authorization-restored");
                transport.ForgetPeer(firstText);
                Check(transport.SteamIdOf(firstPeer) == "" && !transport.TryPeerId(firstPeer, out numeric),
                    "receive-forgotten-peer-identity-unavailable");
                Incoming(TestPeer, 1, 33);
                Check(transport.Receive(out first) == ReceiveResult.Packet
                    && !first.peer.Equals(firstPeer) && transport.SteamIdOf(first.peer) == firstText,
                    "receive-reconnect-gets-new-handle");
                Incoming(TestPeer, 2, 34);
                SteamPacket probe;
                Check(transport.TryReceiveSteam(out probe) && probe.senderSteamId == firstText
                    && object.ReferenceEquals(probe.senderSteamId, transport.SteamIdOf(first.peer))
                    && probe.channel == ChannelId.Event, "receive-probe-shape-kept");
                transport.CloseAll(DisconnectReason.LocalClose);
                Check(transport.PeerCount == 0 && transport.SteamIdOf(first.peer) == ""
                    && transport.SteamIdOf(second.peer) == "", "receive-close-all-clears-text");
                transport.Listen();
                Incoming(0, 3, 35);
                Check(transport.Receive(out refused) == ReceiveResult.Rejected
                    && transport.LastReceiveError == "bad-sender-id", "receive-zero-sender-refused");
            }
            Console.WriteLine("STEAM_LEGACY_RECEIVE_RESULT pass=" + (passed - beforePassed)
                + " fail=" + (failed - beforeFailed));
            return failed - beforeFailed;
        }
    }

    public static class SteamLegacyReceiveMain
    {
        public static int Main() { return EtgMultiplayerPlugin.RunReceiveReview(); }
    }
}
