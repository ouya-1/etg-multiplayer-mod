using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void TestShortcutEntries()
        {
            string[] scenes = { "tt5", "tt_mines", "tt_catacombs", "tt_forge" };
            for (int members = 2; members <= 4; members++)
            {
                for (int shortcut = 0; shortcut < scenes.Length; shortcut++)
                {
                    EtgMultiplayerPlugin plugin = New(members);
                    GameManager.Instance.CurrentGameMode = GameManager.GameMode.SHORTCUT;
                    GameManager.Instance.LastShortcutFloorLoaded = 4;
                    GameManager.Instance.IsLoadingFirstShortcutFloor = true;
                    ShortcutElevatorController elevator = new ShortcutElevatorController();
                    SpeculativeRigidbody floor = new SpeculativeRigidbody(), body = PlayerBody();
                    elevator.Configure(shortcut + 2, false, false, false);
                    elevator.Collide(body, floor, true);
                    Check(elevator.nativeDepartures == 0 && !plugin.sessionStarted,
                        "ordinary collision cannot bypass shared prepare " + members + "/" + shortcut);
                    Check(plugin.UseFoyerRushAssembly() && plugin.FoyerAssemblyMask() == plugin.lobbyMembers,
                        "unpaid ordinary shortcut can assemble full party " + members + "/" + shortcut);
                    plugin.remotePlayers[1].netPos = new Vector2(10, 10);
                    plugin.TickFoyerLobby(0.1f); plugin.TickFoyerGate(0.1f);
                    Check(plugin.lobbyStage == 0 && !plugin.sessionStarted,
                        "ordinary missing member prevents prepare " + members + "/" + shortcut);
                    plugin.remotePlayers[1].netPos = new Vector2(30, 30);
                    plugin.TickFoyerLobby(0.1f); plugin.TickFoyerGate(0.1f);
                    Check(plugin.lobbyStage == 1 && plugin.foyerRushFrozen && plugin.lobbyAcks == 1,
                        "ordinary all-member arrival starts actual prepare " + members + "/" + shortcut);
                    plugin.TickFoyerLobby(0.1f);
                    elevator.Collide(body, floor, true);
                    Check(plugin.lobbyStage == 1 && !plugin.sessionStarted && elevator.nativeDepartures == 0,
                        "ordinary prepare waits for remote ACKs " + members + "/" + shortcut);
                    foreach (PeerHandle handle in plugin.peers.Keys)
                    {
                        byte[] packet = new byte[24];
                        Array.Copy(BitConverter.GetBytes(plugin.lobbyEpoch), 0, packet, 8, 4);
                        Array.Copy(BitConverter.GetBytes(plugin.lobbyStartId), 0, packet, 12, 4);
                        plugin.AcceptLobbyAck(packet, handle);
                    }
                    plugin.TickFoyerLobby(0.1f);
                    Check(plugin.lobbyStage == 2 && !plugin.sessionStarted && plugin.lobbyLoadMembers == 0,
                        "ordinary ACKs enter countdown without committing session " + members + "/" + shortcut);
                    Time.unscaledTime = plugin.lobbyCountdownAt - 0.1f;
                    foreach (Peer peer in plugin.remotePlayers.Values) peer.lastPacketTime = Time.unscaledTime;
                    plugin.TickFoyerLobby(0.1f); elevator.Collide(body, floor, true);
                    Check(!plugin.sessionStarted && elevator.nativeDepartures == 0,
                        "ordinary countdown blocks early departure " + members + "/" + shortcut);
                    Time.unscaledTime = plugin.lobbyCountdownAt;
                    foreach (Peer peer in plugin.remotePlayers.Values) peer.lastPacketTime = Time.unscaledTime;
                    plugin.TickFoyerLobby(0.1f);
                    Check(plugin.sessionStarted && plugin.sessionStarts == 1 && plugin.lobbyLoadMembers == plugin.lobbyMembers
                        && plugin.startLoadTimer == -1f && GameManager.Instance.seedInitializations == 1,
                        "ordinary actual StartSession commits roster and suppresses normal timer " + members + "/" + shortcut);
                    Check(elevator.nativeDepartures == 0 && GameManager.Instance.delayedLoads == 0,
                        "commit waits for original native collision " + members + "/" + shortcut);
                    Check(GameManager.Instance.CurrentGameMode == GameManager.GameMode.NORMAL
                        && GameManager.Instance.LastShortcutFloorLoaded == 0 && !GameManager.Instance.IsLoadingFirstShortcutFloor,
                        "actual StartSession clears stale mode before native shortcut dispatch " + members + "/" + shortcut);
                    elevator.Collide(body, floor, true); elevator.DrainDeparture();
                    Check(elevator.nativeDepartures == 1 && GameManager.Instance.delayedLoads == 1
                        && GameManager.Instance.loadedScene == scenes[shortcut]
                        && GameManager.Instance.CurrentGameMode == GameManager.GameMode.SHORTCUT
                        && GameManager.Instance.LastShortcutFloorLoaded == shortcut + 1
                        && GameManager.Instance.IsLoadingFirstShortcutFloor && GameManager.Instance.loadDelay == 0.5f,
                        "native TriggerShortcut selects host ordinary destination " + members + "/" + shortcut);
                    Check(GameStatsManager.Instance.attempts == 1 && Foyer.Instance.departures == 1
                        && GameManager.Instance.PrimaryPlayer.scenePreparations == 1,
                        "native shortcut retains attempt and scene transition calls " + members + "/" + shortcut);
                    elevator.Collide(body, floor, true);
                    Check(elevator.nativeDepartures == 1, "departing native shortcut cannot start twice " + members + "/" + shortcut);
                }
            }

            foreach (bool countdown in new[] { false, true })
            foreach (string change in new[] { "selection", "host-leaves", "peer-leaves", "paused", "rotating", "departing", "renderer" })
            {
                string label = (countdown ? "countdown/" : "prepare/") + change;
                EtgMultiplayerPlugin plugin = New(3);
                ShortcutElevatorController elevator = new ShortcutElevatorController();
                SpeculativeRigidbody floor = new SpeculativeRigidbody();
                elevator.Configure(2, false, false, false);
                elevator.Collide(PlayerBody(), floor, true);
                plugin.TickFoyerLobby(0.1f); plugin.TickFoyerGate(0.1f);
                Check(plugin.lobbyStage == 1 && plugin.foyerRushFrozen, "ordinary cancellation begins with frozen prepare " + label);
                uint cancelledStart = plugin.lobbyStartId;
                if (countdown)
                {
                    foreach (PeerHandle handle in plugin.peers.Keys)
                    {
                        byte[] packet = new byte[24];
                        Array.Copy(BitConverter.GetBytes(plugin.lobbyEpoch), 0, packet, 8, 4);
                        Array.Copy(BitConverter.GetBytes(cancelledStart), 0, packet, 12, 4);
                        plugin.AcceptLobbyAck(packet, handle);
                    }
                    plugin.TickFoyerLobby(0.1f);
                    Check(plugin.lobbyStage == 2 && plugin.lobbyAcks == 7 && !plugin.sessionStarted,
                        "ordinary cancellation reaches actual countdown " + label);
                    Time.unscaledTime += 0.5f;
                }
                float cancelledCountdown = plugin.lobbyCountdownAt;
                if (change == "selection") elevator.Configure(3, false, false, false);
                if (change == "host-leaves") GameManager.Instance.PrimaryPlayer.transform.position = new Vector2(10, 10);
                if (change == "peer-leaves") plugin.remotePlayers[1].netPos = new Vector2(10, 10);
                if (change == "paused") GameManager.Instance.IsPaused = true;
                if (change == "rotating") elevator.Configure(2, false, true, false);
                if (change == "departing") elevator.Configure(2, false, false, true);
                if (change == "renderer") floor.renderer.enabled = false;
                plugin.TickFoyerLobby(0.1f);
                elevator.Collide(PlayerBody(), floor, true);
                Check(plugin.lobbyStage == 0 && !plugin.foyerRushFrozen && !plugin.sessionStarted && elevator.nativeDepartures == 0,
                    "ordinary invalidated entry cancels before departure " + label);
                if (countdown && (change == "selection" || change == "host-leaves" || change == "peer-leaves"))
                {
                    GameManager.Instance.PrimaryPlayer.transform.position = new Vector2(30, 30);
                    plugin.remotePlayers[1].netPos = new Vector2(30, 30);
                    elevator.Configure(4, false, false, false);
                    elevator.Collide(PlayerBody(), floor, true);
                    plugin.TickFoyerLobby(0.1f); plugin.TickFoyerGate(0.1f);
                    Check(plugin.lobbyStage == 1 && plugin.foyerRushFrozen && plugin.lobbyStartId != cancelledStart
                        && plugin.lobbyAcks == 1 && plugin.foyerRushSelection.Value.targetLevelName == "tt_catacombs",
                        "cancelled countdown permits new shortcut selection and prepare " + label);
                    foreach (PeerHandle handle in plugin.peers.Keys)
                    {
                        byte[] packet = new byte[24];
                        Array.Copy(BitConverter.GetBytes(plugin.lobbyEpoch), 0, packet, 8, 4);
                        Array.Copy(BitConverter.GetBytes(cancelledStart), 0, packet, 12, 4);
                        plugin.AcceptLobbyAck(packet, handle);
                    }
                    plugin.TickFoyerLobby(0.1f);
                    Check(plugin.lobbyStage == 1 && plugin.lobbyAcks == 1 && !plugin.sessionStarted,
                        "cancelled shortcut ACKs cannot authorize reselection " + label);
                    foreach (PeerHandle handle in plugin.peers.Keys)
                    {
                        byte[] packet = new byte[24];
                        Array.Copy(BitConverter.GetBytes(plugin.lobbyEpoch), 0, packet, 8, 4);
                        Array.Copy(BitConverter.GetBytes(plugin.lobbyStartId), 0, packet, 12, 4);
                        plugin.AcceptLobbyAck(packet, handle);
                    }
                    plugin.TickFoyerLobby(0.1f);
                    Check(plugin.lobbyStage == 2 && plugin.lobbyCountdownAt > cancelledCountdown,
                        "reselected shortcut receives a new countdown " + label);
                    Time.unscaledTime = cancelledCountdown;
                    foreach (Peer peer in plugin.remotePlayers.Values) peer.lastPacketTime = Time.unscaledTime;
                    plugin.TickFoyerLobby(0.1f); elevator.Collide(PlayerBody(), floor, true);
                    Check(!plugin.sessionStarted && elevator.nativeDepartures == 0,
                        "cancelled countdown deadline cannot depart reselected shortcut " + label);
                    Time.unscaledTime = plugin.lobbyCountdownAt;
                    foreach (Peer peer in plugin.remotePlayers.Values) peer.lastPacketTime = Time.unscaledTime;
                    plugin.TickFoyerLobby(0.1f); elevator.Collide(PlayerBody(), floor, true); elevator.DrainDeparture();
                    Check(plugin.sessionStarted && plugin.sessionStarts == 1 && plugin.lobbyLoadMembers == 7
                        && plugin.startLoadTimer == -1f && elevator.nativeDepartures == 1
                        && GameManager.Instance.loadedScene == "tt_catacombs" && GameManager.Instance.LastShortcutFloorLoaded == 3,
                        "reselected shortcut commits and departs through original native route " + label);
                }
            }

            foreach (bool countdown in new[] { false, true })
            foreach (bool connectionReset in new[] { false, true })
            {
                string label = (countdown ? "countdown/" : "prepare/") + (connectionReset ? "connection-reset" : "membership-tick");
                EtgMultiplayerPlugin plugin = New(3);
                ShortcutElevatorController elevator = new ShortcutElevatorController();
                SpeculativeRigidbody floor = new SpeculativeRigidbody();
                elevator.Configure(2, false, false, false);
                elevator.Collide(PlayerBody(), floor, true);
                plugin.TickFoyerLobby(0.1f); plugin.TickFoyerGate(0.1f);
                Check(plugin.lobbyStage == 1 && plugin.foyerRushFrozen && plugin.ConnectedLobbyMembers() == 7,
                    "three-member shortcut prepares before connection departure " + label);
                uint cancelledStart = plugin.lobbyStartId;
                if (countdown)
                {
                    foreach (PeerHandle handle in plugin.peers.Keys)
                    {
                        byte[] packet = new byte[24];
                        Array.Copy(BitConverter.GetBytes(plugin.lobbyEpoch), 0, packet, 8, 4);
                        Array.Copy(BitConverter.GetBytes(cancelledStart), 0, packet, 12, 4);
                        plugin.AcceptLobbyAck(packet, handle);
                    }
                    plugin.TickFoyerLobby(0.1f);
                    Check(plugin.lobbyStage == 2 && !plugin.sessionStarted,
                        "three-member shortcut reaches countdown before connection departure " + label);
                }
                if (connectionReset) plugin.ResetLobbyReadiness();
                plugin.peers.Remove(new PeerHandle { slot = 2 });
                plugin.remotePlayers.Remove(2);
                Check(plugin.ConnectedLobbyMembers() == 3 && plugin.lobbyMembers == 7,
                    "real connected-member calculation observes three to two change " + label);
                plugin.TickFoyerLobby(0.1f);
                Check(plugin.lobbyMembers == 3 && plugin.lobbyFoyerMask == 3 && plugin.lobbyStage == 0
                    && plugin.lobbyAcks == 0 && !plugin.sessionStarted && elevator.nativeDepartures == 0,
                    "member departure cancels old prepare or countdown " + label);
                GameManager.Instance.PrimaryPlayer.transform.position = new Vector2(10, 10);
                plugin.remotePlayers[1].netPos = new Vector2(10, 10);
                plugin.TickFoyerLobby(0.1f); plugin.TickFoyerGate(0.1f);
                Check(plugin.lobbyStage == 1 && plugin.lobbyStartId != cancelledStart && plugin.lobbyAcks == 1
                    && !plugin.foyerRushFrozen && plugin.foyerRushElevator == null && plugin.foyerRushFloor == null
                    && !plugin.foyerRushSelection.HasValue && plugin.FoyerAssemblyMask() == 3,
                    "remaining two members can prepare front door after shortcut member departure " + label);
                byte[] ack = new byte[24];
                Array.Copy(BitConverter.GetBytes(plugin.lobbyEpoch), 0, ack, 8, 4);
                Array.Copy(BitConverter.GetBytes(cancelledStart), 0, ack, 12, 4);
                plugin.AcceptLobbyAck(ack, new PeerHandle { slot = 1 });
                plugin.TickFoyerLobby(0.1f);
                Check(plugin.lobbyStage == 1 && plugin.lobbyAcks == 1 && !plugin.sessionStarted,
                    "old three-member ACK cannot commit new front-door prepare " + label);
                Array.Copy(BitConverter.GetBytes(plugin.lobbyStartId), 0, ack, 12, 4);
                plugin.AcceptLobbyAck(ack, new PeerHandle { slot = 1 });
                plugin.TickFoyerLobby(0.1f);
                Check(plugin.lobbyStage == 2 && plugin.lobbyAcks == 3 && !plugin.sessionStarted,
                    "remaining member ACK starts front-door countdown " + label);
                Time.unscaledTime = plugin.lobbyCountdownAt;
                plugin.remotePlayers[1].lastPacketTime = Time.unscaledTime;
                plugin.TickFoyerLobby(0.1f); elevator.Collide(PlayerBody(), floor, true);
                Check(plugin.sessionStarted && plugin.sessionStarts == 1 && plugin.lobbyLoadMembers == 3
                    && plugin.startLoadTimer == 2f && !plugin.foyerRushFrozen && elevator.nativeDepartures == 0
                    && GameManager.Instance.delayedLoads == 0 && GameManager.Instance.nextLevelIndex == 1,
                    "remaining two commit front-door route without stale elevator departure " + label);
            }

            EtgMultiplayerPlugin host = New(2);
            GameManager.Instance.CurrentGameMode = GameManager.GameMode.SHORTCUT;
            GameManager.Instance.LastShortcutFloorLoaded = 3;
            GameManager.Instance.IsLoadingFirstShortcutFloor = true;
            ShortcutElevatorController frontElevator = new ShortcutElevatorController();
            SpeculativeRigidbody frontFloor = new SpeculativeRigidbody();
            frontElevator.Configure(2, false, false, false);
            GameManager.Instance.PrimaryPlayer.transform.position = new Vector2(10, 10);
            host.remotePlayers[1].netPos = new Vector2(10, 10);
            host.TickFoyerLobby(0.1f); host.TickFoyerGate(0.1f);
            Check(host.lobbyStage == 1 && !host.foyerRushFrozen, "front-door prepare freezes front-door route");
            frontElevator.Collide(PlayerBody(), frontFloor, true);
            Check(host.foyerRushElevator == null && !host.UseFoyerRushAssembly() && host.FoyerAssemblyMask() == host.lobbyMembers
                && frontElevator.nativeDepartures == 0, "ordinary elevator collision cannot redirect front-door prepare");
            foreach (PeerHandle handle in host.peers.Keys)
            {
                byte[] packet = new byte[24];
                Array.Copy(BitConverter.GetBytes(host.lobbyEpoch), 0, packet, 8, 4);
                Array.Copy(BitConverter.GetBytes(host.lobbyStartId), 0, packet, 12, 4);
                host.AcceptLobbyAck(packet, handle);
            }
            host.TickFoyerLobby(0.1f);
            Time.unscaledTime = host.lobbyCountdownAt;
            foreach (Peer peer in host.remotePlayers.Values) peer.lastPacketTime = Time.unscaledTime;
            host.TickFoyerLobby(0.1f);
            Check(host.sessionStarted && host.startLoadTimer == 2f && !host.foyerRushFrozen,
                "front-door actual StartSession preserves ordinary start timer");
            Check(GameManager.Instance.CurrentGameMode == GameManager.GameMode.NORMAL
                && GameManager.Instance.LastShortcutFloorLoaded == 0 && !GameManager.Instance.IsLoadingFirstShortcutFloor
                && GameManager.Instance.nextLevelIndex == 1,
                "front-door new session clears previous SHORTCUT mode floor and first-floor state");

            host = New(2);
            ShortcutElevatorController hostElevator = new ShortcutElevatorController(), clientElevator = new ShortcutElevatorController();
            hostElevator.Configure(3, false, false, false);
            SpeculativeRigidbody sharedFloor = new SpeculativeRigidbody();
            hostElevator.Collide(PlayerBody(), sharedFloor, true);
            host.TickFoyerLobby(0.1f); host.TickFoyerGate(0.1f);
            foreach (int localSelection in new[] { 0, 1, 2, 4, 5 })
            {
                EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { hosting = false, IsClient = true, mySlot = 1 };
                Instance = client;
                clientElevator.Configure(localSelection, true, false, false);
                clientElevator.Collide(PlayerBody(), sharedFloor, true);
                Check(clientElevator.nativeDepartures == 0 && client.foyerRushElevator == null
                    && !client.foyerRushSelection.HasValue, "client local rotator cannot authorize host destination " + localSelection);
            }
            Instance = host;
            Check(host.foyerRushSelection.HasValue && host.foyerRushSelection.Value.targetLevelName == "tt_mines",
                "client local selections leave host frozen ordinary target intact");

            host = New(2);
            ShortcutElevatorController locked = new ShortcutElevatorController();
            GameStatsManager.Instance.flags.Add(GungeonFlags.SHERPA_UNLOCK3_COMPLETE);
            locked.RefreshUnlocked(); locked.Configure(2, false, false, false);
            locked.Collide(PlayerBody(), new SpeculativeRigidbody(), true);
            Check(ReadFoyerRushSelection(locked).Value.targetLevelName == "tt_catacombs" && host.UseFoyerRushAssembly()
                && GameStatsManager.Instance.writes == 0, "ordinary selection comes from native unlocked availableShortcuts");
            locked.Configure(3, false, false, false);
            Check(!host.FoyerRushAvailable(), "locked ordinary targets absent from native available list");

            foreach (int selection in new[] { 0, 1 })
            {
                host = New(2);
                ShortcutElevatorController rush = new ShortcutElevatorController();
                SpeculativeRigidbody floor = new SpeculativeRigidbody();
                rush.Configure(selection, false, false, false);
                rush.Collide(PlayerBody(), floor, true);
                host.TickFoyerLobby(0.1f); host.TickFoyerGate(0.1f);
                Check(!host.FoyerRushAvailable() && host.lobbyStage == 0 && rush.nativeDepartures == 0,
                    "Rush and Super still require native paid state " + selection);
                rush.SetBossRushPaymentValid();
                host.TickFoyerLobby(0.1f); host.TickFoyerGate(0.1f);
                foreach (PeerHandle handle in host.peers.Keys)
                {
                    byte[] packet = new byte[24];
                    Array.Copy(BitConverter.GetBytes(host.lobbyEpoch), 0, packet, 8, 4);
                    Array.Copy(BitConverter.GetBytes(host.lobbyStartId), 0, packet, 12, 4);
                    host.AcceptLobbyAck(packet, handle);
                }
                host.TickFoyerLobby(0.1f); Time.unscaledTime = host.lobbyCountdownAt;
                foreach (Peer peer in host.remotePlayers.Values) peer.lastPacketTime = Time.unscaledTime;
                host.TickFoyerLobby(0.1f);
                Check(rush.nativeDepartures == 1 && GameManager.Instance.delayedLoads == 0
                    && GameManager.Instance.PrimaryPlayer.CurrentInputState == PlayerInputState.NoInput
                    && rush.Elevator.CurrentClip == "bullet_elevator_depart",
                    "paid Rush commit begins original animation and input lock before dispatch " + selection);
                rush.Collide(PlayerBody(), floor, true); rush.DrainDeparture();
                Check(rush.nativeDepartures == 1 && GameManager.Instance.delayedLoads == 1
                    && GameManager.Instance.loadedScene == "bossrush"
                    && GameManager.Instance.CurrentGameMode == (selection == 0 ? GameManager.GameMode.BOSSRUSH : GameManager.GameMode.SUPERBOSSRUSH)
                    && !GameManager.Instance.IsLoadingFirstShortcutFloor && GameStatsManager.Instance.attempts == 0
                    && GameManager.Instance.rushTargetIndex == 1 && GameManager.Instance.loadDelay == 0.5f,
                    "paid Rush routes retain original native dispatch " + selection);
                Check(!GameManager.Instance.IsFoyer && !rush.ElevatorFloor.enabled && Foyer.Instance.departures == 1
                    && GameManager.Instance.PrimaryPlayer.scenePreparations == 1 && Pixelator.Instance.fadeDuration == 0.5f,
                    "paid Rush preserves foyer departure and scene preparation " + selection);
            }

            host = New(2);
            ShortcutElevatorController payment = new ShortcutElevatorController();
            TalkDoerLite sherpa = new TalkDoerLite { ParentRoom = GameManager.Instance.PrimaryPlayer.CurrentRoom };
            StaticReferenceManager.AllNpcs.Add(sherpa);
            payment.Configure(0, false, false, false);
            payment.EnterPaymentZone(PlayerBody(), new SpeculativeRigidbody());
            Check(sherpa.announcements == 1 && !(bool)RushPaid.GetValue(payment),
                "host unpaid Rush still enters original Sherpa payment dialogue without auto-paying");
            host.hosting = false; host.IsClient = true;
            payment.EnterPaymentZone(PlayerBody(), new SpeculativeRigidbody());
            Check(sherpa.announcements == 1 && TextBoxManager.notices == 1 && !(bool)RushPaid.GetValue(payment),
                "client Rush payment gate prevents local charge dialogue");
            payment.Configure(2, false, false, false);
            Check(FoyerBossRushPaymentPrefix(payment) && !(bool)RushPaid.GetValue(payment),
                "ordinary shortcut does not enter or alter Rush payment gate");
        }
    }
}
