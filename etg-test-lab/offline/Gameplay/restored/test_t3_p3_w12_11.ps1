#requires -Version 7.0
$ErrorActionPreference='Stop'
foreach ($lib in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') { Add-Type -Path (Join-Path $PSHOME "$lib.dll") }
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
function Parse($name) {
    $t=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $root $name)),$opt)
    if(@($t.GetDiagnostics()|Where-Object Severity -eq Error).Count){throw "$name C#5 syntax"}
    $t.GetRoot()
}
$u=Parse 'src/Gameplay/Combat/EtgMultiplayerEnemyForm.cs'
$v=Parse 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerSpecialBosses.cs'
$s=$u.Members[0].Members|Where-Object {$_.Identifier.Text -ceq 'EnemyFormReplication'}
if($s.Modifiers.ToString() -cne 'internal static'){throw 'service owner'}
$methods=@($s.Members|Where-Object {$_.Identifier.Text -cin 'TryRecord','AcceptSequence','BatchReady'}|ForEach-Object ToString)
if($methods.Count -ne 3){throw 'missing real gates'}
$read=($s.Members|Where-Object {$_.Identifier.Text -ceq 'ReadEnemyForm'}).ToString()
if(!$read.Contains('if (adapter == EnemyFormWire.AdapterNone) return false;')){throw 'missing no-adapter guard'}
$fixture=@'
using System;
public class W1211 {
 public static class EnemyFormWire { public struct Record { public ushort id; public byte adapter,state,flags,shadowAlpha,seq; } }
 MEMBERS
 public static int Run() {
   EnemyFormWire.Record a=new EnemyFormWire.Record(), b;
   if(!TryRecord(123,7,4,2,81,false,false,a,out b) || b.id!=123 || b.seq!=1 || b.flags!=2 || b.state!=4 || b.shadowAlpha!=81) throw new Exception("initial");
   a=b; if(TryRecord(123,7,4,2,81,false,true,a,out b))throw new Exception("unchanged");
   if(!TryRecord(123,7,4,2,81,true,true,a,out b)||b.seq!=1)throw new Exception("refresh");
   a.seq=255;if(!TryRecord(123,7,4,2,82,false,true,a,out b)||b.seq!=1)throw new Exception("changed alpha/wrap");
   if(BatchReady(0)||BatchReady(63)||!BatchReady(64)||!BatchReady(65))throw new Exception("batch boundary");
   if(!AcceptSequence(1,255)||!AcceptSequence(17,17)||AcceptSequence(1,2)||AcceptSequence(129,1)||!AcceptSequence(128,1))throw new Exception("sequence");
   return 6;
 }
}
'@
$fixture=$fixture.Replace('MEMBERS',($methods -join [Environment]::NewLine))
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5'
"PASS W12-11 C#5: $([W1211]::Run()) record/batch/sequence groups; no-adapter guard verified."

# Require a physical partial removal, not a second partial in a new source file.
$remaining=@($u.DescendantNodes()|Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
    $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
})
if ($remaining.Count -ne 0) { throw "W12-11 EnemyForm.cs still contains $($remaining.Count) Plugin declaration(s)" }
$owners=Parse 'src/Gameplay/Combat/EtgMultiplayerEnemyReplicaLifecycle.cs'
$plugin=@($owners.Members[0].Members|Where-Object {$_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'})
if ($plugin.Count -ne 1 -or $plugin[0].Modifiers.Text -notcontains 'partial') { throw 'missing existing EnemyReplicaLifecycle Plugin owner' }
$vars=@($plugin[0].Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    $_.Modifiers.Text -contains 'readonly' -and $_.Modifiers.Text -notcontains 'static'
} | ForEach-Object {$_.Declaration.Variables} | ForEach-Object {$_.Identifier.ValueText})
foreach($name in 'enemyFormState','enemyFormDiagnosticBudget','keybulletFadePresentation','keybulletFades','keybulletFadeActor','keybulletFadeScratch'){
    if (@($vars -ceq $name).Count -ne 1) { throw "missing or duplicate per-instance field $name" }
}
$tick=@($plugin[0].Members|Where-Object {$_.Identifier.ValueText -ceq 'TickEnemyForm'})
if ($tick.Count -ne 1) { throw 'missing form tick adapter' }
$tx=@($tick[0].DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BinaryExpressionSyntax] -and
    $_.Left.ToString().EndsWith('" seq="') -and $_.Right.ToString() -ceq 'record.seq'
})
if ($tx.Count -ne 1) { throw 'tx trace must use produced record sequence' }
'PASS W12-11: zero Plugin declarations in EnemyForm; six existing instance fields and exact TX record sequence verified.'
