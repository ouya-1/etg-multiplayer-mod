using System;
using System.Collections.Generic;
using System.Net;

namespace EtgMultiplayer
{
    public enum ChannelId { Control }
    // The runner supplies the actual entry/transport/parser/reconnect methods in another partial.
    // Only their external dependencies are stubs; calls expose ordering and destructive work.
    public partial class EtgMultiplayerPlugin
    {
        private enum TransportKind { None, Udp, Steam }
        private enum LinkState { Listening, Connecting, Connected }
        private struct PeerHandle
        {
            internal string identity;
            internal bool IsValid { get { return !string.IsNullOrEmpty(identity); } }
            internal bool Equals(PeerHandle other) { return identity == other.identity; }
            public override string ToString() { return identity ?? ""; }
        }
        private sealed class UdpAdapter
        {
            internal readonly List<string> calls;
            internal bool invalidHandle;
            internal UdpAdapter(List<string> calls) { this.calls = calls; }
            internal PeerHandle HandleFor(IPEndPoint target)
            {
                calls.Add("HandleFor");
                return new PeerHandle { identity = invalidHandle ? null : target.ToString() };
            }
        }
        private sealed class PortSetting { internal int Value = 7777; }
        private sealed class StatusLabel { internal string Text = "original status"; }

        private object activeTransport;
        private TransportKind activeTransportKind;
        private UdpAdapter udpTransport;
        private SteamLobbySession steamLobby = new SteamLobbySession(true);
        private bool sessionStarted, hosting, HasManualPeer, listenFailed;
        private bool clientTeamEntryGranted, recoveryRuntimeEnabled = true;
        private bool IsClient { get { return !hosting && HasManualPeer; } }
        private PeerHandle manualPeer, recoveryTarget;
        private LinkState link;
        private string linkError = "original error", ipField = "original address";
        private float sinceLastRx = 3f, helloTimer = 4f;
        private int boundPort = 7777, peerCount = 3, enemyCount = 5;
        private string recoveryState = "original recovery";
        private readonly PortSetting cfgRemotePort = new PortSetting();
        private readonly StatusLabel networkMenuStatus = new StatusLabel();
        private readonly List<string> calls = new List<string>();
        private readonly List<string> logs = new List<string>();
        private bool chinese;

