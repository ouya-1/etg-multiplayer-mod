#requires -Version 7.0
# Offline /langversion:5. Real wire codecs, identity/pose gates, relay, reward
# ledger, outbox, transfer tracker and governor. No sockets, Unity or save files.
$ErrorActionPreference = 'Stop'
$repo = (Join-Path $PSScriptRoot '../../..')
function Plain($path) {
    for ($p=Get-Item -LiteralPath $path -Force; $null -ne $p;) {
        if ($p.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $path" }
        if ($p.PSIsContainer) { $p=$p.Parent } else { $p=$p.Directory }
    }
}
Plain $PSCommandPath
. (Join-Path $PSScriptRoot 'test_reconnect_wait.ps1') -B09Projection
$index = New-PacketDomainIndex
. (Join-Path $PSScriptRoot '../Gameplay/helpers/GameplayOfflineCompilation.ps1')
$byLeaf = Get-H2UnitIndex (Join-Path $repo 'src')
function Unit($name) {
    $leaf = if ($name -eq 'PoseBufferSlot') { "$name.cs" } else { "EtgMultiplayer$name.cs" }
    $file = $byLeaf.get_Item($leaf)
    Plain $file
    $file
}
$cache = @{}
function ReadUnit($name) {
    if (!$cache.ContainsKey($name)) { $cache[$name] = [IO.File]::ReadAllText((Unit $name)) }
    $cache[$name]
}
function Part($name,$start,$stop) {
    $s=ReadUnit $name
    $a=$s.IndexOf($start,[StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $name / $start" }
    $b=$s.IndexOf($stop,$a+$start.Length,[StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing $name / $stop" }
    $s.Substring($a,$b-$a)
}
function Member($name,$start,[int]$indent=8) {
    $space=' '*$indent
    $hit=[regex]::Matches((ReadUnit $name),'(?ms)^'+$space+[regex]::Escape($start)+'.*?^'+$space+'\}\r?$')
    if ($hit.Count -ne 1) { throw "Missing or ambiguous $name / $start" }
    $hit[0].Value
}
function R23Node($file,$owner,$name,$explicit='', [switch]$Syntax) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((ReadUnit $file)).GetRoot()
    $m = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $owner
    } | ForEach-Object Members | Where-Object {
        ($_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name) -and
        $(if ($explicit) { $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq $explicit } else { !$_.ExplicitInterfaceSpecifier })
    })
    if ($m.Count -ne 1) { throw "Missing or ambiguous R23 production member $file/$owner/$name" }
    if ($Syntax) { return $m[0] }
    $m[0].ToString()
}
function Require($name,$pattern) {
    if ((ReadUnit $name) -cnotmatch $pattern) { throw "Missing production route in $name : $pattern" }
}
Require Session 'if \(type == MsgHello\)\s*\{\s*HandleSessionHello\(data, from\);'
Require Session 'if \(type == MsgSlotAssign && !TryAdmitSlotAssignment\(data\)\) return;'
Require Session 'if \(IsWorldPayload\(type\) && sessionStarted && sessionEpoch != 0\)\s*\{[^}]+unwrappedWorldDrops\+\+;[^}]+return;'
Require IngressAdapter 'else if \(type == WireProtocol.MsgPlayerPoseBatch\)\s*\{\s*owner\.HandlePlayerPoseBatch\(data, from\);\s*return true;'
Require IngressAdapter 'if \(owner\.IsClient\) owner\.DispatchBossFlagProgress\(data\);'
Require Floors 'networkRestartLockedPlayer = gm.PrimaryPlayer;[\s\S]*currentFloorDescriptor = floor;[\s\S]*?if \(newSession\) RefreshBossFlagProgressRun\(\);'
Require Floors 'bool boundVisuals = pagedVisuals && packet\[7\] == BoundVisualReady;'
Require World '\|\| innerType == WireProtocol.MsgPlayerPoseBatch'
$units = 'Protocol','TransportPolicy','EnemyHitBatchAckWire','ReliableStream','CompatCatalogHello','TeamEntryWire','CompatPersistentVisual',
    'PoseBufferSlot','PlayerPoseBatchWire','PacketInput','PacketSlice','ProjectileWire','RoomFootprintWire','SampleHistory',
    'Playout','WorkScheduler','BaselineTransfer','GoopWire','DifficultyRules','DoorLockWire','SharedKeysCore','IdentityRosterCore',
    'CoordinatedRestartFlagsCore','EnemyReplicaRecoveryCore','SessionAdmissionTransitionsCore','WireSessionAdmissionIdentityCore',
    'RosterAnnouncementLedgerCore','IdentityAnnouncements','ConnectionStateCore' | ForEach-Object { Unit $_ }
$units += $byLeaf.get_Item('IdentityAnnouncementWire.cs')
$flags = [regex]::Matches((ReadUnit BossFlagProgress),'\bGungeonFlags\.(\w+)') |
    ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
$code = @(
@'
using System;
using System.Net;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
namespace UnityEngine {
    public class Coroutine {}
    public static class Time { public static float unscaledTime; }
    public struct Vector3 {
        public float x,y,z; public static Vector3 zero;
        public Vector3(float a,float b,float c){x=a;y=b;z=c;}
        public static Vector3 operator -(Vector3 a,Vector3 b){return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);}
    }
    public struct Vector2 {
        public float x,y; public static Vector2 zero;
        public float sqrMagnitude {get{return x*x+y*y;}}
        public static explicit operator Vector2(Vector3 v){return new Vector2{x=v.x,y=v.y};}
        public static Vector2 operator /(Vector2 a,float b){return new Vector2{x=a.x/b,y=a.y/b};}
        public static Vector2 ClampMagnitude(Vector2 a,float b){return a;}
    }
}
namespace EtgMultiplayer {
'@
    Get-B09Wire403
    (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.WeaponRefactorRules').Source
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
    Member ProjectileDescriptor 'public static class ContentManifest' 4
    'public enum GungeonFlags { '+ ($flags -join ',') +' }'
@'
    public enum PlayableCharacters { Pilot,Convict,Soldier,Guide,Robot,Bullet,Eevee,CoopCultist }
    public enum CharacterSpecificGungeonFlags { CLEARED_BULLET_HELL,KILLED_PAST,KILLED_PAST_ALTERNATE_COSTUME }
    public enum Achievement { BEAT_A_JAMMED_BOSS,KILL_BOSS_WITH_GLITTER }
    public enum TrackedStats { META_CURRENCY,TIMES_KILLED_PAST }
    public class PlayerController {
        public PlayableCharacters characterIdentity;
        public bool IsTemporaryEeveeForUnlock,IsUsingAlternateCostume,CharacterUsesRandomGuns;
    }
    public struct QuickRestartOptions {public byte ChallengeMode;}
    public class GameManager {
        public static GameManager Instance=new GameManager(); public static bool HasInstance=true;
        public bool IsLoadingLevel;
        public PlayerController PrimaryPlayer=new PlayerController();
        public enum GameMode { NORMAL,SUPERBOSSRUSH }
        public GameMode CurrentGameMode;
        public GameManager platformInterface {get{return this;}}
        public int TargetQuickRestartLevel;
        public void QuickRestart(QuickRestartOptions o){}
        public void AchievementUnlock(Achievement a){}
    }
    public class GameStats {public void SetFlag(CharacterSpecificGungeonFlags f,bool b){}}
    public class GameStatsManager {
        public static GameStatsManager Instance=new GameStatsManager(); public static bool HasInstance=true;
        public bool IsInSession=true; public int current,previous,flags,stats;
        public PlayableCharacters credited;
        public Dictionary<PlayableCharacters,GameStats> m_characterStats;
        public static bool Save(){return true;}
        public void RegisterStatChange(TrackedStats s,float x){stats++;}
        public void SetFlag(GungeonFlags f,bool b){flags++;}
        public void SetCharacterSpecificFlag(CharacterSpecificGungeonFlags f,bool b){current++;}
        public void SetCharacterSpecificFlag(PlayableCharacters c,CharacterSpecificGungeonFlags f,bool b){previous++;credited=c;}
    }
    static class StateFrameCoalesceWire {
        public const byte Message=0x2C;
        public struct CoalescedSubPacket {}
        public static bool TryUnpackSlices(byte[] d,int p,int n,CoalescedSubPacket[] s,out int count){throw new Exception();}
    }
    internal struct TransportSendPolicy {}
    public partial class EtgMultiplayerPlugin : SendCoalesceFlow.IPort {
        const int N=8192;
        static int checks;
        static void Check(bool b,string msg){checks++;if(!b)throw new Exception(msg);}
        static long Warm(string path,Action step){
            for(int i=0;i<512;i++)step();
            long mark=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<N;i++)step();
            long bytes=GC.GetAllocatedBytesForCurrentThread()-mark;
            Console.WriteLine("{0}: warm={1} allocatedBytes={2}",path,N,bytes);
            Check(bytes==0,path+" allocated "+bytes);
            return bytes;
        }
        static EtgMultiplayerPlugin Instance;
        static readonly Guid wire=Guid.NewGuid();
        const byte ProtocolRevision=WireProtocol.Revision, MsgWorldEnvelope=WireProtocol.MsgWorldEnvelope;
        const byte MsgPlayerState=1,MsgSlotAssign=3,MsgReject=8,MsgHello=9,HelloRequesterBoundBlankAck=8;
        const byte RejectReasonContentManifest=2,RejectReasonProtocol=4,MsgBlankAck=0x84;
        const byte MsgGoopChunk=0x4e,MsgGoopBaselineBegin=0x4d,MsgGoopBaselineEnd=0x4f;
        const byte MsgGoopOps=0x4a,MsgEnemyDeath=0x1a,MsgEnemyRemove=0x11,MsgPlayerViewport=0x70;
        internal const int MaxPeers=3;
        const int PeerTimeout=8,PacketSize=24,WorldEnvelopeSize=WireProtocol.EnvelopeSize;
        const uint Magic=WireProtocol.Magic;
        const byte FlagFlipX=1,FlagBodyHidden=2,FlagStealthed=4,FlagAltCostume=8,FlagMetalSkin=16,FlagPetting=32;
        const int DeathPresentationSize=5;
        bool hosting=true, IsClient, sessionStarted=true, localSessionLeftNatively;
        byte mySlot;
        int hostFloorCounter=1, myFloor=1;
        uint sessionEpoch=51, localOriginBinding=4000, lastRosterEpoch=51;
        Guid participantId=Guid.NewGuid(),admissionAttemptId=Guid.NewGuid(),connectionProcessId=Guid.NewGuid();
        uint lastRosterRevision,rosterRevision;
        PeerHandle manualPeer=new PeerHandle{id=4};
        readonly RosterAnnouncementLedgerCore rosterAnnouncements=new RosterAnnouncementLedgerCore();
        bool hasRosterRevision {get{return rosterAnnouncements.HasReceivedRoster;}}
        internal class Peer {
            public byte claimedSlot; public Guid incarnationId;
            public int assignedSlot;public PeerHandle handle;public uint originBinding;
            public bool transportRecoveryPending,recoveryRequired,hostResumeRequired,contentVerified=true,hasIdentity=true;
            public bool checkpointDeflate,playerShotShell,stablePoof,associatedMeshes;
            public Guid marker77Wire; public uint marker77Binding,marker77Generation,connectionGeneration; public PeerHandle marker77Handle;
            public Guid participantId=Guid.NewGuid();
            public byte charIdentity=(byte)PlayableCharacters.Robot,clipIndex,clipFrame,clipFlags;
            public byte remoteOverrideAnimKind;
            public Vector3 netPos,prevNetPos,lastPos; public Vector2 velocity,remoteGunOffset;
            public RoomFootprint roomFootprint;
            public float lastRx,lastPoseRenderTime,lastPacketTime,poseUpdatedAt,sprLocalX;
            public bool hasLifeOrbReleasePose,hasPos,hasPoseSourceTick,flipX,remoteBodyHidden,remoteStealthed,
                remoteAltCostume,remoteMetalSkin,remotePetting;
            public uint poseSourceTick;public ushort floor,remoteGunId,remoteGunAngle;
            public readonly PositionSampleHistory history=new PositionSampleHistory(1f/60f);
            public readonly PlayoutHistory playoutHistory=new PlayoutHistory();
            public readonly PlayoutClock playoutClock=new PlayoutClock();
            public readonly RemotePoseGate poseGate=new RemotePoseGate();
        }
        readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        EtgMultiplayerPlugin(byte slot=0) {
            wireAdmission.BeginHost(wire);
            EnsureIdentityAnnouncementNamespace();
            rosterAnnouncements.AcceptRoster();
            mySlot=slot; IsClient=slot!=0; hosting=!IsClient;
            if(IsClient){localOriginBinding=(uint)(4000+slot);peers.Add(manualPeer,new Peer{handle=manualPeer});}
        }
        Peer Join(int slot){
            PeerHandle h=new PeerHandle{id=slot};
            Peer p=new Peer{handle=h,assignedSlot=slot,originBinding=(uint)(4000+slot)};
            if(hosting)peers.Add(h,p);
            Peer v=new Peer{handle=h,assignedSlot=slot,originBinding=p.originBinding,participantId=p.participantId};
            remotePlayers.Add(slot,v);
            byte mask=(byte)(1<<slot);
            for(int i=0;i<=MaxPeers;i++) if(identityRosterCore.Contains(i)) mask|=(byte)(1<<i);
            identityRosterCore.SetMask(mask);
            identityAnnouncements[slot]=new IdentityAnnouncementCursor{wire=wireSessionId,epoch=sessionStarted?sessionEpoch:0,
                binding=p.originBinding,slot=slot,participant=p.participantId,player=v,source=IsClient?peers[manualPeer]:p,
                localSlot=mySlot,localBinding=localOriginBinding,client=IsClient,host=manualPeer};
            return p;
        }
        void LogBoth(string s){}
        uint LocalOriginBinding(){return localOriginBinding;}
        bool PeerSendable(PeerHandle h){return h.IsValid;}
        void ResetRemoteRoomState(Peer p){}
        void IngestWeaponFooter(Peer p,byte[] d){}
        float SampleArrivalTime(){return Time.unscaledTime;}
        int[] poseRxBySlot=new int[4];
        long poseNamespaceResets,poseDropEnvelope,envelopeRejects,envelopedPosePacketsIn,poseDropSlot,
            poseDropClientNotHost,envelopeOriginRejects,poseDropClientOwnSlot,poseDropClientIdentity,
            poseDropHostLink,poseDropHostBinding,poseDropHostIdentity,poseDropFootprint,poseDropNonFinite,
            stalePlayerStateRejects,duplicatePlayerSamples,poseSessionRejects,poseOriginRejects,sameRevAccepted,
            positionPacketsIn,worldPacketsDroppedNoSession,envelopeSessionRejects,envChunkEpochRejectsEver,
            envBeginEpochRejectsEver,envEndEpochRejectsEver,envDeathEpochRejectsEver,envRemoveEpochRejectsEver,
            envSessionGoopOpRejects,wireSessionRejects,envChunkWireRejectsEver,envBeginWireRejectsEver,
            envEndWireRejectsEver,envelopeFloorRejects,envFloorRejectsChunk,envChunkFloorRejectsEver,
            envBeginFloorRejectsEver,envEndFloorRejectsEver,envFloorGoopOpRejects,envSrcMismatch,envSrcMismatchChunk,envChunkToDispatch;
        enum FloorPacketTraceGate {Epoch,Wire,Floor,PoseRoute,Source,Dispatch}
        void TraceFloorTransitionPacket(byte opcode,FloorPacketTraceGate gate){}
        void ViewportGateRejected(string a,string b){}
        bool TryGetClientWorldSender(PeerHandle h,byte type,out Peer p){throw new Exception();}
        void DispatchStateCoalescedBatch(byte[] d,PeerHandle h,bool client,int n){throw new Exception();}
        bool TryCoalesceWorldSend(byte[] d,PeerHandle h){return false;}
        void SendWrappedPoseForOrigin(byte[] b,ushort floor,uint binding,PeerHandle h){throw new Exception();}
        static bool CanBorrowEnvelopeInner(byte op){return op==WireProtocol.MsgPlayerPoseBatch;}
        readonly byte[][] envelopeBorrowBuffers=new byte[WireProtocol.MaxInnerPayload+1][];
        void DispatchClientWorldPacket(byte[] data,PeerHandle source){
            if(data[4]==WireProtocol.MsgPlayerPoseBatch)HandlePlayerPoseBatch(data,source);
            else if(data[4]==MsgBossFlagProgress)DispatchBossFlagProgress(data);
            else throw new Exception();
        }
        void HandleClientWorldPacket(byte[] packet,PeerHandle h){
            if(packet[4]!=MsgBossFlagProgressAck)throw new Exception();
            HandleBossFlagProgressAck(packet,peers[h]);
        }
        void Receive(byte[] bytes,PeerHandle source){
            WireEnvelope e;byte[] owned;int count;
            if(!TryPrepareWorldEnvelope(bytes,0,bytes.Length,null,out e,out owned,out count))throw new Exception("invalid envelope");
            DispatchWorldEnvelope(bytes,source,e,owned,count);
        }

        class Sink {
            public byte[][] packets=new byte[5][];
            public int[] calls=new int[5];
            public bool block;
            public SendResult TrySend(PeerHandle h,TransportSendPolicy policy,byte[] b,int off,int n){
                calls[h.id]++;
                byte[] copy=packets[h.id];
                if(copy==null||copy.Length!=n)packets[h.id]=copy=new byte[n];
                Buffer.BlockCopy(b,off,copy,0,n);
                if(block&&h.id==1)return SendResult.WouldBlock;
                return h.id==2?SendResult.BufferConsumed:SendResult.Sent;
            }
        }
        readonly Sink activeTransport=new Sink();
        internal SendResult? RejectSendTo(byte[] b,PeerHandle h,out TransportSendPolicy policy){policy=new TransportSendPolicy();return null;}
        internal SendResult CompleteSendTo(byte[] b,PeerHandle h,TransportSendPolicy p,SendResult result){return result;}
'@
    Part Weapons 'private const int WeaponSecondaryBlockSize' 'private const int WeaponSecondaryOffset'
    (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.EtgMultiplayerPlugin.PlayerStatePacketSize').Source
    Member Weapons 'private static bool WeaponFooterValid('
    Member Mod 'private static byte[] BuildPacket('
    Member Mod 'private static void WritePacketHeader('
    R23Node ChallengeRoomTransport EtgMultiplayerPlugin SendTo
    R23Node ChallengeRoomTransport EtgMultiplayerPlugin TrySendTo
    R23Node ChallengeRoomTransport EtgMultiplayerPlugin Send 'SendCoalesceFlow.IPort'
    R23Node ChallengeRoomTransport EtgMultiplayerPlugin StampOfferIfNeeded 'SendCoalesceFlow.IPort'
    foreach ($member in 'IdentityAnnouncementSize','identityAdmission','identityAnnouncements','identityRosterCore',
        'identityAnnouncementSequenceCore','EnsureIdentityAnnouncementNamespace','RemoteIdentityAdmitted',
        'HandleIdentityAnnouncement','IdentityAnnouncementAccess','BuildIdentityPacket') {
        R23Node SessionAuthorityAccess EtgMultiplayerPlugin $member
    }
    R23Node Mod EtgMultiplayerPlugin MsgIdentity
    R23Node Session EtgMultiplayerPlugin MaxLobbyCharacterIdentity
    R23Node ModNetworkHeartbeat EtgMultiplayerPlugin connectionState
    'void RemoveRemotePlayer(int slot){throw new NotSupportedException("native removal outside R23A");}'
    'void ClearActiveItemSlotReceipts(int slot){throw new NotSupportedException("receipt cleanup outside R23A");}'
    'void RetireActiveItemAnswersForRebind(int slot,Guid incarnation){throw new NotSupportedException("answer cleanup outside R23A");}'
    'void ResetLobbyReadiness(){throw new NotSupportedException("lobby reset outside R23A");}'
    'Peer FindPeerBySlot(int slot){foreach(Peer p in peers.Values)if(p.assignedSlot==slot)return p;return null;}'
    Member Session 'private void ResetRemotePoseSpatialState('
    Member Session 'private void LogPoseAvailability('
    Part Session 'private void EnsurePoseNamespace(' 'private void ApplyRemotePlayerPacket('
    Part World 'private readonly PoseBufferSlot poseReceiveBuffer' 'private byte[] WrapWithScope('
    foreach ($signature in 'private byte[] WrapWithScope(','private byte[] WrapWorldPacket(',
        'private bool IsWorldSessionEnvelopeReady(','private ushort CurrentWorldFloor(',
        'private void SendWorldPacket(','private SendResult TrySendWorldPacketToPeer(',
        'private byte[] BorrowEnvelopeInnerBuffer(','private static bool TryPrepareWorldEnvelope(',
        'private void DispatchWorldEnvelope(','private bool AdmitWorldEnvelope(',
        'private void DeliverWorldInner(') { Member World $signature }
    [IO.File]::ReadAllText("$PSScriptRoot/../Networking/fixtures/WorldUnrelatedDelivery.cs.inc")
    (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.WorldEnvelopeStatus').Source
    (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.WorldEnvelopeReceiver').Source
    $playerPort = R23Node ActiveEffectFeedback EtgMultiplayerPlugin PlayerPacketAccess -Syntax
    'private static class Port {'
    foreach ($name in 'MsgPlayerState','PlayerStatePacketSize','WeaponFooterOffset','MsgBossFlagProgress',
        'MsgBossFlagProgressAck','PoseBatch','PoseBatchSlice','BossFlagProgress') {
        $decl = @($playerPort.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($decl.Count -ne 1) { throw "Missing/ambiguous PlayerPacketAccess.$name" }
        $decl[0].ToString()
    }
    '}'
    $projection = Get-B09PacketProjection $index @{ B02='Port.MsgPlayerState','WireProtocol.MsgPlayerPoseBatch','Port.MsgBossFlagProgress','Port.MsgBossFlagProgressAck' }
    # R23 compiles the complete production PacketInput.cs in $units. Do not let
    # B09's fixture-local subset shadow that owner inside the live B02 validator.
    $scope = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class R23Projection {`n$projection`n}").GetRoot().Members[0]
    foreach ($member in $scope.Members) {
        if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $member.Identifier.ValueText -ceq 'PacketInput') { continue }
        $member.ToFullString()
    }

    R23Node PlayerMeshes EtgMultiplayerPlugin PlayerMeshIdCursorCore
    R23Node PlayerMeshes EtgMultiplayerPlugin playerMeshIdCursor
    R23Node SessionAuthorityAccess EtgMultiplayerPlugin ReadParticipantId
    Part Blanks 'private readonly WorldReplayOriginContextCore' '// ---- diagnostics'
    'class FlippableCover {}'
    'uint currentEnvelopeBinding {get{return worldReplayOrigin.EnvelopeBinding;}set{worldReplayOrigin.AdmitWorldEnvelope(value);}}'
    'readonly EnemyReplicaRecoveryCore enemyReplicaRecovery=new EnemyReplicaRecoveryCore();'
    'readonly SessionAdmissionTransitionsCore sessionAdmission=new SessionAdmissionTransitionsCore();'
    foreach ($member in 'wireAdmission','wireSessionId','protocolMismatchRejects','contentManifestRejections') {
        R23Node SessionAuthorityAccess EtgMultiplayerPlugin $member
    }
    'void ClearGoopState(){throw new NotSupportedException();} void ResetGoopWireSession(){throw new NotSupportedException();}'
    R23Node SessionAuthorityAccess EtgMultiplayerPlugin BuildSlotAssignment
    R23Node SessionAuthorityAccess EtgMultiplayerPlugin HandleParticipantHello
    Part Session 'private void StampSessionOffer(' 'private void HandlePacket(byte[] data, PeerHandle from)'
    'byte[] Hello(){return ParticipantIdentityFlow.FixtureHello(new ParticipantIdentityPort(this));}'
    'internal struct ParticipantIdentityPort {'
    $participantPort = R23Node SessionAuthorityAccess EtgMultiplayerPlugin ParticipantIdentityPort -Syntax
    foreach ($name in 'owner','ParticipantIdentityPort','BuildPacket','pickupWireMap','wireSessionId','teamEntryCommitted','PacketSize',
        'IdentityAnnouncementSize','MsgSlotAssign','participantId','connectionProcessId','admissionAttemptId','IsClient','hosting','sessionStarted',
        'contentManifestDeferred','contentGateReadyLogged','contentManifestMatches','SendTo','LogBoth','MsgReject','RejectReasonProtocol',
        'RejectReasonContentManifest','wireAdmission','mySlot','MaxPeers','MaxLobbyCharacterIdentity','EnsureIdentityAnnouncementNamespace',
        'FindPeerBySlot','localOriginBinding','MsgIdentity','sessionEpoch','identityAnnouncementSequenceCore','lastRosterRevision','rosterRevision') {
        $decl = @($participantPort.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($decl.Count -ne 1) { throw "Missing/ambiguous ParticipantIdentityPort.$name" }
        $decl[0].ToString()
    }
    'internal void ObservePreSeatAdmission(){owner.admitted++;} internal uint FixtureFingerprint(){return owner.LocalContentFingerprint();}'
    'internal uint FixtureBinding(Peer peer){return owner.BindPeerOrigin(peer);} internal void FixtureDeferral(string side){owner.NoteContentDeferral(side);}'
    '}'
@'

        CompatPickupWireMap pickupWireMap=new CompatPickupWireMap();
        bool contentGateReadyLogged,teamEntryCommitted;
        long contentManifestDeferred,contentManifestMatches;
        int admitted;

        uint BindPeerOrigin(Peer p){return p.originBinding;}

        void EnsureWireSession(){if(wireSessionId==Guid.Empty)throw new InvalidOperationException("unseeded fixture wire");}
        uint LocalContentFingerprint(){return 0x11809160u;}
        void NoteContentDeferral(string s){}
        void RetireBigShotgunRequests(){}
        void ClearPendingGoopBaselineRefusal(){}
        class Floor {public bool restart;public uint epoch;}
        Floor currentFloorDescriptor;
        PlayerController networkRestartLockedPlayer;
        readonly CoordinatedRestartFlagsCore restartFlags=new CoordinatedRestartFlagsCore();
        bool coordinatedRestart {get{return restartFlags.IsCoordinatingRestart;}}
        bool nextFloorRestartsRun {get{return restartFlags.NextFloorRestartsRun;}}
        RunDifficultyRules lockedRunDifficultyRules=RunDifficultyRules.CreateNormal();
        void StartSession(bool restart){sessionEpoch++;hostFloorCounter=0;}
        void ClearEnemies(){}
        void ReleaseRecoveryProtection(){}
        void ResetNpcContributions(){}
        void Adopt(EtgMultiplayerPlugin h,bool restart){
            sessionEpoch=h.sessionEpoch;currentFloorDescriptor=new Floor{epoch=sessionEpoch,restart=restart};
            RefreshBossFlagProgressRun();
        }
        void Restart(){
            Instance=this;
            QueueGunslingerRelay(GameManager.Instance,new QuickRestartOptions());
            TickGunslingerRelay();
        }
'@
    Part GunslingerRelay 'private const float GunslingerRelayAckSeconds' 'private void InstallGunslingerRelayHooks('
    Member GunslingerRelay 'public static void QueueGunslingerRelay('
    Member GunslingerRelay 'private void TickGunslingerRelay('
    Part BossFlagProgress '[StructLayout(LayoutKind.Explicit)]' 'public static IEnumerable<CodeInstruction> BossFlagProgressTranspiler'
    Member BossFlagProgress 'private sealed class CoopPastRewardExitWaitCore'
    Member BossFlagProgress 'private bool HasPendingCoopPastRewardAcks('
    'Coroutine StartCoroutine(object routine){throw new NotSupportedException();} void StopCoroutine(Coroutine routine){throw new NotSupportedException();} object WaitCoopPastRewardsThenExitCR(bool foyer){throw new NotSupportedException();}'
    Member BossFlagProgress 'private void ApplyNormalLichParadoxProgress('
    Part BossFlagProgress 'private static bool UsesCurrentBossProgressCharacter(' 'private void PublishCoopPastCultistRewardToParticipant('
    Part BossFlagProgress 'private static bool ApplyLocalCoopPastCultistRewardAndSave(' 'private void TickBossFlagProgress('
    Member BossFlagProgress 'private void TickBossFlagProgress('
    Member GoopBaseline 'private void TickGoopBaselineOutbox('
    Member GoopBaseline 'private byte[] GoopBeginForSend('
    Member GoopBaseline 'private BaselineTransferTracker BaselineTransfers('
    Member GoopBaseline 'private int GoopTransferFloor'
@'
        int goopBaselineNextStream;
        uint goopHostTick=1;
        long goopBaselineOutboxBytes,goopBaselineFloorBarrier,goopBaselineOutboxDeferred,goopBaselinePartsSent,
            goopBaselineTransfersSuspended,goopBaselineOutboxDropped,goopBaselineOutboxDrains,goopBaselineOutboxPeak;
        readonly FrameWorkGovernor workGovernor=new FrameWorkGovernor();
        BaselineTransferTracker baselineTransfers;
        void TickGoopBaselineCut(){}
        // Deterministic .10 ms send cost: the entire reserved share.
        class CostClock {long ticks;public long ElapsedTicks{get{return ++ticks;}}}
        readonly CostClock profileClock=new CostClock();
        static double ProfileSeconds(long ticks){return ticks*0.0001;}
        static byte[] Inner(byte[] packet){
            byte[] inner=new byte[packet.Length-WorldEnvelopeSize];
            Array.Copy(packet,WorldEnvelopeSize,inner,0,inner.Length);return inner;
        }
        readonly byte[] pose=new byte[PlayerStatePacketSize], incoming=new byte[PlayerStatePacketSize+WorldEnvelopeSize];
        void Sample(Peer p,uint seq,byte frame,uint tick){
            WritePacketHeader(pose,MsgPlayerState,(byte)p.assignedSlot,new Vector3(1,2,3),0,2,(ushort)hostFloorCounter);
            pose[20]=frame;pose[21]=128;pose[WeaponFooterOffset]=ProtocolRevision;
            ProjectileWire.WriteUInt32(pose,24,seq);ProjectileWire.WriteUInt32(pose,28,tick);
            EnvelopeCodec.WriteInto(incoming,pose,WireProtocol.ScopeFloor,(ushort)hostFloorCounter,
                sessionEpoch,wireSessionId,p.originBinding);
            Receive(incoming,p.handle);
        }
        static long Poses(){
            var h=new EtgMultiplayerPlugin();var c=new EtgMultiplayerPlugin(3);
            Peer a=h.Join(1),b=h.Join(2);h.Join(3);c.Join(1);c.Join(2);
            h.Sample(a,10,1,100);h.Sample(a,9,2,90);h.FlushRelayedPlayerPoseBatches();
            byte[] one=h.activeTransport.packets[3];
            Check(one[4]==15&&one[40]==1&&BitConverter.ToUInt32(one,60)==10&&h.stalePlayerStateRejects==1,"N then N-1");
            Check(BitConverter.ToUInt32(one,WireProtocol.OffsetOriginBinding)==a.originBinding,"single original identity");
            c.Receive(one,c.manualPeer);
            h.Sample(a,10,1,100);h.Sample(a,11,1,90);h.FlushRelayedPlayerPoseBatches();
            Check(h.activeTransport.calls[3]==1&&h.duplicatePlayerSamples==1&&h.stalePlayerStateRejects==2,"rejected samples never forwarded");
            h.Sample(a,10,3,100);h.FlushRelayedPlayerPoseBatches();c.Receive(h.activeTransport.packets[3],c.manualPeer);
            Check(h.sameRevAccepted==1&&c.sameRevAccepted==1&&c.remotePlayers[1].clipFrame==3,"same-sample revision");
            h.Sample(a,11,4,110);h.Sample(b,12,5,120);h.FlushRelayedPlayerPoseBatches();
            byte[] batch=h.activeTransport.packets[3], raw=Inner(batch);
            WireEnvelope env;string err;
            Check(EnvelopeCodec.TryRead(batch,batch.Length,out env,out err)&&env.Scope==WireProtocol.ScopeFloor&&env.Floor==1
                &&env.SessionEpoch==51&&env.OriginBindingId==h.localOriginBinding&&env.WireSessionId==wire,"4P world envelope");
            Check(raw[4]==10&&raw[6]==2&&PlayerPoseBatchWire.Valid(raw,PlayerStatePacketSize)
                &&PlayerPoseBatchWire.Origin(raw,8)==a.originBinding
                &&PlayerPoseBatchWire.Origin(raw,14+PlayerStatePacketSize)==b.originBinding,"entry bindings");
            byte[] offset=new byte[batch.Length+6];Array.Copy(batch,0,offset,3,batch.Length);
            Check(WorldEnvelopeReceiver.IsComplete(offset,3,batch.Length),"batch range");
            offset[3+WorldEnvelopeSize+6]=1;
            Check(!WorldEnvelopeReceiver.IsComplete(offset,3,batch.Length),"unchanged structural checks");
            c.Receive(batch,a.handle);c.myFloor=2;c.Receive(batch,c.manualPeer);c.myFloor=1;
            c.sessionEpoch++;c.Receive(batch,c.manualPeer);c.sessionEpoch--;
            Check(c.envSrcMismatch==1&&c.envelopeFloorRejects==1&&c.envelopeSessionRejects==1&&!c.remotePlayers[2].hasPos,"source, floor, epoch gates");
            c.Receive(batch,c.manualPeer);
            Check(c.remotePlayers[1].clipFrame==4&&c.remotePlayers[2].clipFrame==5,"sibling delivery");
            c.identityAnnouncements[1].binding++;
            h.Sample(a,12,6,120);h.Sample(b,13,7,130);h.FlushRelayedPlayerPoseBatches();c.Receive(batch,c.manualPeer);
            Check(c.poseDropClientIdentity==1&&c.remotePlayers[1].clipFrame==4&&c.remotePlayers[2].clipFrame==7,"reject only retired entry");
            c.identityAnnouncements[1].binding--;
            h.Sample(a,13,7,130);h.Sample(b,14,8,140);int sent=h.activeTransport.calls[3];
            h.hostFloorCounter++;h.FlushRelayedPlayerPoseBatches();h.hostFloorCounter--;
            Check(sent==h.activeTransport.calls[3],"do not relabel old floor");
            var lobby=new EtgMultiplayerPlugin{sessionStarted=false,sessionEpoch=0};
            Peer la=lobby.Join(1),lb=lobby.Join(2);lobby.Join(3);
            lobby.Sample(la,1,1,1);lobby.Sample(lb,1,1,1);lobby.FlushRelayedPlayerPoseBatches();
            Check(lobby.activeTransport.packets[3][4]==10,"preserve pre-run batch");
            uint n=100;long start=c.positionPacketsIn;
            long bytes=Warm("accepted+stale/4P pose relay+decode",delegate{
                n++;Time.unscaledTime+=.05f;
                h.Sample(a,n,3,n*50);h.Sample(a,n-1,4,n*50-50);h.Sample(b,n,5,n*50);
                h.FlushRelayedPlayerPoseBatches();c.Receive(h.activeTransport.packets[3],c.manualPeer);
                Check(c.remotePlayers[1].poseGate.Watermark.PoseSeq==n&&c.remotePlayers[2].poseGate.Watermark.PoseSeq==n,"newest two");
            });
            Check(c.positionPacketsIn-start==2*(N+512),"all warmed siblings applied");
            return bytes;
        }
        sealed class Visuals:ICompatPersistentVisualHost,ICompatPersistentVisualOrigins {
            public uint[] bindings={4000,4001,4002,4003};
            public uint[] Bindings{get{return bindings;}}
            public bool Current(int slot,uint b){return b==bindings[slot];}
            public uint LegacyBinding(int slot){return 0;}
            public void Adopt(int slot,uint b){bindings[slot]=b;}
            public bool AttachOrUpdateVisual(byte s,uint id,object asset,ref CompatPersistentVisualRecord row){return true;}
            public void DetachVisual(byte s,uint id){}
            public void ClearSlotVisuals(byte s){}
            public void ClearAllVisuals(){}
        }
        static long Admission(){
            var h=new EtgMultiplayerPlugin();var c=new EtgMultiplayerPlugin(1){mySlot=0,localOriginBinding=0};c.wireAdmission.Leave();
            var p=h.Join(1);p.participantId=c.participantId;
            byte[] oldHello=c.Hello(),offer=c.Hello(),oldSlot=h.BuildSlotAssignment(p),assignment=h.BuildSlotAssignment(p);
            c.SendTo(offer,c.manualPeer);h.SendTo(assignment,p.handle);
            Check(offer.Length==80&&(offer[7]&31)==31&&BitConverter.ToInt32(offer,60)==WireProtocol.CompatibilityRevision
                &&TeamEntryWire.Valid(assignment,255)&&assignment.Length==68
                &&BitConverter.ToInt32(assignment,48)==WireProtocol.CompatibilityRevision,"current handshake shape");
            // A current layout carrying the actual prior revision must not admit a seat.
            var priorHost=new EtgMultiplayerPlugin();var priorPeer=priorHost.Join(1);
            priorPeer.participantId=c.participantId;
            byte[] prior=(byte[])offer.Clone();
            Array.Copy(BitConverter.GetBytes((int)Wire403.CompatibilityRevision),0,prior,60,4);
            priorHost.HandleSessionHello(prior,priorPeer.handle);
            Check(BitConverter.ToInt32(prior,60)==403&&priorHost.admitted==0
                &&priorHost.protocolMismatchRejects==1,"C403 Hello rejected before admission");
            byte[] previousRevision = BitConverter.GetBytes(WireProtocol.CompatibilityRevision - 1);
            Array.Copy(previousRevision, 0, prior, 60, 4);
            priorHost.HandleSessionHello(prior, priorPeer.handle);
            Check(priorHost.admitted == 0 && priorHost.protocolMismatchRejects == 2, "previous Hello admitted");
            byte[] previousAssignment = (byte[])assignment.Clone();
            Array.Copy(previousRevision, 0, previousAssignment, 48, 4);
            Check(!TeamEntryWire.Valid(previousAssignment, WireProtocol.Revision), "previous SlotAssign passed wire validation");
            Check(BitConverter.ToUInt64(offer,64)==BitConverter.ToUInt64(oldHello,64)
                &&BitConverter.ToUInt64(offer,72)!=BitConverter.ToUInt64(oldHello,72),"online layout only");
            h.HandleSessionHello(oldHello,p.handle);
            Check(h.admitted==0&&h.protocolMismatchRejects==1&&h.activeTransport.packets[1][6]==RejectReasonProtocol,"old -> new pre-seat rejection");
            // Pre-capability host executes the unchanged Identity gate with no layout decoding.
            h.HandleParticipantHello(offer,p.handle);
            Check(h.admitted==0&&h.contentManifestRejections==1,"new -> old pre-seat rejection");
            h.HandleParticipantHello(oldHello,p.handle);h.HandleSessionHello(offer,p.handle);
            Check(h.admitted==2,"old/old and new/new accepted");
            byte[] changed=(byte[])offer.Clone();changed[7]&=0xf7;h.HandleSessionHello(changed,p.handle);
            changed=(byte[])offer.Clone();changed[64]^=1;h.HandleSessionHello(changed,p.handle);
            Check(h.admitted==2&&h.protocolMismatchRejects==2&&h.contentManifestRejections==2,"blank ACK bit and catalog still enforced");
            Check(!c.TryAdmitSlotAssignment(oldSlot)&&c.assignedAdmissionAttempt==Guid.Empty,"legacy response cannot pin");
            Check(!CompatCatalogHello.Matches(assignment,52,c.pickupWireMap.CatalogStamp,c.pickupWireMap.LayoutStamp),"old client rejects response");
            Check(c.TryAdmitSlotAssignment(assignment),"matching response");
            c.wireAdmission.AcceptClient(h.wireSessionId);c.mySlot=1;c.localOriginBinding=p.originBinding;
            const string key="r23a:smoke";
            Check(CompatApi.RegisterPersistentVisualAsset(key,new object()),"register test asset");
            var adapter=new Visuals();var controller=new CompatPersistentVisualController(null,adapter);
            var records=new List<CompatPersistentVisualRecord>{new CompatPersistentVisualRecord{Slot=2,InstanceId=7,AssetKey=key,ScaleX=1,ScaleY=1,ScaleZ=1}};
            uint[] cuts={1,0,99,0},origins={4000,0,4002,0};
            byte[][] pages=new byte[CompatPersistentVisualWire.MaxPages][];
            Check(CompatPersistentVisualWire.EncodePages(records,0,cuts,1,255,pages,origins)==1&&pages[0][7]==6,"bound page kind");
            CompatPersistentVisualRecord row;
            Check(controller.ApplyFromHost(pages[0],1,255)&&controller.TryGetActive(2,7,out row),"bound remote recovery");
            var other=new CompatPersistentVisualController(null,new Visuals());
            CompatPersistentVisualWire.EncodePages(records,0,cuts,2,255,pages);
            other.ApplyFromHost(pages[0],1,255);
            Check(!other.TryGetActive(2,7,out row)&&!other.HasSource(2),"no unbound peer attribution");
            origins[2]++;CompatPersistentVisualWire.EncodePages(records,0,cuts,3,255,pages,origins);
            Check(!controller.ApplyFromHost(pages[0],1,255),"reject changed origin");
            origins[2]--;uint seq=4;int before=h.admitted;
            long bytes=Warm("Hello/assignment gates+bound page encode/validate",delegate{
                c.StampSessionOffer(offer);h.StampSessionOffer(assignment);
                h.HandleSessionHello(offer,p.handle);
                Check(c.TryAdmitSlotAssignment(assignment),"same wire");
                Check(CompatPersistentVisualWire.EncodePages(records,0,cuts,seq++,255,pages,origins)==1
                    &&CompatPersistentVisualWire.Valid(pages[0],255),"bound warm");
            });
            Check(h.admitted-before==N+512,"gates reached");
            return bytes;
        }
        static long Rewards(){
            Time.unscaledTime=0;
            var h=new EtgMultiplayerPlugin();Peer p=h.Join(1);
            var c=new EtgMultiplayerPlugin(1);c.Adopt(h,false);
            var stats=GameStatsManager.Instance;
            int flag=(int)CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL;
            h.PublishBossFlagProgress(flag,2);
            byte[] original=Inner(h.activeTransport.packets[1]);
            Check(original.Length==20&&original[6]==0&&BossFlagProgressPacketValid(original),"normal publication unchanged");
            h.Restart();Check(h.gunslingerRelayPending,"waiting for ACK");
            Time.unscaledTime=3.1f;h.TickGunslingerRelay();h.hostFloorCounter=1;h.TickBossFlagProgress();
            byte[] delivery=h.activeTransport.packets[1],retry=Inner(delivery);
            Check(h.sessionEpoch==52&&retry.Length==25&&retry[6]==1&&BitConverter.ToUInt32(retry,20)==51
                &&retry[24]==(byte)PlayableCharacters.Robot&&BossFlagProgressPacketValid(retry),"original epoch and beneficiary on timeout");
            c.networkRestartLockedPlayer=new PlayerController{characterIdentity=PlayableCharacters.Robot};
            c.Adopt(h,true);c.networkRestartLockedPlayer=null;
            GameManager.Instance.PrimaryPlayer.characterIdentity=PlayableCharacters.Soldier;
            c.currentFloorDescriptor=new Floor{epoch=c.sessionEpoch,restart=false};c.myFloor=2;
            byte[] wrong=(byte[])retry.Clone();wrong[24]=(byte)PlayableCharacters.Guide;
            c.DispatchBossFlagProgress(wrong);
            wrong=(byte[])retry.Clone();wrong[20]++;c.DispatchBossFlagProgress(wrong);
            wrong=(byte[])retry.Clone();wrong[12]++;c.DispatchBossFlagProgress(wrong);
            Check(stats.current==0&&stats.previous==0&&c.activeTransport.calls[4]==0,"no write or ACK for other role, epoch, binding");
            Check(!BossFlagProgressPacketValidSlice(new PacketSlice(retry,0,20)),"unqualified personal carry rejected");
            c.Receive(delivery,c.manualPeer);
            Check(stats.current==0&&stats.previous==1&&stats.credited==PlayableCharacters.Robot&&c.activeTransport.calls[4]==1,
                "first delivery on floor two only credits original Robot");
            byte[] ack=Inner(c.activeTransport.packets[4]);
            Check(ack.Length==12&&BossFlagProgressPacketValid(ack)&&ack[6]==1,"scoped ack");
            ack[6]=0;h.currentEnvelopeBinding=p.originBinding;h.HandleBossFlagProgressAck(ack,p);
            Check(h.pendingBossFlagProgress.Count==1,"ordinary ACK cannot settle relay");
            h.hostFloorCounter=2;
            int sends=h.activeTransport.calls[1],acks=c.activeTransport.calls[4];
            // Pre-decoded body: include actual scheduled retries and duplicate-receipt ACK sends.
            long bytes=Warm("personal retry+duplicate settlement",delegate{
                Time.unscaledTime+=.5f;h.TickBossFlagProgress();
                c.DispatchBossFlagProgress(retry);
            });
            Check(h.activeTransport.calls[1]-sends==N+512&&c.activeTransport.calls[4]-acks==N+512
                &&stats.previous==1&&stats.current==0,"lost ACK re-acked, no double credit");
            h.Receive(c.activeTransport.packets[4],p.handle);
            Check(h.pendingBossFlagProgress.Count==0,"late ACK released");
            h.PublishBossFlagProgress(flag,2);c.Receive(h.activeTransport.packets[1],c.manualPeer);
            Check(stats.current==1&&stats.previous==1,"new run event credits current");
            h.Receive(c.activeTransport.packets[4],p.handle);
            c.networkRestartLockedPlayer=new PlayerController{characterIdentity=PlayableCharacters.Robot};
            h.Restart();c.Adopt(h,true);acks=c.activeTransport.calls[4];c.DispatchBossFlagProgress(retry);
            Check(c.activeTransport.calls[4]==acks&&stats.previous==1,"old scope cannot cross two restarts");
            var missing=new EtgMultiplayerPlugin();Peer lost=missing.Join(1);
            missing.remotePlayers[1].hasIdentity=false;missing.PublishBossFlagProgress(flag,2);
            missing.Restart();Time.unscaledTime+=4;missing.TickGunslingerRelay();missing.TickBossFlagProgress();
            Check(missing.activeTransport.calls[1]==1&&missing.pendingBossFlagProgress.Count==1,"unknown original identity not guessed");
            lost.originBinding++;missing.TickBossFlagProgress();
            Check(missing.pendingBossFlagProgress.Count==0,"replacement retires obligation");
            return bytes;
        }
        void Frame(bool spendShare){
            workGovernor.BeginFrame(0);workGovernor.Enter(FrameWorkGovernor.PhaseReceive,0);
            workGovernor.Exit(10);Check(workGovernor.RemainingMsAt(10)==0,"no frame headroom");
            if(spendShare)Check(workGovernor.TryReserveWorkFor(FrameWorkGovernor.WorkClassBaseline,3,.1,10),"reserve entire share");
            TickGoopBaselineOutbox();workGovernor.EndFrame(10,10);
        }
        static long Fairness(){
            var h=new EtgMultiplayerPlugin();Peer a=h.Join(1),b=h.Join(2);
            var stream=h.BaselineTransfers();
            var d=new List<byte[]>{GoopWire.BuildBaselineBegin(9,1,512,12,512*256,255)};
            var cell=new GoopCellRecord{strength=1,remainingLife=100};
            for(int n=0;n<512;n++)for(ushort part=0;part<10;part++){
                int cells=part==9?22:26;
                byte[] chunk=GoopWire.BuildChunk(9,part,10,n,0,1,1,cells,GoopWire.EncodeCellRun(cell,cells),255);
                Check(GoopWire.ValidateChunkShape(chunk,0,chunk.Length,255),"legal chunk");
                d.Add(chunk);
            }
            double now=System.Diagnostics.Stopwatch.GetTimestamp()/(double)System.Diagnostics.Stopwatch.Frequency;
            Check(stream.TryOpen(a.handle,1,9,1,d,now,36)&&stream.TryOpen(b.handle,2,9,1,d,now,36),"open shared snapshot");
            BaselineTransferTracker.Transfer ta,tb;
            stream.TryGet(1,out ta);stream.TryGet(2,out tb);
            h.activeTransport.block=true;h.goopBaselineNextStream=1;
            h.workGovernor.NoteStreamWaiting(FrameWorkGovernor.WorkClassBaseline,2,now*1000-200);
            h.Frame(true);
            Check(h.goopBaselineNextStream==1&&ta.cursor==0&&tb.cursor==0,"refusal does not consume a turn");
            h.Frame(false);
            Check(ta.wouldBlocks==1&&ta.cursor==0&&tb.cursor==0&&h.goopBaselineNextStream==2,"WouldBlock advances only cross-frame cursor");
            h.Frame(false);
            Check(tb.cursor==1&&ta.wouldBlocks==1&&h.goopBaselineNextStream==3,"B progresses with no spare time");
            int a0=ta.wouldBlocks,b0=tb.cursor;
            long bytes=Warm("saturated baseline A=WouldBlock B=BufferConsumed",delegate{h.Frame(false);});
            Check(ta.cursor==0&&ta.wouldBlocks-a0==(N+512)/2&&tb.cursor-b0==(N+512)/2,"bounded fair turns");
            Check(h.goopBaselinePartsSent==tb.cursor&&stream.AcceptedDatagrams==tb.cursor,"no blocked progress");
            h.hostFloorCounter++;h.Frame(false);Check(stream.ActiveCount==0&&stream.SnapshotBytes==0,"floor cleanup");
            return bytes;
        }
        public static string Run(){
            Check(Wire403.Revision==255&&Wire403.CompatibilityRevision==403,"ad05db88 revision");
            Check(WireProtocol.Revision==255,"revision");
            long bytes=Poses()+Admission()+Rewards()+Fairness();
            return "R23A PASS checks="+checks+" failures=0 warm="+N+" allocatedBytes="+bytes+
                " wire="+WireProtocol.Revision+" compat="+WireProtocol.CompatibilityRevision+" nativeUnityExecution=false";
        }
    }
}
'@
    'namespace EtgMultiplayer { class CompatPickupWireMap { public ulong CatalogStamp=0x1248UL,LayoutStamp=0x76261UL; }
        static class Foyer {public static bool DoMainMenu=true;}
        internal class ParticipantIdentityFlow {'
    foreach ($name in 'IdentityWireBits','MsgHello','HelloRequesterBoundBlankAck','ProtocolRevision','ReadParticipantId','BuildSlotAssignment','BuildIdentityPacket') {
        R23Node Identity ParticipantIdentityFlow $name
    }
    'static uint LocalContentFingerprint(EtgMultiplayerPlugin.ParticipantIdentityPort port){return port.FixtureFingerprint();}
        static uint LocalOriginBinding(EtgMultiplayerPlugin.ParticipantIdentityPort port){return port.localOriginBinding;}
        static uint BindPeerOrigin(EtgMultiplayerPlugin.ParticipantIdentityPort port,EtgMultiplayerPlugin.Peer peer){return port.FixtureBinding(peer);}
        static void NoteContentDeferral(EtgMultiplayerPlugin.ParticipantIdentityPort port,string side){port.FixtureDeferral(side);}
        static void EnsureWireSession(EtgMultiplayerPlugin.ParticipantIdentityPort port){if(port.wireSessionId==Guid.Empty)throw new InvalidOperationException("unseeded fixture wire");}'
    # Preserve the pre-seat cut of this fixture, but take its entire guard from the live owner.
    $helloGate = R23Node Identity ParticipantIdentityFlow HandleParticipantHello -Syntax
    $boundary = @($helloGate.Body.Statements | Where-Object { $_.ToString().StartsWith('if (port.lobbyRemovedIdentities.Contains(identity)',[StringComparison]::Ordinal) })
    if ($boundary.Count -ne 1) { throw 'Missing/ambiguous production pre-seat boundary' }
    'internal static void HandleParticipantHello(EtgMultiplayerPlugin.ParticipantIdentityPort port, byte[] packet, PeerHandle endpoint){'
    $helloGate.Body.Statements | Where-Object SpanStart -lt $boundary[0].SpanStart | ForEach-Object ToString
    'port.ObservePreSeatAdmission();}'
    'internal static byte[] FixtureHello(EtgMultiplayerPlugin.ParticipantIdentityPort port){uint content=LocalContentFingerprint(port);'
    Part Identity 'byte[] packet = new byte[ContentManifest.HelloSize +' 'port.SendTo(packet, port.manualPeer);'
    'return packet;} } }'
    # This fixture has always passed transport rejection/completion through its sink.
    # Project the real send flow and host port without adding unrelated native endpoints.
    'namespace EtgMultiplayer { internal static class SendCoalesceFlow { internal interface IPort {'
    R23Node ModSendCoalesce IPort Send
    R23Node ModSendCoalesce IPort StampOfferIfNeeded
    '}'
    R23Node ModSendCoalesce SendCoalesceFlow TrySendTo
    'static SendResult? RejectSendTo(IPort port,byte[] data,PeerHandle peer,out TransportSendPolicy policy) { return ((EtgMultiplayerPlugin)port).RejectSendTo(data,peer,out policy); }'
    'static SendResult CompleteSendTo(IPort port,byte[] data,PeerHandle peer,TransportSendPolicy policy,SendResult result) { return ((EtgMultiplayerPlugin)port).CompleteSendTo(data,peer,policy,result); }'
    '} }'
)
try { Invoke-H2Fixture R23A ($code -join [Environment]::NewLine) $units -Library } catch {
    if ($_.Exception.Message -match 'R23A\.cs\((\d+),(\d+)\)') {
        $lines = ($code -join [Environment]::NewLine) -split '\r?\n'
        $lineNo = [int]$Matches[1]; "Compile line ${lineNo}: $($lines[$lineNo-1])"
    }
    throw
}
