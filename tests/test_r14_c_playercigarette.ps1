#requires -Version 7.0
# Offline .NET Framework. Real plugin segment, Visual, PoolReference, Wire and protocol.
# No game install or external test inputs. Unity/tk2d, Harmony, time and transport are stubs.
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

$repo = Split-Path -Parent $PSScriptRoot
function Plain([string]$path) {
    for ($node = Get-Item -Force -LiteralPath $path; $null -ne $node;) {
        if ($node.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $path" }
        if ($node.PSIsContainer) { $node = $node.Parent } else { $node = $node.Directory }
    }
}
Plain $PSCommandPath
Plain (Join-Path $repo 'src')
$units = 'EtgMultiplayerPlayerCigarette','PlayerCigaretteWire','PlayerCigaretteVisual','PlayerCigarettePoolReference',
    'EtgMultiplayerProjectileWire' | ForEach-Object {
        $path = Resolve-EtgmSrc $repo "$_.cs"
        Plain $path
        $path
    }
$protocol = Resolve-EtgmSrc $repo 'EtgMultiplayerProtocol.cs'
Plain $protocol
$source = [IO.File]::ReadAllText($protocol)
$start = $source.IndexOf('public static class WireProtocol',[StringComparison]::Ordinal)
$stop = $source.IndexOf('// Immutable identity of one host',[StringComparison]::Ordinal)
if ($start -lt 0 -or $stop -le $start) { throw 'WireProtocol source not found' }
$cs = @'
using System;
using System.Text;
using UnityEngine;
using W = EtgMultiplayer.PlayerCigaretteWire;
namespace HarmonyLib {
    public class Harmony { public void Patch(object method, HarmonyMethod postfix) {} }
    public class HarmonyMethod { public HarmonyMethod(Type type, string name) {} }
    public static class AccessTools { public static object Method(Type type, string name) { return null; } }
}
namespace UnityEngine {
    public static class Time { public static float unscaledTime; }
    public class Object {
        public bool destroyed;
        public static void Destroy(Object o) { o.destroyed=true; }
    }
    public class MonoBehaviour : Component {}
    public struct Vector2 { public float x,y; public Vector2(float x,float y) { this.x=x;this.y=y; } }
    public struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z) { this.x=x;this.y=y;this.z=z; }
    }
    public struct Color32 {
        public byte r,g,b,a;
        public Color32(byte r,byte g,byte b,byte a) { this.r=r;this.g=g;this.b=b;this.a=a; }
    }
    public struct Color {
        public float r,g,b,a;
        public Color(float r,float g,float b,float a) { this.r=r;this.g=g;this.b=b;this.a=a; }
    }
    public struct Quaternion {
        public Vector3 euler;
        public static Quaternion Euler(Vector3 v) { return new Quaternion { euler=v }; }
    }
    public class Transform {
        public Vector3 position,eulerAngles,lossyScale,localScale;
        public Quaternion rotation;
    }
    public class Shader { public string name; }
    public class Texture {}
    public class Material : Object {
        public Material() {}
        public Material(Material basis) { CopyPropertiesFromMaterial(basis); }
        public Texture mainTexture;
        public Shader shader;
        public Vector2 mainTextureScale,mainTextureOffset;
        public int renderQueue;
        public Color tint;
        public void CopyPropertiesFromMaterial(Material m) { shader=m.shader; }
        public Color GetColor(string name) { return tint; }
        public void SetColor(string name, Color value) { tint=value; }
    }
    public class Renderer : Component {
        public bool enabled=true;
        public Material sharedMaterial;
        public int sortingLayerID,sortingOrder;
    }
    public class ParticleSystemRenderer : Renderer {
        public int renderMode,alignment,sortMode;
        public float minParticleSize,maxParticleSize,normalDirection,sortingFudge;
        public Vector3 pivot;
    }
    public class Component : Object {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T:Component { return gameObject.GetComponent<T>(); }
    }
    public class GameObject : Object {
        public readonly Transform transform=new Transform();
        public bool activeInHierarchy=true;
        public int layer;
        readonly Component[] parts=new Component[8];
        int used;
        public GameObject(string name) {}
        public void SetActive(bool active) { activeInHierarchy=active; }
        public T AddComponent<T>() where T:Component,new() {
            var item=new T(); item.gameObject=this; parts[used++]=item;
            if(item is ParticleSystem) AddComponent<ParticleSystemRenderer>();
            return item;
        }
        public T GetComponent<T>() where T:Component {
            for(int i=0;i<used;i++) if(parts[i] is T) return (T)parts[i];
            return null;
        }
    }
    public enum ParticleSystemSimulationSpace { Local,World }
    public class ParticleSystem : Component {
        public struct Particle {
            public Vector3 position;
            public Color32 startColor;
            public float startSize,rotation,startLifetime,remainingLifetime;
            public uint randomSeed;
            public float GetCurrentSize(ParticleSystem s) { return startSize; }
            public Color32 GetCurrentColor(ParticleSystem s) { return startColor; }
        }
        public class MainModule {
            public int maxParticles=1000,scalingMode;
            public bool playOnAwake;
            public ParticleSystemSimulationSpace simulationSpace;
        }
        public class Module { public bool enabled=true; }
        public readonly MainModule main=new MainModule();
        public readonly Module shape=new Module(), emission=new Module();
        public Particle[] data=new Particle[1000];
        public int count,sets;
        public bool paused;
        public int GetParticles(Particle[] dst) {
            int n=Math.Min(dst.Length,count); Array.Copy(data,dst,n); return n;
        }
        public void SetParticles(Particle[] src,int n) {
            Array.Copy(src,data,n); count=n; sets++;
        }
        public void Pause(bool children) { paused=true; }
        public void Stop(bool children) {}
        public void Clear(bool children) { count=0; }
    }
}
public class tk2dSpriteCollectionData {
    public tk2dSpriteCollectionData inst { get { return this; } }
    public object[] spriteDefinitions=new object[8];
    public Material[] materialInsts=new Material[] { new Material(), new Material() };
}
public class tk2dBaseSprite { public enum SpriteMaterialOverrideMode { OVERRIDE_MATERIAL_COMPLEX } }
public class tk2dSprite : Component {
    public tk2dSpriteCollectionData Collection;
    public bool FlipX,FlipY,IsPerpendicular,ignoresTiltworldDepth;
    public int spriteId;
    public Vector3 scale;
    public Color32 color;
    public float HeightOffGround;
    public Renderer renderer=new Renderer();
    public tk2dBaseSprite.SpriteMaterialOverrideMode OverrideMaterialMode;
    public void SetSprite(tk2dSpriteCollectionData c, int id) { Collection=c;spriteId=id; }
    public void ForceRotationRebuild() {}
}
public class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; }
public class tk2dSpriteAnimationClip { public string name; public tk2dSpriteAnimationFrame[] frames; }
public class tk2dSpriteAnimator : Component {
    public tk2dSpriteAnimator Library { get { return this; } }
    public tk2dSpriteAnimationClip[] clips;
    public tk2dSpriteAnimationClip CurrentClip;
    public bool Playing;
    public int CurrentFrame;
    public int GetClipIdByName(string name) { return 0; }
}
public static class ShaderCache {
    public static readonly Shader shader=new Shader { name=W.PitfallShader };
    public static Shader Acquire(string name) { return shader; }
}
public class CigaretteItem : Component { public GameObject smokeSystem; }
public class SpawnObjectPlayerItem {
    public int PickupObjectId=W.ItemId;
    public bool IsCigarettes=true;
    public GameObject spawnedPlayerObject,objectToSpawn;
}
public class PlayerController {}
public class GameManager {
    public static readonly GameManager Instance=new GameManager();
    public bool IsLoadingLevel;
    public PlayerController PrimaryPlayer=new PlayerController();
}
public static class PickupObjectDatabase {
    public static SpawnObjectPlayerItem item;
    public static object GetById(int id) { return id==W.ItemId?item:null; }
}

