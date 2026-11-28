using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;

// Native boundaries. A clone has a distinct identity and retains its actual prefab reference
// even after the product renames it EtgmReplicaTable. Each endpoint owns its DB, scene and room.
public class PickupObject { public int PickupObjectId; public string name; }
class PlayerItem : PickupObject { }
class PassiveItem : PickupObject { }
class Gun : PickupObject { }
class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
class FoldingTableItem : PlayerItem { public FlippableCover TableToSpawn; }
class PickupObjectDatabase {
    public static PickupObjectDatabase Instance; public static bool HasInstance { get { return Instance != null; } }
    public List<PickupObject> Objects = new List<PickupObject>(new PickupObject[900]);
    public static PickupObject GetById(int id) { return Instance.Objects[id]; }
}
struct Vector2 {
    public float x,y; public Vector2(float x,float y) { this.x=x;this.y=y; }
    public float sqrMagnitude { get { return x*x+y*y; } }
    public static Vector2 operator -(Vector2 a,Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
    public IntVector2 ToIntVector2(VectorConversions mode) { return new IntVector2 {x=(int)Math.Floor(x),y=(int)Math.Floor(y)}; }
    public RoomHandler GetAbsoluteRoom() { return GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(ToIntVector2(VectorConversions.Floor)); }
}
enum VectorConversions { Floor }
struct IntVector2 { public int x,y; public static IntVector2 Zero; }
struct Quaternion { public static Quaternion identity; }
class Transform { public Vector2 position; }
static class Mathf {
    public static int RoundToInt(float f) { return (int)Math.Round(f); }
    public static float Sqrt(float f) { return (float)Math.Sqrt(f); }
}
static class Time { public static float unscaledTime; }
class Component { public GameObject gameObject; public Transform transform {get{return gameObject.transform;}} }
class GameObject {
    public string name; public readonly Transform transform=new Transform(); public readonly FlippableCover table;
    public GameObject prefab; public SpeculativeRigidbody body=new SpeculativeRigidbody();
    public GameObject(string name) {this.name=name;table=new FlippableCover {gameObject=this};}
    public T GetComponent<T>() where T:class {return table as T;}
    public T GetComponentInChildren<T>() where T:class {return body as T;}
}
class FlippableCover : Component {
    static int counter; readonly int instance=++counter; public int GetInstanceID(){return instance;}
    public object sprite=new object(),spriteAnimator=new object(); public string name {get{return gameObject.name;}}
    public RoomHandler room; public void ConfigureOnPlacement(RoomHandler room) { this.room=room; }
}
namespace UnityEngine { static class Object {
    public static List<GameObject> scene;
    public static GameObject Instantiate(GameObject source, Vector2 p, Quaternion rotation) {
        var go=new GameObject(source.name+"(Clone)"){prefab=source}; go.transform.position=p; scene.Add(go); return go;
    }
    public static void Destroy(GameObject go){scene.Remove(go);}
    public static T[] FindObjectsOfType<T>() where T:class {return scene.Select(go=>go.table).OfType<T>().ToArray();}
    public static T FindObjectOfType<T>() where T:class {return null;}
} }
class SpeculativeRigidbody { public int starts; public void Initialize(){starts++;} }
class PhysicsEngine { public static PhysicsEngine Instance=new PhysicsEngine(); public void RegisterOverlappingGhostCollisionExceptions(SpeculativeRigidbody b){} }
class RoomArea { public string PrototypeRoomName="fixture-room"; public IntVector2 basePosition=new IntVector2{x=4,y=8}; }
class RoomHandler { public RoomArea area=new RoomArea(); public List<FlippableCover> covers=new List<FlippableCover>(); public void RegisterInteractable(FlippableCover c){covers.Add(c);} }
class DungeonData {
    public RoomHandler room=new RoomHandler(); public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 p){return p.x>=4 && p.y>=8?room:null;}
}
class Dungeon { public DungeonData data=new DungeonData(); }
class GameManager { public static bool HasInstance=true; public static GameManager Instance; public Dungeon Dungeon=new Dungeon(); }
class PlayerController { }
class Chest { }
class ShrineChestResult { public byte prefab,lootKind,chestType,identifier;public ushort flags; public float x,y,z; }
static class AccessTools { public static MethodInfo Method(Type t,string n){return t.GetMethod(n);} }

