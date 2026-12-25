#requires -Version 7
# #2994: execute the two real transfer implementations against the same offline C# 5 cases.
# Optional -Baseline selects the original partial; default exercises the live pump + private adapter.
param([switch]$Baseline)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$src = Join-Path $root 'src'
$before = 'af12e68697c6'
$transfer = 'Gameplay/ItemsAndOther/Economy/EtgMultiplayerCoinBaselineTransfer.cs'
foreach ($lib in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME ($lib + '.dll'))
}
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Unit([string]$path) {
    if ($Baseline) {
        $raw = (git --no-optional-locks -C $root show ("{0}:src/{1}" -f $before,$path)) -join [char]10
        if ($LASTEXITCODE) { throw "Missing baseline source: $path" }
    } else {
        $file = Get-Item -LiteralPath (Join-Path $src $path)
        if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked input: $path" }
        $raw = [IO.File]::ReadAllText($file.FullName)
    }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($raw,$opts)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw "$path : $($errors -join '; ')" }
    $tree.GetRoot()
}
function Take($parent, [string]$name) {
    $m = @($parent.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
    })
    if ($m.Count -ne 1) { throw "Expected one $($parent.Identifier).$name, got $($m.Count)" }
    $m[0]
}
$eco = 'Gameplay/ItemsAndOther/Economy/'
$pump = Unit $transfer
$pluginMembers = @()
if (!$Baseline) {
    $t = $pump.Members[0].Members
    if ($t.Count -ne 1 -or $t[0].Identifier.ValueText -cne 'CoinBaselineTransferPump' -or
        $t[0].Modifiers.ToString() -cne 'internal static') { throw 'Expected a standalone transfer pump' }
    $npc = Take (Unit 'World/EtgMultiplayerNpcCoopFixes.cs').Members[0] EtgMultiplayerPlugin
    foreach ($n in ('CoinBaselineDelivery coinBaselineSnapshots coinBaselineDeliveries coinBaselineReceiver coinSnapshotApplying ' +
        'coinSnapshotRevisionBoundary CoinBaselinePort TryAdvanceHostCoinCut QueueCoinBaseline TickCoinBaselineTransfers ' +
        'TickCoinBaselineRecovery HandleCoinBaselineChunk MatchesCoinBaselineSnapshot BeginOrKeepCoinBaselineSnapshot ' +
        'ApplyPendingCoinSnapshot ResetCoinBaselineTransfers').Split(' ')) {
        $pluginMembers += (Take $npc $n).ToString()
    }
    if ((Take $npc CoinBaselineDelivery).Modifiers.ToString() -cne 'private sealed') { throw 'Delivery escaped plugin' }
}
$net = (Unit 'Networking/EtgMultiplayerTransport.cs').Members[0]
$protocol = Take (Unit 'Networking/EtgMultiplayerProtocol.cs').Members[0] WireProtocol
$limits = foreach ($n in 'Revision','DatagramBudget','EnvelopeSize','MaxInnerPayload','Magic') { (Take $protocol $n).ToString() }
$income = (Unit ($eco + 'EtgMultiplayerIncome.cs')).Members[0]
$currency = (Unit ($eco + 'EtgMultiplayerCurrency.cs')).Members[0].Members[0]
foreach ($n in 'MsgCoinBaseline','CoinBaselineTerminalSize','CoinBaselineCoinSize','CoinBaselineRequestSeconds','CoinPhaseGrounded') {
    $pluginMembers += (Take $currency $n).ToString()
}
$pluginMembers += (Take (Unit 'Gameplay/Combat/EtgMultiplayerCombat.cs').Members[0].Members[0] StatsBytes).ToString()
$builder = Unit ($eco + 'EtgMultiplayerCurrencyBaseline.cs')
$namespace = (Unit ($eco + 'EtgMultiplayerCoinNamespace.cs')).Members[0]
if ($Baseline) {
    $pluginMembers += (Take (Take $builder.Members[0] EtgMultiplayerPlugin) BuildCoinBaseline).ToString()
    $namespace = Take $namespace EtgMultiplayerPlugin
} else {
    $flow = Take $builder.Members[0] CurrencyBaselineFlow
    $build = Take $flow BuildCoinBaseline
    $interface = Take $flow IPort
    $shop = Take (Unit 'World/EtgMultiplayerShopStealable.cs').Members[0] EtgMultiplayerPlugin
    $port = Take $shop CurrencyBaselinePort
    $pluginMembers += (Take $shop BuildCoinBaseline).ToString()

    # Compile the real writer, its host forwarder, and only the port members this writer uses.
    $used = @($build.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $_.Expression.ToString() -ceq 'port'
    } | ForEach-Object { $_.Name.Identifier.ValueText } | Sort-Object -Unique)
    $builderFlow = @(
        "$($flow.Modifiers) class $($flow.Identifier) {"
        "$($interface.Modifiers) interface $($interface.Identifier) {"
        foreach ($name in $used) { (Take $interface $name).ToString() }
        '}'
        $build.ToString()
        '}'
    )
    $pluginMembers += @(
        "$($port.Modifiers) struct $($port.Identifier) $($port.BaseList) {"
        (Take $port p).ToString()
        (Take $port CurrencyBaselinePort).ToString()
        foreach ($name in $used) { (Take $port $name).ToString() }
        '}'
    )
}
$namespace = Take $namespace CoinNamespaceInstallCore
$namespaceView = @(
    "$($namespace.Modifiers) class $($namespace.Identifier) {"
    (Take $namespace coinNamespace).ToString()
    (Take $namespace Active).ToString()
    # Fixture-only injection permits the deliberately invalid zero generation; the reader is production.
    'internal CoinNamespaceInstallCore(ulong initial) { coinNamespace = initial; }'
    'internal void SetFixtureNamespace(ulong value) { coinNamespace = value; } }'
)
$world = Take $currency WorldCoin
$wf = foreach ($n in ('coinId revision phase floor position pickupObjectId amount sourceEventId ordinal ' +
    'personalOwnerSlot personalLifespan personalElapsed').Split(' ')) { (Take $world $n).ToString() }
