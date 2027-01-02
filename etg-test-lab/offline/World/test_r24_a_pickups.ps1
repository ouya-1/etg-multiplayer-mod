#requires -Version 7.0
# Offline C# 5: production receipt/seat handlers, audio transport, delivery and playback.
# Unity, Wwise, world dispatch, inventory creation, unrelated session services and sockets are stand-ins.
param([switch]$ProjectionOnly)
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
function Plain([string]$path) {
    $item = Get-Item -Force -LiteralPath $path
    if ($item.LinkType -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Linked path: $path" }
}
for ($dir = [IO.DirectoryInfo]$root; $dir; $dir = $dir.Parent) { Plain $dir.FullName }
Plain $PSScriptRoot
Plain $PSCommandPath
Plain (Join-Path $root 'src')
. (Join-Path $PSScriptRoot '../Gameplay/helpers/GameplayOfflineCompilation.ps1')
. (Join-Path $PSScriptRoot '../../support/t3/Session/HighLockSources.ps1') (Join-Path $root 'src')
# Resolve the two moved capture fields through their single product owner; all
# other identifiers in the shared receipt/audio manifest must still match.
$r24GetMembers = ${function:Get-T3Members}
function Get-T3Members([string]$Unit,[string]$Ids,[string]$Owner='EtgMultiplayerPlugin') {
    if ($Unit -eq 'AuthoredAudioCapture') {
        $Ids = $Ids -creplace '\bauthoredAudioPostsInFlight\s+authoredAudioSequence\b','AuthoredAudioPostScopeCore authoredAudioPostScope'
    }
    & $r24GetMembers $Unit $Ids $Owner
}
. (Join-Path $PSScriptRoot '../../support/t3/Loot/R24A.ps1')

$cs = @'
using System;
using System.IO;
using System.Collections.Generic;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using A = EtgMultiplayer.AuthoredAudioDeliveryWire;
class Health {public bool IsDead;}
class AIActor {public object CompanionOwner;public Health healthHaver;public string EnemySwitchState;}
static class Foyer {public static bool DoMainMenu;}
// Transport is only an inert boundary; no framework transport is created.
namespace EtgMultiplayer {
    interface ITransport {}
    class CompositeHostTransport : ITransport {public void ForgetPeer(PeerHandle h){}}
}
namespace Dungeonator {static class Dungeon {public static bool IsGenerating;}}
namespace UnityEngine {
    public class Object { public static void Destroy(Object value){} public static void Destroy(Object value,float delay){} }
    public class Component : Object { public GameObject gameObject; }
    public class Transform { public Vector3 position; }
    public class Renderer { public bool enabled; }
    public class GameObject : Object {
        public string name;
        public int posts, stops;
        public object component;
        public Transform transform=new Transform();
        public GameObject(string n=""){name=n;}
        public void AddComponent<T>() where T:new(){component=new T();}
        public T GetComponent<T>() where T:class {return component as T;}
        public T[] GetComponentsInChildren<T>(bool all){return new T[0];}
        public static GameObject FindGameObjectWithTag(string tag){return null;}
        public void SetActive(bool value){}
    }
    public struct Vector3 {
        public float x,y,z; public static Vector3 zero;
        public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
    }
    public struct Vector2 {public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;}}
    static class Time {public static float realtimeSinceStartup,unscaledTime; public static int frameCount;}
    static class Mathf {public static int FloorToInt(float v){return (int)Math.Floor(v);}}
}
namespace EtgMultiplayer {
    class AkGameObj {}
    enum AKRESULT { AK_Success }
    static class AkSoundEngine {
        public static void StopPlayingID(uint id){throw new InvalidOperationException("unexpected projectile playback");}
        public static void StopAll(GameObject go){go.stops++;}
        public static uint PostEvent(string name,GameObject go){go.posts++;return 1;}
        public static AKRESULT SetSwitch(string group,string value,GameObject go){return AKRESULT.AK_Success;}
        public static AKRESULT RegisterGameObj(GameObject go){return AKRESULT.AK_Success;}
        public static AKRESULT UnregisterGameObj(GameObject go){return AKRESULT.AK_Success;}
        public static AKRESULT SetObjectPosition(GameObject go,float x,float y,float z,float a,float b,float c,float d,float e,float f){return AKRESULT.AK_Success;}
        public static AKRESULT GetPlayingIDsFromGameObject(GameObject go,ref uint n,object ids){return AKRESULT.AK_Success;}
    }
    class PickupObject : Component {public bool enabled,CanBeSold,IgnoredByRat,ClearIgnoredByRatFlagOnPickup;}
    class HealthPickup : PickupObject {}
    class Gun : PickupObject {public int PickupObjectId=15; public PlayerController CurrentOwner; public void GetRidOfMinimapIcon(){}}
    class MetronomeItem : PickupObject {public void MidGameSerialize(List<object> list){} public void MidGameDeserialize(List<object> list){}}
    class PlayerController : Component {public Gun CurrentGun;}
    class DebrisObject : Component {} class RewardPedestal {} class RainbowLootGroup {}
    class SellCellController {public void AttemptSellItem(PickupObject p){}}
    enum CellType { FLOOR, PIT }
    class DungeonData {
        public CellType type; public bool fallingPrevented;
        public bool CheckInBoundsAndValid(int x,int y){return true;}
        public DungeonData this[int x,int y] {get{return this;}}
    }
    class GameManager : Component {
        public static bool HasInstance=true;
        public bool IsLoadingLevel;
        public static GameManager Instance=new GameManager{gameObject=new GameObject()};
        public GameManager Dungeon {get{return this;}}
        public DungeonData data=new DungeonData();
        public PlayerController PrimaryPlayer=new PlayerController{gameObject=new GameObject()};
    }
    class PickupObjectDatabase {
        static PickupObject life=new HealthPickup(), item=new Gun();
        public static PickupObject GetById(int id){return id==73?life:id==15?item:null;}
    }
    class CompatPickupWireMap {
        public const int FirstExternal=32768;
        public const byte GroundExternalIdFlag=128, GroundExternalGunLinkFlag=64;
        public ulong CatalogStamp=443,LayoutStamp=991;
        public int ToWirePickupId(int id,bool gun=false){return id;}
        public int FromWirePickupId(int id,bool gun=false){return id;}
    }

