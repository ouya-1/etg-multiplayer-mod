#requires -Version 7.0
# Q5: exercise real host, broken-chest and local Open paths with native seams stubbed.
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$src=Join-Path $PSScriptRoot '../../../src'
$files=@(Get-EtgmSourceFile $src)
function Source($name) {
    $hit=@($files | Where-Object Name -ceq "EtgMultiplayer$name.cs")
    if ($hit.Count -ne 1) { throw "Expected one $name" }
    [IO.File]::ReadAllText($hit[0].FullName)
}
function One($s,$pattern) {
    $hits=[regex]::Matches($s,$pattern)
    if ($hits.Count -ne 1) { throw "Expected one match: $pattern" }
    $hits[0].Value
}
function Member($s,$name) {
    One $s "(?ms)^        (?:private|public) [^;{}\r\n]* $name\([^;{}]*\)\s*\{.*?^        \}"
}
$owner=Source ChestMimicPassives
$reset=Source MasteryWorldReset
$core=Source ChestMimicFloorCore
$rules=Source MasteryHiddenFloorRules
if ($core -cmatch '\bpartial\s+class\s+EtgMultiplayerPlugin\b') { throw 'Floor core re-entered the plugin partial' }
$coreType=One $core '(?ms)^    internal sealed class ChestMimicFloorCore\s*\{.*?^    \}'
$field=One $owner '(?m)^        private readonly ChestMimicFloorCore chestMimicFloor = new ChestMimicFloorCore\(\);'
$names='remoteMimicPassiveTrackedFloor','remoteMimicRingHeldOnFloor','remoteMimicToothHeldOnFloor',
       'clientMimicChestBrokenFloor','clientMimicChestBrokenIds','clientLocalGunDepletionChestFloor','clientLocalGunDepletionChestIds'
