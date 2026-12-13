#requires -Version 7
# #710: standalone, in-memory offline fixture. Reuse the cross-session Unity
# doubles and product member manifest; no game assemblies, transport or output files.
$ErrorActionPreference = 'Stop'
$src = Join-Path (Split-Path -Parent $PSScriptRoot) src
function Product([string]$name) {
    [IO.File]::ReadAllText((Join-Path $src "EtgMultiplayer$name.cs"))
}
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$manifest = Get-Content -Raw (Join-Path $PSScriptRoot test_cross_session_coin_reset.ps1)
$fixture = Get-Content -Raw (Join-Path $PSScriptRoot CrossSessionCoinResetTests.cs)
# Replace only the queue stub; use the actual host queue, cursor and packet builder.
$fixture = $fixture.Replace('private void QueueCoinBaseline(Peer target) { }',
    'private byte[] WrapRunPacket(byte[] packet) { return packet; }')
$parts = foreach ($file in 'Floors','Mod','Currency','CoinNamespace','Combat') {
    $match = [regex]::Match($manifest, "(?s)EtgMultiplayer$file(?:'\])? = @\((.*?)\)")
    if (!$match.Success) { throw "Missing member list: $file" }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Product $file))
    $plugin = $tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
    $fields = $match.Groups[1].Value
    if ($file -eq 'CoinNamespace' -and !$fields.Contains('CoinNamespaceWrite64')) {
        $fields += ",'CoinNamespaceBytes','CoinNamespaceWrite64'"
    }
    foreach ($entry in [regex]::Matches($fields, "'(\w+)'")) {
        $name = $entry.Groups[1].Value
        $node = @($plugin.Members | Where-Object {
            if ($_.Declaration) { return $_.Declaration.Variables.Identifier.ValueText -ccontains $name }
            $_.Identifier.ValueText -ceq $name
        })
        if ($node.Count -ne 1) { throw "Expected one $file.$name" }
        $node[0].ToString()
    }
}
$units = @('CoinBaselineWire','CoinBaselineTransfer','Income','RecoveryReadiness','Protocol',
    'ReliableStream','MetaCoinRules','PersonalCoinRules','Transport','PacketSlice') | ForEach-Object { Product $_ }
