using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../src'
function Project([string]$file, [string]$names, [string]$owner='EtgMultiplayerPlugin') {
    $tree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src "$file.cs"))).GetRoot()
    $type = $tree.DescendantNodes() | Where-Object { $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $owner }
    foreach ($name in $names.Split()) {
        $selected = @($type.Members | Where-Object {
            if ($_ -is [FieldDeclarationSyntax]) { $_.Declaration.Variables.Identifier.ValueText -ccontains $name }
            else { $_.Identifier.ValueText -ceq $name }
        })
        if ($selected.Count -ne 1) { throw "Missing or ambiguous $file.$name" }
        $selected[0].ToString()
    }
}
$environment = 'World/EtgMultiplayerEnvironment'
$requests = $environment+'Requests'
$views = $environment+'ReplayViews'
$state = $environment+'State'
$ports = '../etg-test-lab/offline/World/EnvironmentTrapIndexTests'
$protocol = Project 'Networking/EtgMultiplayerProtocol' 'Magic Revision' WireProtocol
$writer = Project 'Networking/EtgMultiplayerProjectileWire' 'FloatBits WriteUInt16 WriteUInt32 WriteSingle' ProjectileWire
$queue = Project $state 'pendingHostEnvironmentCount pendingHostEnvironmentCursor PendingCount HostRequestQueued HostRequestDequeued WrapHostCursor terminalAudience TerminalAudience' EnvironmentReplayQueueCore
$ledger = Project $state (@(
    'environmentStates pendingEnvironmentRequests environmentRequestAcks environmentRequestUnknown chestIdAliases confirmedChestOpenPositions pendingUnlockedChestOpens replayQueue terminalAudience'
    'resolvingEnvironmentTrap pendingHostEnvironmentRequests pendingHostEnvironmentCount environmentRequestsDeferred environmentRequestDuplicates environmentAcksSent environmentQueueRejects environmentTerminalAtAdmission environmentRequestsStale'
) -join ' ') EtgMultiplayerEnvironmentState
$members = @(
    Project $environment 'EnvironmentState EnvironmentLedger EnvironmentDue PendingEnvironmentRequest ClientEnvironmentRequest HostEnvironmentQueue PendingHostRequestCapacity PendingHostRequestPerConnection ChestRejectReason'
    Project $environment 'MsgEnvironmentState EnvironmentPacketSize EnvironmentFlipDirectionOffset EnvironmentTrap EnvironmentTrapRequest EnvironmentTriggered EnvironmentMinor EnvironmentMajor EnvironmentChest EnvironmentBroken EnvironmentSpawned EnvironmentTableSpawn EnvironmentDamaged EnvironmentFlipRequest EnvironmentAppliedReceipt'
    Project $environment 'MsgEnvironmentAck EnvironmentAckApplied EnvironmentAckTerminal EnvironmentAckUnknown EnvironmentAckBusy EnvironmentLedgerRetryable EnvironmentRequestTotalTimeout TrapIndexRefreshSeconds ChestFuseDuration'
    Project $requests 'HostEnvironmentQueueFor EnvironmentRequestAnswersWithoutWork TryApplyQueuedEnvironmentTrapRequest ApplyEnvironmentTrapRequest SendEnvironmentAck HandleEnvironmentAck EncodeBrazierFlipVector TryDecodeBrazierAction BrazierActionBreak BrazierActionFlipEast BrazierActionFlipWest BrazierActionFlipNorth BrazierActionFlipSouth EnvironmentChestFuseLit'
    Project $requests 'BuildEnvironmentTrapRequestPacket'
    Project ($environment+'SceneObjects') 'ApplyBrazierFlip ApplyBrazierBreak PublishBrazierState'
    Project $views 'PublishEnvironmentState BuildEnvironmentStatePacket'
    Project $ports 'FindInvisibleBridge TryBurstFlamePipe PublishFlamePipeBurst AdvanceHostInvisibleBridge'
    Project $ports 'IsNpcPersonalVariantPacket SettleChestKey LogChestDiagThrottled CompleteBigShotgun CompleteNpcPersonalVariant ApplyModuleRevisionAck ApplyChestAcquisition ClearPredictedCheeseEat RecordKnownUnknownBreakable ReplayRejectedModuleTrigger EnvironmentLogThrottled'
    Project 'World/EtgMultiplayerChestPreview' 'EnvironmentChestPreview'
    Project $ports 'HandleChestPreviewAck'
)
$admit = Project $requests 'HandleEnvironmentRequest'
$admit = $admit.Substring($admit.IndexOf('EnvironmentTransactionLedger ledger = connection.environmentLedger;'))
$fixture = @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace UnityEngine { class Random { public static int Range(int min,int max) { return min; } } }
namespace EtgMultiplayer {
class WireProtocol { $($protocol -join "`n") }
class ProjectileWire { $($writer -join "`n") }
class EnvironmentReplayQueueCore { $($queue -join "`n") }
class EtgMultiplayerEnvironmentState {
    $($ledger -join "`n")
    public Dictionary<int,Component> environmentIndex=new Dictionary<int,Component>();
    public Dictionary<int,float> environmentIndexMissingUntil=new Dictionary<int,float>(); public int environmentNoWorkMissingCache;
}
class ShrineChestResult { public byte prefab,lootKind,chestType,identifier; public ushort flags; public float z; }
class FlippableCover {} class DraGunRoomPlaceable {} class Chest {} class CrestOfferingFrame {} class NpcPersonalVariant {}
struct TorchEvent {} struct DemonFaceWaterEvent {}
struct PeerHandle { public int Value; public bool IsValid { get { return Value!=0; } } }
class Peer {
    public bool hasPos=true; public Vector2 netPos; public int assignedSlot=1,environmentInFlight; public uint connectionGeneration=2;
    public PeerHandle handle=new PeerHandle { Value=1 }; public EnvironmentTransactionLedger environmentLedger=new EnvironmentTransactionLedger();
}
class Time { public static float unscaledTime=7, realtimeSinceStartup=42; }
class BraveTime { public static float ScaledTimeSinceStartup; }
class Mathf { public static float Clamp(float value,float min,float max) { return Math.Min(max,Math.Max(min,value)); } }
struct Vector3 { public static Vector3 up; }
struct Vector2 {
    public float x,y; public static Vector2 right=new Vector2(1,0);
    public Vector2(float left,float top) { x=left; y=top; }
    public float sqrMagnitude { get { return x*x+y*y; } }
    public void Normalize() { float length=(float)Math.Sqrt(sqrMagnitude); x/=length; y/=length; }
    public Vector2 normalized { get { var result=this; result.Normalize(); return result; } }
    public static Vector2 operator -(Vector2 left,Vector2 right) { return new Vector2(left.x-right.x,left.y-right.y); }
    public static Vector2 operator +(Vector2 left,Vector2 right) { return new Vector2(left.x+right.x,left.y+right.y); }
    public static Vector2 operator *(Vector2 left,float scale) { return new Vector2(left.x*scale,left.y*scale); }
    public int IntXY() { return 1; } public Vector3 ToVector3ZisY() { return Vector3.up; }
    public RoomHandler GetAbsoluteRoom() { return new RoomHandler(); }
}
class Component { public Component transform { get { return this; } } public Vector2 position; }
class MinorBreakable:Component { public bool IsBroken; } class MajorBreakable:Component { public bool IsDestroyed; }
class BraveBehaviour:Component {} class ForgeCrushDoorController:BraveBehaviour {} class AlarmMushroom:BraveBehaviour {}
class MineCartSwitch:Component { public RoomHandler GetAbsoluteParentRoom() { throw new Exception(); } }
class PathMover { public bool IsUsingAlternateTargets; }
class ForgeFlamePipeController:Component { public bool m_hasBurst; }
class SimpleSecretRoomTrigger:Component { public SimpleSecretRoomTrigger referencedSecretRoom; public bool IsOpen; }
class InteractableDoorController:Component {} class InvisibleBridgeMaker:Component {}
class BasicTrapController:Component {
    public enum TriggerMethod { Timer } public TriggerMethod triggerMethod; public bool triggerOnBlank;
    public Vector2 CenterPoint() { throw new Exception(); } public void Trigger() { throw new Exception(); }
}
class ProjectileTrapController:BasicTrapController {}
class MasteryHiddenFloorRules { public static bool ShouldWakeSleepingTargetOnHost(bool host,bool active,bool resolved) { return host && active && !resolved; } }
class BraveUtility { public static Vector2 GetMajorAxis(Vector2 direction) { return direction; } }
class GameOptions { public enum GenericHighMedLowOption { HIGH, LOW, VERY_LOW } public GenericHighMedLowOption ShaderQuality; }
class GameManager {
    public static bool HasInstance=true; public static GameOptions Options=new GameOptions(); public static GameManager Instance=new GameManager();
    public GameManager Dungeon { get { return this; } } public RoomHandler GetRoomFromPosition(int cell) { return new RoomHandler(); }
}
class RoomHandler {
    public List<T> GetComponentsInRoom<T>() { throw new Exception(); }
    public bool IsRegistered(BrazierController brazier) { return true; }
    public void DeregisterInteractable(BrazierController brazier) { brazier.Step("deregister"); }
}
class GlobalSparksDoer {
    public enum SparksType { EMBERS_SWIRLING }
    public static void DoRandomParticleBurst(params object[] args) { BrazierController.active.Step("sparks"); }
}
class DeadlyDeadlyGoopManager {
    public static DeadlyDeadlyGoopManager GetGoopManagerForGoopType(object goop) { return new DeadlyDeadlyGoopManager(); }
    public void TimedAddGoopLine(Vector2 start,Vector2 end,float width,float time) {
        BrazierController.active.lineStart=start;
        BrazierController.active.lineEnd=end;
        BrazierController.active.Step("line");
    }
    public static void IgniteGoopsCircle(Vector2 start,float radius) {
        BrazierController.active.ignition=start;
        BrazierController.active.Step("ignite");
    }
}
class BrazierController:BraveBehaviour {
    public static BrazierController active;
    public string fault; public List<string> steps=new List<string>();
    public void Step(string stage) {
        steps.Add(stage);
        if (fault==stage) throw new InvalidOperationException(stage);
    }
    bool flipped; public bool m_flipped { get { return flipped; } set { Step("before"); flipped=value; } }
    public Vector2 m_cachedFlipVector; public float m_flipTime { set { Step("time"); } }
    public BrazierController specRigidbody { get { return this; } } public bool enabled=true;
    public Vector2 UnitCenter,UnitBottomLeft,UnitTopRight;
    public Vector2 lineStart,lineEnd,ignition;
    public BrazierController spriteAnimator { get { return this; } } public BrazierController directionalAnimationInfo { get { return this; } }
    public BrazierController directionalBreakAnims, sprite;
    public string BreakAnimName="break";
    public bool IsPerpendicular;
    public float HeightOffGround;
    public void UpdateZDepth() {}
    public string GetAnimationForVector(Vector2 dir) { return "flip"; }
    public void Play(string clip) {
        if (fault=="redirect") { m_cachedFlipVector=new Vector2(-1,0); Step("redirect"); }
        Step("animation");
    }
    public object goop=new object(); public float goopLength=4,goopWidth=2,goopTime=1;
}
public class EtgMultiplayerPlugin {
    const uint Magic=WireProtocol.Magic; const byte ProtocolRevision=WireProtocol.Revision;
    const byte EnvironmentSellPit=16,EnvironmentChestCarried=7,BigShotgunEnvironmentKind=18; const int BossRewardChestPacketSize=50;
    bool IsClient,hosting=true,sessionStarted=true,verboseLogs;
    byte mySlot=1;
    int hostFloorCounter=2; uint sessionEpoch=3; float trapIndexRefreshAt; object trapIndexDungeon;
    EtgMultiplayerEnvironmentState environmentState=new EtgMultiplayerEnvironmentState();
    EnvironmentAttributionCore environmentAttribution=new EnvironmentAttributionCore();
    Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>(); Peer peer=new Peer();
    static SimpleSecretRoomTrigger FindSimpleSecretSwitch(int id, Vector2 position) { return null; }
    static InteractableDoorController FindInteractableDoor(int id, Vector2 position) { return null; }
    static InvisibleBridgeMaker routedBridge;
    static int routedBridgeApplications;
    static bool InteractableDoorIsOpen(InteractableDoorController target) { throw new NotSupportedException(); }
    static bool InteractableDoorCanOpen(InteractableDoorController target) { throw new NotSupportedException(); }
    static bool ApplyInteractableDoor(InteractableDoorController target) { throw new NotSupportedException(); }
    void PublishInteractableDoor(InteractableDoorController target) { throw new NotSupportedException(); }
    static bool ApplySimpleSecretSwitch(SimpleSecretRoomTrigger target) { throw new NotSupportedException(); }
    void PublishSimpleSecretSwitch(SimpleSecretRoomTrigger target) { throw new NotSupportedException(); }
    BasicTrapController cachedBasicTraps; ForgeCrushDoorController cachedCrushDoors; MineCartSwitch cachedMineCartSwitches;
    bool TryStartCrushDoor(ForgeCrushDoorController door) { throw new NotSupportedException(); }
    ForgeFlamePipeController cachedFlamePipes; AlarmMushroom cachedAlarmMushrooms; BrazierController cachedBraziers;
    T FindFloorTrap<T>(T target,int id,Vector2 position,bool wake,float refresh,bool dedicatedAction=false) { return target; }
    int EnvironmentId(byte kind,BrazierController target) { return 501; }
    void SendSellPitSnapshot(EnvironmentState state,byte[] packet) { throw new Exception(); }
    bool IsChestCarrySourceTerminal(int id) { throw new Exception(); }
    byte ReplyEnvironmentTerminalState(int id,uint txn,PeerHandle source) { throw new Exception(); }
    void TryStartHostAlarmMushroom(AlarmMushroom target) { throw new NotSupportedException(); }
    bool ModuleRequestIsCurrent(uint revision,byte[] packet) { throw new Exception(); }
    bool ModuleBlankInRange(bool blank,float range) { throw new Exception(); }
    void PublishMineCartSwitchState(MineCartSwitch target,bool alternate) { throw new Exception(); }
    $($members -join "`n")
    void AdmitTrap(byte[] packet,Peer connection) {
        int id=BitConverter.ToInt32(packet,8); byte status=packet[24], kind=packet[25]; uint txn=BitConverter.ToUInt32(packet,12);
        bool fireplace=false,kickable=false,torch=false,demonFace=false,truthChest=false,blockner=false,bigShotgun=false,crest=false,ratTrapdoor=false,hanging=false;
        TorchEvent torchValue=new TorchEvent(); DemonFaceWaterEvent water=new DemonFaceWaterEvent(); uint bigShotgunBinding=0;
        $admit
    EtgMultiplayerPlugin client; byte[] publication,ack; int publications,errors;
    void BroadcastWorldPacket(byte[] packet) {
        publications++; cachedBraziers.Step("publish"); publication=packet; cachedBraziers.Step("sent");
    }
    void SendWorldPacket(byte[] packet,PeerHandle source) {
        if (packet[4]!=MsgEnvironmentAck || BitConverter.ToInt32(packet,12)!=501) throw new Exception("invalid ACK");
        ack=packet; client.HandleEnvironmentAck(packet);
    }
    void LogBoth(string text) { if (text.Contains("failed")) errors++; }
    static int failures;
    string label;
    void Check(bool ok,string reason) { if (!ok) { failures++; Console.WriteLine("FAIL "+label+" "+reason); } }
    void QueueTrap(uint txn,byte action) {
        var packet=client.BuildEnvironmentTrapRequestPacket(501,new Vector2(),txn,action);
        client.environmentState.pendingEnvironmentRequests.Add(txn,new ClientEnvironmentRequest { id=501,txn=txn,packet=packet });
        int queued=environmentState.pendingHostEnvironmentCount;
        long sent=environmentState.environmentAcksSent;
        AdmitTrap(packet,peer); AdmitTrap(packet,peer);
        Check(ack[6]==EnvironmentAckBusy && client.environmentState.pendingEnvironmentRequests.ContainsKey(txn)
            && environmentState.pendingHostEnvironmentCount==queued+1 && environmentState.environmentAcksSent==sent+1,"in-flight duplicate");
    }
    void ApplyNext(uint txn) {
        long consumed=client.environmentState.environmentRequestAcks, sent=environmentState.environmentAcksSent;
        var queue=HostEnvironmentQueueFor(peer);
        var request=queue.requests.Dequeue();
        int remaining=queue.requests.Count;
        peer.environmentInFlight--;
        environmentState.replayQueue.HostRequestDequeued(1);
        Check(request.txn==txn,"wrong transaction order");
        Check(TryApplyQueuedEnvironmentTrapRequest(request,peer.environmentLedger) && environmentState.resolvingEnvironmentTrap==null,"queue completion");
        Check(request.trapAck==EnvironmentAckApplied && peer.environmentLedger.StatusOf(txn)==EnvironmentAckApplied && ack[6]==EnvironmentAckApplied && environmentState.environmentAcksSent==sent+1,"single Applied");
        AdmitTrap(request.packet,peer); client.HandleEnvironmentAck(ack);
        Check(ack[6]==EnvironmentAckApplied && environmentState.environmentAcksSent==sent+2 && queue.requests.Count==remaining
            && environmentState.pendingHostEnvironmentCount==remaining && peer.environmentInFlight==remaining
            && client.environmentState.pendingEnvironmentRequests.Count==remaining && !client.environmentState.pendingEnvironmentRequests.ContainsKey(txn)
            && client.environmentState.environmentRequestAcks==consumed+1 && client.environmentState.environmentRequestUnknown==0,"duplicate ACK consumed twice or rejected");
    }
    void BreakBeforeFlip(byte action,bool queuedTogether) {
        label="break before flip action="+action+" queuedTogether="+queuedTogether;
        remotePlayers.Add(1,peer);
        client=new EtgMultiplayerPlugin { IsClient=true,hosting=false };
        var brazier=BrazierController.active=cachedBraziers=new BrazierController();
        QueueTrap(2,BrazierActionBreak);
        if (queuedTogether) QueueTrap(1,action);
        ApplyNext(2);
        Check(!brazier.enabled && !brazier.m_flipped && publications==1 && publication[26]==BrazierActionBreak,"break did not commit");
        int steps=brazier.steps.Count;
        if (!queuedTogether) QueueTrap(1,action);
        ApplyNext(1);
        var state=environmentState.environmentStates[501];
        Check(!brazier.m_flipped && brazier.steps.Count==steps && errors==0 && publications==1 && publication[26]==BrazierActionBreak
            && state.terminalTrigger && state.switchDirection==BrazierActionBreak && state.revision==1 && environmentState.pendingHostEnvironmentCount==0,
            "steps="+String.Join(",",brazier.steps.ToArray())+" publications="+publications+" action="+state.switchDirection+" revision="+state.revision);
    }
    void FlipBeforeBreak() {
        Exercise("success",BrazierActionFlipNorth);
        label="break after flip";
        QueueTrap(3,BrazierActionBreak);
        ApplyNext(3);
        var state=environmentState.environmentStates[501];
        Check(!cachedBraziers.enabled && state.terminalTrigger && state.revision==2 && state.switchDirection==BrazierActionBreak
            && publications==2 && publication[26]==BrazierActionBreak && errors==0,"flipped brazier did not break");
    }
    void Exercise(string fault,byte action) {
        label=fault+" action="+action; remotePlayers.Add(1,peer); client=new EtgMultiplayerPlugin { IsClient=true,hosting=false };
        var brazier=BrazierController.active=cachedBraziers=new BrazierController { fault=fault };
        QueueTrap(1,action);
        ApplyNext(1);
        bool flipped=fault!="before"; byte expected=fault=="redirect"?BrazierActionFlipWest:action;
        Check(brazier.m_flipped==flipped && errors==(fault=="success"?0:1),"fault point");
        Check(publications==(flipped?1:0),"flipped="+brazier.m_flipped+" publications="+publications+" Applied="+client.environmentState.environmentRequestAcks);
        if (flipped) {
            Vector2 cached=brazier.m_cachedFlipVector;
            Check(EncodeBrazierFlipVector(cached.x,cached.y)==expected,"cached direction");
            EnvironmentState state;
            Check(environmentState.environmentStates.TryGetValue(501,out state) && state.revision==1 && state.switchDirection==expected && !state.terminalTrigger
                && state.lastStatus==(fault=="publish" || fault=="sent"?0:EnvironmentTriggered),"authoritative state");
            Check(fault=="publish"?publication==null:publication!=null && publication[24]==EnvironmentTriggered && publication[25]==EnvironmentTrap
                && publication[26]==expected && BitConverter.ToUInt32(publication,12)==1 && BitConverter.ToUInt32(publication,36)==0,"wire direction");
            int steps=brazier.steps.Count;
            QueueTrap(2,BrazierActionFlipSouth);
            ApplyNext(2);
            Check(brazier.steps.Count==steps,"second transaction repeated effect");
            Check(publications==1,"expected one publication across both transactions");
        } else Check(environmentState.environmentStates.Count==0,"phantom state");
        string[] order={"before","time","deregister","animation","sparks","line","ignite"};
        int stop=Array.IndexOf(order,fault=="redirect"?"animation":fault);
        if (stop<0) stop=order.Length-1;
        int effects=0;
        foreach (string step in brazier.steps) {
            if (step=="publish" || step=="sent") continue;
            Check(effects<=stop && order[effects]==(step=="redirect"?"animation":step),"unexpected or repeated "+step); effects++;
        }
        Check(effects==stop+1,"effect count "+effects);
    }
    void CheckFlipAxis(float dx,float dy,byte expected,float axisX,float axisY) {
        Exercise("success",EncodeBrazierFlipVector(dx,dy));
        label="offset ("+dx+","+dy+")";
        var brazier=cachedBraziers;
        var axis=new Vector2(axisX,axisY);
        var start=brazier.UnitCenter+axis;
        var end=start+axis*brazier.goopLength;
        Check((brazier.lineStart-start).sqrMagnitude==0,"fire line start");
        Check((brazier.lineEnd-end).sqrMagnitude==0,"fire line end");
        Check((brazier.ignition-start).sqrMagnitude==0,"ignition");
        Check(publication[EnvironmentFlipDirectionOffset]==expected,"published direction");
    }
    public static void Run() {
        new EtgMultiplayerPlugin().FlipBeforeBreak();
        // BraveUtility.GetMajorAxis chooses the vertical axis on ties.
        foreach (float dx in new[]{-1f,1f}) {
            new EtgMultiplayerPlugin().CheckFlipAxis(dx,1,BrazierActionFlipNorth,0,1);
            new EtgMultiplayerPlugin().CheckFlipAxis(dx,-1,BrazierActionFlipSouth,0,-1);
        }
        new EtgMultiplayerPlugin().CheckFlipAxis(1,0.99f,BrazierActionFlipEast,1,0);
        new EtgMultiplayerPlugin().CheckFlipAxis(-1,0.99f,BrazierActionFlipWest,-1,0);
        new EtgMultiplayerPlugin().CheckFlipAxis(0.99f,-1,BrazierActionFlipSouth,0,-1);
        foreach (string fault in new[]{"before","time","deregister","animation","redirect","sparks","line","ignite","publish","sent"})
            new EtgMultiplayerPlugin().Exercise(fault,BrazierActionFlipEast);
        foreach (byte action in new[]{BrazierActionFlipNorth,BrazierActionFlipEast,BrazierActionFlipSouth,BrazierActionFlipWest}) {
            new EtgMultiplayerPlugin().Exercise("success",action);
            new EtgMultiplayerPlugin().BreakBeforeFlip(action,false);
            new EtgMultiplayerPlugin().BreakBeforeFlip(action,true);
        }
        if (failures>0) throw new Exception("brazier failures="+failures);
        Console.WriteLine("PASS brazier break before late and queued flips, fire line, ignition, flip faults, cached direction, publication, duplicate transactions and Applied consumption");
    }
}
}
"@
$units = foreach ($file in 'Networking/EnvironmentWire','World/EtgMultiplayerTrapAndFuseRules','Gameplay/ItemsAndOther/Environment/EtgMultiplayerEnvironmentAttributionCore','Gameplay/ItemsAndOther/Economy/EtgMultiplayerTransactionLedger') {
    [IO.File]::ReadAllText((Join-Path $src "$file.cs")) -replace '(?m)^using [^;]+;',''
}
Add-Type -TypeDefinition ((@($fixture) + $units) -join "`n") -CompilerOptions '/langversion:5','/nowarn:0649,0414'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
