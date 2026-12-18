# W20-05: compile the complete flow and the real host adapters with C# 5, in memory.
# Native services are observations. No game assemblies, game process, sockets or saves are used.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
function Source([string]$path) { [IO.File]::ReadAllText((Join-Path $root $path)) }
foreach ($lib in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME ($lib + '.dll')))
}
$c5 = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Tree([string]$source, [string]$name) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$c5,$name) }
function Take([string]$source,[string]$pattern) {
    $hits = [regex]::Matches($source,$pattern,'Multiline,Singleline')
    if ($hits.Count -ne 1) { throw "Expected one production declaration: $pattern ($($hits.Count))" }
    $hits[0].Value
}
$flow = Source 'src/Session/EtgMultiplayerMidRunJoin.cs'
$hostSource = Source 'src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerGhostEquipment.cs'
$hostTree = (Tree $hostSource 'GhostEquipment').GetRoot()
if (($hostTree.Usings.ToString().Trim() -replace '\s+', ' ') -cne 'using HarmonyLib; using UnityEngine;') { throw 'Ghost host lexical context changed' }
if ($flow -match 'partial\s+class\s+EtgMultiplayerPlugin' -or $flow -notmatch 'internal sealed class MidRunJoinFlow') { throw 'MidRunJoin owner did not exit' }
$start = $hostSource.IndexOf('        internal static class SessionPacketAccess')
$end = $hostSource.IndexOf('        private const byte MsgPlayerCosmic')
if ($start -lt 0 -or $start -ge $end) { throw 'Missing mid-run adapter group' }
$hostPart = "using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {" + [char]10 + $hostSource.Substring($start,$end-$start) + '} }'
$lifeFile = Source 'src/Session/EtgMultiplayerLifecycle.cs'
$lifeMembers = @(
    (Take $lifeFile '^        private const byte LifePhaseAlive\b.*?(?=^        private sealed class CoopLife)')
    (Take $lifeFile '^        private sealed class CoopLife\b.*?^        \}')
    (Take $lifeFile '^        private CoopLife GetCoopLife\(.*?^        \}')
    (Take $lifeFile '^        private static void SetLifePhase\(.*?^        \}')
    (Take $lifeFile '^        private static bool LifeIsDown\(.*?^        \}')
    (Take $lifeFile '^        private void RunCleanupStepIsolated\(.*?^        \}')
    (Take (Source 'src/World/EtgMultiplayerFloors.cs') '^        internal sealed class FloorDescriptor\b.*?^        \}')
)
$lifeUnit = 'using System; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    [char]10 + ($lifeMembers -join [char]10) + [char]10 + '} }'
$revival = 'namespace EtgMultiplayer {' + (Take (Source 'src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerHeroSacrifice.cs') '^    internal enum CoopRevivalKind\b.*?^    \}') + '}'
$native = @'
using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;
namespace HarmonyLib { }
namespace UnityEngine {
 public struct Vector2 {
    public float x,y; public Vector2(float a,float b){x=a;y=b;}
    public static Vector2 zero { get{return new Vector2();} }
    public float sqrMagnitude { get{return x*x+y*y;} }
    public void Normalize(){float n=(float)Math.Sqrt(sqrMagnitude);if(n!=0){x/=n;y/=n;}}
    public static Vector2 operator+(Vector2 a,Vector2 b){return new Vector2(a.x+b.x,a.y+b.y);}
    public static Vector2 operator-(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
    public static Vector2 operator*(Vector2 a,int b){return new Vector2(a.x*b,a.y*b);}
    public static bool operator==(Vector2 a,Vector2 b){return a.x==b.x&&a.y==b.y;}
    public static bool operator!=(Vector2 a,Vector2 b){return !(a==b);}
    public override bool Equals(object o){return o is Vector2 && this==(Vector2)o;}
    public override int GetHashCode(){return x.GetHashCode()^y.GetHashCode();}
    public static float Distance(Vector2 a,Vector2 b){return (float)Math.Sqrt((a-b).sqrMagnitude);}
 }
 public struct Vector3 {public float x,y; public Vector2 XY(){return new Vector2(x,y);} }
 public class Transform {public Vector3 position;}
 public static class Mathf {public static int FloorToInt(float a){return (int)Math.Floor(a);} public static int Abs(int a){return Math.Abs(a);} }
 public static class Time {public static float unscaledTime;}
 public class GameObject {public object item; public T GetComponent<T>() where T:class {return item as T;} }
}
public struct IntVector2 {
 public int x,y; public IntVector2(int a,int b){x=a;y=b;}
 public static readonly IntVector2 Left=new IntVector2(-1,0),Right=new IntVector2(1,0),Up=new IntVector2(0,1),Down=new IntVector2(0,-1),NegOne=new IntVector2(-1,-1);
 public static IntVector2 operator+(IntVector2 a,IntVector2 b){return new IntVector2(a.x+b.x,a.y+b.y);}
 public static bool operator==(IntVector2 a,IntVector2 b){return a.x==b.x&&a.y==b.y;}
 public static bool operator!=(IntVector2 a,IntVector2 b){return !(a==b);}
 public override bool Equals(object o){return o is IntVector2 && this==(IntVector2)o;}
 public override int GetHashCode(){return x*257+y;}
 public Vector2 ToCenterVector2(){return new Vector2(x+.5f,y+.5f);}
}
public class PrototypeDungeonRoom {public enum RoomCategory {NORMAL,BOSS,EXIT} public IntVector2 rewardChestSpawnPosition=IntVector2.NegOne;}
public class DungeonDoorController {public RoomHandler upstreamRoom,downstreamRoom; public Transform transform=new Transform();}
namespace Dungeonator {
 public enum CellType {FLOOR,PIT}
 public class CellData {public CellType type;public bool isOccupied,containsTrap;}
 public class DungeonData {
    public readonly Dictionary<IntVector2,CellData> cells=new Dictionary<IntVector2,CellData>();
    public CellData this[IntVector2 i]{get{return cells[i];}}
    public bool CheckInBoundsAndValid(IntVector2 i){return cells.ContainsKey(i);}
 }
 public class Dungeon {public DungeonData data=new DungeonData(); public Vector2 fall; public bool ShouldReallyFall(Vector2 p){return p==fall;}}
 public class Area {public IntVector2 basePosition;public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;public bool IsProceduralRoom;public PrototypeDungeonRoom runtimePrototypeData;}
 public class RoomHandler {
    public enum ActiveEnemyType{RoomClear} public bool IsSealed,Enemies; public Area area=new Area();public IntVector2 center;
    public IntVector2? OverrideBossPedestalLocation,clearSpot; public List<DungeonDoorController> connectedDoors; public List<IntVector2> Cells;
    public IntVector2 GetCenterCell(){return center;} public IntVector2? GetRandomVisibleClearSpot(int w,int h){return clearSpot;}
    public bool HasActiveEnemies(ActiveEnemyType t){return Enemies;}
 }
}
public static class RoomsAt {public static RoomHandler room,other; public static RoomHandler GetAbsoluteRoom(this Vector2 v){return v.x<0?other:room;}}
public class PlayerController {
 public RoomHandler CurrentRoom;public Vector2 CenterPosition;public bool held,fault;public int sets,clears,warps;
 public void SetInputOverride(string s){if(s!="etgm-midrun-hydrate")throw new Exception("lock key");held=true;sets++;}
 public void ClearInputOverride(string s){if(s!="etgm-midrun-hydrate")throw new Exception("release key");clears++;if(fault)throw new Exception("fixture unlock");held=false;}
 public void WarpToPoint(Vector2 p,bool a,bool b){if(a||!b)throw new Exception("warp args");CenterPosition=p;warps++;}
 public void ForceChangeRoom(RoomHandler r){CurrentRoom=r;}
}
public class CameraFixture {public int calls; public void ForceToPlayerPosition(PlayerController p){calls++;}}
public class PickupObject {public enum ItemQuality {D,C,B,A}}
public class Gun:PickupObject {} public class PassiveItem:PickupObject {}
public class RewardManager {
 public object GunsLootTable=new object(),ItemsLootTable=new object();
 public GameObject GetItemForPlayer(PlayerController player,object table,PickupObject.ItemQuality q,object ignore){
    return new GameObject{item=table==GunsLootTable?(PickupObject)new Gun():new PassiveItem()};}
}
public class GameManager {
 public static bool HasInstance {get{return Instance!=null;}} public static GameManager Instance;
 public PlayerController PrimaryPlayer;public bool IsLoadingLevel,IsFoyer;public Dungeon Dungeon;public RewardManager RewardManager=new RewardManager();public CameraFixture MainCameraController=new CameraFixture();
}
public static class TimeTubeCreditsController {public static bool IsTimeTubing;}
'@
$fixture = @'
using System;
using System.Collections.Generic;
using UnityEngine;
using Dungeonator;
namespace EtgMultiplayer {
internal struct RunDifficultyRules {}
internal class EtgMultiplayerActiveEffectsState {
    internal sealed class Uses {internal int retired; internal void RetireCredit(int mask){retired|=mask;}}
    internal readonly Uses activeUseLedger=new Uses(); internal int damageCreditJoinWorld=-1,activeItemAnswerGeneration=3;
    internal readonly float[] damageCreditJoinTotals=new float[4]; internal float damageCreditLedgerTotal=42;
}
internal static class PacketInput {internal static byte[] Exact(byte[] b,int o,int l){if(o==0&&l==b.Length)return b;var x=new byte[l];Array.Copy(b,o,x,0,l);return x;}}
public partial class EtgMultiplayerPlugin {
    // Distinct sentinels test that each SessionPacketAccess constant still binds to its namesake.
    private const byte MsgHeartbeat=1,MsgLeaveSession=2,MsgRestartFoyer=3,MsgSlotAssign=4,MsgSessionStart=5,MsgFloorSync=6,MsgIdentity=7,MsgRoster=8,MsgReject=9,MsgHello=10,MsgRecoveryHandshake=11,MsgCheckpoint=12,MsgLobbyReady=13,MsgLobbyState=14,MsgLobbyAck=15,MsgLobbyName=16,MsgLobbyFoyerReady=17,MsgLobbyGameplayBegin=18,MsgLobbyKick=19,MsgSettlement=20,MsgSettlementAck=21,MsgFinalStatsReady=22,MsgFoyerShortcutSync=23,RejectReasonRemoved=24;
    private const int PacketSize=99,RecoveryHandshakeSize=100,SettlementHeaderSize=101,SettlementRecordSize=102,SettlementProtocolOffset=103,SettlementAckSize=104;
    private static bool IsCompleteIdentityPacket(byte[] p){return p.Length==1;}
    private static bool IsCompleteCheckpointPacket(byte[] p){return p.Length==2;}
    private static Guid ReadParticipantId(byte[] p,int offset){var b=new byte[16];Array.Copy(p,offset,b,0,16);return new Guid(b);}
    internal const int MaxPeers=3;
    private const float GhostMovementMultiplier=1.5f;
    internal sealed class Peer {internal bool hasPos;internal int floor;internal Vector2 netPos;}
    internal sealed class NetworkRoom {internal byte flags;internal int enemies;}
    private sealed class Mini {public bool IsActive;}
    private sealed class Menu {public bool IsVisible;}
    private enum NetworkMenuView {Closed,SteamCreate,Choose}
    private class Vitals {public int deaths; public void SampleGhostSpeed(PlayerController player){}}
    private class Replicas {public int invalidations;public void InvalidateDummyRoomFrame(){invalidations++;}}
    private readonly Dictionary<int,CoopLife> coopLives=new Dictionary<int,CoopLife>();
    private readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    private readonly Dictionary<int,NetworkRoom> networkRooms=new Dictionary<int,NetworkRoom>();
    private readonly HashSet<RoomHandler> ghostExploredRooms=new HashSet<RoomHandler>();
    private readonly CoopLifeReplicationCore coopLifeReplication=new CoopLifeReplicationCore();
    private readonly EtgMultiplayerActiveEffectsState activeEffectsState=new EtgMultiplayerActiveEffectsState();
    private readonly Vitals localRecoveryVitals=new Vitals(),localVitals=new Vitals();
    private readonly Replicas enemyReplicaAdmission=new Replicas();
    private object hostCheckpointBarrier,pastSceneArk;private bool hostContinuationPending,hostEndingWatchdogActive,hostFloorLoading,settlementPending,settlementFinalized;
    private bool IsClient,hosting=true,sessionStarted=true,TransportReady=true,HasManualPeer=true,SteamHasLobby,localDowned,clientRecoveryRequired,clientHostResumeRequired;
    private bool explicitReady=true,established=true,capacity=true,connected=true,steamHost,logFault;
    private Guid runId=Guid.NewGuid(),participantId=Guid.NewGuid();
    private readonly Guid[] slots=new Guid[4];
    private int hostFloorCounter=3,lastFollowedFloor=3,myFloor=3,grants,broadcasts,retirements,logs,published;
    private byte mySlot=1;
    private LinkState link=LinkState.Connected;
    private FloorDescriptor currentFloorDescriptor=new FloorDescriptor{generation=3,scene="tt_mines"},clientLoadingFloor;
    private Mini minigameAuthority=new Mini();private NetworkMenuView networkMenuView=NetworkMenuView.Choose;private Menu networkMenu=new Menu();
    private static bool IsFinite(float x){return !float.IsNaN(x)&&!float.IsInfinity(x);}
    private static int NetworkRoomKey(IntVector2 origin){return origin.GetHashCode();}
    internal static bool IsPastScene(string scene){return scene=="past";}
    private bool ExplicitFloorRecoveryReady(){return explicitReady;} private bool ClientFloorEstablished(){return established;}
    public bool IsParallelPunchoutActive(){return false;}private bool SteamIsHostSide(){return steamHost;}
    private bool SetSteamRoomJoinable(bool joinable,string phase){published++;return true;} private void LayoutMenuPresentation(){}
    private void LogBoth(string s){logs++;if(logFault)throw new Exception("fixture log");}
    private Guid ParticipantForSlot(int slot){return slots[slot];} private int OccupiedRunSeats(){return 2;}
    private bool CoopSlotConnected(int slot){return connected&&slots[slot]!=Guid.Empty;}
    private void RetireActiveItemAnswersForRebind(int slot,Guid id){retirements++;}
    private bool LocalVitalsReady(){return true;}
    private void BroadcastCoopLife(){broadcasts++;}
    private bool CommitCoopRevival(int slot,int death,int rescuer,int floor,CoopRevivalKind kind){throw new Exception("not a mid-run revival");}
    private void RecoverCoopPitFall(PlayerController player){} private void ProtectCoopPlayer(PlayerController player){}
    private void SetLocalDowned(bool value){localDowned=value;}private void ApplyCoopDowningNative(PlayerController p,Action callback){}
    private void ShowGhostRoom(RoomHandler room,PlayerController player,bool restoring=false){}private void SetLocalLifePhase(byte phase){}
    private void SetLocalAliveAndClearRecoveryStart(){} private void RestoreCoopPlayer(bool heal,bool fieldRescue=false){localDowned=false;}
    private bool HasHostPickupCapacity(int needed=1){return capacity;}
    private bool CommitDirectHostPickup(PickupObject prefab,byte slot,Vector2 position){grants++;return true;}
    private static int checks;
    private static void Check(bool ok,string why){checks++;if(!ok)throw new Exception(why);}
    private static PlayerController Room(bool isClient) {
        RoomsAt.room=new RoomHandler{center=new IntVector2(2,2)};RoomsAt.other=new RoomHandler();
        var p=new PlayerController{CurrentRoom=RoomsAt.room,CenterPosition=new Vector2(2.5f,2.5f)};
        GameManager.Instance=new GameManager{PrimaryPlayer=p};Time.unscaledTime=isClient?10f:0f;
        return p;
    }
    private void Seat(int slot,Guid id) {slots[slot]=id;remotePlayers[slot]=new Peer{hasPos=true,floor=hostFloorCounter,netPos=new Vector2(3,3)};}
    private static void Gates() {
        var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();var id=Guid.NewGuid();
        Check(a.AllowMidRunJoin&&a.MidRunJoinAllowedInCurrentScene(),"default enabled");
        a.ToggleAllowMidRunJoin();Check(!a.allowMidRunJoin&&b.AllowMidRunJoin,"session-local lobby preference");
        a.ToggleAllowMidRunJoin();a.hostCheckpointBarrier=new object();Check(!a.MidRunJoinAllowedInCurrentScene(),"checkpoint gate");
        a.hostCheckpointBarrier=null;a.hostContinuationPending=true;Check(!a.MidRunJoinAllowedInCurrentScene(),"continuation gate");
        a.hostContinuationPending=false;a.currentFloorDescriptor.scene="tt_endtimes";Check(!a.MidRunJoinAllowedInCurrentScene(),"end scene");
        a.currentFloorDescriptor.scene="past";Check(!a.MidRunJoinAllowedInCurrentScene(),"past gate");
        a.currentFloorDescriptor.scene="tt_mines";a.minigameAuthority.IsActive=true;Check(!a.MidRunJoinAllowedInCurrentScene(),"minigame gate");
        a.minigameAuthority.IsActive=false;a.settlementPending=true;Check(!a.MidRunJoinAllowedInCurrentScene(),"settlement gate");
        a.settlementPending=false;Check(a.MidRunJoinAllowedInCurrentScene(),"normal scene restored");
        Check(!a.HostAllowsNoJournalFallback(Guid.Empty)&&a.HostAllowsNoJournalFallback(id),"uncommitted and empty IDs");
        a.MarkHostCommittedRecoveryJournal(Guid.Empty);a.MarkHostCommittedRecoveryJournal(id);a.MarkHostCommittedRecoveryJournal(id);
        Check(a.hostCommittedRecoveryJournals.Count==1&&!a.HostAllowsNoJournalFallback(id)&&b.HostAllowsNoJournalFallback(id),"journal dedup and isolation");
        a.ResetMidRunJoinState();Check(!a.HostAllowsNoJournalFallback(id),"join reset does not clear host journals");
        a.hostCommittedRecoveryJournals.Clear();Check(a.HostAllowsNoJournalFallback(id),"session reset uses the same journal");
        foreach(var f in typeof(SessionPacketAccess).GetFields(System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)){
            var other=typeof(EtgMultiplayerPlugin).GetField(f.Name,System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
            Check(other!=null&&object.Equals(f.GetRawConstantValue(),other.GetRawConstantValue()),"wire alias "+f.Name);
        }
        var hold=typeof(EtgMultiplayerPlugin).GetField("midRunCatchUpState",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
        Check(hold!=null&&hold.FieldType==typeof(EtgMultiplayerMidRunCatchUpState)&&ReferenceEquals(hold.GetValue(a),a.MidRunPort.CatchUp),"census identity");
        var bytes=new byte[]{1,2};Check(ReferenceEquals(SessionPacketAccess.Exact(bytes,0,2),bytes)&&SessionPacketAccess.Exact(bytes,1,1)[0]==2,"exact readers");
    }
    private static void Admissions() {
        var player=Room(false);var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();var id=Guid.NewGuid();a.Seat(1,id);
        a.NoteMidRunJoinAdmitted(0);a.NoteMidRunJoinAdmitted(4);Check(!a.midRunCatchUpState.HasWork,"invalid seats");
        a.NoteMidRunJoinAdmitted(1);a.NoteMidRunJoinAdmitted(1);
        Check(a.midRunCatchUpState.IsPending(1)&&!b.midRunCatchUpState.HasWork&&a.activeEffectsState.damageCreditJoinTotals[1]==42&&a.activeEffectsState.activeUseLedger.retired==2,"duplicate admission and isolated cut");
        a.capacity=false;a.TickMidRunJoiners();Check(!a.midRunCatchUpState.HasGranted(id,3)&&a.grants==0&&a.midRunCatchUpState.IsPending(1),"capacity defers before grant");
        a.capacity=true;a.TickMidRunJoiners();a.NoteMidRunJoinAdmitted(1);a.TickMidRunJoiners();a.TickMidRunJoiners();
        Check(a.midRunCatchUpState.HasGranted(id,3)&&a.grants==2&&!a.midRunCatchUpState.HasWork,"one package for duplicate seat/admission");
        a.Seat(2,Guid.NewGuid());a.NoteMidRunJoinAdmitted(2);a.connected=false;a.TickMidRunJoiners();a.slots[2]=Guid.Empty;a.TickMidRunJoiners();
        Check(!a.midRunCatchUpState.HasWork&&a.grants==2,"vacated seat is pruned");
        a.Seat(2,Guid.NewGuid());a.NoteMidRunJoinAdmitted(2);a.TickMidRunJoiners();a.slots[2]=Guid.NewGuid();a.connected=true;a.TickMidRunJoiners();
        Check(!a.midRunCatchUpState.HasWork&&a.grants==2,"rebound seat receives no prior grant");
        a.Seat(2,Guid.NewGuid());a.NoteMidRunJoinAdmitted(2);a.runId=Guid.NewGuid();a.TickMidRunJoiners();
        Check(!a.midRunCatchUpState.HasWork&&!a.midRunCatchUpState.HasGranted(id,1),"stale run retires grants and admission");
        a.NoteMidRunJoinAdmitted(1);player.CurrentRoom.IsSealed=true;player.CurrentRoom.area.PrototypeRoomCategory=PrototypeDungeonRoom.RoomCategory.BOSS;
        a.TickMidRunJoiners();var life=a.coopLives[1];Check(life.downed&&life.reason==LifeReasonMidRunWait&&a.midRunCatchUpState.IsWaiting(1)&&a.grants==2,"sealed boss waits");
        player.CurrentRoom.IsSealed=false;player.CurrentRoom.Enemies=true;a.TickMidRunJoiners();Check(life.downed&&a.broadcasts==0,"enemies still block");
        player.CurrentRoom.Enemies=false;a.settlementFinalized=true;a.TickMidRunJoiners();Check(life.downed&&a.grants==2,"settlement blocks revive and grant");
        a.settlementFinalized=false;a.TickMidRunJoiners();a.TickMidRunJoiners();
        Check(!life.downed&&life.deaths==0&&life.reviveFloor==3&&life.phase==LifePhaseReviveCommitted&&a.broadcasts==1&&a.grants==4,"cleared boss revives then grants once");
        RoomHandler combat;a.Seat(3,Guid.NewGuid());a.remotePlayers[3].netPos=new Vector2(-2,2);RoomsAt.other.Enemies=true;
        Check(a.AnyTeamCombatOrBossRoomActive(player,out combat)&&combat==RoomsAt.other,"team combat, not just host");
        a.remotePlayers[3].floor=2;Check(!a.AnyTeamCombatOrBossRoomActive(player,out combat),"old-floor teammate ignored");
        a.remotePlayers[3].floor=3;a.GetCoopLife(3).downed=true;Check(!a.AnyTeamCombatOrBossRoomActive(player,out combat),"downed teammate ignored");
    }

    private static void Client() {
        var player=Room(true);var c=new EtgMultiplayerPlugin{IsClient=true,hosting=false};var other=new EtgMultiplayerPlugin();
        c.clientRecoveryRequired=true;c.explicitReady=false;c.established=false;c.midRunGhostWait.BeginHostDirectedWait();
        c.midRunJoinWarpIntent.ObserveDescriptor(true,c.currentFloorDescriptor,false,false,c.mySlot);
        c.TransportReady=false;c.lastFollowedFloor=2;c.TickClientGameplayReadiness();
        Check(c.clientGameplayReadiness==ClientGameplayReadiness.Handshaking&&c.clientReadinessBlockMask==ReadinessBlockMask.None&&!player.held,"handshake first");
        c.TransportReady=true;c.TickClientGameplayReadiness();Check(c.clientGameplayReadiness==ClientGameplayReadiness.LoadingFloor&&c.clientReadinessBlockMask==ReadinessBlockMask.FloorMismatch&&!player.held,"floor before recovery/ghost");
        c.lastFollowedFloor=3;c.TickClientGameplayReadiness();
        Check(c.clientGameplayReadiness==ClientGameplayReadiness.RestoringState&&c.clientReadinessBlockMask==(ReadinessBlockMask.RecoveryPending|ReadinessBlockMask.ExplicitFloorPending|ReadinessBlockMask.WarpPending)&&player.held&&player.sets==1,"restoration before ghost");
        Time.unscaledTime=15.99f;c.TickClientGameplayReadiness();Check(player.clears==0,"six-second boundary -");
        Time.unscaledTime=16f;player.CurrentRoom.Enemies=true;c.TickClientGameplayReadiness();Check(player.held&&player.clears==0,"no movement release in combat");
        player.CurrentRoom.Enemies=false;c.TickClientGameplayReadiness();c.TickClientGameplayReadiness();
        Check(!player.held&&player.clears==1&&player.sets==1&&c.midRunHydrateLockedPlayer==null&&c.clientGameplayReadiness==ClientGameplayReadiness.RestoringState,"safe movement release is not equipment readiness");
        c.clientRecoveryRequired=false;c.established=true;c.midRunJoinWarpIntent.RetirePending();c.TickClientGameplayReadiness();
        Check(c.clientGameplayReadiness==ClientGameplayReadiness.GhostWait&&!player.held&&c.clientReadinessBlockMask==0,"established transient floor input does not re-lock");
        c.midRunGhostWait.EndWait();c.TickClientGameplayReadiness();Check(c.clientGameplayReadiness==ClientGameplayReadiness.Ready&&!other.localMidRunGhostWaiting,"ready and independent ghost flag");
        c.clientHostResumeRequired=true;c.TickClientGameplayReadiness();Check(player.held&&c.midRunHydrateLockedPlayer==player,"new wait gets fresh lock");
        var primary=new PlayerController{CurrentRoom=player.CurrentRoom};GameManager.Instance.PrimaryPlayer=primary;player.fault=true;c.logFault=true;
        c.ResetMidRunJoinState(true);Check(primary.clears==1&&c.midRunHydrateLockedPlayer==null&&c.clientGameplayReadiness==ClientGameplayReadiness.Handshaking,"failed locked-player/log does not skip primary or reset");
        c.logFault=false;c.clientHostResumeRequired=false;
        var life=c.GetCoopLife(c.mySlot);life.identity=c.participantId;life.reason=LifeReasonMidRunWait;life.downed=true;life.anchorFloor=2;life.anchor=new Vector2(5,5);
        c.ApplyHostDirectedGhostWait();Check(!c.localDowned&&!c.localMidRunGhostWaiting,"stale anchor floor cannot enter");
        life.anchorFloor=3;life.identity=Guid.NewGuid();c.ApplyHostDirectedGhostWait();Check(!c.localDowned,"foreign life cannot enter");
        life.identity=c.participantId;c.ApplyHostDirectedGhostWait();Check(c.localDowned&&c.localMidRunGhostWaiting&&primary.warps==1&&primary.CenterPosition==life.anchor&&c.ghostExploredRooms.Contains(RoomsAt.room),"explicit host ghost wait without death");
        c.midRunGhostWait.PublishDownedRecovery(life,2);Check(!c.localMidRunGhostWaiting,"recovery rejects stale floor");
        c.midRunGhostWait.PublishDownedRecovery(life,3);c.ResetMidRunJoinState(true);Check(c.localMidRunGhostWaiting,"preserved floor wait");
        life.downed=false;life.reviveFloor=2;life.phase=LifePhaseReviveCommitted;c.ApplyHostDirectedGhostWait();Check(c.localDowned,"stale revive cannot restore");
        life.reviveFloor=3;c.ApplyHostDirectedGhostWait();Check(!c.localDowned&&!c.localMidRunGhostWaiting&&c.localVitals.deaths==0,"host release ends ghost with original death count");
    }
    private static void Warp() {
        var player=Room(true);var room=RoomsAt.room;var dungeon=new Dungeon();GameManager.Instance.Dungeon=dungeon;
        var bad=new IntVector2(3,3);var safe=new IntVector2(2,2);dungeon.data.cells[bad]=new CellData{containsTrap=true};dungeon.data.cells[safe]=new CellData();
        Check(!IsWalkableHotJoinCell(dungeon.data,bad)&&!IsWalkableHotJoinCell(dungeon.data,new IntVector2(99,99)),"trapped and missing cells");
        Check(!IsSafeBossAnchorCell(dungeon,dungeon.data,RoomsAt.other,safe),"wrong-room boss anchor");
        dungeon.fall=safe.ToCenterVector2();Check(!IsSafeBossAnchorCell(dungeon,dungeon.data,room,safe),"native falling boss anchor");
        dungeon.fall=Vector2.zero;Check(IsSafeBossAnchorCell(dungeon,dungeon.data,room,safe),"valid boss cell");
        Check(SafeHotJoinWarpPosition(bad.ToCenterVector2())==safe.ToCenterVector2(),"unsafe destination redirects to safe same-room tile");
        var c=new EtgMultiplayerPlugin{IsClient=true,hosting=false};c.midRunJoinWarpIntent.ObserveDescriptor(true,c.currentFloorDescriptor,false,false,c.mySlot);
        c.remotePlayers[0]=new Peer{hasPos=true,floor=2,netPos=bad.ToCenterVector2()};c.TickClientHotJoinAutoWarp();
        Check(player.warps==0&&c.midRunJoinWarpIntent.Pending,"stale host floor holds intent");
        c.remotePlayers[0].floor=3;c.TickClientHotJoinAutoWarp();Check(player.warps==0,"no room snapshot");
        var state=new NetworkRoom{flags=1};c.networkRooms[NetworkRoomKey(room.area.basePosition)]=state;
        c.TickClientHotJoinAutoWarp();state.flags=0;state.enemies=1;c.TickClientHotJoinAutoWarp();Check(player.warps==0&&c.midRunJoinWarpIntent.Pending,"sealed/enemies hold warp");
        state.enemies=0;c.TickClientHotJoinAutoWarp();c.TickClientHotJoinAutoWarp();
        Check(player.warps==1&&player.CenterPosition==safe.ToCenterVector2()&&!c.midRunJoinWarpIntent.Pending&&c.enemyReplicaAdmission.invalidations==1,"safe warp retires once");
        c.midRunJoinWarpIntent.ObserveDescriptor(true,c.currentFloorDescriptor,false,false,c.mySlot);
        c.currentFloorDescriptor.generation=1;c.currentFloorDescriptor.lobbyMembers=(byte)(1<<c.mySlot);c.TickClientHotJoinAutoWarp();
        Check(player.warps==1&&!c.midRunJoinWarpIntent.Pending,"original lobby member never hot-warps");
    }
    public static int Probe() {Gates();Admissions();Client();Warp();return checks;}
}}
'@
$units = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$units.Add((Tree $flow 'MidRunJoin.cs'))
$units.Add((Tree $hostPart 'MidRunHost.cs'))
$units.Add((Tree $lifeUnit 'LifecycleMembers.cs'))
$units.Add((Tree $revival 'RevivalKind.cs'))
foreach ($name in 'MidRunCatchUpState','MidRunJoinWarpIntentCore','CoopLifeReplicationCore','ConnectionStateCore') {
    $units.Add((Tree (Source ("src/Session/EtgMultiplayer"+$name+".cs")) ($name+'.cs')))
}
$units.Add((Tree $native 'OfflineNative.cs'))
$units.Add((Tree $fixture 'OfflineRuntime.cs'))
$refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($path in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator) | Select-Object -Unique)) {
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
}
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W20_05_JoinOffline',$units.ToArray(),$refs.ToArray(),$opt)
$memory = [IO.MemoryStream]::new()
try {
    $result = $comp.Emit($memory)
    if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
    $assembly = [Reflection.Assembly]::Load($memory.ToArray())
    $n = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('Probe').Invoke($null,$null)
    Write-Output "W20-05 PASS: $n C#5 offline checks (admission, grant, ghost, readiness/input, warp, journals, isolation)"
} finally { $memory.Dispose() }
