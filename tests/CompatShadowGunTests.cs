// Offline boundaries: bundle singleton and setter callbacks, Unity components and Instantiate,
// shot leases/transport and native sprite assets. The runner compiles the real policy AND its callers.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace HarmonyLib {
    public class CodeInstruction {
        public OpCode opcode; public object operand;
        public CodeInstruction(OpCode op, object arg = null) { opcode = op; operand = arg; }
    }
    public class HarmonyMethod {
        public int priority;
        public MethodInfo method; public HarmonyMethod(MethodInfo m){method=m;} public HarmonyMethod(Type t,string name){method=t.GetMethod(name);}
    }
    public static class Priority { public const int First = 800; }
    [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
    public sealed class HarmonyPriorityAttribute : Attribute { public HarmonyPriorityAttribute(int priority) { } }
    public class Harmony {
        static readonly Dictionary<MethodInfo,MethodInfo> before=new Dictionary<MethodInfo,MethodInfo>(),after=new Dictionary<MethodInfo,MethodInfo>();
        public Harmony(){before.Clear();after.Clear();}
        public void Patch(MethodInfo original,HarmonyMethod prefix=null,HarmonyMethod postfix=null,HarmonyMethod finalizer=null){
            if(prefix!=null) before[original]=prefix.method; if(postfix!=null || finalizer!=null) after[original]=(postfix??finalizer).method;
        }
        public static bool Allows(Type t,string n,params object[] args){
            MethodInfo hook;
            if(!before.TryGetValue(AccessTools.Method(t,n),out hook)) return true;
            ParameterInfo[] ps=hook.GetParameters();
            object[] invokeArgs=new object[ps.Length];
            for(int i=0;i<args.Length && i<ps.Length;i++) invokeArgs[i]=args[i];
            return (bool)hook.Invoke(null,invokeArgs);
        }
        public static object InvokeHook(Type t,string n,bool end,object[] args){
            MethodInfo hook;
            if((end?after:before).TryGetValue(AccessTools.Method(t,n),out hook)) return hook.Invoke(null,args);
            return null;
        }
    }
    static class AccessTools {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        public static FieldInfo Field(Type t, string name) { return t.GetField(name, All); }
        public static MethodInfo Method(Type t, string name) { return t.GetMethod(name, All); }
        public static MethodInfo Method(Type t,string name,Type[] sig){return t.GetMethod(name,All,null,sig,null);}
        public static MethodInfo DeclaredMethod(Type t,string name){return t.GetMethod(name,All|BindingFlags.DeclaredOnly);}
        public static MethodInfo PropertyGetter(Type t,string n){return t.GetProperty(n,All).GetGetMethod(true);}
        public static MethodInfo PropertySetter(Type t,string n){var p=t.GetProperty(n,All);return p==null?null:p.GetSetMethod(true);}
    }
}
namespace UnityEngine {
    public struct Vector3 { public float x,y,z; public static Vector3 zero; public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;} public static Vector3 operator +(Vector3 a,Vector3 b){return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);} }
    public struct Quaternion { public static Quaternion identity; }
    public struct Color32 { public byte r,g,b,a; }
    public struct Vector2 { public float x,y; public static Vector2 zero; public Vector2(float x,float y){this.x=x;this.y=y;} public float sqrMagnitude {get{return x*x+y*y;}} public static implicit operator Vector2(Vector3 v){return new Vector2(v.x,v.y);} }
    public class Transform { public GameObject gameObject; public Transform parent; public Quaternion localRotation; public Vector3 localPosition,position;
        public Transform root { get { Transform r = this; while (r.parent != null) r = r.parent; return r; } } }
    public class GameObject {
        public Gun gun; public bool activeSelf=true; public bool activeInHierarchy = true; public readonly Transform transform = new Transform();
        public GameObject(string name="") { transform.gameObject = this; } public void SetActive(bool active){activeSelf=active;}
        public T[] GetComponentsInChildren<T>(bool inactive) where T:class {return new T[]{gun.sprite.renderer as T};}
        public T GetComponent<T>() where T:class { return gun as T; }
    }
    public class Object {
        public static readonly List<Gun> Clones = new List<Gun>();
        public static GameObject Instantiate(GameObject prefab) {
            Gun copy = new Gun(prefab.gun.PickupObjectId) { Original = prefab.gun };
            copy.gameObject.activeSelf=prefab.activeSelf; copy.singleModule=prefab.gun.singleModule; copy.RawSourceVolley=prefab.gun.RawSourceVolley; copy.alternateVolley=prefab.gun.alternateVolley;
            Clones.Add(copy); return copy.gameObject;
        }
        public static void Destroy(GameObject go) { go.activeInHierarchy = false; }
    }
    public static class Time { public static int frameCount = 1; public static float unscaledTime; }
    public static class Mathf { public const float Deg2Rad=(float)(Math.PI/180); public static float Cos(float n){return (float)Math.Cos(n);} public static float Sin(float n){return (float)Math.Sin(n);} public static float Abs(float n){return Math.Abs(n);} public static int Max(int a,int b){return Math.Max(a,b);} public static float Max(float first,float second){return Math.Max(first,second);} public static float Clamp(float value,float min,float max){return Math.Max(min,Math.Min(max,value));} public static int FloorToInt(float n) { return (int)Math.Floor(n); } public static int RoundToInt(float n) { return (int)Math.Round(n); } }
}
public struct IntVector2 {
    public IntVector2(int x,int y) { }
    public static IntVector2 Zero;
    public static bool operator ==(IntVector2 a, IntVector2 b) { return a.Equals(b); }
    public static bool operator !=(IntVector2 a, IntVector2 b) { return !a.Equals(b); }
    public override bool Equals(object other) { return other is IntVector2; }
    public override int GetHashCode() { return 0; }
}
public class RoomHandler { }
public class Dungeon { public Dungeon data; public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell) { return null; } }
public class GameManager { public static GameManager Instance = new GameManager(); public static bool HasInstance = true; public PlayerController PrimaryPlayer; public Dungeon Dungeon;
    public PlayerController[] cached; public PlayerController[] AllPlayers {get{var args=new object[]{cached,cached};Harmony.InvokeHook(typeof(GameManager),"get_AllPlayers",true,args);cached=(PlayerController[])args[1];return (PlayerController[])args[0];}} }
public static class BraveTime { public static float DeltaTime = 0.016f; }
public class BraveInput { public static int created; public static float ControllerFakeSemiAutoCooldown = 0.25f; public static bool HasInstanceForPlayer(int id){return false;} public static BraveInput GetInstanceForPlayer(int id){if(!Harmony.Allows(typeof(BraveInput),"GetInstanceForPlayer",id))return null;created++;return new BraveInput();} }
public static class BraveUtility { public static void Swap<T>(ref T a, ref T b) { T t = a; a = b; b = t; } }
public enum GunHandedness { AutoDetect, TwoHanded, OneHanded, HiddenOneHanded }
public class ParticleSystem { public void Stop(bool clear) {} }
public class InputGuidedProjectile : Projectile {}
public class CerebralBoreProjectile : Projectile { public ExplosionData explosionData; public bool m_hasExploded; public object m_targetEnemy; public ParticleSystem SparksSystem; }
public class ExplosiveModifier { public bool doExplosion, doDistortionWave, enabled = true; public ExplosionData explosionData; }
public class BlackHoleDoer { public bool affectsBullets, destroysBullets, affectsEnemies, affectsPlayer, affectsDebris, destroysDebris, enabled = true; public float damageToEnemiesPerSecond, damageToPlayerPerSecond; }
public class SpawnProjModifier { public bool spawnProjectilesInFlight, spawnProjectilesOnCollision, spawnProjecitlesOnDieInAir, spawnCollisionProjectilesOnBounce, enabled = true; }
public class ProjectileData { public float damage = 1f, force = 1f, speed = 10f, range = 10f; }
public class PhysicsEngine { public static bool HasInstance = false; public static PhysicsEngine Instance = new PhysicsEngine(); public void Deregister(SpeculativeRigidbody body) {} }
public class ScreenShakeSettings {} public class CameraController { public void DoGunScreenShake(ScreenShakeSettings s,Vector2 v,Vector2? d,PlayerController p){} }
public class PlayerStats { public int recalculateCalls; public void RecalculateStats(PlayerController owner) { recalculateCalls++; } }
public class CollisionData {} public class KnockbackDoer {} public class ActiveKnockbackData {} public class MinorBreakable {} public class MajorBreakable {} public class DeadlyDeadlyGoopManager {} public class Exploder {}
public class ExplosionData {
    public bool useDefaultExplosion, doDamage, doForce, doDestroyProjectiles, doScreenShake, doExplosionRing, playDefaultSFX, breakSecretWalls, doStickyFriction;
    public float damage, damageToPlayer; public object effect;
    public void CopyFrom(ExplosionData source) {}
}
public static class AkSoundEngine { public static uint PostEvent(string name, GameObject target) { return 1u; } }
public enum CoreDamageTypes {} public enum TrackedStats {} public class GameStatsManager {} public class Component {}
public class Renderer { public bool enabled = true; }
public class tk2dSpriteCollectionData { public string name = "fixture-collection"; }
public class Mesh
{
    public int vertexCount=4, subMeshCount=1;
    public int[] triangles={0,1,2,0,2,3};
    public void GetTriangles(List<int> values, int submesh) { values.Clear(); values.AddRange(triangles); }
}
public class MeshFilter { public Mesh sharedMesh = new Mesh(); }
public class tk2dBaseSprite {
    public Renderer renderer = new Renderer(); public bool FlipX, FlipY; public int spriteId; public GameObject gameObject = new GameObject();
    public tk2dSpriteCollectionData Collection = DefaultCollection; public static readonly tk2dSpriteCollectionData DefaultCollection=new tk2dSpriteCollectionData();
    public MeshFilter filter = new MeshFilter(); public T GetComponent<T>() where T:class { return filter as T; }
}
public class tk2dTiledSprite : tk2dBaseSprite { }
public class SpeculativeRigidbody {
    public PixelCollider HitboxPixelCollider; public class PixelCollider {public Vector3 UnitCenter;}
    public Action<SpeculativeRigidbody,Vector2,IntVector2> OnPostRigidbodyMovement; public Projectile projectile;
    public Vector2 Velocity; public bool CollideWithOthers, CollideWithTileMap, enabled = true; }
