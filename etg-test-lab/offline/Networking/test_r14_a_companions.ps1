#requires -Version 7.0
# Offline: actual wire, receive, relay queue, lease ticks, visual Apply/Clear and
# Baby Dragun promotion. Unity, source capture and the transport endpoint are stubs.
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
function VerifyPath([string]$path) {
    for ($p=$path; $p; $p=Split-Path -Parent $p) {
        $item=Get-Item -Force -LiteralPath $p
        if ($item.LinkType -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $item.FullName -ne $p -or (Resolve-Path -LiteralPath $p).ProviderPath -ne $p) { throw "Unexpected path $p" }
    }
}
$sourceFiles = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Force)
function ReadText($path) {
    VerifyPath $path
    [IO.File]::ReadAllText($path).Replace("`r`n","`n")
}
function ReadSource($leaf) {
    $found = $sourceFiles.Where({ $_.Name -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under src, found $($found.Count)" }
    ReadText $found[0].FullName
}
function Product($name) { ReadSource "EtgMultiplayer$name.cs" }
function Slice($s,$start,$end) {
    $i=$s.IndexOf($start,[StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $start" }
    $j=$s.IndexOf($end,$i,[StringComparison]::Ordinal)
    if ($j -le $i) { throw "Missing $end" }
    $s.Substring($i,$j-$i)
}
function Block($s,$start) { (Slice $s $start "`n        }")+"`n        }" }

# Share only literal C# helpers from R12A, not its PowerShell runner or results.
$r12=ReadText (Join-Path $PSScriptRoot 'test_r12_a_babydragun.ps1')
$fixture=(Slice $r12 'using System;' '        static void Cancellation()') +
         (Slice $r12 '        static EtgMultiplayerPlugin Convert(bool fail)' '        PlayerOrbital Equip(')
$fixture=$fixture.Replace('public int assignedSlot;', 'public int assignedSlot, floor=5, loadedFloor;').
    Replace('public static bool HasInstance=true;', 'public static bool HasInstance=true; public bool IsLoadingLevel;').
    Replace('class PlayerController {','public class PlayerController {').
    Replace('public List<PlayerOrbital> orbitals','internal List<PlayerOrbital> orbitals').
    Replace('public RoomHandler CurrentRoom','internal RoomHandler CurrentRoom').
    Replace('GetComponentInChildren<T>(bool active)','GetComponentInChildren<T>(bool active=true)').
    Replace('AdditionalPerpForwardPercentage,color;', 'AdditionalPerpForwardPercentage; public Color32 color;').
    Replace('class Object {','partial class Object {').
    Replace('class GameObject:Object {','partial class GameObject:Object {').
    Replace('struct Quaternion {','partial struct Quaternion {').
    Replace('struct Vector3 {','partial struct Vector3 {').
    Replace('class Transform:Component {','partial class Transform:Component {').
    Replace('class tk2dBaseSprite:Component {','partial class tk2dBaseSprite:Component {').
    Replace('class Sheet {','partial class Sheet {').
    Replace('if(p[4]==BabyDragunWire.Message)echo=p;', 'if(p[4]==BabyDragunWire.Message)echo=p; else if(p[4]==MsgPlayerJetpackState || p[4]==MsgPlayerBattleStandardState)DropAbsence(p);')
$fixture=$fixture.Replace('class tk2dSpriteAnimationClip {}','class tk2dSpriteAnimationClip { public enum WrapMode{Once,LoopSection} public WrapMode wrapMode; public int loopStart; public object[] frames; }')
$c=Product Companions
$w=Product World
$j=Product PlayerJetpack
$b=Product PlayerBattleStandard
$r=Product PlayerRageFace
$cardboard=Product PlayerCardboard
$speech=Product TalkingGun
$petting=Product CompanionPetting
# The shared engine literal can contain either the old fields or the migrated facades.
# In both layouts Baby Dragun and the envelope dispatcher use the actual product owners.
if ($fixture.Contains('binding=77,currentEnvelopeBinding;')) {
    $fixture=$fixture.Replace('binding=77,currentEnvelopeBinding;', 'binding=77; class FlippableCover {} readonly WorldReplayOriginContextCore worldReplayOrigin=new WorldReplayOriginContextCore(); uint currentEnvelopeBinding {get{return worldReplayOrigin.EnvelopeBinding;}}').
        Replace(',currentEnvelopeBinding=88};', '}; c.worldReplayOrigin.AdmitWorldEnvelope(88);')
}
if ($fixture.Contains('localSessionLeftNatively,spawningDummy,')) {
    $fixture=$fixture.Replace('localSessionLeftNatively,spawningDummy,','localSessionLeftNatively,')
    $fixture += 'readonly EnemyReplicaAdmissionRuntimeCore enemyReplicaAdmission=new EnemyReplicaAdmissionRuntimeCore(); bool spawningDummy {get{return enemyReplicaAdmission.IsSpawningDummy;}}'
}
$parts=@(
    (Block $petting 'private void HandleCompanionPetUplink(')
    (Block $petting 'private void RouteCompanionPet(')
    (Block $petting 'private void HandleCompanionPet(')
    (Block $petting 'private void SendCompanionPet(')
    (Block (Product Blanks) 'private sealed class WorldReplayOriginContextCore')
    (Block (Product ModReplicaPlayback) 'internal static bool IsReplicaLoopSectionStartValid(')
    (Block $w 'private bool AdmitWorldEnvelope(')
    (Block $w 'private void DeliverWorldInner(')
    ([regex]::Match((Product DoorLockWire),'const byte MsgDoorLockRequest = [^;]+;').Value.Insert(0,'class DoorLockWire { public ')+'}')
    ([regex]::Match((Product SharedKeysCore).Split('public static class SharedKeyWire')[-1],'const int Size = [^;]+;').Value.Insert(0,'class SharedKeyWire { public ')+'}')
    'void DriveClone820(CompanionProxy proxy){throw new Exception("Unexpected clone");}'
    (Slice $c 'private const byte MsgCompanionState' 'private const string CompanionVariantItem')
    (Slice $c 'private sealed class CompanionCursor' 'private sealed class OwnedHover')
    (Slice $c 'private long companionHoverRegistered' 'private void TickCompanions')
    (Block $c 'private void ReleaseLocalCompanions(')
    (Block $c 'private void SendCompanionChannel(')
    (Slice $c 'private const float CompanionStationaryIntervalSeconds' 'private void ApplyCompanionHoverRecord(')
    (Slice $c 'private void SetCompanionProxyVisible(' 'private void ClearCompanionProxies(')
    (Block $c 'private void TickCompanionProxies(')
    (Block $c 'private static string ReadAscii(')
    (Block $w 'private bool IsWorldSessionEnvelopeReady(')
    (Block $w 'private ushort CurrentWorldFloor(')
    (Block $w 'private byte[] WrapPoseForOrigin(')
    (Block $w 'private SendResult SendWrappedPoseForOrigin(')
    (Block $w 'private void RelayWrappedPoseForOrigin(')
    (Slice (Product BossFlagProgress) 'private const byte MsgBossFlagProgress =' 'private const byte NormalLichParadoxProgress')
    (Slice $w 'private readonly PoseBufferSlot bossProgressReceive' '// The scope is decided')
    (Block $w 'private void DispatchWorldEnvelope(')
    [IO.File]::ReadAllText("$PSScriptRoot/fixtures/WorldUnrelatedDelivery.cs.inc")
    (Block $w 'private bool TryGetClientWorldSender(')
    (Block (Product BigShotgun) 'private Peer PlayerShotPeer(')
    (Block (Product BigShotgun) 'private bool PlayerShotPeerOnFloor(')
    (Block (Product Blanks) 'private Peer FindPeerBySlot(')
    (Slice $cardboard 'private const float PlayerCardboardLeaseSeconds' 'private void InstallPlayerCardboardHooks(')
    ((Slice $cardboard 'private void TickPlayerCardboard(' 'for (int index = playerCardboardDisplayState.cardboardSources.Count')+'}')
    (Block $cardboard 'private bool AcceptPlayerCardboard(')
    (Block $cardboard 'private void RetirePlayerCardboardGhost(')
    (Block $cardboard 'private void ClearPlayerCardboardGhosts(')
    (Slice $speech 'private sealed class TalkingGunView' 'private void InstallTalkingGunHooks(')
    (Block $speech 'private void TickTalkingGun(')
    (Block $speech 'private bool ReceiveTalkingGun(')
    (Block $speech 'private void ClearTalkingGunSlot(')
    (Block $speech 'private void ClearTalkingGun(')
    (Slice $j 'private const byte MsgPlayerJetpackState' 'private void InstallPlayerJetpackHooks(')
    (Block $j 'private void SamplePlayerJetpack(')
    (Slice $j 'private void HandlePlayerJetpackUplink(' "`n    }")
    (Slice $b 'private const byte MsgPlayerBattleStandardState' 'private void InstallPlayerBattleStandardHooks(')
    (Block $b 'public static void PlayerBattleStandardLateUpdatePostfix(')
    (Slice $b 'private void HandlePlayerBattleStandardUplink(' "`n    }")
    (Slice $r 'private const byte MsgPlayerRageFaceState' 'private static readonly FieldInfo')
    (Slice $r 'internal sealed class RageFaceSource' 'private void InstallPlayerRageFaceHooks(')
    (Slice $r 'private void QueuePlayerRageFaceEvent(' 'private static PlayerRageFaceWire.Frame Capture')
    (Slice $r 'private void HandlePlayerRageFaceUplink(' "`n    }")
)
$units=foreach($name in 'Protocol','PacketInput','PacketSlice','ProjectileWire','PlayerCardboardWire','CompanionsWire','CompanionPetWire','BabyDragunWire','Playout','SampleHistory','BabyDragun','EnemyReplicaAdmissionRuntimeCore') {
    $raw=Product $name
    if ($name -eq 'Protocol') { $raw=(Slice $raw 'namespace EtgMultiplayer' 'public sealed class RemotePoseGate')+'}' }
    $raw.Substring($raw.IndexOf('namespace EtgMultiplayer'))
}
$units+=ReadSource 'PoseBufferSlot.cs'
$talkWire=ReadSource 'TalkingGunWire.cs'
$units+=$talkWire.Substring($talkWire.IndexOf('namespace EtgMultiplayer'))
foreach($type in 'Jetpack','BattleStandard','RageFace') {
    foreach($kind in 'Wire','Visual') {
        $raw=ReadSource "Player$type$kind.cs"
        $units+=$raw.Substring($raw.IndexOf('namespace EtgMultiplayer'))
    }
}

$stubs=@'
        const int MaxPeers=3;
        const float GameplayHeartbeatInterval=1f, ProjectileSnapshotInterval=.05f;
        static EtgMultiplayerPlugin Instance;
        class PlayerVitals {}
        Dictionary<int,GameObject> ghosts=new Dictionary<int,GameObject>();
        Dictionary<int,PlayerVitals> playerVitals=new Dictionary<int,PlayerVitals>();
        tk2dBaseSprite BodySpriteFor(int slot,GameObject go){return go.GetComponent<tk2dBaseSprite>();}
        bool LocalVitalsReady(){return true;}
        class Gun {} class TalkingGunSource {}
        void SampleTalkingGunHand(PlayerController player,int hand){}
        bool TryResolveRemoteGunEffectAnchor(int slot,bool secondary,ushort gun,ushort revision,out Transform anchor,out bool visible){
            anchor=ghosts[slot].transform;visible=true;return true;
        }
        class TalkingGunVisual {
            public bool shown;
            public void Apply(TalkingGunWire.Frame frame,Transform anchor,bool ready){shown=ready;}
            public void Clear(){shown=false;}
        }
        static class SpawnManager { public static void Despawn(GameObject visual){Object.Destroy(visual);} }
        void ApplyPlayerCardboard(CardboardView view){
            foreach(var box in view.Frame.Boxes)
                if(!view.Sprites.ContainsKey(box.Instance))view.Sprites[box.Instance]=new GameObject().Add(new tk2dSprite());
        }
        SendResult TrySendTo(byte[] p,PeerHandle target){return SendTo(p,target);}
        SendResult TrySendWorldPacketToPeer(byte[] p,PeerHandle target){throw new Exception("unexpected raw relay");}
        internal class PlayerRageFacePoolReference {public RageFaceSource Source;}
        void SamplePlayerRageFace(RageFaceSource source){throw new Exception("no local source");}
        static JetpackItem FindActiveJetpack(PlayerController p){return null;}
        static BattleStandardItem FindHeldBattleStandard(PlayerController p){return null;}
        PlayerJetpackWire.Frame CapturePlayerJetpack(PlayerController p,JetpackItem j){throw new Exception();}
        static PlayerBattleStandardWire.Frame CapturePlayerBattleStandard(PlayerController p,BattleStandardItem b){throw new Exception();}
        int jetDrops,flagDrops;
        void DropAbsence(byte[] p){
            bool jet=p[4]==MsgPlayerJetpackState;
            Check(p[7]==0 && (jet?PlayerJetpackWire.Valid(p,255):PlayerBattleStandardWire.Valid(p,255)),"valid absence");
            if(jet)jetDrops++;else flagDrops++;
        }
'@
$engine=@'
namespace UnityEngine {
    struct Color32 {
        public byte r,g,b,a;
        public Color32(byte r,byte g,byte b,byte a){this.r=r;this.g=g;this.b=b;this.a=a;}
    }
    partial struct Vector3 {
        public static Vector3 zero,one=new Vector3(1,1,1);
        public static Vector3 Scale(Vector3 a,Vector3 b){return new Vector3(a.x*b.x,a.y*b.y,a.z*b.z);}
    }
    partial struct Quaternion {public static Quaternion Euler(Vector3 e){return Euler(e.x,e.y,e.z);}}
    static class Mathf {public static float Sign(float f){return f<0?-1:1;}}
    partial class Transform {
        public Vector3 localPosition,localEulerAngles;
        public Quaternion localRotation;
        public Transform Find(string name){return Object.Instantiate(gameObject).transform;}
    }
    partial class GameObject {public T AddComponent<T>() where T:Component,new(){return Add(new T());}}
    partial class Object {
        public static GameObject Instantiate(GameObject template){
            var go=new GameObject();go.Add(new tk2dSprite());go.Add(new TileSpriteClipper());return go;
        }
    }
}
class HoveringGunController {} class KageBunshinController {} class JetpackItem:PickupObject {public GameObject prefabToAttachToPlayer;}
class BattleStandardItem:PickupObject {public GameObject OverheadVFXSprite;}
class RagePassiveItem:PickupObject {public GameObject OverheadVFX;}
class TileSpriteClipper:MonoBehaviour {public void DoClip(){}}
class tk2dSpriteDefinition {public class AttachPoint {public string name;public float angle;public Vector3 position;}}
partial class Sheet {public tk2dSpriteDefinition.AttachPoint[] GetAttachPoints(int id){return null;}}
partial class tk2dBaseSprite {
    public Vector3 scale;
    public int applied;
    public void ForceRotationRebuild(){applied++;}
    public void SetSprite(Sheet sheet,int id){Collection=sheet; SetSprite(id);}
}
'@

$tests=@'
        CompanionPetWire.Frame appliedPet;
        void ApplyCompanionPet(CompanionPetWire.Frame frame){appliedPet=frame;}
        static void PetRoutes(){
            var frame=new CompanionPetWire.Frame{Companion=9,Sequence=11};
            foreach(byte kind in new[]{CompanionPetWire.Request,CompanionPetWire.Started,CompanionPetWire.Stop,CompanionPetWire.Ended}) {
                bool reply=kind==CompanionPetWire.Started || kind==CompanionPetWire.Ended;
                frame.Kind=kind;frame.Owner=1;frame.OwnerBinding=88;frame.Petter=2;frame.PetterBinding=99;
                var host=new EtgMultiplayerPlugin();
                var owner=host.Connect(1,88);var petter=host.Connect(2,99);
                var sender=reply?owner:petter;var receiver=reply?petter:owner;
                byte[] packet=CompanionPetWire.Build(frame,255);
                Check(CompanionPetWire.Valid(packet,255),"valid pet message");
                host.worldReplayOrigin.AdmitWorldEnvelope(sender.originBinding);
                host.HandleCompanionPetUplink(packet,receiver);
                sender.assignedSlot++;host.HandleCompanionPetUplink(packet,sender);sender.assignedSlot--;
                sender.originBinding++;host.worldReplayOrigin.AdmitWorldEnvelope(sender.originBinding);
                host.HandleCompanionPetUplink(packet,sender);sender.originBinding--;
                host.HandleCompanionPetUplink(packet,sender);
                host.worldReplayOrigin.AdmitWorldEnvelope(sender.originBinding);
                receiver.originBinding++;host.HandleCompanionPetUplink(packet,sender);receiver.originBinding--;
                Check(host.sends[1]==0 && host.sends[2]==0 && host.appliedPet==null,"wrong peer, stale sender, envelope or recipient");
                host.HandleCompanionPetUplink(packet,sender);
                byte[] wrapped=host.last[receiver.assignedSlot];WireEnvelope envelope;string error;
                Check(host.sends[sender.assignedSlot]==0 && host.sends[receiver.assignedSlot]==1,"only intended recipient");
                if(!EnvelopeCodec.TryRead(wrapped,wrapped.Length,out envelope,out error))throw new Exception(error);
                Check(envelope.OriginBindingId==sender.originBinding && envelope.Floor==5,"retain actual sender on relay");
                byte[] inner=PacketInput.CopyOwned(wrapped,envelope.InnerOffset,envelope.InnerLength);
                var client=Client((byte)receiver.assignedSlot,receiver.originBinding);
                client.worldReplayOrigin.AdmitWorldEnvelope(sender.originBinding+1);client.HandleCompanionPet(inner);
                client.worldReplayOrigin.AdmitWorldEnvelope(sender.originBinding);
                client.binding++;client.HandleCompanionPet(inner);client.binding--;
                client.mySlot=0;client.HandleCompanionPet(inner);client.mySlot=(byte)receiver.assignedSlot;
                Check(client.appliedPet==null,"wrong local seat, binding or origin");
                client.HandleCompanionPet(inner);
                Check(client.appliedPet!=null && client.appliedPet.Kind==kind && client.appliedPet.Sequence==11,"matching downlink applied");
                if(reply){frame.Petter=0;frame.PetterBinding=77;}else{frame.Owner=0;frame.OwnerBinding=77;}
                packet=CompanionPetWire.Build(frame,255);
                host.binding++;host.HandleCompanionPetUplink(packet,sender);host.binding--;
                Check(host.appliedPet==null,"stale host recipient");
                host.HandleCompanionPetUplink(packet,sender);
                Check(host.appliedPet!=null && host.appliedPet.Kind==kind,"host recipient applies locally");
                frame.Kind=reply?CompanionPetWire.Stop:CompanionPetWire.Ended;
                host.SendCompanionPet(frame);
                Check(host.sends[sender.assignedSlot]==1 && host.sends[receiver.assignedSlot]==1,"changed kind reverses direction immediately");
            }
        }
        static byte[] Empty(uint seq,uint origin=88){
            return Header(false,seq,0,CompanionsWire.StateHeader,1,origin);
        }
        static void NoBaby(){
            var sender=Client(1,88);
            sender.companionLocalLive.Add(new LocalCompanion{key=7,kind=2,flags=8,
                definition=BitConverter.GetBytes(123),definitionLength=4});
            sender.SendCompanionChannel(.2f,true);
            sender.companionLocalLive.Clear();sender.companionRemovedKeys.Add(7);
            sender.SendCompanionChannel(0,true);
            Check(sender.pages==2 && sender.page2[6]==0 && sender.companionEndsSent==1 &&
                BitConverter.ToUInt32(sender.page2,8)+1==sender.companionSequence,"last removal: empty before Ends");
            var h=new EtgMultiplayerPlugin();var p=h.Connect(1,88);h.Connect(2,99);
            UnityEngine.Object.pending=null;UnityEngine.Object.candidate=Baby(20);
            h.RelayCompanionPacket(sender.page1,p.handle,false);
            var original=h.companionProxies[1][7].go;
            h.RelayCompanionPacket(sender.page2,p.handle,false); // Drop Ends, no tick before LateUpdate.
            h.PrepareRemoteBabyDragun();
            Check(!h.companionProxies.ContainsKey(1) && original.destroyed && !original.activeInHierarchy &&
                UnityEngine.Object.pending==null,"no promotion after empty");
            GameObject go;
            h=Pending(out go);
            h.HandleCompanionState(Empty(10,999));
            var wrong=Empty(10); wrong[12]=6; h.HandleCompanionState(wrong);
            Check(go.activeInHierarchy,"foreign namespace cannot cancel");
            h.HandleCompanionState(State(4,8,88,124));
            h.HandleCompanionState(State(2,9,88,124));
            byte[] other=State(1,7,99,124);other[5]=2;h.HandleCompanionState(other);
            h.HandleCompanionState(Empty(2));
            Check(!go.activeInHierarchy && go.destroyed && UnityEngine.Object.FindObjectOfType<BabyDragunController>()==null &&
                go.GetComponent<PlayerOrbital>().decouples==0,"pending hidden before simulated next Boss poll");
            Check(h.companionProxies[1].Count==1 && h.companionProxies[1].ContainsKey(8) &&
                h.companionProxies[2].ContainsKey(7),"remove <= empty only, protect other slot and newer key");
            h.HandleCompanionState(State(2,7));h.HandleCompanionState(State(1,10));h.HandleCompanionState(Empty(1));
            Check(h.companionProxies[1].Count==1,"empty remains a barrier");
            h.HandleCompanionState(State(6,7));h.HandleCompanionEnds(End(3,7));
            Check(h.companionProxies[1][7].go!=null,"newer state survives late end");
            h=Pending(out go);
            h.HandleCompanionState(State(5,7));h.HandleCompanionState(Empty(4));
            Check(go.activeInHierarchy && !go.destroyed && h.companionProxies[1][7].go==go,"newer pending native protected");
            h.HandleCompanionState(Empty(6));Check(!go.activeInHierarchy,"later empty retires native");
            var c=Client(2,99);
            c.HandleCompanionState(State(uint.MaxValue,4));c.HandleCompanionState(State(1,5));
            c.HandleCompanionState(Empty(0));c.HandleCompanionState(State(uint.MaxValue,4));
            Check(c.companionProxies[1].Count==1 && c.companionProxies[1].ContainsKey(5),"empty sequence wrap");
            h=Convert(false);h.HandleCompanionState(Empty(9));
            var native=h.babyDragunHost.controller.gameObject;
            Check(native.activeInHierarchy && !native.destroyed,"completed conversion belongs to Boss");
        }
        static EtgMultiplayerPlugin Receiver(bool client){
            var h=client?Client(2,99):new EtgMultiplayerPlugin();
            if(!client){
                var connection=h.Connect(1,88);connection.loadedFloor=5;connection.floor=0;
                h.remotePlayers[1]=new Peer{assignedSlot=1,originBinding=88};
                h.Connect(2,99);
            }
            h.worldReplayOrigin.AdmitWorldEnvelope(88);
            var ghost=new GameObject();ghost.Add(new tk2dSprite());
            h.ghosts[1]=ghost;h.playerVitals[1]=new PlayerVitals();
            h.jetpackState.jetpackTemplate=new GameObject();
            h.battleStandardState.battleStandardTemplate=new tk2dSprite();h.rageFaceTemplate=new tk2dSprite();
            return h;
        }
        static byte[] Jet(uint seq,bool present=true){
            var f=new PlayerJetpackWire.Frame{Slot=1,Sequence=seq};
            if(present){
                f.Instance=71; f.Flags=PlayerJetpackWire.Present;
                f.Root.Sprite=438;f.Exhaust.Sprite=36;f.Floor.Sprite=37;
                f.Root.Flags=f.Exhaust.Flags=f.Floor.Flags=PlayerJetpackWire.Visible;
            }
            var data=PlayerJetpackWire.Encode(f,255);
            Check(PlayerJetpackWire.Valid(data,255),"jet shape");return data;
        }
        static byte[] Flag(uint seq,bool present=true){
            var f=new PlayerBattleStandardWire.Frame{Slot=1,Sequence=seq};
            if(present){f.Instance=81;f.Flags=3;f.Sprite=34;}
            var data=PlayerBattleStandardWire.Encode(f,255);
            Check(PlayerBattleStandardWire.Valid(data,255),"flag shape");return data;
        }
        void TickGear(){TickPlayerJetpack();TickPlayerBattleStandard();}
        static void BoxAndSpeech(bool client){
            var receiver=Receiver(client);Time.unscaledTime=1;
            var frame=new PlayerCardboardWire.Frame{Slot=1,Sequence=3,Boxes=new[]{new PlayerCardboardWire.State{Instance=7}}};
            var text=TalkingGunWire.Encode(new TalkingGunWire.Frame{Slot=1,Flags=TalkingGunWire.Present,Instance=1,Sequence=3,Text="hello"},255);
            Check(receiver.AcceptPlayerCardboard(frame)&&receiver.ReceiveTalkingGun(text),"remote box and speech admitted");
            receiver.TickPlayerCardboard();receiver.TickTalkingGun();
            var view=receiver.playerCardboardDisplayState.cardboardViews[1];
            var speech=receiver.talkingGunTailState.talkingGunViews[1,0];
            Check(view.Sprites.Count==1&&speech!=null&&speech.Visual.shown,"same-floor box and speech applied");
            var box=view.Sprites[7];var owner=receiver.PlayerShotPeer(1);
            owner.floor=client?6:5;owner.loadedFloor=client?5:6;
            receiver.TickPlayerCardboard();receiver.TickTalkingGun();
            Check(view.Sprites.Count==0&&box.gameObject.destroyed&&!box.renderer.enabled&&!speech.Visual.shown&&
                receiver.talkingGunTailState.talkingGunViews[1,0]==null,"cross-floor box and speech removed");
            Check(!receiver.AcceptPlayerCardboard(frame),"retired box keeps sequence watermark");
        }
        bool Gear(bool on){
            return (jetpackState.jetpackViews[1].Visual.Root!=null && jetpackState.jetpackViews[1].Visual.Sprites[0].renderer.enabled)==on &&
                (battleStandardState.battleStandardViews[1].Visual.Sprite!=null && battleStandardState.battleStandardViews[1].Visual.Sprite.renderer.enabled)==on;
        }
        static void Equipment(bool client){
            var h=Receiver(client);
            Time.unscaledTime=1;
            Check(h.ReceivePlayerJetpack(Jet(20)) && h.ReceivePlayerBattleStandard(Flag(20)),"gear start");
            h.TickGear();Check(h.Gear(true),"both equipped");
            var root=h.jetpackState.jetpackViews[1].Visual.Root;var sprite=h.battleStandardState.battleStandardViews[1].Visual.Sprite;
            Time.unscaledTime=1.5f;
            Check(h.ReceivePlayerJetpack(Jet(21)) && h.ReceivePlayerBattleStandard(Flag(21)),"renew");
            var s=Instance=Client(1,88);
            s.jetpackState.jetpackLastInstance=71;s.jetpackState.jetpackSent=s.battleStandardState.battleStandardWasPresent=s.battleStandardState.battleStandardSent=true;
            s.jetpackState.jetpackSequence=s.battleStandardState.battleStandardSequence=21;
            s.SamplePlayerJetpack(null);
            PlayerBattleStandardLateUpdatePostfix(GameManager.Instance.PrimaryPlayer);
            Time.unscaledTime=2.125f;h.TickGear();
            Check(h.Gear(true) && !h.ReceivePlayerJetpack(Jet(21)) && !h.ReceivePlayerBattleStandard(Flag(20)),"stale cannot renew");
            h.worldReplayOrigin.AdmitWorldEnvelope(7);
            Check(!h.ReceivePlayerJetpack(Jet(22)) && !h.ReceivePlayerBattleStandard(Flag(22)),"binding cannot renew");
            h.worldReplayOrigin.AdmitWorldEnvelope(88);
            Time.unscaledTime=2.25f;h.TickGear();
            Check(h.Gear(false) && root.destroyed && !sprite.renderer.enabled && sprite.gameObject.destroyed,"750 ms deadline");
            for(int i=1;i<5;i++){
                Time.unscaledTime=1.5f+i; s.SamplePlayerJetpack(null);
                PlayerBattleStandardLateUpdatePostfix(GameManager.Instance.PrimaryPlayer);
            }
            Check(s.jetDrops==3 && s.flagDrops==3 && !s.jetpackState.jetpackSent && !s.battleStandardState.battleStandardSent,"drop all three absences each");
            h.TickGear();Check(h.Gear(false) && !h.ReceivePlayerJetpack(Jet(21)) && !h.ReceivePlayerBattleStandard(Flag(21)),"no stale replay");
            Check(h.ReceivePlayerJetpack(Jet(25)) && h.ReceivePlayerBattleStandard(Flag(25)),"resume after loss");
            h.TickGear();Check(h.Gear(true),"fresh visual");
            Check(h.ReceivePlayerJetpack(Jet(26,false)) && h.ReceivePlayerBattleStandard(Flag(26,false)) && h.Gear(false),"explicit absence immediate");
            Check(!h.ReceivePlayerJetpack(Jet(25)) && !h.ReceivePlayerBattleStandard(Flag(25)),"absence blocks replay");
            h.worldReplayOrigin.AdmitWorldEnvelope(91);
            h.PlayerShotPeer(1).originBinding=91;
            Check(h.ReceivePlayerJetpack(Jet(uint.MaxValue)) && h.ReceivePlayerBattleStandard(Flag(uint.MaxValue)) &&
                h.ReceivePlayerJetpack(Jet(0)) && h.ReceivePlayerBattleStandard(Flag(0)),"rebind and wrap");
            var ghost=h.ghosts[1];h.ghosts.Clear();Time.unscaledTime+=.75f;h.TickGear();
            h.ghosts[1]=ghost;h.TickGear();Check(h.Gear(false),"ghost cannot restart lease");
            Check(h.ReceivePlayerJetpack(Jet(1)) && h.ReceivePlayerBattleStandard(Flag(1)),"fresh gear after rebind");
            h.TickGear();Check(h.Gear(true),"gear follows rebound owner");
            var owner=h.PlayerShotPeer(1);
            owner.floor=client?6:5;owner.loadedFloor=client?5:6;
            h.TickGear();Check(h.jetpackState.jetpackViews[1]==null && h.battleStandardState.battleStandardViews[1]==null,"wrong floor drops both views");
        }
        static byte[] Face(uint id,uint seq,bool alive=true,bool life=true){
            var f=new PlayerRageFaceWire.Frame{Instance=id,Slot=1,Sequence=seq,Sprite=190,Clip=25,
                Flags=alive?(byte)3:(byte)0};
            var data=PlayerRageFaceWire.Encode(f,255,life);
            Check(PlayerRageFaceWire.Valid(data,255),"face shape");return data;
        }
        static ulong Key(uint id){return (1UL<<32)|id;}
        bool Showing(uint id){
            RageFaceView v;
            return rageFaceViews.TryGetValue(Key(id),out v) && v.Visual.Sprite!=null && v.Visual.Sprite.renderer.enabled;
        }
        static void Relay(EtgMultiplayerPlugin h,EtgMultiplayerPlugin c,byte[] p){
            int before=h.sends[2];
            h.HandlePlayerRageFaceUplink(p,h.PlayerShotPeer(1));
            h.TickPlayerRageFace();
            WireEnvelope e;string error;
            Check(h.sends[2]==before+1 && h.sends[1]==0 && h.rageFaceSends.Count==0,"one relay to observer");
            var packet=h.last[2];
            Check(EnvelopeCodec.TryRead(packet,packet.Length,out e,out error) && e.OriginBindingId==88 &&
                e.Floor==5 && e.InnerLength==p.Length,"relay retains origin");
            var inner=PacketInput.CopyOwned(packet,e.InnerOffset,e.InnerLength);
            Check(PlayerRageFaceWire.Valid(inner,255) && c.ReceivePlayerRageFace(inner),"observer accepts");
            c.TickPlayerRageFace();
        }
        static void Rage(){
            var h=Receiver(false);var c=Receiver(true);
            Time.unscaledTime=10;
            Relay(h,c,Face(1,10));var old=h.rageFaceViews[Key(1)].Visual.Sprite;
            Relay(h,c,Face(2,12));
            Check(h.Showing(1)&&h.Showing(2)&&c.Showing(1)&&c.Showing(2),"overlap before A end");
            Relay(h,c,Face(1,11,false));
            Check(!h.Showing(1)&&!c.Showing(1)&&h.Showing(2)&&c.Showing(2)&&!old.renderer.enabled,"B birth 12 before A end 11");
            h.HandlePlayerRageFaceUplink(Face(1,11,false),h.PlayerShotPeer(1));
            Check(h.rageFaceSends.Count==0 && !h.ReceivePlayerRageFace(Face(1,10)) &&
                !c.ReceivePlayerRageFace(Face(1,10,true,false)),"duplicate end and late birth/state");
            Time.unscaledTime=10.5f;
            Relay(h,c,Face(3,14,true,false));
            bool relay;
            Check(!h.ReceivePlayerRageFace(Face(3,13),out relay) && relay &&
                !h.ReceivePlayerRageFace(Face(3,13),out relay) && !relay,"overtaken reliable birth relays exactly once");
            Check(!c.ReceivePlayerRageFace(Face(2,12)),"duplicate cannot extend lease");
            Time.unscaledTime=10.75f;h.TickPlayerRageFace();c.TickPlayerRageFace();
            Check(!h.Showing(2) && !c.Showing(2) && h.Showing(3) && c.Showing(3),"lost terminal: expire B only");
            Check(!h.ReceivePlayerRageFace(Face(2,12)) && !c.ReceivePlayerRageFace(Face(2,12,true,false)),"expired watermarks");
            Relay(h,c,Face(2,15,false));
            Time.unscaledTime=11.25f;h.TickPlayerRageFace();
            Check(!h.Showing(3) && !h.ReceivePlayerRageFace(Face(3,14,true,false)) &&
                h.ReceivePlayerRageFace(Face(3,16,true,false)),"lease restores only on newer pose");
            Check(h.ReceivePlayerRageFace(Face(4,18,false)) && !h.ReceivePlayerRageFace(Face(4,17)) &&
                !h.rageFaceViews.ContainsKey(Key(4)),"end before any birth");
            h.worldReplayOrigin.AdmitWorldEnvelope(99);
            Check(!h.ReceivePlayerRageFace(Face(3,19,false)),"reject foreign binding");
            h.worldReplayOrigin.AdmitWorldEnvelope(92);
            h.PlayerShotPeer(1).originBinding=92;
            Check(h.ReceivePlayerRageFace(Face(1,uint.MaxValue)) && h.rageFaceViews.Count==1 &&
                h.ReceivePlayerRageFace(Face(1,0,false)) && !h.ReceivePlayerRageFace(Face(1,uint.MaxValue)) &&
                !h.ReceivePlayerRageFace(Face(1,0,false)),"binding reset, sequence wraps through zero");
            h.ClearPlayerRageFaceSlot(1);
            Check(h.ReceivePlayerRageFace(Face(1,1)),"new slot");
            for(uint n=3;n<200;n++)Check(h.ReceivePlayerRageFace(Face(n,n,false)),"terminal churn");
            Check(h.rageFaceCursors[1].Latest.Count==RageFaceHistoryLimit && h.rageFaceViews.Count==1 &&
                !h.ReceivePlayerRageFace(Face(3,2)),"bounded marks and no evicted replay");
            Check(h.ReceivePlayerRageFace(Face(1,2,false),out relay) && relay && h.rageFaceViews.Count==0,
                "old live terminal survives history compaction");
            h.ClearPlayerRageFace();
            Check(h.rageFaceCursors[1]==null && h.ReceivePlayerRageFace(Face(1,0)),"session releases marks");
            for(uint n=2;n<=RageFaceHistoryLimit;n++)Check(h.ReceivePlayerRageFace(Face(n,n)),"saturate live faces");
            Check(!h.ReceivePlayerRageFace(Face(100,100)) && h.rageFaceViews.Count==RageFaceHistoryLimit,
                "do not displace live faces or grow unbounded");
            Time.unscaledTime+=.75f;h.TickPlayerRageFace();
            Check(h.rageFaceViews.Count==0 && h.ReceivePlayerRageFace(Face(100,101)),"capacity released at deadline");
        }
        enum WarmSection { CompanionDecode, CompanionTick, WriteGearAndFace, GearReceive, RageReceive, GearDuplicates, GearTick, RageTick }
        enum ReceiveFailure { None, Jetpack, Standard, Face, Stop, DuplicateStop, DuplicateJetpack, DuplicateStandard }
        sealed class WarmBytes {
            readonly long[] totals=new long[(int)WarmSection.RageTick+1];
            public long previous;
            int firstIteration;
            WarmSection firstSection;
            long firstBytes;
            public void Mark(int iteration,WarmSection section){
#if MEASURE
                long end=GC.GetAllocatedBytesForCurrentThread();
                long delta=end-previous;
                previous=end;
                totals[(int)section]+=delta;
                if(delta!=0 && firstIteration==0){firstIteration=iteration;firstSection=section;firstBytes=delta;}
#endif
            }
            public void Print(long bytes){
                foreach(WarmSection section in Enum.GetValues(typeof(WarmSection))){
                    Console.Write(" {0}={1}",section,totals[(int)section]);
                    bytes-=totals[(int)section];
                }
                Console.WriteLine(" remainingBytes={0}",bytes);
                if(firstIteration!=0)Console.WriteLine("R14A firstAllocationIteration={0} section={1} bytes={2}",firstIteration,firstSection,firstBytes);
            }
        }
        static void Warm(){
            var c=Receiver(true);
            byte[] state=State(2,7), empty=Empty(1), jet=Jet(2), flag=Flag(2),
                face=Face(1,2,true,false), stop=Face(100,3,false);
            uint seq=0;
            Time.unscaledTime=0;
            for(int pass=0;pass<2;pass++){
                int count=pass==0?512:8192;
                int applied=pass==0?0:c.rageFaceViews[Key(1)].Visual.Sprite.applied;
                var observed=new WarmBytes();
                ReceiveFailure failure=ReceiveFailure.None;
                int iteration=0;
#if MEASURE
                long begin=observed.previous=GC.GetAllocatedBytesForCurrentThread();
#endif
                for(int i=0;i<count;i++){
                    iteration=i+1;
                    seq+=2;Time.unscaledTime+=.0625f;
                    ProjectileWire.WriteUInt32(state,8,seq);
                    ProjectileWire.WriteUInt32(empty,8,seq-1);
                    c.HandleCompanionState(state);c.HandleCompanionState(empty);
                    observed.Mark(iteration,WarmSection.CompanionDecode);
                    c.TickCompanionProxies(0);
                    observed.Mark(iteration,WarmSection.CompanionTick);
                    ProjectileWire.WriteUInt32(jet,8,seq);ProjectileWire.WriteUInt32(flag,8,seq);
                    ProjectileWire.WriteUInt32(face,8,seq);ProjectileWire.WriteUInt32(stop,8,seq+1);
                    ProjectileWire.WriteUInt32(stop,16,seq+100);
                    observed.Mark(iteration,WarmSection.WriteGearAndFace);
                    if(!c.ReceivePlayerJetpack(jet))failure=ReceiveFailure.Jetpack;
                    else if(!c.ReceivePlayerBattleStandard(flag))failure=ReceiveFailure.Standard;
                    observed.Mark(iteration,WarmSection.GearReceive);
                    if(failure!=ReceiveFailure.None)break;
                    if(!c.ReceivePlayerRageFace(face))failure=ReceiveFailure.Face;
                    else if(!c.ReceivePlayerRageFace(stop))failure=ReceiveFailure.Stop;
                    else if(c.ReceivePlayerRageFace(stop))failure=ReceiveFailure.DuplicateStop;
                    observed.Mark(iteration,WarmSection.RageReceive);
                    if(failure!=ReceiveFailure.None)break;
                    if(c.ReceivePlayerJetpack(jet))failure=ReceiveFailure.DuplicateJetpack;
                    else if(c.ReceivePlayerBattleStandard(flag))failure=ReceiveFailure.DuplicateStandard;
                    observed.Mark(iteration,WarmSection.GearDuplicates);
                    if(failure!=ReceiveFailure.None)break;
                    c.TickGear();
                    observed.Mark(iteration,WarmSection.GearTick);
                    c.TickPlayerRageFace();
                    observed.Mark(iteration,WarmSection.RageTick);
                }
#if MEASURE
                long bytes=GC.GetAllocatedBytesForCurrentThread()-begin;
                if(pass==1 || failure!=ReceiveFailure.None){
                    Console.Write("R14A CoreCLR warm iterations={0} allocatedBytes={1} pass={2}",iteration,bytes,pass);
                    observed.Print(bytes);
                }
#endif
                if(failure!=ReceiveFailure.None)throw new Exception("warm receive "+failure+" pass="+pass+" iteration="+iteration+" seq="+seq);
                int rageApplied=c.rageFaceViews[Key(1)].Visual.Sprite.applied;
                int jetApplied=c.jetpackState.jetpackViews[1].Visual.Sprites[0].applied;
                int flagApplied=c.battleStandardState.battleStandardViews[1].Visual.Sprite.applied;
                uint last=c.companionProxies[1][7].lastStateSequence;
                Console.WriteLine("R14A pass={0} seq={1} last={2} received={3} rejected={4} expectedApplied={5} rageApplied={6} jetApplied={7} flagApplied={8}",
                    pass,seq,last,c.companionStateReceived,c.companionStateRejected,applied+count,rageApplied,jetApplied,flagApplied);
#if MEASURE
                if(pass==1)Check(bytes==0,"warm allocations");
#endif
                Check(c.Gear(true),"warm gear visible");
                Check(c.Showing(1),"warm face visible");
                Check(last==seq,"warm companion sequence");
                Check(c.companionStateReceived==seq && c.companionStateRejected==0,"warm companion receive");
                Check(c.rageFaceCursors[1].Latest.Count==RageFaceHistoryLimit,"warm rage history");
                Check(rageApplied==applied+count,"warm rage applications");
                Check(jetApplied==applied+count,"warm jetpack applications");
                Check(flagApplied==applied+count,"warm standard applications");
            }
        }
        public static void RunR14A(){
            Check(WireProtocol.Revision==255,"wire");
            var enemy=new GameObject();
            var ai=enemy.Add(new AIActor());enemy.Add(new DraGunController{aiActor=ai});
            GameManager.Instance.Dungeon.room.enemies.Add(ai);
            prefab=Baby(20);
            PickupObjectDatabase.item=new PlayerOrbitalItem{OrbitalPrefab=prefab.GetComponent<PlayerOrbital>()};
            BoxAndSpeech(false);BoxAndSpeech(true);
            PetRoutes();NoBaby();Equipment(false);Equipment(true);Rage();Warm();
            Console.WriteLine("PASS R14A checks={0} failures=0 wire={1} compat={2} offline=true",checks,WireProtocol.Revision,WireProtocol.CompatibilityRevision);
        }
        public static int Main(){
            try{RunR14A();return 0;}
            catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
'@
$code=@("using Object=UnityEngine.Object;using System.Text;", $fixture, $stubs, ($parts -join "`n"), $tests,
    '    }','}', $engine, ($units -join "`n")) -join "`n"
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0','/optimize+','/define:MEASURE'
[EtgMultiplayer.EtgMultiplayerPlugin]::RunR14A()
