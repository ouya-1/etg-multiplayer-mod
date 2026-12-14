#requires -Version 7
# Offline only. Compile the four complete product files, both native-facing
# adapters and real wire helpers. No Harmony patches, game, sockets or disk logs.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
function ReadSource($name) {
    $file = Get-Item -LiteralPath (Join-Path $root "src/$name.cs")
    if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected link: $name" }
    [IO.File]::ReadAllText($file.FullName)
}
$protocol = ReadSource EtgMultiplayerProtocol
if ($protocol -notmatch 'const byte Revision = 255;' -or $protocol -notmatch 'const int CompatibilityRevision = 402;' -or
    $protocol -notmatch 'const uint Magic = 0x4D475445;') { throw 'Protocol changed' }
$parts = foreach ($name in 'EtgMultiplayerBlackHolePresentation','EtgMultiplayerBlackHoleAuthority',
    'EtgMultiplayerDaggerReticles','EtgMultiplayerDaggerReticleWire','BlackHolePresentationWire',
    'BlackHolePresentationVisual','EtgMultiplayerProjectileWire','EtgMultiplayerReplaySpriteMesh') {
    $source = ReadSource $name
    $source.Substring($source.IndexOf('namespace EtgMultiplayer'))
}
$key = [regex]::Match((ReadSource EtgMultiplayerBossChildrenWire),'(?ms)public static uint Key\(string value\).*?^        }').Value
if (!$key) { throw 'Missing collection hash' }
$fixture = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using UnityEngine;
using HarmonyLib;
using Dungeonator;
using Brave.BulletScript;
using B = EtgMultiplayer.BlackHolePresentationWire;
using D = EtgMultiplayer.DaggerReticleWire;
using Mod = EtgMultiplayer.EtgMultiplayerPlugin;
using Object = UnityEngine.Object;

