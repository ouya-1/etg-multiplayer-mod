# W12-05: compile actual clock, pruning, and cleanup code, no Unity or on-disk assembly.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$s=[IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerEnemyBeamHold.cs'))
$b=[IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerProjectileReflectionLeaseDiscovery.cs'))
if ($s.Contains('partial class EtgMultiplayerPlugin') -or !$s.Contains('internal static class EnemyBeamHoldController') -or !$b.Contains('return enemyStates.ContainsKey(id);')) { throw 'beam binding' }
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$parse=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
foreach($src in $s,$b){$tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($src,$parse); if(@($tree.GetDiagnostics()|Where-Object Severity -eq Error).Count){throw 'C#5 syntax'}}
function Body($source,$type,$name){$tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$parse);$m=@($tree.GetRoot().DescendantNodes()|Where-Object { $_.Identifier.Text -ceq $type -and $_.GetType().Name -eq 'ClassDeclarationSyntax' }|ForEach-Object {$_.Members}|Where-Object { $_.Identifier.Text -ceq $name });if($m.Count -ne 1){throw "missing member $name"};$m[0].ToString()}
$constantNames='EnemyBeamHoldTipLeadSeconds','EnemyBeamHoldEnrollSeconds','EnemyBeamHoldMaxViews'
$constants=foreach($n in $constantNames){$m=[regex]::Match($s,'(?m)^        (?:private|internal) const [^\n]*?\b'+$n+' = [^;]+;');if(!$m.Success){throw $n};$m.Value}
$methods=foreach($n in 'EnemyBeamHoldTailPadSeconds','EnemyBeamHoldWindowEndUtcTicks','TickEnemyBeamHolds','ClearEnemyBeamHolds'){Body $s 'EnemyBeamHoldController' $n}
$fixture=@'
using System; using System.Collections.Generic;
class AIActor {public Health healthHaver = new Health();} class Health {public bool IsDead;}
class EnemyBeamHold {public AIActor actor=new AIActor(); public int forced; }
class Tail {public List<int> enemyBeamHoldExpired=new List<int>(); public float enemyBeamHoldEnrollTimer;}
class Time {public static int frameCount=0;}
class EtgMultiplayerPlugin {
 public bool BeamHoldClient=true; public long BeamHoldUtc=100; public Tail BeamHoldTail=new Tail();
 public Dictionary<int,EnemyBeamHold> BeamHolds=new Dictionary<int,EnemyBeamHold>();
 public Dictionary<int,AIActor> enemies=new Dictionary<int,AIActor>(); public int ended, advanced;
 public bool HasBeamHoldEnemy(int id){return enemies.ContainsKey(id);} public void TryEnrollEnemyBeamHolds(){}
}
public static class EnemyBeamHoldController {
 static readonly bool EnemyBeamHoldDisabled=false;
 static void AdvanceEnemyBeamHold(EtgMultiplayerPlugin p,EnemyBeamHold h){p.advanced++;}
 static void EndEnemyBeamHold(EtgMultiplayerPlugin p,EnemyBeamHold h,string why,bool force){if(!p.BeamHolds.ContainsValue(h))throw new Exception("removed before retire");p.ended++;}
 static int CountEnemyBeamHoldLive(EnemyBeamHold h){return 0;} static void LogEnemyBeamHold(EtgMultiplayerPlugin p,string s){}
'@ + [char]10 + ($constants -join [char]10) + [char]10 + ($methods -join [char]10) + [char]10 + @'
 public static void Run(){
 if(EnemyBeamHoldMaxViews!=4 || EnemyBeamHoldTailPadSeconds(0)!=0 || EnemyBeamHoldTailPadSeconds(float.PositiveInfinity)!=0 || EnemyBeamHoldTailPadSeconds(float.NaN)!=0 || Math.Abs(EnemyBeamHoldTailPadSeconds(6f)-1f/6f)>1e-5f)throw new Exception("duration");
 if(EnemyBeamHoldWindowEndUtcTicks(100,0,0,-30)!=100 || EnemyBeamHoldWindowEndUtcTicks(100,1000000000000L,90,8)!=1000000000108L || EnemyBeamHoldWindowEndUtcTicks(100,8,130,4)!=134)throw new Exception("deadline");
 var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin(); var old=new EnemyBeamHold();var fresh=new EnemyBeamHold();
 a.BeamHolds[7]=old;a.enemies[7]=fresh.actor;old.actor.healthHaver.IsDead=true;b.BeamHolds[7]=fresh;b.enemies[7]=fresh.actor;
 TickEnemyBeamHolds(a,0f); if(a.ended!=1 || a.BeamHolds.Count!=0 || b.BeamHolds.Count!=1 || b.ended!=0)throw new Exception("old lifetime/instance");
 TickEnemyBeamHolds(b,0f);if(b.advanced!=1)throw new Exception("replacement");
 ClearEnemyBeamHolds(b);ClearEnemyBeamHolds(b);if(b.ended!=1||b.BeamHolds.Count!=0)throw new Exception("repeat clear");
 }}
'@
$types=Add-Type -TypeDefinition $fixture -Language CSharp -CompilerOptions '/langversion:5','/nowarn:0649' -PassThru
$type=@($types|Where-Object Name -eq EnemyBeamHoldController); if($type.Count -ne 1){throw 'missing compiled test'}
$type[0].GetMethod('Run').Invoke($null,$null)
'PASS W12-05: four views, tail and UTC boundaries, replacement, two plugins and ordered idempotent clear'
