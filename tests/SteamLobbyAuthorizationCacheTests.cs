using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Steamworks;
using UnityEngine;

namespace UnityEngine
{
    internal static class Time { public static int frameCount; public static float unscaledTime; }
}

namespace Steamworks
{
    public struct CSteamID : IEquatable<CSteamID>
    {
        public ulong m_SteamID;
        public CSteamID(ulong value) { m_SteamID = value; }
        public bool Equals(CSteamID other) { return m_SteamID == other.m_SteamID; }
        public override bool Equals(object other) { return other is CSteamID && Equals((CSteamID)other); }
        public override int GetHashCode() { return m_SteamID.GetHashCode(); }
        public static bool operator ==(CSteamID first, CSteamID second) { return first.Equals(second); }
        public static bool operator !=(CSteamID first, CSteamID second) { return !first.Equals(second); }
    }

    public struct LobbyChatUpdate_t
    {
        public ulong m_ulSteamIDLobby, m_ulSteamIDUserChanged;
        public uint m_rgfChatMemberStateChange;
    }

    public enum EFriendRelationship { None, k_EFriendRelationshipFriend }

    internal static class SteamUser
    {
        public static ulong Own;
        public static int Calls;
        public static CSteamID GetSteamID() { Calls++; return new CSteamID(Own); }
    }

    internal static class SteamMatchmaking
    {
        public static ulong[] Members;
        public static ulong Owner;
        public static int Counts, Indices, Owners, FailAt = -1;
        public static int GetNumLobbyMembers(CSteamID lobby) { Counts++; return Members.Length; }
        public static CSteamID GetLobbyMemberByIndex(CSteamID lobby, int index)
        {
            Indices++;
            if (index == FailAt) throw new InvalidOperationException("member read failed");
            return new CSteamID(Members[index]);
        }
        public static CSteamID GetLobbyOwner(CSteamID lobby) { Owners++; return new CSteamID(Owner); }
        public static string GetLobbyData(CSteamID lobby, string key) { return "friends"; }
    }

    internal static class SteamFriends
    {
        public static int RelationshipCalls, Names;
        public static bool IsFriend;
        public static string GetFriendPersonaName(CSteamID id) { Names++; return "player"; }
        public static EFriendRelationship GetFriendRelationship(CSteamID id)
        { RelationshipCalls++; return IsFriend ? EFriendRelationship.k_EFriendRelationshipFriend : EFriendRelationship.None; }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const ulong Lobby = 109775241000000001UL;
        private const ulong Host = 76561198000000001UL, First = Host + 1UL, Second = Host + 2UL, Third = Host + 3UL;
        private enum TransportKind { Steam, Hybrid, Udp }
        private sealed class FixtureHybrid
        {
            public PeerTransportOrigin GetPeerOrigin(PeerHandle peer)
            { return peer.endpoint != null ? PeerTransportOrigin.Lan : PeerTransportOrigin.Steam; }
        }
        private sealed class FixtureSteam
        {
            public readonly Dictionary<int, ulong> Peers = new Dictionary<int, ulong>();
            public bool TryGetSteamId(PeerHandle peer, out ulong id) { return Peers.TryGetValue(peer.id, out id); }
            public bool TryPeerId(PeerHandle peer, out CSteamID id)
            {
                ulong value;
                bool found = TryGetSteamId(peer, out value);
                id = new CSteamID(value);
                return found;
            }
        }

        private sealed class FixturePresence
        {
            public bool Published;
            public void Clear() { }
            public void Refresh(CSteamID lobby, List<string> members, int count, string own, string host, string owner, bool joinable) { }
        }

        private SteamLobbySession steamLobby;
        private CSteamID steamLobbyId;
        private readonly FixtureSteam steamSocketsTransport = new FixtureSteam();
        private readonly FixtureSteam steamTransport = new FixtureSteam();
        private readonly FixtureHybrid hybridHostTransport = new FixtureHybrid();
        private SteamBackendKind backend = SteamBackendKind.Sockets;
        private TransportKind activeTransportKind = TransportKind.Steam;
        private SteamRoomVisibility steamRoomVisibility = SteamRoomVisibility.Public;
        private readonly HashSet<string> lobbyRemovedSteamIds = new HashSet<string>();
        private readonly FixturePresence steamRoomPresence = new FixturePresence();
        private string steamRosterText, steamError;
        private int steamRosterCount;
        private List<SteamRosterMember> steamRosterMembers = new List<SteamRosterMember>();
        private float steamRosterAt;
        private bool IsClient, sessionStarted, lobbyReturning, steamRoomPublicationPending;
        private byte lobbyStage;
        private long pumpUnattributed, steamUnexpectedPeers;

