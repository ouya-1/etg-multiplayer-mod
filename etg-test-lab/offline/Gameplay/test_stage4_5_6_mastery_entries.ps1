#requires -Version 7.0
# C# 5 product-slice regressions for the extracted partials; no Unity or game.
$ErrorActionPreference = 'Stop'
$testDir = $PSScriptRoot
. (Join-Path $testDir '../../../tools/test_input_index.ps1')
$sourceFiles = @(Get-EtgmSourceFile (Join-Path $testDir '../../../src'))
function Source([string]$unit) {
    $leaf = "EtgMultiplayer$unit.cs"
    $found = @($sourceFiles | Where-Object Name -eq $leaf)
    if ($found.Count -ne 1) { throw "Expected one $leaf in src, found $($found.Count)" }
    [IO.File]::ReadAllText($found[0].FullName)
}
function One($text,$pattern) {
    $found = [regex]::Matches($text,$pattern)
    if ($found.Count -ne 1) { throw "Expected one source match: $pattern" }
    $found[0].Value
}
function Member($text,$name) {
    One $text "(?ms)^        (?:private|public|partial) [^;{}\r\n]* $name\([^;{}]*\)\s*\{.*?^        \}"
}
$main = Source MasteryHiddenFloor
$achievement = Source MasteryAchievements
$entries = Source HiddenFloorEntries
$rules = Source MasteryHiddenFloorRules
foreach ($name in 'TickBossFlawlessTracking','ClearMasteryTemplates','MaterializePersonalLootMasteryPrefix','CheckMasterySlotEligibility','ForgeClearBossFlagPostfix') {
    $null = Member $achievement $name
}
foreach ($name in 'ResolveHiddenFloorRoom','TickHiddenFloorForLivingRemotes','WakeOccupiedHiddenFloorRooms','WakeHiddenFloorRoom','TickRemoteHiddenFloorEntries','DemonFaceCoopEntryPrefix') {
    $null = Member $entries $name
}
$tick = Member $main TickMasteryAndHiddenFloor
$null = One $tick '(?s)if \(!hosting \|\| !sessionStarted \|\| IsClient\) return;.*?TickBossFlawlessTracking\(gm.Dungeon\);\s*TickHiddenFloorForLivingRemotes\(gm\);'
$null = One ($main+$achievement+$entries) '(?m)^        private void InstallMasteryAndHiddenFloorHooks\('
if (($achievement + $entries).Contains('harmony.Patch(')) { throw 'Patch registration must remain in the original dispatcher' }

