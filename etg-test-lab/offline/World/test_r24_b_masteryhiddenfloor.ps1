#requires -Version 7.0
# C# 5 offline regression. Use production Hello/SlotAssign gates, world-range validation,
# E9/EA dispatch and ledger; no Unity, Harmony, save files, sockets or game assemblies.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
function Plain($path) {
    for ($p = Get-Item -LiteralPath $path -Force; $p; ) {
        if ($p.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $path" }
        if ($p.PSIsContainer) { $p = $p.Parent } else { $p = $p.Directory }
    }
}
Plain $PSCommandPath
. (Join-Path $PSScriptRoot '../Session/test_reconnect_wait.ps1') -B09Projection
$sources = foreach ($file in Get-EtgmSourceFile (Join-Path $root 'src')) {
    $path = (Get-TestInputPlainItem $file.FullName).FullName
    @{ Path=$path; Text=[IO.File]::ReadAllText($path) }
}
$bindings = @{ Path='R24BMasteryBindingTypes.cs'; Text='public class Chest {} public class RewardPedestal {}' }
$index = New-TestInputIndex -VirtualSource (@($sources) + $bindings)
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$mimicHooks = (New-TestProjection -Index $index -MemberIds @(
    "M:$owner.HostChestMimicPrefirePrefix(Chest,System.Boolean@)"
    "M:$owner.HostChestMimicPrefirePostfix(Chest,System.Boolean)"
    "M:$owner.HostPedestalMimicPrefirePrefix(RewardPedestal,System.Boolean@)"
    "M:$owner.HostPedestalMimicPrefirePostfix(RewardPedestal,System.Boolean)"
)).Code
$mimicRules = (New-TestProjection -Index $index -MemberIds @(
    'M:EtgMultiplayer.MasteryHiddenFloorRules.ShouldPublishMimicPrefireAchievement(System.Boolean,System.Boolean,System.Boolean,System.Boolean)'
    'M:EtgMultiplayer.MasteryHiddenFloorRules.IsAdditionalSharedBossAchievement(System.Int32,System.Int32)'
)).Code
# Older source snapshots may omit this partial hook. If present, extract the implementation, not its forward declaration.
$partialId = "M:$owner.IncludeMasteryAchievement(System.Int32,System.Boolean@)"
$partialSymbols = @([Microsoft.CodeAnalysis.DocumentationCommentId]::GetSymbolsForDeclarationId($partialId,$index.Compilation))
$masteryImplementation = ''
if ($partialSymbols.Count) {
    $declaration = Get-TestMember -Index $index -Id $partialId -RefKinds None,Ref
    if ($declaration.Node.Body) { $masteryImplementation = $declaration.Source }
    else {
        $implementation = $partialSymbols[0].PartialImplementationPart
        if ($implementation) {
            if ($implementation.DeclaringSyntaxReferences.Length -ne 1) { throw "Ambiguous implementation: $partialId" }
            $masteryImplementation = $implementation.DeclaringSyntaxReferences[0].GetSyntax([Threading.CancellationToken]::None).ToString()
        }
    }
}
. (Join-Path $PSScriptRoot '../Gameplay/helpers/GameplayOfflineCompilation.ps1')
$byLeaf = Get-H2UnitIndex (Join-Path $root 'src')
function Unit($name) {
    $leaf = if ($name -eq 'PoseBufferSlot') { "$name.cs" } else { "EtgMultiplayer$name.cs" }
    $path = $byLeaf.get_Item($leaf)
    Plain $path
    $path
}
$cache = @{}
function Source($name) {
    if (!$cache.ContainsKey($name)) { $cache[$name] = [IO.File]::ReadAllText((Unit $name)) }
    $cache[$name]
}
function Part($name,$from,$to) {
    $s = Source $name
    $i = $s.IndexOf($from,[StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $name : $from" }
    $j = $s.IndexOf($to,$i+$from.Length,[StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing $name : $to" }
    $s.Substring($i,$j-$i)
}
function Member($name,$from,[int]$indent=8) {
    $space = ' '*$indent
    $m = [regex]::Matches((Source $name),'(?ms)^'+$space+[regex]::Escape($from)+'.*?^'+$space+'\}\r?$')
    if ($m.Count -ne 1) { throw "Missing or ambiguous $name : $from" }
    $m[0].Value
}
function Require($unit,$text) {
    if (!(Source $unit).Contains($text)) { throw "Missing production route: $unit $text" }
}
Require Session 'HandleSessionHello(data, from);'
Require Session 'if (type == MsgSlotAssign && !TryAdmitSlotAssignment(data)) return;'
Require Session 'complete = TryPrepareWorldEnvelope(wireData, offset, count, coalescedUnpackScratch,'
if ((Member World 'private static bool CanBorrowEnvelopeInner(') -match 'MsgBossFlagProgress|0xE9|0xEA') {
    throw 'E9/EA must not share the unleased receive buffer across callbacks'
}
# Project the actual ingress and pre-recovery branches below; an unrelated occurrence is not a route.
Require Floors 'networkRestartLockedPlayer = gm.PrimaryPlayer;'
Require Floors 'if (newSession) RefreshBossFlagProgressRun();'
$units = 'Protocol','ReliableStream','PacketSlice','ProjectileWire','AuthoredAudioDelivery','CompatCatalogHello','TeamEntryWire',
    'PoseBufferSlot','DifficultyRules','DoorLockWire','SharedKeysCore','IdentityRosterCore',
    'CoordinatedRestartFlagsCore','EnemyReplicaRecoveryCore','SessionAdmissionTransitionsCore','WireSessionAdmissionIdentityCore','RosterAnnouncementLedgerCore','TransportPolicy' |
    ForEach-Object { Unit $_ }
$units += $byLeaf.get_Item('SellWire.cs')
$flags = [regex]::Matches((Source BossFlagProgress),'\bGungeonFlags\.(\w+)') |
    ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
$code = @(
@'
using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Runtime.InteropServices;
using UnityEngine;
namespace UnityEngine {
    public class Coroutine {}
    public static class Time {public static float unscaledTime;public static float realtimeSinceStartup {get{return unscaledTime;}}}
    public struct Vector3 {public float x,y,z; public static Vector3 zero;}
}
namespace EtgMultiplayer {
'@
    # Only the wire validation path is used; do not pull in Unity/gun-catalog policy.
    Member CompatBeamRelay 'internal static class CompatBeamMeshWire' 4
    'internal static class CompatBeamMeshCodec {'
    Part CompatBeamRelay 'private const byte AssociatedKind =' 'internal static bool TryWrapTrail('
    Member CompatBeamRelay 'internal static bool TryNormalizeTrail('
    Member CompatBeamRelay 'internal static int PacketLength('
    Member CompatBeamRelay 'private static ushort ReadUInt16('
    Member CompatBeamRelay 'private static uint ReadUInt32('
    '}'
    Member Transport 'public struct PeerHandle' 4
    Member Transport 'public enum SendResult' 4
    Member Transport 'public enum ChannelId' 4
    Member Transport 'public enum DeliveryKind' 4
    Member Transport 'public struct TransportSendPolicy' 4
    Member Transport 'internal struct SteamSocketSend' 4
    Member Transport 'internal interface IPeerCongestionProbe' 4
    Member ProjectileDescriptor 'public static class ContentManifest' 4
    'public enum GungeonFlags {' + ($flags -join ',') + '}'
    'static class MasteryHiddenFloorRules {'
    $mimicRules
    '}'
@'
    public enum Achievement { BEAT_A_JAMMED_BOSS=2, KILL_BOSS_WITH_GLITTER=19, PREFIRE_ON_MIMIC=37 }
    public enum CharacterSpecificGungeonFlags { CLEARED_BULLET_HELL=5,KILLED_PAST,KILLED_PAST_ALTERNATE_COSTUME }
    public enum TrackedStats { META_CURRENCY,TIMES_KILLED_PAST }
    public enum PlayableCharacters { Pilot,Convict,Soldier,Guide,Robot,Bullet,Eevee,CoopCultist }
    class Chest { public bool IsMimic,IsMirrorChest,pickedUp,personal; }
    class RewardPedestal { public bool IsMimic,pickedUp; }
    class PlayerController {
        public PlayableCharacters characterIdentity;
        public bool IsTemporaryEeveeForUnlock,IsUsingAlternateCostume,CharacterUsesRandomGuns;
    }
    public struct QuickRestartOptions {public byte ChallengeMode;}
    public class GameManager {
        public static bool HasInstance=true;
        public static GameManager Instance=new GameManager();
        public bool IsLoadingLevel;
        public enum GameMode { NORMAL,SUPERBOSSRUSH }
        public GameMode CurrentGameMode;
        public int TargetQuickRestartLevel,unlocks;
        public Achievement last;
        public Action callback;
        internal PlayerController PrimaryPlayer=new PlayerController();
        public GameManager platformInterface {get{return this;}}
        public void QuickRestart(QuickRestartOptions o){}
        public void AchievementUnlock(Achievement a){if(callback!=null)callback();unlocks++;last=a;}
    }
    class GameStats {public void SetFlag(CharacterSpecificGungeonFlags f,bool b){}}
    class GameStatsManager {
        public static bool HasInstance=true;
        public static GameStatsManager Instance=new GameStatsManager();
        public bool IsInSession=true;
        public int current,previous;
        public PlayableCharacters credited;
        public Dictionary<PlayableCharacters,GameStats> m_characterStats;
        public static bool Save(){throw new Exception();}
        public void SetFlag(GungeonFlags f,bool b){throw new Exception();}
        public void RegisterStatChange(TrackedStats s,float x){throw new Exception();}
        public void SetCharacterSpecificFlag(CharacterSpecificGungeonFlags f,bool b){current++;}
        public void SetCharacterSpecificFlag(PlayableCharacters c,CharacterSpecificGungeonFlags f,bool b){previous++;credited=c;}
    }
    static class StateFrameCoalesceWire {
        public const byte Message=0x2c;
        public struct CoalescedSubPacket {}
        public static bool TryUnpackSlices(byte[] d,int i,int n,CoalescedSubPacket[] s,out int count){throw new Exception();}
    }
    public partial class EtgMultiplayerPlugin : SendCoalesceFlow.IPort {
        static EtgMultiplayerPlugin Instance;
        static readonly Guid wire=Guid.NewGuid();
        const int MaxPeers=3,PeerTimeout=8,PacketSize=24,H=WireProtocol.EnvelopeSize;
        const int WorldEnvelopeSize=H,PlayerStatePacketSize=87;
        long envEndEpochRejectsEver,envEndWireRejectsEver,envEndFloorRejectsEver;
        const uint Magic=WireProtocol.Magic;
        const byte ProtocolRevision=WireProtocol.Revision,MsgHello=9,MsgSlotAssign=3,MsgReject=8,HelloRequesterBoundBlankAck=8;
        const byte RejectReasonContentManifest=2,RejectReasonProtocol=4,MsgBlankAck=0x84,MsgActiveItemUse=0x5b;
        const byte MsgGoopBaselineApplied=0x86,MsgGoopChunk=0x4e,MsgGoopBaselineBegin=0x4d,MsgGoopBaselineEnd=0x4f;
        const byte MsgPlayerState=1,MsgGoopOps=0x4a,MsgEnemyDeath=0x1a,MsgEnemyRemove=0x11,MsgPlayerViewport=0x7b;
        bool hosting=true,IsClient,sessionStarted=true;
        readonly RosterAnnouncementLedgerCore rosterAnnouncements=new RosterAnnouncementLedgerCore();
        bool hasRosterRevision {get{return rosterAnnouncements.HasReceivedRoster;}}
        EtgMultiplayerPlugin(){rosterAnnouncements.AcceptRoster();wireAdmission.BeginHost(wire);}
        int hostFloorCounter=1,myFloor=1;
        byte mySlot;
        uint sessionEpoch=51,lastRosterEpoch=51,localOriginBinding=4000;
        Guid participantId=Guid.NewGuid(),admissionAttemptId=Guid.NewGuid(),connectionProcessId=Guid.NewGuid();
        Guid wireSessionId {get{return wireAdmission.WireSessionId;}set{if(value==Guid.Empty)wireAdmission.Leave();else wireAdmission.AcceptClient(value);}}
        Guid localIncarnationId; uint connectionNonce; long wireSessionHolders; int boundPort;
        readonly OriginBindingTable originBindings=new OriginBindingTable();
        PeerHandle manualPeer=new PeerHandle{id=4};
        internal class Peer {
            public PeerHandle handle=new PeerHandle{id=1};
            public int assignedSlot=1;
            public uint originBinding=4001;
            public Guid participantId=Guid.NewGuid(),incarnationId;
            public float lastRx,lastTxAt;
            public uint datagramsSentTo;
            public bool hasIdentity=true,contentVerified=true,transportRecoveryPending,recoveryRequired,hostResumeRequired;
            public bool checkpointDeflate,playerShotShell,stablePoof,associatedMeshes;
            public Guid marker77Wire; public uint marker77Binding,marker77Generation,connectionGeneration; public PeerHandle marker77Handle;
            public byte charIdentity=(byte)PlayableCharacters.Robot;
        }
        readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        Peer Join(){
            Peer p=new Peer(),v=new Peer{participantId=p.participantId};
            peers.Add(p.handle,p);remotePlayers.Add(1,v);
            identityAnnouncements[1]=new IdentityAnnouncementCursor{wire=wire,epoch=sessionEpoch,slot=1,binding=p.originBinding,
                participant=p.participantId,source=p,player=v};
            return p;
        }
        static bool IsNpcPersonalReward(Chest c){return c.personal;}
        bool PeerSendable(PeerHandle p){return p.IsValid;}
        uint LocalOriginBinding(){return localOriginBinding;}
        void LogBoth(string s){}
        class Floor {public uint epoch;public bool restart;}
        Floor currentFloorDescriptor;
        PlayerController networkRestartLockedPlayer;
        readonly CoordinatedRestartFlagsCore restartFlags=new CoordinatedRestartFlagsCore();
        bool coordinatedRestart {get{return restartFlags.IsCoordinatingRestart;}}
        bool nextFloorRestartsRun {get{return restartFlags.NextFloorRestartsRun;}}
        RunDifficultyRules lockedRunDifficultyRules=RunDifficultyRules.CreateNormal();
        void StartSession(bool restart){sessionEpoch++;hostFloorCounter=0;}
        void ReleaseRecoveryProtection(){}
        void ClearEnemies(){}
        void ResetNpcContributions(){}
        void Adopt(EtgMultiplayerPlugin h,bool restart){
            sessionEpoch=h.sessionEpoch;currentFloorDescriptor=new Floor{epoch=sessionEpoch,restart=restart};
            RefreshBossFlagProgressRun();
        }
        internal class PickupLayout {public ulong CatalogStamp=0x12345678UL,LayoutStamp=0x490253UL;}
        PickupLayout pickupWireMap=new PickupLayout();
        uint contentFingerprint=0x1234u;
        readonly ParticipantIdentityFlow.IdentityTailState identityTailState=new ParticipantIdentityFlow.IdentityTailState{contentFingerprintReady=true};
        void ClearSlotVitalsEquipment(int slot){throw new NotSupportedException("scene equipment reset outside this pre-bound admission slice");}
        int admitted;
        long contentManifestDeferred,contentManifestMatches;
        bool contentGateReadyLogged,teamEntryCommitted;
        static class Foyer { public static bool DoMainMenu=true; }
        void RetireBigShotgunRequests(){}
        void ClearPendingGoopBaselineRefusal(){}
        class Sink {
            public int calls;
            public byte[] packet;
            public SendResult TrySend(PeerHandle h,TransportSendPolicy policy,byte[] b,int off,int n){
                if(packet==null||packet.Length!=n)packet=new byte[n];
                Buffer.BlockCopy(b,off,packet,0,n);calls++;return SendResult.Sent;
            }
        }
        readonly Sink activeTransport=new Sink();
        byte[] Sent {get {return activeTransport.packet;}}
        bool localSessionLeftNatively;
        long nativeLeaveSendsBlocked,packetsOut;
        void NotePeerTrace(Peer p,byte opcode,byte channel,bool send){}
        void ProfileSend(int count){}
        // These are boundary effects outside E9/EA; an unexpected failure path must not count as a send.
        void SendCoalesceFlow.IPort.RecordStateBackpressure(){throw new InvalidOperationException("unexpected state backpressure");}
        bool TryCoalesceWorldSend(byte[] d,PeerHandle h){return false;}
        void SendWrappedPoseForOrigin(byte[] d,ushort floor,uint id,PeerHandle h){throw new Exception();}
        enum FloorPacketTraceGate {Epoch,Wire,Floor,PoseRoute,Source,Dispatch}
        void TraceFloorTransitionPacket(byte op,FloorPacketTraceGate gate){}
        void ViewportGateRejected(string s,string detail){}
        long worldPacketsDroppedNoSession,envelopeSessionRejects,envChunkEpochRejectsEver,envBeginEpochRejectsEver,
            envDeathEpochRejectsEver,envRemoveEpochRejectsEver,envSessionGoopOpRejects,wireSessionRejects,
            envChunkWireRejectsEver,envBeginWireRejectsEver,envelopeFloorRejects,envFloorRejectsChunk,
            envChunkFloorRejectsEver,envBeginFloorRejectsEver,envFloorGoopOpRejects,envSrcMismatch,envSrcMismatchChunk,envChunkToDispatch;
        void ApplyEnvelopedRemotePose(byte[] d,PeerHandle h,WireEnvelope e){throw new Exception();}
        void DispatchStateCoalescedBatch(byte[] d,PeerHandle h,bool client,int n){throw new Exception();}
        static bool ValidateEnemyHitBatchAckRange(byte[] d,int i,int n){throw new Exception();}
        static bool IsCompletePacket(byte[] d){throw new Exception("unexpected array fallback");}
        static bool CanBorrowEnvelopeInner(byte type){return false;}
        byte[] BorrowEnvelopeInnerBuffer(int n){throw new Exception();}
        long hwpChunkEntered,hwpStatsEntered;
        // Every unrelated handler fails the test if an earlier branch steals E9 or EA.
        void AcceptFloorDescriptor(byte[] b){throw new Exception();}
        void HandleStateCoalescedBatch(byte[] b,PeerHandle h,bool client){throw new Exception();}
        void HandleHuntProgress(byte[] b){throw new Exception();}
        void HandleEnemyKillProgress(byte[] b){throw new Exception();}
        void HandleCrestOfferingPacket(byte[] b,PeerHandle h){throw new Exception();}
        void HandleGoopBaselineApplied(byte[] b,PeerHandle h){throw new Exception();}
        void HandleAuthoredAudioDeliveryAck(byte[] b,Peer p){throw new Exception();}
        void HandleSellControl(byte[] b,PeerHandle h){throw new Exception();}
        void HandleGunSoulAck(byte[] b,int slot){throw new Exception();}
        void HandleHuntProgressAck(byte[] b,Peer p){throw new Exception();}
        void HandleEnemyKillProgressAck(byte[] b,Peer p){throw new Exception();}
        void HandleDrillRoomAcknowledgement(byte[] b,Peer p){throw new Exception();}
'@
    foreach ($field in 'MsgRunStats','MsgFloorDescriptor','MsgSessionStart','MsgFloorSync','MsgEnemyHitAck',
        'MsgHuntProgress','MsgEnemyKillProgress','MsgSellControl','MsgHuntProgressAck','MsgEnemyKillProgressAck') {
        (Get-TestMember -Index $index -Id "F:$owner.$field").Source
    }
    foreach ($type in 'CrestOfferingCommand','DrillRoomOperation') {
        (Get-TestMember -Index $index -Id "T:EtgMultiplayer.$type").Source
    }
    foreach ($type in 'CrestOfferingWire','GunSoulResetWire','DrillRoomWire') {
        $field = if ($type -eq 'GunSoulResetWire') { 'AckMessage' } else { 'Message' }
        "static class $type {"
        (Get-TestMember -Index $index -Id "F:EtgMultiplayer.$type.$field").Source
        '}'
    }
    # Keep each prefix intact, including the prior guards and return statements.
    Part World 'private void DispatchClientWorldPacket(' 'if (hitReceiveDepth >= MaxHitAckDepth'
    'throw new Exception("E9 reached hit ACK");}'
    # Project the live ProtocolIngressRoutes prefix, adapting only its port calls
    # to this fixture's established counters and unrelated-handler failure sinks.
    $ingress = (Get-TestMember -Index $index -Id ('T:EtgMultiplayer.ProtocolIngressRoutes')).Node
    $ingressHost = Source IngressAdapter
    foreach ($pin in 'ingressRoutes.HandleWorldPacket(', 'owner.DispatchBossFlagProgress(data);',
        'owner.hwpChunkEntered++','owner.hwpStatsEntered++') {
        if (!$ingressHost.Contains($pin)) { throw "Missing protocol ingress port: $pin" }
    }
    if (@($ingress.Members | Where-Object { $_.Identifier.ValueText -ceq 'HandleWorldPacket' }).Count -ne 1) { throw 'Expected current ingress owner' }
    (Member IngressAdapter 'public bool TryHandleControl(' 12).Replace('GoopWire.MsgGoopChunk','MsgGoopChunk').Replace('owner.','')
    (Part ModProtocolIngress 'internal void HandleWorldPacket<Port>(' 'if (port.TryDownProjectilesAndEconomy(').
        Replace('<Port>', '').Replace('Port port, ', '').Replace('where Port : struct, IPort','').
        Replace('HandleStateCoalescedBatch(port, ', 'HandleStateCoalescedBatch(').Replace('port.','')
    'throw new Exception("E9 missed progress dispatch");}'
    (Part IngressAdapter 'public bool TryDownProgressAndActors(' 'else if (type == EnemySnapWire.Message)').Replace('owner.','')
    'throw new Exception("E9 missed boss flag branch");}'
    Part World 'private void HandleClientWorldPacket(' 'if (connection.recoveryRequired'
    'throw new Exception("ACK reached gameplay dispatch");}'
    Member World 'private bool TryUpBeforeRecovery('
    Member World 'private bool TryGetClientWorldSender('
    Part World 'private readonly PoseBufferSlot poseReceiveBuffer' 'private byte[] WrapWithScope('
    foreach ($signature in 'private byte[] WrapWithScope(','private byte[] WrapWorldPacket(',
        'private bool IsWorldSessionEnvelopeReady(','private ushort CurrentWorldFloor(','private void SendWorldPacket(',
        'private static bool TryPrepareWorldEnvelope(',
        'private void DispatchWorldEnvelope(','private bool AdmitWorldEnvelope(',
        'private void DeliverWorldInner(') { Member World $signature }
    [IO.File]::ReadAllText("$PSScriptRoot/../Networking/fixtures/WorldUnrelatedDelivery.cs.inc")
    # B02 is namespace-level now; the two labels and validation call still go through the real bridge.
    $b02 = Get-PacketDomainValidator $index 'B02'
    if ($b02.Node.Parent.Identifier.ValueText -cne 'PacketPlayer' -or
        $b02.Node.Parent.Parent.Name.ToString() -cne 'EtgMultiplayer') { throw 'Expected current B02 owner' }
    $b02Cases = @(Get-PacketOuterCases $index $b02 | Where-Object { $_.Name -cin 'Port.MsgBossFlagProgress','Port.MsgBossFlagProgressAck' })
    if ($b02Cases.Count -ne 2 -or
        @($b02Cases | Where-Object { $_.Name -ceq 'Port.MsgBossFlagProgress' -and $_.Opcode -eq 0xE9 }).Count -ne 1 -or
        @($b02Cases | Where-Object { $_.Name -ceq 'Port.MsgBossFlagProgressAck' -and $_.Opcode -eq 0xEA }).Count -ne 1) { throw 'Expected exact E9/EA B02 cases' }
    'private static class Port {'
    foreach ($n in 'MsgBossFlagProgress','MsgBossFlagProgressAck') {
        (Get-TestMember -Index $index -Id "F:$owner.PlayerPacketAccess.$n").Source
    }
    (Get-TestMember -Index $index -Id "M:$owner.PlayerPacketAccess.BossFlagProgress(EtgMultiplayer.PacketSlice)").Source
    '}'
    (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.WorldEnvelopeStatus').Source
    (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.WorldEnvelopeReceiver').Source
    (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EnemyHitBatchAckWire').Source
    Get-B09PacketProjection $index @{ B02='Port.MsgBossFlagProgress','Port.MsgBossFlagProgressAck' } -RangeOnly
    Member Mod 'private static byte[] BuildPacket('
    Member Mod 'private static void WritePacketHeader('
    # This fixture keeps the actual host forwarding and the complete direct-send branch.
    $coalesce = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.SendCoalesceFlow').Node
    $transportHost = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source ChallengeRoomTransport)).GetRoot()
    $sendHost = @($transportHost.Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    if ($sendHost.Count -ne 1) { throw 'Expected the SendCoalesceFlow plugin host' }
    function Exact-SendNode($type,[string]$name) {
        $hits = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($hits.Count -ne 1) { throw "Expected one direct-send member: $name" }
        $hits[0]
    }
    $names='SendState','LeftNatively','HasTransport','TryGetPeer','IsCongested','Send','StampOfferIfNeeded','InnerType',
        'CountLeaveBlock','CountPacketOut','TraceSend','ProfileSend','RecordStateBackpressure','Log'
    '}'
    'internal static class SendCoalesceFlow {'
    'internal interface IPort {'
    $port = Exact-SendNode $coalesce 'IPort'
    foreach ($n in $names) { (Exact-SendNode $port $n).ToString() -creplace '\bPeer\b','EtgMultiplayerPlugin.Peer' }
    '}'
    'internal sealed class State {'
    $stateType = Exact-SendNode $coalesce 'State'
    foreach ($n in 'sendAttempts','sendInvalidPackets','broadcastSends','State'){(Exact-SendNode $stateType $n).ToString()}
    '}'
    foreach ($n in 'TrySendTo','BeginAttempt','HasDestination','RejectSendTo','RecordAccepted','CompleteSendTo'){
        (Exact-SendNode $coalesce $n).ToString() -creplace '\bPeer\b','EtgMultiplayerPlugin.Peer'
    }
    '}'
    'public partial class EtgMultiplayerPlugin {'
    foreach ($n in $names | Where-Object {$_ -cne 'RecordStateBackpressure'}) {
        $part = @($sendHost[0].Members | Where-Object { $_.ExplicitInterfaceSpecifier -and $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'SendCoalesceFlow.IPort' -and $_.Identifier.ValueText -ceq $n })
        if ($part.Count -ne 1) { throw "Expected live direct-send port: $n" }
        $part[0].ToString()
    }
    foreach ($n in 'sendFlow','SendTo','TrySendTo'){(Exact-SendNode $sendHost[0] $n).ToString()}
    $inner = @($sendHost[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'InnerTypeOf' -and $_.ParameterList.Parameters.Count -eq 1 })
    if ($inner.Count -ne 1) { throw 'Expected exact inner opcode adapter' }
    $inner[0].ToString().Replace('EtgMultiplayer.DatagramReceiveFlow.','DatagramReceiveFlow.')
    (Get-TestMember -Index $index -Id "F:$owner.MsgWorldEnvelope").Source
    'private static class ReceiveOpcode {'
    foreach ($n in 'MsgWorldEnvelope','WorldEnvelopeSize') {
        (Get-TestMember -Index $index -Id "F:$owner.ReceiveOpcode.$n").Source
    }
    '}'
    'private static class DatagramReceiveFlow {'
    foreach ($signature in 'System.Byte[]','System.Byte[],System.Int32,System.Int32') {
        $types = $signature.Split(',')
        (Get-TestMember -Index $index -TypeName EtgMultiplayer.DatagramReceiveFlow -Kind Method -Name InnerTypeOf -ParameterTypes $types).Source
    }
    '}'
    (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.ParticipantIdentityFlow.IdentityWireBits').Source
    (Get-TestMember -Index $index -Id 'M:EtgMultiplayer.ParticipantIdentityFlow.ReadParticipantId(System.Byte[],System.Int32)').Source
    Part Blanks 'private readonly WorldReplayOriginContextCore' '// ---- diagnostics'
    'class FlippableCover {}'
    'uint currentEnvelopeBinding {get{return worldReplayOrigin.EnvelopeBinding;}set{worldReplayOrigin.AdmitWorldEnvelope(value);}}'
    'readonly EnemyReplicaRecoveryCore enemyReplicaRecovery=new EnemyReplicaRecoveryCore();'
    'readonly SessionAdmissionTransitionsCore sessionAdmission=new SessionAdmissionTransitionsCore();'
    (Get-TestMember -Index $index -Id "T:$owner.PlayerMeshIdCursorCore").Source
    (Get-TestMember -Index $index -Id "F:$owner.playerMeshIdCursor").Source
    (Get-TestMember -Index $index -Id "F:$owner.wireAdmission").Source
    'long protocolMismatchRejects {get{return wireAdmission.ProtocolMismatchRejects;}} long contentManifestRejections {get{return wireAdmission.ContentManifestRejections;}}'
    'void ClearGoopState(){throw new NotSupportedException();} void ResetGoopWireSession(){throw new NotSupportedException();}'
    # Preserve the live plugin forwards and value port. Seed only the native catalog
    # cache and existing wire in the fixture; the packet/admission code still executes.
    $flow = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.ParticipantIdentityFlow').Node
    $adapter = (Get-TestMember -Index $index -Id "T:$owner.ParticipantIdentityPort").Node
    $pluginIdentity = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source SessionAuthorityAccess)).GetRoot().Members[0].Members |
        Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    if ($pluginIdentity.Count -ne 1) { throw 'Expected actual identity plugin owner' }
    foreach ($n in 'BuildSlotAssignment','HandleParticipantHello','LocalContentFingerprint','EnsureWireSession') {
        (Exact-SendNode $pluginIdentity[0] $n).ToString().Replace('EtgMultiplayer.ParticipantIdentityFlow.','ParticipantIdentityFlow.')
    }
    'internal struct ParticipantIdentityPort {'
    foreach ($n in 'owner','ParticipantIdentityPort','wireSessionId','boundPort','wireSessionHolders','originBindings','localIncarnationId',
        'connectionNonce','IsClient','hosting','mySlot','admissionAttemptId','connectionProcessId','participantId','MsgSlotAssign','MsgReject',
        'PacketSize','teamEntryCommitted','pickupWireMap','BuildPacket','SendTo','ClearSlotVitalsEquipment','ResetGoopWireSession','LogBoth',
        'wireAdmission','contentManifestDeferred','contentManifestMatches','contentGateReadyLogged','identityTailState','contentFingerprint',
        'RejectReasonProtocol','RejectReasonContentManifest') {
        (Exact-SendNode $adapter $n).ToString().Replace('EtgMultiplayer.CompatPickupWireMap','PickupLayout').Replace('EtgMultiplayer.ParticipantIdentityFlow.','ParticipantIdentityFlow.')
    }
    'internal void ObservePreSeatAdmission(){owner.admitted++;}'
    '}'
    'internal static class ParticipantIdentityFlow {'
    foreach ($n in 'IdentityTailState','IdentityWireBits','BuildSlotAssignment','EnsureWireSession','BeginWireSession','BindPeerOrigin',
        'DeriveGuid','NoteContentDeferral','ReadParticipantId','MsgHello','ProtocolRevision','HelloRequesterBoundBlankAck') {
        (Exact-SendNode $flow $n).ToString()
    }
    $readCached = Exact-SendNode $flow 'LocalContentFingerprint'
    if ($readCached.Body.Statements[0].ToString() -cne 'if (port.identityTailState.contentFingerprintReady) return port.contentFingerprint;') {
        throw 'Expected actual cached content gate'
    }
    'internal static uint LocalContentFingerprint(ParticipantIdentityPort port){'
    $readCached.Body.Statements[0].ToString()
    'throw new NotSupportedException("native content discovery is outside this fixture");}'
    $helloGate = Exact-SendNode $flow 'HandleParticipantHello'
    $stop = @($helloGate.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString().StartsWith('port.lobbyRemovedIdentities.Contains(identity)')
    })
    if ($stop.Count -ne 1) { throw 'Missing real pre-seat Hello boundary' }
    $helloGate.ToString().Substring(0,$helloGate.Body.OpenBraceToken.SpanStart-$helloGate.SpanStart+1)
    foreach ($st in $helloGate.Body.Statements) { if ($st.SpanStart -ge $stop[0].SpanStart) { break }; $st.ToString() }
    'port.ObservePreSeatAdmission();}'
    $helloTick = Exact-SendNode $flow 'TickParticipantHello'
    $makeHello = @($helloTick.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and $_.Declaration.Variables[0].Identifier.ValueText -ceq 'packet' })
    $sendHello = @($helloTick.Body.Statements | Where-Object { $_.ToString() -ceq 'port.SendTo(packet, port.manualPeer);' })
    if ($makeHello.Count -ne 1 -or $sendHello.Count -ne 1 -or $makeHello[0].SpanStart -ge $sendHello[0].SpanStart) { throw 'Missing actual Hello packet statements' }
    'internal static byte[] MakeUnstampedHello(ParticipantIdentityPort port){uint content=LocalContentFingerprint(port);'
    foreach ($st in $helloTick.Body.Statements) {
        if ($st.SpanStart -ge $makeHello[0].SpanStart -and $st.SpanStart -lt $sendHello[0].SpanStart){$st.ToString()}
    }
    'return packet;}'
    '}'
    'byte[] Hello(){return ParticipantIdentityFlow.MakeUnstampedHello(new ParticipantIdentityPort(this));}'
    Part Session 'private void StampSessionOffer(' 'private void HandlePacket(byte[] data, PeerHandle from)'
    # Rebind to the actual announcement cursor, state and authority port.
    $types = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source IdentityAnnouncements)).GetRoot().Members[0].Members
    $cursor = @($types | Where-Object { $_.Identifier.ValueText -ceq 'IdentityAnnouncementCursor' })
    $admission = @($types | Where-Object { $_.Identifier.ValueText -ceq 'IdentityAnnouncementAdmission' })
    if ($cursor.Count -ne 1 -or $admission.Count -ne 1) { throw 'Identity announcement type missing or ambiguous' }
    $cursor[0].ToString()
    'internal static class IdentityAnnouncementAdmission {'
    foreach ($n in 'State','IdentityAnnouncementSequenceCore','ContextCurrent','Current','Admitted') {
        $member = @($admission[0].Members | Where-Object { $_.Identifier.ValueText -ceq $n })
        if ($member.Count -ne 1) { throw "Missing announcement admission member: $n" }
        $member[0].ToString().Replace('Access live', 'IdentityAnnouncementAccess live')
    }
    '}'
    $hostType = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source SessionAuthorityAccess)).
        GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    $access = @($hostType[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'IdentityAnnouncementAccess' })
    if ($hostType.Count -ne 1 -or $access.Count -ne 1) { throw 'Missing actual announcement host/port' }
    'internal struct IdentityAnnouncementAccess {'
    foreach ($n in 'owner','IdentityAnnouncementAccess','State','Wire','Epoch','Client','Hosting','LocalSlot',
        'LocalBinding','Host','Peers','Players','Announcements','RosterEpoch') {
        $member = @($access[0].Members | Where-Object {
            $_.Identifier.ValueText -ceq $n -or $_.Declaration.Variables.Identifier.ValueText -ccontains $n
        })
        if ($member.Count -ne 1) { throw "Missing announcement port member: $n" }
        $member[0].ToString()
    }
    '}'
    foreach ($n in 'identityAdmission','identityAnnouncements','identityRosterCore','RemoteIdentityAdmitted') {
        $member = @($hostType[0].Members | Where-Object {
            $_.Identifier.ValueText -ceq $n -or $_.Declaration.Variables.Identifier.ValueText -ccontains $n
        })
        if ($member.Count -ne 1) { throw "Missing announcement host member: $n" }
        $member[0].ToString()
    }
    Part GunslingerRelay 'private const float GunslingerRelayAckSeconds' 'private void InstallGunslingerRelayHooks('
    Member GunslingerRelay 'public static void QueueGunslingerRelay('
    Member GunslingerRelay 'private void TickGunslingerRelay('
    Part BossFlagProgress '[StructLayout(LayoutKind.Explicit)]' 'public static IEnumerable<CodeInstruction> BossFlagProgressTranspiler'
    Member BossFlagProgress 'private sealed class CoopPastRewardExitWaitCore'
    Member BossFlagProgress 'private bool HasPendingCoopPastRewardAcks('
    'Coroutine StartCoroutine(object routine){throw new NotSupportedException();} void StopCoroutine(Coroutine routine){throw new NotSupportedException();} object WaitCoopPastRewardsThenExitCR(bool foyer){throw new NotSupportedException();}'
    Member BossFlagProgress 'private void ApplyNormalLichParadoxProgress('
    Part BossFlagProgress 'private static void PublishSharedBossProgress(' 'private void PublishCoopPastCultistRewardToParticipant('
    Part BossFlagProgress 'private static bool ApplyLocalCoopPastCultistRewardAndSave(' 'private void TickBossFlagProgress('
    Member BossFlagProgress 'private void TickBossFlagProgress('
    $masteryImplementation
    $mimicHooks
@'
        const int N=8192,Preheat=512;
        static int checks;
        static long allocated;
        static void Check(bool ok,string msg){checks++;if(!ok)throw new Exception(msg);}
        static void Warm(string label,Action step){
            for(int i=0;i<Preheat;i++)step();
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<N;i++)step();
            long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
            Console.WriteLine("{0}: warm={1} allocatedBytes={2}",label,N,bytes);
            allocated+=bytes;
        }
        static EtgMultiplayerPlugin Client(){
            return new EtgMultiplayerPlugin{IsClient=true,hosting=false,mySlot=1,localOriginBinding=4001};
        }
        static void Admission(){
            var h=new EtgMultiplayerPlugin();var c=Client();
            c.wireSessionId=Guid.Empty;c.mySlot=0;c.localOriginBinding=0;
            var p=new Peer{participantId=c.participantId};
            // Identity writes unbound offers (as in 019f7d0d). Only the new SendTo stamps them.
            byte[] oldHello=c.Hello(),offer=c.Hello(),oldSlot=h.BuildSlotAssignment(p),slot=h.BuildSlotAssignment(p);
            c.SendTo(offer,c.manualPeer);h.SendTo(slot,p.handle);
            Check(BitConverter.ToInt32(oldHello,60)==WireProtocol.CompatibilityRevision
                && BitConverter.ToInt32(offer,60)==WireProtocol.CompatibilityRevision
                && TeamEntryWire.Valid(slot,255) && TeamEntryWire.Valid(oldSlot,255),"same C414 shapes");
            h.HandleSessionHello(oldHello,p.handle);
            Check(h.admitted==0&&h.protocolMismatchRejects==1&&h.Sent[6]==RejectReasonProtocol,"old client refused before seat");
            h.HandleParticipantHello(offer,p.handle);
            Check(h.admitted==0&&h.contentManifestRejections==1,"old host rejects new layout even if Hello bit ignored");
            Check(!c.TryAdmitSlotAssignment(oldSlot)&&c.assignedAdmissionAttempt==Guid.Empty,"old assignment cannot pin");
            Check(!CompatCatalogHello.Matches(slot,52,c.pickupWireMap.CatalogStamp,c.pickupWireMap.LayoutStamp),
                "old client rejects new assignment");
            byte[] bitOnly=(byte[])oldHello.Clone();bitOnly[7]=offer[7];h.HandleSessionHello(bitOnly,p.handle);
            Check(h.admitted==0&&h.contentManifestRejections==2,"Hello bit alone is insufficient");
            h.HandleParticipantHello(oldHello,p.handle);h.HandleSessionHello(offer,p.handle);
            Check(h.admitted==2&&c.TryAdmitSlotAssignment(slot),"like versions admitted");
            c.wireSessionId=wire;c.mySlot=1;c.localOriginBinding=p.originBinding;
            Warm("C414 Hello + SlotAssign",delegate{
                c.SendTo(offer,c.manualPeer);h.HandleSessionHello(c.Sent,p.handle);
                h.SendTo(slot,p.handle);Check(c.TryAdmitSlotAssignment(h.Sent),"matching assignment");
            });
            Check(h.admitted==2+N+Preheat,"every warm Hello reached the identity gate");
        }
        static bool Prepare(byte[] frame,int at,int n,out WireEnvelope e){
            byte[] owned;int count;
            bool valid=TryPrepareWorldEnvelope(frame,at,n,null,out e,out owned,out count);
            if(owned!=null||count!=0)throw new Exception("E9/EA bypassed slice validation");
            return valid;
        }
        void Receive(byte[] frame,PeerHandle from){
            WireEnvelope e;
            if(!Prepare(frame,0,frame.Length,out e))throw new Exception("rejected progress envelope");
            DispatchWorldEnvelope(frame,from,e,null,0);
        }
        static void Shape(byte[] frame,bool expected){
            byte[] offset=new byte[frame.Length+12],body=new byte[frame.Length-H];
            Buffer.BlockCopy(frame,0,offset,7,frame.Length);
            Buffer.BlockCopy(frame,H,body,0,body.Length);
            WireEnvelope e;
            Check(Prepare(offset,7,frame.Length,out e)==expected,"nonzero-offset world slice");
            Check(BossFlagProgressPacketValid(body)==expected,"array parity");
        }
        static void Invalid(byte[] frame,int index,uint value){
            byte[] changed=(byte[])frame.Clone();
            if(index<8||index==24)changed[H+index]=(byte)value;
            else ProjectileWire.WriteUInt32(changed,H+index,value);
            Shape(changed,false);
        }
        static void AssertAck(byte[] ack,byte[] frame){
            Check(ack.Length==H+12&&ack[H+4]==0xea&&ack[H+5]==frame[H+5]&&ack[H+6]==frame[H+6]
                &&BitConverter.ToUInt32(ack,H+8)==BitConverter.ToUInt32(frame,H+8),"ACK opcode/kind/scope/id");
            Shape(ack,true);
        }
        static void Retry(EtgMultiplayerPlugin h,EtgMultiplayerPlugin c,Peer p,string name){
            AssertAck(c.Sent,h.Sent);
            byte[] stale=(byte[])c.Sent.Clone();stale[H+6]^=1;
            byte[] wrong=(byte[])c.Sent.Clone();wrong[WireProtocol.OffsetOriginBinding]++;
            h.Receive(wrong,p.handle);
            int sends=h.activeTransport.calls,acks=c.activeTransport.calls;
            Time.unscaledTime+=.1f;h.TickBossFlagProgress();
            Check(h.activeTransport.calls==sends,"retry throttled");
            // Lose valid ACKs. Exercise scheduled sends, real range/dispatch on both ends,
            // duplicate re-ACK and the stale-scope ACK gate on every iteration.
            Warm(name,delegate{
                Time.unscaledTime+=.5f;h.TickBossFlagProgress();
                c.Receive(h.Sent,c.manualPeer);h.Receive(stale,p.handle);
            });
            Check(h.activeTransport.calls-sends==Preheat+N&&c.activeTransport.calls-acks==Preheat+N
                &&h.pendingBossFlagProgress.Count==1,"retry and duplicate ACK counts");
            p.recoveryRequired=true;
            h.Receive(c.Sent,p.handle);
            p.recoveryRequired=false;
            Time.unscaledTime+=1;h.TickBossFlagProgress();
            Check(h.pendingBossFlagProgress.Count==0&&h.activeTransport.calls==sends+Preheat+N,"settled; no extra retry");
        }
        static void Restart(EtgMultiplayerPlugin h,EtgMultiplayerPlugin c,bool wait){
            Instance=h;QueueGunslingerRelay(GameManager.Instance,new QuickRestartOptions());
            if(wait){
                Time.unscaledTime=2.99f;h.TickGunslingerRelay();
                Check(h.gunslingerRelayPending&&h.sessionEpoch==51,"wait before three seconds");
                Time.unscaledTime=3f;
            }
            h.TickGunslingerRelay();
            Check(h.sessionEpoch==52&&!h.gunslingerRelayPending,"handoff completed");
            c.networkRestartLockedPlayer=new PlayerController{characterIdentity=PlayableCharacters.Robot};
            c.Adopt(h,true);c.networkRestartLockedPlayer=null;
            GameManager.Instance.PrimaryPlayer.characterIdentity=PlayableCharacters.Soldier;
            c.currentFloorDescriptor=new Floor{epoch=c.sessionEpoch};
            h.hostFloorCounter=c.myFloor=2;
            Time.unscaledTime+=.5f;h.TickBossFlagProgress();
        }
        static void AchievementPath(bool mimic,bool carry,bool loseAck){
            Time.unscaledTime=0;
            var h=new EtgMultiplayerPlugin();var p=h.Join();var c=Client();c.Adopt(h,false);
            Instance=h;
            GameManager gm=GameManager.Instance;int start=gm.unlocks;
            Achievement expected=mimic?Achievement.PREFIRE_ON_MIMIC:Achievement.KILL_BOSS_WITH_GLITTER;
            if(!mimic)PublishSharedBossProgress(GungeonFlags.NONE,expected);
            else if(!carry){
                bool before;
                var chest=new Chest{IsMimic=true};
                HostChestMimicPrefirePrefix(chest,out before);
                HostChestMimicPrefirePostfix(chest,before);
                Check(h.activeTransport.calls==0,"no prefire before transformation");
                chest.pickedUp=true;HostChestMimicPrefirePostfix(chest,before);
            } else {
                bool before;
                var pedestal=new RewardPedestal{IsMimic=true};
                HostPedestalMimicPrefirePrefix(pedestal,out before);
                pedestal.pickedUp=true;HostPedestalMimicPrefirePostfix(pedestal,before);
            }
            Check(h.Sent.Length==H+20&&h.Sent[H+5]==1&&h.Sent[H+6]==0
                &&BitConverter.ToInt32(h.Sent,H+16)==(int)expected,"ordinary achievement publication");
            int hostAwards=gm.unlocks,hostSends=h.activeTransport.calls;
            Check(h.TryDownProgressAndActors(MsgBossFlagProgress,new byte[0],p.handle)
                && gm.unlocks==hostAwards && h.activeTransport.calls==hostSends,"host consumes E9 without dispatch");
            if(carry){
                if(loseAck)c.Receive(h.Sent,c.manualPeer);
                Restart(h,c,false);
                Check(h.Sent.Length==H+20&&h.Sent[H+6]==1,"unqualified achievement carry");
            }
            Shape(h.Sent,true);
            Invalid(h.Sent,5,13);Invalid(h.Sent,6,2);Invalid(h.Sent,7,254);
            Invalid(h.Sent,8,0);Invalid(h.Sent,12,0);Invalid(h.Sent,16,(uint)Achievement.BEAT_A_JAMMED_BOSS);
            Invalid(h.Sent,16,uint.MaxValue);
            Check(!BossFlagProgressPacketValidSlice(new PacketSlice(h.Sent,H,19)),"short achievement");
            byte[] bad=(byte[])h.Sent.Clone();bad[H+12]++;
            int acks=c.activeTransport.calls;c.Receive(bad,c.manualPeer);
            Check(c.activeTransport.calls==acks,"no ACK for the wrong binding");
            if(!mimic&&!carry){
                bool threw=false;
                gm.callback=delegate{throw new InvalidOperationException("platform failed");};
                try{c.Receive(h.Sent,c.manualPeer);}
                catch(InvalidOperationException){threw=true;}
                finally{gm.callback=null;}
                Check(threw&&gm.unlocks==start&&c.activeTransport.calls==acks,"failed unlock is not acknowledged");
            }
            c.Receive(h.Sent,c.manualPeer);
            Check(gm.unlocks==start+1&&gm.last==expected,"correct platform achievement");
            Retry(h,c,p,expected+(carry?" carry":" ordinary")+(loseAck?" lost ACK":""));
            Check(gm.unlocks==start+1,"no duplicate award");
        }
        static void Role(){
            Time.unscaledTime=0;
            var h=new EtgMultiplayerPlugin();var p=h.Join();var c=Client();c.Adopt(h,false);
            var stats=GameStatsManager.Instance;
            int flag=(int)CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL;
            h.PublishBossFlagProgress(flag,2);
            Check(h.Sent.Length==H+20&&h.Sent[H+6]==0,"ordinary character event");
            byte[] first=(byte[])h.Sent.Clone();
            Restart(h,c,true);
            byte[] retry=h.Sent;
            Check(retry.Length==H+25&&retry[H+6]==1&&BitConverter.ToUInt32(retry,H+20)==51
                &&retry[H+24]==(byte)PlayableCharacters.Robot&&BitConverter.ToUInt32(retry,H+8)==BitConverter.ToUInt32(first,H+8),
                "floor two retries the same old transaction with original epoch and role");
            Shape(retry,true);Invalid(retry,20,0);Invalid(retry,24,255);Invalid(retry,6,0);
            Check(!BossFlagProgressPacketValidSlice(new PacketSlice(retry,H,20)),"no unqualified character carry");
            c.Receive(first,c.manualPeer);
            byte[] bad=(byte[])retry.Clone();bad[H+20]++;c.Receive(bad,c.manualPeer);
            bad=(byte[])retry.Clone();bad[H+24]=(byte)PlayableCharacters.Soldier;c.Receive(bad,c.manualPeer);
            Check(c.activeTransport.calls==0&&stats.current==0&&stats.previous==0,
                "wrong session, original epoch or character cannot apply or ACK");
            c.Receive(retry,c.manualPeer);
            Retry(h,c,p,"floor-2 personal carry");
            Check(stats.current==0&&stats.previous==1&&stats.credited==PlayableCharacters.Robot,"only original player credited");
            h.PublishBossFlagProgress(flag,2);c.Receive(h.Sent,c.manualPeer);
            Check(stats.current==1&&stats.previous==1&&h.Sent[H+6]==0,"new event remains ordinary");
        }
        static void Nested(){
            var h=new EtgMultiplayerPlugin();var p=h.Join();var c=Client();c.Adopt(h,false);
            h.PublishBossFlagProgress((int)Achievement.PREFIRE_ON_MIMIC,1);
            byte[] first=(byte[])h.Sent.Clone();
            h.PublishBossFlagProgress((int)Achievement.KILL_BOSS_WITH_GLITTER,1);
            GameManager.Instance.callback=delegate{
                GameManager.Instance.callback=null;
                c.Receive(h.Sent,c.manualPeer);AssertAck(c.Sent,h.Sent);h.Receive(c.Sent,p.handle);
            };
            c.Receive(first,c.manualPeer);AssertAck(c.Sent,first);h.Receive(c.Sent,p.handle);
            Check(h.pendingBossFlagProgress.Count==0,"equal-size nested progress did not overwrite caller");
        }
        public static string Run(){
            Check(WireProtocol.Revision==255&&WireProtocol.CompatibilityRevision==414,"revisions");
            Admission();
            AchievementPath(true,false,false);AchievementPath(false,false,false);
            AchievementPath(true,true,false);AchievementPath(false,true,false);AchievementPath(true,true,true);
            Role();Nested();
            Check(allocated==0,"warm allocations: "+allocated);
            return "R24B PASS checks="+checks+" failures=0 warm="+N+" allocatedBytes="+allocated+
                " wire="+WireProtocol.Revision+" compat="+WireProtocol.CompatibilityRevision+" nativeUnityExecution=false";
        }
    }
}
'@
)
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$work = Join-Path ([IO.Path]::GetTempPath()) ('.r24b-'+[Guid]::NewGuid().ToString('N'))
$cs = Join-Path $work 'R24B.cs'
$dll = Join-Path $work 'R24B.dll'
$oldTemp,$oldTmp = $env:TEMP,$env:TMP
$null = New-Item -ItemType Directory -Path $work
try {
    Plain $work
    $env:TEMP=$env:TMP=$work
    [IO.File]::WriteAllLines($cs,[string[]]$code,[Text.UTF8Encoding]::new($true))
    & "$fw\csc.exe" /nologo /noconfig /langversion:5 /target:library /utf8output /codepage:65001 /optimize+ '/nowarn:0649,0414,0169,0162' "/r:$fw\System.dll" "/r:$fw\System.Core.dll" "/out:$dll" $cs @units
    if ($LASTEXITCODE -ne 0) { throw "C# 5 compiler exit $LASTEXITCODE" }
    $asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
    $asm.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)::Run()
}
finally {
    $env:TEMP,$env:TMP=$oldTemp,$oldTmp
    Plain $work
    foreach ($file in $cs,$dll) {
        if ([IO.File]::Exists($file)) { Plain $file; [IO.File]::Delete($file) }
    }
    [IO.Directory]::Delete($work)
}
