using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

// CLR stand-ins only at the Unity/native boundaries. Packet construction, pickup catalog,
// both endpoint hooks, retry loop and ACK codec/consumer are compiled from the selected tree.
public class PickupObject { public int PickupObjectId; public GameObject gameObject=new GameObject(); public PickupObject(){gameObject.Attach(this);} public T GetComponent<T>() where T:class{return gameObject.GetComponent<T>();} }
public class CollisionData {public SpeculativeRigidbody OtherRigidbody;}
public class SpikedArmorItem : PassiveItem {public PlayerController Owner; public bool HasIgniteSynergy=true; public int RequiredSynergy; public object IgniteEffect;}
public class IounStoneOrbitalItem : PlayerOrbitalItem {public PlayerController Owner; public bool SynergyCharmsEnemiesOnDamage=true,m_synergyUpgradeActive=true;public GameActorCharmEffect CharmEffect;}
public class GrapplingHookItem : PlayerItem {public float DamageToEnemies,EnemyKnockbackForce;}
public class TrackInputDirectionalPad {public GrappleModule grappleModule;}
public class GrappleModule {public GameObject sourceGameObject; public PlayerController m_lastUser; public float DamageToEnemies,EnemyKnockbackForce;}
public class PlayerItem : PickupObject { }
public class PassiveItem : PickupObject { }
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
public class Gun : PickupObject { public ProjectileModule DefaultModule; public Volley Volley; public PlayerController CurrentOwner; }
public class GoopDefinition {public string name;}
public class ThrownGoopItem {public GoopDefinition goop;public float goopRadius;}
public class SpawnObjectPlayerItem : PlayerItem {public GameObject objectToSpawn;}
public class PlayerOrbital {public PickupObject SourceItem; public bool ExplodesOnTriggerCollision;public ExplosionData TriggerExplosionData;}
public static class Exploder {public static int Count; public static void Explode(Vector2 p,ExplosionData d,Vector2 direction){++Count;}}
public class PlayerOrbitalItem : PassiveItem {public PlayerOrbital OrbitalPrefab;}
public class WingsItem : PassiveItem { public PlayerController Owner; public object RollGoop; public float RollGoopRadius; }
public class DirectionalAttackActiveItem : PlayerItem { public bool doesBarrage = true; public ExplosionData barrageExplosionData = new ExplosionData(); public int BarrageColumns = 4; public float startDistance = 1, attackLength = 2, barrageRadius = 1, initialWidth = 1, finalWidth = 1, delayBetweenStrikes = 12; }
public class ComplexProjectileModifier : PassiveItem { public bool AddsLinearChainExplosionOnKill = true; public ExplosionData LinearChainExplosionData = new ExplosionData(); public int LCEChainNumExplosions = 1; public float LCEChainDuration = 1; }
public class RelodestoneItem : PlayerItem { public bool IsCurrentlyActive = true; public float duration, EffectRadius, GravitationalForce; }
public class BulletStatusEffectItem : PassiveItem { public bool AppliesTransmog = true; public string TransmogTargetGuid; }
public class ChaosBulletsItem : PassiveItem { public float TransmogrifyModifierWeight; public string TransmogTargetGuid; }
public class PickupObjectDatabase {
    public static PickupObjectDatabase Instance = new PickupObjectDatabase(); public static bool HasInstance { get {return true;} }
    public List<PickupObject> Objects; public static PickupObject GetById(int i) { return i >= 0 && i < Instance.Objects.Count ? Instance.Objects[i] : null; }
}
public struct Vector2 {
    public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;} public static Vector2 zero, right = new Vector2(1,0);
    public Vector2 XY(){return this;} public float sqrMagnitude {get{return x*x+y*y;}} public Vector2 normalized {get{return this*(1/(float)Math.Sqrt(sqrMagnitude));}}
    public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);} public static Vector2 operator +(Vector2 a,Vector2 b){return new Vector2(a.x+b.x,a.y+b.y);} public static Vector2 operator *(Vector2 a,float n){return new Vector2(a.x*n,a.y*n);}
}
public struct IntVector2 {public int x,y;}
public struct Vector3 {int x,y; public Vector3(float x,float y,float z){this.x=(int)x;this.y=(int)y;} public IntVector2 IntXY(){return new IntVector2{x=x,y=y};}}
public struct Quaternion {public static float Last; public static Quaternion Euler(float x,float y,float z){Last=z;return new Quaternion();} public static Vector2 operator *(Quaternion q,Vector2 v){return v;} }
public static class Mathf {public static float Clamp(float v,float a,float b){return Math.Max(a,Math.Min(b,v));} public static float Clamp01(float v){return Clamp(v,0,1);} public static float Lerp(float a,float b,float t){return a+(b-a)*t;} public static float Min(float a,float b){return Math.Min(a,b);} public static float Pow(float a,float b){return (float)Math.Pow(a,b);} }
namespace UnityEngine { public static class Random { public static float Range(float a,float b){return 0;} } }
public static class BraveMathCollege {public static float Atan2Degrees(Vector2 v){return (float)(Math.Atan2(v.y,v.x)*180/Math.PI);} public static Vector2 DegreesToVector(float angle){double d=angle*Math.PI/180;return new Vector2((float)Math.Cos(d),(float)Math.Sin(d));} }
public static class Time {public static float unscaledTime=10;}
public class ExplosionData {public int marker; public float damageToPlayer; public void CopyFrom(ExplosionData data){marker=data.marker;} }
public class GameObject {List<object> parts = new List<object>(); public void Attach(object component){parts.Add(component);} public T GetComponent<T>() where T:class{return parts.OfType<T>().FirstOrDefault();} public T[] GetComponents<T>(){return parts.OfType<T>().ToArray();} public T AddComponent<T>() where T:new(){var o=new T();parts.Add(o);return o;} }
public class Transform {public Vector2 position;}
public class KnockbackDoer {public float Force; public void ApplyKnockback(Vector2 dir,float force){Force=force;}}
public class BehaviorSpeculator {public float Duration; public void Stun(float duration){Duration=duration;}}
public class HealthHaver {public float Damage; public void ApplyDamage(float damage,Vector2 direction,string source){Damage=damage;} public AIActor aiActor; public bool IsBoss,IsDead; public Vector2 lastIncurredDamageDirection; public Transform transform=new Transform();}
public class AIActor {public KnockbackDoer knockbackDoer=new KnockbackDoer(); public BehaviorSpeculator behaviorSpeculator=new BehaviorSpeculator(); public bool IsHarmlessEnemy; public object LastEffect; public GameObject gameObject=new GameObject(); public HealthHaver healthHaver=new HealthHaver(); public bool IsTransmogrified,IsNormalEnemy=true; public static AIActor LastSpawn; public string guid,changed; public Vector2 CenterPosition=new Vector2(2,3); public IntVector2 Clearance;
    public void Transmogrify(AIActor a, GameObject p){changed=a.guid;} public static AIActor Spawn(AIActor a, IntVector2 c,RoomHandler r,bool active){return LastSpawn=a;} public void ApplyEffect(object e){LastEffect=e;} }
