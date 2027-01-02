using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin FreshSession(bool host, bool started)
        {
            EtgMultiplayerPlugin plugin = Fresh(!host);
            plugin.SeedRecoveryWork();
            plugin.steamNoticeCore.Show("old notice", 0f, 90f);
            plugin.hosting = host; plugin.sessionStarted = started; plugin.sessionEpoch = 37;
            plugin.activeTransport = plugin.udpTransport; plugin.activeTransportKind = TransportKind.Udp;
            plugin.networkMenuView = NetworkMenuView.Steam; plugin.connectionState.SetLink(LinkState.Connected);
            plugin.steamJoining = false; plugin.steamJoinLobbyTarget = "";
            plugin.steamLobby.Phase = SteamLobbyPhase.Idle;
            plugin.steamLobby.CurrentLobbyId = "";
            plugin.clientTeamEntryGranted = true;
            return plugin;
        }
        private void CheckRecoveryRetired()
        {
            Check(pendingClientJournal == null && continuingHostCheckpoint == null && clientHostCheckpoint == null
                && !hostContinuationPending && !hostContinuationPrepared && !hostSelectingCharacter
                && !clientRecoveryRequired && !clientRecoveryApplied && !recoverySelectingCharacter
                && !clientHostResumeRequired && !clientHostResumePrepared && !clientHostResumeApplied && !clientHostSelectingCharacter
                && clientHostReceiver == null && clientHostTransfer == Guid.Empty && checkpointGenerationContext == null
                && clientRecoveryHandshake == null && clientRecoveryCompletedEpoch == 0 && clientHostResumeCompletedEpoch == 0
                && activeCheckpointNativeRestore == null && hostCheckpointNativeRestore == null && clientCheckpointNativeRestore == null
                && checkpointNativeRestores.Count == 0 && clientJournalRestores.Count == 0 && clientRecoveryCompletions.Count == 0
                && !clientRecoveryInventoryPrepared && !clientRecoveryArkFactoryReset && clientInventoryPreparation == null
                && recoveryProtectedPlayer == null, "replacement or stop retires old recovery work");
        }
        private void ObserveTeardown(string expectedReason, ClientRecoveryJournal journal, SavedInput checkpoint, PlayerController player)
        {
            steamLeaveEndpoint = delegate(string reason) {
                Check(reason == expectedReason, "shared leave keeps caller teardown reason");
                Check(!HasManualPeer && !hosting && !sessionStarted && sessionEpoch == 0 && peers.Count == 0,
                    "shared Steam teardown enters after session flags clear");
                CheckRecoveryRetired();
                Check(ReferenceEquals(journal, availableClientJournal) && ReferenceEquals(checkpoint, availableHostCheckpoint)
                    && !journal.ended && !checkpoint.ended && diskWrites == 0 && endWrites == 0,
                    "replacement or stop preserves available recovery without ending or writing saves");
                Check(!player.inputs.Contains(RecoveryInput) && player.inputs.Contains("other-owner")
                    && !player.healthHaver.PreventAllDamage, "shared leave releases only recovery protection");
            };
        }
        private void CheckSteamCleared()
        {
            Check(steamLeaves == 1 && !steamJoining && steamJoinLobbyTarget == ""
                && steamNoticeCore.Text == "" && steamNoticeCore.Until == 0 && steamLobby.CurrentLobbyId == "",
                "shared leave clears Steam attempt and notice state");
        }
        private static void RejectedEntries()
        {
            foreach (bool host in new[] { false, true })
                foreach (string scenario in new[] { "invalid-address", "invalid-port", "listen-failed", "missing-adapter", "invalid-handle", "active-Steam" })
                {
                    EtgMultiplayerPlugin plugin = FreshSession(host, true);
                    string address = "127.0.0.1:202";
                    if (scenario == "invalid-address") address = "not an address";
                    if (scenario == "invalid-port") address = "127.0.0.1:0";
                    if (scenario == "listen-failed") plugin.listenFailed = true;
                    if (scenario == "missing-adapter") plugin.udpTransport = null;
                    if (scenario == "invalid-handle") plugin.udpTransport.invalidHandle = true;
                    if (scenario == "active-Steam") { plugin.activeTransportKind = TransportKind.Steam; plugin.activeTransport = new object(); }
                    object transport = plugin.activeTransport;
                    ClientRecoveryJournal journal = plugin.pendingClientJournal;
                    Guid admission = plugin.admissionAttemptId;
                    bool accepted = plugin.BeginClientConnection(UdpConnectTarget.Parse(address, plugin.cfgRemotePort.Value));
                    Check(plugin.sent.Count == 0 && plugin.combatResets == 0 && plugin.steamLeaves == 0
                        && plugin.hosting == host && plugin.HasManualPeer == !host && plugin.sessionStarted
                        && plugin.sessionEpoch == 37 && plugin.pendingClientJournal == journal
                        && plugin.clientJournalRestores.Count == 1 && plugin.hostContinuationPending
                        && plugin.admissionAttemptId == admission && plugin.ipField == "original address"
                        && plugin.steamNoticeCore.Text == "old notice" && plugin.steamNoticeCore.Until == 90f
                        && ReferenceEquals(plugin.activeTransport, transport), "rejected entry preserves old session before any leave");
                    Check(!accepted && !string.IsNullOrEmpty(plugin.linkError), "invalid or active Steam entry is rejected " + scenario);
                }
        }
        private static void SameTargetEntries()
        {
            EtgMultiplayerPlugin plugin = FreshSession(false, true);
            ClientRecoveryJournal journal = plugin.pendingClientJournal;
            SavedInput checkpoint = plugin.continuingHostCheckpoint;
            Guid admission = plugin.admissionAttemptId, participant = plugin.participantId, wire = plugin.wireSessionId;
            Check(plugin.BeginClientConnection(UdpConnectTarget.Parse("127.0.0.1:101", 7777)), "same target reconnect is accepted");
            Check(plugin.sent.Count == 0 && plugin.combatResets == 0 && plugin.steamLeaves == 0
                && plugin.persistCalls == 1 && plugin.sessionStarted && plugin.sessionEpoch == 37
                && plugin.pendingClientJournal == journal && plugin.continuingHostCheckpoint == checkpoint
                && plugin.clientJournalRestores.Count == 1 && plugin.checkpointNativeRestores.Count == 1
                && plugin.clientRecoveryRequired && plugin.hostContinuationPending
                && plugin.participantId == participant && plugin.wireSessionId == wire,
                "same target reconnect preserves session and recovery through actual reset");
            Check(plugin.admissionAttemptId != admission && plugin.HasManualPeer && plugin.manualPeer.value == 101
                && plugin.link == LinkState.Connecting && plugin.protections == 1 && plugin.clientRecoveryHandshake == null,
                "same target reconnect rotates admission and reapplies recovery endpoint");
            plugin = FreshSession(false, false);
            Check(plugin.BeginClientConnection(UdpConnectTarget.Parse("127.0.0.1:101", 7777)), "same target pre-run retry is accepted");
            Check(plugin.sent.Count == 0 && plugin.combatResets == 0 && plugin.steamLeaves == 0 && plugin.persistCalls == 0
                && plugin.HasManualPeer && plugin.manualPeer.value == 101 && !plugin.sessionStarted
                && plugin.pendingClientJournal == plugin.availableClientJournal && plugin.link == LinkState.Connecting,
                "same target pre-run retry prepares without retiring network session");
        }
        private static void ReplaceClient()
        {
            foreach (bool newSavedTarget in new[] { false, true })
            {
                EtgMultiplayerPlugin client = FreshSession(false, true);
                EtgMultiplayerPlugin oldHost = new EtgMultiplayerPlugin { hosting = true, sessionStarted = true };
                Peer seat = new Peer { handle = new PeerHandle { value = 303 }, participantId = client.participantId,
                    assignedSlot = 1, contentVerified = true, recoveryRequired = true };
                oldHost.peers.Add(seat.handle, seat); oldHost.participants.Add(seat.participantId, seat); oldHost.remotePlayers.Add(1, seat);
                CoopLife departing = new CoopLife { identity = seat.participantId, lifeRevision = 9u, deaths = 2, downed = true };
                oldHost.playerVitals.Add(1, 17); oldHost.coopLives.Add(1, departing); oldHost.statsSlotOwners.Add(1, 1);
                oldHost.hitHistories.Add(seat, 1); oldHost.statsLastSentRevision.Add(seat.participantId, 2);
                client.FixtureApplySlotAssignment(oldHost.BuildSlotAssignment(seat));
                ClientRecoveryJournal oldPending = client.pendingClientJournal;
                if (newSavedTarget) client.availableClientJournal = new ClientRecoveryJournal { address = "202" };
                client.ObserveTeardown("replace-session", client.availableClientJournal, client.availableHostCheckpoint, GameManager.Instance.PrimaryPlayer);
                client.sendEndpoint = delegate(byte[] packet, PeerHandle target) {
                    Check(client.HasManualPeer && client.manualPeer.value == 101 && client.sessionStarted
                        && client.combatResets == 0 && client.pendingClientJournal == oldPending && target.value == 101,
                        "replacement notifies old host before reset and rebinding");
                    Check(packet.Length == PacketSize && BitConverter.ToUInt32(packet, 0) == Magic && packet[4] == MsgLeaveSession,
                        "replacement emits real leave packet");
                    oldHost.FixtureDispatchHostLeave(packet, seat.handle);
                };
                GameManager localManager = GameManager.Instance;
                Check(client.BeginClientConnection(UdpConnectTarget.Parse(" 127.0.0.1:202 ", 7777)), "different target client connection is accepted");
                // #1214 retires the old life, retaining only an unowned revision fence for this slot.
                CoopLife fence;
                Check(client.sent.Count == NativeLeaveSendCount && oldHost.peers.Count == 0 && oldHost.participants.Count == 0
                    && oldHost.remotePlayers.Count == 0 && oldHost.playerVitals.Count == 0
                    && oldHost.coopLives.Count == 1 && oldHost.coopLives.TryGetValue(1, out fence)
                    && !ReferenceEquals(fence, departing) && RecoveryLifeSame(fence, new CoopLife { lifeRevision = 10u })
                    && oldHost.statsSlotOwners.Count == 0 && oldHost.hitHistories.Count == 0 && oldHost.statsLastSentRevision.Count == 0
                    && oldHost.peerSeatsReleased == 1, "replacement releases old host seat through leave receiver");
                Check(client.HasManualPeer && client.manualPeer.value == 202 && !client.hosting && !client.sessionStarted
                    && client.combatResets == 1 && client.link == LinkState.Connecting && client.ipField == "127.0.0.1:202"
                    && client.pendingClientJournal == (newSavedTarget ? client.availableClientJournal : null),
                    "replacement prepares only new target after old recovery retirement");
                client.CheckSteamCleared();
                Check(client.networkMenuView == NetworkMenuView.Steam && client.panelOpen && localManager.menuLoads == 0,
                    "replacement preserves caller UI without loading menu");
            }
        }
        private static void HostExit(string entry, bool inRun, bool notify)
        {
            EtgMultiplayerPlugin host = FreshSession(true, inRun);
            if (entry != "replace")
            {
                host.activeTransportKind = TransportKind.Steam; host.activeTransport = new object();
                host.steamLobby.Phase = SteamLobbyPhase.SessionHandshake;
                host.steamLobby.CurrentLobbyId = "old-lobby";
            }
            GameManager localManager = GameManager.Instance;
            PlayerController localPlayer = localManager.PrimaryPlayer;
            Dictionary<int, EtgMultiplayerPlugin> recipients = new Dictionary<int, EtgMultiplayerPlugin>();
            Dictionary<int, GameManager> managers = new Dictionary<int, GameManager>();
            for (int slot = 1; slot <= 2; slot++)
            {
                EtgMultiplayerPlugin client = FreshSession(false, inRun);
                recipients.Add(300 + slot, client); managers.Add(300 + slot, GameManager.Instance);
                GameManager.Instance.IsPaused = inRun;
                Peer seat = new Peer { handle = new PeerHandle { value = 300 + slot }, participantId = client.participantId,
                    assignedSlot = slot, contentVerified = true, recoveryRequired = true };
                host.peers.Add(seat.handle, seat); host.participants.Add(seat.participantId, seat); host.remotePlayers.Add(slot, seat);
            }
            host.peers.Add(new PeerHandle { value = 399 }, new Peer { assignedSlot = 0 });
            GameManager.Instance = localManager; Instance = host; Foyer.DoMainMenu = !inRun;
            string reason = entry == "replace" ? "replace-session" : entry == "panel" ? "panel-stop" : "team-leave";
            host.ObserveTeardown(reason, host.availableClientJournal, host.availableHostCheckpoint, localPlayer);
            host.sendEndpoint = delegate(byte[] packet, PeerHandle target) {
                Check(host.hosting && !host.HasManualPeer && host.combatResets == 0 && host.hostContinuationPending
                    && recipients.ContainsKey(target.value), "host notifies assigned peers before local retirement");
                Check(packet.Length == PacketSize && packet[4] == MsgLeaveSession, "host emits real leave packet");
                GameManager.Instance = managers[target.value]; Instance = recipients[target.value];
                try { recipients[target.value].FixtureDispatchClientLeave(packet); }
                finally { GameManager.Instance = localManager; Instance = host; }
            };
            if (entry == "replace") Check(host.BeginClientConnection(UdpConnectTarget.Parse("127.0.0.1:202", 7777)), "host to client replacement accepted");
            else if (entry == "panel")
            {
                GUILayout.click = false; GUILayout.buttonCalls = 0; host.ProjectionDrawPanelStopButton();
                Check(host.hosting && host.sent.Count == 0 && host.combatResets == 0 && GUILayout.buttonCalls == 1,
                    "panel stop projection waits for button click");
                GUILayout.click = true; host.ProjectionDrawPanelStopButton();
            }
            else host.CloseTeamRoom("requested close", notify);
            Check(host.sent.Count == (notify ? 2 * NativeLeaveSendCount : 0), "host exit notifies every assigned peer only when requested");
            foreach (KeyValuePair<int, EtgMultiplayerPlugin> pair in recipients)
            {
                EtgMultiplayerPlugin client = pair.Value;
                GameManager manager = managers[pair.Key];
                if (!notify)
                    Check(client.HasManualPeer && client.pendingClientJournal != null && client.combatResets == 0,
                        "silent team close sends no leave to peers");
                else
                {
                    Check(!client.HasManualPeer && !client.sessionStarted && client.combatResets == 1 && client.sent.Count == 0,
                        "assigned peer consumes host leave once without reply loop");
                    client.CheckRecoveryRetired();
                    Check(inRun ? manager.menuLoads == 1 && manager.unpauses == 1 && client.reopenNetworkMenuAfterLeave
                        : manager.menuLoads == 0 && client.networkMenuView == NetworkMenuView.Choose
                            && client.networkMenuStatus.Text == "The host disbanded the team.",
                        "remote host-left keeps native menu destination for current phase");
                }
            }
            Check(host.combatResets == 1 && !host.hosting && !host.sessionStarted
                && host.HasManualPeer == (entry == "replace"), "host exit clears session before optional new binding");
            host.CheckSteamCleared();
            Check(host.panelOpen && localManager.menuLoads == 0 && !host.reopenNetworkMenuAfterLeave,
                "local panel or replacement never loads main menu");
            Check(entry == "close" ? host.networkMenuView == NetworkMenuView.Choose
                    && host.networkMenuStatus.Text == "requested close" && host.linkError == "requested close"
                : host.networkMenuView == NetworkMenuView.Steam && host.networkMenuStatus.Text == "original status",
                "formal close owns UI return while panel and replacement preserve UI");
        }
        private static void PanelRoleGates()
        {
            foreach (bool client in new[] { false, true })
            {
                EtgMultiplayerPlugin plugin = FreshSession(false, false);
                if (!client) plugin.ClearManualPeer();
                GUILayout.click = true; GUILayout.buttonCalls = 0;
                plugin.ProjectionDrawPanelStopButton();
                Check(GUILayout.buttonCalls == 0 && plugin.sent.Count == 0 && plugin.combatResets == 0,
                    "stop button stays inside original host-only active branch");
            }
        }
        public static int RunReplaceStopSessionTests()
        {
            try
            {
                RejectedEntries(); SameTargetEntries(); ReplaceClient();
                foreach (bool inRun in new[] { false, true })
                {
                    HostExit("replace", inRun, true); HostExit("panel", inRun, true);
                    HostExit("close", inRun, true); HostExit("close", inRun, false);
                }
                PanelRoleGates();
                OtherPages();
                Console.WriteLine("REPLACE_STOP_SESSION checks=" + checks + " failures=0 boundary=PRODUCT_METHODS_NAMED_PROJECTIONS_ENDPOINTS");
                return 0;
            }
            catch (Exception error)
            { Console.Error.WriteLine(error.Message.StartsWith("FAIL ") ? error.Message : "INFRA " + error); return error.Message.StartsWith("FAIL ") ? 1 : 2; }
        }
    }
    internal static class ReplaceStopSessionTests
    {
        public static int Main() { return EtgMultiplayerPlugin.RunReplaceStopSessionTests(); }
    }
}