        private SteamBackendKind SelectedSteamBackendKind() { return backend; }
        private bool SteamRuntimeReady() { return true; }
        private bool MidRunJoinAllowedInCurrentScene() { return false; }
        private int OccupiedRunSeats() { return SteamLobbySession.Capacity; }
        private static string Id(ulong value) { return value.ToString(CultureInfo.InvariantCulture); }
        private string SteamIdOfPeer(PeerHandle peer)
        {
            ulong id;
            return (backend == SteamBackendKind.Sockets ? steamSocketsTransport : steamTransport).TryGetSteamId(peer, out id) ? Id(id) : "";
        }
        private void LogBoth(string line) { }
        private void NoteSteamCallback(string name, bool stale) { }
        private void SetSteamNotice(string message, float seconds) { }
        private static string MenuText(string english, string chinese) { return english; }
        private void LeaveSteamLobby(string reason) { steamLobby.Leave(reason); steamLobbyId = default(CSteamID); }
        private void LeaveLegacyPublicRoom() { LeaveSteamLobby("public"); }

        private static readonly PeerHandle Peer = new PeerHandle { id = 1 };
        private static readonly byte[] Normal = { 0, 0, 0, 0, 0x20, 0, 0 };

#if !BASELINE
        private const byte MsgWorldEnvelope = WireProtocol.MsgWorldEnvelope;
        private static int fixtureCompletePacketCalls;
        private readonly ReceivedPacket datagram = new ReceivedPacket();

        private static bool TryValidatePacketShape(byte[] data, int offset, int length, byte opcode, out bool valid)
        {
            if (opcode != MsgHello && opcode != MsgLobbyKick) throw new NotSupportedException("Control shape fixture only");
            valid = false;
            return false;
        }

        private static bool TryPrepareWorldEnvelope(byte[] data, int offset, int length, int[] cache,
            out WireEnvelope envelope, out byte[] ownedInner, out int batchCount)
        { throw new NotSupportedException("World validation is outside Steam authorization"); }

        private static bool IsCompleteWorldEnvelopeRange(byte[] data, int offset, int length)
        { throw new NotSupportedException("World validation is outside Steam authorization"); }
#endif

        private bool AuthorizeFixturePacket(PeerHandle peer, byte[] packet)
        { return AuthorizeFixturePacket(peer, packet, 0, packet.Length); }

        private bool AuthorizeFixturePacket(PeerHandle peer, byte[] packet, int offset, int count)
        {
#if BASELINE
            return SteamInboundStillAuthorized(peer, packet);
#else
            datagram.peer = peer;
            datagram.buffer = packet;
            datagram.offset = offset;
            datagram.count = count;
            return AuthorizeReceivedDatagram(datagram);
#endif
        }

        private static byte[] ControlPacket(byte opcode)
        {
            byte[] bytes = new byte[opcode == MsgHello ? ContentManifest.HelloSize : 40];
            BitConverter.GetBytes(Magic).CopyTo(bytes, 0);
            bytes[4] = opcode;
            bytes[6] = 1;
            bytes[7] = ProtocolRevision;
            bytes[12] = 1;
            if (opcode == MsgLobbyKick) Guid.NewGuid().ToByteArray().CopyTo(bytes, 24);
            return bytes;
        }