$units += $fixture
$units += 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($parts -join [Environment]::NewLine) + '}}'
$units += @'
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Unrelated scene lifecycle calls from the reused reset fixture.
        private void ResetPitSweepFloorState(bool all) { }
        private void ClearTimedOutFloorGate() { }

        private byte[][] SendSnapshot()
        {
            sent.Clear();
            QueueCoinBaseline(peer);
            for (int i = 0; i < 80 && coinBaselineDeliveries.Count > 0; i++)
                TickCoinBaselineTransfers(i);
            if (sent.Count == 0 || coinBaselineDeliveries.Count > 0) throw new Exception("host queue stalled");
            return sent.ToArray();
        }

        private static void CheckPacedSnapshot(uint terminals, int chunks)
        {
            Time.unscaledTime = 0f;
            Guid branch = Guid.NewGuid();
            var host = CreateHost(branch);
            var client = CreateClient();
            client.runBranchId = branch;
            client.wireSessionId = host.wireSessionId;
            byte[] preGrant = MakeGrantPacket(host, 1, 5, 1);
            for (uint id = 2; id <= terminals; id++)
                host.coinTerminals.MarkTerminal(id, CoinTerminalState.Expired, 0);

            // One tick each way: the initial request leaves at t=0, the first
            // chunk at t=0.1. Route any refresh back to the real host queue too.
            client.TickCoinBaselineRecovery(Time.unscaledTime);
            int served = 0;
            byte[] inFlight = null;
            for (int tick = 1; tick <= chunks + 51; tick++)
            {
                Time.unscaledTime += 0.1f;
                if (client.needBaselineRequests > served)
                {
                    host.QueueCoinBaseline(host.peer);
                    served++;
                }
                int beforeSend = host.sent.Count;
                host.TickCoinBaselineTransfers(Time.unscaledTime);
                if (inFlight != null) client.HandleCoinBaselineChunk(inFlight);
                inFlight = host.sent.Count > beforeSend ? host.sent[beforeSend] : null;
                if (tick == chunks) client.HandleCoinGrant(preGrant);
                client.TickCoinBaselineRecovery(Time.unscaledTime);
                if (tick == chunks + 1)
                {
                    Check(client.needBaselineRequests == 1, "paced-no-premature-refresh-" + chunks);
                    Check(client.incomeBaselineInstalled && client.liveCoinsInstalled
                        && client.incomeBaselineInstalls == 1 && client.coinTerminals.Count == terminals
                        && client.LocalWallet().InMemoryAppliedEarned == 5,
                        "paced-first-attempt-installs-" + chunks);
                }
            }
            Check(client.needBaselineRequests == 1 && served == 1 && host.sent.Count == chunks
                && host.coinBaselineDeliveries.Count == 0 && inFlight == null
                && client.incomeBaselineInstalls == 1 && client.incomeBaselineInstalled,
                "paced-no-refresh-five-seconds-after-install-" + chunks);
        }

        public static void Floor710()
        {
            CheckPacedSnapshot(2400, 22);
            CheckPacedSnapshot(2640, 24);
            Guid branch = Guid.NewGuid();
            var host = CreateHost(branch);
            var client = CreateClient();
            client.runBranchId = branch;
            client.wireSessionId = host.wireSessionId;
            Time.unscaledTime = 0f;
            MakeGrantPacket(host, 1, 5, 1);
            byte[][] old = host.SendSnapshot();
            client.HandleCoinBaselineChunk(old[0]);
            client.TickRecoveryBarrier();
            Check(client.incomeBaselineInstalled && client.liveCoinsInstalled
                && client.LocalWallet().InMemoryAppliedCommit == 1 && client.LocalWallet().InMemoryAppliedEarned == 5,
                "normal-install");
            for (uint id = 2; id <= 240; id++)
                host.coinTerminals.MarkTerminal(id, CoinTerminalState.Expired, 0);
            byte[][] split = host.SendSnapshot();
            Check(split.Length >= 3, "multi-chunk");
            client.HandleCoinBaselineChunk(split[0]); // abandon an in-flight old floor
            host.hostFloorCounter = client.myFloor = 2;
            client.TickRecoveryBarrier();
            client.followLoadTimer = 0f;
            MakeGrantPacket(host, 241, 3, 241);
            byte[][] loading = host.SendSnapshot();
            foreach (byte[] b in loading) client.HandleCoinBaselineChunk(b);
            client.HandleCoinBaselineChunk(split[1]);
            Check(client.LocalWallet().InMemoryAppliedCommit == 1 && !client.incomeBaselineInstalled,
                "no-credit-during-load");
            client.followLoadTimer = -1f;
            client.lastFollowedFloor = 2;
            client.TickCoinBaselineRecovery(Time.unscaledTime);
            client.TickRecoveryBarrier();
            Check(client.incomeBaselineInstalled && client.LocalWallet().InMemoryAppliedCommit == 2
                && client.coinNamespace == 1, "install-on-native-ready-floor-independent-of-namespace");

            host.coinNamespace = 2;
            MakeGrantPacket(host, 242, 7, 242);
            byte[][] dropped = host.SendSnapshot();
            int before = client.needBaselineRequests;
            client.HandleCoinBaselineChunk(dropped[0]);
            for (int t = 1; t <= 3; t++)
            {
                Time.unscaledTime = t;
                client.HandleCoinBaselineChunk(dropped[0]);
                client.TickCoinBaselineRecovery(t);
            }
            Check(client.needBaselineRequests == before + 1 && client.LocalWallet().InMemoryAppliedCommit == 2,
                "lost-tail-while-installed-duplicate-cannot-starve-or-spam-retry");
            // A late second chunk at t=3 buys two seconds. Replaying older
            // indices must neither shorten that wait nor postpone the next retry.
            client.HandleCoinBaselineChunk(dropped[1]);
            Time.unscaledTime = 4.9f;
            client.HandleCoinBaselineChunk(dropped[0]);
            client.TickCoinBaselineRecovery(Time.unscaledTime);
            Check(client.needBaselineRequests == before + 1, "new-chunk-restarts-stall-window");
            Time.unscaledTime = 5f;
            client.HandleCoinBaselineChunk(dropped[1]);
            client.TickCoinBaselineRecovery(Time.unscaledTime);
            Check(client.needBaselineRequests == before + 2, "reordered-duplicates-do-not-restart-stall-window");
            byte[][] retry = host.SendSnapshot();
            for (int i = retry.Length - 1; i >= 0; i--) client.HandleCoinBaselineChunk(retry[i]);
            client.HandleCoinBaselineChunk(dropped[1]);
            Check(client.coinNamespace == 2 && client.incomeBaselineInstalled
                && client.LocalWallet().InMemoryAppliedCommit == 3, "newer-sequence-reassembles-reversed");
            byte[] grant = MakeGrantPacket(host, 243, 4, 243);
            client.HandleCoinGrant(grant);
            client.HandleCoinGrant(grant);
            Check(client.LocalWallet().InMemoryAppliedCommit == 4 && client.LocalWallet().InMemoryAppliedEarned == 19
                && GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency == 19,
                "post-floor-grant-credited-once");
            MakeGrantPacket(host, 244, 2, 244);
            host.coinNamespace = 1;
            foreach (byte[] b in host.SendSnapshot()) client.HandleCoinBaselineChunk(b);
            Check(client.LocalWallet().InMemoryAppliedCommit == 4 && client.coinNamespace == 2,
                "stale-same-branch-namespace-refused");
            host.coinNamespace = 2;
            client.followLoadTimer = 0f;
            foreach (byte[] b in host.SendSnapshot()) client.HandleCoinBaselineChunk(b);
            client.myFloor = host.hostFloorCounter = 3;
            client.followLoadTimer = -1f;
            client.TickCoinBaselineRecovery(5f);
            Check(client.LocalWallet().InMemoryAppliedCommit == 4, "deferred-old-floor-discarded");
            foreach (byte[] b in host.SendSnapshot()) client.HandleCoinBaselineChunk(b);
            Check(client.LocalWallet().InMemoryAppliedCommit == 5 && client.LocalWallet().InMemoryAppliedEarned == 21
                && client.incomeBaselineInstalled, "current-floor-recovers");
            if (failures != 0) throw new Exception("FAIL #710: " + failures);
            Console.WriteLine("PASS #710 currency baseline floor: " + checks + " checks");
        }
    }
}
'@
$units = $units.TrimStart([char]0xFEFF)
$usings = [regex]::Matches(($units -join [Environment]::NewLine), '(?m)^using [\w.]+;') | ForEach-Object Value | Sort-Object -Unique
$source = ($usings + ($units -replace '(?m)^using [\w.]+;', '')) -join [Environment]::NewLine
Add-Type -TypeDefinition $source -CompilerOptions @('/langversion:5','/nowarn:0649,0414,0169,0108')
[EtgMultiplayer.EtgMultiplayerPlugin]::Floor710()