    class EnemyDatabase {public static AIActor GetOrLoadByGuid(string guid){return null;}}
    class AuthoredAudioEmitterLease {}
'@
$cs += [Environment]::NewLine
$cs += $r24Wire
# AuthoredAudioPlaybackRuntime owns this real kick playback substate even when
# this fixture's cases exercise other emitters. Do not replace it with null state.
$cs += '}' # close the projected ContentManifest before adding namespace types
$cs += Get-T3Members Transport SendResult ''
$cs += Get-T3Members RoomFootprintWire RoomFootprint ''
$cs += Get-T3Members Protocol WireSessionKey ''
$cs += 'internal sealed class EtgMultiplayerCurrencyState {' +
    (Get-T3Members CurrencyState announceWindows EtgMultiplayerCurrencyState) + '}'
$cs += 'internal static class CurrencyAnnounceCoordinator {' +
    ((Get-T3Members CurrencyAnnounceRuntime RetireCoinAnnounceWindow/3 CurrencyAnnounceCoordinator).
    Replace('Port port','EtgMultiplayerPlugin.CurrencyAnnouncePort port').
    Replace('AnnounceWindow window','EtgMultiplayerPlugin.AnnounceWindow window')) + '}'
$cs += 'internal static class KickableKickAudio {' +
    ((Get-T3Members KickableKickAudio 'KickableKickAudioEmitterCount KickAudioState' KickableKickAudio) -join [Environment]::NewLine) + '}'
$cs += 'internal static class ParticipantIdentityFlow {' +
    ((Get-T3Members Identity 'IdentityWireBits MsgHello HelloRequesterBoundBlankAck ProtocolRevision
        ReadParticipantId/2 EnsureWireSession/1 BeginWireSession/1 DeriveGuid/1
        BindPeerOrigin/2 ReleasePeerOrigin/2 BuildSlotAssignment/2 ApplyMeshRosterPolicy/2 HandleParticipantHello/3' ParticipantIdentityFlow) -join [Environment]::NewLine) + @'
        // Unrelated Unity content database remains the same fixture boundary.
        static uint LocalContentFingerprint(EtgMultiplayerPlugin.ParticipantIdentityPort port) { return port.FixtureFingerprint(); }
        static void NoteContentDeferral(EtgMultiplayerPlugin.ParticipantIdentityPort port,string side) { port.FixtureDeferral(side); }
    }
'@
$files += @('KickableAudioPendingDeliveryCore','KickableKickAudioWire') | ForEach-Object { Get-T3Path $_ }
# Projection visibility alone gives the unchanged assertions access to the actual playback owner.
$playbackPath = Get-T3Path AuthoredAudioPlayback
$files = @($files | Where-Object { $_ -ine $playbackPath })
$cs += Get-T3Members AuthoredAudioPlayback 'AuthoredAudioUplinkEmitter AuthoredAudioUplinkLane' ''
$r24Playback = Get-T3Members AuthoredAudioPlayback AuthoredAudioPlaybackRuntime ''
foreach($pair in @(
    @('private sealed class AuthoredAudioPlaybackEmitter','internal sealed class AuthoredAudioPlaybackEmitter'),
    @('private readonly Dictionary<ulong, AuthoredAudioPlaybackEmitter> authoredAudioPlaybackEmitters','internal readonly Dictionary<ulong, AuthoredAudioPlaybackEmitter> authoredAudioPlaybackEmitters'),
    @('private bool authoredAudioPlaybackBusy','internal bool authoredAudioPlaybackBusy'),
    @('private static int authoredAudioTraceMode','internal static int authoredAudioTraceMode'),
    @('private const string AuthoredAudioPlaybackLower','internal const string AuthoredAudioPlaybackLower'))) {
    if ([regex]::Matches($r24Playback,[regex]::Escape($pair[0])).Count -ne 1) { throw "Unexpected playback test observation point: $($pair[0])" }
    $r24Playback = $r24Playback.Replace($pair[0],$pair[1])
}
$cs += $r24Playback
$cs += "    public partial class EtgMultiplayerPlugin : AuthoredAudioPlaybackRuntime.IHost {" + [Environment]::NewLine
$files += @('WireSessionAdmissionIdentityCore','RosterAnnouncementLedgerCore',
    'PickupOutcomeCapacityGateCore','PickupGrantAndIdentityCore' | ForEach-Object { Get-T3Path $_ })
$cs += Get-T3Members Mod 'MsgPlayerState'
$cs += Get-T3Members ModNetworkHeartbeat 'HeartbeatIdentityAnnouncementCore heartbeatIdentity'
# Include the moved transport's real state, nested wire identities, owner port
# and dispatcher forwards; leave the existing game/audio seams in the fixture.
$r24TransportFirst=Get-T3Member AuthoredAudioPlayerImpactCapture AuthoredAudioPeerLimit
$r24TransportLast=Get-T3Member AuthoredAudioPlayerImpactCapture SendAuthoredAudioRelayEnd
$r24TransportPort=Get-T3Member AuthoredAudioPlayerImpactCapture AuthoredAudioTransportPort
if($r24TransportFirst.Parent.SpanStart -ne $r24TransportLast.Parent.SpanStart -or
   $r24TransportPort.SpanStart -le $r24TransportFirst.SpanStart -or
   $r24TransportPort.SpanStart -ge $r24TransportLast.SpanStart){throw 'Unexpected authored-audio transport declaration interval'}
$r24Transport = @(foreach($member in $r24TransportFirst.Parent.Members){
    if($member.SpanStart -ge $r24TransportFirst.SpanStart -and $member.SpanStart -le $r24TransportLast.SpanStart){$member.ToString()}
}) -join [Environment]::NewLine
$cs += Get-T3Members PlayerMeshes 'PlayerMeshIdCursorCore playerMeshIdCursor'
$cs += Get-T3Members Session 'hostMeshLegacyWire'
$cs += $r24Receipts
$cs += Get-T3Members Pickups PickupWait
$cs += Get-T3Members WorldLoot 'CompanionClearDrop PassiveClearDrop OwnerRoomClearDrop pendingRoomClearDrops'
$cs += $r24Transport
# This pickup fixture never constructs a Site7 borrow. Project the real retirement
# path (also reached by ordinary transport resets), fail loudly on any Site7 ingress.
$cs += Get-T3Members AuthoredAudioPlayerImpactCapture 'RetireProjectileRelay/1 CloseProjectileShot/2'
$cs += @'
private bool StageProjectileRelay(AuthoredAudioUplinkEndpoint source,AuthoredAudioDeliveryWire.Frame frame,float now){throw new NotSupportedException("unexpected Site7 pickup ingress");}
private void StageProjectileAudience(object key,object borrow,AuthoredAudioUplinkEndpoint source,AuthoredAudioDeliveryWire.Frame frame,float now,bool fresh){throw new NotSupportedException("unexpected Site7 pickup audience");}
'@
$r24AudioHost = Get-T3Member AuthoredAudioCapture authoredPlayback
$cs += (@($r24AudioHost.Parent.Members | Where-Object {
    "$($_.ExplicitInterfaceSpecifier.Name)" -ceq 'EtgMultiplayer.AuthoredAudioPlaybackRuntime.IHost'
} | ForEach-Object ToString) -join [Environment]::NewLine)
$cs += Get-T3Members AuthoredAudioCapture 'authoredPlayback MarkOwnedAudioEmitterRegistered/2 StopClientAuthoredAudioForEnemy/3
    ClearAuthoredAudioPlayback/0 DrainAuthoredAudioPlaybackCleanup/0 TickAuthoredAudioPlayback/0
    ClearAuthoredAudioUplinkLane/1 ApplyAuthoredAudioUplinkHead/5 AuthoredAudioPlaybackEmitterLimit AuthoredAudioPlaybackBudget
    AuthoredAudioPlaybackHoldBudget AuthoredAudioPlaybackRetryLimit'
$r24CoinPort = Get-T3Member NpcPersonalRewards CurrencyAnnouncePort
$cs += 'internal struct CurrencyAnnouncePort {' + (@(foreach($id in 'owner','CurrencyAnnouncePort/1','currencyState') {
    (Get-T3Node @($r24CoinPort) $id 'EtgMultiplayerPlugin.CurrencyAnnouncePort').ToString()
}) -join [Environment]::NewLine) + '}'
$cs += Get-T3Members Currency 'currencyState AnnounceReceipt AnnounceWindow'
$cs += Get-T3Members NpcPersonalRewards RetireCoinAnnounceWindow/2
$r24IdentityPort=Get-T3Member SessionAuthorityAccess ParticipantIdentityPort
$cs += 'internal struct ParticipantIdentityPort {' + (@(foreach($id in
    'owner','ParticipantIdentityPort/1','BuildPacket/4','pickupWireMap','originBindings','wireAdmission',
    'wireSessionId','ResetGoopWireSession/0','ClearSlotVitalsEquipment/1','teamEntryCommitted','PacketSize',
    'hostMeshLegacyWire','MsgSlotAssign','participantId','boundPort','wireSessionHolders','localIncarnationId','connectionNonce','LogBoth/1',
    'ReleaseAttempts/1','RetireCoinAnnounceWindow/2','RetirePlayerShotPeer/1',
    'IsClient','hosting','sessionStarted','contentManifestDeferred','contentGateReadyLogged','contentManifestMatches','SendTo/2',
    'MsgReject','RejectReasonProtocol','RejectReasonContentManifest','lobbyRemovedIdentities','lobbyRemovedSteamIds',
    'IsSteamPeerHandle/1','SteamIdOfPeer/1','QueueLobbyRemoval/5','peers','participants','MaxPeers','lobbyStage',
    'lobbyReturning','MidRunJoinAllowedInCurrentScene/0','lobbyLoadMembers','lobbyGameplayBegun','PeerTimeout','NextFreeSlot/0',
    'rosterAnnouncements','NoteUnexpectedSteamPeer/0','BindSteamParticipant/3','ReleaseSteamParticipant/1','NoteMidRunJoinAdmitted/1',
    'CloseHostPeer/2','hybridHostTransport','activeTransport','RemovePeerAndRetire/1','DiscardConnectionWork/1',
    'CaptureDrillParticipantPosition/1','MarkHostChestCarriesAwaitingRebind/1','RetireActiveItemAnswersForRebind/2',
    'ForceRetirePlayerShotSlot/1','HostAllowsNoJournalFallback/1','RemoveRemotePlayer/1','ClearLobbyHoldAndResend/1',
    'CapturePlayerShotTarget/1','playerShotAcceptedRecipients','SamePlayerShotTarget/2','BroadcastRoster/0') {
    (Get-T3Node @($r24IdentityPort) $id 'EtgMultiplayerPlugin.ParticipantIdentityPort').ToString()
}) -join [Environment]::NewLine) +
    'internal uint FixtureFingerprint() { return owner.LocalContentFingerprint(); }
    internal void FixtureDeferral(string side) { owner.NoteContentDeferral(side); }}'
$cs += Get-T3Members SessionAuthorityAccess 'wireAdmission wireSessionId wireSessionHolders localIncarnationId connectionNonce'
$cs += Get-T3Members ModNetworkHeartbeat boundPort
$cs += Get-T3Members SteamBridge 'steamUnexpectedPeers NoteUnexpectedSteamPeer/0'
$cs += @'
        const int MaxPeers=3,PacketSize=24,NpcJailKeyId=392;
        const uint Magic=WireProtocol.Magic;
        const byte MsgWorldEnvelope=WireProtocol.MsgWorldEnvelope, ProtocolRevision=WireProtocol.Revision;
        const byte MsgSlotAssign=3,MsgReject=8,RejectReasonProtocol=4,RejectReasonContentManifest=5;
        Guid admissionAttemptId=Guid.NewGuid();
        bool hostFloorLoading,pendingStartSeen,leavingSession;
        object clientLoadingFloor;
        float followLoadTimer=-1;

