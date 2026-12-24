#requires -Version 7
# #3036: exercise the original and extracted plugin entry points against the same offline actors.
# Only the native engine, unrelated plugin services and transport are doubles. Emit stays in memory.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$base = '214feb739b29827f3142f7563c1ae54fa8b07e12'
$weapons = 'src/Gameplay/ItemsAndOther/Weapons/'
$light = $weapons + 'EtgMultiplayerGunLight.cs'
$adapter = $weapons + 'EtgMultiplayerPersonalGunSelect.cs'
function Source([string]$rel) { [IO.File]::ReadAllText((Join-Path $root $rel)) }
function Original([string]$rel) {
    $lines = & git --no-lazy-fetch --no-optional-locks -C $root show ($base + ':' + $rel)
    if ($LASTEXITCODE -ne 0) { throw "Missing baseline $base $rel" }
    $lines -join [Environment]::NewLine
}
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion('CSharp5')
function Tree([string]$s) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s, $parse) }
$oldLight = Original $light
$oldAdapter = Original $adapter
$newLight = Source $light
$newAdapter = Source $adapter
$before = (Tree $oldLight).GetRoot()
$after = (Tree $newLight).GetRoot()
$domain = $after.Members[0].Members
if ($after.Members[0].Name.ToString() -cne 'EtgMultiplayer' -or $domain.Count -ne 1 -or
    $domain[0].Identifier.Text -cne 'GunLightReplication' -or $domain[0].Modifiers.ToString() -cne 'internal static') {
    throw 'GunLight must be a standalone internal static domain.'
}
if (!(($after.Usings.ToString() -replace '\r','').StartsWith(($before.Usings.ToString() -replace '\r','')))) {
    throw 'Changed an existing domain using.'
}
$oldOwner = (Tree $oldAdapter).GetRoot()
$newOwner = (Tree $newAdapter).GetRoot()
if (($oldOwner.Usings.ToString() -replace '\r','') -cne ($newOwner.Usings.ToString() -replace '\r','')) { throw 'Caller usings changed.' }
function MemberKey($m) { if ($m.Declaration) { $m.Declaration.Variables.Identifier.Text -join ',' } else { $m.Identifier.Text } }
$preserve = @($oldOwner.Members[0].Members[0].Members) + @($before.Members[0].Members[0].Members | Where-Object {
    (MemberKey $_) -cin 'InstallGunLightHooks','TryResolveRemoteGunEffectAnchor','MsgGunLightState'
})
$members = $newOwner.Members[0].Members[0].Members
foreach ($m in $preserve) {
    $same = @($members | Where-Object { (MemberKey $_) -ceq (MemberKey $m) })
    if ((MemberKey $m) -ceq 'InstallPersonalGunSelectHooks') {
        $wheel = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseStatement('TryInstallStartupHook("WeaponWheelSelect", delegate {
            if (!TryInstallWeaponWheelGuard(harmony)) StartCoroutine(RetryWeaponWheelAfterStartup(harmony));
        });')
        $expected = $m.WithBody($m.Body.AddStatements($wheel))
        if ($same.Count -ne 1 -or ![Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::AreEquivalent($expected,$same[0])) {
            throw 'Gun selection hook order or optional wheel guard changed'
        }
        continue
    }
    if ($same.Count -ne 1 -or ($same[0].ToString() -replace '\r','') -cne ($m.ToString() -replace '\r','')) {
        throw ('Changed original registration, game selection or anchor adapter: ' + (MemberKey $m))
    }
}
$fields = @($members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    $_.Modifiers.ToString() -notmatch 'const|static' } | ForEach-Object { MemberKey $_ })
if (($fields -join ',') -cne 'personalGunSelectSources,gunLightState') { throw 'Additional direct instance state.' }

# Compile-time constants come from the actual product declarations, not a test-only version table.
function Const([string]$rel,[string]$name) {
    $m = [regex]::Matches((Source $rel),'(?m)^\s*(?:public|internal|private) const (?:byte|ushort|int|uint|float) ' +
        [regex]::Escape($name) + '\s*=[^;\r\n]+;')
    if ($m.Count -ne 1) { throw "Missing or ambiguous $name in $rel" }
    $m[0].Value.Trim()
}
$wireProtocol = 'namespace EtgMultiplayer { public static class WireProtocol {' +
    ((@('Revision','Magic','CompatibilityRevision','MaxPeers') | ForEach-Object { Const 'src/Networking/EtgMultiplayerProtocol.cs' $_ }) -join ' ') + '}}'