public class GameActorCharmEffect { }
public class RoomHandler {public IntVector2 GetBestRewardLocation(IntVector2 c,Vector2 p){return c;}}
public class DungeonData {public bool CheckInBoundsAndValid(int x,int y){return true;} public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 c){return new RoomHandler();}}
public class Dungeon {public DungeonData data=new DungeonData();}
public class GameManager {public enum LevelOverrideState{NONE,END_TIMES} public LevelOverrideState CurrentLevelOverrideState;public static bool HasInstance=true; public static GameManager Instance=new GameManager(); public PlayerController PrimaryPlayer=new PlayerController(); public Dungeon Dungeon=new Dungeon();}
public class PlayerController {public List<PassiveItem> passiveItems=new List<PassiveItem>(); public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody(); public Vector2 CenterPosition=new Vector2(2,3),unadjustedAimPoint=new Vector2(2,2); public float FacingDirection=-90; public bool HasActiveBonusSynergy(int s){return true;}}
public class SpeculativeRigidbody {public Vector2 UnitCenter=new Vector2(2,3); public AIActor aiActor; public T GetComponent<T>() where T:class{return aiActor as T;}}
public class Projectile {public Gun PossibleSourceGun; public object Owner; public AppliesGoopDoerModifier Mod; public T GetComponent<T>() where T:class{return Mod as T;}}
public class ProjectileModule {public List<Projectile> projectiles=new List<Projectile>();}
public class Volley {public List<ProjectileModule> projectiles=new List<ProjectileModule>();}
public class AppliesGoopDoerModifier {public bool IsSynergyContingent; public int SynergyToCheck; public object goopDefinitionToUse; public float goopRadius;}
public class GoopDoer {public enum UpdateTiming{TriggerOnly} public UpdateTiming updateTiming; public bool updateOnPreDeath,isTimed; public object goopDefinition; public float defaultGoopRadius;}
public class DeadlyDeadlyGoopManager {public static object Goop; public static float Radius; public static DeadlyDeadlyGoopManager GetGoopManagerForGoopType(object g){Goop=g;return new DeadlyDeadlyGoopManager();} public void AddGoopCircle(Vector2 p,float r){Radius=r;} public void TimedAddGoopCircle(Vector2 p,float r,float t){Radius=r;} }
public static class Resources {public static object[] Loaded; public static int Scans; public static T[] FindObjectsOfTypeAll<T>(){++Scans;return Loaded.OfType<T>().ToArray();}}
public static class ResourceCache {public static object Acquire(string s){return new GameObject();}}
public class EnemyDatabase {public class Entry{public AIActor actor;public T GetPrefab<T>() where T:class{return actor as T;}} public List<Entry> Entries=new List<Entry>(); public static EnemyDatabase Instance=new EnemyDatabase(); public static AIActor GetOrLoadByGuid(string id){return new AIActor{guid=id};}}

