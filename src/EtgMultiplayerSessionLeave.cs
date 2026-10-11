using System;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void HandleRemoteLeave()
        {
            if (!IsClient) return;
            LogBoth("Host requested cooperative leave.");
            if (Foyer.DoMainMenu && networkMenu != null)
            {
                CloseTeamRoom(MenuText("The host disbanded the team.", "房主已解散队伍。"), false);
                return;
            }
            // V-1 遗留①：会话离开时把本进程的全帧序列落盘（开关关闭时是空操作）。
            DumpFrameSeries();
            ReleaseRecoveryProtection();
            SteamSessionTeardown("host-left");
            ResetLocalSessionState();
            linkError = "Host left the multiplayer session.";
            if (GameManager.HasInstance && GameManager.Instance.IsPaused) GameManager.Instance.ForceUnpause();
            // Land on the multiplayer choose view like a self-initiated leave.
            if (GameManager.HasInstance)
            {
                GameManager.Instance.LoadMainMenu();
                reopenNetworkMenuAfterLeave = true;
            }
        }
    }
}
