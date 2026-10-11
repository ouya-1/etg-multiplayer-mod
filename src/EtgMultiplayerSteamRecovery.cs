using System;
using Steamworks;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private CallResult<LobbyEnter_t> steamMembershipRecovery;
        private float steamMembershipRecoveryDeadline;

        private void CancelSteamMembershipRecovery()
        {
            // Cancelling CallResult does not cancel JoinLobby in Steam. Keep its
            // bounded pending callback alive to leave a late, obsolete success.
            steamMembershipRecovery = null;
            steamMembershipRecoveryDeadline = 0f;
        }

        private void RetrySteamMembershipRecovery(string reason)
        {
            CancelSteamMembershipRecovery();
            steamError = reason;
            if (steamLobby == null) return;
            double delay;
            if (!steamLobby.BeginReconnect(Time.realtimeSinceStartup, out delay))
            {
                LeaveSteamLobby("membership-recovery-exhausted");
                steamError = MenuText("Could not recover room membership. The original host must keep your seat.",
                    "无法恢复房间成员关系，请确认原房主仍保留你的席位。");
            }
        }

        private void TickSteamMembershipRecovery()
        {
            if (steamMembershipRecovery != null && Time.unscaledTime >= steamMembershipRecoveryDeadline)
                RetrySteamMembershipRecovery(MenuText("Room membership recovery timed out; retrying.",
                    "恢复房间成员关系超时，正在重试。"));
        }

        private void BeginSteamMembershipRecovery()
        {
            if (steamMembershipRecovery != null || steamLobby == null || !IsClient
                || steamLobbyId.m_SteamID == 0UL) return;
            if (steamPendingJoins.Count >= 4)
            {
                RetrySteamMembershipRecovery(MenuText("Waiting for pending Steam room requests.",
                    "正在等待之前的 Steam 房间请求结束。"));
                return;
            }
            CSteamID target = steamLobbyId;
            SteamLobbySession session = steamLobby;
            int generation = session.OperationGeneration;
            CallResult<LobbyEnter_t> call = null;
            try
            {
                SteamMatchmaking.RequestLobbyData(target);
                bool recovering;
                if (!ValidateSteamRoomAuthority(target,
                    SteamMatchmaking.GetLobbyData(target, SteamLobbyMetadata.Key), out recovering)
                    || SteamMatchmaking.GetLobbyOwner(target).m_SteamID.ToString(
                        System.Globalization.CultureInfo.InvariantCulture) != session.HostSteamId)
                {
                    RetrySteamMembershipRecovery(MenuText("The room has not confirmed a retained seat.",
                        "房间尚未确认保留席位，正在重试。"));
                    return;
                }
                steamError = MenuText("Restoring membership in the original Steam room.",
                    "正在恢复原 Steam 房间成员关系。");
                call = CallResult<LobbyEnter_t>.Create(delegate(LobbyEnter_t result, bool io)
                {
                    steamPendingJoins.Remove(call);
                    bool stale = steamMembershipRecovery != call || steamLobby != session
                        || session.OperationGeneration != generation || steamLobbyId != target || !IsClient;
                    NoteSteamCallback("membership-recovery", stale);
                    if (stale)
                    {
                        ReleaseStaleSteamLobby(result.m_ulSteamIDLobby);
                        return;
                    }
                    steamMembershipRecovery = null;
                    steamMembershipRecoveryDeadline = 0f;
                    bool restored;
                    if (io || result.m_ulSteamIDLobby != target.m_SteamID
                        || result.m_EChatRoomEnterResponse != (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess
                        || !ValidateSteamRoomAuthority(target,
                            SteamMatchmaking.GetLobbyData(target, SteamLobbyMetadata.Key), out restored)
                        || SteamMatchmaking.GetLobbyOwner(target).m_SteamID.ToString(
                            System.Globalization.CultureInfo.InvariantCulture) != session.HostSteamId
                        || !IsActualSteamMember(target, OwnSteamId()))
                    {
                        RetrySteamMembershipRecovery(MenuText("Room membership recovery was refused; retrying.",
                            "恢复房间成员关系被拒绝，正在重试。"));
                        return;
                    }
                    RefreshSteamRoster();
                    steamError = "";
                    helloTimer = 0f;
                    LogBoth("Steam room membership restored; resuming the existing participant.");
                });
                steamMembershipRecovery = call;
                steamPendingJoins.Add(call);
                steamMembershipRecoveryDeadline = Time.unscaledTime + 10f;
                call.Set(SteamMatchmaking.JoinLobby(target));
            }
            catch (Exception error)
            {
                if (call != null)
                {
                    call.Cancel();
                    steamPendingJoins.Remove(call);
                }
                RetrySteamMembershipRecovery(error.Message);
            }
        }
    }
}
