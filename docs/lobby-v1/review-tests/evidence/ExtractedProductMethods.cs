using System;
using System.Globalization;
using Steamworks;
using UnityEngine;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
        private void OnSteamP2PSessionRequest(P2PSessionRequest_t request)
        {
            NoteSteamCallback("p2p-session-request", false);
            steamSessionRequests++;
            // 计划 16.2 第 6 条：只接受当前 lobby 的预期 peer。
            string sender = request.m_steamIDRemote.m_SteamID.ToString(CultureInfo.InvariantCulture);
            bool expected = steamLobby != null && steamLobby.ExpectedPeer(sender, sender == steamLobby.HostSteamId);
            if (expected)
            {
                try { SteamNetworking.AcceptP2PSessionWithUser(request.m_steamIDRemote); }
                catch (Exception error) { steamError = error.Message; }
                steamPacketsAccepted++;
                SetSteamEvent("p2p-session-accepted");
                LogBoth("Steam P2P session request accepted from " + sender);
                return;
            }
            steamError = "unexpected-peer:" + sender;
            SetSteamEvent("p2p-session-refused");
            LogBoth("Steam P2P session request REFUSED from " + sender
                + " (not in the expected roster of this lobby).");
        }
        private void OnSteamP2PSessionConnectFail(P2PSessionConnectFail_t failure)
        {
            NoteSteamCallback("p2p-connect-fail", false);
            steamSessionFailures++;
            string sender = failure.m_steamIDRemote.m_SteamID.ToString(CultureInfo.InvariantCulture);
            if (steamLobby != null) steamLobby.NoteSessionFailure("p2p-error-" + failure.m_eP2PSessionError);
            if (steamTransport != null)
            {
                SteamNetworking.CloseP2PSessionWithUser(failure.m_steamIDRemote);
                steamTransport.NotePeerFailed(sender);
            }
            LogBoth("Steam P2P connect fail from " + sender + " error=" + failure.m_eP2PSessionError
                + " -> Suspended (durable participant state kept)");
            SetSteamEvent("p2p-connect-fail");
            // 失败必须让玩家看见（2026-09-19 用户反馈"P2P 连接失败没有提示"）：
            // steamError 进菜单状态行；还在主菜单等加入的人再弹一条像素横幅
            // （已进局的 P2P 断开由断线/恢复横幅负责，不在这里重复弹）。
            string reason = MenuText("Steam P2P connection failed (error " + failure.m_eP2PSessionError + ").",
                "Steam P2P 连接失败（错误 " + failure.m_eP2PSessionError + "）。");
            steamError = reason;
            if (!sessionStarted) SetSteamNotice(reason, 8f);
        }
        private void TickSteamReconnect(float dt)
        {
            if (steamLobby.Phase != SteamLobbyPhase.Suspended && steamLobby.Phase != SteamLobbyPhase.Reconnecting) return;
            double now = Time.realtimeSinceStartup;
            if (steamLobby.Phase == SteamLobbyPhase.Suspended)
            {
                double delay;
                if (!steamLobby.BeginReconnect(now, out delay))
                {
                    LeaveSteamLobby("reconnect-exhausted");
                    return;
                }
                LogBoth("Steam reconnect scheduled in " + delay.ToString("0.00", CultureInfo.InvariantCulture)
                    + "s attempt=" + steamLobby.ReconnectAttempts);
                return;
            }
            if (!steamLobby.ReconnectDue(now)) return;
            // 重连=重新 JoinLobby + 重新校验 metadata + 重新开 P2P（计划 16.3）。
            if (steamLobbyId.m_SteamID != 0UL) BeginSteamJoinLobby(steamLobbyId.m_SteamID.ToString(CultureInfo.InvariantCulture));
        }
        public bool BeginSteamJoinLobby(string lobbyId)
        {
            steamError = ""; // 重试先清掉上一次的失败提示
            InstallSteamBridge();
            if (steamLobby == null || !steamLobby.SteamEntryAvailable)
            {
                SetSteamEvent("unavailable");
                return false;
            }
            string value = (lobbyId ?? "").Trim();
            ulong parsed;
            if (!ulong.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
            {
                SetSteamEvent("bad-lobby-id");
                return false;
            }
            steamOperation = steamLobby.BeginJoinLobby(value);
            try
            {
                SteamAPICall_t call = SteamMatchmaking.JoinLobby(new CSteamID(parsed));
                steamJoinResult.Set(call);
                LogBoth("Steam lobby join requested: lobby=" + value + " gen=" + steamOperation);
                return true;
            }
            catch (Exception error)
            {
                steamError = error.Message;
                steamLobby.HandleLobbyEnter(steamOperation, false, "", "", 0,
                    WireProtocol.Revision, RecoveryFormat, steamContentHash);
                SetSteamEvent("join-call-failed:" + error.Message);
                return false;
            }
        }
        private void OnSteamLobbyEnter(LobbyEnter_t result, bool ioFailure)
        {
            bool stale = steamLobby == null || steamLobby.OperationGeneration != steamOperation;
            NoteSteamCallback("lobby-enter", stale);
            steamEnterResults++;
            bool ok = !ioFailure && result.m_EChatRoomEnterResponse == (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess;
            CSteamID lobby = new CSteamID(result.m_ulSteamIDLobby);
            string lobbyId = result.m_ulSteamIDLobby.ToString(CultureInfo.InvariantCulture);
            string metadata = ok ? SteamMatchmaking.GetLobbyData(lobby, SteamLobbyMetadata.Key) : "";
            int members = ok ? SteamMatchmaking.GetNumLobbyMembers(lobby) : 0;
            steamLastEnterDetail = "response=" + result.m_EChatRoomEnterResponse + " locked="
                + (result.m_bLocked ? 1 : 0) + " io=" + (ioFailure ? 1 : 0) + " members=" + members;
            LogBoth("Steam lobby enter callback: response=" + result.m_EChatRoomEnterResponse + " io=" + ioFailure
                + " lobby=" + lobbyId + " members=" + members + " gen=" + steamOperation);
            if (steamLobby == null) return;
            SteamLobbyDecision decision = steamLobby.HandleLobbyEnter(steamOperation, ok, lobbyId, metadata,
                members, WireProtocol.Revision, RecoveryFormat, steamContentHash);
            // 迟到的成功回调不许留下"当前 lobby"：状态机那边已经拒了它，这里也不能把它记成自己的房间
            // （否则邀请面板会把好友拉进一个已经不属于这次操作的 lobby）。
            steamLobbyId = ok && !stale ? lobby : default(CSteamID);
            if (decision.OpenTransport) OpenSteamTransport(steamLobby.HostSteamId);
            else if (decision.ReleaseHalfBuilt) LeaveSteamLobby(decision.Reason);
            SetSteamEvent(decision.Reason);
        }
        private void OnSteamLobbyCreated(LobbyCreated_t result, bool ioFailure)
        {
            bool stale = steamLobby == null || steamLobby.OperationGeneration != steamOperation;
            NoteSteamCallback("lobby-created", stale);
            steamCreateResults++;
            if (stale)
            {
                LogBoth("Steam lobby created result arrived for a superseded operation (gen="
                    + steamOperation + " now=" + (steamLobby == null ? -1 : steamLobby.OperationGeneration)
                    + "); the state machine refuses to revive it.");
            }
            bool ok = !ioFailure && result.m_eResult == EResult.k_EResultOK && result.m_ulSteamIDLobby != 0UL;
            string lobbyId = result.m_ulSteamIDLobby.ToString(CultureInfo.InvariantCulture);
            LogBoth("Steam lobby created callback: result=" + result.m_eResult + " io=" + ioFailure
                + " lobby=" + (ok ? lobbyId : "none") + " gen=" + steamOperation);
            if (steamLobby == null) return;
            bool accepted = steamLobby.HandleLobbyCreated(steamOperation, ok, lobbyId);
            if (!accepted) { SetSteamEvent("lobby-created-rejected"); return; }
            steamLobbyId = new CSteamID(result.m_ulSteamIDLobby);
            PublishSteamMetadata(steamLobbyId);
            SetSteamEvent("lobby-ready");
        }
        private bool UseSteamTransport()
        {
            if (sessionStarted || hosting || HasManualPeer)
            {
                LogBoth("Transport switch to steam refused: a session is already bound to "
                    + TransportName(activeTransportKind) + ".");
                return false;
            }
            InstallSteamTransport();
            if (steamTransport == null) return false;
            activeTransport = steamTransport;
            activeTransportKind = TransportKind.Steam;
            return true;
        }
} }