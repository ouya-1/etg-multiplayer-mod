$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$source = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayBossRush.cs') -Raw
$combat = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RealPlayCombat.cs') -Raw
function Extract([string]$signature) {
    $start = $source.IndexOf($signature,[StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing $signature" }
    $open = $source.IndexOf('{',$start); $depth = 0
    for ($i=$open; $i -lt $source.Length; $i++) {
        if ($source[$i] -eq '{') { $depth++ }
        if ($source[$i] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $source.Substring($start,$i-$start+1) }
        }
    }
    throw 'Unclosed method'
}
$method = Extract 'private bool FullRunRushVictoryOwnsInput('
$terminal = Extract 'private bool FullRunRushTerminal('
$branch = 'if (FullRunRushVictoryOwnsInput(room))'
$inputBlock = [regex]::Match($combat,'if \(FullRunRushVictoryOwnsInput\(room\)\)\s*\{([^}]+)\}\s*else CombatTick\("fight", goal\);')
if (-not $inputBlock.Success) { throw 'Victory input branch not wired' }
if ($inputBlock.Groups[1].Value.Contains('ReleaseCombatInput') -or
    $inputBlock.Groups[1].Value.Contains('combatActive')) { throw 'Victory input branch stops observation' }
foreach ($clear in @('combatPlayer.forceFire = combatPlayer.forceFireDown = combatPlayer.forceFireUp = false;',
    'combatPlayer.forceAimPoint = null;', 'combatPlayer.usingForcedInput = false;',
    'combatPlayer.forcedInput = Vector2.zero;', 'combatHolding = false;')) {
    if (-not $inputBlock.Groups[1].Value.Contains($clear)) { throw "Missing input release: $clear" }
}
if ($combat.IndexOf($branch) -ge $combat.IndexOf('if (FullRunRushTerminal(room))')) { throw 'Terminal checked before input ownership' }
if (-not $combat.Contains('Time.realtimeSinceStartup > fightUntil') -or
    -not $combat.Contains('Combat requires native damage enabled')) { throw 'Combat deadline or damage assertion removed' }
$harness = @'
using System;
using System.Collections.Generic;
public class DraGunRoomPlaceable {}
public class RoomHandler {
    public bool dragun=true;
    public List<T> GetComponentsAbsoluteInRoom<T>() where T:new() {
        return dragun ? new List<T>{new T()} : new List<T>();
    }
}
public class Player { public RoomHandler CurrentRoom; }
public class Stage { public string departure="bossrush-victory"; }
public class Probe {
    bool FullRunBossRush=true, fullRunNativeVictory=true;
    Stage fullRunStage=new Stage();
    Player combatPlayer=new Player();
    Dictionary<string,object> fields=new Dictionary<string,object> {
        {"settlementPending",true},{"settlementFinalized",false},
        {"settlementVisible",false},{"settlementReason",(byte)2}
    };
    int enemies;
    T Field<T>(string key) { return (T)fields[key]; }
    List<int> CombatEnemies(RoomHandler room) { return new List<int>(new int[enemies]); }
    static int checks;
    static void Check(bool value,string name) { checks++; if(!value) throw new Exception("FAIL "+name); }
    public static void Main() {
        var p=new Probe(); var room=new RoomHandler(); p.combatPlayer.CurrentRoom=room;
        Check(p.FullRunRushVictoryOwnsInput(room),"native pending victory owns input");
        Check(!p.FullRunRushTerminal(room),"pending is not terminal success");
        p.fields["settlementFinalized"]=true; p.fields["settlementVisible"]=true;
        Check(p.FullRunRushVictoryOwnsInput(room) && p.FullRunRushTerminal(room),"finalized victory still owns input");
        p.fields["settlementPending"]=false; p.fields["settlementFinalized"]=false;
        Check(!p.FullRunRushVictoryOwnsInput(room),"no settlement");
        p.fields["settlementPending"]=true; p.fullRunNativeVictory=false;
        Check(!p.FullRunRushVictoryOwnsInput(room),"no native victory");
        p.fullRunNativeVictory=true; p.FullRunBossRush=false;
        Check(!p.FullRunRushVictoryOwnsInput(room),"ordinary route unaffected");
        p.FullRunBossRush=true; p.fullRunStage.departure="elevator";
        Check(!p.FullRunRushVictoryOwnsInput(room),"earlier floor unaffected");
        p.fullRunStage=null; Check(!p.FullRunRushVictoryOwnsInput(room),"missing stage");
        p.fullRunStage=new Stage(); room.dragun=false;
        Check(!p.FullRunRushVictoryOwnsInput(room),"not Dragun");
        room.dragun=true; p.enemies=1;
        Check(!p.FullRunRushVictoryOwnsInput(room),"live enemy prevents suppression");
        p.enemies=0; p.combatPlayer.CurrentRoom=new RoomHandler();
        Check(!p.FullRunRushVictoryOwnsInput(room),"remote room cannot own input");
        p.combatPlayer=null; Check(!p.FullRunRushVictoryOwnsInput(room),"missing player");
        Check(!p.FullRunRushVictoryOwnsInput(null),"missing room");
        Console.WriteLine("PASS BossRush victory input checks="+checks+" nativeUnityExecution=False");
    }
    METHODS
}
'@
Add-Type -TypeDefinition $harness.Replace('METHODS',$method+"`n"+$terminal) -Language CSharp
[Probe]::Main()