        private static EtgMultiplayerPlugin Setup()
        {
            Time.frameCount = 0;
            Time.unscaledTime = 0f;
            SteamUser.Own = Host;
#if !BASELINE
            fixtureCompletePacketCalls = 0;
            cachedOwnSteamId = 0;
#endif
            SteamUser.Calls = SteamMatchmaking.Counts = SteamMatchmaking.Indices = SteamMatchmaking.Owners = 0;
            SteamFriends.RelationshipCalls = SteamFriends.Names = SteamLobbySession.FixtureSetCalls = 0;
            SteamMatchmaking.Owner = Host;
            SteamMatchmaking.Members = new ulong[] { Host, First, Second, Third };
            SteamMatchmaking.FailAt = -1;
            SteamFriends.IsFriend = false;
            EtgMultiplayerPlugin fixture = new EtgMultiplayerPlugin();
            fixture.steamLobbyId = new CSteamID(Lobby);
            fixture.steamLobby = new SteamLobbySession(true);
            int generation = fixture.steamLobby.BeginCreateLobby(Id(Host));
            Check(fixture.steamLobby.HandleLobbyCreated(generation, true, Id(Lobby)) && fixture.steamLobby.NoteHostSessionStarted(), "host setup");
            fixture.steamSocketsTransport.Peers.Add(Peer.id, First);
            fixture.steamTransport.Peers.Add(Peer.id, First);
            return fixture;
        }

        private void MemberChanged(ulong lobby, ulong id, uint flags)
        { OnSteamLobbyChatUpdate(new LobbyChatUpdate_t { m_ulSteamIDLobby = lobby, m_ulSteamIDUserChanged = id, m_rgfChatMemberStateChange = flags }); }

        public static void Stress(bool baseline)
        {
            EtgMultiplayerPlugin fixture = Setup();
            StopwatchProbe stopwatch = new StopwatchProbe();
            const int count = 97;
            byte[] buffer = new byte[baseline ? count : 128];
            int offset = baseline ? 0 : 11;
            for (int frame = 0; frame < 600; frame++)
            {
                Time.frameCount = frame;
                Time.unscaledTime = frame / 60f;
                for (int packet = 0; packet < 200; packet++)
                    Check(fixture.AuthorizeFixturePacket(Peer, buffer, offset, count), "steady authorized ingress");
            }
#if !BASELINE
            Check(fixtureCompletePacketCalls == 0, "ordinary steady ingress does not validate payloads");
#endif
            int expectedRefreshes = baseline ? 600 : 10;
            Check(SteamMatchmaking.Counts == expectedRefreshes && SteamMatchmaking.Indices == 4 * expectedRefreshes,
                "roster query budget under 120000 ingress calls");
            Check(SteamUser.Calls == (baseline ? 600 : 1) && SteamLobbySession.FixtureSetCalls == (baseline ? 120000 : 1),
                "identity and member publication budgets");
            Console.WriteLine("STRESS packets=120000 frames=600 count=" + SteamMatchmaking.Counts + " byIndex="
                + SteamMatchmaking.Indices + " own=" + SteamUser.Calls + " setMembers=" + SteamLobbySession.FixtureSetCalls
                + " managedElapsedMs=" + stopwatch.ElapsedMs);
        }