        readonly RosterAnnouncementLedgerCore rosterAnnouncements=new RosterAnnouncementLedgerCore();
        readonly PickupGrantAndIdentityCore pickupGrantAndIdentity=new PickupGrantAndIdentityCore();
        void ClearGoopState(){throw new NotSupportedException();} void ResetGoopWireSession(){throw new NotSupportedException();}
        bool TickRemoteLeave(){return false;} void TickLobbyRemovals(){} void FlushRelayedPlayerPoseBatches(){}
        bool TryHoldLobbySeat(PeerHandle h,Peer p){return false;}
        void BroadcastPacket(byte[] p){} byte[] BuildIdentityPacket(int slot,byte kind,Guid who){return null;}
        void BroadcastSessionState(){} void RetireBigShotgunRequests(){} void ClearPendingGoopBaselineRefusal(){}
        static EtgMultiplayerPlugin Instance;
        bool hosting, IsClient, sessionStarted=true;
        int hostFloorCounter=2,myFloor=2,freeSlot=1;
        byte mySlot;
        long curseRevision;
        uint sessionEpoch=7,currentEnvelopeBinding,localOriginBinding,rosterRevision;
        Guid participantId=Guid.NewGuid();
        const string AuthoredAudioPlaybackLower=AuthoredAudioPlaybackRuntime.AuthoredAudioPlaybackLower;
        static int authoredAudioTraceMode { set { AuthoredAudioPlaybackRuntime.authoredAudioTraceMode=value; } }
        Dictionary<ulong,AuthoredAudioPlaybackRuntime.AuthoredAudioPlaybackEmitter> authoredAudioPlaybackEmitters
            { get { return authoredPlayback.authoredAudioPlaybackEmitters; } }
        bool authoredAudioPlaybackBusy { get { return authoredPlayback.authoredAudioPlaybackBusy; } }
        OriginBindingTable originBindings=new OriginBindingTable();
        PeerHandle manualPeer=new PeerHandle{id=9};
        CompatPickupWireMap pickupWireMap=new CompatPickupWireMap();
        Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        Dictionary<Guid,Peer> participants=new Dictionary<Guid,Peer>();
        Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();

