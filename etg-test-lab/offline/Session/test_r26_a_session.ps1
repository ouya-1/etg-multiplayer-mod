#requires -Version 7
# R26A: offline .NET Framework. Compile source members, not copies of the fixes.
# Native inventory, empty NPC/drop sections, transport, and ACK publication are doubles.
$ErrorActionPreference = 'Stop'

$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function Plain($p) {
    for ($f = Get-Item -LiteralPath $p -Force; $f; ) {
        if ($f.LinkType -or $f.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked path: $p" }
        if ($f.PSIsContainer) { $f = $f.Parent } else { $f = $f.Directory }
    }
}
Plain $PSCommandPath
. (Join-Path $PSScriptRoot '../../support/t3/Session/HighLockSources.ps1') (Join-Path $repo 'src')
. (Join-Path $PSScriptRoot '../../support/t3/Session/R26A.ps1') -VerifyWalletCut
$r26Inputs += Get-T3Path UdpConnectTarget
if ((Source Reconnect) -notmatch 'if \(applyingRecovery \|\| activeEffectsState\.applyingDamageCredit') { throw 'Reentrant save gate' }
$code = @(
@'
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using Mod=EtgMultiplayer.EtgMultiplayerPlugin;
using Access=EtgMultiplayer.EtgMultiplayerPlugin.IdentityAnnouncementAccess;
using Port=EtgMultiplayer.EtgMultiplayerPlugin.MidRunJoinPort;
using ClientGameplayReadiness=EtgMultiplayer.EtgMultiplayerPlugin.ClientGameplayReadiness;
using ReadinessBlockMask=EtgMultiplayer.EtgMultiplayerPlugin.ReadinessBlockMask;
using V=EtgMultiplayer.EtgMultiplayerPlugin.AuthorityValues;
using Peer=EtgMultiplayer.EtgMultiplayerPlugin.Peer;
using ActiveItemAnswer=EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemAnswer;
using PendingActiveItemRequest=EtgMultiplayer.EtgMultiplayerPlugin.PendingActiveItemRequest;
using PendingActiveUseBatch=EtgMultiplayer.EtgMultiplayerPlugin.PendingActiveUseBatch;
using Limits=EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemProtocolLimits;
using ValidationValues=EtgMultiplayer.EtgMultiplayerPlugin.PacketValidationValues;
using EtgMultiplayerActiveEffectsState=EtgMultiplayer.EtgMultiplayerPlugin;
namespace UnityEngine {
    public static class Time {public static float unscaledTime; public static int frameCount;}
    public struct Vector2 {
        public static Vector2 zero {get{return new Vector2();}}
        public float x,y; public Vector2 XY(){return this;} public Vector2(float a,float b){x=a;y=b;}
        public float sqrMagnitude{get{return x*x+y*y;}} public float magnitude{get{return (float)Math.Sqrt(sqrMagnitude);}}
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
        public static Vector2 operator /(Vector2 a,float b){return new Vector2(a.x/b,a.y/b);}
        public static bool operator ==(Vector2 a,Vector2 b){return a.x==b.x&&a.y==b.y;}
        public static bool operator !=(Vector2 a,Vector2 b){return !(a==b);}
    }
    public struct Vector3 {
        public static Vector3 zero { get { return new Vector3(); } }
        public Vector3(float a,float b,float c){}
    }
    public class Quaternion{public static Quaternion identity;}
    public class Color{public static Color white;}
    public class GameObject{
        public bool activeSelf; public void SetActive(bool active){activeSelf=active;}
        public T GetComponent<T>() where T:class{throw new NotSupportedException("native component lookup");}
    }
    public class Object{public static void Destroy(GameObject o){} public static void Instantiate(GameObject o,Vector3 p,Quaternion q){throw new Exception();}}
    public static class Mathf{public static int FloorToInt(float v){return (int)v;} public static float Max(float a,float b){return Math.Max(a,b);}}
}
namespace Dungeonator {
    public class RoomHandler {}
    public enum CellType { FLOOR }
    public class DungeonData{
        public CellType type;
        public bool CheckInBoundsAndValid(int a,int b){return true;}
        public DungeonData this[int a,int b]{get{return this;}}
    }
}
namespace EtgMultiplayer {
    class EnvelopeCodec {
'@
    $r26Guid
@'
    }
    class GameManager {
        public static GameManager Instance=new GameManager(); public static bool HasInstance=true;
        public bool IsLoadingLevel,IsFoyer;
        public class World { public Dungeonator.DungeonData data=new Dungeonator.DungeonData(); }
        public World Dungeon=new World(); public PlayerController PrimaryPlayer=new PlayerController();
    }
    class Health {
        public bool PreventAllDamage, IsDead; public bool IsAlive=true; public float Armor,healed;
        public void ApplyHealing(float n){healed+=n;}
        public float GetCurrentHealth(){return 2;} public float GetMaxHealth(){return 3;}
    }
    class Gun : PickupObject {
        public bool UsesRechargeLikeActiveItem=true;
        public float applied; public void ApplyActiveCooldownDamage(PlayerController player,float amount){applied+=amount;}
    }
    class Inventory {public List<Gun> AllGuns=new List<Gun>{new Gun()};}
    class Consumables { public int Currency=12; }
    class PickupObject { public GameObject gameObject; }
    class DebrisObject {
        public GameObject gameObject; public T GetComponentInChildren<T>() where T:class{throw new NotSupportedException("native debris");}
    }
    static class LootEngine {
        public static DebrisObject SpawnItem(GameObject source,Vector2 position,Vector2 direction,float force,bool invalidUntilGrounded,bool doDefaultItemPoof,bool disableHeightBoost){
            throw new NotSupportedException("native pickup spawn");
        }
    }
    class PassiveItem : PickupObject {}
    // Only the installed catalog and native objects are doubles. Codec, header and ID/text mapping are product code.
    internal sealed partial class CompatPickupWireMap {
        internal bool HasExternal,HasUnnamedExternal,HasWideLocalIds;
        internal ulong CatalogStamp=37;
        internal int ToWirePickupId(int id){return HasExternal&&(id==1003||id==1005)?id+10:id;}
        internal int FromWirePickupId(int id){return HasExternal&&(id==1013||id==1015)?id-10:id;}
    }
    static class PickupObjectDatabase {
        internal static readonly HealPlayerItem Heal=new HealPlayerItem{PickupObjectId=81};
        public static PickupObject GetById(int id){
            if(id==1003||id==1005)return new PlayerItem{PickupObjectId=id};
            return id==81?Heal:null;
        }
    }
    class PlayerController {
        public GameObject PlayEffectOnActor(GameObject effect, Vector3 offset) { return effect; }
        public Vector2 CenterPosition {get{return transform.position;}}
        public List<PickupObject> additionalItems=new List<PickupObject>();
        public Inventory inventory=new Inventory();public Health healthHaver=new Health();
        public Consumables carriedConsumables=new Consumables(); public int DeathsThisRun,warps;
        public class Position {public Vector2 position;} public Position transform=new Position();
        public List<PlayerItem> activeItems=new List<PlayerItem>{new PlayerItem{CurrentDamageCooldown=400}};
        public bool IsGhost; public List<StatModifier> ownerlessStatModifiers=new List<StatModifier>();
        public PlayerController stats{get{return this;}} public void RecalculateStats(PlayerController p){}
        public void WarpToPoint(Vector2 v,bool a,bool b){warps++;}
    }
    class CheeseWheelItem : PlayerItem {}
    class PlayerItem : PickupObject {
        public int PickupObjectId;public float CurrentDamageCooldown;
        public void DidDamage(PlayerController p,float n){CurrentDamageCooldown=Math.Max(0,CurrentDamageCooldown-n);}
    }
    class HealPlayerItem:PlayerItem {public GameObject healVFX;public float healingAmount=1;public bool IsOrange;}
    class TeleporterPrototypeItem:PlayerItem{}
    class TargetedAttackPlayerItem:PlayerItem{public TargetedAttackPlayerItem strikeExplosionData;public GameObject effect;}
    class StatModifier {public float amount; public int modifyType,statToBoost; public class ModifyMethod{public const int ADDITIVE=1;}}
    class PlayerStats {public class StatType{public const int Health=1;}}
    class Pixelator {public static Pixelator Instance;public void FadeToColor(float n,Color c,bool b){throw new Exception();}}
    class SaveManager {public enum SaveSlot{A,B,C,D} public static SaveSlot CurrentSaveSlot=SaveSlot.A;}
'@
    $r26Namespace
    ('internal static class AuthoredAudioDeliverySender {' + (Get-T3Members AuthoredAudioDelivery Capacity AuthoredAudioDeliverySender) + '}')
    'public partial class EtgMultiplayerPlugin {'
    $r26Members
    (Get-T3Members SessionAuthorityAccess 'retiredProjectileOrigins retiredProjectileOrder retiredProjectileWire retiredProjectileEpoch')
@'
        const byte ProtocolRevision=Revision,MsgIdentity=6,MsgWorldEnvelope=0x7F,MsgPickupDrop=7;
        const int WorldEnvelopeSize=32,PickupSpawnLength=20,VitalsRecordSize=60,PickupGrantJournalCapacity=10000,PickupDropJournalCapacity=256;
        const byte RecoveryKindNpcHost=4;const ushort NpcHostJournalFormat=2;
        static Mod Instance;
        bool IsClient=true,hosting,sessionStarted=true,TransportReady=true,HasManualPeer=true,verboseLogs;
        class PendingEnemyHit {}
        class GunSoulResetWire { public class Frame { public uint sequence; public byte members; } }
        bool recoveryRuntimeEnabled=true,clientRecoveryCompletionActive,clientHostResumeApplied,clientHostResumePrepared;
        bool clientRecoveryInventoryPrepared,settlementFinalized,localDowned,localCloneWaiting;
        uint clientHostResumeCompletedEpoch,localOriginBinding=10,sessionEpoch=5,lastRosterEpoch=5,lastRosterRevision=1;
        int myFloor=4,lastFollowedFloor=4,hostFloorCounter=4;byte mySlot=1;
        byte[] sentActiveRequest; int deliveredHandshakeCount;
        bool NoPendingAck(){int before=deliveredHandshakeCount;TickPendingRecoveryHandshake();return deliveredHandshakeCount==before;}
        Guid participantId=Guid.NewGuid(),runId=Guid.NewGuid(),wireSessionId=Guid.NewGuid(),connectionProcessId=Guid.NewGuid(),clientHostTransfer;
        Guid host=Guid.NewGuid();
        internal class Peer {
            public Guid participantId,incarnationId=Guid.NewGuid(); public uint originBinding,connectionGeneration;
            public PeerHandle handle; public int assignedSlot;public float lastRx;
            public bool hasIdentity,transportRecoveryPending,contentVerified,recoveryRequired;public byte charIdentity,claimedSlot;
        }
        PeerHandle manualPeer=new PeerHandle{id=1};
        Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        Dictionary<Guid,Peer> participants=new Dictionary<Guid,Peer>();
        Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        void LogBoth(string s){} void ResetLobbyReadiness(){} void RemoveRemotePlayer(int s){remotePlayers.Remove(s);}
        bool AcceptWireSession(Guid id){bool changed=id!=wireSessionId;wireSessionId=id;return changed;}
        struct RecoveryBaseline{} RecoveryBaseline incomeInstalledNamespace;int incomeBaselineCancels;
        void RotateLocalIncarnation(string why){}void ResetRemotePoseState(string s){}
        void BeginRecoveryBarrier(string s,int n){OnIncomeRecoveryCancelled("income",s);}
        void EnsureBlankRequestNamespace(){}void ClearStatusCrystals(){}void ResetRatMazeRecoveryBaseline(){}
        void Assign(byte[] data){
'@
    $r26Assignment
@'
            mySlot=data[5];
        }
        byte[] BuildIdentityPacket(int slot,byte character,Guid id){throw new InvalidOperationException("unexpected forward");}
        void Identity(int slot,Guid id,uint binding){
            EnsureIdentityAnnouncementNamespace();identityRosterCore.SetMask(15);rosterAnnouncements.AcceptRoster();
            var p=new byte[IdentityAnnouncementSize];ReconnectWrite(p,0,Magic);p[4]=MsgIdentity;p[5]=(byte)slot;p[7]=Revision;
            id.ToByteArray().CopyTo(p,8);ReconnectWrite(p,24,binding);wireSessionId.ToByteArray().CopyTo(p,28);
            ReconnectWrite(p,44,sessionEpoch);ReconnectWrite(p,48,identityAnnouncementSequenceCore.AdvanceForPacket());ReconnectWrite(p,52,lastRosterRevision);
            HandleIdentityAnnouncement(p,manualPeer);
            Peer admitted;
            Check(remotePlayers.TryGetValue(slot,out admitted) && admitted.participantId==id &&
                RemoteIdentityAdmitted(slot,binding,admitted) && identityAnnouncements[slot].sequence==BitConverter.ToUInt32(p,48),
                "identity admission");
        }
        void Connect(int handle,uint binding,bool recovering,byte slot=1){
            peers.Clear();remotePlayers.Clear();mySlot=0;manualPeer=new PeerHandle{id=handle};
            peers[manualPeer]=new Peer{handle=manualPeer,connectionGeneration=binding};
            var p=new byte[64];p[5]=slot;p[6]=recovering?(byte)1:(byte)0;wireSessionId.ToByteArray().CopyTo(p,24);ReconnectWrite(p,40,binding);
            Assign(p);Identity(0,host,9);
        }
        class Reset {public bool worldStarted; public Reset frame{get{return this;}} public int phase;} Reset gunSoulReset;
        bool PeerSendable(PeerHandle h){return !peers[h].transportRecoveryPending;}
        int refused;
        void NoteUntoleratedDrop(Peer p,byte op,string where){refused++;}
        byte[] ack,handshake; byte[][] outbox={null,new byte[28],new byte[28],new byte[28]};
        void SendWorldPacket(byte[] p,PeerHandle h){
            if(p[4]==MsgDamageCredit)Array.Copy(p,outbox[peers[h].assignedSlot],28);
            else ack=p;
        }
        int blockedSlot;
        SendResult TrySendWorldPacketToPeer(byte[] p,PeerHandle h){
            if(blockedSlot!=0&&blockedSlot==peers[h].assignedSlot)return SendResult.WouldBlock;
            SendWorldPacket(p,h);
            return SendResult.Sent;
        }
        bool BroadcastWorldPacket(byte[] p){foreach(var kv in peers)SendWorldPacket(p,kv.Key);return true;}
        void SendTo(byte[] p,PeerHandle h){handshake=p;}
        internal readonly List<PendingActiveItemRequest> activeItemPending=new List<PendingActiveItemRequest>(),activeItemLate=new List<PendingActiveItemRequest>();
        internal class PendingActiveUseBatch {
            public static List<int> armed=new List<int>();
            public PlayerItem itemRef;public int remainingPending;public bool superseded;
            public static PendingActiveUseBatch Begin(PlayerItem p){throw new Exception();}
            public static void Supersede(List<PendingActiveItemRequest> a,PlayerItem p,PendingActiveUseBatch b){}
            public bool Settle(bool f){throw new Exception();}
        }
        internal PendingActiveUseBatch activeItemUseInFlightBatch {get{return activeUseLedger.UseInFlightBatch;}}
        const byte ActiveItemRequestFlagsShieldEnded=64,TeleporterFlash=2,TeleporterDestinationMask=3,TeleporterRoom=1;
        internal class TeleporterUse {public PlayerItem Item;public bool ReceiptPending;}
        Dictionary<uint,TeleporterUse> teleporterUses=new Dictionary<uint,TeleporterUse>();
        internal List<ulong> teleporterFlashApplied=new List<ulong>(),activeItemRopeAppliedKeys=new List<ulong>(),
            activeItemEscapeAppliedKeys=new List<ulong>(),activeItemHealAppliedKeys=new List<ulong>();
        internal Dictionary<int,int> activeItemShieldUntil=new Dictionary<int,int>();
        class DrillTransitionContext{public bool LocalEntered;public Vector2 OriginalChestPosition;}
        Dictionary<int,DrillTransitionContext> drillClientRooms=new Dictionary<int,DrillTransitionContext>();
        readonly HealPlayerItem heal=PickupObjectDatabase.Heal;
        static CompatPickupWireMap fixtureCatalog=new CompatPickupWireMap();
        CompatPickupWireMap pickupWireMap {get{return fixtureCatalog;}}
        void SendActiveItemRequest(PendingActiveItemRequest p){sentActiveRequest=BuildActiveItemRequest(p);activeUseLedger.RecordRequest(sentActiveRequest);}
        void RetireCheeseWheelSlot(int s){}void ClearActiveItemNextAllowedForSlot(int s){}
        bool ParticipantStillHoldsSlot(int s){return false;}Guid EnsureLocalIncarnation(){return participantId;}
        bool HandleActiveItemShieldEndResult(byte[] p,int i,uint n,byte f){return false;}
        bool HandleActiveItemCheeseEndResult(byte[] p,int i,uint n,byte f){return false;}
        bool ApplyEscapeOnThisProcess(TeleporterPrototypeItem i,Vector2 p,int s,uint o,byte b){throw new Exception();}
        bool ApplyEscapeRopeOnThisProcess(Vector2 p,int s,uint o){throw new Exception();}
        void StartCoroutine(object o){throw new Exception();}object ConfirmTeleporterMovement(PendingActiveItemRequest p,TeleporterUse t){throw new Exception();}
        void RollbackRejectedActiveItem(PendingActiveUseBatch b){throw new Exception();}
        internal int activeItemRetryCursor,activeItemStrikeSuppressed,activeItemUseInvalid,activeItemHealApplied,activeItemAckReclaims,activeItemAckRejected,
            activeItemAnswerSlotRebinds,activeItemAnswerConfirmationsSent,activeItemAnswerAcknowledgements,activeItemAnswerConfirmed,
            activeItemUseIndeterminateAnswers,activeItemUseDeferredAnswers,activeItemAnswerReacks,activeItemPresentationFailed,
            activeItemSummonAnnounced,activeItemRoomObjectAnnounced,activeItemPresentationPlayed;
        internal float activeItemHealAmountLast;internal string activeItemUseLast {get{return activeUseLedger.UseLast;}}
        // Native doubles. Keep the real damage-cooldown capture/restore expressions.
        class PickupState {public float damageCooldown;public int kind,pickupId,flags;}
        class RecoveryInventory {public int currency; public byte flags; public PickupState item=new PickupState();}
        static byte EquipmentKind(PickupObject p){throw new Exception();}
        static PickupState ReadPickupMessage(byte[] p,out int id,out Vector2 v){throw new Exception();}
        static bool IsCompletePacket(byte[] p){return false;}
        class LocalDrop {public PickupObject pickup;public DebrisObject debris;public uint epoch;public int floor;}
        class PendingDrop {public PickupState state;public byte[] packet;public bool rejected,durable;public LocalDrop escrow;public float sentAt,retractAt;public int retractNetId,retractAttempts;}
        bool IsHeartStorageDrop(PickupState s){return false;}
        // The ports run unchanged. This fixture has no native drops or callbacks to spawn them.
        class SpawnState {public void Enter(){throw new NotSupportedException("native pickup spawn");} public void Restore(bool previous){throw new NotSupportedException();}}
        class PickupLocalState {public readonly SpawnState spawn=new SpawnState();}
        readonly PickupLocalState pickupsLocalState=new PickupLocalState();bool spawningSharedPickup;
        static byte[] EncodePickupState(PickupState state){throw new NotSupportedException("native escrow");}
        void ApplyPickupState(PickupObject item,PickupState state,bool remote){throw new NotSupportedException("native escrow");}
        static void DetachPickupInteraction(PickupObject item){throw new NotSupportedException("native escrow");}
        class CrestRecoverySnapshot{}class NpcJailRecovery{}class NpcGunslingTask{}class NpcContribution{}class NpcWinchesterGame{}
        class NpcOxProgress{}class NpcShopRecovery{public object personal;}class PreparedNpcTradeRestore{}
        class GunSoulRecovery {public bool waiting; public uint personalSequence;}
        class HostCheckpoint {public Guid id; public uint epoch,layout;}
        class CoopLife {public Guid identity;}
        class VitalsEquipmentWire { public class Page { public uint revision; public int length,index,width; public string text; } }
        class PlayerVitals {public uint sequence,equipmentRevision,statusBits;public string equipText="";public float health,maximum,armor,damageTaken,armorLost,curse,lastPacket;public int deaths;public byte flags;public Vector2 hitboxOffset,hitboxSize;public bool equipmentComplete;public VitalsEquipmentWire.Page equipmentPage;}
        static void EncodeRecoveryInventory(RecoveryInventory inventory,RecoveryPickupRefs refs,BinaryWriter writer){
            writer.Write(inventory.currency);writer.Write(inventory.item.damageCooldown);
        }
        static RecoveryInventory DecodeRecoveryInventory(byte[] b,RecoveryPickupRefs refs){
            return new RecoveryInventory{currency=BitConverter.ToInt32(b,0),item=new PickupState{damageCooldown=BitConverter.ToSingle(b,4)}};
        }
        Action duringCapture;
        RecoveryInventory CaptureCrestRecoveryInventory(PlayerController player,out CrestRecoverySnapshot crest){
            crest=null;var inv=new RecoveryInventory{currency=player.carriedConsumables.Currency};
            var state=inv.item;var active=player.activeItems[0];
'@
    $r26Capture
@'
            if(duringCapture!=null)duringCapture();return inv;
        }
        int nativeInstalls;bool failInstall;
        void ApplyRecoveryInventory(PlayerController p,RecoveryInventory inv,GunSoulRecovery g){
            nativeInstalls++;
            if(failInstall)throw new InvalidDataException("native failure");
            var state=inv.item;var active=p.activeItems[0];
'@
    $r26Apply
@'
        }
        class SteamJoinTargets {public static bool IsSteamPeerAddress(string a){return false;}}
        static void ValidateNpcContributionJournal(ClientRecoveryJournal j){}
        class NpcTradeCodec {public static void ValidateOwner(byte[] b,Guid id,uint epoch,int floor){}}
        static void ValidateCrestRecovery(CrestRecoverySnapshot s,RecoveryInventory i,Guid id,uint epoch,int f){}
        class NpcOxSourceWire {public static bool Valid(NpcOxProgress p){return false;}}
        static void WriteVitalsRecord(byte[] b,int n,int slot,PlayerVitals v,string text=""){ReconnectWrite(b,n+4,v.sequence);}
        static PlayerVitals ReadVitalsRecord(byte[] b,int n){return b==null?null:new PlayerVitals{sequence=BitConverter.ToUInt32(b,n+4),equipText=b[n]==1?"1013,1015":""};}
        static List<int> RecoveryInventoryItems(RecoveryInventory i){return new List<int>{i.item.pickupId};}
        static string CardItemsText(List<int> ids){return ids[0].ToString();}
        class PlayerRunStats {public string cardItemsText;public readonly List<int> cardItems=new List<int>();}
        static PlayerRunStats ReadRunStatsRecord(byte[] b,int n){
            if(b==null)return null;
            var stats=new PlayerRunStats{cardItemsText="1013,1015"};stats.cardItems.Add(BitConverter.ToUInt16(b,n));stats.cardItems.Add(BitConverter.ToUInt16(b,n+2));return stats;
        }
        void WriteRunStatsRecord(byte[] b,int n,int slot,PlayerRunStats stats,bool network,string text,Func<int,int> map){
            Check(!network&&slot==2&&text=="1013,1015","checkpoint write uses recovery mapping");
            BitConverter.GetBytes((ushort)map(stats.cardItems[0])).CopyTo(b,n);BitConverter.GetBytes((ushort)map(stats.cardItems[1])).CopyTo(b,n+2);
        }
        static void WriteNpcContributions(BinaryWriter w,List<NpcContribution> l,RecoveryPickupRefs m){}
        static void WriteNpcTradeJournal(BinaryWriter w,byte[] b,RecoveryPickupRefs m){}
        static void WriteNpcJailRecovery(BinaryWriter w,NpcJailRecovery n){}
        static void WriteNpcGunslingTasks(BinaryWriter w,List<NpcGunslingTask> l,RecoveryPickupRefs m){}
        static void WriteNpcOxProgress(BinaryWriter w,NpcOxProgress x){}
        static void WriteGunSoulRecovery(BinaryWriter w,GunSoulRecovery g,RecoveryPickupRefs r){}
        static void WriteNpcShopRecovery(BinaryWriter w,NpcShopRecovery n,RecoveryPickupRefs m){}
        static void WriteNpcWinchesterGames(BinaryWriter w,List<NpcWinchesterGame> l,RecoveryPickupRefs m){}
        static void WriteCrestRecovery(BinaryWriter w,CrestRecoverySnapshot c){}
        static List<NpcContribution> ReadNpcContributions(BinaryReader r,RecoveryPickupRefs m){return new List<NpcContribution>();}
        static byte[] ReadNpcTradeJournal(BinaryReader r,RecoveryPickupRefs m){return new byte[0];}
        static NpcJailRecovery ReadNpcJailRecovery(BinaryReader r){return null;}
        static List<NpcGunslingTask> ReadNpcGunslingTasks(BinaryReader r,RecoveryInventory i,RecoveryPickupRefs m){return new List<NpcGunslingTask>();}
        static NpcOxProgress ReadNpcOxProgress(BinaryReader r){return null;}
        static GunSoulRecovery ReadGunSoulRecovery(BinaryReader r,RecoveryPickupRefs m){return new GunSoulRecovery();}
        static NpcShopRecovery ReadNpcShopRecovery(BinaryReader r,RecoveryPickupRefs m){return null;}
        static List<NpcWinchesterGame> ReadNpcWinchesterGames(BinaryReader r,RecoveryInventory i,RecoveryPickupRefs m){return new List<NpcWinchesterGame>();}
        static CrestRecoverySnapshot ReadCrestRecovery(BinaryReader r){return null;}
        static void ValidateRecoveryAssets(RecoveryInventory i){}
        ClientRecoveryJournal availableClientJournal;

        WalletApplication wallet=new WalletApplication{BranchId=Guid.NewGuid(),PendingBaselineId=Guid.NewGuid()};
        WalletApplication LocalWallet(){return wallet;}
        void TickTeleporterJournalPosition(){}
        string ConnectionText(PeerHandle h){return "127.0.0.1:7777";}
        GunSoulRecovery CaptureGunSoulRecovery(PlayerController p,uint x){return new GunSoulRecovery();}
        uint CaptureGunSoulPersonalSequence(){return 0;}
        NpcJailRecovery CaptureNpcJailRecovery(PlayerController p){return null;}
        NpcOxProgress CaptureNpcOxProgress(){return null;}
        NpcShopRecovery CaptureNpcShopRecovery(PlayerController p){return null;}
        List<NpcContribution> CaptureNpcContributions(RecoveryInventory i){return new List<NpcContribution>();}
        byte[] CaptureLocalNpcTrades(){return new byte[0];}
        List<NpcGunslingTask> CaptureNpcGunslingTasks(PlayerController p){return new List<NpcGunslingTask>();}
        List<NpcWinchesterGame> CaptureNpcWinchesterGames(PlayerController p){return new List<NpcWinchesterGame>();}
        uint gunSoulCompletedSequence;
        int npcHostJournalGeneration,npcTradeGeneration;
        EtgMultiplayerPlugin(){localVitals.sequence=1;}
        HashSet<int> completedPickupGrants=new HashSet<int>();
        Dictionary<int,PendingDrop> pendingDrops=new Dictionary<int,PendingDrop>();
        Dictionary<PlayerController,object> clientRecoveryCompletions=new Dictionary<PlayerController,object>();

        internal class FloorDescriptor {public uint epoch; public int generation,lobbyMembers;public bool restart,resume;}
        FloorDescriptor currentFloorDescriptor=new FloorDescriptor{epoch=5,generation=4};
        object clientLoadingFloor,clientInventoryPreparation;
        void WaitForIncomeRecoveryWrite(){}
        static bool NativeFloorReady(object f){return f!=null&&!GameManager.Instance.IsLoadingLevel;}
        bool ExplicitFloorRecoveryReady(){return true;}bool ClientFloorEstablished(){return true;}
        static List<NpcContribution> PrepareNpcContributionRecords(List<NpcContribution> rows){if(rows.Count!=0)throw new Exception();return rows;}
        PreparedNpcTradeRestore PrepareLocalNpcTrades(byte[] bytes){if(bytes.Length!=0)throw new Exception();return new PreparedNpcTradeRestore();}
        void ReconcileIncomeJournal(WalletApplication prepared){}
        void CancelNpcShopRecovery(ClientJournalRestore r){}
        void RequireClientInventoryPreparation(ClientRecoveryJournal j,PlayerController p){throw new Exception();}
        void RestoreCrestRecovery(CrestRecoverySnapshot s,PlayerController p){}
        static void RestoreNpcShopPersonal(PlayerController p,object o){throw new Exception();}
        void RestoreGunSoulRecoveryAppearance(PlayerController p,GunSoulRecovery g){}
        void RestoreNpcShopRecovery(ClientJournalRestore r){}
        static System.Reflection.FieldInfo NpcGiverPicked, NpcGiverRoom;
        static class NpcOxHeldItemRecovery {
            internal static void Restore(PlayerController p, byte flags, List<GameObject> created,
                System.Reflection.FieldInfo picked, System.Reflection.FieldInfo room) {}
        }
        void RestoreNpcJailRecovery(ClientJournalRestore r){}
        void RestoreNpcOxSources(ClientJournalRestore r){}void RestoreGunSoulPersonalSequence(uint n){}
        void QueueGunSoulRecoveryWorld(GunSoulRecovery g,int f,PlayerController p){}
        void InstallNpcContributionRecords(List<NpcContribution> c){}void InstallLocalNpcTrades(PreparedNpcTradeRestore t){}
        void RestoreNpcGunslingTasks(ClientJournalRestore r){}void RestoreNpcWinchesterGames(ClientJournalRestore r){}
        void RetainMountedCrestBindings(PlayerController p){}void CleanupNpcWinchesterRestore(ClientJournalRestore r){}
        void CleanupNpcGunslingRestore(ClientJournalRestore r){}
        Dictionary<int,CoopLife> coopLives=new Dictionary<int,CoopLife>();
        HostCheckpoint clientHostCheckpoint;
        string lastError;int clientRecoveryRestores;
        void SetRecoveryError(string e){lastError=e;}
        void TickGunSoulRecoveryWorld(){}
        void TickReady(){
            bool worldReady=true;float dt=0.01f;
'@
    $r26Restore
    $r26Timer
@'
        }
        void RepublishLocalDoctorPresentation(){}
        int published;
        void CompleteClientRecoveryHandshake(byte[] packet,PeerHandle handle){
            if(!ClientRecoveryHandshakeMatches(packet,handle))throw new Exception("wrong ACK");
            clientRecoveryGate.ClearRequirement();RequireRecovery(clientRecoveryGate.TryConsumePublishedHandshake(clientRecoveryHandshake),"consume");published++;
        }

        static int checks;const int N=8192;
        static void Check(bool b,string s){checks++;if(!b)throw new Exception(s);}
        static void Reject(Action action,string s){
            try{action();}catch(InvalidDataException){Check(true,s);return;}throw new Exception("accepted "+s);
        }
        static void Warm(string description,Action step){
            for(int i=0;i<512;i++)step();
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<N;i++)step();
            long n=GC.GetAllocatedBytesForCurrentThread()-start;
            Console.WriteLine("R26A {0} iterations={1} allocatedBytes={2}",description,N,n);
            Check(n==0,description);
        }
        static Mod Host(){
            var h=new Mod{hosting=true,IsClient=false,mySlot=0};
            for(int s=1;s<=3;s++)h.peers[new PeerHandle{id=s}]=new Peer{handle=new PeerHandle{id=s},assignedSlot=s};
            return h;
        }
        static void Ordinals(){
            GameManager.Instance=new GameManager();
            var owner=new Mod();owner.Connect(1,10,false);
            var b=new Mod();b.Connect(1,10,false,2);b.Identity(1,owner.participantId,10);
            var c=new Mod();c.Connect(1,10,false,3);c.Identity(1,owner.participantId,10);
            var h=Host();var sender=h.peers[new PeerHandle{id=1}];
            byte[] first=null;
            for(uint n=1;n<=3;n++){
                if(n>1){
                    h.RetireActiveItemAnswersForRebind(1,Guid.Empty);sender.incarnationId=Guid.NewGuid();
                    owner.Connect(1,9+n,false);
                    b.Identity(1,owner.participantId,9+n);
                    Check(owner.activeItemPending.Count==0&&owner.activeItemRestoredOrdinal==n-1,"rebind fence");
                }
                Vector2 point=new Vector2(n==3?28:4,9);
                uint ordinal=owner.SubmitActiveProfile(owner.heal,ActiveProfileHeal,point,false,0);
                Check(ordinal==n&&BitConverter.ToUInt32(owner.sentActiveRequest,12)==n,"monotonic wire ordinal");
                byte[] result=h.BuildActiveItemUsedPacket(1,81,n,ActiveProfileHeal,point,ActiveItemResultExecuted,0);
                var answer=new ActiveItemAnswer{result=1,ownerSlot=1,ownerAcked=true,profile=ActiveProfileHeal,
                    itemId=81,requestPoint=point,appliedPoint=point,generation=h.activeItemAnswerGeneration};
                h.ActiveItemAnswerTable(1,sender.incarnationId)[n]=answer;
                answer.consumers.Add(2);answer.consumers.Add(3);
                foreach(var observer in new[]{b,c}){
                    var seat=h.peers[new PeerHandle{id=observer.mySlot}];
                    answer.consumerIncarnations[observer.mySlot]=seat.incarnationId;
                    if(first!=null){
                        observer.HandleActiveItemUsed(first);
                        Check(BitConverter.ToUInt32(observer.ack,12)==1&&observer.activeItemHealApplied==n-1,"delayed old result");
                    }
                    observer.HandleActiveItemUsed(result);
                    byte[] receipt=observer.ack;
                    Check(observer.activeItemHealApplied==n&&receipt[5]==observer.mySlot&&receipt[25]==1
                        &&BitConverter.ToUInt32(receipt,12)==n&&BitConverter.ToSingle(receipt,16)==point.x,"new result/point");
                    observer.HandleActiveItemUsed(result);
                    Check(ReferenceEquals(receipt,observer.ack)&&observer.activeItemHealApplied==n,"same receipt, one heal");
                    h.HandleActiveItemAnswerConfirmation(seat,receipt,81,n,
                        new Vector2(BitConverter.ToSingle(receipt,16),BitConverter.ToSingle(receipt,20)),receipt[24],receipt[26]);
                }
                if(first==null)first=result;
                Check(answer.confirmed&&h.activeItemAckRejected==0,"host settles both observers");
            }
            owner.HandleActiveItemUsed(first);
            Check(owner.activeItemHealApplied==0,"retired owner result inert");
            owner.RestoreActiveItemOrdinal(128);
            Check(owner.SubmitActiveProfile(owner.heal,6,new Vector2(),false,0)==129,"journal reservation");
            owner.activeUseLedger.RestoreOrdinal(uint.MaxValue);
            Check(owner.SubmitActiveProfile(owner.heal,6,new Vector2(),false,0)==0,"no wrap");
            var assign=new byte[64];assign[5]=2;b.wireSessionId.ToByteArray().CopyTo(assign,24);
            b.activeUseLedger.RestoreOrdinal(13);ReconnectWrite(assign,40,20);b.mySlot=0;b.Assign(assign);
            Check(b.activeItemUseOrdinal==13&&b.ActiveItemAckLookup(1,2)!=null,"consumer reconnect");
            // Measure active-item state, not 8192 synthetic disconnects. A real binding
            // change also formats an income-domain cancellation log (Currency.cs).
            Warm("slot refresh + item retirement + observer receipt",delegate{
                b.Assign(assign);b.ClearLocalActiveItemBinding(2,2,false,false);
                if(b.activeItemUseOrdinal!=13||b.ActiveItemAckLookup(1,2)==null
                    ||!b.ApplyHealOnThisProcess(b.heal,1,2))throw new Exception("rebind");
            });
            Guid.NewGuid().ToByteArray().CopyTo(assign,24);b.Assign(assign);
            Check(b.activeItemUseOrdinal==0&&b.ActiveItemAckLookup(1,2)==null,"new session retires state");
        }
        static byte[] Credit(byte gen,float total,uint sequence){
            byte[] p=new byte[ActiveItemUseDatagramSize];p[4]=MsgDamageCredit;p[5]=gen;p[7]=Revision;
            ReconnectWrite(p,8,sequence);new ActiveEffectWord{F32=total}.Put(p,12);return p;
        }
        static void Admission(){
            var h=Host();Time.unscaledTime=1;h.RecordDamageCredit(300,false);
            h.NoteMidRunJoinAdmitted(2);
            Check(h.activeItemAnswerSlotRebinds==1,"new seat preparation retires its previous answers once");
            h.RecordDamageCredit(5,false);h.TickDamageCreditLedger();
            Check(BitConverter.ToSingle(h.outbox[1],12)==305&&BitConverter.ToSingle(h.outbox[2],12)==5,
                "first damage is relative to admission, not the first received packet");
            h.NoteMidRunJoinAdmitted(3);h.RecordDamageCredit(7,false);Time.unscaledTime++;
            h.gunSoulReset=new Reset{worldStarted=true};h.TickDamageCreditLedger();
            Check(h.damageCreditSentTotal==305,"world hold");
            h.gunSoulReset.phase=3;h.TickDamageCreditLedger();
            Check(BitConverter.ToSingle(h.outbox[1],12)==312&&BitConverter.ToSingle(h.outbox[2],12)==12
                &&BitConverter.ToSingle(h.outbox[3],12)==7,"independent cuts despite first packet loss");
            var late=new Mod{mySlot=2};GameManager.Instance=new GameManager();
            late.HandleDamageCredit(h.outbox[2]);late.HandleDamageCredit(h.outbox[2]);
            Check(GameManager.Instance.PrimaryPlayer.activeItems[0].CurrentDamageCooldown==388,"no pre-admission credit");
            h.peers[new PeerHandle{id=2}]=new Peer{assignedSlot=2};
            h.RecordDamageCredit(2,false);Time.unscaledTime++;h.TickDamageCreditLedger();
            Check(BitConverter.ToSingle(h.outbox[2],12)==14,"rebind retains cut");
            h.peers[new PeerHandle{id=3}].transportRecoveryPending=true;
            h.RecordDamageCredit(1,false);Time.unscaledTime++;h.TickDamageCreditLedger();
            Check(h.refused==1&&BitConverter.ToSingle(h.outbox[3],12)==9,"transport-gated target");
            h.peers[new PeerHandle{id=3}].transportRecoveryPending=false;
            h.blockedSlot=3;Time.unscaledTime++;h.TickDamageCreditLedger();
            Check(h.damageCreditDirtySlots==(1<<3)&&BitConverter.ToSingle(h.outbox[3],12)==9,"blocked retry stays dirty");
            h.blockedSlot=0;Time.unscaledTime++;h.TickDamageCreditLedger();
            Check(h.damageCreditDirtySlots==0&&BitConverter.ToSingle(h.outbox[3],12)==10,"retry without new damage");
            Warm("host 3-target cumulative flush + item/gun delta",delegate{
                Time.unscaledTime++;h.RecordDamageCredit(1,false);h.TickDamageCreditLedger();
                late.HandleDamageCredit(h.outbox[2]);late.HandleDamageCredit(h.outbox[2]);
            });
            Check(late.damageCreditAppliedTotal==15+512+N
                &&GameManager.Instance.PrimaryPlayer.inventory.AllGuns[0].applied==15+512+N,"warm work really ran");
            h.FloorReset();Time.unscaledTime++;h.RecordDamageCredit(4,false);h.TickDamageCreditLedger();
            Check(BitConverter.ToSingle(h.outbox[2],12)==4,"new floor has no old cut");
            h.NoteMidRunJoinAdmitted(3);Time.unscaledTime++;h.RecordDamageCredit(4,false);h.TickDamageCreditLedger();
            Check(BitConverter.ToSingle(h.outbox[2],12)==8&&BitConverter.ToSingle(h.outbox[3],12)==4,"seat offsets reset");
        }
        void FloorReset(){
'@
    $r26Answers
    $r26Damage
@'
        }
        static byte[] Snapshot(){
            var p=Instance=new Mod();p.Connect(1,10,false);GameManager.Instance=new GameManager();
            p.HandleDamageCredit(Credit(7,300,40));p.activeUseLedger.RestoreOrdinal(2);
            var j=p.CaptureClientJournal();
            Check(j.damageApplied==300&&j.damageGeneration==7&&j.damageSequence==40&&j.inventory.item.damageCooldown==100,
                "one inventory + ledger cut");
            p.duringCapture=delegate{p.HandleDamageCredit(Credit(7,305,41));};
            Reject(delegate{p.CaptureClientJournal();},"mixed cut");
            p.duringCapture=null;p.applyingDamageCredit=true;
            Reject(delegate{p.CaptureClientJournal();},"reentrant damage capture");p.applyingDamageCredit=false;
            byte[] encoded=null;
            foreach(bool catalog in new[]{false,true}){
                fixtureCatalog=new CompatPickupWireMap{HasExternal=catalog};
                byte[] b=EncodeClientJournal(j);encoded=PackRecoveryFile(2,b);
                Check(BitConverter.ToUInt16(encoded,4)==(catalog?21:20),"new disk version");
                var decoded=DecodeClientJournal(UnpackRecoveryFile(2,encoded));
                Check(decoded.address=="127.0.0.1:7777","journal keeps concrete peer");
                decoded.address="play.example.org:7777";
                Reject(delegate{ValidateClientJournal(decoded);},"hostname is not a stored peer identity");
                Check(decoded.damageWire==p.wireSessionId&&decoded.damageApplied==300&&decoded.damageGeneration==7
                    &&decoded.damageSequence==40&&decoded.inventory.item.damageCooldown==100&&decoded.activeItemUseOrdinal==130,
                    "CJ roundtrip");
                byte[] broken=(byte[])b.Clone();broken[broken.Length-29]^=1;
                Check(DecodeClientJournal(broken)==null,"bad damage tag");
                broken=(byte[])b.Clone();Array.Resize(ref broken,broken.Length-1);
                Check(DecodeClientJournal(broken)==null,"truncation");
                broken=(byte[])b.Clone();new ActiveEffectWord{F32=float.NaN}.Put(broken,broken.Length-8);
                Check(DecodeClientJournal(broken)==null,"nonfinite watermark");
                broken=(byte[])b.Clone();broken[broken.Length-9]=0;
                Check(DecodeClientJournal(broken)==null,"missing generation");
                byte[] legacy=(byte[])b.Clone();Array.Resize(ref legacy,legacy.Length-29);
                legacy=PackRecoveryFile(2,legacy);legacy[4]-=2;
                var old=DecodeClientJournal(UnpackRecoveryFile(2,legacy));
                Check(old!=null&&old.damageGeneration==0&&old.damageWire==Guid.Empty&&old.activeItemUseOrdinal==130,"legacy CJ");
                legacy[4]^=1;Check(UnpackRecoveryFile(2,legacy)==null,"wrong stock/catalog format");
                encoded[encoded.Length-1]^=1;Check(UnpackRecoveryFile(2,encoded)==null,"digest");encoded[encoded.Length-1]^=1;
            }
            return encoded;
        }
        static Mod Fresh(byte[] file,bool nextFloor=false,bool differentWire=false){
            var j=DecodeClientJournal(UnpackRecoveryFile(2,file));
            GameManager.Instance=new GameManager();
            var c=Instance=new Mod{participantId=j.identity,host=j.host,wireSessionId=differentWire?Guid.NewGuid():j.damageWire,
                myFloor=nextFloor?j.floor+1:j.floor,lastFollowedFloor=nextFloor?j.floor+1:j.floor}; c.clientRecoveryGate.StageJournal(j);
            c.currentFloorDescriptor=new FloorDescriptor{epoch=c.sessionEpoch,generation=c.myFloor};
            c.coopLives[1]=new CoopLife{identity=c.participantId};
            c.Connect(1,11,true);
            return c;
        }
        static void Damage(byte[] file){
            var c=Fresh(file);c.TickReady();
            var p=GameManager.Instance.PrimaryPlayer;
            Check(c.nativeInstalls==1&&c.damageCreditAppliedTotal==300&&p.activeItems[0].CurrentDamageCooldown==100,
                "native inventory and watermark installed");
            c.HandleDamageCredit(Credit(7,305,41)); c.HandleDamageCredit(Credit(7,305,41));
            c.HandleDamageCredit(Credit(7,299,39));c.HandleDamageCredit(Credit(7,-1,42));
            Check(p.activeItems[0].CurrentDamageCooldown==95&&p.inventory.AllGuns[0].applied==5,
                "first 305 - 300 = 5, duplicate and older inert");
            c.HandleDamageCredit(Credit(8,2,1));c.HandleDamageCredit(Credit(7,400,42));
            Check(p.activeItems[0].CurrentDamageCooldown==93&&c.damageCreditAppliedGeneration==8,"new generation + stale packet");
            c.HandleDamageCredit(Credit(8,3,2));p.IsGhost=true;c.HandleDamageCredit(Credit(8,20,3));
            p.IsGhost=false;c.HandleDamageCredit(Credit(8,22,4));
            Check(p.activeItems[0].CurrentDamageCooldown==90,"ghost watermark");
            c=Fresh(file);p=GameManager.Instance.PrimaryPlayer;
            var before=Credit(7,305,41);c.HandleDamageCredit(before);Array.Clear(before,0,before.Length);
            c.HandleDamageCredit(Credit(7,302,40));c.HandleDamageCredit(Credit(6,900,41));
            Check(p.activeItems[0].CurrentDamageCooldown==400,"before install no native application");
            c.TickReady();Check(p.activeItems[0].CurrentDamageCooldown==95,"deferred cumulative drains once");
            c=Fresh(file,true);c.TickReady();c.HandleDamageCredit(Credit(7,6,1));
            Check(GameManager.Instance.PrimaryPlayer.activeItems[0].CurrentDamageCooldown==94,"later floor cannot adopt");
            c=Fresh(file,false,true);c.TickReady();c.HandleDamageCredit(Credit(7,4,1));
            Check(GameManager.Instance.PrimaryPlayer.activeItems[0].CurrentDamageCooldown==96,"different authority wire");
            c=Fresh(file);c.failInstall=true;c.TickReady();
            Check(!c.clientRecoveryApplied&&c.damageCreditAppliedTotal==0&&c.handshake==null,"failed install cannot publish");
            c.failInstall=false;c.Connect(2,12,true);c.TickReady();
            Check(c.nativeInstalls==1&&c.handshake==null,"failed attempt stays quarantined");
        }
        byte[] AckFor(byte[] hello){
            byte[] a=BuildRecoveryHandshake(2,mySlot,sessionEpoch,myFloor,connectionProcessId);
            Array.Copy(hello,RecoveryHandshakeNonceOffset,a,RecoveryHandshakeNonceOffset,16);return a;
        }
        static void Reconnect(byte[] file){
            var c=Fresh(file);c.TickReady();var player=GameManager.Instance.PrimaryPlayer;
            ClientJournalRestore receipt; Check(c.clientJournalRestores.TryGetValue(player,out receipt),"receipt for installed player");var journal=c.pendingClientJournal;
            Check(receipt.completed&&c.clientRecoveryApplied&&c.handshake.Length==124,"initial native completion");
            var old=c.AckFor(c.handshake);var nonce=c.clientRecoveryHandshake.nonce;
            Check(c.ClientRecoveryHandshakeMatches(old,c.manualPeer),"first nonce");
            c.HandleDamageCredit(Credit(7,305,41));
            c.Connect(2,12,true);
            Check(!c.ClientJournalRestoreCommitted(journal)&&!c.ClientRecoveryHandshakeMatches(old,c.manualPeer),"old connection stale");
            var peer=c.peers[c.manualPeer];var host=c.remotePlayers[0];
            Action<string> deny=delegate(string s){
                Check(!c.TryRebindClientJournal(journal)&&receipt.binding==11&&c.clientRecoveryHandshake.nonce==nonce,s);
            };
            receipt.completed=false;deny("unfinished");receipt.completed=true;
            receipt.failed=true;deny("failed");receipt.failed=false;
            c.clientRecoveryCompletions[player]=new object();deny("quarantined ACK");c.clientRecoveryCompletions.Clear();
            c.localOriginBinding=11;deny("not a forward binding");c.localOriginBinding=12;
            peer.transportRecoveryPending=true;deny("transport pending");peer.transportRecoveryPending=false;
            peer.participantId=Guid.NewGuid();deny("wrong transport host");peer.participantId=Guid.Empty;
            host.participantId=Guid.NewGuid();deny("wrong host");host.participantId=journal.host;
            c.identityRosterCore.SetMask(0);deny("unadmitted host");c.identityRosterCore.SetMask(15);
            c.participantId=Guid.NewGuid();deny("participant");c.participantId=journal.identity;
            c.wireSessionId=Guid.NewGuid();deny("wire");c.wireSessionId=journal.damageWire;
            c.runId=Guid.NewGuid();deny("run");c.runId=receipt.run;
            c.sessionEpoch++;deny("epoch");c.sessionEpoch--;
            c.mySlot++;deny("slot");c.mySlot--;
            c.myFloor++;deny("floor");c.myFloor--;
            c.currentFloorDescriptor=new FloorDescriptor{epoch=c.sessionEpoch,generation=c.myFloor};
            deny("descriptor");c.currentFloorDescriptor=(FloorDescriptor)receipt.descriptor;
            c.clientLoadingFloor=new object();deny("loading");c.clientLoadingFloor=null;
            var root=GameManager.Instance.Dungeon;GameManager.Instance.Dungeon=new GameManager.World();deny("world");GameManager.Instance.Dungeon=root;
            var inv=player.inventory;player.inventory=new Inventory();deny("installed inventory");player.inventory=inv;
            c.SetWalletRestored(false);deny("wallet");c.SetWalletRestored(true);
            Check(!c.incomeBaselineInstalled&&!c.liveCoinsInstalled,"binding cancels network baseline");
            c.wallet.BranchId=Guid.NewGuid();deny("lost wallet cut");c.wallet.BranchId=journal.incomeBranch;
            var installedWallet=c.wallet;c.wallet=new WalletApplication();deny("replaced wallet");c.wallet=installedWallet;
            var vitals=c.localVitals;c.localVitalsCheckpoint.InstallCheckpointSnapshot(new PlayerVitals());deny("vitals");c.localVitalsCheckpoint.InstallCheckpointSnapshot(vitals);
            journal.damageApplied++;deny("payload changed");journal.damageApplied--;
            c.clientRecoveryGate.StageJournal(DecodeClientJournal(EncodeClientJournal(journal)));deny("replaced journal");c.clientRecoveryGate.StageJournal(journal);
            GameManager.Instance.PrimaryPlayer=new PlayerController();deny("player");GameManager.Instance.PrimaryPlayer=player;
            c.clientRecoveryProgress.StageHandshake(old);c.TickReady();
            Check(c.ClientJournalRestoreCommitted(journal)&&c.clientRecoveryHandshake.nonce!=nonce&&c.NoPendingAck()&&!c.ClientRecoveryHandshakeMatches(old,c.manualPeer),
                "current replacement, fresh nonce");
            Check(!c.incomeBaselineInstalled&&!c.liveCoinsInstalled,"reauthentication cannot install network state");
            Check(c.nativeInstalls==1&&player.warps==1&&c.clientRecoveryRestores==1&&c.damageCreditAppliedTotal==305,
                "no second native install or credit rollback");
            c.clientRecoveryProgress.StageHandshake(old);c.pendingRecoveryHandshakePeer=c.manualPeer;c.TickPendingRecoveryHandshake();
            ReadinessBlockMask mask;
            Check(c.published==0&&c.ComputeClientGameplayReadiness(out mask)==ClientGameplayReadiness.RestoringState,
                "stale ACK cannot release input");
            var second=c.AckFor(c.handshake);c.Connect(2,13,true);c.clientRecoveryProgress.RejectJournalReceipt();c.TickReady();
            Check(c.ClientJournalRestoreCommitted(journal)&&c.nativeInstalls==1&&player.warps==1
                &&!c.ClientRecoveryHandshakeMatches(second,c.manualPeer),"same handle, transaction retry without replay");
            Warm("installed owner/world + redundant rebind rejection",delegate{
                var port=new RecoveryCommitPort(c);
                if(!port.OwnerCurrent(receipt)||!port.Identified(receipt)||!c.ClientJournalRestoreCommitted(journal,false)
                    ||!port.InstallCurrent(receipt)||c.TryRebindClientJournal(journal))throw new Exception("owner");
            });
            c.clientRecoveryProgress.StageHandshake(c.AckFor(c.handshake));c.pendingRecoveryHandshakePeer=c.manualPeer;
            c.TickPendingRecoveryHandshake();
            Check(c.published==1&&c.ComputeClientGameplayReadiness(out mask)==ClientGameplayReadiness.Ready,"fresh ACK ready");
            c=Fresh(file);c.TickReady();player=GameManager.Instance.PrimaryPlayer;
            c.myFloor++;c.lastFollowedFloor++;GameManager.Instance.Dungeon=new GameManager.World();
            c.currentFloorDescriptor=new FloorDescriptor{epoch=c.sessionEpoch-1,generation=c.myFloor};
            Reject(delegate{c.RestoreClientJournal(c.pendingClientJournal);},"wrong descriptor epoch");
            c.currentFloorDescriptor.epoch=c.sessionEpoch;c.currentFloorDescriptor.generation--;
            Reject(delegate{c.RestoreClientJournal(c.pendingClientJournal);},"wrong descriptor generation");
            c.currentFloorDescriptor.generation=c.myFloor;
            c.RestoreClientJournal(c.pendingClientJournal);
            Check(c.ClientJournalRestoreCommitted(c.pendingClientJournal)&&c.nativeInstalls==1,"normal forward renewal");
        }
        static void RecordReferences(){
            Instance=new Mod();
            fixtureCatalog=new CompatPickupWireMap();
            var stock=RecoveryPickupRefs.WriteHeader(new BinaryWriter(Stream.Null));
            fixtureCatalog=new CompatPickupWireMap{HasExternal=true};
            var refs=RecoveryPickupRefs.WriteHeader(new BinaryWriter(Stream.Null));
            var b=new byte[9];b[1]=1;
            Check(ReadRecoveryVitals(null,0,refs)==null&&ReadRecoveryVitals(b,1,refs).equipText=="1003,1005","vitals null or local equipment");
            Check(ReadRecoveryStatsRecord(null,0,refs)==null,"invalid statistics remain null");
            BitConverter.GetBytes((ushort)1013).CopyTo(b,1);BitConverter.GetBytes((ushort)1015).CopyTo(b,3);
            var stats=ReadRecoveryStatsRecord(b,1,refs);
            Check(stats.cardItems.Count==2&&stats.cardItems[0]==1003&&stats.cardItems[1]==1005&&stats.cardItemsText=="1003,1005","local card IDs in order and text");
            Array.Clear(b,0,b.Length);
            Check(Instance.WriteRecoveryStatsRecord(b,1,2,stats,refs)=="1013,1015"&&b[0]==0&&BitConverter.ToUInt16(b,1)==1013&&BitConverter.ToUInt16(b,3)==1015,"write card IDs and full equipment text");
            using(var ms=new MemoryStream())
            using(var reader=new BinaryReader(ms)){
                var inv=new RecoveryInventory();inv.item.pickupId=42;
                Check(ReadRecoveryEquipmentText(reader,inv,stock)=="42","legacy absent suffix uses local inventory");
                bool rejected=false;
                try{ReadRecoveryEquipmentText(reader,inv,refs);}catch(EndOfStreamException){rejected=true;}
                Check(rejected,"stamped absent suffix rejected");
                var writer=new BinaryWriter(ms);writer.Write("");writer.Write("1013,1015");writer.Flush();ms.Position=0;
                Check(ReadRecoveryEquipmentText(reader,null,refs)=="","empty suffix is not absent");
                Check(ReadRecoveryEquipmentText(reader,null,refs)=="1003,1005"&&ms.Position==ms.Length,"present suffix translated once");
            }
        }
        public static int Main(){
            try{
                Check(Revision==255,"protocol");
                RecordReferences();Ordinals();Admission();var file=Snapshot();Damage(file);Reconnect(file);
                Console.WriteLine("R26A PASS checks={0} failures=0 warm={1} allocatedBytes=0 wire={2} compat={3} nativeUnityExecution=false network=false",
                    checks,N,Revision,CompatibilityRevision);
                return 0;
            }catch(Exception ex){Console.Error.WriteLine("R26A FAIL checks={0} failures=1 {1}",checks,ex);return 1;}
        }
    }
}
'@
) -join [Environment]::NewLine

