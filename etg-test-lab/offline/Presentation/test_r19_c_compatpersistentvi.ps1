#requires -Version 7
param([switch]$MimicOnly)
# Real persistent codec/controller, Unity bridge, World origin gate, charge sampler,
# replay, draw and mesh code. Fixtures replace the game, roster and transport only.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
function Plain($path) {
    for ($p = Get-Item -LiteralPath $path -Force; $p; ) {
        if ($p.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked path: $path" }
        if ($p.PSIsContainer) { $p = $p.Parent } else { $p = $p.Directory }
    }
}
Plain $PSCommandPath
$sourceFiles = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Force)
function Unit($suffix) {
    $leaf = "EtgMultiplayer$suffix.cs"
    $found = $sourceFiles.Where({ $_.Name -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under src, found $($found.Count)" }
    $path = $found[0].FullName
    Plain $path
    $path
}
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function Project([string]$file,[string]$type,[string[]]$names) {
    $syntax=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Unit $file))).GetRoot()
    $owners=@($syntax.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and
        $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and
        $_.Parent.Name.ToString() -ceq 'EtgMultiplayer' -and $_.Identifier.ValueText -ceq $type
    })
    if($owners.Count -ne 1 -or $owners[0].ContainsDiagnostics){throw "Invalid $file/$type"}
    if(!$names){return $owners[0].ToString()}
    $seen=@{}
    $pieces=foreach($name in $names){
        $hits=@($owners[0].Members|Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if($hits.Count -ne 1){throw "Ambiguous or missing $type.$name"}
        if(!$seen.ContainsKey($hits[0].SpanStart)){$seen[$hits[0].SpanStart]=$true;$hits[0].ToString()}
    }
    $pieces -join [Environment]::NewLine
}
$units = foreach ($name in 'CompatPersistentVisual','CompatPersistentVisualUnity','MimicIntro','BeholsterChargeWire','ReplaySpriteMesh') { Unit $name }
$code = @'
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using HarmonyLib;
using W = EtgMultiplayer.CompatPersistentVisualWire;
using C = EtgMultiplayer.BeholsterChargeWire;
namespace HarmonyLib {
    public class Harmony { public void Patch(object m, HarmonyMethod postfix) {} }
    public class HarmonyMethod { public HarmonyMethod(Type t,string s) {} }
    public class AccessTools { public static object Method(Type t,string s,Type[] parameters=null) { return null; } }
}
namespace UnityEngine {
    public class Object {
        public static GameObject Instantiate(GameObject prefab) { GameObject.created++; return new GameObject(); }
        public static void Destroy(Object o) { ((GameObject)o).SetActive(false); }
    }
    public struct Color32 {
        public byte r,g,b,a;
        public Color32(byte r,byte g,byte b,byte a) { this.r=r; this.g=g; this.b=b; this.a=a; }
    }
    public struct Vector2 {}
    public struct Vector3 {
        public float x,y,z;
        public static Vector3 zero;
        public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
    }
    public struct Quaternion {
        public float x,y,z,w;
        public static Quaternion Euler(float x,float y,float z){return new Quaternion{x=x,y=y,z=z,w=1};}
    }
    public class Transform {
        public Transform parent;
        public Quaternion rotation;
        public Vector3 localPosition, position, localScale=new Vector3(1,1,1), eulerAngles;
        public Vector3 lossyScale { get { return localScale; } }
        public void SetParent(Transform p,bool world) { parent=p; }
    }
    public class MonoBehaviour:Object {
        public bool enabled=true;
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T:class { return gameObject.GetComponent<T>(); }
    }
    public class GameObject:Object {
        public readonly Transform transform=new Transform();
        public string name;
        public int layer;
        public bool activeSelf=true;
        public bool activeInHierarchy { get { return activeSelf; } }
        public MonoBehaviour component;
        public static int arrays,created;
        public GameObject(string name=""){this.name=name;}
        public void SetActive(bool value){ activeSelf=value; }
        public T AddComponent<T>() where T:MonoBehaviour,new() {
            var t=new T(); component=t; t.gameObject=this; return t;
        }
        public T GetComponent<T>() where T:class { return component as T; }
        public T[] GetComponentsInChildren<T>(bool all) where T:class {
            arrays++; return component is T ? new T[]{component as T} : new T[0];
        }
        public void GetComponentsInChildren<T>(bool all,List<T> result) where T:class {
            result.Clear(); if(component is T) result.Add(component as T);
        }
    }
    public static class Time { public static float unscaledTime=1; }
}
public class PickupObject:MonoBehaviour {}
public class Projectile:MonoBehaviour {}
public class SpeculativeRigidbody:MonoBehaviour {}
public class GameManager { public static GameManager Instance=new GameManager(); public bool IsLoadingLevel; }
public class Renderer { public bool enabled=true; public object sharedMaterial; public int sortingOrder; }
public class tk2dBaseSprite:MonoBehaviour {
    public bool FlipX,FlipY,IsPerpendicular;
    public Color32 color;
    public Renderer renderer=new Renderer();
}
public class tk2dSprite:tk2dBaseSprite {
    public bool IsOutlineSprite,usesOverrideMaterial,ignoresTiltworldDepth;
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public float HeightOffGround;
    public void SetSprite(tk2dSpriteCollectionData c,int id){ Collection=c; spriteId=id; }
    public void UpdateZDepthAttached(float x,float y,bool p){}
}
public class tk2dSpriteDefinition {
    public enum PhysicsEngine { None, Physics2D }
    public enum ColliderType { None, Box }
    public PhysicsEngine physicsEngine;
    public ColliderType colliderType;
}
public class tk2dSpriteCollectionData {
    public static int reads;
    public string key="charge";
    public string name { get { reads++; return key; } }
    public tk2dSpriteDefinition[] spriteDefinitions={new tk2dSpriteDefinition(),new tk2dSpriteDefinition()};
}
public class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; }
public class tk2dSpriteAnimationClip { public tk2dSpriteAnimationFrame[] frames; }
public class tk2dSpriteAnimator { public tk2dSpriteAnimator Library; public tk2dSpriteAnimationClip[] clips; }
public class Health { public bool IsDead; }
public class AIAnimator:MonoBehaviour { public class NamedVFXPool { public string name; public VFXPool vfxPool; } public NamedVFXPool[] OtherVFX; public AIActor aiActor; }
public class AIActor:MonoBehaviour { public string EnemyGuid; public AIAnimator aiAnimator; public object CompanionOwner; public bool IsGone; public Health healthHaver=new Health(); }
public class BeholsterController:MonoBehaviour { public AIActor aiActor; public VFXPool chargeUpVfx,chargeDownVfx; }
public class Single { public GameObject effect; }
public class Group { public Single[] effects={new Single()}; }
public class VFXPool {
    public Group[] effects={new Group()};
    public readonly List<GameObject> live=new List<GameObject>();
    public void ForEach(Action<GameObject> visit){foreach(var go in live)visit(go);}
}
namespace EtgMultiplayer {
public static partial class CompatApi {
    public static bool TryResolveVisualAsset(string key,out UnityEngine.Object asset){asset=null;return false;}
    public static bool TryGetVisualAssetKey(UnityEngine.Object obj,out string key){key=null;return false;}
}
public static class BossChildrenWire {
__KEY__
}
public partial class EtgMultiplayerPlugin {
    const byte ProtocolRevision=WireProtocol.Revision;
    const int MaxPeers=3, Steps=5000;
    internal static EtgMultiplayerPlugin Instance;
    public class Peer { public int assignedSlot; public uint originBinding; public bool admitted=true; }
    struct PeerHandle {}
    class EnemyState { public AIActor actor; public bool visible=true; public int floor=4; }
    readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
    readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    readonly Dictionary<int,GameObject> ghosts=new Dictionary<int,GameObject>();
    bool hosting,IsClient,sessionStarted=true,ClientRecoveryBlocked,tombstone;
    int hostFloorCounter=4,myFloor=4,relays,sends;
    byte mySlot;
    uint currentEnvelopeBinding,localOriginBinding;
    PeerHandle manualPeer;
    tk2dBaseSprite BodySpriteFor(int slot,GameObject ghost){return null;}
    bool CanCreateEnemyDummies(){return true;}
    bool IsEnemyTombstoned(int id){return tombstone;}
    bool TryFindEnemyActor(AIActor actor,out int id){id=5;return true;}
    void LogBoth(string msg){}
    bool LocalVitalsReady(){return true;}
    Peer FindPeerBySlot(int s){Peer p;remotePlayers.TryGetValue(s,out p);return p;}
    bool RemoteIdentityAdmitted(int s,uint b,Peer p){return p.admitted && b!=0 && p.originBinding==b && remotePlayers[s]==p;}
    void ClearCompatAttachedVfxSlot(int s){}
    void ClearCompatWorldPointVfxSlot(int s){compatVisualBindings[s]=0;}
    void RelayWrappedPoseForOrigin(byte[] data,ushort floor,Peer p){relays++;}
    void SendWorldPacket(byte[] data,PeerHandle target){last=data;sends++;}
__WORLD__
__CHARGE__
    EtgMultiplayerPlugin sink;
    byte[] last;
    bool nested,fail;
    bool BroadcastWorldPacket(byte[] data) {
        sends++;
        if(fail) throw new InvalidOperationException("fixture");
        if(nested){
            nested=false;
            uint seq=BitConverter.ToUInt32(data,8);
            SampleBeholsterCharge(5,chargeOwners[5],true);
            Check(!ReferenceEquals(last,data) && BitConverter.ToUInt32(data,8)==seq,"nested aliased outer");
        }
        last=data;
        if(sink!=null)sink.HandleBeholsterCharge(data);
        return true;
    }
    static int checks;
    static readonly Func<long> Allocated=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
        typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes));
    static void Check(bool ok,string why) { if(!ok) throw new Exception(why); checks++; }
    static void Measure(string name,Action<int> step) {
        for(int i=0;i<128;i++)step(i);
        long baseline=Allocated();
        for(int i=128;i<128+Steps;i++)step(i);
        long bytes=Allocated()-baseline;
        Console.WriteLine("{0} iterations={1} allocatedBytes={2}",name,Steps,bytes);
        Check(bytes==0,name);
    }

    static readonly string Key="v:"+new string('x',126);
    static readonly GameObject Asset=new GameObject();
    static EtgMultiplayerPlugin Side(bool client) {
        var p=new EtgMultiplayerPlugin{IsClient=client,hosting=!client,mySlot=(byte)(client?3:0),localOriginBinding=client?13u:10u};
        for(int s=0;s<=3;s++)if(s!=p.mySlot) {
            p.remotePlayers[s]=new Peer{assignedSlot=s,originBinding=(uint)(10+s)};
            p.ghosts[s]=new GameObject();
        }
        p.EnsureCompatPersistentVisualController();
        return p;
    }
    static CompatPersistentVisualRecord Record(byte slot,uint id) {
        return new CompatPersistentVisualRecord {Slot=slot,InstanceId=id,AssetKey=Key,ScaleX=1,ScaleY=1,ScaleZ=1,Flags=1};
    }
    static byte[] Delta(byte slot,uint id,uint seq) {
        var r=Record(slot,id);return W.EncodeAttach(ref r,seq,255);
    }
    void Local(uint id) {
        byte[] b;var r=Record(mySlot,id);
        Check(compatPersistentVisualController.TryLocalAttach(ref r,255,out b),"local");
    }
    bool Has(byte slot,uint id) {
        CompatPersistentVisualRecord r;
        return compatPersistentVisualController.TryGetActive(slot,id,out r);
    }
    void Up(byte[] b) {
        currentEnvelopeBinding=remotePlayers[b[5]].originBinding;
        HandleCompatPersistentVisualUplink(b,remotePlayers[b[5]]);
    }
    void Down(byte[] b,uint origin=10) {
        currentEnvelopeBinding=origin;
        ReceiveCompatPersistentVisual(b);
    }
    byte[][] Pages() {
        var pages=new byte[W.MaxPages][];
        int count=compatPersistentVisualController.BuildSnapshotPages(255,0,pages);
        Check(count>0,"pages");Array.Resize(ref pages,count);return pages;
    }
    static void Put(byte[] b,int offset,uint v) {
        for(int i=0;i<4;i++)b[offset+i]=(byte)(v>>(8*i));
    }
    class Rebind:ICompatVisualAssetResolver {
        public Peer target;
        public bool TryResolve(string key,out object asset){target.originBinding=55;asset=Asset;return true;}
        public bool TryGetKey(object asset,out string key){key=Key;return true;}
    }
    static void Incarnations() {
        var h=Side(false); var c=Side(true); var seen=Side(true);
        h.Local(99); h.Up(Delta(1,8,90));
        byte[] old=h.Pages()[0];
        Check(old[7]==6 && BitConverter.ToUInt32(old,20)==90 && BitConverter.ToUInt32(old,32)==11,"old origin and cut");
        seen.Down(old);
        Check(seen.Has(1,8) && seen.compatVisualBindings[1]==11,"old before rebind");
        h.Up(W.EncodeDetach(1,8,91,255)); byte[] emptyCut=h.Pages()[0];
        Check(BitConverter.ToUInt32(emptyCut,20)==91 && BitConverter.ToUInt32(emptyCut,32)==11,"empty cut bound");
        // The observer did not see the old occupant's snapshot before the replacement.
        c.remotePlayers[1].originBinding=21;
        c.Down(old); c.Down(emptyCut);
        var previous=new byte[1][];
        W.EncodePages(new List<CompatPersistentVisualRecord>{Record(1,8)},0,new uint[]{0,90,0,0},500,255,previous);
        c.Down(previous[0]);
        W.EncodePages(new List<CompatPersistentVisualRecord>(),0,new uint[]{0,91,0,0},501,255,previous);
        c.Down(previous[0]);
        Check(!c.Has(0,99) && !c.Has(1,8) && !c.compatPersistentVisualController.HasSource(1)
            && c.compatVisualBindings[1]==0,"unseen retired page must not publish or supersede");
        h.remotePlayers[1].originBinding=21;
        byte[] fresh=Delta(1,9,1);
        h.Up(fresh); c.Down(fresh,21);
        Check(c.Has(1,9) && h.Has(1,9),"sequence one");
        byte[] next=h.Pages()[0];
        Check(BitConverter.ToUInt32(next,20)==1 && BitConverter.ToUInt32(next,32)==21,"new cut");
        c.Down(next,11); Check(!c.Has(0,99),"wrong envelope");
        c.remotePlayers[1].admitted=false;c.Down(next);c.remotePlayers[1].admitted=true;
        Check(!c.Has(0,99),"missing identity");
        c.Down(next);
        Check(c.Has(1,9) && c.Has(0,99) && !c.Has(1,8),"new whole batch");
        seen.remotePlayers[1].originBinding=21;
        seen.Down(next);
        Check(!seen.Has(1,8) && seen.Has(1,9) && seen.compatVisualBindings[1]==21,"fresh page before first delta");
        seen.Down(Delta(1,10,2),21); seen.Down(Delta(1,11,1),21);
        Check(seen.Has(1,9) && seen.Has(1,10) && !seen.Has(1,11),"binding adopted with cutoff");
        h.Up(W.EncodeDetach(1,9,2,255));c.Down(h.Pages()[0]);c.Down(fresh,21);
        Check(!c.Has(1,9) && c.Has(0,99),"empty cut cannot resurrect");
        foreach(int at in new int[]{6,7,20,32,36}) {
            var bad=(byte[])next.Clone();
            if(at==20 || at==32) Put(bad,at,0); else bad[at]++;
            Check(!W.Valid(bad,255),"malformed bound metadata");
        }
        var shortPage=new byte[43];Array.Copy(next,shortPage,43);
        Check(!W.Valid(shortPage,255),"bound truncation");
        var race=Side(true); race.remotePlayers[1].originBinding=21;
        CompatApi.SetVisualAssetResolver(new Rebind{target=race.remotePlayers[1]});
        try { race.Down(next); } finally { CompatApi.SetVisualAssetResolver(null); }
        Check(race.compatPersistentVisualController.ActiveCount==0 && !race.compatPersistentVisualController.HasSource(1)
            && !race.compatPersistentVisualController.PagedHost && race.compatVisualBindings[1]==0,"resolver rebind before publication");
        race.Down(Delta(1,10,1),55);Check(race.Has(1,10),"resolver replacement restarts at 1");
        var uplink=Side(false);
        CompatApi.SetVisualAssetResolver(new Rebind{target=uplink.remotePlayers[1]});
        try { uplink.Up(Delta(1,8,90)); } finally { CompatApi.SetVisualAssetResolver(null); }
        Check(!uplink.Has(1,8) && uplink.relays==0 && !uplink.compatPersistentVisualController.HasSource(1),"uplink resolver rebind");
        var alias=Side(true);
        alias.Down(old);
        alias.remotePlayers[1].originBinding=h.remotePlayers[1].originBinding=33;
        h.Up(Delta(1,8,1));
        int created=GameObject.created;
        alias.Down(h.Pages()[0]);
        Check(alias.Has(1,8) && alias.compatVisualBindings[1]==33 && GameObject.created==created+1,"same id must restart instance");
        var owner=Side(true);var server=Side(false);
        owner.Local(7);
        var ownerPages=new byte[W.MaxPages][];
        Check(owner.compatPersistentVisualController.BuildSnapshotPages(255,3,ownerPages)==1
            && ownerPages[0][7]==5 && ownerPages[0].Length==32+166,"owner page unchanged");
        server.Up(ownerPages[0]);
        Check(server.Has(3,7) && server.relays==0 && BitConverter.ToUInt32(server.Pages()[0],40)==13,"owner repair origin");
        var mixed=Side(true);
        var unbound=W.EncodeSnapshot(new[]{Record(0,99),Record(1,8)},1,255);
        mixed.Down(unbound);
        Check(mixed.Has(0,99) && mixed.Has(1,8),"legacy admitted roster");
        mixed.ClearCompatPersistentVisuals();mixed.compatPersistentVisualController=null;
        mixed.ClearCompatPersistentVisualSlot(1);mixed.ClearCompatWorldPointVfxSlot(1);
        mixed.remotePlayers[1].originBinding=21;
        mixed.Down(unbound);
        Check(mixed.Has(0,99) && !mixed.Has(1,8),"legacy retired slot before first page");
        mixed.Down(fresh,21);
        Put(unbound,8,2);mixed.Down(unbound);
        Check(mixed.Has(1,9) && !mixed.Has(1,8),"legacy retired slot after new delta");
        var legacy=Side(false);var receiver=Side(true);
        legacy.Local(1);legacy.ReplayCompatPersistentVisualsTo(new PeerHandle());
        receiver.Down(legacy.last);
        Check(legacy.last[7]==3 && receiver.Has(0,1) && !receiver.compatPersistentVisualController.PagedHost,"legacy fallback");
        receiver.Down(legacy.Pages()[0]);
        receiver.Down(W.EncodeSnapshot(null,90,255));
        Check(receiver.Has(0,1) && receiver.compatPersistentVisualController.PagedHost,"no legacy downgrade");
        for(uint i=2;i<=7;i++)legacy.Local(i);
        legacy.ReplayCompatPersistentVisualsTo(new PeerHandle());
        Check(legacy.sends==1,"no truncated legacy");
        Console.WriteLine("BIND old=11:90 new=21:1 stale/empty/host/roster/resolver/legacy PASS");
    }
    static void Paging() {
        var h=Side(false);var c=Side(true);
        for(uint i=1;i<=16;i++){
            h.Local(i);c.Local(i);
            for(byte s=1;s<=3;s++)h.Up(Delta(s,i,i));
        }
        var full=h.Pages();
        Check(full.Length==11 && h.compatPersistentVisualController.ActiveCount==64,"capacity");
        foreach(var page in full) {
            byte[] env=EnvelopeCodec.RentForSend(page,WireProtocol.ScopeFloor,4,7,Guid.NewGuid(),10);
            try {
                Check(page.Length==44+166*page[12] && env.Length<=1200 && W.ValidRange(env,36,page.Length,255),"envelope cap");
            } finally { EnvelopeCodec.ReturnAfterSend(env); }
        }
        var records=new List<CompatPersistentVisualRecord>();
        for(uint i=1;i<=6;i++)records.Add(Record(1,i));
        var last=Record(1,7); last.AssetKey="v:"+new string('y',84);records.Add(last);
        var scratch=new byte[W.MaxPages][];
        Check(W.EncodePages(records,0,new uint[]{0,7,0,0},1,255,scratch,new uint[]{0,11,0,0})==1
            && scratch[0].Length==1164 && W.Valid(scratch[0],255),"exact bound fit");
        for(int i=10;i>0;i--)c.Down(full[i]);
        var torn=(byte[])full[0].Clone();Put(torn,32,31);
        c.remotePlayers[1].originBinding=31;
        c.Down(full[0]);c.Down(torn);
        Check(c.compatPersistentVisualController.ActiveCount==16 && !c.compatPersistentVisualController.HasSource(1)
            && !c.Has(0,1) && !c.Has(2,1),"mixed pages and mid-batch rebind");
        c.remotePlayers[1].originBinding=11;
        c.Down(full[0]); Check(c.compatPersistentVisualController.ActiveCount==64,"complete reversed");
        var other=Side(true);other.localOriginBinding=15;
        foreach(var p in full)other.Down(p);
        Check(other.compatPersistentVisualController.ActiveCount==0,"receiver also rebound");
        var change=Delta(1,1,500);
        var pages=new byte[W.MaxPages][];
        Measure("BOUND 64 rows x 11 pages",delegate(int i){
            Put(change,8,(uint)(500+i));
            change[44]=(byte)i;
            h.Up(change);
            int count=h.compatPersistentVisualController.BuildSnapshotPages(255,0,pages);
            for(int j=count-1;j>=0;j--)c.Down(pages[j]);
            CompatPersistentVisualRecord r;
            Check(count==11 && c.compatPersistentVisualController.TryGetActive(1,1,out r)
                && r.ColorR==(byte)i && c.compatPersistentVisualController.ActiveCount==64,"warm bound publication");
        });
    }
    static VFXPool Pool(int n,tk2dSpriteCollectionData collection) {
        var pool=new VFXPool();
        var prefab=new GameObject();
        prefab.AddComponent<tk2dSprite>().Collection=collection;
        pool.effects[0].effects[0].effect=prefab;
        for(int i=0;i<n;i++) {
            var go=new GameObject();
            var sprite=go.AddComponent<tk2dSprite>();
            sprite.Collection=collection;
            sprite.color=new Color32(10,20,30,255);
            pool.live.Add(go);
        }
        return pool;
    }
    BeholsterController AddActor(int id,int n) {
        var go=new GameObject();
        var actor=go.AddComponent<AIActor>();
        var ctrl=go.AddComponent<BeholsterController>();
        ctrl.aiActor=actor;
        var collection=new tk2dSpriteCollectionData();
        ctrl.chargeUpVfx=Pool(n/2,collection);
        ctrl.chargeDownVfx=Pool(n-n/2,collection);
        enemyStates[id]=new EnemyState{actor=actor};
        if(hosting)chargeOwners[id]=new ChargeOwner{actor=actor,controller=ctrl};
        return ctrl;
    }
    static void Codec() {
        var sprite=new C.Sprite{Id=7,Collection=77,Frame=2,Kind=C.Down,Flags=7,X=4,Y=-2,Z=6,
            Angle=12,ScaleX=1.5f,ScaleY=-2,Height=1,R=1,G=2,B=3,A=4};
        var frame=new C.Frame{Enemy=12,Sequence=uint.MaxValue,Sprites=new[]{sprite}};
        var a=C.Encode(frame,255);
        var b=C.Encode(frame,255);
        C.Frame f,g;
        Check(!ReferenceEquals(a,b) && a.Length==60 && a[4]==0xB2 && a[5]==0 && a[6]==1 && a[7]==255
            && BitConverter.ToUInt32(a,8)==uint.MaxValue && BitConverter.ToUInt16(a,12)==12
            && BitConverter.ToUInt32(a,16)==7 && BitConverter.ToUInt32(a,20)==77 && BitConverter.ToUInt16(a,24)==2
            && a[26]==C.Down && a[27]==7 && BitConverter.ToSingle(a,28)==4 && BitConverter.ToSingle(a,32)==-2
            && BitConverter.ToSingle(a,36)==6 && BitConverter.ToSingle(a,40)==12 && BitConverter.ToSingle(a,44)==1.5f
            && BitConverter.ToSingle(a,48)==-2 && BitConverter.ToSingle(a,52)==1 && a[56]==1 && a[57]==2 && a[58]==3 && a[59]==4,"wire layout");
        Check(C.TryRead(a,255,out f),"decode"); Check(C.TryRead(b,255,out g),"decode twice");
        Check(!ReferenceEquals(f.Sprites[0],g.Sprites[0]) && f.Sprites[0].Angle==12 && f.Sprites[0].A==4,"public ownership");
        var replay=new C.Replay();
        Check(replay.Accept(f,1,false) && !replay.Accept(g,2,false),"public replay");
        g.Sequence=1;Check(!replay.Accept(g,2,true) && !replay.Accept(g,float.NaN,false) && replay.Accept(g,2,false),"wrap, time and tombstone");
        frame.Sprites=new[]{sprite,sprite};
        Check(C.Encode(frame,255)==null && !replay.Accept(frame,3,false),"duplicate frame");
        frame.Sprites=new C.Sprite[17];Check(C.Encode(frame,255)==null,"sprite cap");
        var c=Side(true);
        c.HandleBeholsterCharge(a);
        Put(b,8,1);b[56]=9;c.HandleBeholsterCharge(b);
        b[56]=22;c.HandleBeholsterCharge(b); // duplicate must not change borrowed replay state
        var bad=(byte[])b.Clone();Put(bad,8,2);Put(bad,28,0x7FC00000);
        c.HandleBeholsterCharge(bad);Check(!C.TryRead(bad,255,out g),"NaN");
        var dup=new byte[104];Array.Copy(b,dup,60);dup[6]=2;Put(dup,8,2);Array.Copy(b,16,dup,60,44);
        Check(!C.Valid(dup,255),"duplicate raw");c.HandleBeholsterCharge(dup);
        c.tombstone=true;Put(b,8,2);c.HandleBeholsterCharge(b);c.tombstone=false;
        Time.unscaledTime=float.NaN;c.HandleBeholsterCharge(b);Time.unscaledTime=1;
        foreach(var e in c.chargeReplay.Values) Check(e.Frame.Sequence==1 && e.Frame.Sprites[0].R==9 && e.At==1,"no stale mutation");
        for(ushort id=100;id<140;id++){
            b[12]=(byte)id;c.HandleBeholsterCharge(b);
        }
        Check(c.chargeReplay.Values.Count==32,"owner cap");
        c.DropBeholsterCharge(12);Check(c.chargeReplay.Values.Count==31,"remove replay");
        c.ClearBeholsterCharge();Check(c.chargeReplay.Values.Count==0,"clear replay");
        Console.WriteLine("CHARGE layout/ownership/duplicate/wrap/malformed/tombstone/time/capacity PASS");
    }
    static void Charge() {
        var h=Side(false);var c=Side(true);h.sink=c;
        var ctrl=h.AddActor(5,16);c.AddActor(5,0);
        var live=ctrl.chargeUpVfx.live[0].GetComponent<tk2dSprite>();
        var inactive=new GameObject();inactive.AddComponent<tk2dSprite>().Collection=live.Collection;
        inactive.SetActive(false);ctrl.chargeUpVfx.live.Add(inactive);
        h.AddActor(6,2);c.AddActor(6,0);
        h.TickBeholsterCharge(.0625f);c.TickBeholsterCharge(.0625f);
        Check(h.chargeErrors==0 && c.chargeResourceErrors==0 && c.chargeViews[5].sprites.Count==16
            && c.chargeViews[6].sprites.Count==2 && h.sends==2,"initial draw");
        int arrays=GameObject.arrays, names=tk2dSpriteCollectionData.reads;
        var first=c.chargeViews[5].sprites[1];var original=h.chargeOwners[5].sources[0];
        Measure("CHARGE 2 owners 16+2 capture/encode/receive/draw",delegate(int i) {
            Time.unscaledTime+=.0625f;
            live.transform.position=new Vector3(i,2,3); live.spriteId=i&1;
            live.FlipX=(i&1)!=0;live.IsPerpendicular=(i&2)!=0;
            live.color=new Color32((byte)i,2,3,255);
            h.TickBeholsterCharge(.0625f);
            c.TickBeholsterCharge(.0625f);
            Check(h.chargeErrors==0 && c.chargeResourceErrors==0 && h.sends==(i+2)*2
                && first.transform.position.x==i && first.color.r==(byte)i && first.spriteId==live.spriteId
                && first.IsPerpendicular==live.IsPerpendicular && first.FlipX==live.FlipX
                && c.chargeViews[6].sprites[1].transform.position.x==0,"two live owners");
        });
        Check(arrays==GameObject.arrays && names==tk2dSpriteCollectionData.reads
            && ReferenceEquals(original,h.chargeOwners[5].sources[0]),"no warm array/name/source churn");
        live.gameObject.SetActive(false);
        h.SampleBeholsterCharge(5,h.chargeOwners[5],true);
        c.TickBeholsterCharge(.1f);
        Check(!c.chargeViews[5].sprites.ContainsKey(1) && !c.chargeViews[5].meshes.ContainsKey(1)
            && !first.gameObject.activeSelf && c.chargeViews[5].sprites.Count==15,"retire missing key");
        var newer=Pool(1,live.Collection).live[0];
        ctrl.chargeUpVfx.live[0]=newer;
        h.SampleBeholsterCharge(5,h.chargeOwners[5],true);
        c.TickBeholsterCharge(.1f);
        Check(c.chargeViews[5].sprites.ContainsKey(17) && c.chargeViews[5].sprites.Count==16,"same-count replacement");
        var swap=new tk2dSpriteCollectionData{key="second"};
        newer.GetComponent<tk2dSprite>().Collection=swap;
        h.SampleBeholsterCharge(5,h.chargeOwners[5],true);
        c.TickBeholsterCharge(.1f);
        Check(BitConverter.ToUInt32(h.last,20)==BossChildrenWire.Key("second") && c.chargeResourceErrors==1
            && !c.chargeViews[5].sprites[17].renderer.enabled,"changed collection and resource rejection");
        newer.GetComponent<tk2dSprite>().Collection=live.Collection;
        h.SampleBeholsterCharge(5,h.chargeOwners[5],true);
        c.TickBeholsterCharge(.1f);Check(c.chargeViews[5].sprites[17].renderer.enabled,"resource recovery");
        ctrl.chargeUpVfx.live[0]=Pool(1,live.Collection).live[0];
        h.SampleBeholsterCharge(5,h.chargeOwners[5],true);c.TickBeholsterCharge(.1f);
        Check(newer.activeSelf && c.chargeViews[5].sprites.ContainsKey(18)
            && !c.chargeViews[5].sprites.ContainsKey(17) && c.chargeViews[5].sprites.Count==16,"active object left full pool");
        h.nested=true; h.SampleBeholsterCharge(5,h.chargeOwners[5],true);
        Check(h.chargeSendDepth==0 && h.chargeSendBuffers.Count==2,"nested ownership");
        h.fail=true;
        try { h.SampleBeholsterCharge(5,h.chargeOwners[5],true);throw new Exception("throw missing"); }
        catch(InvalidOperationException) { Check(h.chargeSendDepth==0,"send failure"); }
        h.fail=false;
        ctrl.aiActor.IsGone=true;
        h.SampleBeholsterCharge(5,h.chargeOwners[5],true);
        c.TickBeholsterCharge(.1f);
        Check(h.last.Length==16 && c.chargeViews[5].sprites.Count==0 && c.chargeViews[5].meshes.Count==0,"empty end");
        Time.unscaledTime+=1;
        c.TickBeholsterCharge(.1f);
        Check(c.chargeViews.Count==0,"lease expiry");
        h.ClearBeholsterCharge();c.ClearBeholsterCharge();
        Check(h.chargeOwners.Count==0 && c.chargeReplay.Values.Count==0,"session cleanup");
    }
    public static void RunMimicIntro() {
        string[] guids={"d8d651e3484f471ba8a2daa4bf535ce6","abfb454340294a0992f4173d6e5898a8","2ebf8ef6728648089babb507dec4edb7"};
        foreach(string g in guids) Check(MimicIntro.HasMimicIntro(new AIActor{EnemyGuid=g}),"GUID allowlist");
        Check(!MimicIntro.HasMimicIntro(null) && !MimicIntro.HasMimicIntro(new AIActor{EnemyGuid=guids[0].ToUpperInvariant()}),"exact GUID/null");
        var pool=Pool(1,new tk2dSpriteCollectionData());
        var prefab=pool.effects[0].effects[0].effect;
        prefab.name="VFX_Mimic_Intro_Muzzleflash";
        var entry=new AIAnimator.NamedVFXPool{name="intro_shoot",vfxPool=pool};
        var a=new AIActor{EnemyGuid=guids[0]};
        Check(MimicIntro.MimicIntroPool(a)==null,"missing animator");
        a.aiAnimator=new AIAnimator{aiActor=a};
        Check(MimicIntro.MimicIntroPool(a)==null,"missing entries");
        a.aiAnimator.OtherVFX=new[]{null,entry};
        Check(ReferenceEquals(pool,MimicIntro.MimicIntroPool(a)),"exact prefab");
        a.aiAnimator.OtherVFX=new[]{entry,entry};
        Check(MimicIntro.MimicIntroPool(a)==null,"duplicate named entries");
        a.aiAnimator.OtherVFX=new[]{entry};
        entry.name="INTRO_SHOOT";Check(MimicIntro.MimicIntroPool(a)==null,"case-sensitive name");entry.name="intro_shoot";
        prefab.name="other";Check(MimicIntro.MimicIntroPool(a)==null,"wrong asset");prefab.name="VFX_Mimic_Intro_Muzzleflash";
        var sprite=prefab.component;prefab.AddComponent<tk2dBaseSprite>();
        Check(MimicIntro.MimicIntroPool(a)==null,"not plain sprite");prefab.component=sprite;
        var original=pool.effects;pool.effects=new[]{original[0],original[0]};
        Check(MimicIntro.MimicIntroPool(a)==null,"multiple prefab groups");pool.effects=original;
        var h=Side(false);var other=Side(false);var c=Side(true);
        h.enemyStates[5]=new EnemyState{actor=a};
        var cannon=new AIActor{EnemyGuid=CannonbalrogEyeGuid,aiAnimator=new AIAnimator{OtherVFX=new[]{new AIAnimator.NamedVFXPool{name="eyeflash",vfxPool=pool}}}};
        h.enemyStates[11]=new EnemyState{actor=cannon};
        h.RegisterChargeCandidate(5,h.enemyStates[5]);h.RegisterChargeCandidate(5,h.enemyStates[5]);
        h.RegisterChargeCandidate(11,h.enemyStates[11]);h.RegisterChargeCandidate(7,new EnemyState{actor=new AIActor{EnemyGuid="other"}});
        h.chargeCandidates.Add(98);h.chargeCandidates.Add(99);h.enemyStates[99]=new EnemyState();
        h.TrackChargeCandidates();
        Check(h.chargeCandidates.SetEquals(new[]{5,11}) && other.chargeCandidates.Count==0 && other.chargeOwners.Count==0,"dedup/skip/stale/per instance");
        var owner=h.chargeOwners[5];
        Check(ReferenceEquals(owner.mimicIntroPool,pool) && ReferenceEquals(h.chargeOwners[11].cannonEyeFlashPool,pool),"distinct candidate routes");
        Check(ReferenceEquals(owner,h.TrackMimicIntroOwner(5,a)),"reuse");
        var staleActor=new AIActor{EnemyGuid=guids[0]};
        Check(h.TrackMimicIntroOwner(5,staleActor)==null && h.TrackMimicIntroOwner(-1,a)==null && h.TrackMimicIntroOwner(65536,a)==null,"binding and range");
        c.enemyStates[5]=new EnemyState{actor=a};Check(c.TrackMimicIntroOwner(5,a)==null,"no client capture");
        h.enemyStates[5].floor++;Check(h.TrackMimicIntroOwner(5,a)==null,"floor gate");h.enemyStates[5].floor--;
        h.tombstone=true;Check(h.TrackMimicIntroOwner(5,a)==null,"tombstone gate");h.tombstone=false;
        a.IsGone=true;Check(h.TrackMimicIntroOwner(5,a)==null,"gone gate");a.IsGone=false;
        a.healthHaver.IsDead=true;Check(h.TrackMimicIntroOwner(5,a)==null,"death gate");a.healthHaver.IsDead=false;
        a.CompanionOwner=new object();Check(h.TrackMimicIntroOwner(5,a)==null,"companion gate");a.CompanionOwner=null;
        Instance=h;CannonbalrogEyePostfix(a.aiAnimator,"intro_shoot");
        Check(h.last!=null && h.last[4]==0xB2 && h.last[26]==C.MimicIntro && BitConverter.ToUInt16(h.last,12)==5,"hook -> native completed observation -> wire");
        uint oldId=BitConverter.ToUInt32(h.last,16);CannonbalrogEyePostfix(a.aiAnimator,"intro_shoot");
        Check(oldId!=BitConverter.ToUInt32(h.last,16) && h.sends==2,"new generation for reused source");
        var beforeId=owner.nextId;var beforeAt=owner.visibleAt;entry.vfxPool=null;
        var rebound=h.TrackMimicIntroOwner(5,a);
        Check(!ReferenceEquals(owner,rebound) && rebound.nextId==beforeId && rebound.visibleAt==beforeAt && rebound.mimicIntroPool==null,"rebind preserves counters even with lost pool");
        h.enemyStates[8]=new EnemyState{actor=a};Check(h.TrackMimicIntroOwner(8,a)==null,"new owner without pool denied");
        entry.vfxPool=pool;
        while(h.chargeOwners.Count<C.MaxOwners)h.chargeOwners[100+h.chargeOwners.Count]=new ChargeOwner();
        Check(h.TrackMimicIntroOwner(8,a)==null && h.TrackMimicIntroOwner(5,a)!=null,"capacity only forbids new owner");
        h.ClearBeholsterCharge();Check(h.chargeCandidates.Count==0 && h.chargeOwners.Count==0,"cleanup");
        Console.WriteLine("T3 P3 W6-07: checks={0} failures=0 nativeUnityExecution=false",checks);
    }
    public static void Run() {
        Check(WireProtocol.Revision==255 && WireProtocol.CompatibilityRevision==413
            && WireProtocol.MaxInnerPayload==1164 && W.MaxPages==11,"limits");
        Check(CompatApi.RegisterPersistentVisualAsset(Key,Asset),"registry");
        Incarnations(); Paging(); Codec(); Charge();
        Console.WriteLine("R19C checks={0} failures=0 allocatedBytes=0 wire=255 compat=413 nativeUnityExecution=false transport=fixture",checks);
    }
}}
'@
# Project explicit declarations, not everything up to the next unrelated method/comment.
$charge = Project BeholsterCharge EtgMultiplayerPlugin @(
    'ChargeSource','ChargeOwner','ChargeTemplate','ChargeView','chargeOwners','chargeViews','chargeCandidates','chargeIds',
    'chargeReplay','ChargeSamples','chargeSamples','chargeFrame','chargeSendBuffers','chargeSendDepth','chargeSequence','chargeTimer',
    'chargeErrors','chargeResourceErrors','InstallBeholsterChargeHooks','BeholsterChargePostfix','ChargeObservationFailed','NextChargeSourceId',
    'SampleBeholsterCharge','HandleBeholsterCharge','AddChargeCollection','TrackMimicIntroOwner','ObserveMimicIntro','RegisterChargeCandidate',
    'ChargeCandidateOwner','TrackChargeCandidates','GetChargeTemplate','ChargeCreatesCollider','DrawBeholsterCharge','DestroyChargeSprite',
    'HideChargeView','DestroyChargeView','TickBeholsterCharge','DropBeholsterCharge','ClearBeholsterCharge')
