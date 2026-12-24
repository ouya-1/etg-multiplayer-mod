#requires -Version 7.0
# Offline: compile the complete RocketSync partial with real wire/cache helpers.
# Transport envelopes, Unity rendering and Exploder scheduling are stubs.
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$src = Join-Path $root 'src'
function Get-RocketInput([string]$leaf) {
    $matches = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter $leaf |
        Where-Object { $_.Name -ceq $leaf })
    if ($matches.Count -ne 1) { throw "Expected one production source $leaf; found $($matches.Count)" }
    $file = $matches[0]
    if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected source link: $file" }
    for ($dir = $file.Directory; $null -ne $dir; $dir = $dir.Parent) {
        if ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected source ancestor link: $dir" }
    }
    $file.FullName
}
$inputs = @('EtgMultiplayerRocketSync.cs', 'EtgMultiplayerSceneAssetCache.cs',
    'EtgMultiplayerPacketSlice.cs', 'EtgMultiplayerProjectileWire.cs', 'RocketPacketWire.cs') | ForEach-Object { Get-RocketInput $_ }
$protocol = Get-RocketInput 'EtgMultiplayerProtocol.cs'
$wire = [IO.File]::ReadAllText($protocol)
if ($wire -notmatch 'const byte Revision = 255;' -or $wire -notmatch 'const int CompatibilityRevision = 413;') {
    throw 'Expected actual wire revision 255 and current compatibility revision 413'
}
$fixture = @'
using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace HarmonyLib
{
    public class Harmony { public void Patch(MethodInfo original, HarmonyMethod postfix) {} }
    public class HarmonyMethod { public HarmonyMethod(MethodInfo method) {} }
    public static class AccessTools
    {
        public static FieldInfo Field(Type type,string name)
        { return type.GetField(name,BindingFlags.Instance|BindingFlags.NonPublic); }
    }
}
namespace UnityEngine.SceneManagement
{
    public struct Scene
    {
        public int id;
        public bool IsValid() { return id != 0; }
        public static bool operator ==(Scene a, Scene b) { return a.id == b.id; }
        public static bool operator !=(Scene a, Scene b) { return a.id != b.id; }
        public override int GetHashCode() { return id; }
        public override bool Equals(object other) { return other is Scene && ((Scene)other).id == id; }
    }
    public static class SceneManager { public static Scene GetActiveScene() { return new Scene(); } }
}
namespace UnityEngine
{
    public class Object
    {
        public string name;
        public static int instances;
        public static void Destroy(Object o) {}
        public static void Instantiate(Object o, Vector3 p, Quaternion q) { instances++; }
        public int GetInstanceID() { return GetHashCode(); }
    }
    public struct Vector2
    {
        public float x,y;
        public Vector2(float a,float b) { x=a; y=b; }
        public static readonly Vector2 one=new Vector2(1,1), zero=new Vector2();
        public static implicit operator Vector3(Vector2 v) { return new Vector3(v.x,v.y,0); }
    }
    public struct Vector3
    {
        public float x,y,z;
        public Vector3(float a,float b,float c) { x=a; y=b; z=c; }
        public static readonly Vector3 one=new Vector3(1,1,1), zero=new Vector3();
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x,v.y); }
        public static Vector3 operator -(Vector3 a,Vector3 b) { return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z); }
        public static Vector3 operator +(Vector3 a,Vector3 b) { return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z); }
        public float sqrMagnitude { get { return x*x+y*y+z*z; } }
        public static Vector3 Lerp(Vector3 a,Vector3 b,float t) { return b; }
    }
    public struct Quaternion
    {
        public static readonly Quaternion identity=new Quaternion();
        public static Quaternion Euler(float x,float y,float z) { return identity; }
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Max(float a,float b) { return Math.Max(a,b); }
        public static float Abs(float a) { return Math.Abs(a); }
        public static float Exp(float a) { return (float)Math.Exp(a); }
    }
    public class Transform
    {
        public Vector3 position,eulerAngles,lossyScale=Vector3.one,localScale;
        public Quaternion rotation;
    }
    public class GameObject : Object
    {
        public GameObject(string n="") { name=n; }
        public int layer;
        public bool activeInHierarchy=true;
        public SceneManagement.Scene scene;
        public Transform transform=new Transform();
        public object component;
        public T GetComponent<T>() where T:class { return component as T; }
        public T GetComponentInChildren<T>() where T:class { return component as T; }
        public void SetActive(bool active) { activeInHierarchy=active; }
    }
    public class MeshFilter {}
    public class Material {}
    public class Renderer
    {
        public bool enabled=true;
        public int sortingLayerID,sortingOrder;
        public Material sharedMaterial;
    }
    public static class Resources
    {
        public static SkyRocket[] assets=new SkyRocket[0];
        public static int scans;
        public static T[] FindObjectsOfTypeAll<T>() { scans++; return (T[])(object)assets; }
    }
}

