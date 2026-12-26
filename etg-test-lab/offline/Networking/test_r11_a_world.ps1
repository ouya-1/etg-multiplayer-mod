#requires -Version 7.0
# C# 5 offline dispatch witness. Compile the real codecs, ledgers, transfer tracker,
# environment admission/drain and receipt handlers. Project only the two relevant
# World routes and SlotAssign branch; game objects, callbacks and transport are stubs.
$ErrorActionPreference = 'Stop'
$repo = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
function Plain([string]$p) {
    for ($item = Get-Item -LiteralPath $p -Force; $null -ne $item;) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse: $p" }
        if ($item.PSIsContainer) { $item = $item.Parent } else { $item = $item.Directory }
    }
}
Plain $PSCommandPath
. (Join-Path $PSScriptRoot '../../support/t3/Session/HighLockSources.ps1') (Join-Path $repo 'src')
$sharedMembers = ${function:Get-T3Members}
function Get-T3Members([string]$Unit, [string]$Ids, [string]$Owner='EtgMultiplayerPlugin') {
    if ($Unit -ceq 'EnvironmentState' -and $Owner -ceq 'EtgMultiplayerEnvironmentState') { $Ids += ' replayQueue' }
    & $sharedMembers $Unit $Ids $Owner
}
. (Join-Path $PSScriptRoot '../../support/t3/World/R11A.ps1')
${function:Get-T3Members} = $sharedMembers
$inputs += 'BigShotgunWire','PacketInput','GoopBaselineReceiptCore','WireSessionAdmissionIdentityCore','SessionAdmissionTransitionsCore',
    'CoopRecoveryInteractionCore','FloorReadyCore','FloorArrivalHandoffCore','MidRunJoinWarpIntentCore','LobbyRules' |
    ForEach-Object { Get-T3Path $_ }
