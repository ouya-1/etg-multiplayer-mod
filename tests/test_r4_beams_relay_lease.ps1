#requires -Version 7.0
# Offline C# 5 projection. Run the actual relay, registry, send loops and both expiry sweeps.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$src = Join-Path $root 'src'
function CheckPath($path) {
    $item = Get-Item -Force -LiteralPath $path
    if ($item.LinkType -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Unexpected link: $path" }
}
function ReadSource($path) { CheckPath $path; [IO.File]::ReadAllText($path) }
function Slice($s, $from, $until) {
    $a = $s.IndexOf($from, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing start: $from" }
    $b = $s.IndexOf($until, $a + $from.Length, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing end: $until" }
    $s.Substring($a, $b-$a)
}
foreach ($p in $root,$PSScriptRoot,$src) { CheckPath $p }
$relay = Join-Path $src 'EtgMultiplayerCompatBeamRelay.cs'
$packet = Join-Path $src 'EtgMultiplayerPacketSlice.cs'
CheckPath $relay
CheckPath $packet
$proto = ReadSource (Join-Path $src 'EtgMultiplayerProtocol.cs')
if ($proto -notmatch 'public const byte Revision\s*=\s*255;' -or
    $proto -notmatch 'public const int CompatibilityRevision\s*=\s*402;') { throw 'Expected wire 255 / compat 402' }
$m = ReadSource (Join-Path $src 'EtgMultiplayerPlayerMeshes.cs')
$shots = ReadSource (Join-Path $src 'EtgMultiplayerPlayerShots.cs')
$f = ReadSource (Join-Path $PSScriptRoot 'CompatBeamRelayTests.cs')
$r2 = ReadSource (Join-Path $PSScriptRoot 'test_r2_beams_mh_sync_stress.ps1')
# Reuse the fixture's Unity objects, adding the nonallocating mesh reads used by the sender.
$unity = Slice $f 'using System;' 'namespace EtgMultiplayer'
$unity = $unity.Replace('public void MarkDynamic()', @'
    public void GetVertices(List<Vector3> v) { v.Clear(); foreach(Vector3 p in vertices) v.Add(p); }
    public void GetUVs(int channel, List<Vector2> v) { v.Clear(); foreach(Vector2 p in uv) v.Add(p); }
    public void GetColors(List<Color32> c) { c.Clear(); foreach(Color32 p in colors32) c.Add(p); }
    public void MarkDynamic()
'@)
$paths = @(
    Slice $m 'private const byte MsgPlayerMesh' 'private static void EnsureMeshShaderProps'
    Slice $m 'private byte[] RentPacketBuffer' 'private void InstallPlayerMeshHooks'
    Slice $m 'private static tk2dBaseSprite ResolveBeamMainSprite' 'public static void LocalBeamStarted'
    Slice $m '[System.Runtime.InteropServices.StructLayout' 'private tk2dTiledSprite ResolveDefaultChainLightningVfxSprite'
    Slice $m 'private tk2dBaseSprite ResolvePlayerMeshSprite' 'private void DiscoverLocalPlayerMeshes()'
    Slice $m 'private void CaptureLocalPlayerMeshInternal' 'private int ResolveLocalBeamGunId('
    Slice $m 'private static readonly FieldInfo StraightReflection' 'private static bool SpriteDefMatchesFrameUv'
    Slice $m 'private void OnGenericBeamDirty' 'private void ApplyPlayerMeshVisual'
    Slice $m 'private void RelayPlayerMeshPacket' 'private void ForgetReusedPlayerMeshes'
    Slice $m 'private bool HandlePlayerMeshEnds' 'private void ClearPlayerMeshState()'
    Slice $shots 'private static ulong PlayerShotKey' 'private static tk2dBaseSprite PlayerShotSprite'
    Slice $f 'private sealed class NetworkProjectile' 'private bool GhostWantsShip()'
    Slice $f 'private static byte[] MakeRawGenericBeamPacket' 'private static int totalChecks'
    Slice $r2 'private static void Require(' 'private void SendWorldPacket('
    Slice $r2 'private struct TransportSendPolicy' 'private int batches;'
) -join [Environment]::NewLine
$body = @'
namespace EtgMultiplayer {
class CompatPickupWireMap {
    public int ToWirePickupId(int id, bool gun) { return id; }
    public int FromWirePickupId(int id, bool gun) { return -1; }
    public object ShadowGun(int id) { return null; }
}
class EtgMultiplayerPlugin {
    const int MaxPeers=3;
    const uint Magic=0x4554474D;
    const byte ProtocolRevision=255;
    const ushort QuadPattern=0x0E24;
    bool IsClient, perfP2Patched, sessionStarted=true, acceptOwner=true;
    byte mySlot=1;
    int myFloor=1, hostFloorCounter=1, ownerChecks;
    uint currentEnvelopeBinding=1;
    long PerfP2MeshForgets;
    CompatPickupWireMap pickupWireMap;
    readonly Dictionary<int,PlayerShotOwnerLease> playerShotOwners=new Dictionary<int,PlayerShotOwnerLease>();
    readonly PlayerShotOwnerLease owner=new PlayerShotOwnerLease();
    bool TryPlayerShotOwner(int slot,int floor,uint binding,out PlayerShotOwnerLease lease) {
        ownerChecks++;
        lease=acceptOwner ? owner : null;
        return acceptOwner;
    }
    bool PlayerShotOwnerCurrent(PlayerShotOwnerLease lease) { return true; }
    void RetirePlayerShotOwner(int slot,PlayerShotOwnerLease lease) { throw new Exception(); }
    bool CanCreateEnemyDummies() { return true; }
    bool LocalVitalsReady() { return IsClient; }
    static bool IsFinite(float v) { return CompatBeamMeshCodec.IsFinite(v); }
    float SampleArrivalTime() { return Time.unscaledTime; }
    // Deterministic timing isolates frame and byte limits from machine speed/JIT.
    class Stopwatch {
        public TimeSpan Elapsed { get { return TimeSpan.Zero; } }
        public void Reset() {} public void Start() {} public void Stop() {}
    }
    class WireProtocol { public const int EnvelopeSize=36; public const byte ScopeFloor=1; }
    class EnvelopeCodec {
        public static byte[] RentForSend(byte[] b,int n,byte scope,ushort floor,uint epoch,Guid session,uint binding) { return b; }
        public static void ReturnAfterSend(byte[] b) {}
    }
    bool TryWrapWorldPacketInto(byte[] p,byte[] b) { throw new Exception("unexpected batch"); }
    void SubmitReadySends(IReadySendBatch b,SteamSocketSend[] sends,int n,bool retry) { throw new Exception(); }
    void BroadcastWorldPacket(byte[] p) { throw new Exception("unexpected broadcast"); }
    class RemoteDispersalParticleEmitter {
        public void Tick(EtgMultiplayerPlugin p,List<KeyValuePair<ulong,RemotePlayerMesh>> meshes,CompatBeamMeshReceiver r) {}
        public void TryEmitDestructionBurst(EtgMultiplayerPlugin p,Projectile prefab,Vector3 origin,Vector3[] v,int n,float age) {}
        public void TryEmitGenericDestructionBurst(EtgMultiplayerPlugin p,CompatBeamMeshFrame f,float age) {}
    }
    class UnityGenericBeamRenderSink : ICompatBeamRenderSink {
        public UnityGenericBeamRenderSink(EtgMultiplayerPlugin p) {}
        public object Apply(object handle,CompatBeamMeshFrame f) { return this; }
        public void Destroy(object handle) {}
    }
    void ApplyPlayerMeshVisual(RemotePlayerMesh mesh) {}
    void DiscoverLocalPlayerMeshes() { DiscoverLocalPlayerMeshesFromRegistry(false); }
    bool ShadowDrawsPlayerShot(PlayerController pc,Projectile p) { return false; }
    bool IsShadowProjectile(Projectile p) { return false; }
    tk2dTiledSprite ResolveDefaultChainLightningVfxSprite() { return null; }
    int ResolveLocalBeamGunIdTracked(Projectile p,tk2dBaseSprite s,TrackedLocalBeam b) { return -1; }
    static tk2dBaseSprite PlayerShotSprite(Projectile p) { return p.sprite; }
    NetworkProjectile DescribePlayerShot(Projectile p) { return null; }
    readonly Projectile prefab=new Projectile { beam=new BeamController() };
    Projectile ResolvePlayerShotPrefab(NetworkProjectile p) { return prefab; }
    Projectile ResolveProjectilePrefab(NetworkProjectile p,object owner) { return prefab; }
    void LogBoth(string s) {}
    void ApplyLocalMeshTopologyLod(LocalPlayerMesh m,int count) { Require(m.frame.vertexCount==4,"not a quad"); }
    /*PATHS*/

    static byte[] Fragment(byte kind,uint id,uint seq,int start) {
        byte[] b=MakeRawGenericBeamPacket(1,id,seq,65535,76,start,start==0 ? 72 : 4,QuadPattern,
            Vector3.zero,0f,new Color32(),0,0,1,0,0,0f,0f,1,1,1,1,1,new Color32());
        b[20]=kind;
        if(kind<3) WriteMeshShort(b,16,7);
        return b;
    }
    void Relay(byte[] p,bool expectForward) {
        int before=forwarded;
        RelayPlayerMeshPacket(p,PeerHandle.Source,p[4]==MsgPlayerMeshEnds);
        Require(forwarded==before+(expectForward ? 1 : 0),"relay decision for packet "+p[4]+" id="+BitConverter.ToUInt32(p,8));
    }
    void CheckRelay() {
        peers[PeerHandle.Source]=new Peer { assignedSlot=2, handle=PeerHandle.Source };
        peers[PeerHandle.Recipient]=new Peer { assignedSlot=3, handle=PeerHandle.Recipient };
        byte[] early=MakeEndsPacket(1,90);
        acceptOwner=false;
        Relay(early,false);
        Require(endedPlayerMeshes.Count==0,"invalid owner set tombstone");
        acceptOwner=true;
        Relay(early,true);
        int checks=ownerChecks;
        Relay(Fragment(3,90,1,0),false);
        Relay(Fragment(3,90,1,72),false);
        Require(ownerChecks==checks+2 && genericBeamReceiver==null && playerMeshFramesReceived==0,"early end resurrected");
        RetirePlayerMeshes(2);
        Relay(Fragment(3,90,2,0),true);
        Relay(Fragment(3,90,2,72),true);
        Require(genericBeamReceiver.ActiveCount==1,"slot reuse blocked");
        Console.WriteLine("PASS owner-validated end before first generic frame; no birth or relay, slot reuse succeeds");
        for(byte kind=1;kind<=2;kind++) {
            uint id=(uint)(100+kind);
            byte[] h=Fragment(kind,id,2,0), t=Fragment(kind,id,2,72);
            Relay(t,true); Relay(t,false); Relay(Fragment(kind,id,1,0),false);
            Relay(h,true); Relay(t,false); Relay(h,false);
            Require(teammateMeshes.Count==1,"lost template commit");
            byte[] conflict=Fragment(kind,id,3,0);
            Relay(conflict,true); conflict[64]++;
            Relay(conflict,false); Relay(Fragment(kind,id,3,72),false);
            Relay(Fragment(kind,id,4,0),true); Relay(Fragment(kind,id,5,0),true);
            Relay(Fragment(kind,id,4,72),true); Relay(Fragment(kind,id,5,72),true);
            Relay(MakeEndsPacket(1,id),true);
            Relay(Fragment(kind,id,6,0),false);
            Require(teammateMeshes.Count==0 && pendingPlayerMeshBytes==0 && supersededPlayerMeshBytes==0,"template leak");
        }
        Console.WriteLine("PASS kinds 1/2: relay new partials and completions only; duplicates, stale, conflicts and ended IDs dropped");
    }

    EtgMultiplayerPlugin receiver;
    readonly int[] previous=new int[64];
    int tick, longest;
    void SendWorldPacket(byte[] b,PeerHandle to) {
        uint id=BitConverter.ToUInt32(b,8);
        Require(id>0 && id<=63 && b[4]==MsgPlayerMesh,"unstable ID or spurious end");
        if(previous[id]!=0) longest=Math.Max(longest,tick-previous[id]);
        previous[id]=tick;
        PlayerShotOwnerLease lease;
        Require(receiver.HandlePlayerMesh(b,out lease) && lease!=null,"lost fresh frame");
    }
    void Step() {
        tick++;
        Time.unscaledTime=tick*0.12f;
        // Expire BEFORE delivery: a same-tick recreation must not hide a dropped visual.
        receiver.TickPlayerMeshes(0.12f);
        if(tick>10) Require(receiver.teammateMeshes.Count==42 && receiver.genericBeamReceiver.ActiveCount==21,"active expiry");
        foreach(LocalPlayerMesh l in localPlayerMeshes.Values)
            l.sprite.gameObject.transform.position=new Vector3(tick,0f,0f);
        TickPlayerMeshes(0.12f);
        Require(localPlayerMeshes.Count==63 && meshTickBytes<=MeshSendBytesPerTick,"admission or byte budget");
        foreach(LocalPlayerMesh l in localPlayerMeshes.Values)
            if(!l.isSubSprite) Require(previous[l.frame.shot.id]==tick,"body starved");
    }
    void CheckLease() {
        IsClient=true;
        receiver=new EtgMultiplayerPlugin();
        PlayerController user=GameManager.Instance.PrimaryPlayer=new PlayerController();
        for(byte k=1;k<=3;k++) {
            Projectile p=new Projectile { Owner=user, sprite=null };
            // Exercise ordinary generic meshes, not the separate straight-body compression path.
            p.beam=new BasicBeamController { Owner=user, projectile=p, boneType=BasicBeamController.BeamBoneType.Curved };
            tk2dBaseSprite[] parts=new tk2dBaseSprite[21];
            for(int i=0;i<parts.Length;i++) {
                parts[i]=new tk2dTiledSprite();
                parts[i].renderer.sharedMaterial=parts[i].Collection.spriteDefinitions[0].material;
            }
            p.SetChildSprites(parts);
            RegisterLocalBeamImmediate(p.beam,false);
            TrackedLocalBeam beam=localBeamRegistry[p.beam];
            beam.bodySprite=parts[0];
            beam.resolvedOnce=true;
            beam.cachedDesc=k<3 ? new NetworkProjectile { kind=k, template=7 } : null;
        }
        for(int i=0;i<64;i++) Step();
        var method=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
        Func<long> bytes=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),method);
        bytes();
        long before=bytes();
        for(int i=0;i<512;i++) Step();
        long delta=bytes()-before;
        Require(delta==0,"warm allocation: "+delta);
        Require(longest*0.12f<Math.Min(PersistentBeamMeshStaleSeconds,CompatBeamMeshWire.ActiveStaleSeconds),"refresh too late");
        Time.unscaledTime+=1.36f;
        receiver.TickPlayerMeshes(1.36f);
        Require(receiver.teammateMeshes.Count==0 && receiver.genericBeamReceiver.ActiveCount==0,"lost ends never expire");
        Console.WriteLine("PASS 3 bodies x 20 changing children: 63 live; max gap "+(longest*120)+" ms; 512 warm ticks: "+delta+" B; lost ends expire");
    }
    static int Main() {
        try {
            new EtgMultiplayerPlugin().CheckRelay();
            new EtgMultiplayerPlugin().CheckLease();
            return 0;
        } catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
}
'@
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $PSScriptRoot ('beam-r4-' + [guid]::NewGuid().ToString('N'))
$source = Join-Path $out 'BeamR4.cs'
$exe = Join-Path $out 'BeamR4.exe'
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
$null = New-Item -ItemType Directory -Path $out
try {
    CheckPath $out
    $env:TEMP = $env:TMP = $out
    [IO.File]::WriteAllText($source, $unity + $body.Replace('/*PATHS*/',$paths))
    & $csc /nologo /noconfig /langversion:5 /optimize+ /nowarn:0649,0169,0414 /define:R2_STRESS /r:System.dll /r:System.Core.dll "/out:$exe" $source $packet $relay
    if ($LASTEXITCODE -ne 0) { throw 'R4 compilation failed' }
    CheckPath $exe
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'R4 regression failed' }
} finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
    CheckPath $out
    foreach ($file in $source,$exe) {
        if (Test-Path -LiteralPath $file) { CheckPath $file; [IO.File]::Delete($file) }
    }
    [IO.Directory]::Delete($out,$false)
}
