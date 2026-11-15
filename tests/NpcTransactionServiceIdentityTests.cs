// Explicit offline engine/environment fixtures. The six identity, native geometry,
// reservation and hash functions under test come byte-for-byte from current product sources.
// Geometry arithmetic below is an engine fixture, NOT execution of native Unity/Brave code.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Dungeonator;
namespace UnityEngine
{
    public class Object
    {
        public static readonly List<Component> scene = new List<Component>();
        public static Object[] FindObjectsOfType(Type type)
        { return scene.Where(c => type.IsInstanceOfType(c) && c.gameObject.activeInHierarchy).Cast<Object>().ToArray(); }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : Component { return gameObject.GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>() where T : Component { return gameObject.GetComponentsInChildren<T>(); }
    }
    public class Transform : Component
    {
        public Transform parent;
        public Vector3 position;
        public string name { get { return gameObject.name; } }
    }
    public class GameObject : Object
    {
        public string name;
        public bool activeSelf = true;
        public readonly Transform transform;
        public readonly List<Component> components = new List<Component>();
        public readonly List<GameObject> children = new List<GameObject>();
        public bool activeInHierarchy { get { return activeSelf && (transform.parent == null || transform.parent.gameObject.activeInHierarchy); } }
        public GameObject(string value) { name = value; transform = new Transform { gameObject = this }; components.Add(transform); }
        public T Add<T>() where T : Component, new() { T value = new T { gameObject = this }; components.Add(value); Object.scene.Add(value); return value; }
        public void AddChild(GameObject value) { value.transform.parent = transform; children.Add(value); }
        public T GetComponent<T>() where T : Component { return components.OfType<T>().FirstOrDefault(); }
        public T[] GetComponentsInChildren<T>() where T : Component
        { return components.OfType<T>().Concat(children.SelectMany(c => c.GetComponentsInChildren<T>())).ToArray(); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float a, float b) { x = a; y = b; }
        public float sqrMagnitude { get { return x*x+y*y; } }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x+b.x,a.y+b.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
        public static Vector2 operator *(Vector2 a, float b) { return new Vector2(a.x*b,a.y*b); }
        public static implicit operator Vector3(Vector2 a) { return new Vector3(a.x,a.y,0); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float a,float b,float c) {x=a;y=b;z=c;}
        public static implicit operator Vector2(Vector3 a) {return new Vector2(a.x,a.y);}
        public static Vector3 operator +(Vector3 a,Vector3 b) {return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);}
        public static Vector3 operator -(Vector3 a,Vector3 b) {return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);}
    }
    public struct Bounds
    {
        public Vector3 center, size;
        public Vector3 min { get {return center-new Vector3(size.x/2,size.y/2,size.z/2);} }
    }
    public static class Mathf
    {
        public static int RoundToInt(float value) {return (int)Math.Round(value,MidpointRounding.ToEven);}
        public static float Abs(float value) {return Math.Abs(value);}
    }
    public static class Time {public static float unscaledTime=100;}
}
public enum VectorConversions { Floor }
public struct IntVector2 {public int x,y;public IntVector2(int a,int b){x=a;y=b;}}
public static class VectorFixtureExtensions
{
    public static IntVector2 ToIntVector2(this Vector2 point,VectorConversions mode)
    {return new IntVector2((int)Math.Floor(point.x),(int)Math.Floor(point.y));}
}
namespace Dungeonator
{
    public sealed class CellArea {public IntVector2 basePosition,dimensions;}
    public sealed class RoomHandler
    {
        public CellArea area=new CellArea {basePosition=new IntVector2(0,0),dimensions=new IntVector2(50,50)};
        public string name="npc-room";
        public string GetRoomName(){return name;}
    }
    public sealed class DungeonData
    {
        public RoomHandler room=new RoomHandler();
        public bool valid=true;
        public bool CheckInBoundsAndValid(IntVector2 cell){return valid&&cell.x>=0&&cell.y>=0&&cell.x<50&&cell.y<50;}
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell){return room;}
    }
}
public sealed class Dungeon {public DungeonData data=new DungeonData();}
public sealed class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance {get{return Instance!=null;}}
    public Dungeon Dungeon=new Dungeon();
    public PlayerController PrimaryPlayer=new PlayerController();
}
public class GunberMuncherController:Component {public int RequiredNumberOfGuns=2;public bool CanBeReused=true;}
public class WitchCauldronController:Component {}
public class UnsupportedTransactionService:Component {}
public sealed class Gun {public int PickupObjectId;}
public sealed class GunInventory {public readonly List<Gun> AllGuns=new List<Gun>();}
public sealed class PlayerController
{
    public Vector2 CenterPosition;
    public GunInventory inventory=new GunInventory();
    public Gun CurrentGun;
}
public sealed class PixelCollider {public Vector2 UnitBottomLeft,UnitDimensions;}
public sealed class SpeculativeRigidbody {public PixelCollider PrimaryPixelCollider;}
public sealed class SpriteFixture:Component {public Bounds bounds;public Bounds GetBounds(){return bounds;}}
public sealed class TalkDoerLite:Component
{
    public PlayerController TalkingPlayer;
    public float radius=3;
    public bool usesOverrideInteractionRegion=true;
    public Vector2 overrideRegionOffset,overrideRegionDimensions=new Vector2(16,16);
    public SpeculativeRigidbody specRigidbody;
    public SpriteFixture sprite;
    public float GetOverrideMaxDistance(){return radius;}
}
public static class BraveMathCollege
{
    public static float DistToRectangle(Vector2 point,Vector2 start,Vector2 size)
    {
        float dx=Math.Max(0,Math.Max(start.x-point.x,point.x-start.x-size.x));
        float dy=Math.Max(0,Math.Max(start.y-point.y,point.y-start.y-size.y));
        return (float)Math.Sqrt(dx*dx+dy*dy);
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool IsClient,localReady=true;
        private int myFloor=3,hostFloorCounter=3;
        private sealed class Peer {public bool hasPos=true;public int floor=3,remoteGunId=10;public float lastPacketTime=100;public Vector3 netPos;}
        private sealed class PlayerVitals {public byte flags;public Vector2 hitboxOffset;}
        private sealed class PickupState {public int pickupId;}
        private sealed class RecoveryEquipment {public PickupState state;}
        private readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        private readonly Dictionary<int,PlayerVitals> playerVitals=new Dictionary<int,PlayerVitals>();
        private bool CanUseLocalNpc(PlayerController player){return localReady&&player!=null;}
        private static bool IsFinite(float value){return !float.IsNaN(value)&&!float.IsInfinity(value);}
        private static RecoveryEquipment CaptureRecoveryEquipment(Gun gun){return new RecoveryEquipment {state=new PickupState {pickupId=gun.PickupObjectId}};}
        private static byte[] EncodeNpcTradeEquipment(RecoveryEquipment equipment){return BitConverter.GetBytes(equipment.state.pickupId);}
        private static RecoveryEquipment DecodeNpcTradeEquipment(byte[] bytes){return new RecoveryEquipment {state=new PickupState {pickupId=BitConverter.ToInt32(bytes,0)}};}
        private sealed class Scene
        {
            public EtgMultiplayerPlugin host;
            public Component service;
            public TalkDoerLite talk;
            public NpcTrade trade;
            public NpcTradePayment ticket;
            public Peer peer;
            public PlayerVitals vitals;
        }
        private static Scene Setup(bool witch)
        {
            UnityEngine.Object.scene.Clear();Time.unscaledTime=100;GameManager.Instance=new GameManager();
            GameObject parent=new GameObject("room-root");GameObject owner=new GameObject(witch?"witch":"muncher");
            parent.AddChild(owner);owner.transform.position=new Vector2(10,10);
            Component service;
            TalkDoerLite talk;
            if(witch)
            {
                service=owner.Add<WitchCauldronController>();GameObject child=new GameObject("witch-talker");
                owner.AddChild(child);child.transform.position=owner.transform.position;talk=child.Add<TalkDoerLite>();
            }
            else {service=owner.Add<GunberMuncherController>();talk=owner.Add<TalkDoerLite>();}
            PlayerController player=GameManager.Instance.PrimaryPlayer;
            player.CenterPosition=new Vector2(10,10);player.CurrentGun=new Gun {PickupObjectId=10};player.inventory.AllGuns.Add(player.CurrentGun);
            talk.TalkingPlayer=player;
            EtgMultiplayerPlugin host=new EtgMultiplayerPlugin();byte kind;bool reusable;
            Guid serviceId=host.NpcServiceIdentity(service,out kind,out reusable);
            NpcTradePayment ticket=new NpcTradePayment {id=Guid.NewGuid(),inventoryIndex=0,
                equipment=EncodeNpcTradeEquipment(CaptureRecoveryEquipment(player.CurrentGun)),stage=NpcTradePaymentStage.Reserved};
            NpcTrade trade=new NpcTrade {id=Guid.NewGuid(),host=Guid.NewGuid(),participant=Guid.NewGuid(),branch=Guid.NewGuid(),
                epoch=4,floor=3,service=serviceId,kind=kind,reusable=reusable,x=10,y=10};trade.payments.Add(ticket);
            Peer peer=new Peer {netPos=new Vector2(10,10)};PlayerVitals vitals=new PlayerVitals();
            host.remotePlayers[1]=peer;host.playerVitals[1]=vitals;
            return new Scene {host=host,service=service,talk=talk,trade=trade,ticket=ticket,peer=peer,vitals=vitals};
        }
        private static int checks,failures,errors;
        private static void Check(bool condition,string reason){if(!condition)throw new Exception("ASSERT: "+reason);checks++;}
        private static void Case(string name,Action test)
        {
            int start=checks;
            try{test();Console.WriteLine("PASS case="+name+" checks="+(checks-start));}
            catch(Exception error){bool assertion=error.Message.StartsWith("ASSERT: ",StringComparison.Ordinal);
                if(assertion)failures++;else errors++;
                Console.Error.WriteLine((assertion?"FAIL":"ERROR")+" case="+name+" checks="+(checks-start)+" "+error);}
        }
        private static void IdentityAndVariants()
        {
            foreach(bool witch in new bool[]{false,true})
            {
                Scene value=Setup(witch);byte kind;bool reusable;
                Check(value.trade.service!=Guid.Empty&&value.trade.kind==(witch?3:1),"known native service gets typed identity");
                value.host.IsClient=true;
                Check(value.host.NpcServiceIdentity(value.service,out kind,out reusable)==value.trade.service,"host/client identity is role-independent on same floor");
                value.host.myFloor++;
                Check(value.host.NpcServiceIdentity(value.service,out kind,out reusable)!=value.trade.service,"floor changes namespace");
                value.host.IsClient=false;
                Check(value.host.ResolveNpcService(value.trade)==value.service,"unique original service resolves");
                value.service.transform.parent.gameObject.name+="-changed";
                Check(value.host.ResolveNpcService(value.trade)==null,"hierarchy is part of identity");
                value.service.transform.parent.gameObject.name="room-root";
                GameManager.Instance.Dungeon.data.room.name+="-changed";
                Check(value.host.ResolveNpcService(value.trade)==null,"room is part of identity");
                GameManager.Instance.Dungeon.data.room.name="npc-room";
                value.service.gameObject.activeSelf=false;
                Check(value.host.ResolveNpcService(value.trade)==null,"inactive owner cannot reserve");
                value.service.gameObject.activeSelf=true;value.trade.x+=0.063f;
                Check(value.host.ResolveNpcService(value.trade)==null,"quantized identity does not waive exact position binding");
                value.trade.x=10;value.trade.reusable=!value.trade.reusable;
                Check(value.host.ResolveNpcService(value.trade)==null,"native reusable policy must match requester");
            }
            Scene normal=Setup(false);
            ((GunberMuncherController)normal.service).RequiredNumberOfGuns=5;
            Check(normal.host.ResolveNpcService(normal.trade)==null,"evil cannot be replayed as ordinary two-input service");
            normal.trade.kind=2;normal.trade.reusable=false;((GunberMuncherController)normal.service).CanBeReused=false;
            Check(normal.host.ResolveNpcService(normal.trade)==normal.service,"actual one-shot variable-count evil variant resolves");
            byte unknownKind;bool unknownReusable;
            UnsupportedTransactionService unsupported=new GameObject("unsupported").Add<UnsupportedTransactionService>();
            Check(normal.host.NpcServiceIdentity(unsupported,out unknownKind,out unknownReusable)==Guid.Empty,"explicitly out-of-scope NPC has no transaction identity");
        }
        private static void AmbiguousAndUnavailableServices()
        {
            Scene value=Setup(false);GameObject duplicate=new GameObject(value.service.gameObject.name);
            value.service.transform.parent.gameObject.AddChild(duplicate);duplicate.transform.position=value.service.transform.position;
            duplicate.Add<GunberMuncherController>();
            Check(value.host.ResolveNpcService(value.trade)==null,"duplicate same type/room/hierarchy/position fails closed, no arbitrary candidate");
            value=Setup(true);GameObject child=new GameObject("second-speaker");value.service.gameObject.AddChild(child);child.Add<TalkDoerLite>();
            Check(!value.host.ValidateNpcReservationNative(value.trade,value.ticket,1),"ambiguous witch speaker cannot authorize payment");
            value=Setup(false);GameManager.Instance.Dungeon.data.valid=false;
            Check(value.host.ResolveNpcService(value.trade)==null,"invalid room cell fails closed");
            GameManager.Instance.Dungeon.data.valid=true;GameManager.Instance.Dungeon.data.room=null;
            Check(value.host.ResolveNpcService(value.trade)==null,"unknown room fails closed");
            GameManager.Instance=null;byte kind;bool reusable;
            Check(value.host.NpcServiceIdentity(value.service,out kind,out reusable)==Guid.Empty,"destroyed dungeon context has no authority");
        }
        private static void ActualReservationGeometryAndPlayerBinding()
        {
            foreach(bool witch in new bool[]{false,true})
            {
                Scene value=Setup(witch);
                Check(value.host.ValidateNpcReservationNative(value.trade,value.ticket,1),"native service geometry admits bound live remote gun");
                Check(value.host.ValidateNpcReservationNative(value.trade,value.ticket,0),"same geometry admits exact owned local contribution");
                value.peer.remoteGunId=11;Check(!value.host.ValidateNpcReservationNative(value.trade,value.ticket,1),"remote equipment identity mismatch refused");value.peer.remoteGunId=10;
                value.peer.floor=2;Check(!value.host.ValidateNpcReservationNative(value.trade,value.ticket,1),"remote pose floor mismatch refused");value.peer.floor=3;
                value.peer.lastPacketTime=98.499f;Check(!value.host.ValidateNpcReservationNative(value.trade,value.ticket,1),"stale peer pose cannot reserve");
                value.peer.lastPacketTime=98.5f;Check(value.host.ValidateNpcReservationNative(value.trade,value.ticket,1),"pose freshness threshold is inclusive");
                value.peer.lastPacketTime=101;Check(!value.host.ValidateNpcReservationNative(value.trade,value.ticket,1),"clock reversal invalidates remote pose");value.peer.lastPacketTime=100;
                value.vitals.flags=1;Check(!value.host.ValidateNpcReservationNative(value.trade,value.ticket,1),"dead remote payer refused");value.vitals.flags=0;
                value.peer.hasPos=false;Check(!value.host.ValidateNpcReservationNative(value.trade,value.ticket,1),"no pose means no payment authority");value.peer.hasPos=true;
                value.talk.radius=float.NaN;Check(!value.host.ValidateNpcReservationNative(value.trade,value.ticket,1),"nonfinite interaction region cannot authorize");value.talk.radius=3;
                value.peer.netPos=new Vector2(15,10);Check(!value.host.ValidateNpcReservationNative(value.trade,value.ticket,1),"outside native interaction rectangle refused");value.peer.netPos=new Vector2(10,10);
                value.talk.usesOverrideInteractionRegion=false;value.talk.specRigidbody=new SpeculativeRigidbody {PrimaryPixelCollider=new PixelCollider {UnitBottomLeft=new Vector2(10,10),UnitDimensions=new Vector2(1,1)}};
                Check(value.host.ValidateNpcReservationNative(value.trade,value.ticket,1),"native collider bounds supported");
                value.talk.specRigidbody=null;value.talk.sprite=value.talk.gameObject.Add<SpriteFixture>();value.talk.sprite.bounds=new Bounds {center=new Vector2(0.5f,0.5f),size=new Vector2(1,1)};
                Check(value.host.ValidateNpcReservationNative(value.trade,value.ticket,1),"native sprite bounds fallback supported");
                value.talk.sprite=null;Check(!value.host.ValidateNpcReservationNative(value.trade,value.ticket,1),"no trusted native geometry fails closed");
                value.talk.usesOverrideInteractionRegion=true;
                GameManager.Instance.PrimaryPlayer.inventory.AllGuns.Insert(0,new Gun {PickupObjectId=10});
                Check(!value.host.ValidateNpcReservationNative(value.trade,value.ticket,0),"same ID cannot substitute wrong inventory instance/index");
                value.ticket.inventoryIndex=1;Check(value.host.ValidateNpcReservationNative(value.trade,value.ticket,0),"exact original inventory instance resolves at its bound index");
                value.talk.TalkingPlayer=new PlayerController();Check(!value.host.ValidateNpcReservationNative(value.trade,value.ticket,0),"different talking player cannot borrow local debit");
            }
        }
        private static void RemoteHitboxInsideLikeLocal()
        {
            Scene value=Setup(false);
            value.peer.netPos=new Vector2(6.75f,10);value.vitals.hitboxOffset=new Vector2(0.5f,0.5f);
            GameManager.Instance.PrimaryPlayer.CenterPosition=(Vector2)value.peer.netPos+value.vitals.hitboxOffset;
            Check(value.host.ValidateNpcReservationNative(value.trade,value.ticket,0),"local native hitbox center is in range");
            Check(value.host.ValidateNpcReservationNative(value.trade,value.ticket,1),"remote native hitbox center must have the same in-range admission as local");
        }
        private static void RemoteHitboxOutsideLikeLocal()
        {
            Scene value=Setup(true);
            value.peer.netPos=new Vector2(13.75f,10);value.vitals.hitboxOffset=new Vector2(0.5f,0.5f);
            GameManager.Instance.PrimaryPlayer.CenterPosition=(Vector2)value.peer.netPos+value.vitals.hitboxOffset;
            Check(!value.host.ValidateNpcReservationNative(value.trade,value.ticket,0),"local native hitbox center is outside range");
            Check(!value.host.ValidateNpcReservationNative(value.trade,value.ticket,1),"remote feet in range cannot authorize a hitbox center outside native range");
        }
        public static int Main()
        {
            Case("service-identity-kind-reuse-floor-room-hierarchy",IdentityAndVariants);
            Case("ambiguous-service-explicit-exception",AmbiguousAndUnavailableServices);
            Case("product-reservation-geometry-participant-gun",ActualReservationGeometryAndPlayerBinding);
            Case("remote-center-inside",RemoteHitboxInsideLikeLocal);
            Case("remote-center-outside",RemoteHitboxOutsideLikeLocal);
            Console.WriteLine("NPC_TRANSACTION_IDENTITY checks="+checks+" failures="+failures+" errors="+errors+" nativeUnity=false fixtureGeometry=true");
            return errors!=0?2:failures!=0?1:0;
        }
    }
}