$r11Admission += @(
    Get-T3Members Identity 'wireAdmission wireSessionId'
    Get-T3Members PlayerMeshes 'PlayerMeshIdCursorCore playerMeshIdCursor'
    Get-T3Members Session 'disabledMeshAssignmentWire disabledMeshAssignmentBinding AdmittedMeshAssignment/1'
    Get-T3Members Session sessionAdmission
    Get-T3Members ClientRecoveryGateCore 'clientRecoveryGate clientRecoveryRequired'
    Get-T3Members CoopRecoveryInteractionCore coopRecoveryInteraction
    Get-T3Members LobbyRemoval admissionAttemptId
    Get-T3Members ModNetworkHeartbeat 'HeartbeatIdentityAnnouncementCore heartbeatIdentity'
    Get-T3Members Floors 'floorArrival floorReadyCore'
    Get-T3Members MidRunJoin midRunJoinWarpIntent
    Get-T3Members Blanks 'WorldReplayOriginContextCore worldReplayOrigin'
    Get-T3Members Environment EnvironmentReplaysPerFrame
) -join [Environment]::NewLine
# Keep the actual bridge and moved encoder/identity state machine. Only the
# already-recorded Unity vector, main-menu flag and catalog stamps are inputs.
$r11Port = Get-T3Member SessionAuthorityAccess ParticipantIdentityPort
$r11PortParts = @(foreach ($member in @(
    'owner','ParticipantIdentityPort/1','BuildPacket/4','pickupWireMap','originBindings','wireAdmission',
    'wireSessionId','ResetGoopWireSession/0','ClearGoopState/0','ClearSlotVitalsEquipment/1',
    'teamEntryCommitted','PacketSize','MsgSlotAssign','participantId','boundPort','wireSessionHolders',
    'localIncarnationId','connectionNonce','LogBoth/1')) {
    (Get-T3Node @($r11Port) $member 'EtgMultiplayerPlugin.ParticipantIdentityPort').ToString()
}) -join [Environment]::NewLine
$r11Flow = (Get-T3Members Identity 'IdentityWireBits MsgHello HelloRequesterBoundBlankAck ProtocolRevision
    ReadParticipantId/2 BeginWireSession/1 EnsureWireSession/1 AcceptWireSession/2 BindPeerOrigin/2
    DeriveGuid/1 BuildSlotAssignment/2' ParticipantIdentityFlow) -join [Environment]::NewLine
$cs = @'
using System;
using System.Net;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
namespace UnityEngine { internal struct Vector3 { public float x,y,z; public static Vector3 zero; } }
namespace EtgMultiplayer {
internal sealed class CompatPickupWireMap { public ulong CatalogStamp=97,LayoutStamp=55; }
internal static class Foyer { public static bool DoMainMenu=true; }
'@
$cs += $r11Handle
$cs += "internal static class ParticipantIdentityFlow { $r11Flow }" + [Environment]::NewLine
$cs += 'class FlippableCover {}' + [Environment]::NewLine
$cs += Get-T3Members EnvironmentState EnvironmentReplayQueueCore ''
$cs += 'internal static class HangingInteractionPolicy {' + [Environment]::NewLine +
    (Get-T3Members HangingInteraction RequestStatus HangingInteractionPolicy) + '}' + [Environment]::NewLine
$cs += @'
internal static class BlankEffectProfiles {
    internal static int[] CollectBlankCapabilityIds(object who,out uint r){r=0;return null;}
}
public partial class EtgMultiplayerPlugin {
    const int MaxPeers=3, PacketSize=24, GoopHostRequestSlots=MaxPeers+1;
    const byte MsgSlotAssign=3, MsgGoopBaselineApplied=GoopWire.MsgGoopBaselineApplied,
        MsgActiveItemUse=0x5b, MsgPlayerViewport=0x7b, ProtocolRevision=WireProtocol.Revision;
    const uint Magic=WireProtocol.Magic;
    internal class Peer {
        public PeerHandle handle = new PeerHandle { id=8 };
        public Guid incarnationId=Guid.NewGuid(), participantId=Guid.NewGuid();
        public uint originBinding, connectionGeneration=3;
        public int assignedSlot=1, environmentInFlight;
        public Guid marker77Wire; public uint marker77Binding,marker77Generation; public PeerHandle marker77Handle; public bool associatedMeshes;
        public bool recoveryRequired, hostResumeRequired, checkpointDeflate, playerShotShell, stablePoof;
        public float lastRx;
        public EnvironmentTransactionLedger environmentLedger=new EnvironmentTransactionLedger();
    }
    Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
    PeerHandle manualPeer = new PeerHandle {id=8};
    bool hosting=true,sessionStarted=true;
    bool IsClient { get { return !hosting; } }
    bool HasManualPeer { get { return IsClient; } }
    readonly SessionAuthorityCore sessionAuthority = new SessionAuthorityCore();
    byte mySlot { get { return sessionAuthority.MySlot; } }
    int myFloor=1,hostFloorCounter=1;
    uint sessionEpoch=7, localOriginBinding, connectionNonce;
    uint currentEnvelopeBinding { get { return worldReplayOrigin.EnvelopeBinding; } }
    Guid localIncarnationId, participantId;
    EtgMultiplayerPlugin() { wireAdmission.BeginHost(Guid.NewGuid()); sessionAdmission.BeginAdmissionAttempt(); }
    OriginBindingTable originBindings=new OriginBindingTable();
    Peer Join(uint binding) {
        Peer p=new Peer {originBinding=binding}; peers.Add(p.handle,p); return p;
    }
    Peer FindPeerBySlot(int slot) {
        foreach(Peer p in peers.Values) if(p.assignedSlot==slot) return p;
        return null;
    }
    static class Time { public static float unscaledTime; }
    static class BraveTime { public static float ScaledTimeSinceStartup; }
    struct Vector2 {
        public float x,y;
        public Vector2(float a,float b){ x=a;y=b; }
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
        public float sqrMagnitude {get{return x*x+y*y;}}
    }
    static bool IsFinite(float x) { return !float.IsNaN(x) && !float.IsInfinity(x); }
    void LogBoth(string s) {}
    static void ViewportGateRejected(string a,string b) {}
    static int checks;
    static void Check(bool ok,string s){checks++; if(!ok) throw new Exception(s);}
    static Exception Other(){return new Exception("unrelated dispatch");}

    // SlotAssign. Preserve the actual builder, shape, admission and complete mutation branch.
    CompatPickupWireMap pickupWireMap=new CompatPickupWireMap();
    int boundPort=1;
    long wireSessionHolders;
    uint LocalContentFingerprint(){return 1;}
    bool teamEntryCommitted;
    void ClearSlotVitalsEquipment(int slot){}
    int cleared,reset,barriers,rotated,activeResets;
    void ClearGoopState(){cleared++;}
    void ResetGoopWireSession(){reset++;}
    void RotateLocalIncarnation(string why){rotated++;}
    void ResetRatMazeRecoveryBaseline(){}
    void ClearStatusCrystals(){}
    void ResetRemotePoseState(string reason){}
    void BeginRecoveryBarrier(string reason,int n){barriers++;}
    void ClearLocalActiveItemBinding(int a,int b,bool c,bool d){activeResets++;}
    void RemoveRemotePlayer(int slot){}
    void TryMatchCrossTransportClientJournal(){}
    bool clientHostResumeRequired { get { return coopRecoveryInteraction.HostResumeRequired; } }
    byte lobbyLoadMembers { get { return floorArrival.LobbyMembers; } }
    bool pendingRuleEditMenu,lobbyGameplayBegun;
    uint clientHostResumeCompletedEpoch,clientRecoveryCompletedEpoch;
    class ClientRecoveryJournal {}
    class ClientRecoveryHandshake {}
    class Lobby {public void NoteSessionEstablished(){} public void NoteBaselineInstalled(){}}
    Lobby steamLobby;
    internal sealed class FloorDescriptor { public uint epoch; public int generation; public byte lobbyMembers; public bool restart,resume; }
    FloorDescriptor currentFloorDescriptor,clientFloorWait;
    readonly EtgMultiplayerConnectionStateCore connectionState = new EtgMultiplayerConnectionStateCore();
    int srcMismatch,srcMismatchChunk,poseDropClientNotHost,envelopeOriginRejects;
    // Outbox creation and retry use the real Blank code; capability content and send are inert.
    class GameManager { public static bool HasInstance; public static GameManager Instance; public object PrimaryPlayer; }
    uint blankRequestBinding,blankTransactionCounter;
    Guid blankRequestSession;
    int blankCapabilitySent,blankRequestsSent,blankRequestFailures,blankRequestRetries;
    const float BlankRequestRetryInterval=.4f,BlankRequestDeadline=3;
    byte[] BuildBlankDatagram(Vector2 c,float r,float t,bool s,bool w,bool b,uint txn,bool x,int y,bool z) {
        byte[] p=new byte[52]; ProjectileWire.WriteUInt32(p,24,txn);return p;
    }
    void WriteBlankCapability(byte[] p,uint r,int[] ids){}
    string DescribeBlank(bool a,bool b,bool c){return "";}
    int sends;
    byte[] lastSend;
    void SendWorldPacket(byte[] packet,PeerHandle dest){sends++;lastSend=packet;}
'@
$cs += "internal struct ParticipantIdentityPort { $r11PortParts }" + [Environment]::NewLine
$cs += $r11Admission
$cs += @'
    // TrySendTo stamps the online layout after the ordinary builder runs.
    byte[] OfferSlot(Peer seat) {
        byte[] data=BuildSlotAssignment(seat);
        StampSessionOffer(data);
        return data;
    }
    void Slot(byte[] data,PeerHandle from) {
        if (!from.IsValid || BitConverter.ToUInt32(data,0)!=Magic || !TeamEntryWire.Valid(data,ProtocolRevision)) return;
        byte type=data[4], innerType=type;
'@
$cs += $r11Sender
$cs += 'Peer connection;'
$cs += $r11Connection
$cs += $r11Assign
$cs += @'
    }

    // Unrelated environment kinds cannot succeed in this fixture.
    const byte EnvironmentTruthChestUnsealed=8,EnvironmentCursePot=13,EnvironmentAppliedReceipt=254;
    const byte EnvironmentRoomClearDrop=25;
    void HandleRoomClearDrop(byte[] packet,Peer peer){throw Other();}
    void HandleChestPreviewRequest(byte[] packet,Peer peer){throw Other();}
    const float EnvironmentRequestTotalTimeout=5,FireplacePositionWaitSeconds=1;
    internal class CrestOfferingFrame {public int operation;}
    class CrestOfferingTransaction {}
    Dictionary<int,CrestOfferingTransaction> crestOfferings=new Dictionary<int,CrestOfferingTransaction>();
    void BeginCrestOffering(CrestOfferingTransaction t,int s){throw Other();}
    void RejectCrestOffering(CrestOfferingTransaction t){throw Other();}
    internal class NpcPersonalVariant {public int source;}
    internal struct TorchEvent {public int Slot,Id; public bool Request; public uint Revision; public float X,Y;}
    internal struct DemonFaceWaterEvent {public int Slot,Id; public bool Request; public uint Sequence; public float X,Y;}
    struct CrestDoorEvent {public int Id;public uint Sequence;public float X,Y;}
    struct FireplaceEvent {public int Slot;}
    struct KickableEvent {public int Slot;}
    static class TorchWire {public const byte EnvironmentKind=14;public static TorchEvent Read(byte[] p){throw Other();}}
    static class DemonFaceWaterWire {public const byte EnvironmentKind=15;public static DemonFaceWaterEvent Read(byte[] p){throw Other();}}
    static class RatMazeWire {public const byte EnvironmentKind=20;}
    static class RatTrapdoorWire {public const byte EnvironmentKind=19,State=1;public static int Read(byte[] p){throw Other();}}
    static class NpcBlocknerWire {public const byte EnvironmentKind=17;}
    static class FireplaceWire {public const byte EnvironmentKind=9;
        public static bool TryRead(byte[] p,uint a,byte b,bool c,out FireplaceEvent e){throw Other();}}
    static class KickableWire {public const byte EnvironmentKind=10;
        public static bool TryRead(byte[] p,uint a,byte b,bool c,out KickableEvent e){throw Other();}}
    static class CrestDoorWire {public const byte EnvironmentKind=11,RequestStatus=1;
        public static bool TryReadRequest(byte[] p,uint a,byte b,byte c,out CrestDoorEvent e){throw Other();}}
    bool IsNpcPersonalVariantPacket(byte[] p){return false;}
    void HandleNpcPersonalVariantRequest(byte[] p,Peer c){throw Other();}
    void HandleTerminalReceipt(byte[] p,Peer c){throw Other();}
    void HandleRatMazeInput(byte[] p,Peer c){throw Other();}
    void HandleCursePotRequest(byte[] p,Peer c){throw Other();}
    bool IsEnvironmentDirection(byte a){throw Other();}
    bool EnvironmentRequestAnswersWithoutWork(int a,byte b){throw Other();}
    byte ReplyEnvironmentTerminalState(int a,uint b,PeerHandle h){throw Other();}
    byte ApplyTruthChestRequest(int a){throw Other();}
    byte ApplyRatTrapdoorRequest(int a){throw Other();}
    byte ApplyNpcBlocknerRequest(byte[] a,int b){throw Other();}
    byte ApplyFireplaceRequest(byte[] a,int b,bool c){throw Other();}
    byte ApplyKickableRequest(byte[] a,int b){throw Other();}
    byte ApplyTorchRequest(TorchEvent t){throw Other();}
    byte ApplyDemonFaceWaterRequest(DemonFaceWaterEvent t){throw Other();}
    byte ApplyHangingInteractionRequest(byte[] a,int b){throw Other();}
    byte ApplyNpcPersonalVariant(NpcPersonalVariant a,Guid b){throw Other();}
    bool TryApplyQueuedEnvironmentTrapRequest(PendingEnvironmentRequest r,EnvironmentTransactionLedger l){throw Other();}
    byte ApplyEnvironmentRequest(byte[] a,int b,uint c,PeerHandle d){throw Other();}
    System.Diagnostics.Stopwatch profileClock=new System.Diagnostics.Stopwatch();
    static double ProfileSeconds(long t){return 0;}
    void PerfDeferredWork(double t,string s){}
    void PerfBusinessApplied(float t,string s){}
    int acks,answer;
    void SendEnvironmentAck(PeerHandle source,byte status,uint txn,int id,float applied){acks++;answer=status;}
    readonly EnvironmentFixture environmentState = new EnvironmentFixture();
    readonly GoopFixture goopState = new GoopFixture();
    class Transform {}
    int destroyed;
    void DestroyBigShotgunSnapshot(Transform copy){destroyed++;}
    class BigShotgunController {public string[] TargetEnemies={"enemy"};}
    class Gun {
        BigShotgunController controller=new BigShotgunController();
        public T GetComponent<T>() where T:class {return controller as T;}
    }
    static class PickupObjectDatabase {static Gun item=new Gun();public static Gun GetById(int id){return item;}}
    class RoomHandler {public Area area=new Area();}
    class Area {public Vector2 basePosition;}
    class AIActor {public string EnemyGuid="enemy";public RoomHandler ParentRoom=new RoomHandler();public Vector2 CenterPosition;}
    class EnemyState {public int floor=1;public AIActor actor=new AIActor();}
    Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
    int applied;
    Action onApply;
    void EraseBigShotgunEnemy(AIActor a,bool b,int slot){applied++;if(onApply!=null) onApply();}
'@
$cs += Get-T3Members ChestPreview EnvironmentChestPreview
$cs += $r11Environment
$cs += @'
    BaselineTransferTracker baselineTransfers=new BaselineTransferTracker(new FrameWorkGovernor());
    long goopBaselineRetiredReports,goopBaselineShapeRejects,goopBaselineVerifiedReports,goopBaselineHalfReadyRejects;
    List<byte[]> goopBaselineLastDatagrams=new List<byte[]>();
    uint goopBaselineLastId;
'@
$cs += $r11Goop
$cs += @'
    // Full envelope dispatch, no actual I/O. Receive validates only the two tested shapes.
    const byte MsgVitalsReport=0, MsgVitalsSnapshot=0, MsgBossState=0, MsgRoomState=0, MsgBlankAck=0x84,
        MsgSpectrePhase=0, MsgRunStats=0, MsgCorpseState=0, MsgCorpseRemove=0, MsgCorpseKick=0,
        MsgCorpseBlastFx=0, MsgSuperhotReport=0, MsgSuperhotState=0, MsgEnemyHitAck=0, MsgEnemyRequest=0x14,
        MsgPlayerShotEnds=0, MsgEnemyStatus=0, MsgPlayerState=0, MsgEnemyDeath=0, MsgEnemyRemove=0,
        MsgGoopChunk=0, MsgGoopBaselineBegin=0, MsgGoopBaselineEnd=0, MsgGoopOps=0;
    class Inert {public const byte Message=0;}
    class EnemyHealthWire:Inert{} class EnemyFormWire:Inert{} class EnemyVfxWire:Inert{}
    class EnemySubPartsWire:Inert{} class EnemyChildAnimWire:Inert{} class EnemyChildAnimatorWire:Inert{}
    class EnemyChildAnimationWire:Inert{} class EnemyChildPoseWire:Inert{}
    long envelopeSessionRejects,envChunkEpochRejectsEver,envBeginEpochRejectsEver,envEndEpochRejectsEver,
        envDeathEpochRejectsEver,envRemoveEpochRejectsEver,envSessionGoopOpRejects,wireSessionRejects,
        envChunkWireRejectsEver,envBeginWireRejectsEver,envEndWireRejectsEver,envelopeFloorRejects,envFloorRejectsChunk,
        envChunkFloorRejectsEver,envBeginFloorRejectsEver,envEndFloorRejectsEver,envFloorGoopOpRejects,
        envSrcMismatch,envSrcMismatchChunk,envChunkToDispatch;
    enum FloorPacketTraceGate {Epoch,Wire,Floor,PoseRoute,Source,Dispatch}
    void TraceFloorTransitionPacket(byte op,FloorPacketTraceGate g){}
    void ApplyEnvelopedRemotePose(byte[] p,PeerHandle h,WireEnvelope e){throw Other();}
    void DispatchStateCoalescedBatch(byte[] p,PeerHandle h,bool c,int n){throw Other();}
    void DispatchClientWorldPacket(byte[] p,PeerHandle h){throw Other();}
    class Ready {public bool ready=true; public string StageName; public bool AllowGameplayRequest(){return ready;}}
    Ready recoveryReadiness=new Ready();
    void Receive(byte[] data,PeerHandle from){
        WireEnvelope e;string error;
        if(!EnvelopeCodec.TryRead(data,data.Length,out e,out error)) throw Other();
        if(data[e.InnerOffset+4]==MsgEnvironmentState) {
            if(!ValidBigShotgunRequestSlice(new PacketSlice(data,e.InnerOffset,e.InnerLength),ProtocolRevision)) return;
        } else {
            uint id,hash;ushort floor;int cells;GoopWireError why;
            if(!GoopWire.ValidateBaselineAppliedRange(data,e.InnerOffset,e.InnerLength,ProtocolRevision,
                out id,out floor,out cells,out hash,out why))return;
        }
        DispatchWorldEnvelope(data,from,e,null,0);
    }
'@
$cs += [IO.File]::ReadAllText("$PSScriptRoot/fixtures/WorldUnrelatedDelivery.cs.inc")
$cs += $r11World
$cs += @'
    }
    const uint A=2u,B=0x80000005u,C=0xfffffffdu;
    static byte[] ActionPacket(uint txn,int id,byte slot){
        byte[] p=new byte[EnvironmentPacketSize];
        ProjectileWire.WriteUInt32(p,0,Magic);
        p[4]=MsgEnvironmentState;p[5]=slot;p[7]=ProtocolRevision;
        ProjectileWire.WriteUInt32(p,8,(uint)id);ProjectileWire.WriteUInt32(p,12,txn);
        p[24]=EnvironmentTrapRequest;p[25]=BigShotgunEnvironmentKind;ProjectileWire.WriteSingle(p,36,2f);
        Check(ValidBigShotgunRequest(p,ProtocolRevision),"invalid request setup");
        return p;
    }
    byte[] Wrap(byte[] packet,uint binding){
        return EnvelopeCodec.Write(packet,WireProtocol.ScopeFloor,1,sessionEpoch,wireSessionId,binding);
    }
    static void EnvironmentCase(){
        EtgMultiplayerPlugin h=new EtgMultiplayerPlugin();Peer p=h.Join(B);
        h.enemyStates[0]=new EnemyState();
        byte[] request=ActionPacket(41,0,1),live=h.Wrap(request,B),old=h.Wrap(request,A);
        h.Receive(old,p.handle);h.Receive(h.Wrap(request,0),p.handle);
        h.Receive(h.Wrap(ActionPacket(41,0,2),B),p.handle);
        h.TickHostEnvironmentRequests();
        Check(h.applied==0 && h.acks==0 && p.environmentLedger.Count==0 && p.environmentInFlight==0
            && h.environmentState.pendingHostEnvironmentCount==0,"old first arrival or wrong slot reached admission");
        h.Receive(live,p.handle);
        PendingEnvironmentRequest q=h.environmentState.pendingHostEnvironmentRequests[0].requests.Peek();
        Check(q.bigShotgunBinding==B && q.connectionGeneration==p.connectionGeneration &&
            p.environmentLedger.StatusOf(41)==EnvironmentAckBusy && p.environmentInFlight==1,"admission capture");
        h.Receive(old,p.handle);
        Check(h.acks==0 && h.environmentState.environmentRequestDuplicates==0,"old duplicate queried current ledger");
        h.Receive(live,p.handle);
        Check(h.acks==1 && h.answer==EnvironmentAckBusy && h.environmentState.pendingHostEnvironmentCount==1,"valid duplicate");
        h.Receive(h.Wrap(ActionPacket(42,1,1),A),p.handle); // intervening borrowed buffer
        h.TickHostEnvironmentRequests();
        Check(h.applied==1 && h.bigShotgunConsumedEnemies.Contains(0) && p.environmentInFlight==0
            && p.environmentLedger.StatusOf(41)==EnvironmentAckApplied && h.acks==2,"valid queued action");
        h.Receive(live,p.handle);h.TickHostEnvironmentRequests();
        Check(h.acks==3 && h.answer==EnvironmentAckApplied && h.applied==1,"duplicate applied twice");
        for(int mode=0;mode<5;mode++){
            h=new EtgMultiplayerPlugin();p=h.Join(A);h.enemyStates[0]=new EnemyState();
            h.Receive(h.Wrap(request,A),p.handle);
            p.environmentLedger.Clear();p.environmentLedger.Admit(41,EnvironmentAckTerminal);p.environmentInFlight=9;
            if(mode==0)p.originBinding=B; // retained Peer, same handle/slot/generation
            if(mode==1)p.connectionGeneration++;
            if(mode==2)p.assignedSlot=2;
            if(mode==3)h.peers.Remove(p.handle);
            if(mode==4)h.peers[p.handle]=new Peer {originBinding=A};
            h.TickHostEnvironmentRequests();
            Check(h.applied==0 && h.acks==0 && h.environmentState.environmentRequestsStale==1 && h.environmentState.pendingHostEnvironmentCount==0
                && p.environmentLedger.StatusOf(41)==EnvironmentAckTerminal && p.environmentInFlight==9,
                "deferred owner changed: "+mode);
        }
        h=new EtgMultiplayerPlugin();p=h.Join(A);h.enemyStates[0]=new EnemyState();
        h.Receive(h.Wrap(request,A),p.handle);
        h.onApply=delegate {p.originBinding=B;p.environmentLedger.Clear();p.environmentLedger.Admit(41,EnvironmentAckTerminal);};
        h.TickHostEnvironmentRequests();
        Check(h.applied==1 && h.acks==0 && p.environmentLedger.StatusOf(41)==EnvironmentAckTerminal,"callback rebind");
    }
    static void AssignmentCase(){
        EtgMultiplayerPlugin h=new EtgMultiplayerPlugin(),c=new EtgMultiplayerPlugin {hosting=false};
        Peer seat=h.Join(A);c.participantId=seat.participantId;PeerHandle from=seat.handle;
        byte[] old=h.OfferSlot(seat);
        c.Slot(h.BuildSlotAssignment(seat),from);
        Check(c.mySlot==0 && c.peers.Count==0 && c.assignedAdmissionAttempt==Guid.Empty,"unstamped layout pin");
        Check(old.Length==68 && TeamEntryWire.Valid(old,ProtocolRevision),"C402 layout");
        c.Slot(old,new PeerHandle{id=9});
        Check(c.mySlot==0 && c.peers.Count==0 && c.assignedAdmissionAttempt==Guid.Empty,"wrong endpoint pin");
        byte[] wrong=(byte[])old.Clone();wrong[8]^=1;c.Slot(wrong,from);
        wrong=(byte[])old.Clone();wrong[52]^=1;c.Slot(wrong,from);
        Check(c.mySlot==0 && c.peers.Count==0 && c.assignedAdmissionAttempt==Guid.Empty,"wrong participant/catalog pin");
        c.Slot(old,from);
        Check(c.mySlot==1 && c.localOriginBinding==A && c.wireSessionId==h.wireSessionId && c.barriers==1,"initial assignment");
        c.BeginBlankRequest(new Vector2(),1,1,false,true,true);
        c.pendingBigShotgun[4]=new PendingBigShotgun {Enemy=2,Copy=new Transform()};
        c.pendingBigShotgun[5]=new PendingBigShotgun {Enemy=3,Copy=new Transform()};
        c.bigShotgunClientTargets.Add(2);c.bigShotgunClientTargets.Add(3);c.bigShotgunClientTargets.Add(7);
        c.environmentState.pendingEnvironmentRequests.Add(4,new ClientEnvironmentRequest());
        c.environmentState.pendingEnvironmentRequests.Add(8,new ClientEnvironmentRequest());
        c.environmentState.pendingEnvironmentSends.Add(ActionPacket(5,3,1));
        c.environmentState.pendingEnvironmentSends.Add(new byte[40]);
        c.pendingGoopBaselineRefuseId=5;
        c.sessionAuthority.ReleaseSlot();c.sessionAdmission.BeginAdmissionAttempt();
        c.Slot(old,from);
        Check(c.mySlot==0 && c.blankPendingRequests.Count==1 && c.pendingBigShotgun.Count==2,"retired attempt replayed");
        seat.originBinding=B;seat.stablePoof=true;
        byte[] live=h.OfferSlot(seat);c.Slot(live,from);
        Check(c.mySlot==1 && c.localOriginBinding==B && c.barriers==2 && c.blankPendingRequests.Count==0 &&
            c.blankTransactionCounter==0 && c.pendingGoopBaselineRefuseId==0,"legitimate same-session rebind");
        Check(c.pendingBigShotgun.Count==0 && c.destroyed==2 && c.environmentState.pendingEnvironmentRequests.Count==1 &&
            c.environmentState.pendingEnvironmentRequests.ContainsKey(8) && c.environmentState.pendingEnvironmentSends.Count==1 &&
            c.environmentState.pendingEnvironmentSends[0][25]==0 && c.bigShotgunClientTargets.SetEquals(new int[]{7}),"old retry ownership");
        c.BeginBlankRequest(new Vector2(),1,1,false,true,true);
        PendingBlankRequest token=c.blankPendingRequests[1];
        c.connectionState.SetSinceLastRx(3);c.peers[from].lastRx=3;c.pendingGoopBaselineRefuseId=6;
        byte[] foreign=(byte[])live.Clone(); Guid.NewGuid().ToByteArray().CopyTo(foreign,24);
        byte[] wrongSlot=(byte[])live.Clone();wrongSlot[5]=2;
        c.Slot(old,from);c.Slot(foreign,from);c.Slot(wrongSlot,from);
        Check(c.connectionState.SinceLastRx==3 && c.peers[from].lastRx==3 && c.peers[from].stablePoof && c.mySlot==1 &&
            c.pendingGoopBaselineRefuseId==6 && c.localOriginBinding==B && c.wireSessionId==h.wireSessionId &&
            c.barriers==2 && c.activeResets==2 && c.cleared==1 && c.reset==1,"stale assignment mutated state");
        c.Slot(live,from);
        Check(c.connectionState.SinceLastRx==0 && c.blankTransactionCounter==1 && c.blankPendingRequests[1]==token &&
            c.lastBlankRequestPacket==token.packet && token.binding==B && c.pendingGoopBaselineRefuseId==6,"duplicate reset");
        Time.unscaledTime=token.nextRetryAt;c.TickBlankRequests();
        Check(c.blankRequestRetries==1 && c.lastSend==token.packet && token.attempts==2,"new Blank cannot retry");
        seat.originBinding=C;c.Slot(h.OfferSlot(seat),from);
        Check(c.localOriginBinding==C && c.barriers==3 && c.blankPendingRequests.Count==0,"host-only forward rebind");
        c.sessionAuthority.ReleaseSlot();c.sessionAdmission.BeginAdmissionAttempt();Guid previous=h.wireSessionId;
        h.wireAdmission.BeginHost(Guid.NewGuid());seat.originBinding=1;c.Slot(h.OfferSlot(seat),from);
        Check(c.wireSessionId==h.wireSessionId && c.localOriginBinding==1 && c.cleared==2,"new attempt/new wire");
        c.BeginBlankRequest(new Vector2(),1,1,false,true,true);c.Slot(live,from);
        Check(c.wireSessionId!=previous && c.cleared==2 && c.blankPendingRequests.Count==1,"old wire rollback");
        c.sessionAuthority.ReleaseSlot();c.sessionAdmission.BeginAdmissionAttempt();
        c.Slot(live,from);
        Check(c.mySlot==0 && c.wireSessionId==h.wireSessionId && c.cleared==2 &&
            c.blankPendingRequests.Count==1,"retired wire won the next reconnect");
        seat.originBinding=2;c.Slot(h.OfferSlot(seat),from);
        Check(c.mySlot==1 && c.localOriginBinding==2 && c.cleared==2 && c.barriers==5,"current reconnect lost");
    }
    const uint Id=41,Hash=0xa1547021;
    void Offer(Peer p,bool finish) {
        if(goopBaselineLastDatagrams.Count==0) {
            goopBaselineLastDatagrams.Add(GoopWire.BuildBaselineBegin(Id,123,0,9,0,ProtocolRevision,700));
            goopBaselineLastDatagrams.Add(GoopWire.BuildBaselineEnd(Id,Hash,ProtocolRevision));
            goopBaselineLastId=Id;
        }
        RememberSentBaselineAggregate(Id,Hash);
        int slot=p.assignedSlot;
        goopChargeRepairs[slot]=new GoopChargeRepair {peer=p,incarnation=p.incarnationId,floor=1,through=500,until=120};
        Check(baselineTransfers.TryOpen(p.handle,slot,Id,1,goopBaselineLastDatagrams,1,36),"open cached baseline");
        NoteGoopChargeTransfer(p,Id,goopBaselineLastDatagrams);
        baselineTransfers.NoteAccepted(slot,2);
        if(finish)baselineTransfers.NoteAccepted(slot,3);
        Check(baselineTransfers.IsUnconfirmed(slot)==finish && goopState.goopLiveCoverage[slot].offeredCut==700
            && goopChargeRepairs[slot].offered==Id,"offer shape");
    }
    static void GoopCase(){
        EtgMultiplayerPlugin h=new EtgMultiplayerPlugin();Peer p=h.Join(A);
        byte[] applied=GoopWire.BuildBaselineApplied(Id,1,0,Hash,ProtocolRevision);
        byte[] refused=GoopWire.BuildBaselineRefused(Id,1,Hash,ProtocolRevision);
        byte[] old=h.Wrap(applied,A),oldRefused=h.Wrap(refused,A);
        h.Offer(p,true); h.baselineTransfers.AbandonPeer(p.handle);
        p.originBinding=B;p.incarnationId=Guid.NewGuid();p.recoveryRequired=true;h.recoveryReadiness.ready=false;
        h.Offer(p,true);p.lastRx=4;
        h.Receive(old,p.handle);h.Receive(oldRefused,p.handle);
        h.Receive(h.Wrap(applied,0),p.handle);h.Receive(h.Wrap(refused,0),p.handle);
        Check(h.baselineTransfers.IsUnconfirmed(1) && h.goopState.goopLiveCoverage[1].confirmed==0 &&
            h.goopChargeRepairs[1]!=null && h.goopBaselineAppliedReports==0 && h.goopBaselineRefusedReports==0 &&
            p.lastRx==4 && h.baselineTransfers.SnapshotBytes>0,"retired receipt granted credit or refused");
        h.Receive(h.Wrap(GoopWire.BuildBaselineApplied(Id,1,0,Hash+1,ProtocolRevision),B),p.handle);
        h.Receive(h.Wrap(GoopWire.BuildBaselineApplied(Id,2,0,Hash,ProtocolRevision),B),p.handle);
        h.Receive(h.Wrap(GoopWire.BuildBaselineRefused(Id+1,1,Hash,ProtocolRevision),B),p.handle);
        Check(h.baselineTransfers.IsUnconfirmed(1) && h.goopState.goopLiveCoverage[1].confirmed==0,"wrong aggregate/floor/id");
        h.Receive(h.Wrap(applied,B),p.handle);
        Check(h.baselineTransfers.ActiveCount==0 && h.goopState.goopLiveCoverage[1].confirmed==700 && h.goopChargeRepairs[1]==null
            && h.goopBaselineRetiredReports==1 && h.baselineTransfers.AppliedReports==1,"current receipt during recovery");
        p.originBinding=C;p.incarnationId=Guid.NewGuid();h.Offer(p,false);
        h.Receive(h.Wrap(applied,C),p.handle);h.Receive(h.Wrap(refused,B),p.handle);
        Check(h.baselineTransfers.ActiveCount==1 && h.goopState.goopLiveCoverage[1].confirmed==0 &&
            h.goopChargeRepairs[1]!=null,"unfinished or stale refusal retired");
        h.Receive(h.Wrap(refused,C),p.handle);
        Check(h.baselineTransfers.ActiveCount==0 && h.baselineTransfers.SnapshotBytes==0 &&
            h.goopBaselineRetiredRefusals==1 && h.baselineTransfers.RefusedReports==1 &&
            h.goopState.goopLiveCoverage[1].confirmed==0 && h.goopChargeRepairs[1]!=null,"current refusal credited installation");
    }
    // Includes decode and real dispatch for stale/duplicate world traffic, plus
    // validated, already-owned SlotAssign buffers. New requests allocate their
    // owned records and packet clones outside this loop, as does transfer setup.
    static long Warm(){
        EtgMultiplayerPlugin h=new EtgMultiplayerPlugin(),c=new EtgMultiplayerPlugin{hosting=false};
        Peer p=h.Join(A);PeerHandle from=p.handle;c.participantId=p.participantId;
        byte[] a=h.OfferSlot(p);
        p.originBinding=B;
        byte[] b=h.OfferSlot(p),foreign=(byte[])b.Clone();
        Guid.NewGuid().ToByteArray().CopyTo(foreign,24);
        c.Slot(b,from);c.BeginBlankRequest(new Vector2(),1,1,false,true,true);
        byte[] action=ActionPacket(1,0,1),old=h.Wrap(action,A),live=h.Wrap(action,B);
        h.enemyStates[0]=new EnemyState();h.Receive(live,from);h.TickHostEnvironmentRequests();
        h.Offer(p,true);
        byte[] applied=h.Wrap(GoopWire.BuildBaselineApplied(Id,1,0,Hash,ProtocolRevision),A);
        byte[] refused=h.Wrap(GoopWire.BuildBaselineRefused(Id,1,Hash,ProtocolRevision),A);
        byte[] mismatch=h.Wrap(GoopWire.BuildBaselineApplied(Id,1,0,Hash+1,ProtocolRevision),B);
        long delta=-1;
        for(int pass=0;pass<2;pass++) {
            int n=pass==0?1024:8192;
            int before=h.acks;
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<n;i++){
                c.Slot(a,from);c.Slot(foreign,from);c.Slot(b,from);
                h.Receive(old,from);h.Receive(live,from);
                h.Receive(applied,from);h.Receive(refused,from);h.Receive(mismatch,from);
            }
            delta=GC.GetAllocatedBytesForCurrentThread()-start;
            Check(h.acks-before==n && h.applied==1 && h.environmentState.pendingHostEnvironmentCount==0 &&
                h.baselineTransfers.IsUnconfirmed(1) && h.goopState.goopLiveCoverage[1].confirmed==0 &&
                c.blankPendingRequests.Count==1 && c.barriers==1 && c.localOriginBinding==B,"warm traffic state");
        }
        Check(delta==0,"allocated bytes "+delta);
        return delta;
    }
    public static int Main(){
        try {
            Check(ProtocolRevision==255,"wire");
            EnvironmentCase();AssignmentCase();GoopCase();long bytes=Warm();
            Console.WriteLine("R11A checks={0} failures=0 warm=8192 allocatedBytes={1} wire=255 slotBytes=68 nativeUnityExecution=false network=false",checks,bytes);
            return 0;
        } catch(Exception e){Console.Error.WriteLine("R11A checks={0} failures=1: {1}",checks,e);return 1;}
    }
}}
'@
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$work = Join-Path $env:TEMP ('.r11-a-' + [Guid]::NewGuid().ToString('N'))
$src = Join-Path $work 'Fixture.cs'
$exe = Join-Path $work 'Fixture.exe'
$oldTemp,$oldTmp = $env:TEMP,$env:TMP
$null = New-Item -ItemType Directory -Path $work
try {
    Plain $work
    $env:TEMP = $env:TMP = $work
    [IO.File]::WriteAllText($src,$cs)
    & "$fw\csc.exe" /nologo /noconfig /langversion:5 /optimize+ /codepage:65001 '/nowarn:0649,0414,0169' "/r:$fw\System.dll" "/r:$fw\System.Core.dll" "/out:$exe" $src @inputs
    if ($LASTEXITCODE) { throw "C# 5 compilation: $LASTEXITCODE" }
    Plain $exe
    & $exe
    if ($LASTEXITCODE) { throw "R11A regression: $LASTEXITCODE" }
} finally {
    $env:TEMP,$env:TMP = $oldTemp,$oldTmp
    Plain $work
    foreach ($path in @($exe,$src)) {
        if (Test-Path -LiteralPath $path) { Plain $path; [IO.File]::Delete($path) }
    }
    [IO.Directory]::Delete($work,$false)
}
