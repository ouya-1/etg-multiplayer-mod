#requires -Version 7
# Offline C# 5: production envelope, E2 route, ghost lifecycle and targeting.
# Simulated Unity objects, Harmony registrations and synchronous transport endpoint.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../Gameplay/test_track_n3_state.ps1')
$repo = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
function Plain($path) {
    for ($p = Get-Item -Force -LiteralPath $path; $p; ) {
        if ($p.Attributes -band [IO.FileAttributes]::ReparsePoint -or $p.LinkType) { throw "Linked path $path" }
        if ($p.PSIsContainer) { $p = $p.Parent } else { $p = $p.Directory }
    }
}
Plain $PSCommandPath
Plain "$repo/src"
function Source($name) {
    $file = Resolve-N3Source "$repo/src" "EtgMultiplayer$name.cs"
    Plain $file
    [IO.File]::ReadAllText($file)
}
function Block($src, $sig) {
    $hits = [regex]::Matches($src,'(?ms)^        ' + [regex]::Escape($sig) + '.*?^        \}\r?$')
    if ($hits.Count -ne 1) { throw "Missing or ambiguous: $sig" }
    $hits[0].Value
}
function Slice($src, $first, $last) {
    $i = $src.IndexOf($first, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $first" }
    $j = $src.IndexOf($last,$i+$first.Length,[StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing $last" }
    $src.Substring($i,$j-$i)
}
$world = Source World
$ghost = Source GhostShots
$ghostHost = Source GhostDamage
# Project the real ghost flow, stopping at the existing Unity object creation seam.
$ghostCode = @('using System; using System.Collections.Generic; using System.Reflection; using HarmonyLib; using UnityEngine;',
    'namespace EtgMultiplayer { internal static class GhostShotReplication {',
    (Slice $ghost 'private const int GhostShotGunId' 'internal static void CreateGhostShotView('),
    'internal static void CreateGhostShotView(EtgMultiplayerPlugin host,GhostShot shot,bool physical) { host.CreateGhostShotView(shot,physical); }',
    $ghost.Substring($ghost.IndexOf('internal static void BroadcastGhostShotState('))) -join [Environment]::NewLine
$mod = (Source Mod) + [Environment]::NewLine + (Source ModEnemyLifecycle) + [Environment]::NewLine + (Source ModSendCoalesce)
$session = Source Session
. (Join-Path $repo 'tools/test_input_index.ps1')
$coalesceIndex = New-TestInputIndex -SourceFiles @(
    Resolve-N3Source "$repo/src" 'WorldEnvelopeReceiver.cs'
    foreach ($name in 'ModSendCoalesce','ChallengeRoomTransport','ModNetworkHeartbeat','Transport','Mod','Blanks') {
        Resolve-N3Source "$repo/src" "EtgMultiplayer$name.cs"
    }
)
$sendFlow = 'EtgMultiplayer.SendCoalesceFlow'
$flowMembers = @(
    foreach ($name in 'State','IPort') {
        (Get-TestMember -Index $coalesceIndex -Id "T:$sendFlow.$name").Source
    }
    foreach ($name in 'TryCoalesceWorldBroadcast','TryCoalesceWorldSend','IsLiveSeat','TrySendTo','BeginAttempt',
        'HasDestination','RejectSendTo','RecordAccepted','CompleteSendTo') {
        (Get-TestMember -Index $coalesceIndex -TypeName $sendFlow -Kind Method -Name $name).Source
    }
)
$coalesceCode = (@('using System; using System.Collections.Generic; using UnityEngine;',
    'using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;',
    'namespace EtgMultiplayer { internal static class SendCoalesceFlow {') +
    $flowMembers + '} }') -join [Environment]::NewLine
$targets = Source PlayerProjectileTargets
$targetStart = $targets.IndexOf('private readonly List<AIActor> playerProjectileTargets', [StringComparison]::Ordinal)
$targetEnd = $targets.LastIndexOf('    }', [StringComparison]::Ordinal)
if ($targetStart -lt 0 -or $targetEnd -le $targetStart) { throw 'Player projectile target projection bounds' }
$inputs = foreach ($name in 'Protocol','ReliableStream','Transport','TransportPolicy','StateCoalesce',
        'TeamEntryWire','PacketInput','PacketSlice','ProjectileWire','GhostShotWire','EnemyHitBatchAckWire','GunSoulResetWire',
        'EnemyReplicaRecoveryCore','SessionAdmissionTransitionsCore','BossRoomViewLeaseCore',
        'ProjectileDescriptor','ProjectileCatalogAssemblyCore','WorkScheduler') {
    $path = Resolve-N3Source "$repo/src" "EtgMultiplayer$name.cs"
    Plain $path
    $path
}
$replica = Source EnemyReplicaLifecycle
$replicaEnd = $replica.IndexOf('private const float EnemyFormSendInterval', [StringComparison]::Ordinal)
if ($replicaEnd -lt 0) { throw 'Enemy replica lifecycle projection bounds' }
$replicaCode = $replica.Substring(0,$replicaEnd) + '} }'
$slotSource = Resolve-N3Source "$repo/src" "PoseBufferSlot.cs"
Plain $slotSource
$inputs += $slotSource
if ([regex]::Matches($mod,'\bTickGhostShots\(dt\);').Count -ne 1 -or !$mod.Contains('PumpReceive();') -or
    $mod.IndexOf('PumpReceive();') -gt $mod.IndexOf('TickGhostShots(dt);')) { throw 'Unexpected receive/tick order' }
if (!(Block $session 'private void RemoveRemotePlayer(').Contains('ClearGhostShots(slot);')) { throw 'Missing seat cleanup' }
foreach ($method in 'TickEnemyGhosts','HandleEnemyRemove','ApplyPendingEnemyPoseAfterSpawn') {
    if ($mod -notmatch ('private (?:void|bool) '+$method+'\(')) { throw "Movement method missing $method" }
}
$members = @(
    Slice (Source Blanks) 'private readonly WorldReplayOriginContextCore' '// ---- diagnostics'
    'class ResetOwner { internal Reset gunSoulReset;'
    Slice (Source GunSoulResetOwnershipCore) 'internal void BufferWorldPacket(' 'private sealed class GunSoulResetPlan'
    '}'
    Slice $world 'private List<AIActor> RentReplicaTargetList(' '// Managed identity remains stable'
    Slice $world 'private sealed class EnemyActorIdentity' 'private void BuryEnemyId('
    Block $world 'private bool TryGetClientWorldSender('
    (Get-TestMember -Index $coalesceIndex -Id 'T:EtgMultiplayer.WorldEnvelopeStatus').Source
    (Get-TestMember -Index $coalesceIndex -Id 'T:EtgMultiplayer.WorldEnvelopeReceiver').Source
    Block $world 'private bool NegotiatedTrailSource('
    Block $world 'private bool TryPrepareAssociatedTrail('
    Block (Source Identity) 'internal static Guid ReadParticipantId('
    Block $world 'private static bool TryPrepareWorldEnvelope('
    Block $world 'private void HandleWorldEnvelope('
    Slice (Source BossFlagProgress) 'private const byte MsgBossFlagProgress =' 'private const byte NormalLichParadoxProgress'
    Slice $world 'private readonly PoseBufferSlot bossProgressReceive' '// The scope is decided'
    Block $world 'private void DispatchWorldEnvelope('
    [IO.File]::ReadAllText("$PSScriptRoot/fixtures/WorldUnrelatedDelivery.cs.inc")
    Block $world 'private bool AdmitWorldEnvelope('
    Block $world 'private void DeliverWorldInner('
    Block $world 'private byte[] BorrowEnvelopeInnerBuffer('
    Slice $world 'private static bool CanBorrowEnvelopeInner(' '|| innerType == MsgVitalsReport'
    '; }'
    Slice $world 'private void HandleClientWorldPacket(' 'if (TryUpBeforeRecovery('
    Slice $world 'if (connection.recoveryRequired && packet[4] != MsgEnemyRequest)' '// A matching route consumes'
    Slice $world 'if (packet[4] == ProjectileDescriptorCatalog.MsgTemplateCatalogRequest)' 'else if (packet[4] == MsgEnemyHit)'
    Slice $world 'if (packet[4] == GhostShotWire.MsgGhostShotIntent)' '// P5-12/P5-13'
    '}'
    Slice $world 'private readonly List<ProjectileDescriptorWire2> descriptorCatalog' 'private uint CatalogIdFor('
    Block $world 'private byte[] BuildCatalogChunk('
    Block $world 'private void HandleTemplateCatalogRequest('
    Block $world 'private bool IsWorldSessionEnvelopeReady('
    Block $world 'private byte[] WrapWithScope('
    Block $world 'private byte[] WrapWorldPacket('
    Block $world 'private ushort CurrentWorldFloor('
    Block $world 'private bool BroadcastWorldPacket('
    Block $world 'private void SendWorldPacket('
    Block $world 'private SendResult TrySendWorldPacketToPeer('
    Block $world 'private SendResult SendWrappedPoseForOrigin('
    foreach ($name in 'TryCoalesceWorldBroadcast','TryCoalesceWorldSend','SendTo') {
        (Get-TestMember -Index $coalesceIndex -TypeName 'EtgMultiplayer.EtgMultiplayerPlugin' -Kind Method -Name $name).Source
    }
    (Get-TestMember -Index $coalesceIndex -TypeName 'EtgMultiplayer.EtgMultiplayerPlugin' -Kind Field -Name MsgBlankAck).Source
    (Get-TestMember -Index $coalesceIndex -TypeName 'EtgMultiplayer.EtgMultiplayerPlugin' -Kind Field -Name MaxPeers).Source
    Slice $ghostHost 'internal sealed class GhostShotState' 'internal Color GhostShotColor'
    Slice $ghostHost 'internal bool GhostShotVitalsReady(' 'internal void BindGhostShotCollision('
    Slice $ghostHost 'private void TickGhostShots(' 'private void CreateGhostShotView('
    Slice $ghostHost 'private void BroadcastGhostShotState(' 'private bool IsGhostDamage('
    $targets.Substring($targetStart,$targetEnd-$targetStart)
)
$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using UnityEngine;
using HarmonyLib;
using EtgMultiplayer;
using GhostShot = EtgMultiplayer.GhostShotReplication.GhostShot;
using GhostShotEmitter = EtgMultiplayer.GhostShotReplication.GhostShotEmitter;
using GhostShotReceiveSequenceCore = EtgMultiplayer.GhostShotReplication.GhostShotReceiveSequenceCore;

namespace HarmonyLib {
    public sealed class HarmonyMethod {
        public string name;
        public HarmonyMethod(Type t,string n){name=n;}
    }
    public sealed class Harmony {
        public readonly Dictionary<string,HarmonyMethod[]> hooks = new Dictionary<string,HarmonyMethod[]>();
        public void Patch(MethodInfo m, HarmonyMethod prefix=null, HarmonyMethod postfix=null,
                HarmonyMethod transpiler=null, HarmonyMethod finalizer=null) {
            if (m!=null) hooks[m.Name]=new HarmonyMethod[]{prefix,finalizer};
        }
    }
    public static class AccessTools {
        public static MethodInfo EnumeratorMoveNext(MethodInfo m){return null;}
        public static MethodInfo Method(Type t,string n,Type[] args=null){
            return t.GetMethod(n,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance);
        }
        public static FieldInfo Field(Type t,string n){return null;}
        public static MethodInfo PropertyGetter(Type t,string n){return null;}
    }
    public class CodeInstruction {
        public List<int> labels=new List<int>(),blocks=new List<int>();
        public object operand;
        public OpCode opcode;
        public CodeInstruction(OpCode op,object obj=null){opcode=op;operand=obj;}
        public bool Calls(MethodInfo m){return false;}
    }
}
namespace UnityEngine {
    public class Object {
        public bool dead;
        public static bool operator ==(Object a,Object b){
            if(ReferenceEquals(a,null))return ReferenceEquals(b,null)||b.dead;
            return ReferenceEquals(b,null)?a.dead:ReferenceEquals(a,b);
        }
        public static bool operator !=(Object a,Object b){return !(a==b);}
        public override bool Equals(object x){return ReferenceEquals(this,x);}
        public override int GetHashCode(){return base.GetHashCode();}
        public static implicit operator bool(Object x){return x!=null;}
        public static void Destroy(Object o){if(o!=null)o.dead=true;}
    }
    public class Component:Object {
        public Transform transform;
        public GameObject gameObject;
    }
    public class MonoBehaviour:Component {}
    public class Transform:Component {
        public static long probes;
        public Transform parent;
        public Vector3 position;
        internal NetworkEnemyReplica marker;
        public T GetComponent<T>() where T:class {probes++;return marker as T;}
    }
    public class GameObject:Object { public bool activeInHierarchy=true;
        public Transform transform=new Transform();
        public bool active=true;
        public void SetActive(bool on){active=on;}
    }
    public class Material:Object {}
    public struct Vector3 {
        public float x,y,z;
        public Vector3(float a,float b,float c){x=a;y=b;z=c;}
        public static implicit operator Vector2(Vector3 v){return new Vector2(v.x,v.y);}
    }
    public struct Vector2 {
        public float x,y;
        public Vector2(float a,float b){x=a;y=b;}
        public static Vector2 zero { get{return new Vector2();} }
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
        public float magnitude {get{return (float)Math.Sqrt(sqrMagnitude);}}
        public float sqrMagnitude {get{return x*x+y*y;}}
        public float ToAngle(){return 25;}
        public RoomHandler GetAbsoluteRoom(){return GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(new IntVector2((int)x,(int)y));}
    }
    public static class Time {public static int frameCount;public static float timeScale=1,unscaledTime;}
    public static class Mathf {public static int FloorToInt(float f){return (int)Math.Floor(f);}}
    public static class Random {public static int Range(int min,int max){return min;}}
}
namespace Dungeonator {
    public class RoomHandler {
        readonly List<AIActor> aim=new List<AIActor>();
        public List<AIActor> GetAutoAimTargets(){return aim;}
        public void RegisterAutoAimTarget(AIActor actor){aim.Add(actor);}
        public void DeregisterAutoAimTarget(AIActor actor){aim.Remove(actor);}
        public enum ActiveEnemyType {All}
        public class Area {public IntVector2 basePosition;}
        public Area area=new Area();
        public List<AIActor> native=new List<AIActor>();
        public List<AIActor> GetActiveEnemies(ActiveEnemyType t){return native;}
        public void ApplyActionToNearbyEnemies(Vector2 p,float radius,Action<AIActor,float> action){action(native[0],0);}
        public AIActor GetRandomActiveEnemy(bool b){return native[0];}
    }
    public class DungeonData {
        public static long lookups;
        public RoomHandler a=new RoomHandler(),b=new RoomHandler();
        // Value equality must not make different dungeon instances share room buckets.
        public override bool Equals(object other){return other is DungeonData;}
        public override int GetHashCode(){return 0;}
        public bool CheckInBoundsAndValid(IntVector2 cell){return cell.x>=0 && cell.y>=0 && cell.x<30;}
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell){lookups++;return cell.x<10?a:cell.x<20?b:null;}
    }
    public class Dungeon {public DungeonData data=new DungeonData();}
}
public class Minimap {public bool TemporarilyPreventMinimap;public void ToggleMinimap(bool b){}}
public struct IntVector2 {public static IntVector2 Zero;public int x,y;public IntVector2(int a,int b){x=a;y=b;}}
public class GameManager {
    public static GameManager Instance=new GameManager();
    public static bool HasInstance=true;
    public PlayerController PrimaryPlayer=new PlayerController();
    public bool IsLoadingLevel,IsPaused,IsFoyer;
    public Dungeon Dungeon=new Dungeon();
}
public class TigerProjectile:Projectile {}
public class BoomerangProjectile:Projectile {}
public class HealthHaver { public bool IsBoss,IsDead; }
public class AIActor:Component {
    public HealthHaver healthHaver;
    public bool IsGone;
    public SpeculativeRigidbody specRigidbody;
    public object sprite,behaviorSpeculator;
    public bool IsHarmlessEnemy;
    public RoomHandler ParentRoom;
    public Vector2 CenterPosition;
}
public class BraveBehaviour:Component {}
public class BossStatueDeathController:Component {}
public class DraGunController:Component {public AIActor aiActor;}
public class MegalichIntroDoer:Component {public AIActor aiActor;}
public class tk2dSpriteAnimator {}
public class tk2dBaseSprite {public void UpdateZDepth(){}}
public class Gun {public object CurrentOwner; public void DealDamageToEnemiesInArc(){}}
public class Projectile {public object Owner;}
public class HomingModifier {public void ModifyVelocity(){}}
public class CerebralBoreProjectile {public void AcquireTarget(){}}
public class SpawnProjModifier {public void Update(){}}
public class ChainBulletsModifier {public void DoChain(){}}
public class InstantlyDamageAllProjectile {}
public class InstantDamageOneEnemyProjectile {public void Move(){} public void ProcessEnemy(){}}
public class TargetPlayerBehavior {}
public enum ColliderType {HitBox}
public class SpeculativeRigidbody { public bool CollideWithOthers; public object HitboxPixelCollider;
    public bool enabled=true;
    public Vector2 Velocity,UnitCenter;
    public Vector2 GetUnitCenter(ColliderType t){return UnitCenter;}
}
public class PlayerController {
    public RoomHandler CurrentRoom;
    public bool IsGhost=true,AcceptingNonMotionInput=true,SuppressThisClick;
    public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody();
    private Vector3 DetermineAimPointInWorld(){return new Vector3(1,2,0);}
}
public static class GungeonActions {public enum GungeonActionType {Shoot}}
public class BraveInput {
    public bool keyboard;
    public bool IsKeyboardAndMouse(){return keyboard;}
    public BraveInput ActiveActions,ShootAction;
    public bool IsPressed;
    public void ConsumeButtonUp(GungeonActions.GungeonActionType t){}
    public void ConsumeButtonDown(GungeonActions.GungeonActionType t){}
    public bool GetButtonDown(GungeonActions.GungeonActionType t){return false;}
    public bool GetButtonUp(GungeonActions.GungeonActionType t){return false;}
    public bool GetButton(GungeonActions.GungeonActionType t){return true;}
}
public static class BraveTime {public static float DeltaTime;}

namespace EtgMultiplayer {
static class DoorLockWire {public const byte MsgDoorLockRequest=0xA0;}
static class SharedKeyWire {public const int Size=104;}
internal class ReplicaRootPlayback {
    public bool restored;
    public void Restore(){restored=true;}
    public static bool TryGetDeltaTime(tk2dSpriteAnimator a,out float dt){dt=0;return false;}
}
public partial class EtgMultiplayerPlugin : SendCoalesceFlow.IPort {
    public static EtgMultiplayerPlugin Instance;
    const byte MsgSlotAssign=3;
    const byte ProtocolRevision=WireProtocol.Revision, MsgWorldEnvelope=WireProtocol.MsgWorldEnvelope;
    const float GhostShotLifetime=GhostShotWire.MaxAge,GhostShotInterval=.2f;
    const byte MsgEnemyRequest=0x14,MsgGoopBaselineApplied=0x86,MsgPlayerViewport=0x7B,MsgActiveItemUse=0x5B;
    const byte MsgPlayerState=1,MsgGoopChunk=0x80,MsgGoopOps=0x81,MsgGoopBaselineBegin=0x82,
        MsgGoopBaselineEnd=0x83,MsgEnemyDeath=0x1A,MsgEnemyRemove=0x11;
    enum FloorPacketTraceGate {Epoch,Wire,Floor,PoseRoute,Source,Dispatch}
    bool hostBossPitTilesBlocked;
    IntVector2 hostBossPitTilesRoom;
    void TickEnemyGhosts(float dt){}
    bool ApplyPendingEnemyPoseAfterSpawn(){return false;}
    void HandleEnemyRemove(byte[] p){}
    class EnemyState {public bool visible=true,hasSampleSeq,clientTerminal,deathObserved,inactive,gone,hittable;public ushort wireId;public AIActor actor;public int floor;}
    readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
    internal class Peer { public PeerHandle handle; public int assignedSlot=1; public uint originBinding=11,datagramsSentTo;
        public bool associatedMeshes; public Guid participantId,marker77Wire; public uint connectionGeneration,marker77Binding,marker77Generation; public PeerHandle marker77Handle;
        public float lastRx,lastTxAt; public bool recoveryRequired,transportRecoveryPending; }
    readonly Peer remote=new Peer();
    static readonly PeerHandle sender=new PeerHandle{id=7};
    readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
    class CoopLife { public bool downed=true;public Guid identity=Guid.NewGuid();public int deaths=1,anchorFloor=3; }
    readonly Dictionary<int,CoopLife> coopLives=new Dictionary<int,CoopLife>();
    readonly CoopLife localVitals=new CoopLife();
    readonly BraveInput input=new BraveInput();
    class Recovery { public bool allowed=true;public string StageName; public bool AllowGameplayRequest(){return allowed;} }
    readonly Recovery recoveryReadiness=new Recovery();
    bool hosting=true,sessionStarted=true,IsClient,settlementPending,settlementFinalized,gameOverRequested,localDowned,CheckpointLocalBlocked;
    bool hasPose=true;
    int hostFloorCounter=3,myFloor=3,mySlot;
    int physical,visual;
    Guid ParticipantForSlot(int slot){return coopLives[slot].identity;}
    bool TryCoopPosition(int slot,out Vector2 p){p=new Vector2(12,24);return hasPose;}
    bool CoopSlotConnected(int slot){return coopLives.ContainsKey(slot);}
    bool LocalVitalsReady(){return true;}
    bool BackgroundInputGuardActive(){return false;}
    bool TryGetBraveInput(PlayerController p,out BraveInput b){b=input;return true;}
    internal void CreateGhostShotView(GhostShot shot,bool host){
        shot.view=new GameObject();
        shot.view.transform.position=new Vector3(shot.frame.X,shot.frame.Y,0);
        shot.sprite=new tk2dBaseSprite();shot.material=new Material();
        if(host){shot.body=new SpeculativeRigidbody();physical++;}else visual++;
    }
    readonly byte[][] envelopeBorrowBuffers=new byte[WireProtocol.MaxInnerPayload+1][];
    readonly StateFrameCoalesceWire.CoalescedSubPacket[] coalescedUnpackScratch=new StateFrameCoalesceWire.CoalescedSubPacket[64];
    class FlippableCover {}
    uint currentEnvelopeBinding {get{return worldReplayOrigin.EnvelopeBinding;}set{worldReplayOrigin.AdmitWorldEnvelope(value);}}
    readonly EnemyReplicaRecoveryCore enemyReplicaRecovery=new EnemyReplicaRecoveryCore();
    const uint Magic=WireProtocol.Magic;
    readonly FrameWorkGovernor workGovernor=new FrameWorkGovernor();
    readonly System.Diagnostics.Stopwatch profileClock=System.Diagnostics.Stopwatch.StartNew();
    static double ProfileSeconds(long ticks){return (double)ticks/System.Diagnostics.Stopwatch.Frequency;}
    readonly BossRoomViewLeaseCore bossRoomViewLease=new BossRoomViewLeaseCore();
    readonly SessionAdmissionTransitionsCore sessionAdmission=new SessionAdmissionTransitionsCore();
    uint sessionEpoch=5;
    static readonly Guid session=Guid.NewGuid();
    Guid wireSessionId=session;
    uint LocalOriginBinding(){return IsClient?11u:99u;}
    void EnsureWireSession(){}
    long envelopeRejects {get{return sessionAdmission.EnvelopeRejects;}}
    long envelopeSessionRejects,envChunkEpochRejectsEver,envBeginEpochRejectsEver,envEndEpochRejectsEver,
        envDeathEpochRejectsEver,envRemoveEpochRejectsEver,envSessionGoopOpRejects,wireSessionRejects,envChunkWireRejectsEver,
        envBeginWireRejectsEver,envEndWireRejectsEver,envelopeFloorRejects,envFloorRejectsChunk,envChunkFloorRejectsEver,
        envBeginFloorRejectsEver,envEndFloorRejectsEver,envFloorGoopOpRejects,envSrcMismatch,envSrcMismatchChunk,envChunkToDispatch,
        worldPacketsDroppedNoSession;
    void ViewportGateRejected(string a,string b){}
    void TraceFloorTransitionPacket(byte op,FloorPacketTraceGate stage){}
    void ProfileInvalidPacket(byte type){}
    static class PacketValidationDispatcher {
    __OPCODE_GATE__
    internal static bool TryValidatePacketRange(byte[] data,int offset,int length,out bool valid){
        switch(data[offset+4]){
            __CATALOG_SHAPE__
            default: valid=GhostShotWire.ValidateShapeSlice(new PacketSlice(data,offset,length),ProtocolRevision);return true;
        }
    }
    }
    static bool IsCompletePacket(byte[] p){throw new NotSupportedException();}
    void DispatchStateCoalescedBatch(byte[] data,PeerHandle h,bool c,int n){throw new NotSupportedException();}
    void ApplyEnvelopedRemotePose(byte[] data,PeerHandle h,WireEnvelope e){throw new NotSupportedException();}
    void DispatchClientWorldPacket(byte[] p,PeerHandle h){
        if(p[4]==0xE3)HandleGhostShotState(p);
        else if(p[4]==0xE4)HandleGhostShotEnd(p);
        else throw new Exception("unexpected client opcode");
    }
    class Reset {
        public bool worldStarted=true;
        public Reset frame {get{return this;}}
        public int phase;
        public readonly List<byte[]> worldPackets=new List<byte[]>();
    }
    readonly ResetOwner gunSoulResetOwnership=new ResetOwner();
    Reset gunSoulReset {get{return gunSoulResetOwnership.gunSoulReset;}set{gunSoulResetOwnership.gunSoulReset=value;}}
    bool localSessionLeftNatively,TransportReady=true,HasManualPeer=true;
    const float PeerTimeout=30;
    readonly PeerHandle manualPeer=sender;
    readonly SendCoalesceFlow.State sendFlow=new SendCoalesceFlow.State(MaxPeers);
    StateFrameCoalescer stateCoalescer { get { return sendFlow.stateCoalescer; } }
    void EnsureCoalesceDelegates(){if(sendFlow.cachedCoalesceSingleSend==null)sendFlow.cachedCoalesceSingleSend=Capture;}
    bool PeerSendable(PeerHandle h){return h.IsValid;}
    SendCoalesceFlow.State SendCoalesceFlow.IPort.SendState { get { return sendFlow; } }
    bool SendCoalesceFlow.IPort.LeftNatively { get { return localSessionLeftNatively; } }
    bool SendCoalesceFlow.IPort.Ready { get { return TransportReady; } }
    bool SendCoalesceFlow.IPort.HasTransport { get { return true; } }
    bool SendCoalesceFlow.IPort.IsClient { get { return IsClient; } }
    bool SendCoalesceFlow.IPort.HasManualPeer { get { return HasManualPeer; } }
    PeerHandle SendCoalesceFlow.IPort.ManualPeer { get { return manualPeer; } }
    int SendCoalesceFlow.IPort.PeerCount { get { return peers.Count; } }
    float SendCoalesceFlow.IPort.PeerTimeout { get { return PeerTimeout; } }
    Dictionary<PeerHandle,Peer>.Enumerator SendCoalesceFlow.IPort.GetPeers(){return peers.GetEnumerator();}
    bool SendCoalesceFlow.IPort.TryGetPeer(PeerHandle h,out Peer p){return peers.TryGetValue(h,out p);}
    bool SendCoalesceFlow.IPort.PeerSendable(PeerHandle h){return PeerSendable(h);}
    IReadySendBatch SendCoalesceFlow.IPort.Batch { get { throw new NotSupportedException(); } }
    bool SendCoalesceFlow.IPort.IsCongested(PeerHandle h){throw new NotSupportedException();}
    SendResult SendCoalesceFlow.IPort.Send(PeerHandle h,TransportSendPolicy p,byte[] data,int at,int n){
        throw new Exception("unexpected fallback send");
    }
    void SendCoalesceFlow.IPort.StampOfferIfNeeded(byte[] data){throw new Exception("unexpected fallback offer");}
    byte SendCoalesceFlow.IPort.InnerType(byte[] data){return data[WireProtocol.EnvelopeSize+4];}
    bool SendCoalesceFlow.IPort.IsEnemySnapshot(byte opcode){throw new NotSupportedException();}
    ushort SendCoalesceFlow.IPort.Floor { get { return CurrentWorldFloor(); } }
    uint SendCoalesceFlow.IPort.Epoch { get { return sessionEpoch; } }
    Guid SendCoalesceFlow.IPort.SessionId { get { return wireSessionId; } }
    uint SendCoalesceFlow.IPort.OriginBinding(){return LocalOriginBinding();}
    byte[] SendCoalesceFlow.IPort.WrapWorld(byte[] packet){return WrapWorldPacket(packet);}
    void SendCoalesceFlow.IPort.EnsureCallbacks(){EnsureCoalesceDelegates();}
    void SendCoalesceFlow.IPort.CountLeaveBlock(){throw new NotSupportedException();}
    void SendCoalesceFlow.IPort.CountPacketOut(){throw new NotSupportedException();}
    void SendCoalesceFlow.IPort.TraceSend(Peer p,byte opcode,byte channel){throw new NotSupportedException();}
    void SendCoalesceFlow.IPort.ProfileSend(int n){throw new NotSupportedException();}
    void SendCoalesceFlow.IPort.RecordStateBackpressure(){throw new NotSupportedException();}
    void SendCoalesceFlow.IPort.Log(string text){throw new Exception(text);}
    void SendCoalesceFlow.IPort.RetireTransportPeer(PeerHandle h){throw new NotSupportedException();}
    void SendCoalesceFlow.IPort.RecoverClient(PeerHandle h,Peer p){throw new NotSupportedException();}
    void SendCoalesceFlow.IPort.HoldOrDropHostSeat(PeerHandle h,Peer p){throw new NotSupportedException();}
    bool counting;
    Action onCapture;
    int datagrams,records;
    readonly List<byte[]> sent=new List<byte[]>();
    PeerHandle lastTarget;
    byte expectedDirectOpcode;
    SendResult directResult=SendResult.Sent;
    SendResult TrySendTo(byte[] packet,PeerHandle target){
        if(expectedDirectOpcode==0 || packet[WireProtocol.EnvelopeSize+4]!=expectedDirectOpcode)
            throw new Exception("unexpected direct send");
        Capture(target,new TransportSendPolicy(),packet,0,packet.Length);
        return directResult;
    }
    void BroadcastPacket(byte[] p){Capture(sender,new TransportSendPolicy(),p,0,p.Length);}
    SendResult Capture(PeerHandle h,TransportSendPolicy policy,byte[] p,int offset,int count){
        lastTarget=h;
        datagrams++;
        if(p[offset+WireProtocol.EnvelopeSize+4]==0xE3)records+=BitConverter.ToUInt16(p,offset+WireProtocol.EnvelopeSize+6);
        if(!counting)sent.Add(PacketInput.CopyOwned(p,offset,count));
        if(onCapture!=null){Action callback=onCapture;onCapture=null;callback();}
        return SendResult.Sent;
    }
    void Flush(){stateCoalescer.FlushFrame(sendFlow.cachedCoalesceSingleSend,null,null);}
    void Tick(float dt){Time.frameCount++;TickGhostShots(dt);Flush();}
    EtgMultiplayerPlugin(){
        Instance=this;coopLives.Add(0,localVitals);coopLives.Add(1,new CoopLife());
        remote.handle=sender;
        peers.Add(sender,remote);
    }
    __MEMBERS__

    static int checks;
    static void Check(bool ok,string name){checks++;if(!ok)throw new Exception(name);}
    static byte[] Intent(uint binding,uint seq,int death=1,ushort floor=3,uint epoch=5){
        byte[] p=GhostShotWire.BuildIntent(ProtocolRevision,new GhostShotIntent{Episode=death,RequestSequence=seq,Angle=-15.5f});
        return EnvelopeCodec.Write(p,WireProtocol.ScopeFloor,floor,epoch,session,binding);
    }
    static byte[] Inner(byte[] packet){
        WireEnvelope env;string err;
        Check(EnvelopeCodec.TryRead(packet,packet.Length,out env,out err) && env.Scope==WireProtocol.ScopeFloor
            && env.Floor==3 && env.WireSessionId==session && env.SessionEpoch==5,"envelope");
        byte[] p=PacketInput.CopyOwned(packet,env.InnerOffset,env.InnerLength);
        Check(GhostShotWire.ValidateShape(p,ProtocolRevision),"wire shape");
        return p;
    }
    void Receive(byte[] p){HandleWorldEnvelope(p,sender);}
    void SendRoutes(){
        var state=GhostShotWire.BuildState(ProtocolRevision,16,new List<GhostShotFrame>{
            new GhostShotFrame{Id=5,Slot=1,Episode=1,RequestSequence=2}});
        var target=new PeerHandle{id=8};
        Check(BroadcastWorldPacket(state) && datagrams==0,"broadcast accepted before transport");
        state[8]=17;
        SendWorldPacket(state,sender);
        Check(datagrams==0,"ordinary unicast waits for frame flush");
        expectedDirectOpcode=GhostShotWire.MsgGhostShotState;
        foreach(SendResult result in new[]{SendResult.WouldBlock,SendResult.BufferConsumed}){
            directResult=result;
            int before=datagrams;
            Check(TrySendWorldPacketToPeer(state,target)==result && datagrams==before+1 && lastTarget.Equals(target),
                "result path bypasses coalescing and preserves transport feedback");
            Check(BitConverter.ToUInt32(Inner(sent[before]),8)==17
                && BitConverter.ToUInt32(sent[before],WireProtocol.OffsetOriginBinding)==99,"direct sample and local origin");
        }
        expectedDirectOpcode=0;
        state[8]=18;
        Flush();
        WireEnvelope envelope;string error;int count;
        Check(datagrams==3 && lastTarget.Equals(sender) && EnvelopeCodec.TryRead(sent[2],sent[2].Length,out envelope,out error)
            && envelope.OriginBindingId==99 && envelope.Floor==3 && envelope.SessionEpoch==5 && envelope.WireSessionId==session
            && StateFrameCoalesceWire.TryUnpackSlices(sent[2],envelope.InnerOffset,envelope.InnerLength,coalescedUnpackScratch,out count)
            && count==2 && BitConverter.ToUInt32(sent[2],coalescedUnpackScratch[0].Offset+8)==16
            && BitConverter.ToUInt32(sent[2],coalescedUnpackScratch[1].Offset+8)==17,"queued samples own their bytes");
        peers.Clear();
        Check(BroadcastWorldPacket(state),"no recipient is not a session rejection");
        Flush();
        Check(datagrams==3,"broadcast acceptance does not imply delivery");
        peers.Add(target,remote);
        SendWorldPacket(state,target);
        Flush();
        Check(datagrams==4 && lastTarget.Equals(target) && BitConverter.ToUInt32(Inner(sent[3]),8)==18,
            "ordinary unicast uses requested peer, not manual peer");
        TransportReady=false;
        expectedDirectOpcode=GhostShotWire.MsgGhostShotState;
        SendWorldPacket(state,target);
        Check(datagrams==5 && lastTarget.Equals(target) && BitConverter.ToUInt32(Inner(sent[4]),8)==18,
            "unavailable coalescer falls back to one direct attempt");
        Flush();
        Check(datagrams==5,"direct fallback did not also enqueue");
    }
    void SendAdmission(){
        byte[] state=GhostShotWire.BuildState(ProtocolRevision,23,new List<GhostShotFrame>{
            new GhostShotFrame{Id=7,Slot=1,Episode=1,RequestSequence=3}});
        byte[] ack=new byte[16];
        ProjectileWire.WriteUInt32(ack,0,WireProtocol.Magic);
        ack[4]=MsgBlankAck;ack[5]=1;ack[6]=1;ack[7]=ProtocolRevision;ack[8]=7;
        for(int missing=0;missing<3;missing++){
            sessionStarted=missing!=0;sessionEpoch=missing==1?0u:5u;wireSessionId=missing==2?Guid.Empty:session;
            Check(!BroadcastWorldPacket(state),"no session rejects broadcast");
            SendWorldPacket(state,sender);
            SendWorldPacket(ack,sender);
            Check(TrySendWorldPacketToPeer(state,sender)==SendResult.NotConnected,"no session result");
            Flush();
            Check(datagrams==0 && enemyReplicaRecovery.NoSessionDrops==4*(missing+1),"no queued or bare fallback");
        }
        gunSoulReset=new Reset{phase=2};
        Check(BroadcastWorldPacket(state),"reset owns broadcasts before session gate");
        state[8]=24;
        var reset=new GunSoulResetWire.Frame{phase=2,sequence=1,members=1,participant=localVitals.identity};
        byte[] receipt=new byte[12];
        ProjectileWire.WriteUInt32(receipt,0,WireProtocol.Magic);
        receipt[4]=GunSoulResetWire.AckMessage;receipt[5]=2;receipt[7]=ProtocolRevision;receipt[8]=1;
        Check(!BroadcastWorldPacket(GunSoulResetWire.Encode(reset,ProtocolRevision)) && !BroadcastWorldPacket(receipt)
            && gunSoulReset.worldPackets.Count==1 && gunSoulReset.worldPackets[0][8]==23
            && enemyReplicaRecovery.NoSessionDrops==14,"reset and receipt bypass deferred state");
        gunSoulReset.phase=3;
        Check(!BroadcastWorldPacket(state) && gunSoulReset.worldPackets.Count==1,"phase three restores session gate");
        wireSessionId=session;
        var requester=new PeerHandle{id=9};
        peers.Clear();
        peers.Add(requester,remote);
        remote.originBinding=0x81000065u;
        myFloor=9;
        expectedDirectOpcode=MsgBlankAck;
        SendWorldPacket(ack,requester);
        WireEnvelope envelope;string error;
        Check(datagrams==1 && lastTarget.Equals(requester) && EnvelopeCodec.TryRead(sent[0],sent[0].Length,out envelope,out error)
            && envelope.OriginBindingId==remote.originBinding && envelope.Scope==WireProtocol.ScopeFloor && envelope.Floor==3
            && sent[0][envelope.InnerOffset+4]==MsgBlankAck && sent[0][envelope.InnerOffset+8]==7,"ACK echoes full requester binding");
        remote.assignedSlot=2;
        SendWorldPacket(ack,requester);
        peers.Clear();
        SendWorldPacket(ack,requester);
        Flush();
        Check(datagrams==1 && gunSoulReset.worldPackets.Count==1,"wrong or missing requester never falls back");
    }
    void CatalogAdmission(){
        for(int index=0;index<=ProjectileDescriptorCatalog.MaxEntriesPerChunk;index++)
            descriptorCatalog.Add(new ProjectileDescriptorWire2{guid="resource",template=(ushort)index});
        projectileCatalogAssembly.PublishCatalog(descriptorCatalog);
        expectedDirectOpcode=ProjectileDescriptorCatalog.MsgTemplateCatalog;
        byte[] request=ProjectileDescriptorCatalog.BuildCatalogRequest(Magic,ProtocolRevision,3,0);
        byte[] current=EnvelopeCodec.Write(request,WireProtocol.ScopeFloor,3,5,session,remote.originBinding);
        remote.lastRx=7;
        HandleWorldEnvelope(current,new PeerHandle{id=404});
        remote.assignedSlot=0;Receive(current);remote.assignedSlot=1;
        sessionStarted=false;Receive(current);sessionStarted=true;
        Receive(EnvelopeCodec.Write(request,WireProtocol.ScopeFloor,3,4,session,11));
        Receive(EnvelopeCodec.Write(request,WireProtocol.ScopeFloor,3,5,Guid.NewGuid(),11));
        Receive(EnvelopeCodec.Write(request,WireProtocol.ScopeFloor,2,5,session,11));
        Receive(EnvelopeCodec.Write(request,WireProtocol.ScopeRun,3,5,session,11));
        Check(remote.lastRx==7 && datagrams==0 && catalogRequestsReceived==0,"catalog transport, seat, session, scope and floor");
        remote.recoveryRequired=true;Receive(current);remote.recoveryRequired=false;
        recoveryReadiness.allowed=false;Receive(current);recoveryReadiness.allowed=true;
        Check(datagrams==0 && catalogRequestsReceived==0,"catalog waits for peer and gameplay recovery");
        Receive(current);
        Check(datagrams==1 && lastTarget.Equals(sender) && sent[0][WireProtocol.EnvelopeSize+8]==0,
            "current request starts with part zero without a frame reservation");
        Receive(current);
        Check(datagrams==2 && sent[1][WireProtocol.EnvelopeSize+8]==1 && catalogStreamsCompleted==1,"current request resumes");
        remote.originBinding=0x8100000bu;
        remote.lastRx=6;
        Receive(current);
        Check(remote.lastRx==6 && datagrams==2 && catalogRequestsReceived==2,"late catalog request cannot start the replacement's transfer");
        remote.originBinding=0;
        Receive(EnvelopeCodec.Write(request,WireProtocol.ScopeFloor,3,5,session,0));
        Check(remote.lastRx==6 && datagrams==2,"unbound catalog sender");
        remote.originBinding=0x8100000bu;
        byte[] replacement=EnvelopeCodec.Write(request,WireProtocol.ScopeFloor,3,5,session,remote.originBinding);
        Receive(replacement);
        remote.lastRx=4;Receive(current);
        Check(datagrams==3 && sent[2][WireProtocol.EnvelopeSize+8]==0 && remote.lastRx==4,
            "old binding cannot spend the new transfer's next part");
        Receive(replacement);
        Check(datagrams==4 && sent[3][WireProtocol.EnvelopeSize+8]==1 && catalogStreamsCompleted==2 && remote.lastRx==0,
            "replacement binding resumes its own transfer");
    }
    void Reconnect(){
        byte[] old=Intent(11,20);
        remote.lastRx=7;
        Receive(Intent(0,20));Receive(Intent(12,20));Receive(Intent(11,20,1,2));Receive(Intent(11,20,1,3,4));
        byte[] otherSession=Intent(11,20);otherSession[12]^=1;Receive(otherSession);
        HandleWorldEnvelope(old,new PeerHandle{id=404});
        Check(remote.lastRx==7 && physical==0 && ghostShotState.ghostShotEmitters.Count==0,"bad origin/session/floor/peer did not refresh");
        remote.originBinding=0;Receive(Intent(0,20));Receive(old);
        Check(remote.lastRx==7 && physical==0,"unbound peer");
        remote.originBinding=11;
        Receive(Intent(11,0));Receive(Intent(11,0,0));
        Check(envelopeRejects==2 && remote.lastRx==7,"invalid payload");
        remote.recoveryRequired=true;Receive(old);remote.recoveryRequired=false;
        recoveryReadiness.allowed=false;Receive(old);recoveryReadiness.allowed=true;
        hasPose=false;Receive(old);hasPose=true;Receive(Intent(11,20,2));
        Check(physical==0 && ghostShotState.ghostShotEmitters.Count==0,"readiness, pose and episode gates");
        remote.lastRx=7;Receive(old);Receive(old);Receive(Intent(11,19));
        Check(remote.lastRx==0 && physical==1 && ghostShotState.ghostShots.Count==1 && ghostShotState.ghostShotEmitters[1].originBinding==11,
            "accept once and remember generation");
        Check(datagrams==0 && stateCoalescer.SubPacketsBuffered==0,"birth cannot broadcast in receive");
        ClearGhostShots(1);
        Check(ghostShotState.ghostShots.Count==0 && ghostShotState.ghostShotBodies.Count==0 && sent.Count==1,"immediate retirement before first sample");
        GhostShotTerminal t=GhostShotWire.ReadEnd(Inner(sent[0]));
        Check(t.Id==1 && t.Slot==1 && t.Outcome==GhostShotWire.Cleared && t.SampleSequence==1,"clear terminal fields");
        Tick(.01f);Check(datagrams==1,"no empty state after clear");
        Receive(old);
        Check(physical==1 && ghostShotState.ghostShots.Count==0,"seat refresh does not erase same-origin watermark");
        remote.originBinding=12;remote.lastRx=6;
        Receive(old);Receive(Intent(0,1));
        Check(physical==1 && remote.lastRx==6 && ghostShotState.ghostShots.Count==0,"old origin cannot respawn or refresh after reconnect");
        Receive(Intent(12,1));Receive(Intent(12,1));Receive(old);
        Check(physical==2 && ghostShotState.ghostShotEmitters[1].requestSequence==1 && ghostShotState.ghostShotEmitters[1].originBinding==12,
            "same identity and death, first new request");
        remote.originBinding=13;Receive(Intent(13,1));Receive(Intent(13,1));
        Check(physical==3 && ghostShotState.ghostShotEmitters[1].originBinding==13,"generation changes even without a slot clear");
        ghostShotState.ghostShotEmitters[1].requestSequence=uint.MaxValue;Receive(Intent(13,1));Receive(Intent(13,uint.MaxValue));
        Check(physical==4 && ghostShotState.ghostShotEmitters[1].requestSequence==1,"wrap ordering");
        coopLives[1].deaths=2;Receive(Intent(13,2));Receive(Intent(13,1,2));
        Check(physical==5 && ghostShotState.ghostShotEmitters[1].episode==2,"episode changes independently");
        Tick(.01f);Check(ghostShotState.ghostShots.Count==1 && ghostShotState.ghostShotBodies.Count==1,"stale life expired");
        ClearGhostShots();Check(ghostShotState.ghostShots.Count==0 && ghostShotState.ghostShotEmitters.Count==0,"session clear");
        Peer current;
        currentEnvelopeBinding=0;
        Check(!TryGetClientWorldSender(sender,MsgActiveItemUse,out current) &&
            !TryGetClientWorldSender(sender,MsgGoopBaselineApplied,out current)
            && TryGetClientWorldSender(sender,0x18,out current),"other gates unchanged");
    }
    void Burst(int k){
        ghostShotState.ghostShotSendTimer=.045f;
        for(int i=1;i<=k;i++){Receive(Intent(11,(uint)i));Receive(Intent(11,(uint)i));}
        Check(physical==k && ghostShotState.ghostShotBodies.Count==k && ghostShotState.ghostShots.Count==k,"all unique births");
        Check(ghostShotState.ghostShotSampleSequence==0 && sent.Count==0 && stateCoalescer.SubPacketsBuffered==0,"no intermediate samples");
        Tick(.001f);
        int chunks=(k+31)/32;
        Check(records==k && datagrams==chunks && ghostShotState.ghostShotSampleSequence==1 && ghostShotState.ghostShotSendTimer==.05f,"one sample, linear payload");
        bool[] seen=new bool[k+1];int n=0;
        var client=new EtgMultiplayerPlugin{IsClient=true,hosting=false,mySlot=1};
        for(int i=chunks-1;i>=0;i--){
            byte[] packet=Inner(sent[i]);
            int count=BitConverter.ToUInt16(packet,6);
            Check(packet[4]==0xE3 && count==Math.Min(32,k-i*32) && packet.Length==12+32*count
                && BitConverter.ToUInt32(packet,8)==1,"chunk layout and shared sequence");
            for(int j=0;j<count;j++){
                GhostShotFrame f=GhostShotWire.ReadStateFrame(packet,j);
                Check(f.Id>0 && f.Id<=k && !seen[f.Id] && f.RequestSequence==f.Id && f.Episode==1 && f.Slot==1
                    && f.X==12 && f.Y==24 && f.Angle==-15.5f && f.Age==0,"unique valid record");
                seen[f.Id]=true;n++;
            }
            client.Receive(sent[i]);client.Receive(sent[i]);
        }
        Check(n==k && client.ghostShotState.ghostShots.Count==k && client.visual==k,"reverse-order chunks + duplicates");
        Tick(.02f);Check(datagrams==chunks,"periodic throttle");
        Tick(.031f);Check(datagrams==2*chunks && records==2*k && ghostShotState.ghostShotSampleSequence==2,"periodic refresh");
        Check(BitConverter.ToUInt32(Inner(sent[0]),8)==1,"retained transport copy independent");
        Receive(Intent(11,(uint)k+1));
        int prior=datagrams;
        EndGhostShot(ghostShotState.ghostShots[1],GhostShotWire.Hit);
        Check(datagrams==prior+1 && ghostShotState.ghostShotSampleSequence==3,"terminal bypasses dirty state and cadence");
        client.Receive(sent[prior]);client.Receive(sent[prior]);client.Receive(sent[0]);
        Check(!client.ghostShotState.ghostShots.ContainsKey(1) && client.ghostShotState.ghostShotHits==1,"old state did not revive terminal");
        Tick(.001f);
        Check(datagrams==prior+1+chunks && ghostShotState.ghostShotSampleSequence==4 && records==3*k,"new dirty sample bypasses cadence once");
        for(int i=prior+1;i<datagrams;i++)client.Receive(sent[i]);
        Check(!client.ghostShotState.ghostShots.ContainsKey(1) && client.ghostShotState.ghostShots.Count==k && client.ghostShotState.ghostShots.ContainsKey((uint)k+1),"only survivors in sample");
        Console.WriteLine("burst K={0} samples=1 chunks={1} records={0} previousFormula={2}",k,chunks,k*(k+1)/2);
    }
    void DuringFlush(){
        for(uint i=1;i<=33;i++)Receive(Intent(11,i));
        onCapture=delegate{
            Receive(Intent(11,34));
            TickGhostShots(.06f);
        };
        Tick(.01f);
        Check(physical==34 && datagrams==2 && records==33 && ghostShotState.ghostShotSampleSequence==1,
            "send callback cannot overwrite in-flight snapshot or publish twice in the same frame");
        Check(GhostShotWire.ReadStateFrame(Inner(sent[1]),0).Id==33,"stable tail after nested birth");
        Tick(.001f);
        Check(ghostShotState.ghostShotSampleSequence==2 && records==67 && datagrams==4,"next tick flushes nested birth");
    }
    void InputAndCleanup(){
        localDowned=true;Receive(Intent(11,1));Tick(.005f);
        Check(physical==2 && ghostShotState.ghostShotEmitters[0].originBinding==99 && ghostShotState.ghostShotSampleSequence==1 && datagrams==1 && records==2,
            "local + remote share a sample");
        BraveTime.DeltaTime=.1f;Tick(.1f);Check(physical==2,"local 200 ms throttle");
        ClearGhostShots(3);Tick(.1f);Check(physical==3,"unrelated seat does not affect input");
        localDowned=false;BraveTime.DeltaTime=1.5f;
        int prior=datagrams;Tick(.005f);
        Check(ghostShotState.ghostShots.Count==0 && datagrams==prior+3,"expiry immediately emits ends, not state");
        BraveTime.DeltaTime=0;
        var client=new EtgMultiplayerPlugin{IsClient=true,hosting=false,mySlot=1,localDowned=true,
            expectedDirectOpcode=GhostShotWire.MsgGhostShotIntent};
        client.Tick(.01f);client.Tick(.01f);
        Check(client.sent.Count==1 && client.lastTarget.Equals(client.manualPeer) && Inner(client.sent[0])[4]==0xE2
            && BitConverter.ToUInt32(client.sent[0],WireProtocol.OffsetOriginBinding)==11 && client.physical==0,"client sends only intent");
        gunSoulReset=new Reset();Receive(Intent(11,2));Tick(.01f);
        uint seq=ghostShotState.ghostShotSampleSequence;Tick(.06f);
        Check(gunSoulReset.worldPackets.Count==2 && !ReferenceEquals(gunSoulReset.worldPackets[0],gunSoulReset.worldPackets[1])
            && BitConverter.ToUInt32(gunSoulReset.worldPackets[0],8)==seq,"reset queue owns retained bytes");
    }
    static void Wire(){
        Check(ProtocolRevision==255 && WireProtocol.CompatibilityRevision==415 && GhostShotWire.IntentSize==20
            && GhostShotWire.StateHeaderSize==12 && GhostShotWire.StateRecordSize==32 && GhostShotWire.EndSize==28,"wire constants");
        Check(!StateFrameCoalesceWire.IsAllowedSubOpcode(0xE2) && !StateFrameCoalesceWire.IsAllowedSubOpcode(0xE4),
            "intent and terminal cannot enter state batch");
        var all=new List<GhostShotFrame>();all.Add(new GhostShotFrame());
        for(int i=1;i<=32;i++){
            var f=new GhostShotFrame{Id=(uint)i,Slot=i%4,Episode=i+3,RequestSequence=(uint)(i+10),
                X=-i,Y=i+.25f,Angle=-i-.125f,Age=i/32f};
            all.Add(f);
            var actual=new byte[12+32*i];
            for(int b=0;b<actual.Length;b++)actual[b]=0xff;
            GhostShotWire.WriteState(actual,255,uint.MaxValue,all,1,i);
            Check(GhostShotWire.ValidateShape(actual,255) && BitConverter.ToUInt16(actual,6)==i
                && BitConverter.ToUInt32(actual,8)==uint.MaxValue,"reused dirty buffer");
            var list=all.GetRange(1,i);
            byte[] owned=GhostShotWire.BuildState(255,uint.MaxValue,list);
            byte[] second=GhostShotWire.BuildState(255,uint.MaxValue,list);
            Check(!ReferenceEquals(owned,second) && owned.Length==actual.Length,"fresh owned builder");
            for(int b=0;b<actual.Length;b++)if(owned[b]!=actual[b])throw new Exception("byte parity");
            for(int j=0;j<i;j++){
                var e=all[j+1];int at=12+j*32;
                Check(BitConverter.ToUInt32(actual,at)==e.Id && actual[at+4]==e.Slot && actual[at+5]==0
                    && actual[at+6]==0 && actual[at+7]==0 && BitConverter.ToInt32(actual,at+8)==e.Episode
                    && BitConverter.ToUInt32(actual,at+12)==e.RequestSequence && BitConverter.ToSingle(actual,at+16)==e.X
                    && BitConverter.ToSingle(actual,at+20)==e.Y && BitConverter.ToSingle(actual,at+24)==e.Angle
                    && BitConverter.ToSingle(actual,at+28)==e.Age,"legacy record offsets");
            }
        }
    }

    readonly Projectile projectile=new Projectile{Owner=GameManager.Instance.PrimaryPlayer};
    readonly Gun gun=new Gun{CurrentOwner=GameManager.Instance.PrimaryPlayer};
    RoomHandler a {get{return GameManager.Instance.Dungeon.data.a;}}
    RoomHandler b {get{return GameManager.Instance.Dungeon.data.b;}}
    static AIActor Actor(float x,bool replica=true,bool child=false){
        var tr=new Transform();
        if(replica)tr.marker=new NetworkEnemyReplica();
        if(child)tr=new Transform{parent=tr};
        return new AIActor{gameObject=new GameObject(),CenterPosition=new Vector2(x,0),transform=tr};
    }
    AIActor Bind(int id,float x,int floor=3,bool marked=true,bool child=false){
        var actor=Actor(x,marked,child);
        BindEnemyState(id,new EnemyState{actor=actor,floor=floor,hasSampleSeq=true,hittable=true});
        return actor;
    }
    List<AIActor> Query(RoomHandler room){
        return PlayerProjectileRoomTargets(room,RoomHandler.ActiveEnemyType.All,projectile);
    }
    static void Expect(List<AIActor> list,params AIActor[] expected){
        bool ok=list.Count==expected.Length;
        for(int i=0;ok && i<list.Count;i++)ok=ReferenceEquals(list[i],expected[i]);
        Check(ok,"room candidate count/order");
    }
    void Rooms(){
        IsClient=true;hosting=false;
        var patch=new Harmony();
        InstallEnemyReplicaLifecycleHooks(patch);
        InstallPlayerProjectileTargetHooks(patch);
        foreach(string method in new string[]{"ModifyVelocity","AcquireTarget","Update","DoChain","DealDamageToEnemiesInArc","Move","ProcessEnemy"}){
            var h=patch.hooks[method];
            Check(h[0].name=="BeginPlayerTargetCall" && h[1].name=="EndPlayerTargetCall","native results lifetime");
        }
        foreach(string method in new string[]{"TickEnemyGhosts","ApplyPendingEnemyPoseAfterSpawn","HandleEnemyRemove"}){
            var h=patch.hooks[method];
            Check(h[0].name=="BeginReplicaMovement" && h[1].name=="EndReplicaMovement","movement hook");
        }
        var x=Bind(1,1);var y=Bind(2,2,3,true,true);var z=Bind(3,11);
        var upstairs=Bind(4,1,4);Bind(5,4,3,false);Bind(6,-.1f);
        var roomless=Bind(7,22);
        var n=Actor(1,false);a.native.Add(n);
        Expect(Query(a),x,y);Expect(Query(b),z);Expect(Query(null),roomless);
        var scratch=Query(a);scratch.Clear();scratch.Add(z);
        Expect(Query(a),x,y);
        var second=new List<AIActor>();
        Check(ReferenceEquals(PlayerReplicaRoomTargets(a,second),second),"caller-owned output");
        Expect(Query(b),z);Expect(second,x,y);
        var player=new PlayerController{CurrentRoom=a};
        a.RegisterAutoAimTarget(n);
        input.keyboard=true;RefreshReplicaAimTargets(player);Expect(a.GetAutoAimTargets(),n);
        input.keyboard=false;RefreshReplicaAimTargets(player);RefreshReplicaAimTargets(player);
        Expect(a.GetAutoAimTargets(),n,x,y);Expect(a.native,n);
        enemyStates[1].visible=false;enemyStates[2].hittable=false;
        RefreshReplicaAimTargets(player);Expect(a.GetAutoAimTargets(),n);
        enemyStates[1].visible=true;enemyStates[2].hittable=true;
        RefreshReplicaAimTargets(player);Expect(a.GetAutoAimTargets(),n,x,y);
        player.CurrentRoom=b;RefreshReplicaAimTargets(player);
        Expect(a.GetAutoAimTargets(),n);Expect(b.GetAutoAimTargets(),z);
        enemyStates[3].deathObserved=true;RefreshReplicaAimTargets(player);Expect(b.GetAutoAimTargets());
        enemyStates[3].deathObserved=false;RefreshReplicaAimTargets(player);
        input.keyboard=true;RefreshReplicaAimTargets(player);Expect(b.GetAutoAimTargets());
        input.keyboard=false;player.CurrentRoom=a;RefreshReplicaAimTargets(player);
        RefreshReplicaAimTargets(null);Expect(a.GetAutoAimTargets(),n);Expect(a.native,n);
        Expect(PlayerMeleeRoomTargets(a,RoomHandler.ActiveEnemyType.All,gun),x,y);
        Expect(PlayerProjectileChainRoomTargets(a,RoomHandler.ActiveEnemyType.All,projectile,
            new SpeculativeRigidbody{UnitCenter=z.CenterPosition}),z);
        x.IsHarmlessEnemy=true;
        Check(PlayerProjectileRandomRoomTarget(a,false,projectile)==y && PlayerProjectileRandomRoomTarget(a,true,projectile)==n,
            "live harmless filter and native include-harmless path");
        y.IsHarmlessEnemy=true;Check(PlayerProjectileRandomRoomTarget(a,false,projectile)==null,"no valid random target");
        var foreign=new Projectile{Owner=new PlayerController()};
        Expect(PlayerProjectileRoomTargets(a,RoomHandler.ActiveEnemyType.All,foreign),n);
        IsClient=false;Expect(Query(a),n);IsClient=true;
        sessionStarted=false;Expect(Query(a),n);sessionStarted=true;
        int actions=0;
        PlayerProjectileNearbyEnemyAction(a,Vector2.zero,-1,delegate(AIActor actor,float d){if(actor==n)actions++;},foreign);
        Check(actions==1,"native callback fallback");
        var born=Bind(8,5);Expect(Query(a),x,y,born);
        RemoveEnemyState(8);Expect(Query(a),x,y);
        var replacement=Actor(12);
        RebindEnemyActor(enemyStates[1],replacement);Expect(Query(a),y);Expect(Query(b),replacement,z);
        var rebound=Bind(1,6);Expect(Query(a),rebound,y);
        RemoveEnemyState(1);var swapped=Bind(9,1);Expect(Query(a),swapped,y);
        BeginReplicaMovement(this);
        try{
            swapped.CenterPosition=new Vector2(11,0);Expect(Query(a),y);Expect(Query(b),swapped,z);
            BeginReplicaMovement(this);
            try{swapped.CenterPosition=new Vector2(1,0);Expect(Query(a),swapped,y);}
            finally{EndReplicaMovement(this);}
            swapped.CenterPosition=new Vector2(12,0);
        }finally{EndReplicaMovement(this);}
        Expect(Query(a),y);Expect(Query(b),swapped,z);
        z.CenterPosition=new Vector2(4,0);Time.frameCount++;Expect(Query(a),y,z);
        myFloor=4;Expect(Query(a),upstairs);myFloor=3;Expect(Query(a),y,z);
        var old=a;var saved=GameManager.Instance.Dungeon;
        GameManager.Instance.Dungeon=null;
        Expect(Query(old));Check(replicaTargetDungeon == null,"level unload");
        GameManager.Instance.Dungeon=saved;Expect(Query(old),y,z);
        var previousData=saved.data;var replacementData=new DungeonData();
        Check(!ReferenceEquals(previousData,replacementData) && previousData.Equals(replacementData)
            && !ReferenceEquals(previousData.a,replacementData.a) && !ReferenceEquals(previousData.b,replacementData.b),
            "fixture has value-equal dungeons with distinct rooms");
        saved.data=replacementData;
        Check(Query(old).Count==0,"same-frame value-equal dungeon must retire old-room bucket");
        Expect(Query(a),y,z);
        var marker=y.transform.parent.marker;marker.rootPlayback=new ReplicaRootPlayback();
        y.transform.parent.marker=null;
        AccessTools.Method(typeof(NetworkEnemyReplica),"OnDestroy").Invoke(marker,null);
        Check(marker.rootPlayback.restored,"marker retirement retains normal cleanup");
        Expect(Query(a),z);
        z.dead=true;Expect(Query(a));
        ClearEnemyStates();
        Check(replicaTargetRooms.Count==0 && replicaTargetDungeon == null && enemyStates.Count==0,"floor release");
        Expect(Query(a));
    }
    void Reentry(){
        IsClient=true;hosting=false;
        var x=Bind(1,1);var y=Bind(2,2);var z=Bind(3,12);
        BeginPlayerTargetCall();
        try{
            var chain=PlayerProjectileChainRoomTargets(b,RoomHandler.ActiveEnemyType.All,projectile,
                new SpeculativeRigidbody{UnitCenter=x.CenterPosition});
            Expect(chain,x,y);
            foreach(var item in chain){
                BeginPlayerTargetCall();
                try{
                    var melee=PlayerMeleeRoomTargets(b,RoomHandler.ActiveEnemyType.All,gun);
                    Expect(melee,z);
                    BeginPlayerTargetCall();
                    try{Query(a).Clear();}
                    finally{EndPlayerTargetCall();}
                    Expect(melee,z);
                    melee.Clear();
                }finally{EndPlayerTargetCall();}
                Expect(chain,x,y);
            }
        }finally{EndPlayerTargetCall();}
        Check(playerTargetCallDepth==0 && playerTargetResults.Count==3,"nested calls unwound");
        foreach(var list in playerTargetResults)Check(list.Count==0,"native result references cleared");
        int inside=0;var order=new List<AIActor>();
        PlayerProjectileNearbyEnemyAction(a,Vector2.zero,-1,delegate(AIActor actor,float distance){
            order.Add(actor);Check(distance==actor.CenterPosition.x,"real callback distance");
            if(actor!=x)return;
            RemoveEnemyState(2);var replacement=Bind(4,3);Expect(Query(a),x,replacement);
            Query(a).Clear();
            PlayerProjectileNearbyEnemyAction(b,Vector2.zero,-1,delegate(AIActor other,float d){
                Check(other==z && d==12,"nested other room");inside++;
                ClearEnemyStates();Expect(Query(a));Expect(Query(b));
            },projectile);
        },projectile);
        Expect(order,x,y);Check(inside==1,"outer snapshot survives nested removal/rebuild/teardown");
        x=Bind(1,1);y=Bind(2,2);z=Bind(3,3);
        order.Clear();
        PlayerProjectileNearbyEnemyAction(a,Vector2.zero,3,delegate(AIActor actor,float d){order.Add(actor);y.dead=true;},projectile);
        Expect(order,x);
        int spare=freeReplicaTargetLists.Count;bool thrown=false;
        try{PlayerProjectileNearbyEnemyAction(a,Vector2.zero,-1,delegate{throw new InvalidOperationException();},projectile);}
        catch(InvalidOperationException){thrown=true;}
        Check(thrown && spare==freeReplicaTargetLists.Count,"throw restores borrowed snapshot");
        foreach(var list in freeReplicaTargetLists)Check(list.Count==0,"no retained actors in free lists");
        Expect(Query(a),x,z);
    }
    const int N=8192,Warm=256;
    static void Measure(string label,Action action){
        for(int i=0;i<Warm;i++)action();
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<N;i++)action();
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        Console.WriteLine("{0} iterations={1} allocatedBytes={2}",label,N,bytes);
        Check(bytes==0,label);
    }
    void HotGhosts(){
        counting=true;
        byte[] first=Intent(11,1),stale=Intent(10,2);
        Receive(first);
        Measure("E2 envelope + binding + duplicate",delegate{Receive(stale);Receive(first);});
        Check(physical==1 && ghostShotState.ghostShotEmitters[1].requestSequence==1,"no re-emission");
        for(uint i=2;i<=65;i++)Receive(Intent(11,i));
        Measure("E3 host tick + 65 records + 3 envelopes incl. coalescer",delegate{Tick(.05f);});
        Check(physical==65 && datagrams==(N+Warm)*3 && records==(N+Warm)*65 && ghostShotState.ghostShotSampleSequence==N+Warm,
            "one complete live sample per measured tick");
    }
    void HotRooms(){
        IsClient=true;hosting=false;
        for(int i=0;i<64;i++)Bind(i+1,i%2==0?1:11);
        var left=a;var right=b;
        var controller=new PlayerController{CurrentRoom=left};
        Measure("controller replica targets",delegate{RefreshReplicaAimTargets(controller);});
        Check(left.GetAutoAimTargets().Count==32,"one aim entry per same-room replica");
        RefreshReplicaAimTargets(null);
        long visits=0;
        Measure("cached mixed-room queries",delegate{visits+=Query(left).Count+Query(right).Count;});
        Check(visits==(N+Warm)*64,"nonempty room hits");
        // Reference loop: the original E checks for every query, on this same test roster.
        var data=GameManager.Instance.Dungeon.data;
        long previous=DungeonData.lookups;
        int previousMatches=0;
        for(int i=0;i<16;i++){
            var room=i%2==0?left:right;
            foreach(EnemyState state in enemyStates.Values){
                AIActor actor=state.actor;
                if(state.floor!=myFloor || actor==null || !IsNetworkEnemyReplica(actor))continue;
                Vector2 p=actor.CenterPosition;
                IntVector2 cell=new IntVector2(Mathf.FloorToInt(p.x),Mathf.FloorToInt(p.y));
                if(data.CheckInBoundsAndValid(cell) && data.GetAbsoluteRoomFromPosition(cell)==room)previousMatches++;
            }
        }
        long priorLookups=DungeonData.lookups-previous;
        Check(priorLookups==1024 && previousMatches==512,"reference room scan");
        long probes=Transform.probes,lookups=DungeonData.lookups;
        Measure("room index rebuild + 16 queries/frame",delegate{
            Time.frameCount++;
            for(int j=0;j<8;j++){visits+=Query(left).Count;visits+=PlayerMeleeRoomTargets(right,RoomHandler.ActiveEnemyType.All,gun).Count;}
        });
        Check(Transform.probes-probes==(N+Warm)*64 && DungeonData.lookups-lookups==(N+Warm)*64 && visits==(N+Warm)*64*9,
            "one roster pass for 16 queries");
        Console.WriteLine("rooms E=64 P=16 lookups/frame={0} markerProbes/frame={1} oldLookups/frame={2}",
            (DungeonData.lookups-lookups)/(N+Warm),(Transform.probes-probes)/(N+Warm),priorLookups);
        int nativeVisits=0;
        Measure("scoped chain + nested melee",delegate{
            BeginPlayerTargetCall();
            try{
                var first=Query(left);
                BeginPlayerTargetCall();
                try{PlayerMeleeRoomTargets(right,RoomHandler.ActiveEnemyType.All,gun).Clear();}
                finally{EndPlayerTargetCall();}
                nativeVisits+=first.Count;
            }finally{EndPlayerTargetCall();}
        });
        Check(nativeVisits==(N+Warm)*32 && playerTargetCallDepth==0,"warm native snapshots");
        int outer=0,inner=0;
        Action<AIActor,float> nested=delegate(AIActor actor,float distance){inner++;};
        Action<AIActor,float> action=delegate(AIActor actor,float distance){
            if(outer++%32==0)PlayerProjectileNearbyEnemyAction(right,Vector2.zero,-1,nested,projectile);
        };
        Measure("nested nearby callbacks",delegate{PlayerProjectileNearbyEnemyAction(left,Vector2.zero,-1,action,projectile);});
        Check(outer==(N+Warm)*32 && inner==outer,"warm nested actions");
    }
    public static int Main(){
        try{
            Wire();
            new EtgMultiplayerPlugin().SendRoutes();
            new EtgMultiplayerPlugin().SendAdmission();
            new EtgMultiplayerPlugin().CatalogAdmission();
            new EtgMultiplayerPlugin().Reconnect();
            foreach(int k in new int[]{1,17,18,32,33,65})new EtgMultiplayerPlugin().Burst(k);
            new EtgMultiplayerPlugin().DuringFlush();
            new EtgMultiplayerPlugin().InputAndCleanup();
            new EtgMultiplayerPlugin().Rooms();
            new EtgMultiplayerPlugin().Reentry();
            new EtgMultiplayerPlugin().HotGhosts();
            new EtgMultiplayerPlugin().HotRooms();
            Console.WriteLine("R15A checks={0} failures=0 wire={1} compat={2} nativeUnityExecution=false network=false",
                checks,ProtocolRevision,WireProtocol.CompatibilityRevision);
            return 0;
        }catch(Exception e){Console.Error.WriteLine("R15A checks={0} failures=1 {1}",checks,e);return 1;}
    }
}}
'@
$catalogShape = Slice (Source PacketCombat) 'case ProjectileDescriptorCatalog.MsgTemplateCatalogRequest:' 'case ProjectileDescriptorCatalog.MsgTemplateCatalog:'
$fixture=$fixture.Replace('__OPCODE_GATE__',(Block (Source PacketValidation) 'internal static bool TryReadPacketOpcode('))
$code = @($fixture.Replace('__CATALOG_SHAPE__',$catalogShape).Replace('__MEMBERS__',($members -join [Environment]::NewLine)), $coalesceCode, $ghostCode, $replicaCode)
$mesh = (& (Join-Path $PSScriptRoot 'contracts/test_packet_combat.ps1') -MeshProjection WireAndCodec) -join [Environment]::NewLine
$code += "namespace EtgMultiplayer { using System; using System.Collections.Generic; $mesh }"
foreach ($file in $inputs) { $code += [IO.File]::ReadAllText($file) }
function Invoke-R15Fixture([string[]]$code, [string]$main) {
    # Keep N3's source trees, System.* reference filter, MainTypeName and Release settings.
    $parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
        [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($unit in $code) {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($unit, $parse, "unit$($unit.Length).cs")
    })
    $refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($path in [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)) {
        if ([IO.Path]::GetFileName($path) -match '^System\..*\.dll$') {
            [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)
        }
    })
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
        [Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName($main).WithOptimizationLevel(
        [Microsoft.CodeAnalysis.OptimizationLevel]::Release)
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(('N3' + [guid]::NewGuid().ToString('N')), $trees, $refs, $options)

    # Check the actual directory chain, not drive-letter spelling, short names or a trailing slash.
    # ID/volume queries use ordinary metadata handles; no elevated volume utilities are needed.
    Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
public static class EtgmFixtureStorage {
    [StructLayout(LayoutKind.Sequential)] struct FileId { public ulong Volume, Low, High; }
    [StructLayout(LayoutKind.Sequential)] struct FileTag { public uint Attributes, Tag; }
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr sa, uint mode, uint flags, IntPtr template);
    [DllImport("kernel32.dll", EntryPoint="GetFileInformationByHandleEx", SetLastError=true)]
    static extern bool ReadId(SafeFileHandle file, int kind, out FileId id, uint size);
    [DllImport("kernel32.dll", EntryPoint="GetFileInformationByHandleEx", SetLastError=true)]
    static extern bool ReadTag(SafeFileHandle file, int kind, out FileTag tag, uint size);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
    static extern uint GetFinalPathNameByHandleW(SafeFileHandle file, StringBuilder result, uint capacity, uint flags);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
    static extern bool CreateDirectoryW(string path, IntPtr security);
    [DllImport("libc", SetLastError=true)] static extern int mkdir(string path, uint mode);
    public static void MakeDirectory(string path, bool windows) {
        if (!(windows ? CreateDirectoryW(path, IntPtr.Zero) : mkdir(path, 448) == 0)) // 0700
            throw new IOException("Cannot exclusively create " + path, new Win32Exception(Marshal.GetLastWin32Error()));
    }
    public static string At(string path, bool directory, bool root) {
        // OPEN_EXISTING, metadata only, backup semantics, open the reparse point itself.
        using (var h=CreateFileW(path, 0, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero)) {
            if (h.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot open " + path);
            return Identity(h, directory, root);
        }
    }
    public static string Identity(SafeFileHandle h, bool directory, bool root) {
        FileTag tag; FileId id;
        if (!ReadTag(h, 9, out tag, 8) || !ReadId(h, 18, out id, 24))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        if ((tag.Attributes & 0x400) != 0 || ((tag.Attributes & 0x10) != 0) != directory || (id.High | id.Low) == 0)
            throw new IOException("Reparse point, unexpected type or missing file ID");
        var buf=new StringBuilder(32768);
        uint n=GetFinalPathNameByHandleW(h, buf, (uint)buf.Capacity, 1); // VOLUME_NAME_GUID
        if (n == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
        if (n >= buf.Capacity) throw new IOException("Truncated volume path");
        string path=buf.ToString(); int slash=path.IndexOf('\\', 4); Guid volume;
        if (!path.StartsWith(@"\\?\Volume{", StringComparison.OrdinalIgnoreCase) || slash < 11 ||
            !Guid.TryParseExact(path.Substring(10, slash-10), "B", out volume) || (root && slash+1 != path.Length))
            throw new IOException("Cannot prove the local volume or its true root: " + path);
        return volume.ToString("D") + ":" + id.Volume.ToString("X16") + ":" + id.High.ToString("X16") + id.Low.ToString("X16");
    }
}
'@
    function Get-FixturePath([string]$path) {
        if (![IO.Path]::IsPathFullyQualified($path) -or $path -match '^[\\/]{2}') { throw "Expected a local absolute path: $path" }
        $full = [IO.Path]::GetFullPath($path)
        $root = [IO.Path]::GetPathRoot($full)
        if ($IsWindows -and [IO.DriveInfo]::new($root).DriveType -notin 'Fixed','Removable','Ram') { throw "Unproven local volume: $root" }
        $trimmed = $full.TrimEnd([char[]]@([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar))
        if ($trimmed.Length -lt $root.Length) { return $root }
        return $trimmed
    }
    function Get-LinuxFileId([string]$path) {
        $id = & /usr/bin/stat -Lc '%d:%i' -- $path
        if ($LASTEXITCODE -ne 0 -or @($id).Count -ne 1 -or $id -notmatch '^\d+:[1-9]\d*$') { throw "Cannot identify $path" }
        return $id
    }
    function Get-FixtureId([string]$path, [bool]$directory) {
        if ($IsWindows) { return [EtgmFixtureStorage]::At($path, $directory, ($path -eq [IO.Path]::GetPathRoot($path))) }
        if (!$IsLinux) { throw 'Cannot prove local fixture storage on this platform' }
        $attrs = [IO.File]::GetAttributes($path)
        if (($attrs -band [IO.FileAttributes]::ReparsePoint) -or [bool]($attrs -band [IO.FileAttributes]::Directory) -ne $directory) {
            throw "Linked or unexpected fixture path: $path"
        }
        if ($directory) {
            $mount = & /usr/bin/findmnt -nr -o FSTYPE,FSROOT -T $path
            if ($LASTEXITCODE -ne 0 -or @($mount).Count -ne 1 -or $mount -notmatch '^(ext[234]|xfs|btrfs|tmpfs|ramfs)\s+/$') { throw "Unproven local mount: $path" }
        }
        Get-LinuxFileId $path
    }
    $checkout = Get-FixturePath (Join-Path $PSScriptRoot '../../..')
    $tempRoot = Get-FixturePath $(if ($env:TEMP) { $env:TEMP } else { [IO.Path]::GetTempPath() })
    $checkoutId = $null
    for ($p = [IO.DirectoryInfo]::new($checkout); $p; $p = $p.Parent) {
        $id = Get-FixtureId $p.FullName $true
        if ($p.FullName -eq $checkout) { $checkoutId = $id }
    }
    if (!$checkoutId) { throw "Cannot identify worktree: $checkout" }
    for ($p = [IO.DirectoryInfo]::new($tempRoot); $p; $p = $p.Parent) {
        if ((Get-FixtureId $p.FullName $true) -ceq $checkoutId) { throw 'TEMP must be outside the worktree' }
    }
    Plain $tempRoot
    $scratch = Join-Path $tempRoot ([guid]::NewGuid().ToString('N'))
    $dll = Join-Path $scratch 'fixture.dll'
    $ownDir = $false; $ownDll = $false; $dirId = $null; $dllId = $null
    $stream = $null; $reader = $null; $child = $null; $childExit = 0; $cleanupFailed = $false
    try {
        [EtgmFixtureStorage]::MakeDirectory($scratch, $IsWindows)
        $ownDir = $true
        $dirId = Get-FixtureId $scratch $true
        $stream = [IO.File]::Open($dll, [IO.FileMode]::CreateNew)
        $ownDll = $true
        $dllId = if ($IsWindows) { [EtgmFixtureStorage]::Identity($stream.SafeFileHandle, $false, $false) }
                 else { Get-LinuxFileId "/proc/$PID/fd/$($stream.SafeFileHandle.DangerousGetHandle())" }
        $emit = $comp.Emit($stream)
        if (!$emit.Success) {
            $errors = @($emit.Diagnostics | Where-Object Severity -eq Error)
            throw ("C# 5 compilation failed: " + ($errors -join [Environment]::NewLine))
        }

        $stream.Dispose(); $stream = $null
        $pwsh = Join-Path $PSHOME $(if ($IsWindows) { 'pwsh.exe' } else { 'pwsh' })
        $start = [Diagnostics.ProcessStartInfo]::new($pwsh)
        $start.UseShellExecute = $false
        $start.RedirectStandardOutput = $true
        $start.Environment['ETGM_FIXTURE_DLL'] = $dll
        foreach ($arg in '-NoProfile','-NonInteractive','-Command') { $start.ArgumentList.Add($arg) }
        $start.ArgumentList.Add(@'
$ErrorActionPreference = 'Stop'
try {
    $assembly = [Reflection.Assembly]::LoadFrom($env:ETGM_FIXTURE_DLL)
    exit ([int]$assembly.EntryPoint.Invoke($null, $null))
} catch { [Console]::Error.WriteLine($_.Exception.ToString()); exit 1 }
'@)
        $child = [Diagnostics.Process]::Start($start)
        # stderr inherits the caller's handle; drain stdout before waiting and preserve N3's result shape.
        $reader = $child.StandardOutput
        $log = $reader.ReadToEnd()
        $child.WaitForExit()
        $childExit = $child.ExitCode
    } finally {
        # Cleanup never replaces a primary exception or child status. Never recurse or take over a path.
        foreach ($resource in @($stream, $reader, $child)) {
            if ($null -ne $resource) {
                try { $resource.Dispose() }
                catch { $cleanupFailed = $true; [Console]::Error.WriteLine("Closing $($resource.GetType().Name) for $dll failed: $($_.Exception.Message)") }
            }
        }
        if ($ownDll) {
            try {
                if (!$dirId -or $dirId -cne (Get-FixtureId $scratch $true) -or !$dllId -or $dllId -cne (Get-FixtureId $dll $false)) {
                    throw 'Cannot confirm the original directory and DLL identities'
                }
                [IO.File]::Delete($dll)
            } catch { $cleanupFailed = $true; [Console]::Error.WriteLine("Deleting $dll failed: $($_.Exception.Message)") }
        }
        if ($ownDir) {
            try {
                if (!$dirId -or $dirId -cne (Get-FixtureId $scratch $true)) { throw 'Cannot confirm the original directory identity' }
                [IO.Directory]::Delete($scratch, $false)
            } catch { $cleanupFailed = $true; [Console]::Error.WriteLine("Deleting empty $scratch failed: $($_.Exception.Message)") }
        }
    }
    if ($cleanupFailed -and $childExit -eq 0) { $childExit = 1 }
    [pscustomobject]@{ ExitCode = $childExit; Lines = $log.TrimEnd() -split '\r?\n' }
}
$run = Invoke-R15Fixture $code 'EtgMultiplayer.EtgMultiplayerPlugin'
$run.Lines
if ($run.ExitCode -ne 0) { [Console]::Error.WriteLine("R15A failed ($($run.ExitCode))"); exit $run.ExitCode }
