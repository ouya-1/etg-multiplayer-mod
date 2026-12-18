using System;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class FoyerGateDiagnosticCadenceCore
    {
        internal readonly FoyerRestartCoordinator.State Restart = new FoyerRestartCoordinator.State();
        private float foyerGateDiagnosticAt;

        internal bool TryReserveRefusal(float now)
        {
            if (now >= foyerGateDiagnosticAt)
            {
                foyerGateDiagnosticAt = now + 1f;
                return true;
            }
            return false;
        }

        internal void ResetForLobby()
        {
            foyerGateDiagnosticAt = 0f;
        }
    }

    public partial class EtgMultiplayerPlugin : FoyerRestartCoordinator.IPort
    {
        private const byte MsgRestartFoyer = FoyerRestartCoordinator.MsgRestartFoyer;
        private FoyerRestartCoordinator.State foyerRestartState { get { return foyerGateDiagnostics.Restart; } }
        private CoordinatedRestartFlagsCore restartFlags { get { return foyerRestartState.restartFlags; } }
        private bool coordinatedRestart { get { return restartFlags.IsCoordinatingRestart; } }
        private bool nextFloorRestartsRun { get { return restartFlags.NextFloorRestartsRun; } }
        private bool pendingFoyerRestart { get { return restartFlags.FoyerRestartPending; } }

        private void ResetFoyerRestartSession() { FoyerRestartCoordinator.Reset(foyerRestartState, this); }
        private void RestartToFoyer() { RestartToFoyerInternal(false); }
        private void RestartToFoyerInternal(bool skipRewardAckWait) { FoyerRestartCoordinator.Request(foyerRestartState, this, skipRewardAckWait); }
        private void TickFoyerRestartRelay() { FoyerRestartCoordinator.Relay(foyerRestartState, this); }
        private void HandleRestartFoyerPacket(byte[] packet, PeerHandle from) { FoyerRestartCoordinator.Receive(foyerRestartState, this, packet, from); }
        private void TickFoyerRestart() { FoyerRestartCoordinator.Tick(foyerRestartState, this); }

        bool FoyerRestartCoordinator.IPort.CanStart
        {
            get { GameManager gm = GameManager.Instance; return hosting && !IsClient && sessionStarted && gm != null && !gm.IsLoadingLevel; }
        }
        bool FoyerRestartCoordinator.IPort.DeferExit() { return DeferExitForRewardAcks(toFoyer: true); }
        bool FoyerRestartCoordinator.IPort.HasParadox { get { return NormalLichParadoxReached; } }
        uint FoyerRestartCoordinator.IPort.Epoch { get { return sessionEpoch; } }
        float FoyerRestartCoordinator.IPort.Now { get { return Time.unscaledTime; } }
        byte[] FoyerRestartCoordinator.IPort.Build(byte tag) { return BuildPacket(tag, 0, Vector3.zero); }
        void FoyerRestartCoordinator.IPort.Broadcast(byte[] packet) { BroadcastPacket(packet); }
        void FoyerRestartCoordinator.IPort.EndAckWait() { relayAckWait.EndAckWait(); }
        void FoyerRestartCoordinator.IPort.Enter() { EnterFoyerRestart(); }
        bool FoyerRestartCoordinator.IPort.Returning { get { return lobbyReturning; } }
        bool FoyerRestartCoordinator.IPort.Authorized(byte[] packet, PeerHandle from)
        {
            return IsClient && packet.Length >= PacketSize && mySlot != 0 && HasManualPeer && from.Equals(manualPeer);
        }
        bool FoyerRestartCoordinator.IPort.ExistingFoyer { get { return !sessionStarted && GameManager.HasInstance && GameManager.Instance.IsFoyer; } }
        bool FoyerRestartCoordinator.IPort.Started { get { return sessionStarted; } }
        bool FoyerRestartCoordinator.IPort.ReadyToEnter { get { return GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel; } }
        void FoyerRestartCoordinator.IPort.ClearGate() { ClearTimedOutFloorGate(); }
        void FoyerRestartCoordinator.IPort.Log(string message) { LogBoth(message); }
        void FoyerRestartCoordinator.IPort.RetireRecovery() { RetireFoyerRecovery(); }
        void FoyerRestartCoordinator.IPort.ApplyParadox() { ApplyNormalLichParadoxProgress(); }
        void FoyerRestartCoordinator.IPort.TickGunslinger() { TickGunslingerRelay(); }
        void FoyerRestartCoordinator.IPort.TickRecovery() { TickFoyerRecoveryCharacter(); }

        private void TickFoyerRecoveryCharacter()
        {
            if (sessionStarted)
            {
                foyerRestartState.recoveringIntoFoyer = false;
                return;
            }
            if ((IsClient && !clientTeamEntryGranted) || !GameManager.HasInstance || GameManager.Instance.IsLoadingLevel
                || !GameManager.Instance.IsFoyer || Foyer.DoMainMenu) return;
            if (IsClient)
            {
                Guid host = ParticipantForSlot(0);
                if (host == Guid.Empty) return;
                if (foyerRestartState.foyerRecoverySlot != mySlot || foyerRestartState.foyerRecoveryHost != host)
                {
                    foyerRestartState.recoveringIntoFoyer = false;
                    SetRecoveryError("The recovery character does not belong to this room.");
                    return;
                }
            }
            if (GameManager.Instance.PrimaryPlayer == null)
            {
                byte character = foyerRestartState.foyerRecoveryCharacter;
                if (character == (byte)PlayableCharacters.Gunslinger
                    && !GameStatsManager.Instance.GetFlag(GungeonFlags.GUNSLINGER_UNLOCKED))
                    character = (byte)PlayableCharacters.Eevee;
                if (!SelectCheckpointCharacter(character)) return;
            }
            // The previous run is over. Only its character choice survives.
            foyerRestartState.recoveringIntoFoyer = false;
        }

        private void RetireFoyerRecovery()
        {
            foyerRestartState.recoveringIntoFoyer = false;
            GameManager manager = GameManager.Instance;
            if (manager != null && manager.IsFoyer && manager.PrimaryPlayer == null)
            {
                HostCheckpoint checkpoint = IsClient ? clientHostCheckpoint : continuingHostCheckpoint;
                CheckpointPlayer saved;
                if (checkpoint != null && checkpoint.players.TryGetValue(IsClient ? mySlot : 0, out saved)
                    && saved.identity == participantId)
                {
                    foyerRestartState.foyerRecoveryCharacter = saved.inventory.character;
                    foyerRestartState.foyerRecoveryHost = checkpoint.host;
                    foyerRestartState.foyerRecoverySlot = IsClient ? mySlot : (byte)0;
                    foyerRestartState.recoveringIntoFoyer = true;
                }
                else if (IsClient && pendingClientJournal != null)
                {
                    if (pendingClientJournal.identity == participantId && pendingClientJournal.slot == mySlot)
                    {
                        foyerRestartState.foyerRecoveryCharacter = pendingClientJournal.inventory.character;
                        foyerRestartState.foyerRecoveryHost = pendingClientJournal.host;
                        foyerRestartState.foyerRecoverySlot = mySlot;
                        foyerRestartState.recoveringIntoFoyer = true;
                    }
                    else SetRecoveryError("The recovery character does not belong to this room.");
                }
            }
            RetireSessionRecovery();
        }

        private void RetireSessionRecovery()
        {
            checkpointHandoff.RetireSession();
            checkpointNativeRestores.Clear();
            ResetClientHostContinuation();
            clientRecoveryGate.DiscardJournal();
            clientRecoveryProgress.Retire(clientRecoveryGate.ClearRequirement);
            clientJournalRestores.Clear();
            clientRecoveryCompletions.Clear();
            ClearClientInventoryPreparation();
            foreach (Peer peer in participants.Values)
            {
                peer.recoveryRequired = false;
                peer.hostResumeRequired = false;
                peer.hostResumeSender = null;
            }
            ReleaseRecoveryProtection();
        }

        // Retire only the run. Unlike ResetLocalSessionState this keeps the wire,
        // roster, slots and restart relay. Recovery and lobby still need the old
        // session flags, even if one of the world cleanup calls fails.
        private void RetireRunForFoyer()
        {
            try
            {
                ReleaseRecoveryProtection();
                ClearHostChestCarries();
                CloseCrestConversation(crestConversation);
                TickNpcResponses(true);
                TickNpcConversationLocks(true);
                ResetNpcContributions();
                ResetNpcGunActions();
                ResetNpcShopRecovery();
                ResetNpcWinchesterGames();
                ResetCombatSession();
                ClearEnemies();
                ResetFloorDescriptors();
                ResetSequentialPastQueue();
            }
            catch (Exception e) { LogBoth("Foyer restart teardown failed: " + e); }
            RetireFoyerRecovery();
            RetireFoyerLobby();
            sessionAuthority.RetireRunFlags();
            ResetHeartStorageSession();
            sessionAuthority.ClearFloors();
            sessionFloorFollow.CancelPendingLoads();
            floorArrival.DiscardRoomSeal();
        }

        private void EnterFoyerRestart()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null) return;
            bool keepCharacterEntry = gm.IsFoyer && gm.PrimaryPlayer == null;
            relayAckWait.EndAckWait();
            if (GameManager.LastUsedPlayerPrefab != null
                && GameManager.LastUsedPlayerPrefab.GetComponent<PlayerController>().characterIdentity == PlayableCharacters.Gunslinger
                && !GameStatsManager.Instance.GetFlag(GungeonFlags.GUNSLINGER_UNLOCKED))
                GameManager.LastUsedPlayerPrefab = (GameObject)ResourceCache.Acquire("PlayerEevee");
            RetireRunForFoyer();
            if (gm.IsPaused) gm.ForceUnpause();
            if (keepCharacterEntry)
            {
                LogBoth("Returned to the existing foyer; native character entry retained.");
                return;
            }
            int oldTarget = gm.TargetQuickRestartLevel;
            restartFlags.BeginNativeRestart();
            try
            {
                gm.TargetQuickRestartLevel = 0;
                gm.QuickRestart();
            }
            finally
            {
                restartFlags.EndNativeRestart();
                gm.TargetQuickRestartLevel = oldTarget;
            }
            LogBoth("Returned to the foyer after the run; the session stays connected.");
        }

        private void InvokeNativeCoopRestart(FloorDescriptor destination)
        {
            GameManager gm = GameManager.Instance;
            int oldTarget = gm.TargetQuickRestartLevel;
            if (destination != null)
            {
                int target = -1;
                for (int i = 0; i < gm.dungeonFloors.Count; i++)
                    if (gm.dungeonFloors[i].dungeonSceneName == destination.scene) { target = i; break; }
                if (target < 0)
                {
                    if (!string.IsNullOrEmpty(destination.customFloorKey))
                    {
                        LogBoth("RESTART-SKIP custom floor is not a native quick-restart target: scene="
                            + (destination.scene ?? "") + " customKey=" + destination.customFloorKey);
                        return;
                    }
                    throw new InvalidOperationException("Restart destination is not a native floor.");
                }
                gm.TargetQuickRestartLevel = target;
                gm.CurrentGameMode = destination.shortcutFloor == 0 ? GameManager.GameMode.NORMAL : GameManager.GameMode.SHORTCUT;
                gm.LastShortcutFloorLoaded = destination.shortcutFloor;
                gm.IsLoadingFirstShortcutFloor = destination.firstShortcutFloor;
            }
            restartFlags.BeginNativeRestart();
            try { gm.QuickRestart(new QuickRestartOptions {
                BossRush = destination != null && destination.bossRushMode == BossRushRoutes.Normal }); }
            finally
            {
                restartFlags.EndNativeRestart();
                gm.TargetQuickRestartLevel = oldTarget;
            }
        }

        private FoyerGungeonDoor foyerPartyDoor;
        private float foyerGateScanTimer;
        private readonly FoyerGateDiagnosticCadenceCore foyerGateDiagnostics = new FoyerGateDiagnosticCadenceCore();
        private long foyerGateStarts;

        private void InstallFoyerGateHooks(Harmony harmony)
        {
            InstallFoyerBossRushHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(FoyerGungeonDoor), "OnTriggered"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("FoyerPartyDoorPrefix")));
            harmony.Patch(AccessTools.Method(typeof(FoyerCharacterSelectFlag), "ToggleOverheadElementVisibility"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("FoyerCharacterHintPrefix")));
            LogBoth("Foyer front door waits for the full online party before starting the shared run.");
        }

        public static void FoyerCharacterHintPrefix(ref bool value)
        {
            if (Instance != null && Instance.FoyerLobbyInputHeld()) value = false;
        }

        private static bool IsMainFoyerDoor(FoyerGungeonDoor door)
        {
            return door != null && !door.LoadsCustomLevel && !door.LoadsCharacterSelect
                && !door.ReturnToFoyerFromTutorial && !door.southernDoor;
        }

        public static bool FoyerPartyDoorPrefix(FoyerGungeonDoor __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            GameManager gm = GameManager.Instance;
            if (plugin == null || gm == null || (!plugin.hosting && !plugin.IsClient)
                || (!gm.IsFoyer && !gm.IsLoadingLevel) || __instance == null) return true;
            if (__instance.LoadsCustomLevel) return false;
            if (!IsMainFoyerDoor(__instance)) return true;
            plugin.foyerPartyDoor = __instance;
            // Native OnTriggered sets NoInput and schedules a local-only load.
            // The roster gate owns this transition on both host and clients.
            return false;
        }

        private static Vector2 FoyerAssemblyPoint(FoyerGungeonDoor door)
        {
            return (door.specRigidbody != null ? door.specRigidbody.UnitCenter
                : (Vector2)door.transform.position) + Vector2.down * 1.5f;
        }

        private void ObserveFoyerSlot(int slot, out Vector2 point, out bool connected)
        {
            point = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            GameManager gm = GameManager.Instance;
            if (slot == mySlot)
            {
                connected = (hosting && !IsClient) || (IsClient && mySlot > 0);
                if (connected && gm != null && gm.PrimaryPlayer != null && !gm.PrimaryPlayer.IsGhost
                    && gm.PrimaryPlayer.healthHaver != null && !gm.PrimaryPlayer.healthHaver.IsDead)
                    point = gm.PrimaryPlayer.transform.position;
                return;
            }
            Peer peer;
            connected = remotePlayers.TryGetValue(slot, out peer);
            if (connected && peer.hasPos && peer.hasIdentity && peer.floor == 0
                && Time.unscaledTime - peer.lastPacketTime <= 1.5f) point = peer.netPos;
        }

        private bool EvaluateFoyerGate(FoyerGungeonDoor door, out int present, out int required)
        {
            present = required = 0;
            if (!IsMainFoyerDoor(door)) return false;
            Vector2 center = FoyerAssemblyPoint(door);
            float radiusSquared = ExitGateRadius * ExitGateRadius;
            bool allowed = IsFinite(center.x) && IsFinite(center.y)
                && IsFinite(ExitGateRadius) && ExitGateRadius > 0f;
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                Vector2 point;
                bool connected;
                ObserveFoyerSlot(slot, out point, out connected);
                if (!connected) continue;
                required++;
                float distance = (point - center).sqrMagnitude;
                if (distance <= radiusSquared) present++;
                if (!IsFinite(point.x) || !IsFinite(point.y) || distance > radiusSquared) allowed = false;
            }
            return allowed && required > 0;
        }

        private void TickFoyerGate(float dt)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || !gm.IsFoyer || gm.IsLoadingLevel || gm.PrimaryPlayer == null
                || (!hosting && !IsClient)) return;
            foyerGateScanTimer -= dt;
            if (foyerPartyDoor == null && foyerGateScanTimer <= 0f)
            {
                foyerGateScanTimer = 0.5f;
                foreach (FoyerGungeonDoor door in UnityEngine.Object.FindObjectsOfType<FoyerGungeonDoor>())
                    if (IsMainFoyerDoor(door)) { foyerPartyDoor = door; break; }
            }
            if (!hosting || IsClient || sessionStarted || lobbyStage != 0 || gm.IsPaused || personalPauseActive) return;
            if (UseFoyerRushAssembly())
            {
                if (CountLobbyMembers(lobbyMembers) >= 2 && FoyerRushAssemblyMask() == lobbyMembers)
                    RequestLobbyStart();
                return;
            }
            int present, required;
            if (EvaluateFoyerGate(foyerPartyDoor, out present, out required)
                && required >= 2 && LobbyAdmissionsClear() && LobbyCharactersKnown()
                && (lobbyFoyerMask & lobbyMembers) == lobbyMembers && LobbyExclusiveWorkClear())
                RequestLobbyStart();
            else if (foyerGateDiagnostics.TryReserveRefusal(Time.unscaledTime))
            {
                LogBoth("Foyer gate refused: present=" + present + " required=" + required
                    + " admissions=" + LobbyAdmissionsClear() + " chars=" + LobbyCharactersKnown()
                    + " foyer=" + lobbyFoyerMask + " members=" + lobbyMembers + " epoch=" + lobbyEpoch
                    + " stage=" + lobbyStage + " ready=" + lobbyReady + " work=" + LobbyExclusiveWorkClear());
            }
        }

        private byte FoyerAssemblyMask()
        {
            if (UseFoyerRushAssembly()) return FoyerRushAssemblyMask();
            if (!IsMainFoyerDoor(foyerPartyDoor)) return 0;
            byte mask = 0;
            Vector2 center = FoyerAssemblyPoint(foyerPartyDoor);
            for (int slot = 0; slot <= MaxPeers; slot++)
            {
                Vector2 point;
                bool connected;
                ObserveFoyerSlot(slot, out point, out connected);
                if (connected && (point - center).sqrMagnitude <= ExitGateRadius * ExitGateRadius)
                    mask |= (byte)(1 << slot);
            }
            return (byte)(mask & lobbyMembers & lobbyFoyerMask & ~lobbyHoldMask);
        }

        private void DrawAssemblyHint(Vector2 point, string text)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.MainCameraController == null || gm.PrimaryPlayer == null
                || gm.IsLoadingLevel || GameManager.IsBossIntro
                || ((Vector2)gm.PrimaryPlayer.transform.position - point).sqrMagnitude > 144f) return;
            Vector3 screen = gm.MainCameraController.Camera.WorldToScreenPoint(point);
            if (screen.z < 0f || screen.x < 0f || screen.x > Screen.width || screen.y < 0f || screen.y > Screen.height) return;
            // P5-27：大厅集合提示框随 HudScale() 缩放（框 240x24、边距 8/16/32、偏移 -50、字号 12）。
            float scale = HudScale();
            float width = Mathf.Min(240f * scale, Screen.width - 16f * scale);
            float left = Mathf.Clamp(screen.x - width * 0.5f, 8f * scale, Screen.width - width - 8f * scale);
            UiSkin.DrawTip(new Rect(left,
                Mathf.Clamp(Screen.height - screen.y - 50f * scale, 8f * scale, Screen.height - 32f * scale),
                width, 24f * scale), text, Mathf.Max(12, Mathf.RoundToInt(12f * scale)));
        }

        private void DrawFoyerGateHint()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || !gm.IsFoyer || gm.IsPaused || personalPauseActive || sessionStarted
                || (!hosting && !IsClient)) return;
            bool rush = UseFoyerRushAssembly() && foyerRushFloor != null;
            if (!rush && foyerPartyDoor == null) return;
            int members = CountLobbyMembers(lobbyMembers);
            if (members > 0) DrawAssemblyHint(rush ? foyerRushFloor.UnitCenter : FoyerAssemblyPoint(foyerPartyDoor),
                lobbyStage == 2 ? "\u51fa\u53d1 " + lobbySeconds
                : "\u7b49\u5f85\u5168\u5458\u96c6\u5408 " + CountLobbyMembers(lobbyReady) + "/" + members);
        }
    }
}