$pluginConstants = @(
    (Const 'src/Runtime/EtgMultiplayerMod.cs' 'MaxPeers')
    (Const ($weapons + 'EtgMultiplayerWeapons.cs') 'NoRemoteGun')
    (Const 'src/Gameplay/Combat/EtgMultiplayerProjectiles.cs' 'ProjectileSnapshotInterval')
    (Const 'src/Session/EtgMultiplayerModNetworkHeartbeat.cs' 'GameplayHeartbeatInterval')
    (Const 'src/Session/EtgMultiplayerIdentity.cs' 'ProtocolRevision')
) -join [Environment]::NewLine
$native = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
namespace BepInEx {
    public sealed class PluginInfo { public object Instance; public BepInPlugin Metadata; }
    public sealed class BepInPlugin { public string GUID; public Version Version; }
    namespace Bootstrap {
        public static class Chainloader { public static readonly Dictionary<string,PluginInfo> PluginInfos = new Dictionary<string,PluginInfo>(); }
    }
}
namespace HarmonyLib {
    public sealed class Harmony { public void Patch(MethodInfo original, HarmonyMethod prefix = null, HarmonyMethod transpiler = null) {} }
    public sealed class HarmonyMethod { public HarmonyMethod(Type type, string name) {} }
    public sealed class CodeInstruction { public object operand; public bool Calls(MethodInfo method) { return false; } }
    public static class AccessTools {
        public static MethodInfo Method(Type t, string name, Type[] args = null) { return null; }
        public static MethodInfo EnumeratorMoveNext(MethodInfo m) { return null; }
    }
}
public class GameUIRoot {}
public static class BraveTime {
    public static void RegisterTimeScaleMultiplier(float f, GameObject g) {} public static void ClearMultiplier(GameObject g) {}
}
public sealed class GameManager {
    public static readonly GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer; public bool IsLoadingLevel;
}
public class PlayerController : Component { public Gun CurrentGun, CurrentSecondaryGun; }
public class Gun : Component { public int PickupObjectId; public Light light; }
public class tk2dBaseSprite { public Renderer renderer = new Renderer(); }
public static class PickupObjectDatabase {
    public static readonly Dictionary<int,Gun> Guns = new Dictionary<int,Gun>();
    public static object GetById(int id) { Gun g; return Guns.TryGetValue(id, out g) ? g : null; }
}
namespace UnityEngine {
    public static class Time { public static float unscaledTime; }
    public sealed class WaitForEndOfFrame {}
    public struct Vector3 { public float x,y,z; public Vector3(float a,float b,float c) { x=a;y=b;z=c; } }
    public struct Color { public float r,g,b,a; public Color(float r,float g,float b,float a) {this.r=r;this.g=g;this.b=b;this.a=a;} }
    public struct Quaternion {
        public float x,y,z,w; public Quaternion(float x,float y,float z,float w) {this.x=x;this.y=y;this.z=z;this.w=w;}
        public static Quaternion Inverse(Quaternion q) { return new Quaternion(-q.x,-q.y,-q.z,q.w); }
        public static Quaternion operator *(Quaternion p,Quaternion q) {
            return new Quaternion(p.w*q.x+p.x*q.w+p.y*q.z-p.z*q.y,p.w*q.y-p.x*q.z+p.y*q.w+p.z*q.x,
                p.w*q.z+p.x*q.y-p.y*q.x+p.z*q.w,p.w*q.w-p.x*q.x-p.y*q.y-p.z*q.z);
        }
    }
    public sealed class Transform {
        public Transform parent; public Vector3 position,localPosition,localScale,lossyScale=new Vector3(1,1,1);
        public Quaternion rotation=new Quaternion(0,0,0,1),localRotation;
        public bool IsChildOf(Transform other) { for (Transform p=this;p!=null;p=p.parent) if(p==other)return true;return false; }
        public void SetParent(Transform p,bool preserveWorld) { parent=p; }
        public Vector3 InverseTransformPoint(Vector3 p) {
            return new Vector3((p.x-position.x)/lossyScale.x,(p.y-position.y)/lossyScale.y,(p.z-position.z)/lossyScale.z);
        }
    }
    public class Component { public GameObject gameObject; public Transform transform { get { return gameObject.transform; } } }
    public class Renderer { public bool enabled=true; }
    public enum LightType { Spot,Directional,Point,Area }
    public enum LightShadows { None,Hard,Soft }
    public enum LightRenderMode { Auto,ForcePixel,ForceVertex }
    public sealed class Light : Component {
        public bool enabled; public LightType type; public LightShadows shadows; public LightRenderMode renderMode;
        public int cullingMask,shadowResolution; public Color color; public object cookie,flare;
        public float intensity,range,spotAngle,bounceIntensity,cookieSize,shadowBias,shadowNormalBias,shadowNearPlane,shadowStrength;
    }
    public sealed class GameObject {
        public readonly string name; public int layer; public bool activeInHierarchy=true;
        public readonly Transform transform=new Transform(); public Light light;
        public static int Created,Destroyed; public static readonly List<Light> Live=new List<Light>();
        public GameObject(string name) { this.name=name; }
        public T AddComponent<T>() where T:Component,new() {
            T c=new T();c.gameObject=this;
            Light l=c as Light;
            if(l!=null) { light=l; if(name.StartsWith("EtgmGunLight_",StringComparison.Ordinal)) { Created++;Live.Add(l); } }
            return c;
        }
    }
    public static class Object {
        public static void Destroy(GameObject g) {
            if(g.light==null || g.light.enabled || !GameObject.Live.Remove(g.light))throw new Exception("foreign, enabled or double destroy");
            GameObject.Destroyed++;
        }
    }
}
'@
$harness = @'
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        __CONSTANTS__
        internal sealed class Peer { public int assignedSlot; public ushort floor,loadedFloor; public uint originBinding; }
        private sealed class RemoteWeaponDescriptor { public ushort equipmentRevision,gunId,secondaryGunId; public byte secondaryFlags; }
        private struct RemoteGunVisual { public GameObject go; public tk2dBaseSprite sprite; public bool drawReady; public ushort gunId; }
        private sealed class Weapons {
            public ushort localEquipmentRevision=7;
            public readonly Dictionary<int,RemoteGunVisual> remoteGunVisuals=new Dictionary<int,RemoteGunVisual>(),
                remoteSecondaryGunVisuals=new Dictionary<int,RemoteGunVisual>();
        }
        private readonly Weapons weaponsState = new Weapons();
        private readonly Dictionary<int,RemoteWeaponDescriptor> descriptors=new Dictionary<int,RemoteWeaponDescriptor>();
        private readonly Dictionary<int,Peer> owners=new Dictionary<int,Peer>();
        private RemoteWeaponDescriptor DescriptorFor(int slot) { RemoteWeaponDescriptor d; return descriptors.TryGetValue(slot,out d)?d:null; }
        private Peer PlayerShotPeer(int slot) { Peer p;return owners.TryGetValue(slot,out p)?p:null; }
        private ushort ToWireGunId(int id) { return id>=0 && id<100 ? (ushort)(id+1000):NoRemoteGun; }
        private ushort FromWireGunId(int id) { return id>=1000 && id<1100 ? (ushort)(id-1000):NoRemoteGun; }
        private bool ClientRecoveryBlocked,sessionStarted,IsClient,vitals;
        private byte mySlot=2; private int myFloor=9,hostFloorCounter=5;
        private uint currentEnvelopeBinding=41;
        private readonly object manualPeer=new object(); private Peer relayedOwner; private ushort relayedFloor;
        private readonly List<byte[]> sent=new List<byte[]>(),broadcast=new List<byte[]>(),relayed=new List<byte[]>();
        private int starts,vitalsReads;
        private IEnumerator loop; private object wait;
        private bool LocalVitalsReady() { vitalsReads++;return vitals; }
        private static EtgMultiplayerPlugin Instance { get { return null; } }
        private bool TryInstallStartupHook(string name, Action install) { throw new InvalidOperationException(name); }
        private void SetSteamNotice(string s,float t) {} private static string MenuText(string a,string b) { return a; }
        private void StartCoroutine(IEnumerator r) { starts++;loop=r;Check(r.MoveNext(),"start must yield");wait=r.Current; }
        private void SendWorldPacket(byte[] p,object target) { Check(ReferenceEquals(target,manualPeer),"manual uplink target");sent.Add(p); }
        private bool BroadcastWorldPacket(byte[] p) { broadcast.Add(p);return true; }
        private void RelayWrappedPoseForOrigin(byte[] p,ushort floor,Peer origin) { relayed.Add(p);relayedFloor=floor;relayedOwner=origin; }
        private void Step(float now) { Time.unscaledTime=now;Check(loop.MoveNext() && ReferenceEquals(loop.Current,wait),"end-of-frame reuse"); }
        private static int checks,negatives;
        private static void Check(bool ok,string label) { if(!ok)throw new Exception(label);checks++; }
        private static void Reject(bool ok,string label) { Check(ok,label); negatives++; }
        private static Gun NewGun(PlayerController owner,int id) {
            Gun g=new GameObject("gun").AddComponent<Gun>();g.PickupObjectId=id;g.transform.SetParent(owner.transform,false);
            g.transform.position=new Vector3(2,4,6);g.transform.lossyScale=new Vector3(2,2,4);
            Light l=g.light=new GameObject("source light").AddComponent<Light>();l.transform.SetParent(g.transform,false);
            l.transform.position=new Vector3(4,10,14);l.transform.lossyScale=new Vector3(4,6,4);l.transform.rotation=new Quaternion(0,0,1,0);
            l.gameObject.layer=12;l.enabled=true;l.type=LightType.Point;l.shadows=LightShadows.Soft;l.renderMode=LightRenderMode.ForcePixel;
            l.cullingMask=-9;l.color=new Color(0.25f,0.5f,0.75f,1);l.intensity=4;l.range=11;l.spotAngle=37;l.bounceIntensity=2;
            l.cookie=new object();l.flare=new object();PickupObjectDatabase.Guns[id]=g;return g;
        }
        private static void Snapshot(byte[] p,byte slot,uint seq,byte flags,ushort gun,ushort eq) {
            Check(p.Length==((flags&1)==0?20:104) && p[4]==0x2B && p[6]==255 && GunLightWire.Valid(p,ProtocolRevision),"packet length/opcode/version/validity");
            GunLightWire.Frame f=GunLightWire.ReadValidated(p);
            Check(f.Slot==slot && f.Sequence==seq && f.Flags==flags && f.GunId==gun && f.EquipmentRevision==eq,"slot/sequence/flags/map/revision");
        }
        private void CaptureCases() {
            var actor=new GameObject("owner").AddComponent<PlayerController>();GameManager.Instance.PrimaryPlayer=actor;
            actor.CurrentGun=NewGun(actor,10);actor.CurrentSecondaryGun=NewGun(actor,20);
            IsClient=true;InstallGunLightHooks(null);
            Check(starts==1 && wait is WaitForEndOfFrame && sent.Count==0,"one coroutine, yield precedes capture");
            Step(1);sessionStarted=true;ClientRecoveryBlocked=true;Step(2);
            ClientRecoveryBlocked=false;GameManager.Instance.IsLoadingLevel=true;Step(3);
            Reject(vitalsReads==0 && sent.Count==0,"stopped, recovering or loading should not read the actor");
            GameManager.Instance.IsLoadingLevel=false;Step(4);Reject(vitalsReads==1 && sent.Count==0,"cold unavailable owner");
            vitals=true;uint first=unchecked((uint)Environment.TickCount);Step(10);uint last=unchecked((uint)Environment.TickCount);
            Check(sent.Count==2 && broadcast.Count==0,"client sent both hands only to host");
            Snapshot(sent[0],2,1,3,1010,7);Snapshot(sent[1],2,2,7,1020,7);
            GunLightWire.Frame f=GunLightWire.ReadValidated(sent[1]);
            Check(unchecked(f.SourceTick-first)<=unchecked(last-first),"live source tick");
            Check(f.Position.x==1 && f.Position.y==3 && f.Position.z==2 && f.Rotation.z==1 && f.Rotation.w==0 &&
                f.Scale.x==2 && f.Scale.y==3 && f.Scale.z==1 && f.Depth==4,"relative transform and depth");
            Check(f.Layer==12 && f.Type==LightType.Point && f.Shadows==LightShadows.Soft && f.RenderMode==LightRenderMode.ForcePixel &&
                f.Color.r==0.25f && f.Color.g==0.5f && f.Color.b==0.75f && f.Color.a==1 && f.CullingMask==-9 &&
                f.Intensity==4 && f.Range==11 && f.SpotAngle==37 && f.BounceIntensity==2,"captured light payload");
            actor.CurrentGun.light.intensity=9;Step(10.01f);Reject(sent.Count==2,"hold yield before snapshot deadline");
            actor.CurrentSecondaryGun.light.enabled=false;Step(10.02f);Check(sent.Count==3,"off hand change before deadline");Snapshot(sent[2],2,3,5,1020,7);
            Step(10.051f);Check(sent.Count==4 && GunLightWire.ReadValidated(sent[3]).Intensity==9,"main snapshot refresh");Snapshot(sent[3],2,4,3,1010,7);
            weaponsState.localEquipmentRevision=8;Step(10.052f);Check(sent.Count==6,"equipment change snapshots both hands");
            Snapshot(sent[4],2,5,3,1010,8);Snapshot(sent[5],2,6,5,1020,8);
            vitals=false;Step(11);Check(sent.Count==8,"immediate first absence");
            Step(11.99f);Reject(sent.Count==8,"absence uses heartbeat, not snapshot timer");
            Step(12);Step(13);Step(14);Check(sent.Count==12,"three absent repeats and stop");
            for(int n=6;n<12;n++) Snapshot(sent[n],2,(uint)(n+1),(byte)((n&1)==0?0:4),ushort.MaxValue,8);
            vitals=true;IsClient=false;actor.CurrentSecondaryGun.transform.parent=null;Step(16);
            Check(sent.Count==12 && broadcast.Count==1,"detached gun ignored; host broadcasts");Snapshot(broadcast[0],0,13,3,1010,8);
            ClearGunLight();Step(16.001f);Check(broadcast.Count==2,"clear restarts capture but not the sequence");Snapshot(broadcast[1],0,14,3,1010,8);
            actor.CurrentGun=NewGun(actor,10);Step(16.002f);Check(broadcast.Count==3,"same ID new light sampled immediately");Snapshot(broadcast[2],0,15,3,1010,8);
        }
        private static byte[] Packet(byte slot,byte flags,uint seq,ushort wire,ushort eq) {
            return GunLightWire.Encode(new GunLightWire.Frame {Slot=slot,Flags=flags,Sequence=seq,SourceTick=765,GunId=wire,
                EquipmentRevision=eq,Scale=new Vector3(1,2,3),Rotation=new Quaternion(0,0,0,1),Depth=2,Intensity=4,Range=11},ProtocolRevision);
        }
        private RemoteGunVisual Visual(int slot,bool secondary,ushort gun) {
            var v=new RemoteGunVisual {go=new GameObject("remote gun"),sprite=new tk2dBaseSprite(),drawReady=true,gunId=gun};
            (secondary?weaponsState.remoteSecondaryGunVisuals:weaponsState.remoteGunVisuals)[slot]=v;return v;
        }
        private static Light Replica(Transform anchor) {
            Light found=null;foreach(Light l in GameObject.Live)if(l.transform.parent==anchor) {if(found!=null)throw new Exception("duplicate light at anchor");found=l;}
            return found;
        }
        private void RemoteCases(bool split) {
            sessionStarted=true;
            var main=Visual(2,false,10);var d=new RemoteWeaponDescriptor {gunId=10,secondaryGunId=20,secondaryFlags=1,equipmentRevision=7};
            descriptors[2]=d;
            var connection=new Peer {assignedSlot=2,originBinding=41,loadedFloor=5,floor=(ushort)(split?0:5)};
            var a=Packet(2,3,300,1010,7);var b=Packet(2,7,2,1020,7);
            var owner=connection;owners[2]=owner;
            HandleGunLightUplink(a,new Peer {assignedSlot=3,originBinding=41});Reject(relayed.Count==0,"wrong assigned slot despite valid mapped owner");
            HandleGunLightUplink(a,new Peer {assignedSlot=2,originBinding=40});Reject(relayed.Count==0,"wrong connection binding despite valid mapped owner");
            owners.Remove(2);HandleGunLightUplink(a,connection);Reject(relayed.Count==0,"no owner for slot");
            owners[2]=new Peer {assignedSlot=2,originBinding=40,loadedFloor=5};
            HandleGunLightUplink(a,connection);Reject(relayed.Count==0,"slot reowned, envelope mismatch");
            owners[2]=owner;IsClient=true;Reject(!ReceiveGunLight(a),"client's own slot");IsClient=false;
            Reject(!ReceiveGunLight(Packet(2,3,300,5000,7)),"unknown gun map");
            HandleGunLightUplink(a,connection);
            Check(relayed.Count==1 && ReferenceEquals(a,relayed[0]) && ReferenceEquals(connection,relayedOwner) && relayedFloor==5 &&
                GunLightWire.ReadValidated(relayed[0]).GunId==1010 && GameObject.Created==0,"relay exact original bytes/connection, no eager view");
            TickGunLight();Light first=Replica(main.go.transform);
            Check(first!=null && first.enabled && GameObject.Created==1 && first.gameObject.name=="EtgmGunLight_2_primary" &&
                first.cookie==PickupObjectDatabase.Guns[10].light.cookie,"primary mounted on its ready gun using local template");
            HandleGunLightUplink(a,connection);Reject(relayed.Count==1,"equal sequence not relayed");
            HandleGunLightUplink(Packet(2,3,299,1010,7),connection);Reject(relayed.Count==1,"stale sequence not relayed");
            Reject(!ReceiveGunLight(a),"duplicate direct receive");
            TickGunLight();TickGunLight();Check(GameObject.Created==1 && GameObject.Destroyed==0 && Replica(main.go.transform)==first,"repeated ticks do not duplicate the light");
            HandleGunLightUplink(b,connection);TickGunLight();
            Check(relayed.Count==2 && ReferenceEquals(relayed[1],b) && GameObject.Live.Count==1,"off-hand has independent sequence and no main-hand fallback");
            var off=Visual(2,true,20);TickGunLight();Light second=Replica(off.go.transform);
            Check(second!=null && second.enabled && GameObject.Created==2 && second.gameObject.name=="EtgmGunLight_2_secondary","secondary lookup uses secondary visuals");
            off.sprite.renderer.enabled=false;TickGunLight();Check(!second.enabled && Replica(off.go.transform)==second,"hidden anchor retains one disabled light");
            off.sprite.renderer.enabled=true;TickGunLight();
            Check(ReceiveGunLight(Packet(2,4,3,ushort.MaxValue,7)) && GameObject.Live.Count==1 && !second.enabled && Replica(main.go.transform)==first,"absent frame clears only its hand immediately");
            Reject(!ReceiveGunLight(b),"stale off-hand cannot resurrect light");
            var swapped=Visual(2,false,20);d.equipmentRevision=8;d.gunId=20;
            var rebinding=Packet(2,3,301,1020,8);Check(ReceiveGunLight(rebinding),"gun rebind frame accepted");TickGunLight();
            Light rebased=Replica(swapped.go.transform);
            Check(!first.enabled && Replica(main.go.transform)==null && rebased!=null && rebased!=first && GameObject.Live.Count==1 &&
                rebased.cookie==PickupObjectDatabase.Guns[20].light.cookie,"gun ID/revision/anchor rebind destroys previous visual");
            d.secondaryGunId=20;weaponsState.remoteSecondaryGunVisuals.Remove(2);
            Check(ReceiveGunLight(Packet(2,7,4,1020,8)),"restore secondary");TickGunLight();
            Reject(GameObject.Live.Count==1 && Replica(swapped.go.transform)==rebased,"missing off hand must not fall back to a matching primary gun ID");
            weaponsState.remoteSecondaryGunVisuals[2]=off;TickGunLight();
            Check(Replica(off.go.transform)!=null && Replica(off.go.transform)!=rebased && GameObject.Live.Count==2,"identical gun IDs, independent anchors");
            int destroyed=GameObject.Destroyed;
            ClearGunLightSlot(2);ClearGunLightSlot(2);TickGunLight();
            Check(GameObject.Destroyed==destroyed+2 && GameObject.Live.Count==0,"twice-cleared slot destroys each light once");
            Check(ReceiveGunLight(Packet(2,3,4,1020,8)),"cleared slot accepts fresh sequence");TickGunLight();
            Light oldOwnerLight=Replica(swapped.go.transform);
            currentEnvelopeBinding=42;owner.originBinding=42;
            Check(ReceiveGunLight(Packet(2,3,uint.MaxValue,1020,8)) && !oldOwnerLight.enabled && GameObject.Live.Count==0,"binding change retires previous frame before tick");
            Check(ReceiveGunLight(Packet(2,3,0,1020,8)),"sequence wrap");Reject(!ReceiveGunLight(Packet(2,3,uint.MaxValue,1020,8)),"stale pre-wrap frame");
            TickGunLight();Check(GameObject.Live.Count==1,"new binding visual");
            owner=new Peer {assignedSlot=2,originBinding=42,floor=5,loadedFloor=9};owners[2]=owner;
            IsClient=true;mySlot=1;TickGunLight();Check(GameObject.Live.Count==0,"client floor checked, not host floor");
            owner.loadedFloor=0;
            owner.floor=(ushort)myFloor;Check(ReceiveGunLight(Packet(2,3,1,1020,8)),"new site after floor retirement");TickGunLight();
            var other=new EtgMultiplayerPlugin();other.ClearGunLight();Check(GameObject.Live.Count==1,"two plugin instances do not share state");
            ClientRecoveryBlocked=true;TickGunLight();Check(GameObject.Live.Count==0 && GameObject.Created==GameObject.Destroyed,"recovery clears all views");
        }
        public static int[] RunGunLightCases() {
            Check(MsgGunLightState==0x2B && ProtocolRevision==255 && WireProtocol.CompatibilityRevision==412,"message and compatibility");
            new EtgMultiplayerPlugin().CaptureCases();int capture=checks;
            new EtgMultiplayerPlugin().RemoteCases(__SPLIT__);
            return new int[] {capture,checks-capture,negatives,GameObject.Created,GameObject.Destroyed};
        }
    }
}
'@
$floorCheck = (Tree (Source ($weapons+'EtgMultiplayerBigShotgun.cs'))).GetRoot().DescendantNodes() | Where-Object { $_.Identifier.ValueText -ceq 'PlayerShotPeerOnFloor' }
$harness = $harness.Replace('__CONSTANTS__',$pluginConstants + [Environment]::NewLine + $floorCheck.ToString())
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($dll in Get-ChildItem (Join-Path $PSHOME 'ref') -Filter '*.dll' -File) {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($dll.FullName)
})
$shared = @($wireProtocol,$native,(Source 'src/Networking/EtgMultiplayerProjectileWire.cs'),(Source 'src/Networking/GunLightWire.cs'),
    (Source 'src/Presentation/GunLightVisual.cs'),(Source ($weapons+'EtgMultiplayerGunEffectAnchor.cs')))