$eyes=Project CannonbalrogEyes EtgMultiplayerPlugin @('CannonbalrogEyeGuid','CannonbalrogEyePool','TrackCannonbalrogEyeOwner','InstallCannonbalrogEyeHooks','CannonbalrogEyePostfix')
$world=Project World EtgMultiplayerPlugin @(
    'compatVisualBindings','retiredVisualSlots','MsgCompatPersistentVisual','PersistentVisualUnityContext','compatPersistentVisualUnity',
    'compatPersistentVisualController','EnsureCompatPersistentVisualController','PublishCompatPersistentVisualAttach','PublishCompatPersistentVisualDetach',
    'HandleCompatPersistentVisualUplink','ReceiveCompatPersistentVisual','ReplayCompatPersistentVisualsTo','TickCompatPersistentVisuals',
    'ClearCompatPersistentVisualSlot','ClearCompatPersistentVisuals','AcceptCompatVisualOrigin','SetCompatVisualOrigin','RelayCompatVisual')
$code=$code.Replace('__CHARGE__',($charge+[char]10+$eyes)).Replace('__WORLD__',$world).Replace('__KEY__',(Project BossChildrenWire BossChildrenWire @('Key')))
$code += [Environment]::NewLine + 'namespace EtgMultiplayer {' +
    ((@('WireProtocol','WireEnvelope','ShotRecordLayout','EnvelopeCodec') | ForEach-Object { Project Protocol $_ }) -join [Environment]::NewLine) + '}'
