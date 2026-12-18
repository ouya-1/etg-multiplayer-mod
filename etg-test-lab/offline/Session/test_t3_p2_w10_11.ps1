# Strict C#5 source ownership audit and in-memory projection of the real gate, handler and reset boundary.
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$src=(Resolve-Path (Join-Path $PSScriptRoot '../../../src')).Path
$files=@(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$armor='Gameplay/ItemsAndOther/Loot/EtgMultiplayerPlayerArmorDrop.cs'
$vitals='Gameplay/ItemsAndOther/Coop/EtgMultiplayerVitals.cs'
$pieces=@{}; $counts=@{decl=0;raw=0;accept=0;reset=0;type=0}
function Audit($r,$path,$c){
 foreach($t in $r.DescendantTokens()){
  $n=$t.ValueText
  if($n -cnotin 'armorDropSequenceGate','ArmorDropSequenceGateCore','hasPlayerArmorDropSequence'){continue}
  $p=$t.Parent
  if($n -ceq 'hasPlayerArmorDropSequence'){
   $cl=$p;while($null -ne $cl -and $cl.GetType().Name -ne 'ClassDeclarationSyntax'){$cl=$cl.Parent}
   if($path -cne $armor -or $null -eq $cl -or $cl.Identifier.ValueText -cne 'ArmorDropSequenceGateCore'){throw 'outside backing access (write/read/ref/out)'}
   $c.raw++;continue
  }
  if($n -ceq 'ArmorDropSequenceGateCore'){
   if($path -cne $armor){throw 'outside Core use'}
   if($p.GetType().Name -eq 'ClassDeclarationSyntax'){
    if($p.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or ($p.Modifiers.Text -join ' ') -cne 'private sealed' -or $p.Members.Count -ne 3 -or ($p.Members[0].DescendantTokens().Text -join '') -cne 'privateboolhasPlayerArmorDropSequence;'){throw 'Core shape'}
    $pieces.Core=$p.ToString()
   }else{
    $f=$p;while($null -ne $f -and $f.GetType().Name -ne 'FieldDeclarationSyntax'){$f=$f.Parent}
    if($null -eq $f -or $f.Declaration.Variables[0].Identifier.ValueText -cne 'armorDropSequenceGate'){throw 'extra Core alias'}
   }
   $c.type++;continue
  }
  if($p.GetType().Name -eq 'VariableDeclaratorSyntax'){
   $f=$p.Parent.Parent
   if($path -cne $armor -or ($f.DescendantTokens().Text -join '') -cne 'privatereadonlyArmorDropSequenceGateCorearmorDropSequenceGate=newArmorDropSequenceGateCore();'){throw 'invalid owner'}
   $pieces.Owner=$f.ToString();$c.decl++;continue
  }
  $a=$p.Parent
  if($a.GetType().Name -ne 'MemberAccessExpressionSyntax' -or $a.Expression.SpanStart -ne $p.SpanStart -or $a.Parent.GetType().Name -ne 'InvocationExpressionSyntax'){throw 'owner escape/write/ref/out'}
  $m=$a;while($null -ne $m -and $m.GetType().Name -ne 'MethodDeclarationSyntax'){$m=$m.Parent}
  if($null -eq $m){throw 'owner outside method'}
  if($path -ceq $armor -and $m.Identifier.ValueText -ceq 'HandlePlayerArmorDrop' -and $a.Name.Identifier.ValueText -ceq 'TryMarkSeen'){$c.accept++;continue}
  if($path -ceq $vitals -and $m.Identifier.ValueText -ceq 'ResetVitalsSession' -and $a.Name.Identifier.ValueText -ceq 'ResetSeen'){$c.reset++;continue}
  throw 'unexpected owner call'
 }
}
foreach($file in $files){
 $s=[IO.File]::ReadAllText($file.FullName);$tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opt);$r=$tree.GetRoot()
 if($r.ContainsDiagnostics){foreach($d in $tree.GetDiagnostics()){if($d.Severity -eq 'Error'){throw "$($file.Name): $d"}}}
 $path=[IO.Path]::GetRelativePath($src,$file.FullName).Replace('\','/')
 if($s -cmatch 'armorDropSequenceGate|ArmorDropSequenceGateCore|hasPlayerArmorDropSequence|\\[uU]'){Audit $r $path $counts}
 if($path -cnotin $armor,$vitals,'Networking/EtgMultiplayerPlayerArmorDropWire.cs'){continue}
 foreach($n in $r.DescendantNodes()){
  $kind=$n.GetType().Name
  if($kind -eq 'StructDeclarationSyntax' -and $n.Identifier.ValueText -ceq 'PlayerArmorDropEvent'){$pieces.Event=$n.ToString()}
  if($kind -eq 'FieldDeclarationSyntax' -and $n.Declaration.Variables[0].Identifier.ValueText -ceq 'playerArmorDropSequence'){$pieces.Seq=$n.ToString()}
  if($kind -ne 'MethodDeclarationSyntax'){continue}
  switch -CaseSensitive ($n.Identifier.ValueText){
   'Read' {if($path -ceq 'Networking/EtgMultiplayerPlayerArmorDropWire.cs'){$pieces.Read=$n.ToString()}}
   'HandlePlayerArmorDrop' {$pieces.Handle=$n.ToString()}
   'ResetVitalsSession' {
    $ss=@($n.Body.Statements);for($i=1;$i -lt $ss.Count-2;$i++){
     if(($ss[$i].DescendantTokens().Text -join '') -cne 'armorDropSequenceGate.ResetSeen();'){continue}
     if(($ss[$i-1].DescendantTokens().Text -join '') -cne 'hasReceivedVitals=false;' -or ($ss[$i+1].DescendantTokens().Text -join '') -cne 'vitalsBroadcastTimer=0f;' -or
        ($ss[$i+2].DescendantTokens().Text -join '') -cne 'localRecoveryVitals.RequestImmediateReport();'){throw 'reset order'}
     $pieces.Reset=($ss[$i-1].ToString(),$ss[$i].ToString(),$ss[$i+1].ToString(),$ss[$i+2].ToString() -join [Environment]::NewLine)
    }
   }
  }
 }
}
if($counts.decl -ne 1 -or $counts.raw -ne 4 -or $counts.type -ne 3 -or $counts.accept -ne 1 -or $counts.reset -ne 1 -or $pieces.Count -ne 7){throw "audit counts: $($counts | Out-String) pieces=$($pieces.Keys)"}
$h=$pieces.Handle -replace '\s',''
if($h -cnotlike '*if(!armorDropSequenceGate.TryMarkSeen(value.Sequence,playerArmorDropSeenSequence))return;playerArmorDropSeenSequence=value.Sequence;if(value.Slot!=mySlot)ReplayPlayerArmorDrop(value);*'){throw 'handler order'}
$neg=0
foreach($code in 'hasPlayerArmorDropSequence=true;','F(ref hasPlayerArmorDropSequence);','F(out (hasPlayerArmorDropSequence));','F(armorDropSequenceGate);','armorDropSequenceGate=null;'){
 $r=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class X {void F(){ $code }}",$opt).GetRoot()
 try{Audit $r 'negative.cs' @{}}catch{if($_.Exception.Message -notmatch 'outside backing|owner escape'){throw};$neg++;continue};throw "missed: $code"
}
$vr=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src $vitals)),$opt).GetRoot()
$report=@($vr.DescendantNodes() | Where-Object { $_.GetType().Name -eq 'ClassDeclarationSyntax' -and $_.Identifier.ValueText -ceq 'LocalRecoveryVitalsCore' })
if($report.Count -ne 1){throw 'local recovery vitals owner'}
$reportMembers=@(foreach($name in 'vitalsSendTimer','ReportCountdown','RequestImmediateReport','TakeReportTick'){
 $hit=@($report[0].Members | Where-Object { if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { $_.Declaration.Variables.Identifier.ValueText -ccontains $name } elseif ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) { $_.Identifier.ValueText -ceq $name } })
 if($hit.Count -ne 1){throw "local recovery vitals owner: $name"}
 $hit[0].ToString()
})
$model=@"
using System;
using System.Reflection;
$($pieces.Event)
static class PlayerArmorDropWire { $($pieces.Read) }
public class Rig {
$($pieces.Core)
$($pieces.Owner)
$($pieces.Seq)
$($pieces.Handle)
byte mySlot=1; bool hasReceivedVitals=true; float vitalsBroadcastTimer=3;
sealed class LocalRecoveryVitalsCore {
 $($reportMembers -join [Environment]::NewLine)
}
readonly LocalRecoveryVitalsCore localRecoveryVitals = new LocalRecoveryVitalsCore();
float vitalsSendTimer { get { return localRecoveryVitals.ReportCountdown; } }
void Reset(){ $($pieces.Reset) }
bool Seen(){return (bool)typeof(ArmorDropSequenceGateCore).GetField("hasPlayerArmorDropSequence",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(armorDropSequenceGate);}
int replays; byte replaySlot; bool fail;
void ReplayPlayerArmorDrop(PlayerArmorDropEvent e){Check(Seen() && playerArmorDropSeenSequence==e.Sequence,"commit before replay");replays++;replaySlot=e.Slot;if(fail)throw new InvalidOperationException();}
void Receive(uint seq,byte slot){byte[] b=new byte[32];b[5]=slot;BitConverter.GetBytes(seq).CopyTo(b,8);HandlePlayerArmorDrop(b);}
static int assertions;static void Check(bool b,string s){if(!b)throw new Exception(s);assertions++;}
public static int Run(){
 Rig a=new Rig(),b=new Rig();Check(!a.Seen()&&!b.Seen()&&a.playerArmorDropSeenSequence==0&&b.playerArmorDropSeenSequence==0&&!Object.ReferenceEquals(a.armorDropSequenceGate,b.armorDropSequenceGate),"defaults/isolation");
 a.Receive(0xFFFFFFFEu,1);Check(a.Seen()&&a.playerArmorDropSeenSequence==0xFFFFFFFEu&&a.replays==0&&!b.Seen(),"first own seat recorded, no replay");
 a.Receive(0xFFFFFFFEu,2);a.Receive(0xFFFFFFFDu,2);a.Receive(0x7FFFFFFEu,2);Check(a.replays==0&&a.playerArmorDropSeenSequence==0xFFFFFFFEu,"duplicate/backward/half-range");
 a.Receive(1,2);Check(a.replays==1&&a.replaySlot==2&&a.playerArmorDropSeenSequence==1,"uint wrap forward");a.Receive(0xFFFFFFFFu,2);Check(a.replays==1&&a.playerArmorDropSeenSequence==1,"old across wrap");
 a.Receive(0x80000000u,3);Check(a.replays==2&&a.playerArmorDropSeenSequence==0x80000000u,"maximum positive delta");
 b.Receive(10,2);a.playerArmorDropSequence=71;Check(a.localRecoveryVitals.TakeReportTick(0f) && a.vitalsSendTimer>0f,"active reporting timer");a.Reset();Check(!a.Seen()&&a.playerArmorDropSeenSequence==0x80000000u&&a.playerArmorDropSequence==71&&!a.hasReceivedVitals&&a.vitalsSendTimer==0&&a.vitalsBroadcastTimer==0,"reset flag only");Check(b.Seen()&&b.playerArmorDropSeenSequence==10&&b.replays==1,"other instance unchanged");
 a.Receive(0x80000000u,2);Check(a.replays==3&&a.Seen(),"same previous accepted after reset");a.Reset();a.Receive(5,2);Check(a.replays==4&&a.playerArmorDropSeenSequence==5,"new session lower seq");
 a.fail=true;bool threw=false;try{a.Receive(6,2);}catch(InvalidOperationException){threw=true;}Check(threw&&a.replays==5&&a.Seen()&&a.playerArmorDropSeenSequence==6,"throw leaves accepted seq");a.Receive(6,2);Check(a.replays==5,"throw does not enable replay");
 return assertions;
}
}
"@
$tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($model,$opt)
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile([object].Assembly.Location))
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithOverflowChecks($true)
$comp=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W1011_'+[guid]::NewGuid().ToString('N'),[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree),$refs,$options)
$stream=[IO.MemoryStream]::new();try{$out=$comp.Emit($stream);if(!$out.Success){throw ($out.Diagnostics -join [Environment]::NewLine)};$checks=[Reflection.Assembly]::Load($stream.ToArray()).GetType('Rig').GetMethod('Run').Invoke($null,$null)}finally{$stream.Dispose()}
Write-Output "PASS W10-11 trees=$($files.Count) owners=1 handlerCalls=1 resetCalls=1 rawOutsideReads=0 rawOutsideWrites=0 refOut=0 escapes=0 negatives=$neg CSharp5Checks=$checks"
