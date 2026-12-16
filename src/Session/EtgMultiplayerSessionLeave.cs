using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool remoteLeavePending;
        private Guid remoteLeaveWire;
        private uint remoteLeaveEpoch;
        private PeerHandle remoteLeaveSource;
        private Peer remoteLeavePeer;
        private float remoteLeaveRetryAt;

        // The host waits for the same reward receipts before either a disconnect or a
        // connected return. The coroutine resumes the original path with the wait skipped.
        private bool DeferExitForRewardAcks(bool toFoyer)
        {
            int unconfirmed;
            if (!HasPendingCoopPastRewardAcks(out unconfirmed)) return false;
            if (coopPastExitWaitRoutine == null)
                coopPastExitWaitRoutine = StartCoroutine(WaitCoopPastRewardsThenExitCR(toFoyer));
            return true;
        }

        private void NotifyManualPeerOfLeave(byte[] leave)
        {
            for (int attempt = 0; attempt < NativeLeaveSendCount; attempt++)
                SendTo(leave, manualPeer);
        }

        // Snapshot before resetting the run (and before any deferred Steam flush).
        private bool ShouldClearRunMidGameSave()
        {
            return sessionStarted || settlementPending || settlementFinalized
                || myFloor > 0 || hostFloorCounter > 0;
        }

        // Only the two in-game exits to the main menu own the native save. Room
        // replacement, menu cancellation and a connected restart never come here.
        private void RetireSessionForMainMenu(bool clearRunMidGameSave, bool hostInitiated)
        {
            ReleaseRecoveryProtection();
            if (!hostInitiated) ResetSequentialPastQueue();
            ResetLocalSessionState();
            if (clearRunMidGameSave)
            {
                try
                {
                    SaveManager.DeleteCurrentSlotMidGameSave();
                    LogBoth(hostInitiated ? "Deleted multiplayer mid-game save on host-initiated exit."
                        : "Deleted multiplayer mid-game save on session exit.");
                }
                catch (Exception saveError)
                {
                    LogBoth("Failed to delete multiplayer mid-game save: " + saveError.Message);
                }
            }
            SteamSessionTeardown(hostInitiated ? "host-left" : "leave-multiplayer");
            connectionState.SetLinkError(hostInitiated ? "Host left the multiplayer session." : "");
        }

        private void HandleRemoteLeave()
        {
            if (!IsClient || leavingSession) return;
            remoteLeavePending = true;
            remoteLeaveWire = wireSessionId;
            remoteLeaveEpoch = sessionEpoch;
            remoteLeaveSource = manualPeer;
            peers.TryGetValue(manualPeer, out remoteLeavePeer);
        }

        // A failed write keeps the request bound to this exact session and peer.
        private bool TryConsumeRemoteLeave()
        {
            if (!remoteLeavePending || leavingSession) return false;
            Peer peer;
            if (!IsClient || wireSessionId != remoteLeaveWire || sessionEpoch != remoteLeaveEpoch
                || !manualPeer.Equals(remoteLeaveSource) || !peers.TryGetValue(remoteLeaveSource, out peer)
                || !ReferenceEquals(peer, remoteLeavePeer))
            {
                remoteLeavePending = false;
                remoteLeaveRetryAt = 0f;
                return false;
            }
            if (Time.unscaledTime < remoteLeaveRetryAt) return false;
            if (!FlushRecoveryWrites(true, true))
            {
                remoteLeaveRetryAt = Time.unscaledTime + RecoveryPersistSeconds;
                LogBoth("Host leave awaits recovery writes; session retained.");
                return false;
            }
            remoteLeavePending = false;
            remoteLeaveRetryAt = 0f;
            return true;
        }

        private bool TickRemoteLeave()
        {
            if (!TryConsumeRemoteLeave()) return false;
            LogBoth("Host requested cooperative leave.");
            if (Foyer.DoMainMenu && networkMenu != null)
            {
                CloseTeamRoom(MenuText("The host disbanded the team.", "房主已解散队伍。"), false);
                return true;
            }
            bool clearRunMidGameSave = ShouldClearRunMidGameSave();
            DumpFrameSeries();
            RetireSessionForMainMenu(clearRunMidGameSave, hostInitiated: true);
            if (GameManager.HasInstance && GameManager.Instance.IsPaused) GameManager.Instance.ForceUnpause();
            // Land on the multiplayer choose view like a self-initiated leave.
            if (GameManager.HasInstance)
            {
                GameManager.Instance.LoadMainMenu();
                reopenNetworkMenuAfterLeave = true;
            }
            return true;
        }
    }
}
