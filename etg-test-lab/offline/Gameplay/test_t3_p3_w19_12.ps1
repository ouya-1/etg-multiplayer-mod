#requires -Version 7.0
# Offline only: compile the complete descriptor unit, its exact host facades, and the production
# wire/state slices against in-memory Unity, catalog and transport doubles. No game assemblies.
using namespace Microsoft.CodeAnalysis
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$base = '214feb739b29827f3142f7563c1ae54fa8b07e12'
$wireFile = 'src/Networking/EtgMultiplayerWeaponDescriptorWire.cs'
$meshFile = 'src/Presentation/EtgMultiplayerPlayerMeshes.cs'
$c5 = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
function Source([string]$path) { [IO.File]::ReadAllText((Join-Path $root $path)) }
function Tree([string]$source) {
    $t = [CSharpSyntaxTree]::ParseText($source,$c5)
    $errs = @($t.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errs.Count) { throw ($errs -join [Environment]::NewLine) }
    $t
}
function Type-Node($unit, [string]$name) {
    $hits = @($unit.Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($hits.Count -ne 1 -or $unit.Members[0].Name.ToString() -cne 'EtgMultiplayer') { throw "Missing/ambiguous type: $name" }
    $hits[0]
}
function Names($n) {
    if ($n -is [FieldDeclarationSyntax]) { foreach ($v in $n.Declaration.Variables) { $v.Identifier.ValueText } }
    else { $n.Identifier.ValueText }
}
function Pick($type, [string[]]$names) {
    foreach ($name in $names) {
        $hits = @($type.Members | Where-Object { @(Names $_) -ccontains $name })
        if ($hits.Count -ne 1) { throw "Missing/ambiguous member $($type.Identifier.ValueText).$name ($($hits.Count))" }
        $hits[0].ToString()
    }
}
function Part([string]$file, [string]$type, [string[]]$names) {
    Pick (Type-Node ((Tree (Source $file)).GetRoot()) $type) $names
}
function Signature($m) {
    if ($m -is [MethodDeclarationSyntax]) {
        return ('method '+$m.Modifiers.ToString()+' '+$m.ReturnType.ToString()+' '+$m.Identifier.ValueText+
            ($m.ParameterList.ToString() -replace '\s',''))
    }
    # All three nested types and the existing static native-muzzle cache retain their exact shapes.
    $m.ToString() -replace '\s',''
}

$before = (git --no-optional-locks -C $root show ($base + ':' + $wireFile)) -join [Environment]::NewLine
if ($LASTEXITCODE -ne 0) { throw 'Baseline descriptor not available' }
$oldRoot = (Tree $before).GetRoot()
$old = Type-Node $oldRoot 'EtgMultiplayerPlugin'
$after = Source $wireFile
$newRoot = (Tree $after).GetRoot()
$flow = Type-Node $newRoot 'WeaponDescriptorFlow'
if ($newRoot.Members[0].Members.Count -ne 1 -or $flow.Modifiers.ToString() -cne 'internal static' -or
    (($newRoot.Usings | ForEach-Object ToString) -join ";") -cne (($oldRoot.Usings | ForEach-Object ToString) -join ";")) { throw 'Descriptor type ownership/usings changed' }
$meshRoot = (Tree (Source $meshFile)).GetRoot()
$mesh = Type-Node $meshRoot 'EtgMultiplayerPlugin'
$oldNames = @($old.Members | ForEach-Object { Names $_ })
$facades = @($mesh.Members | Where-Object { $oldNames -ccontains (@(Names $_)[0]) })
$sigA = @($old.Members | ForEach-Object { Signature $_ } | Sort-Object)
$sigB = @($facades | ForEach-Object { Signature $_ } | Sort-Object)
if ($sigA.Count -ne $sigB.Count -or (Compare-Object $sigA $sigB -CaseSensitive)) { throw 'Lost or changed host facade/type' }
$port = @(Pick $mesh 'WeaponDescriptorPort') -join ''
$hostSlice = $meshRoot.Usings.ToFullString()+"`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n"+
    $port+[Environment]::NewLine+(($facades | ForEach-Object ToFullString) -join [Environment]::NewLine)+"`n} }"

$wepDir = 'src/Gameplay/ItemsAndOther/Weapons/'
$net = 'src/Networking/'
$sess = 'src/Session/'
$weapons = $wepDir + 'EtgMultiplayerWeapons.cs'
$state = $wepDir + 'EtgMultiplayerWeaponsState.cs'
$op = $wepDir + 'EtgMultiplayerWeaponOperationReplayCore.cs'
$mod = 'src/Runtime/EtgMultiplayerMod.cs'
$heart = $sess+'EtgMultiplayerModNetworkHeartbeat.cs'
$identity = $sess+'EtgMultiplayerSessionAuthorityAccess.cs'
$identityFlow = $sess+'EtgMultiplayerIdentity.cs'
$session = $sess+'EtgMultiplayerSession.cs'
$plugin = 'EtgMultiplayerPlugin'
$peer = @(Type-Node ((Tree (Source $heart)).GetRoot()) $plugin)[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'Peer' }
$real = @(
    'using System; using System.Collections.Generic; using System.Net; using UnityEngine; namespace EtgMultiplayer {'
    (Type-Node ((Tree (Source ($net+'EtgMultiplayerTransport.cs'))).GetRoot()) 'PeerHandle').ToString()
    'public static class WireProtocol {'
    Part ($net+'EtgMultiplayerProtocol.cs') 'WireProtocol' @('Revision','MaxPeers')
    '} internal sealed class ParticipantIdentityFlow {'
    Part $identityFlow 'ParticipantIdentityFlow' @('ProtocolRevision')
    '} internal static class ProjectileWire {'
    Part ($net+'EtgMultiplayerProjectileWire.cs') 'ProjectileWire' @('WriteUInt16','WriteUInt32')
    '} internal sealed partial class CompatPickupWireMap {'
    Part ($net+'EtgMultiplayerCompatWireMap.cs') 'CompatPickupWireMap' @('toWire','fromWire','localGuns','ToWirePickupId','FromWirePickupId')
    'internal void BindFixture(int local,int wire,bool gun) { toWire.Add(local,wire); fromWire.Add(wire,local); if(gun) localGuns.Add(local); } }'
    'internal sealed class WeaponOperationReplayCore {'
    Part $op 'WeaponOperationReplayCore' @('weaponFailureLogAt','FailureLogAt','RecordFailureLog')
    '} internal sealed class EtgMultiplayerWeaponsState {'
    Part $state 'EtgMultiplayerWeaponsState' @('descriptorRefusals','descriptorCollectionUnresolved','descriptorHashMismatch',
        'RefuseReceivedHash','RefuseReceivedCollection','DescriptorRefusalCore','descriptorAccepted',
        'publication','localEquipmentRevision','descriptorRefused','PublishDescriptor','RefuseDescriptor','WeaponDescriptorPublicationCore',
        'remoteWeaponDescriptorHeads','remoteGunDescriptors','operationReplay','localSwordGun','localSwordAnimWasPlaying',
        'localSlashLatchUntil','localSlashUnobservableLogged')
    '} public partial class EtgMultiplayerPlugin {'
    Part $weapons $plugin @('NoRemoteGun','WeaponDescriptorSize','WeaponDescriptorKindGun','PhaseIdle','PhaseFire','PhaseThrowPrep',
        'FlagFireCaptured','FlagFinalPool','FlagCriticalPool','HandOffsetScale','ShadowShotBit','SlashLatchSeconds','DescriptorRefusal','weaponsState')
    Part $mod $plugin @('Magic','MsgWeaponDescriptor','MsgWeaponDescriptorRequest','MaxPeers','Instance')
    Part $identity $plugin @('ProtocolRevision','pickupWireMap')
    Part $heart $plugin @('peers','manualPeer','HasManualPeer')
    Part $session $plugin @('remotePlayers','PeerTimeout')
    Part 'src/Gameplay/ItemsAndOther/Weapons/EtgMultiplayerShooterContactCue.cs' $plugin @('GunVisualResource')
    'internal sealed class Peer {'
    Pick $peer @('assignedSlot','originBinding','handle','lastRx','remoteGunGated','lastDescriptorRequestAt')
    '} } }'
) -join [Environment]::NewLine

$native = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
namespace Dungeonator { internal class FixtureMarker {} }
namespace HarmonyLib {
    public static class AccessTools {
        public static FieldInfo Field(Type t,string name) { return t.GetField(name, BindingFlags.Instance|BindingFlags.NonPublic); }
    }
}
namespace UnityEngine {
    public struct Vector2 {
        public float x,y; public Vector2(float x,float y) { this.x=x; this.y=y; }
        public static Vector2 zero { get { return new Vector2(); } }
    }
    public struct Vector3 {
        public float x,y,z; public Vector3(float x,float y) { this.x=x; this.y=y; this.z=0; }
    }
    public class Transform {
        public Vector3 position; public Transform parent;
        public bool IsChildOf(Transform target) {
            for(Transform t=this;t!=null;t=t.parent) if(t==target) return true;
            return false;
        }
    }
    public static class Time { public static float unscaledTime; public static int frameCount; }
    public static class Mathf {
        public static int RoundToInt(float f) { return (int)Math.Round(f,MidpointRounding.ToEven); }
        public static int Clamp(int v,int lo,int hi) { return Math.Max(lo,Math.Min(hi,v)); }
        public static float Min(float a,float b) { return Math.Min(a,b); }
    }
}
public class tk2dSpriteCollectionData { public string spriteCollectionName; public object[] spriteDefinitions; }
public class tk2dBaseSprite { public int spriteId; public tk2dSpriteCollectionData Collection; }
public class tk2dSpriteAnimator { public string playing; public bool IsPlaying(string clip) { return playing==clip; } }
public class FixtureGameObject { public string name; }
public class Projectile { public FixtureGameObject gameObject; }
public class ProjectileModule {
    public enum ShootStyle { SemiAutomatic, Automatic, Beam }
    public ShootStyle shootStyle; public Projectile first;
    public Projectile GetCurrentProjectile() { return first; }
}
public class FixtureVolley { public List<ProjectileModule> projectiles; }
public class Gun {
    public int PickupObjectId; public bool IsFiring,usesContinuousMuzzleFlash,IsPreppedForThrow,IsCharging,IsReloading,
        IsHeroSword,DidTransformGunThisFrame,IsTrickGun;
    private bool m_isContinuousMuzzleFlashOut;
    public void SetMuzzle(bool v) { m_isContinuousMuzzleFlashOut=v; }
    public ProjectileModule DefaultModule; public FixtureVolley Volley; public object CurrentOwner; public string reloadAnimation,shootAnimation;
    public tk2dBaseSprite sprite; public tk2dSpriteAnimator spriteAnimator;
    public Transform transform=new Transform(),barrelOffset;
}
public class PlayerController {
    public Gun CurrentGun,CurrentSecondaryGun; public bool IsDodgeRolling; public int characterIdentity;
    public Transform transform=new Transform();
}
public class GameManager { public static GameManager Instance; public PlayerController PrimaryPlayer; }
public static class PickupObjectDatabase {
    public static readonly Dictionary<int,object> Objects=new Dictionary<int,object>(); public static int Reads;
    public static object GetById(int id) { Reads++; object o; return Objects.TryGetValue(id,out o)?o:null; }
}
'@

$probe = @'
using System;
using UnityEngine;
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        // Only the other domains and Unity API are replaced. Descriptor binding, sender/slot tests,
        // native hand sampling, packet comparisons, maps and publication all execute production code.
        private bool sessionStarted=true, hosting=true, IsClient, fixtureReady=true, broadcastOk=true;
        private Guid wireSessionId=new Guid("af4a277f-1163-4b51-83f4-318d8ff6da2f");
        private uint sessionEpoch=3, currentEnvelopeBinding, localBinding=271;
        private byte mySlot; private int myFloor=2,hostFloorCounter=2;
        private GunVisualResource known,proven,atlas;
        private byte[] lastBroadcast,lastSent; private PeerHandle lastTarget;
        private int broadcasts,sends,lookups,logs;
        private int EffectiveGunPickupId(Gun gun) { return gun.PickupObjectId; }
        internal bool IsLocalTrickGunAlternate(Gun gun) { return gun.IsTrickGun; }
        private bool IsWorldSessionEnvelopeReady() { return fixtureReady; }
        private ushort CurrentWorldFloor() { return (ushort)(IsClient?myFloor:hostFloorCounter); }
        private uint LocalOriginBinding() { return localBinding; }
        private void LogBoth(string line) { logs++; }
        private bool BroadcastWorldPacket(byte[] p) { lastBroadcast=p; broadcasts++; return broadcastOk; }
        private void SendWorldPacket(byte[] p,PeerHandle target) { lastSent=p; lastTarget=target; sends++; }
        private GunVisualResource ResolveGunVisual(ushort id) { lookups++; return known; }
        private GunVisualResource ResolveGunVisualByHash(ushort hash,ushort sprite) { return atlas; }
        private GunVisualResource ResolveProvenFormGunVisual(ushort id,ushort hash,ushort sprite) { return proven; }
        private static int checks;
        private static void Check(bool yes,string why) { if(!yes) throw new Exception(why); checks++; }
        private static ushort U16(byte[] a,int i) { return BitConverter.ToUInt16(a,i); }
        private static short I16(byte[] a,int i) { return BitConverter.ToInt16(a,i); }
        private static uint U32(byte[] a,int i) { return BitConverter.ToUInt32(a,i); }
        private static void Set16(byte[] a,int i,int v) { a[i]=(byte)v; a[i+1]=(byte)(v>>8); }
        private static void Set32(byte[] a,int i,uint v) { Set16(a,i,(int)v); Set16(a,i+2,(int)(v>>16)); }
        private static void EqualBytes(byte[] a,byte[] b,string why) {
            Check(a.Length==b.Length,why+" length");
            for(int i=0;i<a.Length;i++) Check(a[i]==b[i],why+" byte "+i);
        }
        private static Peer MakePeer(int slot,int handle,uint binding) {
            return new Peer { assignedSlot=slot,handle=new PeerHandle { id=handle },originBinding=binding };
        }
        private static Gun MakeGun(int id,string name,int sprite,int count,PlayerController player,float x,float y) {
            var coll=new tk2dSpriteCollectionData { spriteCollectionName=name, spriteDefinitions=new object[count] };
            var g=new Gun { PickupObjectId=id, sprite=new tk2dBaseSprite {spriteId=sprite,Collection=coll},
                CurrentOwner=player, DefaultModule=new ProjectileModule { first=new Projectile {
                    gameObject=new FixtureGameObject { name=name+" shot" } } } };
            g.transform.parent=player.transform; g.transform.position=new Vector3(x,y);
            g.Volley=new FixtureVolley { projectiles=new System.Collections.Generic.List<ProjectileModule> { g.DefaultModule } };
            return g;
        }
        private static byte[] BlankRecord(byte slot,byte variant,uint tick,int floor,uint binding) {
            var b=new byte[58]; Set32(b,0,0x4d475445u); b[4]=0x18; b[5]=slot; b[6]=255; b[7]=1;
            Set16(b,8,1); Set16(b,10,65535); b[27]=variant; Set32(b,28,tick); Set32(b,32,(uint)floor);
            Set32(b,36,binding); Set16(b,40,65535); return b;
        }
        private static void Quantisation() {
            var b=new byte[] { 0xDA,0,0,0xB1 };
            float[] values={-600f,-128f,-1.5f/256f,-0.5f/256f,0f,0.5f/256f,1.5f/256f,127.99609375f,600f};
            short[] expected={-32768,-32768,-2,0,0,0,2,32767,32767};
            for(int i=0;i<values.Length;i++) {
                WriteQuantised(b,1,values[i]); Check(I16(b,1)==expected[i],"quantised "+i);
                Check(ReadQuantised(b,1)==expected[i]/256f && b[0]==0xDA && b[3]==0xB1,"quantised range/guard "+i);
            }
        }
        private static void Comparisons(byte[] a) {
            var b=(byte[])a.Clone();
            Check(SameWeaponSample(a,b) && SameWeaponIdentity(a,b),"equal copied sample");
            int[] identity={7,10,11,14,15,16,17,26,27,40,41,44,45,46,47,56,57};
            for(int i=0;i<58;i++) {
                b[i]^=0x40;
                Check(!SameWeaponSample(a,b),"sample byte "+i);
                Check(SameWeaponIdentity(a,b)==(Array.IndexOf(identity,i)<0),"identity byte "+i);
                b[i]^=0x40;
            }
            var different=(byte[])b.Clone(); different[16]^=0x20;
            for(int i=0;i<2000;i++) if(!SameWeaponSample(a,b) || SameWeaponIdentity(a,different)) throw new Exception("warm comparisons");
            long start=GC.GetAllocatedBytesForCurrentThread();
            int matches=0;
            for(int i=0;i<20000;i++) {
                if(SameWeaponSample(a,b)) matches++; if(SameWeaponIdentity(a,b)) matches++;
                if(SameWeaponSample(a,different)) matches++; if(SameWeaponIdentity(a,different)) matches++;
            }
            long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            Check(matches==40000 && bytes==0,"warmed comparison allocated "+bytes);
        }
        private static void DescriptorReceive(EtgMultiplayerPlugin p,byte[] b,Gun primary) {
            Peer slot=MakePeer(1,17,271); slot.remoteGunGated=true; p.remotePlayers[1]=slot;
            var state=p.weaponsState;
            Check(p.IngestWeaponDescriptor(slot,b) && state.descriptorCollectionUnresolved==1 &&
                state.descriptorRefused==1 && p.DescriptorFor(1)==null && slot.remoteGunGated,"unavailable atlas retained only");
            var head=state.remoteWeaponDescriptorHeads[1];
            Check(!Object.ReferenceEquals(head.sample,b) && SameWeaponSample(head.sample,b),"head owns snapshot");
            p.known=new GunVisualResource {collection=primary.sprite.Collection};
            Check(!p.IngestWeaponDescriptor(slot,(byte[])b.Clone()) && state.descriptorAccepted==1 &&
                Object.ReferenceEquals(p.DescriptorFor(1),head) && !slot.remoteGunGated,"retry same sample installs without relay");
            Check(head.gunId==21 && head.secondaryGunId==65 && head.secondaryFlags==1 &&
                head.handAnchor.x==1.125f && head.secondaryMuzzleAnchor.y==-128f,"decoded mapped hands");
            var sample=new RemoteSecondarySample {present=true,versioned=true,owner=slot,binding=271,floor=2,
                wire=p.wireSessionId,epoch=p.sessionEpoch,equipmentRevision=head.equipmentRevision,gunId=65,sourceTick=0};
            Check(sample.Matches(head),"versioned secondary id"); sample.gunId=21; Check(!sample.Matches(head),"wrong hand id");
            sample.versioned=false; Check(!sample.Matches(head),"legacy tick differs");
            sample.sourceTick=head.sourceTick; Check(sample.Matches(head),"legacy exact tick");
            int lookups=p.lookups;
            Check(!p.IngestWeaponDescriptor(slot,b) && state.descriptorStale==1 && p.lookups==lookups,"installed duplicate no materialisation");
            var bad=(byte[])b.Clone(); bad[16]^=1;
            Check(!p.IngestWeaponDescriptor(slot,bad) && state.descriptorRefused==2 && p.lookups==lookups,"same revision changed content");
            bad=(byte[])b.Clone(); bad[18]^=1;
            Check(!p.IngestWeaponDescriptor(slot,bad) && state.descriptorRefused==3 && p.lookups==lookups,"same tick changed position");
            bad=(byte[])b.Clone(); Set32(bad,28,U32(b,28)-1);
            Check(!p.IngestWeaponDescriptor(slot,bad) && state.descriptorStale==2 && p.lookups==lookups,"late tick");
            bad=(byte[])b.Clone(); Set16(bad,40,65535);
            Check(!p.IngestWeaponDescriptor(slot,bad) && state.descriptorRefused==4,"secondary sentinel cannot be present");
            bad=(byte[])b.Clone(); bad[57]=0; Set16(bad,40,65535);
            Check(!p.IngestWeaponDescriptor(slot,bad) && state.descriptorRefused==5,"absent secondary tail must be clear");
            var next=(byte[])b.Clone(); Set32(next,28,U32(b,28)+1);
            p.known=new GunVisualResource {collection=new tk2dSpriteCollectionData {spriteCollectionName="wrong"}};
            Check(p.IngestWeaponDescriptor(slot,next) && state.descriptorHashMismatch==1 &&
                Object.ReferenceEquals(p.DescriptorFor(1),head),"unproven form leaves installed record");
            p.proven=new GunVisualResource();
            Check(!p.IngestWeaponDescriptor(slot,next) && state.descriptorAccepted==2 &&
                U32(p.DescriptorFor(1).sample,28)==U32(next,28),"proven form promotes retained head");
            Peer rebound=MakePeer(1,17,272); p.remotePlayers[1]=rebound;
            Check(p.DescriptorFor(1)==null && !p.IngestWeaponDescriptor(slot,b) && !p.IngestWeaponDescriptor(rebound,b),
                "old owner and binding no longer current");
        }
        private static void Routing() {
            var q=new EtgMultiplayerPlugin(); var state=q.weaponsState;
            Peer old=MakePeer(1,37,100), live=MakePeer(1,37,101), wanted=MakePeer(2,38,231);
            q.peers[old.handle]=old; q.currentEnvelopeBinding=100;
            var req=new byte[12]; req[4]=0x19; req[6]=255; req[7]=1; req[10]=0xB2;
            q.HandleClientWeaponDescriptorRequest(req,old);
            Check(q.broadcasts==1 && state.descriptorRequestsAnswered==1 && q.lastBroadcast.Length==58 && q.lastBroadcast[4]==0x18,"current owner answered");
            q.peers[old.handle]=live; q.HandleClientWeaponDescriptorRequest(req,old);
            Check(q.broadcasts==1 && state.descriptorRefused==1 && q.sends==0,"rebound handle rejects old request object");
            q.HandleClientWeaponDescriptorRequest(req,live);
            Check(state.descriptorRefused==2 && state.descriptorRequestsAnswered==1,"new object cannot use old envelope");
            q.currentEnvelopeBinding=101; q.HandleClientWeaponDescriptorRequest(req,live);
            Check(q.broadcasts==2 && state.descriptorRequestsAnswered==2,"new owner answered");
            q.remotePlayers[2]=wanted; req[5]=2; q.HandleClientWeaponDescriptorRequest(req,live);
            Check(q.sends==1 && q.lastTarget.Equals(wanted.handle) && !Object.ReferenceEquals(q.lastSent,req),"forward owned request copy");
            EqualBytes(q.lastSent,req,"forwarded request");
            req[5]=3; q.HandleClientWeaponDescriptorRequest(req,live);
            Check(q.sends==1 && state.descriptorRefused==3,"missing recipient has no fallback");
            q.remotePlayers[1]=MakePeer(1,37,101); q.peers[wanted.handle]=wanted;
            Peer expired=MakePeer(3,39,777); expired.lastRx=8f; q.peers[expired.handle]=expired;
            var packet=BlankRecord(1,0,7000,2,101); q.HandleClientWeaponDescriptor(packet,live);
            Check(q.sends==2 && q.lastTarget.Equals(wanted.handle) && !Object.ReferenceEquals(q.lastSent,packet) &&
                Object.ReferenceEquals(q.DescriptorFor(1).owner,q.remotePlayers[1]),"fresh relay and slot record distinct from connection");
            EqualBytes(q.lastSent,packet,"relayed descriptor"); q.HandleClientWeaponDescriptor(packet,live);
            Check(q.sends==2 && state.descriptorStale==1,"duplicate not relayed");

            Time.unscaledTime=10f; wanted.lastDescriptorRequestAt=9.125f;
            q.RequestWeaponDescriptor(wanted); Check(state.descriptorRequestsSent==0 && q.broadcasts==2,"request cooldown");
            wanted.lastDescriptorRequestAt=9f; q.RequestWeaponDescriptor(wanted);
            var sent=new byte[12]; Set32(sent,0,0x4d475445u); sent[4]=0x19; sent[5]=2; sent[6]=255; sent[7]=1; Set16(sent,8,1);
            Check(state.descriptorRequestsSent==1 && wanted.lastDescriptorRequestAt==10f,"request cooldown boundary"); EqualBytes(q.lastBroadcast,sent,"outgoing request");
            q.broadcastOk=false; Time.unscaledTime=11f; q.RequestWeaponDescriptor(wanted);
            Check(state.descriptorRequestsSent==1 && wanted.lastDescriptorRequestAt==11f,"rejected send not counted");
            q.IsClient=true; q.hosting=false; q.mySlot=2; req[5]=1; int prior=q.broadcasts;
            q.HandleWeaponDescriptorRequestFromHost(req); Check(q.broadcasts==prior,"client ignores other slot");
            req[5]=2; req[6]=254; q.HandleWeaponDescriptorRequestFromHost(req); Check(q.broadcasts==prior,"wrong revision");
            req[6]=255; q.fixtureReady=false; q.HandleWeaponDescriptorRequestFromHost(req); Check(q.broadcasts==prior,"no envelope");
            q.fixtureReady=true; q.broadcastOk=true; q.HandleWeaponDescriptorRequestFromHost(req);
            Check(q.broadcasts==prior+1 && state.descriptorRequestsAnswered==3,"client answers own slot");
        }
        public static string RunW1912() {
            var p=new EtgMultiplayerPlugin(); p.mySlot=1; Instance=p; checks=0;
            Time.unscaledTime=12.5f; Time.frameCount=5; var b=new byte[58];
            for(int i=0;i<b.Length;i++) b[i]=0xB6;
            GameManager.Instance=null; p.BuildWeaponDescriptor(b);
            EqualBytes(b,BlankRecord(1,0,12500,2,271),"absent player");
            Check(NoRemoteGun==65535 && p.ToWireGunId(5)==NoRemoteGun && p.FromWireGunId(0)==NoRemoteGun &&
                p.ResolveWireGun(0)==null && PickupObjectDatabase.Reads==0,"no map no database lookup");
            var map=new CompatPickupWireMap(); p.pickupWireMap=map;
            map.BindFixture(21,901,true); map.BindFixture(65,955,true); map.BindFixture(90,990,false);
            Check(p.ToWireGunId(-1)==NoRemoteGun && p.ToWireGunId(65535)==NoRemoteGun && p.ToWireGunId(70000)==NoRemoteGun &&
                p.ToWireGunId(90)==NoRemoteGun && p.FromWireGunId(990)==NoRemoteGun && p.FromWireGunId(65535)==NoRemoteGun,
                "sentinel/range/gun-only");
            var player=new PlayerController {characterIdentity=37}; player.transform.position=new Vector3(10,20);
            var g=MakeGun(21,"amber",13,3,player,11.125f,17.5f);
            var other=MakeGun(65,"violet",80000,260,player,9.875f,24f);
            g.barrelOffset=new Transform {position=new Vector3(12,19.25f)}; other.barrelOffset=new Transform {position=new Vector3(1100,-1100)};
            GameManager.Instance=new GameManager {PrimaryPlayer=player}; player.CurrentSecondaryGun=other;
            p.BuildWeaponDescriptor(b); EqualBytes(b,BlankRecord(1,37,12500,2,271),"offhand alone not a primary fallback");
            player.CurrentGun=g; PickupObjectDatabase.Objects[21]=g;
            Check(p.ResolveWireGun(901)==g && p.ResolveWireGun(955)==null && PickupObjectDatabase.Reads==2,"mapped gun and absent database entry");
            p.BuildWeaponDescriptor(b); var pair=(byte[])b.Clone();
            var expected=BlankRecord(1,37,12500,2,271); expected[7]=0; Set16(expected,10,901); Set16(expected,12,13);
            Set16(expected,14,33297); Set16(expected,16,13440); Set16(expected,18,288); Set16(expected,20,-640);
            Set16(expected,22,512); Set16(expected,24,-192); expected[26]=3; Set16(expected,40,955); Set16(expected,42,65535);
            Set16(expected,44,42589); Set16(expected,46,35451); Set16(expected,48,-32); Set16(expected,50,1024);
            Set16(expected,52,32767); Set16(expected,54,-32768); expected[56]=255; expected[57]=1;
            EqualBytes(b,expected,"dual record");
            player.CurrentGun=other; player.CurrentSecondaryGun=g; p.BuildWeaponDescriptor(b);
            Check(U16(b,10)==955 && U16(b,40)==901 && I16(b,18)==-32 && I16(b,48)==288 &&
                !SameWeaponIdentity(b,pair),"swapped hands");
            player.CurrentGun=g; player.CurrentSecondaryGun=null; p.BuildWeaponDescriptor(b);
            Check(U16(b,10)==901 && U16(b,40)==65535,"missing secondary sentinel");
            for(int i=42;i<58;i++) Check(b[i]==0,"no stale secondary bytes "+i);
            player.CurrentGun=null; p.BuildWeaponDescriptor(b); EqualBytes(b,BlankRecord(1,37,12500,2,271),"no stale primary bytes");
            player.CurrentGun=g; player.CurrentSecondaryGun=other; g.IsFiring=true; g.usesContinuousMuzzleFlash=true;
            Check(GunPhase(other,player,true)==PhaseIdle && GunPhase(other,player)==PhaseThrownOut &&
                (GunStateFlags(other,player,true)&32)==0 && (GunStateFlags(other,player)&32)!=0,"phase/state choose hand");
            Check(!GunFireActive(g) && GunPhase(g,player)==PhaseIdle,"continuous muzzle down");
            g.SetMuzzle(true); Check(GunFireActive(g) && GunPhase(g,player)==PhaseFire,"continuous muzzle up");
            g.SetMuzzle(false); g.DefaultModule.shootStyle=ProjectileModule.ShootStyle.Beam;
            Check(GunFireActive(g),"beam fallback");
            ushort op=65535; byte last=PhaseIdle; float began=0;
            Check(UpdateOperation(PhaseFire,g,ref op,ref last,ref began)==1 && op==1 && began==Time.unscaledTime &&
                UpdateOperation(PhaseIdle,g,ref op,ref last,ref began)==2,"operation start/stop and wrap");
            g.IsHeroSword=true; g.spriteAnimator=new tk2dSpriteAnimator {playing="slash"}; g.shootAnimation="slash";
            Check(p.SlashPhase(PhaseIdle,g)==PhaseSlash,"native slash"); g.spriteAnimator.playing=null; Time.unscaledTime+=0.125f;
            Check(p.SlashPhase(PhaseIdle,g)==PhaseSlash,"slash latch"); Time.unscaledTime+=0.125f;
            Check(p.SlashPhase(PhaseIdle,g)==PhaseIdle,"slash latch boundary");
            Quantisation(); Comparisons(pair); DescriptorReceive(p,pair,g);
            GameManager.Instance=null; Routing(); return checks+":"+Convert.ToBase64String(pair);
        }
    }
}
'@

