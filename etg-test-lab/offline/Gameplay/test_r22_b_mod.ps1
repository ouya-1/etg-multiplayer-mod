#requires -Version 7.0
# Offline: real live-reset/relay bodies, including the paused Update branch.
# Native Unity, persistence and transport are stubs. Drill creation models a valid
# source/chest; this is not the separate missing-chest recovery test.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

. (Join-Path $PSScriptRoot '../Session/test_reconnect_wait.ps1') -B09Projection
. (Join-Path $PSScriptRoot 'helpers/GameplayOfflineCompilation.ps1')
$byLeaf = Get-H2UnitIndex (Join-Path $root 'src')
function Source($file, $name = 'EtgMultiplayerPlugin', $old = $false) {
    $path = "src/EtgMultiplayer$file.cs"
    if ($old) {
        $raw = (git --no-pager --no-optional-locks --no-replace-objects --no-lazy-fetch -C $root show --no-textconv --no-ext-diff "023f45f6:$path") -join [Environment]::NewLine
        if ($LASTEXITCODE) { throw "Missing mixed-version baseline: $path" }
    } else { $raw = [IO.File]::ReadAllText($byLeaf.get_Item("EtgMultiplayer$file.cs")) }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($raw)
    $type = @($tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($type.Count -ne 1) { throw "Missing $name in $path" }
    $type[0]
}
function Pick($type, [string[]]$names) {
    foreach ($name in $names) {
        $m = @($type.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if ($m.Count -ne 1) { throw "Missing or ambiguous $name" }
        $m[0].ToString()
    }
}
function Section([string]$body, $start, $end) {
    $a = $body.IndexOf($start, [StringComparison]::Ordinal)
    $b = $body.IndexOf($end, [StringComparison]::Ordinal)
    if ($a -lt 0 -or $b -le $a) { throw "Missing ordered slice $start -> $end" }
    $body.Substring($a, $b-$a)
}
function Progress([bool]$old) {
    foreach ($file in 'GunslingerRelay','BossFlagProgress') {
        foreach ($m in (Source $file EtgMultiplayerPlugin $old).Members) {
            if ($m.Identifier.ValueText -match 'Transpiler$|^InstallGunslingerRelayHooks$') { continue }
            if ($old) { $m.ToString().Replace('EtgMultiplayerPlugin','Legacy') } else { $m.ToString() }
        }
    }
}
$legacy = @(Progress $true)
$current = @(Progress $false)
$flags = [regex]::Matches(($current -join ' '), '\bGungeonFlags\.(\w+)') |
    ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
$mod = Source Mod
$update = Pick $mod Update
$receive = Pick $mod TickFrameReceive
$paused = (Section $receive 'PumpReceive();' 'ProfileMark("net");') + (Section $update 'TickGunSoulReset();' 'FramePlan.RunGameplay(this, dt);')
$rooms = Source Rooms
$roomTick = Section (Pick $rooms TickNetworkRooms) 'private void TickNetworkRooms(' 'if (!sessionStarted'
if ($update -cnotmatch '(?s)TickFrameReceive\(\);.*TickGunSoulReset\(\);.*FramePlan\.RunGameplay\(this, dt\);' -or
    !(Pick $mod FramePlan).Contains('plugin.TickFrameStateAndRooms(dt);') -or
    !(Pick $mod TickFrameStateAndRooms).Contains('TickNetworkRooms(dt);') -or
    !(Source IngressAdapter).ToString().Contains('if (owner.IsClient) owner.DispatchBossFlagProgress(data);')) { throw 'Update/dispatch route changed' }
$drill = Source DrillRooms
$drillTick = Pick $drill TickDrillRooms
# Keep host send budget/retry/recovery filters. Extract the host branch
# independently of whether native client replay is inline or in its own method.
$hostBranch = @($drill.Members | Where-Object { $_.Identifier.ValueText -ceq 'TickDrillRooms' } |
    ForEach-Object { $_.Body.Statements } | Where-Object { $_.Condition -and $_.Condition.ToString() -ceq '!IsClient' })
if ($hostBranch.Count -ne 1) { throw 'Drill sender missing' }
$drillBefore = $drillTick.Substring(0, $drillTick.IndexOf($hostBranch[0].ToString(), [StringComparison]::Ordinal) + $hostBranch[0].ToString().Length)
$reset = Source GunSoulReset
function Nested($type,$name) {
    $nodes = @($type.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($nodes.Count -ne 1) { throw "Expected one ${name} in $($type.Identifier.ValueText)" }
    $nodes[0]
}
$owner = Source GunSoulResetOwnershipCore GunSoulResetOwnershipService
$bonfire = Nested $reset GunSoulBonfireRecoveryCore
$recovery = Source GunSoulWorld
$recoveryFlow = Source GunSoulWorldRecovery GunSoulWorldRecoveryFlow
$identityHost = Source SessionAuthorityAccess
$admission = Source IdentityAnnouncements IdentityAnnouncementAdmission
$service = @(
    (Source GunSoulResetOwnershipCore GunSoulResetReadView).ToString()
    (Source GunSoulResetOwnershipCore GunSoulResetFrameView).ToString()
    'internal sealed class GunSoulResetOwnershipService {'
    Pick $owner @('gunSoulSequence','gunSoulSendAt','gunSoulReset','gunSoulRoutine','Sequence','CompletedSequence','View','GunSoulResetPlan',
        'TryBeginGunSoulReset','RunGunSoulWorld','TickGunSoulReset','HandleGunSoulReset','HandleGunSoulAck','CaptureGunSoulTopology',
        'RunningPlan','GunSoulRoomShouldReset')
    $owner.Members | Where-Object { $_.Identifier.ValueText -ceq 'HandleGunSoulResetFrame' } | ForEach-Object ToString
    # The same native preparation/finish and journal seams as before. Observers only read the actual, now-private plan.
@'
    void PrepareGunSoulPlayer(GunSoulResetHost host) { gunSoulReset.localReady=true; gunSoulReset.receipts[host.LocalSlot]=1; }
    void RememberGunSoulWorldPlan(GunSoulResetHost host,GunSoulResetPlan plan) {}
    bool FinishGunSoulReset(GunSoulResetHost host) { return true; }
    void BeginGunSoulWorldRecovery(GunSoulResetHost host) { throw new Exception("unexpected recovery"); }
    void HandleGunSoulWorldRequest(GunSoulResetHost host,byte[] packet,int slot) { throw new Exception("unexpected recovery"); }
    internal int ObservedStepCount {get{return gunSoulReset.steps.Count;}}
    internal int ObservedStepX {get{return gunSoulReset.steps[gunSoulReset.stepCursor].x;}}
    internal byte ObservedMembers {get{return gunSoulReset.frame.members;}}
    internal bool ObservedAnnounced {get{return gunSoulReset.announced;}}
    internal byte ObservedReceipt(int slot){return gunSoulReset.receipts[slot];}
    internal int ObservedParts {get{return gunSoulReset.receivedParts;}}
    internal bool ObservedLocalDone {get{return gunSoulReset.localDone;}}
    internal byte[] EncodeObservedFrame(byte revision) {return GunSoulResetWire.Encode(gunSoulReset.frame,revision);}
}
'@
)
$members = @(
    Pick $mod @('MaxPeers','PluginVersion')
    Pick $reset @('GunSoulResetBytes','GunSoulRoomReward','localGunSoulWaiting','localGunSoulCursedMaximum','bonfireRecovery',
        'gunSoulResetOwnership','gunSoulReset','gunSoulCompletedSequence','gunSoulSequence','gunSoulVisitedRooms',
        'TryBeginGunSoulReset','TickGunSoulReset','HandleGunSoulReset','SendGunSoulAck','HandleGunSoulAck')
    'private static class GunSoulResetOwnershipCore {'
    Pick (Nested $reset GunSoulResetOwnershipCore) @('Current','GunSoulRoomShouldReset')
    '} internal struct GunSoulResetHost {'
    Pick (Nested $reset GunSoulResetHost) @('owner','GunSoulResetHost','ResetView','World','IsClient','Slot','LocalSlot','BonfirePending',
        'CursedMaximum','ClientRecoveryRequired','HostResumeRequired','Recovering','OnlineResultApplied','TopologyCount','TopologyAt',
        'TryGetMember','IsDown','WaitingForReset','ParticipantForSlot','Deaths','ResetMapTeleportPending','CommitSelectedRevival',
        'TickRecoveryAndBonfire','AcceptRecoveryReceipt','MarkPlanApplied','CaptureRetirements','ReceiveWorldFrame','LivePlayerReady',
        'AcknowledgeBonfire','Ack','Broadcast','BroadcastCoopLife','Visited','RoomReward','SetReward','RetireRoomEnemies')
    '} internal struct GunSoulWorldRecoveryPort {'
    Pick (Nested $recovery GunSoulWorldRecoveryPort) @('owner','GunSoulWorldRecoveryPort','State','Revision','AppliedTopology',
        'HistoryApplied','WorldReady','StartRoutine')
    '}'
    'private sealed class GunSoulBonfireRecoveryCore {'
    Pick $bonfire @('localGunSoulCursedMaximum','localBonfireSequence','pendingGunSoulBonfire','gunSoulBonfireSendAt','CursedMaximum','HasPending','ResendIfDue','Acknowledge')
    '} private sealed class LocalRecoveryVitalsCore {'
    Pick (Nested (Source Vitals) LocalRecoveryVitalsCore) @('localGunSoulWaiting','GunSoulWaiting','TryBeginGunSoulWait')
    '}'
    Pick (Source Vitals) localRecoveryVitals
    'private sealed class GunSoulWorldRecoveryState {'
    Pick (Nested $recovery GunSoulWorldRecoveryState) @('progress','gunSoulWorldPendingLive','HistoryApplied','Recovering','Ready','ResumePendingLive')
    '}'
    Pick $recovery @('gunSoulWorldState','gunSoulWorldProgress','gunSoulOnlineReceipt','GunSoulOnlineWorldReceiptCore',
        'gunSoulWorldAppliedPlans','gunSoulWorldRecovering','gunSoulWorldRecoveryReady')
    'private sealed class ClientRecoveryProgressCore {'
    Pick (Source ClientRecoveryProgressCore ClientRecoveryProgressCore) @('clientRecoveryTimer','RequestPersistence')
    '}'
    Pick (Source RecoveryState) clientRecoveryProgress
    Pick $recovery @('GunSoulActiveEnemies','GunSoulRoomShouldReset','GunSoulLivePlayerReady','CopyGunSoulFrame')
    Pick $identityHost @('identityAdmission','identityAnnouncements','retiredIdentityBindings','identityRosterCore','RemoteIdentityAdmitted')
    'internal struct IdentityAnnouncementAccess {'
    Pick (Nested $identityHost IdentityAnnouncementAccess) @('owner','IdentityAnnouncementAccess','State','Wire','Epoch',
        'Client','Hosting','LocalSlot','LocalBinding','Host','Peers','Players','Announcements','RosterEpoch')
    '}'
    Pick (Source Lifecycle) CoopSlotConnected
    Pick (Source Blanks) FindPeerBySlot
    Pick $drill @('drillRoomHistory','pendingDrillRoomEvents','drillRoomSentSequence','drillRoomAppliedSequence','drillRoomSequence',
        'HandleDrillRoomEvent','HandleDrillRoomAcknowledgement','DrillRoomRecoveryActive')
    $drillBefore
    # A valid client consumes one contiguous event, installs the room before ACK,
    # and uses the production packet encoder. Chest effects are outside R22B.
    'DrillRoomEvent value; if (!pendingDrillRoomEvents.TryGetValue(drillRoomAppliedSequence + 1, out value)) return;'
    'ApplyValidRoom(value); pendingDrillRoomEvents.Remove(value.Sequence); drillRoomAppliedSequence=value.Sequence; SendDrillRoomAck(); }'
    'void SendDrillRoomAck(){ SendWorldPacket(DrillRoomWire.BuildAcknowledgement(drillRoomAppliedSequence, ProtocolRevision), manualPeer); }'
    $roomTick
    'normalRooms++; }'
    'void Update(float dt) { double profileFrameStart=0; long tickMark=0;'
    $paused
    'TickNetworkRooms(dt); }'
)
$types = @(
    $service
    (Source IdentityAnnouncements IdentityAnnouncementCursor).ToString()
    'internal static class IdentityAnnouncementAdmission {'
    Pick $admission @('State','IdentityAnnouncementSequenceCore','ContextCurrent','Current','Admitted')
    '}'
    'internal static class GunSoulWorldRecoveryFlow {'
    Pick $recoveryFlow CopyGunSoulFrame
    '}'
    (Source GunSoulWorldReplayProgressCore GunSoulWorldReplayProgressCore).ToString()
    Get-B09Wire403
    (Source RosterAnnouncementLedgerCore RosterAnnouncementLedgerCore).ToString()
    (Source CoordinatedRestartFlagsCore CoordinatedRestartFlagsCore).ToString()
    (Source DrillRooms DrillRoomSentSequenceCore).ToString()
    'public static class WireProtocol {'
    Pick (Source Protocol WireProtocol) @('Magic','Revision','CompatibilityRevision','MaxPeers')
    '}'
    (Source IdentityRosterCore IdentityRosterCore).ToString()
    (Source Protocol WireSessionKey).ToString()
    (Source Transport PeerHandle).ToString()
    (Source Transport SendResult).ToString()
    (Source PacketSlice PacketSlice).ToString()
    (Source GunSoulResetWire GunSoulResetWire).ToString()
    foreach ($type in 'DrillRoomOperation','DrillParticipantState','DrillChestFlags','DrillRoomEvent','DrillRoomWire') {
        (Source DrillRoomWire $type).ToString()
    }
    'public enum GungeonFlags { ' + ($flags -join ',') + ' }'
)

$stubs = @'
using System;
using System.Net;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using Access = EtgMultiplayer.EtgMultiplayerPlugin.IdentityAnnouncementAccess;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;
using GunSoulResetHost = EtgMultiplayer.EtgMultiplayerPlugin.GunSoulResetHost;
namespace UnityEngine {
    public static class Time { public static float unscaledTime, realtimeSinceStartup; }
    public class Coroutine {}
    public class GameObject {}
}
namespace EtgMultiplayer {
'@
$stubs2 = @'
    public class AccessTools {
        public static FieldInfo Field(Type t,string s){return t.GetField(s);}
        public static MethodInfo Method(Type t,string s){return t.GetMethod(s);}
    }
    public enum CharacterSpecificGungeonFlags { CLEARED_BULLET_HELL,KILLED_PAST,KILLED_PAST_ALTERNATE_COSTUME }
    public enum PlayableCharacters { Pilot,Convict,Soldier,Guide,Robot,Bullet,Eevee,CoopCultist }
    public enum Achievement { BEAT_A_JAMMED_BOSS,KILL_BOSS_WITH_GLITTER }
    public enum TrackedStats { META_CURRENCY,TIMES_KILLED_PAST }
    public class PlatformInterface { public void AchievementUnlock(Achievement a,int index=0){} }
    public class PlayerController {
        public bool IsTemporaryEeveeForUnlock,IsUsingAlternateCostume,CharacterUsesRandomGuns;
        public PlayableCharacters characterIdentity;
        public RoomHandler CurrentRoom;
    }
    public class GameStats { public void SetFlag(CharacterSpecificGungeonFlags f,bool v){} }
    public class GameStatsManager {
        public static GameStatsManager Instance=new GameStatsManager();
        public static bool HasInstance=true, saveOk=true;
        public bool IsInSession=true;
        public int stats, personal, targetedWrites, flags, saved;
        public PlayableCharacters credited;
        public Dictionary<PlayableCharacters,GameStats> m_characterStats=new Dictionary<PlayableCharacters,GameStats>();
        public static bool Save(){if(saveOk) Instance.saved++;return saveOk;}
        public void SetFlag(GungeonFlags flag,bool v){flags++;}
        public void SetCharacterSpecificFlag(CharacterSpecificGungeonFlags f,bool v){personal++;}
        public void SetCharacterSpecificFlag(PlayableCharacters c,CharacterSpecificGungeonFlags f,bool v){credited=c;targetedWrites++;}
        public void RegisterStatChange(TrackedStats s,float v){stats++;}
    }
    public struct QuickRestartOptions { public byte ChallengeMode; }
    public class GameManager {
        public static GameManager Instance=new GameManager();
        public static bool HasInstance=true;
        public enum GameMode { NORMAL,SUPERBOSSRUSH }
        public GameMode CurrentGameMode;
        public bool IsLoadingLevel,PreventPausing,paused;
        public PlayerController PrimaryPlayer=new PlayerController();
        public Dungeon Dungeon=new Dungeon();
        public PlatformInterface platformInterface=new PlatformInterface();
        public int TargetQuickRestartLevel;
        public void QuickRestart(QuickRestartOptions o){}
        public void PauseRaw(bool p){paused=p;}
        public void ForceUnpause(){paused=false;}
    }
    public struct IntVector2 {
        public int x,y;
        public IntVector2(int a,int b){x=a;y=b;}
        public static bool operator ==(IntVector2 a,IntVector2 b){return a.x==b.x && a.y==b.y;}
        public static bool operator !=(IntVector2 a,IntVector2 b){return !(a==b);}
        public override bool Equals(object o){return o is IntVector2 && this==(IntVector2)o;}
        public override int GetHashCode(){return x*31+y;}
    }
    public class PrototypeDungeonRoom { public enum RoomCategory { NORMAL,BOSS } }
    public class PrototypePlacedObjectData {
        public PrototypePlacedObjectData placeableContents;
        public List<object> variantTiers;
        public object nonenemyBehaviour;
    }
    public class RuntimePrototypeRoomData {
        public List<RuntimePrototypeRoomData> additionalObjectLayers;
        public List<PrototypePlacedObjectData> placedObjects;
    }
    public class Area {
        public IntVector2 basePosition;
        public RuntimePrototypeRoomData runtimePrototypeData;
        public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;
    }
    public class AIActor {}
    public class RoomHandler {
        public enum VisibilityStatus { VISIBLE,OBSCURED }
        public VisibilityStatus visibility;
        public Area area=new Area();
        public bool m_hasGivenReward;
        public List<AIActor> activeEnemies;
    }
    public class DungeonData {
        public readonly List<RoomHandler> rooms=new List<RoomHandler>();
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 position) {
            foreach(RoomHandler r in rooms) if(r.area.basePosition==position) return r;
            return null;
        }
        public RoomHandler this[IntVector2 pos] {get{return GetAbsoluteRoomFromPosition(pos);}}
        public void Add(int x){RoomHandler r=new RoomHandler();r.area.basePosition=new IntVector2(x,0);rooms.Add(r);}
    }
    public class Dungeon {
        public DungeonData data=new DungeonData();
        public Action visit;
        public IEnumerator HandleDarkSoulsReset_CR(PlayerController p,bool b,int max){visit();yield break;}
    }
    public class Link {
        protected const byte ProtocolRevision=WireProtocol.Revision;
        protected const uint Magic=WireProtocol.Magic;
        protected const int PeerTimeout=20;
        public bool hosting=true,sessionStarted=true,IsClient,coordinatedRestart,nextFloorRestartsRun;
        public uint sessionEpoch=51,localOriginBinding=7,currentEnvelopeBinding=7;
        public Guid wireSessionId=Guid.NewGuid();
        public int hostFloorCounter=1, sends;
        public byte[] sent;
        public PeerHandle manualPeer;
        public class Floor { public uint epoch; public bool restart; }
        public Floor currentFloorDescriptor;
        public PlayerController networkRestartLockedPlayer;
        public class Peer {
            public PeerHandle handle;
            public int assignedSlot,loadedFloor=1,drillRoomAcknowledgedCursor,drillRoomReplayCursor;
            public uint originBinding,drillRoomReplayCut;
            public float lastRx,drillRoomRetryAt;
            public Guid participantId,drillRoomRecoveryAttempt,admissionAttempt=Guid.NewGuid();
            public bool recoveryRequired,drillRoomReplayStarted=true;
            public byte charIdentity;
            public bool hasIdentity,contentVerified,transportRecoveryPending;
        }
        public readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
        public Peer Join(int slot){
            Peer p=new Peer{assignedSlot=slot,originBinding=(uint)(6+slot),handle=new PeerHandle{id=slot},participantId=Guid.NewGuid()};
            peers.Add(p.handle,p); return p;
        }
        public bool PeerSendable(PeerHandle h){return true;}
        public virtual void SendWorldPacket(byte[] p,PeerHandle h){sent=p;sends++;}
        public void LogBoth(string s){}
        public void ClearEnemies(){}
        public void ReleaseRecoveryProtection(){}
        public void ResetNpcContributions(){}
        public void StartSession(bool native){sessionEpoch++;hostFloorCounter=0;currentFloorDescriptor=null;}
    }
    public partial class Legacy:Link {
        static Legacy Instance;
        public void Publish(int payload,byte kind){PublishBossFlagProgress(payload,kind);}
        public void Ack(byte[] packet,Peer p){HandleBossFlagProgressAck(packet,p);}
        public static bool Valid(byte[] packet){return BossFlagProgressPacketValid(packet);}
        public void Relay(){Instance=this; QueueGunslingerRelay(GameManager.Instance,new QuickRestartOptions());TickGunslingerRelay();}
'@
$fixture = @'
    }
    public partial class EtgMultiplayerPlugin:Link {
        static EtgMultiplayerPlugin Instance;
        static int checks;
        static void Check(bool ok,string what){checks++;if(!ok)throw new Exception("R22B FAIL: "+what);}
        readonly GameManager gm=new GameManager();
        readonly Queue<byte[]> inbox=new Queue<byte[]>();
        public readonly List<byte[]> output=new List<byte[]>();
        bool network,blocked,lateRoom;
        int polls,normalRooms,maintenance,drillTicks,worldRuns,commits,replays;
        byte mySlot;
        readonly Guid playerId=Guid.NewGuid();
        class PlayerVitals {public byte flags;}
        class Life {public int deaths;}
        class EnemyState {public AIActor actor;}
        class GunSoulWorldTransfer {public GunSoulResetWire.Frame frame;}
        readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        readonly RosterAnnouncementLedgerCore rosterAnnouncements=new RosterAnnouncementLedgerCore(); uint lastRosterEpoch;
        readonly CoordinatedRestartFlagsCore restartFlags=new CoordinatedRestartFlagsCore();
        RunDifficultyRules lockedRunDifficultyRules=RunDifficultyRules.CreateNormal();
        void Admit(Peer source,PlayableCharacters character){
            int slot=source.assignedSlot;
            source.contentVerified=true;
            Peer player=remotePlayers[slot]=new Peer{handle=source.handle,assignedSlot=slot,hasIdentity=true,
                charIdentity=(byte)character,originBinding=source.originBinding,participantId=source.participantId};
            identityAnnouncements[slot]=new IdentityAnnouncementCursor{wire=wireSessionId,epoch=sessionEpoch,
                slot=slot,participant=source.participantId,binding=source.originBinding,character=player.charIdentity,
                source=source,player=player};
            Check(RemoteIdentityAdmitted(slot,source.originBinding,player),"original character admitted");
        }
        readonly Dictionary<int,PlayerVitals> playerVitals=new Dictionary<int,PlayerVitals>();
        readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
        readonly HashSet<int> silentRetiredEnemyIds=new HashSet<int>();
        bool clientRecoveryRequired,clientHostResumeRequired,CheckpointLocalBlocked;
        object clientCheckpointBarrier;
        void CompleteGunSoulWorldRecovery(){}
        void MarkClientRecoveryDirty(){}
        void ResetMapTeleportPending(){}
        void BeginGunSoulWorldRecovery(){throw new Exception("unexpected recovery");}
        void TickGunSoulOnlineRecovery(){}
        void CaptureGunSoulWorldRetirements(){}
        void ReceiveGunSoulWorldFrame(GunSoulResetWire.Frame f){throw new Exception("unexpected history");}
        bool NativeFloorReady(Floor f){return true;}
        bool IsCoopDown(int s){return true;}
        Guid ParticipantForSlot(int s){return playerId;}
        Life GetCoopLife(int s){return new Life();}
        void CommitCoopRevival(int slot,int deaths,int n,int floor){commits++;}
        void BroadcastCoopLife(){}
        void StartCoroutine(IEnumerator e){while(e.MoveNext()){}}
        object WaitCoopPastRewardsThenExitCR(bool foyer){throw new NotSupportedException();}
        Coroutine StartCoroutine(object e){throw new NotSupportedException();}
        void StopCoroutine(Coroutine e){throw new NotSupportedException();}
        void TickTeleporterJournalPosition(){drillTicks++;}
        void TickNativeSessionExit(){}
        void TickNativeSessionExitTeardown(){}
        void TickPeerMaintenance(float dt){maintenance++;}
        void TickSend(float dt){}
        void AllocFrameEnd(){}
        void ProfileMark(string p){}
        void ProfileFrame(double d){}
        void ProcessTransportRecovery(){}
        bool tickSectionAllocEnabled;
        const int TickAllocSlotPumpReceive=1,TickAllocSlotRecoveryAfterReceive=2;
        long TickSectionBegin(){return 0;}
        void TickSectionEnd(int slot,long mark){}
        class Control {
            public void Exit(double t){}
            public void EndFrame(double t,double dt){}
            public void Tick(EtgMultiplayerPlugin p){}
            public void TickNetworkEmulation(){}
        }
        Control workGovernor=new Control(),reconnectWait=new Control(),udpTransport;
        public override void SendWorldPacket(byte[] packet,PeerHandle to){
            base.SendWorldPacket(packet,to); if(network) output.Add(packet);
        }
        void BroadcastWorldPacket(byte[] packet){output.Add(packet);}
        SendResult TrySendWorldPacketToPeer(byte[] packet,PeerHandle to){
            if(blocked)return SendResult.WouldBlock;
            if(to.id==1)output.Add(packet);
            return SendResult.Sent;
        }
        void PumpReceive(){
            polls++;
            while(inbox.Count!=0){
                byte[] p=inbox.Dequeue();
                if(p[4]==DrillRoomWire.Message){
                    Check(DrillRoomWire.Valid(p,ProtocolRevision),"F8 shape");
                    if(IsClient) HandleDrillRoomEvent(p); else HandleDrillRoomAcknowledgement(p,FindPeerBySlot(1));
                } else if(p[4]==GunSoulResetWire.Message) HandleGunSoulReset(p);
                else if(p[4]==GunSoulResetWire.AckMessage) HandleGunSoulAck(p,1);
                else throw new Exception("Unexpected message");
            }
        }
        void ApplyValidRoom(DrillRoomEvent e){
            if(e.Operation==DrillRoomOperation.Duplicate || e.Operation==DrillRoomOperation.Fallback
                || e.Operation==DrillRoomOperation.CreepyEye) gm.Dungeon.data.Add(e.TargetX);
        }
        void Add(DrillRoomOperation op,int target){
            DrillRoomEvent e=new DrillRoomEvent{Operation=op,Sequence=drillRoomSequence.NextForEvent(),TargetX=target,Width=24,Height=24};
            if(op!=DrillRoomOperation.CreepyEye)e.ChestId=123;
            if(op>=DrillRoomOperation.ParticipantEnter && op<=DrillRoomOperation.ParticipantRestore)e.Participant=playerId;
            drillRoomHistory.Add(e);
            ApplyValidRoom(e);
        }
        void VisitRooms(){
            worldRuns++;
            if(IsClient) {
                Check(gunSoulResetOwnership.ObservedStepCount==gm.Dungeon.data.rooms.Count,"complete ordered replay");
                foreach(RoomHandler room in gm.Dungeon.data.rooms){
                    Check(gunSoulResetOwnership.ObservedStepX==room.area.basePosition.x,"step origin");
                    GunSoulRoomShouldReset(room);replays++;
                }
                return;
            }
            if(lateRoom) Add(DrillRoomOperation.Duplicate,90);
            foreach(RoomHandler room in gm.Dungeon.data.rooms)GunSoulRoomShouldReset(room);
        }
        EtgMultiplayerPlugin(bool client=false){
            IsClient=client;hosting=!client;mySlot=client?(byte)1:(byte)0;
            gm.Dungeon.visit=VisitRooms;
            for(int i=0;i<31;i++)gm.Dungeon.data.Add(i);
        }
        void Active(){Instance=this;GameManager.Instance=gm;}
        void Begin(){
            Active();network=true;if(!localRecoveryVitals.TryBeginGunSoulWait())throw new Exception("already waiting");
            Check(TryBeginGunSoulReset() && gm.paused,"begin reset");
        }
        void Frame(float t){
            Active();Time.unscaledTime=t;network=true;output.Clear();Update(.02f);
        }
        void Pass(EtgMultiplayerPlugin target){foreach(byte[] p in output)target.inbox.Enqueue(p);}
        static void Live(){
            EtgMultiplayerPlugin h=new EtgMultiplayerPlugin(),c=new EtgMultiplayerPlugin(true);
            Peer a=h.Join(1),b=h.Join(2),r=h.Join(3);
            r.drillRoomRecoveryAttempt=r.admissionAttempt;
            h.Add(DrillRoomOperation.Duplicate,50); h.Add(DrillRoomOperation.ChestState,50);
            h.Add(DrillRoomOperation.Fallback,60); h.Add(DrillRoomOperation.Expand,60);
            h.Add(DrillRoomOperation.ParticipantCameraHold,60); h.Begin();
            Check(h.gunSoulResetOwnership.ObservedMembers==7,"exclude recovering slot");
            h.blocked=true;h.Frame(0);
            Check(h.gunSoulReset.frame.topologyCut==4 && h.output.Count==0 && a.drillRoomReplayCursor==0,"blocked does not advance");
            h.blocked=false;h.Frame(.01f);
            Check(h.output.Count==4 && h.normalRooms==0 && h.drillTicks==2 && h.worldRuns==0,"paused host sends prefix only before announcement");
            for(int i=1;i<4;i++)c.inbox.Enqueue(h.output[i]); // lose creation #1
            c.Frame(.02f);Check(c.drillRoomAppliedSequence==0 && c.output.Count==0,"gap held");
            h.Frame(.10f);h.Pass(c);c.Frame(.11f);
            h.Frame(.37f);h.Pass(c);c.Frame(.38f);
            Check(c.drillRoomAppliedSequence==1,"retry after unscaled timeout");
            c.Frame(.39f);c.Frame(.40f);c.Frame(.41f); // drop first three ACKs
            Check(c.drillRoomAppliedSequence==4,"contiguous cumulative ack");
            c.Pass(h);h.Frame(.42f);
            Check(a.drillRoomAcknowledgedCursor==4 && h.gunSoulReset.waitingForTopology && !h.gunSoulResetOwnership.ObservedAnnounced,"second member still pending");
            h.HandleDrillRoomAcknowledgement(DrillRoomWire.BuildAcknowledgement(4,ProtocolRevision),b);
            h.Frame(.43f);
            Check(h.output.Count==1 && h.output[0][5]==1 && BitConverter.ToUInt32(h.output[0],52)==4,"phase 1 ignores unrelated tail");
            byte[] oldPhase=h.output[0];h.Pass(c);c.Frame(.44f);
            Check(c.gm.paused && c.drillRoomAppliedSequence==4 && c.output.Count==1,"paused client holds camera tail");
            c.Pass(h);h.HandleGunSoulAck(c.output[0],2);
            h.Add(DrillRoomOperation.CreepyEye,80);
            h.Frame(.61f);
            Check(h.worldRuns==0 && h.gunSoulResetOwnership.ObservedReceipt(1)==1 && h.gunSoulReset.frame.topologyCut==6,"phase ACK cannot replace topology ACK");
            h.Pass(c);c.inbox.Enqueue(oldPhase);c.Frame(.62f);
            Check(c.gunSoulReset.frame.topologyCut==6 && c.drillRoomAppliedSequence==5 && c.output.Count==1
                && c.output[0][4]==DrillRoomWire.Message,"stale phase cannot lower cut, pump prefix while paused");
            c.Frame(.63f);c.Pass(h);
            Check(c.drillRoomAppliedSequence==6,"apply eye");
            h.Frame(.64f);Check(h.worldRuns==0 && b.drillRoomAcknowledgedCursor==4,"all active members required");
            b.lastRx=PeerTimeout;
            h.lateRoom=true;h.Frame(.65f);
            Check(h.worldRuns==1 && h.output.Count==2 && h.gunSoulReset.frame.phase==2
                && BitConverter.ToUInt32(h.output[0],52)==7,"native visits all rooms incl. late creation, two fragments");
            c.inbox.Enqueue(h.output[1]);c.Frame(.66f);
            Check(c.worldRuns==0 && c.gunSoulResetOwnership.ObservedParts==0 && c.gunSoulReset.frame.topologyCut==7,"early fragment records cut but not progress");
            c.inbox.Enqueue(h.output[0]);c.Frame(.67f);
            Check(c.drillRoomAppliedSequence==6 && c.gunSoulResetOwnership.ObservedParts==0,"even locally resolvable steps wait for topology");
            h.Frame(.68f);h.Pass(c);c.Frame(.69f);
            Check(c.drillRoomAppliedSequence==7 && h.drillTicks>0 && h.normalRooms==0,"paused phase 2 retry and install");
            c.Pass(h);h.Frame(.85f);
            Check(h.output.Count==2 && h.worldRuns==1,"phase 2 reissue, no native rerun");
            GunSoulResetWire.Frame foreign;
            Check(GunSoulResetWire.TryRead(h.output[0],ProtocolRevision,out foreign),"decode first fragment");
            foreign.participant=c.playerId;
            c.inbox.Enqueue(GunSoulResetWire.Encode(foreign,ProtocolRevision));
            c.inbox.Enqueue(h.output[1]);c.inbox.Enqueue(h.output[1]);c.Frame(.86f);
            Check(c.worldRuns==0 && c.gunSoulResetOwnership.ObservedParts==1,"foreign first part and duplicate last part are not completion");
            c.inbox.Enqueue(h.output[0]);c.Frame(.87f);
            Check(c.worldRuns==1 && c.replays==35 && c.gunSoulResetOwnership.ObservedLocalDone,"out of order replay once");
            c.Pass(h);h.Frame(.90f);h.Pass(c);c.Frame(.92f);c.Pass(h);h.Frame(.94f);
            Check(h.commits==1 && h.gunSoulReset==null && c.gunSoulReset==null && !h.gm.paused && !c.gm.paused,"phase 3 releases both");
            Check(h.gunSoulCompletedSequence==1 && c.gunSoulCompletedSequence==1 && h.polls==h.maintenance+h.normalRooms,"actual Update receives while paused");
            h=new EtgMultiplayerPlugin();h.Join(1);h.Begin();h.Frame(1);
            Check(h.gunSoulResetOwnership.ObservedAnnounced && h.drillTicks==0 && h.gunSoulReset.frame.topologyCut==0,"no topology, no extra tick");
            h.Add(DrillRoomOperation.Shrink,10);h.Add(DrillRoomOperation.ChestState,10);h.Frame(1.2f);
            Check(h.gunSoulReset.frame.topologyCut==1 && h.gunSoulReset.waitingForTopology,"shrink counts, trailing chest does not");
        }
'@
$tests = @'
        void Adopt(Link host,bool restart){
            Active();wireSessionId=host.wireSessionId;sessionEpoch=host.sessionEpoch;
            currentFloorDescriptor=new Floor{epoch=sessionEpoch,restart=restart};
        }
        void Relay(){
            Active();QueueGunslingerRelay(gm,new QuickRestartOptions());TickGunslingerRelay();
        }
        static void Mixed(){
            Time.unscaledTime=0;
            GameStatsManager stats=GameStatsManager.Instance=new GameStatsManager();
            Legacy h=new Legacy(); Peer p=h.Join(1);
            EtgMultiplayerPlugin c=new EtgMultiplayerPlugin(true);c.Adopt(h,false);
            int meta=(int)TrackedStats.META_CURRENCY;
            h.Publish(meta,3);
            byte[] first=h.sent;
            Check(first[6]==0 && BitConverter.ToUInt32(first,8)==1 && BossFlagProgressPacketValid(first),"legacy ID 1");
            c.DispatchBossFlagProgress(first);c.DispatchBossFlagProgress(first);
            Check(stats.stats==1 && c.sends==2 && Legacy.Valid(c.sent),"legacy duplicate ack");
            h.Ack(c.sent,p);h.Relay();c.Adopt(h,true);
            h.Publish(meta,3);
            Check(h.sessionEpoch==52 && BitConverter.ToString(h.sent)==BitConverter.ToString(first),"023f45f6 resets to identical payload");
            c.DispatchBossFlagProgress(h.sent);c.DispatchBossFlagProgress(h.sent);
            Check(stats.stats==2 && c.sends==4 && Legacy.Valid(c.sent),"identical ID and payload in new run applied once");
            h.Ack(c.sent,p);h.Relay();c.Adopt(h,true);
            h.Publish((int)GungeonFlags.BOSSKILLED_BULLET_KING,0);
            c.DispatchBossFlagProgress(h.sent);c.DispatchBossFlagProgress(h.sent);
            Check(stats.flags==1 && c.sends==6,"same ID, new flag not silently acknowledged");
            h.Ack(c.sent,p);h.Relay();c.Adopt(h,true);
            h.Publish((int)CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL,2);
            c.networkRestartLockedPlayer=new PlayerController{characterIdentity=PlayableCharacters.Robot};
            c.DispatchBossFlagProgress(h.sent);
            Check(stats.personal==1 && c.sends==7,"legacy current character not attributed to outgoing player");
            h.Ack(c.sent,p);h.Relay();c.Adopt(h,true);
            h.Publish(0,12);
            GameStatsManager.saveOk=false;c.DispatchBossFlagProgress(h.sent);
            Check(c.sends==7 && stats.saved==0,"legacy directed reward, no early ACK");
            GameStatsManager.saveOk=true;c.DispatchBossFlagProgress(h.sent);c.DispatchBossFlagProgress(h.sent);
            Check(c.sends==9 && stats.saved==1,"retry only after save");
        }
        static void Carry(){
            Time.unscaledTime=0;
            GameStatsManager stats=GameStatsManager.Instance=new GameStatsManager();
            EtgMultiplayerPlugin h=new EtgMultiplayerPlugin(),c=new EtgMultiplayerPlugin(true);
            Peer p=h.Join(1);c.Adopt(h,false);
            h.PublishBossFlagProgress((int)TrackedStats.META_CURRENCY,3);
            byte[] first=(byte[])h.sent.Clone();
            Check(first.Length==20 && first[6]==0 && Legacy.Valid(first),"new publication still readable by old peers");
            c.DispatchBossFlagProgress(first);
            byte[] stale=(byte[])c.sent.Clone();
            h.Relay();c.Adopt(h,true);
            Time.unscaledTime=.36f;h.TickBossFlagProgress();
            byte[] retry=h.sent;
            Check(retry.Length==20 && retry[6]==BossFlagRelayRetry && BossFlagProgressPacketValid(retry)
                && !Legacy.Valid(retry),"explicit carry only; old endpoint cannot double-charge");
            h.HandleBossFlagProgressAck(stale,p);
            Check(h.pendingBossFlagProgress.Count==1,"ordinary receipt cannot settle tagged carry");
            byte[] wrong=(byte[])retry.Clone();wrong[12]++;
            c.DispatchBossFlagProgress(wrong);Check(c.sends==1,"reject wrong binding before receipt");
            wrong[6]=2;Check(!BossFlagProgressPacketValid(wrong),"reject unknown scope");
            Check(!BossFlagProgressPacketValidSlice(new PacketSlice(retry,0,12)),"reject short tagged E9");
            h.PublishBossFlagProgress((int)TrackedStats.META_CURRENCY,3);
            Check(h.sent[6]==0 && BitConverter.ToUInt32(h.sent,8)==2,"fresh publication preserved");
            c.DispatchBossFlagProgress(h.sent);h.HandleBossFlagProgressAck(c.sent,p);
            c.DispatchBossFlagProgress(retry);c.DispatchBossFlagProgress(retry);
            Check(stats.stats==2 && c.sends==4 && c.sent.Length==12 && c.sent[6]==BossFlagRelayRetry
                && BossFlagProgressPacketValid(c.sent),"lost ACK: explicit carry reacked, never awarded twice");
            wrong=(byte[])c.sent.Clone();wrong[5]=0;h.HandleBossFlagProgressAck(wrong,p);
            Check(h.pendingBossFlagProgress.Count==1,"kind mismatch");
            h.HandleBossFlagProgressAck(c.sent,p);Check(h.pendingBossFlagProgress.Count==0,"carry echo accepted");
            h.PublishCoopPastCultistRewardToParticipant(p.participantId,true);
            h.Relay();c.Adopt(h,true);Time.unscaledTime=1;h.TickBossFlagProgress();
            GameStatsManager.saveOk=false;c.DispatchBossFlagProgress(h.sent);
            Check(c.sends==4 && stats.saved==0,"first delivery of carried reward still needs save");
            GameStatsManager.saveOk=true;c.DispatchBossFlagProgress(h.sent);c.DispatchBossFlagProgress(h.sent);
            h.HandleBossFlagProgressAck(c.sent,p);
            Check(stats.saved==1 && c.sends==6 && h.pendingCoopPastRewardEvents.Count==0,"carried directed reward once");
            c.sessionEpoch++;c.currentFloorDescriptor=null;c.DispatchBossFlagProgress(retry);
            Check(c.sends==6 && c.carriedBossFlagProgress.Count==0,"ordinary new session rejects old scope");
            c.wireSessionId=Guid.NewGuid();c.currentFloorDescriptor=new Floor{epoch=c.sessionEpoch,restart=true};
            c.DispatchBossFlagProgress(retry);Check(c.sends==6,"new wire rejects carry");
        }
        static void DelayedCharacter(){
            Time.unscaledTime=0;
            GameStatsManager stats=GameStatsManager.Instance=new GameStatsManager();
            EtgMultiplayerPlugin h=new EtgMultiplayerPlugin(),c=new EtgMultiplayerPlugin(true);
            Peer p=h.Join(1);c.Adopt(h,false);c.RefreshBossFlagProgressRun();
            h.Admit(p,PlayableCharacters.Robot);
            h.PublishBossFlagProgress((int)CharacterSpecificGungeonFlags.CLEARED_BULLET_HELL,2);
            uint originalEpoch=h.sessionEpoch;
            h.Relay();Time.unscaledTime=3;h.TickGunslingerRelay();h.hostFloorCounter=1;h.TickBossFlagProgress();
            Check(h.sent.Length==25 && h.sent[6]==BossFlagRelayRetry && BitConverter.ToUInt32(h.sent,20)==originalEpoch
                && h.sent[24]==(byte)PlayableCharacters.Robot && BossFlagProgressPacketValid(h.sent)
                && !Legacy.Valid(h.sent),"personal carry includes outgoing run and character");
            c.networkRestartLockedPlayer=new PlayerController{characterIdentity=PlayableCharacters.Robot};
            c.Adopt(h,true);c.RefreshBossFlagProgressRun();
            c.networkRestartLockedPlayer=null;c.currentFloorDescriptor.restart=false;
            c.gm.PrimaryPlayer.characterIdentity=PlayableCharacters.Soldier;
            byte[] wrong=(byte[])h.sent.Clone();wrong[24]=(byte)PlayableCharacters.Soldier;
            c.DispatchBossFlagProgress(wrong);
            wrong=(byte[])h.sent.Clone();wrong[20]^=1;c.DispatchBossFlagProgress(wrong);
            Check(c.sends==0 && stats.personal==0 && stats.targetedWrites==0,
                "wrong epoch or wrong character cannot grant or ACK");
            c.DispatchBossFlagProgress(h.sent);
            Check(stats.credited==PlayableCharacters.Robot && stats.targetedWrites==1 && stats.personal==0 && c.sends==1,"late carry only credits original character");
            h.HandleBossFlagProgressAck(c.sent,p);Check(h.pendingBossFlagProgress.Count==0,"late scoped ACK");
        }
        const int N=8192;
        static long Warm(){
            Time.unscaledTime=0;
            EtgMultiplayerPlugin h=new EtgMultiplayerPlugin(),c=new EtgMultiplayerPlugin(true);
            Peer a=h.Join(1);h.Add(DrillRoomOperation.Duplicate,50);h.Begin();h.Frame(0);
            c.inbox.Enqueue(h.gunSoulResetOwnership.EncodeObservedFrame(ProtocolRevision));c.Frame(0);
            EtgMultiplayerPlugin retry=new EtgMultiplayerPlugin(),receiver=new EtgMultiplayerPlugin(true);
            retry.Join(1);receiver.Adopt(retry,false);
            retry.PublishBossFlagProgress((int)TrackedStats.META_CURRENCY,3);receiver.DispatchBossFlagProgress(retry.sent);
            int writes=GameStatsManager.Instance.stats;
            retry.Relay();receiver.Adopt(retry,true);
            int sends=0,acks=0,hostTicks=0,clientTicks=0;long before=0;
            // Unscaled 0..0.21 s is inside a single F8 resend interval. Only
            // the in-flight wait path is allocation-free, not encoding new F8/F0.
            for(int i=-2048;i<N;i++){
                if(i==0){
                    sends=retry.sends;acks=receiver.sends;hostTicks=h.drillTicks;clientTicks=c.drillTicks;
                    before=GC.GetAllocatedBytesForCurrentThread();
                }
                float t=(i+2048)*.00002f;
                h.Frame(t);c.Frame(t);
                Time.unscaledTime=(i+2049)*.5f;
                retry.TickBossFlagProgress();receiver.DispatchBossFlagProgress(retry.sent);
            }
            long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
            Check(h.drillTicks-hostTicks==N && c.drillTicks-clientTicks==N && a.drillRoomAcknowledgedCursor==0
                && h.worldRuns==0 && c.worldRuns==0 && h.normalRooms==0 && c.normalRooms==0,"both live wait pumps exercised");
            Check(retry.sends-sends==N && retry.sent[6]==BossFlagRelayRetry,"real tagged retries exercised");
            Check(receiver.sends-acks==N && receiver.sent[6]==BossFlagRelayRetry && GameStatsManager.Instance.stats==writes,
                "duplicate carry receipts without extra writes");
            Check(bytes==0,"warm bytes="+bytes);
            return bytes;
        }
        public static string Run(){
            Check(Wire403.Revision==255 && Wire403.CompatibilityRevision==403 && WireProtocol.Revision==255
                && WireProtocol.CompatibilityRevision>=410 && WireProtocol.CompatibilityRevision==new Version(PluginVersion).Minor,"wire revision");
            Live();Mixed();Carry();DelayedCharacter();long bytes=Warm();
            return "R22B PASS checks="+checks+" failures=0 warm="+N+" allocatedBytes="+bytes
                +" legacy=023f45f6 wire="+WireProtocol.Revision+" compat="+WireProtocol.CompatibilityRevision
                +" nativeUnityExecution=false";
        }
    }
}
'@

# Place declarations in namespace scope, before the two alternative plugins.
$program = @($stubs) + $types + @($stubs2) +
    $legacy + @($fixture) + $members + $current + @($tests)
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$work = Join-Path ([IO.Path]::GetTempPath()) ('.r22b-' + [Guid]::NewGuid().ToString('N'))
$cs = Join-Path $work 'R22B.cs'
$dll = Join-Path $work 'R22B.dll'
$oldTemp,$oldTmp = $env:TEMP,$env:TMP
$null = New-Item -ItemType Directory -Path $work
try {
    $env:TEMP = $env:TMP = $work
    [IO.File]::WriteAllLines($cs,[string[]]$program,[Text.UTF8Encoding]::new($true))
    & $csc /noconfig /nologo /utf8output /langversion:5 /target:library /optimize+ /r:System.dll /r:System.Core.dll '/nowarn:0649,0414,0169' "/out:$dll" $cs $byLeaf.get_Item("EtgMultiplayerDifficultyRules.cs")
    if ($LASTEXITCODE -ne 0) { throw "C# 5 compile failed: $LASTEXITCODE" }
    $asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
    $asm.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)::Run()
}
finally {
    $env:TEMP,$env:TMP = $oldTemp,$oldTmp
    [IO.File]::Delete($cs)
    [IO.File]::Delete($dll)
    [IO.Directory]::Delete($work)
}