        internal class Peer {
            public PeerHandle handle;
            public bool associatedMeshes,hasIdentity; public byte charIdentity;
            public int assignedSlot,lastDropOperation,loadedFloor,floorReplayedFloor,drillRoomReplayCursor,drillRoomAcknowledgedCursor,
                drillRoomReplayCut,spiceStage,superhotFloor,floor;
            public uint originBinding,spiceSequence,cloverSequence,superhotSequence;
            public Guid processIdentity,participantId,incarnationId,admissionAttempt;
            public bool contentVerified,recoveryRequired,hostResumeRequired,playerShotShell,stablePoof,checkpointDeflate,
                drillRoomReplayStarted,hasClover,hasChestFriendship,hasBankBag,hasPos;
            public float lastRx,drillRoomRetryAt,poseUpdatedAt;
            public RoomFootprint roomFootprint;
            public object hostResumeSender,superhot;
        }
        internal class SuperhotSample {} class AdrenalineRoomState {public HashSet<uint> RemoteAttempts=new HashSet<uint>();}
        Dictionary<int,AdrenalineRoomState> adrenalineRooms=new Dictionary<int,AdrenalineRoomState>();
        internal class PlayerShotProductionTarget {}
        PlayerShotProductionTarget[] playerShotAcceptedRecipients=new PlayerShotProductionTarget[MaxPeers];
        PlayerShotProductionTarget CapturePlayerShotTarget(Peer p){return null;}
        static bool SamePlayerShotTarget(PlayerShotProductionTarget a,PlayerShotProductionTarget b){return false;}
        int protocolMismatchRejects,contentManifestRejections,sessionFullRejections,peerLeaveRequests,peerSeatsReleased;
        long contentManifestDeferred,contentManifestMatches;
        byte lobbyStage,lobbyLoadMembers;
        bool contentGateReadyLogged,lobbyReturning,lobbyGameplayBegun,teamEntryCommitted;
        HashSet<Guid> lobbyRemovedIdentities=new HashSet<Guid>();
        HashSet<string> lobbyRemovedSteamIds=new HashSet<string>();
        CompositeHostTransport hybridHostTransport;
        ITransport activeTransport;
        uint LocalContentFingerprint(){return 35u;} void NoteContentDeferral(string s){}
        bool IsSteamPeerHandle(PeerHandle h){return false;} string SteamIdOfPeer(PeerHandle h){return "";}
        void QueueLobbyRemoval(Guid g,Guid a,PeerHandle h,int s,bool b){}
        bool MidRunJoinAllowedInCurrentScene(){return true;} int NextFreeSlot(){return freeSlot;}
        bool BindSteamParticipant(PeerHandle h,Guid g,int s){return true;}
        void ReleaseSteamParticipant(Guid g){} void NoteMidRunJoinAdmitted(int s){}
        void CloseHostPeer(PeerHandle h,string reason){} void DiscardConnectionWork(Peer p){ReleasePeerOrigin(p);}
        void DropConnection(PeerHandle h,Peer p,string reason){DiscardConnectionWork(p);}
        void CaptureDrillParticipantPosition(Peer p){} void MarkHostChestCarriesAwaitingRebind(int s){}
        void RetireActiveItemAnswersForRebind(int s,Guid id){} void ForceRetirePlayerShotSlot(int s){}
        void RetirePlayerShotPeer(Peer p){}
        bool HostAllowsNoJournalFallback(Guid g){return false;} void RemoveRemotePlayer(int s){}
        void ClearLobbyHoldAndResend(int s){} void BroadcastRoster(){} void EnsureWireSession(){}
        void ReleasePersonalLootSlot(int slot){}
        void ClearSlotVitalsEquipment(int s){} void ReleaseGhostMinimapForSlot(int s){} void InvalidatePingSlot(int s){}
        HashSet<int> statsSlotOwners=new HashSet<int>(),playerVitals=new HashSet<int>(),statsTable=new HashSet<int>(),
            curseBySlot=new HashSet<int>(),rescueSequences=new HashSet<int>(),finalReadyVitals=new HashSet<int>();
        HashSet<Guid> statsLastSentRevision=new HashSet<Guid>();
        HashSet<Peer> hitHistories=new HashSet<Peer>();
        class CoopLife {public uint lifeRevision;}
        CoopLife[] coopLives=new CoopLife[4];
        CoopLife GetCoopLife(int slot){return coopLives[slot]??new CoopLife();}
        readonly PickupOutcomeCapacityGateCore pickupOutcomeCapacityGate=new PickupOutcomeCapacityGateCore();
        Dictionary<int,PickupOutcome> pickupOutcomes=new Dictionary<int,PickupOutcome>();
        void LogBoth(string s){}
        uint LocalOriginBinding(){return localOriginBinding;}
        bool RemoteIdentityAdmitted(int slot,uint binding,Peer p){return p.originBinding==binding && binding!=0;}
        void SendHeartReceipt(byte slot,uint txn,uint binding,PeerHandle peer){} void SendHeartStorageSlot(byte slot){}
        bool PersistClientRecovery(){return true;} void MarkClientRecoveryDirty(){}
        void DetachPickupInteraction(PickupObject item){throw new Exception("restored escrow already detached");}
        bool LocalGameReclaimed(PickupObject item){return false;} void SendPickupRetract(int id,int op){}
        void DestroyGroundPickup(PickupObject item,string reason){DestroyGroundPickup(item,reason,null);}
        void DestroyGroundPickup(PickupObject item,string reason,DebrisObject debris){destroyed++;}
        object hostCheckpointBarrier;
        bool CanCreateEnemyDummies(){return true;} bool HasHostPickupCapacity(){return true;}
        static bool IsFinite(float v){return !float.IsNaN(v)&&!float.IsInfinity(v);}
        static byte EquipmentKind(PickupObject o){return (byte)(o is HealthPickup?4:1);}
        const int NpcPersonalKeyDrop=-1678007;
        class KeyBulletPickup : PickupObject {}
        bool CreditSharedKeyPickup(int netId, KeyBulletPickup key) { throw new Exception("unexpected personal key credit"); }
        void CompleteNpcPersonalKey(PickupObject key) { throw new Exception("unexpected personal key receipt"); }
        const int ShovelDrop=-1678004,BottleReturn=-1678005,DispenserReturn=-1678006;
        bool ResolveGeneratedLoot(Peer peer,PickupState request,int source,PickupObject reward,Vector2 position,out PickupState state,out Guid owner,out Action commit){
            throw new Exception("ordinary drop entered generated-loot authorization");
        }
        bool ResolveOwnerRoomClearDrop(Peer peer,int source,PickupObject reward,Vector2 position,out PickupState state,out Guid owner){
            throw new Exception("ordinary drop entered room-clear authorization");
        }
        int published,destroyed,dropAckKeptLocal,sends;
        NetPickup CreateOwnedSharedPickup(int id,PickupState state,Vector2 position,Guid owner){
            var item=new NetPickup{netId=id,owner=owner,state=state,pickup=PickupObjectDatabase.GetById(state.pickupId)};
            netPickupsById.Add(id,item);return item;
        }
        void PublishPickupDefinition(NetPickup p){published++;}
        static byte[] BuildPacket(byte type,byte slot,Vector3 pos,byte flag=0){
            byte[] p=new byte[PacketSize];IdentityWireBits.Write(p,0,Magic);p[4]=type;p[5]=slot;p[6]=flag;return p;
        }
        byte[] assignment,sent;
        uint sendBinding;
        void SendTo(byte[] packet,PeerHandle target){
            if(packet[4]==MsgSlotAssign){StampSessionOffer(packet);assignment=packet;return;}
            WireEnvelope e;string error;
            if(!EnvelopeCodec.TryRead(packet,packet.Length,out e,out error))throw new Exception(error);
            sendBinding=e.OriginBindingId;sent=new byte[e.InnerLength];Buffer.BlockCopy(packet,e.InnerOffset,sent,0,sent.Length);sends++;
        }
        class EnemyState {public AIActor actor; public int floor; public object authoredAudioLease; public string guid;}
        Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
        partial void ClearProjectileAudioScope();
        int ReinforcementAudioDisposition(A.Frame frame){return 0;}
        bool AuthoredAudioEnemyOwnerCurrent(AuthoredAudioEnemyOwner owner,UnityEngine.Object source,int site){return false;}
        static bool AuthoredAudioEmitterOwnerCurrent(AuthoredAudioEmitterOwner owner,GameObject go){return false;}
        List<byte[]> audio=new List<byte[]>();
        SendResult TrySendWorldPacketToPeer(byte[] packet,PeerHandle target){audio.Add(packet);return SendResult.Sent;}
        int dispatched;
        void Ingress(byte[] wireData, PeerHandle from){
            Instance=this;
            WireEnvelope envelope;string error;
            if(!EnvelopeCodec.TryRead(wireData,wireData.Length,out envelope,out error))throw new Exception(error);
            byte type=wireData[4],innerType=wireData[envelope.InnerOffset+4];
            byte[] ownedInner=null;int batchCount=0;
'@
# Execute the host's actual world-envelope branch, before the stub router.
$cs += [Environment]::NewLine + $r24HostEnvelope
$cs += @'
        }
        void DispatchWorldEnvelope(byte[] packet,PeerHandle from,WireEnvelope e,byte[] inner,int count){
            dispatched++;
            currentEnvelopeBinding=e.OriginBindingId;
            inner=new byte[e.InnerLength];Buffer.BlockCopy(packet,e.InnerOffset,inner,0,inner.Length);
            if(inner[4]==A.Message)HandleAuthoredAudioUplink(inner,peers[from]);
            else if(inner[4]==A.AckMessage)HandleAuthoredAudioDeliveryAck(inner,peers[from]);
            else throw new Exception("Unexpected audio packet");
        }

