using System;
using System.Collections.Generic;
using System.Globalization;
using EtgMultiplayer;
using Steamworks;

namespace UnityEngine
{
    public static class Time
    {
        public static int frameCount;
    }
}

namespace Steamworks
{
    public struct CSteamID
    {
        public ulong m_SteamID;
        public CSteamID(ulong value) { m_SteamID = value; }
    }

    public struct LobbyChatUpdate_t
    {
        public ulong m_ulSteamIDLobby;
        public ulong m_ulSteamIDUserChanged;
        public uint m_rgfChatMemberStateChange;
    }

    public enum EFriendRelationship { None, k_EFriendRelationshipFriend }

    public static class SteamUser
    {
        public static ulong OwnId;
        public static int Calls;
        public static bool Throw;

        public static CSteamID GetSteamID()
        {
            Calls++;
            if (Throw) throw new InvalidOperationException("SDK self unavailable");
            return new CSteamID(OwnId);
        }
    }

    public static class SteamFriends
    {
        public static readonly HashSet<ulong> Friends = new HashSet<ulong>();
        public static int Calls;

        public static EFriendRelationship GetFriendRelationship(CSteamID member)
        {
            Calls++;
            return Friends.Contains(member.m_SteamID)
                ? EFriendRelationship.k_EFriendRelationshipFriend : EFriendRelationship.None;
        }
    }

    public sealed class SdkRoster
    {
        public ulong[] Members;
        public int? CountOverride;
        public bool ThrowCount;
        public int ThrowMemberIndex = -1;

        public SdkRoster(params ulong[] members) { Members = members; }
    }

    public static class SteamMatchmaking
    {
        public static readonly Dictionary<ulong, SdkRoster> Rosters = new Dictionary<ulong, SdkRoster>();
        public static int CountCalls, MemberCalls;

        public static int GetNumLobbyMembers(CSteamID lobby)
        {
            CountCalls++;
            SdkRoster roster = Rosters[lobby.m_SteamID];
            if (roster.ThrowCount) throw new InvalidOperationException("SDK roster unavailable");
            return roster.CountOverride ?? roster.Members.Length;
        }

        public static CSteamID GetLobbyMemberByIndex(CSteamID lobby, int index)
        {
            MemberCalls++;
            SdkRoster roster = Rosters[lobby.m_SteamID];
            if (roster.ThrowMemberIndex == index) throw new InvalidOperationException("SDK member unavailable");
            return new CSteamID(roster.Members[index]);
        }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private SteamLobbySession steamLobby;
        private CSteamID steamLobbyId;
        private bool sessionStarted, lobbyReturning;
        private byte lobbyStage;
        private SteamRoomVisibility steamRoomVisibility;
        private readonly HashSet<string> lobbyRemovedSteamIds = new HashSet<string>();

        public EtgMultiplayerPlugin(SteamLobbySession session, ulong lobby)
        {
            steamLobby = session;
            steamLobbyId = new CSteamID(lobby);
            steamRoomVisibility = SteamRoomVisibility.Public;
        }

        public SteamLobbySession Session { get { return steamLobby; } set { steamLobby = value; } }
        public void SetLobby(ulong lobby) { steamLobbyId = new CSteamID(lobby); }
        public void SetPhase(bool started, bool returning, byte stage)
        { sessionStarted = started; lobbyReturning = returning; lobbyStage = stage; }
        public void SetFriendsOnly(bool friends)
        { steamRoomVisibility = friends ? SteamRoomVisibility.Friends : SteamRoomVisibility.Public; }
        public void SetRemoved(string member, bool removed)
        { if (removed) lobbyRemovedSteamIds.Add(member); else lobbyRemovedSteamIds.Remove(member); }
        public bool Bind(string member, Guid identity, int slot)
        { return steamParticipantBindings.TryBind(steamLobby, member, identity, slot); }
        public string Release(Guid identity) { return steamParticipantBindings.Release(steamLobby, identity); }
        public bool Actual(string member) { return IsActualSteamMember(member); }
        public static bool ActualIn(ulong lobby, string member)
        { return IsActualSteamMember(new CSteamID(lobby), member); }
        public bool Expected(string member) { return IsExpectedSteamMember(member); }
        public bool Control(string member) { return IsSteamControlPeer(member); }
        public bool Packet(string member, byte[] packet) { return SteamPacketAuthorized(member, packet); }
        public bool HostSide() { return SteamIsHostSide(); }
        public static string Own() { return OwnSteamId(); }
        public void MemberCallbackProjection(ulong lobby, ulong member, bool entered)
        {
            OnSteamLobbyChatUpdate(new LobbyChatUpdate_t
            {
                m_ulSteamIDLobby = lobby,
                m_ulSteamIDUserChanged = member,
                m_rgfChatMemberStateChange = entered ? 0x1u : 0x2u
            });
        }

