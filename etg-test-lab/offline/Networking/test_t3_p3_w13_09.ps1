#requires -Version 7
# #2984: actual capture prefix/request, adapter, queue, codec and emitter lifecycle.
# Only game objects, transport outcomes and native audio calls below are doubles.
using namespace Microsoft.CodeAnalysis.CSharp
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
. (Join-Path $PSScriptRoot '../Gameplay/helpers/TrackFixtureHarness.ps1') -HarnessOnly
function Unit([string]$relative) {
    $path = Join-Path $root $relative
    $opt = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
    $tree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $opt, $path)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $tree.GetRoot().Members[0]
}
function Member($type, [string]$name) {
    $m = @($type.Members.Where({$_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name}))
    if ($m.Count -ne 1) { throw "Expected one $name in $($type.Identifier), found $($m.Count)" }
    $m[0]
}
$domainPath = 'src/World/EtgMultiplayerKickableKickAudio.cs'
$ns = Unit $domainPath
if ($ns.Name.ToString() -cne 'EtgMultiplayer' -or $ns.Members.Count -ne 1 -or
    $ns.Members[0].Identifier.ValueText -cne 'KickableKickAudio' -or
    $ns.Members[0].Modifiers.ToString() -cne 'internal static') { throw 'Expected standalone static kick audio domain' }
$owner = Member (Unit 'src/Presentation/EtgMultiplayerAuthoredAudioCapture.cs') EtgMultiplayerPlugin
$playback = Member (Unit 'src/Presentation/EtgMultiplayerAuthoredAudioPlayback.cs') AuthoredAudioPlaybackRuntime
$kickInterface = @($owner.BaseList.Types | Where-Object { $_.Type.ToString() -ceq 'EtgMultiplayer.KickableKickAudio.IHost' })
if ($kickInterface.Count -ne 1) { throw 'Missing kick-audio host interface' }
$kick = Member (Unit 'src/World/EtgMultiplayerKickable.cs') EtgMultiplayerPlugin
$session = Member (Unit 'src/Session/EtgMultiplayerSession.cs') EtgMultiplayerPlugin
$runtime = Member (Unit 'src/Runtime/EtgMultiplayerMod.cs') EtgMultiplayerPlugin
$binding = Member $kick KickableBinding
if ($binding.Modifiers.ToString() -cne 'private sealed') { throw 'Binding must remain private' }
$protocol = Member (Unit 'src/Networking/EtgMultiplayerProtocol.cs') WireProtocol
$transport = Unit 'src/Networking/EtgMultiplayerTransport.cs'
$role = Unit 'src/Runtime/EtgPluginContext.cs'
$diag = Member (Unit 'src/Diagnostics/EtgMultiplayerRoomVisibilityDiagnostics.cs') EtgMultiplayerPlugin
$bridge = foreach ($name in 'authoredPlayback','kickAudio','kickableAudioDelivery','kickableKickAudioSeen','kickableKickAudioEmitters',
    'CaptureKickableKickAudio','TickKickableKickAudio','HandleKickableKickAudio','CanPublish','Buffering','TryGetReplayEmitter',
    'CountBuildFailure','Buffer','CollectTargets','IsTargetGone','TrySend') { (Member $owner $name).ToString() }
$constants = foreach ($name in 'Magic','Revision','DatagramBudget','EnvelopeSize','MaxInnerPayload','CompatibilityRevision') {
    (Member $protocol $name).ToString()
}
# Compile the actual scope reset / slot release / destroy calls, without simulating the rest of these large lifecycle methods.
$reset = @($session.DescendantNodes().Where({$_.Kind().ToString() -ceq 'IfStatement' -and
    $_.Condition.ToString() -ceq 'reason != "slot-assignment"' -and $_.Statement.ToString().Contains('kickableKickAudioSeen.Clear();')}))
