using System;
using System.Net;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // A coordinated restart returns the whole party to the Breach (the
        // multiplayer lobby foyer) instead of dumping everyone straight into
        // a new first floor: the run is torn down, the network session stays
        // connected, and the party re-enters the gungeon together through
        // the front-door gate like a fresh session.
        private const byte MsgRestartFoyer = 0x83;
        private bool coordinatedRestart;
        private bool nextFloorRestartsRun;
        private bool pendingFoyerRestart;
        private bool enteringFoyerRestart;
        private byte foyerRestartSequence;
        private byte appliedFoyerRestartSequence;
        private byte[] foyerRestartPacket;
        private int foyerRestartRemaining;
        private float foyerRestartRetryAt = -1f;
        private bool recoveringIntoFoyer;

        private void ResetFoyerRestartSession()
        {
            gunslingerRelayPending = false;
            pendingFoyerRestart = enteringFoyerRestart = recoveringIntoFoyer = false;
            foyerRestartSequence = appliedFoyerRestartSequence = 0;
            foyerRestartPacket = null;
            foyerRestartRemaining = 0;
            foyerRestartRetryAt = -1f;
        }

        private void RestartToFoyer()
        {
            GameManager gm = GameManager.Instance;
            if (!hosting || IsClient || !sessionStarted || gm == null || gm.IsLoadingLevel) return;
            if (enteringFoyerRestart) return;
            enteringFoyerRestart = true;
            try
            {
                LogBoth("Host requested a coordinated return to the foyer.");
                byte[] packet = BuildPacket(MsgRestartFoyer, 0, Vector3.zero);
                // A per-restart sequence lets clients discard the redundant
                // retransmits below instead of replaying the reload.
                packet[6] = ++foyerRestartSequence;
                if (packet[6] == 0) packet[6] = ++foyerRestartSequence;
                foyerRestartPacket = packet;
                foyerRestartRemaining = 4;
                foyerRestartRetryAt = Time.unscaledTime + 0.5f;
                BroadcastPacket(packet);
                EnterFoyerRestart();
            }
            finally { enteringFoyerRestart = false; }
        }

        private void TickFoyerRestartRelay()
        {
            if (foyerRestartPacket == null) return;
            if (foyerRestartRemaining <= 0 && !lobbyReturning) { foyerRestartPacket = null; return; }
            if (Time.unscaledTime < foyerRestartRetryAt) return;
            BroadcastPacket(foyerRestartPacket);
            if (foyerRestartRemaining > 0) foyerRestartRemaining--;
            foyerRestartRetryAt = Time.unscaledTime + 0.5f;
        }

        // Client side: the host's raw 0x83 arrives outside the world envelope
        // (session control, like the leave message); defer the actual reload
        // to the main update loop.  Retransmits of the same sequence are
        // discarded so the foyer reload runs exactly once.
        private void HandleRestartFoyerPacket(byte[] packet, PeerHandle from)
        {
            if (!IsClient || packet.Length < PacketSize || mySlot == 0
                || !HasManualPeer || !from.Equals(manualPeer)) return;
            byte sequence = packet[6];
            if (sequence == 0
                || (appliedFoyerRestartSequence != 0
                    && unchecked((sbyte)(sequence - appliedFoyerRestartSequence)) <= 0)) return;
            appliedFoyerRestartSequence = sequence;
            LogBoth("Host requested a coordinated return to the foyer.");
            if (!sessionStarted && GameManager.HasInstance && GameManager.Instance.IsFoyer)
            {
                // A restarted client joins through the native selector. A
                // quick restart here has no player to preserve and strands it.
                recoveringIntoFoyer = pendingClientJournal != null;
                LogBoth("Return acknowledged in the existing foyer; native character entry retained.");
                return;
            }
            pendingFoyerRestart = true;
        }

        private void TickFoyerRestart()
        {
            TickGunslingerRelay();
            TickFoyerRestartRelay();
            if (recoveringIntoFoyer) TickFoyerRecoveryCharacter();
            if (!pendingFoyerRestart || !GameManager.HasInstance) return;
            GameManager gm = GameManager.Instance;
            if (gm.IsLoadingLevel) return;
            pendingFoyerRestart = false;
            EnterFoyerRestart();
        }

        private void TickFoyerRecoveryCharacter()
        {
            if (!IsClient || sessionStarted || pendingClientJournal == null)
            {
                recoveringIntoFoyer = false;
                return;
            }
            if (!clientTeamEntryGranted || !GameManager.HasInstance || GameManager.Instance.IsLoadingLevel
                || !GameManager.Instance.IsFoyer || Foyer.DoMainMenu) return;
            Guid host = ParticipantForSlot(0);
            if (host == Guid.Empty) return;
            if (pendingClientJournal.identity != participantId || pendingClientJournal.slot != mySlot
                || pendingClientJournal.host != host)
            {
                recoveringIntoFoyer = false;
                SetRecoveryError("The recovery character does not belong to this room.");
                return;
            }
            if (GameManager.Instance.PrimaryPlayer == null)
            {
                SelectRecoveredCharacter();
                return;
            }
            // The previous run is over. Only its character choice survives.
            recoveringIntoFoyer = false;
            pendingClientJournal = null;
            clientRecoveryRequired = clientRecoveryApplied = recoverySelectingCharacter = false;
            ClearClientInventoryPreparation();
            ReleaseRecoveryProtection();
        }

        // Tears the finished run down while keeping the network session
        // (peers, slots, roster) intact, then reloads the Breach with the
        // same character through a native quick restart targeting floor 0
        // (dungeonFloors[0] is tt_foyer).
        private void EnterFoyerRestart()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null) return;
            gunslingerRelayPending = false;
            if (GameManager.LastUsedPlayerPrefab != null
                && GameManager.LastUsedPlayerPrefab.GetComponent<PlayerController>().characterIdentity == PlayableCharacters.Gunslinger
                && !GameStatsManager.Instance.GetFlag(GungeonFlags.GUNSLINGER_UNLOCKED))
                GameManager.LastUsedPlayerPrefab = (GameObject)ResourceCache.Acquire("PlayerEevee");
            try
            {
                ReleaseRecoveryProtection();
                ResetCoopSession();
                ResetCombatSession();
                ClearEnemies();
                ResetFloorDescriptors();
                ResetRoomCapacityState();
            }
            catch (Exception e) { LogBoth("Foyer restart teardown failed: " + e); }
            RetireFoyerLobby();
            sessionStarted = false;
            sessionEpoch = 0;
            hostFloorCounter = myFloor = 0;
            pendingStartSeen = false;
            followLoadTimer = startLoadTimer = -1f;
            hasPendingRoomSeal = false;
            if (gm.IsPaused) gm.ForceUnpause();
            int oldTarget = gm.TargetQuickRestartLevel;
            coordinatedRestart = true;
            try
            {
                gm.TargetQuickRestartLevel = 0;
                gm.QuickRestart();
            }
            finally
            {
                coordinatedRestart = false;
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
                if (target < 0) throw new InvalidOperationException("Restart destination is not a native floor.");
                gm.TargetQuickRestartLevel = target;
                gm.CurrentGameMode = destination.shortcutFloor == 0 ? GameManager.GameMode.NORMAL : GameManager.GameMode.SHORTCUT;
                gm.LastShortcutFloorLoaded = destination.shortcutFloor;
                gm.IsLoadingFirstShortcutFloor = destination.firstShortcutFloor;
            }
            coordinatedRestart = true;
            try { gm.QuickRestart(new QuickRestartOptions {
                BossRush = destination != null && destination.bossRushMode == BossRushRoutes.Normal }); }
            finally
            {
                coordinatedRestart = false;
                gm.TargetQuickRestartLevel = oldTarget;
            }
        }
    }
}