        public static void VerifyTransitions()
        {
            EtgMultiplayerPlugin fixture = Setup();
            Check(fixture.AuthorizeFixturePacket(Peer, Normal), "warm peer admitted to receive gate");
            int refreshes = SteamMatchmaking.Counts;
            SteamMatchmaking.Members = new ulong[] { Third, Second, First, Host };
            fixture.MemberChanged(Lobby, Second, 1u);
            Check(fixture.AuthorizeFixturePacket(Peer, Normal) && SteamMatchmaking.Counts == refreshes + 1
                && SteamLobbySession.FixtureSetCalls == 1, "same set after callback reuses publication");

            SteamMatchmaking.Members = new ulong[] { Host, Second, Third };
            fixture.MemberChanged(Lobby + 1UL, First, 2u);
            Check(fixture.AuthorizeFixturePacket(Peer, Normal) && SteamMatchmaking.Counts == refreshes + 1,
                "foreign lobby update leaves cache alone");
            SteamMatchmaking.Members = new ulong[] { Host, First, Second, Third };
            fixture.MemberChanged(Lobby, First, 2u);
            Check(!fixture.AuthorizeFixturePacket(Peer, Normal) && fixture.steamSocketsTransport.Peers.ContainsKey(Peer.id),
                "deferred gate denies departed peer despite live adapter record and lagging SDK list");

            SteamMatchmaking.Members = new ulong[] { Host, First, Second, Third };
            fixture.MemberChanged(Lobby, First, 1u);
            fixture.lobbyRemovedSteamIds.Add(Id(First));
            Check(!fixture.AuthorizeFixturePacket(Peer, Normal), "deferred gate sees administrative removal without SDK refresh");
            byte[] ack = ControlPacket(MsgLobbyKick);
            byte[] malformed = (byte[])ack.Clone();
            malformed[0] = 0;
            Check(fixture.AuthorizeFixturePacket(Peer, ControlPacket(MsgHello))
                && fixture.AuthorizeFixturePacket(Peer, ack)
                && !fixture.AuthorizeFixturePacket(Peer, malformed),
                "removed-peer control exception still requires valid Hello or Kick ACK");
            fixture.lobbyRemovedSteamIds.Clear();
            fixture.steamSocketsTransport.Peers.Remove(Peer.id);
            Check(!fixture.AuthorizeFixturePacket(Peer, Normal), "closed handle cannot reuse cached SteamID");

            fixture.backend = SteamBackendKind.LegacyP2P;
            Check(fixture.AuthorizeFixturePacket(Peer, Normal), "legacy numeric identity follows live record");
            fixture.activeTransportKind = TransportKind.Hybrid;
            fixture.steamRoomVisibility = SteamRoomVisibility.Friends;
            Check(!fixture.AuthorizeFixturePacket(Peer, Normal), "unbound nonfriend denied");
            SteamFriends.IsFriend = true;
            Check(fixture.AuthorizeFixturePacket(Peer, Normal), "live friendship applied without a membership refresh");
            SteamFriends.IsFriend = false;
            Check(!fixture.AuthorizeFixturePacket(Peer, Normal), "same-frame friendship revocation denied");
            fixture.steamRoomVisibility = SteamRoomVisibility.Public;
            PeerHandle lan = new PeerHandle { id = 2, endpoint = new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 4000) };
            Check(fixture.AuthorizeFixturePacket(lan, Normal), "Hybrid LAN does not enter Steam gate");

