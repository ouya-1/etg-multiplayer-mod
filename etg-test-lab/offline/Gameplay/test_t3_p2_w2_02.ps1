#requires -Version 7
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$base=Join-Path $root 'src/Gameplay/Combat/EtgMultiplayer'
$opts=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse($s){[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opts)}
function Check($ok,$why){if(!$ok){throw $why}}
$old='projectileLateCreateRecovered|ownerResourceIndexSize|projectileCreateTombstoneSkips|trapAuthoritySeenAt|projectileUnknownRemovals|projectileLateCreateExpired|enemyBulletTemplateResources|enemyBulletTemplateLiveRefs|enemyBulletTemplatePendingRefs'.Split('|')
$path=$base+'ProjectilesState.cs'
$state=Parse ([IO.File]::ReadAllText($path))
$members=$state.GetRoot().Members[0].Members[0].Members
$core=$members|Where-Object {$_.Identifier.ValueText -ceq 'ProjectileReplicaMetricsCore'}
Check (($core.Modifiers.Text -join ' ') -ceq 'private sealed') 'core'
$fields=@($core.Members|Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]})
$names=foreach($f in $fields){
 Check (($f.Modifiers.Text -join ' ') -ceq 'private') 'exposed'
 foreach($v in $f.Declaration.Variables){$v.Identifier.ValueText}
}
Check (!(Compare-Object $names $old)) 'core fields'
$parts=foreach($m in $members){
 if($m -eq $core -or $m.ToString().Contains('replicaMetrics')){$m.ToString()}
}
Check ($parts -ccontains 'private readonly ProjectileReplicaMetricsCore replicaMetrics = new ProjectileReplicaMetricsCore();') 'owner'
$direct=0
foreach($m in $members){
 if($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    ($m.Modifiers.Text -join ' ') -notmatch 'static|const'){$direct+=$m.Declaration.Variables.Count}
}
$props=@($members|Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -and $_.Identifier.ValueText -cin $old})
Check ($props.Count -eq 9) 'missing state getters'
foreach($p in $props){
 $type=if($p.Identifier.ValueText -ceq 'trapAuthoritySeenAt'){'float'}else{'long'}
 Check ($p.Type.ToString() -ceq $type -and $p.Modifiers.Text -eq 'internal' -and
        $p.AccessorList.Accessors.Count -eq 1 -and $p.AccessorList.Accessors[0].Keyword.Text -ceq 'get') "invalid getter $p"
}
$commands='RecordCreateTombstoneSkip','RecordUnknownRemoval','RecordLateCreateRecovery','RecordLateCreateExpiry',
 'ObserveTrapAuthority','SampleOwnerIndex','SampleTemplates','ResetRemovalEvents','ResetLateCreateEvents',
 'ResetOwnerIndex','ResetTrapAuthority','ResetTemplates'
