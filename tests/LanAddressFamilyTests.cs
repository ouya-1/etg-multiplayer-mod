using System;
using System.Net;
using System.Net.Sockets;

namespace EtgMultiplayer
{
    public enum ChannelId { Control }
    // ParseConnectTarget, BeginClientConnection, UseUdpTransport and the Steam
    // classifier are supplied verbatim by the runner, not reimplemented here.
    public partial class EtgMultiplayerPlugin
    {
        private enum TransportKind { None, Udp, Steam }
        private enum LinkState { Idle, Connecting, Connected }
        private struct PeerHandle
        {
            public int id;
            public bool IsValid { get { return id != 0; } }
        }
        private sealed class PortConfig { public int Value = 7777; }
        private sealed class UdpStub
        {
            public int calls;
            public IPEndPoint target;
            public PeerHandle HandleFor(IPEndPoint endpoint)
            {
                calls++;
                target = endpoint;
                return new PeerHandle { id = 17 };
            }
        }

        private bool listenFailed;
        private readonly PortConfig cfgRemotePort = new PortConfig();
        private readonly UdpStub udpTransport = new UdpStub();
        private SteamLobbySession steamLobby = new SteamLobbySession(true);
        private object activeTransport = new object();
        private TransportKind activeTransportKind = TransportKind.Steam;
        private bool sessionStarted, hosting, HasManualPeer, clientTeamEntryGranted;
        private PeerHandle manualPeer;
        private LinkState link = LinkState.Idle;
        private string linkError = "old error", ipField = "old address";
        private float sinceLastRx = 12.5f, helloTimer = 9f;
        private int reconnectCalls, prepareCalls, clearPeerCalls, clearEnemyCalls, setPeerCalls, logCalls;

        private static string MenuText(string english, string chinese) { return english + "|" + chinese; }
        private static string TransportName(TransportKind kind) { return kind.ToString(); }
        private bool ReconnectCurrentClient(PeerHandle handle) { reconnectCalls++; return false; }
        private void PrepareClientRecovery(PeerHandle handle) { prepareCalls++; }
        private void ClearPeerState() { clearPeerCalls++; }
        private void ClearEnemies() { clearEnemyCalls++; }
        private void LeaveNetworkSession(string reason, bool notifyPeers)
        { throw new InvalidOperationException("Unexpected session replacement in address-family fixture"); }
        private void SetManualPeer(PeerHandle handle) { setPeerCalls++; manualPeer = handle; HasManualPeer = true; }
        private string ConnectionText(PeerHandle handle) { return handle.id.ToString(); }
        private void LogBoth(string text) { logCalls++; }

        private const string AddressError = "Enter an IPv4 address or IPv4:port; IPv6 is not supported.|请输入 IPv4 地址或 IPv4:端口；不支持 IPv6。";
        private const string LegacyAddressError = "Invalid host address.|主机地址格式无效。";
        private static int checks, failures;

        private static void Check(string name, bool passed)
        {
            checks++;
            if (!passed) failures++;
            Console.WriteLine("CHECK|" + name + "|" + (passed ? "PASS" : "FAIL"));
        }

        private static void Accepted(string name, string input, string expectedAddress, int expectedPort)
        {
            IPEndPoint endpoint;
            bool parsed = ParseConnectTarget(input, 7777, out endpoint);
            Check("ipv4.parse." + name, parsed && endpoint != null
                && endpoint.Address.AddressFamily == AddressFamily.InterNetwork
                && endpoint.Address.Equals(IPAddress.Parse(expectedAddress)) && endpoint.Port == expectedPort);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            bool connected = plugin.BeginClientConnection(input);
            Check("ipv4.entry." + name, connected && plugin.udpTransport.calls == 1
                && plugin.udpTransport.target != null && plugin.udpTransport.target.Port == expectedPort
                && plugin.udpTransport.target.Address.Equals(IPAddress.Parse(expectedAddress))
                && Object.ReferenceEquals(plugin.activeTransport, plugin.udpTransport)
                && plugin.activeTransportKind == TransportKind.Udp
                && plugin.reconnectCalls == 1 && plugin.prepareCalls == 1
                && plugin.clearPeerCalls == 1 && plugin.clearEnemyCalls == 1 && plugin.setPeerCalls == 1
                && plugin.manualPeer.id == 17 && plugin.HasManualPeer
                && plugin.link == LinkState.Connecting && plugin.linkError == ""
                && !plugin.hosting && !plugin.sessionStarted && !plugin.clientTeamEntryGranted
                && plugin.sinceLastRx == 999f && plugin.helloTimer == 0f && plugin.ipField == input.Trim());
        }

