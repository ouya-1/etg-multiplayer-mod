# R22A: Roslyn C# 5 with .NET Framework references; execute the compiled library in pwsh/CoreCLR.
# Real Hello / HeartStorage / envelope / pickup wire and drop handlers. Stub Unity, transport and unrelated game systems.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function Plain([string]$file) {
    $entry = Get-Item -LiteralPath $file -Force
    if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $file" }
}
for ($ancestor = [IO.DirectoryInfo]$root; $ancestor; $ancestor = $ancestor.Parent) { Plain $ancestor.FullName }
Plain (Join-Path $root 'src')
. (Join-Path $PSScriptRoot '../Gameplay/helpers/GameplayOfflineCompilation.ps1')
$byLeaf = Get-H2UnitIndex (Join-Path $root 'src')
$src = @{}
function Source([string]$name) {
    $path = $byLeaf.get_Item("EtgMultiplayer$name.cs")
    Plain $path
    $src[$name] = [IO.File]::ReadAllText($path)
    return $path
}
$files = foreach ($name in 'HeartStorage','HeartStorageWire','CompatCatalogHello','TeamEntryWire',
    'WireSessionAdmissionIdentityCore','RosterAnnouncementLedgerCore','EnemyReplicaRecoveryCore','PickupGrantAndIdentityCore') { Source $name }
