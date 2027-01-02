using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int checks;
        private static void Check(bool condition, string message)
        { checks++; if (!condition) throw new Exception("FAIL " + message); Console.WriteLine("PASS " + message); }
        private static EtgMultiplayerPlugin Fresh(bool target)
        {
            GameManager.Instance = new GameManager { IsFoyer = true };
            Foyer.DoMainMenu = true; Time.frameCount = 10; Time.unscaledTime = 10;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin {
                networkMenuView = NetworkMenuView.Connecting, link = LinkState.Connecting,
                steamLobby = new SteamLobby { Phase = SteamLobbyPhase.Idle }, linkError = "old error"
            };
            Instance = plugin;
            if (target) plugin.SetManualPeer(new PeerHandle { value = 101 });
            plugin.availableClientJournal = new ClientRecoveryJournal { address = "101" };
            plugin.availableHostCheckpoint = new SavedInput { money = 900 };
            plugin.PrepareClientRecovery(new PeerHandle { value = 101 });
            return plugin;
        }
        private void SeedRecoveryWork()
        {
            continuingHostCheckpoint = availableHostCheckpoint;
            clientHostCheckpoint = new SavedInput();
            hostContinuationPending = hostContinuationPrepared = hostSelectingCharacter = true;
            clientHostResumeRequired = clientHostResumePrepared = clientHostResumeApplied = clientHostSelectingCharacter = true;
            clientRecoveryRequired = clientRecoveryApplied = recoverySelectingCharacter = true;
            clientRecoveryInventoryPrepared = clientRecoveryArkFactoryReset = true;
            clientRecoveryCompletedEpoch = clientHostResumeCompletedEpoch = 37;
            clientGunSoulRecoverySequence = 37;
            clientHostTransfer = Guid.NewGuid(); clientHostReceiver = new object(); checkpointGenerationContext = new object();
            clientRecoveryHandshake = new object(); clientInventoryPreparation = new object();
            activeCheckpointNativeRestore = hostCheckpointNativeRestore = clientCheckpointNativeRestore = new object();
            checkpointNativeRestores.Add(1, activeCheckpointNativeRestore);
            clientJournalRestores.Add(1, new object()); clientRecoveryCompletions.Add(1, new object());
            recoveryProtectedPlayer = GameManager.Instance.PrimaryPlayer;
            recoveryProtectedPlayer.inputs.Add(RecoveryInput); recoveryProtectedPlayer.inputs.Add("other-owner");
            recoveryProtectedPlayer.healthHaver.PreventAllDamage = true;
        }
        private void CheckRetired()
        {
            Check(pendingClientJournal == null && !clientRecoveryRequired && !clientRecoveryApplied
                && !recoverySelectingCharacter && clientRecoveryCompletedEpoch == 0 && clientGunSoulRecoverySequence == 0,
                "cancel retires pending client recovery");
            Check(continuingHostCheckpoint == null && clientHostCheckpoint == null && !hostContinuationPending
                && !hostContinuationPrepared && !hostSelectingCharacter && !clientHostResumeRequired
                && !clientHostResumePrepared && !clientHostResumeApplied && !clientHostSelectingCharacter
                && clientHostReceiver == null && clientHostTransfer == Guid.Empty && clientHostResumeCompletedEpoch == 0
                && checkpointGenerationContext == null && clientRecoveryHandshake == null,
                "cancel retires host continuation work");
            Check(activeCheckpointNativeRestore == null && hostCheckpointNativeRestore == null && clientCheckpointNativeRestore == null
                && checkpointNativeRestores.Count == 0 && clientJournalRestores.Count == 0 && clientRecoveryCompletions.Count == 0
                && !clientRecoveryInventoryPrepared && !clientRecoveryArkFactoryReset && clientInventoryPreparation == null,
                "cancel retires restore attempts and preparation");
        }
        private void CheckSaved(ClientRecoveryJournal journal, SavedInput checkpoint)
        {
            Check(ReferenceEquals(availableClientJournal, journal) && ReferenceEquals(availableHostCheckpoint, checkpoint)
                && !journal.ended && !checkpoint.ended && journal.inventory.money == 800 && checkpoint.money == 900
                && diskWrites == 0 && endWrites == 0, "cancel preserves available saves without disk or end writes");
        }
        private void StartFreshRoom()
        {
            hosting = true; Foyer.DoMainMenu = false;
            GameManager.Instance.IsFoyer = true;
            foyerPartyDoor = new FoyerGungeonDoor();
            Peer next = new Peer { handle = new PeerHandle { value = 202 }, participantId = Guid.NewGuid(),
                assignedSlot = 1, contentVerified = true, hasIdentity = true, hasPos = true,
                floor = 0, lastPacketTime = Time.unscaledTime, netPos = Vector2.zero };
            peers.Add(next.handle, next); participants.Add(next.participantId, next); remotePlayers.Add(1, next);
            TickFoyerLobby(0.1f);
            byte[] arrived = BuildPacket(0, 1, Vector3.zero);
            Array.Copy(BitConverter.GetBytes(lobbyEpoch), 0, arrived, 8, 4);
            AcceptFoyerReady(arrived, next.handle); TickFoyerLobby(0.1f);
            Check(LobbyExclusiveWorkClear() && LobbyAdmissionsClear() && lobbyMembers == 3 && lobbyReady == 3,
                "cancel permits a new room through actual exclusive and admission gates");
            RequestLobbyStart();
            Check(lobbyStage == 1 && lobbyAcks == 1 && starts == 0, "new room reaches actual prepare gate");
            byte[] ack = BuildPacket(0, 1, Vector3.zero);
            Array.Copy(BitConverter.GetBytes(lobbyEpoch), 0, ack, 8, 4);
            Array.Copy(BitConverter.GetBytes(lobbyStartId), 0, ack, 12, 4);
            AcceptLobbyAck(ack, next.handle); TickFoyerLobby(0.1f);
            Check(lobbyStage == 2 && starts == 0, "new room countdown follows accepted prepare ACK");
            Time.unscaledTime += 3.1f; next.lastPacketTime = Time.unscaledTime; TickFoyerLobby(0.1f);
            Check(starts == 1 && sessionStarted, "new room reaches StartSession endpoint after real commit gates");
        }
        private static void PendingCancel()
        {
            EtgMultiplayerPlugin client = Fresh(true);
            ClientRecoveryJournal journal = client.availableClientJournal; SavedInput checkpoint = client.availableHostCheckpoint;
            Check(client.pendingClientJournal == journal && client.mySlot == 0 && !client.sessionStarted
                && !client.LobbyExclusiveWorkClear(), "real preparation blocks departure before admission");
            client.BackFromNetworkMenu();
            client.CheckRetired(); client.CheckSaved(journal, checkpoint);
            Check(!client.HasManualPeer && !client.IsClient && !client.hosting && !client.sessionStarted && client.combatResets == 1
                && client.networkMenuView == NetworkMenuView.Join && client.linkError == "", "cancel resets pre-admission session and returns to Join");
            Check(client.sent.Count == NativeLeaveSendCount && client.destinations.TrueForAll(peer => peer.value == 101),
                "cancel sends leave to configured host even before local admission");
            client.StartFreshRoom();
        }
        private static void AdmittedCancel()
        {
            foreach (bool inRun in new[] { false, true })
            {
                EtgMultiplayerPlugin client = Fresh(true);
                EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true, sessionStarted = inRun };
                Peer seat = new Peer { participantId = client.participantId, assignedSlot = 1,
                    handle = new PeerHandle { value = 303 }, contentVerified = true, recoveryRequired = true };
                host.peers.Add(seat.handle, seat); host.participants.Add(seat.participantId, seat); host.remotePlayers.Add(1, seat);
                host.playerVitals.Add(1, 17); host.coopLives.Add(1, 9); host.statsSlotOwners.Add(1, 1);
                host.hitHistories.Add(seat, 1); host.statsLastSentRevision.Add(seat.participantId, 2);
                PickupOutcome outcome = new PickupOutcome(); outcome.acknowledged.Add(seat.participantId); host.pickupOutcomes.Add(1, outcome);
                byte[] assignment = host.BuildSlotAssignment(seat);
                Check(TeamEntryWire.Valid(assignment, ProtocolRevision), "actual assignment codec accepts seeded admitted seat");
                client.FixtureApplySlotAssignment(assignment);
                Check(client.mySlot == 1 && client.clientRecoveryRequired && client.pendingClientJournal != null,
                    "actual assignment branch admits recovery-required participant");
                client.SeedRecoveryWork();
                Peer retained = new Peer { participantId = Guid.NewGuid(), recoveryRequired = true, hostResumeRequired = true, hostResumeSender = new object() };
                client.participants.Add(retained.participantId, retained);
                ClientRecoveryJournal journal = client.availableClientJournal; SavedInput checkpoint = client.availableHostCheckpoint;
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                client.sendEndpoint = delegate(byte[] packet, PeerHandle target) {
                    Check(client.HasManualPeer && client.mySlot == 1 && client.combatResets == 0
                        && client.pendingClientJournal == journal && target.value == 101,
                        "admitted leave sends before session and recovery clear");
                    Check(packet.Length == PacketSize && BitConverter.ToUInt32(packet, 0) == Magic && packet[4] == MsgLeaveSession,
                        "cancel emits real leave packet header");
                    host.FixtureDispatchHostLeave(packet, seat.handle);
                };
                client.BackFromNetworkMenu();
                Check(client.sent.Count == NativeLeaveSendCount && host.peers.Count == 0 && host.participants.Count == 0
                    && host.remotePlayers.Count == 0 && host.playerVitals.Count == 0 && host.coopLives.Count == 0
                    && host.hitHistories.Count == 0 && host.statsSlotOwners.Count == 0 && host.statsLastSentRevision.Count == 0
                    && outcome.acknowledged.Count == 0 && host.peerSeatsReleased == 1,
                    "cancel leave receiver releases admitted seat and slot state");
                Check(host.peerLeaveRequests == NativeLeaveSendCount - 1, "duplicate leave packets do not release seat twice");
                client.CheckRetired(); client.CheckSaved(journal, checkpoint);
                Check(!retained.recoveryRequired && !retained.hostResumeRequired && retained.hostResumeSender == null,
                    "retirement clears retained peer work before peer table removal");
                Check(client.recoveryProtectedPlayer == null && !player.inputs.Contains(RecoveryInput)
                    && player.inputs.Contains("other-owner") && !player.healthHaver.PreventAllDamage,
                    "cancel releases only recovery protection");
            }
        }
        private static void SteamCancel()
        {
            foreach (bool browser in new[] { false, true })
                foreach (bool target in new[] { false, true })
                    foreach (bool joining in new[] { true, false })
                    {
                        EtgMultiplayerPlugin client = Fresh(target); client.SeedRecoveryWork();
                        client.hosting = !target; client.sessionStarted = true;
                        client.connectionFromBrowser = browser; client.steamJoining = joining;
                        client.steamJoinLobbyTarget = "old-lobby";
                        client.steamLobby = joining ? null : new SteamLobby {
                            CurrentLobbyId = "old-lobby", Phase = SteamLobbyPhase.SessionHandshake };
                        client.BackFromNetworkMenu(); client.CheckRetired();
                        Check(client.steamLeaves == 1, joining
                            ? "Steam joining without lobby still cancels native join"
                            : "Steam existing lobby without joining still leaves native lobby");
                        Check(!client.steamJoining && client.steamJoinLobbyTarget == ""
                            && (client.steamLobby == null || client.steamLobby.CurrentLobbyId == "") && !client.connectionFromBrowser
                            && client.networkMenuView == (browser ? NetworkMenuView.SteamBrowser : NetworkMenuView.Join),
                            "Steam cancel clears join target and returns to originating UI");
                        Check(client.events.IndexOf("reset") < client.events.IndexOf("steam")
                            && client.events.IndexOf("steam") < client.events.IndexOf("view")
                            && client.sent.Count == (target ? NativeLeaveSendCount : 0), "Steam cancellation follows local reset and precedes UI return");
                        int resets = client.combatResets; client.BackFromNetworkMenu();
                        Check(client.combatResets == resets && client.steamLeaves == 1, "same-frame Back remains idempotent");
                    }
        }
        private static void OtherPages()
        {
            foreach (NetworkMenuView view in new[] { NetworkMenuView.Closed, NetworkMenuView.Choose, NetworkMenuView.Join,
                NetworkMenuView.Steam, NetworkMenuView.SteamCreate, NetworkMenuView.SteamBrowser })
            {
                EtgMultiplayerPlugin client = Fresh(true); client.networkMenuView = view;
                client.formOrigin = NetworkMenuView.Choose;
                if (view == NetworkMenuView.SteamCreate) client.steamLobby.Phase = SteamLobbyPhase.CreatingLobby;
                Foyer.DoMainMenu = false; client.SeedRecoveryWork();
                ClientRecoveryJournal journal = client.pendingClientJournal;
                client.BackFromNetworkMenu();
                NetworkMenuView expected = view == NetworkMenuView.Choose || view == NetworkMenuView.Closed
                    ? NetworkMenuView.Closed : NetworkMenuView.Choose;
                Check(client.combatResets == 0 && client.sent.Count == 0 && client.HasManualPeer
                    && client.pendingClientJournal == journal && client.clientRecoveryRequired && client.networkMenuView == expected,
                    "non-Connecting navigation preserves session and recovery " + view);
            }
            foreach (NetworkMenuView origin in new[] { NetworkMenuView.SteamBrowser, NetworkMenuView.Steam })
            foreach (NetworkMenuView form in new[] { NetworkMenuView.Join, NetworkMenuView.SteamCreate })
            {
                EtgMultiplayerPlugin client = Fresh(true);
                client.networkMenuView = form;
                client.formOrigin = origin;
                client.BackFromNetworkMenu();
                Check(client.networkMenuView == origin, "Back from " + form + " restores " + origin);
            }
            EtgMultiplayerPlugin pending = Fresh(true);
            pending.networkMenuView = NetworkMenuView.Choose;
            pending.steamLobby.Phase = SteamLobbyPhase.CreatingLobby;
            pending.BackFromNetworkMenu();
            Check(pending.networkMenuView == NetworkMenuView.Choose, "quick host cannot exit before callback");
            pending.steamLobby.Phase = SteamLobbyPhase.Idle;
            pending.BackFromNetworkMenu();
            Check(pending.networkMenuView == NetworkMenuView.Closed, "Back works as soon as quick host becomes idle");
        }
        private static void ReconnectKeepsWork()
        {
            EtgMultiplayerPlugin client = Fresh(true); client.sessionStarted = true; client.SeedRecoveryWork();
            client.mySlot = 1; ClientRecoveryJournal journal = client.pendingClientJournal;
            SavedInput checkpoint = client.continuingHostCheckpoint;
            client.ResetCurrentClientForReconnect();
            Check(client.pendingClientJournal == journal && client.continuingHostCheckpoint == checkpoint
                && client.clientRecoveryRequired && client.hostContinuationPending && client.clientHostResumeRequired
                && client.clientJournalRestores.Count == 1 && client.checkpointNativeRestores.Count == 1
                && client.HasManualPeer && client.sessionStarted && client.combatResets == 0 && client.endWrites == 0,
                "ordinary reconnect retains active recovery work");
            Check(client.mySlot == 0 && client.link == LinkState.Connecting && client.protections == 1
                && client.clientRecoveryHandshake == null, "ordinary reconnect rotates connection and reapplies protection");
        }
        public static int Main()
        {
            try
            {
                AdmittedCancel(); PendingCancel(); SteamCancel(); OtherPages(); ReconnectKeepsWork();
                Console.WriteLine("CANCEL_JOIN_RECOVERY checks=" + checks + " failures=0 boundary=PRODUCT_METHODS_SERVICE_ENDPOINTS");
                return 0;
            }
            catch (Exception error)
            { Console.Error.WriteLine(error.Message.StartsWith("FAIL ") ? error.Message : "INFRA " + error); return error.Message.StartsWith("FAIL ") ? 1 : 2; }
        }
    }
}
