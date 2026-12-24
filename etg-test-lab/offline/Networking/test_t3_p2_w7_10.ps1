#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
# No Unity, filesystem output, or shared fixture patching. Run from a fresh pwsh.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.dll)
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.CSharp.dll)
$options = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$fields = 'hiddenFloorHadLivingRemote','masteryHiddenFloorTransitionTriggered'
$matchText = 'hiddenFloorHadLivingRemote|masteryHiddenFloorTransitionTriggered|\\[uU]'
$coreName = 'HiddenFloorTransitionWitnessCore'

function Test-Ownership($root, [string]$path, $owner) {
    # Do not silently ignore a field access compiled under a different symbol.
    if ($root.ContainsDirectives) {
        foreach ($tr in $root.DescendantTrivia()) {
            if ($tr.RawKind -ne [int][SyntaxKind]::DisabledTextTrivia -or $tr.ToString() -cnotmatch $matchText) { continue }
            foreach ($t in [SyntaxFactory]::ParseTokens($tr.ToString())) {
                if ($t.RawKind -eq [int][SyntaxKind]::IdentifierToken -and $t.ValueText -cin $fields) {
                    throw "disabled witness reference: $path $($t.ValueText)"
                }
            }
        }
    }
    foreach ($t in $root.DescendantTokens()) {
        if ($t.RawKind -ne [int][SyntaxKind]::IdentifierToken -or $t.ValueText -cnotin $fields) { continue }
        $inside = $owner -and $owner.Span.Contains($t.Span)
        foreach ($p in $t.Parent.Ancestors()) {
            if ($p -is [ArgumentSyntax] -and $p.RefKindKeyword.ValueText -cin 'ref','out','in') {
                throw "escape $($p.RefKindKeyword.ValueText): $path $p"
            }
            if ($p -is [RefExpressionSyntax] -or ($p -is [PrefixUnaryExpressionSyntax] -and $p.OperatorToken.Text -ceq '&')) {
                throw "address escape: $path $p"
            }
            if (!$inside -and (($p -is [AssignmentExpressionSyntax] -and $p.Left.Span.Contains($t.Span)) -or
                    (($p -is [PrefixUnaryExpressionSyntax] -or $p -is [PostfixUnaryExpressionSyntax]) -and $p.OperatorToken.Text -cin '++','--'))) {
                throw "external write: $path $p"
            }
            if ($p -is [StatementSyntax] -or $p -is [MemberDeclarationSyntax]) { break }
        }
        # No outside read alias was needed at migration. Declarations, duplicate storage and direct reads are errors too.
        if (!$inside) { throw "external witness reference: $path $($t.ValueText)" }
    }
}

$src = (Resolve-Path (Join-Path $PSScriptRoot '../../../src')).Path
$files = @(Get-EtgmSourceFile $src)
$want = $coreName,'MasteryHiddenFloor','MasteryAchievements','MasteryHiddenFloorRules','HiddenFloorEntries','HiddenFloorEntryDwell','MasteryItemReset','MasteryCombatReset','MasteryWorldReset','MagazineRackReplayFloorCore'
$units = @{}
foreach ($f in $files) {
    $unit = $f.BaseName -creplace '^EtgMultiplayer',''
    $code = [IO.File]::ReadAllText($f.FullName)
    $tree = [CSharpSyntaxTree]::ParseText($code,$options,$f.FullName)
    foreach ($diag in $tree.GetDiagnostics()) { if ($diag.Severity -eq 'Error') { throw "$diag" } }
    $allowed = $null
    if ($unit -cin $want) { $units[$unit] = $tree.GetRoot() }
    if ($unit -ceq $coreName) {
        $cs = @($units[$unit].DescendantNodes() | Where-Object { $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $coreName })
        if ($cs.Count -ne 1 -or $cs[0].Modifiers.ToString() -cne 'internal sealed') { throw 'Missing unique sealed witness class' }
        $allowed = $cs[0]
        $core = $allowed
    }
    if ($code -cmatch $matchText) { Test-Ownership $tree.GetRoot() $f.FullName $allowed }
}
if ($units.Count -ne $want.Count) { throw 'Missing projection input' }