$reads=@()
foreach($m in $core.Members){
 if($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]){continue}
 if($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]){
  Check ($m.Type.ToString() -cin 'long','float' -and $m.AccessorList.Accessors.Count -eq 1 -and
    $m.AccessorList.Accessors[0].Keyword.Text -ceq 'get') "mutable core view: $m"
  $reads+=$m.Identifier.ValueText
 }else{
  Check ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
    $m.Identifier.ValueText -cin $commands -and $m.ReturnType.ToString() -ceq 'void' -and
    $m.ParameterList.ToString() -notmatch '\b(ref|out)\b') "unexpected core API: $m"
 }
}
function Bad($tree){
 foreach($t in $tree.GetRoot().DescendantTokens()){
  if($t.ValueText -cnotin $old -and $t.ValueText -cne 'replicaMetrics'){continue}
  if($tree -eq $state -and $core.Span.Contains($t.Span)){continue}
  $n=$t.Parent
  if($t.ValueText -ceq 'replicaMetrics'){
   if($tree -eq $state -and $n.Parent.Parent.ToString() -ceq $parts[0]){continue}
   if($tree -eq $state -and $n.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax]){
    $name=$n.Parent.Name.ToString()
    if($name -cin $commands -and $n.Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]){continue}
    if($name -cin $reads -and $n.Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax]){continue}
   }
  }elseif($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]){
   if($tree -eq $state -and $n.AccessorList.Accessors.Count -eq 1 -and $n.AccessorList.Accessors[0].Keyword.Text -eq 'get'){continue}
  }elseif($n.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax]){
   $a=$n.Parent
   while($a.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax]){$a=$a.Parent}
   $p=$a.Parent
   if($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $p.Left -eq $a){$t.ValueText;continue}
   if($p.OperatorToken.Text -in '++','--' -or $p.RefKindKeyword.Text -in 'ref','out'){$t.ValueText}
   continue
  }
  $t.ValueText
 }
}
$files=@(Get-ChildItem (Join-Path $root src) -File -Recurse -Filter '*.cs')
foreach($file in $files){
 $s=[IO.File]::ReadAllText($file.FullName)
 $tree=if($file.FullName -eq $path){$state}else{Parse $s}
 if($s -cnotmatch 'projectileLateCreate|ownerResourceIndexSize|projectileCreateTombstone|trapAuthoritySeenAt|projectileUnknownRemovals|enemyBulletTemplate|replicaMetrics|\\[uU]'){continue}
 $issues=@(Bad $tree)
 Check (!$issues.Count) "$file $issues"
}
foreach($probe in 's.projectileUnknownRemovals++;','s.trapAuthoritySeenAt=0;','s.enemyBulletTemplateLiveRefs+=1;','F(ref s.ownerResourceIndexSize);','F(out s.projectileLateCreateExpired);','F(s.replicaMetrics);'){
 Check (@(Bad (Parse "class D { void M(){ $probe } }")).Count -eq 1) $probe
}
function Ordered($file,$tokens){
 $s=[IO.File]::ReadAllText($base+$file+'.cs')
 $i=0
 foreach($t in $tokens){$i=$s.IndexOf($t,$i); Check ($i -ge 0) $t; $i+=$t.Length}
}
Ordered 'ProjectileCaptureLedgerCore' @('void ResetLateCreateAttempts()', 'projectileLateCreateAttempted = 0;', 'void ResetTrapIndex()', 'trapBulletIndexNextScanAt = 0f;')
Ordered 'Projectiles' @('void ClearProjectileState()', 'ResetRemovalEvents();','captureLedger.ResetLateCreateAttempts();', 'ResetLateCreateEvents();','enemyBulletTemplates.Clear();','ownerResourceKeys.Clear();','ResetOwnerIndex();','captureLedger.ResetTrapIndex();','ResetTrapAuthority();','cartTurretAimLogAt.Clear();','ResetTemplates();','projectileSendTimer = 0f;')
Ordered 'ProjectileReplicaLifecycle' @('if (CreateRemoteProjectile(port, state))','lateCreateProjectileIds.Remove(state.id)) port.State.RecordLateCreateRecovery();','ownerResourceKeys[state.owner] = candidate;', 'SampleOwnerIndex();','RecordCreateTombstoneSkip();','clientTrapModuleReplicas++;','else','ObserveTrapAuthority();','if (!known) port.State.RecordUnknownRemoval();','RecordUnknownRemoval();','RecordLateCreateExpiry();','RecordLateCreateExpiry();','void RefreshResourceTelemetry(Port port)', 'ReferencedResourceKeys(port, out liveRefs, out pendingRefs);','SampleTemplates(liveRefs, pendingRefs);','SampleOwnerIndex();')
$bridge=[IO.File]::ReadAllText($base+'ProjectileTrapBridge.cs')
Check ([regex]::Matches($bridge,'Time\.unscaledTime - projectilesState\.trapAuthoritySeenAt <= TrapAuthorityWindowSeconds').Count -eq 2) 'only bank suppression and telemetry use the turret window'
Ordered 'ProjectileTrapBridge' @('void HandleTrapBankProjectile(', 'bool authorityOpen = Time.unscaledTime - projectilesState.trapAuthoritySeenAt <= TrapAuthorityWindowSeconds;', 'TrapSuppressionAllowed(authorityOpen, resolvable)', 'uint RegisterProjectileTrapModuleShots(', 'trap == replayed && authoredHash != 0', 'TrapSuppressionAllowed(hostDriven, resolvable)', 'void LogTrapAuthority()', 'Time.unscaledTime - projectilesState.trapAuthoritySeenAt <= TrapAuthorityWindowSeconds ? 1 : 0')
$lifecycle=[IO.File]::ReadAllText($base+'ProjectileReplicaLifecycle.cs')
$refresh=@((Parse $lifecycle).GetRoot().DescendantNodes() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'RefreshResourceTelemetry' -and $_.ParameterList.Parameters.Count -eq 1})
Check ($refresh.Count -eq 1) 'unique port-based resource telemetry'
$refresh=$refresh[0] |
 Where-Object {$_.Identifier.ValueText -ceq 'RefreshResourceTelemetry'}