namespace EtgMultiplayer {
'@
$cs += $source.Substring($start,$stop-$start)
$cs += @'
public partial class EtgMultiplayerPlugin {
    const byte ProtocolRevision=WireProtocol.Revision;
    const int MaxPeers=3;
    const float ProjectileSnapshotInterval=.05f;
    static EtgMultiplayerPlugin Instance;
    class Peer { public byte assignedSlot; public uint originBinding; }
    Peer[] owners=new Peer[4];
    bool sessionStarted=true,ready=true,IsClient;
    byte mySlot;
    int manualPeer=9,hostFloorCounter=4;
    uint currentEnvelopeBinding;
    bool LocalVitalsReady() { return ready; }
    Peer PlayerShotPeer(int slot) { return owners[slot]; }
    EtgMultiplayerPlugin next;
    int sends,broadcasts,relays,drop,events;
    bool nest,throwNext;
    byte[][] expected;
    int matched;
    static int checks,failures,fragments;
    static void Check(bool ok,string name) {
        checks++;
        if(!ok) { failures++; if(failures<12) Console.WriteLine("FAIL "+name); }
    }
    static bool Equal(byte[] a,byte[] b) {
        if(a.Length!=b.Length) return false;
        for(int i=0;i<a.Length;i++) if(a[i]!=b[i]) return false;
        return true;
    }
    static EtgMultiplayerPlugin Node(byte slot) {
        var p=new EtgMultiplayerPlugin { IsClient=slot!=0,mySlot=slot };
        for(byte i=0;i<4;i++) p.owners[i]=new Peer { assignedSlot=i,originBinding=(uint)(50+i) };
        return p;
    }
    void Receive(byte[] b) {
        if(!W.Valid(b,ProtocolRevision)) throw new Exception("wire boundary");
        var peer=owners[b[5]];
        currentEnvelopeBinding=peer.originBinding;
        if(IsClient) ReceivePlayerCigarette(b); else HandlePlayerCigaretteUplink(b,peer);
    }
    void RelayWrappedPoseForOrigin(byte[] b,ushort floor,Peer from) {
        if(floor!=4 || from.assignedSlot!=b[5]) throw new Exception("relay");
        relays++; if(next!=null) next.Receive(b);
    }
    void Deliver(byte[] b) {
        if(b[4]==W.EventMessage) events++;
        if(expected!=null) {
            Check(matched<expected.Length && Equal(expected[matched],b),"exact fragment bytes");
            matched++; fragments++;
        }
        if(nest) {
            nest=false; byte[] before=(byte[])b.Clone();
            cigaretteNextSample=0; TickPlayerCigarette();
            Check(Equal(before,b),"nested sample cannot stomp current fragment");
        }
        if(throwNext) { throwNext=false; throw new InvalidOperationException("test send"); }
        if(drop>0) { drop--; return; }
        if(next!=null) next.Receive(b);
    }
    void SendWorldPacket(byte[] b,int target) {
        if(!IsClient || target!=9) throw new Exception("unicast");
        sends++; Deliver(b);
    }
    bool BroadcastWorldPacket(byte[] b) {
        if(IsClient) throw new Exception("broadcast");
        broadcasts++; Deliver(b); return true;
    }
    static GameObject Prefab() {
        var root=new GameObject("source"); root.layer=8;
        var sprite=root.AddComponent<tk2dSprite>();
        sprite.Collection=new tk2dSpriteCollectionData(); sprite.spriteId=4;
        sprite.renderer.sortingLayerID=-19; sprite.renderer.sortingOrder=-2;
        sprite.FlipX=true; sprite.IsPerpendicular=true;
        sprite.scale=new Vector3(2,3,-4); sprite.HeightOffGround=1.5f;
        sprite.color=new Color32(10,22,33,44);
        var m=sprite.renderer.sharedMaterial=sprite.Collection.materialInsts[1];
        m.shader=ShaderCache.shader; m.renderQueue=2070; m.tint=new Color(-1,2,3,4);
        m.mainTextureScale=new Vector2(2,3); m.mainTextureOffset=new Vector2(4,5);
        var a=root.AddComponent<tk2dSpriteAnimator>();
        a.Playing=true; a.CurrentClip=new tk2dSpriteAnimationClip { name="test",frames=new[] {
            new tk2dSpriteAnimationFrame { spriteCollection=sprite.Collection } } };
        a.clips=new[] { a.CurrentClip };
        var go=root.AddComponent<CigaretteItem>().smokeSystem=new GameObject("trail"); go.layer=7;
        var smoke=go.AddComponent<ParticleSystem>();
        smoke.main.simulationSpace=ParticleSystemSimulationSpace.World;
        go.GetComponent<ParticleSystemRenderer>().sortingOrder=-5;
        for(int i=0;i<W.MaxParticles;i++) smoke.data[i]=UnityParticle(Particle(i));
        return root;
    }
    static W.Particle Particle(int i) {
        return new W.Particle { Position=new Vector3(i,-i,.125f),Size=i+.25f,Rotation=-i*.5f,
            StartLifetime=3,RemainingLifetime=2,Color=new Color32(77,(byte)i,90,17),Seed=0xa0000000u+(uint)i };
    }
    static ParticleSystem.Particle UnityParticle(W.Particle p) {
        return new ParticleSystem.Particle { position=p.Position,startSize=p.Size,rotation=p.Rotation,
            startLifetime=p.StartLifetime,remainingLifetime=p.RemainingLifetime,startColor=p.Color,randomSeed=p.Seed };
    }
    CigaretteSource Spawn(int count) {
        Instance=this;
        var item=new SpawnObjectPlayerItem { spawnedPlayerObject=Prefab() };
        PlayerCigaretteSpawnPostfix(item,GameManager.Instance.PrimaryPlayer);
        var src=cigaretteSources[cigaretteSources.Count-1];
        src.Smoke.count=count;
        return src;
    }
    CigaretteView View(uint slot,uint id) { return cigaretteViews[((ulong)slot<<32)|id]; }
    static W.Frame Sample(uint seq,int n,uint id=1,byte slot=1) {
        var f=new W.Frame { Slot=slot,Instance=id,Sequence=seq,SourceTick=seq+111,
            Flags=1023,RootLayer=30,SmokeLayer=21,SimulationSpace=1,
            Sprite=5,Clip=0,Material=1,Height=-.25f,Color=new Color32(77,178,9,2),
            RootSortingLayer=-47,RootSortingOrder=21,SmokeSortingLayer=53,SmokeSortingOrder=-31,RenderQueue=2222,
            SpriteScale=new Vector3(15,-96,73),TextureScale=new Vector2(-.5f,.75f),TextureOffset=new Vector2(1,2),
            OverrideColor=new Color(-1,.125f,.5f,2),
            Root=new W.Pose { Position=new Vector3(3,-4,5),Euler=new Vector3(9,8,7),Scale=new Vector3(-2,2,1) },
            Smoke=new W.Pose { Position=new Vector3(-1,2,-3),Euler=new Vector3(34,45,56),Scale=new Vector3(6,5,4) },
            Particles=new W.Particle[n] };
        for(int i=0;i<n;i++) f.Particles[i]=Particle(i);
        return f;
    }
    static byte[][] Pack(uint seq,int n,bool evt=false,uint id=1,byte slot=1) {
        return W.Encode(Sample(seq,n,id,slot),ProtocolRevision,evt);
    }
    static byte[] End(uint seq,uint id=1,byte slot=1) {
        return W.Encode(new W.Frame { Instance=id,Slot=slot,Sequence=seq },ProtocolRevision,true)[0];
    }
    void All(byte[][] packets) { foreach(var b in packets) Receive(b); }
    void Step() { Time.unscaledTime+=.0625f; TickPlayerCigarette(); }
    static void Parity() {
        var c=Node(1); var h=c.next=Node(0);
        var src=new CigaretteSource();
        // All lengths, including 32 chunks, exact multiples, and every 4-byte split.
        for(int n=0;n<=W.MaxParticles;n++) {
            var f=Sample((uint)n+1,n);
            bool evt=(n&1)==0;
            src.Current=f; src.Count=n; src.Particles=f.Particles;
            c.expected=W.Encode(f,ProtocolRevision,evt); c.matched=0;
            c.SendCigarette(src,evt);
            Check(c.matched==c.expected.Length,"fragment count");
            var v=h.View(1,1); var smoke=v.Trail.Smoke;
            Check(v.Applied==f.Sequence && smoke.count==n && smoke.paused,"applied length");
            // Re-encode the independently decoded fields and Unity particles.
            var decoded=v.Frame;
            decoded.Particles=new W.Particle[n];
            for(int i=0;i<n;i++) {
                var p=smoke.data[i];
                decoded.Particles[i]=new W.Particle { Position=p.position,Size=p.startSize,Rotation=p.rotation,
                    StartLifetime=p.startLifetime,RemainingLifetime=p.remainingLifetime,Color=p.startColor,Seed=p.randomSeed };
            }
            var round=W.Encode(decoded,ProtocolRevision,evt);
            bool same=round.Length==c.expected.Length;
            for(int i=0;same && i<round.Length;i++) same=Equal(round[i],c.expected[i]);
            Check(same,"decoded fields and Unity particles match wire");
            decoded.Particles=new W.Particle[0];
        }
        var view=h.View(1,1);
        var renderer=view.Trail.Smoke.GetComponent<ParticleSystemRenderer>();
        Check(view.Trail.Smoke.transform.position.x==-1 && view.Trail.Smoke.transform.rotation.euler.y==45 &&
            view.Trail.Smoke.transform.localScale.y==5 && view.Trail.Smoke.gameObject.layer==21 &&
            (int)view.Trail.Smoke.main.simulationSpace==1 && renderer.sortingOrder==-31 &&
            renderer.sortingLayerID==53 && renderer.enabled && view.Root.Root.spriteId==5 &&
            view.Root.Root.renderer.sharedMaterial.renderQueue==2222,"real visual properties");
        Check(view.Events.Body!=view.State.Body,"independent assembly storage");
        var storage=view.State.Body; var particles=view.Particles;
        h.All(Pack(1002,2)); h.All(Pack(1003,0));
        Check(view.Trail.Smoke.count==0 && view.Count==0 && storage==view.State.Body &&
            particles==view.Particles && view.State.Length==W.BodySize,"shrink without stale tail or reallocation");
    }
    static void AssemblyAndMalformed() {
        var h=Node(0);
        var a=Pack(3,65,true); var b=Pack(4,72);
        h.Receive(a[1]); h.Receive(b[2]); h.Receive(a[1]); h.Receive(b[0]);
        var v=h.View(1,1); Check(v.Applied==0,"interleaving remains partial");
        h.Receive(a[2]); h.Receive(a[0]);
        Check(v.Applied==3 && v.Count==65,"older event finishes independently");
        h.Receive(b[1]); Check(v.Applied==4 && v.Count==72,"newer state finishes");
        h.All(a); Check(v.Applied==4,"late event cannot roll state back");
        var first=Pack(5,70); var second=Pack(6,70);
        h.Receive(first[0]); h.Receive(second[1]); h.Receive(first[1]); h.Receive(first[2]);
        h.Receive(Pack(6,65)[0]);
        var wrong=(byte[])second[0].Clone(); wrong[16]^=1;
        h.Receive(wrong); h.Receive(second[2]); Check(v.Applied==4,"stale, length and source tick mismatch");
        h.Receive(second[0]); Check(v.Applied==6,"newest complete");
        Time.unscaledTime+=.25f;
        float deadline=v.Expires;
        int invalid=0;
        for(int which=0;which<19;which++) {
            byte[] p=Pack(7,1)[0];
            int o=W.HeaderSize;
            switch(which) {
                case 0: p[o+1]|=4; break;
                case 1: p[o+2]=32; break;
                case 2: p[o+3]=32; break;
                case 3: p[o+122]=2; break;
                case 4: p[o+123]=1; break;
                case 5: p[o+120]=2; break;
                case 6: p[o]&=253; break;
                case 7: p[o]&=254; break;
                case 8: ProjectileWire.WriteSingle(p,o+20,float.NaN); break;
                case 9: ProjectileWire.WriteSingle(p,o+68,float.PositiveInfinity); break;
                case 10: ProjectileWire.WriteSingle(p,o+108,float.NaN); break;
                case 11: ProjectileWire.WriteSingle(p,o+156,float.NegativeInfinity); break;
                case 12: ProjectileWire.WriteSingle(p,o+160,float.NaN); break;
                case 13: ProjectileWire.WriteSingle(p,o+176,float.NaN); break;
                case 14: ProjectileWire.WriteSingle(p,o+172,-1); break;
                case 15: ProjectileWire.WriteSingle(p,o+180,0); break;
                case 16: ProjectileWire.WriteSingle(p,o+184,-1); break;
                case 17: ProjectileWire.WriteSingle(p,o+184,4); break;
                case 18: ProjectileWire.WriteSingle(p,o+184,float.NaN); break;
            }
            Check(W.Valid(p,ProtocolRevision) && new W.Assembly().Add(p)==null,"oracle rejects invalid body");
            h.Receive(p);
            if(v.Applied==6 && v.Expires==deadline && v.Trail.Smoke.count==70) invalid++;
        }
        Check(invalid==19,"malformed cannot apply or renew");
        h.All(Pack(7,1)); Check(v.Applied==7,"corrected same sequence");
        var pending=Pack(8,65); h.Receive(pending[0]); h.Receive(End(9));
        h.All(pending); h.Receive(End(10));
        Check(h.cigaretteViews.Count==0 && v.Trail.Smoke==null && v.Root.Root==null,"end drops partial and both visuals");
    }
    static void LossAndTimeout() {
        Time.unscaledTime=5;
        var c=Node(1); var h=c.next=Node(0); var src=c.Spawn(33);
        c.nest=true; c.TickPlayerCigarette();
        var v=h.View(1,1); var smoke=v.Trail.Smoke;
        Check(c.sends==2 && h.relays==2 && v.Count==33,"client uplink");
        src.Smoke.count=0; c.drop=1;
        c.Step(); Check(smoke.count==33,"lost clear");
        c.Step(); Check(smoke.count==0 && smoke.paused,"restated clear");
        c.Step(); int sent=c.sends; c.Step();
        Check(c.sends==sent,"clear burst finite");
        Time.unscaledTime+=.5f; c.TickPlayerCigarette(); h.TickPlayerCigarette();
        Check(c.sends==sent+1 && h.View(1,1)==v,"unchanged root heartbeat");
        src.Smoke.count=3; c.Step();
        Check(smoke.count==3,"new particles after clear");
        src.Root=null; c.Step(); c.Step();
        Check(v.Root.Root==null && v.Trail.Smoke==smoke && smoke.count==3 &&
            v.Frame.RootLayer==0 && v.Frame.Clip==ushort.MaxValue && v.Frame.RenderQueue==0,"smoke survives root teardown");
        src.Smoke=null; c.drop=1; int e=c.events;
        c.Step(); Check(h.cigaretteViews.Count==1,"lost terminal");
        c.Step(); Check(h.cigaretteViews.Count==0 && smoke.gameObject.destroyed,"restated terminal");
        c.Step(); c.Step(); h.All(Pack(100,1));
        Check(c.events==e+3 && c.cigaretteSources.Count==0 && src.Reference.Source==null &&
            h.cigaretteViews.Count==0,"bounded end, source detached, no resurrection");

        c=Node(1); h=c.next=Node(0); src=c.Spawn(50); c.Step();
        v=h.View(1,1); smoke=v.Trail.Smoke;
        float due=v.Expires;
        src.Root=null; src.Smoke=null; c.drop=3; c.Step(); c.Step(); c.Step();
        h.ready=false; Time.unscaledTime=due-.0625f;
        h.All(Pack(1,50)); h.Receive(Pack(7,70)[1]); h.Receive(Pack(8,70,true,2)[0]);
        h.TickPlayerCigarette();
        Check(v.Expires==due && v.Trail.Smoke!=null && c.cigaretteSources.Count==0,"duplicate and partial cannot renew");
        Time.unscaledTime=due; h.TickPlayerCigarette();
        Check(!h.cigaretteViews.ContainsKey((1UL<<32)|1) && smoke.gameObject.destroyed,"expiry at deadline even without local vitals");
        h.All(Pack(1,50)); Check(h.cigaretteViews.Count==1,"expired duplicate cannot recreate");
        Time.unscaledTime+=CigaretteLease; h.TickPlayerCigarette();
        Check(h.cigaretteViews.Count==0,"orphan fragments expire");
        h.All(Pack(11,1)); Check(h.View(1,1).Applied==11,"fresh snapshot recovers expired live source");
    }
    static void IdentityAndCleanup() {
        var h=Node(0);
        var p=Pack(1,1)[0];
        h.currentEnvelopeBinding=52;
        h.HandlePlayerCigaretteUplink(p,h.owners[1]); h.HandlePlayerCigaretteUplink(p,h.owners[2]);
        Check(h.relays==0 && h.cigaretteViews.Count==0,"bad owner and binding");
        var c=Node(1); c.Receive(p); Check(c.cigaretteViews.Count==0,"own slot ignored");
        h.All(Pack(uint.MaxValue,2)); h.All(Pack(1,3));
        Check(h.View(1,1).Count==3,"serial wrap");
        var old=h.View(1,1).Trail.Smoke;
        h.owners[1].originBinding++; h.All(Pack(1,4));
        Check(old.gameObject.destroyed && h.View(1,1).Count==4,"live binding replacement");
        h.Receive(End(2)); h.owners[1].originBinding++; h.All(Pack(1,1));
        Check(h.View(1,1).Count==1,"receipts scoped to binding");
        h.All(Pack(2,1,false,1,2)); h.ClearPlayerCigaretteSlot(1);
        Check(h.cigaretteViews.Count==1 && h.View(2,1).Count==1,"slot isolation");
        h.Receive(End(3,1,2));
        for(uint i=1;i<=512;i++) h.Receive(End(1,i));
        int kept=0;
        foreach(var item in h.cigaretteReceipts) if(item.Binding==h.owners[1].originBinding) kept++;
        h.All(Pack(20,3,false,1,2)); h.All(Pack(20,4,false,512));
        Check(kept==64 && h.cigaretteViews.Count==0,"bounded per-slot receipts, recent and other slot protected");
        h.ClearPlayerCigaretteSlot(1); h.All(Pack(1,4,false,512));
        Check(h.cigaretteViews.Count==1,"slot clears dedup");
        h.cigaretteInstance=h.cigaretteSequence=uint.MaxValue;
        var src=h.Spawn(66); h.next=c; h.throwNext=true;
        try { h.Step(); Check(false,"send did not throw"); } catch(InvalidOperationException) {}
        Check(src.Instance==1 && h.cigaretteSequence==1 && !h.cigaretteSampling,"nonzero rollover and exception releases borrow");
        h.Step(); Check(c.View(0,1).Count==66 && h.broadcasts==4,"host broadcast after failed send");
        src.Root.GetComponent<tk2dSprite>().renderer.sharedMaterial=null;
        h.Step(); h.Step();
        Check(c.View(0,1).Frame.RenderQueue==0 && c.View(0,1).Frame.OverrideColor.a==0,"no stale material");
        src.Smoke=null; h.Step(); h.Step();
        Check(c.View(0,1).Trail.Smoke==null && c.View(0,1).Frame.SmokeLayer==0 &&
            c.View(0,1).Root.Root!=null,"root only, smoke retired");
        GameManager.Instance.IsLoadingLevel=true; h.TickPlayerCigarette(); GameManager.Instance.IsLoadingLevel=false;
        Check(h.cigaretteSources.Count==0 && src.Reference.Source==null && h.cigaretteViews.Count==0,"floor cleanup");
        h.All(Pack(1,1,false,1,2)); Check(h.cigaretteViews.Count==1,"floor clears receipts");
        h.sessionStarted=false; h.TickPlayerCigarette(); Check(h.cigaretteViews.Count==0,"session cleanup");
    }
    static long Warm() {
        // Two simultaneous client sources, host receive/relay, and a second client.
        var c=Node(1); var h=c.next=Node(0); var other=h.next=Node(2);
        var a=c.Spawn(160); var b=c.Spawn(7);
        int[] counts={160,1,27,28,31,32,0,66,127,128,129,3,56,88,94,65};
        long bytes=0;
        for(int pass=0;pass<2;pass++) {
            int n=pass==0?1024:10000;
            int before=c.sends,eventsBefore=c.events,expectedPackets=0;
            int sets=pass==0?0:other.View(1,1).Trail.Smoke.sets;
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<n;i++) {
                int count=counts[i&15];
                a.Smoke.count=count;
                a.Smoke.data[0].randomSeed=(uint)i;
                a.Smoke.emission.enabled=(i&16)==0;
                a.Root.transform.position=new Vector3(i,2,3);
                b.Smoke.data[0].randomSeed=(uint)(100000+i);
                expectedPackets+=1+(W.BodySize+W.ParticleSize*count+W.ChunkBytes-1)/W.ChunkBytes;
                c.Step(); h.TickPlayerCigarette(); other.TickPlayerCigarette();
            }
            bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            var v=other.View(1,1); var t=other.View(1,2);
            Check(c.sends-before==expectedPackets && c.events>eventsBefore && h.relays==c.sends,"all warm packets and both streams");
            Check(v.Trail.Smoke.sets-sets==n+(pass==0?1:0) && v.Trail.Smoke.count==counts[(n-1)&15] &&
                v.Trail.Smoke.data[0].randomSeed==n-1 && v.Root.Root.transform.position.x==n-1 &&
                t.Trail.Smoke.count==7 && t.Trail.Smoke.data[0].randomSeed==100000+n-1,"every warm sample applied");
            Check(a.Samples!=b.Samples && a.Particles!=b.Particles && v.Particles!=t.Particles &&
                v.Events.Body!=v.State.Body && v.State.Body!=h.View(1,1).State.Body,"per-instance scratch isolation");
        }
        Check(bytes==0,"warm allocations");
        return bytes;
    }
    public static int Main() {
        PickupObjectDatabase.item=new SpawnObjectPlayerItem { objectToSpawn=Prefab() };
        Check(ProtocolRevision==255 && WireProtocol.CompatibilityRevision==403,"wire revisions");
        Parity(); AssemblyAndMalformed(); LossAndTimeout(); IdentityAndCleanup();
        long bytes=Warm();
        Console.WriteLine("R14_C_PLAYERCIGARETTE checks={0} failures={1} parity=0..1000 fragments={2} warm=10000 sources=2 allocatedBytes={3} wire=255 compat=403 native=false network=false",
            checks,failures,fragments,bytes);
        return failures==0?0:1;
    }
} }
'@
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$dir = Join-Path $repo ('.r14-cigarette-'+[guid]::NewGuid().ToString('N'))
$code = Join-Path $dir 'Offline.cs'
$exe = Join-Path $dir 'Offline.exe'
$tmp,$temp = $env:TMP,$env:TEMP
$null = New-Item -ItemType Directory -Path $dir
try {
    Plain $dir
    $env:TMP=$env:TEMP=$dir
    [IO.File]::WriteAllText($code,$cs)
    Plain $code
    & "$fw\csc.exe" /nologo /noconfig /optimize+ /langversion:5 /codepage:65001 "/r:$fw\System.dll" "/r:$fw\System.Core.dll" "/out:$exe" $code @units
    if ($LASTEXITCODE) { throw "C# 5 compile failed: $LASTEXITCODE" }
    Plain $exe
    & $exe
    if ($LASTEXITCODE) { throw "Cigarette test failed: $LASTEXITCODE" }
} finally {
    $env:TMP,$env:TEMP=$tmp,$temp
    Plain $dir
    foreach ($file in $exe,$code) {
        if (Test-Path -LiteralPath $file) { Plain $file; [IO.File]::Delete($file) }
    }
    [IO.Directory]::Delete($dir,$false)
}