namespace HarmonyLib {
    public class Harmony { public void Patch(MethodInfo m, HarmonyMethod prefix=null, HarmonyMethod postfix=null,
        HarmonyMethod transpiler=null,HarmonyMethod finalizer=null) {} }
    public class HarmonyMethod { public HarmonyMethod(Type t,string n) {} }
    public static class AccessTools {
        public static MethodInfo Method(Type t,string n,Type[] a=null) { return t.GetMethod(n); }
        public static MethodInfo PropertyGetter(Type t,string n) { return null; }
        public static FieldInfo Field(Type t,string n) { return t.GetField(n,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic); }
    }
    public class CodeInstruction {
        public OpCode opcode; public object operand; public bool Calls(MethodInfo m){return false;}
        public List<int> labels=new List<int>(), blocks=new List<int>();
        public CodeInstruction(OpCode op,object arg=null){opcode=op;operand=arg;}
    }
}
namespace UnityEngine {
    public static class Time { public static float unscaledTime; }
    public struct Vector2 {
        public float x,y;
        public Vector2(float x,float y){this.x=x;this.y=y;}
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
        public static float SqrMagnitude(Vector2 a){return a.x*a.x+a.y*a.y;}
        public float magnitude {get{return (float)Math.Sqrt(SqrMagnitude(this));}}
        public Vector3 ToVector3ZUp(){return new Vector3(x,y,0);}
    }
    public struct Vector3 {
        public float x,y,z; public static Vector3 zero;
        public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public Vector2 XY(){return new Vector2(x,y);}
        public RoomHandler GetAbsoluteRoom(){return null;}
    }
    public struct Vector4 {public Vector4(float x,float y,float z,float w){}}
    public struct Quaternion {public float x,y,z,w;public static Quaternion Euler(float x,float y,float z){return new Quaternion{z=z};}}
    public struct Color32 {
        public byte r,g,b,a;
        public Color32(byte r,byte g,byte b,byte a){this.r=r;this.g=g;this.b=b;this.a=a;}
    }
    public class Transform {
        public Vector3 position,localScale=new Vector3(1,1,1),eulerAngles;
        public Vector3 lossyScale {get{return localScale;}}
        public Quaternion rotation;
    }
    public class Material {
        public static int refreshes;
        public Material(object shader){}
        public float GetFloat(string s){return 1;}
        public void SetFloat(string s,float f){}
        public void SetVector(string s,Vector4 v){refreshes++;}
    }
    public class Object {
        public static void Destroy(object o){var go=o as GameObject;if(go!=null) go.activeSelf=false;}
    }
    public class Component {
        public bool enabled=true; public GameObject gameObject;
        public Transform transform {get{return gameObject.transform;}}
        public T GetComponent<T>() where T:class {return gameObject.GetComponent<T>();}
    }
    public class GameObject {
        public object component; public int layer;
        public bool activeSelf=true; public bool activeInHierarchy {get{return activeSelf;}}
        public Transform transform=new Transform();
        public GameObject(string name=""){}
        public T AddComponent<T>() where T:Component,new(){var c=new T{gameObject=this};component=c;return c;}
        public T GetComponent<T>() where T:class{return component as T;}
    }
}
namespace Dungeonator {public class RoomHandler{public void ApplyActionToNearbyEnemies(Vector2 p,float r,Action<AIActor,float> cb){}}}
public class BraveBehaviour:Component{}
public class Pixelator {
    public static readonly Pixelator Instance=new Pixelator();
    public int passes;
    public void RegisterAdditionalRenderPass(Material m){passes++;}
    public void DeregisterAdditionalRenderPass(Material m){passes--;}
}
public static class ShaderCache {public static object Acquire(string s){return null;}}
public class GameManager {
    public static GameManager Instance=new GameManager(); public bool IsLoadingLevel;
    public GameManager MainCameraController {get{return this;}} public GameManager Camera {get{return this;}}
    public Vector3 WorldToViewportPoint(Vector3 p){return p;}
    public PlayerController PrimaryPlayer;
}
public class PlayerController{}
public class Projectile{public PlayerController Owner;}
public class PixelCollider{}
public enum CoreDamageTypes{}
public enum DamageCategory{}
public class HealthHaver {
    public bool IsDead;
    public void ApplyDamage(float damage,Vector2 dir,string n,CoreDamageTypes t,DamageCategory c,bool f,PixelCollider p,bool i){}
}
public class AIActor:Component {
    public int id; public object CompanionOwner; public bool IsGone;
    public HealthHaver healthHaver=new HealthHaver(); public Vector2 CenterPosition;
}
public class SpawnManager {public static GameObject SpawnVFX(GameObject o){return o;}}
public class AkSoundEngine {public static void PostEvent(string s,GameObject go){}}
public class PhysicsEngine {
    public static PhysicsEngine Instance=new PhysicsEngine();
    public List<SpeculativeRigidbody> AllRigidbodies=new List<SpeculativeRigidbody>();
}
public static class StaticReferenceManager {public static List<DebrisObject> AllDebris=new List<DebrisObject>();}
public class SpeculativeRigidbody:Component {
    public static int reads; public int id; public AIActor aiActor; public Projectile projectile; public Vector2 center;
    public Vector2 UnitCenter {get{reads++; return center;}}
}
public class DebrisObject:Component {
    public int id; public bool IsPickupObject; public tk2dBaseSprite sprite=new tk2dBaseSprite();
}
public class BlackHoleDoer:Component {
    public float radius,damageRadius,gravitationalForce,gravitationalForceActors,damageToEnemiesPerSecond,m_radiusSquared;
    public int m_planetsEaten; public bool destroysBullets,m_cachedOuterLimitsSynergy;
    public PlayerController SpawningPlayer;public Projectile projectile;public GameObject OuterLimitsVFX;
    public tk2dBaseSprite sprite;public SpeculativeRigidbody specRigidbody;
    public void OuterLimitsProcessEnemy(AIActor a,float d){}
    public static int calls,hits;
    public static int[] trace=new int[128];
    public static Action after;
    // Stub the effect, keeping the actual strict native distance and order oracle.
    bool Adjust(int id,Vector2 center) {
        calls++;
        if(!(Vector2.SqrMagnitude(center-Mod.BlackHolePhysicsCenter(this))<m_radiusSquared)) return false;
        trace[hits++]=(int)gravitationalForce*100+id;
        if(after!=null) after();
        return true;
    }
    public bool AdjustRigidbodyVelocity(SpeculativeRigidbody body){return Adjust(body.id,body.center);}
    public bool AdjustDebrisVelocity(DebrisObject d){
        return !d.IsPickupObject && d.GetComponent<BlackHoleDoer>()==null && Adjust(d.id,d.sprite.center);
    }
}
namespace Brave.BulletScript {
    public class Script {
        public SpeculativeRigidbody BulletBank;
        public IEnumerator Top(){yield break;}
        public void CleanupReticles(){}
    }
}
public class ResourcefulRatDaggers1:Script {public List<GameObject> m_reticles=new List<GameObject>();}
public class ResourcefulRatQuickDaggers1:Script {public List<GameObject> m_reticles=new List<GameObject>();}
public class LineReticleController:Component{}
public class DraGunKnifeDaggers1:Script {public List<LineReticleController> m_reticles=new List<LineReticleController>();}
public class ResourcefulRatController:Component {public GameObject ReticleQuad;}
public class DraGunKnifeController:Component {public GameObject ReticleQuad;}
public class tk2dSpriteCollectionData {public string name="rat";public object[] spriteDefinitions=new object[]{new object()};}
public class tk2dSpriteAnimationFrame {public tk2dSpriteCollectionData spriteCollection;}
public class tk2dSpriteAnimationClip {public tk2dSpriteAnimationFrame[] frames;}
public class tk2dSpriteAnimator {public tk2dSpriteAnimator Library; public tk2dSpriteAnimationClip[] clips;}
public class tk2dBaseSprite:Component {
    public static int reads; public Vector2 center;
    public Vector2 WorldCenter {get{reads++;return center;}}
    public enum Anchor{MiddleCenter}
    public bool IsPerpendicular;
    public void PlaceAtPositionByAnchor(Vector2 p,Anchor a){}
}
public class tk2dSlicedSprite:tk2dBaseSprite {
    public tk2dSpriteCollectionData Collection;
    public int spriteId,anchor,anchorOffset,borderTop,borderBottom,borderLeft,borderRight,borderCornerBottom;
    public bool CreateBoxCollider,BorderOnly,TileStretchedSprites,usesOverrideMaterial,ignoresTiltworldDepth,FlipX,FlipY;
    public float HeightOffGround; public Color32 color;
    public Vector2 dimensions=new Vector2(2,5);
    public class Renderer {public bool enabled=true;public object sharedMaterial;}
    public Renderer renderer=new Renderer();
    public void SetSprite(tk2dSpriteCollectionData c,ushort id){Collection=c;spriteId=id;}
    public void UpdateZDepthAttached(float z,float y,bool p){}
}
namespace EtgMultiplayer {
    static class WireProtocol {public const uint Magic=0x4D475445; public const byte Revision=255;}
    static class BossChildrenWire { __BOSS_KEY__ }
    public partial class EtgMultiplayerPlugin {
        const int MaxPeers=3; const byte ProtocolRevision=WireProtocol.Revision;
        const float GameplayHeartbeatInterval=.2f,ProjectileSnapshotInterval=.05f;
        static Mod Instance;
        bool IsClient,sessionStarted=true,ClientRecoveryBlocked,hosting=true;
        int myFloor=1,hostFloorCounter=1,manualPeer,applyingEffectAttributionSlot;
        byte mySlot=3; uint currentEnvelopeBinding=11,sessionEpoch=1; System.Guid wireSessionId=System.Guid.Empty;
        class Peer {public uint originBinding; public int floor=1,loadedFloor=1,assignedSlot=1,handle;}
        readonly Peer[] peers={new Peer(),new Peer{originBinding=11},new Peer{originBinding=12},new Peer()};
        Peer PlayerShotPeer(int slot){return peers[slot];}
        static ulong PlayerShotKey(int slot,uint id){return ((ulong)slot<<32)|id;}
        uint LocalOriginBinding(){return 1;}
        readonly Dictionary<Projectile,int> remoteProjectileIds=new Dictionary<Projectile,int>();
        readonly List<AIActor> playerProjectileTargets=new List<AIActor>();
        List<AIActor> PlayerReplicaRoomTargets(RoomHandler r,List<AIActor> list){return list;}
        bool BeforeEnemyDamage(HealthHaver h,float d,Vector2 dir,string n,CoreDamageTypes t,DamageCategory c,
            bool f,PixelCollider p,bool i,byte b,ref object state){return true;}
        void SendWrappedPoseForOrigin(byte[] p,ushort f,uint b,int h){}
        int relays;
        void RelayWrappedPoseForOrigin(byte[] p,ushort f,Peer c){relays++;}
        void SendWorldPacket(byte[] data,int handle){}
        void LogBoth(string message){}
        class EnemyState {public int floor=1;public bool visible=true;public AIActor actor;}
        readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
        bool CanCreateEnemyDummies(){return true;}
        bool TryFindEnemyActor(AIActor actor,out int id){id=actor.id;return true;}
        bool tombstoned;
        bool IsEnemyTombstoned(int id){return tombstoned;}
        Mod receiver; int sends,refused; bool refuse; byte[] last; Action nested;
        readonly byte[][] copies=new byte[D.MaxLines+1][];
        bool BroadcastWorldPacket(byte[] packet){
            if(packet[4]!=D.Message) return true;
            if(refuse){refused++;return false;}
            if(nested!=null) nested();
            int n=packet[6]; sends++;
            last=copies[n]??(copies[n]=new byte[packet.Length]);
            Buffer.BlockCopy(packet,0,last,0,packet.Length);
            if(!D.ValidRange(last,0,last.Length,ProtocolRevision)) throw new Exception("broadcast malformed");
            if(receiver!=null) receiver.HandleDaggerReticles(last);
            return true;
        }

