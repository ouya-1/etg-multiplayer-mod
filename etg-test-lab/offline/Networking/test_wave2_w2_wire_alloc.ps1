#requires -Version 7.0
$ErrorActionPreference='Stop'
function Resolve-EtgmSrc([string]$Path) {
    $leaf = [IO.Path]::GetFileName($Path)
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force |
        Where-Object { $_.Name -ieq $leaf })
    if ($hits.Count -ne 1) { throw "Expected one $leaf under src, found $($hits.Count)" }
    $hits[0].FullName
}
Set-Location (Join-Path $PSScriptRoot '../../..')
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$names='PlayerBurnBurstWire','Reconnect','InstantSlowWire','GunSoulWorldRecovery'
function Extract([string]$s,[string]$pattern){
    $m=[regex]::Match($s,$pattern,'Singleline')
    if(!$m.Success){throw "Missing fragment: $pattern"}
    $m.Value
}
$code="using System;`n"
# Project the one production ACK encoder and the actual port.Send expression
# in each phase. Keep native state/timing and I/O out of both allocations.
function Get-WorldWriterProjection {
    $recovery = Resolve-EtgmSrc 'EtgMultiplayerGunSoulWorldRecovery.cs'
    $hostFile = Resolve-EtgmSrc 'EtgMultiplayerGunSoulWorld.cs'
    $progressFile = Resolve-EtgmSrc 'EtgMultiplayerGunSoulWorldReplayProgressCore.cs'
    $index = New-TestInputIndex -SourceFiles @($recovery, $hostFile, $progressFile)
    $flowId = 'EtgMultiplayer.GunSoulWorldRecoveryFlow'
    $hostId = 'EtgMultiplayer.EtgMultiplayerPlugin'
    $portId = "$hostId.GunSoulWorldRecoveryPort"
    $stateId = "$hostId.GunSoulWorldRecoveryState"
    $flow = (Get-TestMember -Index $index -Id "T:$flowId").Node
    if ($flow.Modifiers.ToString() -cne 'internal static' -or
        [regex]::Matches($flow.ToString(), '\bnew byte\[12\]').Count -ne 1 -or
        [regex]::Matches($flow.ToString(), '\bAcknowledgement\(').Count -ne 4) {throw 'world packet factory/three callers'}
    $sends = foreach ($name in 'RequestHistory','AdvanceReplay','TickOnline') {
        $method = @($flow.Members | Where-Object { $_.Identifier.ValueText -ceq $name })
        if ($method.Count -ne 1) {throw "world caller: $name"}
        $send = @($method[0].DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq 'port.Send'
        })
        if ($send.Count -ne 1 -or $send[0].ArgumentList.Arguments.Count -ne 1 -or
            $send[0].ArgumentList.Arguments[0].Expression.Expression.ToString() -cne 'Acknowledgement') {throw "world send: $name"}
        $send[0].ToString() + ';'
    }
    $tick = (Get-TestMember -Index $index -Id "M:$stateId.TickRecovery($hostId,System.Boolean,System.Boolean)").Source
    $online = (Get-TestMember -Index $index -Id "M:$hostId.TickGunSoulOnlineRecovery").Source
    if (!$tick.Contains('GunSoulWorldRecoveryFlow.RequestHistory(port, progress, gunSoulWorldPendingLive)') -or
        !$tick.Contains('GunSoulWorldRecoveryFlow.AdvanceReplay(port, progress, gunSoulWorldPendingLive, sendDue)') -or
        !$online.Contains('GunSoulWorldRecoveryFlow.TickOnline(new GunSoulWorldRecoveryPort(this))')) {throw 'world writer owners'}

    $wire = (New-TestProjection -Index $index -MemberIds @(
        "T:$flowId.GunSoulWorldRecoveryBits"
        "M:$flowId.GunSoulWorldRecoveryWrite(System.Byte[],System.Int32,System.UInt32)"
        "M:$flowId.GunSoulWorldRecoveryWrite(System.Byte[],System.Int32,System.Int32)"
        "M:$flowId.Acknowledgement(System.Byte,System.Int32,System.UInt32)"
    )).Code
    $bridge = (New-TestProjection -Index $index -MemberIds @(
        "F:$portId.owner"; "M:$portId.#ctor($hostId)"; "F:$portId.PacketMagic"; "F:$portId.Revision"
        "P:$portId.State"; "P:$portId.HistoryApplied"; "M:$portId.Send(System.Byte[])"
    )).Code
    $state = (New-TestProjection -Index $index -MemberIds @("F:$stateId.progress","P:$stateId.HistoryApplied")).Code
    $holder = (Get-TestMember -Index $index -Id "F:$hostId.gunSoulWorldState").Source
    $progress = Get-Content -Raw -LiteralPath $progressFile
    if ($progress.Contains('BitConverter.GetBytes(')) { throw 'GunSoulWorldReplayProgressCore.GetBytes' }
    $get = Extract $progress 'internal uint HistoryApplied \{ get \{ return gunSoulWorldHistoryApplied; \} \}'
    $set = Extract $progress 'internal void RecordAppliedHistory\(uint history\) \{ gunSoulWorldHistoryApplied = history; \}'
    $alias = Extract ([IO.File]::ReadAllText($recovery)) 'using GunSoulWorldRecoveryPort = EtgMultiplayer\.EtgMultiplayerPlugin\.GunSoulWorldRecoveryPort;'
    @"