$trees = [Collections.Generic.List[SyntaxTree]]::new()
foreach ($s in $real,$native,$probe) { $trees.Add((Tree $s)) }
$refs = [Collections.Generic.List[MetadataReference]]::new()
foreach ($dll in Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' -File) {
    $refs.Add([MetadataReference]::CreateFromFile($dll.FullName))
}
$options = [CSharpCompilationOptions]::new([OutputKind]::DynamicallyLinkedLibrary)
$common = [CSharpCompilation]::Create('W1912', $trees.ToArray(), $refs.ToArray(), $options)
function Run-Case([string]$tag, [string]$unit, [string]$hostPart, [string]$expectedFailure) {
    $c = $common.WithAssemblyName('W1912_'+$tag).AddSyntaxTrees((Tree $unit))
    if ($hostPart) { $c = $c.AddSyntaxTrees((Tree $hostPart)) }
    $memory = [IO.MemoryStream]::new()
    try {
        $result = $c.Emit($memory)
        if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
        $type = [Reflection.Assembly]::Load($memory.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin')
        try { $report = $type::RunW1912() } catch {
            if ($expectedFailure -and $_.Exception.GetBaseException().Message -ceq $expectedFailure) {
                Write-Host "Detected $tag : $expectedFailure"; return
            }
            throw
        }
        if ($expectedFailure) { throw "Undetected negative: $tag" }
        $report
    } finally { $memory.Dispose() }
}
$original = Run-Case 'original' $before '' ''
$current = Run-Case 'extracted' $after $hostSlice ''
if ($original -cne $current) { throw 'Original/current checks or encoded wire sample differ' }
Run-Case 'wrong_hand' ($after.Replace('pkt[26] = primary.clipCount;', 'pkt[26] = secondary.clipCount;')) $hostSlice 'dual record byte 26'
Run-Case 'short_compare' ($after.Replace('i < Plugin.WeaponDescriptorSize; i++) if (a[i]', 'i < Plugin.WeaponDescriptorSize-1; i++) if (a[i]')) $hostSlice 'sample byte 57'
$count = $current.Split(':')[0]
"PASS T3-P3-W19-12: $count checks each baseline/current; identical 58-byte dual sample; 80,000 warm comparisons 0 B each run; 2 negative controls; C#5/CoreCLR, no game or sockets."