        const int N=6000;
        static int checks;
        static readonly Func<long> Bytes=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
            typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
        static void Check(bool ok,string label){
            checks++; if(!ok) throw new Exception("FAIL "+label);
        }
        static void Measure(string label,Action<int> run) {
            for(int i=0;i<256;i++)run(i);
            long start=Bytes();
            for(int i=256;i<N+256;i++)run(i);
            long delta=Bytes()-start;
            Console.WriteLine("{0} iterations={1} allocatedBytes={2}",label,N,delta);
            Check(delta==0,label);
        }
        static byte[] Hole(uint id,uint seq,bool end=false,float x=0,float r2=4,float gravity=1) {
            return B.Encode(new B.Frame{Slot=1,Instance=id,Sequence=seq,Ended=end,CoreActive=true,
                PhysicsCenter=new Vector2(x,0),Radius=30,RadiusSquared=r2,Gravity=gravity},255);
        }
        bool Receive(byte[] p){return B.Valid(p,255) && ReceiveBlackHole(p);}
        void Empty(string reason){
            Check(blackHoleActive.Count==0 && blackHoleViews.Count==0 && blackHoleNativeFields.Count==0 &&
                Pixelator.Instance.passes==0 && blackHoleGrid.Fields.Count==0,reason);
        }
        void Lease(){
            Instance=this; InstallBlackHoleAuthorityHooks(new Harmony());
            Time.unscaledTime=1;
            Check(Receive(Hole(10,1)),"start");
            TickBlackHoleAuthority();
            var native=blackHoleActive[0].NativeField;
            Check(native!=null && blackHoleNativeFields.Count==1 && Pixelator.Instance.passes==1,"field created");
            Time.unscaledTime=1.75f;
            Check(Receive(Hole(10,2)),"exact lease boundary");
            Time.unscaledTime=2.25f;
            Check(!Receive(Hole(10,2))&&!Receive(Hole(10,1,true)),"duplicates do not renew");
            Time.unscaledTime=2.501f;
            HandleBlackHoleUplink(Hole(10,3),peers[1]);
            Check(relays==0 && !native.gameObject.activeSelf,"late N+1 before tick, no relay");
            TickBlackHoleAuthority();
            Empty("receive-time expiry");
            Check(!Receive(Hole(10,4)) && Receive(Hole(11,1)),"tombstone vs new");
            TickBlackHoleAuthority();
            Time.unscaledTime+=.76f;
            TickBlackHolePresentation();
            Check(!Receive(Hole(11,2)),"tick expiry");
            Check(Receive(Hole(9,10)),"reordered live");
            Time.unscaledTime+=.76f;
            HandleBlackHoleUplink(Hole(9,9,true),peers[1]);
            Check(relays==0 && !Receive(Hole(9,11)),"late stale End not relayed or reopened");
            Check(Receive(Hole(13,7,true))&&!Receive(Hole(13,8)),"end before birth");
            Check(Receive(Hole(12,3)) && Receive(Hole(12,4,true)) && !Receive(Hole(12,5)),"out of order birth, normal end");
            Empty("end");
            Check(Receive(Hole(14,1)),"old live");
            byte[] end=Hole(15,5,true);
            Measure("black-hole end/history",delegate(int i){
                ProjectileWire.WriteUInt32(end,8,(uint)(i+15));
                if(!Receive(end))throw new Exception("end");
            });
            Check(!Receive(Hole(10,99)) && !Receive(Hole(15,99)) && Receive(Hole(14,2)),"bounded old-id fence, live exception");
            int refresh=Material.refreshes;
            TickBlackHolePresentation(); BlackHoleBeforeRender();
            Check(blackHoleViews.Count==1 && blackHoleActive.Count==1 && Material.refreshes==refresh+1,"active-only render");
            ClientRecoveryBlocked=true; TickBlackHolePresentation(); ClientRecoveryBlocked=false;
            Check(!Receive(Hole(14,3)),"recovery cannot reopen");
            currentEnvelopeBinding=peers[1].originBinding=42;
            Check(Receive(Hole(10,uint.MaxValue)) && Receive(Hole(10,0)),"binding / sequence wrap");
            currentEnvelopeBinding=11; Check(!Receive(Hole(10,1)),"stale binding");
            currentEnvelopeBinding=42; peers[1].floor=peers[1].loadedFloor=2; TickBlackHolePresentation();
            Check(!Receive(Hole(10,1)),"wrong floor");
            peers[1].floor=peers[1].loadedFloor=1; ClearBlackHolePresentationSlot(1);
            Check(Receive(Hole(uint.MaxValue,1,true)) && Receive(Hole(1,2)) && !Receive(Hole(uint.MaxValue,2)),"instance wrap");
            ClearBlackHolePresentation();
            Check(Receive(Hole(1,2)),"namespace reset");
            ClearBlackHolePresentation(); Empty("session cleanup");
        }
        static SpeculativeRigidbody Body(int id,float x){
            return new SpeculativeRigidbody{id=id,gameObject=new GameObject(),center=new Vector2(x,0)};
        }
        static DebrisObject Piece(int id,float x) {
            var d=new DebrisObject{id=id,gameObject=new GameObject()};
            d.sprite.center=new Vector2(x,0);return d;
        }
        static void ResetTrace(){
            BlackHoleDoer.calls=BlackHoleDoer.hits=SpeculativeRigidbody.reads=tk2dBaseSprite.reads=0;
        }
        static void Expect(params int[] ids){
            Check(BlackHoleDoer.hits==ids.Length,"hit count");
            for(int i=0;i<ids.Length;i++)Check(BlackHoleDoer.trace[i]==ids[i],"field/body/debris order");
        }
        void Spatial(){
            var bodies=PhysicsEngine.Instance.AllRigidbodies;var debris=StaticReferenceManager.AllDebris;
            bodies.Add(Body(1,1));bodies.Add(Body(2,-1));bodies.Add(Body(3,2));bodies.Add(Body(4,4));
            bodies.Add(Body(5,0));bodies[4].enabled=false;bodies.Add(Body(6,1));bodies[5].gameObject.activeSelf=false;
            debris.Add(Piece(11,1));debris.Add(Piece(12,-1));debris.Add(Piece(13,2));
            debris.Add(Piece(14,1));debris[3].IsPickupObject=true;debris[3].sprite=null;
            debris.Add(Piece(15,1));debris[4].gameObject.component=new BlackHoleDoer();debris[4].sprite=null;
            for(int i=0;i<128;i++){bodies.Add(Body(7,1000+i));debris.Add(Piece(16,-1000-i));}
            var a=Hole(1,1);var b=Hole(2,1,false,2,4,2);var c=Hole(3,1,false,-32.25f,2500,3);
            Time.unscaledTime=10;
            Check(Receive(a) && Receive(b) && Receive(c),"overlap");
            ResetTrace();TickBlackHoleAuthority();
            Expect(101,102,111,112,201,203,211,213,301,302,303,304,311,312,313);
            Check(BlackHoleDoer.calls==15 && SpeculativeRigidbody.reads==132 && tk2dBaseSprite.reads==131,
                "one world pass and native strict square");
            Measure("black-hole 3 fields receive/update/authority/render",delegate(int i){
                Time.unscaledTime=10+i/100f;
                ProjectileWire.WriteUInt32(a,12,(uint)i+2);ProjectileWire.WriteUInt32(b,12,(uint)i+2);
                ProjectileWire.WriteUInt32(c,12,(uint)i+2);
                a[7]=(byte)(1+4*(i&1));ProjectileWire.WriteSingle(a,48,(i&1)==0 ? 4f : 3.5f);
                if(!Receive(a)||!Receive(b)||!Receive(c))throw new Exception("warm receive");
                ResetTrace();TickBlackHolePresentation();TickBlackHoleAuthority();BlackHoleBeforeRender();
                var native=blackHoleActive[0].NativeField;
                if(BlackHoleDoer.calls!=15 || BlackHoleDoer.hits!=15 || native.m_cachedOuterLimitsSynergy!=((i&1)!=0)
                    || native.m_radiusSquared!=((i&1)==0 ? 4f : 3.5f))throw new Exception("warm authority");
            });
            Check(Receive(Hole(1,8888,true)) && Receive(Hole(4,1,false,0,4,4)),"retire and insert");
            ResetTrace(); TickBlackHoleAuthority();
            Expect(201,203,211,213,301,302,303,304,311,312,313,401,402,411,412);
            ClearBlackHolePresentation();bodies.Clear();debris.Clear();
            bodies.Add(Body(1,-32.01f));bodies.Add(Body(2,200));debris.Add(Piece(11,200));
            Check(Receive(Hole(5,1,false,-31.99f,1,5)),"negative cell");
            BlackHoleDoer.after=delegate{
                BlackHoleDoer.after=null; bodies[1]=Body(8,-32); debris.Add(Piece(12,-32));
            };
            ResetTrace(); TickBlackHoleAuthority(); Expect(501,508,512);
            BlackHoleDoer.after=delegate{BlackHoleDoer.after=null;bodies.RemoveAt(0);};
            ResetTrace(); TickBlackHoleAuthority(); Expect(501,512);
            BlackHoleDoer.after=delegate{throw new InvalidOperationException();};
            bool threw=false;try{ResetTrace();TickBlackHoleAuthority();}catch(InvalidOperationException){threw=true;}
            BlackHoleDoer.after=null;
            Check(threw && blackHoleGrid.Fields.Count==0,"grid released on callback failure");
            ResetTrace(); TickBlackHoleAuthority(); Expect(508,512);
            Check(Receive(Hole(6,1,false,-32,1,6)),"second live");
            BlackHoleDoer.after=delegate{
                BlackHoleDoer.after=null;
                Check(Receive(Hole(5,2,true)) && Receive(Hole(6,2,true)),"nested retire");
            };
            ResetTrace();TickBlackHoleAuthority();Expect(508);Empty("no snapshot revival");
            ClearBlackHolePresentation();bodies.Clear();debris.Clear();Empty("field cleanup");
        }

