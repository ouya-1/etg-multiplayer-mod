#requires -Version 7.0
# Compile the host dispatch, timer, Abbey/Stairs/SellPit scans, and reset wiring with game stand-ins.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$sourceFiles = @(Get-EtgmSourceFile (Join-Path $PSScriptRoot '../../../src'))
function Read-Unit([string]$unit) {
    $leaf = "EtgMultiplayer$unit.cs"
    $found = @($sourceFiles | Where-Object Name -eq $leaf)
    if ($found.Count -ne 1) { throw "Expected one $leaf in src, found $($found.Count)" }
    [IO.File]::ReadAllText($found[0].FullName)
}
$mastery = Read-Unit MasteryHiddenFloor
$achievements = Read-Unit MasteryAchievements
$entries = Read-Unit HiddenFloorEntries
$rules = Read-Unit MasteryHiddenFloorRules
$helper = Read-Unit HiddenFloorEntryDwell
function Extract($source, $pattern) {
    $matches = [regex]::Matches($source, $pattern)
    if ($matches.Count -ne 1) { throw "Expected one source match: $pattern" }
    $matches[0].Value
}
function Member($source, $name) {
    Extract $source "(?ms)^        (?:public|private) [^;{}\r\n]* $name\([^;{}]*\)\s*\{.*?^        \}"
}
$portMembers = foreach ($port in [regex]::Matches($mastery, '(?ms)^        void IMasteryWorldResetPort\.(\w+)\(\)\s*\{.*?^        \}')) {
    if ($port.Groups[1].Value -cin @('ClearSleepingGunslingCache','ClearNpcGunslingCache')) { $port.Value }
    else { "void IMasteryWorldResetPort.$($port.Groups[1].Value)() { throw new System.NotSupportedException(); }" }
}
$edges = @(
    Extract $mastery '(?m)^        private readonly HiddenFloorEntryDwell hiddenFloorEntryDwell = [^;]+;'
    Member $achievements ClearMasteryTemplates
    $portMembers
    Extract (Read-Unit BulletClearTargetScopes) '(?m)^        private static readonly HashSet<object> ownedClientBlinkIterators = [^;]+;'
    Extract $achievements '(?m)^        private readonly MasteryItemCreditLedger masteryItemCredits = new MasteryItemCreditLedger\(\);'
    Member $mastery TickMasteryAndHiddenFloor
    Member $entries TickHiddenFloorForLivingRemotes
    Member (Read-Unit SellPresentation) PublishSellPitState
    (Extract $entries '(?ms)^        private void TickRemoteHiddenFloorEntries\(.*?(?=^            for \(int i = 0; i < hiddenFloorCache\.HellDragZones\.Length)') + '        }'
    (Extract $mastery '(?ms)^        private void ClearMasteryAndHiddenFloorState\(.*?(?=^            MasteryWorldReset\.ClearMasteryWorldRequestsAndMimics\(this\);)') + '        }'
) -join [Environment]::NewLine
$gates = @(
    Member $rules CanHostTriggerHiddenFloorTransition
    Member $rules ShouldTriggerRemoteStairsEntry
    Member $rules ShouldTriggerRemotePitEntry
) -join [Environment]::NewLine
$code = @"
$(Read-Unit MagazineRackReplayFloorCore)
$(Read-Unit MasteryCombatReset)
$(Read-Unit MasteryWorldReset)
namespace EtgMultiplayer {
using System;
using System.Collections.Generic;
using CrestDoorController = EtgMultiplayer.Stage25Dwell.Entry;
using SecretFloorInteractableController = EtgMultiplayer.Stage25Dwell.Entry;
using SellCellController = EtgMultiplayer.Stage25Dwell.Entry;
public sealed class Stage25Dwell : IMasteryWorldResetPort {
    static class MasteryHiddenFloorRules {
$gates
    }
$edges
    const int MaxPeers=3, hostFloorCounter=1;
    $(Extract $mastery '(?m)^        private readonly HiddenFloorTransitionWitnessCore hiddenFloorWitness = [^;]+;')
    bool hostFloorLoading;
    bool HadLivingRemote { get { return (bool)typeof(HiddenFloorTransitionWitnessCore)
        .GetField("hiddenFloorHadLivingRemote",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(hiddenFloorWitness); } }
    bool settlementPending, settlementFinalized, HostResumeRosterPending, hostContinuationPending;
    object hostCheckpointBarrier;
    bool sessionStarted=true, hosting=true, IsClient=false;
    sealed class WaitState { public byte Slot; }
    readonly WaitState reconnectWait=new WaitState();
    Stage25Dwell activeEffectsState { get { return this; } }
    int activeItemFairyGrants=0;
    void CompleteFairyCapture(object target){}
    void TickClientBleed(float now){}
    void TickBossFlawlessTracking(Dungeon dungeon){}
    void TickRemoteYellowChamberCharmed(){}
    void ReconcileRemoteGlobalStatPassivesOnHost(){}
    readonly HashSet<int> bossFlawlessRooms=new HashSet<int>(), bossFlawlessEligibilityByRoom=new HashSet<int>(),
        masteryTemplateEligibility=new HashSet<int>(), masteryTemplateTokens=new HashSet<int>();
    int CreditCount(string field) {
        return ((HashSet<int>)typeof(MasteryItemCreditLedger).GetField(field,
            System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(masteryItemCredits)).Count;
    }
    object sleepingGunslingCacheDungeon=new object(), sleepingGunslingCache=new object();
    float sleepingGunslingNextEmptyScanAt=1f;
    int gunCacheClears;
    void ClearGunslingNpcCache(){gunCacheClears++;}
    void LogBoth(string value){}
    static class Time {public static float unscaledTime=1f, unscaledDeltaTime;}
    static class GlobalDungeonData {public enum ValidTilesets {CASTLE,CATACOMBGEON,CATHEDRALGEON}}
    class Dungeon {public Tiles tileIndices=new Tiles(); public object data=new object();}
    class Tiles {public GlobalDungeonData.ValidTilesets tilesetId=GlobalDungeonData.ValidTilesets.CATACOMBGEON;}
    class GameManager {
        public static GameManager Instance;
        public static bool HasInstance { get { return Instance!=null; } }
        public readonly Dungeon Dungeon=new Dungeon();
        public bool IsLoadingLevel=false, IsFoyer=false;
        public string Loaded;
        public int saves, loads;
        public static void DoMidgameSave(GlobalDungeonData.ValidTilesets tiles){Instance.saves++;}
        public void DelayedLoadCustomLevel(float delay,string level){Loaded=level;loads++;}
    }
    class Pixelator {
        public static readonly Pixelator Instance=new Pixelator();
        public void FadeToBlack(float delay,bool pause=false,float start=0f){}
    }
    public struct Vector2 {
        public float x,y;
        public float sqrMagnitude {get{return x*x+y*y;}}
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2{x=a.x-b.x,y=a.y-b.y};}
    }
    public struct Vector3 {
        public float x,y;
        public static explicit operator Vector2(Vector3 a){return new Vector2{x=a.x,y=a.y};}
    }
    public class Scene {public bool IsValid(){return true;}}
    public class Obj {public Scene scene=new Scene();}
    public class Transform {public Vector3 position=new Vector3();}
    public class Body {public Vector2 UnitCenter=new Vector2();}
    public class Sprite {public Sprite CurrentSprite=null; public string name="broken";}
    public class Entry {
        public Obj gameObject=new Obj();
        public Transform transform=new Transform();
        public Body specRigidbody=null;
        public bool exploded=true;
        public bool IsResourcefulRatPit=false;
        public Sprite CellTopSprite=null;
        public string targetLevelName="secret",ExplodedSellSpriteName="broken";
    }
    class FsmBool {public bool Value=false;}
    class Probe {
        public object GetValue(Entry e){return this!=MasterySellExplodedField || e.exploded;}
        public object Invoke(Entry e,object[] args){return true;}
        public void SetValue(Entry e,object value){}
    }
    static readonly Probe MasteryCrestOpenField=new Probe(),MasterySecretValidMethod=new Probe(),
        MasterySecretOpenedField=new Probe(),MasterySellExplodedField=new Probe(),
        MasteryCrestCryoField=null,MasterySecretCryoField=null,MasterySecretLoadingField=null,
        MasterySellWidthMethod=null,MasterySellHeightMethod=null;
    class Cache {
        public Entry[] CrestDoors=new Entry[0],SecretInteractables=new Entry[0],SellCells=new Entry[0];
        public int trace;
        public void RefreshIfNeeded(Dungeon d,int floor,float now,bool force){trace=trace*10+1;}
        public void Clear(){trace=0;}
    }
    readonly Cache hiddenFloorCache=new Cache();
    const byte EnvironmentSellPit=16, EnvironmentTriggered=5;
    const float PeerTimeout=10;
    class EnvironmentState {
        public int id; public byte kind; public Vector3 position;
        public uint revision; public float hitPoints; public bool terminalTrigger;
    }
    class Journal {
        public readonly Dictionary<int,EnvironmentState> environmentStates=new Dictionary<int,EnvironmentState>();
        public readonly List<float> stages=new List<float>();
        public void QueueSellPitStage(EnvironmentState state,float timeout){
            Check(state.terminalTrigger && state.revision==stages.Count+1,"contiguous sell revisions");
            stages.Add(state.hitPoints);
        }
    }
    readonly Journal environmentState=new Journal();
    Journal SellDelivery { get {return environmentState;} }
    int publications;
    int EnvironmentId(byte kind,Entry seller){
        Check(kind==EnvironmentSellPit && seller==hiddenFloorCache.SellCells[0],"sell cell identity");
        return 17;
    }
    void PublishEnvironmentState(EnvironmentState state,byte status){
        Check(status==EnvironmentTriggered && state==environmentState.environmentStates[17],"published sell state");
        publications++;
    }
    void WakeOccupiedHiddenFloorRooms(Dungeon d){hiddenFloorCache.trace=hiddenFloorCache.trace*10+2;}
    class Peer {public Vector2 netPos;}
    class PlayerVitals {public int flags;}
    readonly Peer[] peers=new Peer[MaxPeers+1];
    readonly Dictionary<int,PlayerVitals> playerVitals=new Dictionary<int,PlayerVitals>();
    readonly GameManager gm=new GameManager();
    bool TryLivingRemotePos(int slot,out Peer p){p=peers[slot];return p!=null;}
    void Put(int slot,bool falling){peers[slot]=new Peer{netPos=new Vector2{x=1f}};playerVitals[slot]=new PlayerVitals{flags=falling?2:0};}
    void Tick(float dt){
        GameManager.Instance=gm;
        Time.unscaledDeltaTime=dt;
        TickMasteryAndHiddenFloor();
    }
    static int checks;
    static void Check(bool ok,string test){if(!ok)throw new Exception(test); checks++;}
    static Stage25Dwell Setup(int category,bool falling,int copies=1) {
        Stage25Dwell f=new Stage25Dwell();f.Put(1,falling);
        Entry[] entries=new Entry[copies];
        for(int i=0;i<copies;i++)entries[i]=new Entry{IsResourcefulRatPit=category==2};
        if(category==0)f.hiddenFloorCache.CrestDoors=entries;
        else if(category==3)f.hiddenFloorCache.SellCells=entries;
        else f.hiddenFloorCache.SecretInteractables=entries;
        return f;
    }
    void Prime() {hiddenFloorEntryDwell.AddAbbey(1,.2f);hiddenFloorEntryDwell.AddSecretStairs(2,.2f);hiddenFloorEntryDwell.AddSellPit(3,1f);}
    bool Empty() {
        return hiddenFloorEntryDwell.AddAbbey(1,0)==0 && hiddenFloorEntryDwell.AddSecretStairs(2,0)==0
            && hiddenFloorEntryDwell.AddSellPit(3,0)==0;
    }
    static float Heat(HiddenFloorEntryDwell h) {
        float sum=0;
        for(int i=0;i<10000;i++){
            h.ClearAll(); sum+=h.AddAbbey(1,.125f)+h.AddSecretStairs(2,.125f)+h.AddSellPit(3,.125f);
            h.ClearUnseenAbbey(2u);h.ClearUnseenSecretStairs(4u);h.ClearUnseenSellPit(8u);h.ClearSellPit(3);
        }
        return sum;
    }
    public static void Run() {
        // Slot 1 is on the stairs while the host chooses to wait for disconnected slot 2.
        Stage25Dwell abbey=Setup(0,false);
        abbey.Tick(.20f);
        abbey.reconnectWait.Slot=2;
        for(int frame=0;frame<6;frame++) abbey.Tick(.05f);

        Stage25Dwell pit=Setup(2,true);
        pit.reconnectWait.Slot=2;
        pit.Tick(0f);
        Check(abbey.gm.saves==0 && abbey.gm.loads==0 && !abbey.hiddenFloorWitness.TransitionTriggered,
            "reconnect wait: Abbey saves="+abbey.gm.saves+", loads="+abbey.gm.loads+
            ", destination="+abbey.gm.Loaded+", falling pit loads="+pit.gm.loads);
        Check(pit.gm.loads==0 && !pit.hiddenFloorWitness.TransitionTriggered,
            "reconnect wait also blocks immediate falling entry");

        abbey.reconnectWait.Slot=0;
        abbey.Tick(.24f);
        Check(abbey.gm.loads==0,"paused time does not count toward stair dwell");
        abbey.Tick(.02f);
        abbey.Tick(.5f);
        Check(abbey.gm.Loaded=="tt_cathedral" && abbey.gm.saves==1 && abbey.gm.loads==1,
            "resume preserves active dwell and triggers Abbey once");

        pit.reconnectWait.Slot=0;
        pit.Tick(0f);
        pit.Tick(0f);
        Check(pit.gm.Loaded=="secret" && pit.gm.loads==1,"fall still triggers once on resume");

        float[] durations={.45f,.45f,.25f,2f};
        string[] destinations={"tt_cathedral","secret","secret","tt_nakatomi"};
        for(int i=0;i<durations.Length;i++){
            Stage25Dwell f=Setup(i,false);
            f.Tick(durations[i]-.01f);
            Check(f.gm.Loaded==null&&f.hiddenFloorCache.trace==12,"below threshold and ordered refresh/wake: "+i);
            f=Setup(i,false);
            f.Tick(durations[i]);
            Check(f.gm.Loaded==destinations[i]&&f.hiddenFloorWitness.TransitionTriggered,"inclusive threshold: "+i);
            f=Setup(i,false,2);
            f.Tick(durations[i]/2f);
            Check(f.gm.Loaded==destinations[i],"both same-category entries add in one pass: "+i);
            f=Setup(i,false);
            f.Tick(durations[i]*.75f);f.peers[1].netPos.x=30f;f.Tick(.01f);f.Put(1,false);
            f.Tick(durations[i]*.75f);
            Check(f.gm.Loaded==null,"leaving and reentry drops earlier dwell: "+i);
            if(i>0){
                f=Setup(i,true);f.Tick(0f);
                Check(f.gm.Loaded==destinations[i],"fall triggers at zero: "+i);
            }
        }
        for(int i=0;i<durations.Length;i++){
            Stage25Dwell f=Setup(i,false);
            // Binary32 sqrMagnitude at the chosen positions is 2.56, 2.25, 2.56, or the SellPit max corner.
            Vector2 boundary=i==1?new Vector2{x=1.5f}:i==3?new Vector2{x=3f,y=3f}:new Vector2{x=1.28f,y=.96f};
            f.peers[1].netPos=boundary;f.Tick(durations[i]);
            Check(f.gm.Loaded==destinations[i],"spatial boundary is inclusive: "+i);
            f=Setup(i,false);boundary.x+=.001f;f.peers[1].netPos=boundary;f.Tick(durations[i]);
            Check(f.gm.Loaded==null,"just beyond spatial boundary does not accumulate: "+i);
        }
        Stage25Dwell separate=Setup(0,false);separate.Put(2,false);separate.Tick(.25f);
        Check(separate.gm.Loaded==null&&separate.hiddenFloorCache.trace==12
            &&separate.hiddenFloorEntryDwell.AddAbbey(1,0)==.25f&&separate.hiddenFloorEntryDwell.AddAbbey(2,0)==.25f,
            "two living slots keep independent progress and the outer pass runs once");

        Stage25Dwell two=Setup(3,false);two.Put(2,false);two.Tick(1.5f);
        two.Put(1,true);two.Tick(.25f);
        Check(two.hiddenFloorEntryDwell.AddSellPit(1,0)==0f && two.hiddenFloorEntryDwell.AddSellPit(2,0)==1.5f,
            "SellPit trigger clears only the triggering slot before returning");
        Stage25Dwell wrong=Setup(3,false);wrong.Prime();
        wrong.gm.Dungeon.tileIndices.tilesetId=GlobalDungeonData.ValidTilesets.CASTLE;wrong.Tick(3f);
        Check(wrong.gm.Loaded==null&&wrong.hiddenFloorEntryDwell.AddSellPit(3,0)==1f,"non-Catacomb pass skips SellPit entirely");

        Stage25Dwell alternate=Setup(3,false);
        Entry seller=alternate.hiddenFloorCache.SellCells[0];
        alternate.Tick(0f);
        seller.CellTopSprite=new Sprite();alternate.Tick(0f);
        seller.CellTopSprite.CurrentSprite=new Sprite{name="intact"};alternate.Tick(0f);
        seller.CellTopSprite.CurrentSprite.name="broken";seller.exploded=false;alternate.Tick(0f);
        seller.exploded=true;alternate.gm.IsLoadingLevel=true;alternate.Tick(0f);
        alternate.gm.IsLoadingLevel=false;alternate.hostCheckpointBarrier=new object();alternate.Tick(0f);
        alternate.hostCheckpointBarrier=null;alternate.peers[1]=null;alternate.Tick(0f);
        Check(alternate.publications==0 && alternate.SellDelivery.stages.Count==0,"no speculative sell terminal");
        alternate.Put(1,false);alternate.peers[1].netPos.x=20f;
        alternate.Tick(.1f);alternate.Tick(.1f);
        Check(alternate.publications==1 && alternate.SellDelivery.stages.Count==1 && alternate.SellDelivery.stages[0]==3f
            && alternate.gm.Loaded==null,"alternate opener publishes only the observed end without forcing travel");
        alternate.PublishSellPitState(seller,3);
        Check(alternate.publications==1,"late native completion does not duplicate the observed end");

        Stage25Dwell native=Setup(3,false);
        seller=native.hiddenFloorCache.SellCells[0];seller.CellTopSprite=new Sprite{CurrentSprite=new Sprite{name="intact"}};
        native.PublishSellPitState(seller,1);native.Tick(0f);
        native.PublishSellPitState(seller,2);native.Tick(0f);
        seller.CellTopSprite.CurrentSprite.name="broken";native.PublishSellPitState(seller,3);native.Tick(2f);
        Check(native.publications==3 && native.SellDelivery.stages.Count==3 && native.SellDelivery.stages[0]==1f
            && native.SellDelivery.stages[1]==2f && native.SellDelivery.stages[2]==3f && native.gm.Loaded=="tt_nakatomi",
            "native opening first preserves all three stages and normal dwell");

        Stage25Dwell gap=Setup(0,false);gap.Tick(.30f);gap.Prime();gap.peers[1]=null;gap.Tick(1f);
        Check(gap.Empty()&&!gap.HadLivingRemote,"living to none clears all and drops living flag");
        gap.Put(1,false);gap.Tick(.30f);
        Check(gap.gm.Loaded==null,"first pass after absence has no prior progress");
        gap.peers[1]=null;gap.Tick(1f);
        gap.Prime();gap.Tick(1f);Check(!gap.Empty(),"already no living remote does not clear a second time");

        for(int i=0;i<7;i++){
            Stage25Dwell f=Setup(0,false);f.Prime();
            f.hostFloorLoading=i==0;if(i==1) f.hiddenFloorWitness.MarkTransitionTriggered();f.settlementPending=i==2;
            f.settlementFinalized=i==3;f.HostResumeRosterPending=i==4;f.hostCheckpointBarrier=i==5?new object():null;
            f.hostContinuationPending=i==6;f.Tick(1f);
            Check(f.Empty()&&f.gm.Loaded==null&&f.HadLivingRemote
                && f.hiddenFloorWitness.TransitionTriggered==(i==1),"barrier clears timers only: "+i);
        }
        Stage25Dwell reset=Setup(0,false);reset.Prime();reset.hiddenFloorWitness.MarkTransitionTriggered();
        Check(reset.masteryItemCredits.TryCreditMastery(2),"seed mastery credit");
        reset.masteryItemCredits.RecordForgeCredit(3);ownedClientBlinkIterators.Add(reset);
        reset.hiddenFloorWitness.ObserveLivingRemote();reset.hiddenFloorCache.trace=12;reset.ClearMasteryTemplates();
        Check(reset.Empty()&&!reset.hiddenFloorWitness.TransitionTriggered&&reset.HadLivingRemote
            &&reset.hiddenFloorCache.trace==12,"template reset clears timers and latch only");
        Check(!reset.masteryItemCredits.TryCreditMastery(2)&&reset.masteryItemCredits.HasForgeCredit(3),
            "template cleanup leaves both floor ledgers intact");
        reset.Prime();reset.hiddenFloorWitness.MarkTransitionTriggered();reset.ClearMasteryAndHiddenFloorState();
        Check(ownedClientBlinkIterators.Count==0&&reset.CreditCount("localMasteryCreditedFloors")==0
            &&reset.CreditCount("localForgeClearCreditedFloors")==0,"full reset clears blink and both credit sets");
        Check(reset.Empty()&&!reset.hiddenFloorWitness.TransitionTriggered&&!reset.HadLivingRemote
            &&reset.hiddenFloorCache.trace==0&&reset.sleepingGunslingCache==null&&reset.sleepingGunslingCacheDungeon==null
            &&reset.sleepingGunslingNextEmptyScanAt==0f&&reset.gunCacheClears==1,"full reset also clears discovery caches");

        HiddenFloorEntryDwell h=new HiddenFloorEntryDwell(4);
        h.AddAbbey(1,1);h.AddAbbey(2,2);h.AddSecretStairs(2,3);h.AddSellPit(2,4);
        h.ClearUnseenAbbey(2u);Check(h.AddAbbey(1,0)==1&&h.AddAbbey(2,0)==0
            &&h.AddSecretStairs(2,0)==3&&h.AddSellPit(2,0)==4,"unseen clear restricted to category and slot");
        h.ClearUnseenSecretStairs(0);Check(h.AddSecretStairs(2,0)==0&&h.AddSellPit(2,0)==4,"secret clear isolation");
        h.ClearUnseenSellPit(0);Check(h.AddSellPit(2,0)==0&&h.AddAbbey(1,0)==1,"SellPit clear isolation");
        Check(new HiddenFloorEntryDwell(4).AddAbbey(1,0)==0,"instances do not share timers");
        Check(Heat(h)==3750f,"warm all helper paths");
        long before=GC.GetAllocatedBytesForCurrentThread();
        float sum=Heat(h);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Check(sum==3750f&&bytes==0,"warm helper paths are allocation free");
        Console.WriteLine("PASS Stage 2.5: {0} checks; 10000 warm passes, {1} B",checks,bytes);
    }
}
}
$helper
$(Read-Unit HiddenFloorTransitionWitnessCore)
$(Read-Unit MasteryItemReset)
"@
$type = Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+' -PassThru |
    Where-Object Name -eq 'Stage25Dwell'
$type::Run()
