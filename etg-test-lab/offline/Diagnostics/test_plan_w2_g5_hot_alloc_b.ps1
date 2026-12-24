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
    $rows=@($rows[0..$hp])+'ProjectileWire.WriteUInt32(packet, 36, state.moduleShotHash);'+@($rows[($hp+1)..($rows.Count-1)])
    $ack=$expected['SendEnvironmentAck/7']
    if(!$expected.Remove('SendEnvironmentAck/7')){throw 'Historical ACK missing'}
    $expected.Add('SendEnvironmentAck/8',[string[]]($ack+'ProjectileWire.WriteUInt32(packet, 32, moduleRevision);'))
    $expected.Add('RequestModuleTrap/2',[string[]]@('packet[27] = 1; // a deferred native module trigger (including revision zero)','if (moduleBlankTarget == trap) packet[36] = 1;','ProjectileWire.WriteUInt32(packet, 32, last.revision);'))
    $insert=[Array]::IndexOf($rows,'ProjectileWire.WriteUInt32(packet, 32, unchecked((uint)state.tableSourceWire));')
    if($insert -le 0){throw 'Historical table source write missing'}
    $expected['BuildEnvironmentStatePacket/3']=@($rows[0..($insert-1)])+$extension+@($rows[$insert..($rows.Count-1)])
    $expected.Add('SendHangingInteractionRequest/1',[string[]]@('packet[24] = HangingInteractionPolicy.RequestStatus;'))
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
if(!$live[1].Contains('answered.Clear();')){throw 'scratch reset'}
# Offline collection microbenchmark. uint stands in for node identity, not Unity rendering.
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
using System.Collections.Generic;
public static class G5Alloc {
 static readonly HashSet<uint> used = new HashSet<uint>();
 static readonly List<uint> answered = new List<uint>();
 static readonly List<ushort> pending = new List<ushort>();
 static readonly Dictionary<uint,bool> views = new Dictionary<uint,bool>();
 static readonly Dictionary<ushort,bool> requests = new Dictionary<ushort,bool>();
 static G5Alloc(){for(ushort i=0;i<16;i++){views.Add(i,true);requests.Add(i,true);}}
 static int Frame(bool reuse,int n){
    var ids = reuse ? used : new HashSet<uint>();
    var hits = reuse ? answered : new List<uint>();
    var keys = reuse ? pending : new List<ushort>(requests.Keys);
    ids.Clear();hits.Clear();
    if(reuse){keys.Clear();keys.AddRange(requests.Keys);}
    var nodes = reuse ? null : new List<uint>();
    uint[] frame = reuse ? new uint[n] : null;
    foreach(ushort k in keys){
       if(k>=n)continue;
       ids.Add(k);
       if(k%2==0)hits.Add(k);
       if(reuse)frame[k]=k;else nodes.Add(k);
    }
    if(!reuse)frame=nodes.ToArray();
    int sum=0;
    foreach(uint k in frame)sum=unchecked(sum*31+(int)k);
    foreach(uint k in hits)sum=unchecked(sum*37+(int)k);
    if(reuse){foreach(uint k in views.Keys)if(!ids.Contains(k))sum^=1<<(int)k;}
    else {foreach(uint k in new List<uint>(views.Keys))if(!ids.Contains(k))sum^=1<<(int)k;}
    return sum;
 }
 public static long Measure(bool reuse){
    for(int i=16;i>=0;i--)if(Frame(false,i)!=Frame(true,i))throw new Exception("frame mismatch");
    long start=GC.GetAllocatedBytesForCurrentThread();
    for(int i=0;i<10000;i++)Frame(reuse,16);
    return GC.GetAllocatedBytesForCurrentThread()-start;
 }
}
"@
$before=[G5Alloc]::Measure($false)
$after=[G5Alloc]::Measure($true)
if($after -ge $before){throw 'no reduction'}
"PASS 5/5 (historical packet/receipt writes, offsets, source guards, 17 frame sizes, allocation reduction); 10000 modeled frames: $before -> $after bytes"
