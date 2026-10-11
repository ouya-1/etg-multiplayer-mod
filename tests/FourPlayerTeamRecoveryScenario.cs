using System;
using System.Collections;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    // Fixture-only packet loss around the real UDP adapter. No production
    // timeout/connection state is edited; all transitions run on elapsed time.
    private sealed class TeamOutageTransport : ITransport
    {
        private readonly ITransport inner;
        public int dropped;
        public TeamOutageTransport(ITransport transport) { inner = transport; }
        public TransportState State { get { return inner.State; } }
        public int MaxDatagramBytes { get { return inner.MaxDatagramBytes; } }
        // R14（计划 5.2）：这个夹具只负责**丢包**，所以 inner 的四态必须原样传递——
        // 尤其不许把 `NotConnected`/`WouldBlock` 折叠成同一个"失败"，否则注入的故障会
        // 把真实的重试语义一起掩盖掉。
        public ReceiveResult Receive(out ReceivedPacket packet)
        {
            packet = null;
            for (int i = 0; i < 256; i++)
            {
                ReceivedPacket candidate;
                ReceiveResult result = inner.Receive(out candidate);
                if (result != ReceiveResult.Packet) return result;
                dropped++;
            }
            // 已经消费掉 256 个条目却没交给业务层：这正是 `Rejected` 的含义（有进展、无投递）。
            packet = null;
            return ReceiveResult.Rejected;
        }
        public SendResult TrySend(PeerHandle peer, TransportSendPolicy policy, byte[] buffer, int offset, int count)
        {
            dropped++;
            return SendResult.Dropped;
        }
        public void Close(PeerHandle peer, DisconnectReason reason) { inner.Close(peer, reason); }
        public void Dispose() { }
    }

    private IEnumerator RejoinTeamFromIpMenu()
    {
        Field<dfButton>("networkJoinButton").DoClick();
        yield return YieldUnscaled(0.2f);
        NativeAddressText(Field<dfTextbox>("networkAddressInput"),
            Argument(Environment.GetCommandLineArgs(), "-etgm-menu-target"));
        Field<dfButton>("networkConnectButton").DoClick();
        yield return WaitFor("rejoin reaches the team room", delegate
        {
            return Field<byte>("mySlot") > 0 && Convert.ToBoolean(InvokeWith("SteamBoardActive"))
                && !Convert.ToBoolean(InvokeWith("TeamHostDisconnected"));
        }, 25f);
    }

    private IEnumerator RunTeamRecoveryChecks()
    {
        dfPanel panel = Field<dfPanel>("networkMenu");
        CheckLobbyNavigation(panel, "team commands");
        // Exercise the same native notice label used by Steam without creating
        // a public room or requiring another account in the loopback fixture.
        InvokeWith("SetSteamNotice", "Steam 邀请面板打开失败，请稍后重试。", 8f);
        yield return YieldUnscaled(0.4f);
        Check(Field<dfLabel>("teamRoomNotice").IsVisible
            && Field<dfLabel>("teamRoomNotice").Text.Contains("失败"),
            "team operation failure remains visible after repeated UI ticks");
        Check(Field<dfLabel>("networkSteamStatus").Text.Contains("4/4"),
            "operation notice does not replace connection information");
        yield return CaptureLobbyPage("lobby-team-notice");
        Mark("team-notice-checked");
        yield return WaitFor("all team notices checked", delegate { return AllMarked("team-notice-checked"); }, 20f);
        if (failed) yield break;

        if (role != "A")
        {
            byte slot = Field<byte>("mySlot");
            ITransport original = Field<ITransport>("activeTransport");
            TeamOutageTransport outage = new TeamOutageTransport(original);
            typeof(EtgMultiplayerPlugin).GetField("activeTransport", Hidden).SetValue(mod, outage);
            try
            {
                yield return WaitFor("real heartbeat timeout in the team room", delegate
                {
                    return Field<byte>("mySlot") == 0 && Field<float>("lobbyHostLostAt") >= 0;
                }, 18f);
                if (failed) yield break;
                yield return YieldUnscaled(0.4f);
                Check(Foyer.DoMainMenu && Convert.ToBoolean(InvokeWith("SteamBoardActive")),
                    "disconnected client stays on its team page");
                Check(Field<int>("teamOwnSlot") == slot, "disconnected client retains its own seat");
                Check(Field<dfLabel>("teamRoomNotice").Text.Contains("重连")
                    || Field<dfLabel>("teamRoomNotice").Text.Contains("Reconnecting"),
                    "team page shows the reconnect countdown");
                CheckLobbyNavigation(panel, "disconnected team");
                yield return CaptureLobbyPage("lobby-team-reconnecting");
                if (role == "C")
                {
                    Field<dfButton>("networkSteamJoinButton").DoClick();
                    Check(Field<bool>("HasManualPeer"), "disconnected leave still requires confirmation");
                    Field<dfButton>("networkSteamJoinButton").DoClick();
                    Check(!Field<bool>("HasManualPeer") && Foyer.DoMainMenu,
                        "confirmed cancel stops reconnecting without a scene reload");
                }
                if (role == "D")
                {
                    yield return WaitFor("team reconnect expires after the retention window", delegate
                    {
                        return !Field<bool>("HasManualPeer");
                    }, 35f);
                    Check(Foyer.DoMainMenu && Field<dfButton>("networkHostButton").IsVisible,
                        "timeout returns directly to the IP entry");
                    Check(Field<dfLabel>("networkMenuStatus").Text.Contains("超时")
                        || Field<dfLabel>("networkMenuStatus").Text.Contains("connection lost"),
                        "timeout reason remains visible on the entry page");
                }
                Check(outage.dropped > 0, "fault fixture actually dropped transport packets");
            }
            finally
            {
                typeof(EtgMultiplayerPlugin).GetField("activeTransport", Hidden).SetValue(mod, original);
            }
            if (failed) yield break;
            if (role == "B")
            {
                yield return WaitFor("short outage restores original seat", delegate
                {
                    return Field<byte>("mySlot") == slot
                        && !Convert.ToBoolean(InvokeWith("TeamHostDisconnected"));
                }, 20f);
                Check(Field<float>("lobbyHostLostAt") < 0, "successful reconnect clears the timeout clock");
            }
            else
            {
                yield return YieldUnscaled(1f);
                Check(!Field<bool>("HasManualPeer") && !Field<bool>("clientTeamEntryGranted"),
                    "late packets cannot undo leaving the team");
                yield return RejoinTeamFromIpMenu();
            }
        }
        Mark("team-outage-checked");
        yield return WaitFor("all outage cases completed", delegate { return AllMarked("team-outage-checked"); }, 90f);
        if (failed) yield break;
        yield return WaitFor("team roster restored after outages", delegate { return Field<byte>("lobbyMembers") == 15; }, 20f);
        Mark("team-before-disband");
        yield return WaitFor("all clients ready for host disband", delegate { return AllMarked("team-before-disband"); }, 20f);
        if (failed) yield break;
        if (role == "A")
        {
            Field<dfButton>("networkSteamJoinButton").DoClick();
            Field<dfButton>("networkSteamJoinButton").DoClick();
        }
        yield return WaitFor("host disband releases every team client", delegate
        {
            return !Field<bool>("HasManualPeer") && !Field<bool>("hosting")
                && Field<dfButton>("networkHostButton").IsVisible;
        }, 20f);
        Check(Foyer.DoMainMenu && !GameManager.Instance.IsLoadingLevel,
            "host disband does not reload the main menu scene");
        if (role != "A")
            Check(Field<dfLabel>("networkMenuStatus").Text.Contains("解散")
                || Field<dfLabel>("networkMenuStatus").Text.Contains("disbanded"),
                "host disband explains why the team closed");
        Mark("team-disband-checked");
        yield return WaitFor("all clients observed disband", delegate { return AllMarked("team-disband-checked"); }, 20f);
        if (failed) yield break;
        if (role == "A")
        {
            Field<dfButton>("networkHostButton").DoClick();
            Mark("team-recreated");
        }
        else
        {
            yield return WaitFor("host recreated the team", delegate
            {
                return System.IO.File.Exists(System.IO.Path.Combine(
                    System.IO.Path.Combine(root, "A"), "team-recreated.ok"));
            }, 15f);
            yield return RejoinTeamFromIpMenu();
        }
        yield return WaitFor("four members after recreating the team", delegate { return Field<byte>("lobbyMembers") == 15; }, 20f);
        Check(Foyer.DoMainMenu && !Field<bool>("teamEntryCommitted") && !Field<bool>("clientTeamEntryGranted"),
            "recreated team waits for a new explicit host start");
        Mark("team-recovered");
        yield return WaitFor("all team recovery tests complete", delegate { return AllMarked("team-recovered"); }, 20f);
    }
}