Check ($null -ne $refresh) 'missing resource telemetry'
$fixture=@"
using System;
using System.Collections.Generic;
public class Metrics02 {
 static class Time { internal static float unscaledTime; }
 List<int> ownerResourceKeys=new List<int>(), enemyBulletTemplates=new List<int>();
 $($parts -join [Environment]::NewLine)
 Metrics02 projectilesState { get { return this; } }
 int live, pending;
 internal struct Port { internal Metrics02 State; }
 void ReferencedResourceKeys(Port port,out int l, out int p) { l=live; p=pending; }
 $refresh
 void Expect(long a,long b,long c,long d,long i,float t,long r,long l,long p){
  if(projectileCreateTombstoneSkips!=a || projectileUnknownRemovals!=b ||
     projectileLateCreateRecovered!=c || projectileLateCreateExpired!=d ||
     ownerResourceIndexSize!=i || trapAuthoritySeenAt!=t ||
     enemyBulletTemplateResources!=r || enemyBulletTemplateLiveRefs!=l || enemyBulletTemplatePendingRefs!=p)
    throw new Exception("metrics mismatch");
 }
 public static void Run(){
  var a=new Metrics02(); var b=new Metrics02();
  a.Expect(0,0,0,0,0,0,0,0,0);
  for(int i=0;i<4;i++){
   if(i<1)a.RecordCreateTombstoneSkip();
   if(i<2)a.RecordUnknownRemoval();
   if(i<3)a.RecordLateCreateRecovery();
   a.RecordLateCreateExpiry();
  }
  Time.unscaledTime=9.5f; a.ObserveTrapAuthority();
  a.ownerResourceKeys.Add(1); a.SampleOwnerIndex();
  a.Expect(1,2,3,4,1,9.5f,0,0,0);
  a.ownerResourceKeys.Add(2);
  a.enemyBulletTemplates.Add(1);
  a.live=10; a.pending=20; a.RefreshResourceTelemetry(new Port {State=a});
  a.Expect(1,2,3,4,2,9.5f,1,10,20);
  a.ownerResourceKeys.Remove(2);
  a.live=5; a.pending=6; a.RefreshResourceTelemetry(new Port {State=a});
  a.Expect(1,2,3,4,1,9.5f,1,5,6);
  b.Expect(0,0,0,0,0,0,0,0,0);
  b.RecordUnknownRemoval();
  a.ResetRemovalEvents(); a.Expect(0,0,3,4,1,9.5f,1,5,6);
  a.ResetLateCreateEvents(); a.Expect(0,0,0,0,1,9.5f,1,5,6);
  a.ResetOwnerIndex(); a.Expect(0,0,0,0,0,9.5f,1,5,6);
  a.ResetTrapAuthority(); a.Expect(0,0,0,0,0,0,1,5,6);
  a.ResetTemplates(); a.Expect(0,0,0,0,0,0,0,0,0);
  b.Expect(0,1,0,0,0,0,0,0,0);
 }
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5'
[Metrics02]::Run()
"PASS T3-P2-W2-02 Roslyn=$($files.Count) stateFields=$direct fields=9 getters=9 externalWrites=0 ref/out=0 negatives=6 C#5 defaults isolation events trap bridge=2 turret windows, module replay checked separately; snapshots ordered-reset"