foreach ($name in 'Protocol','World','HeartStorageDrops','PickupState','Pickups','Identity','SessionAuthorityAccess','ProjectileDescriptor','GunSoulResetOwnershipCore') { $null = Source $name }
function Part($name,$first,$next) {
    $s = $src[$name]
    $i = $s.IndexOf($first,[StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $name $first" }
    $j = $s.IndexOf($next,$i+$first.Length,[StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing $name $next" }
    $s.Substring($i,$j-$i)
}
function Member($name,$first,[int]$indent=8) {
    $m = [regex]::Match($src[$name],'(?ms)^ {'+$indent+'}'+[regex]::Escape($first)+'.*?^ {'+$indent+'}\}')
    if (!$m.Success) { throw "Missing $name $first" }
    $m.Value + [Environment]::NewLine
}

$cs = @'
using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;
using HarmonyLib;
using W = EtgMultiplayer.EtgMultiplayerHeartStorageWire;
using IdentityWireBits = EtgMultiplayer.ParticipantIdentityFlow.IdentityWireBits;
namespace Dungeonator { public enum CellType { FLOOR, PIT } }
namespace UnityEngine {
    public static class Time { public static float unscaledTime=10f; }
    public struct Vector2 { public float x,y; public Vector2(float a,float b) { x=a; y=b; } }
    public struct Vector3 { public static Vector3 zero; }
    static class Mathf { public static int FloorToInt(float v) { return (int)Math.Floor(v); } }
    class Renderer { public bool enabled; }
    class GameObject {
        public static GameObject FindGameObjectWithTag(string s) { return null; }
        public T GetComponent<T>() where T:class { return null; }
        public T[] GetComponentsInChildren<T>(bool b) { return new T[0]; }
        public void SetActive(bool active) {}
    }
}
namespace HarmonyLib {
    class Harmony { public void Patch(MethodInfo m, HarmonyMethod prefix=null,HarmonyMethod postfix=null,HarmonyMethod finalizer=null) {} }
    class HarmonyMethod { public HarmonyMethod(MethodInfo m) {} }
    static class AccessTools { public static MethodInfo Method(Type type,string method,Type[] args) { return null; } }
}
namespace EtgMultiplayer {
    using Dungeonator;
    internal struct PeerHandle { public int id; public bool IsValid { get { return id>0; } } }
'@
$cs += [Environment]::NewLine
foreach ($type in 'public static class WireProtocol','public sealed class OriginBindingTable','public struct WireEnvelope','public static class EnvelopeCodec') {
    $cs += Member Protocol $type 4
}
$cs += Part ProjectileDescriptor 'public static class ContentManifest' '// The pre-R5 hello'
$identityIndex = New-TestInputIndex -SourceDirectory (Join-Path $root src)
$flowType = 'EtgMultiplayer.ParticipantIdentityFlow'
$pluginType = 'EtgMultiplayer.EtgMultiplayerPlugin'
$portType = Get-TestMember -Index $identityIndex -Id 'T:EtgMultiplayer.EtgMultiplayerPlugin.ParticipantIdentityPort'
if ($portType.Path -ine $byLeaf.get_Item('EtgMultiplayerSessionAuthorityAccess.cs')) {
    throw 'ParticipantIdentityPort must be the SessionAuthorityAccess production port'
}
$portHeader = $portType.Source.Substring(0,$portType.Node.OpenBraceToken.Span.End-$portType.Node.SpanStart)
$portOwner = (Get-TestMember -Index $identityIndex -TypeName ($pluginType+'+ParticipantIdentityPort') -Kind Field -Name owner).Source
$portCtors = @($portType.Node.Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorDeclarationSyntax] -and
    $_.ParameterList.Parameters.Count -eq 1 -and $_.ParameterList.Parameters[0].Type.ToString() -ceq 'EtgMultiplayerPlugin'
})
if ($portCtors.Count -ne 1) { throw 'Expected the actual ParticipantIdentityPort constructor' }
$flowMembers = foreach ($method in 'BeginWireSession','EnsureWireSession','ReadParticipantId','BindPeerOrigin',
    'ReleasePeerOrigin','ApplyMeshRosterPolicy','HandleParticipantHello','BuildSlotAssignment','ParticipantForSlot') {
    (Get-TestMember -Index $identityIndex -TypeName $flowType -Kind Method -Name $method).Source
}
$portNames = @([regex]::Matches(($flowMembers -join '
'), '\bport\.(\w+)') |
    ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
$identityFlow = $flowMembers -join [Environment]::NewLine
# Game-content discovery is intentionally a ready-catalog test boundary, as in the original fixture.
$identityFlow = $identityFlow.Replace('LocalContentFingerprint(port)', 'port.LocalContentFingerprint()').
    Replace('NoteContentDeferral(port, "host")', 'port.NoteContentDeferral("host")').
    Replace('Foyer.DoMainMenu', 'EtgMultiplayerPlugin.Foyer.DoMainMenu')
$cs += @(
    '}' # Close ContentManifest after its projected constants.
    (Get-TestMember -Index $identityIndex -Id 'T:EtgMultiplayer.WireSessionKey').Source
    'internal sealed class ParticipantIdentityFlow {'
    (Get-TestMember -Index $identityIndex -Id 'T:EtgMultiplayer.ParticipantIdentityFlow.IdentityWireBits').Source
    (Get-TestMember -Index $identityIndex -TypeName $flowType -Kind Field -Name ProtocolRevision).Source
    (Get-TestMember -Index $identityIndex -TypeName $flowType -Kind Field -Name HelloRequesterBoundBlankAck).Source
    (Get-TestMember -Index $identityIndex -TypeName $flowType -Kind Field -Name MsgHello).Source
    (Get-TestMember -Index $identityIndex -TypeName $flowType -Kind Method -Name DeriveGuid).Source
    $identityFlow
    '} public partial class EtgMultiplayerPlugin {'
    $portHeader
    $portOwner
    $portCtors[0].ToString()
    'internal uint LocalContentFingerprint(){return owner.LocalContentFingerprint();}'
    'internal void NoteContentDeferral(string side){owner.NoteContentDeferral(side);}'
    foreach ($portName in $portNames) {
        $portKind = if ($identityFlow -cmatch ('\bport\.'+$portName+'\s*\(')) { 'Method' } else { 'Property' }
        $portSource = if ($portName -ceq 'BuildPacket') {
            # No game DLL is loaded: select this C# signature syntactically; the fixture supplies Vector3.
            $build = @($portType.Node.Members | Where-Object {
                $_.Identifier.ValueText -ceq 'BuildPacket' -and
                (@($_.ParameterList.Parameters | ForEach-Object { $_.Type.ToString() }) -join ',') -ceq 'byte,byte,UnityEngine.Vector3,byte'
            })
            if ($build.Count -ne 1) { throw 'Missing actual ParticipantIdentityPort.BuildPacket' }
            $build[0].ToString()
        } else {
            (Get-TestMember -Index $identityIndex -TypeName ($pluginType+'+ParticipantIdentityPort') -Kind $portKind -Name $portName).Source
        }
        $portSource.Replace('EtgMultiplayer.CompositeHostTransport', 'Hybrid').Replace('EtgMultiplayer.ITransport', 'Hybrid').
            Replace('EtgMultiplayer.CompatPickupWireMap', 'CompatPickupWireMap')
    }
    '}'
    (Get-TestMember -Index $identityIndex -TypeName $pluginType -Kind Field -Name steamUnexpectedPeers).Source
    foreach ($method in 'NoteUnexpectedSteamPeer','ReadParticipantId','BindPeerOrigin','ReleasePeerOrigin','HandleParticipantHello','BuildSlotAssignment','ParticipantForSlot') {
        (Get-TestMember -Index $identityIndex -TypeName $pluginType -Kind Method -Name $method).Source
    }
) -join [Environment]::NewLine
$cs += [Environment]::NewLine
$cs += Part HeartStorageDrops 'private const int HeartStorageDropSource' 'private void InstallHeartStorageDropHooks('
$cs += 'class ResetOwner { internal Reset gunSoulReset;' + (Part GunSoulResetOwnershipCore 'internal void BufferWorldPacket(' 'private sealed class GunSoulResetPlan') + '}'
$cs += Member HeartStorageDrops 'private static bool IsHeartStorageDrop('
$cs += Part PickupState 'private const int MaxPickupStateBytes' 'private static readonly FieldInfo'
$cs += (Get-TestMember -Index (New-TestInputIndex -SourceFiles @(Source PickupState)) -Id 'T:EtgMultiplayer.EtgMultiplayerPlugin.PickupState').Source
$cs += Part PickupState 'private static int PickupStateEncodedSize(' '// Rebuilds a duct-taped volley'
$cs += Part Pickups 'private const byte MsgPickupDrop =' 'private void RememberSharedKeyChimeClaim('
$cs += Part Pickups 'private sealed class NetPickup' 'private sealed class PickupOutcome'
$cs += Member Pickups 'private sealed class DropReceiptWindow'
$cs += Part Pickups 'private readonly Dictionary<int, NetPickup> netPickupsById' 'private readonly Dictionary<int, byte[]> pendingPickupSpawns'
$cs += Part Pickups '[System.Runtime.InteropServices.StructLayout(' 'public static void DirectPrefabGrantPrefix('
foreach ($sig in 'private bool CanAdmitLocalPickupDrop(', 'private void GroundedLocalDrop(', 'private void SendPendingDrop(',
                  'private void HandlePickupDrop(', 'private void SendPickupDropReceipt(', 'private void HandlePickupDropAck(') {
    $cs += Member Pickups $sig
}
foreach ($sig in 'private byte[] WrapWithScope(', 'private byte[] WrapWorldPacket(', 'private SendResult SendWrappedPoseForOrigin(',
                  'private bool IsWorldSessionEnvelopeReady(', 'private ushort CurrentWorldFloor(', 'private bool BroadcastWorldPacket(',
                  'private void SendWorldPacket(', 'private byte[] WrapRunPacket(', 'private void SendRunPacket(') {
    $cs += Member World $sig
}
$cs += @'

        // Game boundaries. The send sink synchronously takes a copy, never keeps a rented buffer.
        const int MaxPeers=3, PacketSize=24, WorldEnvelopeSize=WireProtocol.EnvelopeSize, NpcJailKeyId=392;
        const byte ProtocolRevision=WireProtocol.Revision, MsgBlankAck=0x84, MsgSlotAssign=3,
            MsgReject=8, RejectReasonProtocol=4, RejectReasonContentManifest=5;
        const float PeerTimeout=8f;
        const uint Magic=WireProtocol.Magic;
        static EtgMultiplayerPlugin Instance;
        bool IsClient, hosting, sessionStarted=true, TransportReady=true, HasManualPeer=true, verboseLogs;
        readonly WireSessionAdmissionIdentityCore.State wireAdmission=new WireSessionAdmissionIdentityCore.State();
        readonly RosterAnnouncementLedgerCore rosterAnnouncements=new RosterAnnouncementLedgerCore();
        readonly EnemyReplicaRecoveryCore enemyReplicaRecovery=new EnemyReplicaRecoveryCore();
        readonly PickupGrantAndIdentityCore pickupGrantAndIdentity=new PickupGrantAndIdentityCore();
        int nextDropId {get{return pickupGrantAndIdentity.NextDropId;}}
        int nextPickupNetId {get{return pickupGrantAndIdentity.NextPickupNetId;}}
        EtgMultiplayerPlugin(){wireAdmission.BeginHost(Guid.NewGuid()); pickupGrantAndIdentity.ObserveTradePickup(99);}
        void ClearGoopState(){throw new NotSupportedException();} void ResetGoopWireSession(){throw new NotSupportedException();}
        int hostFloorCounter=3, myFloor=3;
        byte mySlot;
        uint localOriginBinding, currentEnvelopeBinding, sessionEpoch=77, rosterRevision;
        Guid participantId=Guid.NewGuid(), localIncarnationId;
        Guid wireSessionId { get { return wireAdmission.WireSessionId; } set { wireAdmission.AcceptClient(value); } }
        uint connectionNonce;
        long wireSessionHolders;
        int boundPort=7777;
        OriginBindingTable originBindings = new OriginBindingTable();
        PeerHandle manualPeer = new PeerHandle { id=41 };
        Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
        Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
        Dictionary<Guid,Peer> participants = new Dictionary<Guid,Peer>();
        Guid hostMeshLegacyWire;
        internal class Peer {
            public bool associatedMeshes;
            public PeerHandle handle;
            public int assignedSlot,lastDropOperation,loadedFloor,floorReplayedFloor,
                drillRoomReplayCursor,drillRoomAcknowledgedCursor,drillRoomReplayCut,spiceStage,superhotFloor;
            public uint originBinding,spiceSequence,cloverSequence,superhotSequence;
            public Guid processIdentity,participantId,incarnationId,admissionAttempt;
            public bool contentVerified,recoveryRequired,hostResumeRequired,playerShotShell,stablePoof,checkpointDeflate,
                drillRoomReplayStarted,hasClover,hasChestFriendship,hasBankBag;
            public float lastRx,drillRoomRetryAt;
            public object hostResumeSender,superhot;
        }
        static class HeartDispenser { public static int CurrentHalfHeartsStored; public static bool DispenserOnFloor=true; }
        class PlayerController { public PlayerController healthHaver; public float GetCurrentHealthPercentage(){return 1f;} }
        class PickupObject {
            public bool enabled,CanBeSold,IgnoredByRat,ClearIgnoredByRatFlagOnPickup;
            public int instanceId; public int GetInstanceID(){return instanceId;}
            public GameObject gameObject = new GameObject(); public Transform transform = new Transform();
        }
        class Transform { public Vector2 position; }
        class HealthPickup : PickupObject { public float healAmount=0.5f,armorAmount; }
        const int CompanionClearDrop = -1678002, PassiveClearDrop = -1678003;
        const int NpcPersonalKeyDrop=-1678007;
        class KeyBulletPickup : PickupObject {}
        bool CreditSharedKeyPickup(int netId, KeyBulletPickup key) { throw new Exception("unexpected personal key credit"); }
        void CompleteNpcPersonalKey(PickupObject key) { throw new Exception("unexpected personal key receipt"); }
        const int ShovelDrop=-1678004,BottleReturn=-1678005,DispenserReturn=-1678006;
        bool ResolveGeneratedLoot(Peer peer,PickupState request,int source,PickupObject reward,Vector2 position,out PickupState state,out Guid owner,out Action commit){
            throw new Exception("heart routed as generated loot");
        }
        class OwnerRoomClearDrop { public int operation = 0; public PickupObject personalKey; }
        readonly List<OwnerRoomClearDrop> pendingRoomClearDrops = new List<OwnerRoomClearDrop>();
        bool ResolveOwnerRoomClearDrop(Peer peer, int source, PickupObject reward, Vector2 position,
            out PickupState state, out Guid owner) { throw new Exception("heart routed as room reward"); }
        class Gun : PickupObject { public void GetRidOfMinimapIcon(){} }
        class MetronomeItem : PickupObject { public void MidGameSerialize(List<object> list){} public void MidGameDeserialize(List<object> list){} }
        class DebrisObject { public GameObject gameObject=new GameObject(); }
        class RewardPedestal {} class RainbowLootGroup {}
        class SellCellController { public void AttemptSellItem(PickupObject obj){} }
        class DungeonData {
            public CellType type=CellType.FLOOR; public bool fallingPrevented;
            public bool CheckInBoundsAndValid(int x,int y){return true;}
            public DungeonData this[int x,int y] { get {return this;} }
        }
        class GameManager {
            public static GameManager Instance=new GameManager();
            public GameManager Dungeon {get{return this;}}
            public DungeonData data=new DungeonData();
        }
        static class PickupObjectDatabase {
            static HealthPickup item=new HealthPickup();
            public static PickupObject GetById(int id){return id==73?item:null;}
        }
        internal class CompatPickupWireMap {
            public const int FirstExternal=32768;
            public const byte GroundExternalIdFlag=128,GroundExternalGunLinkFlag=64;
            public ulong CatalogStamp=443,LayoutStamp=991;
            public int ToWirePickupId(int id,bool gun=false){return id;}
            public int FromWirePickupId(int id,bool gun=false){return id;}
        }
        CompatPickupWireMap pickupWireMap=new CompatPickupWireMap();
        static byte[] BuildPacket(byte type,byte slot,Vector3 pos,byte identity=0) {
            byte[] b=new byte[PacketSize]; IdentityWireBits.Write(b,0,Magic); b[4]=type;b[5]=slot;b[6]=identity;return b;
        }
        static bool IsFinite(float f){return !float.IsInfinity(f)&&!float.IsNaN(f);}
        static byte EquipmentKind(PickupObject o){return (byte)(o is HealthPickup?4:1);}
        static PickupState CapturePickupState(PickupObject o){return new PickupState {kind=4,pickupId=73,timeCooldown=.5f};}
        void InstallHeartStorageDropHooks(Harmony h){}
        void LogBoth(string s){}
        void CommitHostPickup(NetPickup n,byte slot){n.claimed=true;}
        int destroyed,createdDrops,published,localDropsGrounded,dropAckKeptLocal;
        bool capacity=true, failSpawn, throwAfterTrack;
        object hostCheckpointBarrier;
        Action nestedSpawn, onCapacity, onSend;
        void DestroyGroundPickup(PickupObject o,string reason){DestroyGroundPickup(o,reason,null);}
        void DestroyGroundPickup(PickupObject o,string reason,DebrisObject debris){destroyed++;}
        bool CanCreateEnemyDummies(){return true;}
        bool HasHostPickupCapacity(){
            if(onCapacity!=null){Action a=onCapacity; onCapacity=null; a();}
            return capacity;
        }
        NetPickup CreateOwnedSharedPickup(int id,PickupState s,Vector2 pos,Guid owner) {
            if(failSpawn) return null;
            if(nestedSpawn!=null){Action a=nestedSpawn; nestedSpawn=null; a();}
            NetPickup item=new NetPickup {netId=id,state=s,owner=owner,pickup=new HealthPickup()};
            netPickupsById.Add(id,item); createdDrops++;
            if(throwAfterTrack) throw new InvalidOperationException("after TrackPickup");
            return item;
        }
        void PublishPickupDefinition(NetPickup n){published++;}
        void HandleNpcRewardGrounded(PickupObject p,DebrisObject d,ref bool b){}
        void TraceNpcRewardOrigin(PickupObject p,string s,DebrisObject d){} void FlushNpcRewardReceipt(PickupObject p){}
        bool IsPersonalBossDrop(PickupObject p,PickupState s){return false;}
        static bool IsOrdinarySharedKey(PickupObject item){return false;}
        void RegisterOwnedHostPickup(int i,PickupObject p,Guid g){} void RegisterPersonalWorldLoot(PickupObject p,PickupState s,bool b){}
        bool PersistClientRecovery(){return true;} void DetachPickupInteraction(PickupObject p){}
        bool LocalGameReclaimed(PickupObject p){return false;} void MarkClientRecoveryDirty(){}
        void SendPickupRetract(int n,int o){}
        bool RemoteIdentityAdmitted(int slot,uint binding,Peer p){return slot==0 && p.originBinding==binding;}

        internal class SuperhotSample {} class AdrenalineRoomState { public HashSet<uint> RemoteAttempts = new HashSet<uint>(); }
        Dictionary<int,AdrenalineRoomState> adrenalineRooms=new Dictionary<int,AdrenalineRoomState>();
        internal class PlayerShotProductionTarget {}
        PlayerShotProductionTarget[] playerShotAcceptedRecipients=new PlayerShotProductionTarget[3];
        PlayerShotProductionTarget CapturePlayerShotTarget(Peer p){return null;}
        static bool SamePlayerShotTarget(PlayerShotProductionTarget a,PlayerShotProductionTarget b){return false;}
        void ClearSlotVitalsEquipment(int s){} void RetirePlayerShotPeer(Peer p){} void RetireCoinAnnounceWindow(Guid g, Guid h){}
        long contentManifestDeferred,contentManifestMatches;
        byte lobbyStage,lobbyLoadMembers;
        bool contentGateReadyLogged,lobbyReturning,lobbyGameplayBegun,teamEntryCommitted;
        internal static class Foyer { public static bool DoMainMenu; }
        HashSet<Guid> lobbyRemovedIdentities=new HashSet<Guid>();
        HashSet<string> lobbyRemovedSteamIds=new HashSet<string>();
        internal class Hybrid { public void ForgetPeer(PeerHandle h){} }
        Hybrid hybridHostTransport,activeTransport;
        uint LocalContentFingerprint(){return 35u;} void NoteContentDeferral(string s){}
        bool steamPeer;
        byte rejectReason;
        bool IsSteamPeerHandle(PeerHandle h){return steamPeer;} string SteamIdOfPeer(PeerHandle h){return "";}
        void QueueLobbyRemoval(Guid g,Guid a,PeerHandle h,int s,bool b){}
        bool MidRunJoinAllowedInCurrentScene(){return true;} int NextFreeSlot(){return 1;}
        bool BindSteamParticipant(PeerHandle h,Guid g,int s){return false;}
        int newSeats, rebinds, chestRebinds, shotRetirements, refused;
        void ReleaseSteamParticipant(Guid g){} void NoteMidRunJoinAdmitted(int s){Check(s==1,"new seat"); newSeats++;}
        void CloseHostPeer(PeerHandle h,string reason){} void RemovePeerAndRetire(PeerHandle h){peers.Remove(h);}
        void DiscardConnectionWork(Peer p){ReleasePeerOrigin(p);}
        void CaptureDrillParticipantPosition(Peer p){} void MarkHostChestCarriesAwaitingRebind(int s){chestRebinds++;}
        void RetireActiveItemAnswersForRebind(int s,Guid id){Check(s==1 && id==Guid.Empty,"rebind target"); rebinds++;}
        void ForceRetirePlayerShotSlot(int s){shotRetirements++;}
        bool HostAllowsNoJournalFallback(Guid g){return false;} void RemoveRemotePlayer(int s){}
        void ClearLobbyHoldAndResend(int s){} void BroadcastRoster(){} void EnsureWireSession(){}
        uint LocalOriginBinding(){return localOriginBinding;}
        bool TryCoalesceWorldSend(byte[] b,PeerHandle h){return false;} bool TryCoalesceWorldBroadcast(byte[] b){return false;}
        class GunSoulResetWire {public const byte Message=2,AckMessage=3;}
        class Reset { public bool worldStarted; public Reset frame; public int phase; public List<byte[]> worldPackets; }
        readonly ResetOwner gunSoulResetOwnership=new ResetOwner();
        Reset gunSoulReset {get{return gunSoulResetOwnership.gunSoulReset;}}
        int worldPacketsDroppedNoSession;
        enum SendResult { Sent }
        byte[] sent, statePacket, assignment;
        uint sendBinding;
        int sends;
        static uint Capture(byte[] packet,ref byte[] dst) {
            WireEnvelope w; string error;
            if(!EnvelopeCodec.TryRead(packet,packet.Length,out w,out error)) throw new Exception(error);
            if(dst==null || dst.Length!=w.InnerLength) dst=new byte[w.InnerLength];
            Buffer.BlockCopy(packet,w.InnerOffset,dst,0,dst.Length);
            return w.OriginBindingId;
        }
        void BroadcastPacket(byte[] packet){Capture(packet,ref statePacket);}
        SendResult SendTo(byte[] packet, PeerHandle target) {
            if(packet[4]==MsgSlotAssign){assignment=packet;return SendResult.Sent;}
            if(packet[4]==MsgReject){refused++;rejectReason=packet[6];return SendResult.Sent;}
            sendBinding=Capture(packet,ref sent); sends++;
            if(onSend!=null) onSend();
            return SendResult.Sent;
        }

        static int checks;
        static void Check(bool ok,string name) {
            if(!ok) throw new Exception("R22A failed: "+name);
            ++checks;
        }
        static EtgMultiplayerPlugin Host() {
            var h=new EtgMultiplayerPlugin {hosting=true};
            h.localOriginBinding=h.originBindings.Bind(h.participantId,Guid.NewGuid());
            h.ResetHeartStorageSession();
            return h;
        }
        static EtgMultiplayerPlugin Client(EtgMultiplayerPlugin h,Guid identity) {
            var c=new EtgMultiplayerPlugin {IsClient=true, mySlot=1, wireSessionId=h.wireSessionId,participantId=identity};
            c.remotePlayers[0]=new Peer {originBinding=h.localOriginBinding};
            c.ResetHeartStorageSession();
            return c;
        }
        static byte[] Hello(EtgMultiplayerPlugin c,Guid process) {
            byte[] hello=new byte[ContentManifest.HelloSize+CompatCatalogHello.TrailerBytes];
            hello[4]=ParticipantIdentityFlow.MsgHello; hello[6]=ProtocolRevision; hello[7]=15;
            c.participantId.ToByteArray().CopyTo(hello,8);
            process.ToByteArray().CopyTo(hello,24);
            Guid.NewGuid().ToByteArray().CopyTo(hello,ContentManifest.HelloAttemptOffset);
            IdentityWireBits.Write(hello,ContentManifest.HelloFingerprintOffset,c.LocalContentFingerprint());
            IdentityWireBits.Write(hello,ContentManifest.HelloCompatibilityOffset,WireProtocol.CompatibilityRevision);
            CompatCatalogHello.Write(hello,ContentManifest.HelloSize,c.pickupWireMap.CatalogStamp,c.pickupWireMap.LayoutStamp);
            return hello;
        }
        static Peer Attach(EtgMultiplayerPlugin h,EtgMultiplayerPlugin c,Guid process) {
            byte[] hello=Hello(c,process);
            Peer old;
            if(h.peers.TryGetValue(c.manualPeer,out old)) old.lastRx=PeerTimeout;
            h.assignment=null;
            h.HandleParticipantHello(hello,c.manualPeer);
            Check(TeamEntryWire.Valid(h.assignment,ProtocolRevision),"accepted Hello");
            Peer p=h.peers[c.manualPeer];
            c.localOriginBinding=BitConverter.ToUInt32(h.assignment,40);
            Check(p.assignedSlot==1 && p.processIdentity==process && p.originBinding==c.localOriginBinding,"process and binding");
            h.currentEnvelopeBinding=p.originBinding;
            return p;
        }
        static void Receive(EtgMultiplayerPlugin c,byte[] packet,uint binding) {
            c.currentEnvelopeBinding=binding;
            c.HandleHeartStoragePacket(packet);
            c.TickHeartStorage(0f);
        }
        static void Publish(EtgMultiplayerPlugin h,EtgMultiplayerPlugin c) {
            h.SendHeartStorageFull();
            Receive(c,h.statePacket,h.localOriginBinding);
        }
        static void Use(EtgMultiplayerPlugin c) {
            Instance=c;
            int before;
            HeartStorageNativeSetPrefix(out before);
            HeartDispenser.CurrentHalfHeartsStored--;
            HeartStorageNativeSetPostfix(before);
        }
        static PendingDrop Ground(EtgMultiplayerPlugin c,uint txn) {
            Instance=c;
            int operation=c.nextDropId;
            var drop=new LocalDrop {epoch=c.sessionEpoch,floor=c.myFloor,heartStorageTransaction=txn,
                pickup=new HealthPickup(),debris=new DebrisObject()};
            c.pendingLocalDrops.Add(123,drop);
            c.GroundedLocalDrop(123,drop);
            Check(c.sent[4]==MsgPickupDrop && BitConverter.ToInt32(c.sent,8)==operation,"escrow uplink");
            return c.pendingDrops[operation];
        }
        static void Drop(EtgMultiplayerPlugin h,EtgMultiplayerPlugin c) {
            Instance=h; h.currentEnvelopeBinding=c.sendBinding; h.HandlePickupDrop(c.sent,c.manualPeer);
        }
        static void AdmissionOwnership() {
            var host=Host(); var client=Client(host,Guid.NewGuid()); var process=Guid.NewGuid();
            byte[] hello=Hello(client,process);
            var unbound=Host(); unbound.steamPeer=true;
            unbound.HandleParticipantHello(hello,client.manualPeer);
            Check(unbound.steamUnexpectedPeers==1 && unbound.refused==1 && unbound.rejectReason==RejectReasonContentManifest
                && unbound.newSeats==0 && unbound.rebinds==0 && unbound.peers.Count==0,"unbound Steam peer rejected once before admission");
            host.lobbyLoadMembers=1;
            host.HandleParticipantHello(hello,client.manualPeer);
            Check(host.refused==1 && host.steamUnexpectedPeers==0 && host.newSeats==0 && host.rebinds==0 && host.peers.Count==0,"refused hello untouched");
            host.lobbyGameplayBegun=true;
            host.HandleParticipantHello(hello,client.manualPeer);
            Check(host.newSeats==1 && host.rebinds==0 && host.chestRebinds==1 && host.shotRetirements==1,"new seat owns answer retirement");
            host.HandleParticipantHello(hello,client.manualPeer);
            Check(host.newSeats==1 && host.rebinds==0 && host.chestRebinds==1 && host.shotRetirements==1,"duplicate hello");
            host.HandleParticipantHello(Hello(client,process),client.manualPeer);
            Check(host.newSeats==1 && host.rebinds==1 && host.chestRebinds==2 && host.shotRetirements==2,"new attempt keeps seat cut");
            Attach(host,client,Guid.NewGuid());
            Check(host.newSeats==1 && host.rebinds==2,"retained seat reconnect");
            var lobby=Host(); lobby.sessionStarted=false;
            lobby.HandleParticipantHello(hello,client.manualPeer);
            Check(lobby.newSeats==0 && lobby.rebinds==1,"lobby admission has no mid-run preparation");
        }
        static void Restart() {
            Guid who=Guid.NewGuid(),a=Guid.NewGuid(),b=Guid.NewGuid();
            var h=Host(); var old=Client(h,who);
            Peer p=Attach(h,old,a);
            var heart=new HealthPickup {instanceId=8,healAmount=1};
            var pickup=new NetPickup {netId=15,pickup=heart,owner=who};
            old.netPickupsByObject[8]=pickup; h.netPickupsById[15]=pickup;
            old.RequestHeartDeposit(heart,null);
            Check(old.sent.Length==17 && BitConverter.ToUInt32(old.sent,9)==1,"old deposit txn 1");
            h.HandleHeartDepositPacket(old.sent,p);
            byte[] oldAck=(byte[])h.sent.Clone();
            Check(h.heartHalfHearts[1]==2 && h.heartStorageLocalState.heartDepositsApplied==1 && pickup.claimed,"deposit accepted");
            h.HandleHeartDepositPacket(old.sent,p);
            Check(h.heartStorageLocalState.heartDepositsApplied==1 && h.heartStorageLocalState.heartRequestsDuplicate==1,"deposit replay");
            var c=Client(h,who); Peer again=Attach(h,c,b);
            Check(ReferenceEquals(p,again) && p.recoveryRequired && old.localOriginBinding!=p.originBinding,"same seat, new process");
            // Exercise the handlers as dispatched after recovery. The recovery journal/ready gate is not under test.
            p.recoveryRequired=false;
            Publish(h,c);
            Check(HeartDispenser.CurrentHalfHeartsStored==2 && h.statePacket.Length==20,"host balance kept");
            Use(c);
            byte[] wd=(byte[])c.sent.Clone();
            Check(wd.Length==12 && BitConverter.ToUInt32(wd,8)==1 && c.heartWithdrawalDebt[1]==1,"new withdraw txn 1");
            Receive(c,oldAck,old.localOriginBinding);
            Receive(c,W.BuildStorageSlot(255,100,1,220,1),old.localOriginBinding);
            Check(c.heartWithdrawalDebt[1]==1 && HeartDispenser.CurrentHalfHeartsStored==1,"old ACK not settlement");
            h.currentEnvelopeBinding=old.localOriginBinding;
            h.HandleHeartDepositPacket(old.sent,p); h.HandleHeartWithdrawPacket(wd,p);
            Check(h.heartHalfHearts[1]==2 && h.heartStorageLocalState.heartWithdrawsApplied==0,"stale origin");
            var pending=Ground(c,1);
            int sent=h.sends;
            Drop(h,c);
            Check(h.createdDrops==0 && h.sends==sent,"drop before debit waits");
            h.HandleHeartWithdrawPacket(wd,p);
            Check(h.heartStorageLocalState.heartWithdrawsApplied==1 && h.heartHalfHearts[1]==1,"process-specific debit");
            Check(h.sent.Length==18 && BitConverter.ToUInt32(h.sent,14)==1 && h.sendBinding==c.localOriginBinding
                && BitConverter.ToUInt32(h.statePacket,14)==0,"bound 18B ACK / state-only broadcast");
            uint firstBinding=c.localOriginBinding;
            byte[] firstAck=(byte[])h.sent.Clone();
            Attach(h,c,b);
            Check(c.localOriginBinding!=firstBinding,"rebound");
            Receive(c,firstAck,firstBinding);
            Check(c.heartWithdrawalDebt[1]==1,"retired ACK ignored");
            h.HandleHeartWithdrawPacket(wd,p);
            Check(h.heartStorageLocalState.heartWithdrawsApplied==1 && h.sendBinding==c.localOriginBinding,"same process replay after rebind");
            Receive(c,h.sent,h.sendBinding); Receive(c,h.sent,h.sendBinding);
            Check(c.heartWithdrawalDebt[1]==0 && HeartDispenser.CurrentHalfHeartsStored==1,"ACK exactly once");
            Drop(h,c);
            Check(h.createdDrops==0,"retired drop binding");
            c.SendPendingDrop(pending);
            Check(c.sendBinding==c.localOriginBinding,"escrow retries on new binding");
            c.sent[5]--; Drop(h,c); c.sent[5]++;
            c.sent[22]++; Drop(h,c); c.sent[22]--;
            c.sent[24]^=1; Drop(h,c); c.sent[24]^=1;
            Check(h.createdDrops==0,"wrong floor/slot/participant");
            h.capacity=false; Drop(h,c); h.capacity=true;
            h.failSpawn=true; Drop(h,c); h.failSpawn=false;
            Check(h.createdDrops==0,"temporary spawn failure retains payment");
            h.onCapacity=delegate { Drop(h,c); };
            h.nestedSpawn=delegate { Drop(h,c); };
            Drop(h,c);
            int net=BitConverter.ToInt32(h.sent,12);
            Check(h.createdDrops==1 && h.published==1 && net>0 && h.sendBinding==p.originBinding,"nested payout once");
            byte[] receipt=(byte[])h.sent.Clone();
            Drop(h,c); PickupWireBytes.Write(c.sent,8,99); Drop(h,c);
            Check(h.createdDrops==1 && BitConverter.ToInt32(h.sent,12)==net,"same payment across operations");
            c.currentEnvelopeBinding=firstBinding; c.HandlePickupDropAck(receipt);
            Check(c.pendingDrops.Count==1,"old pickup ACK");
            c.currentEnvelopeBinding=p.originBinding; c.HandlePickupDropAck(receipt);
            Check(c.pendingDrops.Count==0 && c.destroyed==1,"escrow settled");
            var next=Client(h,who); Attach(h,next,Guid.NewGuid()); Publish(h,next);
            Use(next);
            var request=(byte[])next.sent.Clone();
            Ground(next,1); sent=h.sends; Drop(h,next);
            Check(h.sends==sent && h.createdDrops==1,"old operation/receipt cannot pay new process");
            h.HandleHeartWithdrawPacket(request,p);
            Check(h.heartHalfHearts[1]==0 && h.heartStorageLocalState.heartWithdrawsApplied==2,"reused transaction charged");
            next.currentEnvelopeBinding=c.localOriginBinding; next.HandlePickupDropAck(receipt);
            Check(next.pendingDrops.Count==1,"old process drop receipt ignored");
            h.throwAfterTrack=true;
            bool threw=false;
            try { Drop(h,next); } catch(InvalidOperationException){ threw=true; }
            h.throwAfterTrack=false;
            Drop(h,next);
            Check(threw && h.createdDrops==2 && BitConverter.ToInt32(h.sent,12)!=net,"post-track exception, no double spawn");
            Attach(h,c,b);
            h.HandleHeartWithdrawPacket(wd,p);
            Check(h.heartStorageLocalState.heartWithdrawsApplied==2 && h.heartStorageLocalState.heartWithdrawsRejected==0,"returning process retains its own decision");
            var empty=Client(h,who); Attach(h,empty,Guid.NewGuid());
            empty.RequestHeartWithdraw(); h.HandleHeartWithdrawPacket(empty.sent,p);
            Receive(empty,h.sent,h.sendBinding);
            Ground(empty,1); Drop(h,empty); empty.HandlePickupDropAck(h.sent);
            Check(h.heartStorageLocalState.heartWithdrawsRejected==1 && empty.heartWithdrawalDebt[1]==0 && empty.destroyed==1
                && empty.pendingDrops.Count==0 && h.createdDrops==2,"refusal cannot grant local heart");
            h.ResetHeartStorageSlot(1);
            Check(h.heartTransactions[1]==null && h.heartHalfHearts[1]==0,"slot release");
        }

        static void SharedReceiptChannel() {
            Guid who=Guid.NewGuid(), process=Guid.NewGuid();
            var h=Host(); var c=Client(h,who);
            var peer=Attach(h,c,process);
            Instance=c;
            var s=new PickupState {kind=4,pickupId=73,timeCooldown=.5f,flags=1};
            var inner=BuildPickupMessage(MsgPickupDrop,1,s,new Vector2(2,2),who,1);
            PickupWireBytes.Write(inner,5,(ushort)c.myFloor);
            var d=new PendingDrop {state=s,packet=c.WrapRunPacket(inner),durable=true,escrow=new LocalDrop{pickup=new HealthPickup()}};
            c.pendingDrops[1]=d;
            c.SendPendingDrop(d); Drop(h,c);
            uint oldBinding=h.sendBinding;
            var oldReceipt=(byte[])h.sent.Clone();
            Check(oldReceipt.Length==24 && oldBinding==c.localOriginBinding && h.createdDrops==1,"normal receipt");
            Attach(h,c,process);
            c.currentEnvelopeBinding=oldBinding; c.HandlePickupDropAck(oldReceipt);
            Check(c.pendingDrops.Count==1,"old ACK cannot settle ordinary drop");
            c.SendPendingDrop(d); Drop(h,c);
            c.currentEnvelopeBinding=h.sendBinding; c.HandlePickupDropAck(h.sent);
            Check(c.pendingDrops.Count==0 && h.createdDrops==1 && h.sendBinding==peer.originBinding,"normal escrow retry");
            var fresh=Client(h,who); Attach(h,fresh,Guid.NewGuid());
            Ground(fresh,1); fresh.currentEnvelopeBinding=oldBinding; fresh.HandlePickupDropAck(oldReceipt);
            Check(fresh.pendingDrops.Count==1,"ordinary ACK cannot settle new heart");
            Drop(h,fresh);
            Check(h.createdDrops==1,"unpaid heart cannot inherit ordinary result");
        }

        static long Loss() {
            var h=Host(); var c=Client(h,Guid.NewGuid()); Peer peer=Attach(h,c,Guid.NewGuid());
            h.CreditHostHeartStorage(1,2); Publish(h,c); Use(c);
            h.HandleHeartWithdrawPacket(c.sent,peer);
            Check(h.heartHalfHearts[1]==1 && h.heartStorageLocalState.heartWithdrawsApplied==1,"host 2 to 1");
            var ack=(byte[])h.sent.Clone();
            float start=Time.unscaledTime;
            for(int i=1;i<=12;i++) {
                Time.unscaledTime=start+i*.4f;
                c.TickHeartStorage(.4f); h.HandleHeartWithdrawPacket(c.sent,peer); Publish(h,c);
            }
            Check(c.sends==13 && c.heartWithdrawalDebt[1]==1 && HeartDispenser.CurrentHalfHeartsStored==0,"all hot ACKs dropped");
            for(int i=0;i<2;i++) {
                Time.unscaledTime=start+5.25f+i*4f;
                c.TickHeartStorage(.1f); h.HandleHeartWithdrawPacket(c.sent,peer); Publish(h,c);
            }
            Check(c.sends==15 && c.heartStorageLocalState.heartColdCount==1 && c.heartStorageLocalState.heartRequestExpired==1,"two cold ACKs dropped");
            var full=h.statePacket;
            for(int i=0;i<5000;i++) Receive(c,full,h.localOriginBinding);
            Check(c.sends==15 && c.heartWithdrawalDebt[1]==1,"full flood not an ACK or resend trigger");
            c.TransportReady=false; Time.unscaledTime+=10; c.TickHeartStorage(0);
            Check(c.sends==15,"offline");
            c.TransportReady=true; c.TickHeartStorage(0);
            Check(c.sends==16 && BitConverter.ToUInt32(c.sent,8)==1,"third cold retry");
            // Continuous loss: real client deadline/retry, full handler + mirror, host duplicate receipt and both envelope writes.
            for(int i=0;i<1024;i++) Retry(h,c,peer,full);
            int sent=c.sends;
            const int N=8192;
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<N;i++) Retry(h,c,peer,full);
            long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            Check(allocated==0,"warm allocated="+allocated);
            Check(c.sends==sent+N && h.heartStorageLocalState.heartWithdrawsApplied==1 && h.heartHalfHearts[1]==1
                && h.heartTransactions[1][peer.processIdentity].Count==1 && c.pendingHeartRequests.Count==1,
                "bounded replay, no second debit");
            Receive(c,W.BuildStorageSlot(255,10,2,1,1),c.localOriginBinding);
            Receive(c,W.BuildStorageSlot(255,10,1,1,2),c.localOriginBinding);
            Check(c.heartWithdrawalDebt[1]==1,"foreign slot or txn");
            Receive(c,ack,c.localOriginBinding); Receive(c,ack,c.localOriginBinding);
            Check(c.heartWithdrawalDebt[1]==0 && c.pendingHeartRequests.Count==0 && c.heartStorageLocalState.heartColdCount==0
                && HeartDispenser.CurrentHalfHeartsStored==1 && c.heartSlotRevisions[1]==10,"late stale-rev ACK settles only debt");
            Time.unscaledTime+=100; c.TickHeartStorage(0);
            Check(c.sends==sent+N,"no retry after settlement");
            return allocated;
        }
        static void Retry(EtgMultiplayerPlugin h,EtgMultiplayerPlugin c,Peer p,byte[] full) {
            Time.unscaledTime+=4.25f;
            Receive(c,full,h.localOriginBinding);
            h.currentEnvelopeBinding=c.sendBinding; h.HandleHeartWithdrawPacket(c.sent,p);
        }
        static void Bounds() {
            var h=Host(); var c=Client(h,Guid.NewGuid()); Peer p=Attach(h,c,Guid.NewGuid());
            h.CreditHostHeartStorage(1,255); Publish(h,c);
            for(int i=0;i<255;i++) Use(c);
            c.RequestHeartWithdraw();
            Check(c.pendingHeartRequests.Count==255 && c.heartWithdrawalDebt[1]==255
                && c.heartLastNativeWithdrawTxn==0 && c.heartStorageLocalState.heartRequestCounter==255,"255 cap");
            c.HasManualPeer=false; Time.unscaledTime+=6; c.TickHeartStorage(0);
            Check(c.heartStorageLocalState.heartColdCount==255 && c.sends==255,"cold while disconnected");
            c.HasManualPeer=true;
            var seen=new HashSet<uint>();
            c.onSend=delegate {seen.Add(BitConverter.ToUInt32(c.sent,8));};
            for(int i=0;i<64;i++) {
                int sent=c.sends; Time.unscaledTime+=5; c.TickHeartStorage(0);
                Check(c.sends-sent<=4,"cold send budget");
            }
            Check(seen.Count==255,"fair at low tick rate");
            c.onSend=delegate {
                uint txn=BitConverter.ToUInt32(c.sent,8);
                c.currentEnvelopeBinding=c.localOriginBinding;
                c.HandleHeartStoragePacket(W.BuildStorageSlot(255,5,1,0,txn));
            };
            Time.unscaledTime+=5; c.TickHeartStorage(0); c.onSend=null;
            Check(c.heartStorageLocalState.heartColdCount==251 && c.pendingHeartRequests.Count==251 && c.heartWithdrawalDebt[1]==251,"synchronous ACK removal");
            c.ResetHeartStorageFloor(); h.ResetHeartStorageFloor();
            int previous=c.sends; Time.unscaledTime+=10; c.TickHeartStorage(0);
            Check(c.sends==previous && c.pendingHeartRequests.Count==0 && c.heartWithdrawalDebt[1]==0
                && c.heartStorageLocalState.heartColdCount==0 && h.heartTransactions[1]==null && HeartDispenser.CurrentHalfHeartsStored==0,"floor reset");
            c.ResetHeartStorageSession();
            Check(c.NextHeartTxn()==1,"new session");
            c.RequestHeartWithdraw();
            Receive(c,W.BuildStorageSlot(255,2,1,0,2),h.localOriginBinding);
            Check(c.heartWithdrawalDebt[1]==0,"admitted old C402 host ACK");
            var item=new HealthPickup {instanceId=7};
            c.netPickupsByObject[7]=new NetPickup {netId=8};
            c.RequestHeartDeposit(item,null);
            Time.unscaledTime+=6; c.TickHeartStorage(0);
            Check(c.pendingHeartRequests.Count==0 && c.heartStorageLocalState.heartColdCount==0,"deposits still expire");
        }
        public static string Run() {
            Check(ProtocolRevision==255,"protocol");
            AdmissionOwnership(); Restart(); SharedReceiptChannel(); long bytes=Loss(); Bounds();
            return "R22A PASS checks="+checks+" failures=0 warmIterations=8192 allocatedBytes="+bytes+
                " wire=255 coldBudget=4 debtCap=255 nativeUnityExecution=false";
        }
    }
}
'@

$files += Join-Path $root 'src/Networking/PickupWire.cs'
Invoke-H2Fixture R22A $cs $files -Library
