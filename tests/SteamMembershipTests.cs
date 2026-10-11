using System;
using System.Globalization;
using EtgMultiplayer;

internal static class SteamMembershipTests
{
    private const string Host = "76561198000000001";
    private const string B = "76561198000000002";
    private const string C = "76561198000000003";
    private const string D = "76561198000000004";
    private static int checks;

    private static void Check(bool condition, string label)
    {
        checks++;
        if (!condition) throw new Exception(label);
    }

    private static SteamLobbySession HostSession(params string[] members)
    {
        SteamLobbySession lobby = new SteamLobbySession(true);
        int generation = lobby.BeginCreateLobby(Host);
        lobby.HandleLobbyCreated(generation, true, "109775241000000001");
        lobby.SetLobbyMembers(members);
        lobby.NoteHostSessionStarted();
        lobby.NoteSessionEstablished();
        lobby.NoteBaselineInstalled();
        return lobby;
    }

    private static void Bindings()
    {
        SteamLobbySession lobby = HostSession(Host, B, C, D);
        SteamParticipantBindings bindings = new SteamParticipantBindings();
        Guid b = Guid.NewGuid(), c = Guid.NewGuid(), d = Guid.NewGuid();
        Check(bindings.TryBind(lobby, B, b, 1), "first member");
        Check(bindings.TryBind(lobby, C, c, 2), "second member");
        Check(bindings.TryBind(lobby, D, d, 3), "third member");
        Check(bindings.Count == 3 && lobby.AdmittedCount == 3, "tables agree when full");
        Check(bindings.TryBind(lobby, B, b, 1) && lobby.AdmittedCount == 3, "duplicate is idempotent");
        Check(!bindings.TryBind(lobby, B, Guid.NewGuid(), 1), "Steam identity cannot change participant");
        Check(!bindings.TryBind(lobby, B, b, 2) && lobby.SlotOf(B) == 1, "Steam identity cannot change slot");
        Check(!bindings.TryBind(lobby, Host, Guid.NewGuid(), 0), "cannot exceed client capacity");
        Check(SteamRejoinRules.Contains(bindings.RecoveryMembers, B), "recovery roster uses bound Steam ID");
        lobby.SetLobbyMembers(new string[] { Host, C, D });
        Check(bindings.Contains(B) && bindings.Count == 3 && lobby.AdmittedCount == 2,
            "temporary SDK departure preserves participant binding");
        lobby.SetLobbyMembers(new string[] { Host, B, C, D });
        Check(bindings.TryBind(lobby, B, b, 1) && lobby.AdmittedCount == 3,
            "same Steam identity restores the reserved slot");

        string previous = B;
        for (int i = 0; i < 40; i++)
        {
            Check(bindings.Release(lobby, b) == previous, "release finds original Steam ID " + i);
            Check(bindings.Count == 2 && lobby.AdmittedCount == 2 && lobby.SlotOf(previous) == -1,
                "definitive departure releases both tables " + i);
            Check(bindings.Release(lobby, b) == "" && bindings.Count == 2, "release is idempotent " + i);
            string next = (76561198000000100UL + (ulong)i).ToString(CultureInfo.InvariantCulture);
            lobby.SetLobbyMembers(new string[] { Host, next, C, D });
            Check(!bindings.TryBind(lobby, next, c, 1), "cannot impersonate another participant " + i);
            Check(bindings.Count == 2 && lobby.AdmittedCount == 2 && lobby.SlotOf(next) == -1,
                "failed identity check allocates no SDK slot " + i);
            b = Guid.NewGuid();
            Check(bindings.TryBind(lobby, next, b, 1), "new member can take released seat " + i);
            Check(bindings.Count == 3 && lobby.AdmittedCount == 3, "repeated churn remains bounded " + i);
            Check(!SteamRejoinRules.Contains(bindings.RecoveryMembers, previous), "old member loses rejoin grant " + i);
            previous = next;
        }
        Check(bindings.Release(lobby, Guid.Empty) == "", "empty release is harmless");
        SteamLobbySession unavailable = new SteamLobbySession(false);
        SteamParticipantBindings empty = new SteamParticipantBindings();
        Check(!empty.TryBind(unavailable, B, Guid.NewGuid(), 1)
            && empty.Count == 0 && unavailable.AdmittedCount == 0, "failed SDK admission has no binding");
        lobby.Leave("test");
        bindings.Clear();
        Check(bindings.Count == 0 && lobby.AdmittedCount == 0, "session teardown clears both tables");
    }

