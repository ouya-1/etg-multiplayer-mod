using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;

namespace EtgMultiplayer
{
    // ParseArgs and ParseConnectTarget are appended verbatim by the runner.
    // Each invocation is a new process; product command-line input stays real.
    public partial class EtgMultiplayerPlugin
    {
        private sealed class ConfigValue<T>
        {
            public T Value;
            public ConfigValue(T value) { Value = value; }
        }

        private sealed class TestLog
        {
            public readonly List<string> Warnings = new List<string>();
            public void LogWarning(string message) { Warnings.Add(message); }
        }

        private enum LinkState { Idle, Listening, Connecting, Connected }
        private enum TransportKind { None, Udp, Steam }
        private enum SteamBackendKind { LegacyP2P, Sockets }
        private static SteamBackendKind requestedSteamBackend = SteamBackendKind.LegacyP2P;
        private static string TransportName(TransportKind kind) { return kind.ToString(); }
        private readonly ConfigValue<int> cfgRemotePort = new ConfigValue<int>(7777);
        private readonly TestLog Log = new TestLog();
        private IPEndPoint pendingConnectEndpoint;
        private string ipField = "127.0.0.1";
        private LinkState link = LinkState.Idle;
        private string tag = "";
        private int requestedListenPort;
        private bool hosting, perfReportAlways, FrameSeriesEnabled, panelOpen;
        private bool? godModeOverride, debugModeOverride;
        private int winW, winH, winX, winY;
        private bool wantWindow, wantWindowPosition;
        private static int checks, failures;

        private static void Check(string scenario, string name, bool ok, string actual)
        {
            checks++;
            if (!ok) failures++;
            Console.WriteLine("CHECK|" + scenario + "." + name + "|" + (ok ? "PASS" : "FAIL"));
            if (!ok) Console.WriteLine("ACTUAL|" + scenario + "." + name + "|" + actual);
        }

        public static int Main(string[] args)
        {
            // These non-product metadata arguments are ignored by ParseArgs.
            if (args.Length < 6 || args[0] != "cli-test") return 2;
            string scenario = args[1];
            string address = args[2];
            int port = int.Parse(args[3]);
            int warnings = int.Parse(args[4]);
            bool candidate = args[5] == "candidate";
            EtgMultiplayerPlugin mod = new EtgMultiplayerPlugin();
            mod.ParseArgs();

            string endpoint = mod.pendingConnectEndpoint == null ? "null" : mod.pendingConnectEndpoint.ToString();
            bool endpointOk = address == "-" ? mod.pendingConnectEndpoint == null
                : mod.pendingConnectEndpoint != null
                    && mod.pendingConnectEndpoint.Address.ToString() == address
                    && mod.pendingConnectEndpoint.Port == port;
            Check(scenario, "endpoint", endpointOk, endpoint);
            Check(scenario, "ipField", mod.ipField == (address == "-" ? "127.0.0.1" : address), mod.ipField);
            Check(scenario, "link", mod.link == (address == "-" ? LinkState.Idle : LinkState.Connecting), mod.link.ToString());
            Check(scenario, "tag", mod.tag == "demo", mod.tag);
            Check(scenario, "listen", mod.requestedListenPort == 7778, mod.requestedListenPort.ToString());
            Check(scenario, "warning.count", mod.Log.Warnings.Count == warnings, mod.Log.Warnings.Count.ToString());
            bool messageOk = true;
            foreach (string warning in mod.Log.Warnings)
            {
                messageOk &= candidate
                    ? warning == "-etgm-connect requires an IPv4 address or IPv4:port; ignoring invalid target."
                    : warning.StartsWith("Arg parse failed: ", StringComparison.Ordinal);
            }
            // Baseline/control need not emit the new wording; warning.count
            // independently detects their silently ignored invalid targets.
            Check(scenario, "warning.message", messageOk, string.Join(" / ", mod.Log.Warnings.ToArray()));
            Console.WriteLine("STATE|" + scenario + "|endpoint=" + endpoint + "|ipField=" + mod.ipField
                + "|link=" + mod.link + "|tag=" + mod.tag + "|listen=" + mod.requestedListenPort
                + "|warnings=" + mod.Log.Warnings.Count);
            Console.WriteLine("SUMMARY|" + scenario + "|" + checks + "|" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
