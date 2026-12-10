using System;
using HarmonyLib;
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

        private void HandleRemoteLeave()
        {
            if (!IsClient || leavingSession) return;
            remoteLeavePending = true;
            remoteLeaveWire = wireSessionId;
            remoteLeaveEpoch = sessionEpoch;
            remoteLeaveSource = manualPeer;
            peers.TryGetValue(manualPeer, out remoteLeavePeer);
        }

        private bool TickRemoteLeave()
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
            LogBoth("Host requested cooperative leave.");
            if (Foyer.DoMainMenu && networkMenu != null)
            {
                CloseTeamRoom(MenuText("The host disbanded the team.", "房主已解散队伍。"), false);
                return true;
            }
            bool clearRunMidGameSave = sessionStarted || settlementPending || settlementFinalized
                || myFloor > 0 || hostFloorCounter > 0;
            // V-1 遗留①：会话离开时把本进程的全帧序列落盘（开关关闭时是空操作）。
            DumpFrameSeries();
            ReleaseRecoveryProtection();
            ResetLocalSessionState();
            if (clearRunMidGameSave)
            {
                try
                {
                    SaveManager.DeleteCurrentSlotMidGameSave();
                    LogBoth("Deleted multiplayer mid-game save on host-initiated exit.");
                }
                catch (Exception saveError)
                {
                    LogBoth("Failed to delete multiplayer mid-game save: " + saveError.Message);
                }
            }
            SteamSessionTeardown("host-left");
            linkError = "Host left the multiplayer session.";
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
