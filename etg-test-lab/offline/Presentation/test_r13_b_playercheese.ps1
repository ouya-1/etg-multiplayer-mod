#requires -Version 7.0
# Offline .NET Framework: full PlayerCheese + real packet codec and identity gates.
# Unity/tk2d, Harmony, clock, game state and synchronous transport are stand-ins.
$ErrorActionPreference = 'Stop'
$repo = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
function Plain([string]$path) {
    for ($node = Get-Item -Force -LiteralPath $path; $null -ne $node;) {
        if ($node.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $path" }
        if ($node.PSIsContainer) { $node = $node.Parent } else { $node = $node.Directory }
    }
}
Plain $PSCommandPath
Plain (Join-Path $repo 'src')
. (Join-Path $PSScriptRoot '../../offline/Session/test_reconnect_wait.ps1') -B09Projection
. (Join-Path $PSScriptRoot '../../offline/Gameplay/helpers/GameplayOfflineCompilation.ps1')
$byLeaf = Get-H2UnitIndex (Join-Path $repo 'src')
function Unit([string]$name) {
    $path = $byLeaf.get_Item("$name.cs")
    Plain $path
    return $path
}
function Part($name,$from,$until) {
    $text = [IO.File]::ReadAllText((Unit "EtgMultiplayer$name"))
    $start = $text.IndexOf($from,[StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing $name $from" }
    $stop = $text.IndexOf($until,$start+$from.Length,[StringComparison]::Ordinal)
    if ($stop -lt 0) { throw "Missing $name $until" }
    $text.Substring($start,$stop-$start)
}
$units = 'EtgMultiplayerPlayerCheese','EtgMultiplayerPlayerCheeseWire','EtgMultiplayerProjectileWire','PoseBufferSlot',
    'EtgMultiplayerIdentityRosterCore','EtgMultiplayerRosterAnnouncementLedgerCore' | ForEach-Object { Unit $_ }
$cs = @'
using System;
using System.Net;
using System.Text;
using System.Reflection;
using System.Reflection.Emit;
using System.Collections.Generic;
using UnityEngine;
using Access = EtgMultiplayer.EtgMultiplayerPlugin.IdentityAnnouncementAccess;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;

namespace HarmonyLib {
    public class Harmony { public void Patch(object target, HarmonyMethod transpiler) {} }
    public class HarmonyMethod { public HarmonyMethod(Type t, string name) {} }
    public class CodeInstruction {
        public object operand;
        public OpCode opcode;
        public bool Calls(MethodInfo m) { return false; }
    }
    public static class AccessTools {
        public static MethodInfo Method(Type t, string name, Type[] args=null) { return null; }
        public static object EnumeratorMoveNext(MethodInfo m) { return null; }
    }
}
namespace UnityEngine {
    public class Object { public static void Destroy(GameObject go) { go.SetActive(false); } }
    public static class Time { public static float unscaledTime; public static int frameCount; }
    public static class Mathf { public static int Min(int x,int y) { return Math.Min(x,y); } }
    public struct Vector2 {
        public float x,y;
        public static implicit operator Vector3(Vector2 v) { return new Vector3(v.x,v.y,0); }
    }
    public struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z) { this.x=x;this.y=y;this.z=z; }
        public static Vector3 zero, one=new Vector3(1,1,1);
        public static Vector3 operator -(Vector3 a,Vector3 b) { return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z); }
        public static Vector3 operator -(Vector3 v) { return zero-v; }
        public static Vector3 Lerp(Vector3 a,Vector3 b,float t) { return a; }
    }
    public struct Quaternion {
        public static Quaternion identity;
        public static Quaternion Euler(float x,float y,float z) { return identity; }
        public static Quaternion operator *(Quaternion a,Quaternion b) { return a; }
    }
    public struct Color32 {
        public byte r,g,b,a;
        public Color32(byte r,byte g,byte b,byte a) { this.r=r;this.g=g;this.b=b;this.a=a; }
        public static implicit operator Color(Color32 c) { return new Color { value=c }; }
        public static implicit operator Color32(Color c) { return c.value; }
    }
    public struct Color {
        public Color32 value;
        public static bool operator ==(Color a,Color b) {
            return a.value.r==b.value.r && a.value.g==b.value.g && a.value.b==b.value.b && a.value.a==b.value.a;
        }
        public static bool operator !=(Color a,Color b) { return !(a==b); }
        public override bool Equals(object obj) { return obj is Color && this==(Color)obj; }
        public override int GetHashCode() { return value.r; }
    }
    public class Transform {
        public Transform parent;
        public Vector3 localPosition,position,localScale=Vector3.one,localEulerAngles;
        public Quaternion localRotation,rotation;
        public void SetParent(Transform t,bool world) { parent=t; }
    }
    public class Material {}
    public class MaterialPropertyBlock { public void Clear() {} public void SetTexture(string k,object v) {} }
    public class Renderer {
        public bool enabled=true;
        public int sortingOrder,sortingLayerID;
        public Material sharedMaterial;
        public void GetPropertyBlock(MaterialPropertyBlock block) {}
        public void SetPropertyBlock(MaterialPropertyBlock block) {}
    }
    public class GameObject {
        public readonly Transform transform=new Transform();
        public int layer;
        public bool activeInHierarchy=true;
        public tk2dSprite sprite;
        public tk2dSpriteAnimator animator;
        public GameObject(string name) {}
        public void SetActive(bool active) { activeInHierarchy=active; }
        public T AddComponent<T>() where T:tk2dSprite,new() { var s=new T(); s.gameObject=this; sprite=s; return s; }
        public T GetComponent<T>() where T:class { return (sprite as T) ?? (animator as T); }
    }
}
public class tk2dBaseSprite {
    public enum SpriteMaterialOverrideMode { OVERRIDE_MATERIAL_COMPLEX }
    public SpriteMaterialOverrideMode OverrideMaterialMode;
}
public class tk2dSprite : tk2dBaseSprite {
    public GameObject gameObject;
    public Transform transform { get { return gameObject.transform; } }
    public tk2dSpriteCollectionData Collection;
    public Renderer renderer=new Renderer();
    public int spriteId, rebuilds;
    public bool FlipX,FlipY,IsPerpendicular,ignoresTiltworldDepth;
    public float HeightOffGround;
    public Vector3 WorldCenter,scale;
    public Color color;
    public void SetSprite(tk2dSpriteCollectionData c,int i) { Collection=c; spriteId=i; }
    public void UpdateZDepth() {}
    public void ForceRotationRebuild() { rebuilds++; }
}
public class tk2dSpriteCollectionData {
    public tk2dSpriteCollectionData inst { get { return this; } }
    public object[] spriteDefinitions = new object[4];
    public Material[] materialInsts = { new Material(),new Material() };
}
public class AnimationFrame { public tk2dSpriteCollectionData spriteCollection; }
public class tk2dSpriteAnimationClip { public string name; public AnimationFrame[] frames; }
public class tk2dSpriteAnimator {
    public tk2dSprite Sprite;
    public tk2dSpriteAnimator Library { get { return this; } }
    public tk2dSpriteAnimationClip[] clips;
    public tk2dSpriteAnimationClip CurrentClip;
    public int CurrentFrame;
    public int GetClipIdByName(string name) { return 0; }
}
public class GameActor {
    public GameObject PlayEffectOnActor(GameObject go,Vector3 pos,bool a,bool b,bool c) { return go; }
}
public class PlayerController : GameActor {}
public class GameManager { public static GameManager Instance=new GameManager(); public PlayerController PrimaryPlayer=new PlayerController(); }
public class CheeseWheelItem { public bool IsCurrentlyActive; public GameObject TransformationVFX; }
public class PickupObjectDatabase { public static CheeseWheelItem item; public static CheeseWheelItem GetById(int id) { return item; } }
public class AIActor { public GameObject gameObject; public tk2dSprite sprite; public object optionalPalette; }
public class SpeculativeRigidbody { public Vector2 UnitCenter; }
public class SpawnManager {
    public static bool HasInstance=true;
    public static SpawnManager Instance=new SpawnManager();
    public Transform VFX = new Transform();
    public static bool Despawn(GameObject go) { go.SetActive(false); return true; }
}
public class BraveTime { public const float DeltaTime=0.04f; }

