param()
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$source = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayFullRun.cs'))
$combat = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayCombat.cs'))
$signature = 'private Vector2 FullRunBossWalkGoal(RoomHandler room, Vector2 interior)'
$at = $source.IndexOf($signature, [StringComparison]::Ordinal)
if ($at -lt 0) { throw 'Assembly walk helper missing' }
$open = $source.IndexOf('{', $at); $depth = 0; $method = $null
for ($i = $open; $i -lt $source.Length; $i++) {
    if ($source[$i] -eq '{') { $depth++ }
    if ($source[$i] -eq '}') {
        $depth--
        if ($depth -eq 0) { $method = $source.Substring($at, $i - $at + 1); break }
    }
}
if (-not $method) { throw 'Assembly walk helper unclosed' }
foreach ($contract in @(
    'Vector2 nextGoal = FullRunMode ? FullRunBossWalkGoal(room, goal) : goal;',
    'CombatTick("walk", walkGoal); yield return null;',
    'combatPath.Clear(); combatPathAt = 0; combatRepathAt = 0f;',
    'combatAvoidUntil = 0f; combatProgressAt = Time.realtimeSinceStartup;',
    'throw new TimeoutException("Combat native room walk " + room.GetRoomName())',
    'while (combatPlayer.CurrentRoom != room || Vector2.Distance(combatPlayer.CenterPosition, goal) > 3f)'
)) {
    if (-not $combat.Contains($contract)) { throw "Walk integration missing: $contract" }
}
$out = Join-Path $project ('build/assembly-walk-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
foreach ($name in @('RealPlayFullRun.cs','RealPlayCombat.cs','test_fullrun_assembly_walk.ps1')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $out
}
$harness = @'
using System;
using System.Collections;
using System.Reflection;
public struct Vector2 {
    public float x,y;
    public Vector2(float a,float b) { x=a;y=b; }
}
public static class Time { public static float realtimeSinceStartup=10f; }
public class PrototypeDungeonRoom { public enum RoomCategory { NORMAL,BOSS } }
public class Area { public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory; }
public class RoomHandler {
    public Area area=new Area();
    public string GetRoomName() { return "room"; }
}
public class Player { public RoomHandler CurrentRoom; public Vector2 CenterPosition; }
public class Gate {
    public RoomHandler room; public bool bound=true; public byte phase;
    public Vector2 meeting=new Vector2(87.5f,85.5f);
}
public class RealPlayProbe {
    private Player combatPlayer=new Player();
    private Hashtable gates=new Hashtable();
    private float combatMoveLogAt=0;
    private T Field<T>(string name) { if(name!="bossAssemblies") throw new Exception("foreign field"); return (T)(object)gates; }
    private T Member<T>(object o,string name) { return (T)o.GetType().GetField(name).GetValue(o); }
    private void Log(string s) {}
    METHOD
    private static int checks;
    private static void Equal(Vector2 a, Vector2 b,string why) {
        checks++; if(a.x!=b.x || a.y!=b.y) throw new Exception("FAIL "+why);
    }
    public static int Main() {
        try {
            var p=new RealPlayProbe();
            var room=new RoomHandler();
            room.area.PrototypeRoomCategory=PrototypeDungeonRoom.RoomCategory.BOSS;
            var foyer=new RoomHandler();
            p.combatPlayer.CurrentRoom=foyer;
            p.combatPlayer.CenterPosition=new Vector2(93.5f,93f);
            var interior=new Vector2(93.5f,110.5f);
            Equal(p.FullRunBossWalkGoal(foyer,interior),interior,"ordinary room");
            Equal(p.FullRunBossWalkGoal(room,interior),p.combatPlayer.CenterPosition,"unbound wait");
            var gate=new Gate(); gate.room=room; p.gates[1]=gate;
            Equal(p.FullRunBossWalkGoal(room,interior),gate.meeting,"sealed doorway returns to meeting");
            p.combatPlayer.CenterPosition=gate.meeting;
            Equal(p.FullRunBossWalkGoal(room,interior),gate.meeting,"first walk stays at meeting");
            gate.phase=1;
            p.combatPlayer.CenterPosition=new Vector2(88,86);
            Equal(p.FullRunBossWalkGoal(room,interior),p.combatPlayer.CenterPosition,"boarding yields");
            gate.phase=2;
            Equal(p.FullRunBossWalkGoal(room,interior),interior,"committed interior");
            gate.phase=0;
            p.combatPlayer.CurrentRoom=room;
            Equal(p.FullRunBossWalkGoal(room,interior),interior,"native arrival");
            p.combatPlayer.CurrentRoom=foyer;
            gate.room=foyer;
            Equal(p.FullRunBossWalkGoal(room,interior),p.combatPlayer.CenterPosition,"foreign gate");
            gate.room=room; gate.bound=false;
            Equal(p.FullRunBossWalkGoal(room,interior),p.combatPlayer.CenterPosition,"unbound gate");
            if(gate.phase!=0 || gate.bound || gate.room!=room) throw new Exception("FAIL observation mutated gate");
            Console.WriteLine("PASS "+checks); return 0;
        } catch(Exception e) { Console.WriteLine(e.Message); return 1; }
    }
}
'@
$cases = @(
    @('baseline','','',''),
    @('old-interior','return phase == 0 ? meeting : combatPlayer.CenterPosition;','return interior;','sealed doorway returns to meeting'),
    @('missing-binding',' || !Member<bool>(gate, "bound")','','unbound gate'),
    @('foreign-gate','Member<RoomHandler>(gate, "room") != room || ','','foreign gate'),
    @('early-release','phase >= 2','phase >= 1','boarding yields'),
    @('never-release','if (phase >= 2) return interior;','','committed interior'),
    @('arrival','room == combatPlayer.CurrentRoom || ','','native arrival'),
    @('missing-gate','return combatPlayer.CenterPosition;','return interior;','unbound wait')
)
foreach ($case in $cases) {
    $body=$method
    if ($case[1]) {
        if (-not $body.Contains($case[1])) { throw "Mutation target missing: $($case[0])" }
        $body=$body.Replace($case[1],$case[2])
    }
    $file=Join-Path $out ($case[0]+'.cs'); $exe=Join-Path $out ($case[0]+'.exe')
    [IO.File]::WriteAllText($file,$harness.Replace('METHOD',$body))
    $compile=@(& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -langversion:5 "-out:$exe" $file 2>&1)
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $compile" }
    $log=@(& $exe 2>&1); $exit=$LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $out ($case[0]+'.log'))
    if ($case[3]) {
        if ($exit -eq 0 -or -not ($log -match [regex]::Escape("FAIL "+$case[3]))) { throw "Mutation escaped: $($case[0]) $log" }
    } elseif ($exit -ne 0) { throw "Baseline failed: $log" }
}
$result=[ordered]@{status='PASS';checks=9;integrationChecks=6;mutants=7;nativeUnityExecution=$false;output=$out}
$result | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json')
$result