$progress = (Unit ($eco + 'EtgMultiplayerCoinIncomeProgressCore.cs')).Members[0].Members[0]
$progressMembers = foreach ($n in 'coinBaselineRequestAt','CoinBaselineRequestAt','TryRequestBaseline','DeferBaselineRequest','ResetBaselineRequest') {
    (Take $progress $n).ToString()
}
$code = @(
    ($pump.Usings | ForEach-Object ToString)
    if (!$Baseline) { ($builder.Usings | Where-Object { $_.Alias.Name.Identifier.ValueText -ceq 'WorldCoin' }).ToString() }
    'using System.Net; using System.Linq; using System.Security.Cryptography; using System.Runtime.InteropServices; using UnityEngine;'
    $pump.Members[0].ToString()
    (Unit ($eco + 'EtgMultiplayerCoinBaselineSnapshotStateCore.cs')).Members[0].ToString()
    (Unit ($eco + 'EtgMultiplayerIncomeBaselineGateCore.cs')).Members[0].ToString()
    (Unit 'Networking/EtgMultiplayerCoinBaselineWire.cs').Members[0].ToString()
    (Unit 'Networking/EtgMultiplayerPacketSlice.cs').Members[0].ToString()
    'namespace EtgMultiplayer {'
    (Take $net PeerHandle).ToString()
    (Take $net SendResult).ToString()
    (Take $income CoinTerminalLedger).ToString()
    (Take $income CoinTerminalState).ToString()
    'public static class WireProtocol {'; $limits; '}'
    'internal sealed class CoinIncomeProgressCore {'; $progressMembers; '}'
    if (!$Baseline) { $namespaceView; $builderFlow }
    'public partial class EtgMultiplayerPlugin {'
    if ($Baseline) { $namespaceView }
    $pluginMembers
    'internal sealed class WorldCoin {'; $wf; '} } }'
    @'
namespace UnityEngine {
    public struct Vector2 { public float x, y; }
    public static class Time { public static float unscaledTime; }
    public static class Mathf {
        public static float Max(float a,float b) { return Math.Max(a,b); }
        public static int RoundToInt(float v) { return (int)Math.Round(v, MidpointRounding.ToEven); }
    }
}
namespace EtgMultiplayer {
    internal sealed partial class EtgMultiplayerCurrencyState {
        internal readonly CoinTerminalLedger coinTerminals = new CoinTerminalLedger();
        internal readonly CoinIncomeProgressCore coinIncomeProgress = new CoinIncomeProgressCore();
        internal readonly Dictionary<uint, EtgMultiplayerPlugin.WorldCoin> worldCoins =
            new Dictionary<uint, EtgMultiplayerPlugin.WorldCoin>();
        internal readonly HashSet<uint> pendingCoinExpirations = new HashSet<uint>();
        internal sealed class Income { internal ulong CommitSeq = 12; internal long TotalCommitted = 570; }
        internal readonly Income incomeLedger = new Income();
    }
    public partial class EtgMultiplayerPlugin {
        internal sealed class Peer { public PeerHandle handle; public int assignedSlot; public Guid incarnationId; public uint originBinding; }
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private readonly EtgMultiplayerCurrencyState currencyState = new EtgMultiplayerCurrencyState();
        private const int Floor = 2;
        private bool hosting = true, sessionStarted = true, IsClient, ready;
        private int hostFloorCounter = Floor, myFloor = Floor, mySlot = 1;
        private uint sessionEpoch = 5, localOriginBinding = 6;
        private Guid wireSessionId = Guid.NewGuid(), branch = Guid.NewGuid();
        private readonly CoinNamespaceInstallCore coinNamespaceInstall = new CoinNamespaceInstallCore(101);
        private sealed class Readiness {
            internal bool GameplayAllowed = true;
            internal int cancelled;
            internal void CancelInstall(string reason) {
                Check(reason == "coin-snapshot-pending","cancel reason"); GameplayAllowed = false; cancelled++;
            }
        }
        private readonly Readiness recoveryReadiness = new Readiness();
        private readonly Peer[] seats = new Peer[4];
        private readonly List<byte[]>[] sent = { null, new List<byte[]>(), new List<byte[]>(), new List<byte[]>() };
        private readonly SendResult[] results = new SendResult[4];
        private readonly List<string> requests = new List<string>();
        private Action<int> atFind;
        private Action<byte[]> onInstall;
        private int branchReads, rollovers, wraps, installs;
        private static int checks;
        private static void Check(bool ok,string label) { if (!ok) throw new Exception(label); checks++; }
        private Guid IncomeBranch() { branchReads++; return branch; }
        private bool TryRolloverHostCoins() { rollovers++; return false; }
        private Vector2 CoinWirePose(WorldCoin coin) { return coin.position; }
        private bool IncomeApplicationReady(bool installing) { Check(installing,"install readiness mode"); return ready; }
        private void RequestIncomeBaseline(string reason) { requests.Add(reason); }
        private void HandleCoinBaseline(byte[] payload) {
            Check(coinSnapshotApplying && !coinBaselineSnapshots.HasPending,"release before install");
            installs++; if (onInstall != null) onInstall(payload);
        }
        private byte[] WrapRunPacket(byte[] packet) { wraps++; return packet; }
        private SendResult TrySendTo(byte[] packet, PeerHandle peer) { sent[peer.id].Add(packet); return results[peer.id]; }
        private Peer FindPeerBySlot(int slot) { if (atFind != null) atFind(slot); return seats[slot]; }
        private Peer Bind(int slot) {
            return seats[slot] = new Peer { assignedSlot = slot, handle = new PeerHandle { id = slot }, incarnationId = Guid.NewGuid() };
        }
        private static uint U32(byte[] packet, int at) { return BitConverter.ToUInt32(packet, at); }
        private static int Offset(byte[] packet) { return BitConverter.ToInt32(packet, 20); }
        private void Cut() {
            var ledger=currencyState.coinTerminals;
            Bind(1); Bind(2); Bind(3); seats[3].handle = new PeerHandle();
            Check(!TryAdvanceHostCoinCut(),"empty ledger not at capacity");
            Check(ledger.MarkGrounded(1,0),"seed live row");
            var coin=new WorldCoin { coinId=1, revision=ledger.RevisionOf(1), phase=CoinPhaseGrounded, floor=Floor,
                amount=23, pickupObjectId=17, position=new Vector2{x=31.5f,y=6f} };
            currencyState.worldCoins.Add(1,coin);
            for (uint id=2; id<=CoinTerminalLedger.Capacity; id++)
                if (!ledger.MarkTerminal(id,CoinTerminalState.Expired,0)) throw new Exception("fill ledger");
            uint frontier=ledger.RevisionOf(CoinTerminalLedger.Capacity);
            currencyState.pendingCoinExpirations.Add(1);
            Check(!TryAdvanceHostCoinCut() && ledger.AtCapacity,"pending expiration blocks cut");
            currencyState.pendingCoinExpirations.Clear();
            coin.position.x=float.NaN; Check(!TryAdvanceHostCoinCut(),"invalid grounded pose"); coin.position.x=31.5f;
            coin.revision++; Check(!TryAdvanceHostCoinCut(),"unproven grounded revision"); coin.revision--;
            coinNamespaceInstall.SetFixtureNamespace(0);
            Check(!TryAdvanceHostCoinCut() && ledger.AtCapacity && ledger.CutRevision==0 &&
                coinBaselineSnapshots.PreparedSequence==1 && coinBaselineDeliveries.Count==0,"invalid frozen payload before commit");
            coinNamespaceInstall.SetFixtureNamespace(101);
            hostFloorCounter=coin.floor=65536; bool threw=false;
            try { TryAdvanceHostCoinCut(); } catch(ArgumentException){threw=true;}
            Check(threw && ledger.AtCapacity && coinBaselineSnapshots.PreparedSequence==1 &&
                coinBaselineDeliveries.Count==0,"invalid snapshot floor cannot publish or compact");
            hostFloorCounter=coin.floor=Floor;
            int visits=0;
            atFind=delegate(int slot) {
                visits++;
                Check(ledger.AtCapacity && ledger.CutRevision==0 && coinBaselineSnapshots.PreparedSequence==2,
                    "committed sequence, original ledger still present at seat admission");
                if(slot==2) {
                    var frozen=coinBaselineDeliveries[1].snapshot;
                    Check(U32(frozen.bytes,38)==frontier && frozen.sequence==1 &&
                        frozen.frontier==frontier && frozen.floor==Floor,"offset 38 in already frozen payload");
                }
            };
            Check(TryAdvanceHostCoinCut(),"eligible cut"); atFind=null;
            Check(visits==3 && ledger.CutRevision==frontier && ledger.Count==1 && ledger.RevisionOf(1)==coin.revision,
                "cut after seat admission; keep only grounded record");
            var s=coinBaselineDeliveries[1].snapshot;
            Check(coinBaselineDeliveries.Count==2 && Object.ReferenceEquals(s,coinBaselineDeliveries[2].snapshot),
                "same frozen snapshot, valid seats only");
            Check(BitConverter.ToUInt16(s.bytes,42)==CoinTerminalLedger.Capacity-1,"all terminal evidence frozen before compaction");
            int countAt=44+(CoinTerminalLedger.Capacity-1)*9, liveAt=countAt+2;
            coin.position.x=-100f;
            Check(BitConverter.ToUInt16(s.bytes,countAt)==1 && BitConverter.ToSingle(s.bytes,liveAt+8)==31.5f &&
                BitConverter.ToUInt64(s.bytes,s.bytes.Length-8)==101,"freeze includes live pose and original namespace");
            var first=s.Packet(0);
            Check(Offset(first)==0 && U32(first,28)==frontier && U32(first,CoinBaselineWire.Header+38)==frontier &&
                CoinBaselineWire.Validate(first),"wire cut and payload cut agree");
        }
        private void Transfers() {
            var ledger=currencyState.coinTerminals;
            for(uint i=1;i<=170;i++) ledger.MarkTerminal(i,CoinTerminalState.Collected,0);
            for(int i=1;i<=3;i++) QueueCoinBaseline(Bind(i));
            var one=coinBaselineDeliveries[1];
            int branchBefore=branchReads;
            Check(one.snapshot.Count==2 && one.snapshot.sequence==1 && one.snapshot.frontier==170 &&
                U32(one.snapshot.bytes,38)==0 && rollovers==6,"ordinary queue, not a compacting cut");
            QueueCoinBaseline(seats[1]); Check(Object.ReferenceEquals(one,coinBaselineDeliveries[1]) &&
                branchReads==branchBefore && coinBaselineSnapshots.PreparedSequence==4,"same binding no rebuild");
            results[1]=SendResult.WouldBlock; results[2]=SendResult.Sent; results[3]=SendResult.BufferConsumed;
            TickCoinBaselineTransfers(0);
            Check(sent[1].Count==1 && sent[2].Count==1 && sent[3].Count==1 && wraps==3 &&
                one.cursor==0 && coinBaselineDeliveries[2].cursor==1 && coinBaselineDeliveries[3].cursor==1,
                "one packet per seat, independent backpressure");
            TickCoinBaselineTransfers(.099f); Check(wraps==3,"not due");
            TickCoinBaselineTransfers(.1f);
            Check(wraps==6 && sent[1][0].SequenceEqual(sent[1][1]) && Offset(sent[2][1])==1024 &&
                Offset(sent[3][1])==1024 && coinBaselineDeliveries.Count==1,"retry exact same bytes; other seats drained");
            float now=1;
            foreach(SendResult result in Enum.GetValues(typeof(SendResult))) {
                if(result==SendResult.Sent || result==SendResult.BufferConsumed) continue;
                results[1]=result; TickCoinBaselineTransfers(now++);
                Check(one.cursor==0 && Offset(sent[1].Last())==0,"no advance on "+result);
            }
            results[1]=SendResult.BufferConsumed; TickCoinBaselineTransfers(now++);
            Check(one.cursor==1 && coinBaselineDeliveries.Count==1,"consumed advances once");
            results[1]=SendResult.Sent; TickCoinBaselineTransfers(now++);
            Check(one.cursor==2 && coinBaselineDeliveries.Count==0,"sent final removes");
            for(int k=0;k<7;k++) {
                var p=Bind(1); QueueCoinBaseline(p);
                if(k==0) Bind(1); if(k==1)p.incarnationId=Guid.NewGuid(); if(k==2)wireSessionId=Guid.NewGuid();
                if(k==3)sessionEpoch++; if(k==4)hostFloorCounter++; if(k==5)seats[1]=null;
                if(k==6)p.originBinding++;
                int count=sent[1].Count; TickCoinBaselineTransfers(now++);
                Check(sent[1].Count==count && !coinBaselineDeliveries.ContainsKey(1),"revalidate before send "+k);
            }
            Peer finalPeer=Bind(1); ulong seq=coinBaselineSnapshots.PreparedSequence; hostFloorCounter=65536;
            bool threw=false; try{QueueCoinBaseline(finalPeer);}catch(ArgumentException){threw=true;}
            Check(threw && coinBaselineSnapshots.PreparedSequence==seq+1 && !coinBaselineDeliveries.ContainsKey(1),
                "ordinary queue retains original constructor-failure ordering");
        }
        private void Receive() {
            hosting=false; IsClient=true;
            var host=new EtgMultiplayerPlugin();
            for(uint i=1;i<=160;i++) host.currencyState.coinTerminals.MarkTerminal(i,CoinTerminalState.Expired,0);
            var bytes=host.BuildCoinBaseline(); var s=new CoinBaselineWire.Snapshot(bytes,10,Floor,211);
            var away=new CoinBaselineWire.Snapshot(bytes,99,Floor+1,888);
            var zero=s.Packet(0); var last=s.Packet(1);
            Time.unscaledTime=10; HandleCoinBaselineChunk(last);
            Check(coinBaselineSnapshots.HasPending && !coinBaselineSnapshots.HasPayload &&
                currencyState.coinIncomeProgress.CoinBaselineRequestAt==12 && !coinBaselineSnapshots.RetryDue(11.9f),"out-of-order new chunk");
            Time.unscaledTime=11.5f; HandleCoinBaselineChunk(last); HandleCoinBaselineChunk(away.Packet(0));
            Check(coinBaselineSnapshots.HasPending && coinBaselineSnapshots.RetryDue(12) &&
                currencyState.coinIncomeProgress.CoinBaselineRequestAt==12 && recoveryReadiness.cancelled==0 &&
                requests.Count==0,"duplicate and foreign floor preserve window and both deadlines");
            TickCoinBaselineRecovery(11.99f); Check(requests.Count==0,"not due");
            TickCoinBaselineRecovery(12); Check(requests.SequenceEqual(new[]{"coin-snapshot-incomplete"}),"inclusive stalled retry");
            HandleCoinBaselineChunk(zero);
            Check(coinBaselineSnapshots.HasPayload && installs==0 && recoveryReadiness.cancelled==1 &&
                !currencyState.liveCoinsInstalled,"complete buffered until wallet ready");
            ready=true;
            onInstall=delegate(byte[] payload) {
                Check(bytes.SequenceEqual(payload) && coinSnapshotRevisionBoundary==211,"install full bytes and receiver frontier");
                throw new ApplicationException("injected wallet failure");
            };
            bool failed=false;
            try{TickCoinBaselineRecovery(15);}catch(ApplicationException error){failed=error.Message=="injected wallet failure";}
            Check(failed && !coinSnapshotApplying && !coinBaselineSnapshots.HasPending && installs==1,
                "install threw; applying cleared and verified bytes consumed");
            var newer=new CoinBaselineWire.Snapshot(bytes,11,Floor,222);
            onInstall=delegate(byte[] payload){Check(bytes.SequenceEqual(payload) && coinSnapshotRevisionBoundary==222,"new install");};
            HandleCoinBaselineChunk(newer.Packet(0)); HandleCoinBaselineChunk(newer.Packet(1)); HandleCoinBaselineChunk(newer.Packet(1));
            Check(installs==2 && !coinSnapshotApplying && !coinBaselineSnapshots.HasPending,"successful install and ignored replay");
            var third=new CoinBaselineWire.Snapshot(bytes,12,Floor,230);
            HandleCoinBaselineChunk(third.Packet(0)); var old=coinBaselineReceiver;
            var bad=new byte[1]; HandleCoinBaselineChunk(bad);
            Check(!coinBaselineSnapshots.HasPending && requests.Last()=="coin-snapshot-incomplete","same-scope invalid input releases");
            var fourth=new CoinBaselineWire.Snapshot(bytes,13,Floor,240); HandleCoinBaselineChunk(fourth.Packet(1));
            ResetCoinBaselineTransfers();
            Check(!Object.ReferenceEquals(old,coinBaselineReceiver) && coinBaselineSnapshots.HasPending &&
                coinSnapshotRevisionBoundary==0 && !coinSnapshotApplying,"reset replaces receiver; lazy pending invalidation");
            requests.Clear(); TickCoinBaselineRecovery(30);
            Check(!coinBaselineSnapshots.HasPending && requests.SequenceEqual(new[]{"retry"}),"stale window expires; normal retry");
        }
        public static int Run() {
            var cut=new EtgMultiplayerPlugin(); cut.Cut();
            var tick=new EtgMultiplayerPlugin(); tick.Transfers();
            var client=new EtgMultiplayerPlugin(); client.Receive();
            Check(!Object.ReferenceEquals(cut.coinBaselineSnapshots,tick.coinBaselineSnapshots) &&
                cut.coinBaselineDeliveries.Count==2 && client.coinBaselineDeliveries.Count==0,"instance isolation");
            return checks;
        }
    }
}
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0414'
$n = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
$which = if ($Baseline) { $before } else { 'worktree' }
"W14-07 PASS source=$which checks=$n C#5/CoreCLR wire=255 nativeUnityExecution=false network=false"
