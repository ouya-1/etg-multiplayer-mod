using System;
using System.Collections.Generic;
using UnityEngine;
namespace UnityEngine
{
    public class Object
    {
        public bool destroyed; public static bool ThrowInstantiate, instantiatedActive;
        public static GameObject Instantiate(GameObject source) { instantiatedActive=source.activeSelf;if(ThrowInstantiate)throw new InvalidOperationException("native boundary");return source; }
        public static void Destroy(Object obj) { obj.destroyed=true; }
        public static void DestroyImmediate(Object obj) { obj.destroyed=true; }
    }
    public class MonoBehaviour : Object { public bool enabled=true; }
    public class Transform { public Quaternion localRotation,rotation; public Vector3 position; public Transform parent; }
    public struct Vector3
    {
        public float x,y,z;public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public Vector2 XY() { return new Vector2(x,y); }
        public static implicit operator Vector2(Vector3 value) { return value.XY(); }
        public static Vector3 operator +(Vector3 first,Vector3 second) { return new Vector3(first.x+second.x,first.y+second.y,first.z+second.z); }
        public Vector3 Quantize(float quantum) { throw new NotSupportedException(); }
    }
    public class Renderer : Object { public bool enabled; public Material material; }
    public class Material : Object { public Shader shader; }
    public class Shader : Object { public string name; }
    public class GameObject : Object
    {
        public string name;public Transform transform = new Transform();public List<Object> components=new List<Object>();
        public bool activeSelf=true;
        public bool activeInHierarchy { get { return activeSelf; } }
        public void SetActive(bool active) { activeSelf=active; }
        public T GetComponent<T>() where T:class { return GetComponentInChildren<T>(true); }
        public T GetComponentInChildren<T>(bool include) where T:class { foreach(Object o in components)if(o is T)return o as T;return null; }
        public T[] GetComponentsInChildren<T>(bool include) where T:class { var result=new List<T>();foreach(Object o in components)if(o is T)result.Add(o as T);return result.ToArray(); }
    }
    public class Collider : Object { public bool enabled=true; }
    public class Collider2D : Object { public bool enabled=true; }
    public class Rigidbody : Object { public bool isKinematic,detectCollisions=true; }
    public class Rigidbody2D : Object { public bool isKinematic,simulated=true; }
    public struct Quaternion
    {
        public float degrees;
        public static Quaternion identity;
        public static Quaternion Euler(float x,float y,float z) { return new Quaternion { degrees=z }; }
    }
    public static class Time { public static float unscaledTime, time; }
    public struct Vector2
    {
        public float x,y; public Vector2(float x,float y) { this.x=x;this.y=y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public Vector3 ToVector3ZisY() { return new Vector3(x,y,y); }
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
        public static int Clamp(int value,int low,int high) { return Math.Max(low,Math.Min(value,high)); }
        public static int Abs(int a) { return Math.Abs(a); }
        public static float Lerp(float a,float b,float f) { return a+(b-a)*Math.Max(0,Math.Min(1,f)); }
    }
}
public static class BraveTime { public static float ScaledTimeSinceStartup; }
public class tk2dSpriteCollectionData { public object[] spriteDefinitions; }
public class tk2dBaseSprite : MonoBehaviour
{
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public bool FlipX,FlipY;
    public float HeightOffGround;
    public Vector2 WorldCenter;
    public GameObject gameObject;
    public Transform transform;
    public Renderer renderer;
    public void SetSprite(int id) { spriteId=id; }
    public void SetSprite(tk2dSpriteCollectionData atlas,int id) { Collection=atlas;spriteId=id; }
    public void UpdateZDepth() { }
    public void AttachRenderer(tk2dBaseSprite other) { throw new NotSupportedException(); }
}
public class AIShooter : MonoBehaviour { }
public class BabyDragunController { }
public class HoveringGunController { }
public class KageBunshinController : MonoBehaviour { public PlayerController Owner; public tk2dBaseSprite sprite; }
public static class ResourceCache { public static object Acquire(string key) { throw new NotSupportedException(); } }
public class SpawnManager
{
    public static bool HasInstance;
    public static SpawnManager Instance;
    public static List<Transform> PoolManager;
    public static GameObject SpawnVFX(GameObject prefab) { throw new NotSupportedException(); }
}
public class tk2dSpriteAnimator : MonoBehaviour { public tk2dSpriteAnimation Library; }
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class SpeculativeRigidbody : MonoBehaviour { public bool CollideWithOthers=true,CollideWithTileMap=true; }
public class PhysicsEngine { public static bool HasInstance=true;public static PhysicsEngine Instance=new PhysicsEngine();public void Deregister(SpeculativeRigidbody b){} }
public class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; public int spriteId; }
public class tk2dSpriteAnimationClip
{
    public enum WrapMode { Loop,Once,Single,RandomFrame,PingPong,LoopSection }
    public tk2dSpriteAnimationFrame[] frames; public float fps; public WrapMode wrapMode; public int loopStart;
}
public class AIActor : UnityEngine.Object { public string EnemyGuid; public GameObject gameObject = new GameObject(); }
public interface IPlayerOrbital { }
public class PlayerOrbital : UnityEngine.Object, IPlayerOrbital { public PlayerOrbitalItem SourceItem; public GameObject gameObject = new GameObject(); }
public class PickupObject : MonoBehaviour
{
    public int PickupObjectId;
    public List<UnityEngine.Object> components=new List<UnityEngine.Object>();
    public T[] GetComponents<T>() where T:class
    { var found=new List<T>();foreach(UnityEngine.Object o in components)if(o is T)found.Add(o as T);return found.ToArray(); }
    public void GetComponents<T>(List<T> results) where T:class
    { results.Clear();foreach(UnityEngine.Object component in components)if(component is T)results.Add((T)(object)component); }
}
public class PassiveItem : PickupObject { }
public class Gun : PickupObject { }
public class GunInventory { public List<Gun> AllGuns=new List<Gun>(); }
public class PlayerOrbitalItem : PassiveItem
{
    public PlayerOrbital OrbitalPrefab;
    public GameObject UpgradeOrbitalPrefab;
    public PlayerOrbitalFollower OrbitalFollowerPrefab;
    public GameObject UpgradeOrbitalFollowerPrefab;
    public bool HasUpgradeSynergy;
    protected GameObject m_extantOrbital;
    protected bool m_synergyUpgradeActive;
    public PlayerOrbitalItem() { PickupObjectId=10; }
    public void Bind(PlayerOrbital orbital,bool upgraded) { m_extantOrbital=orbital.gameObject;m_synergyUpgradeActive=upgraded;orbital.SourceItem=this; }
}
// 原生两条 source-less orbital 出生链的创建者：
//   `decompiled/PlayerOrbitalItem.cs:36` 的静态工厂第四个参数 `sourceItem` 缺省 null；
//   `decompiled/CompanionItem.cs:52-57` 只传三个参数 ⇒ SourceItem 恒为 null；
//   `decompiled/OrbitalSynergyProcessor.cs:37-49` 干脆不碰 SourceItem。
public class CompanionItem : PassiveItem
{
    public bool BabyGoodMimicOrbitalOverridden;
    public PlayerOrbitalItem OverridePlayerOrbitalItem;
    public GameObject ExtantCompanion;
}
public class PlayerOrbitalFollower : MonoBehaviour { public GameObject gameObject; }
public class OrbitalSynergyProcessor : MonoBehaviour
{
    public PlayerOrbital OrbitalPrefab;
    public PlayerOrbitalFollower OrbitalFollowerPrefab;
    protected GameObject m_extantOrbital;
    public void Bind(GameObject orbitalObject,PlayerOrbital prefab) { m_extantOrbital=orbitalObject;OrbitalPrefab=prefab; }
}
public class PlayerController
{
    public List<IPlayerOrbital> orbitals=new List<IPlayerOrbital>();
    public List<PlayerOrbitalFollower> trailOrbitals=new List<PlayerOrbitalFollower>();
    public bool IsGhost;
    public tk2dBaseSprite sprite;
    public List<AIActor> companions=new List<AIActor>();
    public List<PassiveItem> passiveItems=new List<PassiveItem>();
    public GunInventory inventory=new GunInventory();
}
public class GameManager { public static GameManager Instance=new GameManager();public PlayerController PrimaryPlayer=new PlayerController(); }
public static class EnemyDatabase
{
    public static AIActor actor;
    public static AIActor GetOrLoadByGuid(string id) { return actor; }
}
public static class PickupObjectDatabase
{
    public static PlayerOrbitalItem item;
    public static Dictionary<int,object> byId=new Dictionary<int,object>();
    public static object GetById(int id) { object found;if(byId.TryGetValue(id,out found))return found;return item; }
}
namespace EtgMultiplayer
{
    internal sealed partial class CompatPickupWireMap
    {
        internal CompatPickupWireMap()
        {
            foreach(int id in new[]{10,42,43,44,45,51,52,60,61,62,63,64,70,71})
            { toWire.Add(id,id);fromWire.Add(id,id); }
        }
    }
    internal sealed class RemotePresentation { internal Material ghostMaterial; }
    internal sealed class GhostBody { internal tk2dBaseSprite sprite; }
    internal sealed partial class PlayerPresentationRuntime
    {
        private static void ReleaseRemoteHollowPresentation(RemotePresentation state) { }
        internal void CheckOwnerRelease(Action<int> release,Action<bool,string> check)
        {
            foreach(int slot in new[]{2,3})
            {
                hideSince[slot]=slot;
                remotePresentations[slot]=new RemotePresentation();
                lastFlashDamage[slot]=7;
            }
            release(2);
            check(!hideSince.ContainsKey(2),"reconnect releases old hide hysteresis");
            check(hideSince.ContainsKey(3)&&remotePresentations.ContainsKey(3)&&lastFlashDamage.ContainsKey(3),"presentation release preserves other owners");
            check(!remotePresentations.ContainsKey(2)&&!lastFlashDamage.ContainsKey(2),"release body and flash");
        }
    }
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id; public bool Equals(PeerHandle other) { return id==other.id; }
    }
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 133;
        private const uint Magic = 1;
        private class Peer { public int assignedSlot; public uint originBinding=77; public PeerHandle handle; public float lastRx; public int floor=1; }
        private bool IsClient = true, sessionStarted = true;
        private readonly CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
        private byte mySlot = 1;
        private int myFloor=1, hostFloorCounter=1;
        private uint localOriginBinding=88, sessionEpoch=1;
        private uint LocalOriginBinding() { return localOriginBinding; }
        private Guid wireSessionId=Guid.NewGuid();
        private PeerHandle manualPeer;
        private readonly Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
        private readonly Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
        private List<byte[]> sent = new List<byte[]>();
        private bool anchorAvailable=true;
        private static void RestoreRemoteGhostFormMaterial(RemotePresentation state) { state.ghostMaterial=null; }
        private readonly List<string> releases=new List<string>();
        private void ReleaseRemoteOutline(int slot,string reason,bool count) { releases.Add("outline:"+slot+":"+reason+":"+count); }
        private void ReleaseScarfMesh(int slot) { releases.Add("scarf:"+slot); }
        private void SendWorldPacket(byte[] data,PeerHandle h) { sent.Add((byte[])data.Clone()); }
        private void BroadcastWorldPacket(byte[] data) { sent.Add((byte[])data.Clone()); }
        private void LogBoth(string message) { }
        private void LogCompanionEntry(LocalCompanion e,bool s) { }
        private void ReadLocalCompanionState(LocalCompanion e,byte k) { }
        private bool TryCompanionAnchor(int slot,out Vector2 anchor) { anchor=Vector2.zero;return anchorAvailable; }
        private void ReadCompanionProxySettings(CompanionProxy p,GameObject g) {}
        private void LogCompanionProxy(CompanionProxy p) {}
        private System.Collections.IEnumerator RemoveCompanionBodiesAfterScripts(SpeculativeRigidbody[] bodies) { yield return null; }
        private void StartCoroutine(System.Collections.IEnumerator e) {}
        private static bool IsShadowPlayer(PlayerController owner) { throw new NotSupportedException(); }
        private void BuildKnifeProxy(CompanionProxy proxy,int spriteId) { throw new NotSupportedException(); }
        private void DriveClone820(CompanionProxy proxy) { throw new NotSupportedException(); }
        private void RefreshKnifeShields(PlayerController player,long stamp) { }
        private void RefreshCompanionHoverRegistrations(PlayerController player,long stamp) {}
        private void ApplyCompanionHoverRecord(CompanionProxy proxy,byte flags,int gun,int sprite,float aim,float relX,float relY,byte index,byte kind) { throw new NotSupportedException(); }
        private bool TryCompanionHoverAnchor(int slot,out Vector2 root) { root=Vector2.zero;return anchorAvailable; }
        private void DriveCompanionHoverProxy(CompanionProxy proxy,Vector2 root,float dt) {}
        private void ReleasePlayerCosmicBody(int slot) { releases.Add("cosmic:"+slot); }
        private static int checks,failures;
        private static void Check(bool okay,string name) { checks++;if(!okay)failures++;Console.WriteLine((okay?"PASS ":"FAIL ")+name); }
        private static void Case(string name,Action body) { try{body();}catch(Exception e){Check(false,name+" "+e.GetType().Name+": "+e.Message);} }
        private static EtgMultiplayerPlugin Client()
        {
            Time.unscaledTime=10;
            var p=new EtgMultiplayerPlugin();p.remotePlayers[0]=new Peer();return p;
        }
        // ── 夹具：模板与 live 实例必须是**两个对象** ────────────────────────────
        // 把同一个对象既当数据库模板又当持有端实例，同源证明会恒真：运行时重排会同时改到
        // 模板，`CompanionProcessorSlotsMatch` 照样成立，测试就测不出任何东西。
        private static PickupObject RegisterTemplate(PickupObject template,int id)
        {
            template.PickupObjectId=id;
            PickupObjectDatabase.byId[id]=template;
            return template;
        }
        // 照模板克隆一个独立的持有端实例：物品本体字段照抄，processor 逐槽克隆且
        // **prefab 引用保持同一批资源对象**（真机克隆自同一 prefab 就是这样）。
        private static PickupObject LiveClone(PickupObject template)
        {
            PickupObject live;
            var source=template as PlayerOrbitalItem;
            if(source!=null)
            {
                var clone=new PlayerOrbitalItem();
                clone.PickupObjectId=source.PickupObjectId;
                clone.OrbitalPrefab=source.OrbitalPrefab;
                clone.UpgradeOrbitalPrefab=source.UpgradeOrbitalPrefab;
                live=clone;
            }
            else
            {
                var clone=new Gun();
                clone.PickupObjectId=template.PickupObjectId;
                live=clone;
            }
            var processors=template.GetComponents<OrbitalSynergyProcessor>();
            for(int i=0;i<processors.Length;i++)
            {
                var copy=new OrbitalSynergyProcessor();
                copy.OrbitalPrefab=processors[i].OrbitalPrefab;
                copy.OrbitalFollowerPrefab=processors[i].OrbitalFollowerPrefab;
                live.components.Add(copy);
            }
            return live;
        }
        private static OrbitalSynergyProcessor LiveProcessor(PickupObject live,int index)
        {
            return (OrbitalSynergyProcessor)live.components[index];
        }
        private static byte[] State(uint seq,int frame,int floor,uint binding,uint key=1)
        {
            byte[] d=CompanionsForTest.BuildStateForTest(0,ProtocolRevision,1,new uint[]{key},new byte[]{1},
                new byte[]{0},new byte[]{(byte)frame},new byte[]{0},new bool[]{true},new string[]{"known"},new int[]{0});
            BitConverter.GetBytes(seq).CopyTo(d,8);
            if(CompanionsWire.StateHeader>=22){BitConverter.GetBytes(floor).CopyTo(d,12);BitConverter.GetBytes(binding).CopyTo(d,16);}
            return d;
        }
        private static byte[] End(uint seq,uint key=1)
        {
            byte[] d=CompanionsForTest.BuildEndsForTest(0,ProtocolRevision,new uint[]{key});BitConverter.GetBytes(seq).CopyTo(d,8);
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
                Check(!CompanionsWire.IsStateShape(d,ProtocolRevision),"truncated actor record rejected without exception");
            });
            Case("baby handoff ownership",delegate {
                foreach(bool client in new[]{true,false})
                {
                    var peer=Client();peer.IsClient=client;peer.mySlot=(byte)(client?1:0);
                    peer.remotePlayers[2]=new Peer();
                    peer.babyDragunState.babyDragunSession=peer.wireSessionId;
                    peer.babyDragunState.babyDragunEpoch=peer.sessionEpoch;
                    peer.babyDragunState.babyDragunFloor=1;
                    peer.babyDragunState.babyDragunClient=client;
                    peer.babyDragunLives.Add(new BabyDragunLife{ownerSlot=2,ownerBinding=77,companionKey=1});
                    byte[] converted=State(1,1,1,77);converted[5]=2;
                    peer.HandleCompanionState(converted);
                    Check(peer.companionCursors.ContainsKey(2)&&!peer.companionProxies.ContainsKey(2),"F4 transferred key stays retired client="+client);
                    byte[] other=State(2,1,1,77,2);other[5]=2;
                    peer.HandleCompanionState(other);
                    Check(peer.companionProxies[2].ContainsKey(2),"another companion key is unaffected by F4");
                    peer.remotePlayers[2]=new Peer{originBinding=99};
                    byte[] replacement=State(1,1,1,99);replacement[5]=2;
                    peer.HandleCompanionState(replacement);
                    Check(peer.companionProxies[2].ContainsKey(1),"old F4 ownership never suppresses a replacement binding");
                }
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
                GameObject go;Check(p.TryResolveCompanionPrefab(2,"",10,"i",out go)&&go==PickupObjectDatabase.item.OrbitalPrefab.gameObject,"base resource stays base");
                Check(p.TryResolveCompanionPrefab(3,"",10,"i",out go)&&go==PickupObjectDatabase.item.UpgradeOrbitalPrefab,"upgrade resolves distinct resource");
                EnemyDatabase.actor=null;Check(!p.TryResolveCompanionPrefab(1,"late",0,"",out go),"missing resource absent");
                Time.unscaledTime+=2;EnemyDatabase.actor=new AIActor();
                Check(p.TryResolveCompanionPrefab(1,"late",0,"",out go),"late catalog can retry");
            });
            Case("native upgrade selection",delegate {
                var p=Client();var player=GameManager.Instance.PrimaryPlayer=new PlayerController();
                // 模板/live 分离：live 实例必须有一具真实的升级预制体，数据库模板也要登记同一具
                // （同一批资源对象，真机克隆自同一 prefab 就是这样）。少了这一步，"原生那一具"
                // 与"对端按旧 4 字节解出的那一具"就不再可比，用例测不到任何东西。
                PickupObjectDatabase.byId.Clear();
                var source=new PlayerOrbitalItem();source.UpgradeOrbitalPrefab=new GameObject();
                var sourceTemplate=new PlayerOrbitalItem();
                sourceTemplate.UpgradeOrbitalPrefab=source.UpgradeOrbitalPrefab;
                RegisterTemplate(sourceTemplate,source.PickupObjectId);
                var orbital=new PlayerOrbital();source.Bind(orbital,true);player.orbitals.Add(orbital);
                p.RefreshLocalCompanions();Check(p.companionLocalLive[0].kind==3,"actual upgraded instance selects kind3");
                var baseOrbital=new PlayerOrbital();source.Bind(baseOrbital,false);player.orbitals.Clear();player.orbitals.Add(baseOrbital);
                p.RefreshLocalCompanions();Check(p.companionLocalLive.Count==1&&p.companionLocalLive[0].kind==2,"base replacement returns to kind2");
                var unowned=new PlayerOrbital();player.orbitals.Clear();player.orbitals.Add(unowned);
                p.RefreshLocalCompanions();Check(p.companionLocalLive.Count==0,"source-less orbital remains explicit exception");
            });
            // 原生 source-less 出生链 A：`OrbitalSynergyProcessor.CreateOrbital`
            // （`decompiled/OrbitalSynergyProcessor.cs:37-49`）直接 Instantiate 后
            // `GetComponent<PlayerOrbital>().Initialize(owner)`，**从不写 SourceItem**
            // ⇒ 该 orbital 永久合法地 `SourceItem == null`，且经
            // `PlayerOrbital.Initialize`（`decompiled/PlayerOrbital.cs:134`）进入 `player.orbitals`。
            Case("source-less synergy owner",delegate {
                var p=Client();var player=GameManager.Instance.PrimaryPlayer=new PlayerController();
                var orbital=new PlayerOrbital();var host=new Gun();host.PickupObjectId=42;
                var processor=new OrbitalSynergyProcessor();
                processor.Bind(orbital.gameObject,new PlayerOrbital());
                host.components.Add(processor);player.inventory.AllGuns.Add(host);player.orbitals.Add(orbital);
                // 数据库模板登记的是**同一个**实例 ⇒ 同源证明成立，且接收端的旧 4 字节路径
                // 在本机复算出的正是同一具预制体 ⇒ 这条身份用旧形式就能精确表达。
                PickupObjectDatabase.byId[42]=host;
                p.RefreshLocalCompanions();
                Check(p.companionLocalLive.Count==1&&p.companionLocalLive[0].kind==2
                    &&p.companionLocalLive[0].itemId==42,"synergy-owned orbital publishes its creating item id");
                int defItemId;string defVariant;
                Check(CompanionsWire.OrbitalDefinition(p.companionLocalLive[0].definition,0,
                    p.companionLocalLive[0].definitionLength,out defItemId,out defVariant)
                    &&defItemId==42&&defVariant=="",
                    "a provably unique creator ships the legacy 4-byte form old peers can still read");
                Check(p.companionLocalLive[0].guid=="",
                    "the exactness proof gates which form goes on the wire");
                Check(ReferenceEquals(p.companionLocalLive[0].target,orbital),"capture keeps the native instance identity");
                // 扩展开关打开时同一个创建点改用精确槽位形式 —— 两种形态都必须能量出来，
                // 否则"开关关着"与"代码坏了"在结果上分不开。
                bool extendedWasEnabled=EtgMultiplayerPlugin.companionExtendedVariantWireEnabled;
                EtgMultiplayerPlugin.companionExtendedVariantWireEnabled=true;
                try {
                    var q=Client();var qPlayer=GameManager.Instance.PrimaryPlayer=new PlayerController();
                    var qOrbital=new PlayerOrbital();
                    // 模板与 live 是**两个对象**：模板挂两个 prefab 不同的 processor，
                    // live 照模板克隆后只把**第二个**绑到 orbital 上。旧 4 字节形式在模板上解出的
                    // 是第一个 ⇒ 与原生命中不是同一具 ⇒ 只有精确槽位能表达这个创建点。
                    var template=new Gun();
                    var slot0=new OrbitalSynergyProcessor();slot0.OrbitalPrefab=new PlayerOrbital();
                    var slot1=new OrbitalSynergyProcessor();slot1.OrbitalPrefab=new PlayerOrbital();
                    template.components.Add(slot0);template.components.Add(slot1);
                    RegisterTemplate(template,42);
                    var live=(Gun)LiveClone(template);
                    LiveProcessor(live,1).Bind(qOrbital.gameObject,slot1.OrbitalPrefab);
                    qPlayer.inventory.AllGuns.Add(live);qPlayer.orbitals.Add(qOrbital);
                    q.RefreshLocalCompanions();
                    Check(q.companionLocalLive.Count==1&&q.companionLocalLive[0].guid=="p1",
                        "an item with two divergent creation points publishes the exact slot when the switch is on");
                    Check(q.companionLocalLive[0].itemId==42,
                        "the published identity still names the creating item");
                } finally { EtgMultiplayerPlugin.companionExtendedVariantWireEnabled=extendedWasEnabled; }
                PickupObjectDatabase.byId.Clear();
            });
            // 链 B：`CompanionItem.CreateCompanion` 的 Baby Good Mimic override 分支
            // （`decompiled/CompanionItem.cs:52-57`，由
            // `decompiled/CompanionController.cs:485-486` 置位）只传三个参数，
            // `PlayerOrbitalItem.CreateOrbital`（`decompiled/PlayerOrbitalItem.cs:36`）
            // 的 `sourceItem` 吃缺省 null ⇒ 同样 legitimately source-less。
            Case("source-less mimic override owner",delegate {
                var p=Client();var player=GameManager.Instance.PrimaryPlayer=new PlayerController();
                var orbital=new PlayerOrbital();
                var mimicked=new PlayerOrbitalItem();mimicked.PickupObjectId=43;
                var companion=new CompanionItem();
                companion.BabyGoodMimicOrbitalOverridden=true;
                companion.OverridePlayerOrbitalItem=mimicked;
                companion.ExtantCompanion=orbital.gameObject;
                player.passiveItems.Add(companion);player.orbitals.Add(orbital);
                PickupObjectDatabase.byId[43]=mimicked;
                p.RefreshLocalCompanions();
                Check(p.companionLocalLive.Count==1&&p.companionLocalLive[0].itemId==43
                    &&p.companionLocalLive[0].guid=="",
                    "mimic override binds the mimicked item id through the native ExtantCompanion reference");
                // 下面两格覆盖链 B 的**两种不同源判定**，注意它们都已随产品判据更新：
                //   (b) 原生那一具**就是**模板那一具 ⇒ 发**空变体**（旧 4 字节形式），新旧两端同解；
                //   (c) 原生那一具与模板那一具**不同源** ⇒ `"i"` 携带不了它（远端仍按 id 取模板那一具）
                //       ⇒ **不许上线**（计 unpublishable），而不是发个 `"i"` 赌一把。
                // 「不同源也能靠 `"i"` 成功」是**已废弃**的旧假设，见紧随其后的 (c) 负控。
                bool extendedWasEnabled=EtgMultiplayerPlugin.companionExtendedVariantWireEnabled;
                EtgMultiplayerPlugin.companionExtendedVariantWireEnabled=true;
                try {
                    var b=Client();var bPlayer=GameManager.Instance.PrimaryPlayer=new PlayerController();
                    var bOrbital=new PlayerOrbital();
                    var bDecoy=new PlayerOrbitalItem();bDecoy.PickupObjectId=44;bDecoy.OrbitalPrefab=new PlayerOrbital();
                    RegisterTemplate(bDecoy,44);
                    // 原生那一具**就是**模板那一具 ⇒ 本机复算与接收端旧 4 字节路径解出**同一具**
                    // ⇒ 发空变体（4 字节），新旧两端都读得懂且还原同一个对象。此时**不需要** `"i"`：
                    // `CompanionDecideVariant` 在 `ReferenceEquals` 成立时直接 `variant=""` 返回 true。
                    var bMimicked=new PlayerOrbitalItem();bMimicked.PickupObjectId=44;
                    bMimicked.OrbitalPrefab=bDecoy.OrbitalPrefab;
                    var bCompanion=new CompanionItem();
                    bCompanion.BabyGoodMimicOrbitalOverridden=true;
                    bCompanion.OverridePlayerOrbitalItem=bMimicked;
                    bCompanion.ExtantCompanion=bOrbital.gameObject;
                    bPlayer.passiveItems.Add(bCompanion);bPlayer.orbitals.Add(bOrbital);
                    b.RefreshLocalCompanions();
                    Check(b.companionLocalLive.Count==1&&b.companionLocalLive[0].itemId==44
                        &&b.companionLocalLive[0].guid=="",
                        "a mimic creator whose native prefab is the template prefab publishes the legacy 4-byte form");
                    // **整条链**：发送端实际编码出的定义 -> 定义解码 -> 生产解析器 -> 最终预制体。
                    var bWire=b.companionLocalLive[0];
                    Check(bWire.definition!=null&&bWire.definitionLength==4,
                        "the agreed identity really travels as the legacy 4-byte definition");
                    int bItemId;string bVariant;
                    Check(CompanionsWire.OrbitalDefinition(bWire.definition,0,bWire.definitionLength,
                            out bItemId,out bVariant)&&bItemId==44&&bVariant=="",
                        "the wire definition decodes back to the creating item id with no extra variant");
                    var bReceiver=Client();GameObject bResolved=null;
                    Check(bReceiver.TryResolveCompanionPrefab(2,bVariant,bItemId,bVariant,out bResolved)
                        &&ReferenceEquals(bResolved,bDecoy.OrbitalPrefab.gameObject),
                        "the legacy form resolves to the very same prefab the creator used");
                    PickupObjectDatabase.byId.Clear();
                    // 原生那一具与模板那一具**不同源** ⇒ `"i"` 携带不了它，远端会画成另一个对象
                    // ⇒ 不许上线（unpublishable），而不是发个 `"i"` 赌一把。
                    var c=Client();var cPlayer=GameManager.Instance.PrimaryPlayer=new PlayerController();
                    var cOrbital=new PlayerOrbital();
                    var cDecoy=new PlayerOrbitalItem();cDecoy.PickupObjectId=45;cDecoy.OrbitalPrefab=new PlayerOrbital();
                    RegisterTemplate(cDecoy,45);
                    var cMimicked=new PlayerOrbitalItem();cMimicked.PickupObjectId=45;
                    cMimicked.OrbitalPrefab=new PlayerOrbital();
                    var cCompanion=new CompanionItem();
                    cCompanion.BabyGoodMimicOrbitalOverridden=true;
                    cCompanion.OverridePlayerOrbitalItem=cMimicked;
                    cCompanion.ExtantCompanion=cOrbital.gameObject;
                    cPlayer.passiveItems.Add(cCompanion);cPlayer.orbitals.Add(cOrbital);
                    c.RefreshLocalCompanions();
                    Check(c.companionLocalLive.Count==0&&c.companionVariantUnpublishable==1,
                        "an item-owned creator whose native prefab differs from the template is withheld, not published as i");
                } finally { EtgMultiplayerPlugin.companionExtendedVariantWireEnabled=extendedWasEnabled; }
                PickupObjectDatabase.byId.Clear();
                // 模板与实例不同源（模板不是那个 PlayerOrbitalItem）⇒ 证明不了"对端会解出同一具"
                // ⇒ **不上线**，而不是退回旧形式赌一把。
                // 模板与实例不同源：数据库模板是**另一个** `PlayerOrbitalItem`，它的预制体与原生
                // 那一具**不是同一个对象** ⇒ 对端按旧 4 字节形式会解出另一具 ⇒ 证明不了"两端同一具"
                // ⇒ **不上线**，而不是退回旧形式赌一把（这正是"模板/live 分离"要测的负控）。
                var decoy=new PlayerOrbitalItem();decoy.PickupObjectId=43;decoy.OrbitalPrefab=new PlayerOrbital();
                PickupObjectDatabase.byId[43]=decoy;
                var q=Client();var qPlayer=GameManager.Instance.PrimaryPlayer=new PlayerController();
                var qOrbital=new PlayerOrbital();
                var qMimicked=new PlayerOrbitalItem();qMimicked.PickupObjectId=43;
                qMimicked.OrbitalPrefab=new PlayerOrbital();
                var qCompanion=new CompanionItem();
                qCompanion.BabyGoodMimicOrbitalOverridden=true;
                qCompanion.OverridePlayerOrbitalItem=qMimicked;
                qCompanion.ExtantCompanion=qOrbital.gameObject;
                qPlayer.passiveItems.Add(qCompanion);qPlayer.orbitals.Add(qOrbital);
                q.RefreshLocalCompanions();
                Check(q.companionLocalLive.Count==0&&q.companionVariantUnpublishable==1,
                    "an identity whose creator cannot be reproduced on the remote end is withheld, not degraded"
                    +" [live="+q.companionLocalLive.Count+" unpublishable="+q.companionVariantUnpublishable
                    +" skippedId="+q.companionSkippedUnidentified
                    +" prefab="+(qMimicked.OrbitalPrefab==null?"null":"set")+"]");
                PickupObjectDatabase.byId.Clear();
            });
            // 负控：**没有任何原生创建者证据**的 source-less orbital 仍必须显式跳过。
            // 身份只能来自原生实例引用比对，不能猜一个主人。
            Case("source-less without creator",delegate {
                var p=Client();var player=GameManager.Instance.PrimaryPlayer=new PlayerController();
                var orphan=new PlayerOrbital();
                var owned=new PlayerOrbital();var item=new PlayerOrbitalItem();item.PickupObjectId=44;item.Bind(owned,false);
                player.orbitals.Add(orphan);player.orbitals.Add(owned);
                PickupObjectDatabase.byId[44]=item;
                p.RefreshLocalCompanions();
                Check(p.companionLocalLive.Count==1&&p.companionLocalLive[0].itemId==44,
                    "only the creator-bound orbital reaches the table");
                Check(p.companionSkippedUnidentified==1,"creator-less orbital stays an explicit exception");
                Check(!ReferenceEquals(p.companionLocalLive[0].target,orphan),
                    "the orphan cannot borrow a sibling identity");
                PickupObjectDatabase.byId.Clear();
            });
            // 接收端：创建者 id 未必是 `PlayerOrbitalItem`（链 A 的创建者是枪/道具），
            // 所以还原必须同时认 `OrbitalSynergyProcessor.OrbitalPrefab`
            // —— 与原生 `CreateOrbital` 用的是同一个字段。
            Case("source-less receiver resolver",delegate {
                var p=Client();GameObject prefab;
                var host=new Gun();host.PickupObjectId=42;
                var processor=new OrbitalSynergyProcessor();processor.OrbitalPrefab=new PlayerOrbital();
                host.components.Add(processor);PickupObjectDatabase.byId[42]=host;
                Check(p.TryResolveCompanionPrefab(2,"",42,"p0",out prefab)
                    &&ReferenceEquals(prefab,processor.OrbitalPrefab.gameObject),
                    "receiver resolves the synergy orbital prefab from the exact creator slot");
                var plain=new Gun();plain.PickupObjectId=45;PickupObjectDatabase.byId[45]=plain;
                Check(!p.TryResolveCompanionPrefab(2,"",45,"p0",out prefab),
                    "a non-orbital item without a synergy processor stays unresolved");
                // 空变体 = **已知的旧发送端**（只带物品 id），按历史规则回退；这与"未知创建点"
                // 是两件事：后者必须拒绝，见 `unknown creator variant` 那组用例。
                Check(p.TryResolveCompanionPrefab(2,"",42,"",out prefab)
                    &&ReferenceEquals(prefab,processor.OrbitalPrefab.gameObject),
                    "an empty variant keeps the legacy fallback for an old sender");
                PickupObjectDatabase.byId.Clear();
            });
            // 端到端：真实 capture → wire → 远端创建 / 续期 / 回收，三段都要成立。
            Case("source-less full chain",delegate {
                var host=Client();host.mySlot=2;
                var owner=GameManager.Instance.PrimaryPlayer=new PlayerController();
                var orbital=new PlayerOrbital();var gun=new Gun();gun.PickupObjectId=42;
                var processor=new OrbitalSynergyProcessor();
                processor.Bind(orbital.gameObject,new PlayerOrbital());
                gun.components.Add(processor);owner.inventory.AllGuns.Add(gun);owner.orbitals.Add(orbital);
                PickupObjectDatabase.byId[42]=gun;
                host.RefreshLocalCompanions();host.SendCompanionState();
                byte[] state=host.sent[host.sent.Count-1];
                Check(CompanionsWire.IsStateShape(state,ProtocolRevision)&&state[5]==2&&state[6]==1,
                    "source-less capture leaves the owner as a valid full table");
                uint key=host.companionLocalLive[0].key;
                var receiver=Client();
                receiver.remotePlayers[2]=new Peer{originBinding=88,floor=1};
                receiver.HandleCompanionState(state);
                Check(receiver.companionProxies.ContainsKey(2)&&receiver.companionProxies[2].ContainsKey(key),
                    "remote end creates the source-less orbital identity");
                Check(receiver.companionProxies[2][key].go!=null&&receiver.companionProxies[2][key].itemId==42,
                    "remote end actually constructs the native prefab");
                Check(receiver.companionProxies[2][key].variant=="",
                    "the provably unique creator slot survives capture -> wire -> remote construction");
                Time.unscaledTime=11;host.SendCompanionState();
                receiver.HandleCompanionState(host.sent[host.sent.Count-1]);
                Check(receiver.companionProxies[2][key].lastStateAt==11,
                    "renewal refreshes the same key without rebuilding identity");
                host.companionRemovedKeys.Add(key);host.SendCompanionEnds();
                receiver.HandleCompanionEnds(host.sent[host.sent.Count-1]);
                Check(!receiver.companionProxies.ContainsKey(2),
                    "explicit end recycles the source-less proxy");
                PickupObjectDatabase.byId.Clear();
            });
            // 合法 "p1" 的**完整接收链**正控：模板/live 独立，走产品**默认**开关
            // `RefreshLocalCompanions -> SendCompanionState -> HandleCompanionState` 才构造代理，
            // 而不是拿变体直接调解析器；构造出来的对象必须是**第二槽**那一具，第一槽不得顶替。
            Case("legal p1 survives the full receive chain on the product default",delegate {
                var host=Client();host.mySlot=2;
                var owner=GameManager.Instance.PrimaryPlayer=new PlayerController();
                PickupObjectDatabase.byId.Clear();
                var template=new Gun();
                var t0=new OrbitalSynergyProcessor();t0.OrbitalPrefab=new PlayerOrbital();
                var t1=new OrbitalSynergyProcessor();t1.OrbitalPrefab=new PlayerOrbital();
                template.components.Add(t0);template.components.Add(t1);
                RegisterTemplate(template,60);
                var gun=(Gun)LiveClone(template);
                var orbital=new PlayerOrbital();
                LiveProcessor(gun,1).Bind(orbital.gameObject,t1.OrbitalPrefab);
                owner.inventory.AllGuns.Add(gun);owner.orbitals.Add(orbital);
                Check(EtgMultiplayerPlugin.companionExtendedVariantWireEnabled,
                    "the product default enables the extended form at protocol "+ProtocolRevision);
                host.RefreshLocalCompanions();
                Check(host.companionLocalLive.Count==1&&host.companionLocalLive[0].itemId==60
                    &&host.companionLocalLive[0].guid=="p1",
                    "the legal second slot is published with no manual switch");
                host.SendCompanionState();
                byte[] state=host.sent[host.sent.Count-1];
                Check(CompanionsWire.IsStateShape(state,ProtocolRevision),
                    "the legal p1 table is a valid full state");
                uint key=host.companionLocalLive[0].key;
                var receiver=Client();
                receiver.remotePlayers[2]=new Peer{originBinding=88,floor=1};
                receiver.HandleCompanionState(state);
                Check(receiver.companionProxies.ContainsKey(2)&&receiver.companionProxies[2].ContainsKey(key),
                    "the receive chain creates the legal p1 proxy");
                Check(receiver.companionProxies[2][key].variant=="p1",
                    "the receive chain keeps the exact creator slot");
                Check(receiver.companionProxies[2][key].go!=null
                    &&ReferenceEquals(receiver.companionProxies[2][key].go,t1.OrbitalPrefab.gameObject),
                    "the constructed object is the owning slot's prefab");
                Check(!ReferenceEquals(receiver.companionProxies[2][key].go,t0.OrbitalPrefab.gameObject),
                    "the first slot never substitutes for the owning one");
                Time.unscaledTime=11;host.SendCompanionState();
                receiver.HandleCompanionState(host.sent[host.sent.Count-1]);
                Check(receiver.companionProxies[2][key].lastStateAt==11,
                    "renewal refreshes the legal p1 proxy without rebuilding identity");
                var current=receiver.companionProxies[2][key];
                byte[] invalid=CompanionsForTest.BuildStateForTest(2,ProtocolRevision,1,new[]{key},new byte[]{2},
                    new byte[]{0},new byte[]{0},new byte[]{0},new bool[]{true},new string[]{""},new int[]{999});
                ProjectileWire.WriteUInt32(invalid,8,++host.companionSequence);
                ProjectileWire.WriteUInt32(invalid,16,host.localOriginBinding);
                Check(CompanionsWire.IsStateShape(invalid,ProtocolRevision),"unknown pickup is structurally valid");
                receiver.HandleCompanionState(invalid);
                Check(receiver.companionStateRejected==1&&ReferenceEquals(current,receiver.companionProxies[2][key])
                    &&current.itemId==60&&ReferenceEquals(current.go,t1.OrbitalPrefab.gameObject)&&!current.go.destroyed,
                    "unknown pickup cannot replace or destroy a live owner");
                host.companionRemovedKeys.Add(key);host.SendCompanionEnds();
                receiver.HandleCompanionEnds(host.sent[host.sent.Count-1]);
                Check(!receiver.companionProxies.ContainsKey(2),
                    "the legal p1 proxy is recycled on explicit end");
                PickupObjectDatabase.byId.Clear();
            });
            // ── 创建点变体：多 processor / 本体冲突 / 错实例 / 未知变体 ──────────────
            // `OrbitalSynergyProcessor.OrbitalPrefab`（`decompiled/OrbitalSynergyProcessor.cs:11`）
            // 是**每个 processor 各一份**的。同一件物品挂两个、各带不同预制体时，只传物品 id 的
            // 接收端只能"挑第一个非空的" ⇒ 第二具真实可见的环绕体被重建成第一具的预制体 ——
            // 那是把可见对象同步成了**错误实例**。变体标记就是为此上线的。
            Case("multi-processor slot is captured exactly",delegate {
                var p=Client();var player=GameManager.Instance.PrimaryPlayer=new PlayerController();
                var orbital=new PlayerOrbital();var host=new Gun();host.PickupObjectId=60;
                var first=new OrbitalSynergyProcessor();first.OrbitalPrefab=new PlayerOrbital();
                var second=new OrbitalSynergyProcessor();second.OrbitalPrefab=new PlayerOrbital();
                host.components.Add(first);host.components.Add(second);
                second.Bind(orbital.gameObject,second.OrbitalPrefab);
                player.inventory.AllGuns.Add(host);player.orbitals.Add(orbital);
                PickupObjectDatabase.byId[60]=host;
                // 旧 4 字节形式在这件物品上解出的是**第一个**非空 processor，而命中的是第二个
                // ⇒ 两者不是同一具 ⇒ 旧形式会画错。放行开关没开时，这条身份的唯一正确处置是
                // **不上线**（计数可见），而不是退回旧形式让对端挑一个别的可见对象顶上。
                // 不能再依赖别处泄漏下来的 false 来冒充"默认关闭"。
                bool extendedWasEnabled=EtgMultiplayerPlugin.companionExtendedVariantWireEnabled;
                EtgMultiplayerPlugin.companionExtendedVariantWireEnabled=false;
                p.RefreshLocalCompanions();
                Check(p.companionLocalLive.Count==0&&p.companionVariantUnpublishable==1,
                    "a creator the legacy form cannot reproduce is withheld instead of mis-drawn");
                EtgMultiplayerPlugin.companionExtendedVariantWireEnabled=true;
                try {
                    p.RefreshLocalCompanions();
                    Check(p.companionLocalLive.Count==1&&p.companionLocalLive[0].itemId==60
                        &&p.companionLocalLive[0].guid=="p1",
                        "capture publishes the slot that actually owns the native instance");
                } finally { EtgMultiplayerPlugin.companionExtendedVariantWireEnabled=extendedWasEnabled; }
                var receiver=Client();GameObject prefab;
                Check(receiver.TryResolveCompanionPrefab(2,"",60,"p1",out prefab)
                    &&ReferenceEquals(prefab,second.OrbitalPrefab.gameObject),
                    "the remote end builds the owning slot's prefab, not the first one");
                Check(receiver.TryResolveCompanionPrefab(2,"",60,"p0",out prefab)
                    &&ReferenceEquals(prefab,first.OrbitalPrefab.gameObject),
                    "the sibling slot resolves to its own prefab (no cross-slot bleed)");
                PickupObjectDatabase.byId.Clear();
            });
            // 本体与 processor 冲突：物品**同时**是 `PlayerOrbitalItem` 又挂着 processor。
            // 旧规则"物品是 PlayerOrbitalItem 就用它的"在链 A 上正好选错。
            Case("item-owned variant never falls through to a processor",delegate {
                var p=Client();GameObject prefab;
                var item=new PlayerOrbitalItem();item.PickupObjectId=61;
                item.OrbitalPrefab=new PlayerOrbital();
                var processor=new OrbitalSynergyProcessor();processor.OrbitalPrefab=new PlayerOrbital();
                item.components.Add(processor);PickupObjectDatabase.byId[61]=item;
                Check(p.TryResolveCompanionPrefab(2,"",61,"i",out prefab)
                    &&ReferenceEquals(prefab,item.OrbitalPrefab.gameObject),
                    "the item-owned variant resolves the item prefab even when a processor shares the object");
                Check(p.TryResolveCompanionPrefab(2,"",61,"p0",out prefab)
                    &&ReferenceEquals(prefab,processor.OrbitalPrefab.gameObject),
                    "the processor variant resolves the processor prefab on the same object");
                var gun=new Gun();gun.PickupObjectId=62;gun.components.Add(processor);
                PickupObjectDatabase.byId[62]=gun;
                Check(!p.TryResolveCompanionPrefab(2,"",62,"i",out prefab),
                    "an item-owned variant on a non PlayerOrbitalItem is refused, never rerouted to a processor");
                PickupObjectDatabase.byId.Clear();
            });
            // 错实例：槽位不存在 / 那个槽位自己没有 `OrbitalPrefab`（原生会走 `OrbitalFollowerPrefab`，
            // 产出的不是 `PlayerOrbital`，压根不在持有端的 `orbitals` 里）⇒ 一律不还原。
            // **绝不能**回落到"挑一个非空的"：那正是静默换成另一具可见对象。
            Case("exact slot without a prefab stays unresolved",delegate {
                var p=Client();GameObject prefab;
                var host=new Gun();host.PickupObjectId=64;
                var followerOnly=new OrbitalSynergyProcessor();
                var real=new OrbitalSynergyProcessor();real.OrbitalPrefab=new PlayerOrbital();
                host.components.Add(followerOnly);host.components.Add(real);
                PickupObjectDatabase.byId[64]=host;
                Check(!p.TryResolveCompanionPrefab(2,"",64,"p0",out prefab),
                    "a slot without OrbitalPrefab is refused instead of borrowing the next slot");
                Check(!p.TryResolveCompanionPrefab(2,"",64,"p9",out prefab),
                    "an out-of-range slot is refused instead of falling back");
                Check(p.TryResolveCompanionPrefab(2,"",64,"p1",out prefab)
                    &&ReferenceEquals(prefab,real.OrbitalPrefab.gameObject),
                    "the slot that does own a prefab still resolves");
                PickupObjectDatabase.byId.Clear();
            });
            // 未知创建点：**不猜**。空串是"已知的旧发送端"，与这里的"看不懂的标记"是两件事。
            Case("unknown creator variant is refused, not rerouted",delegate {
                var p=Client();GameObject prefab;
                var host=new Gun();host.PickupObjectId=63;
                var processor=new OrbitalSynergyProcessor();processor.OrbitalPrefab=new PlayerOrbital();
                host.components.Add(processor);PickupObjectDatabase.byId[63]=host;
                string[] bad=new string[]{"x","p","pX","q0","p1x"};
                for (int i=0;i<bad.Length;i++)
                    Check(!p.TryResolveCompanionPrefab(2,"",63,bad[i],out prefab),
                        "illegal variant '"+bad[i]+"' is refused instead of picking another prefab");
                Check(p.companionVariantRejected==bad.Length,
                    "every refusal is counted instead of silently selecting a prefab");
                Check(p.TryResolveCompanionPrefab(2,"",63,"",out prefab)
                    &&ReferenceEquals(prefab,processor.OrbitalPrefab.gameObject),
                    "an empty variant is legacy, not unknown, and still resolves");
                PickupObjectDatabase.byId.Clear();
            });
            // 变体是 wire 的一部分：形状闸门、唯一解析器、新旧两种定义长度都要同时成立。
            Case("wire carries and gates the creator variant",delegate {
                uint[] keys=new uint[]{7};byte[] kinds=new byte[]{2};byte[] clips=new byte[]{0};
                byte[] frames=new byte[]{0};byte[] angles=new byte[]{0};bool[] wants=new bool[]{true};
                string[] guids=new string[]{null};int[] ids=new int[]{42};
                byte[] state=CompanionsForTest.BuildStateForTest(0,ProtocolRevision,1,keys,kinds,clips,frames,angles,wants,
                    guids,ids,new string[]{"p1"});
                Check(CompanionsWire.IsStateShape(state,ProtocolRevision),
                    "a variant-bearing table is still a valid full state");
                uint key;byte kind;int clip,frame,angle,itemId;string guid,variant;
                Check(CompanionsForTest.StateEntry(state,0,out key,out kind,out clip,out frame,out angle,out guid,
                    out itemId,out variant)&&itemId==42&&variant=="p1",
                    "the variant round-trips through the one shared record parser");
                byte[] control=CompanionsForTest.BuildStateForTest(0,ProtocolRevision,1,keys,kinds,clips,frames,angles,wants,
                    guids,ids,new string[]{"p\u0001"});
                Check(!CompanionsWire.IsStateShape(control,ProtocolRevision),
                    "a control byte in the variant is rejected by the shape gate");
                byte[] overlong=CompanionsForTest.BuildStateForTest(0,ProtocolRevision,1,keys,kinds,clips,frames,angles,wants,
                    guids,ids,new string[]{"p123456789"});
                Check(!CompanionsWire.IsStateShape(overlong,ProtocolRevision),
                    "an over-long variant is rejected by the shape gate");
                Check(CompanionsWire.IsStateShape(CompanionsForTest.BuildStateForTest(0,ProtocolRevision,1,keys,kinds,clips,
                    frames,angles,wants,guids,ids),ProtocolRevision),
                    "a legacy 4-byte orbital definition is still accepted");
            });
            // 发送端：同一具 orbital 的创建者从一把枪换成另一把枪 —— 整条身份（物品 id + 槽位）
            // 都要跟着活的创建者走，旧身份必须退役，不能沿用。
            Case("creator swap republishes the whole identity",delegate {
                var p=Client();var player=GameManager.Instance.PrimaryPlayer=new PlayerController();
                var orbital=new PlayerOrbital();
                // 两把枪各自「模板 + live 克隆」两份对象：模板两个槽（旧 4 字节形式在模板上解出第 0 个），
                // live 只把**第 1 个**绑到这具 orbital 上 ⇒ 只有精确槽位能表达真实创建点。
                PickupObjectDatabase.byId.Clear();
                var firstTemplate=new Gun();
                var f0=new OrbitalSynergyProcessor();f0.OrbitalPrefab=new PlayerOrbital();
                var f1=new OrbitalSynergyProcessor();f1.OrbitalPrefab=new PlayerOrbital();
                firstTemplate.components.Add(f0);firstTemplate.components.Add(f1);
                RegisterTemplate(firstTemplate,70);
                var firstHost=(Gun)LiveClone(firstTemplate);
                LiveProcessor(firstHost,1).Bind(orbital.gameObject,f1.OrbitalPrefab);
                player.inventory.AllGuns.Add(firstHost);
                var secondTemplate=new Gun();
                var s0=new OrbitalSynergyProcessor();s0.OrbitalPrefab=new PlayerOrbital();
                var s1=new OrbitalSynergyProcessor();s1.OrbitalPrefab=new PlayerOrbital();
                secondTemplate.components.Add(s0);secondTemplate.components.Add(s1);
                RegisterTemplate(secondTemplate,71);
                var secondHost=(Gun)LiveClone(secondTemplate);
                LiveProcessor(secondHost,1).Bind(orbital.gameObject,s1.OrbitalPrefab);
                player.inventory.AllGuns.Add(secondHost);
                player.orbitals.Add(orbital);
                bool extendedWasEnabled=EtgMultiplayerPlugin.companionExtendedVariantWireEnabled;
                EtgMultiplayerPlugin.companionExtendedVariantWireEnabled=true;
                try {
                    p.RefreshLocalCompanions();
                    Check(p.companionLocalLive.Count==1&&p.companionLocalLive[0].itemId==70
                        &&p.companionLocalLive[0].guid=="p1","the live creator wins and its slot is published");
                    player.inventory.AllGuns.RemoveAt(0);
                    p.RefreshLocalCompanions();
                    Check(p.companionLocalLive.Count==1&&p.companionLocalLive[0].itemId==71
                        &&p.companionLocalLive[0].guid=="p1",
                        "the identity follows the live creator instead of the stale one");
                    Check(p.companionRemovedKeys.Count==1,"the stale identity is retired, not carried over");
                } finally { EtgMultiplayerPlugin.companionExtendedVariantWireEnabled=extendedWasEnabled; }
                PickupObjectDatabase.byId.Clear();
            });
            // 端到端负控：真实 capture → 真的通过形状闸门 → 接收端**拒绝**未知创建点。
            // 只在变体字节上做等长改写，所以闸门放过它，拒绝必须来自解析器本身。
            Case("remote end refuses an unknown creator end to end",delegate {
                var host=Client();host.mySlot=2;
                var owner=GameManager.Instance.PrimaryPlayer=new PlayerController();
                var orbital=new PlayerOrbital();
                // 模板两个槽、live 绑第 1 个 ⇒ 真实创建点是 "p1"（2 字节尾），
                // 才能在每个字节上做等长改写而**不改变定义长度**。
                PickupObjectDatabase.byId.Clear();
                var template=new Gun();
                var t0=new OrbitalSynergyProcessor();t0.OrbitalPrefab=new PlayerOrbital();
                var t1=new OrbitalSynergyProcessor();t1.OrbitalPrefab=new PlayerOrbital();
                template.components.Add(t0);template.components.Add(t1);
                RegisterTemplate(template,42);
                var gun=(Gun)LiveClone(template);
                LiveProcessor(gun,1).Bind(orbital.gameObject,t1.OrbitalPrefab);
                owner.inventory.AllGuns.Add(gun);owner.orbitals.Add(orbital);
                bool extendedWasEnabled=EtgMultiplayerPlugin.companionExtendedVariantWireEnabled;
                EtgMultiplayerPlugin.companionExtendedVariantWireEnabled=true;
                try {
                    host.RefreshLocalCompanions();host.SendCompanionState();
                } finally { EtgMultiplayerPlugin.companionExtendedVariantWireEnabled=extendedWasEnabled; }
                byte[] state=host.sent[host.sent.Count-1];
                int key,defOffset,defLength,next;byte flags,kind;int clip,frame,angle;
                Check(CompanionsWire.TryReadRecord(state,CompanionsWire.StateHeader,out key,out flags,out kind,
                    out clip,out frame,out angle,out defOffset,out defLength,out next)&&defLength==6,
                    "the live capture emits the 4-byte id plus a 2-byte slot tag");
                state[defOffset+4]=(byte)'z';state[defOffset+5]=(byte)'z';
                Check(CompanionsWire.IsStateShape(state,ProtocolRevision),
                    "the equal-length rewrite still passes the shape gate, so the refusal is the resolver's");
                var receiver=Client();
                receiver.remotePlayers[2]=new Peer{originBinding=88,floor=1};
                receiver.HandleCompanionState(state);
                Check(receiver.companionVariantRejected==1,
                    "an unknown creator on the wire is counted as a refusal");
                Check(!receiver.companionProxies.ContainsKey(2)
                    ||receiver.companionProxies[2][(uint)key].go==null,
                    "no prefab is constructed for an unknown creator (never a wrong one)");
                PickupObjectDatabase.byId.Clear();
            });
            // 身份约束：同一个 `PlayerOrbital` 组件被重新 `Bind` 到另一件物品之后，**不能**沿用
            // 旧 kind —— `m_synergyUpgradeActive` 长在**物品**上（`decompiled/PlayerOrbitalItem.cs:34`），
            // 换了物品它与旧 kind 就不再对应；同时"同活对象"约束要求它仍是当初那个活对象。
            Case("orbital rebind recomputes kind",delegate {
                var p=Client();var player=GameManager.Instance.PrimaryPlayer=new PlayerController();
                var orbital=new PlayerOrbital();
                // 模板是**另一个对象**（live 克隆），但 prefab 资源是同一批 —— 真机持有端就是
                // 从同一 prefab 克隆出来的，所以旧 4 字节形式在模板上解出的正是同一具。
                var upLive=new PlayerOrbitalItem();upLive.PickupObjectId=51;
                upLive.OrbitalPrefab=new PlayerOrbital();upLive.UpgradeOrbitalPrefab=new GameObject();
                RegisterTemplate(LiveClone(upLive),51);
                upLive.Bind(orbital,true);
                player.orbitals.Add(orbital);
                p.RefreshLocalCompanions();
                Check(p.companionLocalLive.Count==1&&p.companionLocalLive[0].kind==3
                    &&p.companionLocalLive[0].itemId==51,"upgraded source item publishes the upgrade kind");
                var plainLive=new PlayerOrbitalItem();plainLive.PickupObjectId=52;
                plainLive.OrbitalPrefab=new PlayerOrbital();plainLive.UpgradeOrbitalPrefab=new GameObject();
                RegisterTemplate(LiveClone(plainLive),52);
                plainLive.Bind(orbital,false);
                p.RefreshLocalCompanions();
                Check(p.companionLocalLive.Count==1&&p.companionLocalLive[0].itemId==52
                    &&p.companionLocalLive[0].kind==2,
                    "rebinding the same orbital recomputes the kind instead of reusing the cached one");
                Check(p.companionRemovedKeys.Count==1,
                    "the stale identity is retired instead of carried over");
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
                var owner=Client();
                BraveTime.ScaledTimeSinceStartup=0;
                RegisterTemplate(new PlayerOrbitalItem{OrbitalPrefab=new PlayerOrbital()},10);
                byte[] sample=CompanionsForTest.BuildStateForTest(0,ProtocolRevision,1,new uint[]{1},new byte[]{2},
                    new byte[]{0},new byte[]{0},new byte[]{0},new bool[]{true},new string[]{""},new int[]{10});
                ProjectileWire.WriteSingle(sample,CompanionsWire.StateHeader+10,3f);
                ProjectileWire.WriteSingle(sample,CompanionsWire.StateHeader+14,4f);
                owner.HandleCompanionState(sample);
                var proxy=owner.Proxy();proxy.orbitSpeed=90;
                for(int tick=1;tick<=60;tick++)
                {
                    BraveTime.ScaledTimeSinceStartup=tick/60f;
                    Time.unscaledTime=10f+tick/60f;
                    owner.TickCompanionProxies(1f/60);
                }
                Check(Math.Abs(proxy.go.transform.localRotation.degrees-90)<.01,"one sample free-runs orbit without perframe phase drag");
                Check(proxy.go.transform.position.x==3&&proxy.go.transform.position.y==4,"rotation does not invent a new owner position");
            });
            Case("sender namespace",delegate {
                var p=Client();p.companionLocalLive.Add(new LocalCompanion { key=1, kind=CompanionKindActor });
                p.SendCompanionState();p.companionRemovedKeys.Add(1);p.SendCompanionEnds();
                Check(CompanionsWire.StateHeader==26&&CompanionsWire.EndsHeader==20,"versioned header layouts explicit");
                Check(p.sent[0][6]==1&&p.sent[0].Length==CompanionsWire.StateHeader+CompanionsWire.RecordHeaderSize
                    &&BitConverter.ToInt32(p.sent[0],12)==1&&BitConverter.ToUInt32(p.sent[0],16)==88,"state stamps floor and binding");
                Check(p.sent[1].Length>=24&&BitConverter.ToInt32(p.sent[1],12)==1&&BitConverter.ToUInt32(p.sent[1],16)==88,"ends stamp same namespace");
                byte[] current=State(1,1,1,77);Check(!CompanionsWire.IsStateShape(current,119),"old reader rejects new revision");
                current[7]=119;Check(!CompanionsWire.IsStateShape(current,ProtocolRevision),"new reader rejects old revision");
            });
            Case("construction",delegate {
                var p=Client();var go=new GameObject();
                var a=new tk2dSpriteAnimator();var child=new tk2dSpriteAnimator();
                var collider=new Collider();var collider2=new Collider2D();var rigidbody=new Rigidbody();var rigidbody2=new Rigidbody2D();
                var gameplay=new MonoBehaviour();var body=new SpeculativeRigidbody();
                go.components.AddRange(new UnityEngine.Object[]{a,child,collider,collider2,rigidbody,rigidbody2,gameplay,body});
                p.enemyReplicaAdmission.BeginDummySpawn();p.BuildCompanionProxy(new CompanionProxy(),go);
                Check(!UnityEngine.Object.instantiatedActive&&go.activeSelf,"instantiate inactive and restore prefab");
                Check(!a.enabled&&!child.enabled,"all descendant animators disabled");
                Check(!collider.enabled&&!collider2.enabled,"all colliders disabled before deferred destruction");
                Check(!rigidbody.detectCollisions&&!rigidbody2.simulated,"rigidbodies cannot participate before destruction");
                Check(!gameplay.enabled&&!body.enabled&&!body.CollideWithOthers&&!body.CollideWithTileMap,"native gameplay and speculative collisions disabled");
                Check(p.enemyReplicaAdmission.IsSpawningDummy,"nested construction restores previous scope");
                UnityEngine.Object.ThrowInstantiate=true;bool threw=false;
                try{p.BuildCompanionProxy(new CompanionProxy(),go);}catch(InvalidOperationException){threw=true;}
                finally{UnityEngine.Object.ThrowInstantiate=false;}
                Check(threw&&p.enemyReplicaAdmission.IsSpawningDummy&&go.activeSelf,"exception preserves caller scope and propagates");
                p.enemyReplicaAdmission.EndDummySpawn();
                p.BuildCompanionProxy(new CompanionProxy(),new GameObject());
                Check(!p.enemyReplicaAdmission.IsSpawningDummy,"outer construction closes its own scope");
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
                var owner=Client();
                owner.playerPresentationRuntime.CheckOwnerRelease(owner.ReleasePresentation,Check);
                Check(string.Join(",",owner.releases)=="cosmic:2,scarf:2,outline:2:peer-gone:True","release only the selected owner's body, scarf and outline once");
            });
            Console.WriteLine("OWNED checks="+checks+" failures="+failures+" nativeUnityExecution=false");
            return failures==0?0:1;
        }
    }
}
