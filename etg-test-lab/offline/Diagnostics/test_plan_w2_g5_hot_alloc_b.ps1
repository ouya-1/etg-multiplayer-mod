$ErrorActionPreference='Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
foreach($assembly in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp'){
    Add-Type -Path (Join-Path $PSHOME ($assembly+'.dll'))
}
$packetPattern='^(ProjectileWire\.Write\w+\(packet,|packet\[\d+\] = |byte\[\] packet = new byte)'
$combinedPattern='^(ProjectileWire\.Write|(?:packet|receipt)\[\w+\] = |byte\[\] (?:packet|receipt) = new byte)'
function WireRows([string[]]$Units,[string]$Pattern) {
    $byMethod=[Collections.Generic.Dictionary[string,string[]]]::new([StringComparer]::Ordinal)
    foreach($source in $Units) {
        $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
        if($tree.GetRoot().ContainsDiagnostics){throw 'Invalid Environment source'}
        foreach($method in $tree.GetRoot().DescendantNodes().Where({
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $_.Body
        })) {
            # Preserve the original write-selection contract; compare order within each real member, not file placement.
            $patternForMethod=$Pattern
            if ($method.Identifier.ValueText -ceq 'RequestModuleTrap') {
                # The blank-origin flag is the only conditional inline packet write in this request.
                $patternForMethod += '|^if\s*\(.*\)\s*packet\[\d+\]\s*='
            }
            $rows=@($method.Body.ToString() -split '\r?\n' | ForEach-Object { $_.Trim() } | Where-Object { $_ -cmatch $patternForMethod })
            if($rows.Count){$byMethod.Add(('{0}/{1}' -f $method.Identifier.ValueText,$method.ParameterList.Parameters.Count),$rows)}
        }
    }
    return ,$byMethod
}
function HistoricalEnvironment([string]$Ref) {
    $lines=git --no-optional-locks --no-lazy-fetch -C $repo show ($Ref+':src/EtgMultiplayerEnvironment.cs')
    if($LASTEXITCODE -ne 0){throw "Missing historical Environment source: $Ref"}
    $lines -join [char]10
}
$old=HistoricalEnvironment '2c3251e8f'
$receipts=HistoricalEnvironment '4d63680bc'
$oldPackets=WireRows @($old) $packetPattern
$oldWithReceipts=WireRows @($receipts) $combinedPattern
$live=@(foreach($name in 'Environment','EnvironmentRequests','EnvironmentReplayViews','EnvironmentIdentityIndex','EnvironmentNativeHooks','EnvironmentSceneObjects'){
    Get-Content -Raw -LiteralPath (Resolve-EtgmSrc ('EtgMultiplayer'+$name+'.cs'))
})
# Independently landed chest fuse, Major/Broken velocity, and Hanging interaction extensions
# use the same legacy offsets, with additional explicit writes only in these members.
$extension=@(
    'packet[32] = 1;',
    'ProjectileWire.WriteSingle(packet, 36,',
    'packet[26] = 1;',
    'ProjectileWire.WriteSingle(packet, 32, state.majorBreakDirection.Value.x);',
    'ProjectileWire.WriteSingle(packet, 36, state.majorBreakDirection.Value.y);'
)
foreach($contract in @(@{Expected=$oldPackets;Pattern=$packetPattern},@{Expected=$oldWithReceipts;Pattern=$combinedPattern})){
    $expected=$contract.Expected
    $rows=$expected['BuildEnvironmentStatePacket/3']
    $hp=[Array]::IndexOf($rows,'ProjectileWire.WriteSingle(packet, 28, state.hitPoints);')
    if($hp -lt 0){throw 'Historical hit-point write missing'}
    $rows=@($rows[0..$hp])+@(
        'packet[27] = 1;',
        'ProjectileWire.WriteSingle(packet, 32, Math.Max(0f, state.flamePipeEndsAt.Value - BraveTime.ScaledTimeSinceStartup));',
        'ProjectileWire.WriteUInt32(packet, 36, state.moduleShotHash);'
    )+@($rows[($hp+1)..($rows.Count-1)])
    $ack=$expected['SendEnvironmentAck/7']
    if(!$expected.Remove('SendEnvironmentAck/7')){throw 'Historical ACK missing'}
    $expected.Add('SendEnvironmentAck/8',[string[]]($ack+'ProjectileWire.WriteUInt32(packet, 32, moduleRevision);'))
    $expected.Add('RequestModuleTrap/2',[string[]]@('packet[27] = 1; // a deferred native module trigger (including revision zero)','if (moduleBlankTarget == trap) packet[36] = 1;','ProjectileWire.WriteUInt32(packet, 32, last.revision);'))
    $insert=[Array]::IndexOf($rows,'ProjectileWire.WriteUInt32(packet, 32, unchecked((uint)state.tableSourceWire));')
    if($insert -le 0){throw 'Historical table source write missing'}
    $expected['BuildEnvironmentStatePacket/3']=@($rows[0..($insert-1)])+$extension+@($rows[$insert..($rows.Count-1)])
    $expected.Add('SendHangingInteractionRequest/1',[string[]]@('packet[24] = HangingInteractionPolicy.RequestStatus;'))
    # Breakables receive their transaction ID when the paced send starts.
    $expected.Add('TryStartBreakableSend/4',[string[]]@('ProjectileWire.WriteUInt32(packet, 12, txn);'))
    $expected.Add('SendChestAcquisition/1',[string[]]@(
        'byte[] packet = new byte[EnvironmentPacketSize];','ProjectileWire.WriteUInt32(packet, 0, Magic);',
        'packet[4] = MsgEnvironmentAck;','packet[5] = (byte)action.slot;','packet[6] = EnvironmentAckApplied;',
        'packet[7] = ProtocolRevision;','ProjectileWire.WriteUInt32(packet, 8, action.txn);',
        'ProjectileWire.WriteUInt32(packet, 12, (uint)action.id);','packet[25] = EnvironmentChest;',
        'ProjectileWire.WriteUInt32(packet, 28, action.binding);'))
    $actual=WireRows $live $contract.Pattern
    if($actual.Count -ne $expected.Count){throw "Environment wire member count changed: $($actual.Count) / $($expected.Count)"}
    foreach($key in $expected.Keys){
        if(!$actual.ContainsKey($key)-or ($actual[$key] -join [char]10) -cne ($expected[$key] -join [char]10)){throw "Environment packet/receipt write order or value changed: $key"}
    }
}
if(!($actual['BuildEnvironmentStatePacket/3'] -ccontains 'ProjectileWire.WriteUInt16(packet, 44, birth.flags);') -or
   !($actual['SendEnvironmentAck/8'] -ccontains 'ProjectileWire.WriteUInt32(packet, 21, unchecked((uint)resolvedId));')){throw 'offsets'}