        static int checks, failures;
        const int N=8192;
        static long allocated;
        static void Check(bool ok,string what){
            checks++;
            if(!ok){failures++;Console.WriteLine("FAIL "+what);}
        }
        EtgMultiplayerPlugin(bool client=false){
            Instance=this;IsClient=client;hosting=!client;
            wireAdmission.BeginHost(Guid.NewGuid());
            pickupGrantAndIdentity.ObserveTradePickup(99);
            typeof(RosterAnnouncementLedgerCore).GetField("peerAnnounceTimer",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(rosterAnnouncements,100f);
            authoredAudioCaptureReady=authoredAudioGunHooksReady=authoredAudioGunEventReady=true;
            authoredAudioTraceMode=0;
            if(!client)localOriginBinding=originBindings.Bind(participantId,Guid.NewGuid());
        }
        Peer Attach(EtgMultiplayerPlugin c,Guid process){
            Instance=this;
            var p=new byte[ContentManifest.HelloSize+CompatCatalogHello.TrailerBytes];
            p[4]=MsgHello;p[6]=ProtocolRevision;p[7]=15;
            c.participantId.ToByteArray().CopyTo(p,8);process.ToByteArray().CopyTo(p,24);
            c.admissionAttemptId=Guid.NewGuid();c.admissionAttemptId.ToByteArray().CopyTo(p,ContentManifest.HelloAttemptOffset);
            IdentityWireBits.Write(p,ContentManifest.HelloFingerprintOffset,c.LocalContentFingerprint());
            IdentityWireBits.Write(p,ContentManifest.HelloCompatibilityOffset,WireProtocol.CompatibilityRevision);
            c.StampSessionOffer(p);
            assignment=null;HandleSessionHello(p,c.manualPeer);
            Check(TeamEntryWire.Valid(assignment,ProtocolRevision) && c.TryAdmitSlotAssignment(assignment),"admitted hello");
            c.mySlot=assignment[5];c.wireAdmission.AcceptClient(ReadParticipantId(assignment,24));
            c.localOriginBinding=BitConverter.ToUInt32(assignment,40);
            return peers[c.manualPeer];
        }
        PendingDrop Escrow(bool heart){
            Instance=this;
            PickupState state=heart?new PickupState{kind=4,pickupId=73,timeCooldown=.5f}:new PickupState{kind=1,pickupId=15,flags=1};
            if(heart){state.extra.Add(HeartStorageDropSource);state.extra.Add(1);}
            byte[] msg=BuildPickupMessage(MsgPickupDrop,1,state,new Vector2(4,3),participantId,mySlot);
            PickupWireBytes.Write(msg,5,(ushort)myFloor);
            PendingDrop d=new PendingDrop{state=state,durable=true,packet=WrapRunPacket(msg),
                escrow=new LocalDrop{pickup=PickupObjectDatabase.GetById(state.pickupId)}};
            pendingDrops.Add(1,d);SendPendingDrop(d);return d;
        }
        void Drop(EtgMultiplayerPlugin c){
            Instance=this;currentEnvelopeBinding=c.sendBinding;HandlePickupDrop(c.sent,c.manualPeer);
        }
        void Receipt(byte[] receipt,uint binding){
            Instance=this;currentEnvelopeBinding=binding;HandlePickupDropAck(receipt);
        }
        void CheckWrongSource(EtgMultiplayerPlugin c,uint stale){
            int before=sends,created=published;
            uint binding=c.sendBinding;
            c.sendBinding=0;Drop(c);c.sendBinding=stale;Drop(c);c.sendBinding=binding;
            c.sent[22]++;Drop(c);c.sent[22]--;
            c.sent[24]^=1;Drop(c);c.sent[24]^=1;
            Check(sends==before && published==created,"no ACK/create for unbound, retired, wrong slot or participant");
        }
        void Rejoin(int slot){
            var first=new EtgMultiplayerPlugin(true);
            Peer old=Attach(first,Guid.NewGuid());
            uint oldBinding=first.localOriginBinding;
            heartHalfHearts[1]=1;currentEnvelopeBinding=oldBinding;
            HandleHeartWithdrawPacket(EtgMultiplayerHeartStorageWire.BuildWithdraw(ProtocolRevision,1,1),old);
            first.Escrow(true);Drop(first);
            byte[] heartAck=sent;int heart=BitConverter.ToInt32(heartAck,12);
            Check(heartStorageLocalState.heartWithdrawsApplied==1 && published==1 && heart>0 && old.lastDropOperation==1,"first paid heart");
            Drop(first);Check(published==1 && BitConverter.ToInt32(sent,12)==heart,"heart retry");
            first.Receipt(heartAck,oldBinding);
            Guid other=Guid.NewGuid();dropReceiptWindows.Add(other,new DropReceiptWindow());
            var room=new AdrenalineRoomState();room.RemoteAttempts.Add(oldBinding);room.RemoteAttempts.Add(uint.MaxValue);
            adrenalineRooms.Add(5,room);
            var unrelatedWindow=new AnnounceWindow{Incarnation=old.incarnationId};
            currencyState.announceWindows.Add(first.participantId,new AnnounceWindow{Incarnation=old.incarnationId});
            currencyState.announceWindows.Add(other,unrelatedWindow);
            HandlePeerLeaveRequest(old.handle);
            Check(!room.RemoteAttempts.Contains(oldBinding) && room.RemoteAttempts.Contains(uint.MaxValue)
                && !currencyState.announceWindows.ContainsKey(first.participantId)
                && currencyState.announceWindows[other]==unrelatedWindow,"real release removes only the retired origin and matching coin window");
            Check(!participants.ContainsKey(first.participantId) && !dropReceiptWindows.ContainsKey(first.participantId)
                && old.lastDropOperation==0 && dropReceiptWindows.ContainsKey(other),"release only departing window");
            var fresh=new EtgMultiplayerPlugin(true){participantId=first.participantId};
            Guid process=Guid.NewGuid();freeSlot=slot;
            Peer current=Attach(fresh,process);
            Check(current!=old && !current.recoveryRequired && current.assignedSlot==slot && current.originBinding!=oldBinding,"new seat");
            var key=new WireSessionKey(wireSessionId,sessionEpoch);
            Check(key.IsValid && key.Equals(new WireSessionKey(fresh.wireSessionId,fresh.sessionEpoch))
                && !key.Equals(new WireSessionKey(fresh.wireSessionId,fresh.sessionEpoch+1)),"assignment binds the same live wire key, not a stale epoch");
            PendingDrop pending=fresh.Escrow(false);
            fresh.Receipt(heartAck,oldBinding);
            Check(fresh.pendingDrops.Count==1 && fresh.destroyed==0,"retired heart receipt ignored");
            CheckWrongSource(fresh,oldBinding);
            Check(!dropReceiptWindows.ContainsKey(fresh.participantId),"wrong sources did not open a receipt window");
            Drop(fresh);
            byte[] newAck=sent;uint binding=sendBinding;
            int id=BitConverter.ToInt32(sent,12);
            Check(sent[4]==MsgPickupDropAck && binding==current.originBinding && published==2 && id>0 && id!=heart
                && netPickupsById[id].state.kind==1 && netPickupsById[id].owner==fresh.participantId,"op 1 creates equipment, not a heart receipt");
            CheckWrongSource(fresh,oldBinding);
            var window=dropReceiptWindows[fresh.participantId];
            current.loadedFloor=hostFloorCounter;current.lastRx=PeerTimeout-1;
            var newerWindow=new AnnounceWindow{Incarnation=Guid.NewGuid()};
            currencyState.announceWindows.Add(current.participantId,newerWindow);
            room.RemoteAttempts.Add(binding);
            TickPeerMaintenance(1f);
            Check(!room.RemoteAttempts.Contains(binding) && currencyState.announceWindows[current.participantId]==newerWindow,
                "timeout prunes retired binding but not another incarnation's coin window");
            Check(!peers.ContainsKey(current.handle) && participants.ContainsKey(current.participantId),"timeout kept participant");
            Peer again=Attach(fresh,process);
            Check(current==again && current.originBinding!=binding && current.lastDropOperation==1
                && dropReceiptWindows[fresh.participantId]==window,"timeout retained seat and ledger");
            fresh.Receipt(newAck,binding);Check(fresh.pendingDrops.Count==1,"old binding cannot settle");
            hostFloorCounter++;fresh.myFloor++;
            fresh.SendPendingDrop(pending);Drop(fresh);
            Check(published==2 && BitConverter.ToInt32(sent,12)==id && sendBinding==again.originBinding,
                "real recovery rebind keeps receipt across floors without duplicate");
            fresh.Receipt(sent,sendBinding);
            Check(fresh.destroyed==1 && fresh.pendingDrops.Count==0,"escrow settled once");

            // Hot guards, window lookup and stale ACK, not initial state decode/creation or network serialization.
            fresh.pendingDrops.Add(1,pending);
            fresh.sent[24]^=1;
            for(int pass=0;pass<2;pass++){
                int n=pass==0?512:N;bool ok=true;int before=sends;
                long start=GC.GetAllocatedBytesForCurrentThread();
                for(int i=0;i<n;i++){
                    Drop(fresh);fresh.Receipt(newAck,binding);
                    DropReceiptWindow w;int known;
                    ok &= dropReceiptWindows.TryGetValue(fresh.participantId,out w) && w.TryGet(1,out known) && known==id;
                }
                long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
                if(pass==0)continue;
                Check(ok && before==sends && published==2 && fresh.pendingDrops.Count==1 && bytes==0,"warm drop guards");
                allocated+=bytes;
                Console.WriteLine("slot={0} heart={1} equipment={2} warm={3} receiptGuardBytes={4}",slot,heart,id,n,bytes);
            }
        }
        void Tick(){
            Instance=this;Time.frameCount++;Time.unscaledTime=Time.realtimeSinceStartup+=.016f;
            TickAuthoredAudioTransport();
        }
        byte[] Only(byte kind){
            Check(audio.Count==1 && audio[0][8]==kind,"one audio packet kind "+kind);
            byte[] packet=audio[0];audio.Clear();return packet;
        }
        byte[] WrapAudio(byte[] inner,uint binding){
            return EnvelopeCodec.Write(inner,WireProtocol.ScopeFloor,(ushort)hostFloorCounter,sessionEpoch,wireSessionId,binding);
        }
        byte[] Accept(Peer source,byte[] packet){
            Ingress(WrapAudio(packet,source.originBinding),source.handle);
            Time.frameCount++;TickAuthoredAudioUplinkEndpoints();
            return Only(A.Ack);
        }
        void Ack(byte[] packet){Instance=this;HandleAuthoredAudioUplinkAck(packet);}
        A.Frame Relay(AuthoredAudioDeliverySender sender,byte kind){
            ulong n;byte[] packet;A.Frame frame;
            if(!sender.TryBeginSend(Time.realtimeSinceStartup,out n,out packet) || !A.TryRead(packet,ProtocolRevision,out frame))
                throw new Exception("missing relay");
            sender.Sent(n,Time.realtimeSinceStartup,true);
            Check(sender.Acknowledge(sender.Stream,n) && frame.Kind==kind,"ordered relay "+kind);
            return frame;
        }
        void GunEvent(string name="Play_WPN_test"){
            Instance=this;
            AuthoredAudioGunPostPrefix(name,GameManager.Instance.PrimaryPlayer.CurrentGun.gameObject,true);
        }
        void AudioRebind(bool sack,bool expire){
            var c=new EtgMultiplayerPlugin(true);
            var player=GameManager.Instance.PrimaryPlayer;
            var gun=new Gun{CurrentOwner=player,gameObject=new GameObject()};gun.gameObject.component=gun;player.CurrentGun=gun;
            authoredAudioSackEnabled=c.authoredAudioSackEnabled=sack;
            Guid process=Guid.NewGuid();Peer p=Attach(c,process);uint old=p.originBinding;
            var listener=new Peer{handle=new PeerHandle{id=3},assignedSlot=3,originBinding=91};
            peers.Add(listener.handle,listener);
            Tick();audio.Clear();
            var downstream=authoredAudioPeers[listener.handle].sender;
            var oldDown=authoredAudioPeers[p.handle].sender;
            Check(downstream.Acknowledge(downstream.Stream,0),"listener opened");
            c.Tick();byte[] open=c.Only(A.Open);
            byte[] ack=Accept(p,open);
            Check(ack.Length==(sack?40:32),"negotiated ACK");
            c.Ack(ack);
            c.GunEvent();c.Tick();byte[] event1=c.Only(A.Event);byte[] ack1=Accept(p,event1);
            c.Ack(ack1);
            var oldSender=c.authoredAudioUplinkSender;
            var endpoint=authoredAudioUplinks[p.handle];
            var first=Relay(downstream,A.Event);
            var local=endpoint.lane.emitters[BitConverter.ToUInt64(event1,48)].gameObject;
            Check(oldSender.Count==0 && local.posts==1 && authoredAudioRelayLeases.Count==1,"old stream active");
            c.Ack(Accept(p,open));
            Check(endpoint.lane.emitters.Count==1 && local.stops==0 && downstream.Count==0,"duplicate Open preserves leases");
            for(int i=0;i<AuthoredAudioDeliverySender.Capacity;i++) c.GunEvent();
            c.Tick();c.Tick();c.audio.Clear();
            Check(oldSender.Count==64,"one-way loss filled sender");
            if(!expire){
                // A second client can still have a full downlink when the source rebinds.
                var queued=first;
                for(int i=0;i<AuthoredAudioDeliverySender.Capacity;i++){
                    queued.Sequence=queued.CaptureSequence=downstream.NextSequence;
                    if(!downstream.EnqueueOwned(A.Encode(queued,ProtocolRevision)))throw new Exception("listener fill");
                }
            }
            if(expire){
                Instance=this;
                p.loadedFloor=0;p.lastRx=PeerTimeout;
                TickPeerMaintenance(1f);TickAuthoredAudioUplinkEndpoints();
                Check(peers.ContainsKey(p.handle) && authoredAudioUplinks.ContainsKey(p.handle) && local.stops==0,
                    "load grace must not drop only the inbox");
                p.loadedFloor=hostFloorCounter;
                TickPeerMaintenance(1f);TickAuthoredAudioUplinkEndpoints();
                Check(!peers.ContainsKey(p.handle) && authoredAudioUplinks.Count==0 && local.stops==1,
                    "host timeout without client timeout");
            }
            Peer rebound=Attach(c,process);
            Check(p==rebound && p.originBinding!=old && c.mySlot==1 && c.myFloor==2,"same peer/handle/slot/floor");
            int before=dispatched;
            byte[] stale=WrapAudio(open,old);
            Ingress(stale,p.handle);Ingress(WrapAudio(event1,old),p.handle);
            Ingress(WrapAudio(ack1,old),p.handle);Ingress(WrapAudio(open,0),p.handle);
            Check(dispatched==before && audio.Count==0,"old Open/data/ACK and zero binding dropped before dispatch");
            if(!expire){
                c.Ack(ack1);
                Check(c.authoredAudioUplinkSender!=oldSender && c.authoredAudioUplinkSender.Count==0,"pre-tick ACK cannot keep old sender");
            }
            c.Tick();byte[] fresh=c.Only(A.Open);
            ulong stream=BitConverter.ToUInt64(fresh,16);
            Check(stream>oldSender.Stream && c.authoredAudioUplinkSender.Count==0 && c.authoredAudioUplinkTracked.Count==0,
                "exactly one fresh Open, no stale retries");
            byte[] freshAck=Accept(p,fresh);
            var current=authoredAudioUplinks[p.handle];
            Check(current!=endpoint && current.inbox.Stream==stream && local.stops==1 && endpoint.lane.emitters.Count==0
                && authoredAudioRelayLeases.Count==0,"retired old lane/lease even without expiry tick");
            if(!expire){
                var target=authoredAudioPeers[listener.handle];
                Check(target.lifecycle.Count==1 && downstream.Count==64,"deferred End under listener backpressure");
                for(int i=0;i<AuthoredAudioDeliverySender.Capacity;i++){
                    ulong sequence;byte[] bytes;
                    if(!downstream.TryBeginSend(Time.realtimeSinceStartup,out sequence,out bytes) || bytes[8]!=A.Event)
                        throw new Exception("early/missing listener data");
                    downstream.Sent(sequence,Time.realtimeSinceStartup,true);
                    if(!downstream.Acknowledge(downstream.Stream,sequence))throw new Exception("listener ACK");
                }
                TickAuthoredAudioEmitterLifecycle(target);
            }
            var end=Relay(downstream,A.End);
            Check(end.EmitterLease==first.EmitterLease && downstream.Count==0,"exactly one old lease End");
            Ingress(stale,p.handle);
            Check(current==authoredAudioUplinks[p.handle] && audio.Count==0,"late old Open cannot replace fresh inbox");
            c.Ack(ack);c.GunEvent();c.Tick();
            Check(c.audio.Count==0 && c.authoredAudioUplinkSender.Count==1,"old ACK cannot open fresh stream");
            c.Ack(freshAck);c.Tick();
            byte[] data=c.Only(A.Event);
            Check(BitConverter.ToUInt64(data,16)==stream && BitConverter.ToUInt64(data,24)==1,"fresh event restarts at 1");
            c.Ack(Accept(p,data));
            var next=Relay(downstream,A.Event);
            Check(next.EmitterLease!=first.EmitterLease && c.authoredAudioUplinkSender.Count==0 && current.inbox.Count==0,
                "ACK progress with new relay lease");
            Tick();audio.Clear();
            Check(authoredAudioPeers[p.handle].sender!=oldDown && authoredAudioPeers[listener.handle].sender==downstream,
                "only rebound downlink reopens");
            // A new stream on the same binding must retire its predecessor just once too.
            c.ClearAuthoredAudioUplinkSend();c.Tick();byte[] reopened=c.Only(A.Open);
            c.Ack(Accept(p,reopened));
            Check(Relay(downstream,A.End).EmitterLease==next.EmitterLease && authoredAudioRelayLeases.Count==0,"same-binding stream retirement");
            var stable=c.authoredAudioUplinkSender;
            var resumed=authoredAudioPeers[p.handle].sender;
            Check(resumed.Acknowledge(resumed.Stream,0),"downlink handshake completed");
            c.GunEvent();c.Tick();c.Ack(Accept(p,c.Only(A.Event)));Relay(downstream,A.Event);
            Check(c.authoredAudioUplinkTracked.Count==1 && current.lane.emitters.Count==1
                && authoredAudioRelayLeases.Count==1,"warm live gun and relay");
            // Pump a tracked gun, bound host inbox and relay after delivery, including stale input/ACK.
            for(int pass=0;pass<2;pass++){
                int n=pass==0?512:N;int accepted=dispatched;
                long start=GC.GetAllocatedBytesForCurrentThread();
                for(int i=0;i<n;i++){
                    c.Ack(ack1);c.Tick();Ingress(stale,p.handle);Tick();
                }
                long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
                if(pass==0)continue;
                Check(accepted==dispatched && stable==c.authoredAudioUplinkSender && c.audio.Count==0
                    && audio.Count==0 && bytes==0,"warm bound audio");
                allocated+=bytes;
                Console.WriteLine("sack={0} expired={1} oldWindow=64 newSeq=1 warm={2} audioScopeBytes={3}",sack,expire,n,bytes);
            }
            Attach(c,process);TickAuthoredAudioUplinkEndpoints();
            Check(authoredAudioUplinks.Count==0 && authoredAudioRelayLeases.Count==0 && downstream.Count==1,
                "binding-only tick retirement before next packet");
            c.localOriginBinding=0;c.Tick();
            Check(c.authoredAudioUplinkSender==null && c.audio.Count==0,"no Open without assignment");
        }
        void Death(){
            Instance=this;mySlot=1;localOriginBinding=2;
            HandleAuthoredAudioDelivery(A.Encode(new A.Frame{Kind=A.Open,Stream=10},ProtocolRevision));
            for(byte i=1;i<=7;i++){
                byte site=(byte)(i==7?2:i);
                var f=new A.Frame{Stream=10,Kind=A.Event,Sequence=i,CaptureSequence=i,EmitterLease=i,OwnerLease=i,
                    Site=site,OwnerId=(ushort)(i==7?16:15),Guid=site<=4?"enemy":"s0:g15:t1",Name=site==6?AuthoredAudioPlaybackLower:"Play_Test"};
                HandleAuthoredAudioDelivery(A.Encode(f,ProtocolRevision));
            }
            TickAuthoredAudioPlayback();
            Check(authoredAudioPlaybackEmitters.Count==7 && authoredAudioInbox.Count==0,"real playback emitter creation");
            var manager=GameManager.Instance.gameObject;
            var gun=authoredAudioPlaybackEmitters[5].gameObject;
            var other=authoredAudioPlaybackEmitters[7].gameObject;
            int managerPosts=manager.posts;
            for(int pass=0;pass<2;pass++){
                int n=pass==0?512:N;
                long start=GC.GetAllocatedBytesForCurrentThread();
                for(int i=0;i<n;i++)StopClientAuthoredAudioForEnemy(15,"Stop_a","Stop_b");
                long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
                if(pass==0)continue;
                for(ulong i=1;i<=4;i++){
                    var enemy=authoredAudioPlaybackEmitters[i].gameObject;
                    Check(enemy.stops==512+N && enemy.posts==1+3*(512+N),"owner-matched enemy site "+i);
                }
                Check(gun.posts==1 && gun.stops==0 && manager.posts==managerPosts && manager.stops==0
                    && authoredAudioPlaybackEmitters[6].duckLowered && other.stops==0 && other.posts==1,
                    "same ID gun/duck and other enemy unaffected");
                allocated+=bytes;Check(bytes==0 && !authoredAudioPlaybackBusy,"warm enemy stops");
                Console.WriteLine("enemySites=1..4 gunStops={0} warm={1} deathBytes={2}",gun.stops,n,bytes);
            }
        }
        static void Run(Action test){
            try {test();}
            catch(Exception ex){Check(false,ex.GetType().Name+": "+ex.Message);}
        }
        static int Main(){
            Check(ProtocolRevision==255,"wire");
            Run(delegate {new EtgMultiplayerPlugin().Rejoin(1);});
            Run(delegate {new EtgMultiplayerPlugin().Rejoin(2);});
            foreach(bool sack in new[]{false,true})
                foreach(bool expire in new[]{false,true})Run(delegate {new EtgMultiplayerPlugin().AudioRebind(sack,expire);});
            Run(delegate {new EtgMultiplayerPlugin(true).Death();});
            Console.WriteLine("R24A checks={0} failures={1} warmIterations={2} allocatedBytes={3} wire={4} compat={5} nativeUnityExecution=false",
                checks,failures,N,allocated,WireProtocol.Revision,WireProtocol.CompatibilityRevision);
            return failures==0 && allocated==0?0:1;
        }
    }
}
'@
$files += Join-Path $root 'src/Networking/PickupWire.cs'
if(!$ProjectionOnly){Invoke-H2Fixture R24A $cs $files}
