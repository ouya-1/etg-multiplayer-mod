#requires -Version 7.0
# Offline projection: real route implementations, receive/return code, batch ACK
# validation and ACK scope. Transport, the physical Harmony entry and hit lookup
# are recording doubles; this does not load Harmony or Unity.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
. (Join-Path $PSScriptRoot '../../../support/steam-evidence/OfflineFixture.ps1')
$routes = Join-Path $root 'src/Runtime/EtgDomainRoutes.cs'
$core = Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerCombatHitScopeCore.cs'
$ackInputs = @('EnemyHitBatchAckWire','Protocol','ReliableStream' | ForEach-Object { Join-Path $root "src/Networking/EtgMultiplayer$_.cs" })
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function TypeNode($path, $name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $root $path)), $opts)
    $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($nodes.Count -ne 1) { throw "Expected one $name in $path" }
    return $nodes[0]
}
function Method($type, $name, [bool]$explicit = $false) {
    $methods = @($type.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name -and
        $(if ($explicit) { $_.ExplicitInterfaceSpecifier -and $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'IEtgWorldPacketRoute' } else { $null -eq $_.ExplicitInterfaceSpecifier })
    })
    if ($methods.Count -ne 1) { throw "Expected one $name (explicit=$explicit)" }
    $methods[0].ToString()
}
function Ordered([string]$body, [string[]]$anchors) {
    $from = 0
    foreach ($s in $anchors) {
        $i = $body.IndexOf($s,$from,[StringComparison]::Ordinal)
        if ($i -lt 0) { throw "Missing/out-of-order admission or dispatch gate: $s" }
        $from = $i + $s.Length
    }
}
$world = TypeNode 'src/World/EtgMultiplayerWorld.cs' 'EtgMultiplayerPlugin'
$combat = TypeNode 'src/Gameplay/Combat/EtgMultiplayerCombat.cs' 'EtgMultiplayerPlugin'
$peer = TypeNode 'src/Networking/EtgMultiplayerTransport.cs' 'PeerHandle'
if ($world.BaseList.Types.ToString() -notmatch '\bIEtgWorldPacketRoute\b') { throw 'Route not exposed on the plugin instance' }
$bridge = @('SendWorldPacket','BroadcastWorldPacket','HandleAdmittedUpstream','HandleAdmittedDownstream' | ForEach-Object { Method $world $_ $true })
$real = @('BorrowEnvelopeInnerBuffer','DispatchClientWorldPacket' | ForEach-Object { Method $world $_ })
$real += @('ValidateEnemyHitBatchAckPacket','ValidateEnemyHitBatchAckRange' | ForEach-Object { Method $combat $_ })
Ordered (Method $world 'HandleWorldEnvelope') @('TryPrepareWorldEnvelope(', 'return;', 'DispatchWorldEnvelope(')
Ordered (Method $world 'AdmitWorldEnvelope') @('envelope.SessionEpoch != sessionEpoch', 'return false;', '!envelope.WireSessionId.Equals(wireSessionId)', 'return false;', 'floor != (IsClient ? myFloor : hostFloorCounter)', 'return false;', 'return true;')
Ordered (Method $world 'DispatchWorldEnvelope') @('if (!AdmitWorldEnvelope(', 'worldReplayOrigin.AdmitWorldEnvelope(', '!source.Equals(manualPeer)', 'return;', 'DeliverWorldInner(')
Ordered (Method $world 'TryGetClientWorldSender') @('!peers.TryGetValue(source, out connection)', 'return false;', 'currentEnvelopeBinding != connection.originBinding', 'return false;', 'connection.lastRx = 0f;')
Ordered (Method $world 'HandleClientWorldPacket') @('!TryGetClientWorldSender(', 'TryUpBeforeRecovery(', 'connection.recoveryRequired', '!recoveryReadiness.AllowGameplayRequest()', 'TryUpAudioAndEffects(')

