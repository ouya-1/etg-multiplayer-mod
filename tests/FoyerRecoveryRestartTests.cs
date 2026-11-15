using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int checks, failures;
        private sealed class RestoreEvidence { public bool completed, failed = true; }

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }

        private static void ObserveCoopReset(EtgMultiplayerPlugin __instance) { __instance.coopResets++; }
        private static void ObserveCombatReset(EtgMultiplayerPlugin __instance) { __instance.combatResets++; }

        private static EtgMultiplayerPlugin Fresh(bool client, PlayableCharacters character)
        {
            Time.unscaledTime = 10f;
            Foyer.DoMainMenu = false;
            Foyer.Instance = new Foyer();
            List<FoyerCharacterSelectFlag> flags = new List<FoyerCharacterSelectFlag>();
            foreach (PlayableCharacters choice in Enum.GetValues(typeof(PlayableCharacters)))
                flags.Add(new FoyerCharacterSelectFlag {
                    CharacterPrefabPath = CharacterSelectController.GetCharacterPathFromIdentity(choice),
                    IsEevee = choice == PlayableCharacters.Eevee, IsGunslinger = choice == PlayableCharacters.Gunslinger
                });
            UnityEngine.Object.flags = flags.ToArray();
            GameStatsManager.Instance = new GameStatsManager();
            GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController(character) };
            GameManager.LastUsedPlayerPrefab = new PlayerController(character).gameObject;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin {
                IsClient = client, hosting = !client, mySlot = client ? (byte)1 : (byte)0,
                participantId = Guid.NewGuid(), wireSessionId = Guid.NewGuid(), runId = Guid.NewGuid(),
                sessionStarted = true, sessionEpoch = 37, hostFloorCounter = 4, myFloor = 4,
                pendingStartSeen = true, hasPendingRoomSeal = true, followLoadTimer = 2f, startLoadTimer = 2f,
                lobbyEpoch = 25, lobbyMembers = 3, lobbyReady = 3, lobbyAcks = 3, lobbyStage = 2, lobbyFoyerMask = 3,
                teamEntryCommitted = true, clientTeamEntryGranted = true, teamRoomJoined = true,
                link = LinkState.Connected, manualPeer = client ? new PeerHandle { value = 101 } : default(PeerHandle),
                foyerPartyDoor = new FoyerGungeonDoor(), gunslingerRelayPending = true
            };
            Peer peer = new Peer {
                participantId = Guid.NewGuid(), handle = new PeerHandle { value = 101 },
                assignedSlot = client ? 0 : 1, contentVerified = true, hasIdentity = true,
                hasPos = true, floor = 0, lastPacketTime = Time.unscaledTime, binding = 17, connectionGeneration = 9,
                netPos = Vector2.zero, charIdentity = (int)PlayableCharacters.Robot
            };
            plugin.peers.Add(peer.handle, peer);
            plugin.participants.Add(peer.participantId, peer);
            plugin.remotePlayers.Add(peer.assignedSlot, peer);
            plugin.runStats.Add(71); plugin.coopLives.Add(72); plugin.rescueChannels.Add(73);
            Instance = plugin;
            return plugin;
        }

        private Peer Remote() { foreach (Peer peer in peers.Values) return peer; return null; }

        private HostCheckpoint Checkpoint(PlayableCharacters character)
        {
            HostCheckpoint checkpoint = new HostCheckpoint { host = ParticipantForSlot(0) };
            checkpoint.players.Add(mySlot, new CheckpointPlayer {
                identity = participantId, inventory = new RecoveryInventory { character = (byte)character, money = 900 }
            });
            return checkpoint;
        }

        private RestoreEvidence SeedRecovery(PlayableCharacters character)
        {
            RestoreEvidence restore = new RestoreEvidence();
            continuingHostCheckpoint = availableHostCheckpoint = Checkpoint(character);
            hostContinuationPending = hostContinuationPrepared = hostSelectingCharacter = true;
            clientHostCheckpoint = Checkpoint(character);
            clientHostResumeRequired = clientHostResumePrepared = clientHostResumeApplied = clientHostSelectingCharacter = true;
            clientHostTransfer = Guid.NewGuid();
            clientHostReceiver = new object(); checkpointGenerationContext = new object(); clientRecoveryHandshake = new object();
            pendingClientJournal = availableClientJournal = new ClientRecoveryJournal {
                identity = participantId, host = ParticipantForSlot(0), slot = mySlot,
                inventory = new RecoveryInventory { character = (byte)character, money = 800 }
            };
            clientRecoveryRequired = clientRecoveryApplied = recoverySelectingCharacter = true;
            clientRecoveryInventoryPrepared = clientRecoveryArkFactoryReset = true;
            clientInventoryPreparation = new object();
            clientRecoveryCompletedEpoch = clientHostResumeCompletedEpoch = 37;
            activeCheckpointNativeRestore = hostCheckpointNativeRestore = clientCheckpointNativeRestore = restore;
            checkpointNativeRestores.Add(1, restore); clientJournalRestores.Add(1, restore); clientRecoveryCompletions.Add(1, new object());
            Remote().recoveryRequired = Remote().hostResumeRequired = true;
            Remote().hostResumeSender = new object();
            recoveryProtectedPlayer = GameManager.Instance.PrimaryPlayer;
            if (recoveryProtectedPlayer != null)
            {
                recoveryProtectedPlayer.inputs.Add(RecoveryInput);
                recoveryProtectedPlayer.healthHaver.PreventAllDamage = true;
            }
            return restore;
        }

        private void CheckRetired(string label, RestoreEvidence restore, HostCheckpoint checkpoint, ClientRecoveryJournal journal)
        {
            Check(continuingHostCheckpoint == null && !hostContinuationPending && !hostContinuationPrepared && !hostSelectingCharacter,
                "host recovery retired " + label);
            Check(clientHostCheckpoint == null && clientHostReceiver == null && clientHostTransfer == Guid.Empty
                && clientRecoveryHandshake == null && checkpointGenerationContext == null
                && !clientHostResumeRequired && !clientHostResumePrepared && !clientHostResumeApplied && !clientHostSelectingCharacter
                && clientHostResumeCompletedEpoch == 0, "client host continuation retired " + label);
            Check(pendingClientJournal == null && !clientRecoveryRequired && !clientRecoveryApplied && !recoverySelectingCharacter
                && clientRecoveryCompletedEpoch == 0 && !clientRecoveryInventoryPrepared && !clientRecoveryArkFactoryReset
                && clientInventoryPreparation == null, "client journal retired " + label);
            Check(activeCheckpointNativeRestore == null && hostCheckpointNativeRestore == null && clientCheckpointNativeRestore == null
                && checkpointNativeRestores.Count == 0 && clientJournalRestores.Count == 0 && clientRecoveryCompletions.Count == 0,
                "old restore attempts retired " + label);
            Check(!Remote().recoveryRequired && !Remote().hostResumeRequired && Remote().hostResumeSender == null,
                "peer recovery retired " + label);
            Check(ReferenceEquals(availableHostCheckpoint, checkpoint) && ReferenceEquals(availableClientJournal, journal)
                && recoveryError == "old-recovery-failure" && hostCheckpointError == "old-checkpoint-failure"
                && !restore.completed && restore.failed && journal.inventory.money == 800,
                "retirement preserves saved input and failure without declaring recovery success " + label);
        }

        private void CheckMembership(Peer peer, Guid peerIdentity, Guid own, Guid wire, Guid run, PeerHandle connection, string label)
        {
            Check(participantId == own && wireSessionId == wire && runId == run && peers.Count == 1 && participants.Count == 1
                && peer.participantId == peerIdentity
                && remotePlayers.Count == 1 && peers.ContainsKey(peer.handle) && ReferenceEquals(peers[peer.handle], peer)
                && participants.ContainsKey(peer.participantId) && ReferenceEquals(participants[peer.participantId], peer)
                && remotePlayers.ContainsKey(peer.assignedSlot) && ReferenceEquals(remotePlayers[peer.assignedSlot], peer)
                && peer.handle.value == 101 && peer.assignedSlot == (IsClient ? 0 : 1)
                && peer.binding == 17 && peer.connectionGeneration == 9 && peer.contentVerified && peer.hasIdentity
                && manualPeer.Equals(connection) && mySlot == (IsClient ? 1 : 0) && hosting == !IsClient && link == LinkState.Connected,
                "identity connection binding and seat retained " + label);
        }

        private void OpenReturnedLobby()
        {
            TickFoyerLobby(0.1f);
            Check(lobbyReturning && lobbyFoyerMask == 1 && lobbyReady == 1 && lobbyStage == 0,
                "return waits for remote foyer arrival and clears old ready ACK");
            RequestLobbyStart();
            Check(lobbyStage == 0 && starts == 0, "missing remote arrival cannot prepare");
            lobbyFoyerMask |= 2;
            Remote().lastPacketTime = Time.unscaledTime;
            TickFoyerLobby(0.1f);
            Check(!lobbyReturning && lobbyMembers == 3 && lobbyReady == 3 && lobbyAcks == 0 && lobbyStage == 0
                && lobbyEpoch != 25, "real lobby tick rebuilds fresh roster and readiness");
        }

        private static void TestCompletedHost()
        {
            EtgMultiplayerPlugin plugin = Fresh(false, PlayableCharacters.Pilot);
            RestoreEvidence restore = plugin.SeedRecovery(PlayableCharacters.Pilot);
            plugin.hostContinuationPending = plugin.hostContinuationPrepared = plugin.hostSelectingCharacter = false;
            HostCheckpoint checkpoint = plugin.availableHostCheckpoint;
            ClientRecoveryJournal journal = plugin.availableClientJournal;
            Peer peer = plugin.Remote();
            Guid own = plugin.participantId, wire = plugin.wireSessionId, run = plugin.runId, peerIdentity = peer.participantId;
            PeerHandle connection = plugin.manualPeer;
            GameManager manager = GameManager.Instance;
            PlayerController oldPlayer = manager.PrimaryPlayer;
            manager.IsPaused = true;
            manager.onRestart = delegate {
                Check(plugin.coordinatedRestart && !plugin.sessionStarted && plugin.sessionEpoch == 0
                    && plugin.continuingHostCheckpoint == null && !peer.recoveryRequired,
                    "real return retires old run before native QuickRestart endpoint");
            };
            manager.QuickRestart();
            Check(manager.restartCalls == 1 && manager.targetAtRestart == 0 && manager.IsFoyer && !manager.IsPaused
                && manager.TargetQuickRestartLevel == 5 && !plugin.coordinatedRestart && plugin.broadcasts == 1,
                "Harmony native request enters real host coordinated foyer return once");
            Check(!plugin.sessionStarted && plugin.sessionEpoch == 0 && plugin.hostFloorCounter == 0 && plugin.myFloor == 0
                && !plugin.pendingStartSeen && plugin.startLoadTimer == -1 && plugin.followLoadTimer == -1
                && !plugin.hasPendingRoomSeal && !plugin.gunslingerRelayPending && plugin.lobbyStage == 0,
                "return clears old run and lobby transaction state");
            Check(plugin.coopResets == 1 && plugin.combatResets == 1 && plugin.runStats.Count == 0
                && plugin.coopLives.Count == 0 && plugin.rescueChannels.Count == 0,
                "foyer ResetCoopSession executes once through full ResetCombatSession");
            Check(plugin.recoveryProtectedPlayer == null && !oldPlayer.inputs.Contains(RecoveryInput)
                && !oldPlayer.healthHaver.PreventAllDamage, "old recovery protection released by real method");
            plugin.CheckRetired("host", restore, checkpoint, journal);
            plugin.CheckMembership(peer, peerIdentity, own, wire, run, connection, "host");
            plugin.OpenReturnedLobby();
            Check(plugin.LobbyExclusiveWorkClear() && plugin.LobbyAdmissionsClear(), "actual gates clear after host return");
            plugin.RequestLobbyStart();
            Check(plugin.lobbyStage == 1 && plugin.lobbyAcks == 1 && plugin.lobbyStartId != 0 && plugin.starts == 0,
                "real RequestLobbyStart enters prepare after recovery retirement");
            plugin.TickFoyerLobby(0.1f);
            Check(plugin.lobbyStage == 1 && plugin.starts == 0, "prepare still needs remote ACK");
            plugin.lobbyAcks = 3;
            plugin.TickFoyerLobby(0.1f);
            Check(plugin.lobbyStage == 2 && plugin.starts == 0, "real prepare advances to countdown after ACK input");
            Time.unscaledTime += 3.1f; peer.lastPacketTime = Time.unscaledTime;
            plugin.TickFoyerLobby(0.1f);
            Check(plugin.starts == 1 && plugin.sessionStarted, "real commit gates reach new StartSession endpoint");
        }

        private static byte[] RestartPacket(byte sequence)
        { byte[] packet = new byte[PacketSize]; packet[4] = MsgRestartFoyer; packet[6] = sequence; return packet; }

        private static void TestIsolatedRegressions()
        {
            foreach (bool unfinishedPeer in new[] { false, true })
            {
                EtgMultiplayerPlugin plugin = Fresh(false, PlayableCharacters.Pilot);
                if (unfinishedPeer)
                {
                    plugin.Remote().recoveryRequired = true;
                    Check(plugin.LobbyExclusiveWorkClear() && !plugin.LobbyAdmissionsClear(),
                        "isolated unfinished peer blocks admission only");
                }
                else
                {
                    plugin.continuingHostCheckpoint = plugin.availableHostCheckpoint = plugin.Checkpoint(PlayableCharacters.Pilot);
                    Check(!plugin.hostContinuationPending && !plugin.hostContinuationPrepared
                        && !plugin.LobbyExclusiveWorkClear() && plugin.LobbyAdmissionsClear(),
                        "isolated completed checkpoint blocks exclusive work only");
                }
                plugin.RestartToFoyer(); plugin.OpenReturnedLobby();
                plugin.RequestLobbyStart();
                Check(plugin.LobbyExclusiveWorkClear() && plugin.LobbyAdmissionsClear()
                    && plugin.lobbyStage == 1 && plugin.lobbyAcks == 1 && plugin.starts == 0
                    && plugin.peers.Count == 1 && plugin.participants.Count == 1,
                    "isolated old recovery retires and real prepare succeeds peer=" + unfinishedPeer);
            }
        }

        private static void TestClientReturn()
        {
            EtgMultiplayerPlugin plugin = Fresh(true, PlayableCharacters.Robot);
            RestoreEvidence restore = plugin.SeedRecovery(PlayableCharacters.Robot);
            Peer peer = plugin.Remote();
            Guid own = plugin.participantId, wire = plugin.wireSessionId, run = plugin.runId, peerIdentity = peer.participantId;
            PeerHandle connection = plugin.manualPeer;
            HostCheckpoint checkpoint = plugin.availableHostCheckpoint;
            ClientRecoveryJournal journal = plugin.availableClientJournal;
            GameManager manager = GameManager.Instance;
            manager.QuickRestart();
            Check(manager.restartCalls == 0 && plugin.sessionStarted && plugin.clientRecoveryRequired,
                "uncoordinated client native request cannot retire active recovery");
            plugin.HandleRestartFoyerPacket(RestartPacket(1), new PeerHandle { value = 999 });
            plugin.TickFoyerRestart();
            Check(!plugin.pendingFoyerRestart && manager.restartCalls == 0 && plugin.pendingClientJournal == journal,
                "foreign return packet cannot retire client recovery");
            plugin.HandleRestartFoyerPacket(RestartPacket(1), connection);
            manager.IsLoadingLevel = true;
            plugin.TickFoyerRestart();
            Check(plugin.pendingFoyerRestart && plugin.clientRecoveryRequired && manager.restartCalls == 0,
                "client return waits for native loading to finish");
            manager.IsLoadingLevel = false;
            plugin.TickFoyerRestart();
            Check(manager.restartCalls == 1 && manager.targetAtRestart == 0 && manager.TargetQuickRestartLevel == 5
                && !plugin.sessionStarted && !plugin.pendingFoyerRestart && !plugin.coordinatedRestart
                && manager.PrimaryPlayer.characterIdentity == PlayableCharacters.Robot,
                "authenticated client packet and tick execute actual EnterFoyerRestart");
            Check(plugin.coopResets == 1 && plugin.combatResets == 1, "client foyer cooperation reset once");
            plugin.CheckRetired("client", restore, checkpoint, journal);
            plugin.CheckMembership(peer, peerIdentity, own, wire, run, connection, "client");
            plugin.HandleRestartFoyerPacket(RestartPacket(1), connection);
            plugin.HandleRestartFoyerPacket(RestartPacket(0), connection);
            plugin.TickFoyerRestart();
            Check(manager.restartCalls == 1 && plugin.coopResets == 1, "duplicate return sequence never repeats teardown");
        }

        private static void TestCharacterEntry()
        {
            foreach (bool client in new[] { false, true })
                foreach (bool journalOnly in new[] { false, true })
                    foreach (PlayableCharacters character in new[] { PlayableCharacters.Pilot, PlayableCharacters.Gunslinger })
                        foreach (bool unlocked in new[] { false, true })
                        {
                            if (!client && journalOnly) continue;
                            EtgMultiplayerPlugin plugin = Fresh(client, character);
                            GameManager manager = GameManager.Instance;
                            manager.IsFoyer = true; manager.PrimaryPlayer = null; GameManager.LastUsedPlayerPrefab = null;
                            GameStatsManager.Instance.unlocked = unlocked;
                            plugin.SeedRecovery(character);
                            if (journalOnly) plugin.clientHostCheckpoint = null;
                            else if (client) plugin.pendingClientJournal.inventory.character = (byte)PlayableCharacters.Robot;
                            string label = (client ? "client" : "host") + "/" + (journalOnly ? "journal" : "checkpoint")
                                + "/" + character + "/unlock=" + unlocked;
                            if (client)
                            {
                                plugin.sessionStarted = false;
                                plugin.clientTeamEntryGranted = false;
                                plugin.HandleRestartFoyerPacket(RestartPacket(1), plugin.manualPeer);
                            }
                            else plugin.EnterFoyerRestart();
                            Check(manager.restartCalls == 0 && manager.PrimaryPlayer == null && plugin.recoveringIntoFoyer
                                && plugin.pendingClientJournal == null && plugin.clientHostCheckpoint == null
                                && plugin.continuingHostCheckpoint == null && !plugin.clientRecoveryRequired,
                                "no-player return retires recovery before character selection " + label);
                            if (client)
                            {
                                plugin.TickFoyerRestart();
                                Check(manager.PrimaryPlayer == null && plugin.recoveringIntoFoyer,
                                    "native selector waits for team entry " + label);
                                plugin.clientTeamEntryGranted = true;
                            }
                            Foyer.DoMainMenu = true; plugin.TickFoyerRestart();
                            Check(manager.PrimaryPlayer == null && plugin.recoveringIntoFoyer, "selector waits for foyer " + label);
                            Foyer.DoMainMenu = false;
                            FoyerCharacterSelectFlag[] flags = UnityEngine.Object.flags;
                            UnityEngine.Object.flags = new FoyerCharacterSelectFlag[0]; plugin.TickFoyerRestart();
                            Check(manager.PrimaryPlayer == null && plugin.recoveringIntoFoyer, "selector waits for real flag availability " + label);
                            UnityEngine.Object.flags = flags;
                            plugin.TickFoyerRestart();
                            PlayableCharacters expected = character == PlayableCharacters.Gunslinger && !unlocked ? PlayableCharacters.Eevee : character;
                            Check(manager.PrimaryPlayer != null && manager.PrimaryPlayer.characterIdentity == expected
                                && Foyer.Instance.selections == 1 && !plugin.recoveringIntoFoyer && !plugin.clientRecoveryApplied
                                && plugin.clientRecoveryCompletedEpoch == 0 && plugin.clientHostResumeCompletedEpoch == 0
                                && !Foyer.Instance.sawEeveeFlag && !Foyer.Instance.sawGunslingerFlag
                                && GameStatsManager.Instance.unlocked == unlocked,
                                "real selector commits retained character only " + label);
                            plugin.TickFoyerRestart();
                            Check(Foyer.Instance.selections == 1 && manager.restartCalls == 0, "character selection consumed once " + label);
                        }
        }

        private static void TestExistingPlayerCharacter()
        {
            foreach (bool client in new[] { false, true })
                foreach (PlayableCharacters character in new[] { PlayableCharacters.Pilot, PlayableCharacters.Gunslinger })
                    foreach (bool unlocked in new[] { false, true })
                    {
                        EtgMultiplayerPlugin plugin = Fresh(client, character);
                        plugin.SeedRecovery(character); GameStatsManager.Instance.unlocked = unlocked;
                        plugin.EnterFoyerRestart();
                        PlayableCharacters expected = character == PlayableCharacters.Gunslinger && !unlocked ? PlayableCharacters.Eevee : character;
                        Check(GameManager.Instance.restartCalls == 1 && GameManager.LastUsedPlayerPrefab.player.characterIdentity == expected
                            && GameManager.Instance.PrimaryPlayer.characterIdentity == expected && Foyer.Instance.selections == 0
                            && GameStatsManager.Instance.unlocked == unlocked,
                            "existing player native prefab policy " + client + "/" + character + "/" + unlocked);
                    }
        }

        private static void TestCharacterOwnership()
        {
            foreach (string mismatch in new[] { "identity", "host", "slot" })
            {
                EtgMultiplayerPlugin plugin = Fresh(true, PlayableCharacters.Robot);
                GameManager.Instance.IsFoyer = true; GameManager.Instance.PrimaryPlayer = null;
                GameManager.LastUsedPlayerPrefab = null;
                plugin.SeedRecovery(PlayableCharacters.Robot);
                plugin.clientHostCheckpoint = null; plugin.sessionStarted = false;
                if (mismatch == "identity") plugin.pendingClientJournal.identity = Guid.NewGuid();
                if (mismatch == "host") plugin.pendingClientJournal.host = Guid.NewGuid();
                if (mismatch == "slot") plugin.pendingClientJournal.slot = 2;
                plugin.HandleRestartFoyerPacket(RestartPacket(1), plugin.manualPeer);
                plugin.TickFoyerRestart();
                Check(GameManager.Instance.PrimaryPlayer == null && Foyer.Instance.selections == 0
                    && !plugin.recoveringIntoFoyer && plugin.pendingClientJournal == null
                    && plugin.recoveryError == "The recovery character does not belong to this room.",
                    "retired client character remains bound to original identity room and seat " + mismatch);
            }
        }

        private static void TestOfflineSeat()
        {
            EtgMultiplayerPlugin plugin = Fresh(false, PlayableCharacters.Pilot);
            plugin.continuingHostCheckpoint = plugin.Checkpoint(PlayableCharacters.Pilot);
            Peer offline = new Peer {
                participantId = Guid.NewGuid(), assignedSlot = 2, recoveryRequired = true,
                hostResumeRequired = true, hostResumeSender = new object(), binding = 81, connectionGeneration = 6
            };
            plugin.participants.Add(offline.participantId, offline);
            plugin.RestartToFoyer(); plugin.TickFoyerLobby(0.1f);
            Check(plugin.participants.Count == 2 && plugin.participants.ContainsKey(offline.participantId)
                && ReferenceEquals(plugin.participants[offline.participantId], offline) && offline.assignedSlot == 2
                && offline.binding == 81 && offline.connectionGeneration == 6 && !offline.handle.IsValid
                && !offline.recoveryRequired && !offline.hostResumeRequired && offline.hostResumeSender == null
                && plugin.lobbyHolds.ContainsKey(2) && plugin.lobbyHolds[2] == Time.unscaledTime + 30f
                && plugin.ConnectedLobbyMembers() == 7,
                "offline participant retains identity and reserved seat while old recovery retires");
            plugin.lobbyFoyerMask = 3; plugin.TickFoyerLobby(0.1f); plugin.RequestLobbyStart();
            Check(plugin.lobbyReturning && plugin.lobbyStage == 0 && plugin.starts == 0,
                "offline reserved seat still blocks new prepare after other peers return");
        }

        private static EtgMultiplayerPlugin ReadyLobby()
        {
            EtgMultiplayerPlugin plugin = Fresh(false, PlayableCharacters.Pilot);
            plugin.sessionStarted = false; GameManager.Instance.IsFoyer = true;
            plugin.ResetFoyerLobby(); plugin.TickFoyerLobby(0.1f);
            plugin.lobbyFoyerMask = 3; plugin.TickFoyerLobby(0.1f);
            return plugin;
        }

        private static void TestGatesRemainEffective()
        {
            Action<EtgMultiplayerPlugin>[] blockers = {
                delegate(EtgMultiplayerPlugin plugin) { plugin.hostContinuationPending = true; },
                delegate(EtgMultiplayerPlugin plugin) { plugin.continuingHostCheckpoint = plugin.Checkpoint(PlayableCharacters.Pilot); },
                delegate(EtgMultiplayerPlugin plugin) { plugin.clientRecoveryRequired = true; },
                delegate(EtgMultiplayerPlugin plugin) { plugin.clientHostResumeRequired = true; },
                delegate(EtgMultiplayerPlugin plugin) { plugin.pendingClientJournal = new ClientRecoveryJournal(); },
                delegate(EtgMultiplayerPlugin plugin) { plugin.clientHostCheckpoint = plugin.Checkpoint(PlayableCharacters.Pilot); },
                delegate(EtgMultiplayerPlugin plugin) { plugin.clientLoadingFloor = new object(); },
                delegate(EtgMultiplayerPlugin plugin) { GameManager.Instance.IsLoadingLevel = true; },
                delegate(EtgMultiplayerPlugin plugin) { plugin.lobbyReturning = true; }
            };
            for (int index = 0; index < blockers.Length; index++)
            {
                EtgMultiplayerPlugin plugin = ReadyLobby(); blockers[index](plugin);
                Check(!plugin.LobbyExclusiveWorkClear(), "exclusive in-flight work blocks actual gate " + index);
                plugin.RequestLobbyStart();
                Check(plugin.lobbyStage == 0 && plugin.starts == 0, "exclusive in-flight work blocks prepare " + index);
            }
            Action<EtgMultiplayerPlugin>[] admissions = {
                delegate(EtgMultiplayerPlugin plugin) { plugin.Remote().recoveryRequired = true; },
                delegate(EtgMultiplayerPlugin plugin) { plugin.Remote().contentVerified = false; },
                delegate(EtgMultiplayerPlugin plugin) { plugin.Remote().assignedSlot = 0; }
            };
            for (int index = 0; index < admissions.Length; index++)
            {
                EtgMultiplayerPlugin plugin = ReadyLobby(); admissions[index](plugin);
                Check(!plugin.LobbyAdmissionsClear(), "admission work blocks actual gate " + index);
                plugin.RequestLobbyStart();
                Check(plugin.lobbyStage == 0 && plugin.starts == 0, "admission work blocks prepare " + index);
            }
            foreach (bool client in new[] { false, true })
            {
                EtgMultiplayerPlugin plugin = Fresh(client, PlayableCharacters.Robot);
                RestoreEvidence restore = plugin.SeedRecovery(PlayableCharacters.Robot);
                HostCheckpoint checkpoint = plugin.continuingHostCheckpoint;
                ClientRecoveryJournal journal = plugin.pendingClientJournal;
                plugin.TickFoyerRestart(); plugin.RequestLobbyStart(); plugin.TickFoyerLobby(0.1f);
                Check(plugin.sessionStarted && plugin.continuingHostCheckpoint == checkpoint && plugin.pendingClientJournal == journal
                    && plugin.hostContinuationPending && plugin.clientRecoveryRequired && plugin.Remote().recoveryRequired
                    && !restore.completed && plugin.coopResets == 0 && GameManager.Instance.restartCalls == 0,
                    "active run cannot retire recovery through ordinary ticks " + client);
            }
            EtgMultiplayerPlugin ready = ReadyLobby();
            ready.Remote().netPos = new Vector2(50, 50); ready.RequestLobbyStart();
            Check(ready.lobbyStage == 0, "real spatial assembly prevents prepare when remote is away");
            ready = ReadyLobby(); ready.Remote().hasIdentity = false; ready.RequestLobbyStart();
            Check(ready.lobbyStage == 0, "unknown remote character prevents prepare");
            ready = ReadyLobby(); ready.lobbyHolds[2] = Time.unscaledTime + 30f; ready.RequestLobbyStart();
            Check(ready.lobbyStage == 0, "held disconnected seat prevents stale roster prepare");
            ready = ReadyLobby(); ready.RequestLobbyStart(); ready.Remote().recoveryRequired = true; ready.TickFoyerLobby(0.1f);
            Check(ready.lobbyStage == 0 && ready.starts == 0, "recovery appearing during prepare cancels transaction");
            ready = ReadyLobby(); ready.RequestLobbyStart(); ready.hostContinuationPending = true; ready.TickFoyerLobby(0.1f);
            Check(ready.lobbyStage == 0 && ready.starts == 0, "continuation appearing during prepare cancels transaction");
        }

        private static void TestLeave()
        {
            foreach (bool client in new[] { false, true })
            {
                EtgMultiplayerPlugin plugin = Fresh(client, PlayableCharacters.Robot);
                plugin.LeaveMultiplayerToMainMenu();
                Check(plugin.coopResets == 1 && plugin.combatResets == 1 && plugin.runStats.Count == 0 && plugin.coopLives.Count == 0,
                    "leave ResetCoopSession executes once through real local teardown " + client);
                Check(!plugin.sessionStarted && !plugin.hosting && plugin.sessionEpoch == 0 && plugin.peers.Count == 0
                    && !plugin.HasManualPeer && plugin.steamTeardowns == 1 && plugin.sentLeaves == (client ? 3 : 1)
                    && GameManager.Instance.mainMenuCalls == 1 && !plugin.leavingSession,
                    "real leave entry and local reset reach explicit transport/menu endpoints " + client);
            }
        }

        public static int Main()
        {
            try
            {
                Harmony harmony = new Harmony("etgm.1072.foyer-recovery-restart");
                InstallFoyerRestartFixture(harmony);
                harmony.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "ResetCoopSession"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveCoopReset"));
                harmony.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "ResetCombatSession"),
                    prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveCombatReset"));
                TestCompletedHost(); TestIsolatedRegressions(); TestClientReturn(); TestCharacterEntry(); TestExistingPlayerCharacter();
                TestCharacterOwnership(); TestOfflineSeat();
                TestGatesRemainEffective(); TestLeave();
                Console.WriteLine("FOYER_RECOVERY_RESTART checks=" + checks + " failures=" + failures
                    + " boundary=REAL_PRODUCT_METHODS_NATIVE_ENDPOINT_STANDINS");
                return failures == 0 ? 0 : 1;
            }
            catch (Exception error) { Console.Error.WriteLine("INFRA " + error); return 2; }
        }
    }
}
