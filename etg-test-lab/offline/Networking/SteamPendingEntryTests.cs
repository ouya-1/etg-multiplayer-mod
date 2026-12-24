using System;
using Steamworks;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const string PendingLobby = "109775240000000001", PendingHost = "76561198000000001";
        private static int checks;
        private static void Check(bool condition, string message)
        { checks++; if (!condition) throw new Exception("FAIL " + message); Console.WriteLine("PASS " + message); }
        private static EtgMultiplayerPlugin PendingFixture(bool udp)
        {
            GameManager.Instance = new GameManager { IsFoyer = true };
            Foyer.DoMainMenu = true; Time.frameCount = 10; Time.unscaledTime = Time.realtimeSinceStartup = 10;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Instance = plugin;
            plugin.steamLobby = new SteamLobbySession(true);
            plugin.activeTransport = udp ? (object)plugin.udpTransport : plugin.steamSocketsTransport;
            plugin.activeTransportKind = udp ? TransportKind.Udp : TransportKind.Steam;
            plugin.networkMenuView = NetworkMenuView.Connecting;
            plugin.steamJoining = true; plugin.steamJoinLobbyTarget = PendingLobby;
            plugin.availableClientJournal = new ClientRecoveryJournal { address = "202" };
            plugin.availableHostCheckpoint = new SavedInput();
            plugin.pendingClientJournal = plugin.availableClientJournal;
            plugin.peers.Add(new PeerHandle { value = 77 }, new Peer { assignedSlot = 0 });
            plugin.actualSteamMembers.Add(PendingHost);
            plugin.actualSteamMembers.Add(OwnSteamId());
            plugin.steamMembershipSnapshot.AddRange(plugin.actualSteamMembers);
            return plugin;
        }
        private SteamLobbyDecision EnterPendingLobby()
        {
            SteamLobbyMetadata metadata = new SteamLobbyMetadata {
                Protocol = WireProtocol.CompatibilityRevision, Recovery = 1,
                ContentHash = "12345678", HostSteamId = PendingHost, SessionLabel = "fixture",
                Joinable = true, TransportCapability = SteamTransportCapabilities.Sockets
            };
            steamLobbyId = new CSteamID(ulong.Parse(PendingLobby));
            return steamLobby.HandleLobbyEnter(steamOperation, true, PendingLobby, metadata.Serialize(), 2,
                WireProtocol.CompatibilityRevision, 1, metadata.ContentHash, SteamTransportCapabilities.Sockets);
        }
        private void ReachPhase(SteamLobbyPhase phase)
        {
            if (phase == SteamLobbyPhase.CreatingLobby || phase == SteamLobbyPhase.LobbyReady)
            {
                steamOperation = steamLobby.BeginCreateLobby(OwnSteamId());
                if (phase == SteamLobbyPhase.LobbyReady)
                    Check(steamLobby.HandleLobbyCreated(steamOperation, true, PendingLobby), "native lobby creation completes");
            }
            else
            {
                steamOperation = steamLobby.BeginJoinLobby(PendingLobby);
                if (phase != SteamLobbyPhase.JoiningLobby)
                {
                    Check(EnterPendingLobby().OpenTransport, "native metadata accepts expected host and capabilities");
                    if (phase != SteamLobbyPhase.OpeningTransport)
                    {
                        steamLobby.NoteTransportOpened(true, "fixture-connected");
                        if (phase != SteamLobbyPhase.SessionHandshake)
                        {
                            steamLobby.NoteSessionEstablished();
                            if (phase != SteamLobbyPhase.BaselineSync)
                            {
                                steamLobby.NoteBaselineInstalled();
                                if (phase != SteamLobbyPhase.Playing)
                                {
                                    steamLobby.NoteSessionFailure("fixture-disconnect");
                                    if (phase != SteamLobbyPhase.Suspended)
                                    {
                                        double delay;
                                        Check(steamLobby.BeginReconnect(Time.realtimeSinceStartup, out delay), "native retry starts");
                                        if (phase == SteamLobbyPhase.Leaving)
                                        {
                                            for (int attempt = 1; attempt < SteamLobbySession.MaxReconnectAttempts; attempt++)
                                                Check(steamLobby.BeginReconnect(Time.realtimeSinceStartup, out delay), "native retry budget advances");
                                            Check(!steamLobby.BeginReconnect(Time.realtimeSinceStartup, out delay), "native exhausted retry enters leaving");
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            Check(steamLobby.Phase == phase, "real lobby reaches " + phase);
        }
        private void CheckPendingEntries()
        {
            SteamLobbyPhase phase = steamLobby.Phase;
            object adapter = activeTransport;
            TransportKind transport = activeTransportKind;
            ClientRecoveryJournal journal = pendingClientJournal;
            Peer oldPeer = peers[new PeerHandle { value = 77 }];
            Guid admission = admissionAttemptId;
            int generation = steamLobby.OperationGeneration, effects = events.Count;
            string target = steamLobby.CurrentLobbyId, host = steamLobby.HostSteamId;
            Check(!BeginClientConnection(UdpConnectTarget.Parse("127.0.0.1:202", 7777)), "pending Steam rejects actual client entry");
            Check(!UseUdpTransport(), "Steam phase rejects UDP before fastpath");
            Check(linkError == "Leave the current session before using LAN/IP.", "pending join gives existing leave message");
            GUILayout.click = false; GUILayout.buttonCalls = 0;
            ProjectionDrawPanelOpenButton();
            Check(!hosting && GUILayout.buttonCalls == 1, "open projection waits for a real button click");
            GUILayout.click = true;
            ProjectionDrawPanelOpenButton();
            Check(!hosting, "F9 open honors UDP refusal");
            Check(linkError == "Leave the current session before using LAN/IP.", "F9 refusal stays in panel error");
            Check(ReferenceEquals(adapter, activeTransport) && activeTransportKind == transport
                && !HasManualPeer && !sessionStarted && peers.Count == 1
                && ReferenceEquals(peers[new PeerHandle { value = 77 }], oldPeer)
                && pendingClientJournal == journal && admissionAttemptId == admission
                && udpTransport.requests.Count == 0 && sent.Count == 0 && combatResets == 0
                && events.Count == effects && steamLeaves == 0 && ipField == "original address",
                "pending rejection preserves adapter peer recovery and admission");
            Check(steamLobby.Phase == phase && steamLobby.OperationGeneration == generation
                && steamLobby.CurrentLobbyId == target && steamLobby.HostSteamId == host
                && steamJoining && steamJoinLobbyTarget == PendingLobby && panelOpen
                && networkMenuView == NetworkMenuView.Connecting && GameManager.Instance.menuLoads == 0,
                "pending rejection preserves Steam operation and caller UI");
        }
        private static void PhaseMatrix()
        {
            foreach (bool udp in new[] { true, false })
                foreach (SteamLobbyPhase phase in new[] { SteamLobbyPhase.CreatingLobby, SteamLobbyPhase.JoiningLobby,
                    SteamLobbyPhase.LobbyReady, SteamLobbyPhase.OpeningTransport, SteamLobbyPhase.SessionHandshake,
                    SteamLobbyPhase.BaselineSync, SteamLobbyPhase.Playing, SteamLobbyPhase.Suspended,
                    SteamLobbyPhase.Reconnecting, SteamLobbyPhase.Leaving })
                {
                    EtgMultiplayerPlugin plugin = PendingFixture(udp);
                    plugin.ReachPhase(phase); plugin.CheckPendingEntries();
                }
            foreach (bool udp in new[] { true, false })
            {
                EtgMultiplayerPlugin plugin = PendingFixture(udp);
                plugin.steamOperation = plugin.steamLobby.BeginJoinLobby(PendingLobby);
                int observations = 0;
                SteamPendingObservation.Validating = delegate(SteamLobbySession lobby) {
                    Check(ReferenceEquals(lobby, plugin.steamLobby) && lobby.Phase == SteamLobbyPhase.ValidatingMetadata,
                        "validation observation runs after real phase assignment");
                    observations++; plugin.CheckPendingEntries();
                };
                try { Check(plugin.EnterPendingLobby().OpenTransport, "validation continues to normal metadata decision"); }
                finally { SteamPendingObservation.Validating = null; }
                Check(observations == 1 && plugin.steamLobby.Phase == SteamLobbyPhase.OpeningTransport,
                    "validation observation does not replace native transition");
            }
        }
        private static void AttemptSurvivesRefusal(bool cancel)
        {
            EtgMultiplayerPlugin plugin = PendingFixture(true);
            plugin.ReachPhase(SteamLobbyPhase.OpeningTransport);
            Check(plugin.StartSteamClientConnect(ulong.Parse(PendingHost), false), "real Steam first attempt starts");
            SteamConnectFlow.AttemptRecord before;
            Check(plugin.steamSocketsFlow.TryGetActive(out before), "real first attempt has a pending record");
            SteamPeerEvent connected = plugin.steamSocketsTransport.completion;
            plugin.CheckPendingEntries();
            SteamConnectFlow.AttemptRecord after;
            Check(plugin.steamSocketsFlow.TryGetActive(out after) && before.Attempt == after.Attempt
                && before.Operation == after.Operation && before.Host == after.Host && before.Peer.Equals(after.Peer)
                && before.Deadline == after.Deadline && !after.Completed && plugin.steamSocketsTransport.closes == 0,
                "UDP rejection leaves the original Steam attempt intact");
            if (!cancel)
            {
                plugin.steamSocketsTransport.connected = true;
                plugin.HandleSteamSocketsEvent(connected);
                Check(plugin.HasManualPeer && plugin.manualPeer.Equals(connected.Peer)
                    && plugin.activeTransport == plugin.steamSocketsTransport && plugin.activeTransportKind == TransportKind.Steam
                    && plugin.steamSocketsFlow.CompletedCount == 1 && !plugin.steamSocketsFlow.HasActiveAttempt
                    && plugin.steamLobby.Phase == SteamLobbyPhase.SessionHandshake && plugin.steamSocketsBoundHost == ulong.Parse(PendingHost),
                    "refused UDP entry still allows real Steam completion and binding");
                return;
            }
            int oldGeneration = plugin.steamLobby.OperationGeneration;
            plugin.BackFromNetworkMenu();
            Check(plugin.steamLobby.Phase == SteamLobbyPhase.Idle && plugin.steamLobby.CurrentLobbyId == ""
                && plugin.steamLobby.OperationGeneration > oldGeneration && !plugin.steamSocketsFlow.HasActiveAttempt
                && plugin.steamSocketsTransport.closed && plugin.steamSocketsOperation != connected.OperationGeneration
                && plugin.steamSocketsAttemptHost == 0 && plugin.steamSocketsBoundHost == 0,
                "real cancel retires lobby generation and native connection attempt");
            Check(plugin.networkMenuView == NetworkMenuView.Join && !plugin.steamJoining
                && plugin.steamJoinLobbyTarget == "" && plugin.pendingClientJournal == null
                && plugin.availableClientJournal != null && plugin.diskWrites == 0 && plugin.endWrites == 0,
                "real cancel preserves available recovery and returns to Join");
            Check(plugin.BeginClientConnection(UdpConnectTarget.Parse("127.0.0.1:202", 7777)) && plugin.manualPeer.value == 202
                && plugin.activeTransport == plugin.udpTransport && plugin.activeTransportKind == TransportKind.Udp,
                "UDP retry after real cancel selects the new target");
            plugin.HandleSteamSocketsEvent(connected);
            Check(plugin.steamSocketsStaleEvents == 1 && plugin.manualPeer.value == 202
                && plugin.activeTransport == plugin.udpTransport && plugin.steamSocketsFlow.CompletedCount == 0,
                "late old Connected cannot overwrite UDP after real cancel");
        }
        private static void CancelLobbyRequest(bool creating)
        {
            EtgMultiplayerPlugin plugin = PendingFixture(true);
            plugin.ReachPhase(creating ? SteamLobbyPhase.CreatingLobby : SteamLobbyPhase.JoiningLobby);
            int generation = plugin.steamLobby.OperationGeneration;
            plugin.networkMenuView = creating ? NetworkMenuView.SteamCreate : NetworkMenuView.Connecting;
            plugin.BackFromNetworkMenu();
            Check(plugin.steamLobby.Phase == SteamLobbyPhase.Idle && plugin.steamLobby.OperationGeneration > generation,
                "cancel invalidates an unfinished lobby request");
            bool staleAccepted = creating ? plugin.steamLobby.HandleLobbyCreated(generation, true, PendingLobby)
                : plugin.steamLobby.HandleLobbyEnter(generation, true, PendingLobby, "", 2,
                    WireProtocol.CompatibilityRevision, 1, "12345678", SteamTransportCapabilities.Sockets).OpenTransport;
            Check(!staleAccepted && plugin.steamLobby.Phase == SteamLobbyPhase.Idle,
                "late lobby success is rejected by real operation generation");
            GUILayout.click = true; plugin.ProjectionDrawPanelOpenButton();
            Check(plugin.hosting && plugin.activeTransport == plugin.udpTransport && plugin.linkError == "",
                "F9 host open succeeds after actual lobby cancel");
        }
        private static void IdleAndExistingBindings()
        {
            foreach (bool available in new[] { false, true })
                foreach (bool udp in new[] { false, true })
                    foreach (bool panel in new[] { false, true })
                    {
                        EtgMultiplayerPlugin plugin = PendingFixture(udp);
                        plugin.steamLobby = new SteamLobbySession(available);
                        plugin.steamJoining = false; plugin.steamJoinLobbyTarget = "";
                        plugin.steamSocketsTransport.closed = true;
                        if (panel) { GUILayout.click = true; plugin.ProjectionDrawPanelOpenButton(); }
                        else Check(plugin.BeginClientConnection(UdpConnectTarget.Parse("127.0.0.1:202", 7777)), "idle or unavailable accepts UDP join");
                        Check(plugin.activeTransport == plugin.udpTransport && plugin.activeTransportKind == TransportKind.Udp
                            && plugin.hosting == panel && plugin.HasManualPeer == !panel && plugin.linkError == "",
                            "idle or unavailable selects UDP even after closed Steam transport");
                    }
            foreach (string role in new[] { "host", "client", "session" })
            {
                EtgMultiplayerPlugin plugin = PendingFixture(false);
                plugin.hosting = role == "host"; plugin.sessionStarted = role == "session";
                if (role == "client") plugin.SetManualPeer(new PeerHandle { value = 901 });
                object adapter = plugin.activeTransport;
                Check(!plugin.UseUdpTransport() && !plugin.BeginClientConnection(UdpConnectTarget.Parse("127.0.0.1:202", 7777))
                    && plugin.activeTransport == adapter && plugin.peers.Count == 1 && plugin.combatResets == 0,
                    "idle lobby does not bypass existing bound-session transport gate");
                GUILayout.click = true; GUILayout.buttonCalls = 0; plugin.ProjectionDrawPanelOpenButton();
                Check(plugin.hosting == (role == "host") && GUILayout.buttonCalls == (role == "session" ? 1 : 0),
                    "F9 open keeps original role conditions and bound-session refusal");
            }
            EtgMultiplayerPlugin missing = PendingFixture(true);
            missing.udpTransport = null;
            GUILayout.click = true; missing.ProjectionDrawPanelOpenButton();
            Check(!missing.hosting && missing.linkError == "UDP port unavailable.", "F9 missing UDP adapter reports port failure");
        }
        public static int RunSteamPendingEntryTests()
        {
            try
            {
                PhaseMatrix(); AttemptSurvivesRefusal(false); AttemptSurvivesRefusal(true);
                CancelLobbyRequest(false); CancelLobbyRequest(true); IdleAndExistingBindings();
                Console.WriteLine("STEAM_PENDING_ENTRY checks=" + checks + " failures=0");
                return 0;
            }
            catch (Exception error)
            { Console.Error.WriteLine(error.Message.StartsWith("FAIL ") ? error.Message : "INFRA " + error); return error.Message.StartsWith("FAIL ") ? 1 : 2; }
        }
    }
    internal static class SteamPendingEntryTests
    {
        public static int Main() { return EtgMultiplayerPlugin.RunSteamPendingEntryTests(); }
    }
}
