#requires -Version 7.0
# Offline C# 5. Project the production mesh paths, owner lease and codec; no game binaries.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$src = Join-Path $root 'src'
function CheckPath($path) {
    $item = Get-Item -LiteralPath $path -Force
    if ($item.LinkType -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Linked path: $path" }
}
function ReadText($path) {
    CheckPath $path
    [IO.File]::ReadAllText($path).Replace([string][char]13,'')
}
function Slice([string]$text, $from, $until) {
    $a = $text.IndexOf($from, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing start: $from" }
    $b = $text.IndexOf($until, $a+$from.Length, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing end: $until" }
    $text.Substring($a, $b-$a)
}
for ($p = Get-Item -LiteralPath $PSScriptRoot; $null -ne $p; $p = $p.Parent) { CheckPath $p.FullName }
CheckPath $src
$proto = ReadText (Join-Path $src 'EtgMultiplayerProtocol.cs')
if ($proto -notmatch 'public const byte Revision\s*=\s*255;' -or
    $proto -notmatch 'public const int CompatibilityRevision\s*=\s*402;') { throw 'Expected 255/402' }
$packet = Join-Path $src 'EtgMultiplayerPacketSlice.cs'
$codec = Join-Path $src 'EtgMultiplayerCompatBeamRelay.cs'
CheckPath $packet
CheckPath $codec
$m = ReadText (Join-Path $src 'EtgMultiplayerPlayerMeshes.cs')
$lease = ReadText (Join-Path $src 'EtgMultiplayerPlayerShotLease.cs')
$shots = ReadText (Join-Path $src 'EtgMultiplayerPlayerShots.cs')
$f = ReadText (Join-Path $PSScriptRoot 'CompatBeamRelayTests.cs')
# Unity Vector3 equality is approximate. A packet header is not.
$unity = (Slice $f 'using System;' 'namespace EtgMultiplayer').Replace(
    'return a.x == b.x && a.y == b.y && a.z == b.z;', 'return (a-b).sqrMagnitude < 1e-10f;')
$unity = $unity.Replace('public void MarkDynamic()', @'
    public void GetVertices(List<Vector3> v) { v.Clear(); v.AddRange(vertices); }
    public void GetUVs(int channel, List<Vector2> v) { v.Clear(); v.AddRange(uv); }
    public void GetColors(List<Color32> c) { c.Clear(); c.AddRange(colors32); }
    public void MarkDynamic()
'@)
$paths = @(
    Slice $m 'private const byte MsgPlayerMesh' 'private static void EnsureMeshShaderProps'
    Slice $m 'private byte[] RentPacketBuffer' 'private void InstallPlayerMeshHooks'
    Slice $m 'private static tk2dBaseSprite ResolveBeamMainSprite' 'public static void LocalBeamStarted'
    Slice $m '[System.Runtime.InteropServices.StructLayout' 'private tk2dTiledSprite ResolveDefaultChainLightningVfxSprite'
    Slice $m 'private tk2dBaseSprite ResolvePlayerMeshSprite' 'private int ResolveLocalBeamGunId('
    Slice $m 'private static readonly FieldInfo StraightReflection' 'private static bool SpriteDefMatchesFrameUv'
    Slice $m 'private void OnGenericBeamDirty' 'private void ApplyPlayerMeshVisual'
    Slice $m 'private void RelayPlayerMeshPacket' ([char]10 + "    }" + [char]10 + "}")
    Slice $lease 'private sealed class PlayerShotOwnerLease' 'private static bool IsCompletePlayerShotPacket'
    Slice $lease 'private Peer PlayerShotPeer' 'private bool TryPlayerShotOwner(byte[]'
    Slice $lease 'private bool TryPlayerShotOwner(int slot' 'private void ForceRetirePlayerShotSlot'
    Slice $shots 'private static ulong PlayerShotKey' 'private static bool TryGunShotModule'
    Slice $f 'private sealed class NetworkProjectile' 'private sealed class PlayerShotOwnerLease'
    Slice $f 'private static byte[] MakeRawGenericBeamPacket' 'private static int totalChecks'
) -join [Environment]::NewLine
$fixture = @'
namespace EtgMultiplayer {
using Stopwatch = System.Diagnostics.Stopwatch;
class CompatPickupWireMap {
    public int ToWirePickupId(int id, bool gun) { return id; }
    public int FromWirePickupId(int id, bool gun) { return -1; }
    public object ShadowGun(int id) { return null; }
}
class EtgMultiplayerPlugin {
    /*PATHS*/
    const uint Magic=0x4D475445;
    const byte ProtocolRevision=255;
    const int MaxPeers=3, WarmCount=8192;
    bool IsClient, perfP2Patched, ClientRecoveryBlocked, sessionStarted=true;
    byte mySlot=1;
    int myFloor=1, hostFloorCounter=1, relayed, uploads, logs;
    uint sessionEpoch=1, currentEnvelopeBinding=17;
    Guid wireSessionId=Guid.NewGuid();
    long PerfP2MeshForgets, worldPacketsDroppedNoSession, teammateShotsEnded;
    CompatPickupWireMap pickupWireMap;
    readonly List<int> firedShotSources=new List<int>();
    class Peer {
        public PeerHandle handle;
        public int assignedSlot;
        public uint originBinding, highestPlayerMeshId;
        public bool recoveryRequired, transportRecoveryPending;
    }
    enum PeerHandle { Source, Recipient }
    PeerHandle manualPeer;
    readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    Peer FindPeerBySlot(int slot) {
        foreach (Peer p in peers.Values) if (p.assignedSlot==slot) return p;
        return null;
    }
    class PlayerShot { public PlayerShotOwnerLease ownerLease; }
    struct Offset { public void Reset() {} }
    Offset[] playerShotSourceOffset=new Offset[4];
    float[] lastCasingTime=new float[4];
    Vector2[] lastCasingPosition=new Vector2[4];
    Dictionary<ulong,PlayerShot> teammateShots=new Dictionary<ulong,PlayerShot>();
    void ClearEndedTeammateShotsForSlot(int slot) {}
    void DestroyPlayerShotVisual(PlayerShot p) {}
    bool CanCreateEnemyDummies() { return true; }
    bool LocalVitalsReady() { return false; }
    static bool IsFinite(float v) { return CompatBeamMeshCodec.IsFinite(v); }
    float SampleArrivalTime() { return Time.unscaledTime; }
    bool ShadowDrawsPlayerShot(PlayerController pc,Projectile p) { return false; }
    bool IsShadowProjectile(Projectile p) { return false; }
    void PerfP2ForgetTrailSprites(Projectile p) {}
    readonly NetworkProjectile desc=new NetworkProjectile { kind=1, template=7 };
    readonly Projectile prefab=new Projectile();
    NetworkProjectile DescribePlayerShot(Projectile p) { return desc; }
    Projectile ResolvePlayerShotPrefab(NetworkProjectile p) { return prefab; }
    Projectile ResolveProjectilePrefab(NetworkProjectile p,object owner) { return prefab; }
    void LogBoth(string s) { logs++; }
    tk2dTiledSprite ResolveDefaultChainLightningVfxSprite() { return null; }
    int ResolveLocalBeamGunIdTracked(Projectile p,tk2dBaseSprite s,TrackedLocalBeam b) { return -1; }
    void ApplyLocalMeshTopologyLod(LocalPlayerMesh m,int count) { throw new Exception("unexpected local send"); }
    void ApplyPlayerMeshVisual(RemotePlayerMesh mesh) { uploads++; }
    class RemoteDispersalParticleEmitter {
        public void Tick(EtgMultiplayerPlugin p,List<KeyValuePair<ulong,RemotePlayerMesh>> meshes,CompatBeamMeshReceiver r) {}
        public void TryEmitDestructionBurst(EtgMultiplayerPlugin p,Projectile prefab,Vector3 origin,Vector3[] v,int n,float age) {}
        public void TryEmitGenericDestructionBurst(EtgMultiplayerPlugin p,CompatBeamMeshFrame f,float age) {}
        public void Clear() {}
    }
    class UnityGenericBeamRenderSink : ICompatBeamRenderSink {
        public UnityGenericBeamRenderSink(EtgMultiplayerPlugin p) {}
        public object Apply(object handle,CompatBeamMeshFrame f) { return this; }
        public void Destroy(object handle) {}
    }
    class WireProtocol { public const int EnvelopeSize=36; public const byte ScopeFloor=2; }
    class EnvelopeCodec {
        public static uint binding;
        public static byte[] RentForSend(byte[] b,int n,byte scope,ushort floor,uint epoch,Guid session,uint origin) {
            binding=origin; return b;
        }
        public static void ReturnAfterSend(byte[] b) {}
    }
    struct TransportSendPolicy {}
    interface IReadySendBatch {}
    object activeTransport;
    struct SteamSocketSend { public PeerHandle Peer; public TransportSendPolicy Policy; public byte[] Buffer; public int Count; }
    int? RejectSendTo(byte[] b,PeerHandle to,out TransportSendPolicy policy) { throw new Exception(); }
    bool TryWrapWorldPacketInto(byte[] p,byte[] b) { throw new Exception(); }
    void SubmitReadySends(IReadySendBatch b,SteamSocketSend[] sends,int n,bool retry) { throw new Exception(); }
    void SendWorldPacket(byte[] b,PeerHandle to) { throw new Exception(); }
    int CountAssigned() { return 2; }
    void SendTo(byte[] b,PeerHandle to) {
        if (to!=PeerHandle.Recipient || b[5]!=2 || EnvelopeCodec.binding!=currentEnvelopeBinding)
            throw new Exception("relay was not canonical");
        relayed++;
    }
    EtgMultiplayerPlugin() {
        peers[PeerHandle.Source]=new Peer { assignedSlot=2, originBinding=17, handle=PeerHandle.Source };
        peers[PeerHandle.Recipient]=new Peer { assignedSlot=3, originBinding=18, handle=PeerHandle.Recipient };
        Time.unscaledTime=0;
    }
    static int checks, failures;
    static Func<long> bytes;
    static void Check(bool ok,string name) {
        checks++;
        if (!ok) { failures++; Console.Error.WriteLine("FAIL "+name); }
    }
    static void Warm(string name,Action step) {
        for(int i=0;i<32;i++) step();
        long before=bytes();
        for(int i=0;i<WarmCount;i++) step();
        long delta=bytes()-before;
        Console.WriteLine(name+" iterations="+WarmCount+" allocatedBytes="+delta);
        Check(delta==0,name+" allocation");
    }
    void Discovery() {
        PlayerController pc=GameManager.Instance.PrimaryPlayer=new PlayerController();
        Projectile live=new Projectile { Owner=pc };
        tk2dBaseSprite miss=new tk2dBaseSprite { Collection=new tk2dSpriteCollectionData() };
        tk2dBaseSprite mapped=new tk2dBaseSprite { Collection=new tk2dSpriteCollectionData() };
        tk2dBaseSprite source=new tk2dBaseSprite { Collection=mapped.Collection };
        prefab.SetChildSprites(prefab.sprite,source);
        live.SetChildSprites(live.sprite,miss,mapped,new tk2dBaseSprite());
        StaticReferenceManager.AllProjectiles.Add(live);
        DiscoverLocalPlayerMeshes();
        Check(localPlayerMeshes.Count==3 && localPlayerMeshes[mapped.filter].frame.part==2
            && !localPlayerMeshes.ContainsKey(miss.filter),"unresolved part hid later siblings on first pass");
        Warm("discover-with-miss",DiscoverLocalPlayerMeshes);
        Check(logs==1 && localPlayerMeshes.Count==3 && nextPlayerMeshId==3,"repeated miss or ID churn");
        prefab.SetChildSprites(prefab.sprite,source,new tk2dBaseSprite { Collection=miss.Collection });
        DiscoverLocalPlayerMeshes();
        Check(localPlayerMeshes.Count==4 && localPlayerMeshes[miss.filter].frame.part==3,"late prefab repair");
        StaticReferenceManager.AllProjectiles.Clear();
    }
    static byte[] Fragment(byte kind,uint id,uint seq,int start) {
        byte[] b=MakeRawGenericBeamPacket(1,id,seq,65535,76,start,start==0 ? 72 : 4,0x0E24,
            Vector3.zero,0f,new Color32(),0,0,1,0,0,0f,0f,1,1,1,1,1,new Color32());
        b[20]=kind;
        if(kind<3) WriteMeshShort(b,16,7);
        return b;
    }
    void Relay(byte[] b) {
        RelayPlayerMeshPacket(b,PeerHandle.Source,b[4]==MsgPlayerMeshEnds);
        if (b[5]!=1) throw new Exception("changed source slot");
    }
    void Conflicts() {
        ulong key=PlayerShotKey(2,12);
        byte[] h=Fragment(1,12,1,0),t=Fragment(1,12,1,72);
        Relay(h); Relay(h);
        Check(relayed==1 && pendingPlayerMeshBytes==76*24,"exact duplicate changed lease");
        WriteMeshSingle(t,32,0.000001f);
        Relay(t);
        WriteMeshSingle(t,32,0f);
        Relay(t); Relay(h);
        Check(relayed==1 && pendingPlayerMeshBytes==0 && !teammateMeshes.ContainsKey(key),"mixed header or reopened sequence");
        Relay(Fragment(1,12,2,72)); Relay(Fragment(1,12,2,0));
        Check(teammateMeshes[key].frame.shot.sequence==2 && playerMeshFramesReceived==1,"fresh out-of-order completion");

        byte[] old=Fragment(2,14,uint.MaxValue,0),fresh=Fragment(2,14,1,0);
        Relay(old); Relay(fresh);
        int before=relayed;
        fresh[64]++; Relay(fresh);
        old[64]++; Relay(old);
        Relay(Fragment(2,14,1,72)); Relay(Fragment(2,14,1,0));
        Check(before==relayed && rejectedMeshSequences[PlayerShotKey(2,14)]==1 && pendingPlayerMeshBytes==0
            && supersededPlayerMeshBytes==0,"older conflict lowered rejection across wrap");
        Relay(Fragment(2,14,2,0)); Relay(Fragment(2,14,3,0));
        Relay(Fragment(2,14,2,72)); Relay(Fragment(2,14,3,72));
        Check(teammateMeshes[PlayerShotKey(2,14)].frame.shot.sequence==3 && supersededMeshCompletions==1,
            "legitimate superseded completion");
    }
    void Rebind() {
        Peer source=peers[PeerHandle.Source];
        source.recoveryRequired=true;
        Relay(MakeEndsPacket(1,41));
        Check(relayed==0 && endedPlayerMeshes.Count==0,"blocked peer set tombstone");
        source.recoveryRequired=false;
        Relay(MakeEndsPacket(1,41)); Relay(Fragment(3,41,1,0));
        Relay(Fragment(3,42,1,0)); Relay(Fragment(3,42,1,72));
        Relay(Fragment(1,43,1,0)); Relay(Fragment(1,43,2,0));
        byte[] conflict=Fragment(1,44,1,0);
        Relay(conflict); conflict[64]++; Relay(conflict);
        Check(relayed==6 && source.highestPlayerMeshId==44 && genericBeamReceiver.ActiveCount==1,
            "host forwarding or end-before-start");
        source.originBinding=23;
        Relay(Fragment(1,45,1,0));
        Check(relayed==6 && source.highestPlayerMeshId==44,"old binding was relayed");
        currentEnvelopeBinding=23;
        Relay(Fragment(1,41,1,72)); Relay(Fragment(1,41,1,0));
        Check(relayed==8 && genericBeamReceiver.ActiveCount==0 && endedPlayerMeshes.Count==0
            && rejectedMeshSequences.Count==0 && pendingPlayerMeshBytes==0 && supersededPlayerMeshBytes==0
            && teammateMeshes.ContainsKey(PlayerShotKey(2,41)),"origin rebind left stale IDs");
        hostFloorCounter++;
        TickPlayerMeshes(.12f);
        Check(teammateMeshes.Count==0 && playerShotOwners.Count==0 && uploads==0,"stale upload on floor change");
        Relay(Fragment(1,41,1,0)); Relay(MakeEndsPacket(1,42));
        pendingPlayerMeshEnds[44]=1;
        ClearPlayerMeshState();
        Check(pendingPlayerMeshBytes==0 && endedPlayerMeshes.Count==0 && pendingPlayerMeshEnds.Count==0
            && dirtyRemoteMeshQueue.Count==0 && playerMeshTimer==0,"floor reset");
    }
    void RelayStress() {
        byte[] h=Fragment(1,10,1,0),t=Fragment(1,10,1,72);
        uint seq=0;
        Warm("host-relay",delegate {
            WriteMeshUInt32(h,12,++seq); WriteMeshUInt32(t,12,seq);
            Relay(t); Relay(t); Relay(h); Relay(h);
            TickPlayerMeshes(.02f);
        });
        Check(relayed==seq*2 && playerMeshFramesReceived==seq && uploads==seq && pendingPlayerMeshBytes==0,
            "warm duplicate/out-of-order relay counts");
    }
    int[] seen;
    int packets,issued;
    void BroadcastWorldPacket(byte[] b) {
        packets++;
        if(b[4]!=MsgPlayerMeshEnds || b[7]!=255 || b[5]!=0 || b.Length!=8+4*b[6] || b[6]>240 || b[6]==0)
            throw new Exception("end packet shape");
        for(int i=0;i<b[6];i++) {
            uint id=BitConverter.ToUInt32(b,8+i*4);
            if(id==0 || id>issued || seen[id]==packets || !pendingPlayerMeshEnds.ContainsKey(id)
                || Time.unscaledTime>pendingPlayerMeshEnds[id]) throw new Exception("expired/duplicate end");
            seen[id]=packets;
        }
    }
    void EndBursts() {
        seen=new int[1+64*(WarmCount+32)];
        Warm("end-bursts",delegate {
            Time.unscaledTime+=.125f;
            for(int i=0;i<64;i++) pendingPlayerMeshEnds[(uint)++issued]=Time.unscaledTime+1f;
            TickPlayerMeshes(.125f);
        });
        int missed=0;
        for(int i=1;i<=issued-9*64;i++) if(seen[i]==0) missed++;
        Console.WriteLine("expired-unsent="+missed);
        Check(missed==0 && packets==WarmCount+32,"starved end IDs");
        Time.unscaledTime+=1.01f;
        TickPlayerMeshes(1.01f);
        Check(packets==WarmCount+32 && pendingPlayerMeshEnds.Count==0,"end expiry");
        ClearPlayerMeshState();
        pendingPlayerMeshEnds[7]=Time.unscaledTime+1f;
        TickPlayerMeshes(.1f);
        Check(seen[7]==packets,"first end after reset");
    }
    void Pool() {
        // Fill with many distinct end counts first, then exercise every legal chunk size.
        for(int n=1;n<=240;n++) ReturnPacketBuffer(RentPacketBuffer(8+4*n));
        int i=0;
        Action mix=delegate {
            int a=8+4*(1+i%240), b=i%19==0 ? 80 : 64+56*(i%19);
            byte[] end=RentPacketBuffer(a), chunk=RentPacketBuffer(b);
            if(end==chunk || end.Length!=a || chunk.Length!=b) throw new Exception("buffer alias/shape");
            ReturnPacketBuffer(end); ReturnPacketBuffer(chunk);
            i++;
        };
        for(int n=0;n<240*19;n++) mix();
        Warm("mixed-packet-sizes",mix);
        Check(meshPacketBufferPool.Count<=259,"unbounded packet buckets");
    }
    static int Main() {
        try {
            var count=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
            if(count==null) throw new Exception("Allocation counter required");
            bytes=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),count);
            bytes();
            new EtgMultiplayerPlugin().Discovery();
            new EtgMultiplayerPlugin().Conflicts();
            new EtgMultiplayerPlugin().Rebind();
            new EtgMultiplayerPlugin().RelayStress();
            new EtgMultiplayerPlugin().EndBursts();
            new EtgMultiplayerPlugin().Pool();
            Console.WriteLine("R27B checks="+checks+" failures="+failures+" wire=255 compat=402 nativeUnityExecution=false");
            return failures==0 ? 0 : 1;
        } catch(Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
}
'@
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $PSScriptRoot ('mesh-r27b-' + [guid]::NewGuid().ToString('N'))
$source = Join-Path $out 'R27B.cs'
$exe = Join-Path $out 'R27B.exe'
$oldTemp,$oldTmp = $env:TEMP,$env:TMP
$null = New-Item -ItemType Directory -Path $out
try {
    CheckPath $out
    $env:TEMP = $env:TMP = $out
    [IO.File]::WriteAllText($source, $unity+$fixture.Replace('/*PATHS*/',$paths))
    & $csc /nologo /noconfig /langversion:5 /optimize+ /nowarn:0649,0169,0414 /r:System.dll /r:System.Core.dll "/out:$exe" $source $packet $codec
    if ($LASTEXITCODE -ne 0) { throw 'R27B compilation failed' }
    CheckPath $exe
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'R27B regression failed' }
} finally {
    $env:TEMP,$env:TMP = $oldTemp,$oldTmp
    CheckPath $out
    foreach ($file in $source,$exe) {
        if (Test-Path -LiteralPath $file) { CheckPath $file; [IO.File]::Delete($file) }
    }
    [IO.Directory]::Delete($out,$false)
}