$backing = @(foreach ($m in $core.Members) {
    if ($m -is [FieldDeclarationSyntax]) {
        if ($m.Modifiers.ToString() -cne 'private' -or $m.Declaration.Type.ToString() -cne 'bool') { throw "Not a private instance bool: $m" }
        foreach ($v in $m.Declaration.Variables) { $v.Identifier.ValueText }
    } elseif ($m -is [PropertyDeclarationSyntax]) {
        if ($m.Type.ToString() -cne 'bool' -or $m.AccessorList.Accessors.Count -ne 1 -or $m.AccessorList.Accessors[0].Keyword.Text -cne 'get') { throw "Writable or non-scalar property: $m" }
    } elseif ($m -is [MethodDeclarationSyntax]) {
        if ($m.Modifiers.ToString() -cmatch '\bstatic\b' -or $m.ReturnType.ToString() -cnotin 'void','bool' -or $m.ParameterList.Parameters.Count -ne 0) { throw "Unexpected witness command surface: $m" }
    } else { throw "Unexpected witness member: $m" }
})
if ($backing.Count -ne 2 -or (Compare-Object $backing $fields -CaseSensitive)) { throw 'Wrong backing fields' }
$owners = @($units.MasteryHiddenFloor.DescendantNodes() | Where-Object {
    $_ -is [FieldDeclarationSyntax] -and $_.Declaration.Type.ToString() -ceq $coreName
})
if ($owners.Count -ne 1 -or $owners[0].Modifiers.ToString() -cne 'private readonly' -or
    $owners[0].Declaration.Variables.Count -ne 1 -or $owners[0].Declaration.Variables[0].Initializer.Value.Type.ToString() -cne $coreName) {
    throw 'Core must be constructed privately per plugin instance'
}