        private string MenuText(string en, string zh) { return chinese ? zh : en; }
        private static string TransportName(TransportKind kind) { return kind.ToString(); }
        private static string ConnectionText(PeerHandle handle) { return handle.ToString(); }
        private void LogBoth(string text) { logs.Add(text); }
        private void ClearPeerState() { calls.Add("ClearPeerState"); peerCount = 0; }
        private void ClearEnemies() { calls.Add("ClearEnemies"); enemyCount = 0; }
        private void LeaveNetworkSession(string reason, bool notifyPeers)
        {
            calls.Add("LeaveNetworkSession:" + reason + ":" + notifyPeers);
            ClearPeerState(); ClearEnemies(); ClearManualPeer();
            hosting = sessionStarted = false;
        }
        private void PrepareClientRecovery(PeerHandle target)
        {
            calls.Add("PrepareClientRecovery");
            recoveryTarget = target;
            recoveryState = "prepared";
        }
        private void SetManualPeer(PeerHandle handle)
        {
            calls.Add("SetManualPeer"); manualPeer = handle; HasManualPeer = handle.IsValid;
        }
        private void ClearManualPeer()
        {
            calls.Add("ClearManualPeer"); manualPeer = default(PeerHandle); HasManualPeer = false;
        }
        private void ShowTeamRoom() { calls.Add("ShowTeamRoom"); }
        private void PersistClientRecovery() { calls.Add("PersistClientRecovery"); }
        private void ResetCurrentClientForReconnect()
        {
            calls.Add("ResetCurrentClientForReconnect");
            link = LinkState.Connecting;
            linkError = "";
        }

        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static EtgMultiplayerPlugin Seed(TransportKind kind, string role, bool zh)
        {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.udpTransport = new UdpAdapter(p.calls);
            p.activeTransportKind = kind;
            p.activeTransport = kind == TransportKind.Udp ? (object)p.udpTransport : new object();
            p.chinese = zh;
            p.sessionStarted = role == "host" || role == "client" || role == "session-only";
            p.hosting = role == "host" || role == "hosting-only";
            p.HasManualPeer = role == "client" || role == "manual-only";
            p.manualPeer = new PeerHandle { identity = p.HasManualPeer ? "original peer" : null };
            p.clientTeamEntryGranted = true;
            p.link = LinkState.Connected;
            return p;
        }
        private string SessionState()
        {
            // Error labels/logs may change on rejection, but none of these session fields may.
            return string.Join("|", new object[] { activeTransportKind, sessionStarted, hosting,
                HasManualPeer, manualPeer, clientTeamEntryGranted, link, sinceLastRx, helloTimer,
                ipField, peerCount, enemyCount, recoveryState, recoveryTarget });
        }
        private static void Reject(EtgMultiplayerPlugin p, bool join, string address, string name,
            string expectedEnglish, string expectedChinese)
        {
            string before = p.SessionState();
            object transport = p.activeTransport;
            if (join) Check(!p.BeginClientConnection(address), name + " rejected");
            else p.StartHostSession("test");
            Check(p.calls.Count == 0, name + " no side effects");
            Check(before == p.SessionState() && ReferenceEquals(transport, p.activeTransport),
                name + " state preserved");
            string error = join ? p.linkError : p.networkMenuStatus.Text;
            Check(error == (p.chinese ? expectedChinese : expectedEnglish), name + " useful error");
            if (!join && expectedEnglish.StartsWith("Leave"))
                Check(p.linkError == p.networkMenuStatus.Text, name + " panel and menu error agree");
        }
        private static void SteamRejections()
        {
            foreach (bool zh in new bool[] { false, true })
                foreach (string role in new string[] { "host", "client", "session-only", "hosting-only", "manual-only" })
                    foreach (bool join in new bool[] { true, false })
                        Reject(Seed(TransportKind.Steam, role, zh), join, "192.168.1.22:7788",
                            "steam-" + role + "/" + (join ? "join" : "host") + "/" + (zh ? "zh" : "en"),
                            "Leave the current session before using LAN/IP.", "请先离开当前会话，再使用局域网/IP 连接。");
        }
        private static void SuccessfulEntries()
        {
            foreach (TransportKind kind in new TransportKind[] { TransportKind.Udp, TransportKind.Steam })
            {
                EtgMultiplayerPlugin p = Seed(kind, kind == TransportKind.Udp ? "host" : "idle", false);
                UdpAdapter adapter = p.udpTransport;
                string name = kind + "/join";
                Check(p.BeginClientConnection(" 192.168.1.22:7788 "), name + " accepted");
                Check(ReferenceEquals(p.activeTransport, adapter) && p.activeTransportKind == TransportKind.Udp,
                    name + " selects udp");
                string expectedOrder = kind == TransportKind.Udp
                    ? "HandleFor,LeaveNetworkSession:replace-session:True,ClearPeerState,ClearEnemies,ClearManualPeer,PrepareClientRecovery,SetManualPeer"
                    : "HandleFor,ClearPeerState,ClearEnemies,PrepareClientRecovery,SetManualPeer";
                Check(string.Join(",", p.calls.ToArray()) == expectedOrder, name + " call order");
                Check(!p.hosting && !p.sessionStarted && !p.clientTeamEntryGranted && p.HasManualPeer &&
                    p.manualPeer.identity == "192.168.1.22:7788" && p.recoveryTarget.Equals(p.manualPeer), name + " client target");
                Check(p.link == LinkState.Connecting && p.linkError == "" && p.sinceLastRx == 999f &&
                    p.helloTimer == 0f && p.ipField == "192.168.1.22:7788" && p.peerCount == 0 && p.enemyCount == 0,
                    name + " connection state");

                p = Seed(kind, kind == TransportKind.Udp ? "client" : "idle", false);
                adapter = p.udpTransport;
                name = kind + "/host";
                p.StartHostSession("test");
                Check(ReferenceEquals(p.activeTransport, adapter) && p.activeTransportKind == TransportKind.Udp,
                    name + " selects udp");
                Check(string.Join(",", p.calls.ToArray()) ==
                    "ClearPeerState,ClearEnemies,ClearManualPeer,ShowTeamRoom", name + " call order");
                Check(p.hosting && !p.sessionStarted && !p.HasManualPeer && !p.manualPeer.IsValid &&
                    p.link == LinkState.Listening && p.linkError == "" && p.peerCount == 0 && p.enemyCount == 0,
                    name + " host state");
            }
        }
        private static void SameTargetReconnect()
        {
            EtgMultiplayerPlugin p = Seed(TransportKind.Udp, "client", false);
            p.manualPeer = new PeerHandle { identity = "192.168.1.22:7777" };
            object transport = p.activeTransport;
            Check(p.BeginClientConnection("192.168.1.22"), "udp reconnect accepted");
            Check(string.Join(",", p.calls.ToArray()) ==
                "HandleFor,PersistClientRecovery,ResetCurrentClientForReconnect", "udp reconnect uses existing path");
            Check(p.sessionStarted && !p.hosting && p.HasManualPeer && p.clientTeamEntryGranted &&
                p.manualPeer.identity == "192.168.1.22:7777" && ReferenceEquals(transport, p.activeTransport) &&
                p.peerCount == 3 && p.enemyCount == 5 && p.recoveryState == "original recovery" &&
                !p.recoveryTarget.IsValid && p.ipField == "original address", "udp reconnect preserves session");
            Check(p.link == LinkState.Connecting && p.linkError == "", "udp reconnect reset invoked");
        }
        private static void UnavailableEntries()
        {
            foreach (bool zh in new bool[] { false, true })
                foreach (TransportKind kind in new TransportKind[] { TransportKind.Steam, TransportKind.Udp })
                    foreach (string role in new string[] { "client", "idle" })
                        foreach (bool join in new bool[] { true, false })
                        {
                            string name = kind + "/" + role + "/" + (join ? "join" : "host") + "/" + (zh ? "zh" : "en");
                            EtgMultiplayerPlugin p = Seed(kind, role, zh);
                            p.udpTransport = null;
                            Reject(p, join, "192.168.1.22", name + "/missing adapter",
                                "UDP port unavailable.", "UDP 端口不可用。");
                            p = Seed(kind, role, zh);
                            p.listenFailed = true;
                            Reject(p, join, "192.168.1.22", name + "/listen failed",
                                "UDP port unavailable.", "UDP 端口不可用。");
                        }
            foreach (TransportKind kind in new TransportKind[] { TransportKind.Steam, TransportKind.Udp })
                foreach (string address in new string[] { null, "", "not-an-ip", "192.168.1.22:99999" })
                    Reject(Seed(kind, "client", false), true, address, kind + "/invalid address " + address,
                        "Enter an IPv4 address or IPv4:port; IPv6 is not supported.", "请输入 IPv4 地址或 IPv4:端口；不支持 IPv6。");
            EtgMultiplayerPlugin invalidPort = Seed(TransportKind.Steam, "idle", false);
            invalidPort.cfgRemotePort.Value = 0;
            Reject(invalidPort, true, "192.168.1.22", "invalid default port",
                "Enter an IPv4 address or IPv4:port; IPv6 is not supported.", "请输入 IPv4 地址或 IPv4:端口；不支持 IPv6。");
            EtgMultiplayerPlugin invalidHandle = Seed(TransportKind.Udp, "client", false);
            invalidHandle.udpTransport.invalidHandle = true;
            string before = invalidHandle.SessionState();
            Check(!invalidHandle.BeginClientConnection("192.168.1.22"), "invalid handle rejected");
            Check(string.Join(",", invalidHandle.calls.ToArray()) == "HandleFor" &&
                before == invalidHandle.SessionState(), "invalid handle preserves session");
        }
        internal static int RunEntryTests()
        {
            SteamRejections();
            SuccessfulEntries();
            SameTargetReconnect();
            UnavailableEntries();
            Console.WriteLine("LAN connection entry: " + checks + " checks, " + failures + " failures.");
            return failures == 0 ? 0 : 1;
        }
    }
    internal static class LanConnectionEntryTests
    {
        private static int Main()
        {
            try { return EtgMultiplayerPlugin.RunEntryTests(); }
            catch (Exception ex) { Console.WriteLine("UNEXPECTED " + ex); return 2; }
        }
    }
}
