#requires -Version 7.0
# Offline .NET 4.x / C# 5. Exercise the production pool hooks, registry, mesh
# relay and VFX handlers. Unity, transport, owner lookup and rendering are stubs.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../offline/Session/test_reconnect_wait.ps1') -B09Projection
. (Join-Path $PSScriptRoot '../../offline/Gameplay/helpers/GameplayOfflineCompilation.ps1')
foreach ($dll in 'Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') {
    Add-Type -Path (Join-Path $PSHOME $dll)
}
$cfg = [int]$env:GIT_CONFIG_COUNT
$offline = [ordered]@{ "GIT_CONFIG_KEY_$cfg"='protocol.allow'; "GIT_CONFIG_VALUE_$cfg"='never'; GIT_CONFIG_COUNT=[string]($cfg+1) }
$saved = @{}
try {
    foreach ($name in $offline.Keys) {
        $saved[$name] = [Environment]::GetEnvironmentVariable($name)
        [Environment]::SetEnvironmentVariable($name,$offline[$name])
    }
    $wire403 = Get-B09Wire403
} finally {
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name,$saved[$name]) }
}

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$src = Join-Path $root 'src'
function CheckPath($p) {
    $item = Get-Item -LiteralPath $p -Force
    if ($item.LinkType -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Linked path: $p" }
}
function ReadText($p) { CheckPath $p; [IO.File]::ReadAllText($p).Replace([string][char]13, '') }
function Slice($s, $first, $next) {
    $i = $s.IndexOf($first, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing start: $first" }
    $j = $s.IndexOf($next, $i + $first.Length, [StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing end: $next" }
    $s.Substring($i, $j-$i)
}
for ($dir = Get-Item ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../offline/Networking'))); $dir; $dir = $dir.Parent) { CheckPath $dir.FullName }
CheckPath $src
$proto = ReadText (Resolve-EtgmSrc $root 'EtgMultiplayerProtocol.cs')
if ($proto -notmatch 'public const byte Revision\s*=\s*255;' -or
    $proto -notmatch 'public const int CompatibilityRevision\s*=\s*414;') { throw 'Expected current wire 255/414' }
$constants = [regex]::Matches($proto, '(?m)^ +public const (?:int|byte|uint) (?:Revision|CompatibilityRevision|EnvelopeSize|DatagramBudget|MaxInnerPayload|Magic|ScopeFloor) = [^;]+;').Value -join [Environment]::NewLine
$m = ReadText (Resolve-EtgmSrc $root 'EtgMultiplayerPlayerMeshes.cs')
$s = ReadText (Resolve-EtgmSrc $root 'EtgMultiplayerCompatShadowGuns.cs')
$p = ReadText (Resolve-EtgmSrc $root 'EtgMultiplayerProjectiles.cs')
$i = ReadText (Resolve-EtgmSrc $root 'EtgMultiplayerCompatProjectileImpactVfx.cs')
$f = ReadText "$([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../offline/Networking')))/CompatBeamRelayTests.cs"
$files = @('PacketSlice','TeamEntryWire','CompatShotShellWire','CompatBeamRelay','CompatAttachedVfx') | ForEach-Object {
    $path = Resolve-EtgmSrc $root "EtgMultiplayer$_.cs"
    CheckPath $path
    $path
}
# Reuse the original beam fixture's engine types, not its test driver.
$engine = Slice $f 'using System;' 'namespace EtgMultiplayer'
$engine = $engine.Replace('public bool SkipDistanceElapsedCheck;', @'
    public bool SkipDistanceElapsedCheck;
    public Action<Projectile> OnDestruction;
    public ProjectileData baseData = new ProjectileData();
    public ProjectileImpactVFXPool hitEffects = new ProjectileImpactVFXPool();
    public void OnSpawned() {}
    public void OnDespawned() {}
'@)
# The native fixture has a deterministic current projectile. The non-default selector must not use it.
$engine = $engine.Replace('public int CloneSourceIndex = -1;', @'
    public int CloneSourceIndex = -1;
    public Projectile GetCurrentProjectile() { return projectiles[0]; }
'@)
$types = Slice $i 'internal static class CompatProjectileImpactVfxKind' 'public partial class EtgMultiplayerPlugin'
$shadow = ReadText (Resolve-EtgmSrc $root 'EtgMultiplayerShadowPlayer.cs')
$weapon = ReadText (Resolve-EtgmSrc $root 'EtgMultiplayerWeapons.cs')
$shot = ReadText (Resolve-EtgmSrc $root 'EtgMultiplayerPlayerShots.cs')
$members = @(
    $impact=ReadText (Resolve-EtgmSrc $root 'EtgMultiplayerBeamImpact.cs')
    Slice $impact 'private struct ImpactReceipt' 'private static tk2dBaseSprite BeamImpactSprite'
    Slice $impact 'private bool HandleBeamImpact' 'private void BindImpactRenderer'
    Slice $shadow 'private static ulong PrimaryBeamKey' 'private void UpdatePrimaryBeamMesh'
    'readonly Dictionary<Mesh,object> raidenCurves=new Dictionary<Mesh,object>();'
    Slice $s 'private static bool CanShadowDirectShot' '// Owner fills PossibleSourceGun'
    Slice $shadow 'private static readonly List<BeamController> shadowDeadBeamsScratch' 'private static readonly HashSet<Transform> shadowRootTransforms'
    Slice $shadow 'private readonly Dictionary<ulong, HashSet<uint>> primaryBeamMeshes' 'private static ulong PrimaryBeamKey'
    Slice $shadow 'private void ReleasePrimaryBeamMesh' 'private void SyncShadowPrimaryBeams'
    Slice $shadow 'private static void RestoreShadowPrimaryBeam(' 'private static void RestoreShadowGunPrimaryBeams'
    Slice $shadow 'private int EffectiveGunPickupId' 'public static bool ShadowPlayerStartPrefix'
    ([regex]::Match($shadow,'(?m)^\s*private readonly Dictionary<int, int> transformedGunTargetIds = [^;]+;').Value)
    ([regex]::Match($shot,'(?m)^\s*private const int CloneShotSource820 = [^;]+;').Value)
    Slice $weapon 'internal struct ShadowShotHand' '// ---- #223'
    Slice $s 'private readonly Dictionary<Projectile, int> firedShotSources' '// Observe the native getter'
    Slice $s 'public static void RememberFiredShot' ([char]10 + '    }' + [char]10 + '}')
    Slice $p 'internal struct ReplicaRangeOverride' '// Positive decisions on the game thread'
    Slice (ReadText (Resolve-EtgmSrc $root 'EtgMultiplayerProjectileNativeCapture.cs')) 'private void ExtendReplicaRange' 'private bool TryFindEnemyActor'
    Slice $m 'private const byte MsgPlayerMesh' 'private static void EnsureMeshShaderProps'
    Slice $m 'private byte[] RentPacketBuffer' 'private void InstallPlayerMeshHooks'
    Slice $m 'private static tk2dBaseSprite ResolveBeamMainSprite' 'public static void LocalBeamStarted'
    Slice $m '[System.Runtime.InteropServices.StructLayout' 'private tk2dTiledSprite ResolveDefaultChainLightningVfxSprite'
    Slice $m 'private tk2dBaseSprite ResolvePlayerMeshSprite' 'private void DiscoverLocalPlayerMeshes()'
    Slice $m 'private static bool SameTrailBinding' 'private void CaptureRegisteredPlayerTrail'
    Slice $m 'private void CaptureLocalPlayerMeshInternal' 'private static bool ReadLocalPlayerMesh'
    Slice $m 'private static bool SamePlayerMeshAsset' 'private static bool SpriteDefMatchesFrameUv'
    Slice $m 'private void OnGenericBeamDirty' 'private void ApplyPlayerMeshVisual'
    Slice $m 'private void RelayPlayerMeshPacket' 'private static long MeshWireSignature'
    Slice (ReadText (Resolve-EtgmSrc $root 'EtgMultiplayerPlayerShots.cs')) 'private static ulong PlayerShotKey' 'private static tk2dBaseSprite PlayerShotSprite'
    ([regex]::Match($weapon,'(?m)^\s*internal const ushort NoRemoteGun = [^;]+;').Value)
    Slice $m 'private ushort FromWireGunId' 'internal sealed class RemoteWeaponDescriptor'
    Slice $shot 'private static bool TryGunShotModule' 'private NetworkProjectile DescribeGunShot'
    Slice $i 'private readonly CompatProjectileImpactVfxReceiverState compatProjectileImpactReceiver' 'private readonly CompatProjectileImpactVfxBurstLimiter'
    Slice $i 'private readonly CompatProjectileImpactVfxBurstLimiter compatProjectileImpactReceiverLimiter' 'private static int compatProjectileImpactReplayDepth'
    Slice $i 'private void HandleCompatProjectileImpactVfxUplink' '// Pure visual-only replay'
    (Slice $f 'private sealed class NetworkProjectile' 'internal sealed class Peer').Replace('public int owner;', 'public Projectile projectile; public int owner;').Replace('public PlayerShotOwnerLease ownerLease;', 'public ulong productionLease; public PlayerShotOwnerLease ownerLease;')
    Slice $f 'private static byte[] MakeRawGenericBeamPacket' 'private static int totalChecks'
) -join [Environment]::NewLine
$body = @'
public class ProjectileData { public float range; }
public class ProjectileImpactVFXPool {}
namespace EtgMultiplayer {
using System.Runtime.InteropServices;
using Stopwatch = System.Diagnostics.Stopwatch;
using PeerHandle = System.Int32;
/*wire403*/
static class WireProtocol { /*constants*/ }
/*types*/
class CompatPickupWireMap {
    readonly Gun approved = new Gun(7);
    public Gun ShadowGun(int id) { return id == 7 ? approved : null; }
    public int ToWirePickupId(int id, bool gun) { return id; }
    public int FromWirePickupId(int id, bool gun) { return id; }
}
class EtgMultiplayerPlugin {
    const int MaxPeers=3;
    const uint Magic=WireProtocol.Magic;
    const byte ProtocolRevision=WireProtocol.Revision;
    static EtgMultiplayerPlugin Instance;
    bool IsClient, perfP2Patched, ShadowPlayerGunsEnabled=true, sessionStarted=true;
    bool IsLocalTrickGunAlternate(Gun gun) { throw new Exception("unexpected trick gun in mesh fixture"); }
    byte mySlot=1;
    int myFloor=1, hostFloorCounter=1, spawningRemoteProjectileReplica;
    uint currentEnvelopeBinding=1;
    long PerfP2MeshForgets;
    readonly CompatPickupWireMap pickupWireMap=new CompatPickupWireMap();
    readonly PlayerShotOwnerLease owner=new PlayerShotOwnerLease();
    bool TryPlayerShotOwner(int slot,int floor,uint binding,out PlayerShotOwnerLease lease) { lease=owner; return true; }
    static bool IsFinite(float v) { return CompatBeamMeshCodec.IsFinite(v); }
    float SampleArrivalTime() { return Time.unscaledTime; }
    struct SteamSocketSend {}
    int manualPeer;
    readonly Dictionary<Projectile,PlayerShot> localPlayerShots = new Dictionary<Projectile,PlayerShot>();
    class Peer { public bool associatedMeshes; public int assignedSlot, handle; public uint highestPlayerMeshId, originBinding=1; }
    readonly Dictionary<int,Peer> peers=new Dictionary<int,Peer>();
    Peer PlayerShotPeer(byte slot) { return peers[slot]; }
    class EnvelopeCodec {
        public static byte[] RentForSend(byte[] b,int n,byte scope,ushort floor,uint epoch,Guid session,uint binding) { return b; }
        public static void ReturnAfterSend(byte[] b) {}
    }
    class RemoteDispersalParticleEmitter {
        public void TryEmitDestructionBurst(EtgMultiplayerPlugin p,Projectile prefab,Vector3 origin,Vector3[] v,int n,float age) {}
        public void TryEmitGenericDestructionBurst(EtgMultiplayerPlugin p,CompatBeamMeshFrame f,float age) {}
    }
    class UnityGenericBeamRenderSink : ICompatBeamRenderSink {
        public UnityGenericBeamRenderSink(EtgMultiplayerPlugin p) {}
        public object Apply(object h,CompatBeamMeshFrame f) { return this; }
        public void Destroy(object h) {}
    }
    struct ShadowShotPulse {
        public void Note(Gun g) { throw new Exception("beam pulse"); }
        public byte Sample(Gun g,byte phase,ref ushort op,ushort before) { throw new Exception("beam pulse sample"); }
    }
    sealed class WeaponHandState { public ShadowShotHand primaryShot, secondaryShot; }
    readonly WeaponHandState weaponsState=new WeaponHandState();
    readonly HashSet<Projectile> playerShotRangeOverrides=new HashSet<Projectile>();
    sealed class ProjectilePoolState {
        internal readonly Dictionary<Projectile,ReplicaRangeOverride> replicaRangeOverrides=new Dictionary<Projectile,ReplicaRangeOverride>();
        internal readonly HashSet<Projectile> watchedProjectiles=new HashSet<Projectile>(), unresolvedEnemyProjectiles=new HashSet<Projectile>();
        internal readonly Dictionary<Projectile,uint> hostProjectileIds=new Dictionary<Projectile,uint>();
        internal Action<Projectile> cachedOnNetworkProjectileDestroyed;
    }
    readonly ProjectilePoolState projectilesState=new ProjectilePoolState();
    static void ForgetShadowProjectile(Projectile p) {}
    int audioRetires;
    void ProjectileAudioRetire(Projectile p) {
        if(!ReferenceEquals(p,shot)) throw new Exception("wrong audio borrow retired");
        audioRetires++; // this mesh fixture never admits an audio emitter
    }
    void RetireProjectileReflectionLease(Projectile p) {}
    void RetireHostProjectileReflection(Projectile p,bool destroyed) {}
    void ForgetLocalPlayerShot(Projectile p,bool captureFinalPosition=true) { localPlayerShots.Remove(p); }
    void PerfP2ForgetTrailSprites(Projectile p) {}
    void RemoveHostProjectile(uint id) {}
    static bool ShadowShotRequiresAuthoritativeRelay(Projectile p) { return false; }
    bool IsShadowProjectile(Projectile p) { return false; }
    tk2dTiledSprite ResolveDefaultChainLightningVfxSprite() { return null; }
    int ResolveLocalBeamGunIdTracked(Projectile p,tk2dBaseSprite s,TrackedLocalBeam b) { return -1; }
    static tk2dBaseSprite PlayerShotSprite(Projectile p) { return p.sprite; }
    NetworkProjectile DescribePlayerShot(Projectile p) { return null; }
    readonly Projectile prefab=new Projectile { beam=new BeamController() };
    Projectile ResolvePlayerShotPrefab(NetworkProjectile p) { return prefab; }
    Projectile ResolveProjectilePrefab(NetworkProjectile p,object actor) { return prefab; }
    void LogBoth(string s) {}
    /*members*/

    static long checks;
    static void Check(bool ok,string message) { if(!ok) throw new Exception(message); checks++; }
    const int Iterations=8192;
    static void Warm(string name, Action step, Func<long> allocated) {
        for(int n=0;n<1024;n++) step();
        long before=allocated();
        for(int n=0;n<Iterations;n++) step();
        long bytes=allocated()-before;
        Check(bytes==0,name+" warm allocation: "+bytes);
        Console.WriteLine("PASS "+name+" iterations="+Iterations+" allocatedBytes="+bytes);
    }

    readonly PlayerController player=new PlayerController();
    readonly Projectile shot=new Projectile(), child=new Projectile();
    readonly Gun gun=new Gun(7);
    readonly ProjectileModule ordinary=new ProjectileModule { shootStyle=ProjectileModule.ShootStyle.Beam };
    readonly ProjectileModule extra=new ProjectileModule { isExternalAddedModule=true };
    readonly MethodInfo spawn=typeof(Projectile).GetMethod("OnSpawned"), despawn=typeof(Projectile).GetMethod("OnDespawned");
    void PoolStep() {
        int previousAudioRetires=audioRetires;
        RememberFiredShot(gun,extra);
        Check(!ShadowDrawsPlayerShot(player,shot),"external shadow");
        InheritDerivedBeamSource(shot.beam,child.beam,false);
        Check(!ShadowDrawsPlayerShot(player,child),"external child");
        NetworkProjectilePoolBoundary(shot,despawn);
        Check(!firedShotSources.ContainsKey(shot),"despawn retained source");
        RememberFiredShot(gun,ordinary);
        InheritDerivedBeamSource(shot.beam,child.beam,false);
        Check(ShadowDrawsPlayerShot(player,shot) && ShadowDrawsPlayerShot(player,child),"pooled registration");
        InheritDerivedBeamSource(shot.beam,child.beam,true);
        Check(!ShadowDrawsPlayerShot(player,child),"synergy child");
        RememberFiredShot(gun,extra);
        RememberFiredShot(gun,ordinary);
        DiscoverLocalPlayerMeshesFromRegistry(false);
        Check(ShadowDrawsPlayerShot(player,shot) && localPlayerMeshes.Count==0,"duplicate shadow + mesh");
        NetworkProjectilePoolBoundary(shot,spawn);
        ForgetFiredShot(child);
        Check(firedShotSources.Count==0,"spawn/forget cleanup");
        Check(audioRetires==previousAudioRetires+2,"both pool boundaries retire the audio borrow");
    }
    void Pool(Func<long> bytes) {
        Instance=this;
        GameManager.Instance.PrimaryPlayer=player;
        gun.CurrentOwner=player; gun.LastProjectile=shot;
        shot.Owner=player; shot.beam=new BeamController { Owner=player, projectile=shot };
        child.beam=new BeamController { Owner=player, projectile=child };
        RegisterLocalBeamImmediate(shot.beam,false);
        localBeamRegistry[shot.beam].bodySprite=shot.sprite;
        RememberFiredShot(gun,new ProjectileModule { IsDuctTapeModule=true });
        DiscoverLocalPlayerMeshesFromRegistry(false);
        Check(localPlayerMeshes.Count==1,"missing forced relay");
        NetworkProjectilePoolBoundary(shot,despawn);
        Check(localPlayerMeshes.Count==0 && firedShotSources.Count==0,"old mesh survived");
        Warm("pool + registration + registry",PoolStep,bytes);
    }

    int mask, source;
    byte[] quad, head, tail;
    void SendTo(byte[] packet,int to) {
        Check(packet[5]==source && to!=source && (mask & (1<<to))==0,"relay recipient/slot");
        mask|=1<<to;
    }
    void Send(int slot,byte[] data,uint id,uint seq,bool forward) {
        WriteMeshUInt32(data,8,id); WriteMeshUInt32(data,12,seq);
        source=slot; mask=0;
        RelayPlayerMeshPacket(data,slot,false);
        Check(mask==(forward ? (14 ^ (1<<slot)) : 0),"relay decision");
    }
    static byte[] Mesh(byte kind,int total,int start) {
        byte[] data=MakeRawGenericBeamPacket(1,1,1,65535,total,start,Math.Min(total-start,72),
            0x0E24,Vector3.zero,0,new Color32(),0,0,1,0,0,0,0,1,1,1,1,1,new Color32());
        data[20]=kind;
        if(kind!=3) WriteMeshShort(data,16,7);
        return data;
    }
    uint serial;
    void MeshStep() {
        uint seq=++serial;
        int slot=1+(int)(seq%3);
        Send(slot,quad,1+seq%96,seq,true);
        Send(slot,tail,128,seq,true);
        Send(slot,tail,128,seq,false);
        Send(slot,head,128,seq,true);
        Send(slot,head,128,seq,false);
    }
    int Live(byte kind) { return kind==3 ? genericBeamReceiver.ActiveCount : teammateMeshes.Count; }
    void Meshes(byte kind,Func<long> bytes) {
        quad=Mesh(kind,4,0); head=Mesh(kind,76,0); tail=Mesh(kind,76,72);
        for(int slot=1;slot<=3;slot++) peers[slot]=new Peer { assignedSlot=slot,handle=slot };
        for(serial=1;serial<=5;serial++) {
            Time.unscaledTime=serial*.5f;
            if(kind==3 && serial>1) genericBeamReceiver.Tick(Time.unscaledTime);
            for(int slot=1;slot<=3;slot++)
                for(uint id=1;id<=96;id++) Send(slot,quad,id,serial,true);
            Check(Live(kind)==288 && playerMeshFramesReceived==288*serial,"3 x 96 starved");
        }
        for(int slot=1;slot<=3;slot++)
            for(uint id=97;id<=(slot==3 ? 127u : 128u);id++) Send(slot,quad,id,serial,true);
        Check(Live(kind)==383,"3 x 128 prefill");
        // Under pressure, only the underfilled sender may take the last slot.
        Warm("kind="+kind+" admission at 383",delegate { Send(1,quad,129,serial,false); },bytes);
        Send(3,head,128,serial,true); Send(3,tail,129,serial,true);
        Send(3,tail,128,serial,true); Send(3,head,129,serial,false);
        Send(3,quad,130,serial,false); Send(3,head,130,serial,false);
        Check(Live(kind)==384 && pendingPlayerMeshBytes==0 && supersededPlayerMeshBytes==0
            && (kind!=3 || genericBeamReceiver.PendingBytesTotal==0),"overcommit or reassembly leak");
        Warm("kind="+kind+" 288/384 active + two recipients",MeshStep,bytes);
        Check(Live(kind)==384,"refresh at capacity");
        RetirePlayerMeshes(2);
        Check(Live(kind)==256,"retire source");
        Send(2,quad,1,1,true);
        Check(Live(kind)==257,"reuse source");
        if(kind==3) {
            genericBeamReceiver.Tick(Time.unscaledTime+1.5f);
            Check(Live(kind)==0,"lost ends expiry");
        }
    }

    readonly byte[] impact=new byte[CompatProjectileImpactVfxWire.PacketSize];
    readonly byte[] enemyImpact=new byte[CompatProjectileImpactVfxWire.GenericEnemySize];
    byte[] expectedImpact;
    float fixtureTime;
    float ImpactVfxNowSeconds() { return fixtureTime; }
    readonly CompatAttachedVfxWire.Record[] record=new CompatAttachedVfxWire.Record[1];
    readonly byte[] attached=new byte[CompatAttachedVfxWire.HeaderSize+CompatAttachedVfxWire.RecordSize];
    readonly CompatAttachedVfxRelay host=new CompatAttachedVfxRelay(), client=new CompatAttachedVfxRelay();
    Action<CompatAttachedVfxPlaybackRequest> play, remotePlay;
    Action<byte[]> forward;
    int impacts, relayed, local, remote, packets;
    uint expectedSeq;
    void PlayCompatProjectileImpactVfxVisual(ref CompatProjectileImpactVfxEvent ev,Projectile actual,ProjectileImpactVFXPool pool) {
        Projectile expected=ev.GenericEnemy ? child : shot;
        Check(ev.Sequence==expectedSeq && actual==expected && pool==expected.hitEffects,"impact replay/selected pool"); impacts++;
    }
    void RelayWrappedPoseForOrigin(byte[] data,ushort floor,Peer peer) {
        Check(data==expectedImpact && BitConverter.ToUInt32(data,8)==expectedSeq,"impact payload"); relayed++;
    }
    void AttachLocal(CompatAttachedVfxPlaybackRequest req) { Check(req.EventSeq==expectedSeq,"attachment"); local++; }
    void AttachRemote(CompatAttachedVfxPlaybackRequest req) { Check(req.EventSeq==expectedSeq,"downlink"); remote++; }
    void Forward(byte[] data) {
        Check(data==attached && client.HandleDownlink(data,ProtocolRevision,3,remotePlay),"attachment payload");
        packets++;
    }
    void Hit(byte slot,uint seq,uint key,byte kind,bool accept,byte flags=0) {
        expectedSeq=seq;
        var ev=new CompatProjectileImpactVfxEvent { Slot=slot, Sequence=seq, ProjectileEventKey=key, Kind=kind, Flags=flags, WireGunId=7 };
        expectedImpact=ev.GenericEnemy ? enemyImpact : impact;
        if(ev.GenericEnemy) {
            Check(DescribeImpactSource(gun,child.gameObject,ref ev) && ev.SourceKind==1 && ev.SourceModule==0 && ev.SourceVariant==1,
                "actual emitted variant, not default");
        }
        if(ev.EnemyPool>=CompatProjectileImpactVfxRules.SharkKilled) {
            uint one=CompatProjectileImpactVfxWire.ScaleCode(1f);
            ev.PackedScale=one | (one<<10) | (one<<20);
        }
        Check(expectedImpact.Length==(ev.GenericEnemy ? 51 : 48)
            && CompatProjectileImpactVfxWire.TryWrite(expectedImpact,0,ref ev,ProtocolRevision),"impact wire size/write");
        CompatProjectileImpactVfxEvent read;
        Check(CompatProjectileImpactVfxWire.TryRead(expectedImpact,ProtocolRevision,out read),"impact must decode before dedup");
        if(ev.GenericEnemy) {
            Projectile actual;
            Check(ResolveCompatImpactVfxPool(ref read,out actual)==child.hitEffects && actual==child,"valid actual source before dedup");
        }
        fixtureTime+=0.125f; // Keep independent hits outside the production visual burst window.
        int want=impacts+(accept ? 1 : 0);
        HandleCompatProjectileImpactVfxUplink(expectedImpact,peers[slot]);
        Check(impacts==want && relayed==want,"impact dedup or forward");
    }
    void Pair(uint seq,bool accept,byte slot=1) {
        Hit(slot,seq,seq,1,accept);
        record[0].eventSeq=seq;
        Check(CompatAttachedVfxWire.TryWritePacket(slot,record,0,1,ProtocolRevision,attached),"attachment write");
        int want=local+(accept ? 1 : 0);
        Check(host.HandleUplink(attached,ProtocolRevision,slot,play,forward),"uplink");
        Check(client.HandleDownlink(attached,ProtocolRevision,3,remotePlay),"downlink duplicate");
        Check(local==want && packets==want && remote==want && host.ForwardedCount==want,"attached dedup or forward");
    }
    void VfxStep() {
        serial+=2;
        Pair(serial,true); Pair(serial-1,true);
        Pair(serial-1,false); Pair(serial,false);
    }
    void Events(Func<long> bytes) {
        var db=new PickupObjectDatabase();
        while(db.Objects.Count<7) db.Objects.Add(null);
        db.Objects.Add(gun); PickupObjectDatabase.Instance=db;
        gun.DefaultModule.projectiles.Add(shot); gun.DefaultModule.projectiles.Add(child);
        peers[1]=new Peer { assignedSlot=1 }; peers[2]=new Peer { assignedSlot=2 };
        Check(CompatApi.RegisterAttachedVfx("fixture:fx",new object()),"registration");
        record[0].sourceWireItemId=824; record[0].effectKey="fixture:fx";
        play=AttachLocal; remotePlay=AttachRemote; forward=Forward;
        Pair(12,true); Pair(11,true); Pair(11,false); Pair(12,false);
        Hit(1,11,101,2,false); // duplicate sequence with a different projectile key
        Pair(12,true,2); Pair(11,true,2);
        Hit(1,15,22,5,true); Hit(1,14,22,2,false); Hit(1,14,23,2,true);
        Hit(1,17,24,1,true,1); Hit(1,16,24,3,false); // well-formed generic enemy hit on terminal key
        Hit(1,16,26,3,true); Hit(1,16,26,3,false); // same selector and seq, fresh key; then exact duplicate
        Hit(1,1024,24,4,false); Hit(1,13,25,1,true); // rejected terminal cannot shift the window
        Pair(100,true); Pair(37,true); Pair(37,false); Pair(36,false);
        Pair(0x80000064u,false); Pair(164,true); Pair(101,true); Pair(100,false);
        peers[1].originBinding=2;
        Hit(1,15,22,5,false); // mismatch rejected before binding reset
        currentEnvelopeBinding=2;
        Hit(1,15,22,5,true); Hit(1,15,22,5,false);
        currentEnvelopeBinding=1;
        compatProjectileImpactReceiver.ClearSlot(1); host.ResetSlot(1); client.ResetSlot(1);
        Pair(11,false,2);
        peers[1].originBinding=1;
        Pair(uint.MaxValue-1,true); Pair(1,true); Pair(uint.MaxValue,true); Pair(uint.MaxValue,false);
        compatProjectileImpactReceiver.Clear(); host.ResetSession(); client.ResetSession();
        Pair(1,true); Pair(1,false);
        serial=1000;
        Warm("impact + attached 12/11, duplicate, terminal, wrap, slot/binding reset",VfxStep,bytes);
        Check(compatProjectileImpactReceiver.TrackedKeyCount==512,"event ring bound");
        peers[3]=new Peer { assignedSlot=3 };
        Hit(3,1,1,1,true);
        Hit(3,2,2,3,true,CompatProjectileImpactVfxRules.SharkSurvived);
        Hit(3,3,3,3,true,CompatProjectileImpactVfxRules.SharkKilled);
        Hit(3,4,4,3,true,CompatProjectileImpactVfxRules.Tiger);
    }
    static int Main() {
        try {
            Check(Wire403.Revision==255 && Wire403.CompatibilityRevision==403 && WireProtocol.Revision==255 && WireProtocol.CompatibilityRevision==414,"protocol epochs");
            var method=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
            Check(method!=null,"allocation counter required");
            var bytes=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),method);
            bytes();
            new EtgMultiplayerPlugin().Pool(bytes);
            new EtgMultiplayerPlugin().Meshes(3,bytes);
            new EtgMultiplayerPlugin().Meshes(1,bytes);
            new EtgMultiplayerPlugin().Events(bytes);
            Console.WriteLine("R17C checks="+checks+" failures=0 allocatedBytes=0 wire="+ProtocolRevision+" compat="+WireProtocol.CompatibilityRevision+" history="+Wire403.Revision+"/"+Wire403.CompatibilityRevision);
            return 0;
        } catch(Exception ex) { Console.Error.WriteLine("R17C failures=1 "+ex); return 1; }
    }
}
}
'@
$source = '#define R2_STRESS' + [Environment]::NewLine + $engine + $body.Replace('/*wire403*/',$wire403).Replace('/*constants*/',$constants).Replace('/*types*/',$types).Replace('/*members*/',$members)
Invoke-H2Fixture R17C $source $files