namespace After {
$($alias.Replace('EtgMultiplayer.','After.'))
internal sealed class GunSoulWorldReplayProgressCore { uint gunSoulWorldHistoryApplied; $get $set }
class EtgMultiplayerPlugin {
    const uint Magic = WireProtocol.Magic;
    const byte ProtocolRevision = 255;
    $holder
    private sealed class GunSoulWorldRecoveryState {
        $state
        internal GunSoulWorldReplayProgressCore TestProgress { get { return progress; } }
    }
    internal GunSoulWorldReplayProgressCore TestProgress { get { return gunSoulWorldState.TestProgress; } }
    internal struct GunSoulWorldRecoveryPort { $bridge }
    readonly object manualPeer = new object();
    internal byte[] sent;
    void SendWorldPacket(byte[] packet, object peer) {
        if (peer != manualPeer || sent != null) throw new Exception("wrong peer or duplicate world send");
        sent = packet;
    }
}
internal static class GunSoulWorldRecoveryFlow {
    $wire
    static readonly EtgMultiplayerPlugin owner = new EtgMultiplayerPlugin();
    class Pending { public int MissingPart(){return 17;} }
    internal static byte[] World(int phase, uint next, bool hasPending) {
        var port = new GunSoulWorldRecoveryPort(owner);
        var progress = owner.TestProgress;
        progress.RecordAppliedHistory(phase == 1 ? unchecked(next - 1u) : next);
        owner.sent = null;
        if (phase == 1) { Pending pending = hasPending ? new Pending() : null; $($sends[0]) }
        else if (phase == 2) { $($sends[1]) }
        else { $($sends[2]) }
        if (owner.sent == null) throw new Exception("missing world send");
        return owner.sent;
    }
}
}
"@
}
foreach($side in 'Before','After'){
    $sources=foreach($n in $names){
        $f="src/EtgMultiplayer$n.cs"
        if($side -eq 'Before'){
            $s=(git show "dd062deb:$f") -join [char]10
            if($LASTEXITCODE){throw $f}
        }else{$s=(Get-Content -Raw -LiteralPath (Resolve-EtgmSrc $f)).Replace([string][char]13,'')}
        $count=[regex]::Matches($s,'BitConverter\.GetBytes\(').Count
        Write-Host "$side $n $count"
        if($count -ne $(if($side -eq 'After'){0}elseif($n -eq 'GunSoulWorldRecovery'){6}else{8})){throw $f}
        $s
    }
    $burn,$r,$slow,$g=$sources
    foreach($s in $burn,$slow){
        if($side -eq 'After'){
            $name=if($s -eq $burn){'PlayerBurnBurstWire'}else{'InstantSlowWire'}
            $start=$s.IndexOf('{',$s.IndexOf('static class '+$name))+1
            $s=$s.Insert($start,"public static byte[] Raw(float x){byte[] b=new byte[4]; $($name)Write(b,0,x); return b;}"+[char]10)
        }
        $code+=($s.Substring($s.IndexOf('namespace EtgMultiplayer')).Replace('namespace EtgMultiplayer',"namespace $side"))+[char]10
    }
    # Isolate actual packet construction from game state. Stand-ins are shared by both builds.
    $helpers=''
    if($side -eq 'After'){
        $helpers=Extract $r '\[System.Runtime.InteropServices.StructLayout.*?bits.Copy4\(buffer, offset\);\n        \}\n\n        private static void \w+Write.*?\n        \}'
    }
    $handshake=Extract $r 'private static byte\[\] BuildRecoveryHandshake.*?\n        \}'
    $constants=([regex]::Matches($r,'private const (?:int|byte) (?:RecoveryHandshakeNonceOffset|RecoveryHandshakeSize|MsgRecoveryHandshake) = [^;]+;') | % Value) -join [char]10
    $ack=($r -split '\n' | Where-Object {$_ -match '(Array.Copy\(BitConverter.GetBytes\(.*?, 0, ack,|ReconnectWrite\(ack,) '}) -join [char]10
    if(($ack -split '\n').Count -ne 5){throw 'ACK writes'}
    if ($side -eq 'Before') {
        $parts=[regex]::Matches($g,'byte\[\] (request|receipt) = new byte\[12\];.*?(?=SendWorldPacket\(\1, manualPeer\);)','Singleline')
        if($parts.Count -ne 3){throw 'before world writes'}
        $world=@"
    class Pending { public int MissingPart(){return 17;} }
    public static byte[] World(int phase,uint next,bool hasPending=true) {
        uint gunSoulWorldHistoryApplied=next;
        if(phase==1){
            Pending pending=hasPending?new Pending():null;
            $($parts[0].Value)
            return request;
        }
        if(phase==2){
            $($parts[1].Value)
            return receipt;
        }
        {
            $($parts[2].Value)
            return receipt;
        }
    }
"@
    } else {
        $code += (Get-WorldWriterProjection) + [char]10
        $world = 'public static byte[] World(int phase,uint next,bool hasPending=true){ return GunSoulWorldRecoveryFlow.World(phase,next,hasPending); }'
    }
    $code+=@"
namespace $side {
static class WireProtocol { public const uint Magic=0xabcdef12u; public const int MaxInnerPayload=1200; }
static class GunSoulResetWire { public const byte AckMessage=42; }
class Packets {
    const uint Magic=WireProtocol.Magic;
    const byte ProtocolRevision=255;
    $helpers
    $constants
    $handshake
    struct State {
        public uint highest, highestPlayerShotId, highestPlayerMeshId;
        public int lastDropOperation;
    }
    public static byte[] Ack(int x){
        uint rescue=unchecked((uint)x);
        State history=new State{highest=~rescue};
        State peer=new State{lastDropOperation=x,highestPlayerShotId=rescue,highestPlayerMeshId=~rescue};
        byte[] ack=BuildRecoveryHandshake(2,3,rescue,x,Guid.Empty);
        $ack
        return ack;
    }
    $world
    static PlayerBurnBurstWire.Record[] records=new PlayerBurnBurstWire.Record[PlayerBurnBurstWire.MaxRecords+1];
    public static byte[] Burn(float x,int count){
        for(int i=0;i<records.Length;i++)
            records[i]=new PlayerBurnBurstWire.Record{eventId=uint.MaxValue-(uint)i,minX=x,minY=-x,minZ=i,maxX=float.MaxValue,maxY=float.MinValue,maxZ=float.Epsilon};
        return PlayerBurnBurstWire.Build(3,records,1,count,255);
    }
    public static byte[] Slow(float x,int id){
        return InstantSlowWire.Build(3,uint.MaxValue,id,65535,x,0,2,1,255);
    }
    public static byte[] Run(int path,int i){
        switch(path){
            case 0:return Burn(-1,1);
            case 1:return Ack(i);
            case 2:return Slow(1,65535);
            default:return World(i%3+1,(uint)i);
        }
    }
}
}
"@
}
$code+=@"
public static class W2Fixture {
    static void Equal(byte[] a,byte[] b){
        if(a==null && b==null)return;
        if(a==null || b==null || a.Length!=b.Length)throw new Exception("length");
        for(int i=0;i<a.Length;i++)if(a[i]!=b[i])throw new Exception("byte "+i);
    }
    static long Measure(Func<int,int,byte[]> build,int path){
        for(int i=0;i<2000;i++)build(path,i);
        GC.GetAllocatedBytesForCurrentThread();
        long start=GC.GetAllocatedBytesForCurrentThread();
        int sum=0;
        for(int i=0;i<12000;i++)sum+=build(path,i).Length;
        if(sum==0)throw new Exception();
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    public static void Check(){
        foreach(float x in new float[]{0,BitConverter.Int32BitsToSingle(int.MinValue),-1,float.MinValue,float.MaxValue,float.Epsilon,float.NaN,float.NegativeInfinity,float.PositiveInfinity}){
            Equal(BitConverter.GetBytes(x),After.PlayerBurnBurstWire.Raw(x));
            Equal(BitConverter.GetBytes(x),After.InstantSlowWire.Raw(x));
            int m=Before.PlayerBurnBurstWire.MaxRecords;
            foreach(int n in new int[]{-1,0,1,m,m+1})Equal(Before.Packets.Burn(x,n),After.Packets.Burn(x,n));
            foreach(int id in new int[]{-1,0,1,65535,65536})Equal(Before.Packets.Slow(x,id),After.Packets.Slow(x,id));
        }
        foreach(int i in new int[]{int.MinValue,-1,0,1,int.MaxValue}){
            Equal(Before.Packets.Ack(i),After.Packets.Ack(i));
            for(int p=1;p<=3;p++)Equal(Before.Packets.World(p,(uint)i),After.Packets.World(p,(uint)i));
            Equal(Before.Packets.World(1,(uint)i,false),After.Packets.World(1,(uint)i,false));
        }
        for(int p=0;p<4;p++){
            byte[] a=After.Packets.Run(p,1),b=After.Packets.Run(p,1);
            a[0]^=1;
            Equal(Before.Packets.Run(p,1),b);
            long old=Measure(Before.Packets.Run,p),now=Measure(After.Packets.Run,p);
            Console.WriteLine("path {0} 12000 calls {1} -> {2} B",p,old,now);
            if(now>=old)throw new Exception("allocation");
        }
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
[W2Fixture]::Check()
Write-Host 'PASS'