public class TrailController { public bool enabled = true; public SpeculativeRigidbody specRigidbody; public tk2dBaseSprite sprite = new tk2dBaseSprite(); public T GetComponent<T>() where T:class { return sprite as T; } }
public class ChainLightningModifier { public Projectile projectile; }
public class BeamController : UnityEngine.Object {
    public Gun Gun; public GameActor Owner; public bool HitsPlayers = true;
    public int ceaseCalls, destroyCalls; public List<string> callOrder;
    public void CeaseAttack() { ceaseCalls++; if (callOrder != null) callOrder.Add("CeaseAttack"); }
    public void DestroyBeam() { destroyCalls++; if (callOrder != null) callOrder.Add("DestroyBeam"); }
}
public class BasicBeamController:BeamController{ public bool angularKnockback = true; public void Update(){}public void LateUpdatePosition(){}public void FrameUpdate(){}public void HandleBeamFrame(){}}
public class RaidenBeamController:BeamController{public void Update(){} public void LateUpdatePosition(){} public void HandleBeamFrame(){}}
public class ReverseBeamController:BeamController{public void Update(){} public void LateUpdatePosition(){} public void HandleBeamFrame(){}}
public class ModuleShootData {
    public bool onCooldown, needsReload;
    public int numberShotsFired, numberShotsFiredThisBurst, beamKnockbackID;
    public BeamController beam;
}
public class Projectile {
    public string name = "fixture-bullet"; public GameActor Owner; public Gun PossibleSourceGun; public BeamController beam;
    public tk2dBaseSprite sprite = new tk2dTiledSprite(); public GameObject gameObject = new GameObject(); public bool SkipDistanceElapsedCheck;
    public bool requiresAuthoritativeRelay;
    public ProjectileData baseData = new ProjectileData();
    public SpeculativeRigidbody specRigidbody;
    public bool enabled = true, SuppressHitEffects, collidesWithPlayer = true, collidesWithEnemies = true, collidesWithProjectiles = true, pierceMinorBreakables = true;
    public bool AppliesPoison, AppliesFire, AppliesFreeze, AppliesStun, AppliesBleed, AppliesCheese, AppliesCharm;
    public Action<Projectile> OnDestruction;
    public T GetComponent<T>() where T:class { return beam as T; }
    public T GetComponentInChildren<T>(bool inactive) where T:class { return sprite as T; }
    public T[] GetComponentsInChildren<T>(bool inactive) where T:class { return new T[] { sprite as T }; }
    public void GetComponentsInChildren<T>(bool inactive,List<T> list) where T:class { if (sprite is T) list.Add(sprite as T); }
}
public class ProjectileModule {
    public enum ShootStyle { SemiAutomatic, Charged, Beam, Automatic }
    public class Charge { public Projectile Projectile; }
    public ShootStyle shootStyle; public bool IsDuctTapeModule,isExternalAddedModule; public List<Projectile> projectiles = new List<Projectile>();
    public Projectile finalProjectile; public List<Charge> chargeProjectiles; public ProjectileVolleyData finalVolley;
}
public class ProjectileVolleyData { public List<ProjectileModule> projectiles; }
public class EncounterTrackable { public string EncounterGuid; }
public class PickupObject {
    static int nextInstanceId = 1;
    readonly int instanceId = nextInstanceId++;
    public int GetInstanceID() { return instanceId; }
    public int PickupObjectId; public EncounterTrackable encounterTrackable;
    public T GetComponent<T>() where T:class { return encounterTrackable as T; }
    // Unity's destroyed native object compares equal to null; the managed wrapper survives.
    public bool destroyed;
    public static bool operator ==(PickupObject a, PickupObject b) {
        if (ReferenceEquals(a,b)) return true;
        if (ReferenceEquals(a,null)) return b.destroyed;
        if (ReferenceEquals(b,null)) return a.destroyed;
        return false;
    }
    public static bool operator !=(PickupObject a, PickupObject b) { return !(a==b); }
    public override bool Equals(object value) { return ReferenceEquals(this,value); }
    public override int GetHashCode() { return base.GetHashCode(); }
}
public class PlayerItem : PickupObject { }
public class PassiveItem : PickupObject { }
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
public class Gun : PickupObject {
    public bool IsTrickGun, TrickGunAlternatesHandedness, RequiresFundsToShoot, IsHeroSword;
    public int CurrencyCostPerShot;
    public string gunSwitchGroup, alternateSwitchGroup, reloadAnimation, alternateReloadAnimation, shootAnimation, alternateShootAnimation, idleAnimation, alternateIdleAnimation;
    public GunHandedness m_cachedGunHandedness = GunHandedness.OneHanded;
    public GunHandedness Handedness { get { return m_cachedGunHandedness; } }
    public IntVector2 carryPixelOffset;
    public Gun Original; public Projectile LastProjectile { get; set; } public GameActor CurrentOwner;
    public readonly GameObject gameObject = new GameObject(); public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public bool SuppressLaserSight;
    public tk2dBaseSprite LaserSight;
    public void ToggleRenderers(bool value)
    {
        if (sprite != null && sprite.renderer != null) sprite.renderer.enabled = value;
        if (LaserSight != null && LaserSight.renderer != null) LaserSight.renderer.enabled = value;
    }
    public bool HasBeenPickedUp, LocalInfiniteAmmo, blankDuringReload, reflectDuringReload, lowersAudioWhileFiring, ceased;
    public ProjectileVolleyData rawVolley, modifiedVolley, alternateVolley;
    public ProjectileVolleyData RawSourceVolley { get { return rawVolley; } set { rawVolley = value; } }
    public ProjectileVolleyData Volley { get { return modifiedVolley ?? rawVolley; } }
    public ProjectileModule singleModule = new ProjectileModule();
    private Dictionary<ProjectileModule, ModuleShootData> m_moduleData;
    public Dictionary<ProjectileModule, ModuleShootData> RuntimeModuleData { get { return m_moduleData; } set { m_moduleData = value; } }
    private List<ModuleShootData> m_activeBeams = new List<ModuleShootData>();
    public List<ModuleShootData> ActiveBeams { get { return m_activeBeams; } }
    public int clearBeamsCalls; public bool strictModuleDataCheck;
    public Gun(int id) { PickupObjectId=id; gameObject.gun=this; encounterTrackable=new EncounterTrackable { EncounterGuid="guid-"+id }; }
    public Transform transform {get{return gameObject.transform;}}
    public ProjectileModule DefaultModule {get{var v=Volley; return v==null?singleModule:v.projectiles[0];}}
    public bool HasShootStyle(ProjectileModule.ShootStyle s){var v=Volley; return v==null?singleModule.shootStyle==s:v.projectiles.Any(m=>m!=null && m.shootStyle==s);}
    public int ammo,AdjustedMaxAmmo,ClipCapacity,ClipShotsRemaining,attacks,continues,stops;
    public bool IsFiring,IsReloading,shakeBeforeProjectile,throwOnAttack;
    public Vector3 lastBirth; float angle; float barrelY=0.25f;
    public void HandleSpriteFlip(bool mirror){sprite.FlipY=mirror;barrelY=mirror?-0.25f:0.25f;transform.localPosition=new Vector3(.25f,.25f,0);}
    public void HandleAimRotation(Vector3 target,bool mouse,float blend){var hand=transform.parent.position;angle=(float)Math.Atan2(target.y-hand.y,target.x-hand.x);}
    private void ClearBeams() {
        clearBeamsCalls++;
        for (int i = 0; i < m_activeBeams.Count; i++) {
            if (m_activeBeams[i] != null && m_activeBeams[i].beam != null) {
                m_activeBeams[i].beamKnockbackID = -1;
                m_activeBeams[i].beam.CeaseAttack();
            }
        }
        m_activeBeams.Clear();
    }
    private void CheckHasLoadedModule() {
        if (!strictModuleDataCheck) return;
        if (m_moduleData == null) throw new NullReferenceException("m_moduleData null");
        var v = Volley;
        if (v != null && v.projectiles != null) {
            for (int i = 0; i < v.projectiles.Count; i++) {
                var unused = m_moduleData[v.projectiles[i]];
            }
        } else {
            var unused = m_moduleData[singleModule];
        }
    }
    public enum AttackResult { Success, Fail }
    public AttackResult Attack(object a,object b){
        if(!gameObject.activeSelf) return AttackResult.Fail;
        if(throwOnAttack) throw new InvalidOperationException("unexpected gun attack failure");
        CheckHasLoadedModule();
        if(shakeBeforeProjectile && Harmony.Allows(typeof(CameraController),"DoGunScreenShake",null,default(Vector2),null,CurrentOwner)) throw new InvalidOperationException("shadow vibration before projectile");
        attacks++; IsFiring=true;
        Vector3 origin=transform.parent.position+transform.localPosition;
        lastBirth=origin+new Vector3(Mathf.Cos(angle)-barrelY*Mathf.Sin(angle),Mathf.Sin(angle)+barrelY*Mathf.Cos(angle),0);
        return AttackResult.Success;
    }
    public void ContinueAttack(bool held,object p){continues++;}
    public void MoveBulletsIntoClip(int amount){ CheckHasLoadedModule(); ClipShotsRemaining=amount; }
    public void ClearReloadData(){IsReloading=false;}
    public void Initialize(PlayerController owner) { CurrentOwner=owner; }
    public void CeaseAttack(bool force, object target) { ceased=true;stops++;IsFiring=false; }
    public bool Reload(){return true;}
}
public class GunInventory {
    public Gun m_currentGun, m_currentSecondaryGun; public List<Gun> m_guns = new List<Gun>();
    public Dictionary<Gun,float> m_gunStowedTime = new Dictionary<Gun,float>();
}
public class GameActor { }
public class PlayerController : GameActor {
    public Consumables carriedConsumables = new Consumables();
    public HealthHaver healthHaver = new HealthHaver();
    public int PlayerIDX; public bool IsPrimaryPlayer {get{return PlayerIDX==0;}} public Vector2 unadjustedAimPoint;
    public GunInventory inventory = new GunInventory(); public Transform gunAttachPoint, secondaryPivot;
    public Transform SecondaryGunPivot {get{if(secondaryPivot==null){secondaryPivot=new GameObject("SecondaryGunPivot").transform;secondaryPivot.parent=gunAttachPoint.parent;}return secondaryPivot;}}
    public PlayerStats stats = new PlayerStats();
    public int handAttachmentCalls;
    public void ProcessHandAttachment() { handAttachmentCalls++; }
    public Gun CurrentGun { get { return inventory.m_currentGun; } }
    public Gun CurrentSecondaryGun { get { return inventory.m_currentSecondaryGun; } }
    public void DoVibration(){} public void DoScreenShakeVibration(){} public void DoSustainedVibration(){}
    public tk2dBaseSprite sprite; public SpeculativeRigidbody specRigidbody; public RoomHandler m_currentRoom;
}
public class PlayerSpaceshipController : PlayerController { }
public class Consumables { public int Currency; }
public class HealthHaver
{
    public float GetMaxHealth() { return 6f; }
    public void SetHealthMaximum(float value) { }
    public void ForceSetCurrentHealth(float value) { }
}
public class EnemyDatabaseEntry { public string myGuid = "enemy"; }
public class EnemyDatabase { public static EnemyDatabase Instance = new EnemyDatabase(); public List<EnemyDatabaseEntry> Entries = new List<EnemyDatabaseEntry> {new EnemyDatabaseEntry()}; }
public static class StaticReferenceManager { public static List<Projectile> AllProjectiles = new List<Projectile>(); }