namespace EtgMultiplayer {
partial class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance; const uint Magic=0x5A11EE22; const byte ProtocolRevision=255,BigShotgunEnvironmentKind=200;
    bool IsClient,hosting,sessionStarted=true,TransportReady=true,HasManualPeer=true; byte mySlot=2; int hostFloorCounter=3,myFloor=3,applyingEffectAttributionSlot;
    class Peer { public bool hasPos=true; public int floor=3; public Vector2 netPos=new Vector2(2,3); }
    struct PeerHandle {public bool IsValid;}
    sealed class PendingEnvironmentRequest { public uint txn; public PeerHandle source; public float receivedAt; public byte trapAck; }
    class EnemyState {public int floor=3; public AIActor actor;}
    PeerHandle manualPeer=new PeerHandle{IsValid=true}; Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>(); Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
    CompatPickupWireMap pickupWireMap; List<PickupObject> db; byte[] last; static FieldInfo DirectionalIsDoingBarrageField; static FieldInfo OrbitalSynergyUpgradeActiveField=typeof(IounStoneOrbitalItem).GetField("m_synergyUpgradeActive"), GrappleModuleLastUserField=typeof(GrappleModule).GetField("m_lastUser"); static bool IsFinite(float f){return !float.IsNaN(f)&&!float.IsInfinity(f);} bool IsCoopDown(int slot){return false;}
    static GameActorCharmEffect ResolveMonsterBallCharmEffect(object sample){return null;} void SendWorldPacket(byte[] p,PeerHandle source){last=p;}
    void DispatchEnvironmentRequest(byte[] p,int id,uint txn){SendWorldPacket(p,manualPeer);RegisterEnvironmentRequest(p,id,txn,Time.unscaledTime);} void TickEnvironmentSends(byte kind){} void ProfileRetry(){} void CompleteBigShotgun(uint t,byte s){} bool IsNpcPersonalVariantPacket(byte[] p){return false;} void CompleteNpcPersonalVariant(uint t,byte s){} void EnvironmentLogThrottled(string a,string b){}
    void SettleChestKey(uint txn,byte status){} void CancelUnsentChestKeys(float now){}
    int nextEnemy; bool TryFindEnemy(HealthHaver h,out int id,out EnemyState e){id=nextEnemy;e=new EnemyState{actor=h.aiActor};return true;}
    int pulls; object HostRelodestonePullRoutine(int slot,int token,float duration,float radius,float force){++pulls;return null;}
    int barrageMarker,katanaId; float interval,angle; object HostDirectionalBarrageRoutine(List<Vector2> pts,ExplosionData d,float step){barrageMarker=d.marker;interval=step;return null;}
    object HostKatanaChainExplosionRoutine(int floor,int slot,Vector2 p,Vector2 dir,ComplexProjectileModifier mod){katanaId=mod.PickupObjectId;angle=BraveMathCollege.Atan2Degrees(dir);return null;} void StartCoroutine(object c){}
    static int failures,checks; static void Check(string name,bool ok){++checks;if(!ok){++failures;Console.WriteLine("FAIL "+name);}}
    static int Id(byte[] p){return p==null?-99:BitConverter.ToInt32(p,8);} static int Src(byte[] p){return p==null?-99:BitConverter.ToInt32(p,32);}
    static readonly string[] names={"wing","gun","beam","barrage","katana","no-effect"}; int home;
    int Slot(int i){return IsClient?home+i:home+names.Length-1-i;}
    static AppliesGoopDoerModifier Mod(object def,float radius){return new AppliesGoopDoerModifier{goopDefinitionToUse=def,goopRadius=radius};}
    static Gun GoopGun(object def,float r){var gun=new Gun{DefaultModule=new ProjectileModule()};gun.DefaultModule.projectiles.Add(new Projectile{Mod=Mod(def,r)});return gun;}
    static EtgMultiplayerPlugin Endpoint(bool client,int baseSlot) {
        var e=new EtgMultiplayerPlugin{IsClient=client,hosting=!client,home=baseSlot};e.remotePlayers.Add(2,new Peer());
        e.db=Enumerable.Repeat<PickupObject>(null,61000).ToList();e.db[0]=GoopGun("stock0",1);
        var catalog=new CompatPickupCatalog(); for(int i=1000;i<4700;++i){e.db[i]=new PassiveItem{PickupObjectId=i};catalog.Register("a:filler"+i,i);}
        PickupObject[] items={ new WingsItem{RollGoop="wing",RollGoopRadius=8,Owner=GameManager.Instance.PrimaryPlayer}, GoopGun("named",2),new BulletStatusEffectItem{TransmogTargetGuid="beam"},new DirectionalAttackActiveItem(),new ComplexProjectileModifier(),new Gun()};
        for(int i=0;i<items.Length;++i){var p=items[i];p.PickupObjectId=e.Slot(i);e.db[p.PickupObjectId]=p;catalog.Register("z:"+names[i],p.PickupObjectId);}
        ((DirectionalAttackActiveItem)items[3]).barrageExplosionData.marker=37;
        // Swap two prefabs of the SAME class for each effect. A cast is not sufficient to pass.
        for (int i=0;i<8;i++) {
            int slot=58000+(client?i:(i^1)); int variant=i%2;
            PickupObject p;
            if (i<2) p=new SpikedArmorItem{Owner=GameManager.Instance.PrimaryPlayer,IgniteEffect=new object()};
            else if(i<4) p=new IounStoneOrbitalItem{Owner=GameManager.Instance.PrimaryPlayer,CharmEffect=new GameActorCharmEffect()};
            else if(i<6) p=new GrapplingHookItem{DamageToEnemies=11+variant,EnemyKnockbackForce=22+variant};
            else { p=new Gun(); p.gameObject.AddComponent<TrackInputDirectionalPad>().grappleModule=new GrappleModule{DamageToEnemies=31+variant,EnemyKnockbackForce=42+variant}; }
            p.PickupObjectId=slot;e.db[slot]=p;catalog.Register("zz:hit"+i,slot);
        }
        e.db[55555]=new Gun{PickupObjectId=55555};e.pickupWireMap=CompatPickupWireMap.Build(e.db,catalog);return e;
    }
    void Use(){Instance=this;PickupObjectDatabase.Instance.Objects=db;last=null;}
    // Invoke the actual Harmony prefix selected for this action. The 383 signature has no packet argument.
    bool Apply(string prefix,byte[] bytes,int slot) {
        Use();if(bytes==null)return false;MethodInfo m=typeof(EtgMultiplayerPlugin).GetMethod(prefix,BindingFlags.Static|BindingFlags.NonPublic);
        var args=new List<object>{this,Id(bytes),slot,BitConverter.ToUInt32(bytes,12),manualPeer,new Vector2(BitConverter.ToSingle(bytes,16),BitConverter.ToSingle(bytes,20)),bytes[26]};if(m.GetParameters().Length==8)args.Add(bytes);
        return !(bool)m.Invoke(null,args.ToArray());
    }
    byte[] SendGoop(Gun gun,AIActor a,int enemy){Use();nextEnemy=enemy;ClientAppliesGoopDoerPostfix(Mod("observed",1),new Projectile{Owner=GameManager.Instance.PrimaryPlayer,PossibleSourceGun=gun},new SpeculativeRigidbody{aiActor=a});return last;}
    byte[] SendBeam(BulletStatusEffectItem item,AIActor a,int enemy){Use();nextEnemy=enemy;int prior;ClientBulletStatusBeamTickPrefix(item,out prior);ClientBeamTransmogrifyPrefix(a);ClientBeamTransmogScopeFinalizer(prior);return last;}
    static void Goop(EtgMultiplayerPlugin host, byte[] p,string name,object effect,float radius,bool scans) {
        DeadlyDeadlyGoopManager.Goop=null;DeadlyDeadlyGoopManager.Radius=0;Resources.Scans=0;host.Apply("ApplyAppliesGoopDoerTrapPrefix",p,2);
        Check(name,Equals(DeadlyDeadlyGoopManager.Goop,effect)&&DeadlyDeadlyGoopManager.Radius==radius&&(Resources.Scans!=0)==scans);
    }
    static void EnemyPickupHits(EtgMultiplayerPlugin c, EtgMultiplayerPlugin h) {
        var player=GameManager.Instance.PrimaryPlayer;
        var target=new AIActor(); target.healthHaver.aiActor=target;
        var hit=new CollisionData{OtherRigidbody=new SpeculativeRigidbody{aiActor=target}};
        const int enemy=0x34567; c.nextEnemy=enemy; h.enemyStates[enemy]=new EnemyState{actor=target};
        string[] prefix={"ApplySpikedArmorIgniteTrapPrefix","ApplyPinkGuonCharmTrapPrefix","ApplyGrappleHitEnemyTrapPrefix"};
        byte[][] samples=new byte[3][];
        for(int i=0;i<8;i++) {
            c.Use(); PickupObject item=c.db[58000+i], expected=h.db[58000+(i^1)]; int action=i<2?0:i<4?1:2;
            if(action==0) ClientSpikedArmorCollisionPostfix((SpikedArmorItem)item,hit);
            else if(action==1) ClientPinkGuonHitPostfix((IounStoneOrbitalItem)item,new Projectile{Owner=target},player);
            else ClientGrappleImpactedRigidbodyPostfix(new GrappleModule{m_lastUser=player,sourceGameObject=item.gameObject},hit);
            byte[] p=c.last; samples[action]=p;
            Check("enemy + stable source, swapped pair "+i, Id(p)==enemy && Src(p)==c.pickupWireMap.ToWirePickupId(item.PickupObjectId) && h.pickupWireMap.FromWirePickupId(Src(p))==expected.PickupObjectId);
            target.LastEffect=null;target.healthHaver.Damage=target.knockbackDoer.Force=target.behaviorSpeculator.Duration=0;
            h.Apply(prefix[action],p,2);
            if(action==0) Check("E8 exact fire "+i, target.LastEffect==((SpikedArmorItem)expected).IgniteEffect);
            else if(action==1) Check("E7 exact charm "+i, target.LastEffect==((IounStoneOrbitalItem)expected).CharmEffect);
            else Check("DE exact damage/knockback/stun "+i, target.healthHaver.Damage==(i<6?11:31)+i%2 && target.knockbackDoer.Force==(i<6?22:42)+i%2 && target.behaviorSpeculator.Duration==3);
        }
        for(int i=0;i<3;i++) {
            foreach(int bad in new[]{65534,c.pickupWireMap.ToWirePickupId(c.Slot(0))}) {
                var p=(byte[])samples[i].Clone(); Array.Copy(BitConverter.GetBytes(bad),0,p,32,4);
                target.LastEffect=null;target.healthHaver.Damage=target.knockbackDoer.Force=target.behaviorSpeculator.Duration=0;
                h.Apply(prefix[i],p,2);
                Check("unknown/wrong source never substitutes "+i+"/"+bad,target.LastEffect==null && target.healthHaver.Damage==0 && target.knockbackDoer.Force==0 && target.behaviorSpeculator.Duration==0);
            }
            target.LastEffect=null;target.healthHaver.Damage=0; h.Apply(prefix[i],samples[i],4);
            Check("unassigned slot cannot apply "+i,target.LastEffect==null && target.healthHaver.Damage==0 && h.last[6]==EnvironmentAckUnknown);
        }
        c.Use(); ClientSpikedArmorCollisionPostfix(new SpikedArmorItem{Owner=player,PickupObjectId=55555},hit); Check("E8 unnamed not sent",c.last==null);
        c.Use(); ClientPinkGuonHitPostfix(new IounStoneOrbitalItem{Owner=player,PickupObjectId=55555},new Projectile{Owner=target},player); Check("E7 unnamed not sent",c.last==null);
        c.Use(); ClientGrappleImpactedRigidbodyPostfix(new GrappleModule{m_lastUser=player,sourceGameObject=c.db[55555].gameObject},hit); Check("DE unnamed is not absent",c.last==null);
        c.Use(); ClientGrappleImpactedRigidbodyPostfix(new GrappleModule{m_lastUser=player,sourceGameObject=new GameObject()},hit); Check("DE unidentified object is not absent",c.last==null);
        c.Use(); ClientGrappleImpactedRigidbodyPostfix(new GrappleModule{m_lastUser=player},hit);var noSource=c.last;
        target.healthHaver.Damage=target.knockbackDoer.Force=target.behaviorSpeculator.Duration=0; h.Apply(prefix[2],noSource,2);
        Check("DE genuinely absent uses old no-prefab constants",Id(noSource)==enemy && Src(noSource)==-1 && target.healthHaver.Damage==10 && target.knockbackDoer.Force==10 && target.behaviorSpeculator.Duration==3);
    }
    static int Main(){
        var c=Endpoint(true,60000);var h=Endpoint(false,60000);var player=GameManager.Instance.PrimaryPlayer;var pos=player.CenterPosition;
        var a=new AIActor();a.healthHaver.aiActor=a; const int enemy=0x1F020;
        c.Use();int wing=c.Slot(0),wire=c.pickupWireMap.ToWirePickupId(wing);Check("real different catalogs and high wire",wire>4095&&h.pickupWireMap.FromWirePickupId(wire)==h.Slot(0)&&wing!=h.Slot(0));
        c.environmentRequestCounter=0xF1000010;ClientWingsDoGoopPostfix((WingsItem)c.db[wing]);var wings=c.last;
        Check("wings header/width/position/uint txn",Id(wings)==wire&&wings.Length==40&&wings[5]==2&&wings[24]==EnvironmentTrapRequest&&wings[25]==EnvironmentTrap&&wings[26]==0xE3&&BitConverter.ToSingle(wings,16)==2&&BitConverter.ToSingle(wings,20)==3&&BitConverter.ToUInt32(wings,12)==0xF1000011);
        DeadlyDeadlyGoopManager.Goop=null;h.Apply("ApplyWingsRollGoopTrapPrefix",wings,4);Check("unassigned slot does not acquire legitimate wings",DeadlyDeadlyGoopManager.Goop==null&&h.last!=null&&h.last[6]==EnvironmentAckUnknown);
        h.Apply("ApplyWingsRollGoopTrapPrefix",wings,2);Check("wings host uses correct goop/radius",Equals(DeadlyDeadlyGoopManager.Goop,"wing")&&DeadlyDeadlyGoopManager.Radius==8);
        var ack=h.last;c.Use();Time.unscaledTime+=0.5f;c.TickEnvironmentRequests();Check("retry same prepared datagram",ReferenceEquals(wings,c.last));
        Check("ACK carries original wire id and txn",ack!=null&&BitConverter.ToInt32(ack,12)==wire&&BitConverter.ToUInt32(ack,8)==0xF1000011);if(ack!=null)c.HandleEnvironmentAck(ack);Check("ACK retires txn",!c.pendingEnvironmentRequests.ContainsKey(0xF1000011));
        byte[] direct={0xEB,0xEA,0xE9,0xE6,0xE5,0xE4,0xE3,0xE1,0xE0,0xDF,0xDD,0xDC,0xDA,0xD8,0xD5,0xD4,0xD3,0xCF,0xCE};
        foreach(byte op in direct){c.Use();c.SendCustomEnvironmentTrapRequest(wing,pos,op);Check("direct @8 "+op.ToString("X2"),Id(c.last)==wire);}
        c.Use();c.SendCustomEnvironmentTrapRequest(55555,pos,0xE3);Check("unnamed direct not sent",c.last==null);
        foreach(byte op in new byte[]{0xDE,0xD7,0xD2,0xC4,0xC2,0xDB,0xBC}){c.Use();c.SendCustomEnvironmentTrapRequest(wing,pos,op);Check("not a pickup "+op.ToString("X2"),Id(c.last)==wing&&Src(c.last)==0);}
        c.Use();c.SendCustomEnvironmentTrapRequest(0x72FFFFFE,pos,0xD7);Check("nonitem projectile uint not narrowed",Id(c.last)==0x72FFFFFE);
        c.Use();ClientRelodestoneStopPrefix(new RelodestoneItem{PickupObjectId=55555},player);var stop=c.last;h.Apply("ApplyRelodestoneStopTrapPrefix",stop,2);Check("D9 slot token stop needs no directory",Id(stop)==1&&h.hostRelodestoneTokens.ContainsKey(2)&&h.hostRelodestoneTokens[2]==1);
        EnemyDatabase.Instance.Entries=Enumerable.Repeat<EnemyDatabase.Entry>(null,wing+1).ToList();EnemyDatabase.Instance.Entries[wing]=new EnemyDatabase.Entry{actor=new AIActor{guid="monster-ball"}};c.Use();c.SendCustomEnvironmentTrapRequest(wing,pos,0xBC);h.Apply("ApplyMonsterBallReleaseTrapPrefix",c.last,2);Check("BC enemy entry not local pickup",AIActor.LastSpawn!=null&&AIActor.LastSpawn.guid=="monster-ball");
        c.Use();ClientDirectionalBarragePrefix((DirectionalAttackActiveItem)c.db[c.Slot(3)],player);var barrage=c.last;int id,cols;float degrees;Check("D6 full wire and angle/columns",barrage!=null&&MasteryHiddenFloorRules.TryUnpackDirectionalBarrageParams(Id(barrage),out id,out degrees,out cols)&&id==c.pickupWireMap.ToWirePickupId(c.Slot(3))&&degrees==270&&cols==4);h.Apply("ApplyDirectionalBarrageTrapPrefix",barrage,2);Check("D6 uses declared host explosion",h.barrageMarker==37&&h.interval==3&&Quaternion.Last==270);
        c.Use();player.passiveItems.Clear();player.passiveItems.Add((PassiveItem)c.db[c.Slot(4)]);c.TryTriggerClientKatanaChainExplosion(player,null);var katana=c.last;Check("BF full wire and angle",katana!=null&&MasteryHiddenFloorRules.TryUnpackPickupIdAndAngleDeg(Id(katana),out id,out degrees)&&id==c.pickupWireMap.ToWirePickupId(c.Slot(4))&&degrees==270);h.Apply("ApplyKatanaChainExplosionTrapPrefix",katana,2);Check("BF uses host modifier and aim",h.katanaId==h.Slot(4)&&Math.Abs(h.angle+90)<0.01f);
        Check("D6/BF top wire",MasteryHiddenFloorRules.TryUnpackDirectionalBarrageParams(MasteryHiddenFloorRules.PackDirectionalBarrageParams(65534,-1,7),out id,out degrees,out cols)&&id==65534&&degrees==359&&cols==7&&MasteryHiddenFloorRules.TryUnpackPickupIdAndAngleDeg(MasteryHiddenFloorRules.PackPickupIdAndAngleDeg(65534,-2),out id,out degrees)&&id==65534&&degrees==358);
        Check("D6/BF reject invalid wire/parameters",MasteryHiddenFloorRules.PackDirectionalBarrageParams(65535,90,4)==0&&!MasteryHiddenFloorRules.TryUnpackDirectionalBarrageParams((1<<25)|(360<<16)|wire,out id,out degrees,out cols)&&MasteryHiddenFloorRules.PackPickupIdAndAngleDeg(-1,60)==0&&!MasteryHiddenFloorRules.TryUnpackPickupIdAndAngleDeg((360<<16)|wire,out id,out degrees));
        Resources.Loaded=new object[]{Mod("fallback",4)};
        var named=c.SendGoop((Gun)c.db[c.Slot(1)],a,enemy);Check("C5 wire/enemy separated",Id(named)==enemy&&Src(named)==c.pickupWireMap.ToWirePickupId(c.Slot(1)));Goop(h,named,"C5 named gun","named",2,false);
        Goop(h,c.SendGoop((Gun)c.db[0],a,enemy-1),"C5 stock gun zero is not no source","stock0",1,false);
        var missing=c.SendGoop((Gun)c.db[55555],a,enemy-2);Check("C5 unnamed source suppressed",missing==null);Goop(h,c.SendGoop((Gun)c.db[c.Slot(1)],a,enemy-2),"C5 unnamed does not consume later known source","named",2,false);
        Goop(h,c.SendGoop((Gun)c.db[c.Slot(5)],a,enemy-3),"C5 known gun missing modifier never substitutes",null,0,false);
        var inferred=c.SendGoop(null,a,enemy-4);Check("C5 genuine absence sentinel",Id(inferred)==enemy-4&&Src(inferred)==-1);Resources.Loaded=new object[]{Mod("same",3),new AppliesGoopDoerModifier{goopDefinitionToUse="synergy",goopRadius=9,IsSynergyContingent=true},Mod("same",3)};Goop(h,inferred,"C5 unique usable anonymous effect","same",3,true);
        Resources.Loaded=new object[]{Mod("a",4),Mod("b",4)};Goop(h,inferred,"C5 ambiguous no gun types",null,0,true);Resources.Loaded=new object[]{Mod("a",4),Mod("a",5)};Goop(h,inferred,"C5 ambiguous no gun radii",null,0,true);
        Resources.Loaded=new object[]{Mod("fallback",4)};foreach(int bad in new int[]{65534,-2,c.pickupWireMap.ToWirePickupId(wing)}) {var p=(byte[])named.Clone();Array.Copy(BitConverter.GetBytes(bad),0,p,32,4);Goop(h,p,"C5 unresolved/not gun "+bad,null,0,false);}
        h.enemyStates[enemy]=new EnemyState{actor=a};var beam=c.SendBeam((BulletStatusEffectItem)c.db[c.Slot(2)],a,enemy);Check("C1 wire/enemy separated",Id(beam)==enemy&&Src(beam)==c.pickupWireMap.ToWirePickupId(c.Slot(2)));h.Apply("ApplyClientBeamTransmogTrapPrefix",beam,2);Check("C1 host uses item target",a.changed=="beam");
        foreach(int bad in new int[]{-1,65534,0}){a.changed=null;var p=(byte[])beam.Clone();Array.Copy(BitConverter.GetBytes(bad),0,p,32,4);h.Apply("ApplyClientBeamTransmogTrapPrefix",p,2);Check("C1 invalid/non-item source "+bad,a.changed==null);}
        a.healthHaver.IsBoss=true;Check("C1 boss still not allowed",c.SendBeam((BulletStatusEffectItem)c.db[c.Slot(2)],a,enemy-5)==null);a.healthHaver.IsBoss=false;
        Check("C5 old enemy id range unchanged",c.SendGoop(null,a,0x20000)==null);
        c.Use();
        Resources.Loaded=new object[]{new RelodestoneItem(),new PlayerOrbital{ExplodesOnTriggerCollision=true,TriggerExplosionData=new ExplosionData()}};
        foreach(int bad in new[]{65534,wire}) {
            var forged=(byte[])wings.Clone(); Array.Copy(BitConverter.GetBytes(bad),0,forged,8,4);
            forged[26]=0xDA; h.Apply("ApplyRelodestoneStartTrapPrefix",forged,2); Check("DA wrong/unknown source never starts default pull "+bad,h.pulls==0);
            forged[26]=0xD3; h.Apply("ApplyPlayerOrbitalExplosionTrapPrefix",forged,2); Check("D3 wrong/unknown source never borrows loaded explosion "+bad,Exploder.Count==0);
        }
        c.Use(); // The previous forged requests selected the host database.
        var opaque = new GoopDefinition {name="water"}; var exact = new GoopDefinition {name="water"};
        var shared = new GoopDefinition {name="oil"}; var definitions = new[]{opaque,exact,shared,shared};
        for (int i=0;i<definitions.Length;i++) {
            var spawn=new SpawnObjectPlayerItem{PickupObjectId=55000+i,objectToSpawn=new GameObject()};
            var goop=spawn.objectToSpawn.AddComponent<ThrownGoopItem>(); goop.goop=definitions[i]; goop.goopRadius=1+i; c.db[55000+i]=spawn;
        }
        Check("E6 same-name distinct definitions do not alias",ResolveThrownGoopPickupId(new ThrownGoopItem{goop=exact})==55001);
        Check("E6 unknown same name is not a source",ResolveThrownGoopPickupId(new ThrownGoopItem{goop=new GoopDefinition{name="water"}})<=0);
        Check("E6 ambiguous shared definition not guessed",ResolveThrownGoopPickupId(new ThrownGoopItem{goop=shared})<=0);
        player.passiveItems.Clear(); var orbital=new PlayerOrbital{ExplodesOnTriggerCollision=true};
        var one=new PlayerOrbitalItem{PickupObjectId=850,OrbitalPrefab=orbital}; player.passiveItems.Add(one);
        Check("D3 unique owner source",ResolveOrbitalTriggerExplosionItemId(orbital,player)==850);
        orbital.SourceItem=new PassiveItem{PickupObjectId=-1}; Check("D3 invalid explicit source not guessed",ResolveOrbitalTriggerExplosionItemId(orbital,player)<=0);
        player.passiveItems.Add(new PlayerOrbitalItem{PickupObjectId=851,OrbitalPrefab=orbital}); orbital.SourceItem=null;
        Check("D3 ambiguous owner source not guessed",ResolveOrbitalTriggerExplosionItemId(orbital,player)<=0);
        orbital.SourceItem=one; Check("D3 explicit source wins",ResolveOrbitalTriggerExplosionItemId(orbital,player)==850);
        EnemyPickupHits(c,h);
        Console.WriteLine("checks="+checks+" failures="+failures);return failures==0?0:1;
    }
}}
