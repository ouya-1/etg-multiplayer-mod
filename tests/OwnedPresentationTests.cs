using System;
using System.Collections.Generic;
using UnityEngine;
namespace UnityEngine
{
    public class Object
    {
        public bool destroyed; public static bool ThrowInstantiate;
        public static GameObject Instantiate(GameObject source) { if(ThrowInstantiate)throw new InvalidOperationException("native boundary");return source; }
        public static void Destroy(Object obj) { obj.destroyed=true; }
    }
    public class MonoBehaviour : Object { public bool enabled=true; }
    public class Transform { public Quaternion localRotation; public Vector3 position; }
    public struct Vector3 { public float x,y,z;public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;} }
    public class GameObject : Object
    {
        public string name;public Transform transform = new Transform();public List<Object> components=new List<Object>();
        public T GetComponent<T>() where T:class { return GetComponentInChildren<T>(true); }
        public T GetComponentInChildren<T>(bool include) where T:class { foreach(Object o in components)if(o is T)return o as T;return null; }
        public T[] GetComponentsInChildren<T>(bool include) where T:class { var result=new List<T>();foreach(Object o in components)if(o is T)result.Add(o as T);return result.ToArray(); }
    }
    public class Collider : Object { public bool enabled=true; }
    public class Collider2D : Object { public bool enabled=true; }
    public class Rigidbody : Object { public bool isKinematic,detectCollisions=true; }
    public class Rigidbody2D : Object { public bool isKinematic,simulated=true; }
    public struct Quaternion { public static Quaternion Euler(float x,float y,float z) { return new Quaternion(); } }
    public static class Time { public static float unscaledTime, time; }
    public struct Vector2
    {
        public float x,y; public Vector2(float x,float y) { this.x=x;this.y=y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x*x+y*y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public Vector2 normalized { get { return this / magnitude; } }
        public static Vector2 operator +(Vector2 a,Vector2 b) { return new Vector2(a.x+b.x,a.y+b.y); }
        public static Vector2 operator -(Vector2 a,Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
        public static Vector2 operator *(Vector2 a,float b) { return new Vector2(a.x*b,a.y*b); }
        public static Vector2 operator /(Vector2 a,float b) { return new Vector2(a.x/b,a.y/b); }
        public static float Distance(Vector2 a,Vector2 b) { return (a-b).magnitude; }
        public static Vector2 Lerp(Vector2 a,Vector2 b,float f) { return a+(b-a)*Math.Max(0,Math.Min(1,f)); }
    }
    public static class Mathf
    {
        public const float PI=(float)Math.PI, Deg2Rad=PI/180;
        public static float Sin(float a) { return (float)Math.Sin(a); }
        public static float Cos(float a) { return (float)Math.Cos(a); }
        public static float Round(float a) { return (float)Math.Round(a); }
        public static float Min(float a,float b) { return Math.Min(a,b); }
        public static int Min(int a,int b) { return Math.Min(a,b); }
        public static int Max(int a,int b) { return Math.Max(a,b); }
        public static int Abs(int a) { return Math.Abs(a); }
        public static float Lerp(float a,float b,float f) { return a+(b-a)*Math.Max(0,Math.Min(1,f)); }
    }
}
public static class BraveTime { public static float ScaledTimeSinceStartup; }
public class tk2dBaseSprite : MonoBehaviour { }
public class tk2dSpriteAnimator : MonoBehaviour { public tk2dSpriteAnimation Library; }
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class SpeculativeRigidbody : MonoBehaviour { public bool CollideWithOthers=true,CollideWithTileMap=true; }
public class PhysicsEngine { public static bool HasInstance=true;public static PhysicsEngine Instance=new PhysicsEngine();public void Deregister(SpeculativeRigidbody b){} }
public class tk2dSpriteAnimationFrame { }
public class tk2dSpriteAnimationClip
{
    public enum WrapMode { Loop,Once,Single,RandomFrame,PingPong }
    public tk2dSpriteAnimationFrame[] frames; public float fps; public WrapMode wrapMode;
}
public class AIActor : UnityEngine.Object { public string EnemyGuid; public GameObject gameObject = new GameObject(); }
public interface IPlayerOrbital { }
public class PlayerOrbital : UnityEngine.Object, IPlayerOrbital { public PlayerOrbitalItem SourceItem; public GameObject gameObject = new GameObject(); }
public class PlayerOrbitalItem
{
    public int PickupObjectId=10;
    public PlayerOrbital OrbitalPrefab;
    public GameObject UpgradeOrbitalPrefab;
    protected GameObject m_extantOrbital;
    protected bool m_synergyUpgradeActive;
    public void Bind(PlayerOrbital orbital,bool upgraded) { m_extantOrbital=orbital.gameObject;m_synergyUpgradeActive=upgraded;orbital.SourceItem=this; }
}
public class PlayerController { public List<IPlayerOrbital> orbitals=new List<IPlayerOrbital>();public List<AIActor> companions=new List<AIActor>(); }
public class GameManager { public static GameManager Instance=new GameManager();public PlayerController PrimaryPlayer=new PlayerController(); }
public static class EnemyDatabase
{
    public static AIActor actor;
    public static AIActor GetOrLoadByGuid(string id) { return actor; }
}
public static class PickupObjectDatabase
{
    public static PlayerOrbitalItem item;
    public static object GetById(int id) { return item; }
}
namespace EtgMultiplayer
{
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id; public bool Equals(PeerHandle other) { return id==other.id; }
    }
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 120;
        private const uint Magic = 1;
        private class Peer { public int assignedSlot; public uint originBinding=77; public PeerHandle handle; public float lastRx; public int floor=1; }
        private bool IsClient = true, sessionStarted = true;
        private byte mySlot = 1;
        private int myFloor=1, hostFloorCounter=1;
        private uint localOriginBinding=88, sessionEpoch=1;
        private Guid wireSessionId=Guid.NewGuid();
        private PeerHandle manualPeer;
        private readonly Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
        private readonly Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
        private readonly Dictionary<int,Dictionary<uint,CompanionProxy>> companionProxies = new Dictionary<int,Dictionary<uint,CompanionProxy>>();
        private readonly Dictionary<string,GameObject> companionPrefabs = new Dictionary<string,GameObject>();
        private readonly HashSet<string> companionPrefabMissing = new HashSet<string>();
        private readonly List<LocalCompanion> companionLocalLive = new List<LocalCompanion>();
        private readonly List<LocalCompanion> companionLocalPool = new List<LocalCompanion>();
        private readonly List<uint> companionRemovedKeys = new List<uint>();
        private uint nextCompanionKey,companionSequence;
        private long companionTick,companionSkippedKind,companionSkippedUnidentified;
        private float companionNextDefinitionAt,companionStateTimer;
        private string companionLastEvent;
        private long companionStateRejected,companionStateReceived,companionEndsReceived,companionRelayed,
            companionDefinitionPending,companionPrefabUnresolved,companionEntryOverflow,
            companionEntriesSent,companionStatesSent,companionEndsSent;
        private List<byte[]> sent = new List<byte[]>();
        private bool spawningDummy,anchorAvailable=true;
        private int companionProxiesLive;
        private long companionSpawned;
        private readonly List<int> companionScratchSlots=new List<int>();
        private readonly List<uint> companionScratchKeys=new List<uint>();
        private readonly Dictionary<int,object> remotePresentations=new Dictionary<int,object>();
        private readonly Dictionary<int,long> lastFlashDamage=new Dictionary<int,long>();
        private readonly Dictionary<int,float> hideSince=new Dictionary<int,float>();
        private int outlineReleases;
        private void ReleaseRemoteOutline(int slot,string reason,bool force) { outlineReleases++; }
        private void SendWorldPacket(byte[] data,PeerHandle h) { sent.Add(data); }
        private void BroadcastWorldPacket(byte[] data) { sent.Add(data); }
        private void LogBoth(string message) { }
        private int CompanionOwnerSlot() { return IsClient?mySlot:0; }
        private static string CompanionKindName(byte k) { return k.ToString(); }
        private static string CompanionIdentity(LocalCompanion c) { return c.guid; }
        private void LogCompanionEntry(LocalCompanion e,bool s) { }
        private void ReadLocalCompanionState(LocalCompanion e,byte k) { }
        private bool TryCompanionAnchor(int slot,out Vector2 anchor) { anchor=Vector2.zero;return anchorAvailable; }
        private void SetCompanionProxyVisible(CompanionProxy p,bool v) { p.visible=v; }
        private void ReadCompanionProxySettings(CompanionProxy p,GameObject g) {}
        private void LogCompanionProxy(CompanionProxy p) {}
        private System.Collections.IEnumerator RemoveCompanionBodiesAfterScripts(SpeculativeRigidbody[] bodies) { yield return null; }
        private void StartCoroutine(System.Collections.IEnumerator e) {}
        private void DriveCompanionProxy(CompanionProxy p,Vector2 v,float dt) {}
        private void DestroyCompanionProxy(Dictionary<uint,CompanionProxy> map,uint key,CompanionProxy p,string why)
        { p.go=null; if(map!=null)map.Remove(key); }
        private void ClearCompanionSlot(int slot,string why) { companionProxies.Remove(slot); }
        private static int checks,failures;
        private static void Check(bool okay,string name) { checks++;if(!okay)failures++;Console.WriteLine((okay?"PASS ":"FAIL ")+name); }
        private static void Case(string name,Action body) { try{body();}catch(Exception e){Check(false,name+" "+e.GetType().Name+": "+e.Message);} }
        private static EtgMultiplayerPlugin Client()
        {
            Time.unscaledTime=10;
            var p=new EtgMultiplayerPlugin();p.remotePlayers[0]=new Peer();return p;
        }
        private static byte[] State(uint seq,int frame,int floor,uint binding,uint key=1)
        {
            byte[] d=CompanionsForTest.BuildStateForTest(0,120,1,new uint[]{key},new byte[]{1},
                new byte[]{0},new byte[]{(byte)frame},new byte[]{0},new bool[]{true},new string[]{"known"},new int[]{0});
            BitConverter.GetBytes(seq).CopyTo(d,8);
            if(CompanionsWire.StateHeader>=22){BitConverter.GetBytes(floor).CopyTo(d,12);BitConverter.GetBytes(binding).CopyTo(d,16);}
            return d;
        }
        private static byte[] End(uint seq,uint key=1)
        {
            byte[] d=CompanionsForTest.BuildEndsForTest(0,120,new uint[]{key});BitConverter.GetBytes(seq).CopyTo(d,8);
            if(CompanionsWire.EndsHeader>=20){BitConverter.GetBytes(1).CopyTo(d,12);BitConverter.GetBytes(77u).CopyTo(d,16);}
            return d;
        }
        private CompanionProxy Proxy() { return companionProxies[0][1]; }
        private bool Has(uint key=1) { return companionProxies.ContainsKey(0)&&companionProxies[0].ContainsKey(key); }
        public static int Main()
        {
            EnemyDatabase.actor=new AIActor();
            Case("truncated identity",delegate {
                byte[] d=State(1,1,1,77);Array.Resize(ref d,d.Length-1);
                Check(!CompanionsWire.IsStateShape(d,120),"truncated actor record rejected without exception");
            });
            Case("first and duplicate",delegate {
                var p=Client();p.HandleCompanionState(State(2,2,1,77));Check(p.Has(),"first identity applied");
                Time.unscaledTime=11;p.HandleCompanionState(State(2,9,1,77));
                Check(p.Proxy().wireFrame==2&&p.Proxy().lastStateAt==10,"conflicting duplicate cannot refresh state or age");
                p.HandleCompanionState(State(1,8,1,77));Check(p.Proxy().wireFrame==2,"reordered state rejected");
            });
            Case("end ordering",delegate {
                var p=Client();p.HandleCompanionState(State(3,3,1,77));p.HandleCompanionEnds(End(2));
                Check(p.Has(),"old end cannot remove current state");
                p.HandleCompanionEnds(End(4));Check(!p.Has(),"new end removes");
                p.HandleCompanionState(State(3,3,1,77));Check(!p.Has(),"late state cannot resurrect ended owner");
            });
            Case("wrap",delegate {
                var p=Client();p.HandleCompanionState(State(uint.MaxValue,1,1,77));p.HandleCompanionState(State(0,2,1,77));
                Check(p.Proxy().wireFrame==2,"sequence wrap accepts zero");
                p.HandleCompanionState(State(uint.MaxValue,3,1,77));Check(p.Proxy().wireFrame==2,"prewrap delayed rejected");
            });
            Case("namespace",delegate {
                var p=Client();p.HandleCompanionState(State(1,1,2,77));Check(!p.Has(),"wrong floor cannot create");
                p=Client();
                p.HandleCompanionState(State(2,2,1,99));Check(!p.Has(),"wrong binding cannot create");
                p=Client();
                p.remotePlayers.Clear();p.HandleCompanionState(State(3,3,1,77));Check(!p.Has(),"unannounced owner cannot create");
            });
            Case("replacement",delegate {
                var p=Client();p.HandleCompanionState(State(30,1,1,77));p.remotePlayers[0]=new Peer{originBinding=99};
                p.HandleCompanionState(State(1,2,1,99,2));Check(!p.Has()&&p.Has(2),"new binding clears old identities and sequence");
                p.HandleCompanionState(State(40,3,1,77));Check(!p.Has(),"old binding cannot return");
            });
            Case("recovery and loss",delegate {
                var p=Client();p.HandleCompanionState(State(1,1,1,77));p.HandleCompanionState(State(10,10,1,77));
                Check(p.Proxy().wireFrame==10,"lost intermediate tables converge");
                p.sessionEpoch++;p.HandleCompanionState(State(1,2,1,77,2));
                Check(!p.Has()&&p.Has(2),"epoch recovery starts fresh registry");
            });
            Case("relay",delegate {
                var p=Client();p.IsClient=false;p.mySlot=0;var source=new PeerHandle{id=1};var recipient=new PeerHandle{id=2};
                p.peers[source]=new Peer{assignedSlot=2,originBinding=91,handle=source};
                p.peers[recipient]=new Peer{assignedSlot=3,originBinding=92,handle=recipient};
                p.remotePlayers[2]=p.peers[source];p.RelayCompanionPacket(State(1,1,1,999),source,false);
                Check(p.sent.Count==0,"forged binding not relayed");
                p.sent.Clear();
                p.RelayCompanionPacket(State(1,1,1,91),source,false);
                Check(p.sent.Count==1&&p.sent[0][5]==2,"valid relay uses authenticated slot");
            });
            Case("local identity",delegate {
                var p=Client();var actor=new AIActor();p.MarkLocalCompanion(actor,1,"first",0,1);
                uint old=p.companionLocalLive[0].key;p.MarkLocalCompanion(actor,1,"second",0,2);
                Check(p.companionLocalLive[p.companionLocalLive.Count-1].key!=old,"same native object changed identity gets new key");
            });
            Case("key wrap",delegate {
                var p=Client();p.MarkLocalCompanion(new AIActor(),1,"first",0,1);p.nextCompanionKey=uint.MaxValue;
                p.MarkLocalCompanion(new AIActor(),1,"second",0,2);
                Check(p.companionLocalLive[0].key!=p.companionLocalLive[1].key,"key wrap avoids live key");
            });
            Case("local saturation",delegate {
                var p=Client();for(int i=0;i<1000;i++)p.MarkLocalCompanion(new AIActor(),1,"actor",0,i+1);
                Check(p.companionLocalLive.Count<=CompanionsWire.MaxRecords,"local registry is bounded");
            });
            Case("upgrade and missing",delegate {
                var p=Client();PickupObjectDatabase.item=new PlayerOrbitalItem{OrbitalPrefab=new PlayerOrbital(),UpgradeOrbitalPrefab=new GameObject()};
                GameObject go;Check(p.TryResolveCompanionPrefab(2,"",10,out go)&&go==PickupObjectDatabase.item.OrbitalPrefab.gameObject,"base resource stays base");
                Check(p.TryResolveCompanionPrefab(3,"",10,out go)&&go==PickupObjectDatabase.item.UpgradeOrbitalPrefab,"upgrade resolves distinct resource");
                EnemyDatabase.actor=null;Check(!p.TryResolveCompanionPrefab(1,"late",0,out go),"missing resource absent");
                Time.unscaledTime+=2;EnemyDatabase.actor=new AIActor();
                Check(p.TryResolveCompanionPrefab(1,"late",0,out go),"late catalog can retry");
            });
            Case("native upgrade selection",delegate {
                var p=Client();var player=GameManager.Instance.PrimaryPlayer=new PlayerController();
                var source=new PlayerOrbitalItem();var orbital=new PlayerOrbital();source.Bind(orbital,true);player.orbitals.Add(orbital);
                p.RefreshLocalCompanions();Check(p.companionLocalLive[0].kind==3,"actual upgraded instance selects kind3");
                var baseOrbital=new PlayerOrbital();source.Bind(baseOrbital,false);player.orbitals.Clear();player.orbitals.Add(baseOrbital);
                p.RefreshLocalCompanions();Check(p.companionLocalLive.Count==1&&p.companionLocalLive[0].kind==2,"base replacement returns to kind2");
                var unowned=new PlayerOrbital();player.orbitals.Clear();player.orbitals.Add(unowned);
                p.RefreshLocalCompanions();Check(p.companionLocalLive.Count==0,"source-less orbital remains explicit exception");
            });
            Case("animation",delegate {
                var p=Client();var q=new CompanionProxy{clip=new tk2dSpriteAnimationClip{frames=new tk2dSpriteAnimationFrame[4],fps=1,wrapMode=tk2dSpriteAnimationClip.WrapMode.PingPong}};
                int[] expected={1,2,3,2,1,0,1};bool okay=true;
                foreach(int frame in expected){p.AdvanceCompanionFrame(q,1);okay&=q.frame==frame;}
                Check(okay,"pingpong retains reverse direction");
                q.frame=0;q.clip.wrapMode=tk2dSpriteAnimationClip.WrapMode.Once;p.AdvanceCompanionFrame(q,20);
                Check(q.frame==3,"once clip holds last frame");
            });
            Case("orbital clock",delegate {
                var p=Client();var q=new CompanionProxy{go=new GameObject(),kind=2,orbitRadius=3,orbitSpeed=90,wireAngle=0};
                BraveTime.ScaledTimeSinceStartup=0;p.DriveCompanionOrbital(q,Vector2.zero,0);
                for(int i=1;i<=60;i++){BraveTime.ScaledTimeSinceStartup=i/60f;p.DriveCompanionOrbital(q,Vector2.zero,1f/60);}
                Check(Math.Abs(q.pos.x)<.2&&q.pos.y>2.8,"one sample free-runs orbit without perframe phase drag");
            });
            Case("sender namespace",delegate {
                var p=Client();p.SendCompanionState();p.companionRemovedKeys.Add(1);p.SendCompanionEnds();
                Check(CompanionsWire.StateHeader==22&&CompanionsWire.EndsHeader==20,"version120 header layouts explicit");
                Check(p.sent[0].Length>=22&&BitConverter.ToInt32(p.sent[0],12)==1&&BitConverter.ToUInt32(p.sent[0],16)==88,"state stamps floor and binding");
                Check(p.sent[1].Length>=24&&BitConverter.ToInt32(p.sent[1],12)==1&&BitConverter.ToUInt32(p.sent[1],16)==88,"ends stamp same namespace");
                byte[] current=State(1,1,1,77);Check(!CompanionsWire.IsStateShape(current,119),"old reader rejects new revision");
                current[7]=119;Check(!CompanionsWire.IsStateShape(current,120),"new reader rejects old revision");
            });
            Case("construction",delegate {
                var p=Client();var go=new GameObject();
                var a=new tk2dSpriteAnimator();var child=new tk2dSpriteAnimator();
                var collider=new Collider();var collider2=new Collider2D();var rigidbody=new Rigidbody();var rigidbody2=new Rigidbody2D();
                var gameplay=new MonoBehaviour();var body=new SpeculativeRigidbody();
                go.components.AddRange(new UnityEngine.Object[]{a,child,collider,collider2,rigidbody,rigidbody2,gameplay,body});
                p.spawningDummy=true;p.BuildCompanionProxy(new CompanionProxy(),go);
                Check(!a.enabled&&!child.enabled,"all descendant animators disabled");
                Check(!collider.enabled&&!collider2.enabled,"all colliders disabled before deferred destruction");
                Check(!rigidbody.detectCollisions&&!rigidbody2.simulated,"rigidbodies cannot participate before destruction");
                Check(!gameplay.enabled&&!body.enabled&&!body.CollideWithOthers&&!body.CollideWithTileMap,"native gameplay and speculative collisions disabled");
                Check(p.spawningDummy,"nested construction restores previous scope");
                p.spawningDummy=true;
                UnityEngine.Object.ThrowInstantiate=true;bool threw=false;
                try{p.BuildCompanionProxy(new CompanionProxy(),go);}catch(InvalidOperationException){threw=true;}
                finally{UnityEngine.Object.ThrowInstantiate=false;}
                Check(threw&&p.spawningDummy,"exception preserves caller scope and propagates");
            });
            Case("lifetime",delegate {
                var p=Client();p.HandleCompanionState(State(1,1,1,77));Time.unscaledTime=12;p.TickCompanionProxies(.1f);
                Check(p.Has()&&p.Proxy().go==null,"expired visual hides but bounded identity retained");
                p.HandleCompanionState(State(2,2,1,77));Check(p.Proxy().go!=null,"fresh compact state resumes visual");
                Time.unscaledTime=30;p.TickCompanionProxies(.1f);Check(!p.Has(),"identity expires");
                p=Client();p.HandleCompanionState(State(1,1,1,77));p.remotePlayers[0]=new Peer{originBinding=99};p.TickCompanionProxies(.1f);
                Check(!p.Has(),"owner replacement removes old visual before first new packet");
                p=Client();p.HandleCompanionState(State(1,1,1,77));p.myFloor=2;p.TickCompanionProxies(.1f);
                Check(!p.Has(),"floor boundary removes prior namespace immediately");
            });
            Case("presentation release",delegate {
                var p=Client();p.hideSince[2]=1;p.hideSince[3]=2;p.remotePresentations[2]=new object();p.lastFlashDamage[2]=7;
                p.ReleasePresentation(2);
                Check(!p.hideSince.ContainsKey(2),"reconnect releases old hide hysteresis");
                Check(p.hideSince.ContainsKey(3),"presentation release preserves other owners");
                Check(!p.remotePresentations.ContainsKey(2)&&!p.lastFlashDamage.ContainsKey(2)&&p.outlineReleases==1,"release body flash and outline");
            });
            Console.WriteLine("OWNED checks="+checks+" failures="+failures+" nativeUnityExecution=false");
            return failures==0?0:1;
        }
    }
}
