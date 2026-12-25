#requires -Version 7.0
# #2400: exercise the real capture, both 0x79 paths, render sinks and teardown without Unity.
param([string]$ScratchRoot = [IO.Path]::GetTempPath(), [string]$Baseline)
$ErrorActionPreference = 'Stop'
if ($Baseline -and $env:DOTNET_TieredCompilation -ne '0') { throw 'Set DOTNET_TieredCompilation=0 before running -Baseline' }
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
function Resolve-EtgmSrc([string]$fileName) {
    $hits = @(Get-ChildItem -LiteralPath $src -Recurse -File -Force -Filter $fileName)
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}
function CheckPath($path) {
    $item = Get-Item -LiteralPath $path -Force
    if ($item.LinkType -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Unexpected link: $path"
    }
}
function ReadText($path) {
    CheckPath $path
    [IO.File]::ReadAllText($path).Replace([string][char]13, '')
}
function Slice($text, $first, $next) {
    $i = $text.IndexOf($first, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing start: $first" }
    $j = $text.IndexOf($next, $i + $first.Length, [StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing end: $next" }
    $text.Substring($i, $j - $i)
}
foreach ($path in $PSScriptRoot,$src,$ScratchRoot) {
    for ($dir = Get-Item -LiteralPath $path; $dir; $dir = $dir.Parent) { CheckPath $dir.FullName }
}
$relay = Resolve-EtgmSrc 'EtgMultiplayerCompatBeamRelay.cs'
$packet = Resolve-EtgmSrc 'EtgMultiplayerPacketSlice.cs'
CheckPath $relay
CheckPath $packet
$protocol = ReadText (Resolve-EtgmSrc 'EtgMultiplayerProtocol.cs')
if ($protocol -notmatch 'public const byte Revision\s*=\s*255;' -or
    $protocol -notmatch 'public const int CompatibilityRevision\s*=\s*415;') { throw 'Expected wire 255 / compatibility 415' }
$constants = [regex]::Matches($protocol, '(?m)^ +public const (?:int|byte|uint) (?:Revision|CompatibilityRevision|Magic|EnvelopeSize) = [^;]+;').Value -join [Environment]::NewLine
$m = ReadText (Resolve-EtgmSrc 'EtgMultiplayerPlayerMeshes.cs')
$s = ReadText (Resolve-EtgmSrc 'EtgMultiplayerShadowPlayer.cs')
$shots = ReadText (Resolve-EtgmSrc 'EtgMultiplayerPlayerShots.cs')
$guns = ReadText (Resolve-EtgmSrc 'EtgMultiplayerWeapons.cs')
$f = ReadText "$PSScriptRoot/../Networking/CompatBeamRelayTests.cs"

# Engine boundary needed by the real W3 shot-body resampling method.
function Add-BeamMember([string]$anchor,[string]$member) {
    if ([regex]::Matches($script:f,[regex]::Escape($anchor)).Count -ne 1) { throw "Ambiguous engine member: $anchor" }
    $script:f = $script:f.Replace($anchor,$member + [Environment]::NewLine + $anchor)
}
Add-BeamMember 'public class Transform' 'public class LineRenderer : Renderer { public int positionCount; } public class SkinnedMeshRenderer : Renderer { public Mesh sharedMesh; } public enum ParticleSystemRenderMode { None, Billboard } public class ParticleSystemRenderer : Renderer { public ParticleSystemRenderMode renderMode; } public class ParticleSystem : Component { public int particleCount; public struct Trails { public bool enabled; } public Trails trails; }'
# GetIndexCount comes from the shared engine fixture.
$f=$f.Replace('public class TrailRenderer : Renderer','public partial class TrailRenderer : Renderer'); Add-BeamMember 'public class MeshRenderer : Renderer' 'public partial class TrailRenderer {public int positionCount;}'
Add-BeamMember 'public string sortingLayerName' 'public T GetComponent<T>() where T:class { return gameObject==null ? null : gameObject.GetComponent<T>(); }'
Add-BeamMember 'public Vector3 localPosition, position;' 'public Vector3 eulerAngles, lossyScale = new Vector3(1,1,1);'
Add-BeamMember 'public Vector2(float x, float y)' 'public static implicit operator Vector2(Vector3 v){return new Vector2(v.x,v.y);} public static Vector2 operator *(Vector2 v,float f){return new Vector2(v.x*f,v.y*f);}'
Add-BeamMember 'public static int FloorToInt' 'public static int Clamp(int v,int min,int max){return Math.Min(max,Math.Max(min,v));}'
Add-BeamMember 'public static int FloorToInt' 'public static float Clamp(float v,float min,float max){return Math.Min(max,Math.Max(min,v));} public static int CeilToInt(float v){return (int)Math.Ceiling(v);}'
Add-BeamMember 'public static Vector3 back' 'public static Vector3 operator +(Vector3 a,Vector3 b){return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);} public static float Distance(Vector3 a,Vector3 b){return (float)Math.Sqrt((a-b).sqrMagnitude);} public static Vector3 Lerp(Vector3 a,Vector3 b,float t){return new Vector3(a.x+(b.x-a.x)*t,a.y+(b.y-a.y)*t,a.z+(b.z-a.z)*t);}'
Add-BeamMember 'public Bounds(Vector3 c, Vector3 s)' 'public void Encapsulate(Vector3 v){var low=new Vector3(Math.Min(center.x-size.x/2,v.x),Math.Min(center.y-size.y/2,v.y),Math.Min(center.z-size.z/2,v.z));var high=new Vector3(Math.Max(center.x+size.x/2,v.x),Math.Max(center.y+size.y/2,v.y),Math.Max(center.z+size.z/2,v.z));center=Vector3.Lerp(low,high,.5f);size=high-low;}'
Add-BeamMember 'public class Projectile : Component' 'public class GameActorBleedEffect { public GameObject vfxExplosion; } public class HammerOfDawnController : Component { public static List<HammerOfDawnController> m_extantHammers=new List<HammerOfDawnController>(); public void GetComponentsInChildren<T>(bool inactive,List<T> output){throw new Exception("unexpected dawn column");} }'
Add-BeamMember 'public Projectile()' 'public bool AppliesBleed; public GameActorBleedEffect bleedEffect;'
Add-BeamMember 'public SpeculativeRigidbody specRigidbody;' 'public bool UsesDispersalParticles; public GameObject DispersalParticleSystemPrefab; public float DispersalDensity;'
Add-BeamMember 'public static int frameCount = 1;' 'public static float timeScale=1f;'
Add-BeamMember 'public class tk2dSpriteDefinition' 'public class tk2dSprite:tk2dBaseSprite {} public static class BraveTime {public static float DeltaTime=.016f;}'
Add-BeamMember 'public bool FlipX;' 'public bool FlipY,IsPerpendicular; public float HeightOffGround; public Transform transform {get{return gameObject.transform;}} public Vector2 scale=new Vector2(1,1); public TrailController trail;'
$f=$f.Replace('return filter as T;', 'return filter as T ?? trail as T;')
Add-BeamMember 'public Action<SpeculativeRigidbody, Vector2, IntVector2> OnPostRigidbodyMovement;' 'public Vector2 Velocity;'
Add-BeamMember 'public Projectile()' 'public bool HasDefaultTint; public Color DefaultTintColor; public SpeculativeRigidbody specRigidbody = null;'
Add-BeamMember 'public ushort template, spriteId;' 'public Projectile projectile; public Vector2 scale,velocity; public float angle;'

# Extend only the fixture engine: native main sprites, selectable shader properties and mesh reads.
$engine = Slice $f 'using System;' 'namespace EtgMultiplayer'
$engine = $engine.Replace('public SpeculativeRigidbody specRigidbody;',
    'public GameObject gameObject { get { return sprite.gameObject; } } public SpeculativeRigidbody specRigidbody;')
$engine = $engine.Replace('public class Mesh : Object', 'public enum MeshTopology { Triangles = 0, Lines = 3 } public class Mesh : Object')
$engine = $engine.Replace('public void MarkDynamic()', @'
    public MeshTopology topology = MeshTopology.Triangles;
    public MeshTopology GetTopology(int submesh) {
        if (submesh != 0 || subMeshCount != 1) throw new ArgumentOutOfRangeException("submesh");
        return topology;
    }
    public void GetVertices(List<Vector3> v) { v.Clear(); v.AddRange(vertices); }
    public void GetUVs(int channel, List<Vector2> v) { v.Clear(); v.AddRange(uv); }
    public void GetColors(List<Color32> v) { v.Clear(); v.AddRange(colors32); }
    public void MarkDynamic()
'@)
$engine = $engine.Replace('public bool HasProperty(string p) { return true; }',
    'public bool HasProperty(string p) { return Colors.ContainsKey(p) || Floats.ContainsKey(p); }')
$engine = $engine.Replace('public bool usesChargeDelay;', 'public bool usesChargeDelay; public tk2dBaseSprite m_beamSprite;')
$engine = $engine.Replace('public class MeshRenderer : Renderer { }',
    'public class MeshRenderer : Renderer { public static MeshRenderer latest; public MeshRenderer() { latest=this; } }')
$engine = $engine.Replace('public virtual void DestroyBeam() { }',
    'public bool visibleAtDestroy; public virtual void DestroyBeam() { visibleAtDestroy = projectile.sprite.renderer.enabled; }')

$impactSource = ReadText (Resolve-EtgmSrc 'EtgMultiplayerBeamImpact.cs')
$paths = @(
    '/*IMPACT*/'
    Slice $m 'private const byte MsgPlayerMesh' 'private void InstallPlayerMeshHooks'
    Slice $m 'private static tk2dBaseSprite ResolveBeamMainSprite' 'public static void OnCreateSubBeamPostfix'
    Slice $m '[System.Runtime.InteropServices.StructLayout' 'private tk2dTiledSprite ResolveDefaultChainLightningVfxSprite'
    Slice $m 'private tk2dBaseSprite ResolvePlayerMeshSprite' 'private static void ApplyLocalMeshTopologyLod'
    Slice $m 'private static readonly FieldInfo StraightReflection' 'private bool HandleTransportPlayerMesh'
    Slice $m 'private bool HandlePlayerMesh(byte[] packet' 'private void RelayPlayerMeshPacket'
    Slice $m 'private void ForgetLocalPlayerMesh' 'private void ForgetDestroyedPlayerShot'
    Slice $m 'private void ForgetReusedPlayerMeshes' 'private static long MeshWireSignature'
    # Exclude local scheduling and transport, not the expiry sweep or upload queue.
    'private void Pump(float dt) {'
    Slice $m '// 10Hz expiry sweep' '// Remote beam dispersal particles'
    '}'
    $clearMesh = [regex]::Matches($m,'(?ms)^        private void ClearPlayerMeshState\(\)\s*\{.*?^        \}')
    if ($clearMesh.Count -ne 1) { throw 'Expected one actual mesh teardown' }
    $clearMesh[0].Value
    Slice $s 'private static readonly HashSet<BeamController> shadowBeams' 'private static bool IsDeadShadowProjectile'
    # Keep the rig and real beam state, but not the Peer input queue or ObservePrimary.
    Slice $s 'private sealed class ShadowPeerRig' 'private struct PendingPrimary'
    'private sealed class PrimaryInbox {}' # Type only for ShadowPeerRig.primarySource.
    Slice $s 'private readonly Dictionary<int, ShadowPeerRig> shadowPeers' 'internal static bool IsShadowPlayer'
    Slice $s 'private static void ForceDestroyShadowBeamRecursive' 'private static bool HasLiveActiveBeam'
    Slice $guns 'internal const ushort NoRemoteGun' '// 12 bytes:'
    foreach ($name in 'ToWireGunId','FromWireGunId','ResolveWireGun') {
        $live = [regex]::Matches($m,'(?ms)^        private [^\r\n]+ '+[regex]::Escape($name)+'\([^\r\n]*\)\s*\{.*?^        \}')
        if ($live.Count -ne 1) { throw "Missing or ambiguous live beam weapon adapter: $name" }
        $live[0].Value
    }
    Slice $m 'private static bool ProvenTrailBeamChild' 'public static void PlayerTrailStarted'
    Slice $shots 'private static void ReadLocalPlayerShot' '// #246：sourceMillis'
    ([regex]::Match($shots,'(?ms)^        private sealed class PlayerShot\s*\{.*?^        \}')).Value
    Slice $shots 'private struct LinearShotModel' 'private static readonly Dictionary<Type, System.Reflection.FieldInfo>'
    foreach ($field in 'PlayerShotTerminalReplay', 'playerShotBodyRenderers', 'localPlayerShots') {
        $decl = [regex]::Matches($shots,'(?m)^        private [^\r\n]+ '+$field+' = [^;]+;')
        if ($decl.Count -ne 1) { throw "Missing or ambiguous shot field: $field" }
        $decl[0].Value
    }
    $capacity = ReadText (Resolve-EtgmSrc 'EtgMultiplayerPlayerShotProduction.cs')
    $limit = [regex]::Matches($capacity,'internal const int PlayerShotLocalCapacity = [0-9]+;')
    if ($limit.Count -ne 1) { throw 'Missing actual player shot capacity' }
    $limit[0].Value
    Slice $shots 'private static ulong PlayerShotKey' 'private NetworkProjectile DescribeGunShot'
    Slice $shots 'private Projectile ResolvePlayerShotPrefab' 'private NetworkProjectile DescribePlayerShot'
    Slice $f 'private sealed class NetworkProjectile' '#if !PR14_CANDIDATE'
    Slice $f 'private readonly Dictionary<ulong,PlayerShot> teammateShots' 'internal sealed class Peer'
    Slice $f 'private static byte[] MakeEndsPacket' 'private static int totalChecks'
) -join [Environment]::NewLine
$fixture = @'
namespace EtgMultiplayer {
using Stopwatch = System.Diagnostics.Stopwatch;
static class WireProtocol { /*CONSTANTS*/ }
// Wire and local IDs deliberately differ.
class CompatPickupWireMap {
    public int ToWirePickupId(int id,bool gun) { return id + 100; }
    public int FromWirePickupId(int id,bool gun=false) { return id>100 && id<110 ? id-100 : -1; }
    public object ShadowGun(int id) { return PickupObjectDatabase.GetById(id); }
}
class EtgMultiplayerPlugin {
    // Opaque fields of PlayerShot that the sampled pose path never reads.
    private class ProjectileMotionHistory {} private struct SourceSampleClock {}
    private class ReplaySpriteMesh {} private class PlayerShotAfterImage {}
    // Session/authority port supplied by this two-role offline scene.
    private sealed class BeamScope {
        internal readonly object Lifetime=new object(); internal Guid Session=Guid.NewGuid();
        internal uint Epoch=1,binding=1; internal int Slot,Floor=1; internal bool Client,Blocked;
        internal uint LocalBinding() { return binding; }
    }
    private readonly BeamScope ShotLeasePort=new BeamScope();
    private bool LocalVitalsReady(){return GameManager.Instance!=null && GameManager.Instance.PrimaryPlayer!=null;}
    const int MaxPeers=3;
    const uint Magic=WireProtocol.Magic;
    const byte ProtocolRevision=WireProtocol.Revision;
    static EtgMultiplayerPlugin Instance;
    static FieldInfo HammerOwnerField, HammerProjectileField;
    sealed class Operations { public ushort PrimaryId, SecondaryId; public Operations operationReplay {get{return this;}} }
    readonly Operations weaponsState=new Operations();
    bool IsClient, sessionStarted=true, perfP2Patched, shadowSafe=true;
    byte mySlot=1, descriptionKind;
    bool mismatchedTemplate;
    int myFloor=1, hostFloorCounter=1, currentEnvelopeBinding;
    long PerfP2MeshForgets;
    struct SteamSocketSend {}
    readonly Dictionary<Projectile,int> firedShotSources = new Dictionary<Projectile,int>();
    readonly CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
    bool TryPlayerShotOwner(int slot,int floor,int binding,out PlayerShotOwnerLease lease) {
        lease=new PlayerShotOwnerLease { slot=slot }; return true;
    }
    bool CanCreateEnemyDummies() { return true; }
    static bool IsFinite(float v) { return CompatBeamMeshCodec.IsFinite(v); }
    float SampleArrivalTime() { return Time.unscaledTime; }
    bool ShadowDrawsPlayerShot(PlayerController pc,Projectile p) { return shadowSafe; }
    bool IsShadowProjectile(Projectile p) { return false; }
    void PerfP2ForgetTrailSprites(Projectile p) {}
    void LogBoth(string msg) {}
    tk2dTiledSprite ResolveDefaultChainLightningVfxSprite() { return null; }
    int PlayerShotSourceId(Projectile p) { return p.beam.Gun.PickupObjectId; }
    NetworkProjectile DescribePlayerShot(Projectile p) {
        return descriptionKind==3 ? null :
            new NetworkProjectile { kind=descriptionKind, template=ToWireGunId(mismatchedTemplate ? 2 : PlayerShotSourceId(p)) };
    }
    Projectile ResolveProjectilePrefab(NetworkProjectile p,object owner) { return ResolvePlayerShotPrefab(p); }
    class RemoteDispersalParticleEmitter {
        public void Clear() {}
        public void TryEmitDestructionBurst(EtgMultiplayerPlugin p,Projectile prefab,Vector3 origin,Vector3[] v,int n,float age) {}
        public void TryEmitGenericDestructionBurst(EtgMultiplayerPlugin p,CompatBeamMeshFrame f,float age) {}
    }
    /*PATHS*/
    static void Check(bool ok,string reason) { if (!ok) throw new Exception(reason); }
    static readonly Color32 tint = new Color32(43,73,91,129);
    static void Prepare(tk2dBaseSprite sprite, string property) {
        Material m=new Material(Shader.Find("Sprites/Default"));
        if (property=="_OverrideColor") m.SetColor("_TintColor",new Color32(1,2,3,4));
        if (property!=null) m.SetColor(property,tint);
        sprite.renderer.sharedMaterial=m;
        sprite.renderer.sortingLayerName="Player";
        Mesh mesh=sprite.filter.sharedMesh;
        for(int i=0;i<4;i++) {
            mesh.vertices[i]=new Vector3((i&1)*2f,(i>>1)*.25f,0);
            mesh.uv[i]=new Vector2(i&1,i>>1);
            mesh.colors32[i]=Color.white;
        }
    }
    static BeamController Beam(int type, Gun gun, string property) {
        Projectile p=new Projectile { Owner=GameManager.Instance.PrimaryPlayer };
        tk2dTiledSprite body=(tk2dTiledSprite)p.sprite;
        tk2dBaseSprite child=new tk2dBaseSprite();
        Prepare(body,property); Prepare(child,property);
        // Deliberately identical collection, sprite ID and material; child even comes first.
        p.SetChildSprites(child,body);
        if(type==1) p.beam=new RaidenBeamController { m_sprite=body, ImpactRenderer=child };
        if(type==2) p.beam=new ReverseBeamController { m_sprite=body, ImpactRenderer=child };
        if(type==3) p.beam=new BasicBeamController { m_beamSprite=body };
        p.beam.Owner=p.Owner; p.beam.projectile=p; p.beam.Gun=gun; p.beam.gameObject=p.gameObject;
        return p.beam;
    }
    static bool Visible(BeamController beam) { return beam.projectile.sprite.renderer.enabled; }
    static tk2dBaseSprite Child(BeamController beam) {
        return beam.projectile.GetComponentsInChildren<tk2dBaseSprite>(true)[0];
    }
    static BeamController Native(Gun gun, int type) {
        BeamController beam=Beam(type,gun,null);
        if(gun.ActiveBeams==null) gun.ActiveBeams=new List<ModuleShootData>();
        gun.ActiveBeams.Add(new ModuleShootData { beam=beam });
        shadowBeams.Add(beam);
        shadowBeamSourceGunIds.Add(beam,gun.PickupObjectId);
        return beam;
    }
    Gun source;
    BeamController native, second, initiallyOff, wrongType, otherGun, otherPeer, basic;
    int model;
    void Setup(int type) {
        Instance=this; Time.unscaledTime=1f; model=type;
        GameManager.Instance.PrimaryPlayer=new PlayerController();
        source=new Gun(1);
        Projectile prefab=Beam(type,source,null).projectile;
        source.singleModule.projectiles.Add(prefab);
        source.singleModule.chargeProjectiles=new List<ProjectileModule.ChargeProjectile> {
            new ProjectileModule.ChargeProjectile { Projectile=prefab }
        };
        prefab.sprite.Collection.spriteDefinitions[0].uvs=prefab.sprite.filter.sharedMesh.uv;
        PickupObjectDatabase.Instance=new PickupObjectDatabase();
        PickupObjectDatabase.Instance.Objects.Add(null);
        PickupObjectDatabase.Instance.Objects.Add(source);
        Gun active=new Gun(1), secondary=new Gun(2), peer2=new Gun(1);
        shadowPeers[1]=new ShadowPeerRig { activeGun=active, activeGunId=1, secondaryGun=secondary, secondaryGunId=2 };
        shadowPeers[2]=new ShadowPeerRig { activeGun=peer2, activeGunId=1 };
        native=Native(active,type);
        second=Native(active,type);
        initiallyOff=Native(active,type);
        initiallyOff.projectile.sprite.renderer.enabled=false;
        wrongType=Native(active,type==1 ? 2 : 1);
        otherGun=Native(secondary,type);
        otherPeer=Native(peer2,type);
        basic=Native(active,3);
    }
    void State(bool hidden,string stage) {
        Check(Visible(native)==!hidden && Visible(second)==!hidden,stage+": body");
        Check(!Visible(initiallyOff),stage+": pre-disabled");
        Check(Visible(wrongType) && Visible(otherGun) && Visible(otherPeer),stage+": type/gun/slot isolation");
        Check(Visible(basic) && Child(native).renderer.enabled && Child(second).renderer.enabled,stage+": basic/child");
    }
    BeamController Capture(byte kind,string property) {
        descriptionKind=kind;
        BeamController local=Beam(model,source,property);
        RegisterLocalBeamImmediate(local,false);
        DiscoverLocalPlayerMeshesFromRegistry(false);
        return local;
    }
    byte[] Build(tk2dBaseSprite sprite, int expectedFlags, bool visible) {
        LocalPlayerMesh local=localPlayerMeshes[sprite.filter];
        Check(ReadLocalPlayerMesh(sprite.filter,local),"real mesh read");
        PlayerMeshFrame f=local.frame;
        Check(f.flags==expectedFlags,"capture flags: "+f.flags+" vs "+expectedFlags);
        if(!visible) f.flags=(byte)(f.flags & ~1);
        f.shot.sequence++;
        IsClient=true;
        byte[] packet=BuildPlayerMeshPacket(f,0,f.vertexCount,local);
        IsClient=false;
        Check(packet!=null && packet[22]==f.flags && BitConverter.ToUInt16(packet,16)==101,"encoded flags or wire gun");
        return packet;
    }
    uint Receive(byte[] packet, byte kind) {
        Check(packet[20]==kind && packet.Length==(kind==4 ? 80 : 120),"wrong path: "+packet[20]);
        uint id=BitConverter.ToUInt32(packet,8);
        PlayerShotOwnerLease lease;
        Check(HandlePlayerMesh(packet,out lease) && lease!=null,"decode and commit");
        if(kind<=2) {
            PlayerMeshFrame f=teammateMeshes[PlayerShotKey(1,id)].frame;
            Check(f.flags==packet[22] && f.shot.template==101,"standard flag loss");
            if((f.flags&12)!=0) Check(f.tint.Equals(tint),"standard material loss");
        } else {
            CompatBeamMeshFrame f;
            Check(genericBeamReceiver.TryGetActiveFrame(1,id,out f) && f.Header.Flags==packet[22]
                && f.Header.WireGunId==101,"generic flag loss");
            if((f.Header.Flags&12)!=0) Check(f.Header.TintR==tint.r && f.Header.TintA==tint.a,"generic material loss");
        }
        ReturnPacketBuffer(packet);
        return id;
    }
    void End(uint id) {
        PlayerShotOwnerLease lease;
        Check(HandlePlayerMeshEnds(MakeEndsPacket(1,id),out lease),"mesh end");
    }
    void Reset() {
        ClearPlayerMeshState();
        Check(primaryBeamMeshes.Count==0 && hiddenShadowPrimaryBeams.Count==0,"registration leak");
        shadowBeams.Clear(); shadowBeamSourceGunIds.Clear();
    }
    void ImpactOwnership(int type,byte kind) {
        Setup(type);
        GameManager.Instance.PrimaryPlayer.CurrentGun=source;
        BeamController local=Capture(kind,null);
        source.RuntimeModuleData.Add(source.singleModule,new ModuleShootData {beam=local});
        ShadowPeerRig rig=shadowPeers[1];
        rig.activeGun.RuntimeModuleData.Add(rig.activeGun.singleModule,rig.activeGun.ActiveBeams[0]);
        weaponsState.PrimaryId=rig.primaryBeamOperation=7;
        tk2dBaseSprite child=Child(local);
        tk2dBaseSprite muzzle=new tk2dBaseSprite(), shadowMuzzle=new tk2dBaseSprite();
        Prepare(muzzle,null);
        local.projectile.SetChildSprites(child,local.projectile.sprite,muzzle);
        native.projectile.SetChildSprites(Child(native),native.projectile.sprite,shadowMuzzle);
        DiscoverLocalPlayerMeshesFromRegistry(false);
        byte[] plain=Build(muzzle,3,true);
        Check(AttachBeamImpact(localPlayerMeshes[muzzle.filter],plain)==plain && plain[20]==kind,"muzzle tagged as impact");
        ReturnPacketBuffer(plain);
        byte[] packet=AttachBeamImpact(localPlayerMeshes[child.filter],Build(child,3,true));
        uint id=BitConverter.ToUInt32(packet,8);
        uint sequence=0;
        Action<uint> submit=delegate(uint meshId) {
            WriteMeshUInt32(packet,8,meshId);
            WriteMeshUInt32(packet,12,++sequence);
            PlayerShotOwnerLease lease;
            Check(packet[20]==6 && HandlePlayerMesh(packet,out lease) && lease!=null,"impact accepted");
        };
        submit(id);
        Pump(0f); State(false,"unpaired impact");
        Renderer remote=MeshRenderer.latest;
        uint bodyId=Receive(Build(local.projectile.sprite,19,true),kind);
        Pump(0f); SyncShadowPrimaryBeams(1);
        Check(!Child(native).renderer.enabled && Child(second).renderer.enabled && shadowMuzzle.renderer.enabled,"exact module only");
        Child(native).renderer.enabled=true;
        Check(!BeforeShadowBeamDraw(native) && !Child(native).renderer.enabled,"native re-enable blocked");
        ulong key=PlayerShotKey(1,id);
        const int offset=CompatBeamMeshWire.ImpactOffset;
        packet[offset+2]=1; submit(id); Pump(0f); SyncShadowPrimaryBeams(1); State(true,"different hand");
        packet[offset+2]=0; packet[offset+3]=1; submit(id); Pump(0f); SyncShadowPrimaryBeams(1); State(true,"different module");
        packet[offset+3]=0; WriteMeshUInt32(packet,offset+4,bodyId+100); submit(id); Pump(0f);
        SyncShadowPrimaryBeams(1); State(true,"wrong root");
        WriteMeshUInt32(packet,offset+4,bodyId); submit(id); Pump(0f);
        rig.primaryBeamOperation=8; SyncShadowPrimaryBeams(1); State(true,"different operation");
        rig.primaryBeamOperation=7; SyncShadowPrimaryBeams(1);
        Check(!Child(native).renderer.enabled,"resume same operation");
        uint duplicate=id+200;
        submit(duplicate); Pump(0f); State(true,"ambiguous first draw");
        Renderer rival=MeshRenderer.latest;
        rival.enabled=false; SyncShadowPrimaryBeams(1);
        Check(!Child(native).renderer.enabled,"only one drawable match");
        rival.enabled=true;
        Check(BeforeShadowBeamDraw(native),"late duplicate must not suppress native draw");
        State(true,"ambiguous late draw restores old renderer");
        packet[offset+2]=1; submit(id); Pump(0f);
        Check(!BeforeShadowBeamDraw(native),"older competing receipt moved to another hand");
        packet[offset+2]=0; submit(id); Pump(0f);
        State(true,"returned rival restores ambiguity");
        End(duplicate); SyncShadowPrimaryBeams(1);
        Check(!Child(native).renderer.enabled && shadowMuzzle.renderer.enabled,"unique after rival ended");
        Gun gun=rig.activeGun;
        ProjectileModule extra=new ProjectileModule();
        gun.RawSourceVolley=new ProjectileVolleyData { projectiles=new List<ProjectileModule> { gun.singleModule, extra } };
        gun.RuntimeModuleData.Add(extra,gun.ActiveBeams[1]);
        uint sibling=id+201;
        packet[offset+3]=1; submit(sibling); Pump(0f);
        Check(!BeforeShadowBeamDraw(native) && !BeforeShadowBeamDraw(second),"two distinct module owners");
        gun.RuntimeModuleData[extra]=gun.ActiveBeams[0];
        Check(BeforeShadowBeamDraw(native) && BeforeShadowBeamDraw(second),"ambiguous or detached module");
        State(true,"module remap releases old renderers");
        gun.RuntimeModuleData[extra]=gun.ActiveBeams[1];
        SyncShadowPrimaryBeams(1);
        Check(!Child(native).renderer.enabled && !Child(second).renderer.enabled,"module owners rebound");
        packet[offset+1]=(byte)(3-type); submit(sibling); Pump(0f);
        Check(BeforeShadowBeamDraw(second) && Child(second).renderer.enabled && !BeforeShadowBeamDraw(native),"controller group changed");
        packet[offset+1]=(byte)type; packet[offset+3]=0;
        WriteMeshShort(packet,offset+8,8); submit(sibling); Pump(0f);
        Check(!BeforeShadowBeamDraw(native),"other operation is not a rival");
        WriteMeshShort(packet,offset+8,7); submit(sibling); Pump(0f);
        State(true,"rekey joins competing route");
        End(sibling); SyncShadowPrimaryBeams(1);
        Check(!BeforeShadowBeamDraw(native),"surviving route after end");
        Mesh mesh=remote.gameObject.GetComponent<MeshFilter>().sharedMesh;
        Material material=remote.sharedMaterial;
        remote.sharedMaterial=null;
        Check(BeforeShadowBeamDraw(native) && Child(native).renderer.enabled,"lost material");
        remote.sharedMaterial=material; SyncShadowPrimaryBeams(1);
        Check(!Child(native).renderer.enabled,"material restored");
        remote.gameObject.activeInHierarchy=false;
        Check(BeforeShadowBeamDraw(native) && Child(native).renderer.enabled,"inactive impact");
        remote.gameObject.activeInHierarchy=true; SyncShadowPrimaryBeams(1);
#if !BEAM_BASELINE
        int[] triangles=mesh.triangles;
        mesh.triangles=new int[0];
        Check(BeforeShadowBeamDraw(native) && Child(native).renderer.enabled,"lost indexed geometry");
        mesh.triangles=triangles; SyncShadowPrimaryBeams(1);
        Check(!Child(native).renderer.enabled,"geometry restored");
        submit(id);
        Check(BeforeShadowBeamDraw(native) && Child(native).renderer.enabled,"new sequence not uploaded");
        Pump(0f); SyncShadowPrimaryBeams(1);
        Check(!Child(native).renderer.enabled,"uploaded sequence resumes");
#endif
        BindImpactRenderer(key,sequence+1,remote,mesh);
        Check(BeforeShadowBeamDraw(native) && Child(native).renderer.enabled && beamImpacts.Count==0,"stale renderer binding");
        submit(id); Pump(0f);
        Check(!Child(native).renderer.enabled && shadowMuzzle.renderer.enabled,"rebind after stale sequence");
        End(id); SyncShadowPrimaryBeams(1); State(true,"impact end restores child");
        Check(beamImpacts.Count==0,"impact lease released");
        submit(id+202); Pump(0f);
        Check(!BeforeShadowBeamDraw(native),"replacement lease");
        Time.unscaledTime=2f; Receive(Build(local.projectile.sprite,19,true),kind); Pump(1f);
        Time.unscaledTime=2.5f; Pump(.5f);
        Check(beamImpacts.Count==0 && BeforeShadowBeamDraw(native),"expired impact");
        State(true,"body outlives impact");
        submit(id+203); Pump(0f);
        Check(!BeforeShadowBeamDraw(native),"replacement after expiry");
        RetirePlayerMeshes(1); State(false,"retired slot");
        Check(beamImpacts.Count==0,"retired impact");
        Receive(Build(local.projectile.sprite,19,true),kind); Pump(0f);
        submit(id); Pump(0f);
        Check(!BeforeShadowBeamDraw(native),"reuse slot and mesh id");
        End(bodyId); State(false,"body ended");
        ClearPlayerMeshState(); State(false,"cleared slot");
        Check(beamImpacts.Count==0,"clear impact");
        ReturnPacketBuffer(packet);
        Reset();
    }
    void RoundTrip(int type,byte kind,string property) {
        Setup(type);
        BeamController local=Capture(kind,property);
        tk2dBaseSprite body=local.projectile.sprite, child=Child(local);
        int flags=3 | (property=="_OverrideColor" ? 4 : property=="_TintColor" ? 8 : 0);
        uint childId=Receive(Build(child,flags,true),kind);
        Pump(0f);
        State(false,"child only");
        uint mainId=Receive(Build(body,flags|16,true),kind);
        State(false,"queued, not rendered");
        Pump(0f);
        State(true,"body and child");
        Check(mainId!=childId,"unique IDs");
        Receive(Build(body,flags|16,true),kind); Pump(0f);
        Receive(Build(body,flags|16,false),kind); Pump(0f);
        State(false,"hidden flag clears repeated registration");
        Receive(Build(body,flags|16,true),kind); Pump(0f);
        State(true,"re-enabled");
        localBeamRegistry[local].isSubBeam=true;
        DiscoverLocalPlayerMeshesFromRegistry(false);
        Receive(Build(body,flags,true),kind); Pump(0f);
        State(false,"no primary marker on reused sub-beam");
        localBeamRegistry[local].isSubBeam=false;
        DiscoverLocalPlayerMeshesFromRegistry(false);
        Receive(Build(body,flags|16,true),kind); Pump(0f);
        State(true,"reclassified");
        Time.unscaledTime=2f;
        Receive(Build(child,flags,true),kind); Pump(1f);
        Time.unscaledTime=2.25f; Pump(.25f);
        State(true,"at 1.25s");
        shadowPeers[1].activeGun.ActiveBeams.RemoveAt(0); // detached before the expiry sweep
        Time.unscaledTime=2.375f; Pump(.125f);
        State(false,"first expired sweep, child still active");
        if(kind==3) {
            CompatBeamMeshFrame f;
            Check(genericBeamReceiver.ActiveCount==1 && genericBeamReceiver.TryGetActiveFrame(1,childId,out f),
                "generic child expired early");
        } else {
            Check(teammateMeshes.Count==1 && teammateMeshes[PlayerShotKey(1,childId)].renderer.enabled,
                "standard child expired early");
        }
        End(childId);
        Reset();
    }
    void Multiple(int type) {
        Setup(type);
        // L3 can supply pixels from a different gun. That must not change beam identity.
        Gun foreign=new Gun(0);
        Projectile decoy=Beam(type==1 ? 2 : 1,foreign,null).projectile;
        decoy.sprite.Collection=new tk2dSpriteCollectionData();
        decoy.sprite.Collection.spriteDefinitions[0].uvs=decoy.sprite.filter.sharedMesh.uv;
        foreign.singleModule.projectiles.Add(decoy);
        PickupObjectDatabase.Instance.Objects[0]=foreign;
        source.singleModule.projectiles[0].sprite.Collection.spriteDefinitions[0].uvs=null;
        BeamController a=Capture(1,"_TintColor"), b=Capture(3,"_OverrideColor");
        uint one=Receive(Build(a.projectile.sprite,27,true),1); Pump(0f);
        uint two=Receive(Build(b.projectile.sprite,23,true),3); Pump(0f);
        State(true,"mixed paths");
        Check(primaryBeamMeshes[PrimaryBeamKey(1,1,(byte)type)].Count==2,"distinct mesh IDs");
        End(one); End(one);
        State(true,"one reference left after duplicate ends");
        End(two);
        State(false,"last generic end");
        BeamController c=Capture(1,null), d=Capture(3,null);
        Receive(Build(c.projectile.sprite,19,true),1); Pump(0f);
        uint fourth=Receive(Build(d.projectile.sprite,19,true),3); Pump(0f);
        End(fourth);
        State(true,"standard reference left");
        RetirePlayerMeshes(1);
        State(false,"retire slot");
        Receive(Build(c.projectile.sprite,19,true),1); Pump(0f);
        Receive(Build(d.projectile.sprite,19,true),3); Pump(0f);
        State(true,"slot reused");
        Reset();
        State(false,"clear both paths");
    }
    void AmbiguousAtlas(int type) {
        Setup(type);
        // The other controller wins the atlas lookup, not ownership of the mesh.
        Projectile first=Beam(type==1 ? 2 : 1,source,null).projectile;
        first.sprite.Collection=source.singleModule.projectiles[0].sprite.Collection;
        source.singleModule.projectiles.Insert(0,first);
        BeamController local=Capture(3,null);
        uint id=Receive(Build(local.projectile.sprite,19,true),3); Pump(0f);
        GenericBeamAtlasEntry atlas;
        Check(genericBeamAtlasCache.TryGetValue(101UL<<16,out atlas) && atlas.SourcePrefab==first,
            "expected same-gun shared atlas hit");
        State(false,"ambiguous same-gun primary types");
        Check(primaryBeamMeshes.Count==0,"ambiguous primary registered");
        End(id);
        Reset();
    }
    void LateAndDestroy(int type) {
        Setup(type);
        ShadowPeerRig rig=shadowPeers[1];
        shadowPeers.Remove(1);
        source.singleModule.projectiles[0].sprite.Collection.spriteDefinitions[0].uvs=null;
        Gun unrelated=new Gun(2);
        unrelated.singleModule.projectiles.Add(Beam(type==1 ? 2 : 1,unrelated,null).projectile);
        PickupObjectDatabase.Instance.Objects.Add(unrelated);
        mismatchedTemplate=true;
        BeamController local=Capture(1,"_TintColor");
        Receive(Build(local.projectile.sprite,27,true),3); Pump(0f);
        State(false,"no shadow yet");
        shadowPeers[1]=rig;
        SyncShadowPrimaryBeams(1);
        State(true,"late shadow, white fallback");
        ForceDestroyShadowGunBeams(rig.activeGun);
        Check(native.visibleAtDestroy && second.visibleAtDestroy && !initiallyOff.visibleAtDestroy,
            "restore before destroy");
        State(false,"cease");
        Reset();
    }
    void Basic(byte kind) {
        Setup(3);
        BeamController local=Capture(kind,"_TintColor");
        Check(localPlayerMeshes.Count==0,"shadow-safe Basic bypass");
        shadowSafe=false; DiscoverLocalPlayerMeshesFromRegistry(false);
        uint id=Receive(Build(local.projectile.sprite,11,true),kind==3 ? (byte)4 : kind);
        Pump(0f); State(false,"Basic");
        Check(primaryBeamMeshes.Count==0,"Basic registered");
        End(id);
        Reset();
    }
#if BEAM_PROBE
    static int examined;
    struct Lookup {
        public ulong group, expected;
        public BeamController beam;
        public byte hand;
        public ushort operation;
    }
    void MeasureImpacts(int count) {
        Setup(1);
        GameManager.Instance.PrimaryPlayer.CurrentGun=source;
        BeamController local=Capture(1,null);
        source.RuntimeModuleData.Add(source.singleModule,new ModuleShootData {beam=local});
        weaponsState.PrimaryId=7;
        tk2dBaseSprite child=Child(local);
        byte[] packet=AttachBeamImpact(localPlayerMeshes[child.filter],Build(child,3,true));
        const int offset=CompatBeamMeshWire.ImpactOffset;
        Lookup[] lookups=new Lookup[count];
        Gun gun=null;
        PlayerShotOwnerLease lease;
        for(int index=0;index<count;index++) {
            packet[5]=(byte)(1+index/32);
            if(index%32==0) {
                byte[] body=Build(local.projectile.sprite,19,true);
                body[5]=packet[5];
                Check(HandlePlayerMesh(body,out lease) && lease!=null,"probe body");
                ReturnPacketBuffer(body);
            }
            WriteMeshUInt32(packet,8,(uint)(100+index));
            packet[offset+2]=(byte)((index/8)%2);
            packet[offset+3]=(byte)(index%8);
            ushort operation=(ushort)(7+(index/16)%2);
            WriteMeshShort(packet,offset+8,operation);
            Check(HandlePlayerMesh(packet,out lease) && lease!=null,"probe receipt");
            if(index%8==0) {
                gun=new Gun(1);
                if(count>1) gun.RawSourceVolley=new ProjectileVolleyData {projectiles=new List<ProjectileModule>()};
            }
            BeamController beam=Native(gun,1);
            ProjectileModule module=count==1 ? gun.singleModule : new ProjectileModule();
            if(count>1) gun.Volley.projectiles.Add(module);
            gun.RuntimeModuleData.Add(module,gun.ActiveBeams[index%8]);
            lookups[index]=new Lookup {group=PrimaryBeamKey(packet[5],1,1),beam=beam,hand=packet[offset+2],
                operation=operation,expected=PlayerShotKey(packet[5],(uint)(100+index))};
        }
        ReturnPacketBuffer(packet);
        while(dirtyRemoteMeshQueue.Count>0) Pump(0f);
        Check(beamImpacts.Count==count,"probe population");
        Func<long> allocated=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
            typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes));
        for(int warm=0;warm<2048;warm++) {
            Lookup hit=lookups[warm%count];
            Check(ImpactFor(hit.group,hit.beam.Gun,hit.beam,hit.hand,hit.operation)==hit.expected,"warm hit");
        }
        const int iterations=100000;
        for(int round=1;round<=5;round++) {
            examined=0;
            long start=Stopwatch.GetTimestamp(), before=allocated();
            for(int sample=0;sample<iterations;sample++) {
                Lookup hit=lookups[sample%count];
                Check(ImpactFor(hit.group,hit.beam.Gun,hit.beam,hit.hand,hit.operation)==hit.expected,"measured hit");
            }
            long bytes=allocated()-before, elapsed=Stopwatch.GetTimestamp()-start;
            Console.WriteLine("receipts={0} round={1} probes/hit={2} allocated={3}B ns/hit={4:F1}",
                count,round,examined/iterations,bytes,elapsed*1e9/Stopwatch.Frequency/iterations);
            Check(bytes==0,"steady impact lookup allocated");
#if BEAM_BASELINE
            Check(examined==iterations*count,"unexpected baseline scan");
#else
            Check(examined==iterations,"unrelated receipt examined");
#endif
        }
        Reset();
    }
#endif
    static int Main() {
        try { Run(); return 0; }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
    }
    static void Run() {
        for(int type=1;type<=2;type++) {
            for(byte kind=1;kind<=3;kind++) {
                new EtgMultiplayerPlugin().ImpactOwnership(type,kind);
                foreach(string property in new string[] {null,"_OverrideColor","_TintColor"})
                    new EtgMultiplayerPlugin().RoundTrip(type,kind,property);
            }
            new EtgMultiplayerPlugin().Multiple(type);
            new EtgMultiplayerPlugin().AmbiguousAtlas(type);
            new EtgMultiplayerPlugin().LateAndDestroy(type);
            Console.WriteLine("PASS "+(type==1 ? "Raiden" : "Reverse")+
                ": 1/2/3, color flags, child, muzzle, multi-module, ambiguity, rekey, visibility, expiry, mixed IDs, ambiguous atlas, retire/clear, late shadow, cease");
        }
        new EtgMultiplayerPlugin().Basic(1);
        new EtgMultiplayerPlugin().Basic(3);
        Console.WriteLine("PASS Basic: original shadow routing, standard + compact, no suppression");
#if BEAM_PROBE
        new EtgMultiplayerPlugin().MeasureImpacts(1);
        new EtgMultiplayerPlugin().MeasureImpacts(64);
#endif
    }
}
}
'@
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc -PathType Leaf)) { throw '.NET Framework C# 5 compiler required' }
$scratch = Join-Path (Get-Item -LiteralPath $ScratchRoot).FullName ('beam2400_' + [Guid]::NewGuid().ToString('N'))
$source = Join-Path $scratch 'Beam2400.cs'
$exe = Join-Path $scratch 'Beam2400.exe'
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
New-Item -ItemType Directory -Path $scratch | Out-Null
CheckPath $scratch
try {
    $env:TEMP = $env:TMP = $scratch
    $body = $engine + (ReadText (Resolve-EtgmSrc 'EtgMultiplayerTeamEntryWire.cs')) + (ReadText (Resolve-EtgmSrc 'EtgMultiplayerCompatShotShellWire.cs')) + $fixture.Replace('/*CONSTANTS*/',$constants).Replace('/*PATHS*/',$paths)
    $versions = [ordered]@{ behavior = $impactSource }
    if ($Baseline) {
        $root = Split-Path $src
        $revision = git -C $root rev-parse --verify --end-of-options "$Baseline^{commit}"
        if ($LASTEXITCODE) { throw "Unknown beam baseline: $Baseline" }
        $versions.baseline = (git -C $root show "${revision}:src/Presentation/EtgMultiplayerBeamImpact.cs") -join "`n"
        if ($LASTEXITCODE) { throw 'Missing baseline beam source' }
        $versions.candidate = $impactSource
    }
    foreach ($version in $versions.Keys) {
        $impact = Slice $versions[$version] 'private struct ImpactReceipt' ([char]10 + '    }' + [char]10 + '}')
        $defines = '/define:BEAM_BEHAVIOR'
        if ($version -ne 'behavior') {
            $defines = '/define:BEAM_PROBE'
            if ($version -eq 'baseline') { $defines += ',BEAM_BASELINE' }
            $lookup = Slice $impact 'private ulong ImpactFor(' 'private static bool BeforeShadowBeamDraw('
            $read = 'ImpactReceipt impact = '
            if ([regex]::Matches($lookup,$read).Count -ne 1) { throw 'Expected one receipt read in ImpactFor' }
            $impact = $impact.Replace($lookup,$lookup.Replace($read,"examined++; $read"))
        }
        [IO.File]::WriteAllText($source,$body.Replace('/*IMPACT*/',$impact),[Text.Encoding]::UTF8)
        & $csc /nologo /noconfig /langversion:5 /optimize+ /nowarn:0649,0169,0414 /r:System.dll /r:System.Core.dll $defines "/out:$exe" $source $relay $packet
        if ($LASTEXITCODE) { throw 'Beam 2400 compilation failed' }
        CheckPath $exe
        Write-Output "Shadow impact: $version"
        if ($version -eq 'behavior') {
            & $exe
            if ($LASTEXITCODE) { throw 'Beam 2400 regression failed' }
        } else {
            $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe))
            Write-Output "CLR=$([Environment]::Version) tiered=$env:DOTNET_TieredCompilation pid=$PID"
            if ($assembly.EntryPoint.Invoke($null,@()) -ne 0) { throw "Beam $version probe failed" }
        }
    }
} finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
    CheckPath $ScratchRoot
    CheckPath $scratch
    foreach ($file in $source,$exe) {
        if (Test-Path -LiteralPath $file) { CheckPath $file; [IO.File]::Delete($file) }
    }
    [IO.Directory]::Delete($scratch,$false)
}
