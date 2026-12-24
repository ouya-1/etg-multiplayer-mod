# Offline #2402: exercise the real capture/wire/replay and single + batch ACK members.
# Unity, prefab lookup and transport are doubles. No game, network or mod binaries needed.
param([string]$ScratchRoot = [IO.Path]::GetTempPath())
$ErrorActionPreference = 'Stop'
$repo = (Join-Path $PSScriptRoot '../../..')
function Resolve-EtgmSrc([string]$fileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $repo 'src') -Recurse -File -Force -Filter $fileName)
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}
$source = Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerCompatProjectileImpactVfx.cs') -Raw
$combat = Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerCombat.cs') -Raw
$world = Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerWorld.cs') -Raw
$protocol = Resolve-EtgmSrc 'EtgMultiplayerProtocol.cs'
function Part([string]$text, [string]$from, [string]$to) {
    $a = $text.IndexOf($from, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $from" }
    $b = $text.IndexOf($to, $a, [StringComparison]::Ordinal)
    if ($b -le $a) { throw "Missing $to" }
    $text.Substring($a, $b - $a)
}
$constants = (Select-String -LiteralPath $protocol -Pattern '^\s*public const \w+ (Revision|CompatibilityRevision|Magic|EnvelopeSize|DatagramBudget|MaxInnerPayload|MsgEnemyHitBatchAck) =').Line -join "`n"
$wire = Part $source 'internal static class CompatProjectileImpactVfxKind' 'public partial class EtgMultiplayerPlugin'
$birth = (Part $source 'private readonly Dictionary<GameObject, GameObject> impactShotSources' 'public static IEnumerable<CodeInstruction>') + (Part $source 'public static GameObject SpawnImpactSourceShot' 'public static void CompatProjectileImpactTilePostfix')
$birth=$birth.Replace('public static GameObject SpawnImpactSourceShot','private static GameObject SpawnImpactSourceShot').Replace('public static void CompatProjectileLifecycleResetPrefix','private static void CompatProjectileLifecycleResetPrefix')
$module = Part (Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerPlayerShots.cs')) 'private static bool TryGunShotModule' 'private NetworkProjectile DescribeGunShot'
$state = Part $source 'private readonly CompatProjectileImpactVfxSenderState' 'private void InstallCompatProjectileImpactVfxHooks('
$vfx = Part $source 'private void CaptureCompatProjectileImpactVfx(' 'private static void ReplayCompatMidairPoolVfx('
# Single and batch ACKs share the production ticket scope.
$hitScope = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerCombatHitScopeCore.cs')
$hitFields = ([regex]::Matches($combat, '(?m)^ *private (?:const byte MsgEnemyHitAck|readonly CombatHitScopeCore combatHitScope|readonly Dictionary<uint, PendingEnemyHit> pendingEnemyHits) = [^;]+;')).Value -join "`n"
$tickets = Part $combat 'private const int HitCapacity =' 'private void ClearPendingEnemyHits('
$writers = Part $combat '[System.Runtime.InteropServices.StructLayout(' 'private int hostHitBudget'
$batch = Part $combat 'private static bool ValidateEnemyHitBatchAckPacket(' 'private static bool HitBatchEnabled('
$single = Part $combat 'private static byte[] BuildHitAck(' 'private void TickCombat('
$dispatch = Part $world 'private readonly List<byte[]> nestedHitReceive' 'private bool TryGetClientWorldSender('

$cs = @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace EtgMultiplayer {
static class WireProtocol {
$constants
}
$([regex]::Match((Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerEnemyHitBatchAckWire.cs')),'(?ms)^    internal static class EnemyHitBatchAckWire\r?\n    \{.*?^    \}').Value)
$wire
struct Vector2 {
    public float x,y;
    public Vector2(float x,float y) { this.x=x; this.y=y; }
    public static readonly Vector2 zero=new Vector2();
    public static bool operator ==(Vector2 a,Vector2 b) { return a.x==b.x && a.y==b.y; }
    public static bool operator !=(Vector2 a,Vector2 b) { return !(a==b); }
    public override bool Equals(object o) { return o is Vector2 && this==(Vector2)o; }
    public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
}
struct Vector3 {
    public float x,y,z;
    public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
    public static readonly Vector3 zero=new Vector3(), one=new Vector3(1,1,1);
    public static Vector3 operator +(Vector3 a,Vector3 b) { return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z); }
    public static Vector3 operator -(Vector3 a,Vector3 b) { return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z); }
    public static Vector3 Scale(Vector3 a,Vector3 b) { return new Vector3(a.x*b.x,a.y*b.y,a.z*b.z); }
}
struct Quaternion { public static readonly Quaternion identity=new Quaternion(); }
class Transform { public Vector3 eulerAngles; }
static class Mathf {
    public static float Abs(float x) { return Math.Abs(x); }
    public static float Atan2(float y,float x) { return (float)Math.Atan2(y,x); }
}
class tk2dBaseSprite {
    public enum Anchor { MiddleCenter }
    public Vector3 scale=Vector3.one;
    public bool depthUsesTrimmedBounds;
    public float HeightOffGround;
    public int updates;
    public void UpdateZDepth() { updates++; }
}
class tk2dSprite : tk2dBaseSprite {
    public Vector3 GetRelativePositionFromAnchor(Anchor anchor) { return new Vector3(0.25f,0.75f,0); }
}
class ParticleSystem {
    public GameObject gameObject=new GameObject();
    public static int plays;
    public void Play() { plays++; }
}
class GameObject {
    public string name;
    public tk2dSprite sprite=new tk2dSprite();
    public T GetComponent<T>() where T:class {
        if (typeof(T)==typeof(ParticleSystem)) return new ParticleSystem() as T;
        return sprite as T;
    }
}
static class SpawnManager {
    public static GameObject SpawnProjectile(GameObject prefab,Vector3 p,Quaternion q,bool ignoresPools) { return new GameObject(); }
    public static GameObject SpawnVFX(GameObject prefab,Vector3 p,Quaternion q,bool ignore) {
        return new GameObject { name=prefab.name };
    }
    public static GameObject SpawnParticleSystem(GameObject prefab,Vector3 p,Quaternion q) { return prefab; }
}
class GameActor {}
class PlayerController : GameActor {}
class GameManager {
    public static readonly GameManager Instance=new GameManager();
    public static bool HasInstance=true;
    public PlayerController PrimaryPlayer=new PlayerController();
    public bool IsLoadingLevel;
}
class HealthHaver { public float hp; public float GetCurrentHealth() { return hp; } }
class SpeculativeRigidbody {
    public Vector2 UnitCenter,UnitBottomCenter,Velocity;
    public HealthHaver healthHaver;
    public GameActor gameActor;
}
class Projectile {
    public GameObject gameObject=new GameObject();
    public static float CurrentProjectileDepth=1.25f;
    static int nextID;
    readonly int id=++nextID;
    public int GetInstanceID() { return id; }
    public GameActor Owner=GameManager.Instance.PrimaryPlayer;
    public bool SuppressHitEffects;
    public ProjectileImpactVFXPool hitEffects;
    public ushort source;
    public Gun PossibleSourceGun;
    public Transform transform;
    public tk2dSprite sprite=new tk2dSprite { scale=new Vector3(-1.25f,1.75f,-0.5f) };
    public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody { Velocity=new Vector2(4,-2) };
}
class SharkProjectile : Projectile { public VFXPool enemyNotKilledPool; public ParticleSystem ParticlesPrefab; }
class TigerProjectile : Projectile {}
class ProjectileModule {
    public enum ShootStyle { Single, Charged } public ShootStyle shootStyle;
    public class Charge { public Projectile Projectile; }
    public List<Projectile> projectiles = new List<Projectile>();
    public List<Charge> chargeProjectiles; public Projectile finalProjectile;
    public ProjectileVolleyData finalVolley;
    public Projectile GetCurrentProjectile() { return projectiles[0]; }
}
class ProjectileVolleyData { public List<ProjectileModule> projectiles = new List<ProjectileModule>(); }
class Gun { public int PickupObjectId; public GameActor CurrentOwner;
    public ProjectileModule singleModule; public ProjectileVolleyData RawSourceVolley, alternateVolley;
    public ProjectileVolleyData Volley { get {return RawSourceVolley;} }
    public ProjectileModule DefaultModule { get {return singleModule;} }
}
enum VFXPoolType { None,All,SequentialGroups,RandomGroups,Single }
class VFXObject { public GameObject effect; }
class Played { public GameObject visual; public float? height; public Vector3 position; }
class VFXComplex {
    public delegate GameObject SpawnMethod(GameObject prefab,Vector3 p,Quaternion q,bool ignore);
    public VFXObject[] effects;
    public static readonly List<Played> trace=new List<Played>();
    public void SpawnAtPosition(Vector3 p,float rotation,Transform parent,Vector2? normal,Vector2? velocity,
        float? height=null,bool keepReferences=false,SpawnMethod spawn=null) {
        if (rotation!=0 || parent!=null || keepReferences || normal.Value!=new Vector2(0,1)
            || velocity.Value!=new Vector2(4,-2)) throw new Exception("native impact arguments changed");
        int before=trace.Count;
        foreach (var entry in effects) {
            // Native VFXComplex dereferences each entry but skips a missing prefab.
            if (entry.effect==null) continue;
            var visual=spawn==null ? SpawnManager.SpawnVFX(entry.effect,p,Quaternion.identity,false)
                : spawn(entry.effect,p,Quaternion.identity,false);
            trace.Add(new Played {visual=visual,position=p,height=height});
        }
        if (trace.Count==before) throw new Exception("unplayable group dispatched");
    }
}
class VFXPool {
    public VFXPoolType type=VFXPoolType.Single;
    public VFXComplex[] effects;
    public int picks;
    public VFXComplex GetEffect() {
        if (type==VFXPoolType.None || effects==null || effects.Length==0) return null;
        int draw=picks++;
        // Deterministic draws expose accidental re-selection for either group type.
        return effects[type==VFXPoolType.SequentialGroups || type==VFXPoolType.RandomGroups ? draw%effects.Length : 0];
    }
    public void SpawnAtPosition(Vector3 p,float rot,Transform parent,Vector2 n,Vector2 v,float? height=null,
        bool keepReferences=false,VFXComplex.SpawnMethod spawn=null) {
        var group=GetEffect();
        if (group!=null) group.SpawnAtPosition(p,rot,parent,n,v,height,keepReferences,spawn);
    }
}
class ProjectileImpactVFXPool {
    public bool alwaysUseMidair,HasProjectileDeathVFX=true,suppressHitEffectsIfOffscreen=true;
    public VFXPool enemy,deathEnemy;
    public int deathCallbacks;
    public GameObject SpawnVFXEnemy(GameObject prefab,Vector3 p,Quaternion q,bool ignore) {
        deathCallbacks++;
        return SpawnManager.SpawnVFX(prefab,p,q,ignore);
    }
    public void HandleEnemyImpact(Vector3 p,float a,Transform t,Vector2 n,Vector2 v,bool death) {
        float? h=Projectile.CurrentProjectileDepth==0.8f ? (float?)null : Projectile.CurrentProjectileDepth;
        enemy.SpawnAtPosition(p,a,t,n,v,h);
        if (death && HasProjectileDeathVFX) deathEnemy.SpawnAtPosition(p,a,t,n,v,h,false,SpawnVFXEnemy);
    }
    public void HandleTileMapImpactHorizontal(Vector3 p,float a,Vector2 n,Vector2 v,bool d) { throw new Exception("tile"); }
    public void HandleTileMapImpactVertical(Vector3 p,float h,float a,Vector2 n,Vector2 v,bool d) { throw new Exception("tile"); }
    public void HandleProjectileDeathVFX(Vector3 p,float a,Transform t,Vector2 n,Vector2 v) { throw new Exception("extra death"); }
}
class Peer { public uint originBinding=9; public byte assignedSlot=1; }
struct PeerHandle {}
class PunchoutGunController {}
internal sealed class KillSynergyCollision {}
static class Time { public const float unscaledTime=10f; }
public partial class EtgMultiplayerPlugin {
$state
$birth
$module
    static EtgMultiplayerPlugin Instance;
$hitFields
$tickets
$writers
$single
$batch
$dispatch
$vfx
    const uint Magic=WireProtocol.Magic;
    const byte ProtocolRevision=WireProtocol.Revision;
    const ushort NoRemoteGun=ushort.MaxValue;
    const ushort PlainId=25,SharkId=26,TigerId=27; // Fixture-local IDs.
    readonly bool IsClient,hosting;
    bool sessionStarted=true,settlementPending,settlementFinalized,CheckpointLocalBlocked;
    int shadowEffectDepth,shadowActionDepth,hostFloorCounter=2,myFloor=2,relays;
    uint sessionEpoch=3,currentEnvelopeBinding=9;
    Guid wireSessionId=Guid.NewGuid();
    byte mySlot=1;
    PeerHandle manualPeer;
    readonly Peer peer=new Peer();
    readonly byte[][] envelopeBorrowBuffers=new byte[WireProtocol.MaxInnerPayload+1][];
    readonly List<byte[]> sent=new List<byte[]>();
    readonly Projectile model;
    EtgMultiplayerPlugin(Projectile prefab,bool client=true) { model=prefab; IsClient=client; hosting=!client; }
    bool IsWorldSessionEnvelopeReady() { return true; }
    uint LocalOriginBinding() { return 9; }
    static bool IsFinite(float f) { return !float.IsNaN(f) && !float.IsInfinity(f); }
    static float ImpactVfxNowSeconds() { return Time.unscaledTime; }
    bool IsShadowProjectile(Projectile p) { return false; }
    bool IsShadowPlayer(GameActor a) { return false; }
    bool ShadowDrawsPlayerShot(PlayerController c,Projectile p) { return false; }
    int PlayerShotSourceId(Projectile p) { return p.source; }
    ushort ToWireGunId(int id) { return (ushort)id; }
    Peer PlayerShotPeer(byte slot) { return slot==(IsClient ? 0 : 1) ? peer : null; }
    Gun ResolveWireGun(ushort id) {
        if (model==null || id!=model.source) return null;
        var module=new ProjectileModule(); module.projectiles.Add(model);
        return new Gun {singleModule=module, CurrentOwner=GameManager.Instance.PrimaryPlayer};
    }
    void SendWorldPacket(byte[] data,PeerHandle to) { sent.Add((byte[])data.Clone()); }
    void BroadcastWorldPacket(byte[] data) { sent.Add((byte[])data.Clone()); }
    void RelayWrappedPoseForOrigin(byte[] data,ushort floor,Peer origin) { relays++; }
    void ObserveLifeOrbAck(byte[] data) {}
    void ObservePunchoutAck(byte[] data) {}
    void HandleWorldPacket(byte[] data,PeerHandle from) {
        if (data[4]==MsgEnemyHitAck) HandleEnemyHitAck(data);
        else if (data[4]==WireProtocol.MsgEnemyHitBatchAck) HandleEnemyHitBatchAck(data);
        else throw new Exception("unexpected ACK");
    }
    static byte[] BuildPacket(byte type,byte slot,Vector3 pos) {
        var data=new byte[24];
        WriteCombatUInt32(data,0,Magic);
        data[4]=type; data[5]=slot;
        return data;
    }
    static void ReplayCompatMidairPoolVfx(ProjectileImpactVFXPool pool,Vector3 p,ref CompatProjectileImpactVfxEvent ev,bool early) {
        throw new Exception("unexpected midair");
    }
    static int checks;
    static void Check(bool ok,string label) { checks++; if (!ok) throw new Exception(label); }
    static VFXComplex Effect(string name) {
        return new VFXComplex { effects=new[] {new VFXObject {effect=name==null ? null : new GameObject {name=name}}} };
    }
    static VFXPool Pool(params VFXComplex[] effects) { return new VFXPool {effects=effects}; }
    static ProjectileImpactVFXPool Generic() {
        return new ProjectileImpactVFXPool {enemy=Pool(Effect("hit")),deathEnemy=Pool(Effect("death"))};
    }
    static SharkProjectile Shark() {
        return new SharkProjectile { source=SharkId,ParticlesPrefab=new ParticleSystem(),enemyNotKilledPool=Pool(Effect("live")),
            hitEffects=new ProjectileImpactVFXPool {enemy=Pool(Effect("sharkR"),Effect("sharkL")),deathEnemy=Pool(Effect("extra"))} };
    }
    static TigerProjectile Tiger() {
        return new TigerProjectile { source=TigerId,hitEffects=new ProjectileImpactVFXPool {HasProjectileDeathVFX=false,
            enemy=Pool(Effect("extra")),deathEnemy=Pool(Effect("tigerR"),Effect("tigerL"))} };
    }
    void Capture(Projectile p,float x,bool right,float hp,bool terminal) {
        var target=new SpeculativeRigidbody { gameActor=new GameActor(),healthHaver=new HealthHaver {hp=hp},
            UnitCenter=new Vector2(x,7),UnitBottomCenter=new Vector2(x,5) };
        byte flags=terminal ? CompatProjectileImpactVfxRules.FlagPlayProjectileDeathVfx : (byte)0;
        CaptureCompatProjectileImpactVfx(p,CompatProjectileImpactVfxKind.Enemy,flags,
            new Vector2(x+(right ? 1 : -1),6),new Vector2(0,1),target);
    }
    static byte[] HostPacket(Projectile p,bool right=true,float hp=0,bool terminal=true) {
        var prefab=new Projectile {source=p.source,hitEffects=p.hitEffects};
        var host=new EtgMultiplayerPlugin(prefab,false);
        bool ordinary=!(p is SharkProjectile) && !(p is TigerProjectile);
        if (ordinary) {
            host.Capture(p,8,right,hp,terminal);
            Check(host.sent.Count==0,"ordinary without a birth is not captured");
            Instance=host;
            p.gameObject=SpawnImpactSourceShot(prefab.gameObject, Vector3.zero,Quaternion.identity,true,host.ResolveWireGun(p.source));
        }
        host.Capture(p,8,right,hp,terminal);
        Check(host.sent.Count==1,"host capture");
        if (ordinary) {
            CompatProjectileLifecycleResetPrefix(p);
            Check(!host.impactShotSources.ContainsKey(p.gameObject),"despawn forgets source");
            Instance=null;
        }
        return host.sent[0];
    }
    static CompatProjectileImpactVfxEvent Decode(byte[] data) {
        CompatProjectileImpactVfxEvent ev;
        Check(data.Length==48 && data[7]==ProtocolRevision && data[19]==0,"48-byte wire layout");
        Check(CompatProjectileImpactVfxWire.TryRead(data,ProtocolRevision,out ev),"read actual capture");
        return ev;
    }
    void Expect(byte[] data,string expected) {
        VFXComplex.trace.Clear();
        ParticleSystem.plays=0;
        if (IsClient) {
            Check(ReceiveCompatProjectileImpactVfx(data) && !ReceiveCompatProjectileImpactVfx(data),"client replay once");
        } else {
            int before=relays;
            HandleCompatProjectileImpactVfxUplink(data,peer);
            HandleCompatProjectileImpactVfxUplink(data,peer);
            Check(relays==before+1,"host accepts and relays once");
        }
        var actual=string.Join(",",VFXComplex.trace.ConvertAll(item=>item.visual.name).ToArray());
        Check(actual==expected,"expected ["+expected+"], got ["+actual+"]");
        Check(shadowEffectDepth==0 && compatProjectileImpactReplayDepth==0 &&
            (model==null || model.hitEffects==null || model.hitEffects.suppressHitEffectsIfOffscreen),"replay state restored");
    }
    static void Directional() {
        foreach (bool tiger in new[] {false,true}) foreach (bool right in new[] {false,true}) {
            Projectile p=tiger ? (Projectile)Tiger() : Shark();
            var data=HostPacket(p,right);
            var ev=Decode(data);
            Check(ev.EnemyPool==(tiger ? CompatProjectileImpactVfxRules.Tiger : CompatProjectileImpactVfxRules.SharkKilled)
                && ((ev.Flags & CompatProjectileImpactVfxRules.ContactRight)!=0)==right,"direction and pool");
            Check(BitConverter.ToUInt32(data,44)==(387u | (687u<<10) | (462u<<20)),"three signed scale fields");
            var expected=(tiger ? "tiger" : "shark")+(right ? "R" : "L");
            new EtgMultiplayerPlugin(p).Expect(data,expected);
            var item=VFXComplex.trace[0];
            var s=item.visual.sprite;
            Check(s.scale.x==-1.25f && s.scale.y==1.75f && s.scale.z==-0.5f && s.updates==1,"three axes on spawned sprite");
            Check(item.height==-3 && s.depthUsesTrimmedBounds==!tiger && (tiger || s.HeightOffGround==-3),"animal depth");
            Check(item.position.x==(tiger ? (right ? 13.25f : 11.25f) : 13.9375f)
                && item.position.y==(tiger ? 3.25f : 4f) && item.position.z==0,"anchored scaled offset");
            Check(ParticleSystem.plays==(tiger ? 0 : 1) && p.hitEffects.deathCallbacks==0,"no duplicate generic effects");

            var pool=tiger ? p.hitEffects.deathEnemy : p.hitEffects.enemy;
            int side=right ? 0 : 1;
            var group=pool.effects[side];
            var entries=new[] {group.effects[0],null};
            group.effects=entries;
            new EtgMultiplayerPlugin(p).Expect(data,expected);
            Check(pool.picks==0 && pool.effects[side]==group && group.effects==entries && entries[1]==null,
                "trailing null: no redraw or shared template mutation");
        }
    }
    static VFXPool[] Unusable() {
        return new[] { null,new VFXPool {type=VFXPoolType.None,effects=new[]{Effect("disabled")}},
            new VFXPool(),Pool(),Pool((VFXComplex)null),Pool(new VFXComplex()),
            Pool(new VFXComplex {effects=new VFXObject[0]}),Pool(new VFXComplex {effects=new VFXObject[1]}),
            Pool(Effect(null)),Pool(Effect(null),Effect("not selected")) };
    }
    static void GenericFallback() {
        var pool=Generic();
        var ordinary=new Projectile {source=PlainId,hitEffects=pool};
        var normal=HostPacket(ordinary);
        Check(normal.Length==51 && normal[48]==1 && normal[49]==0 && normal[50]==0,"ordinary real birth address");
        VFXComplex.trace.Clear();
        Check(!new EtgMultiplayerPlugin(null).ReceiveCompatProjectileImpactVfx(normal)
            && !new EtgMultiplayerPlugin(new Projectile {source=PlainId}).ReceiveCompatProjectileImpactVfx(normal)
            && VFXComplex.trace.Count==0,"missing gun or pool rejected without replay");
        // DuctTape: actual specialized sender, ordinary held-gun ID on the wire.
        var shark=Shark(); shark.source=PlainId;
        var tiger=Tiger(); tiger.source=PlainId;
        var taped=HostPacket(tiger);
        foreach (var data in new[] {taped,HostPacket(shark,false),HostPacket(shark,true,8)}) {
            var ev=Decode(data);
            Check(ev.WireGunId==PlainId && ev.EnemyPool!=0,"taped specialized event");
            new EtgMultiplayerPlugin(ordinary).Expect(data,"hit,death");
            Check(VFXComplex.trace.TrueForAll(v=>v.height==1.25f && v.position.z==ev.PosY-1),"generic depth");
        }
        Check(pool.deathCallbacks==3,"exactly one native death callback per terminal fallback");
        pool.deathCallbacks=0;
        pool.enemy=null;
        new EtgMultiplayerPlugin(ordinary).Expect(taped,"");
        new EtgMultiplayerPlugin(ordinary).Expect(normal,"");
        Check(pool.deathEnemy.picks==3,"no death selection without enemy");
        pool.enemy=Pool(Effect("hit"));
        foreach (var death in Unusable()) {
            pool.deathEnemy=death;
            new EtgMultiplayerPlugin(ordinary).Expect(taped,"hit");
            new EtgMultiplayerPlugin(ordinary).Expect(normal,"hit");
        }
        Check(pool.deathCallbacks==0,"no unusable death callbacks");
        pool.deathEnemy=Pool(null,Effect("death"),Effect("wrong"));
        pool.deathEnemy.type=VFXPoolType.SequentialGroups;
        new EtgMultiplayerPlugin(ordinary).Expect(taped,"hit");
        Projectile.CurrentProjectileDepth=0.8f;
        new EtgMultiplayerPlugin(ordinary).Expect(taped,"hit,death");
        Check(VFXComplex.trace.TrueForAll(v=>v.height==null),"native default depth");
        Projectile.CurrentProjectileDepth=1.25f;
        new EtgMultiplayerPlugin(ordinary).Expect(HostPacket(ordinary,true,0,false),"hit");
        pool.HasProjectileDeathVFX=false;
        new EtgMultiplayerPlugin(ordinary).Expect(taped,"hit");
        Check(pool.deathEnemy.picks==2 && pool.deathCallbacks==1,"one selection, no disabled/nonterminal death");
        var missing=Tiger();
        missing.hitEffects=Generic(); missing.hitEffects.deathEnemy=null;
        new EtgMultiplayerPlugin(missing).Expect(HostPacket(Tiger()),"hit");
    }
    static void SurvivingShark() {
        var shark=Shark();
        shark.hitEffects=Generic();
        var data=HostPacket(shark,true,8,false);
        var ev=Decode(data);
        Check(ev.EnemyPool==CompatProjectileImpactVfxRules.SharkSurvived && ev.PosX==8 && ev.PosY==7,"target center");
        new EtgMultiplayerPlugin(shark).Expect(data,"live");
        Check(VFXComplex.trace[0].height==null && VFXComplex.trace[0].position.z==0,"live shark native placement");
        foreach (var absent in Unusable()) {
            shark.enemyNotKilledPool=absent;
            new EtgMultiplayerPlugin(shark).Expect(data,"hit");
        }
        foreach (var type in new[] {VFXPoolType.SequentialGroups,VFXPoolType.RandomGroups}) {
            var mixed=new VFXComplex {effects=new[] {null,new VFXObject(),Effect("later").effects[0]}};
            var pool=Pool(Effect(null),mixed,Effect("wrong"));
            pool.type=type; shark.enemyNotKilledPool=pool;
            new EtgMultiplayerPlugin(shark).Expect(data,"hit");
            new EtgMultiplayerPlugin(shark).Expect(data,"later");
            Check(pool.picks==2 && mixed.effects[0]==null,"one draw, no shared prefab mutation");
        }
        shark.enemyNotKilledPool=new VFXPool {type=VFXPoolType.None,effects=new[]{Effect("disabled")}};
        var terminal=HostPacket(shark,true,8);
        new EtgMultiplayerPlugin(shark).Expect(terminal,"hit,death");
        shark.hitEffects.deathEnemy=null;
        new EtgMultiplayerPlugin(shark).Expect(terminal,"hit");
        shark.hitEffects.enemy=null;
        new EtgMultiplayerPlugin(shark).Expect(terminal,"");
    }
    void AwaitShark(uint seq,int id,float x,bool right,float localHp) {
        var hit=ReserveHit(seq,false);
        hit.epoch=sessionEpoch; hit.floor=myFloor; hit.session=wireSessionId;
        hit.slot=mySlot; hit.peer=manualPeer; hit.origin=LocalOriginBinding();
        PublishHit(hit);
        var shark=Shark();
        currentSharkHit=new SharkHitBinding {projectileId=shark.GetInstanceID(),enemyId=id,ticket=new HitTicket(hit)};
        int before=sent.Count;
        try { Capture(shark,x,right,localHp,true); }
        finally { currentSharkHit=null; }
        Check(sent.Count==before && hit.confirmSharkImpact!=null,"client waits for the authoritative ACK");
    }
    static void AuthoritativeAck() {
        var client=new EtgMultiplayerPlugin(null);
        var host=new EtgMultiplayerPlugin(Shark(),false);
        client.AwaitShark(11,21,8,false,9);
        var single=BuildHitAck(11,21,3,0);
        client.DispatchClientWorldPacket(single,client.manualPeer);
        client.DispatchClientWorldPacket(single,client.manualPeer);
        Check(client.sent.Count==1 && client.pendingEnemyHits.Count==0,"single ACK emits once and retires");
        var killed=Decode(client.sent[0]);
        Check(killed.Slot==1 && killed.EnemyPool==CompatProjectileImpactVfxRules.SharkKilled
            && killed.PosX==8 && killed.PosY==5 && (killed.Flags&1)!=0,"single ACK overrides local survival");
        var left=host.model.hitEffects.enemy.effects[1];
        left.effects=new[] {left.effects[0],null};
        host.Expect(client.sent[0],"sharkL");

        client.AwaitShark(12,22,12,true,5);
        client.AwaitShark(13,23,16,true,0);
        // Reverse the order: each record must use its own ticket and saved geometry.
        var batch=client.NewHitBatch(WireProtocol.MsgEnemyHitBatchAck,0,2,8+18*2);
        Buffer.BlockCopy(BuildHitAck(13,23,1,4),8,batch,8,18);
        Buffer.BlockCopy(BuildHitAck(12,22,2,0),8,batch,26,18);
        client.DispatchClientWorldPacket(batch,client.manualPeer);
        client.DispatchClientWorldPacket(batch,client.manualPeer);
        Check(client.sent.Count==3 && client.pendingEnemyHits.Count==0,"batch ACK emits once per live ticket");
        var live=Decode(client.sent[1]);
        killed=Decode(client.sent[2]);
        Check(live.Flags==(CompatProjectileImpactVfxRules.SharkSurvived|1) && live.PosX==16 && live.PosY==7,
            "batch survival clears side and uses saved center");
        Check(killed.EnemyPool==CompatProjectileImpactVfxRules.SharkKilled && killed.PosX==12 && killed.PosY==5
            && killed.Sequence>live.Sequence,"batch kill uses saved bottom and send order");
        host.Expect(client.sent[1],"live");
        host.Expect(client.sent[2],"sharkR");
        Check(VFXComplex.trace[0].visual.sprite.scale.z==-0.5f,"deferred scale preserved");
        client.AwaitShark(14,24,20,true,0);
        client.DispatchClientWorldPacket(BuildHitAck(14,24,0,0),client.manualPeer);
        Check(client.sent.Count==3 && client.pendingEnemyHits.Count==0,"zero applied ACK cannot produce a kill");
    }
    public static int Main() {
        Check(WireProtocol.CompatibilityRevision==415 && ProtocolRevision==255,"compat415 wire byte");
        Directional();
        GenericFallback();
        SurvivingShark();
        AuthoritativeAck();
        Console.WriteLine("PASS #2402: "+checks+" checks (Framework C# 5, compat415, 48B animal / 51B ordinary; Shark/Tiger, fallback, ACK)");
        return 0;
    }
}
}
$hitScope
"@
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$base = Get-Item -LiteralPath $ScratchRoot
for ($p=$base; $null -ne $p; $p=$p.Parent) {
    if ($p.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Scratch hierarchy must not contain reparse points' }
}
$scratch = Join-Path $base.FullName ('etgm-2402-v4-' + [Guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $scratch) { throw 'Scratch path already exists' }
[IO.Directory]::CreateDirectory($scratch) | Out-Null
$code = Join-Path $scratch 'Fixture.cs'
$exe = Join-Path $scratch 'Fixture.exe'
$oldTemp, $oldTmp = $env:TEMP, $env:TMP
try {
    $env:TEMP = $env:TMP = $scratch
    [IO.File]::WriteAllText($code, $cs, [Text.UTF8Encoding]::new($true))
    & $csc /nologo /langversion:5 /nowarn:0649 "/out:$exe" $code
    if ($LASTEXITCODE -ne 0) { throw "Framework csc failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "Fixture failed: $LASTEXITCODE" }
} finally {
    $env:TEMP, $env:TMP = $oldTemp, $oldTmp
    if ((Get-Item -LiteralPath $scratch).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw 'Scratch path changed'
    }
    foreach ($file in $code, $exe) {
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
    }
    [IO.Directory]::Delete($scratch)
}