        private static void Rejected(string name, string input, int defaultPort, bool allowLegacyMessage)
        {
            IPEndPoint endpoint;
            bool parsed = ParseConnectTarget(input, defaultPort, out endpoint);
            Check(name + ".parse", !parsed && endpoint == null);
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.cfgRemotePort.Value = defaultPort;
            plugin.hosting = true;
            plugin.sessionStarted = true;
            plugin.HasManualPeer = true;
            plugin.clientTeamEntryGranted = true;
            plugin.manualPeer = new PeerHandle { id = 91 };
            plugin.link = LinkState.Connected;
            object previousTransport = plugin.activeTransport;
            bool connected = plugin.BeginClientConnection(input);
            Check(name + ".entry", !connected && plugin.udpTransport.calls == 0
                && plugin.reconnectCalls == 0 && plugin.prepareCalls == 0 && plugin.clearPeerCalls == 0
                && plugin.clearEnemyCalls == 0 && plugin.setPeerCalls == 0 && plugin.logCalls == 0
                && Object.ReferenceEquals(previousTransport, plugin.activeTransport)
                && plugin.activeTransportKind == TransportKind.Steam && plugin.manualPeer.id == 91
                && plugin.hosting && plugin.sessionStarted && plugin.HasManualPeer && plugin.clientTeamEntryGranted
                && plugin.link == LinkState.Connected && plugin.ipField == "old address"
                && plugin.sinceLastRx == 12.5f && plugin.helloTimer == 9f
                && (plugin.linkError == AddressError || (allowLegacyMessage && plugin.linkError == LegacyAddressError)));
        }

        public static int Main(string[] args)
        {
            bool allowLegacyMessage = args.Length == 1 && args[0] == "--allow-legacy-message";
            Accepted("default", "127.0.0.1", "127.0.0.1", 7777);
            Accepted("port", "192.168.1.10:8888", "192.168.1.10", 8888);
            Accepted("trim", " 10.0.0.2 ", "10.0.0.2", 7777);
            Accepted("trim-port", " 10.0.0.2:9001  ", "10.0.0.2", 9001);
            Accepted("min-port", "127.0.0.1:1", "127.0.0.1", 1);
            Accepted("max-port", "127.0.0.1:65535", "127.0.0.1", 65535);

            string[] ipv6 = { "::1", "2001:db8::1", "::ffff:127.0.0.1", "[::1]", "[::1]:7777", "[2001:db8::1]:8888" };
            for (int i = 0; i < ipv6.Length; i++) Rejected("family." + i, ipv6[i], 7777, allowLegacyMessage);
            string[] invalid = { null, "", " \t ", "localhost", "not-an-address", "256.1.1.1",
                "127.0.0.1:", "127.0.0.1:0", "127.0.0.1:-1", "127.0.0.1:65536", "127.0.0.1:123456", "127.0.0.1:nope" };
            for (int i = 0; i < invalid.Length; i++) Rejected("invalid." + i, invalid[i], 7777, allowLegacyMessage);
            Rejected("default-port.zero", "127.0.0.1", 0, allowLegacyMessage);
            Rejected("default-port.overflow", "127.0.0.1", 65536, allowLegacyMessage);

            Check("classify.ipv4", SteamJoinTargets.Classify("127.0.0.1") == SteamJoinTarget.IpAddress);
            Check("classify.ipv4-port", SteamJoinTargets.Classify("192.168.1.10:9000") == SteamJoinTarget.IpAddress);
            Check("classify.ipv4-trim", SteamJoinTargets.Classify(" 127.0.0.1:7777 ") == SteamJoinTarget.IpAddress);
            Check("classify.steam", SteamJoinTargets.Classify("76561198000000000") == SteamJoinTarget.SteamLobbyId);
            Check("classify.steam-trim", SteamJoinTargets.Classify(" 76561198000000000 ") == SteamJoinTarget.SteamLobbyId);
            Check("classify.null", SteamJoinTargets.Classify(null) == SteamJoinTarget.Invalid);
            Check("classify.empty", SteamJoinTargets.Classify("") == SteamJoinTarget.Invalid);
            Check("classify.whitespace", SteamJoinTargets.Classify(" \t ") == SteamJoinTarget.Invalid);
            Console.WriteLine("SUMMARY|" + checks + "|" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
