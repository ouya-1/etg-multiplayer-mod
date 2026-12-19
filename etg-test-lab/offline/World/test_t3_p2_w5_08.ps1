#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference='Stop'
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.dll"
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
$opt=[CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$src=(Resolve-Path -LiteralPath "$PSScriptRoot/../../../src").Path
$keys='chestCarryFloor','chestCarryPlanAt','chestCarryLogSuppressed'
$targets=@('World/EtgMultiplayerChestCarry.cs','World/EtgMultiplayerChestCarrySource.cs','Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs','World/EtgMultiplayerChestCarryFloorPlanCore.cs')
$parts=@{}; $refs=0; $ownerCount=0
function Scan([string]$s,[string]$path){
    $tree=[CSharpSyntaxTree]::ParseText($s,$opt,$path)
    if ($s -cnotmatch 'chestCarry(Floor|PlanAt|LogSuppressed)|ChestCarryFloorPlanCore|\\[uU]') {return}
    $r=$tree.GetRoot(); $core=$null
    if($path -cin $targets){
        foreach($d in $tree.GetDiagnostics()){if($d.Severity -eq 'Error'){throw "$path : $d"}}
        $parts[$path]=$r.Members[0].Members[0]
    }
    if($path -ceq $targets[3]){
        $core=$parts[$path]
        if($core.Identifier.ValueText -cne 'ChestCarryFloorPlanCore' -or $core.Modifiers.ToString() -cne 'internal sealed' -or $core.Parent -isnot [NamespaceDeclarationSyntax] -or $core.Parent.Name.ToString() -cne 'EtgMultiplayer' -or $core.Parent.Members.Count -ne 1){throw 'Core type'}
        $fields=@(foreach($m in $core.Members){
            if($m -is [FieldDeclarationSyntax]){
                if($m.ToString() -ceq 'private const float ChestCarryFloorPlanDelay = 1f;'){continue}
                if($m.Modifiers.ToString() -cne 'private' -or $m.Declaration.Type.ToString() -cnotin 'int','float','long'){throw "mutable/static field: $m"}
                $m.Declaration.Variables[0].Identifier.ValueText
            }elseif($m -is [MethodDeclarationSyntax]){
                if($m.Modifiers.ToString() -cne 'public' -or $m.ReturnType.ToString() -cnotin 'void','bool','long' -or $m.ParameterList.ToString() -match '\b(ref|out)\b'){throw "Core method surface: $m"}
            }elseif($m -is [PropertyDeclarationSyntax]){
                if($m.Modifiers.ToString() -cne 'public' -or $m.Type.ToString() -cnotin 'bool','string' -or $m.AccessorList.Accessors.Count -ne 1 -or $m.AccessorList.Accessors[0].Keyword.Text -cne 'get'){throw "Core property surface: $m"}
            }else{throw "unexpected Core member: $m"}
        })
        if($fields.Count -ne 3 -or (Compare-Object $keys $fields -CaseSensitive)){throw 'Core fields'}
    }
    foreach($tr in $r.DescendantTrivia()){if($tr.RawKind -eq [int][SyntaxKind]::DisabledTextTrivia -and $tr.ToString() -cmatch 'chestCarry(Floor|PlanAt|LogSuppressed)|ChestCarryFloorPlanCore|\\[uU]'){throw "unaudited disabled use: $path"}}
    foreach($t in $r.DescendantTokens()){
        $name=$t.ValueText
        if($name -cin $keys){
            if(!$core -or !$core.Span.Contains($t.Span)){throw "External field: $path $name"}
            continue
        }
        if($name -cne 'chestCarryFloorPlan'){continue}
        $n=$t.Parent
        if($path -ceq $targets[0] -and $n -is [VariableDeclaratorSyntax] -and $n.Parent.Parent.ToString() -ceq 'private readonly ChestCarryFloorPlanCore chestCarryFloorPlan = new ChestCarryFloorPlanCore();'){++$script:ownerCount; continue}
        if($path -cnotin $targets[0..2] -or $n.Parent -isnot [MemberAccessExpressionSyntax] -or !$n.Parent.Expression.Span.Equals($n.Span)){throw "Core alias: $path"}
        foreach($p in $n.Ancestors()){
            if(($p -is [ArgumentSyntax] -and $p.RefKindKeyword.ValueText -in 'ref','out') -or ($p -is [AssignmentExpressionSyntax] -and $p.Left.Span.Contains($n.Span)) -or (($p -is [PrefixUnaryExpressionSyntax] -or $p -is [PostfixUnaryExpressionSyntax]) -and $p.OperatorToken.Text -in '++','--','&')){throw "External mutation: $path"}
            if($p -is [StatementSyntax]){break}
        }
        ++$script:refs
    }
}
$files=@(Get-ChildItem -LiteralPath $src -File -Recurse -Filter '*.cs')
foreach($f in $files){Scan ([IO.File]::ReadAllText($f.FullName)) ([IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/'))}
if($ownerCount -ne 1){throw "owner count $ownerCount"}
$bad='chestCarryFloor=9;','F(out chestCarryPlanAt);','++chestCarryLogSuppressed;','F(ref \u0063hestCarryFloor);','var alias=chestCarryFloorPlan;'
foreach($b in $bad){try{Scan "class X{void Bad(){ $b }}" 'Negative.cs'}catch{if($_.Exception.Message -match '^(External field|Core alias):'){continue};throw};throw "missed negative $b"}
function Member($path,$name){$m=@($parts[$path].Members | Where-Object {$_.Identifier.ValueText -ceq $name}); if($m.Count -ne 1){throw "expected $path $name"}; $m[0].ToString()}
function Order([string]$s,[string[]]$terms){$i=0; foreach($term in $terms){$n=$s.IndexOf($term,$i,[StringComparison]::Ordinal); if($n -lt 0){throw "missing/misordered $term"}; $i=$n+$term.Length}}
$a=$targets[0]
Order (Member $a 'TakeOverChestCarry') @('RegisterHostLocalCarry(','RecordHostFloor(hostFloorCounter);','ScheduleFloorPlan(Time.unscaledTime);')
Order (Member $a 'OnChestCarryFloorLoaded') @('if (IsClient)','return;','RecordHostFloor(hostFloorCounter);','ScheduleFloorPlan(Time.unscaledTime);','ChestCarryChestos(item)')
Order ($parts[$a].ToString()) @('PublishChestCarrySource(source, sourceRecord','else if (chestCarryFloorPlan.IsIdle)','ScheduleFloorPlan(Time.unscaledTime);','SendChestCarryAck(')
Order (Member $targets[1] 'ClearHostChestCarries') @('hostChestCarries.Clear();','hostCarryResolvePacketOrder.Clear();','chestCarryFloorPlan.ClearHostRecords();')
Order (Member $targets[2] 'ClearEnemies') @('environmentState.environmentLogLast.Clear();','chestCarryLogLast.Clear();','environmentState.logSuppression.ResetAfterChestClear(chestCarryFloorPlan.ClearSuppressedLogs());')
$core=$parts[$targets[3]].ToString()
Order $core @('ClearHostRecords()','chestCarryFloor = -1;','chestCarryPlanAt = 0f;')
$envTree=[CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerEnvironmentState.cs')),$opt)
if($envTree.GetRoot().ContainsDiagnostics){throw 'EnvironmentState parse'}
$envLog=@($envTree.GetRoot().Members[0].Members | Where-Object {$_.Identifier.ValueText -ceq 'EnvironmentLogSuppressionCore'})
if($envLog.Count -ne 1){throw 'EnvironmentLogSuppressionCore owner'}
$fixture=@(
'using System; using System.Collections.Generic; using EtgMultiplayer;'
($parts[$targets[3]].Parent.ToString())
('namespace EtgMultiplayer {'+$envLog[0].ToString()+'}')
'public sealed class ChestFloorPlanProbe {'
($parts[$a].Members | Where-Object {$_ -is [FieldDeclarationSyntax] -and $_.Declaration.Variables[0].Identifier.ValueText -cin 'ChestCarrySpawnsPerFrame','chestCarryFloorPlan','chestCarryLogLast'} | ForEach-Object {$_.ToString()})
(Member $a 'TickChestCarryPlan')
(Member $a 'ChestCarryLog')
@'
static class Time { public static float unscaledTime; }
static class Dungeon { public static bool IsGenerating; }
class Peer { public int assignedSlot,loadedFloor; }
class HostChestCarry { public int floorReceived,slot; public uint token; public bool done; }
Dictionary<int,Peer> peers=new Dictionary<int,Peer>();
Dictionary<long,HostChestCarry> hostChestCarries=new Dictionary<long,HostChestCarry>(); List<long> hostChestCarryOrder=new List<long>();
int hostFloorCounter=7,calls,remembered; bool finish,throwLog; string last;
int ProcessHostCarry(HostChestCarry c,int budget){calls++;c.done=finish;return budget;}
bool CarryFullyDecided(HostChestCarry c){return c.done;}
void RememberResolvedCarryToken(uint token,int slot){remembered++;}
void LogBoth(string message){if(throwLog)throw new InvalidOperationException();last=message;}
static int checks;
static void Check(bool yes,string name){if(!yes)throw new Exception(name);++checks;}
public static int Run(){
 var a=new ChestFloorPlanProbe(); var b=new ChestFloorPlanProbe(); var c=a.chestCarryFloorPlan;
 Check(c.IsHostFloor(-1)&&c.IsIdle&&!c.IsWaiting(0)&&c.IsWaiting(-0.01f)&&c.SuppressionSuffix=="","exact defaults");
 Time.unscaledTime=10;a.TickChestCarryPlan();Check(c.IsHostFloor(7)&&c.IsWaiting(10.99f)&&!c.IsWaiting(11f),"floor/schedule");
 Dungeon.IsGenerating=true;Time.unscaledTime=11;a.TickChestCarryPlan();Check(c.IsWaiting(11.24f)&&!c.IsWaiting(11.25f),"generation delay");
 Dungeon.IsGenerating=false;Time.unscaledTime=11.25f;a.peers[1]=new Peer {assignedSlot=1,loadedFloor=6};
 a.hostChestCarryOrder.Add(1);a.hostChestCarries[1]=new HostChestCarry{floorReceived=6,slot=1,token=8};
 a.TickChestCarryPlan();Check(a.calls==0&&!c.IsIdle,"peer barrier");a.peers[1].loadedFloor=7;
 a.TickChestCarryPlan();Check(a.calls==1&&!c.IsIdle&&!c.IsWaiting(11.25f),"unresolved budget continues");
 a.finish=true;a.TickChestCarryPlan();Check(a.calls==2&&a.remembered==1&&!c.IsIdle&&a.hostChestCarryOrder.Count==0,"resolved budget continues");
 a.TickChestCarryPlan();Check(c.IsIdle&&a.calls==2,"completed traversal clears");
 a.ChestCarryLog("k","first");a.ChestCarryLog("k","second");a.ChestCarryLog("k","third");
 Check(a.last=="first"&&c.SuppressionSuffix==" (+2 suppressed)","rate limit");
 c.ScheduleFloorPlan(50);c.ClearHostRecords();Check(c.IsHostFloor(-1)&&c.IsIdle&&c.SuppressionSuffix==" (+2 suppressed)","host clear independent");
 Time.unscaledTime+=1;a.throwLog=true;try{a.ChestCarryLog("k","error");}catch(InvalidOperationException){}
 Check(c.SuppressionSuffix==" (+2 suppressed)","no clear on failed output");a.throwLog=false;Time.unscaledTime+=1;a.ChestCarryLog("k","actual");
 Check(a.last=="actual (+2 suppressed)"&&c.SuppressionSuffix=="","clear after output");
 c.RecordHostFloor(99);c.ScheduleFloorPlan(50);c.CountSuppressedLog();Check(c.ClearSuppressedLogs()==0&&c.SuppressionSuffix==""&&!c.IsIdle&&c.IsHostFloor(99),"enemy reset independent");
 Check(b.chestCarryFloorPlan.IsHostFloor(-1)&&b.chestCarryFloorPlan.IsIdle&&b.chestCarryFloorPlan.SuppressionSuffix=="","two plugin instances");
 var envLog=new EnvironmentLogSuppressionCore();envLog.ResetAfterChestClear(3);
 Check(envLog.SuppressionSuffix==" (+3 suppressed)","environment preserves supplied count");
 c.CountSuppressedLog();envLog.ResetAfterChestClear(c.ClearSuppressedLogs());
 Check(envLog.SuppressionSuffix==""&&c.SuppressionSuffix=="","chest clear resets both log counters");
 return checks;
}}
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5'
$checks=[ChestFloorPlanProbe]::Run()
"PASS T3-P2-W5-08: Roslyn files=$($files.Count); direct fields=3->1; private Core fields=3; external field reads/writes/ref-out=0/0/0; owner uses=$refs; negatives=$($bad.Count); integration order=6; C#5 runtime checks=$checks"