$members = @(
    One $achievement '(?m)^        private readonly MasteryItemCreditLedger masteryItemCredits = new MasteryItemCreditLedger\(\);'
    Member $achievement ForgeClearBossFlagPostfix
    foreach ($name in 'SuppressBroadcastMasteryStatPrefix','CountMasteryTokenPickupPrefix','CountMasteryTokenPickupPostfix','OnLocalMasteryTokenPickedUp','TryGetMasteryAchievementFlag') {
        Member $achievement $name
    }
    Member $entries TryLivingRemotePos
) -join [Environment]::NewLine
$rule = @(foreach ($name in 'ShouldSuppressBroadcastMasteryStat','ShouldAwardClientStartingGunFlag','ShouldAwardClientEnchantedGunAchievement',
        'ShouldAwardClientChallengeModeAchievement','ShouldAwardClientCompanionSunlightSpearFlag','ShouldAwardClientDragunWithTurtleFlag') {
    Member $rules $name
}) -join [Environment]::NewLine
$ledgerUnit = Source MasteryItemReset
if ($ledgerUnit -match 'partial\s+class|EtgMultiplayerPlugin|Harmony') { throw 'Credit ledger must be a host-independent leaf' }
$ledger = One $ledgerUnit '(?ms)^    internal sealed class MasteryItemCreditLedger\s*\{.*?^    \}'
$code = @"
using System;
using System.Collections.Generic;
$ledger
public sealed class EtgMultiplayerPlugin {
    public enum TrackedStats { MASTERY_TOKENS_RECEIVED, OTHER }
    enum GungeonFlags { ACHIEVEMENT_NOBOSSDAMAGE_CASTLE, ACHIEVEMENT_NOBOSSDAMAGE_GUNGEON,
        ACHIEVEMENT_NOBOSSDAMAGE_MINES, ACHIEVEMENT_NOBOSSDAMAGE_HOLLOW, ACHIEVEMENT_NOBOSSDAMAGE_FORGE,
        BOSSKILLED_DRAGUN, BOSSKILLED_HIGHDRAGUN, ACHIEVEMENT_STARTING_GUN, ITEMSPECIFIC_SUNLIGHT_SPEAR_UNLOCK, ITEMSPECIFIC_DRAGUN_WITH_TURTLE }
    enum Achievement { COMPLETE_GAME_WITH_ENCHANTED_GUN, COMPLETE_GAME_WITH_CHALLENGE_MODE }
    sealed class Platform { public Action<Achievement> OnAward; public void AchievementUnlock(Achievement a){if(OnAward!=null) OnAward(a);} }
    static class ChallengeManager { public static bool CHALLENGE_MODE_ACTIVE=false; }
    sealed class CompanionItem { public NativeCompanion ExtantCompanion=null; }
    sealed class NativeCompanion {
        public static implicit operator bool(NativeCompanion obj){return obj!=null;}
        public T GetComponent<T>() where T:class {return null;}
    }
    sealed class CompanionController {public enum CompanionIdentifier { SUPER_SPACE_TURTLE } public CompanionIdentifier companionID=CompanionIdentifier.SUPER_SPACE_TURTLE;}
    static class GlobalDungeonData { public enum ValidTilesets { CASTLEGEON,GUNGEON,MINEGEON,CATACOMBGEON,FORGEGEON,OTHER } }
    static class MasteryHiddenFloorRules {
$rule
    }
    public sealed class PlayerController {
        public int MasteryTokensCollectedThisRun; public bool HasFiredNonStartingGun, CharacterUsesRandomGuns;
        public List<object> passiveItems=null;
    }
    sealed class TileIndices { public GlobalDungeonData.ValidTilesets tilesetId; }
    sealed class Dungeon { public TileIndices tileIndices=new TileIndices(); }
    sealed class GameManager {
        public static readonly GameManager Instance=new GameManager();
        public static bool HasInstance {get{return true;}}
        public PlayerController PrimaryPlayer=new PlayerController();
        public Platform platformInterface=new Platform();
        public Dungeon Dungeon=new Dungeon();
    }
    sealed class GameStatsManager {
        public static readonly GameStatsManager Instance=new GameStatsManager();
        public static bool HasInstance {get{return true;}}
        public int stat;
        public Action OnMastery;
        public readonly HashSet<GungeonFlags> flags=new HashSet<GungeonFlags>();
        public void RegisterStatChange(TrackedStats statName,float delta){if(OnMastery!=null) OnMastery();stat+=(int)delta;}
        public void SetFlag(GungeonFlags flag,bool set){if(set)flags.Add(flag);}
    }
    sealed class Peer {public bool hasPos;public int floor;public float lastRx,lastPacketTime;}
    static class Time {public const float unscaledTime=8f;}
    const float PeerTimeout=10f;
    readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
    static EtgMultiplayerPlugin Instance;
    bool sessionStarted=true,IsClient=true,down;
    int myFloor=3,hostFloorCounter=4;
    long masteryTokensCounted;
    bool IsSlotDownOrDeadForMastery(int slot){return down;}
    void LogBoth(string message){}
$members
    static int checks;
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
    bool Living(){Peer peer;return TryLivingRemotePos(1,out peer);}
    void Pickup(PlayerController p,bool consumed){
        long before=0;
        CountMasteryTokenPickupPrefix(this,ref before);
        if(consumed)masteryTokensCounted++;
        CountMasteryTokenPickupPostfix(this,p,before);
    }
    public static void ValidateStage456(){
        var p=Instance=new EtgMultiplayerPlugin();
        var player=GameManager.Instance.PrimaryPlayer;
        var stats=GameStatsManager.Instance;
        Check(SuppressBroadcastMasteryStatPrefix(TrackedStats.OTHER)&&!SuppressBroadcastMasteryStatPrefix(TrackedStats.MASTERY_TOKENS_RECEIVED),
            "only network mastery stat broadcast is suppressed");
        p.sessionStarted=false;
        p.Pickup(player,true);
        Check(SuppressBroadcastMasteryStatPrefix(TrackedStats.MASTERY_TOKENS_RECEIVED)&&stats.stat==0,"solo stat is native");
        p.sessionStarted=true;p.IsClient=false;p.Pickup(player,true);p.IsClient=true;
        p.Pickup(new PlayerController(),true);p.Pickup(player,false);
        Check(stats.stat==0&&player.MasteryTokensCollectedThisRun==0,"no host, foreign player, or no-op credit");
        p.masteryItemCredits.RecordForgeCredit(p.myFloor);
        p.Pickup(player,true);p.Pickup(player,true);
        Check(stats.stat==1&&player.MasteryTokensCollectedThisRun==1&&stats.flags.Contains(GungeonFlags.ACHIEVEMENT_NOBOSSDAMAGE_CASTLE),
            "personal pickup credits once even if Forge already credited this floor");
        p.myFloor++;GameManager.Instance.Dungeon.tileIndices.tilesetId=GlobalDungeonData.ValidTilesets.MINEGEON;
        p.Pickup(player,true);
        Check(stats.stat==2&&stats.flags.Contains(GungeonFlags.ACHIEVEMENT_NOBOSSDAMAGE_MINES)&&p.masteryItemCredits.HasForgeCredit(p.myFloor-1)
            &&!p.masteryItemCredits.HasForgeCredit(p.myFloor)
            &&((HashSet<int>)typeof(MasteryItemCreditLedger).GetField("localForgeClearCreditedFloors",
                System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(p.masteryItemCredits)).Count==1,
            "new floor awards its own mastery flag without altering Forge ledger");
        p.myFloor++;GameManager.Instance.Dungeon.tileIndices.tilesetId=GlobalDungeonData.ValidTilesets.OTHER;
        p.Pickup(player,true);Check(stats.stat==3&&stats.flags.Count==2,"unknown floor does not invent an achievement");

        // Native award success is the Forge commit point; mastery consumes its floor before calling native stats.
        var second=new EtgMultiplayerPlugin();second.myFloor=p.myFloor;var packet=new byte[20];
        BitConverter.GetBytes((int)GungeonFlags.BOSSKILLED_DRAGUN).CopyTo(packet,16);
        player.HasFiredNonStartingGun=true;
        ForgeClearBossFlagPostfix(second,packet,true);
        Check(!second.masteryItemCredits.HasForgeCredit(second.myFloor),"no award leaves Forge retryable");
        player.CharacterUsesRandomGuns=true;int callbacks=0;
        GameManager.Instance.platformInterface.OnAward=delegate(Achievement a){
            Check(!second.masteryItemCredits.HasForgeCredit(second.myFloor),"Forge is still uncredited during native callback");
            callbacks++;if(callbacks==1)throw new InvalidOperationException("native");
        };
        try {ForgeClearBossFlagPostfix(second,packet,true);} catch(InvalidOperationException e){if(e.Message!="native")throw;}
        Check(!second.masteryItemCredits.HasForgeCredit(second.myFloor),"failed native callback does not consume Forge floor");
        ForgeClearBossFlagPostfix(second,packet,true);ForgeClearBossFlagPostfix(second,packet,true);
        Check(callbacks==2&&second.masteryItemCredits.HasForgeCredit(second.myFloor)
            &&!p.masteryItemCredits.HasForgeCredit(second.myFloor),"successful retry commits once, only on its instance");
        stats.OnMastery=delegate {throw new InvalidOperationException("native");};
        try {second.Pickup(player,true);} catch(InvalidOperationException e){if(e.Message!="native")throw;}
        stats.OnMastery=null;second.Pickup(player,true);
        Check(stats.stat==3&&player.MasteryTokensCollectedThisRun==4,"mastery immediately consumes its own floor even on native failure");
        GameManager.Instance.platformInterface.OnAward=null;
        Check(!p.Living(),"missing remote");
        var remote=new Peer{hasPos=true,floor=4,lastRx=0,lastPacketTime=6.5f};p.remotePlayers[1]=remote;
        Check(p.Living(),"same-floor position at 1.5s age is live");
        remote.lastPacketTime=6.499f;Check(!p.Living(),"stale packet rejected");remote.lastPacketTime=7;
        remote.lastRx=PeerTimeout;Check(!p.Living(),"peer timeout rejected");remote.lastRx=0;
        remote.floor=3;Check(!p.Living(),"different floor rejected");remote.floor=4;
        remote.hasPos=false;Check(!p.Living(),"missing position rejected");remote.hasPos=true;
        p.down=true;Check(!p.Living(),"down/dead rejected");p.down=false;
        Check(p.Living(),"recovered live peer may enter");
        Console.WriteLine("PASS Stage 4.5/4.6 credit and liveness: {0} checks",checks);
    }
}
"@
$type = Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+' -PassThru |
    Where-Object Name -eq 'EtgMultiplayerPlugin'
$type::ValidateStage456()

# Run the unchanged Stage 2.5 assertions on the three present-day partials in memory.
$joinedMastery = @($main,$achievement,$entries) -join [Environment]::NewLine
$legacy = (Get-Content -Raw -LiteralPath (Join-Path $testDir '../World/test_stage2_5_hidden_floor_dwell.ps1')).Replace([string][char]13,'')
$anchor = '(?m)^\$mastery = Read-Unit MasteryHiddenFloor$'
$null = One $legacy $anchor
$legacy = [regex]::Replace($legacy,$anchor,{ '$mastery = $joinedMastery' }).Replace('$PSScriptRoot','$testDir')
# Older Stage 2.5 fixtures seed and observe the two witnesses directly. Adapt
# only their fixture declarations: all checks and product method bodies stay intact.
$raw = 'bool hiddenFloorHadLivingRemote, masteryHiddenFloorTransitionTriggered, hostFloorLoading;'
if ($legacy.Contains($raw)) {
    $legacy = $legacy.Replace('$helper = Read-Unit HiddenFloorEntryDwell',
        '$helper = (Read-Unit HiddenFloorEntryDwell) + [Environment]::NewLine + (Read-Unit HiddenFloorTransitionWitnessCore)')
    $facade = @'
bool hostFloorLoading;
    readonly HiddenFloorTransitionWitnessCore hiddenFloorWitness = new HiddenFloorTransitionWitnessCore();
    bool masteryHiddenFloorTransitionTriggered {
        get { return hiddenFloorWitness.TransitionTriggered; }
        set { if (value) hiddenFloorWitness.MarkTransitionTriggered(); else hiddenFloorWitness.ClearTemplateTransition(); }
    }
    bool hiddenFloorHadLivingRemote {
        get { return (bool)typeof(HiddenFloorTransitionWitnessCore).GetField("hiddenFloorHadLivingRemote",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(hiddenFloorWitness); }
        set { if (value) hiddenFloorWitness.ObserveLivingRemote(); else hiddenFloorWitness.EndLivingRemotePeriod(); }
    }
'@
    $legacy = $legacy.Replace($raw,$facade)
}
& ([scriptblock]::Create($legacy))