$statue=Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerStatueTrail.cs')
$oldKing=Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerOldKingPresentation.cs')
foreach($token in 'used.Clear();','foreach (uint key in view.trails.Keys)','statueTrailPendingIds.AddRange(statueTrailPending.Keys);'){
    if(!$oldKing.Contains($token)){throw $token}
}
foreach($token in 'trails[i] = new StatueTrailWire.TrailNode','Trails = trails,'){
    if(!$statue.Contains($token)){throw $token}
}
. (Join-Path $PSScriptRoot '../../support/t3/Session/HighLockSources.ps1') (Join-Path $repo src)
$clearCode = @"
using System;
using System.Collections.Generic;
$([IO.File]::ReadAllText((Source-File 'NpcPersonalVariantWire.cs')))
namespace EtgMultiplayer {
$(Get-T3Members PacketSlice PacketSlice '')
static class WireProtocol { $(Get-T3Members Protocol 'Revision EnvelopeSize DatagramBudget MaxInnerPayload' WireProtocol) }
static class TrapAndFuseRules {
    $(Get-T3Members TrapAndFuseRules 'TryDecodeMineCartSwitchDirection TryDecodeInvisibleBridgeGeneration InvisibleBridgeActionBase InvisibleBridgeGenMod' TrapAndFuseRules)
}
class EtgMultiplayerEnvironmentState {
    $(Get-T3Members EnvironmentState 'pendingEnvironmentRequests pendingEnvironmentSends environmentAnsweredScratch' EtgMultiplayerEnvironmentState)
    internal readonly Dictionary<uint,bool> chestKeyEscrows = new Dictionary<uint,bool>();
    internal readonly Dictionary<int,EtgMultiplayerPlugin.EnvironmentState> environmentStates = new Dictionary<int,EtgMultiplayerPlugin.EnvironmentState>();
}
public class EtgMultiplayerPlugin {
    $(Get-T3Members Environment 'ClientEnvironmentRequest EnvironmentPacketSize EnvironmentMinor EnvironmentObject EnvironmentDamaged EnvironmentTrap EnvironmentTrapRequest')
    $(Get-T3Members EnvironmentRequests 'ClearPendingEnvironmentRequestsForObject TryDecodeMineCartSwitchDirection TryDecodeInvisibleBridgeGeneration IsTerminalEnvironmentRequest')
    $(Get-T3Members EnvironmentSceneObjects HasChestKeyEscrow)
    $(Get-T3Members NpcPersonalRewards IsNpcPersonalVariantPacket)
    $(Get-T3Members BigShotgun BigShotgunEnvironmentKind)
    internal class EnvironmentState { public byte kind; public uint revision; public bool destroyed; }
    readonly EtgMultiplayerEnvironmentState environmentState = new EtgMultiplayerEnvironmentState();
    int queueLogs;
    Exception logFailure;
    void EnvironmentLogThrottled(string topic,string message) {
        queueLogs++;
        if(logFailure!=null) throw logFailure;
    }
    static ClientEnvironmentRequest Request(uint txn, int id, byte kind, byte status) {
        var packet=new byte[EnvironmentPacketSize];
        BitConverter.GetBytes(id).CopyTo(packet,8);
        BitConverter.GetBytes(txn).CopyTo(packet,12);
        packet[24]=status; packet[25]=kind;
        return new ClientEnvironmentRequest { id=id, txn=txn, packet=packet };
    }
    void VerifyCleanup() {
        var sent=environmentState.pendingEnvironmentRequests;
        var queued=environmentState.pendingEnvironmentSends;
        sent.Add(1,Request(1,7,EnvironmentMinor,EnvironmentDamaged));
        sent.Add(2,Request(2,7,EnvironmentTrap,EnvironmentTrapRequest));
        sent.Add(3,Request(3,8,EnvironmentMinor,EnvironmentDamaged));
        sent.Add(4,Request(4,7,BigShotgunEnvironmentKind,EnvironmentDamaged));
        sent.Add(5,Request(5,7,16,EnvironmentDamaged));
        sent.Add(6,Request(6,7,EnvironmentMinor,EnvironmentDamaged));
        environmentState.chestKeyEscrows.Add(6,true);
        queued.Add(sent[1].packet); queued.Add(sent[6].packet); queued.Add(sent[3].packet);
        environmentState.environmentStates[7]=new EnvironmentState { kind=EnvironmentMinor, destroyed=true, revision=1 };
        ClearPendingEnvironmentRequestsForObject(7,0,1);
        if(sent.Count!=5 || sent.ContainsKey(1) || queueLogs!=1 || queued.Count!=2 || queued[0]!=sent[6].packet || queued[1]!=sent[3].packet)
            throw new Exception("wrong sent/queued terminal cleanup");
        ClearPendingEnvironmentRequestsForObject(7,EnvironmentDamaged);
        if(sent.Count!=5 || queueLogs!=1) throw new Exception("status filter or escrow");
        ClearPendingEnvironmentRequestsForObject(7,EnvironmentTrapRequest);
        if(sent.Count!=4 || sent.ContainsKey(2)) throw new Exception("matching trap not removed");
        sent.Clear();
        queued.Clear();
        sent.Add(9,Request(9,7,EnvironmentMinor,EnvironmentDamaged));
        queued.Add(Request(10,7,EnvironmentMinor,EnvironmentDamaged).packet);
        logFailure=new InvalidOperationException("injected log failure");
        try {
            ClearPendingEnvironmentRequestsForObject(7);
            throw new Exception("missing queue clear notification");
        } catch(InvalidOperationException failure) { if(failure!=logFailure) throw; }
        logFailure=null;
        if(sent.Count!=0 || queued.Count!=0) throw new Exception("cleanup incomplete before callback");
        sent.Add(9,Request(9,7,EnvironmentMinor,EnvironmentDamaged));
        ClearPendingEnvironmentRequestsForObject(8);
        if(!sent.ContainsKey(9)) throw new Exception("interrupted scratch leaked into next object");
        ClearPendingEnvironmentRequestsForObject(7);
        if(sent.Count!=0) throw new Exception("retry did not clear pending request");
    }
    long Measure(int count,int frames) {
        var sent=environmentState.pendingEnvironmentRequests;
        var requests=new ClientEnvironmentRequest[count];
        for(int index=0;index<count;index++) requests[index]=Request((uint)index+1,7,EnvironmentMinor,EnvironmentDamaged);
        int removed=0;
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int frame=0;frame<frames;frame++) {
            foreach(var request in requests) sent.Add(request.txn,request);
            ClearPendingEnvironmentRequestsForObject(7,EnvironmentDamaged);
            removed+=count-sent.Count;
        }
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        if(removed!=count*frames || sent.Count!=0) throw new Exception("wrong cleanup count");
        return bytes;
    }
    public static void Run() {
        new EtgMultiplayerPlugin().VerifyCleanup();
        var host=new EtgMultiplayerPlugin();
        foreach(int count in new[]{0,16}) {
            host.Measure(count,256);
            long bytes=host.Measure(count,10000);
            if(bytes!=0) throw new Exception("environment cleanup allocated "+bytes+" bytes at count="+count);
            Console.WriteLine("PASS ClearPendingEnvironmentRequestsForObject: 10000 frames, sent={0}, bytes={1}",count,bytes);
        }
    }
}
}
"@
Add-Type -CompilerOptions '/langversion:5','/nowarn:0649' -TypeDefinition $clearCode
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