public class CollectionStub { public int[] spriteDefinitions=new int[32]; }
public class tk2dBaseSprite : UnityEngine.Object
{
    public GameObject gameObject=new GameObject();
    public Transform transform { get { return gameObject.transform; } }
    public Renderer renderer=new Renderer();
    public CollectionStub Collection=new CollectionStub();
    public int spriteId, color;
    public bool allowDefaultLayer,usesOverrideMaterial,IsPerpendicular,independentOrientation,ignoresTiltworldDepth,
        depthUsesTrimmedBounds,FlipX,FlipY;
    public float HeightOffGround,AdditionalFlatForwardPercentage,AdditionalPerpForwardPercentage;
}
public class tk2dSprite : tk2dBaseSprite
{
    public Vector3 scale;
    public static tk2dSprite AddComponent(GameObject go,CollectionStub c,int id)
    { return new tk2dSprite { gameObject=go, Collection=c, spriteId=id }; }
    public T GetComponent<T>() where T:class { return gameObject.GetComponent<T>(); }
    public void SetSprite(CollectionStub c,int id) { Collection=c; spriteId=id; }
    public void SetSprite(int id) { spriteId=id; }
    public void ForceBuild() {}
    public void UpdateZDepth() {}
}
public static class SpawnManager {}
public class EffectStub
{
    public int calls;
    public void SpawnAtPosition(Vector2 pos) { calls++; }
}
public class SkyRocket : UnityEngine.Object
{
    public enum SkyRocketState { Ascend, Hang, Descend }
    private SkyRocketState m_state=SkyRocketState.Descend;
    private float m_timer=1;
    private Vector3 m_targetLandPosition=new Vector3(17,-3,5);
    private GameObject m_landingTarget;
    public GameObject gameObject=new GameObject(),LandingTargetSprite,SpawnObject;
    public bool DoExplosion=true,IgnoreExplosionQueues;
    public tk2dSprite sprite=new tk2dSprite();
    public ExplosionData ExplosionData=new ExplosionData();
    public EffectStub SpawnVfx=new EffectStub();
    public void SetTimer(float time) { m_timer=time; }
    public SkyRocket()
    {
        m_landingTarget=LandingTargetSprite=new GameObject { component=new tk2dSprite { spriteId=2 } };
        gameObject.component=this;
    }
    public T GetComponentInChildren<T>() where T:class { return sprite as T; }
}
public class ExplosionData
{
    public bool useDefaultExplosion,doDamage=true,doForce=true,doDestroyProjectiles=true,isFreezeExplosion=true,
        breakSecretWalls=true,forcePreventSecretWallDamage,forceUseThisRadius,doScreenShake=true,
        doExplosionRing=true,playDefaultSFX=true,doStickyFriction=true;
    public float explosionDelay=1,damageRadius=3,damage=9,damageToPlayer=0.5f;
    public object effect;
    public float GetDefinedDamageRadius() { return damageRadius; }
    public void CopyFrom(ExplosionData src) { effect=src.effect; playDefaultSFX=src.playDefaultSFX; }
}
public static class Exploder
{
    public static int calls;
    public static ExplosionData last;
    public static Vector2 where;
    public static void Explode(Vector3 center,ExplosionData data,Vector2 direction,object callback,bool ignore)
    { calls++; last=data; where=center; }
}
public class GameManager
{
    public static GameManager Instance=new GameManager();
    public GameManager Dungeon { get { return this; } }
    public GameManager sharedSettingsPrefab { get { return this; } }
    public ExplosionData DefaultExplosionData=new ExplosionData();
}
namespace EtgMultiplayer
{
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id;
        public bool IsValid { get { return id!=0; } }
        public bool Equals(PeerHandle p) { return id==p.id; }
        public override int GetHashCode() { return id; }
        public override bool Equals(object p) { return p is PeerHandle && Equals((PeerHandle)p); }
    }
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers=3;
        private const float PeerTimeout=8;
        private const byte ProtocolRevision=255;
        private const uint Magic=0x4D475445;
        private bool sessionStarted=true,hosting=true,IsClient,ready=true;
        private float queueAge;
        private int hostFloorCounter=7,acks,lastAck,logs,broadcasts;
        private bool failLookup;
        private static EtgMultiplayerPlugin Instance;
        private readonly PeerHandle manualPeer=new PeerHandle { id=42 };
        private static bool IsFinite(float n) { return !float.IsInfinity(n) && !float.IsNaN(n); }
        private bool CanCreateEnemyDummies() { return ready; }
        private float SampleArrivalTime() { return Time.unscaledTime-queueAge; }
        private void ResolveEnemyResourcePrefab(string guid) { if(failLookup) throw new Exception("stub load"); }
        private void LogBoth(string message) { logs++; }
        private class Peer
        {
            public PeerHandle handle;
            public int assignedSlot,loadedFloor=7;
            public float lastRx;
            public bool recoveryRequired,hostResumeRequired,unavailable;
            public uint originBinding=9,connectionGeneration=1;
            public Guid participantId=Guid.NewGuid(),incarnationId=Guid.NewGuid();
        }
        private class Reset { public bool worldStarted; public Reset frame {get {return this;}} public int phase; }
        private Reset gunSoulReset;
        private class Actor
        {
            public Transform transform=new Transform();
            public Actor healthHaver {get{return this;}}
            public bool IsDead;
        }
        private class EnemyState { public Actor actor=new Actor(); public string guid; }
        private class AfterImage { public void Stop() {} }
        private class PlayerShot { public AfterImage afterImage; public tk2dSprite visual; public bool neutralVisual; }
        private static class ScopedPresentationTint
        {
            public static Material BaselineForCopy(Renderer r,out bool temp) { temp=false; return r.sharedMaterial; }
        }
        private static class CompatShotShell { public static tk2dSprite CreateNeutral(string n) { return null; } }
        private void EnqueueDeferredShotDestroy(GameObject go) {}
        private readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
        private readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        private bool PeerSendable(PeerHandle p) { return !peers[p].unavailable; }
        private Peer Join(int slot)
        {
            Peer peer=new Peer { assignedSlot=slot,handle=new PeerHandle { id=slot+10 } };
            peers[peer.handle]=peer;
            return peer;
        }
        private static byte[] BuildPickupControl(byte type,int id)
        {
            byte[] b=new byte[12]; b[4]=type;
            ProjectileWire.WriteUInt32(b,8,(uint)id); return b;
        }
        private class Sent { public int target; public byte[] bytes; }
        private readonly List<Sent> sent=new List<Sent>();
        private EtgMultiplayerPlugin sink;
        private void SendWorldPacket(byte[] packet,PeerHandle to)
        {
            if(packet[4]==MsgRocketAck && to.Equals(manualPeer)) { acks++; lastAck=BitConverter.ToInt32(packet,8); }
            else sent.Add(new Sent { target=to.id,bytes=(byte[])packet.Clone() });
        }
        private bool BroadcastWorldPacket(byte[] packet)
        {
            if(packet[4]!=MsgRocketState) throw new Exception("terminal broadcast");
            broadcasts++;
            if(sink!=null) sink.HandleRocketState(packet);
            return true;
        }
        private static int checks;
        private static void Check(bool ok,string what)
        {
            checks++;
            if(!ok) throw new Exception("FAIL "+what+" at check "+checks);
        }
        private const string Owner="0123456789abcdef0123456789abcdef";
        private static RocketFrame Frame(int id,float delay)
        {
            return new RocketFrame { id=id,sequence=1,phase=2,flags=6,position=new Vector3(5,1,-2),
                rotation=32.125f,scale=new Vector2(-1,2),sprite=3,target=new Vector2(12,13),markerSprite=4,
                radius=4.5f,damage=0.5f,delay=delay,height=2.2f,markerHeight=-1.2f,
                template="小鸟🚀",ownerGuid=Owner };
        }
        private static bool Same(byte[] a,byte[] b)
        {
            if(a.Length!=b.Length) return false;
            for(int i=0;i<a.Length;i++) if(a[i]!=b[i]) return false;
            return true;
        }
        // Pre-change BinaryWriter layout as an independent byte oracle.
        private static byte[] LegacyPacket(byte type, RocketFrame frame)
        {
            byte[] name = Encoding.UTF8.GetBytes(frame.template ?? "");
            byte[] guid = Encoding.ASCII.GetBytes(frame.ownerGuid ?? "");
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(Magic);
                writer.Write(type);
                writer.Write(frame.phase);
                writer.Write(frame.flags);
                writer.Write(ProtocolRevision);
                writer.Write(frame.id);
                writer.Write(frame.sequence);
                writer.Write(frame.position.x); writer.Write(frame.position.y); writer.Write(frame.position.z);
                writer.Write(frame.rotation);
                writer.Write(frame.scale.x); writer.Write(frame.scale.y);
                writer.Write(frame.sprite);
                writer.Write(frame.target.x); writer.Write(frame.target.y);
                writer.Write(frame.markerSprite);
                writer.Write(frame.radius); writer.Write(frame.damage); writer.Write(frame.delay);
                writer.Write((ushort)name.Length); writer.Write((ushort)guid.Length);
                writer.Write(frame.height); writer.Write(frame.markerHeight);
                writer.Write(name); writer.Write(guid);
                return stream.ToArray();
            }
        }
        private static void Codec()
        {
            RocketFrame result;
            for(int i=0;i<96;i++)
            {
                RocketFrame f=Frame(i+1,i%11);
                f.ownerGuid=i%3==0 ? "etgm-dragun-advanced" : i%2==0 ? Owner : "";
                f.template=i%3==0 ? new string('界',32) : "小鸟"+i;
                f.phase=(byte)(i%3); f.flags=(byte)(i%32); f.sequence=uint.MaxValue-(uint)i;
                byte[] buf=BuildRocketPacket(MsgRocketState,f);
                Check(Same(buf,LegacyPacket(MsgRocketState,f)),"state bytes");
                Check(ReadRocketPacket(buf,null,out result) && result.template==f.template &&
                    result.ownerGuid==f.ownerGuid && result.sequence==f.sequence,"valid decode");
                f.sequence=(uint)(i+1); f.damage=8.5f; f.markerSprite=5; f.rotation=-16.125f; f.position.z=-99;
                byte[] again=BuildRocketPacket(MsgRocketState,f,buf);
                Check(object.ReferenceEquals(again,buf) && Same(again,LegacyPacket(MsgRocketState,f)),"rewrite bytes");
                byte[] end=BuildRocketPacket(MsgRocketEnd,f);
                Check(ReadRocketPacket(end,null,out result) && result.ownerGuid==f.ownerGuid,"landing identity");
                Check(!object.ReferenceEquals(end,buf) && Same(end,LegacyPacket(MsgRocketEnd,f)),"terminal owned");
            }
            var client=new EtgMultiplayerPlugin { IsClient=true };
            RocketFrame good=Frame(1,0.5f);
            byte[] packet=BuildRocketPacket(MsgRocketState,good);
            client.HandleRocketState(packet);
            RocketVisual visual=client.rocketVisuals[1];
            good.sequence=2;
            byte[] next=BuildRocketPacket(MsgRocketState,good);
            packet[80]=0xff;
            Check(!ReadRocketPacket(packet,null,out result),"strict UTF8");
            Check(!ReadRocketPacket(null,null,out result) && !ReadRocketPacket(new byte[79],null,out result),"short");
            for(int len=0;len<next.Length;len++) {
                byte[] cut=new byte[len]; Buffer.BlockCopy(next,0,cut,0,len);
                Check(!ReadRocketPacket(cut,null,out result),"truncated");
            }
            foreach(int at in new int[]{16,20,24,28,32,36,44,48,56,60,64,72,76})
            {
                byte[] bad=(byte[])next.Clone();
                ProjectileWire.WriteSingle(bad,at,float.NaN);
                client.HandleRocketState(bad);
                Check(!ReadRocketPacket(bad,null,out result) && visual.frame.sequence==1,"nan atomic");
                ProjectileWire.WriteSingle(bad,at,float.PositiveInfinity);
                Check(!ReadRocketPacket(bad,null,out result),"infinity");
            }
            foreach(int at in new int[]{8,12,40,52,56,60,64,32,36})
            {
                byte[] bad=(byte[])next.Clone();
                if(at==8||at==12) ProjectileWire.WriteUInt32(bad,at,0);
                else if(at==40 || at==52) ProjectileWire.WriteUInt32(bad,at,uint.MaxValue);
                else ProjectileWire.WriteSingle(bad,at,101f);
                Check(!ReadRocketPacket(bad,null,out result),"range");
            }
            foreach(int at in new int[]{5,6,7,68,70})
            {
                byte[] bad=(byte[])next.Clone();
                bad[at]=(byte)(at==7 ? 254 : 127);
                Check(!ReadRocketPacket(bad,null,out result),"bad header");
            }
            byte[] changed=(byte[])next.Clone();
            changed[80]^=1; client.HandleRocketState(changed);
            Check(visual.frame.sequence==1,"template mismatch");
            changed=(byte[])next.Clone(); changed[changed.Length-1]^=1; client.HandleRocketState(changed);
            Check(visual.frame.sequence==1,"guid mismatch");
            changed=(byte[])next.Clone(); ProjectileWire.WriteUInt16(changed,68,(ushort)(changed.Length-80));
            ProjectileWire.WriteUInt16(changed,70,0); client.HandleRocketState(changed);
            Check(visual.frame.sequence==1,"name/guid partition mismatch");
            client.HandleRocketState(next);
            Check(visual.frame.sequence==2 && visual.frame.template==good.template && visual.frame.ownerGuid==Owner,
                "receive buffer not retained");
            good.position.x=33; client.HandleRocketState(BuildRocketPacket(MsgRocketState,good));
            Check(visual.frame.position.x==5,"duplicate rejected");
            visual.frame.sequence=uint.MaxValue;
            good.sequence=1; client.HandleRocketState(BuildRocketPacket(MsgRocketState,good));
            Check(visual.frame.position.x==33 && visual.frame.sequence==1,"rollover");
        }

        private static void Host()
        {
            Time.unscaledTime=100;
            var host=new EtgMultiplayerPlugin();
            Peer a=host.Join(1),b=host.Join(2);
            RocketFrame f=Frame(7,0.75f);
            host.QueueRocketEnd(f);
            Check(host.sent.Count==2 && host.sent[0].target==a.handle.id && host.sent[1].target==b.handle.id &&
                Same(host.sent[0].bytes,LegacyPacket(MsgRocketEnd,f)), "frozen audience, first send matches legacy");
            Peer late=host.Join(3);
            var ack=BuildPickupControl(MsgRocketAck,7);
            host.HandleRocketAck(ack,late.handle);
            host.HandleRocketAck(ack,b.handle);
            Time.unscaledTime=100.24f;
            host.TickRocketSync(.05f);
            Check(host.sent.Count==2,"retry cadence");
            Time.unscaledTime=100.25f;
            host.TickRocketSync(.05f);
            RocketFrame decoded;
            Check(host.sent.Count==3 && host.sent[2].target==a.handle.id &&
                ReadRocketPacket(host.sent[2].bytes,null,out decoded) && decoded.delay==0.5f &&
                (decoded.flags&2)!=0,"original remaining recipient and delay");
            Time.unscaledTime=100.75f;
            host.TickRocketSync(.05f);
            Check(host.sent.Count==4 && host.sent[3].target==a.handle.id &&
                ReadRocketPacket(host.sent[3].bytes,null,out decoded) && (decoded.flags&2)==0 && decoded.delay==0,
                "expired retry uses cleanup even for legacy reader");
            var client=new EtgMultiplayerPlugin { IsClient=true };
            int hits=Exploder.calls,scans=Resources.scans;
            client.HandleRocketEnd(host.sent[3].bytes);
            client.HandleRocketEnd(host.sent[0].bytes);
            client.HandleRocketState(BuildRocketPacket(MsgRocketState,f));
            client.TickRocketSync(.1f);
            Check(client.completedRocketIds.Contains(7) && client.acks==2 && client.lastAck==7 &&
                client.rocketVisuals.Count==0 && client.rocketEnds.Count==0 && Exploder.calls==hits &&
                scans==Resources.scans,"cleanup overtakes first copy, no state or VFX revival");
            host.HandleRocketAck(ack,a.handle);
            Check(host.rocketEnds.Count==0 && host.rocketEndTimeouts==0,"final ack retires immediately");
            Time.unscaledTime=101; host.TickRocketSync(.05f);
            Check(host.sent.Count==4 && host.rocketEnds.Count==0,"all acknowledged");
            host=new EtgMultiplayerPlugin(); host.Join(1);
            host.QueueRocketEnd(Frame(8,0));
            Time.unscaledTime+=.25f; host.TickRocketSync(.05f);
            Check(host.sent.Count==2 && (host.sent[0].bytes[6]&2)!=0 && (host.sent[1].bytes[6]&2)==0,
                "immediate landing never replayed on retry");
            for(int change=0;change<11;change++)
            {
                host=new EtgMultiplayerPlugin();
                a=host.Join(1);
                host.QueueRocketEnd(f);
                switch(change) {
                    case 0: a.incarnationId=Guid.NewGuid(); break;
                    case 1: a.originBinding++; break;
                    case 2: a.connectionGeneration++; break;
                    case 3: a.participantId=Guid.NewGuid(); break;
                    case 4: a.assignedSlot=2; break;
                    case 5: host.peers.Clear(); break;
                    case 6: a.lastRx=PeerTimeout; break;
                    case 7: a.unavailable=true; break;
                    case 8: a.loadedFloor++; break;
                    case 9: host.hostFloorCounter++; break;
                    case 10: a.recoveryRequired=true; break;
                }
                if(change<5)
                {
                    host.HandleRocketAck(ack,a.handle);
                    Check(host.rocketEnds[7].recipients[0].handle.IsValid,"foreign ack");
                }
                Time.unscaledTime+=.25f; host.TickRocketSync(.05f);
                Check(host.sent.Count==1 && host.rocketEnds.Count==0,"retire, not retarget");
            }
            host=new EtgMultiplayerPlugin();
            host.Join(1).loadedFloor=6; host.Join(2).hostResumeRequired=true; host.Join(3).lastRx=9;
            host.QueueRocketEnd(f);
            Check(host.sent.Count==0 && host.rocketEnds.Count==0,"zero eligible at birth");
            host=new EtgMultiplayerPlugin(); host.Join(1);
            host.gunSoulReset=new Reset {worldStarted=true,phase=2};
            host.QueueRocketEnd(f); host.Join(2);
            Check(host.sent.Count==0 && host.rocketEnds.Count==1,"reset barrier");
            Time.unscaledTime+=1; host.gunSoulReset.phase=3; host.TickRocketSync(.05f);
            Check(host.sent.Count==1 && (host.sent[0].bytes[6]&2)==0,"no reset replay");
            Time.unscaledTime+=PeerTimeout; host.TickRocketSync(.05f);
            Check(host.rocketEnds.Count==0 && host.rocketEndTimeouts==1,"no permanent unacknowledged work");
        }

        private static void Client()
        {
            Time.unscaledTime=50;
            var c=new EtgMultiplayerPlugin { IsClient=true,ready=false,queueAge=.125f };
            var f=Frame(10,1);
            f.ownerGuid="etgm-dragun-advanced";
            var asset=new SkyRocket { name=f.template,SpawnObject=new GameObject() };
            asset.ExplosionData.effect=new object();
            Resources.assets=new[]{asset};
            int hits=Exploder.calls;
            c.HandleRocketState(BuildRocketPacket(MsgRocketState,f));
            byte[] terminal=BuildRocketPacket(MsgRocketEnd,f);
            c.HandleRocketEnd(terminal);
            c.TickRocketSync(.1f);
            Check(c.rocketVisuals.Count==0 && c.rocketEnds.Count==1 && c.acks==0,"gate pending");
            Time.unscaledTime+=.25f;
            c.queueAge=0; c.HandleRocketEnd(terminal);
            c.ready=true; c.TickRocketSync(.1f);
            Check(c.acks==1 && c.rocketEnds.Count==0 && Exploder.calls==hits+1 && Exploder.last.explosionDelay==.625f &&
                Exploder.last.damageToPlayer==.5f && Exploder.last.damage==0 && !Exploder.last.doForce &&
                Exploder.last.effect==asset.ExplosionData.effect && asset.SpawnVfx.calls==1 &&
                UnityEngine.Object.instances==1,"arrival age, duplicate not extending, one native local presentation");
            c.HandleRocketEnd(terminal); c.TickRocketSync(.1f);
            Check(c.acks==2 && asset.SpawnVfx.calls==1 && Exploder.calls==hits+1,"duplicate ack without damage");
            f.id++; f.delay=.25f; c.ready=false;
            c.HandleRocketEnd(BuildRocketPacket(MsgRocketEnd,f));
            Time.unscaledTime+=.5f; c.TickRocketSync(.1f); c.ready=true; c.TickRocketSync(.1f);
            Check(c.acks==3 && c.rocketEnds.Count==0 && Exploder.calls==hits+1,"expiry through gate");
            f.id++; f.delay=1; c.HandleRocketEnd(BuildRocketPacket(MsgRocketEnd,f));
            f.flags=4; c.HandleRocketEnd(BuildRocketPacket(MsgRocketEnd,f)); c.TickRocketSync(.1f);
            Check(c.acks==4 && Exploder.calls==hits+1,"cleanup cancels pending");
            f.id++; f.delay=0; f.flags=6; c.queueAge=.001f;
            c.HandleRocketEnd(BuildRocketPacket(MsgRocketEnd,f)); c.TickRocketSync(.1f);
            Check(Exploder.calls==hits+2 && Exploder.last.explosionDelay==0,"zero-delay same batch");
            f.id++; c.queueAge=.1f;
            c.HandleRocketEnd(BuildRocketPacket(MsgRocketEnd,f)); c.TickRocketSync(.1f);
            Check(Exploder.calls==hits+2 && c.acks==6,"late zero-delay");
            f.id++; c.queueAge=0; f.flags=2;
            c.HandleRocketEnd(BuildRocketPacket(MsgRocketEnd,f)); c.TickRocketSync(.1f);
            Check(Exploder.calls==hits+2 && c.acks==7 && asset.SpawnVfx.calls==3,"non-exploding landing");
            f.id++; f.flags=6; f.delay=2;
            c.HandleRocketEnd(BuildRocketPacket(MsgRocketEnd,f)); f.delay=.5f;
            c.HandleRocketEnd(BuildRocketPacket(MsgRocketEnd,f)); c.TickRocketSync(.1f);
            Check(Exploder.calls==hits+3 && Exploder.last.explosionDelay==.5f,"shorter deadline wins");
        }

        private static void Missing()
        {
            Time.unscaledTime=10;
            Resources.assets=new SkyRocket[0];
            var c=new EtgMultiplayerPlugin { IsClient=true };
            RocketFrame f=Frame(1,3);
            int hits=Exploder.calls,scans=Resources.scans;
            for(int i=1;i<=1024;i++)
            {
                f.id=i;
                c.HandleRocketEnd(BuildRocketPacket(MsgRocketEnd,f));
            }
            c.TickRocketSync(.01f);
            Check(c.rocketEnds.Count==0 && c.acks==1024 && c.completedRocketIds.Count==1024 &&
                c.rocketVisualRetries.Count==256 && c.rocketMissingLandingVisuals==768 && c.logs==1,
                "1024 unresolved ends settled, bounded optional work");
            Check(Exploder.calls==hits+1024 && Exploder.last.explosionDelay==3 && Exploder.last.damageToPlayer==f.damage &&
                Exploder.last.damageRadius==f.radius && Exploder.where.x==f.target.x && Exploder.where.y==f.target.y &&
                Exploder.last.doDamage && Exploder.last.damage==0 && !Exploder.last.doDestroyProjectiles &&
                !Exploder.last.isFreezeExplosion && !Exploder.last.doForce && !Exploder.last.breakSecretWalls &&
                !Exploder.last.playDefaultSFX && Exploder.last.effect==null && !Exploder.last.doScreenShake,
                "template-independent player-only data");
            Check(Resources.scans==scans+1,"single cached miss");
            f.id++; f.template="present"; f.delay=0;
            SkyRocket available=new SkyRocket {name=f.template};
            Resources.assets=new[]{available};
            c.HandleRocketEnd(BuildRocketPacket(MsgRocketEnd,f)); c.TickRocketSync(.01f);
            Check(c.acks==1025 && c.lastAck==1025 && available.SpawnVfx.calls==1 &&
                Exploder.calls==hits+1025 && c.rocketEnds.Count==0,"next valid event not starved");
            Time.unscaledTime=11.99f; c.TickRocketSync(.01f);
            Check(Resources.scans==scans+2,"cooldown");
            Time.unscaledTime=12; c.TickRocketSync(.01f);
            Check(Resources.scans==scans+3 && c.rocketVisualRetries.Count==0 &&
                c.rocketMissingLandingVisuals==1024 && c.acks==1025 && Exploder.calls==hits+1025,"single retry exhausted");
            for(int i=0;i<50;i++) { Time.unscaledTime+=2; c.TickRocketSync(.01f); }
            Check(Resources.scans==scans+3 && Exploder.calls==hits+1025,"no perpetual scan or damage");
            c.ClearRocketState();
            f=Frame(1,4);
            byte[] terminal=BuildRocketPacket(MsgRocketEnd,f);
            c.HandleRocketEnd(terminal); c.TickRocketSync(.05f);
            SkyRocket recovered=new SkyRocket { name=f.template };
            Resources.assets=new[]{recovered};
            c.HandleRocketEnd(terminal);
            Time.unscaledTime+=2; c.TickRocketSync(.05f);
            Check(c.rocketVisualRetries.Count==0 && recovered.SpawnVfx.calls==1 &&
                Exploder.calls==hits+1026 && c.acks==1027,"late template recovers visual only");
            c.ClearRocketState();
            c.failLookup=true;
            c.HandleRocketEnd(terminal); c.TickRocketSync(.05f);
            Check(Exploder.calls==hits+1027 && c.acks==1028 && c.rocketEnds.Count==0 &&
                c.rocketVisualRetries.Count==1,"resource exception settles");
            c.ClearRocketState(); c.failLookup=false;
            Time.unscaledTime+=2; c.TickRocketSync(.05f);
            Check(c.completedRocketIds.Count==0 && c.rocketVisualRetries.Count==0 && recovered.SpawnVfx.calls==1,
                "no delayed resurrection on floor change");
            f.delay=.1f; f.template="another missing";
            c.HandleRocketEnd(BuildRocketPacket(MsgRocketEnd,f)); c.TickRocketSync(.05f);
            Check(c.rocketVisualRetries.Count==0 && Exploder.calls==hits+1028 && c.acks==1029,
                "no retry outside impact deadline");
        }

        private static long Warm()
        {
            var host=Instance=new EtgMultiplayerPlugin();
            var client=host.sink=new EtgMultiplayerPlugin { IsClient=true };
            Time.unscaledTime=0;
            var rocket=new SkyRocket();
            var prefab=new SkyRocket { name="日光" };
            prefab.gameObject.name=prefab.name;
            Resources.assets=new[]{prefab};
            host.enemyStates.Add(1,new EnemyState { guid=Owner });
            NetworkRocketSpawnPostfix(prefab.gameObject,rocket.gameObject);
            for(int i=0;i<512;i++) {
                NetworkRocketUpdatePostfix(rocket);
                host.TickRocketSync(.05f); client.TickRocketSync(.05f);
            }
            HostRocket active=host.hostRockets[rocket.GetInstanceID()];
            var state=active.statePacket;
            var visual=client.rocketVisuals[1];
            var firstName=visual.frame.template;
            var firstOwner=visual.frame.ownerGuid;
            int scans=Resources.scans, sends=host.broadcasts;
            Check(visual.marker!=null && visual.body!=null && firstOwner==Owner && visual.frame.phase==2 &&
                visual.frame.target.x==17 && visual.frame.target.y==-3,"warm fixture active");
            var allocated=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread"));
            allocated();
            long before=allocated();
            for(int i=0;i<8192;i++)
            {
                Time.unscaledTime+=.05f;
                rocket.sprite.transform.position=new Vector3(i,i+1,-i);
                rocket.sprite.spriteId=i%16;
                NetworkRocketUpdatePostfix(rocket);
                host.TickRocketSync(.05f);
                client.TickRocketSync(.05f);
            }
            long delta=allocated()-before;
            Check(host.broadcasts==sends+8192 && visual.frame.sequence==512+8192 && visual.frame.position.x==8191 &&
                visual.frame.sprite==15 && object.ReferenceEquals(state,active.statePacket) &&
                object.ReferenceEquals(firstName,visual.frame.template) && object.ReferenceEquals(firstOwner,visual.frame.ownerGuid)
                && Resources.scans==scans,"8192 state updates received and drawn");
            Check(delta==0,"warm-path bytes="+delta);
            host.Join(1);
            rocket.SetTimer(0); NetworkRocketUpdatePostfix(rocket);
            Check(host.hostRockets.Count==0 && host.rocketEnds.Count==1 && (host.sent[0].bytes[6]&2)!=0 &&
                !object.ReferenceEquals(state,host.rocketEnds[1].packet) && state[4]==MsgRocketState,
                "native typed field getter and end buffer independence");
            host.ClearRocketState(); client.ClearRocketState();
            Check(host.rocketEnds.Count==0 && client.rocketVisuals.Count==0,"combined cleanup");
            return delta;
        }

        public static string Run()
        {
            var plugin=new EtgMultiplayerPlugin();
            var teammate=new tk2dSprite();
            teammate.gameObject.component=new MeshFilter();
            var source=new tk2dBaseSprite();
            foreach(int layer in new[]{10,13,26,27,28,22,10}) {
                plugin.rocketSyncTailState.teammateShotVisualPool.Push(teammate);
                source.gameObject.layer=layer;
                var reused=plugin.AcquireTeammateShotVisual(source,"shot");
                Check(ReferenceEquals(reused,teammate) && reused.renderer.enabled,"reacquire pooled sprite");
                Check(reused.gameObject.layer==(layer==10 || layer==27 ? 22 : layer),"reused projectile layer");
            }
            teammate.allowDefaultLayer=true;
            plugin.rocketSyncTailState.teammateShotVisualPool.Push(teammate);
            Check(plugin.AcquireTeammateShotVisual(source,"shot").gameObject.layer==10,"allowed default layer");
            Codec(); Host(); Client(); Missing();
            long bytes=Warm();
            return "R11B PASS checks="+checks+" failures=0 warmIterations=8192 allocatedBytes="+bytes+
                " missingSettled=1024 wire=255 compat=413 nativeUnityExecution=false";
        }
    }
}
'@
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([char]92)
if ($tempRoot.StartsWith('\\')) { throw 'Local TEMP required.' }
for ($dir = Get-Item -LiteralPath $tempRoot; $null -ne $dir; $dir = $dir.Parent) {
    if ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected TEMP ancestor link: $dir" }
}
$scratch = Join-Path $tempRoot ('etgm-r11b-' + [Guid]::NewGuid().ToString('N'))
$owned = New-Item -ItemType Directory -Path $scratch
$created = $owned.CreationTimeUtc
$oldTemp, $oldTmp = $env:TEMP, $env:TMP
$cs = Join-Path $scratch 'RocketFixture.cs'
$dll = Join-Path $scratch 'RocketFixture.dll'
try {
    $env:TEMP = $env:TMP = $scratch
    [IO.File]::WriteAllText($cs, $fixture, [Text.UTF8Encoding]::new($true))
    & $compiler /nologo /langversion:5 /optimize+ /target:library /nowarn:0414,0649 "/out:$dll" $cs @inputs
    if ($LASTEXITCODE -ne 0) { throw "C# 5 compilation failed: $LASTEXITCODE" }
    $asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
    $asm.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('Run').Invoke($null,$null)
}
finally {
    $env:TEMP, $env:TMP = $oldTemp, $oldTmp
    $current = Get-Item -LiteralPath $scratch -Force
    if ($current.FullName -ine $scratch -or $current.CreationTimeUtc -ne $created -or
        [IO.Path]::GetDirectoryName($scratch) -ine $tempRoot -or $current.Name -notmatch '^etgm-r11b-[0-9a-f]{32}$') {
        throw 'Rocket fixture output identity changed.'
    }
    for ($dir = $current; $null -ne $dir; $dir = $dir.Parent) {
        if ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected scratch ancestor link.' }
    }
    foreach ($p in $cs, $dll) {
        if (Test-Path -LiteralPath $p) {
            $item = Get-Item -LiteralPath $p -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw "Unexpected Rocket fixture output: $p"
            }
            [IO.File]::Delete($p)
        }
    }
    [IO.Directory]::Delete($scratch, $false)
}