public class PickupObjectDatabase {
    // Emit the native getter's two paths; run the product transpiler once on the IL, not
    // a simulation that itself decides when RememberStockShadowGuns should be called.
    public static PickupObjectDatabase Bundle, m_instance; public List<PickupObject> Objects = new List<PickupObject>();
    static readonly Func<PickupObjectDatabase> get = MakeGetter();
    public static PickupObjectDatabase Instance { get { return get(); } }
    public static PickupObject GetById(int id) { return id>=0 && id<Instance.Objects.Count ? Instance.Objects[id] : null; }
    static Func<PickupObjectDatabase> MakeGetter() {
        var method = new DynamicMethod("bundle_get",typeof(PickupObjectDatabase),Type.EmptyTypes,typeof(PickupObjectDatabase),true);
        ILGenerator il=method.GetILGenerator(); Label ready=il.DefineLabel();
        var instance=AccessTools.Field(typeof(PickupObjectDatabase),"m_instance");
        var load = new CodeInstruction(OpCodes.Ldsfld,instance);
        var shape=new[] {new CodeInstruction(OpCodes.Ldsfld,instance),new CodeInstruction(OpCodes.Brtrue_S,ready),
            new CodeInstruction(OpCodes.Ldsfld,AccessTools.Field(typeof(PickupObjectDatabase),"Bundle")),
            new CodeInstruction(OpCodes.Stsfld,instance),load,new CodeInstruction(OpCodes.Ret)};
        foreach (var op in EtgMultiplayer.EtgMultiplayerPlugin.ObserveStockPickupLoad(shape)) {
            if (op==load) il.MarkLabel(ready);
            if (op.operand is FieldInfo) il.Emit(op.opcode,(FieldInfo)op.operand);
            else if (op.operand is MethodInfo) il.Emit(op.opcode,(MethodInfo)op.operand);
            else if (op.operand is Label) il.Emit(op.opcode,(Label)op.operand);
            else il.Emit(op.opcode);
        }
        return (Func<PickupObjectDatabase>)method.CreateDelegate(typeof(Func<PickupObjectDatabase>));
    }
}
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        static EtgMultiplayerPlugin Instance; bool sessionStarted = true;
        sealed class Switch { public bool Value = true; } Switch cfgShadowPlayerGuns = new Switch();
        static void LogBoth(string s) { }
        // Irrelevant room/physics and gun mechanics, not slot selection, equip, or inventory.
        sealed class Peer { public byte assignedSlot=1,charIdentity,remoteGunState,remotePhase; public bool presGunPlayed,presFlip; public ushort remoteOperationId,presGunId,remoteGunId,presGunAngle,remoteGunAngle; public Vector2 presGunOffset,remoteGunOffset; }
        readonly Dictionary<int,RemoteSecondarySample> remoteSecondarySamples = new Dictionary<int,RemoteSecondarySample>();
        readonly RemoteWeaponDescriptor desc = new RemoteWeaponDescriptor(); RemoteWeaponDescriptor DescriptorFor(int slot) { return desc; }
        static FieldInfo ShadowCurrentRoomField; static bool GhostWantsShip() { return false; }
        static readonly FieldInfo ShadowInvGunsField = AccessTools.Field(typeof(GunInventory), "m_guns"),
            ShadowInvStowedField = AccessTools.Field(typeof(GunInventory), "m_gunStowedTime"),
            ShadowInvCurrentGunField = AccessTools.Field(typeof(GunInventory), "m_currentGun"),
            ShadowInvSecondaryGunField = AccessTools.Field(typeof(GunInventory), "m_currentSecondaryGun");
        sealed class PlayerVitals { public float maximum, health; }
        readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        bool hosting;
        void DestroyShadowPeer(int slot) { shadowPeers.Remove(slot); }
        ShadowPeerRig CreateShadowPeerRig(Peer p,GameObject ghost) { return new ShadowPeerRig { pc = new PlayerController(), root = new GameObject(), charIdentity=p.charIdentity }; }
        static void PruneDeadShadowObjects() {} static void SyncShadowBodyPosition(PlayerController pc, Vector3 position) {}
        static bool ShadowShotRequiresAuthoritativeRelay(Projectile p) { return p != null && p.beam == null && p.requiresAuthoritativeRelay; }
        static void ForgetShadowProjectile(Projectile p) {} void RetireProjectileReflectionLease(Projectile p) {} void RetireHostProjectileReflection(Projectile p, bool destroyUnsettled = true) {}
        readonly Dictionary<Projectile,uint> hostProjectileIds = new Dictionary<Projectile,uint>(); void RemoveHostProjectile(uint id) {}
        readonly HashSet<Projectile> watchedProjectiles = new HashSet<Projectile>();
        void OnNetworkProjectileDestroyed(Projectile p) {}
        void ForgetLocalPlayerShot(Projectile p,bool end) { localPlayerShots.Remove(p); } void ForgetReusedPlayerMeshes(Projectile p) {}

        sealed class NetworkProjectile { public uint id,sequence; public ushort template,spriteId; public Vector3 position; public byte kind,module,variant; public Projectile projectile; }
        sealed class PlayerShot { public object ownerLease; public NetworkProjectile frame; public bool shell; }
        sealed class PlayerShotProductionContext { public int slot; public PlayerController player; }
        sealed class PlayerShotProductionEntry { }
        readonly Dictionary<string,NetworkProjectile> playerShotTemplates = new Dictionary<string,NetworkProjectile>(); readonly HashSet<string> unknownPlayerShots = new HashSet<string>();
        readonly Dictionary<Projectile,PlayerShot> localPlayerShots = new Dictionary<Projectile,PlayerShot>(); readonly Dictionary<ulong,PlayerShotProductionEntry> playerShotProduction = new Dictionary<ulong,PlayerShotProductionEntry>();
        uint nextPlayerShotId; object localPlayerShotOwner = new object(); int playerShotForeignOwner,playerShotBeamSkipped,playerShotNotReady,playerShotUnresolved,playerShotTiledCaptured,playerShotIdExhausted,playerShotProductionInvalidFrames;
        bool LocalVitalsReady() { return true; } bool PrepareLocalPlayerShotOwner() { return true; }
        static bool PlayerShotProductionContextCurrent(PlayerShotProductionContext c) { return true; } static bool PlayerShotTrackedByWorld(Projectile p) { return false; }
        static void NoteUnknownPlayerShotBody(Projectile p) {} static bool RegisterPlayerShotProduction(PlayerShot shot,PlayerShotProductionContext c) { return true; }
        static void ReadLocalPlayerShot(PlayerShot shot) {} static bool PlayerShotLocalFrameValid(PlayerShot shot) { return true; }
        static void RemovePlayerShotProduction(PlayerShotProductionEntry e) {} static void WatchProjectile(Projectile p) {}
        static bool LocalPlayerShotProductionCurrent(PlayerShot shot,PlayerShotProductionContext c) { return true; } static void ShotMakeLog(bool born,NetworkProjectile f) {}
        readonly List<NetworkProjectile> shotsSent = new List<NetworkProjectile>(); void SendPlayerShots(List<PlayerShot> shots,int first,int count) { shotsSent.Add(shots[first].frame); }
        static class PerfArms { public static bool reuse; public static bool Candidate(string arm) { return reuse; } }
        readonly List<tk2dBaseSprite> perfP2SpriteScratch = new List<tk2dBaseSprite>(), perfArmsSpriteScratch = new List<tk2dBaseSprite>();
        readonly Dictionary<TrailController,PlayerTrailSource> localPlayerTrails = new Dictionary<TrailController,PlayerTrailSource>();
        readonly List<KeyValuePair<TrailController,PlayerTrailSource>> scratchTrailSnapshot = new List<KeyValuePair<TrailController,PlayerTrailSource>>();
        readonly Dictionary<MeshFilter,LocalPlayerMesh> localPlayerMeshes = new Dictionary<MeshFilter,LocalPlayerMesh>();
        readonly HashSet<string> unresolvedPlayerMeshes=new HashSet<string>(); uint nextPlayerMeshId;
        const uint Magic=0x4D475445; const byte ProtocolRevision=255; bool IsClient; byte mySlot;
        void ForgetLocalPlayerMesh(MeshFilter filter) { localPlayerMeshes.Remove(filter); }
        // Only player gun kinds reach this adapter. Omit the enemy/trap lookup and use the real player resolver.
        Projectile ResolveProjectilePrefab(NetworkProjectile frame,object enemy) { return ResolvePlayerShotPrefab(frame); }
        bool OneMesh(Projectile projectile,int localId,int part) {
            if (localPlayerMeshes.Count!=1) return false;
            var local=localPlayerMeshes.Values.Single(); var frame=local.frame;
            frame.vertices=new Vector3[4]; frame.uv=new Vector2[4]; frame.colors=new Color32[4];
            byte[] bytes=BuildPlayerMeshPacket(frame,0,4);
            return local.projectile==projectile && bytes[4]==0x79 && bytes[21]==part && BitConverter.ToUInt16(bytes,16)==pickupWireMap.ToWirePickupId(localId,true);
        }

        static int checks, failures;
        static void Check(bool ok,string label) { checks++; if (!ok) { failures++; Console.WriteLine("FAIL "+label); } }
        const ushort Safe = 930, Unknown = 901, Passive = 945;
        static PickupObjectDatabase Stock(string slots, bool warm) {
            var db = new PickupObjectDatabase();
            foreach(char kind in slots) { int id=db.Objects.Count; db.Objects.Add(kind=='G' ? new Gun(id) : kind=='I' ? new PickupObject {PickupObjectId=id} : null); }
            PickupObjectDatabase.Bundle=db; if (warm) PickupObjectDatabase.m_instance=db;
            if (PickupObjectDatabase.Instance!=db || !(db.Objects[0] is Gun) || db.Objects[11]!=null) throw new Exception("invalid stock fixture");
            return db;
        }
        static bool Accepts(CompatPickupWireMap host, CompatPickupWireMap client) {
            int header=ContentManifest.HelloSize;
            var hello = new byte[header+CompatCatalogHello.TrailerBytes];
            CompatCatalogHello.Write(hello,header,client.CatalogStamp,client.LayoutStamp);
            return CompatCatalogHello.Matches(hello,header,host.CatalogStamp,host.LayoutStamp);
        }
        void StockCase(string slots,bool warm) {
            var db=Stock(slots,warm);
            Check(CompatApi.RegisterPickup("alias:lamp",0),"stock-explicit-alias-registered");
            Check(LocalContentFingerprint()!=0 && CompatApi.InstalledPickups!=null,"stock-freeze-completes");
            var prior=CompatPickupWireMap.Build(db.Objects,new CompatPickupCatalog());
            Check(warm ? pickupWireMap.ShadowGun(0)==null : pickupWireMap.ShadowGun(0)==db.Objects[0],"cold-reference-required-even-with-alias");
            Check(pickupWireMap.HasExternal==warm && Accepts(prior,pickupWireMap)==!warm && Accepts(pickupWireMap,prior)==!warm,"only-original-stock-shares-shadow-policy");
            Check(warm || prior.LayoutStamp==pickupWireMap.LayoutStamp,"stock-layout-unchanged");
        }
        void ReplacedCase(string slots) {
            var db=Stock(slots,false); var intact=CompatPickupWireMap.Build(db.Objects,new CompatPickupCatalog());
            db.Objects[1]=new Gun(1); // Only change: occupied stock slot now has an impostor with the same GUID.
            Check(LocalContentFingerprint()!=0 && pickupWireMap.ShadowGun(1)==null && pickupWireMap.ShadowGun(0)==db.Objects[0],"single-stock-replacement-refused");
            Check(pickupWireMap.HasExternal && intact.CatalogStamp==pickupWireMap.CatalogStamp && intact.LayoutStamp!=pickupWireMap.LayoutStamp && !Accepts(intact,pickupWireMap) && !Accepts(pickupWireMap,intact),"occupied-slot-replacement-must-not-use-short-hello");
        }
        PickupObjectDatabase Mixed(string slots) {
            var db=Stock(slots,false);
            // Same slot, class and encounter GUID as the asset, but NOT the object read in the cold getter.
            db.Objects[1]=new Gun(1); db.Objects[2]=new Gun(2); db.Objects[3]=new Gun(3);
            db.Objects[11]=new Gun(11); while(db.Objects.Count<=Passive) db.Objects.Add(null);
            db.Objects[Safe]=new Gun(Safe); db.Objects[Unknown]=new Gun(Unknown); db.Objects[Passive]=new PickupObject {PickupObjectId=Passive};
            Check(CompatApi.RegisterPickup("m:renamed",2) && CompatApi.RegisterShadowSafeGun("m:replacement",3),"occupied-replacements-declared");
            Check(CompatApi.RegisterPickup("m:unknown",Unknown) && CompatApi.RegisterShadowSafeGun("m:safe",Safe),"external-register");
            // Registration precedes content discovery; an opt-in cannot turn a non-gun into a gun.
            CompatApi.RegisterShadowSafeGun("m:not-a-gun",Passive);
            Check(LocalContentFingerprint()!=0 && CompatApi.InstalledPickups!=null,"actual-manifest-binds-and-freezes");
            return db;
        }
        void PolicyCase(string slots) {
            var db=Mixed(slots); var map=pickupWireMap;
            Check(map.ShadowGun(0)==db.Objects[0] && map.ShadowGun(1)==null && map.ShadowGun(2)==null,"same-slot-same-guid-different-prefab-refused");
            Check(map.ShadowGun(3)==db.Objects[3] && map.ShadowGun(11)==null && map.ToWirePickupId(11,true)>=824,"opted-replacement-not-unreviewed-hole");
            Check(map.ShadowGun(Safe)==db.Objects[Safe] && map.ShadowGun(Unknown)==null && map.ShadowGun(Passive)==null && map.ShadowGun(NoRemoteGun)==null,"declared-only-real-guns");
            Check(!CompatApi.RegisterShadowSafeGun("m:unknown",Unknown) && !CompatApi.RegisterShadowSafeGun("late:new",950) && CompatApi.RegisterShadowSafeGun("m:safe",Safe),"frozen-api-rejects-promotion-or-new-key");
            Check(map.ShadowGun(Unknown)==null && map.ShadowGun(950)==null,"late-api-did-not-enable-gun");
        }
        void CompatibilityCase(string slots) {
            var db=Mixed(slots); var catalog=CompatApi.InstalledPickups;
            var same=CompatPickupWireMap.Build(db.Objects,catalog); same.BindShadowGuns(db.Objects,stockShadowGuns,catalog,new HashSet<int>{3,Safe,Passive});
            Check(Accepts(pickupWireMap,same) && Accepts(same,pickupWireMap),"equal-declarations-compatible");
            foreach (int omit in new[]{3,(int)Safe}) {
                var other=CompatPickupWireMap.Build(db.Objects,catalog); var declarations=new HashSet<int>{3,Safe,Passive}; declarations.Remove(omit);
                other.BindShadowGuns(db.Objects,stockShadowGuns,catalog,declarations);
                Check(other.LayoutStamp!=pickupWireMap.LayoutStamp && other.CatalogStamp==pickupWireMap.CatalogStamp && !Accepts(other,pickupWireMap) && !Accepts(pickupWireMap,other),"same-id-different-policy-incompatible/"+omit);
            }
        }
        void EquipCase(string slots) {
            var db=Mixed(slots); var approved=(Gun)db.Objects[Safe]; var lamp=(Gun)db.Objects[0];
            db.Objects[Safe]=new Gun(Safe); // Mutation AFTER admission. Never ask GetById again to instantiate.
            int wire=pickupWireMap.ToWirePickupId(Safe,true); Check(wire!=Safe && pickupWireMap.FromWirePickupId(Safe,true)<0,"fixture-detects-second-wire-translation");
            var p=new Peer { remoteGunId=0 }; var ghost=new GameObject();
            remoteSecondarySamples[1]=new RemoteSecondarySample { present=true }; desc.secondaryGunId=Unknown;
            TickShadowPlayer(p,ghost); var rig=shadowPeers[1]; var inventory=rig.pc.inventory;
            Check(rig.activeGun!=null && rig.activeGun.Original==lamp && rig.secondaryGun==null && inventory.m_guns.Count==1,"fresh-rig-lamp-zero-unknown-offhand");
            var old=rig.activeGun; desc.secondaryGunId=(ushort)pickupWireMap.FromWirePickupId(wire,true); p.remoteGunId=Unknown;
            TickShadowPlayer(p,ghost); var copy=rig.secondaryGun;
            Check(rig.activeGun==null && copy!=null && copy.Original==approved && inventory.m_currentSecondaryGun==copy,"equip-uses-frozen-prefab");
            Check(old!=null && old.ceased && !old.gameObject.activeInHierarchy && !inventory.m_gunStowedTime.ContainsKey(old),"old-gun-stopped-and-removed");
            int clones=UnityEngine.Object.Clones.Count; TickShadowPlayer(p,ghost);
            Check(copy==rig.secondaryGun && clones==UnityEngine.Object.Clones.Count,"repeat-frame-reuses-clone");
            p.presGunPlayed=true; p.presGunId=Safe; desc.secondaryGunId=Unknown; TickShadowPlayer(p,ghost);
            Check(rig.activeGun!=null && rig.activeGun.Original==approved && rig.secondaryGun==null && inventory.m_currentGun==rig.activeGun && inventory.m_currentSecondaryGun==null,"reverse-primary-secondary");
            p.presGunId=NoRemoteGun; desc.secondaryGunId=0; TickShadowPlayer(p,ghost);
            Check(rig.activeGun==null && rig.secondaryGun!=null && rig.secondaryGun.Original==lamp,"ffff-primary-lamp-offhand");
            desc.secondaryGunId=NoRemoteGun; TickShadowPlayer(p,ghost);
            Check(inventory.m_guns.Count==0 && inventory.m_gunStowedTime.Count==0 && rig.secondaryGun==null && rig.activeGunId==NoRemoteGun,"ffff-empty-both-hands");
        }

        PlayerController LocalPlayer(Gun main,Gun off) {
            var player=new PlayerController(); GameManager.Instance.PrimaryPlayer=player;
            player.inventory.m_currentGun=main; player.inventory.m_currentSecondaryGun=off;
            main.CurrentOwner=off.CurrentOwner=player; return player;
        }
        // Reduced native firing IL: arg0=gun, arg1=module. Execute the output IL for
        // normal, mirrored and beam setter sites. No test code calls the observer directly.
        static readonly Action<Gun,ProjectileModule,Projectile,Projectile> shoot=MakeFiring(false), beginBeam=MakeFiring(true);
        static Action<Gun,ProjectileModule,Projectile,Projectile> MakeFiring(bool beam) {
            var sig=typeof(Action<Gun,ProjectileModule,Projectile,Projectile>);
            var method=new DynamicMethod(beam?"begin_beam":"shoot_single",typeof(void),new[]{typeof(Gun),typeof(ProjectileModule),typeof(Projectile),typeof(Projectile)},typeof(Gun),true);
            var il=method.GetILGenerator(); var setter=AccessTools.PropertySetter(typeof(Gun),"LastProjectile");
            var shape=new List<CodeInstruction>{new CodeInstruction(OpCodes.Ldarg_0),new CodeInstruction(OpCodes.Ldarg_2),new CodeInstruction(beam?OpCodes.Callvirt:OpCodes.Call,setter)};
            if (!beam) shape.AddRange(new[]{new CodeInstruction(OpCodes.Ldarg_0),new CodeInstruction(OpCodes.Ldarg_3),new CodeInstruction(OpCodes.Callvirt,setter)});
            shape.Add(new CodeInstruction(OpCodes.Ret));
            foreach(var op in ObserveGunShotModule(shape)) {
                if(op.operand is MethodInfo) il.Emit(op.opcode,(MethodInfo)op.operand); else il.Emit(op.opcode);
            }
            return (Action<Gun,ProjectileModule,Projectile,Projectile>)method.CreateDelegate(sig);
        }
        static void SetOwner(PlayerController player,Projectile p) {
            p.Owner=player; if(p.PossibleSourceGun==null) p.PossibleSourceGun=player.CurrentGun;
            ShadowProjectileOwnerSet(p,player);
        }
        static void Fire(PlayerController player,Gun gun,Projectile p,ProjectileModule module=null) {
            if(p.beam!=null) beginBeam(gun,module??gun.singleModule,p,null);
            else shoot(gun,module??gun.singleModule,new Projectile(),p); // p is the second (mirrored) setter site.
            SetOwner(player,p);
        }
        void Route(PlayerController player,Projectile p,Gun source,bool shadow,bool shot,bool mesh,int template,string label) {
            Check(PlayerShotSourceId(p)==(source==null ? -1 : source.PickupObjectId) && ShadowDrawsPlayerShot(player,p)==shadow,label+"/source-and-shadow");
            shotsSent.Clear(); CapturePlayerShotNative(p,new PlayerShotProductionContext {player=player});
            Check(shotsSent.Count==(shot?1:0) && (!shot || (shotsSent[0].projectile==p && shotsSent[0].template==pickupWireMap.ToWirePickupId(template,true))),label+"/0x77");
            StaticReferenceManager.AllProjectiles.Clear(); StaticReferenceManager.AllProjectiles.Add(p);
            localPlayerTrails.Clear();
            for(int mode=0;mode<3;mode++) {
                localPlayerMeshes.Clear(); PerfArms.reuse=mode==1;
                if(mode==2) DiscoverLocalPlayerMeshesListReuse(); else DiscoverLocalPlayerMeshes();
                Check(mesh ? OneMesh(p,template,0) : localPlayerMeshes.Count==0,label+"/0x79-scan-"+mode);
            }
            var trail=new TrailController {specRigidbody=new SpeculativeRigidbody {projectile=p}};
            PlayerTrailStarted(trail); Check(localPlayerTrails.ContainsKey(trail)==mesh,label+"/0x79-trail");
            localPlayerMeshes.Clear(); PlayerChainLightningLinkUpdated(new ChainLightningModifier {projectile=p},new tk2dTiledSprite());
            Check(mesh ? OneMesh(p,template,33) : localPlayerMeshes.Count==0,label+"/0x79-chain");
        }
        Gun LiveGun(PickupObjectDatabase db,int id) {
            var prefab=(Gun)db.Objects[id]; prefab.singleModule.projectiles.Add(new Projectile());
            return new Gun(id) {Original=prefab}; // The owner's gun is a native instance, NOT the database asset.
        }
        void RoutesCase(string slots) {
            var db=Mixed(slots); var safe=LiveGun(db,Safe); var unknown=LiveGun(db,Unknown);
            var player=LocalPlayer(safe,unknown); var p=new Projectile(); Fire(player,unknown,p);
            Check(p.PossibleSourceGun==safe,"secondary-does-not-overwrite-gameplay-field");
            Route(player,p,unknown,false,true,true,Unknown,"unknown-secondary");
            p=new Projectile(); Fire(player,safe,p); Route(player,p,safe,true,false,false,0,"approved-primary");
            player=LocalPlayer(unknown,safe); p=new Projectile(); Fire(player,safe,p);
            Route(player,p,safe,true,false,false,0,"approved-secondary");
            p=new Projectile(); Fire(player,unknown,p); Route(player,p,unknown,false,true,true,Unknown,"unknown-primary");
            player=LocalPlayer(safe,unknown);
            p=new Projectile {Owner=player}; Route(player,p,null,false,true,true,Safe,"unsourced-with-approved-current");
            p=new Projectile {Owner=player,PossibleSourceGun=unknown}; Route(player,p,null,false,true,true,Unknown,"explicit-template-hint-not-firing-evidence");
            // Item-spawned bullet: no Gun.LastProjectile event. The native Owner setter
            // supplied CurrentGun itself. This is not evidence that the gun fired this shot.
            p=new Projectile(); SetOwner(player,p);
            Check(p.PossibleSourceGun==safe && !ShadowDrawsPlayerShot(player,p),"native-owner-default-is-not-proof-of-shot");
            Route(player,p,null,false,true,true,Safe,"item-shot-owner-default");
            p=new Projectile {Owner=player,PossibleSourceGun=safe,beam=new BeamController{Gun=unknown}};
            Route(player,p,null,false,false,true,Unknown,"unknown-beam-template-hint");
            p=new Projectile {Owner=player,PossibleSourceGun=unknown,beam=new BeamController{Gun=safe}};
            Route(player,p,null,false,false,true,Safe,"child-beam-inherits-approved-gun");
            p=new Projectile {Owner=player,beam=new BeamController()}; Route(player,p,null,false,false,true,Safe,"unsourced-beam");
            cfgShadowPlayerGuns.Value=false; p=new Projectile(); Fire(player,safe,p);
            Route(player,p,safe,false,true,true,Safe,"shadow-disabled");
        }
        void ModuleCase(string slots) {
            var db=Mixed(slots); var safe=LiveGun(db,Safe); var donor=LiveGun(db,Unknown);
            var player=LocalPlayer(safe,donor);
            var first=new Projectile(); var mirror=new Projectile(); shoot(safe,safe.singleModule,first,mirror);
            SetOwner(player,first); SetOwner(player,mirror);
            Check(safe.LastProjectile==mirror && PlayerShotSourceId(first)==Safe && PlayerShotSourceId(mirror)==Safe,"both-native-setters-preserved-and-observed");
            Route(player,first,safe,true,false,false,0,"normal-module");
            var beam=new Projectile {beam=new BeamController {Gun=safe}}; Fire(player,safe,beam);
            Route(player,beam,safe,true,false,false,0,"normal-beam-module");
            // The donor bullet is not in the receiving gun prefab. Different collection as well as name.
            var donorPrefab=((Gun)db.Objects[Unknown]).singleModule.projectiles[0];
            donorPrefab.name="donor-shot"; donorPrefab.sprite.Collection=new tk2dSpriteCollectionData { name="donor" };
            foreach(bool ductTape in new[]{true,false}) {
                var module=new ProjectileModule {IsDuctTapeModule=ductTape,isExternalAddedModule=!ductTape}; module.projectiles.Add(donorPrefab);
                foreach(bool isBeam in new[]{false,true}) {
                    var shot=new Projectile { name="donor-shot(Clone)",beam=isBeam?new BeamController {Gun=safe}:null };
                    shot.sprite.Collection=donorPrefab.sprite.Collection; Fire(player,safe,shot,module);
                    Route(player,shot,null,false,!isBeam,true,Unknown,(ductTape?"duct-tape":"externally-added")+(isBeam?"-beam":"-shot"));
                }
            }
        }
        void ReuseCase(string slots) {
            var db=Mixed(slots); var safe=LiveGun(db,Safe); var unknown=LiveGun(db,Unknown);
            var player=LocalPlayer(safe,unknown); var p=new Projectile(); Fire(player,unknown,p);
            player.inventory.m_currentGun=unknown; player.inventory.m_currentSecondaryGun=safe;
            Check(PlayerShotSourceId(p)==Unknown,"source-survives-hand-swap");
            player.inventory.m_currentGun=safe; player.inventory.m_currentSecondaryGun=unknown;
            NetworkProjectileReused(p); p.PossibleSourceGun=null;
            Check(PlayerShotSourceId(p)==-1,"pool-clears-previous-source");
            Fire(player,safe,p);
            Check(safe.LastProjectile==p && unknown.LastProjectile==p && PlayerShotSourceId(p)==Safe,"pool-both-last-projectile-but-fired-by-primary");
            NetworkProjectileReused(p); p.PossibleSourceGun=null; Fire(player,unknown,p);
            Check(PlayerShotSourceId(p)==Unknown,"pool-both-last-projectile-but-fired-by-offhand");
            p.Owner=new GameActor(); ShadowProjectileOwnerSet(p,p.Owner); Check(PlayerShotSourceId(p)==-1,"ownership-transfer-forgets-secondary");
            p.PossibleSourceGun=null; Fire(player,unknown,p); ForgetFiredShot(p); Check(PlayerShotSourceId(p)==-1,"destroy-forgets-fired-gun");
            // DestroyCurrentGun destroys the held instance, not its outstanding projectiles.
            var inFlight=new Projectile(); Fire(player,safe,inFlight); safe.destroyed=true;
            Check(!ReferenceEquals(safe,null) && safe==null,"fixture-destroyed-gun-uses-unity-null");
            Check(ShadowDrawsPlayerShot(player,inFlight),"in-flight-shot-stays-on-shadow-after-gun-destruction");
            shotsSent.Clear(); CapturePlayerShotNative(inFlight,new PlayerShotProductionContext {player=player});
            Check(shotsSent.Count==0,"gun-destruction-does-not-start-0x77");
            // Guided / bouncing / custom-motion projectiles route to authoritative 0x77/0x78/0x79 even on an approved gun,
            // while beams on an approved gun remain on shadow (0 Hz on 0x79).
            var liveSafe=LiveGun(db,Safe); liveSafe.CurrentOwner=player;
            var relayShot=new Projectile { requiresAuthoritativeRelay=true };
            Fire(player,liveSafe,relayShot);
            Route(player,relayShot,liveSafe,false,true,true,Safe,"authoritative-relay-shot-uses-0x77-and-0x79");
            var safeBeam=new Projectile { beam=new BeamController { Gun=liveSafe }, requiresAuthoritativeRelay=true };
            Fire(player,liveSafe,safeBeam);
            Route(player,safeBeam,liveSafe,true,false,false,0,"approved-beam-stays-on-shadow-not-0x79");
        }
        void ShadowIsolation(string slots, bool old) {
            var db=Mixed(slots);
            var hooks=new Harmony(); if(old) C384InstallShadowPlayerHooks(hooks); else InstallShadowPlayerHooks(hooks);
            var local=new PlayerController(); // both real gamepads must survive a shadow
            var coop=new PlayerController{PlayerIDX=1}; var shadow=new PlayerController{PlayerIDX=-1}; shadowPlayerSet.Add(shadow);
            var gm=GameManager.Instance; gm.cached=new[]{coop,shadow,local}; var roster=gm.AllPlayers;
            Check(old ? roster.Contains(shadow) : roster.SequenceEqual(new[]{local,coop}) && ReferenceEquals(roster,gm.AllPlayers),"native-roster-and-cache/old="+old);
            foreach(var p in roster) BraveInput.GetInstanceForPlayer(p.PlayerIDX);
            Check(BraveInput.created==(old?3:2),"native-ui-input-enumeration/old="+old);
            Check((BraveInput.GetInstanceForPlayer(-1)!=null)==old && BraveInput.GetInstanceForPlayer(1)!=null,"negative-vs-real-input/old="+old);
            var rig=new ShadowPeerRig{pc=shadow,root=new GameObject()}; var gun=new Gun(2){CurrentOwner=shadow,shakeBeforeProjectile=true};gun.transform.parent=new Transform();
            bool failed=false;try { if(old) C384DriveShadowGun(rig,gun,ref rig.wasFiring,Vector3.zero,0,Vector2.zero,true);
                else DriveShadowGun(1,rig,gun,ref rig.wasFiring,ref rig.lastPrimaryShot,Vector3.zero,0,Vector2.zero,1,PhaseFire,1);
            } catch(InvalidOperationException ex){if(ex.Message!="shadow vibration before projectile")throw;failed=true;}
            Check(failed==old && gun.attacks==(old?0:1) && shadowActionDepth==0,"gun-shake-must-not-abort-before-bullet/old="+old);
            if(!old) {
                var badGun=new Gun(99){CurrentOwner=shadow,throwOnAttack=true};badGun.transform.parent=new Transform();
                bool badFired=false; ushort badShot=0;
                DriveShadowGun(1,rig,badGun,ref badFired,ref badShot,Vector3.zero,0,Vector2.zero,1,PhaseFire,1);
                Check(shadowDriveErrorGunIds.Contains(99) && shadowActionDepth==0,"drive-exception-contained-and-logged-once");
            }
            Check(Harmony.Allows(typeof(CameraController),"DoGunScreenShake",null,default(Vector2),null,local) && Harmony.Allows(typeof(PlayerController),"DoVibration",local)
                && Harmony.Allows(typeof(PlayerController),"DoVibration",shadow)==old && Harmony.Allows(typeof(Gun),"Reload",gun)==old,"feedback-owned-by-real-player/old="+old);
            foreach(var beam in new BeamController[]{new BasicBeamController{Gun=new Gun(Safe)},new RaidenBeamController{Gun=new Gun(Safe)},new ReverseBeamController{Gun=new Gun(Safe)}}) {
                shadowBeams.Add(beam); object[] args={beam}; Harmony.InvokeHook(beam.GetType(),"LateUpdatePosition",false,args);
                Check(ShadowEffectVoidPrefix()==old,"beam-frame-effects/"+beam.GetType().Name+"/old="+old);
                Harmony.InvokeHook(beam.GetType(),"LateUpdatePosition",true,args);Check(ShadowEffectVoidPrefix(),"beam-finalizer-restores-real-effects");
            }
            if(!old) {
                var unapproved=new BasicBeamController{Gun=new Gun(999),Owner=shadow}; shadowBeams.Add(unapproved);
                object allow=Harmony.InvokeHook(typeof(BasicBeamController),"LateUpdatePosition",false,new object[]{unapproved});
                Check(allow is bool && !(bool)allow && ShadowEffectVoidPrefix(),"unapproved-beam-blocked-by-pr14-red-light-3");
            }
        }
        void ShadowDriveCase(string slots,bool old) {
            var db=Mixed(slots); var main=(Gun)db.Objects[Safe]; var off=(Gun)db.Objects[0];
            main.gameObject.activeSelf=false; main.RawSourceVolley=new ProjectileVolleyData{projectiles=new List<ProjectileModule>{main.singleModule,new ProjectileModule{shootStyle=ProjectileModule.ShootStyle.Beam}}};
            var peer=new Peer{remoteGunId=Safe,remoteGunState=1,remoteGunAngle=32768,remoteGunOffset=new Vector2(2,3)};
            var ghost=new GameObject(); ghost.transform.position=new Vector3(5,4,0);desc.secondaryGunId=0;
            remoteSecondarySamples[1]=new RemoteSecondarySample{present=true,state=1,angle=0,offset=new Vector2(-1,2)};
            Action tick=()=>{if(old)C384TickShadowPlayer(peer,ghost);else TickShadowPlayer(peer,ghost);}; tick();
            var rig=shadowPeers[1]; var gun=rig.activeGun; var second=rig.secondaryGun;
            Check(gun.gameObject.activeSelf==!old && !gun.sprite.renderer.enabled,"inactive-prefab-activated-hidden/old="+old);
            Check((gun.transform.parent!=second.transform.parent)==!old,"independent-pivots/old="+old);
            Check((Math.Abs(gun.lastBirth.x-6)<.001 && Math.Abs(gun.lastBirth.y-7.25)<.001 && gun.sprite.FlipY)==!old,"rotated-mirrored-birth/old="+old);
            Check((Math.Abs(second.lastBirth.x-5)<.001 && Math.Abs(second.lastBirth.y-6.25)<.001)==!old,"offhand-world-birth/old="+old);
            gun.gameObject.SetActive(true); gun.IsFiring=false;Time.unscaledTime+=0.2f;int before=gun.attacks;tick();
            Check(gun.attacks-before==(old?0:1),"nondefault-beam-restarted/old="+old);
            main.RawSourceVolley=gun.RawSourceVolley=null; gun.singleModule.shootStyle=ProjectileModule.ShootStyle.Automatic;
            peer.remoteGunState=0;remoteSecondarySamples[1]=new RemoteSecondarySample{present=true};tick();
            var player=LocalPlayer(main,off); var p=new Projectile(); Fire(player,main,p);Fire(player,off,new Projectile());
            ushort id=0,secId=0;before=gun.attacks;int secBefore=second.attacks,cont=gun.continues;
            for(int i=0;i<4;i++) {
                byte state=primaryShot.Sample(main,PhaseIdle,ref id,id),other=secondaryShot.Sample(off,PhaseIdle,ref secId,secId);
                Check(state==(i<3?128:0) && other==state && id==1 && secId==1,"one-operation-three-retries-no-held/"+i);
                peer.remoteGunState=state;peer.remoteOperationId=id;remoteSecondarySamples[1]=new RemoteSecondarySample{present=true,state=other,operationId=secId};
                tick();tick();
            }
            Check(gun.attacks-before==(old?0:1) && second.attacks-secBefore==(old?0:1) && gun.continues==cont && !gun.IsFiring,"one-fast-tap-per-hand-or-old-reader-ignores-marker/old="+old);
            if(old) {
                int a=3,b=3;bool ae=true,be=true;before=gun.attacks;cont=gun.continues;
                second.singleModule.shootStyle=ProjectileModule.ShootStyle.Automatic;int offContinues=second.continues;
                for(int i=0;i<4;i++) {
                    byte s,os,ph,oph;Fix7Sample(main,off,ref a,ref b,ref ae,ref be,ref id,ref secId,out s,out os,out ph,out oph);
                    peer.remoteGunState=s;peer.remotePhase=ph;peer.remoteOperationId=id;
                    remoteSecondarySamples[1]=new RemoteSecondarySample{present=true,state=os,phase=oph,operationId=secId};tick();
                }
                Check(gun.attacks==before+1 && gun.continues==cont+2 && second.continues==offContinues+2 && !gun.IsFiring,"fix7-real-writer-continued-both-released-automatic-guns");
            } else {
                desc.gunId=Safe;desc.handAnchor=new Vector2(2,3);desc.secondaryHandAnchor=new Vector2(-1,2);
                peer.remoteGunOffset=Vector2.zero;peer.remoteGunAngle=16384;peer.remoteOperationId++;
                remoteGunVisuals[1]=new RemoteGunVisual{drawReady=true,gunId=Safe,mirrored=true};
                remoteSecondaryGunVisuals[1]=new RemoteGunVisual{drawReady=true,gunId=0,mirrored=false};
                remoteSecondarySamples[1]=new RemoteSecondarySample{present=true,state=ShadowShotBit,operationId=(ushort)(secId+1),angle=16384};
                gun.sprite.FlipY=false;peer.remoteGunState=ShadowShotBit;tick();
                Check(gun.sprite.FlipY && !second.sprite.FlipY && gun.transform.parent.position.x==7 && second.transform.parent.position.x==4,"descriptor-anchors-and-independent-visual-hysteresis");
                before++;secId++;remoteSecondarySamples[1]=new RemoteSecondarySample{present=true};
                peer.remoteOperationId++;peer.remoteGunState=0;tick();Check(gun.attacks-before==1,"legacy-id-without-shot-bit-not-a-shot");
                peer.remoteGunState=1;before=gun.attacks;tick();tick();peer.remoteGunState=0;tick();
                Check(gun.attacks==before+1 && gun.continues==cont+1 && !gun.IsFiring,"real-automatic-hold-continues-then-stops");
                Time.frameCount++;Fire(player,off,new Projectile());Time.frameCount++;Fire(player,off,new Projectile());
                secBefore=second.attacks;
                for(int i=0;i<3;i++){byte state=secondaryShot.Sample(off,PhaseIdle,ref secId,secId);remoteSecondarySamples[1]=new RemoteSecondarySample{present=true,state=state,operationId=secId};tick();}
                Check(second.attacks==secBefore+2 && !second.IsFiring,"two-taps-between-poses-no-volley-duplicates");
                Time.frameCount++;Fire(player,off,new Projectile());Check(secondaryShot.Sample(main,PhaseIdle,ref secId,secId)==0 && secondaryShot.Sample(off,PhaseIdle,ref secId,secId)==0,"swap-drops-unpublished-shot");
                Time.frameCount++;Fire(player,off,new Projectile());Check(secondaryShot.Sample(off,PhaseReload,ref secId,secId)==ShadowShotBit,"last-bullet-reload-preserves-shot-pulse");
                Time.frameCount++;Fire(player,off,new Projectile());Check(secondaryShot.Sample(off,PhaseThrownOut,ref secId,secId)==0 && secondaryShot.Sample(off,PhaseIdle,ref secId,secId)==0,"thrown-out-drops-shot-pulse");
            }
        }
        void TrickGunCase(string slots) {
            var db = Mixed(slots);
            // 1) Shellegun-style (primary volley -> alternate beam volley -> back to primary)
            var prefab464 = (Gun)db.Objects[Safe];
            var primaryMod = new ProjectileModule { shootStyle = ProjectileModule.ShootStyle.SemiAutomatic };
            var altBeamMod = new ProjectileModule { shootStyle = ProjectileModule.ShootStyle.Beam };
            var primaryVolley = new ProjectileVolleyData { projectiles = new List<ProjectileModule> { primaryMod } };
            var altVolley = new ProjectileVolleyData { projectiles = new List<ProjectileModule> { altBeamMod } };
            prefab464.IsTrickGun = true;
            prefab464.TrickGunAlternatesHandedness = true;
            prefab464.rawVolley = primaryVolley;
            prefab464.alternateVolley = altVolley;
            prefab464.reloadAnimation = "shell_reload";
            prefab464.alternateReloadAnimation = "beam_reload";
            prefab464.gunSwitchGroup = "shotgun";
            prefab464.alternateSwitchGroup = "laser";

            var shadow = new PlayerController { PlayerIDX = -1 };
            shadowPlayerSet.Add(shadow);
            var rig = new ShadowPeerRig { pc = shadow, root = new GameObject() };
            var gun464 = new Gun(Safe) {
                CurrentOwner = shadow,
                IsTrickGun = true,
                TrickGunAlternatesHandedness = true,
                rawVolley = primaryVolley,
                alternateVolley = altVolley,
                reloadAnimation = "shell_reload",
                alternateReloadAnimation = "beam_reload",
                gunSwitchGroup = "shotgun",
                alternateSwitchGroup = "laser",
                ClipCapacity = 6,
                ClipShotsRemaining = 0,
                strictModuleDataCheck = true,
                RuntimeModuleData = new Dictionary<ProjectileModule, ModuleShootData> {
                    { primaryMod, new ModuleShootData { needsReload = true, numberShotsFired = 6 } }
                }
            };
            gun464.transform.parent = new Transform();

            // Sender-side stateless IsLocalTrickGunAlternate check (no dict entry)
            Check(!IsLocalTrickGunAlternate(gun464), "trickgun-local-primary-false");
            // Swap to alternate beam form + fire in same DriveShadowGun tick (MoveBulletsIntoClip + Attack)
            DriveShadowGun(1, rig, gun464, ref rig.wasFiring, ref rig.lastPrimaryShot, Vector3.zero, 0, Vector2.zero, (byte)(64 | 1), PhaseFire, 1);
            Check(rig.primaryTrickAlternate && gun464.attacks == 1 && gun464.Volley == altVolley, "trickgun-464-swap-to-alt-fires-without-keynotfound");
            Check(gun464.RuntimeModuleData.ContainsKey(altBeamMod) && !gun464.RuntimeModuleData[altBeamMod].needsReload && gun464.RuntimeModuleData[altBeamMod].beamKnockbackID == -1, "trickgun-464-alt-module-data-backfilled");
            Check(shadow.stats.recalculateCalls == 0 && shadow.handAttachmentCalls == 1, "trickgun-464-no-recalculate-and-handedness-updated");
            Check(IsLocalTrickGunAlternate(gun464), "trickgun-local-alt-true-stateless");

            // Attach an active Dissipate/Persist beam before swapping back to primary
            var order = new List<string>();
            var activeBeam = new BasicBeamController { Gun = gun464, Owner = shadow, callOrder = order };
            shadowBeams.Add(activeBeam);
            gun464.ActiveBeams.Add(new ModuleShootData { beam = activeBeam, beamKnockbackID = 42 });

            DriveShadowGun(1, rig, gun464, ref rig.wasFiring, ref rig.lastPrimaryShot, Vector3.zero, 0, Vector2.zero, 1, PhaseFire, 2);
            Check(!rig.primaryTrickAlternate && gun464.attacks == 2 && gun464.Volley == primaryVolley, "trickgun-464-swap-back-to-primary-fires");
            Check(gun464.clearBeamsCalls == 2 && gun464.ActiveBeams.Count == 0 && !shadowBeams.Contains(activeBeam), "trickgun-464-active-beam-cleared-and-untracked");
            Check(order.Count == 2 && order[0] == "CeaseAttack" && order[1] == "DestroyBeam", "trickgun-464-clearbeams-before-destroybeam");

            // 2) Combine Rifle-style (519): modifiedVolley stale + MoveBulletsIntoClip with ClipShotsRemaining=0
            var mod519A = new ProjectileModule { shootStyle = ProjectileModule.ShootStyle.Automatic };
            var mod519B = new ProjectileModule { shootStyle = ProjectileModule.ShootStyle.Charged };
            var gun519 = new Gun(519) {
                CurrentOwner = shadow,
                IsTrickGun = true,
                rawVolley = new ProjectileVolleyData { projectiles = new List<ProjectileModule> { mod519A } },
                modifiedVolley = new ProjectileVolleyData { projectiles = new List<ProjectileModule> { mod519A } },
                alternateVolley = new ProjectileVolleyData { projectiles = new List<ProjectileModule> { mod519B } },
                ClipCapacity = 30,
                ClipShotsRemaining = 0,
                strictModuleDataCheck = true,
                RuntimeModuleData = new Dictionary<ProjectileModule, ModuleShootData> { { mod519A, new ModuleShootData() } }
            };
            gun519.transform.parent = new Transform();
            bool firing519 = false; ushort shot519 = 0; rig.primaryTrickAlternate = false;
            DriveShadowGun(1, rig, gun519, ref firing519, ref shot519, Vector3.zero, 0, Vector2.zero, (byte)(64 | 1), PhaseFire, 3);
            Check(gun519.modifiedVolley == null && gun519.ClipShotsRemaining == 30 && gun519.attacks == 1, "trickgun-519-clears-modified-volley-and-reloads-clip");

            // 3) NeutralizeShadowProjectile: shadow beams exempt from discard even when shadowDiscardActiveShot is true
            bool prevDiscard = shadowDiscardActiveShot;
            shadowDiscardActiveShot = true;
            try {
                var beamObj = new BasicBeamController { Gun = gun464, Owner = shadow };
                var beamProj = new Projectile { beam = beamObj, requiresAuthoritativeRelay = true };
                NeutralizeShadowProjectile(beamProj);
                Check(beamProj.enabled && beamProj.gameObject.activeInHierarchy && shadowBeams.Contains(beamObj) && !beamObj.HitsPlayers && !beamObj.angularKnockback, "trickgun-shadow-beam-exempt-from-discard");

                var normalRelayProj = new Projectile { requiresAuthoritativeRelay = true };
                NeutralizeShadowProjectile(normalRelayProj);
                Check(!normalRelayProj.enabled && !normalRelayProj.gameObject.activeInHierarchy, "trickgun-nonbeam-relay-still-discarded");
            } finally {
                shadowDiscardActiveShot = prevDiscard;
            }
        }
        static int Main(string[] args) {
            try {
            var plugin=new EtgMultiplayerPlugin(); Instance=plugin; string slots=args[1];
            switch(args[0]) {
                case "stock":plugin.StockCase(slots,false);break; case "warm":plugin.StockCase(slots,true);break;
                case "replaced":plugin.ReplacedCase(slots);break; case "mixed":plugin.PolicyCase(slots);break; case "compat":plugin.CompatibilityCase(slots);break;
                case "equip":plugin.EquipCase(slots);break; case "routes":plugin.RoutesCase(slots);break;
                case "isolate":case "c384-isolate":plugin.ShadowIsolation(slots,args[0].StartsWith("c384"));break;
                case "drive":case "c384-drive":plugin.ShadowDriveCase(slots,args[0].StartsWith("c384"));break;
                case "trickgun":plugin.TrickGunCase(slots);break;
                case "modules":plugin.ModuleCase(slots);break; case "reuse":plugin.ReuseCase(slots);break; default:throw new ArgumentException("unknown case");
            }
            Console.WriteLine("{0}: checks={1} failures={2}",args[0],checks,failures); return failures==0?0:1;
            } catch (Exception error) {
                Console.WriteLine("ERROR " + args[0] + " " + error.GetType().Name + ": " + error.Message + "\n" + error.StackTrace);
                return 2;
            }
        }
    }
}