            SteamMatchmaking.Members = new ulong[] { Host, Second, Third };
            Time.frameCount++;
            Time.unscaledTime = 0.99f;
            Check(fixture.AuthorizeFixturePacket(Peer, Normal), "missing callback waits for scheduled fallback");
            Time.unscaledTime = 1f;
            Check(!fixture.AuthorizeFixturePacket(Peer, Normal), "one-second fallback revokes missing callback member");
            SteamMatchmaking.Members = new ulong[] { Host, First };
            SteamMatchmaking.FailAt = 1;
            fixture.MemberChanged(Lobby, First, 1u);
            Check(!fixture.AuthorizeFixturePacket(Peer, Normal) && !fixture.IsActualSteamMember(Id(Host)),
                "partial SDK read does not expose old or partially rebuilt snapshot");
            SteamMatchmaking.FailAt = -1;
            Time.unscaledTime = 2f;
            Check(fixture.AuthorizeFixturePacket(Peer, Normal), "successful fallback restores current numeric membership");
            fixture.steamLobbyId = new CSteamID(Lobby + 1UL);
            SteamMatchmaking.Members = new ulong[] { Host, Second };
            Check(!fixture.AuthorizeFixturePacket(Peer, Normal), "lobby ID change invalidates independent of timer");
            Console.WriteLine("TRANSITIONS PASS callback, fallback, unchanged set, handle release, deferred revocation, Legacy, Hybrid, malformed control");
        }

#if !BASELINE
        private static void VerifySlicedControls()
        {
            foreach (SteamBackendKind kind in new[] { SteamBackendKind.Sockets, SteamBackendKind.LegacyP2P })
            {
                EtgMultiplayerPlugin fixture = Setup();
                fixture.backend = kind;
                const int offset = 13;
                byte[] buffer = new byte[256];
                byte[] ack = ControlPacket(MsgLobbyKick);
                byte[] hello = ControlPacket(MsgHello);
                buffer[4] = MsgWorldEnvelope;
                buffer[buffer.Length - 1] = 0xCC;
                Check(fixture.AuthorizeFixturePacket(Peer, null, offset, ack.Length), "ordinary authorization does not inspect payload");
                Check(!fixture.AuthorizeFixturePacket(new PeerHandle { id = 99 }, null, offset, ack.Length), "unknown handle denied without payload");
                fixture.lobbyRemovedSteamIds.Add(Id(First));

                ack.CopyTo(buffer, offset);
                Check(!fixture.AuthorizeFixturePacket(Peer, null, offset, ack.Length), "missing removed-peer payload rejected");
                Check(!fixture.AuthorizeFixturePacket(Peer, buffer, -1, ack.Length), "negative offset rejected");
                Check(!fixture.AuthorizeFixturePacket(Peer, buffer, int.MaxValue, ack.Length), "offset outside buffer rejected");
                Check(!fixture.AuthorizeFixturePacket(Peer, buffer, offset, int.MaxValue), "count outside buffer rejected");
                Check(!fixture.AuthorizeFixturePacket(Peer, buffer, offset, 7), "short logical header rejected despite readable bucket bytes");
                buffer[offset + 4] = MsgWorldEnvelope;
                Check(!fixture.AuthorizeFixturePacket(Peer, buffer, offset, ack.Length), "world payload not eligible for removed peer");
                buffer[offset + 4] = MsgLobbyKick;
                buffer[offset + 6] = 0;
                Check(!fixture.AuthorizeFixturePacket(Peer, buffer, offset, ack.Length), "even a well-formed Kick request is not an ACK");
                Check(fixtureCompletePacketCalls == 0, "no full validation until a removed peer sends eligible control");

                ack.CopyTo(buffer, offset);
                Check(fixture.AuthorizeFixturePacket(Peer, buffer, offset, ack.Length), "sliced Kick ACK ignores bucket prefix and tail");
                Check(!fixture.AuthorizeFixturePacket(Peer, buffer, offset, ack.Length - 1), "truncated Kick ACK rejected");
                Check(!fixture.AuthorizeFixturePacket(Peer, buffer, offset, ack.Length + 1), "padded Kick ACK rejected");
                buffer[offset] ^= 1;
                Check(!fixture.AuthorizeFixturePacket(Peer, buffer, offset, ack.Length), "wrong magic rejected");
                buffer[offset] ^= 1;
                buffer[offset + 7] ^= 1;
                Check(!fixture.AuthorizeFixturePacket(Peer, buffer, offset, ack.Length), "wrong Kick revision rejected");
                buffer[offset + 7] ^= 1;
                Array.Clear(buffer, offset + 24, 16);
                Check(!fixture.AuthorizeFixturePacket(Peer, buffer, offset, ack.Length), "empty Kick attempt rejected");
                hello.CopyTo(buffer, offset);
                Check(fixture.AuthorizeFixturePacket(Peer, buffer, offset, hello.Length), "sliced Hello ignores bucket prefix and tail");
                Check(fixture.AuthorizeFixturePacket(Peer, buffer, offset, 40), "legacy Hello shape eligible for explicit version rejection");
                Check(!fixture.AuthorizeFixturePacket(Peer, buffer, offset, hello.Length - 1), "truncated Hello rejected");
                Check(fixtureCompletePacketCalls == 9, "each eligible control attempts full shape validation once");

                cachedOwnSteamId = Second;
                Check(!fixture.AuthorizeFixturePacket(Peer, buffer, offset, hello.Length)
                    && fixtureCompletePacketCalls == 9, "non-host cannot authorize removed peer controls");
                Check(fixture.pumpUnattributed == 15 && fixture.steamUnexpectedPeers == 15, "each authorization rejection is counted once");
                Console.WriteLine("SLICES PASS " + kind + " ordinary/no payload read, exact Hello and Kick ACK, rejected range and role, 9 full checks");
            }
        }
#endif

        private sealed class StopwatchProbe
        {
            private readonly System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
            public long ElapsedMs { get { return stopwatch.ElapsedMilliseconds; } }
        }

        private static void Check(bool value, string name)
        { if (!value) throw new InvalidOperationException(name); }

        public static int Main(string[] args)
        {
            try
            {
                bool baseline = args.Length > 0 && args[0] == "baseline";
                Stress(baseline);
                if (!baseline) VerifyTransitions();
#if !BASELINE
                VerifySlicedControls();
#endif
                return 0;
            }
            catch (Exception error) { Console.WriteLine(error); return 1; }
        }
    }
}