if ($reset.Count -ne 1) { throw 'Seen reset must still distinguish slot assignment' }
function Statement($method, [string]$text) {
    $s = @($method.Body.Statements.Where({$_.ToString() -ceq $text}))
    if ($s.Count -ne 1) { throw "Expected $text in $($method.Identifier)" }
    $s[0].ToString()
}
$drop = Statement (Member $session RemoveRemotePlayer) 'kickableKickAudioSeen.Remove(slot);'
$clear = Member $session ClearRemotePlayers
$clearBoth = @((Statement $clear 'kickableKickAudioSeen.Clear();'), (Statement $clear 'kickableAudioDelivery.RetireUndelivered();'))
$destroy = Statement (Member $runtime OnDestroy) 'OwnedAudioEmitter.DestroyPools(playerImpactEmitters, kickableKickAudioEmitters);'
$fixture = @'
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using UnityEngine;
namespace HarmonyLib { }
namespace UnityEngine {
    public class Object {
        public static readonly List<Object> Destroyed = new List<Object>();
        public static void Destroy(Object o) { Destroyed.Add(o); }
    }
    public struct Vector2 {
        public float x,y;
        public Vector2(float x,float y) { this.x=x;this.y=y; }
        public float sqrMagnitude { get { return x*x+y*y; } }
    }
    public struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z) { this.x=x;this.y=y;this.z=z; }
        public static implicit operator Vector3(Vector2 v) { return new Vector3(v.x,v.y,0); }
        public int GetAbsoluteRoom() { return 1; }
    }
    public class Transform { public Vector3 position; }
    public class MonoBehaviour : Object { public GameObject gameObject; }
    public class GameObject : Object {
        public string name; public bool activeInHierarchy=true; public Transform transform=new Transform();
        readonly Dictionary<Type,MonoBehaviour> components=new Dictionary<Type,MonoBehaviour>();
        public GameObject(string name) { this.name=name; }
        public T AddComponent<T>() where T:MonoBehaviour,new() { var t=new T{gameObject=this}; components.Add(typeof(T),t); return t; }
        public T GetComponent<T>() where T:MonoBehaviour { MonoBehaviour b; return components.TryGetValue(typeof(T),out b)?(T)b:null; }
    }
}
enum AKRESULT { AK_Success, Failed }
static class AkSoundEngine {
    internal static bool refuseRegister, refusePosition, throwPost;
    internal static Action registering;
    internal static int registrations;
    internal static readonly List<GameObject> posts=new List<GameObject>();
    internal static readonly List<Vector3> world=new List<Vector3>(), wwise=new List<Vector3>();
    internal static AKRESULT RegisterGameObj(GameObject o) { registrations++; if(registering!=null) registering(); return refuseRegister?AKRESULT.Failed:AKRESULT.AK_Success; }
    internal static AKRESULT SetObjectPosition(GameObject o,float x,float y,float z,float a,float b,float c,float d,float e,float f) {
        if(a!=0 || b!=0 || c!=1 || d!=0 || e!=1 || f!=0) throw new Exception("orientation");
        wwise.Add(new Vector3(x,y,z)); return refusePosition?AKRESULT.Failed:AKRESULT.AK_Success;
    }
    internal static uint PostEvent(string name,GameObject o) {
        if(name!="Play_OBJ_table_flip_01") throw new Exception("event name");
        if(throwPost) throw new Exception("fixture post"); posts.Add(o);world.Add(o.transform.position);return 0;
    }
    internal static bool IsInitialized() { return true; }
    internal static void StopAll(GameObject o) {} internal static void UnregisterGameObj(GameObject o) {}
    internal static void Reset() { registrations=0;refuseRegister=refusePosition=throwPost=false;posts.Clear();world.Clear();wwise.Clear();registering=null;UnityEngine.Object.Destroyed.Clear(); }
}
namespace EtgMultiplayer {
__SINK__
__HANDLE__
__RESULT__
    internal sealed class AuthoredAudioPlaybackRuntime { __PLAYBACK_KICK__ }
    internal static class WireProtocol { __CONSTANTS__ }
    public class MinorBreakable { public bool IsBroken; } public class Dungeon {} public class RoomHandler {}
    public class Body { public Vector2 Velocity; }
    public class Health { public bool IsDead; }
    public class PlayerController {
        public Body specRigidbody=new Body(); public Health healthHaver=new Health(); public Vector2 CenterPosition;
        public bool IsGhost, IsInputOverridden, IsFalling;
    }
    class GameManager { public static GameManager Instance=new GameManager(); public PlayerController PrimaryPlayer=new PlayerController(); }
    public class KickableObject {
        public GameObject gameObject=new GameObject("barrel"); public MinorBreakable minor=new MinorBreakable();
        public Transform transform { get { return gameObject.transform; } } public Body specRigidbody=new Body();public bool enabled=true,throwOnInteract;
        public PlayerController actualPlayer; public int nativeCalls;
        public T GetComponent<T>() where T:class { return minor as T; }
        public float GetDistanceToPoint(Vector2 p) { return 0; }
        public void Interact(PlayerController player) {
            if(!EtgMultiplayerPlugin.KickableInteractPrefix(this,player)) return;
            actualPlayer=player; nativeCalls++; if(throwOnInteract) throw new Exception("fixture native interact");
            specRigidbody.Velocity=new Vector2(1,0);
        }
    }
    public partial class EtgMultiplayerPlugin __BASE__ {
__BINDING__
__PREFIX__
__APPLY_REQUEST__
__ADAPTER__
__DIAG__
        const byte ProtocolRevision=WireProtocol.Revision, EnvironmentAckApplied=1, EnvironmentAckUnknown=3;
        const uint Magic=WireProtocol.Magic;
        const float PeerTimeout=8f;
        static EtgMultiplayerPlugin Instance;
        bool hosting=true,IsClient,sessionStarted=true,localDowned,TransportReady=true;
        uint sessionEpoch=7; int hostFloorCounter=3,requestedKickSlot,requests;
        Guid wireSessionId=new Guid(1,0,0,new byte[8]);
        class KickState { public KickableObject requestedKickable; public Vector2 requestedKickerPosition; }
        readonly KickState kickableState=new KickState();
        KickableBinding binding;
        bool EnvironmentSceneReady() { return true; } bool IsCoopDown(int slot) { return false; }
        bool TryCoopPosition(int slot,out Vector2 p) { p=new Vector2(2,3);return true; }
        bool IsFinite(float n) { return !float.IsNaN(n) && !float.IsInfinity(n); }
        static KickableBinding FindKickable(KickableObject o) { return Instance.binding!=null && Instance.binding.item==o?Instance.binding:null; }
        static KickableBinding FindKickable(int id) { return Instance.binding!=null && Instance.binding.id==id?Instance.binding:null; }
        void CaptureKickable(KickableBinding b,bool force) {} void EnvironmentLogThrottled(string k,string m) {}
        void SendKickableRequest(KickableBinding b) { requests++; }
        class Peer { public int assignedSlot; public float lastRx; public bool hasPos,ready=true; public Vector3 netPos; public SendResult result; }
        readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        class Reset { public bool worldStarted=true; public class Frame {public int phase;} public Frame frame=new Frame(); }
        Reset gunSoulReset;
        class Send { public int target; public byte[] packet; }
        readonly List<Send> sends=new List<Send>(); int buffered; bool bufferOK=true;
        readonly List<string> lines=new List<string>();
        void LogBoth(string message) { lines.Add(message); }
        bool BroadcastWorldPacket(byte[] data) { buffered++;return bufferOK; }
        bool PeerSendable(PeerHandle p) { return peers[p].ready; }
        SendResult TrySendWorldPacketToPeer(byte[] data, PeerHandle p) { sends.Add(new Send{target=p.id,packet=data});return peers[p].result; }
        readonly List<int> playerItemPoofSeen=new List<int>();
        readonly GameObject[] playerImpactEmitters=new[]{new GameObject("impact")};
        void ResetWatermarks(string reason) { __RESET__ }
        void DropWatermark(int slot) { __DROP__ }
        void ClearWatermarksAndQueue() { __CLEAR__ }
        void DestroyEmitters() { __DESTROY__ }
        static int checks;
        static void Check(bool ok,string name) { if(!ok) throw new Exception(name); checks++; }
        static EtgMultiplayerPlugin Side(bool client) {
            var p=new EtgMultiplayerPlugin{hosting=!client,IsClient=client}; var o=new KickableObject();
            p.binding=new KickableBinding{id=41,item=o,minor=o.minor}; return Instance=p;
        }
        Peer Add(int id,SendResult result) {
            var p=new Peer{assignedSlot=id,result=result};peers.Add(new PeerHandle{id=id},p);return p;
        }
        void Capture(int id,int slot) { binding.id=id;CaptureKickableKickAudio(binding,slot); }
        static KickableKickAudioWire.Record[] Read(byte[] data) {
            byte owner;KickableKickAudioWire.Record[] records;
            if(!KickableKickAudioWire.TryRead(data,ProtocolRevision,out owner,out records) || owner!=0) throw new Exception("bad downlink");
            return records;
        }
        static byte[] Frame(byte owner, params uint[] seq) {
            return KickableKickAudioWire.Build(owner,seq.Select(s=>new KickableKickAudioWire.Record{kickId=41,eventSeq=s,requesterSlot=2}).ToArray(),0,seq.Length,ProtocolRevision);
        }
        static void CaptureEntrances() {
            AkSoundEngine.Reset();var h=Side(false);h.Add(1,SendResult.Sent);
            var o=h.binding.item;var player=GameManager.Instance.PrimaryPlayer;
            o.Interact(player);o.specRigidbody.Velocity=new Vector2();
            var request=KickableWire.Build(Magic,ProtocolRevision,true,new KickableEvent{Id=41,Sequence=7,Slot=2});
            Check(h.ApplyKickableRequest(request,2)==EnvironmentAckApplied && o.nativeCalls==2 && o.actualPlayer==player,"both original host Interact paths");
            Check(h.kickableState.requestedKickable==null && h.requestedKickSlot==0,"request scope restored");
            h.TickKickableKickAudio();var p=h.sends.Single().packet;var records=Read(p);
            Check(records.Length==2 && records.All(r=>r.kickId==41) && records[0].requesterSlot==0 && records[1].requesterSlot==2
                && records[0].eventSeq==1 && records[1].eventSeq==2 && p.Length==40,"producer identity and sequence");
            h.HandleKickableKickAudio(p);h.HandleKickableKickAudio(null);
            Check(h.kickAudio.kickableKickAudioReceived==0 && h.kickAudio.kickableKickAudioRejected==0 && AkSoundEngine.posts.Count==0,"host never replays echo");
            o.specRigidbody.Velocity=new Vector2();o.throwOnInteract=true;
            Check(h.ApplyKickableRequest(request,2)==EnvironmentAckUnknown && h.kickableState.requestedKickable==null && h.requestedKickSlot==0,"throw restores request role");
            var c=Side(true);c.binding.item.Interact(player);c.Capture(1,2);
            Check(c.binding.item.nativeCalls==0 && c.requests==1 && c.kickAudio.kickableKickAudioCaptured==0,"client requests only");
            h=Side(false);h.CaptureKickableKickAudio(null,0);h.Capture(-1,0);h.Capture(1,4);h.Add(1,SendResult.Sent);
            h.Capture(3,-1);h.TickKickableKickAudio();var normalized=Read(h.sends.Single().packet).Single();
            Check(h.kickAudio.kickableKickAudioNoBinding==3 && normalized.requesterSlot==0 && normalized.eventSeq==2,"binding and invalid requester checks");
            h.kickAudio.kickableKickAudioNextSeq=uint.MaxValue;h.Capture(5,0);h.TickKickableKickAudio();
            Check(h.sends.Count==1 && h.kickAudio.kickableKickAudioNoBinding==4,"zero sequence remains rejected on wrap");
        }
        static void Delivery() {
            var h=Side(false);h.Add(1,SendResult.Sent);var slow=h.Add(2,SendResult.WouldBlock);
            for(int i=1;i<=33;i++)h.Capture(i,0);
            h.TickKickableKickAudio();var batch=h.sends.Single(x=>x.target==1).packet;
            Check(h.sends.Count==2 && h.kickAudio.kickableKickAudioQueueFull==1 && batch.Length==520 && batch[4]==0xDA && batch[7]==255,"32-record bound/wire");
            Check(Read(batch).Select(x=>(int)x.kickId).SequenceEqual(Enumerable.Range(2,32)),"oldest queued record evicted");
            h.Capture(34,0);h.gunSoulReset=new Reset();h.TickKickableKickAudio();
            Check(h.buffered==0 && h.sends.Count==2 && h.kickAudio.kickableKickAudioQueueFull==2,"pending barrier does not broadcast to accepted peer");
            h.gunSoulReset.frame.phase=3;slow.result=SendResult.BufferConsumed;h.TickKickableKickAudio();
            var retry=h.sends.Last();Check(h.sends.Count==3 && retry.target==2 &&
                Read(retry.packet).Select(x=>(int)x.eventSeq).SequenceEqual(Enumerable.Range(3,31)),"trimmed old batch retried only to unaccepted target");
            h.TickKickableKickAudio();
            Check(h.sends.Count==5 && h.sends.Skip(3).All(x=>Read(x.packet).Single().eventSeq==34) &&
                h.sends.Skip(3).Select(x=>x.target).OrderBy(i=>i).SequenceEqual(new[]{1,2}),"new batch cannot overtake retry");
            Check(h.kickAudio.kickableKickAudioSent==65 && h.kickAudio.kickableKickAudioSendAttempts==97 &&
                h.kickAudio.kickableKickAudioSendFailed==0 && !h.kickableAudioDelivery.HasWork(),"per-record target counts");
            h=Side(false);h.gunSoulReset=new Reset();h.bufferOK=false;h.Capture(1,0);h.TickKickableKickAudio();h.bufferOK=true;h.Capture(2,0);h.TickKickableKickAudio();
            Check(h.buffered==2 && h.kickAudio.kickableKickAudioBuffered==1 && h.kickAudio.kickableKickAudioSent==0 && !h.kickableAudioDelivery.HasWork(),"buffer not SDK acceptance");
            h=Side(false);var failed=h.Add(1,SendResult.Failed);h.Capture(1,0);h.TickKickableKickAudio();h.TransportReady=false;h.TickKickableKickAudio();
            Check(h.sends.Count==1 && h.kickAudio.kickableKickAudioSendFailed==1 && h.kickableAudioDelivery.HasWork(),"failed retained, unready not attempted");
            failed.lastRx=PeerTimeout;h.TickKickableKickAudio();
            Check(!h.kickableAudioDelivery.HasWork() && h.sends.Count==1,"expired target retired even with unready transport");
        }
        static void Scopes() {
            for(int mode=0;mode<9;mode++) {
                var h=Side(false);var blocked=h.Add(1,SendResult.NotConnected);h.Capture(1,0);h.TickKickableKickAudio();h.Capture(2,0);
                switch(mode) {
                    case 0:h.sessionEpoch++;break;
                    case 1:h.wireSessionId=new Guid(2,0,0,new byte[8]);break;
                    case 2:h.hostFloorCounter++;break;
                    case 3:h.IsClient=true;break;
                    case 4:h.hosting=false;break;
                    case 5:h.sessionStarted=false;break;
                    case 6:h.sessionEpoch=0;break;
                    case 7:h.wireSessionId=Guid.Empty;break;
                    case 8:h.ClearWatermarksAndQueue();break;
                }
                h.TickKickableKickAudio();
                Check(!h.kickableAudioDelivery.HasWork() && h.sends.Count==1,"pending and queued retired "+mode);
                h.IsClient=false;h.hosting=h.sessionStarted=true;h.sessionEpoch=11;h.wireSessionId=new Guid(3,0,0,new byte[8]);
                blocked.result=SendResult.Sent;h.Capture(3,0);h.TickKickableKickAudio();
                Check(h.sends.Count==2 && Read(h.sends.Last().packet).Single().eventSeq==3,"next capture preserves sequence "+mode);
            }
            var x=Side(false);var b=x.Add(1,SendResult.WouldBlock);x.Capture(1,0);x.TickKickableKickAudio();x.Capture(2,0);
            x.hostFloorCounter++;x.Capture(3,0);b.result=SendResult.Sent;x.TickKickableKickAudio();
            Check(x.sends.Count==2 && Read(x.sends.Last().packet).Single().kickId==3,"capture before tick discards old scope first");
            for(int i=0;i<8192;i++)x.TickKickableKickAudio();
            long start=GC.GetAllocatedBytesForCurrentThread();for(int i=0;i<32768;i++)x.TickKickableKickAudio();
            long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            Check(bytes==0,"idle tick allocated "+bytes);
        }
        static void Receiver() {
            AkSoundEngine.Reset();var c=Side(true);
            var host=c.remotePlayers[0]=new Peer{hasPos=true};c.remotePlayers[2]=new Peer{hasPos=true,netPos=new Vector3(101,102,103)};
            for(int i=0;i<5;i++) {
                host.netPos=new Vector3(i+1,i+2,i+3);c.HandleKickableKickAudio(Frame(0,(uint)i+1));
                var w=AkSoundEngine.world[i];var a=AkSoundEngine.wwise[i];var emitter=AkSoundEngine.posts[i];
                Check(w.x==i+1 && w.y==i+2 && w.z==i+3 && a.x==w.x && a.y==w.y && a.z==w.y,"uses host primary transform and Wwise x,y,y "+i);
                Check(emitter==c.kickableKickAudioEmitters[i%4] && emitter.name=="EtgmKickAudio_"+(i%4) && emitter.GetComponent<OwnedAudioEmitter>()!=null,"owned pool slot "+i);
            }
            Check(AkSoundEngine.registrations==4 && AkSoundEngine.posts[4]==AkSoundEngine.posts[0] && c.kickAudio.kickableKickAudioReplayed==5,"fifth record reuses first emitter");
            c.HandleKickableKickAudio(Frame(0,5,4));c.HandleKickableKickAudio(Frame(1,1));
            Check(c.kickAudio.kickableKickAudioDuplicate==2 && c.kickAudio.kickableKickAudioReceived==8 && AkSoundEngine.posts.Count==6,"per-owner high water");
            c.ResetWatermarks("slot-assignment");c.HandleKickableKickAudio(Frame(1,1));
            c.DropWatermark(1);c.HandleKickableKickAudio(Frame(1,1));c.HandleKickableKickAudio(Frame(0,5));
            Check(c.kickAudio.kickableKickAudioDuplicate==4 && AkSoundEngine.posts.Count==7,"slot assignment retains and slot removal isolates watermarks");
            c.ResetWatermarks("new-session");c.HandleKickableKickAudio(Frame(0,1));c.HandleKickableKickAudio(Frame(3,0xfffffffe,0xffffffff,1,0xfffffffd));
            Check(AkSoundEngine.posts.Count==11 && c.kickableKickAudioSeen[3]==1 && c.kickAudio.kickableKickAudioDuplicate==5,"namespace clear and sequence wrap");
            var malformed=Frame(0,2);malformed[7]--;c.HandleKickableKickAudio(malformed);c.HandleKickableKickAudio(null);
            Check(c.kickAudio.kickableKickAudioRejected==2 && c.kickableKickAudioSeen[0]==1,"malformed data has no watermark side effect");
            var other=Side(true);Check(other.kickableKickAudioSeen.Count==0 && other.kickableKickAudioEmitters.All(e=>e==null) &&
                !object.ReferenceEquals(other.kickableAudioDelivery,c.kickableAudioDelivery),"per-instance ownership");
            c.DestroyEmitters();Check(UnityEngine.Object.Destroyed.SequenceEqual(c.playerImpactEmitters.Concat(c.kickableKickAudioEmitters)),"actual shutdown pool identities and order");
        }
        static void ReceiverFailures() {
            AkSoundEngine.Reset();var c=Side(true);c.HandleKickableKickAudio(Frame(0,1));
            var h=c.remotePlayers[0]=new Peer();c.HandleKickableKickAudio(Frame(0,2));h.hasPos=true;
            c.HandleKickableKickAudio(Frame(0,2));Check(AkSoundEngine.registrations==0 && c.kickAudio.kickableKickAudioMissingEmitter==2,"missing host or position consumes seq, no rotation");
            AkSoundEngine.refuseRegister=true;c.HandleKickableKickAudio(Frame(0,3));
            Check(UnityEngine.Object.Destroyed.Count==1 && c.kickableKickAudioEmitters[0]==null && c.kickAudio.kickableKickAudioMissingEmitter==3,"registration refusal destroys unowned object");
            AkSoundEngine.refuseRegister=false;AkSoundEngine.registering=delegate{h.netPos=new Vector3(11,22,33);};
            c.HandleKickableKickAudio(Frame(0,3,4));AkSoundEngine.registering=null;
            Check(AkSoundEngine.posts.Single()==c.kickableKickAudioEmitters[1] && AkSoundEngine.world.Single().z==33,"failed record not replayed; position sampled after registration");
            AkSoundEngine.refusePosition=true;c.HandleKickableKickAudio(Frame(0,5));AkSoundEngine.refusePosition=false;
            AkSoundEngine.throwPost=true;c.HandleKickableKickAudio(Frame(0,6));AkSoundEngine.throwPost=false;c.HandleKickableKickAudio(Frame(0,5,6));
            Check(c.kickAudio.kickableKickAudioReplayFailed==2 && c.kickAudio.kickableKickAudioDuplicate==4 && AkSoundEngine.posts.Count==1,"position/post failures not replayed");
            c.ClearWatermarksAndQueue();Check(c.kickableKickAudioSeen.Count==0,"clear remote players resets current receiver table");
        }
        public static int Main() {
            Check(WireProtocol.Revision==255 && WireProtocol.CompatibilityRevision==415 && KickableKickAudioWire.HeaderSize==8 && KickableKickAudioWire.RecordSize==16,"wire/compat");
            CaptureEntrances();Delivery();Scopes();Receiver();ReceiverFailures();
            Console.WriteLine("W13-09 C#5 in-memory PASS: "+checks+" checks; idle ticks=32768 allocated=0 B; native audibility not tested");
            return 0;
        }
    }
}
'@
$fill = @{
    BASE=(": " + $kickInterface[0].ToString()); PLAYBACK_KICK=(Member $playback Kick).ToString(); ADAPTER=($bridge -join [Environment]::NewLine); BINDING=$binding.ToString()
    PREFIX=(Member $kick KickableInteractPrefix).ToString(); APPLY_REQUEST=(Member $kick ApplyKickableRequest).ToString()
    SINK=(Member $role IEtgDiagnosticsSink).ToString(); DIAG=(Member $diag LogBoth).ToString()
    HANDLE=(Member $transport PeerHandle).ToString(); RESULT=(Member $transport SendResult).ToString()
    CONSTANTS=($constants -join [Environment]::NewLine); RESET=$reset[0].ToString(); DROP=$drop
    CLEAR=($clearBoth -join [Environment]::NewLine); DESTROY=$destroy
}
foreach ($key in $fill.Keys) { $fixture = $fixture.Replace("__${key}__", $fill[$key]) }
$files = @($domainPath, 'src/World/EtgMultiplayerKickableAudioPendingDeliveryCore.cs', 'src/Networking/EtgMultiplayerKickableKickAudioWire.cs',
    'src/Networking/EtgMultiplayerKickableWire.cs', 'src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerOwnedAudioEmitter.cs') |
    ForEach-Object { Join-Path $root $_ }
Invoke-P2Fixture $fixture $files 'EtgMultiplayer.EtgMultiplayerPlugin'
# The existing wire assertions use a separate, deliberately fixed fixture revision; execute them unchanged.
$wireSource = 'namespace EtgMultiplayer { internal static class WireProtocol { ' + ($constants -join [Environment]::NewLine) + ' } }'
Invoke-P2Fixture $wireSource @((Join-Path $root 'src/Networking/EtgMultiplayerKickableKickAudioWire.cs'), (Join-Path $PSScriptRoot '../../contracts/KickableKickAudioWireTests.cs')) 'KickableKickAudioWireTests'
