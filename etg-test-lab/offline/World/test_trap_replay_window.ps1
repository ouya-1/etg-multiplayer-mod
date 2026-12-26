#requires -Version 7
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../../..").Path
. "$root/tools/test_input_index.ps1"
$sources = foreach ($unit in 'Environment','EnvironmentRequests','EnvironmentReplayViews','EnvironmentSceneObjects','TrapAndFuseRules') {
    $path = "World/EtgMultiplayer$unit.cs"
    @{Path=$path;Text=[IO.File]::ReadAllText("$root/src/$path")}
}
$index = New-TestInputIndex -VirtualSource ($sources + @{Path='Unity.cs';Text='namespace UnityEngine { public class Component {} } public class MineCartSwitch {}'})
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$members = foreach ($name in 'DeferEnvironmentReplay','DrainEnvironmentReplays','ClearPendingEnvironmentReplay',
    'EnvironmentReplayEpisodeExhausted','EnvironmentReplayEpisodeClear','DiscardExpiredTrapReplay','ApplyMineCartSwitchRoomState') {
    (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $name).Source
}
foreach ($name in 'EnvironmentReplayRetrySeconds','EnvironmentTerminalReplayRetrySeconds','EnvironmentReplayAttemptWindowSeconds',
    'EnvironmentSnapshotReplayMaxBackoffSeconds','EnvironmentReplayMaxAttempts','EnvironmentReplayGiveUpLogCap',
    'EnvironmentIndexCapacity','EnvironmentFlipDirectionOffset','EnvironmentTrap') {
    $members += (Get-TestMember -Index $index -TypeName $plugin -Kind Field -Name $name).Source
}
foreach ($name in 'ClassifyBasicTrapReplayState','TryDecodeMineCartSwitchDirection','TryDecodeBrazierAction',
    'TryDecodeBabyDragunJailAction','TryDecodeInvisibleBridgeGeneration') {
    $members += (Get-TestMember -Index $index -TypeName 'EtgMultiplayer.TrapAndFuseRules' -Kind Method -Name $name).Source
}
foreach ($name in 'GungeonEggActionHatch','BabyDragunActionBase','BabyDragunActionReleased','InvisibleBridgeActionBase','InvisibleBridgeGenMod',
    'BrazierActionFlipNorth','BrazierActionFlipEast','BrazierActionFlipSouth','BrazierActionFlipWest','BrazierActionBreak') {
    $members += (Get-TestMember -Index $index -TypeName 'EtgMultiplayer.TrapAndFuseRules' -Kind Field -Name $name).Source
}
$dispatch = (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name TryReplayEnvironmentState).Node
$trap = $dispatch.Body.Statements | Where-Object { [string]$_.Condition -eq 'kind == EnvironmentTrap' }
$code = @'
using System;
using System.Collections.Generic;
public class TrapReplay {
    static class Time {public static float unscaledTime;}
    struct Vector2 {public Vector2(float left,float top){}}
    static class BraveTime { public static float ScaledTimeSinceStartup { get { return Time.unscaledTime; } } }
    class EnvironmentState {public int snapshotReplayCycles; public float replayOnSnapshotAt; public float? flamePipeEndsAt;}
    class Store {
        public int depth;
        public Store replayQueue {get{return this;}}
        public void BeginTrapReplay(){depth++;}
        public void EndTrapReplay(){depth--;}
        public Dictionary<int,EnvironmentState> environmentStates=new Dictionary<int,EnvironmentState>();
        public Dictionary<int,byte[]> pendingEnvironmentReplays=new Dictionary<int,byte[]>();
        public Dictionary<int,float> pendingEnvironmentReplayFirstAt=new Dictionary<int,float>(),
            pendingEnvironmentReplayAt=new Dictionary<int,float>(),pendingEnvironmentReplayDeferredAt=new Dictionary<int,float>();
        public Dictionary<int,int> pendingEnvironmentReplayAttempts=new Dictionary<int,int>(),pendingEnvironmentReplayFloor=new Dictionary<int,int>();
        public Dictionary<int,uint> pendingEnvironmentReplayEpoch=new Dictionary<int,uint>();
        public int environmentReplaysDeferred,environmentReplaysPendingMax,environmentReplaysStale,environmentReplaysGaveUp,environmentReplaysGiveUpLogged;
    }
    Store environmentState=new Store();
    const byte EnvironmentChest=5,EnvironmentTableSpawn=4,EnvironmentMajor=2,EnvironmentPedestal=8,
        EnvironmentTriggered=5,EnvironmentSpawned=2,EnvironmentOpened=3,EnvironmentAlive=0,EnvironmentBroken=1,EnvironmentChestCarried=8,EnvironmentChestMimicTransformed=9;
    uint sessionEpoch=1;
    int myFloor=1,receipts,crushes;
    bool awake,persistent,door;
    System.Diagnostics.Stopwatch profileClock=new System.Diagnostics.Stopwatch();
    double ProfileSeconds(long ticks){return 0;}
    void PerfDeferredWork(double elapsed,string name){} void LogBoth(string text){}
    bool ClientRecoveryEnvironmentHeld(){return false;}
    bool IsColumnTerminalStatus(byte kind,byte status){return false;}
    bool TryReplayBossRewardChestBirth(int id){throw new Exception();}
    bool TrySpawnFoldingTable(EnvironmentState state){throw new Exception();}
    bool TryReplayChestOpen(int id,Vector2 point){throw new Exception();}
    bool TryReplayMajorHitPoints(int id,Vector2 point,float hp){throw new Exception();}
    void ConfirmEnvironmentApplied(byte[] packet){receipts++;}
    class BasicTrapController {
        public enum TriggerMethod { Timer, Other }
        public TriggerMethod triggerMethod=TriggerMethod.Timer;
        public int triggers;
        public Action onTrigger;
        public void Trigger(){triggers++;if(onTrigger!=null)onTrigger();}
    }
    class ProjectileTrapController : BasicTrapController {}
    class HangingObjectController {}
    class ForgeCrushDoorController {}
    class PathMover {
        public int writes;
        public bool alternate;
        public bool IsUsingAlternateTargets { set { alternate=value; writes++; } }
    }
    class RoomHandler {
        public List<PathMover> movers=new List<PathMover>();
        public List<T> GetComponentsInRoom<T>() { return (List<T>)(object)movers; }
    }
    class MineCartSwitch {
        public RoomHandler room=new RoomHandler();
        public RoomHandler GetAbsoluteParentRoom() { return room; }
    }
    MineCartSwitch mineSwitch=new MineCartSwitch();
    class GungeonEggItem {public int hatches;}
    GungeonEggItem egg;
    GungeonEggItem FindGungeonEgg(int id,Vector2 point){return egg;}
    bool TryReplayGungeonEggHatch(GungeonEggItem found){found.hatches++;return true;}
    class BabyDragunJailController {}
    class InvisibleBridgeMaker {}
    BabyDragunJailController FindBabyDragunJail(int id,Vector2 point){return null;}
    InvisibleBridgeMaker FindInvisibleBridge(int id,Vector2 point){return null;}
    bool ApplyBabyDragunJailState(BabyDragunJailController jail,int eaten,bool released){throw new Exception();}
    bool ApplyClientInvisibleBridge(InvisibleBridgeMaker bridge,int id,int generation){throw new Exception();}
    ProjectileTrapController target=new ProjectileTrapController(),replayingModuleTrap;
    uint replayingModuleHash;
    float trapIndexRefreshAt;
    System.Reflection.FieldInfo ChallengeTrapPhase=null;
    System.Reflection.MethodInfo ChallengeTrapSetState=null;
    BasicTrapController FindTrap(int id,Vector2 point){
        trapIndexRefreshAt=Time.unscaledTime;
        return awake && !persistent && !door ? target : null;
    }
    HangingObjectController hanging;
    int falls;
    HangingObjectController FindHanging(int id,Vector2 point){return hanging;}
    bool CallHangingFall(HangingObjectController found){falls++;return true;}
    void EnvironmentLogThrottled(string channel,string message){}
    ForgeCrushDoorController FindCrushDoor(int id,Vector2 point,float refresh){return door ? new ForgeCrushDoorController() : null;}
    bool TryStartCrushDoor(ForgeCrushDoorController found){crushes++;return true;}
    MineCartSwitch FindMineCartSwitch(int id,Vector2 point,float refresh){
        return persistent && refresh!=trapIndexRefreshAt ? mineSwitch : null;
    }
    class Body {public bool enabled=true;}
    class BrazierController {public Body specRigidbody=new Body();}
    class ForgeFlamePipeController {
        public int id,bursts;
        public float? remaining;
    }
    class PipeIndex {
        public ForgeFlamePipeController pipe;
        public ForgeFlamePipeController FindExact(int id,Vector2 point,bool active){
            return pipe!=null && pipe.id==id ? pipe : null;
        }
    }
    PipeIndex cachedFlamePipes=new PipeIndex();
    class AlarmMushroom {}
    class SimpleSecretRoomTrigger {}
    class InteractableDoorController {}
    class ComplexSecretRoomTrigger {}
    BrazierController brazierTarget;
    SimpleSecretRoomTrigger nearby;
    int flips,breaks,opened;
    BrazierController FindBrazier(int id,Vector2 point,float refresh){return brazierTarget;}
    bool ApplyBrazierFlip(BrazierController found,Vector2 direction,bool publish){flips++;return !publish;}
    bool ApplyBrazierBreak(BrazierController found){breaks++;return true;}
    ForgeFlamePipeController FindFlamePipe(int id,Vector2 point,float refresh){
        return refresh!=trapIndexRefreshAt ? cachedFlamePipes.pipe : cachedFlamePipes.FindExact(id,point,true);
    }
    bool TryBurstFlamePipe(ForgeFlamePipeController found,float? remaining=null){
        if(found==null) return false;
        found.bursts++;
        found.remaining=remaining;
        return true;
    }
    AlarmMushroom FindAlarmMushroom(int id,Vector2 point,float refresh){return null;}
    bool TryReplayAlarmMushroomVisuals(AlarmMushroom found){throw new Exception();}
    SimpleSecretRoomTrigger FindSimpleSecretSwitch(int id,Vector2 point){return nearby;}
    bool ApplySimpleSecretSwitch(SimpleSecretRoomTrigger found){opened++;return true;}
    InteractableDoorController FindInteractableDoor(int id,Vector2 point){return null;}
    bool ApplyInteractableDoor(InteractableDoorController found){throw new Exception();}
    ComplexSecretRoomTrigger FindComplexSecretTrigger(int id,Vector2 point){return null;}
    bool ApplyComplexSecretTrigger(ComplexSecretRoomTrigger found){throw new Exception();}
    bool TryReplayEnvironmentState(byte[] packet){
        int id=BitConverter.ToInt32(packet,8);
        var position=new Vector2(0,0);
'@ + $trap.Statement.ToString() + @'
    }
'@ + ($members -join "`n") + @'
    byte[] packet=new byte[40];
    void Revision(byte action=0){
        ClearPendingEnvironmentReplay(7);
        environmentState.environmentStates[7]=new EnvironmentState();
        packet[8]=7;packet[24]=EnvironmentTriggered;packet[25]=EnvironmentTrap;packet[EnvironmentFlipDirectionOffset]=persistent ? (byte)2 : action;
        DeferEnvironmentReplay(7,packet);
    }
    void Drain(float after){Time.unscaledTime+=after;DrainEnvironmentReplays(1);}
    void Check(bool result,string name){if(!result)throw new Exception(name);}
    void Cases(){
        Revision();for(int attempt=1;attempt<8;attempt++)Drain(.25f);
        awake=true;Drain(5f);
        Check(target.triggers==0 && receipts==0 && environmentState.pendingEnvironmentReplays.Count==0,"exhausted attack must retire without ACK");
        Revision();Drain(.25f);Check(target.triggers==1 && receipts==1,"new revision applies");
        Revision();Drain(2f);Check(target.triggers==1 && receipts==1,"time boundary independent of attempt count");
        Revision();awake=false;for(int attempt=1;attempt<8;attempt++)Drain(.25f);Drain(5f);
        Check(environmentState.environmentStates[7].snapshotReplayCycles==1,"unresolved episode");
        Drain(5f);DeferEnvironmentReplay(7,packet);awake=true;Drain(.25f);
        Check(target.triggers==1 && receipts==1,"same revision cannot renew expired attack");
        door=true;Revision();Drain(2f);Check(crushes==0 && receipts==1,"expired door stays idle");
        Revision();Drain(.25f);Check(crushes==1 && receipts==2,"timely door fires");
        var mover=new PathMover();
        mineSwitch.room.movers.Add(mover);
        door=false;persistent=true;Revision();Drain(7f);Check(mover.writes==1 && mover.alternate && receipts==3,"persistent switch sees original refresh time");
        Revision();myFloor++;Drain(.25f);Revision();sessionEpoch++;Drain(.25f);
        Check(mover.writes==1 && receipts==3 && environmentState.environmentReplaysStale==6,"floor and session isolation");
        persistent=false;Revision(GungeonEggActionHatch);Drain(.25f);
        Check(receipts==3 && target.triggers==1 && environmentState.pendingEnvironmentReplays.ContainsKey(7),"missing egg stays pending without ACK");
        egg=new GungeonEggItem();Drain(.25f);Drain(.25f);
        Check(egg.hatches==1 && receipts==4 && target.triggers==1 && environmentState.pendingEnvironmentReplays.Count==0,"egg retry hatches and ACKs once");
        foreach(byte action in new byte[]{BabyDragunActionReleased,InvisibleBridgeActionBase}){
            Revision(action);Drain(.25f);
            Check(receipts==4 && target.triggers==1 && environmentState.pendingEnvironmentReplays.ContainsKey(7),"jail and bridge must wait for their own target");
        }
        Check(environmentState.depth==0 && replayingModuleTrap==null && replayingModuleHash==0,"native scope restored");
    }
    void CheckAction(byte action){
        nearby=new SimpleSecretRoomTrigger();
        door=action==1 || action==BrazierActionBreak;
        Revision(action);
        Drain(.25f);
        Console.WriteLine("action={0} crush={1} secret={2} ACK={3} pending={4}",
            action,crushes,opened,receipts,environmentState.pendingEnvironmentReplays.Count);
        Check(crushes==0 && opened==0 && receipts==0 && environmentState.pendingEnvironmentReplays.ContainsKey(7),
            "dedicated action must wait for its own target");
        persistent=action==1 || action==2;
        if(persistent){
            var movers=mineSwitch.room.movers;
            Drain(.25f);
            Console.WriteLine("switch action={0} empty room ACK={1} pending={2}",
                action,receipts,environmentState.pendingEnvironmentReplays.Count);
            Check(receipts==0 && environmentState.pendingEnvironmentReplays.ContainsKey(7),"empty room must wait for track movers");
            movers.Add(null);
            Drain(.25f);
            Check(receipts==0 && environmentState.pendingEnvironmentReplays.ContainsKey(7),"missing movers cannot apply a branch");
            movers.Add(new PathMover { alternate=action!=2 });
            movers.Add(new PathMover { alternate=action!=2 });
        } else brazierTarget=new BrazierController();
        Drain(.25f);
        Drain(.25f);
        Check(receipts==1 && crushes==0 && opened==0 && environmentState.pendingEnvironmentReplays.Count==0,
            "successful retry acknowledges once without triggering a neighbor");
        if(persistent){
            foreach(var mover in mineSwitch.room.movers)
                if(mover!=null) Check(mover.writes==1 && mover.alternate==(action==2),"apply requested branch once per mover");
        } else Check(flips+breaks==1 && (breaks==1)==(action==BrazierActionBreak),"apply requested brazier action");
        Check(environmentState.depth==0,"restore trap scope after retry");
    }
    void CheckLocalBrazierBreak(){
        brazierTarget=new BrazierController();
        Revision(BrazierActionFlipEast);
        // A local roll breaks the brazier before the queued host flip is drained.
        brazierTarget.specRigidbody.enabled=false;
        Drain(.25f);
        Drain(.25f);
        Console.WriteLine("locally broken brazier flips={0} ACK={1} pending={2}",
            flips,receipts,environmentState.pendingEnvironmentReplays.Count);
        Check(flips==0 && receipts==1 && environmentState.pendingEnvironmentReplays.Count==0,
            "a local break supersedes the queued flip without retrying it");
        Revision(BrazierActionBreak);
        Drain(.25f);
        Check(breaks==1 && receipts==2 && environmentState.depth==0,"authoritative break still resolves");
    }
    static void CheckPipeRouting(){
        var marked=new TrapReplay { door=true };
        marked.packet[27]=1;
        marked.Revision();
        marked.environmentState.environmentStates[7].flamePipeEndsAt=Time.unscaledTime+2f;
        marked.Drain(.25f);

        var ordinary=new TrapReplay();
        var neighbor=ordinary.cachedFlamePipes.pipe=new ForgeFlamePipeController { id=42 };
        ordinary.Revision();
        ordinary.Drain(.25f);
        Console.WriteLine("pipe missing: crush={0} ACK={1} pending={2}; ordinary missing: bursts={3} ACK={4} pending={5}",
            marked.crushes,marked.receipts,marked.environmentState.pendingEnvironmentReplays.Count,
            neighbor.bursts,ordinary.receipts,ordinary.environmentState.pendingEnvironmentReplays.Count);
        marked.Check(marked.crushes==0 && marked.receipts==0 && marked.environmentState.pendingEnvironmentReplays.ContainsKey(7),
            "missing pipe must not start a nearby crush door or acknowledge");
        ordinary.Check(neighbor.bursts==0 && ordinary.receipts==0 && ordinary.environmentState.pendingEnvironmentReplays.ContainsKey(7),
            "ordinary replay must not burst a nearby pipe or acknowledge");

        var pipe=marked.cachedFlamePipes.pipe=new ForgeFlamePipeController { id=7 };
        marked.Drain(.25f);
        marked.Drain(.25f);
        marked.Check(marked.crushes==0 && pipe.bursts==1 && pipe.remaining==1.25f && marked.receipts==1,
            "retry applies only the remaining duration to the pipe once");
        ordinary.door=true;
        ordinary.Drain(.25f);
        ordinary.Drain(.25f);
        ordinary.Check(ordinary.crushes==1 && ordinary.receipts==1 && neighbor.bursts==0,
            "ordinary retry reaches its door once without bursting the pipe");

        var legacy=new TrapReplay();
        var exact=legacy.cachedFlamePipes.pipe=new ForgeFlamePipeController { id=7 };
        legacy.Revision();
        legacy.Drain(.25f);
        legacy.Check(exact.bursts==1 && !exact.remaining.HasValue && legacy.receipts==1,"legacy exact pipe keeps native duration");
    }
    void CheckModuleRouting(){
        const uint shot=0x01234567u;
        door=true;
        BitConverter.GetBytes(shot).CopyTo(packet,36);
        Revision();
        Drain(.25f);
        Console.WriteLine("module missing: crush={0} ACK={1} pending={2}",
            crushes,receipts,environmentState.pendingEnvironmentReplays.Count);
        Check(crushes==0 && receipts==0 && environmentState.pendingEnvironmentReplays.ContainsKey(7),
            "missing module must not trigger a nearby door or acknowledge");
        door=false;
        awake=true;
        Drain(.25f);
        Check(target.triggers==0 && receipts==0 && environmentState.pendingEnvironmentReplays.ContainsKey(7),
            "timer trap cannot consume a non-timer module shot");
        target.triggerMethod=BasicTrapController.TriggerMethod.Other;
        target.onTrigger=delegate {
            Check(replayingModuleTrap==target && replayingModuleHash==shot,"replay carries the original module shot");
        };
        Drain(.25f);
        Drain(.25f);
        Check(target.triggers==1 && receipts==1 && environmentState.pendingEnvironmentReplays.Count==0,
            "resolved module triggers and acknowledges once");
        Check(environmentState.depth==0 && replayingModuleTrap==null && replayingModuleHash==0,"module replay scope restored");
        Revision();
        Drain(2f);
        Check(target.triggers==1 && receipts==1 && environmentState.pendingEnvironmentReplays.Count==0,
            "expired module replay retires without firing or acknowledging");
    }
    public static void Run(){
        new TrapReplay().Cases();
        new TrapReplay().CheckModuleRouting();
        new TrapReplay().CheckLocalBrazierBreak();
        CheckPipeRouting();
        foreach(byte action in new byte[]{1,2,11,12,13,14,15}) new TrapReplay().CheckAction(action);
        var indexed=new TrapReplay { hanging=new HangingObjectController() };
        indexed.Revision(1);
        indexed.Drain(.25f);
        indexed.Check(indexed.falls==1 && indexed.receipts==1,"exact hanging object keeps its trigger index");
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[TrapReplay]::Run()
'PASS deferred trap replay: expiry, revision, snapshot, switch and brazier retries, hanging index, floor/session isolation (offline)'