    private static void RecoveryPolicy()
    {
        string roster = B + "," + C + "," + D;
        Check(SteamRejoinRules.CanJoin(true, "lobby", "", B), "open foyer accepts a new member");
        foreach (string phase in new string[] { "in_run", "returning" })
        {
            Check(SteamRejoinRules.CanJoin(false, phase, roster, C), "original member can rejoin " + phase);
            Check(!SteamRejoinRules.CanJoin(false, phase, roster, Host), "outsider cannot rejoin " + phase);
            Check(!SteamRejoinRules.CanJoin(true, phase, "", C), "joinable flag alone cannot open " + phase);
            Check(SteamRejoinRules.SdkJoinable(false, phase, 3), "SDK permits membership restoration " + phase);
            Check(!SteamRejoinRules.SdkJoinable(false, phase, 0), "empty room grants no recovery " + phase);
        }
        foreach (string phase in new string[] { "starting", "publishing", "closing", "", "unexpected" })
            Check(!SteamRejoinRules.CanJoin(true, phase, roster, C)
                && !SteamRejoinRules.SdkJoinable(true, phase, 3), "closed phase " + phase);
        foreach (string malformed in new string[] { B + ",", B + "," + B, B + ",invalid",
            B + "," + C + "," + D + "," + Host, " " + B, B.Substring(1), "", new string('1', 100) })
            Check(!SteamRejoinRules.Contains(malformed, B), "malformed recovery roster refused");
        Check(!SteamRejoinRules.Contains(roster, B.Substring(1)), "no substring identity matches");
        Check(!SteamRejoinRules.SdkJoinable(false, "in_run", 4), "invalid roster size cannot open SDK gate");

        SteamLobbyMetadata meta = new SteamLobbyMetadata();
        meta.Protocol = 75;
        meta.Recovery = 1;
        meta.ContentHash = "A1B2C3D4";
        // 迁移期房间必须带传输能力（v2/t），否则连 transport 那一关都过不去。
        meta.TransportCapability = SteamTransportCapabilities.Sockets;
        meta.HostSteamId = Host;
        meta.SessionLabel = "membership-test";
        meta.Joinable = false;
        SteamLobbySession client = new SteamLobbySession(true);
        int gen = client.BeginJoinLobby("109775241000000001");
        Check(!client.HandleLobbyEnter(gen, true, client.CurrentLobbyId, meta.Serialize(), 4, 75, 1,
            meta.ContentHash, SteamTransportCapabilities.Sockets).OpenTransport, "closed metadata is rejected without authority-verified recovery");
        gen = client.BeginJoinLobby("109775241000000001");
        Check(client.HandleLobbyEnter(gen, true, client.CurrentLobbyId, meta.Serialize(), 4, 75, 1,
            meta.ContentHash, SteamTransportCapabilities.Sockets, true).OpenTransport, "verified recovery passes the closed-metadata gate");
        gen = client.BeginJoinLobby("109775241000000001");
        Check(!client.HandleLobbyEnter(gen, true, client.CurrentLobbyId, meta.Serialize(), 4, 74, 1,
            meta.ContentHash, SteamTransportCapabilities.Sockets, true).OpenTransport, "recovery never bypasses protocol compatibility");
        gen = client.BeginJoinLobby("109775241000000001");
        Check(!client.HandleLobbyEnter(gen, true, client.CurrentLobbyId, meta.Serialize(), 5, 75, 1,
            meta.ContentHash, SteamTransportCapabilities.Sockets, true).OpenTransport, "recovery never bypasses room capacity");
    }

    public static int Main()
    {
        try
        {
            Bindings();
            RecoveryPolicy();
            Console.WriteLine("STEAM_MEMBERSHIP PASS checks=" + checks + " transport=offline");
            return 0;
        }
        catch (Exception error)
        {
            Console.WriteLine("STEAM_MEMBERSHIP FAIL check=" + checks + " " + error.Message);
            return 1;
        }
    }
}