        public void ChangeSdkIdentityAtBridgeBoundary(ulong member, bool unavailable)
        {
#if CURRENT_STEAM_MEMBERSHIP
            UninstallSteamBridgeIdentityProjection();
#endif
            // Historical OwnSteamId has no cache or identity teardown state.
            SteamUser.OwnId = member;
            SteamUser.Throw = unavailable;
        }

        public int SimulateThreeAuthorizationCalls(string member, byte[] packet)
        {
            int accepted = 0;
            if (IsSteamControlPeer(member)) accepted++;
            if (SteamPacketAuthorized(member, packet)) accepted++;
            if (SteamPacketAuthorized(member, packet)) accepted++;
            return accepted;
        }

        public static byte[] Hello()
        {
            byte[] packet = new byte[ContentManifest.HelloSize];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            packet[4] = MsgHello;
            packet[6] = ProtocolRevision;
            return packet;
        }

        public static byte[] Kick(bool ack)
        {
            byte[] packet = new byte[40];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            packet[4] = MsgLobbyKick;
            packet[6] = ack ? (byte)1 : (byte)0;
            packet[7] = ProtocolRevision;
            packet[12] = 1;
            Guid.Parse("740e54fa-b5c8-4dd5-a240-2c6b2348fc11").ToByteArray().CopyTo(packet, 24);
            return packet;
        }

        public static byte[] Ready()
        {
            byte[] packet = new byte[24];
            Array.Copy(BitConverter.GetBytes(Magic), packet, 4);
            packet[4] = MsgLobbyReady;
            packet[5] = 1;
            packet[7] = ProtocolRevision;
            packet[8] = packet[12] = 1;
            return packet;
        }

        public static bool Shape(byte[] packet) { return IsCompletePacket(packet); }
    }
}

internal static class SteamPacketMembershipTests
{
    private const ulong HostId = 76561198000000001UL;
    private const ulong FirstId = 76561198000000002UL;
    private const ulong SecondId = 76561198000000003UL;
    private const ulong ThirdId = 76561198000000004UL;
    private const ulong OutsideId = 76561198000000005UL;
    private const ulong Lobby = 109775241000000001UL;
    private const ulong OtherLobby = 109775241000000002UL;
    private static readonly Guid FirstIdentity = Guid.Parse("cf448050-38ea-410b-b0d8-b486654208a1");
    private static int checks, failures, budgetFailures;

    private static string Id(ulong value) { return value.ToString(CultureInfo.InvariantCulture); }