        static void Put(byte[] p,int at,byte[] value){Buffer.BlockCopy(value,0,p,at,value.Length);}
        static byte[] Reference(D.Frame f) {
            byte[] p=new byte[16+52*f.Lines.Length];
            Put(p,0,BitConverter.GetBytes(0x4D475445));p[4]=0xB1;p[6]=(byte)f.Lines.Length;p[7]=255;
            Put(p,8,BitConverter.GetBytes(f.Sequence));Put(p,12,BitConverter.GetBytes(f.Enemy));
            int at=16;
            foreach(D.Line line in f.Lines) {
                Put(p,at,BitConverter.GetBytes(line.Id));Put(p,at+4,BitConverter.GetBytes(line.Collection));
                Put(p,at+8,BitConverter.GetBytes(line.Sprite));p[at+10]=line.Kind;p[at+11]=line.Flags;
                float[] vals={line.X,line.Y,line.Z,line.Angle,line.ScaleX,line.ScaleY,line.Height,line.Length,line.Width};
                for(int i=0;i<9;i++)Put(p,at+12+4*i,BitConverter.GetBytes(vals[i]));
                p[at+48]=line.R;p[at+49]=line.G;p[at+50]=line.B;p[at+51]=line.A;at+=52;
            }
            return p;
        }
        static void Same(byte[] a,byte[] b){
            Check(a.Length==b.Length,"length");for(int i=0;i<a.Length;i++)Check(a[i]==b[i],"byte parity");
        }
        static void Wire(){
            for(int n=0;n<=20;n++) {
                var f=new D.Frame{Enemy=65535,Sequence=uint.MaxValue,Lines=new D.Line[n]};
                for(int i=0;i<n;i++) f.Lines[i]=new D.Line{Id=(uint)i+1,Collection=0xF1234567u,Sprite=(ushort)(65000+i),
                    Kind=(byte)(1+(i&1)),Flags=(byte)(i&7),X=i+.5f,Y=-88.2f,Z=-0f,Angle=360f,ScaleX=-2,ScaleY=.5f,
                    Height=-.25f,Length=2048,Width=16,R=12,G=22,B=31,A=(byte)i};
                byte[] expected=Reference(f),buffer=new byte[expected.Length];
                for(int j=0;j<buffer.Length;j++) buffer[j]=0xAA;
                Check(D.TryEncodeInto(f,255,buffer),"encode into");
                Same(expected,buffer); Same(expected,D.Encode(f,255));
                D.Frame decoded;
                Check(D.TryRead(buffer,255,out decoded),"decode");Same(expected,D.Encode(decoded,255));
                var range=new byte[buffer.Length+8]; Buffer.BlockCopy(buffer,0,range,4,buffer.Length);
                Check(D.ValidRange(range,4,buffer.Length,255)&&!D.ValidRange(range,5,buffer.Length,255)
                    && !D.ValidRange(buffer,0,buffer.Length-1,255),"range");
                if(n!=20)continue;
                Check(!D.TryEncodeInto(f,255,new byte[10]),"wrong length");
                f.Lines[1].Id=f.Lines[0].Id;Check(!D.ValidFrame(f)&&D.Encode(f,255)==null,"duplicate id");
                foreach(int pos in new int[]{0,4,5,6,7,14,15,26,27}){
                    byte saved=buffer[pos];buffer[pos]=0xFE;
                    Check(!D.TryRead(buffer,255,out decoded)&&decoded==null,"header or flags");buffer[pos]=saved;
                }
                Put(buffer,68,BitConverter.GetBytes(1));Check(!D.Valid(buffer,255),"duplicate wire");
                Put(buffer,68,BitConverter.GetBytes(2));Put(buffer,28,BitConverter.GetBytes(float.NaN));
                Check(!D.TryRead(buffer,255,out decoded),"nonfinite");
            }
        }
        static GameObject Sprite(tk2dSpriteCollectionData c,int i){
            var go=new GameObject();var s=go.AddComponent<tk2dSlicedSprite>();s.Collection=c;
            s.transform.position=new Vector3(i,2,3);s.transform.eulerAngles=new Vector3(0,0,i);
            s.FlipX=true;s.IsPerpendicular=true;s.HeightOffGround=.5f;s.color=new Color32(1,2,3,4);return go;
        }
        static AIActor Actor(int id,GameObject prefab){
            var go=new GameObject();go.AddComponent<ResourcefulRatController>().ReticleQuad=prefab;
            return new AIActor{id=id,gameObject=go};
        }
        void Daggers(){
            Instance=this;InstallDaggerReticleHooks(new Harmony());
            receiver=new Mod{IsClient=true,hosting=false};
            var c=new tk2dSpriteCollectionData();
            var template=Sprite(c,0);var actor=Actor(7,template);
            enemyStates.Add(7,new EnemyState{actor=actor});receiver.enemyStates.Add(7,new EnemyState{actor=Actor(7,template)});
            var script=new ResourcefulRatDaggers1{BulletBank=new SpeculativeRigidbody{aiActor=actor}};
            var items=script.m_reticles;
            for(int i=0;i<20;i++)items.Add(Sprite(c,i));
            Time.unscaledTime=0;ObserveDaggerScript(script);
            Check(sends==1 && last[6]==20,"initial edge");
            var entry=receiver.daggerReplay.frames[7];
            Check(entry.Frame.Lines[19].X==19 && entry.Frame.Lines[0].Flags==5 && entry.Frame.Lines[0].A==4,"sample");
            Time.unscaledTime=.049f;
            for(int i=0;i<100;i++)ObserveDaggerScript(script);
            Check(sends==1,"stable under 50 ms");
            Time.unscaledTime=.05f;ObserveDaggerScript(script);Check(sends==2,"50 ms");
            var pooled=items[19];uint prior=entry.Frame.Lines[19].Id;
            items.RemoveAt(19);ObserveDaggerScript(script);
            Check(sends==3 && last[6]==19,"remove edge");
            items.Add(pooled);ObserveDaggerScript(script);
            Check(sends==4 && last[6]==20 && entry.Frame.Lines[19].Id!=prior,"pooled new id");
            items[19]=Sprite(c,30);ObserveDaggerScript(script);
            Check(sends==5 && entry.Frame.Lines[19].X==30,"same count replacement");
            var saved=items.ToArray();items.Clear();DaggerEndedPostfix(script);
            ObserveDaggerScript(script);Check(sends==6 && entry.Frame.Lines.Length==0,"immediate empty exactly once");
            Time.unscaledTime=.125f;TickDaggerReticles(.1f);Check(sends==7 && last[6]==0,"end replay");
            Time.unscaledTime=1f;TickDaggerReticles(.1f);Check(sends==7,"bounded end replay");
            var knife=new DraGunKnifeDaggers1{BulletBank=script.BulletBank};
            knife.m_reticles.Add(new LineReticleController{gameObject=pooled});
            ObserveDaggerScript(knife);Check(entry.Frame.Lines[0].Kind==D.Knife,"component list");
            var quick=new ResourcefulRatQuickDaggers1{BulletBank=script.BulletBank};
            quick.m_reticles.Add(saved[0]);ObserveDaggerScript(quick);
            Check(last[6]==2,"concurrent scripts");
            quick.m_reticles.Clear();DaggerEndedPostfix(quick);
            Check(last[6]==1 && entry.Frame.Lines[0].Kind==D.Knife,"cleanup one script");
            knife.m_reticles.Clear();DaggerEndedPostfix(knife);items.AddRange(saved);ObserveDaggerScript(script);
            var line=entry.Frame.Lines[0];byte[] p=(byte[])last.Clone();
            Put(p,28,BitConverter.GetBytes(313f));receiver.HandleDaggerReticles(p);
            Check(line.X==0,"duplicate cannot mutate");
            Put(p,8,BitConverter.GetBytes(entry.Frame.Sequence+1));receiver.tombstoned=true;
            receiver.HandleDaggerReticles(p);Check(line.X==0,"tombstone");
            receiver.tombstoned=false;entry.Drawing=true;receiver.HandleDaggerReticles(p);entry.Drawing=false;
            Check(entry.Frame.Lines[0].X==313 && line.X==0,"drawing isolation");
            Put(p,28,BitConverter.GetBytes(999f));Check(entry.Frame.Lines[0].X==313,"no packet retention");
            nested=delegate{nested=null;items[0].transform.position=new Vector3(314,0,0);SampleDaggerOwner(7,daggerOwners[7],true);};
            SampleDaggerOwner(7,daggerOwners[7],true);
            Check(BitConverter.ToSingle(last,28)==0 && entry.Frame.Lines[0].X==314 && daggerSamples.Items.Count==0,
                "nested send/old sequence ignored");
            int before=sends;
            Measure("dagger 20 observe/encode/validate/receive/replay/draw",delegate(int i){
                Time.unscaledTime=2+i*.0625f;items[0].transform.position=new Vector3(i,0,0);
                ObserveDaggerScript(script);ObserveDaggerScript(script);
                receiver.TickDaggerReticles(.0625f);
                if(entry.Frame.Lines[0].X!=i || receiver.daggerViews[7].sprites.Count!=20)
                    throw new Exception("stale warm frame");
            });
            Check(sends==before+N+256 && daggerObservationErrors==0 && receiver.daggerResourceErrors==0,"one send per timed sample");
            int[] counts={0,1,5,10,20};
            float nextSample=Time.unscaledTime+.0625f;
            Measure("dagger variable-count sample/send/receive",delegate(int i){
                Time.unscaledTime=nextSample+i*.0625f;int count=counts[i%counts.Length];
                for(int j=0;j<20;j++)items[j].GetComponent<tk2dSlicedSprite>().renderer.enabled=j<count;
                ObserveDaggerScript(script);
                if(entry.Frame.Lines.Length!=count)throw new Exception("layout reuse");
            });
            refuse=true;Time.unscaledTime+=.0625f;
            for(int i=0;i<100;i++)ObserveDaggerScript(script);
            Check(refused==1,"failed sends still throttled");
            refuse=false;Time.unscaledTime+=1;receiver.TickDaggerReticles(1);
            Check(receiver.daggerViews.Count==0,"stale destroy");
            DropDaggerReticles(7);receiver.DropDaggerReticles(7);
            Check(receiver.daggerReplay.frames.Count==0 && daggerOwners.Count==0,"drop");
            ClearDaggerReticles();receiver.ClearDaggerReticles();
            Check(daggerSequence==0,"reset");
        }
        public static void Run(){
            var p=new Mod();p.Lease();p.Spatial();Wire();p.Daggers();
            Console.WriteLine("R11C checks={0} failures=0 wire=255 compat=402 nativeUnityExecution=false",checks);
        }
    }
}
'@
$code = $fixture.Replace('__BOSS_KEY__',$key) + [Environment]::NewLine + ($parts -join [Environment]::NewLine)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$scratch = Join-Path $PSScriptRoot ('.r11c-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $scratch
$cs = Join-Path $scratch 'Probe.cs'
$dll = Join-Path $scratch 'Probe.dll'
$oldTemp,$oldTmp = $env:TEMP,$env:TMP
try {
    $env:TEMP = $env:TMP = $scratch
    [IO.File]::WriteAllText($cs,$code)
    & $compiler /nologo /target:library /langversion:5 /optimize+ /warn:0 /codepage:65001 "/out:$dll" $cs
    if ($LASTEXITCODE) { throw 'Framework csc /langversion:5 failed' }
    'Framework v4 csc /langversion:5 PASS; measurements on PowerShell/CoreCLR'
    Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+','/warn:0'
    [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
}
finally {
    $env:TEMP,$env:TMP = $oldTemp,$oldTmp
    if ((Get-Item -LiteralPath $scratch).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected scratch link' }
    foreach ($file in $cs,$dll) {
        if (Test-Path -LiteralPath $file) {
            if ((Get-Item -LiteralPath $file).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected output link' }
            [IO.File]::Delete($file)
        }
    }
    [IO.Directory]::Delete($scratch,$false)
}