$dir = Join-Path $env:TEMP ('.r19c-'+[guid]::NewGuid().ToString('N'))
$cs = Join-Path $dir 'Fixture.cs'
$dll = Join-Path $dir 'Fixture.dll'
$fw = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$temp, $tmp = $env:TEMP, $env:TMP
New-Item -ItemType Directory -Path $dir -ErrorAction Stop | Out-Null
try {
    Plain $dir
    $env:TEMP = $env:TMP = $dir
    [IO.File]::WriteAllText($cs, $code, [Text.UTF8Encoding]::new($true))
    & "$fw/csc.exe" /nologo /noconfig /langversion:5 /optimize+ /target:library /utf8output /nowarn:0649,0414,0169,0162 "/r:$fw/System.dll" "/r:$fw/System.Core.dll" "/out:$dll" $cs @units
    if ($LASTEXITCODE) { throw "csc failed: $LASTEXITCODE" }
    Plain $dll
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
    $type = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin', $true)
    if ($MimicOnly) { $type::RunMimicIntro() } else { $type::Run() }
} finally {
    $env:TEMP, $env:TMP = $temp, $tmp
    Plain $dir
    foreach ($file in $cs,$dll) {
        if (Test-Path -LiteralPath $file) { Plain $file; [IO.File]::Delete($file) }
    }
    [IO.Directory]::Delete($dir,$false)
}