$fixture = @'
using System;
using System.Net;
using System.Collections.Generic;
internal class AIActor { }
namespace EtgMultiplayer {
PEER_DECL
public partial class EtgMultiplayerPlugin : IEtgWorldPacketRoute {
    ROUTE_METHODS
    ORIGINAL_METHODS
    private const int MaxHitAckDepth=32, MaxHitAckRecords=EnemyHitBatchAckWire.MaxRecords;
    private const int BatchSize=8+2*EnemyHitBatchAckWire.RecordSize;
    private const byte MsgEnemyHitAck=0x21, ProtocolRevision=WireProtocol.Revision;
    private const uint Magic=WireProtocol.Magic;
    internal struct HitTicket { internal uint Seq; }
    private readonly CombatHitScopeCore combatHitScope=new CombatHitScopeCore();
    private static HitTicket CaptureHitAck(uint seq) { return new HitTicket { Seq=seq }; }
    private readonly byte[][] envelopeBorrowBuffers=new byte[WireProtocol.MaxInnerPayload+1][];
    private readonly List<byte[]> nestedHitReceive=new List<byte[]>(), nestedHitAckScratch=new List<byte[]>();
    private readonly List<HitTicket[]> hitAckOwners=new List<HitTicket[]>();
    private byte[] currentHitAckBatch;
    private int hitReceiveDepth, hitAckScratchDepth;
    private readonly PeerHandle peer;
    private readonly byte[] ordinary=new byte[12];
    private readonly bool broadcastResult;
    private int sends, broadcasts, upstream, downstream, ackCalls;
    private bool fault;
    private EtgMultiplayerPlugin(int id, bool result) { peer=new PeerHandle { id=id }; broadcastResult=result; }
    private static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }
    private void SendWorldPacket(byte[] packet, PeerHandle target) { Check(packet==ordinary && peer.Equals(target),"send args"); ++sends; }
    private bool BroadcastWorldPacket(byte[] packet) { Check(packet==ordinary,"broadcast args"); ++broadcasts; return broadcastResult; }
    private void HandleClientWorldPacket(byte[] packet, PeerHandle source) { Check(packet==ordinary && peer.Equals(source),"upstream args"); ++upstream; }
    private void HandleWorldPacket(byte[] packet, PeerHandle source) {
        Check(peer.Equals(source),"source");
        if (packet==ordinary) { ++downstream; return; }
        ++ackCalls;
        Check(hitReceiveDepth>0,"missing lease");
        Check(envelopeBorrowBuffers[packet.Length]!=packet,"live alias");
        bool batch=packet[4]==WireProtocol.MsgEnemyHitBatchAck;
        uint seq=BitConverter.ToUInt32(packet,8);
        Check(batch ? currentHitAckBatch==packet && hitAckOwners[hitAckScratchDepth-1][0].Seq==seq &&
            (packet[6]==1 || hitAckOwners[hitAckScratchDepth-1][1].Seq==seq+100) :
            combatHitScope.Ack.Seq==seq && currentHitAckBatch==null,"capture");
        if (seq==1) {
            byte[] child=BorrowEnvelopeInnerBuffer(packet.Length);
            Fill(child,packet[6],2);
            ((IEtgWorldPacketRoute)this).HandleAdmittedDownstream(child,source);
            Check(packet[8]==1 && hitReceiveDepth==1,"outer bytes or depth");
            Check(batch ? currentHitAckBatch==packet && hitAckScratchDepth==1 && hitAckOwners[0][0].Seq==1 &&
                (packet[6]==1 || hitAckOwners[0][1].Seq==101) :
                combatHitScope.Ack.Seq==1,"outer scope");
        } else if (fault) throw new ApplicationException("nested fault");
    }
    private static void Fill(byte[] data,byte records,byte sequence) {
        Array.Clear(data,0,data.Length);
        BitConverter.GetBytes(Magic).CopyTo(data,0); data[4]=records>0 ? WireProtocol.MsgEnemyHitBatchAck : MsgEnemyHitAck;
        data[8]=sequence;
        data[6]=records;
        if (records>0) data[7]=ProtocolRevision;
        if (records==2) data[8+EnemyHitBatchAckWire.RecordSize]=(byte)(sequence+100);
    }
    private void InvalidBatch() {
        byte[] legacy=new byte[22]; Fill(legacy,1,3);
        Check(!ValidateEnemyHitBatchAckPacket(legacy),"legacy record length");
        byte[] packet=BorrowEnvelopeInnerBuffer(BatchSize);
        Fill(packet,2,3);
        Check(ValidateEnemyHitBatchAckPacket(packet),"valid batch");
        BitConverter.GetBytes(-1f).CopyTo(packet,packet.Length-4);
        Check(!ValidateEnemyHitBatchAckPacket(packet),"negative personal damage");
        int before=ackCalls;
        ((IEtgWorldPacketRoute)this).HandleAdmittedDownstream(packet,peer);
        Check(ackCalls==before && hitReceiveDepth==0 && hitAckScratchDepth==0 && envelopeBorrowBuffers[BatchSize]==packet,"invalid batch dispatched");
    }
    private void Nested(byte records,bool throwing) {
        bool batch=records>0;
        int n=batch?8+records*EnemyHitBatchAckWire.RecordSize:EnemyHitBatchAckWire.SingleSize;
        byte[] top=BorrowEnvelopeInnerBuffer(n); Fill(top,records,1);
        Check(batch ? ValidateEnemyHitBatchAckPacket(top) : EnemyHitBatchAckWire.ValidSingle(top,0,n),"invalid nested fixture");
        combatHitScope.BeginAck(CaptureHitAck(91));
        int before=ackCalls; fault=throwing; bool caught=false;
        try { ((IEtgWorldPacketRoute)this).HandleAdmittedDownstream(top,peer); }
        catch (ApplicationException ex) { Check(ex.Message=="nested fault","wrong fault"); caught=true; }
        Check(caught==throwing && ackCalls-before==2,"nested calls or exception");
        Check(envelopeBorrowBuffers[n]==top,"pool not restored");
        Check(combatHitScope.Ack.Seq==91 && currentHitAckBatch==null && hitAckScratchDepth==0 && hitReceiveDepth==0,"unwind scope");
        if (batch) for(int depth=0;depth<2;depth++)
            Check(hitAckOwners[depth][0].Seq==0 && hitAckOwners[depth][1].Seq==0,"owner retained");
    }
    private void Cycle(IEtgWorldPacketRoute route) {
        route.SendWorldPacket(ordinary,peer);
        Check(route.BroadcastWorldPacket(ordinary)==broadcastResult,"return value");
        route.HandleAdmittedUpstream(ordinary,peer);
        route.HandleAdmittedDownstream(ordinary,peer);
    }
    private static void Run() {
        var a=new EtgMultiplayerPlugin(41,true); var b=new EtgMultiplayerPlugin(73,false);
        a.Cycle(a); Check(a.sends==1 && a.broadcasts==1 && a.upstream==1 && a.downstream==1 && b.sends==0,"directions");
        b.Cycle(b); a.InvalidBatch();
        for(byte records=0;records<=2;records++) { a.Nested(records,false); a.Nested(records,true); }
        b.Nested(2,true);
        Check(a.envelopeBorrowBuffers[BatchSize]!=b.envelopeBorrowBuffers[BatchSize],"shared pool");
        for(int i=0;i<4096;++i) a.Cycle(a);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<100000;++i) a.Cycle(a);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(a.sends==104097 && a.broadcasts==a.sends && a.upstream==a.sends && a.downstream==a.sends && b.downstream==1,"hot calls");
        Check(bytes==0,"hot dispatch allocated");
        Console.WriteLine("C#5: 2 plugin instances, same-buffer/same-peer delivery; single+batch nested ACK, normal+throw unwind; 400000 warm calls, "+bytes+" B");
    }
    public static int Main() { try { Run(); return 0; } catch(Exception ex) { Console.Error.WriteLine(ex.Message); return 1; } }
}
}
'@
$code = $fixture.Replace('PEER_DECL',$peer.ToString()).Replace('ROUTE_METHODS',($bridge -join [char]10)).Replace('ORIGINAL_METHODS',($real -join [char]10))
$fixtureRun = New-OfflineFixture '' 'etgm-world-route-'
try {
    $cs = Join-Path $fixtureRun.Scratch 'Fixture.cs'
    $exe = Join-Path $fixtureRun.Scratch 'Fixture.exe'
    function Exercise($label,$source,$expected) {
        [IO.File]::WriteAllText($cs,$source)
        $compile = Invoke-OfflineFixtureProcess $fixtureRun $csc (@('/nologo','/langversion:5','/optimize+','/warnaserror+','/codepage:65001','/utf8output',"/out:$exe",$routes,$core,$cs) + $ackInputs) "$label-compile"
        if ($compile.ExitCode) { throw "$label did not compile: $($compile.Text)" }
        $test = Invoke-OfflineFixtureProcess $fixtureRun $exe @() $label
        $output = $test.Text.Trim()
        $ec = $test.ExitCode
        if ($expected) {
            if ($ec -ne 1 -or $output -cne $expected) { throw "$label did not reject as expected: exit=$ec $output" }
            "NEGATIVE $label rejected: $output"
        } elseif ($ec -ne 0) { throw "Failed actual code: $output" } else { $output }
    }
    function Mutate($label,$old,$new,$expected) {
        if ([regex]::Matches($code,[regex]::Escape($old)).Count -ne 1) { throw "Ambiguous mutation $label" }
        Exercise $label ($code.Replace($old,$new)) $expected
    }
    Exercise actual $code ''
    Mutate direction 'HandleClientWorldPacket(packet, source);' 'DispatchClientWorldPacket(packet, source);' 'directions'
    Mutate bypass 'DispatchClientWorldPacket(packet, source);' 'HandleWorldPacket(packet, source);' 'missing lease'
    Mutate alias 'envelopeBorrowBuffers[n] = other != null && other.Length == n ? other : null;' 'envelopeBorrowBuffers[n] = other == null ? data : other;' 'live alias'
    Mutate return 'envelopeBorrowBuffers[n] = data;' 'envelopeBorrowBuffers[n] = null;' 'pool not restored'
    Mutate validation 'batch && !ValidateEnemyHitBatchAckPacket(data)' 'batch && data.Length == 0' 'invalid batch dispatched'
} finally {
    Remove-OfflineFixtureScratch $fixtureRun
}