function Run-Probe([string]$name,[string]$domain,[string]$caller) {
    $actors = $harness.Replace('__SPLIT__', ($name -eq 'split').ToString().ToLowerInvariant())
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($s in @($domain,$caller,$actors)+$shared) { Tree $s })
    $opts = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new('DynamicallyLinkedLibrary')
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(('GunLight_'+$name+'_'+[guid]::NewGuid().ToString('N')),$trees,$refs,$opts)
    $ms = [IO.MemoryStream]::new()
    try {
        $result = $comp.Emit($ms)
        if (!$result.Success) { throw ("$name C#5: " + (($result.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine)) }
        $type = [Reflection.Assembly]::Load($ms.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)
        $type.GetMethod('RunGunLightCases').Invoke($null,$null)
    } finally { $ms.Dispose() }
}
$split = @(Run-Probe 'split' $newLight $newAdapter)
$baseline = @(Run-Probe 'baseline' $oldLight $oldAdapter)
$current = @(Run-Probe 'extracted' $newLight $newAdapter)
if (($split -join ',') -cne ($current -join ',')) { throw 'Connection and pose floor observations differ' }
if (($current -join ',') -cne ($baseline -join ',')) { throw "Baseline/candidate observations differ: $baseline vs $current" }
Write-Host (("PASS #3036 W18-01 C#5 in-memory baseline and candidate each {0} checks (capture {1}, receive/tick {2}; {3} negative controls), " +
    "test light objects created/destroyed {4}/{5}, 0x2B absent/present 20/104 B, wire255 compat412.") -f
    ($current[0]+$current[1]),$current[0],$current[1],$current[2],$current[3],$current[4])
