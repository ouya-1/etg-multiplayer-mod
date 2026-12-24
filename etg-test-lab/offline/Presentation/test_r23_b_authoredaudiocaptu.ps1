#requires -Version 7.0
# Offline C# 5. Real capture, journal, emitter leases, transport and wire.
# Harmony installation, Unity, Wwise, network delivery and final playback are stand-ins.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$src = Join-Path $root 'src'
function Check-Path([string]$path) {
    while ($path) {
        $item = Get-Item -LiteralPath $path -Force
        if ($item.LinkType -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Linked path: $path" }
        $path = [IO.Path]::GetDirectoryName($path)
    }
}
function Section([string]$text, [string]$first, [string]$after) {
    $i = $text.IndexOf($first, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $first" }
    $j = $text.IndexOf($after, $i, [StringComparison]::Ordinal)
    if ($j -le $i) { throw "Missing $after" }
    $text.Substring($i, $j - $i)
}
Check-Path $PSCommandPath
. (Join-Path $PSScriptRoot '../Gameplay/helpers/GameplayOfflineCompilation.ps1')
$byLeaf = Get-H2UnitIndex $src
$inputs = foreach ($name in 'Journal','EmitterLease','Delivery','Transport') {
    $path = $byLeaf.get_Item("EtgMultiplayerAuthoredAudio$name.cs")
    Check-Path $path
    $path
}
$world = $byLeaf.get_Item('EtgMultiplayerWorld.cs')
$protocol = $byLeaf.get_Item('EtgMultiplayerProtocol.cs')
$alloc = (Get-TestInputPlainItem ($byLeaf.get_Item('EtgMultiplayerAllocHooks.cs'))).FullName
$inputs += $byLeaf.get_Item('EtgMultiplayerEnemyReplicaRecoveryCore.cs')
$profile = New-TestInputIndex -SourceFiles @($alloc)
$sample = (Get-TestMember -Index $profile -Id 'T:EtgMultiplayer.EtgMultiplayerPlugin.AuthoredAudioHookSampleCore').Source
$sample += (Get-TestMember -Index $profile -Id 'F:EtgMultiplayer.EtgMultiplayerPlugin.authoredAudioHookSample').Source
$captureText = [IO.File]::ReadAllText((Get-TestInputPlainItem ($byLeaf.get_Item('EtgMultiplayerAuthoredAudioCapture.cs'))).FullName)
# The existing fixture owns the final playback endpoint, not the product capture/transport state.
$captureTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($captureText).GetRoot()
$captureOwner = @($captureTree.Members[0].Members | Where-Object {$_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'})
if ($captureOwner.Count -ne 1) { throw 'Expected actual authored audio capture owner' }
$firstCapture = @($captureOwner[0].Members | Where-Object {$_.Declaration.Variables.Identifier.ValueText -ccontains 'AuthoredAudioObservationCapacity'})
if ($firstCapture.Count -ne 1) { throw 'Expected exact start of capture-only members' }
$captureMembers = ($captureOwner[0].Members | Where-Object {$_.SpanStart -ge $firstCapture[0].SpanStart} | ForEach-Object ToFullString) -join [Environment]::NewLine
$transportText = [IO.File]::ReadAllText((Get-TestInputPlainItem ($byLeaf.get_Item('EtgMultiplayerAuthoredAudioPlayerImpactCapture.cs'))).FullName)
$transportMembers = Section $transportText 'private const int AuthoredAudioPeerLimit' 'private const float PlayerImpactDiagnosticSeconds'
# Real W1 relay staging, reservations and retirement used by the projected port.
$transportMembers += (Section $transportText 'private sealed class ProjectileAudioBorrow' 'private struct ProjectileAudioPost') +
    (Section $transportText 'private sealed class ProjectileHostLane' 'private void StageProjectileHost') +
    (Section $transportText 'private bool StageProjectileRelay' 'private int projectileHostCursor')
$transportIndex = New-TestInputIndex -SourceFiles @((Get-TestInputPlainItem ($byLeaf.get_Item('EtgMultiplayerTransport.cs'))).FullName)
$transportTypes = @('PeerHandle','SendResult' | ForEach-Object {(Get-TestMember -Index $transportIndex -Id "T:EtgMultiplayer.$_").Source}) -join [Environment]::NewLine
$footprintIndex = New-TestInputIndex -SourceFiles @((Get-TestInputPlainItem ($byLeaf.get_Item('EtgMultiplayerRoomFootprintWire.cs'))).FullName)
$transportTypes += [Environment]::NewLine + (Get-TestMember -Index $footprintIndex -Id 'T:EtgMultiplayer.RoomFootprint').Source
$playbackIndex = New-TestInputIndex -SourceFiles @((Get-TestInputPlainItem ($byLeaf.get_Item('EtgMultiplayerAuthoredAudioPlayback.cs'))).FullName)
$transportTypes += [Environment]::NewLine + (@('AuthoredAudioUplinkEmitter','AuthoredAudioUplinkLane' | ForEach-Object {
    (Get-TestMember -Index $playbackIndex -Id "T:EtgMultiplayer.$_").Source
}) -join [Environment]::NewLine)
Check-Path $world
Check-Path $protocol
$world = [IO.File]::ReadAllText($world)
$index = (Section $world 'private sealed class EnemyActorIdentity' '// A valid cell') +
         (Section $world 'private int replicaTargetFrame' 'private object replicaTargetDungeon') +
         (Section $world 'private void InvalidateReplicaTargetFrame' 'private void BuryEnemyId')
$constants = @(Get-Content -LiteralPath $protocol | Where-Object {
    $_ -cmatch '^\s*public const (byte|uint|int) (Revision|CompatibilityRevision|DatagramBudget|EnvelopeSize|MaxInnerPayload|Magic) = '
})
if ($constants.Count -ne 6) { throw 'Expected six WireProtocol fields' }
$constants += (Get-TestMember -Index (New-TestInputIndex -SourceFiles @($protocol)) -Id 'F:EtgMultiplayer.WireProtocol.MaxPeers').Source
$fixture = @'
using System;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using Audio = EtgMultiplayer.AuthoredAudioDeliveryWire;

namespace HarmonyLib {
    public static class AccessTools { public static MethodInfo Method(Type t,string name,Type[] args=null){return null;} }
    public class Harmony { public void Patch(MethodInfo m,HarmonyMethod prefix=null,HarmonyMethod transpiler=null){} }
    public class HarmonyMethod { public HarmonyMethod(Type t,string name){} }
    public enum ExceptionBlockType { EndExceptionBlock }
    public class Block { public ExceptionBlockType blockType; }
    public class CodeInstruction {
        public OpCode opcode; public object operand;
        public List<object> labels=new List<object>(); public List<Block> blocks=new List<Block>();
        public CodeInstruction(CodeInstruction i){} public CodeInstruction(OpCode op,object arg=null){}
    }
}
namespace UnityEngine {
    public class Object {}
    public class Component : Object {
        public GameObject gameObject;
        public Transform transform { get {return gameObject.transform;} }
        public T GetComponent<T>() where T:Component {return gameObject.GetComponent<T>();}
        public T GetComponentInParent<T>() where T:Component {return GetComponent<T>();}
    }
    public class MonoBehaviour : Component { public bool isActiveAndEnabled=true; }
    public struct Vector3 { public float x,y,z; }
    public class Transform : Component { public Transform parent; public Vector3 position; }
    public class GameObject : Object {
        public bool activeInHierarchy=true;
        public Transform transform;
        readonly Dictionary<Type,Component> components=new Dictionary<Type,Component>();
        public GameObject(){transform=AddComponent<Transform>();}
        public T AddComponent<T>() where T:Component,new(){
            T value=new T(); value.gameObject=this; components.Add(typeof(T),value); return value;
        }
        public T GetComponent<T>() where T:Component {
            Component value; components.TryGetValue(typeof(T),out value); return (T)value;
        }
    }
    static class Time { public static float realtimeSinceStartup,unscaledTime; public static int frameCount; }
}
class AIActor : Component {
    public object CompanionOwner; public string EnemyGuid="enemy"; public Health healthHaver=new Health();
}
class Health { public bool HasHealthBar,IsDead; }
namespace EtgMultiplayer {
__TRANSPORT_TYPES__
    static class WireProtocol {
__CONSTANTS__
    }
    class tk2dSpriteAnimationClip {}
    class tk2dSpriteAnimator : Component { public AIActor aiActor; }
    class AudioAnimatorListener : tk2dSpriteAnimator {}
    class AIBulletBank : tk2dSpriteAnimator {}
    class GenericIntroDoer : tk2dSpriteAnimator {}
    class NativeEnemyQuarantine : Component {}
    class Projectile : Component {} // Unity object identity in the real relay ticket.
    class Gun : Component { public object CurrentOwner; public int PickupObjectId=15; }
    class PlayerController : Component { public Gun CurrentGun; }
    class GameManager : Component {
        public static GameManager Instance;
        public static bool HasInstance { get {return Instance!=null;} }
        public PlayerController PrimaryPlayer;
    }
    enum AKRESULT { AK_Success }
    static class AkSoundEngine {
        public static Action during;
        public static uint PostEvent(string name, GameObject emitter){if(during!=null) during(); return 37;}
        public static AKRESULT SetSwitch(string group,string state,GameObject emitter){return AKRESULT.AK_Success;}
        public static AKRESULT GetPlayingIDsFromGameObject(GameObject emitter,ref uint count,object ids){return AKRESULT.AK_Success;}
    }
    public partial class EtgMultiplayerPlugin {
        static EtgMultiplayerPlugin Instance;
        bool sessionStarted=true, IsClient, hosting;
        uint sessionEpoch=7, localOriginBinding=10;
        int hostFloorCounter=2,myFloor=2;
        byte mySlot;
        Guid wireSessionId=Guid.NewGuid();
        readonly EnemyReplicaRecoveryCore enemyReplicaRecovery=new EnemyReplicaRecoveryCore();
__SAMPLE__
        class EnemyState {
            public AIActor actor; public ushort wireId; public int floor=2;
            public string guid="enemy"; public object authoredAudioLease=new object();
        }
        class Roster : Dictionary<int,EnemyState> {
            public int scans;
            public new Enumerator GetEnumerator(){scans++;return base.GetEnumerator();}
        }
        readonly Roster enemyStates=new Roster();
        void ClearReplicaTargetRooms(){}
__INDEX__
        class EnemyChildSlotTable {public string[] paths;}
        EnemyChildSlotTable EnemyChildTableFor(string guid){return null;}
        static string EnemyChildPath(Transform root,Transform child){return null;}

        const int MaxPeers=WireProtocol.MaxPeers;
        const byte ProtocolRevision=WireProtocol.Revision;
        const int AuthoredAudioPlaybackEmitterLimit=128,AuthoredAudioPlaybackBudget=32,
            AuthoredAudioPlaybackHoldBudget=8,AuthoredAudioPlaybackRetryLimit=16,PeerTimeout=10;
        internal class Peer {
            public PeerHandle handle=new PeerHandle{id=2}; public byte assignedSlot=1; public uint originBinding;
            public bool hasPos; public RoomFootprint roomFootprint; public float lastRx,poseUpdatedAt; public int floor;
        }
        readonly PeerHandle manualPeer=new PeerHandle{id=1};
        readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        bool RemoteIdentityAdmitted(int slot,uint binding,Peer p){return false;}
        void ClearAuthoredAudioUplinkLane(AuthoredAudioUplinkLane lane){}
        void ClearAuthoredAudioPlayback(){}
        void DrainAuthoredAudioPlaybackCleanup(){}
        void TickAuthoredAudioPlayback(){}
        __CAPTURE__
        __TRANSPORT__
        readonly List<Audio.Frame> sent=new List<Audio.Frame>(), applied=new List<Audio.Frame>();
        SendResult TrySendWorldPacketToPeer(byte[] bytes,PeerHandle peer) {
            Audio.Frame frame;
            if(!Audio.TryRead(bytes,ProtocolRevision,true,out frame))throw new Exception("invalid send");
            sent.Add(frame); return SendResult.Sent;
        }
        bool ApplyAuthoredAudioUplinkHead(AuthoredAudioUplinkEndpoint e,Audio.Frame f,byte[] b,out bool consumed,out bool held){
            applied.Add(f);consumed=true;held=false;return true;
        }

        static int checks,failures;
        static long allocated;
        static void Check(bool ok,string label){checks++;if(!ok){failures++;Console.WriteLine("FAIL "+label);}}
        const int N=8192;
        readonly Gun gun=new GameObject().AddComponent<Gun>();
        readonly PlayerController player=new GameObject().AddComponent<PlayerController>();
        EtgMultiplayerPlugin(bool client){
            Instance=this; IsClient=client; hosting=!client; mySlot=(byte)(client?1:0);
            GameManager.Instance=new GameObject().AddComponent<GameManager>();
            GameManager.Instance.PrimaryPlayer=player; player.CurrentGun=gun; gun.CurrentOwner=player;
            authoredAudioCaptureReady=authoredAudioGunHooksReady=authoredAudioGunEventReady=true;
            authoredAudioDuckReady=authoredAudioGunSwitchReady=true;
            Time.unscaledTime=Time.realtimeSinceStartup=0;
        }
        void Tick(){Time.frameCount++;TickAuthoredAudioTransport();}
        void Ack(ulong stream,ulong seq){
            HandleAuthoredAudioUplinkAck(Audio.Encode(new Audio.Frame{Kind=Audio.Ack,Stream=stream,Sequence=seq},ProtocolRevision));
        }
        ulong Open(){
            Tick(); Check(sent.Count==1 && sent[0].Kind==Audio.Open && authoredAudioCaptureEpoch==0,"cold open");
            ulong stream=sent[0].Stream; Ack(stream,0); sent.Clear(); return stream;
        }
        void Post(){AuthoredAudioGunPostPrefix("Play_WPN_test",gun.gameObject,true);}
        void Switch(string state){AuthoredAudioGunSwitchPrefix(AuthoredAudioSwitchGroup,state,gun.gameObject);}
        bool Take(string name){
            ulong seq; AuthoredAudioObservation o;
            return authoredAudioJournal.TryPeek(out seq,out o) && o.eventName==name
                && AuthoredAudioObservationCurrent(o) && authoredAudioJournal.Acknowledge(seq);
        }
        void Change(string key){
            if(key=="binding")localOriginBinding++;
            if(key=="wire")wireSessionId=Guid.NewGuid();
            if(key=="epoch")sessionEpoch++;
            if(key=="floor")myFloor++;
            if(key=="slot")mySlot=2;
        }
        void Scope(string key){
            ulong old=Open(); Switch("fire"); Post(); Tick();
            Check(sent.Count==2 && sent[0].Kind==Audio.Switch && sent[1].Kind==Audio.Event,"warm "+key);
            ulong lease=sent[0].EmitterLease; sent.Clear();
            AuthoredAudioGunPostPrefix(AuthoredAudioDuckLower,GameManager.Instance.gameObject,true);
            var journal=authoredAudioJournal;
            Change(key); Time.realtimeSinceStartup=1; Tick();
            bool fresh=sent.Count==1 && sent[0].Kind==Audio.Open && sent[0].Stream>old;
            Check(fresh,"old unacked sender "+key);
            Check(journal!=authoredAudioJournal && journal.Count==0 && authoredAudioUplinkSender.Count==0
                && authoredAudioGunTenures.Count==0 && authoredAudioDuckLowerTenure==null,"old queued duck "+key);
            Check(authoredAudioGunOwnerIds.Count==0 && authoredAudioGunEmitterIds.Count==0,"old wire leases "+key);
            if(!fresh)return;
            ulong stream=sent[0].Stream;sent.Clear();
            Ack(old,0); Switch("fire");Switch("fire");Post();Tick();
            Check(sent.Count==0,"delayed ACK "+key);
            Ack(stream,0);Tick();
            Check(sent.Count==2 && sent[0].Kind==Audio.Switch && sent[0].Sequence==1 && sent[0].OwnerSlot==mySlot
                && sent[0].EmitterLease!=lease && sent[1].EmitterLease==sent[0].EmitterLease
                && sent[1].Kind==Audio.Event && sent[1].Sequence==2,"fresh switch/event "+key);
        }
        void EarlyRebind(){
            ulong stream=Open(); localOriginBinding++; Tick();
            Check(sent.Count==1 && sent[0].Kind==Audio.Open && sent[0].Stream>stream,"rebind idle Open");
            Switch("fire"); var before=authoredAudioJournal; var previous=authoredAudioGunTenures[gun];
            localOriginBinding++; Switch("fire");Switch("fire");
            Check(before!=authoredAudioJournal && before.Count==0 && authoredAudioGunTenures[gun]!=previous
                && authoredAudioJournal.Count==1 && Take("fire"),"new binding posts before tick");
        }
        void Pressure(){
            for(int i=0;i<AuthoredAudioJournal<AuthoredAudioObservation>.Capacity;i++) Post();
            Switch("full");
            Check(authoredAudioJournal.CapacityRefusals==1,"journal pressure");
            bool drained=true;
            for(int i=0;i<AuthoredAudioJournal<AuthoredAudioObservation>.Capacity;i++) drained &= Take("Play_WPN_test");
            Check(drained,"FIFO preserved");
            Switch("full");Switch("full");
            Check(authoredAudioJournal.Count==1 && Take("full"),"same switch retries after drain");
            Transform saved=gun.gameObject.transform;gun.gameObject.transform=null;
            Switch("position");gun.gameObject.transform=saved;Switch("position");Switch("position");
            Check(authoredAudioJournal.Count==1 && Take("position"),"missing position does not poison dedup");
        }
        void Retire(){
            ulong stream=Open();Post();Tick();ulong oldLease=sent[0].EmitterLease;
            Ack(stream,1);sent.Clear(); Post();gun.PickupObjectId++;Time.realtimeSinceStartup=1;Tick();Tick();
            Check(authoredAudioGunOwnerIds.Count==0 && authoredAudioGunEmitterIds.Count==0,"expired uplink leases");
            Check(sent.Count==1 && sent[0].Kind==Audio.End && sent[0].EmitterLease==oldLease
                && sent[0].OwnerId==15 && authoredAudioGunTenures.Count==0,"retire changed ID before next post");
            sent.Clear();Post();Tick();
            Check(sent.Count==1 && sent[0].OwnerId==16 && sent[0].EmitterLease!=oldLease,"new identity");
        }
        void Authority(bool sack){
            authoredAudioSackEnabled=sack;
            Peer peer=new Peer();peers.Add(peer.handle,peer);
            var f=new Audio.Frame{Stream=9,Kind=Audio.Open,SackOffered=sack};
            HandleAuthoredAudioUplink(Audio.Encode(f,ProtocolRevision),peer);
            f.SackOffered=false;f.OwnerSlot=1;f.OwnerId=15;f.OwnerLease=1;f.EmitterLease=2;f.Guid="s1:g15:t1";f.Site=5;
            f.Kind=Audio.Event;f.Name="Play_WPN_test";f.Sequence=f.CaptureSequence=2;
            byte[] second=Audio.Encode(f,ProtocolRevision);
            HandleAuthoredAudioUplink(second,peer);HandleAuthoredAudioUplink(second,peer);
            TickAuthoredAudioUplinkEndpoints();Check(applied.Count==0,"hold out of order");
            f.Kind=Audio.Switch;f.Name="fire";f.Sequence=f.CaptureSequence=1;
            HandleAuthoredAudioUplink(Audio.Encode(f,ProtocolRevision),peer);TickAuthoredAudioUplinkEndpoints();
            Check(applied.Count==(sack?2:1),"negotiated ordering");
            if(!sack){HandleAuthoredAudioUplink(second,peer);TickAuthoredAudioUplinkEndpoints();}
            Check(applied.Count==2 && applied[0].Kind==Audio.Switch && applied[1].Kind==Audio.Event,"ordered once");
            HandleAuthoredAudioUplink(second,peer);
            f.Sequence=f.CaptureSequence=3;f.OwnerSlot=2;f.Guid="s2:g15:t1";
            HandleAuthoredAudioUplink(Audio.Encode(f,ProtocolRevision),peer);
            f.Sequence=f.CaptureSequence=4;f.OwnerSlot=1;f.Guid="s1:g15:t1";
            HandleAuthoredAudioUplink(Audio.Encode(f,ProtocolRevision),peer);TickAuthoredAudioUplinkEndpoints();
            Check(applied.Count==3 && applied[2].Sequence==4,"late duplicate and wrong slot dropped");
        }
        void Enemies(){
            AIActor a=new GameObject().AddComponent<AIActor>(); var s=new EnemyState{actor=a};
            BindEnemyState(1,s);BindEnemyState(2,new EnemyState{actor=new AIActor()});
            var owner=CaptureAuthoredAudioEnemyOwner(a,3);
            var dup=new EnemyState{actor=a}; BindEnemyState(2,dup);
            Check(CaptureAuthoredAudioEnemyOwner(a,3).state==null
                && AuthoredAudioEnemyOwnerConflictedDuringPost(owner),"same size duplicate");
            object first=s.authoredAudioLease,second=dup.authoredAudioLease; RenewAuthoredAudioEnemyLease(a);
            Check(s.authoredAudioLease!=first && dup.authoredAudioLease!=second,"renew ambiguous leases");
            RemoveEnemyState(2);
            Check(CaptureAuthoredAudioEnemyOwner(a,3).state==s,"partial index fallback");
            BindEnemyState(1,s);
            AkSoundEngine.during=delegate {AkSoundEngine.during=null;PostAuthoredAudio("inner",a.gameObject,a,3);};
            Check(PostAuthoredAudio("outer",a.gameObject,a,3)==37 && Take("outer") && Take("inner"),"nested FIFO");
            AkSoundEngine.during=delegate {AkSoundEngine.during=null;hostFloorCounter++;};
            Check(PostAuthoredAudio("retired",a.gameObject,a,3)==37 && authoredAudioJournal.Count==0,"mid-post floor reset");
            hostFloorCounter=2; a.healthHaver.IsDead=true;owner=CaptureAuthoredAudioEnemyOwner(a,3);RemoveEnemyState(1);
            Check(AuthoredAudioEnemyOwnerCurrent(owner,a,3) && !AuthoredAudioEnemyOwnerConflictedDuringPost(owner),"death grace");
            BindEnemyState(3,new EnemyState{actor=a});
            Check(AuthoredAudioEnemyOwnerConflictedDuringPost(owner),"dead actor reassigned");
        }
        long GunLoop(int n,ref bool ok){
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<n;i++){
                Time.realtimeSinceStartup+=0.016f;
                string state=(i&1)==0?"a":"b";
                Switch(state);Switch(state);Post();AuthoredAudioValidateGunTenures();
                ok &= Take(state) && Take("Play_WPN_test") && authoredAudioJournal.Count==0;
            }
            return GC.GetAllocatedBytesForCurrentThread()-start;
        }
        void Warm(){
            AIActor actor=new GameObject().AddComponent<AIActor>(), miss=new AIActor();
            BindEnemyState(0,new EnemyState{actor=actor});
            for(int i=1;i<256;i++)BindEnemyState(i,new EnemyState{actor=new AIActor()});
            Gun dropped=new GameObject().AddComponent<Gun>();dropped.CurrentOwner=player;
            AuthoredAudioOrigin origin;var retired=AuthoredAudioTenureForGun(dropped,out origin);
            dropped.CurrentOwner=null;
            for(int pass=0;pass<2;pass++){
                int n=pass==0?512:N;bool ok=true;
                enemyStates.scans=0;
                long start=GC.GetAllocatedBytesForCurrentThread();
                for(int i=0;i<n;i++){
                    ok &= CaptureAuthoredAudioEnemyOwner(miss,3).state==null;
                    RenewAuthoredAudioEnemyLease(miss);
                    ok &= PostAuthoredAudio("enemy",actor.gameObject,actor,3)==37 && Take("enemy");
                }
                long enemy=GC.GetAllocatedBytesForCurrentThread()-start;
                long gunBytes=GunLoop(n,ref ok);
                // Reinsert a prebuilt expired tenure: measure retirement, not cold identity creation.
                start=GC.GetAllocatedBytesForCurrentThread();
                for(int i=0;i<n;i++){
                    authoredAudioGunTenures.Add(dropped,retired);authoredAudioDuckLowerTenure=retired;
                    AuthoredAudioValidateGunTenures();
                    ok &= authoredAudioGunTenures.Count==1 && authoredAudioDuckLowerTenure==null;
                }
                long retire=GC.GetAllocatedBytesForCurrentThread()-start;
                if(pass==0)continue;
                allocated=enemy+gunBytes+retire;
                Console.WriteLine("warm={0} roster=256 scans={1} enemyBytes={2} gunBytes={3} retireBytes={4}",
                    n,enemyStates.scans,enemy,gunBytes,retire);
                Check(ok,"warm hot-path semantics");
                Check(enemyStates.scans==0,"full index miss must not enumerate roster");
                Check(allocated==0,"warm bytes");
            }
        }
        void WarmClient(){
            bool ok=true;GunLoop(512,ref ok);
            long client=GunLoop(N,ref ok);
            allocated+=client;
            Console.WriteLine("warm={0} clientBytes={1}",N,client);
            Check(ok && client==0,"warm client binding, switch and gun");
        }
        static int Main(){
            try {
                Check(WireProtocol.Revision==255 && WireProtocol.CompatibilityRevision==413,"protocol");
                foreach(string key in new[]{"floor","epoch","wire","slot","binding"})new EtgMultiplayerPlugin(true).Scope(key);
                new EtgMultiplayerPlugin(true).EarlyRebind();
                new EtgMultiplayerPlugin(true).Pressure();
                new EtgMultiplayerPlugin(true).Retire();
                new EtgMultiplayerPlugin(false).Authority(false);
                new EtgMultiplayerPlugin(false).Authority(true);
                new EtgMultiplayerPlugin(false).Enemies();
                new EtgMultiplayerPlugin(false).Warm();
                new EtgMultiplayerPlugin(true).WarmClient();
            } catch(Exception ex){Console.WriteLine(ex);return 2;}
            Console.WriteLine("R23B checks={0} failures={1} allocatedBytes={2} wire={3} compat={4} nativeUnityExecution=false",
                checks,failures,allocated,WireProtocol.Revision,WireProtocol.CompatibilityRevision);
            return failures==0?0:1;
        }
    }
}
'@
$fixture = $fixture.Replace('__CONSTANTS__',($constants -join [Environment]::NewLine)).Replace('__INDEX__',$index).Replace('__SAMPLE__',$sample).
    Replace('__CAPTURE__',$captureMembers).Replace('__TRANSPORT__',$transportMembers).Replace('__TRANSPORT_TYPES__',$transportTypes)
Invoke-H2Fixture R23B $fixture $inputs