$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$dir = Join-Path $env:TEMP ('.r26a-' + [guid]::NewGuid().ToString('N'))
$cs = Join-Path $dir 'Session.cs'
$exe = Join-Path $dir 'Session.exe'
foreach ($inputPath in $r26Inputs) { Plain $inputPath }
$oldTemp,$oldTmp = $env:TEMP,$env:TMP
$null = New-Item -ItemType Directory -Path $dir
try {
    Plain $dir
    $env:TEMP=$env:TMP=$dir
    [IO.File]::WriteAllText($cs,$code)
    Plain $cs
    & "$fw\csc.exe" /nologo /noconfig /utf8output /target:exe /langversion:5 /optimize+ /codepage:65001 /nowarn:0649,0414,0169,0162,0660,0661 "/r:$fw\System.dll" "/r:$fw\System.Core.dll" "/out:$exe" $cs @r26Inputs
    if ($LASTEXITCODE -ne 0) { throw "C# 5 compilation failed: $LASTEXITCODE" }
    Plain $exe
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "R26A failed: $LASTEXITCODE" }
} finally {
    $env:TEMP,$env:TMP=$oldTemp,$oldTmp
    Plain $dir
    foreach ($f in $cs,$exe) {
        if (Test-Path -LiteralPath $f) { Plain $f; [IO.File]::Delete($f) }
    }
    [IO.Directory]::Delete($dir,$false)
}
