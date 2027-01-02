#requires -Version 7
# Client replay with real wire, queue, tick, participant, chest binding and teardown.
# Only Unity/Wwise, room registry and transport effects are simulated.
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

$root = (Join-Path $PSScriptRoot '../../..')
function Plain($path) {
    for ($p = Get-Item -LiteralPath $path -Force; $p; ) {
        if ($p.LinkType -or ($p.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Link: $path" }
        if ($p.PSIsContainer) { $p = $p.Parent } else { $p = $p.Directory }
    }
}
function ReadSource($file) {
    $path = if ([IO.Path]::GetDirectoryName($file)) { Join-Path $root $file } else { Resolve-EtgmSrc $root $file }
    Plain $path
    [IO.File]::ReadAllText($path).Replace([string][char]13, '')
}
function Slice($text, $start, $end) {
    $a = $text.IndexOf($start, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing $start" }
    $b = $text.IndexOf($end, $a + $start.Length, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing $end" }
    $text.Substring($a, $b - $a)
}
Plain $PSCommandPath
$rooms = ReadSource 'EtgMultiplayerDrillRooms.cs'
$participants = ReadSource 'EtgMultiplayerDrillParticipants.cs'
$protocol = ReadSource 'EtgMultiplayerProtocol.cs'
$wire = Resolve-EtgmSrc $root 'EtgMultiplayerDrillRoomWire.cs'
Plain $wire
$code = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;
using Op = EtgMultiplayer.DrillRoomOperation;
using Flags = EtgMultiplayer.DrillChestFlags;
using State = EtgMultiplayer.DrillParticipantState;

namespace EtgMultiplayer { public static class WireProtocol {
'@
foreach ($name in 'Revision','CompatibilityRevision','Magic') {
    $constant = [regex]::Match($protocol, "public const (byte|int|uint) $name = [^;]+;")
    if (!$constant.Success) { throw $name }
    $code += $constant.Value
}
$code += "}}" + [char]10
# Reuse R22's room/engine stubs as text, not its dummy participant or test runner.
$fixtures = ReadSource 'etg-test-lab/offline/World/test_r22_c_drillrooms.ps1'
$code += Slice $fixtures 'public static class Time {' ([char]10 + "'@")
$code += Slice $fixtures 'namespace UnityEngine {public static class Object' 'static class AkSoundEngine'
$code += Slice $fixtures 'static class SpawnManager {' 'class GameManager {'
$code += @'
class PlayerController {
    public bool IsOnFire;
    public float CurrentFireMeterValue, CurrentPoisonMeterValue, CurrentCurseMeterValue, CurrentDrainMeterValue;
    public void DropPileOfSouls(){}
    public void HandleDarkSoulsHollowTransition(){}
    public Vector2 CenterPosition;
    public int warps, followers, companions;
    public bool held;
    public void WarpToPoint(Vector2 p){ CenterPosition=p; warps++; }
    public void WarpFollowersToPlayer(){ followers++; }
    public void WarpCompanionsToPlayer(){ companions++; }
    public void SetInputOverride(string s){ held=true; }
    public void ClearInputOverride(string s){ held=false; }
}
class CameraController {
    public Vector2 OverridePosition;
    public bool manual;
    public void SetManualControl(bool on, bool lerp=false){ manual=on; }
}
class Color {public static Color white;}
class Pixelator {
    public static bool HasInstance;
    public static Pixelator Instance;
    public void FadeToColor(float f, Color c, bool b, float d){}
}
class GameManager {
    public static GameManager Instance;
    public static bool HasInstance=true;
    public Dungeon Dungeon=new Dungeon();
    public GameObject gameObject=new GameObject();
    public PlayerController PrimaryPlayer=new PlayerController();
    public CameraController MainCameraController=new CameraController();
    public bool IsLoadingLevel, IsFoyer;
}
class ClientJournalRestore {public Snapshot snapshot;}
class Snapshot {public Vector2 position;}
class Minigame {public bool IsActive;}
static class AkSoundEngine {
    public static int starts, loops, stops, ends, spawns, idStops;
    public static bool failLoop, failStop;
    public static uint loopId, stoppedId;
    public static void Reset(){
        starts=loops=stops=ends=spawns=idStops=0;
        failLoop=failStop=false;
        loopId=stoppedId=0;
    }
    public static void StopPlayingID(uint id) { idStops++; stoppedId=id; }
    public static uint PostEvent(string name, GameObject target) {
        if (target==null || target!=GameManager.Instance.gameObject) throw new Exception("wrong emitter");
        switch(name) {
            case "Play_OBJ_paydaydrill_start_01": starts++; break;
            case "Play_OBJ_paydaydrill_loop_01":
                loops++;
                return loopId=failLoop ? 0u : 100u+(uint)loops;
            case "Stop_OBJ_paydaydrill_loop_01": stops++; return failStop ? 0u : 1u;
            case "Play_OBJ_paydaydrill_end_01": ends++; break;
            case "Play_OBJ_item_spawn_01": spawns++; break;
            default: throw new Exception(name);
        }
        return 1;
    }
}

public partial class Client {
    static Client Instance;
    readonly LocalRecoveryVitalsCore localRecoveryVitals=new LocalRecoveryVitalsCore();
    readonly GunSoulBonfireRecoveryCore bonfireRecovery=new GunSoulBonfireRecoveryCore();
    class DrillTransitionIterator {public DrillTransitionContext context; public void Dispose(){}}
    class Peer {
        public int assignedSlot, loadedFloor, handle, drillRoomReplayCursor, drillRoomAcknowledgedCursor;
        public Guid participantId, admissionAttempt, drillRoomRecoveryAttempt;
        public bool drillRoomReplayStarted, recoveryRequired;
        public uint drillRoomReplayCut;
        public float lastRx, drillRoomRetryAt;
    }
    enum SendResult {Sent,BufferConsumed}
    const byte ProtocolRevision=WireProtocol.Revision, EnvironmentChest=5;
    const float PeerTimeout=5f;
    readonly Dictionary<int,Peer> peers=new Dictionary<int,Peer>();
    readonly Guid participantId=Guid.NewGuid();
    readonly Minigame minigameAuthority=new Minigame();
    int myFloor=1, manualPeer, hostFloorCounter;
    byte mySlot=1;
    bool localDowned, IsClient=true, sessionStarted=true, CheckpointLocalBlocked, gunSoulWorldRecovering;
    bool clientBossIntro, bossCameraLeaseApplied, bossHostManualCamera, pastSceneActive;
    object clientCheckpointBarrier, bossDeathView;
    ClientJournalRestore pendingTeleporterJournalPosition;
    bool IsParallelPunchoutActive(){return false;}
    void TickTeleporterJournalPosition(){}
    void StartCoroutine(IEnumerator task){throw new Exception("unexpected coroutine");}
    IEnumerator RestoreTeleporterJournalPosition(ClientJournalRestore restore){yield break;}
    RoomHandler CreateTeleporterEyeRoom(){throw new Exception("unexpected eye");}
    static int EnvironmentId(byte k, Chest c){return c.id;}
    static void OnDrillObstacleReinitialized(SpeculativeRigidbody body){}
    SendResult TrySendWorldPacketToPeer(byte[] p,int h){throw new Exception("unexpected send");}
    partial void ReleaseDrillRoomsOnDisconnect();
    int acks;
    uint ack;
    void SendWorldPacket(byte[] p, int h) {
        if (p.Length!=12 || !DrillRoomWire.Valid(p,ProtocolRevision)) throw new Exception("bad ACK");
        ack=BitConverter.ToUInt32(p,8);
        acks++;
    }

    const Flags Home=Flags.SourceParent|Flags.SourceRegistered;
    const Flags Open=Flags.TargetParent|Flags.TargetRegistered|Flags.InTarget;
    const Flags Locked=Open|Flags.Locked;
    const State Inside=State.Entered|State.InTarget;
    readonly GameManager gm=new GameManager();
    readonly RoomHandler source=new RoomHandler(3,4);
    DrillTransitionContext room;
    Client(Op mode=Op.Fallback, Chest chest=null) {
        Instance=this;
        GameManager.Instance=gm;
        gm.Dungeon.data.rooms.Add(source);
        PickupObjectDatabase.item=new PaydayDrillItem();
        StaticReferenceManager.AllChests.Clear();
        if (chest!=null) StaticReferenceManager.AllChests.Add(chest);
        Time.unscaledTime=1;
        AkSoundEngine.Reset();
        Step(Packet(mode,Home|Flags.Locked));
        room=drillClientRooms[NetworkRoomKey(new IntVector2(50,60))];
    }
    byte[] Packet(Op op, Flags flags, State state=State.None, byte slot=1, bool foreign=false) {
        var e=new DrillRoomEvent {Operation=op,SourceX=3,SourceY=4,TargetX=50,TargetY=60,Width=24,Height=24,
            ChestId=42,ChestX=5,ChestY=6,ChestFlags=flags,ParticipantState=state};
        if (op>=Op.ParticipantEnter) { e.Slot=slot; e.Participant=foreign ? Guid.NewGuid() : participantId; e.PlayerX=53; e.PlayerY=61; }
        return DrillRoomWire.Build(e,ProtocolRevision);
    }
    void Step(byte[] p) {
        uint next=ack+1;
        WriteFloorsWire(p,8,next);
        int before=acks;
        Check(DrillRoomWire.Valid(p,ProtocolRevision),"invalid packet");
        HandleDrillRoomEvent(p);
        TickDrillRooms();
        Check(acks==before+1 && ack==next && drillRoomAppliedSequence==next,"ordered apply + ACK");
    }
    static int checks, failures;
    static void Check(bool ok,string label) {checks++; if (!ok) throw new Exception(label);}
    static void Audio(int play,int stop,string label) {
        Check(AkSoundEngine.loops==play && AkSoundEngine.stops==stop,label);
    }
    static void Late(Op mode,bool restore) {
        var c=new Client(mode);
        byte[] join=restore ? c.Packet(Op.ParticipantRestore,Locked,Inside) : c.Packet(Op.ParticipantEnter,Locked);
        c.Step(join);
        c.HandleDrillRoomEvent(join);
        Check(c.acks==3 && c.room.Chest==null && c.room.LocalParticipating && c.room.LocalEntered,"late entry");
        Check(AkSoundEngine.starts==(restore?0:1) && c.gm.PrimaryPlayer.followers==(restore?1:0),"entry cues");
        Audio(1,0,"start without chest");
        c.Step(c.Packet(Op.ParticipantRestore,Locked,Inside));
        Audio(1,0,"same member restore");
        c.Step(c.Packet(Op.ChestState,Open));
        Audio(1,1,"authoritative unlock must stop before return or binding");
        Check(c.room.LocalParticipating && c.pendingDrillChests.Count==1,"unlock is not exit");
        c.Step(c.Packet(Op.ParticipantReturn,Home));
        c.Step(c.Packet(Op.ChestState,Home));
        Check(!c.room.LocalParticipating && c.room.Completed && AkSoundEngine.ends==(mode==Op.Duplicate?1:0),"return");
        var box=new Chest{id=42};
        StaticReferenceManager.AllChests.Add(box);
        Time.unscaledTime+=1; c.TickDrillRooms();
        Check(c.pendingDrillChests.Count==0 && c.source.IsRegistered(box) && box.unlocks==1,"late physical bind");
        c.ReleaseDrillRoomsOnDisconnect(); c.ClearDrillRooms();
        Audio(1,1,"no duplicate on bind/disconnect/clear");
    }
    static void Exit(bool restore) {
        var c=new Client(Op.Duplicate);
        c.Step(c.Packet(Op.ParticipantEnter,Locked));
        c.Step(c.Packet(Op.ParticipantReturn,Locked,State.None,2));
        Audio(1,0,"foreign return");
        c.Step(restore ? c.Packet(Op.ParticipantRestore,Locked,State.Entered) : c.Packet(Op.ParticipantReturn,Locked));
        Audio(1,1,"locked exit must stop independently");
        Check(!c.room.LocalParticipating && AkSoundEngine.ends==(restore?0:1),"exit state");
        c.Step(c.Packet(Op.ChestState,Home)); c.ClearDrillRooms();
        Audio(1,1,"unlock after exit");
    }
    static void Bound(bool preUnlocked) {
        var box=new Chest{id=42};
        var c=new Client(Op.Fallback,box);
        c.Step(c.Packet(Op.ParticipantEnter,Locked));
        if (preUnlocked) box.IsLocked=false;
        c.Step(c.Packet(Op.ChestState,Open));
        Audio(1,1,"stop independent of entity lock");
        Check(box.unlocks==(preUnlocked?0:1) && AkSoundEngine.spawns==box.unlocks,"native unlock cue");
        c.Step(c.Packet(Op.ChestState,Open));
        c.ReleaseDrillRoomsOnDisconnect(); c.ClearDrillRooms();
        Audio(1,1,"cleanup after unlocked participation");
    }
    static void Ownership() {
        var c=new Client();
        c.localDowned=true; c.Step(c.Packet(Op.ParticipantEnter,Locked)); c.localDowned=false;
        c.Step(c.Packet(Op.ParticipantEnter,Locked,State.None,2));
        c.Step(c.Packet(Op.ParticipantEnter,Open));
        c.Step(c.Packet(Op.ParticipantRestore,Open,Inside));
        Audio(0,0,"no owned loop for downed, foreign or unlocked entry");
        c.Step(c.Packet(Op.ParticipantRestore,Locked,Inside));
        Audio(1,0,"locked restore while already participating");
        c.Step(c.Packet(Op.ParticipantRestore,Open,Inside,2));
        Audio(1,1,"authoritative unlock also on other participant event");
        c.ClearDrillRooms();
        Audio(1,1,"unlocked clear");
    }
    void Released() {
        Check(!room.ClientLoopPlaying && room.ClientLoopPlayingId==0 && room.ClientLoopEmitter==null,"ownership cleared");
    }
    static void Identity() {
        var c=new Client();
        c.Step(c.Packet(Op.ParticipantEnter,Locked,State.None,1,true));
        Audio(0,0,"wrong identity in local slot");
        c.Step(c.Packet(Op.ParticipantEnter,Locked));
        c.Step(c.Packet(Op.ParticipantEnter,Locked));
        c.Step(c.Packet(Op.ParticipantReturn,Locked,State.None,1,true));
        Audio(1,0,"distinct enters and wrong identity return");
        Check(AkSoundEngine.starts==1 && c.room.LocalParticipating,"single entry");
        c.room.LocalParticipating=false;
        c.Step(c.Packet(Op.ChestState,Open));
        c.Released();
        Audio(1,1,"stop after participation cleared");
    }
    static void LostEmitter(bool replaced, bool missingManager=false) {
        var c=new Client();
        c.Step(c.Packet(Op.ParticipantEnter,Locked));
        uint id=AkSoundEngine.loopId;
        Check(id!=0 && c.room.ClientLoopPlayingId==id && c.room.ClientLoopEmitter==c.gm.gameObject,"original emitter and id");
        if (missingManager) GameManager.Instance=null;
        else c.gm.gameObject=replaced ? new GameObject() : null;
        c.ClearDrillRooms(); c.ClearDrillRooms();
        c.Released();
        Audio(1,0,"no named stop on missing or replaced emitter");
        Check(AkSoundEngine.idStops==1 && AkSoundEngine.stoppedId==id,"fallback once by id");
    }
    static void FailedPosts() {
        var c=new Client();
        AkSoundEngine.failLoop=true;
        c.Step(c.Packet(Op.ParticipantEnter,Locked));
        c.Released();
        AkSoundEngine.failLoop=false;
        c.Step(c.Packet(Op.ParticipantRestore,Locked,Inside));
        AkSoundEngine.failStop=true;
        c.Step(c.Packet(Op.ParticipantReturn,Locked));
        c.ClearDrillRooms();
        c.Released();
        Audio(2,1,"retry failed start and stop once");
        Check(AkSoundEngine.loopId!=0 && AkSoundEngine.idStops==1 && AkSoundEngine.stoppedId==AkSoundEngine.loopId,
            "failed stop uses successful retry id");
    }
    static void GunSoul() {
        var c=new Client();
        c.Step(c.Packet(Op.ParticipantEnter,Locked));
        Check(!NetworkGunSoulDeathPrefix(c.gm.PrimaryPlayer,false,1),"intercept reset");
        c.Released();
        Audio(1,1,"single global stop");
        c.Step(c.Packet(Op.ParticipantRestore,Locked,Inside));
        Audio(2,1,"restart after reset");
        c.ClearDrillRooms();
        Audio(2,2,"stop restored loop");
        Check(AkSoundEngine.idStops==0,"no duplicate id stop");
    }
    static void Teardown() {
        var c=new Client();
        var resume=c.Packet(Op.ParticipantRestore,Locked,Inside|State.Shrink|State.CameraHeld);
        c.Step(resume);
        Check(c.gm.MainCameraController.manual && c.gm.PrimaryPlayer.held,"restore holds");
        var item=new PaydayDrillItem(); var box=new Chest();
        c.drillRequest.SelectChest(box); c.drillRequest.BeginRemoteInvoke(item);
        c.ReleaseDrillRoomsOnDisconnect(); c.ReleaseDrillRoomsOnDisconnect();
        Check(c.drillRequest.MatchesRemote(item) && c.drillRequest.RequestChest==box,"disconnect retains request");
        Audio(1,1,"disconnect once");
        Check(!c.room.LocalParticipating && !c.gm.MainCameraController.manual && !c.gm.PrimaryPlayer.held,"release holds");
        c.Step(resume);
        Audio(2,1,"reconnect same context");
        c.ClearDrillRooms(); c.ClearDrillRooms();
        Check(!c.drillRequest.MatchesRemote(item) && c.drillRequest.RequestChest==null,"floor clear releases request");
        Audio(2,2,"floor clear once");
    }
    static void ReturnControls() {
        var c = new Client(Op.Duplicate);
        c.Step(c.Packet(Op.ParticipantEnter, Locked));
        c.Step(c.Packet(Op.ParticipantCameraHold, Open));
        c.Step(c.Packet(Op.ParticipantShrink, Open));
        Check(c.gm.PrimaryPlayer.held && c.gm.MainCameraController.manual, "shrink holds participant");
        c.Step(c.Packet(Op.ParticipantRelease, Open));
        c.Step(c.Packet(Op.ParticipantCameraRelease, Open));
        c.Step(c.Packet(Op.ParticipantReturn, Home));
        Check(c.gm.PrimaryPlayer.warps == 2 && !c.room.LocalParticipating && !c.gm.PrimaryPlayer.held
            && !c.gm.MainCameraController.manual, "participant returns unlocked");
        c.Step(c.Packet(Op.ParticipantShrink, Open, State.None, 2));
        c.Step(c.Packet(Op.ParticipantCameraHold, Open, State.None, 2));
        c.Step(c.Packet(Op.ParticipantReturn, Home, State.None, 2));
        Check(c.gm.PrimaryPlayer.warps == 2 && !c.gm.PrimaryPlayer.held && !c.gm.MainCameraController.manual,
            "another slot cannot take local controls or return the observer");
    }
    static void Host() {
        var c=new Client(); c.IsClient=false;
        var e=new DrillRoomEvent {Operation=Op.ParticipantEnter,Participant=c.participantId};
        c.ApplyDrillParticipant(e,c.room);
        Audio(0,0,"host native loop not doubled");
        c.room.RemoteRequested=true;
        c.ApplyDrillParticipant(e,c.room);
        Check(AkSoundEngine.starts==1,"remote request on host without wire flags");
        Audio(1,0,"host local manual loop");
        e.Operation=Op.ParticipantReturn; c.ApplyDrillParticipant(e,c.room);
        Audio(1,0,"native host owns stop");
    }
    static void Warm(bool bound) {
        var c=new Client(Op.Fallback,bound ? new Chest{id=42}:null);
        byte[][] packets={c.Packet(Op.ParticipantEnter,Locked),c.Packet(Op.ChestState,Open),
            c.Packet(Op.ParticipantReturn,Open),c.Packet(Op.ParticipantRestore,Locked,Inside),
            c.Packet(Op.ParticipantRestore,Locked,State.Entered)};
        var allocated=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
            typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes));
        long before=0;
        for (int i=-256;i<8192;i++) {
            if (i==0) {AkSoundEngine.Reset(); before=allocated();}
            Time.unscaledTime+=0.5f;
            for (int j=0;j<packets.Length;j++) c.Step(packets[j]);
        }
        long delta=allocated()-before;
        Console.WriteLine("bound={0} iterations=8192 prebuiltPackets=40960 allocatedBytes={1}",bound,delta);
        Check(delta==0,"warm allocations");
        Audio(16384,16384,"two balanced loops per iteration");
        Check(AkSoundEngine.idStops==0,"no fallback after successful named stops");
    }
    static void Case(string name,Action test) {
        try {test(); Console.WriteLine("{0} PASS",name);}
        catch(Exception ex) {failures++; Console.WriteLine("{0} FAIL: {1}",name,ex.Message);}
    }
    public static int Run() {
        Check(WireProtocol.Revision==255,"e1154440 wire");
        Case("Late enter",delegate{Late(Op.Duplicate,false);});
        Case("Late restore",delegate{Late(Op.Fallback,true);});
        Case("Locked return",delegate{Exit(false);});
        Case("Locked restore out",delegate{Exit(true);});
        Case("Bound",delegate{Bound(false);});
        Case("Already unlocked entity",delegate{Bound(true);});
        Case("Ownership",Ownership);
        Case("Identity and distinct enters",Identity);
        Case("Missing manager",delegate{LostEmitter(false,true);});
        Case("Missing emitter",delegate{LostEmitter(false);});
        Case("Replaced emitter",delegate{LostEmitter(true);});
        Case("Failed posts",FailedPosts);
        Case("Gun Soul reset and restore",GunSoul);
        Case("Teardown",Teardown);
        Case("Return controls",ReturnControls);
        Case("Host",Host);
        Case("Missing warm",delegate{Warm(false);});
        Case("Bound warm",delegate{Warm(true);});
        Console.WriteLine("R24C checks={0} failures={1} wire={2} compat={3} nativeUnityExecution=false Wwise=stub",
            checks,failures,WireProtocol.Revision,WireProtocol.CompatibilityRevision);
        return failures;
    }
'@
$prefix = Slice (ReadSource 'EtgMultiplayerGunSoulReset.cs') 'public static bool NetworkGunSoulDeathPrefix(' 'private bool TryBeginGunSoulReset('
$vitals = ReadSource 'EtgMultiplayerVitals.cs'
$reset = ReadSource 'EtgMultiplayerGunSoulReset.cs'
$teleporter = ReadSource 'EtgMultiplayerTeleporterEye.cs'
$code += (Slice $vitals 'private sealed class LocalRecoveryVitalsCore' 'public void SampleGhostSpeed(') +
    (Slice $vitals 'public bool TryBeginGunSoulWait(' 'public void ClearGunSoulWait()') + '}'
$code += (Slice $reset 'private sealed class GunSoulBonfireRecoveryCore' 'public void ObserveActivation(') + '}'
$code += Slice $rooms 'internal sealed class DrillRoomSentSequenceCore' 'public partial class EtgMultiplayerPlugin'
$code = $code.Replace('ClientJournalRestore pendingTeleporterJournalPosition;',
    (Slice $teleporter 'private readonly DeferredTeleporterJournalPositionCore' 'internal void DeferCompleted(') + '}' +
    'class ClientJournalRestore { public Snapshot snapshot; public TeleporterPositionTicket teleporterTicket; public ClientJournalRestore(TeleporterPositionTicket ticket){teleporterTicket=ticket;snapshot=new Snapshot{position=ticket.snapshot.position};} }')
$code += $prefix.Replace('EtgMultiplayerPlugin plugin', 'Client plugin').Replace('public static bool NetworkGunSoulDeathPrefix', 'private static bool NetworkGunSoulDeathPrefix')
$code += Slice $rooms 'private sealed class DrillTransitionContext' 'private sealed class DrillTransitionIterator'
$code += Slice $rooms 'private static readonly MethodInfo DrillExpandRoom' 'private void InstallDrillRoomHooks('
$code += Slice $rooms 'private void HandleDrillRoomEvent(' 'private void BeginDrillRoomReplay('
$code += Slice $rooms 'private bool DrillRoomRecoveryActive(' 'static partial void OnDrillObstacleReinitialized('
$code += Slice $participants 'private sealed class DrillParticipant' 'public static bool DrillChestInteractPrefix('
$code += Slice $participants 'private void ApplyDrillParticipant(' 'public static float DrillParticipantsDistance('
$code += Slice (ReadSource 'EtgMultiplayerRooms.cs') 'private static int NetworkRoomKey(' '// 0 = no remote seal observed'
$code += Slice (ReadSource 'EtgMultiplayerFloors.cs') '[System.Runtime.InteropServices.StructLayout(' 'partial void CheckClientPlayerReadyForFloorLoad('
$code += '}}'

. (Join-Path $PSScriptRoot '../Session/test_track_q3_sites.ps1') -ProjectionOnly
$requestUnit = 'using Chest = Drill.Chest; using PaydayDrillItem = Drill.PaydayDrillItem;' + [char]10 + (ReadSource 'EtgMultiplayerDrillRequestCore.cs')
$assembly = New-DrillAssembly @($code,[IO.File]::ReadAllText($wire),$requestUnit)
$type = $assembly.GetType('Drill.Client',$true)
if ($type::Run() -ne 0) { throw 'R24C failed' }