    private static void Check(bool condition, string label)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine("CHECK|" + label + "|" + (condition ? "PASS" : "FAIL"));
    }

    private static void Authorization(bool actual, bool expected, string label)
    {
        Console.WriteLine("AUTH|" + label + "|" + (actual ? "allow" : "deny"));
        Check(actual == expected, label);
    }

    private static void Budget(bool condition, string label)
    {
        if (!condition) budgetFailures++;
        Check(condition, "CALL_BUDGET " + label);
    }

    private static void ResetCounters()
    {
        SteamMatchmaking.CountCalls = SteamMatchmaking.MemberCalls = SteamUser.Calls = SteamFriends.Calls = 0;
    }

    private static SteamLobbySession HostSession(ulong lobby)
    {
        SteamLobbySession session = new SteamLobbySession(true);
        int generation = session.BeginCreateLobby(Id(HostId));
        if (!session.HandleLobbyCreated(generation, true, Id(lobby)) || !session.NoteHostSessionStarted())
            throw new InvalidOperationException("real host Session API setup failed");
        session.SetLobbyMembers(new string[] { Id(HostId), Id(FirstId), Id(SecondId), Id(ThirdId) });
        return session;
    }

    private static EtgMultiplayerPlugin Setup()
    {
        UnityEngine.Time.frameCount = 100;
        SteamFriends.Friends.Clear();
        SteamMatchmaking.Rosters.Clear();
        SteamMatchmaking.Rosters[Lobby] = new SdkRoster(HostId, FirstId, SecondId, ThirdId);
        SteamMatchmaking.Rosters[OtherLobby] = new SdkRoster(HostId, OutsideId);
        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin(HostSession(Lobby), Lobby);
        plugin.ChangeSdkIdentityAtBridgeBoundary(HostId, false);
        ResetCounters();
        return plugin;
    }

    private static SteamLobbyMetadata Metadata(ulong host)
    {
        return new SteamLobbyMetadata { Protocol = 1, Recovery = 1, ContentHash = "A1B2C3D4",
            TransportCapability = SteamTransportCapabilities.LegacyP2P, HostSteamId = Id(host),
            SessionLabel = "packet-membership", Joinable = true };
    }

    private static void Burst()
    {
        EtgMultiplayerPlugin plugin = Setup();
        byte[] packet = EtgMultiplayerPlugin.Ready();
        int accepted = 0;
        for (int packetIndex = 0; packetIndex < 200; packetIndex++)
            accepted += plugin.SimulateThreeAuthorizationCalls(Id(ThirdId), packet);
        Authorization(accepted == 600, true, "200 packets each Legacy-control then Pump-packet then HandlePacket-packet");
        Console.WriteLine("SDK_BUDGET packets=200 authorizationCalls=600 count=" + SteamMatchmaking.CountCalls
            + " member=" + SteamMatchmaking.MemberCalls + " self=" + SteamUser.Calls
            + " friend=" + SteamFriends.Calls + " total="
            + (SteamMatchmaking.CountCalls + SteamMatchmaking.MemberCalls + SteamUser.Calls + SteamFriends.Calls));
        Budget(SteamMatchmaking.CountCalls == 1 && SteamMatchmaking.MemberCalls == 4
            && SteamUser.Calls == 1 && SteamFriends.Calls == 0, "600 authorizations use count1/member4/self1 total6");
    }

    private static void NextFrameAndLobby()
    {
        EtgMultiplayerPlugin plugin = Setup();
        Authorization(plugin.Expected(Id(FirstId)), true, "next-frame warm member");
        SteamMatchmaking.Rosters[Lobby].Members = new ulong[] { HostId, SecondId, ThirdId };
        UnityEngine.Time.frameCount++;
        Authorization(plugin.Expected(Id(FirstId)), false, "next-frame removed SDK member");
        Authorization(plugin.Expected(Id(SecondId)), true, "next-frame remaining SDK member");
        plugin.SetLobby(OtherLobby);
        Authorization(plugin.Expected(Id(SecondId)), false, "same-frame lobby switch drops old member");
        Authorization(plugin.Expected(Id(OutsideId)), true, "same-frame lobby switch accepts new member");
        plugin.SetLobby(Lobby);
        Authorization(plugin.Expected(Id(SecondId)), true, "same-frame return to previous lobby refreshes");
        plugin.SetLobby(0);
        Authorization(plugin.Actual(Id(SecondId)), false, "zero lobby refuses");
    }

    private static void SessionAndOperation()
    {
        EtgMultiplayerPlugin plugin = Setup();
        Authorization(plugin.Expected(Id(FirstId)), true, "session-change warm member");
        SteamLobbySession previous = plugin.Session;
        SteamMatchmaking.Rosters[Lobby].Members = new ulong[] { HostId, SecondId };
        plugin.Session = HostSession(Lobby);
        Check(plugin.Session.OperationGeneration == previous.OperationGeneration, "replacement session has same operation generation");
        Authorization(plugin.Expected(Id(FirstId)), false, "same-frame replacement session discards old roster");
        Authorization(plugin.Expected(Id(SecondId)), true, "same-frame replacement session current roster");
        SteamMatchmaking.Rosters[Lobby].Members = new ulong[] { HostId, ThirdId };
        int oldGeneration = plugin.Session.OperationGeneration;
        int generation = plugin.Session.BeginCreateLobby(Id(HostId));
        Check(plugin.Session.HandleLobbyCreated(generation, true, Id(Lobby))
            && plugin.Session.NoteHostSessionStarted() && generation > oldGeneration, "same-instance operation reentry uses Session APIs");
        Authorization(plugin.Expected(Id(SecondId)), false, "same-instance generation discards old roster");
        Authorization(plugin.Expected(Id(ThirdId)), true, "same-instance generation accepts current roster");
        plugin.Session = null;
        Authorization(plugin.Expected(Id(ThirdId)), false, "absent session refuses");
    }

    private static void CallbackInvalidation()
    {
        EtgMultiplayerPlugin plugin = Setup();
        Authorization(plugin.Expected(Id(FirstId)), true, "callback warm member");
        SteamMatchmaking.Rosters[Lobby].Members = new ulong[] { HostId, SecondId, OutsideId };
        plugin.MemberCallbackProjection(Lobby, FirstId, false);
        Authorization(plugin.Expected(Id(FirstId)), false, "callback projection invalidates departing member same frame");
        Authorization(plugin.Expected(Id(OutsideId)), true, "callback projection sees entering member same frame");
        SteamMatchmaking.Rosters[Lobby].Members = new ulong[] { HostId, FirstId };
        plugin.MemberCallbackProjection(Lobby, FirstId, true);
        Authorization(plugin.Expected(Id(OutsideId)), false, "ordinary entrant callback removes absent member same frame");
        Authorization(plugin.Expected(Id(FirstId)), true, "ordinary entrant callback sees new roster same frame");
        int calls = SteamMatchmaking.CountCalls;
        plugin.MemberCallbackProjection(OtherLobby, SecondId, true);
        Authorization(plugin.Expected(Id(FirstId)), true, "foreign callback preserves current lobby membership");
        Budget(SteamMatchmaking.CountCalls == calls, "foreign callback does not refresh current cache");
    }

    private static void RemovedControlExceptions()
    {
        EtgMultiplayerPlugin plugin = Setup();
        string member = Id(FirstId);
        byte[] ready = EtgMultiplayerPlugin.Ready();
        byte[] hello = EtgMultiplayerPlugin.Hello();
        byte[] ack = EtgMultiplayerPlugin.Kick(true);
        Check(EtgMultiplayerPlugin.Shape(ready) && EtgMultiplayerPlugin.Shape(hello)
            && EtgMultiplayerPlugin.Shape(ack) && EtgMultiplayerPlugin.Shape(EtgMultiplayerPlugin.Kick(false)),
            "real selected packet validators accept constructed shapes");
        Authorization(plugin.Packet(member, ready), true, "member accepted before administrative removal");
        plugin.SetRemoved(member, true);
        Authorization(plugin.Expected(member), false, "removed member no longer expected in same frame");
        Authorization(plugin.Control(member), true, "removed physical member retains control handshake");
        Authorization(plugin.Packet(member, ready), false, "removed member ordinary packet denied");
        Authorization(plugin.Packet(member, hello), true, "removed member Hello exception");
        Authorization(plugin.Packet(member, ack), true, "removed member KickAck exception");
        Authorization(plugin.Packet(member, EtgMultiplayerPlugin.Kick(false)), false, "removed member Kick request denied");
        Authorization(plugin.Packet(member, null), false, "removed member null packet denied");
        Authorization(plugin.Packet(member, new byte[7]), false, "removed member short packet denied");
        byte[] malformed = (byte[])ack.Clone();
        malformed[0] = 0;
        Authorization(plugin.Packet(member, malformed), false, "removed member bad magic denied");
        malformed = (byte[])ack.Clone();
        malformed[7]--;
        Authorization(plugin.Packet(member, malformed), false, "removed member wrong KickAck revision denied");
        malformed = (byte[])ack.Clone();
        Array.Clear(malformed, 24, 16);
        Authorization(plugin.Packet(member, malformed), false, "removed member empty KickAck attempt denied");
        SteamMatchmaking.Rosters[Lobby].Members = new ulong[] { HostId, SecondId, ThirdId };
        plugin.MemberCallbackProjection(Lobby, FirstId, false);
        Authorization(plugin.Control(member), false, "removed SDK nonmember loses control exception");
        Authorization(plugin.Packet(member, hello), false, "removed SDK nonmember Hello denied");
        Authorization(plugin.Packet(member, ack), false, "removed SDK nonmember KickAck denied");
        plugin.SetRemoved(member, false);
        SteamMatchmaking.Rosters[Lobby].Members = new ulong[] { HostId, FirstId, SecondId, ThirdId };
        plugin.MemberCallbackProjection(Lobby, FirstId, true);
        Authorization(plugin.Packet(member, ready), true, "unremoved SDK member admitted again after entrant callback");
    }

    private static void LivePolicy()
    {
        EtgMultiplayerPlugin plugin = Setup();
        string member = Id(FirstId);
        byte[] packet = EtgMultiplayerPlugin.Ready();
        Authorization(plugin.Packet(member, packet), true, "open foyer admits unretained member");
        plugin.SetPhase(true, false, 0);
        Authorization(plugin.Packet(member, packet), false, "same-frame in-run refuses unretained member");
        plugin.SetPhase(false, true, 0);
        Authorization(plugin.Packet(member, packet), false, "same-frame returning refuses unretained member");
        plugin.SetPhase(false, false, 1);
        Authorization(plugin.Packet(member, packet), false, "same-frame starting refuses unretained member");
        plugin.SetPhase(false, false, 0);
        Check(plugin.Bind(member, FirstIdentity, 1), "retention established through real bindings and admission");
        plugin.SetPhase(true, false, 0);
        Authorization(plugin.Packet(member, packet), true, "same-frame retained member accepted in run");
        plugin.SetPhase(false, true, 0);
        Authorization(plugin.Packet(member, packet), true, "same-frame retained member accepted returning");
        plugin.SetPhase(false, false, 1);
        Authorization(plugin.Packet(member, packet), true, "same-frame retained member accepted starting");
        Check(plugin.Release(FirstIdentity) == member, "retention removed through real bindings release");
        Authorization(plugin.Packet(member, packet), false, "same-frame released member loses starting permission");
        plugin.SetPhase(false, false, 0);
        Authorization(plugin.Packet(member, packet), true, "same-frame released member may rejoin open foyer");
        plugin.SetFriendsOnly(true);
        Authorization(plugin.Packet(member, packet), false, "same-frame friends-only denies nonfriend");
        SteamFriends.Friends.Add(FirstId);
        Authorization(plugin.Packet(member, packet), true, "same-frame friendship grants admission");
        SteamFriends.Friends.Remove(FirstId);
        Authorization(plugin.Packet(member, packet), false, "same-frame friendship loss revokes unretained member");
        SteamFriends.Friends.Add(FirstId);
        Check(plugin.Bind(member, FirstIdentity, 1), "friend binds using real APIs");
        SteamFriends.Friends.Clear();
        Authorization(plugin.Packet(member, packet), true, "retained member survives friendship loss");
        Check(plugin.Release(FirstIdentity) == member, "friend retention released");
        Authorization(plugin.Packet(member, packet), false, "released nonfriend loses permission same frame");
        plugin.SetFriendsOnly(false);
        Authorization(plugin.Packet(member, packet), true, "public visibility takes effect same frame");
        plugin.Session.NoteSessionEstablished();
        plugin.Session.NoteBaselineInstalled();
        Check(plugin.Session.Phase == SteamLobbyPhase.Playing, "real Session APIs reach Playing");
        Authorization(plugin.Packet(member, packet), true, "playing Session still authorizes current member");
        plugin.Session.Leave("packet-test");
        Authorization(plugin.Packet(member, packet), false, "real Session leave revokes member");
    }

    private static void CurrentHostAuthority()
    {
        EtgMultiplayerPlugin plugin = Setup();
        Check(plugin.HostSide() && EtgMultiplayerPlugin.Own() == Id(HostId), "real host-side and own-ID methods");
        int generation = plugin.Session.BeginJoinLobby(Id(Lobby));
        Authorization(plugin.Expected(Id(FirstId)), false, "joining phase warms snapshot without authorizing");
        SteamLobbyMetadata metadata = Metadata(FirstId);
        Check(plugin.Session.HandleLobbyEnter(generation, true, Id(Lobby), metadata.Serialize(), 4, 1, 1,
            metadata.ContentHash, metadata.TransportCapability).OpenTransport, "real metadata sets current host without new operation");
        plugin.SetPhase(true, false, 1);
        Check(plugin.Session.OperationGeneration == generation && !plugin.HostSide(), "current HostSteamId changes within cached operation");
        Authorization(plugin.Packet(Id(FirstId), EtgMultiplayerPlugin.Ready()), true, "current remote host accepted despite unretained in-run status");
        Authorization(plugin.Expected(Id(SecondId)), false, "client refuses another lobby member as authority");
        plugin.SetRemoved(Id(FirstId), true);
        Authorization(plugin.Control(Id(FirstId)), false, "client does not grant removed host control exception");
        Authorization(plugin.Packet(Id(FirstId), EtgMultiplayerPlugin.Hello()), false, "client refuses removed host Hello");
        plugin.ChangeSdkIdentityAtBridgeBoundary(HostId, true);
        Check(EtgMultiplayerPlugin.Own() == "" && !plugin.HostSide(), "real own-ID exception after bridge teardown");
        plugin = Setup();
        Authorization(plugin.Expected(Id(FirstId)), true, "own-ID refresh warm member");
        plugin.ChangeSdkIdentityAtBridgeBoundary(SecondId, false);
        plugin.SetPhase(true, false, 0);
        Authorization(plugin.Expected(Id(FirstId)), true, "bridge identity reset updates host-side restriction");
        Check(!plugin.HostSide(), "host-side reads current SDK self after bridge reset");
    }

    private static void ForgetPeerResynchronizes()
    {
        EtgMultiplayerPlugin plugin = Setup();
        string member = Id(FirstId);
        Authorization(plugin.Expected(member), true, "forget-peer warm roster");
        Check(plugin.Bind(member, FirstIdentity, 1), "forget-peer initial admission through real binding");
        plugin.Session.SetLobbyMembers(new string[] { Id(ThirdId), Id(SecondId), member, Id(HostId), member });
        Check(plugin.Session.SlotOf(member) == 1 && plugin.Session.AdmittedCount == 1,
            "equal membership set with reordered duplicate input preserves seat");
        plugin.Session.ForgetPeer(member);
        Check(plugin.Session.SlotOf(member) == -1 && !plugin.Session.ExpectedPeer(member, false),
            "real ForgetPeer removes both seat and lobby member");
        int queries = SteamMatchmaking.CountCalls;
        Authorization(plugin.Expected(member), true, "same-frame authorization resynchronizes cached members after ForgetPeer");
        Budget(SteamMatchmaking.CountCalls == queries, "ForgetPeer resync reuses physical snapshot");
        Check(plugin.Session.ExpectedPeer(member, false) && plugin.Session.SlotOf(member) == -1,
            "resync restores membership without inventing admission");
        Check(plugin.Bind(member, FirstIdentity, 1), "resynchronized member can rebind real seat");
        plugin.Session.SetLobbyMembers(new string[] { Id(HostId), Id(SecondId), Id(ThirdId) });
        Check(plugin.Session.SlotOf(member) == -1 && plugin.Session.AdmittedCount == 0,
            "changed membership set evicts absent admitted member");
        plugin.Session.SetLobbyMembers(null);
        Check(!plugin.Session.ExpectedPeer(Id(SecondId), false), "null membership clears actual session table");
        Authorization(plugin.Expected(Id(SecondId)), true, "same-frame authorization restores cleared session table");
    }

    private static void InvalidSdkSnapshots()
    {
        foreach (string fault in new string[] { "count-exception", "member-exception", "zero", "negative", "over-capacity" })
        {
            EtgMultiplayerPlugin plugin = Setup();
            Authorization(plugin.Expected(Id(FirstId)), true, fault + " warm valid roster");
            SdkRoster roster = SteamMatchmaking.Rosters[Lobby];
            if (fault == "count-exception") roster.ThrowCount = true;
            if (fault == "member-exception") roster.ThrowMemberIndex = 1;
            if (fault == "zero") roster.CountOverride = 0;
            if (fault == "negative") roster.CountOverride = -1;
            if (fault == "over-capacity") roster.CountOverride = 5;
            UnityEngine.Time.frameCount++;
            Authorization(plugin.Expected(Id(FirstId)), false, fault + " does not retain old authorized member");
            Authorization(plugin.Actual(Id(ThirdId)), false, fault + " does not expose old tail member");
            if (fault == "member-exception")
                Console.WriteLine("OBSERVED|partial-prefix member lookup after SDK exception|"
                    + (plugin.Actual(Id(HostId)) ? "allow" : "deny"));
            roster.ThrowCount = false;
            roster.ThrowMemberIndex = -1;
            roster.CountOverride = null;
            UnityEngine.Time.frameCount++;
            Authorization(plugin.Expected(Id(FirstId)), true, fault + " recovers next frame");
        }
    }

    private static void ClientEmptyRosterClearsAdmission()
    {
        SteamLobbySession client = new SteamLobbySession(true);
        int generation = client.BeginJoinLobby(Id(Lobby));
        SteamLobbyMetadata metadata = Metadata(HostId);
        Check(client.HandleLobbyEnter(generation, true, Id(Lobby), metadata.Serialize(), 2, 1, 1,
            metadata.ContentHash, metadata.TransportCapability).OpenTransport,
            "client initialized through real join and metadata APIs");
        client.NoteTransportOpened(true, "packet-test");
        Check(client.AdmitPeer(Id(HostId), 0, true) == SteamAdmission.Accepted,
            "client admits host through real AdmitPeer with empty lobby member set");
        Check(client.SlotOf(Id(HostId)) == 0 && client.AdmittedCount == 1,
            "client host admission owns slot before empty roster refresh");
        client.SetLobbyMembers(new string[0]);
        Check(client.SlotOf(Id(HostId)) == -1 && client.AdmittedCount == 0,
            "client equal empty roster must clear host slot and admitted table");
    }

    private static void StaticOtherLobby()
    {
        EtgMultiplayerPlugin plugin = Setup();
        Authorization(plugin.Expected(Id(FirstId)), true, "static probe warm instance lobby");
        ResetCounters();
        Authorization(EtgMultiplayerPlugin.ActualIn(OtherLobby, Id(OutsideId)), true, "static probe finds other-lobby member");
        Authorization(EtgMultiplayerPlugin.ActualIn(OtherLobby, Id(FirstId)), false, "static probe refuses cached current-lobby member");
        SteamMatchmaking.Rosters[OtherLobby].Members = new ulong[] { HostId, SecondId };
        Authorization(EtgMultiplayerPlugin.ActualIn(OtherLobby, Id(OutsideId)), false, "static other-lobby probe observes same-frame departure");
        Authorization(EtgMultiplayerPlugin.ActualIn(OtherLobby, Id(SecondId)), true, "static other-lobby probe observes same-frame entrant");
        Check(SteamMatchmaking.CountCalls == 4 && SteamMatchmaking.MemberCalls == 8 && SteamUser.Calls == 0,
            "static overload independently queries requested lobby without self-ID lookup");
        Authorization(plugin.Expected(Id(FirstId)), true, "static probe leaves current instance roster usable");
        Authorization(EtgMultiplayerPlugin.ActualIn(0, Id(FirstId)), false, "static zero lobby refused");
        Authorization(EtgMultiplayerPlugin.ActualIn(OtherLobby, ""), false, "static empty member refused");
    }

    public static int Main()
    {
        Console.WriteLine("SCOPE offline real authorization methods and Session/Bindings; SDK boundary counters; no runtime/native");
        Console.WriteLine("SCOPE each packet simulates Legacy IsSteamControlPeer then Pump SteamPacketAuthorized then HandlePacket SteamPacketAuthorized; no full adapter/Pump/HandlePacket execution");
        Console.WriteLine("SCOPE ordinary current-lobby callback guard and real membership refresh/forget; excludes roster UI and unrelated native work");
        Console.WriteLine("SCOPE SDK identity boundary projects only actual candidate bridge teardown identity assignments, never native uninstall");
        Console.WriteLine("SCOPE IsCompletePacket actual initial guard plus Hello and foyer-control sections with real FoyerLobbyRules; other packet kinds excluded");
        Console.WriteLine("SCOPE partial-prefix SDK exception observation is a fault-boundary difference, excluded from normal-event equivalence and call-budget negative-control failures");
        try
        {
            Burst();
            NextFrameAndLobby();
            SessionAndOperation();
            CallbackInvalidation();
            RemovedControlExceptions();
            LivePolicy();
            CurrentHostAuthority();
            ForgetPeerResynchronizes();
            InvalidSdkSnapshots();
            ClientEmptyRosterClearsAdmission();
            StaticOtherLobby();
        }
        catch (Exception error)
        {
            Check(false, "UNEXPECTED " + error.GetType().Name + " " + error.Message);
        }
        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures + " budgetFailures=" + budgetFailures
            + " behavioralFailures=" + (failures - budgetFailures) + " native=false window=false");
        return failures == 0 ? 0 : 1;
    }
}