namespace EtgMultiplayer {
'@
# Get-B09Wire403 and its path resolver already use git --no-lazy-fetch.
# Also disable lazy fetch in the child environment for the pinned local read.
$previousLazyFetch = $env:GIT_NO_LAZY_FETCH
try {
    $env:GIT_NO_LAZY_FETCH = '1'
    $cs += Get-B09Wire403
} finally {
    $env:GIT_NO_LAZY_FETCH = $previousLazyFetch
}
$cs += Part Protocol 'public static class WireProtocol' '// Immutable identity of one host'
$cs += Part Transport 'public struct PeerHandle : IEquatable<PeerHandle>' '// 计划 §5.4：**进程级**'
$cs += 'internal sealed class EtgMultiplayerActiveEffectsState {' + (Part ActiveEffectsState 'internal readonly Dictionary<CheeseWheelItem, uint> activeItemLocalCheeses' 'internal readonly List<int> cheeseEatSlotScratch') + '}'
# Keep the namespace-level admission state and the live identity gates from production.
# This fixture exercises admission state, not the packet validator. Project just the size it references.
$wireNode = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Unit 'IdentityAnnouncementWire'))).GetRoot().Members[0].Members[0]
$cs += 'internal static class IdentityAnnouncementWire { ' + ($wireNode.Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ceq 'Size' }).ToString() + ' }'
$cs += Part IdentityAnnouncements 'internal sealed class IdentityAnnouncementCursor' 'internal static bool EnsureNamespace'
$cs += Part IdentityAnnouncements 'private static bool ContextCurrent' 'private static bool Newer'
$cs += (Part IdentityAnnouncements 'private static bool Current' 'internal static void Retire') + '}'
$cs += 'public partial class EtgMultiplayerPlugin {'
$cs += Part SessionAuthorityAccess 'private readonly IdentityAnnouncementAdmission.State' 'private void ResetIdentityAnnouncements'
$cs += Part SessionAuthorityAccess 'private bool RemoteIdentityAdmitted' '// Record exact, admitted departures'
$cs += Part SessionAuthorityAccess 'internal struct IdentityAnnouncementAccess' 'internal const uint PacketMagic'
$cs += (Part SessionAuthorityAccess 'internal IdentityAnnouncementAdmission.State State' 'internal uint RosterRevision') + '}'
$cs += Part BigShotgun 'private Peer PlayerShotPeer' 'private bool PlayerShotOwnerContextCurrent'
$cs += Part Blanks 'private Peer FindPeerBySlot' '// F7: queued host-side blanks'
$cs += @'
    internal const int MaxPeers=3;
    const byte ProtocolRevision=WireProtocol.Revision;
    const float ProjectileSnapshotInterval=.05f;
    static EtgMultiplayerPlugin Instance;
    internal sealed class Peer {
        public int assignedSlot;
        public PeerHandle handle;
        public Guid participantId;
        public uint originBinding;
        public ushort floor;
        public bool hasIdentity,hasPos,transportRecoveryPending,contentVerified,recoveryRequired;
    }
    Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    Dictionary<int,GameObject> ghosts=new Dictionary<int,GameObject>();
    readonly EtgMultiplayerActiveEffectsState activeEffectsState = new EtgMultiplayerActiveEffectsState();
    readonly RosterAnnouncementLedgerCore rosterAnnouncements=new RosterAnnouncementLedgerCore();
    List<CheeseWheelItem> cheeseCleanupScratch=new List<CheeseWheelItem>();
    bool IsClient,hosting,sessionStarted=true,ClientRecoveryBlocked;
    uint localOriginBinding=22,currentEnvelopeBinding=77,sessionEpoch=1,lastRosterEpoch=1;
    byte mySlot;
    EtgMultiplayerPlugin() { rosterAnnouncements.AcceptRoster(); identityRosterCore.SetMask(15); }
    int myFloor=5,hostFloorCounter=5;
    Guid wireSessionId=Guid.NewGuid();
    PeerHandle manualPeer=new PeerHandle { id=9 };
    void RefreshReplicaContactGateNow(bool immediate) {}
    void SendCheeseWheelLeaseEnd(CheeseWheelItem item) { activeEffectsState.activeItemLocalCheeses.Remove(item); }
    bool LocalVitalsReady() { return sessionStarted && !ClientRecoveryBlocked; }
    int relays, sends, broadcasts;
    bool nest, throwSend, separated;
    byte[] captured;
    EtgMultiplayerPlugin receiver;
    void RelayWrappedPoseForOrigin(byte[] raw,ushort floor,Peer peer) {
        if(floor!=hostFloorCounter || peer!=peers[peer.handle] || peer.originBinding!=currentEnvelopeBinding)
            throw new Exception("relay route");
        relays++;
    }
    void SendWorldPacket(byte[] data,PeerHandle to) {
        if(!to.Equals(manualPeer)) throw new Exception("wrong host");
        sends++; Record(data);
        if(receiver!=null) receiver.HandlePlayerCheeseUplink(data,receiver.peers[receiver.manualPeer]);
    }
    bool BroadcastWorldPacket(byte[] data) { broadcasts++; Record(data); return true; }
    void Record(byte[] data) {
        if(!PlayerCheeseWire.Valid(data,ProtocolRevision)) throw new Exception("invalid send");
        if(throwSend) throw new InvalidOperationException("send");
        if(nest) {
            nest=false;
            uint seq=BitConverter.ToUInt32(data,8);
            Time.unscaledTime+=.1f;
            TickPlayerCheese();
            separated=!ReferenceEquals(captured,data) && BitConverter.ToUInt32(data,8)==seq
                && BitConverter.ToUInt32(captured,8)==seq+1;
        }
        captured=data; // inspected immediately; not a queued transport
    }
    static int checks,failures;
    static void Check(bool ok,string name) {
        checks++;
        if(!ok) { failures++; Console.Error.WriteLine("FAIL "+name); }
    }
    static GameObject Source() {
        var go=new GameObject("source"){layer=29};
        var s=go.AddComponent<tk2dSprite>();
        var c=new tk2dSpriteCollectionData();
        s.SetSprite(c,3); s.renderer.sharedMaterial=c.materialInsts[1];
        s.renderer.sortingLayerID=-7; s.renderer.sortingOrder=345;
        s.FlipY=true; s.IsPerpendicular=true; s.HeightOffGround=-1.5f;
        s.color=new Color32(1,2,3,249); s.scale=new Vector3(-2,3,4);
        go.transform.localPosition=new Vector3(1.5f,-2,3);
        go.transform.localScale=new Vector3(4,5,6);
        go.transform.localEulerAngles=new Vector3(0,0,123);
        var clip=new tk2dSpriteAnimationClip { name="roll", frames=new [] {
            new AnimationFrame { spriteCollection=c },new AnimationFrame { spriteCollection=c } } };
        go.animator=new tk2dSpriteAnimator { Sprite=s,clips=new []{clip},CurrentClip=clip,CurrentFrame=8 };
        return go;
    }
    static EtgMultiplayerPlugin Node(bool client) {
        Time.unscaledTime=1;
        var p=new EtgMultiplayerPlugin { IsClient=client,hosting=!client,mySlot=(byte)(client?1:0) };
        p.Bind(client?0:1,77);
        return p;
    }
    void Bind(int slot,uint key) {
        var origin=Guid.NewGuid();
        var link=new Peer { handle=manualPeer,assignedSlot=slot,originBinding=IsClient?0:key,participantId=origin,contentVerified=true };
        var pose=new Peer { handle=manualPeer,assignedSlot=slot,originBinding=key,participantId=origin,hasIdentity=true,hasPos=true,
            floor=(ushort)(IsClient?myFloor:hostFloorCounter) };
        peers[manualPeer]=link; remotePlayers[slot]=pose; currentEnvelopeBinding=key;
        identityAnnouncements[slot]=new IdentityAnnouncementCursor { slot=slot,wire=wireSessionId,epoch=sessionEpoch,
            binding=key,participant=origin,client=IsClient,host=manualPeer,localSlot=mySlot,localBinding=localOriginBinding,
            source=link,player=pose };
        ghosts[slot]=new GameObject("ghost");
    }
    static PlayerCheeseWire.Frame Live(byte slot,uint seq) {
        return new PlayerCheeseWire.Frame { Slot=slot,Sequence=seq,Instance=1,Flags=13,Clip=0,AnimationFrame=1,Sprite=3,
            Layer=29,Color=0xf9030201u,SortingLayer=-7,SortingOrder=345,X=1.5f,Y=-2,Z=3,Rotation=123,
            ScaleX=4,ScaleY=5,ScaleZ=6,Height=-1.5f,SpriteScaleX=-2,SpriteScaleY=3,SpriteScaleZ=4,Material=1 };
    }
    void Uplink(PlayerCheeseWire.Frame f) { HandlePlayerCheeseUplink(PlayerCheeseWire.Encode(f,ProtocolRevision),peers[manualPeer]); }
    bool Showing(int slot) {
        CheeseView v=cheeseViews[slot];
        return v!=null && v.Sprite!=null && v.Sprite.renderer.enabled && v.Sprite.gameObject.activeInHierarchy;
    }
    static void Routes() {
        var h=Node(false);
        h.Uplink(Live(1,7)); h.TickPlayerCheese();
        Check(h.relays==1 && h.peers[h.manualPeer].floor==0 && h.remotePlayers[1].floor==5 && h.Showing(1),"host shows admitted slot, not connection");
        h.Uplink(Live(1,7)); h.Uplink(Live(1,6)); h.Uplink(Live(2,8));
        h.currentEnvelopeBinding=78; h.Uplink(Live(1,8)); h.currentEnvelopeBinding=77;
        Check(h.relays==1 && h.cheeseViews[1].Frame.Sequence==7,"duplicate, late, wrong slot/binding rejected");
        h.peers[h.manualPeer].transportRecoveryPending=true;
        h.Uplink(Live(1,8)); h.TickPlayerCheese();
        Check(h.relays==1 && !h.Showing(1),"recovering origin retired");
        h.Bind(1,89);
        h.currentEnvelopeBinding=77; h.Uplink(Live(1,300));
        h.currentEnvelopeBinding=89; h.Uplink(Live(1,1)); h.TickPlayerCheese();
        Check(h.relays==2 && h.Showing(1) && h.cheeseViews[1].Frame.Sequence==1,"rebind fresh sequence");
        h.remotePlayers[1].originBinding=90;
        h.Uplink(Live(1,2)); h.TickPlayerCheese();
        Check(h.relays==2 && !h.Showing(1),"connection cannot stand in for replaced pose");
        h.Bind(1,91); h.hostFloorCounter++;
        h.Uplink(Live(1,1)); h.TickPlayerCheese();
        Check(!h.Showing(1),"ahead of pose");
        h.remotePlayers[1].floor++; h.TickPlayerCheese();
        Check(h.Showing(1),"same lease after pose arrives");
        var c=Node(true);
        Check(!c.AcceptPlayerCheese(Live(1,1)),"own slot");
        Check(c.AcceptPlayerCheese(Live(0,uint.MaxValue)) && c.AcceptPlayerCheese(Live(0,1)),"serial wrap");
        c.TickPlayerCheese();
        Check(c.Showing(0) && !c.AcceptPlayerCheese(Live(0,uint.MaxValue)),"pre-wrap late");
        Time.unscaledTime=1.625f;
        Check(!c.AcceptPlayerCheese(Live(0,1)),"duplicate");
        Time.unscaledTime=1.75f; c.TickPlayerCheese();
        Check(!c.Showing(0) && !c.AcceptPlayerCheese(Live(0,1)),"lease deadline, duplicate did not extend");
        Check(c.AcceptPlayerCheese(Live(0,2)),"fresh after timeout");
        c.TickPlayerCheese(); var old=c.cheeseViews[0].Sprite;
        var end=new PlayerCheeseWire.Frame { Slot=0, Sequence=4 };
        Check(c.AcceptPlayerCheese(end) && !old.renderer.enabled && !c.AcceptPlayerCheese(Live(0,3)),"end beats late state");
        c.myFloor++; c.remotePlayers[0].floor++;
        Check(c.AcceptPlayerCheese(Live(0,1)),"floor reset");
        c.TickPlayerCheese(); Check(c.Showing(0),"next floor visible");
        c.myFloor++; c.TickPlayerCheese(); Check(!c.Showing(0),"local floor retires");
        c.Bind(0,95); c.AcceptPlayerCheese(Live(0,6)); c.TickPlayerCheese();
        c.sessionEpoch++; c.TickPlayerCheese(); Check(!c.Showing(0),"epoch retires");
        c.lastRosterEpoch=c.sessionEpoch; c.Bind(0,96);
        c.AcceptPlayerCheese(Live(0,8)); c.TickPlayerCheese();
        c.wireSessionId=Guid.NewGuid(); c.TickPlayerCheese(); Check(!c.Showing(0),"session retires");
        c.Bind(0,97); c.AcceptPlayerCheese(Live(0,9)); c.TickPlayerCheese();
        c.ClientRecoveryBlocked=true; c.TickPlayerCheese(); Check(!c.Showing(0),"client block clears");
    }
    static void Presentation() {
        var c=Node(true);
        c.AcceptPlayerCheese(Live(0,1)); c.TickPlayerCheese();
        var old=c.cheeseViews[0].Sprite;
        Check(old!=null && old.spriteId==3 && old.FlipY && old.renderer.sortingLayerID==-7,"applied state");
        c.remotePlayers[0].floor++; c.TickPlayerCheese();
        Check(!c.Showing(0) && !old.renderer.enabled,"pose changed floor, previous graphic hidden");
        c.remotePlayers[0].floor--; c.AcceptPlayerCheese(Live(0,2)); c.TickPlayerCheese();
        Check(c.Showing(0),"back on floor");
        old=c.cheeseViews[0].Sprite;
        c.ghosts.Remove(0); c.TickPlayerCheese();
        Check(!c.Showing(0) && !old.renderer.enabled,"lost ghost hidden");
        c.ghosts[0]=new GameObject("next"); c.TickPlayerCheese();
        Check(c.Showing(0) && c.cheeseViews[0].Sprite.transform.parent==c.ghosts[0].transform,"reattach leased sample");
        old=c.cheeseViews[0].Sprite;
        c.ghosts[0]=new GameObject("replacement"); c.TickPlayerCheese();
        Check(!old.renderer.enabled && c.Showing(0) && c.cheeseViews[0].Sprite!=old,"replace live ghost");
        for(int i=0;i<4;i++) {
            var f=Live(0,(uint)(3+i*2));
            if(i==0) f.Clip=7;
            if(i==1) f.AnimationFrame=200;
            if(i==2) f.Sprite=4;
            if(i==3) f.Material=ushort.MaxValue;
            old=c.cheeseViews[0].Sprite;
            c.AcceptPlayerCheese(f); c.TickPlayerCheese();
            Check(!c.Showing(0) && !old.renderer.enabled,"unresolvable frame "+i);
            Check(!c.AcceptPlayerCheese(Live(0,f.Sequence-1)),"visual retirement kept watermark");
            c.AcceptPlayerCheese(Live(0,f.Sequence+1)); c.TickPlayerCheese();
            Check(c.Showing(0),"next good frame");
        }
    }
    void VerifyBytes(PlayerCheeseWire.Frame f) {
        f.SourceTick=BitConverter.ToUInt32(captured,16);
        byte[] expected=PlayerCheeseWire.Encode(f,ProtocolRevision);
        bool same=captured.Length==expected.Length;
        for(int i=0;same && i<expected.Length;i++) same=captured[i]==expected[i];
        Check(same,"canonical bytes: "+expected.Length);
    }
    static GameObject Begin(EtgMultiplayerPlugin p) {
        Instance=p;
        return SpawnPlayerCheeseSource(GameManager.Instance.PrimaryPlayer,Source(),Vector3.zero,true,false,false);
    }
    static void Encoding() {
        var p=Node(false); p.cheeseSequence=uint.MaxValue;
        var go=Begin(p); p.TickPlayerCheese();
        Check(p.broadcasts==1 && p.sends==0,"host broadcast");
        p.VerifyBytes(Live(0,1));
        p.TickPlayerCheese(); Check(p.broadcasts==1,"send cadence");
        go.animator.CurrentClip=null; go.sprite.FlipX=true; go.sprite.FlipY=false;
        go.sprite.IsPerpendicular=false; go.sprite.renderer.enabled=false;
        go.sprite.renderer.sharedMaterial=go.sprite.Collection.materialInsts[0];
        Time.unscaledTime+=.1f; p.TickPlayerCheese();
        var f=Live(0,2); f.Clip=PlayerCheeseWire.NoClip; f.AnimationFrame=0; f.Flags=2; f.Material=0;
        p.VerifyBytes(f);
        p.nest=true; Time.unscaledTime+=.1f; p.TickPlayerCheese();
        Check(p.separated,"nested send cannot overwrite outer bytes");
        byte[] slot=p.captured;
        p.throwSend=true; Time.unscaledTime+=.1f;
        try { p.TickPlayerCheese(); Check(false,"send exception missing"); }
        catch(InvalidOperationException) { p.throwSend=false; }
        Time.unscaledTime+=.1f; p.TickPlayerCheese();
        Check(ReferenceEquals(slot,p.captured),"send exception returns slot");
        DespawnPlayerCheeseSource(go); p.TickPlayerCheese();
        p.VerifyBytes(new PlayerCheeseWire.Frame { Sequence=7 });
        Time.unscaledTime+=.75f; int sent=p.broadcasts; p.TickPlayerCheese();
        Check(p.broadcasts==sent,"end retransmit window");
        var c=Node(true); Begin(c); c.TickPlayerCheese();
        Check(c.broadcasts==0 && c.sends==1,"client unicast");
        c.VerifyBytes(Live(1,1));
    }
    static long Warm(bool ending) {
        var h=Node(false); var c=Node(true); c.receiver=h;
        var go=Begin(c);
        if(ending) DespawnPlayerCheeseSource(go);
        var item=new CheeseWheelItem { IsCurrentlyActive=true };
        c.activeEffectsState.activeItemLocalCheeses.Add(item,1);
        var target=new AIActor { sprite=go.sprite,gameObject=go };
        var body=new SpeculativeRigidbody();
        long bytes=0;
        for(int pass=0;pass<2;pass++) {
            int n=pass==0?1024:10000;
            int sends=c.sends,relays=h.relays;
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<n;i++) {
                Time.frameCount++; Time.unscaledTime+=.0625f;
                if(ending) c.EndPlayerCheeseSource(); // repeatedly exercise the short end window
                else {
                    go.transform.localPosition=new Vector3(i,2,3);
                    c.TrySpawnCheeseSuckVisual(target,body);
                }
                c.TickPlayerCheese();
                h.TickPlayerCheese();
            }
            bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            Check(c.sends-sends==n && h.relays-relays==n,"all samples sent and relayed");
            Check(ending ? !h.Showing(1) : h.Showing(1) && h.cheeseViews[1].Sprite.transform.localPosition.x==n-1
                && c.cheeseSuckSpawnCount==1,"warm path actually applied");
        }
        Check(bytes==0,ending?"end allocated":"active allocated");
        return bytes;
    }
    public static int Main() {
        Check(Wire403.Revision==255 && Wire403.CompatibilityRevision==403 && ProtocolRevision==255 && WireProtocol.CompatibilityRevision==412,"revision");
        PickupObjectDatabase.item=new CheeseWheelItem { TransformationVFX=Source() };
        Routes(); Presentation(); Encoding();
        long active=Warm(false),end=Warm(true);
        Console.WriteLine("R13_B_PLAYERCHEESE checks={0} failures={1} warm=10000x2 activeBytes={2} endBytes={3} allocatedBytes={4} wire=255 compat=412 native=false network=false",
            checks,failures,active,end,active+end);
        return failures==0?0:1;
    }
} }
'@
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$dir = Join-Path ([IO.Path]::GetTempPath()) ('etgm-r13-cheese-'+[Guid]::NewGuid().ToString('N'))
$file = Join-Path $dir 'Probe.cs'
$exe = Join-Path $dir 'Probe.exe'
$tmp,$temp = $env:TMP,$env:TEMP
$null = New-Item -ItemType Directory -Path $dir
try {
    Plain $dir
    $env:TMP=$env:TEMP=$dir
    [IO.File]::WriteAllText($file,$cs)
    Plain $file
    & "$fw\csc.exe" /nologo /noconfig /optimize+ /langversion:5 /codepage:65001 /nowarn:0649,0414,0169 "/r:$fw\System.dll" "/r:$fw\System.Core.dll" "/out:$exe" $file @units
    if ($LASTEXITCODE) { throw "C# 5 compile failed: $LASTEXITCODE" }
    Plain $exe
    & $exe
    if ($LASTEXITCODE) { throw "PlayerCheese test failed: $LASTEXITCODE" }
} finally {
    $env:TMP,$env:TEMP=$tmp,$temp
    Plain $dir
    foreach ($path in $exe,$file) {
        if (Test-Path -LiteralPath $path) { Plain $path; [IO.File]::Delete($path) }
    }
    [IO.Directory]::Delete($dir,$false)
}