// Other 0x7D kinds must not be invoked by a table packet.
class RatTrapdoorWire { public const int Header=52, EnvironmentKind=19, State=1; public static object Read(byte[] p){throw new NotSupportedException();} }
class RatMazeWire { public const byte EnvironmentKind=20; }
class RatBossRoomWire { public const byte EnvironmentKind=21; }
class NpcBlocknerWire { public const byte EnvironmentKind=17; }
class DemonFaceWaterWire { public const byte EnvironmentKind=15; public static object Read(byte[] p){throw new NotSupportedException();} }
class CrestDoorWire { public const byte EnvironmentKind=11; }
class KickableWire { public const byte EnvironmentKind=10; }
class FireplaceWire { public const byte EnvironmentKind=9; }
class PressureDoorWire { public const byte EnvironmentKind=8; }
class TorchWire { public const byte EnvironmentKind=14; public static object Read(byte[] p){throw new NotSupportedException();} }

namespace EtgMultiplayer { partial class EtgMultiplayerPlugin {
    const uint Magic=0x4d475445; const byte ProtocolRevision=255, BossRewardChestPacketSize=50, MaxPeers=3,
        EnvironmentChestCarried=7,EnvironmentTruthChestUnsealed=8,EnvironmentChestFuseExploded=11,
        EnvironmentDragunBridge=7,EnvironmentSellPit=16,EnvironmentCursePot=13;
    static EtgMultiplayerPlugin Instance; bool IsClient,ready=true,sessionStarted=true;
    byte mySlot=2; uint sessionEpoch=1; int myFloor=1; CompatPickupWireMap pickupWireMap;
    Stopwatch profileClock=Stopwatch.StartNew(); List<byte[]> sent=new List<byte[]>();
    void BroadcastWorldPacket(byte[] p){sent.Add(p);} bool EnvironmentSceneReady(){return ready;}
    bool ClientRecoveryEnvironmentHeld(){return false;} void LogBoth(string s){} void PerfDeferredWork(double ms,string s){}
    double ProfileSeconds(long ticks){return 0;} static bool IsFinite(float f){return !float.IsInfinity(f)&&!float.IsNaN(f);}
    static void OnTeleportedObstacleReinitialized(SpeculativeRigidbody b){}
    static int EnvironmentId(byte kind,Component c){return TableId((FlippableCover)c);}
    void ClearPendingEnvironmentRequestsForObject(int id,byte s=0){} bool IsColumnTerminalStatus(byte k,byte s){return false;}
    bool IsChestFuseStatus(byte s){return false;}
    void SendSellPitSnapshot(EnvironmentState s,byte[] p){throw new NotSupportedException();}
    void HandleRatTrapdoorState(object o){throw new NotSupportedException();} void HandleRatMazeState(byte[] p){throw new NotSupportedException();}
    void HandleRatBossRoomPacket(byte[] p){throw new NotSupportedException();} void HandleNpcBlocknerState(byte[] p){throw new NotSupportedException();}
    void HandleSellPitState(byte[] p){throw new NotSupportedException();} void HandleCursePotState(byte[] p){throw new NotSupportedException();}
    void HandleDemonFaceWaterState(object o){throw new NotSupportedException();} void HandleCrestDoorState(byte[] p){throw new NotSupportedException();}
    void HandleKickableState(byte[] p){throw new NotSupportedException();} void HandleFireplaceState(byte[] p){throw new NotSupportedException();}
    void HandlePressureDoorState(byte[] p){throw new NotSupportedException();} void HandleTorchState(object o){throw new NotSupportedException();}
    void TryReplayDragunBridge(EnvironmentState s){throw new NotSupportedException();}
    bool TryReplayBossRewardChestBirth(int id){throw new NotSupportedException();} bool TryReplayChestOpen(int id,Vector2 p){throw new NotSupportedException();}
    bool TryReplayChestCarrySource(int id,Vector2 p){throw new NotSupportedException();} bool TryReplayChestFuse(int id,Vector2 p,byte s){throw new NotSupportedException();}
    bool TryReplayMajorHitPoints(int id,Vector2 p,float hp){throw new NotSupportedException();} bool TryReplayEnvironmentState(byte[] p){throw new NotSupportedException();}