$negatives = @(
    @('external write','c.hiddenFloorHadLivingRemote = true;'),
    @('external write','this.masteryHiddenFloorTransitionTriggered |= true;'),
    @('escape ref','Use(ref c.hiddenFloorHadLivingRemote);'),
    @('escape out','Use(out c.masteryHiddenFloorTransitionTriggered);'),
    @('external write','c.\u0068iddenFloorHadLivingRemote = false;')
)
foreach ($case in $negatives) {
    $root = [CSharpSyntaxTree]::ParseText("class Bad { void M() { $($case[1]) } }",$options).GetRoot()
    try { Test-Ownership $root 'negative.cs' $null }
    catch { if ($_.Exception.Message.StartsWith($case[0]+':')) { continue }; throw }
    throw "Ownership scanner missed $($case[1])"
}
function Method([string]$unit,[string]$name) {
    $found = @($units[$unit].DescendantNodes() | Where-Object { $_ -is [MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($found.Count -ne 1) { throw "$unit : expected one $name" }
    $found[0].ToString()
}

# Keep the two owner resets, complete four-route scan, liveness filter, four predicates,
# witness and real dwell accumulator unmodified. Native side effects are observations only.
$fixture = @(
$units.MagazineRackReplayFloorCore.ToString()
$units.MasteryCombatReset.ToString()
$units.MasteryWorldReset.ToString()
@'
namespace EtgMultiplayer {
using System;
using System.Collections.Generic;
using System.Reflection;
using CrestDoorController = EtgMultiplayer.W710Probe.Entry;
using SecretFloorInteractableController = EtgMultiplayer.W710Probe.Entry;
using SellCellController = EtgMultiplayer.W710Probe.Entry;
using HellDragZoneController = EtgMultiplayer.W710Probe.Entry;
public sealed class W710Probe : IMasteryWorldResetPort {
'@
$owners[0].ToString()
Method 'HiddenFloorEntries' 'TickHiddenFloorForLivingRemotes'
Method 'HiddenFloorEntries' 'TickRemoteHiddenFloorEntries'
Method 'HiddenFloorEntries' 'TryLivingRemotePos'
Method 'MasteryAchievements' 'ClearMasteryTemplates'
$creditOwner = @($units.MasteryAchievements.DescendantNodes() | Where-Object {
    $_ -is [FieldDeclarationSyntax] -and $_.Declaration.Type.ToString() -ceq 'MasteryItemCreditLedger'
})
if ($creditOwner.Count -ne 1 -or $creditOwner[0].Modifiers.ToString() -cne 'private readonly') { throw 'Missing per-instance credit ledger' }
$creditOwner[0].ToString()
Method 'MasteryHiddenFloor' 'ClearMasteryAndHiddenFloorState'
'private static class MasteryHiddenFloorRules {'
foreach ($name in 'CanHostTriggerHiddenFloorTransition','ShouldTriggerRemoteStairsEntry','ShouldTriggerRemotePitEntry','ShouldTriggerRemoteHellEntry') {
    Method 'MasteryHiddenFloorRules' $name
}
'}'
@'
    // Test observers sample the private living witness without adding a test-only product accessor.
    static readonly FieldInfo living = typeof(HiddenFloorTransitionWitnessCore).GetField(
        "hiddenFloorHadLivingRemote", BindingFlags.NonPublic | BindingFlags.Instance);
    bool Living { get { return (bool)living.GetValue(hiddenFloorWitness); } }
    bool Triggered { get { return hiddenFloorWitness.TransitionTriggered; } }
    readonly List<string> trace = new List<string>();
    void Note(string name) { trace.Add(name + ":" + (Living ? "1" : "0") + (Triggered ? "1" : "0")); }
    const int MaxPeers = 3, hostFloorCounter = 7;
    const float PeerTimeout = 4f;
    bool sessionStarted = true, hostFloorLoading, settlementPending, settlementFinalized, HostResumeRosterPending, hostContinuationPending;
    object hostCheckpointBarrier;
    static class Time { internal static float unscaledTime = 10f, unscaledDeltaTime; }
    public struct Vector2 {
        public float x,y;
        public float sqrMagnitude { get { return x*x+y*y; } }
        public static Vector2 operator -(Vector2 a,Vector2 b) { return new Vector2{x=a.x-b.x,y=a.y-b.y}; }
    }
    public struct Vector3 {
        public float x,y;
        public static explicit operator Vector2(Vector3 v) { return new Vector2{x=v.x,y=v.y}; }
    }
    public class Transform { public Vector3 position; }
    public class Scene { public bool IsValid() { return true; } }
    public class Obj { public Scene scene = new Scene(); public Transform transform = new Transform(); }
    public class Body { public Vector2 UnitCenter; public object OnEnterTrigger; }
    public class Sprite { public Sprite CurrentSprite; public string name; }
    public class FsmBool { public bool Value; }
    public class Entry {
        public Obj gameObject = new Obj(), HoleObject;
        public Transform transform = new Transform();
        public Body specRigidbody = new Body();
        public bool open = true, valid = true, loading, exploded = true, active = true, IsResourcefulRatPit;
        public FsmBool cryo = new FsmBool();
        public string targetLevelName = "secret", ExplodedSellSpriteName = "broken";
        public Sprite CellTopSprite;
    }
    sealed class Native {
        readonly Func<Entry,object> read;
        readonly Action<Entry,object> write;
        internal Native(Func<Entry,object> r, Action<Entry,object> w=null) { read=r; write=w; }
        internal object GetValue(Entry e) { return read(e); }
        internal object Invoke(Entry e,object[] unused) { return read(e); }
        internal void SetValue(Entry e,object v) { write(e,v); }
    }
    static readonly Native MasteryCrestOpenField=new Native(e=>e.open), MasterySecretOpenedField=new Native(e=>e.open),
        MasterySecretValidMethod=new Native(e=>e.valid), MasterySellExplodedField=new Native(e=>e.exploded),
        MasteryCrestCryoField=new Native(e=>e.cryo), MasterySecretCryoField=new Native(e=>e.cryo), MasteryHellCryoField=new Native(e=>e.cryo),
        MasterySecretLoadingField=new Native(e=>e.loading, (e,v)=>{current.Note("secret-loading");e.loading=(bool)v;}),
        MasteryHellHoleActiveField=new Native(e=>e.active, (e,v)=>{current.Note("close-hell");e.active=(bool)v;}),
        MasterySellWidthMethod=null, MasterySellHeightMethod=null;
    static class GlobalDungeonData { internal enum ValidTilesets { OTHER,CATACOMBGEON,CATHEDRALGEON,HELLGEON } }
    class Tiles { internal GlobalDungeonData.ValidTilesets tilesetId=GlobalDungeonData.ValidTilesets.CATACOMBGEON; }
    class Dungeon { internal Tiles tileIndices=new Tiles(); }
    enum PlayableCharacters { Normal,Eevee }
    class Player { internal PlayableCharacters characterIdentity; }
    enum TrackedStats { TIMES_REACHED_BULLET_HELL }
    enum GungeonFlags { GUNSLINGER_UNLOCKED }
    class GameStatsManager {
        internal static bool HasInstance { get { return current.stats!=null; } }
        internal static GameStatsManager Instance { get { return current.stats; } }
        internal bool pasts, unlocked; internal float visits;
        internal bool AllCorePastsBeaten() { return pasts; }
        internal bool GetFlag(GungeonFlags f) { return unlocked; }
        internal float GetPlayerStatValue(TrackedStats s) { return visits; }
    }
    class Pixelator {
        internal static readonly Pixelator Instance=new Pixelator();
        internal void FadeToBlack(float d,bool hold=false,float start=0f) { current.Note("fade"); }
    }
    class GameManager {
        internal Dungeon Dungeon=new Dungeon(); internal bool IsLoadingLevel; internal Player PrimaryPlayer=new Player();
        internal int loads; internal string destination;
        internal static void DoMidgameSave(GlobalDungeonData.ValidTilesets tile) { current.Note("save-"+tile); }
        internal void DelayedLoadCustomLevel(float delay,string dest) { current.Note("load-"+dest); ++loads; destination=dest; }
        internal void DelayedLoadNextLevel(float delay) { DelayedLoadCustomLevel(delay,"next"); }
    }
    class Cache {
        readonly W710Probe p;
        internal Cache(W710Probe probe) { p=probe; }
        internal Entry[] CrestDoors=new Entry[0],SecretInteractables=new Entry[0],SellCells=new Entry[0],HellDragZones=new Entry[0];
        internal void RefreshIfNeeded(Dungeon d,int f,float t,bool force) { p.Note("refresh"); }
        internal void Clear() { p.Note("cache-clear"); }
    }
    class DwellSpy {
        readonly W710Probe p;
        readonly HiddenFloorEntryDwell real=new HiddenFloorEntryDwell(MaxPeers+1);
        internal DwellSpy(W710Probe probe) { p=probe; }
        internal float AddAbbey(int s,float dt) { return real.AddAbbey(s,dt); }
        internal float AddSecretStairs(int s,float dt) { return real.AddSecretStairs(s,dt); }
        internal float AddSellPit(int s,float dt) { return real.AddSellPit(s,dt); }
        internal void ClearUnseenAbbey(uint m) { real.ClearUnseenAbbey(m); }
        internal void ClearUnseenSecretStairs(uint m) { real.ClearUnseenSecretStairs(m); }
        internal void ClearUnseenSellPit(uint m) { real.ClearUnseenSellPit(m); }
        internal void ClearSellPit(int s) { p.Note("clear-sell"); real.ClearSellPit(s); }
        internal void ClearAll() { p.Note("clear-dwell"); real.ClearAll(); }
    }
    class Peer { internal bool hasPos=true,down; internal int floor=hostFloorCounter; internal float lastRx,lastPacketTime=10f; internal Vector2 netPos; }
    class PlayerVitals { internal int flags; }
    readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    readonly Dictionary<int,PlayerVitals> playerVitals=new Dictionary<int,PlayerVitals>();
    bool IsSlotDownOrDeadForMastery(int slot) { return remotePlayers[slot].down; }
    readonly DwellSpy hiddenFloorEntryDwell;
    readonly Cache hiddenFloorCache;
    GameStatsManager stats=new GameStatsManager();
    readonly GameManager gm=new GameManager();
    readonly Entry entry=new Entry();
    static W710Probe current;
    void WakeOccupiedHiddenFloorRooms(Dungeon d) { Note("wake"); }
    void LogBoth(string msg) { }
    readonly HashSet<int> bossFlawlessRooms=new HashSet<int>(), bossFlawlessEligibilityByRoom=new HashSet<int>(),
        masteryTemplateEligibility=new HashSet<int>(), masteryTemplateTokens=new HashSet<int>(),
        hostRelodestoneTokens=new HashSet<int>(), hostFortuneFavorTokens=new HashSet<int>();
    void IMasteryWorldResetPort.ClearSleepingGunslingCache() {}
    void IMasteryWorldResetPort.ClearNpcGunslingCache() {}
    void IMasteryWorldResetPort.ClearPendingWorldRequests() { Note("after-cache"); }
    void IMasteryWorldResetPort.ResetMimicPassives() {}
    void IMasteryWorldResetPort.ResetYellowChamberReplicas() {}
    void IMasteryWorldResetPort.ResetClientAura() {}
    void IMasteryWorldResetPort.ClearItemReplicaTargets() {}
    void IMasteryWorldResetPort.ResetLocalGunChests() {}
    void IMasteryWorldResetPort.ResetEmergencyCrateGate() {}
    static readonly HashSet<object> ownedClientBlinkIterators = new HashSet<object>();
    readonly MagazineRackReplayFloorCore magazineRackReplay = new MagazineRackReplayFloorCore();
    void ClearMasteryOrbitalDotState() { }
    void ClearMasteryBloodthirstState() { } void ClearMasteryDirectStunState() { } void ClearMasteryTrailGoopState() { }
    void ClearMasteryStatusState() { } void ClearMasteryStatusEnemyState() { }
    W710Probe() { hiddenFloorCache=new Cache(this); hiddenFloorEntryDwell=new DwellSpy(this); }
    void Put(int slot,bool falling=false) {
        remotePlayers[slot]=new Peer{netPos=new Vector2{x=1f}};
        playerVitals[slot]=new PlayerVitals{flags=falling?2:0};
    }
    static W710Probe Setup(string route) {
        W710Probe p=new W710Probe(); p.Put(1);
        Entry[] entries={p.entry};
        if(route=="Abbey") p.hiddenFloorCache.CrestDoors=entries;
        else if(route=="Stairs" || route=="Rat") { p.entry.IsResourcefulRatPit=route=="Rat"; p.hiddenFloorCache.SecretInteractables=entries; }
        else if(route=="Sell") p.hiddenFloorCache.SellCells=entries;
        else if(route=="Hell") p.hiddenFloorCache.HellDragZones=entries;
        else throw new Exception("unknown route "+route);
        return p;
    }
    void Tick(float dt) { current=this; Time.unscaledDeltaTime=dt; TickHiddenFloorForLivingRemotes(gm); }
    void PublishSellPitState(Entry seller,byte phase) {
        Check(seller==entry && seller.exploded && seller.CellTopSprite.CurrentSprite.name==seller.ExplodedSellSpriteName
            && phase==3,"only publish a confirmed sell pit terminal");
    }
    static int checks;
    static void Check(bool ok,string label) { if(!ok) throw new Exception(label); ++checks; }
    void Sequence(params string[] expected) {
        string actual=String.Join("|",trace);
        Check(actual==String.Join("|",expected),"expected ["+String.Join("|",expected)+"] got ["+actual+"]");
    }
    void Prime() { hiddenFloorEntryDwell.AddAbbey(1,.2f); hiddenFloorEntryDwell.AddSecretStairs(2,.2f); hiddenFloorEntryDwell.AddSellPit(3,.2f); }
    bool Empty() { return hiddenFloorEntryDwell.AddAbbey(1,0)==0f && hiddenFloorEntryDwell.AddSecretStairs(2,0)==0f && hiddenFloorEntryDwell.AddSellPit(3,0)==0f; }
    static void Rejected(string route,string label,Action<W710Probe> arrange) {
        W710Probe p=Setup(route); arrange(p); p.Tick(3f);
        Check(p.gm.loads==0 && !p.Triggered,route+" should reject "+label);
    }
    static void CheckLifetime() {
        W710Probe a=new W710Probe(), b=new W710Probe();
        Check(!a.Living&&!b.Living&&!a.Triggered&&!b.Triggered,"independent cold defaults");
        Check(!a.hiddenFloorWitness.EndLivingRemotePeriod(),"cold end is not a gap");
        a.hiddenFloorWitness.ObserveLivingRemote(); a.hiddenFloorWitness.MarkTransitionTriggered();
        Check(a.Living&&a.Triggered&&!b.Living&&!b.Triggered,"no cross-instance writes");
        Check(a.hiddenFloorWitness.EndLivingRemotePeriod()&&!a.Living&&a.Triggered,"end living keeps transition");
        Check(!a.hiddenFloorWitness.EndLivingRemotePeriod(),"only first empty scan ends the period");
        b.hiddenFloorWitness.ObserveLivingRemote(); a.hiddenFloorWitness.ClearTemplateTransition();
        Check(!a.Living&&!a.Triggered&&b.Living&&!b.Triggered,"independent reset");

        W710Probe p=Setup("Abbey"); p.Put(2); p.Tick(.3f);
        p.Sequence("refresh:00","wake:10");
        Check(p.hiddenFloorEntryDwell.AddAbbey(1,0)==.3f && p.hiddenFloorEntryDwell.AddAbbey(2,0)==.3f,"one outer scan, independent slot dwell");
        p.trace.Clear(); p.remotePlayers.Remove(2); p.Tick(0f);
        p.Sequence("refresh:10","wake:10");
        p.Prime(); p.trace.Clear(); p.remotePlayers.Clear(); p.Tick(1f);
        p.Sequence("clear-dwell:00"); Check(p.Empty(),"last peer clears every dwell category");
        p.trace.Clear(); p.Tick(1f); p.Sequence();
        p.Put(1); p.Tick(.3f);
        Check(!p.Triggered&&p.gm.loads==0,"dwell cannot span an empty period");
        p.Tick(.2f);
        Check(p.gm.loads==1&&p.Triggered,"fresh dwell can complete");
        p.trace.Clear(); p.remotePlayers.Clear(); p.Tick(1f);
        p.Sequence("clear-dwell:01"); Check(p.Triggered,"last peer leaving does not rearm a latched transition");
    }
    static void CheckRoutes() {
        string[] routes={"Abbey","Stairs","Rat","Sell","Hell"};
        string[] destinations={"tt_cathedral","secret","secret","tt_nakatomi","next"};
        float[] dwell={.45f,.45f,.25f,2f,0f};
        for(int i=0;i<routes.Length;i++) {
            string route=routes[i]; W710Probe p=Setup(route);
            if(dwell[i]>0f) { p.Tick(dwell[i]-.01f); Check(!p.Triggered&&p.gm.loads==0,route+" below minimum dwell"); }
            p=Setup(route);
            Vector2 inclusive=route=="Sell"?new Vector2{x=3,y=3}:route=="Hell"?new Vector2{x=2.5f}:
                route=="Stairs"?new Vector2{x=1.5f}:new Vector2{x=1.28f,y=.96f};
            p.remotePlayers[1].netPos=inclusive;
            p.Tick(dwell[i]); Check(p.Triggered&&p.gm.loads==1&&p.gm.destination==destinations[i],route+" inclusive dwell and spatial edge");
            if(route=="Abbey") p.Sequence("refresh:00","wake:10","fade:11","save-CATHEDRALGEON:11","load-tt_cathedral:11");
            else if(route=="Sell") p.Sequence("refresh:00","wake:10","clear-sell:10","fade:11","load-tt_nakatomi:11");
            else if(route=="Hell") p.Sequence("refresh:00","wake:10","close-hell:11","fade:11","save-HELLGEON:11","load-next:11");
            else p.Sequence("refresh:00","wake:10","secret-loading:11","fade:11","load-secret:11");
            p.trace.Clear(); p.Tick(3f); p.Sequence("refresh:11","wake:11","clear-dwell:11");
            Check(p.gm.loads==1,route+" no second trigger");
            inclusive.x+=.001f; Rejected(route,"outside spatial edge",v=>v.remotePlayers[1].netPos=inclusive);
            Rejected(route,"no session",v=>v.sessionStarted=false);
            Rejected(route,"level loading",v=>v.gm.IsLoadingLevel=true);
            if(route!="Sell") Rejected(route,"cryo lock",v=>v.entry.cryo.Value=true);
            if(route=="Stairs"||route=="Rat"||route=="Sell") {
                p=Setup(route); p.playerVitals[1].flags=2; p.Tick(0);
                Check(p.Triggered&&p.gm.destination==destinations[i],route+" falling bypasses dwell");
            }
        }
        W710Probe abbey=Setup("Abbey"); abbey.playerVitals[1].flags=2; abbey.Tick(0);
        Check(!abbey.Triggered,"Abbey does not bypass dwell for falling");
        Rejected("Abbey","closed door",p=>p.entry.open=false);
        Rejected("Stairs","unusable stairs",p=>p.entry.valid=false);
        Rejected("Stairs","empty target",p=>p.entry.targetLevelName="");
        Rejected("Stairs","target already loading",p=>p.entry.loading=true);
        Rejected("Rat","unopened pit",p=>p.entry.open=false);
        Rejected("Sell","wrong floor",p=>p.gm.Dungeon.tileIndices.tilesetId=GlobalDungeonData.ValidTilesets.OTHER);
        Rejected("Sell","cell not exploded",p=>p.entry.exploded=false);
        Rejected("Sell","grate not broken",p=>p.entry.CellTopSprite=new Sprite{CurrentSprite=new Sprite{name="intact"}});
        Rejected("Sell","outside lower bound",p=>p.remotePlayers[1].netPos=new Vector2{x=.99f});
        W710Probe sell=Setup("Sell"); sell.entry.CellTopSprite=new Sprite{CurrentSprite=new Sprite{name="broken"}}; sell.Tick(2f);
        Check(sell.Triggered,"matching broken grate");
        Rejected("Hell","inactive and no native first-visit trigger",p=>p.entry.active=false);
        Rejected("Hell","already visited",p=>{p.entry.active=false; p.entry.specRigidbody.OnEnterTrigger=new object(); p.stats.visits=1;});
        W710Probe hell=Setup("Hell"); hell.entry.active=false; hell.entry.specRigidbody.OnEnterTrigger=new object(); hell.Tick(0);
        Check(hell.Triggered,"first visit native trigger");
        hell=Setup("Hell"); hell.entry.active=false; hell.entry.specRigidbody.OnEnterTrigger=new object(); hell.stats.visits=1;
        hell.gm.PrimaryPlayer.characterIdentity=PlayableCharacters.Eevee; hell.stats.pasts=true; hell.Tick(0);
        Check(hell.Triggered,"paradox unlock exception");
        Rejected("Hell","already unlocked",p=>{p.entry.active=false;p.entry.specRigidbody.OnEnterTrigger=new object();p.stats.visits=1;
            p.gm.PrimaryPlayer.characterIdentity=PlayableCharacters.Eevee;p.stats.pasts=true;p.stats.unlocked=true;});
    }
    static void CheckResetsAndBarriers() {
        W710Probe p=Setup("Abbey"); p.Tick(.45f); p.Prime(); p.trace.Clear();
        p.bossFlawlessRooms.Add(7); p.bossFlawlessEligibilityByRoom.Add(7); p.masteryTemplateEligibility.Add(7); p.masteryTemplateTokens.Add(7);
        p.ClearMasteryTemplates(); p.Sequence("clear-dwell:10");
        Check(p.Living&&!p.Triggered&&p.Empty(),"templates clear latch and dwell, not living");
        Check(p.bossFlawlessRooms.Count+p.bossFlawlessEligibilityByRoom.Count+p.masteryTemplateEligibility.Count+p.masteryTemplateTokens.Count==0,"template tables cleared");
        p.Tick(.45f); Check(p.gm.loads==2,"template rearm"); p.Prime(); p.trace.Clear();
        p.ClearMasteryAndHiddenFloorState();
        p.Sequence("clear-dwell:10","cache-clear:10","after-cache:00");
        Check(!p.Living&&!p.Triggered&&p.Empty(),"full reset reaches template cleanup before cache and living reset");

        Action<W710Probe>[] barriers={v=>v.hostFloorLoading=true,v=>v.settlementPending=true,v=>v.settlementFinalized=true,
            v=>v.HostResumeRosterPending=true,v=>v.hostCheckpointBarrier=new object(),v=>v.hostContinuationPending=true};
        foreach(Action<W710Probe> barrier in barriers) {
            p=Setup("Abbey"); p.Prime(); barrier(p); p.Tick(1f);
            p.Sequence("refresh:00","wake:10","clear-dwell:10");
            Check(p.Empty()&&p.gm.loads==0&&!p.Triggered,"barrier clears progress, not living");
        }
        Action<Peer>[] invalid={r=>r.hasPos=false,r=>r.floor=6,r=>r.lastRx=PeerTimeout,r=>r.lastPacketTime=8.49f,r=>r.down=true};
        foreach(Action<Peer> fail in invalid) {
            p=Setup("Abbey"); p.Tick(.3f); p.trace.Clear(); fail(p.remotePlayers[1]); p.Tick(.3f);
            p.Sequence("clear-dwell:00"); Check(!p.Living&&p.Empty()&&p.gm.loads==0,"ineligible peer ends populated period");
        }
    }
    public static int Run() { CheckLifetime(); CheckRoutes(); CheckResetsAndBarriers(); return checks; }
}
}
'@
$units[$coreName].ToString()
$units.HiddenFloorEntryDwell.ToString()
$units.MasteryItemReset.ToString()
) -join [Environment]::NewLine
$probe = Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649' -PassThru |
    Where-Object FullName -ceq 'EtgMultiplayer.W710Probe'
$result = $probe::Run()
"PASS T3-P2-W7-10: src=$($files.Count); private flags=2; external writes=0, ref/out=0, mutable returns=0; negative=$($negatives.Count)/$($negatives.Count); C#5 in-memory=$result/$result; entry routes=4/4 (includes both secret stairs variants)"
