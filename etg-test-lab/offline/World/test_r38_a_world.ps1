#requires -Version 7.0
# Offline source-level host admission and corpse simulation with counted Unity stubs.

$ErrorActionPreference='Stop'
$root=(Join-Path $PSScriptRoot '../../..')
function Plain($path) {
    for($p=Get-Item -LiteralPath $path -Force; $p;) {
        if($p.LinkType -or ($p.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Link: $path"}
        if($p.PSIsContainer){$p=$p.Parent}else{$p=$p.Directory}
    }
}
Plain $PSCommandPath
$sourceFiles = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Force)
function Unit($name) {
    $leaf = "EtgMultiplayer$name.cs"
    $found = $sourceFiles.Where({ $_.Name -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under src, found $($found.Count)" }
    $p = $found[0].FullName
    Plain $p
    $p
}
function Source($file) {
    Plain $file
    [IO.File]::ReadAllText($file).Replace([string][char]13,'')
}
function Span($s,$first,$after) {
    $a=$s.IndexOf($first,[StringComparison]::Ordinal)
    if($a -lt 0){throw "Missing: $first"}
    $b=$s.IndexOf($after,$a+$first.Length,[StringComparison]::Ordinal)
    if($b -lt 0){throw "Missing: $after"}
    $s.Substring($a,$b-$a)
}
function Member($s,$prefix) {
    $m=[regex]::Matches($s,'(?ms)^        '+[regex]::Escape($prefix)+'.*?^        \}$')
    if($m.Count -ne 1){throw "Missing or ambiguous: $prefix"}
    $m[0].Value
}
$units=@(foreach($name in 'ProjectileWire','Transport','TransportPolicy','Protocol','ReliableStream','DoorLockWire','EnemyReplicaRecoveryCore'){Unit $name})
$world=Source (Unit World)
$vfx=Source (Unit EnemyVfx)
$native=Source (Unit NativeCorpseCapture)
$keys=Source (Unit SharedKeysCore)
$fixture=Source (Join-Path $PSScriptRoot '../Networking/test_r29_c_corpses.ps1')
# Match the extracted replica's internal API without changing the mock peer behavior.
$fixture=$fixture.Replace('    class Peer {public int assignedSlot;', '    internal class Peer {public int assignedSlot;')
$code=@(
    (Span $fixture 'using System;' '    const string DeathFxDisplacerGuid').Replace(
        'public Vector3 position;', 'public static int reads; Vector3 pos; public Vector3 position {get{reads++;return pos;} set{pos=value;}}').Replace(
        'return debris as T;', 'components++;return debris as T;').Replace(
        'static int next;', 'public static int components; static int next;').Replace(
        'const int MaxPeers=', 'internal const int MaxPeers=').Replace(
        'long worldPacketsDroppedNoSession;', 'readonly EnemyReplicaRecoveryCore enemyReplicaRecovery = new EnemyReplicaRecoveryCore();')
    # Real state, port and forwarding; omit the native capture hooks above them.
    Span $native '        internal const byte MsgCorpseState =' "`n    }`n}"
    Member $world 'private bool TryGetClientWorldSender('
    Member $world 'private byte[] WrapWithScope('
    Member $world 'private byte[] WrapWorldPacket('
    Member $world 'private bool IsWorldSessionEnvelopeReady('
    Member $world 'private ushort CurrentWorldFloor('
    Member $world 'private SendResult TrySendWorldPacketToPeer('
    Member $vfx 'private sealed class EnemyVfxDyingBody'
    Member $vfx 'private AIActor EnemyVfxDyingBodyFor('
    Span $fixture '    static int checks,failures;' '    static void Delivery(){'
@'
    const byte MsgPlayerViewport=1, MsgActiveItemUse=2, MsgGoopBaselineApplied=3;
    uint currentEnvelopeBinding;
    void ViewportGateRejected(string why,string detail){}
    bool BroadcastWorldPacket(byte[] data){return true;}
    SendResult TrySendTo(byte[] packet,PeerHandle target){return SendResult.Sent;}
    static byte[] Input(byte slot,short x,int count=1){
        byte[] b=new byte[8+6*count];
        ProjectileWire.WriteUInt32(b,0,WireProtocol.Magic);
        b[4]=MsgCorpseKick; b[5]=slot; b[6]=(byte)count; b[7]=ProtocolRevision;
        if(count>0){
            ProjectileWire.WriteUInt16(b,8,7);
            ProjectileWire.WriteUInt16(b,10,(ushort)x);
        }
        if(count==3)ProjectileWire.WriteUInt16(b,14,42);
        return b;
    }
    bool Receive(int handle,uint binding,byte[] packet){
        currentEnvelopeBinding=binding;
        Peer connection;
        if(!TryGetClientWorldSender(new PeerHandle{id=handle},packet[4],out connection,packet))return false;
'@
    Span $world 'if (packet[4] == MsgCorpseKick)' 'else if (packet[4] == MsgProjectileContact)'
@'
        return true;
    }
    static void Inputs(){
        var h=Host();
        var body=h.Bind(7,0);
        var a=new Peer{assignedSlot=1,originBinding=11,lastRx=3};
        var b=new Peer{assignedSlot=2,originBinding=12,lastRx=4};
        h.peers[new PeerHandle{id=1}]=a;
        h.peers[new PeerHandle{id=2}]=b;
        byte[] kick=Input(1,30), other=Input(2,30), offer=Input(129,0,0), query=Input(129,0,3);
        foreach(byte[] input in new byte[][]{kick,Input(1,0),Input(1,0,0),offer,query}){
            Check(!h.Receive(1,10,input)&&!h.Receive(1,0,input)&&!h.Receive(2,12,input)
                &&!h.Receive(3,11,input),"binding, sender and masked slot");
        }
        Check(a.lastRx==3&&b.lastRx==4&&h.corpseDeliveries[1]==null,"no stale side effects");
        h.currentEnvelopeBinding=11;h.HandleCorpseKick(kick);
        Check(body.debris.applies==0,"no source-less admission");
        Check(h.Receive(1,11,Input(1,0,0))&&h.corpseDeliveries[1].sequenced,"legacy offer");
        h.corpseDeliveries[1].last[7]=new CorpseSample(7,Vector2.zero,false);
        Check(h.Receive(1,11,Input(1,0))&&!h.corpseDeliveries[1].last.ContainsKey(7),"legacy query");
        Check(h.Receive(1,11,offer)&&h.Receive(1,11,query)&&h.corpseDeliveries[1].echo
            &&h.corpseDeliveries[1].queries[7]==42&&body.debris.applies==0,"echo query");
        h.Receive(1,11,kick);h.Receive(2,12,other);h.Receive(1,11,Input(1,31));h.Receive(1,11,kick);
        Check(body.debris.applies==3&&h.corpseKicksDeduped==1,"per-player exact event, interleaved repeat");
        a.originBinding=15;a.lastRx=5;
        Check(!h.Receive(1,11,kick)&&a.lastRx==5,"same floor reconnect");
        h.Receive(1,15,kick);a.connectionGeneration++;h.Receive(1,15,kick);
        Check(body.debris.applies==5&&!h.corpseDeliveries[1].echo,"binding and generation reset");
        Time.unscaledTime=.5f;h.Receive(1,15,kick);
        Check(body.debris.applies==6,"window expiry");
        StaticReferenceManager.AllCorpses.Remove(body);
        h.Tick(1);
        var replacement=h.Bind(7,0);
        Check(h.Receive(1,15,kick)&&replacement.debris.applies==1,"removed body releases history");
    }
    static GameObject Add(float x,float y){
        var go=new GameObject();
        go.transform.position=new Vector3(x,y,0);
        StaticReferenceManager.AllCorpses.Add(go);
        return go;
    }
    static void Matching(){
        var h=Host();
        Add(0,0).debris.IsCorpse=false;
        var missed=Add(1,1);
        var first=Add(1,0);
        StaticReferenceManager.AllCorpses.Add(first);
        var second=Add(-.1f,0);
        h.NoteCorpseClaim(1,Vector2.zero);h.NoteCorpseClaim(2,Vector2.zero);
        h.NoteCorpseClaim(3,Vector2.zero);
        h.Tick(1);
        Check(h.corpseObjectByEntity[3]==first&&h.corpseObjectByEntity[2]==second
            &&h.corpseClaims.Count==1,"registry order, radius, negative cell, unique ownership");
        missed.transform.position=new Vector3(-1,0,0);h.Tick(1);
        Check(h.corpseObjectByEntity[1]==missed,"moving candidate reindexed");
        h.ResetCorpseState("test");
        Check(h.corpseBuckets.Count==0&&h.corpseScan.Count==0,"reset");
        h=Host();
        var far=Add(.95f,.95f);
        var near=Add(.2f,.2f);
        h.NoteCorpseClaim(1,new Vector2(.95f,.95f));h.NoteCorpseClaim(2,Vector2.zero);
        h.Tick(1);
        Check(h.corpseObjectByEntity[2]==near&&h.corpseObjectByEntity[1]==far,"unlink behind nonmatching head");
        h.NoteCorpseClaim(3,Vector2.zero);
        Add(0,0);
        h.nativeCorpseOwners[3]=new object();h.Tick(1);
        Check(!h.corpseObjectByEntity.ContainsKey(3),"native owner priority");
        h.nativeCorpseOwners.Clear();Time.unscaledTime+=9f;h.Tick(1);
        Check(h.corpseClaims.Count==0&&!h.corpseObjectByEntity.ContainsKey(3),"expiry");
    }
    const int N=6000, Bodies=48;
    static long Warm(){
        var h=Host();h.TransportReady=false;
        h.peers[new PeerHandle{id=1}]=new Peer{assignedSlot=1,originBinding=11};
        byte[] kick=Input(1,30);
        for(int i=0;i<Bodies;i++)Add(i*4-100,0);
        long start=0;
        for(int i=-256;i<N;i++){
            if(i==0){
                GameObject.components=Transform.reads=0;
                start=GC.GetAllocatedBytesForCurrentThread();
            }
            h.corpseBoundObjects.Clear();h.corpseEntityByInstance.Clear();h.corpseObjectByEntity.Clear();
            for(ushort j=0;j<Bodies;j++)h.NoteCorpseClaim(j,new Vector2(j*4-100,.5f));
            Time.unscaledTime+=.5f;
            h.TickCorpseSync(.125f);
            h.Receive(1,11,kick);h.Receive(1,11,kick);
        }
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(bytes==0,"warm allocation");
        Check(h.corpseClaimsBound==(N+256)*Bodies&&h.corpseKicksApplied==N+256&&h.corpseKicksDeduped==N+256,"work exercised");
        Check(Transform.reads==N*Bodies&&GameObject.components==N*(Bodies+1),"one component and position per candidate plus applied kick");
        return bytes;
    }
    public static int Main(){
        Check(WireProtocol.Revision==255&&WireProtocol.CompatibilityRevision==411,"protocol");
        Inputs();Matching();
        long bytes=Warm();
        Console.WriteLine("R38A checks={0} failures={1} warm={2} allocatedBytes={3} wire={4} compat={5}",
            checks,failures,N,bytes,WireProtocol.Revision,WireProtocol.CompatibilityRevision);
        return failures==0?0:1;
    }
}
}
'@
    # Admission references the shared-key size, not the rest of the economy system.
    'namespace EtgMultiplayer {'
    Span $keys '    public static class SharedKeyWire' '        public const byte Marker'
    '} }'
)
$fw=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$scratch=Join-Path $env:TEMP ('.r38a-'+[guid]::NewGuid().ToString('N'))
$oldTemp,$oldTmp=$env:TEMP,$env:TMP
$created=(New-Item -Path $scratch -ItemType Directory).CreationTimeUtc
try {
    Plain $scratch
    $env:TEMP=$env:TMP=$scratch
    $probe=Join-Path $scratch 'Probe.cs'
    $exe=Join-Path $scratch 'Probe.exe'
    $corpses=Unit Corpses
    [IO.File]::WriteAllText($probe,($code -join [Environment]::NewLine),[Text.UTF8Encoding]::new($true))
    Plain $probe
    & "$fw\csc.exe" /nologo /noconfig /target:exe /langversion:5 /optimize+ /codepage:65001 /nowarn:0649,0414,0169 /r:"$fw\System.dll" /r:"$fw\System.Core.dll" "/out:$exe" $probe $corpses @units
    if($LASTEXITCODE){throw "Framework C# 5 compile failed: $LASTEXITCODE"}
    Plain $exe
    & $exe
    if($LASTEXITCODE){throw "R38A failed: $LASTEXITCODE"}
} finally {
    $env:TEMP,$env:TMP=$oldTemp,$oldTmp
    Plain $scratch
    if((Get-Item -LiteralPath $scratch).CreationTimeUtc -ne $created){throw 'Scratch changed'}
    foreach($file in Get-ChildItem -LiteralPath $scratch -Force){
        if($file.Name -notin 'Probe.cs','Probe.exe'){throw "Unexpected artifact: $file"}
        Plain $file.FullName
        [IO.File]::Delete($file.FullName)
    }
    [IO.Directory]::Delete($scratch,$false)
}