    readonly List<GameObject> scene=new List<GameObject>(); readonly GameManager gm=new GameManager(); readonly PickupObjectDatabase db=new PickupObjectDatabase();
    static FoldingTableItem Item(int id,string name){return new FoldingTableItem{PickupObjectId=id,name=name,TableToSpawn=new GameObject(name+"-table").table};}
    static EtgMultiplayerPlugin End(bool client){
        var e=new EtgMultiplayerPlugin{IsClient=client}; var catalog=new CompatPickupCatalog();
        foreach(string name in new[]{"oak","iron"}){
            int id=(name=="oak")==client?11:34; e.db.Objects[id]=Item(id,name); catalog.Register("fixture:"+name,id);
        }
        e.db.Objects[0]=new Gun{PickupObjectId=0}; e.db.Objects[644]=Item(644,"stock"); e.db.Objects[899]=Item(899,"unnamed");
        e.db.Objects[224]=new PlayerItem{PickupObjectId=224}; e.pickupWireMap=CompatPickupWireMap.Build(e.db.Objects,catalog);return e;
    }
    void Use(){Instance=this;GameManager.Instance=gm;PickupObjectDatabase.Instance=db;UnityEngine.Object.scene=scene;ResetEnvironmentScanBudget();}
    GameObject Prefab(int id){return ((FoldingTableItem)db.Objects[id]).TableToSpawn.gameObject;}
    static readonly Vector2 cell=new Vector2(12,17); const uint ordinal=0xE1000031;
    static int checks,failures;
    static void Check(string name,bool yes){checks++;if(!yes){failures++;Console.WriteLine("FAIL "+name);}}
    static int Int(byte[] p,int i){return BitConverter.ToInt32(p,i);}
    static byte[] With(byte[] p,int at,int value){var copy=(byte[])p.Clone();BitConverter.GetBytes(value).CopyTo(copy,at);return copy;}
    static string What(GameObject go){return go==null?"none":go.prefab.name;}
    static void Run(int slot,bool deferred){
        var h=End(false);var c=End(true);c.Use(); var request=c.BuildActiveItemRequest(new PendingActiveItemRequest{itemId=slot,profile=9,ordinal=ordinal,point=cell});
        int wire=Int(request,8); h.Use();var item=(FoldingTableItem)h.ReadActiveItem(wire);
        Check("sender mapped stock/hole, txn and point",request.Length==28&&request[5]==2&&request[24]==9&&BitConverter.ToUInt32(request,12)==ordinal
            &&BitConverter.ToSingle(request,16)==12&&BitConverter.ToSingle(request,20)==17&&item.name==c.db.Objects[slot].name&&(slot==644?wire==644:wire>=824&&item.PickupObjectId!=slot));
        h.pendingRoomObjectCell=cell;bool applied;h.ExecuteTable(request[5],item.PickupObjectId,item,request[24],cell,out applied);
        var actual=h.scene.Single();var p=h.sent.Single();int envId=Int(p,8);
        Check("host creates selected prefab",applied&&actual.prefab==item.TableToSpawn.gameObject);
        Check("40B env id/revision/position/room unchanged",p.Length==40&&p[4]==0x7D&&p[24]==2&&p[25]==4&&envId==TableId(actual.table)&&envId!=wire&&Int(p,12)==1
            &&BitConverter.ToSingle(p,16)==12&&BitConverter.ToSingle(p,20)==17&&actual.table.room==h.gm.Dungeon.data.room&&actual.body.starts==1);
        Check("wire source retained on packet rebuild",Int(p,32)==wire&&Int(h.BuildEnvironmentStatePacket(h.environmentStates[envId],EnvironmentSpawned),32)==wire);
        c.Use();c.ready=!deferred;c.HandleEnvironmentState(p);
        if(deferred){Check("deferred without creation",c.scene.Count==0&&c.pendingEnvironmentReplays.ContainsKey(envId));c.ready=true;Time.unscaledTime+=1;c.DrainEnvironmentReplays(1);}
        var replica=c.scene.SingleOrDefault();Console.WriteLine("selected="+item.name+" host="+What(actual)+" replica="+What(replica)+" deferred="+deferred);
        Check("client creates its own selected prefab",replica!=null&&replica.prefab==c.Prefab(slot)&&replica.prefab!=actual.prefab);
        Check("client cell/id/room and once-only replica",replica!=null&&replica.table.room==c.gm.Dungeon.data.room&&c.gm.Dungeon.data.room.covers.Single()==replica.table
            &&replica.transform.position.x==12&&replica.transform.position.y==17&&TableId(replica.table)==envId&&replica.body.starts==1);
        c.HandleEnvironmentState(p);
        if(replica!=null) replica.transform.position=new Vector2(20,22); // Native table push after birth.
        c.Use();c.HandleEnvironmentState(With(p,12,2));Check("redelivery same/rebuilt revision never stacks after push",c.scene.Count==1&&c.scene[0]==replica);
        if(slot!=11)return;
        var carried=new EnvironmentState{id=envId,kind=EnvironmentChest,revision=3,chestCarrySlot=2,chestCarryToken=ordinal};
        var carry=h.BuildEnvironmentStatePacket(carried,EnvironmentChestCarried);
        Check("@32 still independent chest token; other chest statuses leave it zero",carry.Length==40&&carry[26]==2&&BitConverter.ToUInt32(carry,32)==ordinal
            &&Int(h.BuildEnvironmentStatePacket(carried,EnvironmentOpened),32)==0&&Int(h.BuildEnvironmentStatePacket(h.environmentStates[envId],EnvironmentBroken),32)==0);
        var waiting=End(true);waiting.Use();waiting.ready=false;waiting.HandleEnvironmentState(p);
        waiting.HandleEnvironmentState(With(With(p,12,2),32,224));waiting.ready=true;Time.unscaledTime+=1;waiting.DrainEnvironmentReplays(1);
        Check("invalid higher revision cannot replace parked source",waiting.scene.Count==1&&waiting.scene[0].prefab==waiting.Prefab(slot)&&waiting.environmentStates[envId].revision==1);
        var missing=End(true);missing.Use();var missingAsset=(FoldingTableItem)missing.db.Objects[slot];var prefab=missingAsset.TableToSpawn;missingAsset.TableToSpawn=null;
        missing.HandleEnvironmentState(p);Check("explicit source without prefab cannot advance revision",missing.scene.Count==0&&!missing.environmentStates.ContainsKey(envId));
        missingAsset.TableToSpawn=prefab;missing.HandleEnvironmentState(p);Check("valid same revision still creates its own prefab",missing.scene.Count==1&&missing.scene[0].prefab==prefab.gameObject);
        foreach(int bad in new[]{-1,65534,224,0,11}){
            var receiver=End(true);receiver.Use();var sceneTable=UnityEngine.Object.Instantiate(receiver.Prefab(644),new Vector2(5,9),Quaternion.identity);
            receiver.HandleEnvironmentState(With(p,32,bad));Check("unknown or non-table source leaves scene intact "+bad,receiver.scene.Count==1&&receiver.scene[0]==sceneTable);
        }
        c=End(true);c.Use();var neighbor=UnityEngine.Object.Instantiate(c.Prefab(644),new Vector2(13,17),Quaternion.identity);
        c.HandleEnvironmentState(p);Check("neighboring scene table keeps identity, not used as dynamic replica",c.scene.Count==2&&c.scene[0]==neighbor&&c.scene[1].prefab==c.Prefab(slot));
        c=End(true);c.Use();var present=UnityEngine.Object.Instantiate(c.Prefab(644),cell,Quaternion.identity);c.HandleEnvironmentState(p);
        Check("already-present scene identity is not destroyed or duplicated",c.scene.Count==1&&c.scene[0]==present);
    }
    static void Native(int slot){
        var h=End(false);var c=End(true);h.Use();var item=(FoldingTableItem)h.db.Objects[slot];
        UnityEngine.Object.Instantiate(h.Prefab(644),new Vector2(14,18),Quaternion.identity); FoldingTablePrePrefix();
        UnityEngine.Object.Instantiate(item.TableToSpawn.gameObject,cell,Quaternion.identity);FoldingTablePostfix(item,null);
        if(slot==899){Check("unregistered native item not announced",h.scene.Count==2&&h.sent.Count==0);return;}
        c.Use();c.HandleEnvironmentState(h.sent.Single());Check("native DoEffect only announces new table and replays same source "+item.name,
            c.scene.Count==1&&c.scene[0].prefab==c.Prefab(slot==644?644:slot==11?34:11));
    }
    static int Main(){Run(11,false);Run(34,true);Run(644,false);Native(11);Native(644);Native(899);
        Console.WriteLine("checks="+checks+" failures="+failures);return failures==0?0:1;}
}}