$old='\b('+($names -join '|')+')\b'
function CheckOutside($text,$path) {
    if ($text -cmatch $old) { throw "External field access in $path : $($Matches[0])" }
}
foreach ($file in $files) {
    $text=[IO.File]::ReadAllText($file.FullName)
    if ($file.Name -ceq 'EtgMultiplayerChestMimicFloorCore.cs') { $text=$text.Replace($coreType,'') }
    CheckOutside $text $file.FullName
}
function CheckSurface($body) {
    $body=$body -creplace '\A    internal sealed class ChestMimicFloorCore\b',''
    foreach ($name in $names) {
        $type=if($name.EndsWith('Ids')){'readonly HashSet<int>'}elseif($name.Contains('Held')){'bool'}else{'int'}
        $null=One $body "(?m)^        private $type $name\b"
    }
    if ($body -cmatch '\bset\s*[{;]|\breturn\s+\w+Ids\s*;|\b(public|internal|protected)\s+(?!bool |void )') {
        throw 'Mutable or non-scalar API'
    }
}
function CheckBroken($body) {
    $null=One $body '(?s)EnsureBrokenFloor\(myFloor\).*?HasBroken\(actorId\).*?MarkBroken\(actorId\);\s*primary.OnChestBroken\(primary, null\);'
}
CheckSurface $coreType
$broken=Member $owner HandleClientMimicDeathCleanup
CheckBroken $broken
$null=One (Member $owner ClientGunDepletionChestPrefix) '(?s)EnsureLocalFloor\(plugin.myFloor\);.*?SpawnTotallyRandomChest\(cell\);.*?if \(chest != null\).*?TrackLocal\(chest.GetInstanceID\(\)\);'
$bad=0
foreach ($mutation in @(
    { CheckOutside 'plugin.remoteMimicRingHeldOnFloor = false;' 'bad scalar' }
    { CheckOutside 'clientMimicChestBrokenIds.Clear();' 'bad collection' }
    { CheckSurface $coreType.Replace('private readonly HashSet','internal readonly HashSet') }
    { CheckBroken $broken.Replace('chestMimicFloor.MarkBroken(actorId);','') }
)) {
    try { & $mutation } catch { $bad++; continue }
    throw 'Negative control accepted'
}
"PASS Q5 private state: 7 -> 1, external writes=0 ($($files.Count) sources), negative controls=$bad/4"
$portMembers = foreach ($port in [regex]::Matches((Source MasteryHiddenFloor), '(?ms)^        void IMasteryWorldResetPort\.(\w+)\(\)\s*\{.*?^        \}')) {
    if ($port.Groups[1].Value -cin @('ClearPendingWorldRequests','ResetMimicPassives','ResetLocalGunChests')) { $port.Value }
    else { "void IMasteryWorldResetPort.$($port.Groups[1].Value)() { throw new System.NotSupportedException(); }" }
}
$members=@(
    $field
    $broken
    foreach($name in 'ReconcileRemoteMimicPassivesOnHost','ClientLocalGunDepletionChestOpenPrefix','ClientLocalGunDepletionChestOpenFinalizer') {
        Member $owner $name
    }
    $portMembers
) -join [Environment]::NewLine
$gates=@(
    foreach($name in 'ShouldReevaluateChestsForRemoteMimicPassive','ShouldTriggerClientMimicOnChestBroken','ShouldBypassHostChestOpenForClientLocalChest') {
        Member $rules $name
    }
) -join [Environment]::NewLine
$code=@"
using System;
using System.Collections.Generic;
$reset
namespace EtgMultiplayer {
$coreType
public sealed class EtgMultiplayerPlugin : IMasteryWorldResetPort {
    static class MasteryHiddenFloorRules {
$gates
    }
    static class Dungeon { public static bool IsGenerating; }
    sealed class MimicRingItem {}
    sealed class MimicToothNecklaceItem {}
    sealed class Chest {
        public bool IsOpen,IsBroken,IsLocked,IsLockBroken;
        public Action OnScan;
        public int GetInstanceID(){return 42;}
        public void MaybeBecomeMimic(){OnScan();}
    }
    sealed class Actor {
        public bool IsMimicEnemy=true,IsGone;
        public int GetInstanceID(){return 42;}
    }
    sealed class EnemyState { public Actor actor=new Actor(); }
    sealed class PlayerController { public Action<PlayerController,Chest> OnChestBroken; }
    sealed class GameManager {
        public static bool HasInstance=true;
        public static GameManager Instance=new GameManager();
        public PlayerController PrimaryPlayer=new PlayerController();
    }
    static class StaticReferenceManager {
        public static List<Chest> AllChests=new List<Chest>();
        public static List<Actor> AllEnemies=new List<Actor>();
    }
    internal sealed class FlippableCover {}
    $(One (Source Environment) '(?m)^        internal const int EnvironmentReplaysPerFrame = \d+;')
    $(One (Source EnvironmentState) '(?ms)^    internal sealed class EnvironmentReplayQueueCore\s*\{.*?^    \}')
    sealed class EnvironmentState {
        $(One (Source EnvironmentState) '(?m)^        internal readonly EnvironmentReplayQueueCore replayQueue = new EnvironmentReplayQueueCore\(\);')
        $(One (Source EnvironmentState) '(?m)^        internal bool replayingEnvironment \{[^\r\n]*\}')
    }
    readonly EnvironmentState environmentState=new EnvironmentState();
    static EtgMultiplayerPlugin Instance;
    int hostFloorCounter=1,myFloor=2;
    bool IsClient,hosting=true,sessionStarted=true,generationAssemblyOpen,ring,tooth;
    bool RemoteTeamHoldsSharedPassiveType(Type t){return t==typeof(MimicRingItem)?ring:tooth;}
    const byte ChestLockUnlockTrapAction=0xFA;
    void PublishChestStateTrap(Chest c,byte b){}
    readonly HashSet<int> fireplaceExtinguishRequestAt=new HashSet<int>(),clientChestFuseTimedOut=new HashSet<int>(),gungeonEggRequestAt=new HashSet<int>();
$members
    static int checks;
    static void Check(bool ok,string text){if(!ok)throw new Exception(text);checks++;}
    public static void Run(){
        var p=Instance=new EtgMultiplayerPlugin();
        var c=p.chestMimicFloor;
        var chest=new Chest();
        int scans=0;
        chest.OnScan=delegate {
            scans++;
            if(scans==1)p.ReconcileRemoteMimicPassivesOnHost();
        };
        StaticReferenceManager.AllChests.Add(chest);
        p.ring=p.tooth=true;
        Dungeon.IsGenerating=true;p.ReconcileRemoteMimicPassivesOnHost();Dungeon.IsGenerating=false;
        p.generationAssemblyOpen=true;p.ReconcileRemoteMimicPassivesOnHost();p.generationAssemblyOpen=false;
        p.sessionStarted=false;p.ReconcileRemoteMimicPassivesOnHost();p.sessionStarted=true;
        p.hosting=false;p.ReconcileRemoteMimicPassivesOnHost();p.hosting=true;
        p.IsClient=true;p.ReconcileRemoteMimicPassivesOnHost();p.IsClient=false;
        Check(scans==0&&!c.RingHeld&&!c.ToothHeld,"host gates");
        p.ReconcileRemoteMimicPassivesOnHost();p.ReconcileRemoteMimicPassivesOnHost();
        Check(scans==1&&c.RingHeld&&c.ToothHeld,"dual rise commits before reentry");
        p.tooth=false;p.ReconcileRemoteMimicPassivesOnHost();
        Check(scans==1&&c.RingHeld&&!c.ToothHeld,"drop");
        p.tooth=true;p.ReconcileRemoteMimicPassivesOnHost();
        Check(scans==2,"tooth reacquired");
        c.EnsureLocalFloor(2);c.TrackLocal(42);c.TrackLocal(42);
        c.EnsureBrokenFloor(2);c.MarkBroken(42);
        p.hostFloorCounter++;p.ReconcileRemoteMimicPassivesOnHost();
        Check(scans==3&&c.IsLocal(42)&&c.HasBroken(42),"host floor isolated");
        p.IsClient=true;p.myFloor++;
        var st=new EnemyState();
        p.HandleClientMimicDeathCleanup(st);
        Check(!c.HasBroken(42)&&st.actor.IsGone&&c.IsLocal(42),"no listener; broken floor isolated");
        int calls=0;
        GameManager.Instance.PrimaryPlayer.OnChestBroken=delegate {
            calls++;
            Check(c.HasBroken(42),"record before callback");
            if(calls==1)p.HandleClientMimicDeathCleanup(st);
        };
        p.HandleClientMimicDeathCleanup(st);p.HandleClientMimicDeathCleanup(st);
        Check(calls==1,"reentrant/duplicate broken");
        p.myFloor++;p.HandleClientMimicDeathCleanup(st);
        Check(calls==2,"new floor reuses ID");
        bool entered,nested;
        ClientLocalGunDepletionChestOpenPrefix(chest,out entered);
        Check(!entered&&!c.IsLocal(42)&&c.HasBroken(42)&&c.RingHeld,"open floor isolated");
        c.TrackLocal(42);
        ClientLocalGunDepletionChestOpenPrefix(chest,out entered);
        Check(entered&&p.environmentState.replayingEnvironment,"local entry");
        ClientLocalGunDepletionChestOpenPrefix(chest,out nested);
        ClientLocalGunDepletionChestOpenFinalizer(chest,nested);
        Check(!nested&&p.environmentState.replayingEnvironment&&c.IsLocal(42),"inner finalizer is inert");
        bool threw=false;
        try { throw new InvalidOperationException("Open"); }
        catch(InvalidOperationException){threw=true;}
        finally { ClientLocalGunDepletionChestOpenFinalizer(chest,entered); }
        Check(threw&&!p.environmentState.replayingEnvironment&&!c.IsLocal(42),"exception restores replay and retires");
        c.TrackLocal(42);
        ClientLocalGunDepletionChestOpenPrefix(chest,out entered);
        ClientLocalGunDepletionChestOpenFinalizer(null,entered);
        Check(!p.environmentState.replayingEnvironment&&c.IsLocal(42),"null chest does not retire");
        MasteryWorldReset.ClearMasteryWorldRequestsAndMimics(p);
        Check(!c.RingHeld&&!c.ToothHeld&&!c.HasBroken(42)&&c.IsLocal(42),"mimic-only reset");
        MasteryWorldReset.ClearMasteryGunDepletionChests(p);
        Check(!c.IsLocal(42),"second reset");
        c.EnsureHostFloor(int.MinValue);c.RecordHeld(true,true);
        c.EnsureBrokenFloor(int.MinValue);c.MarkBroken(42);
        c.EnsureLocalFloor(int.MinValue);c.TrackLocal(42);
        MasteryWorldReset.ClearMasteryGunDepletionChests(p);
        Check(!c.IsLocal(42)&&c.HasBroken(42)&&c.RingHeld&&c.ToothHeld,"local-only reset first");
        MasteryWorldReset.ClearMasteryWorldRequestsAndMimics(p);
        Check(!c.HasBroken(42)&&!c.RingHeld&&!c.ToothHeld,"reset at sentinel");
        Console.WriteLine("PASS Q5: {0} C#5 checks, 3 domains, reentry, exceptional Open, both reset orders",checks);
    }
}
}
"@
$type=Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649' -PassThru |
    Where-Object Name -eq 'EtgMultiplayerPlugin'
$type::Run()
