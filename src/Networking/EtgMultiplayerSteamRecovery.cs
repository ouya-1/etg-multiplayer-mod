using System;
using Steamworks;
using UnityEngine;

namespace EtgMultiplayer
{
    internal interface ISteamMembershipRecoveryPort<TSlot> where TSlot : class
    {
        SteamLobbySession Session { get; }
        CSteamID Target { get; }
        bool Client { get; }
        int PendingJoins { get; }
        bool Retained(CSteamID target, SteamLobbySession session, bool requestData);
        bool Member(CSteamID target);
        TSlot Reserve(Action<LobbyEnter_t, bool> callback);
        void Join(TSlot call, CSteamID target);
        void CancelSlot(TSlot call);
        void Note(bool stale);
        void Release(ulong lobby);
        void LeaveUnverified(CSteamID target);
        void Restored();
        string Text(string english, string chinese);
        void Report(string reason);
        void LeaveExhausted();
    }

    internal sealed class SteamMembershipRecovery<TSlot> where TSlot : class
    {
        private TSlot steamMembershipRecovery;
        private float steamMembershipRecoveryDeadline;
        internal bool RequiresConfirmation { get; private set; }

        internal void Cancel()
        {
            // Cancelling CallResult does not cancel JoinLobby in Steam. Keep its
            // bounded pending callback alive to leave a late, obsolete success.
            steamMembershipRecovery = null;
            steamMembershipRecoveryDeadline = 0f;
            RequiresConfirmation = false;
        }

        private void Retry(ISteamMembershipRecoveryPort<TSlot> bridge, string reason)
        {
            steamMembershipRecovery = null;
            bridge.Report(reason);
            if (bridge.Session == null) return;
            double delay;
            if (!bridge.Session.BeginReconnect(Time.realtimeSinceStartup, out delay))
            {
                bridge.LeaveExhausted();
                bridge.Report(bridge.Text("Could not recover room membership. The original host must keep your seat.",
                    "无法恢复房间成员关系，请确认原房主仍保留你的席位。"));
            }
        }

        internal bool ExpireIfDue(ISteamMembershipRecoveryPort<TSlot> bridge)
        {
            if (steamMembershipRecovery == null || Time.unscaledTime < steamMembershipRecoveryDeadline) return false;
            Retry(bridge, bridge.Text("Room membership recovery timed out; retrying.",
                "恢复房间成员关系超时，正在重试。"));
            return true;
        }

        internal void Begin(ISteamMembershipRecoveryPort<TSlot> bridge)
        {
            if (steamMembershipRecovery != null || bridge.Session == null || !bridge.Client
                || bridge.Target.m_SteamID == 0UL) return;
            RequiresConfirmation = true;
            if (bridge.PendingJoins >= 4)
            {
                Retry(bridge, bridge.Text("Waiting for pending Steam room requests.",
                    "正在等待之前的 Steam 房间请求结束。"));
                return;
            }
            CSteamID target = bridge.Target;
            SteamLobbySession session = bridge.Session;
            int generation = session.OperationGeneration;
            TSlot call = null;
            try
            {
                if (!bridge.Retained(target, session, true))
                {
                    Retry(bridge, bridge.Text("The room has not confirmed a retained seat.",
                        "房间尚未确认保留席位，正在重试。"));
                    return;
                }
                bridge.Report(bridge.Text("Restoring membership in the original Steam room.",
                    "正在恢复原 Steam 房间成员关系。"));
                call = bridge.Reserve(delegate(LobbyEnter_t result, bool io)
                {
                    bool stale = steamMembershipRecovery != call || bridge.Session != session
                        || session.OperationGeneration != generation || bridge.Target != target || !bridge.Client;
                    if (!stale) stale = ExpireIfDue(bridge);
                    bridge.Note(stale);
                    if (stale)
                    {
                        bridge.Release(result.m_ulSteamIDLobby);
                        return;
                    }
                    bool entered = !io && result.m_ulSteamIDLobby == target.m_SteamID
                        && result.m_EChatRoomEnterResponse == (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess;
                    if (!entered || !bridge.Retained(target, session, false) || !bridge.Member(target))
                    {
                        if (entered) bridge.LeaveUnverified(target);
                        Retry(bridge, bridge.Text("Room membership recovery was refused; retrying.",
                            "恢复房间成员关系被拒绝，正在重试。"));
                        return;
                    }
                    Cancel();
                    bridge.Restored();
                });
                steamMembershipRecovery = call;
                steamMembershipRecoveryDeadline = Time.unscaledTime + 10f;
                bridge.Join(call, target);
            }
            catch (Exception error)
            {
                if (call != null) bridge.CancelSlot(call);
                Retry(bridge, error.Message);
            }
        }
    }
}
