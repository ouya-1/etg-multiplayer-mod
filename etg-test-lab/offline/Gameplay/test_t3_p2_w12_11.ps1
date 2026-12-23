# W12-11: syntax audit over all src + executable projection of the two callers and reset.
$ErrorActionPreference='Stop'; Set-StrictMode -Version Latest
$dir=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../src')).Path
$files=@(Get-ChildItem $dir -Recurse -Force -File -Filter '*.cs')
$world='World/EtgMultiplayerForgeHammer.cs';$quest='Gameplay/ItemsAndOther/Quest/EtgMultiplayerChallengePlaceables.cs'
$raw='nextForgeHammerId';$core='ForgeHammerIdCursorCore';$owner='forgeHammerIdCursor'
$opts=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Tokens($n){$n.DescendantTokens().Text -join ''}
function Up($n,$k){while($n -and $n.GetType().Name -ne $k){$n=$n.Parent};$n}
$part=@{};$count=@{raw=0;type=0;owner=0;publish=0;challenge=0;clear=0}
function Audit($r,$path,$count){
 foreach($t in $r.DescendantTokens()){
  $n=$t.ValueText;if($n -cnotin $raw,$core,$owner){continue};$p=$t.Parent
  if($n -ceq $raw){
   $c=Up $p ClassDeclarationSyntax
   if(!$c -or $path -cne $world -or $c.Identifier.ValueText -cne $core){throw 'raw access outside core'}
   $count.raw++;continue
  }
  if($n -ceq $core){
   if($path -cne $world){throw 'core type escape'}
   if($p.GetType().Name -eq 'ClassDeclarationSyntax'){
    if($p.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or (Tokens $p) -cne 'privatesealedclassForgeHammerIdCursorCore{privateushortnextForgeHammerId;internalushortNextId(){unchecked{return++nextForgeHammerId;}}internalvoidReset(){nextForgeHammerId=0;}}'){throw 'core shape'}
    $part.Core=$p.ToString()
   }else{
    $f=Up $p FieldDeclarationSyntax
    if(!$f -or $f.Declaration.Variables[0].Identifier.ValueText -cne $owner){throw 'core type escape'}
   }
   $count.type++;continue
  }
  if($p.GetType().Name -eq 'VariableDeclaratorSyntax'){
   $f=$p.Parent.Parent
   if($path -cne $world -or $f.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or (Tokens $f) -cne 'privatereadonlyForgeHammerIdCursorCoreforgeHammerIdCursor=newForgeHammerIdCursorCore();'){throw 'owner declaration'}
   $part.Owner=$f.ToString();$count.owner++;continue
  }
  $a=$p.Parent
  if($a.GetType().Name -ne 'MemberAccessExpressionSyntax' -or $a.Expression.SpanStart -ne $p.SpanStart -or $a.Parent.GetType().Name -ne 'InvocationExpressionSyntax'){throw 'owner escape/write/ref/out'}
  $m=Up $p MethodDeclarationSyntax
  if(!$m -or $m.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin'){throw 'unauthorized cursor call'}
  $s=Up $p ExpressionStatementSyntax
  if(!$s){throw 'unauthorized cursor call'}
  if($path -ceq $world -and $m.Identifier.ValueText -ceq 'PublishForgeHammer' -and (Tokens $s) -ceq 'binding.Id=forgeHammerIdCursor.NextId();'){
   $guard=$m.Body.Statements[0]
   if((Tokens $guard) -cne 'if(binding.Id==0){binding.Id=forgeHammerIdCursor.NextId();forgeHammerIds.Add(binding.Id,binding);}' -or $s.Parent.Parent.SpanStart -ne $guard.SpanStart){throw 'publish guard/order'}
   $part.Publish=$guard.ToString();$count.publish++;continue
  }
  if($path -ceq $quest -and $m.Identifier.ValueText -ceq 'SpawnRoomChallengePlaceable' -and (Tokens $s) -ceq 'hammer.Id=forgeHammerIdCursor.NextId();'){
   $block=$s.Parent
   if($block.Parent.GetType().Name -ne 'IfStatementSyntax' -or (Tokens $block.Parent.Condition) -cne 'item.Hammer!=null'){throw 'challenge guard'}
   $seq=@($block.Statements | Select-Object -Last 6)
   if((($seq|ForEach-Object {Tokens $_}) -join '') -cne 'RegisterForgeHammer(item.Hammer,item.Room,true);ForgeHammerBindinghammer=forgeHammers[item.Hammer];hammer.Id=forgeHammerIdCursor.NextId();forgeHammerIds.Add(hammer.Id,hammer);item.Record.HammerId=hammer.Id;item.Hammer.Activate();'){throw 'challenge order'}
   $part.Challenge=($seq|ForEach-Object {$_.ToString()}) -join [Environment]::NewLine;$count.challenge++;continue
  }
  if($path -ceq $world -and $m.Identifier.ValueText -ceq 'ClearForgeHammers' -and (Tokens $s) -ceq 'forgeHammerIdCursor.Reset();'){
   $seq=@($m.Body.Statements | Select-Object -Last 4)
   if($m.Body.Statements.Count -ne 5 -or $m.Body.Statements[0].GetType().Name -ne 'ForEachStatementSyntax' -or (($seq|ForEach-Object {Tokens $_}) -join '') -cne 'forgeHammers.Clear();forgeHammerIds.Clear();forgeHammerTargets.Clear();forgeHammerIdCursor.Reset();'){throw 'cleanup order'}
   $part.Clear=($seq|ForEach-Object {$_.ToString()}) -join [Environment]::NewLine;$count.clear++;continue
  }
  throw 'unauthorized cursor call'
 }
}
foreach($f in $files){
 $path=[IO.Path]::GetRelativePath($dir,$f.FullName).Replace('\','/');$text=[IO.File]::ReadAllText($f.FullName)
 $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$opts);$r=$tree.GetRoot()
 if($r.ContainsDiagnostics){foreach($d in $tree.GetDiagnostics()){if($d.Severity -eq 'Error'){throw "$path : $d"}}}
 if($text -cmatch 'nextForgeHammerId|ForgeHammerIdCursorCore|forgeHammerIdCursor|\\[uU]'){Audit $r $path $count}
}
if($count.raw -ne 3 -or $count.type -ne 3 -or $count.owner -ne 1 -or $count.publish -ne 1 -or $count.challenge -ne 1 -or $count.clear -ne 1 -or $part.Count -ne 5){throw ('ownership inventory: '+($count|Out-String))}
$neg=0
foreach($stmt in '++nextForgeHammerId;','Use(ref nextForgeHammerId);','Use(out \u006eextForgeHammerId);','Use(forgeHammerIdCursor);','forgeHammerIdCursor=null;','forgeHammerIdCursor.NextId();'){
 $r=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("partial class EtgMultiplayerPlugin { void Bad(){ $stmt } }",$opts).GetRoot()
 try{Audit $r 'Unowned.cs' $count}catch{if($_.Exception.Message -notmatch 'raw access outside core|owner escape/write/ref/out|unauthorized cursor call'){throw};$neg++;continue}
 throw "negative accepted: $stmt"
}
# Exact product code from the audited nodes, with Forge registration/activation and
# collection clear interception supplied by narrow fixtures. No Unity references or file emit.
$model=@"
using System;
using System.Collections.Generic;
public class Rig {
$($part.Core)
$($part.Owner)
class ForgeHammerBinding { public ushort Id; }
class Hammer { public bool active; public Action observe; public void Activate(){if(observe!=null)observe();active=true;} }
class Record {public ushort HammerId;}
class Item {public Hammer Hammer=new Hammer(); public object Room=new object(); public Record Record=new Record();}
class Map<K>:Dictionary<K,ForgeHammerBinding>{ public Action hit; public new void Clear(){hit();base.Clear();} }
class Targets:List<byte>{public Action hit; public new void Clear(){hit();base.Clear();}}
readonly Map<Hammer> forgeHammers=new Map<Hammer>();readonly Map<ushort> forgeHammerIds=new Map<ushort>();readonly Targets forgeHammerTargets=new Targets();
string trail="";int failAt;
void Hit(int n){trail+=n.ToString();if(failAt==n)throw new InvalidOperationException();}
Rig(){forgeHammers.hit=delegate{Hit(1);};forgeHammerIds.hit=delegate{Hit(2);};forgeHammerTargets.hit=delegate{Hit(3);};}
void RegisterForgeHammer(Hammer h,object room,bool challenge){if(!challenge||room==null)throw new Exception("register args");forgeHammers.Add(h,new ForgeHammerBinding());}
void Publish(ForgeHammerBinding binding){$($part.Publish)}
void Spawn(Item item){$($part.Challenge)}
void Clear(){ $($part.Clear) }
static int checks;static void Check(bool b,string why){if(!b)throw new Exception(why);checks++;}
static void Test(){
 Rig a=new Rig(),b=new Rig();Check(!Object.ReferenceEquals(a.forgeHammerIdCursor,b.forgeHammerIdCursor),"owners");
 ForgeHammerBinding f=new ForgeHammerBinding(),g=new ForgeHammerBinding();a.Publish(f);a.Publish(f);b.Publish(g);
 Check(f.Id==1&&g.Id==1&&a.forgeHammerIds.Count==1&&a.forgeHammerIds[1]==f,"default, ordinary guard, instances");
 Item h=new Item();h.Hammer.observe=delegate{Check(h.Record.HammerId==2&&a.forgeHammerIds[2]==a.forgeHammers[h.Hammer],"registered then recorded before activation");};a.Spawn(h);
 ForgeHammerBinding f3=new ForgeHammerBinding();a.Publish(f3);Check(h.Hammer.active&&f3.Id==3,"shared alternating stream");
 a.forgeHammerTargets.Add(42);a.Clear();Check(a.trail=="123"&&a.forgeHammers.Count==0&&a.forgeHammerIds.Count==0&&a.forgeHammerTargets.Count==0,"collection order");
 Item a1=new Item(),b2=new Item();a.Spawn(a1);b.Spawn(b2);Check(a1.Record.HammerId==1&&b2.Record.HammerId==2,"isolated reset, independent next ID");
 for(int k=1;k<=3;k++){Rig e=new Rig();e.Publish(new ForgeHammerBinding());e.failAt=k;
 bool threw=false;try{e.Clear();}catch(InvalidOperationException){threw=true;}
 ForgeHammerBinding follow=new ForgeHammerBinding();e.Publish(follow);Check(threw&&e.trail=="123".Substring(0,k)&&follow.Id==2,"cursor reset only after successful collection clears");}
 Rig d=new Rig();d.forgeHammerIds.Add(1,new ForgeHammerBinding());ForgeHammerBinding dup=new ForgeHammerBinding();bool failed=false;
 try{d.Publish(dup);}catch(ArgumentException){failed=true;}Check(failed&&dup.Id==1,"assigned ordinary ID before duplicate Add");d.forgeHammerIds.Add(2,dup);
 Item bad=new Item();failed=false;try{d.Spawn(bad);}catch(ArgumentException){failed=true;}
 Check(failed&&d.forgeHammers[bad.Hammer].Id==2&&bad.Record.HammerId==0&&!bad.Hammer.active,"assigned challenge ID before Add; no activation on failure");
 ForgeHammerBinding next=new ForgeHammerBinding();d.Publish(next);Check(next.Id==3,"duplicate failures consume cursor");
 foreach(bool ordinaryZero in new bool[]{false,true}){Rig w=new Rig();for(int i=1;i<=65534;i++)if(w.forgeHammerIdCursor.NextId()!=i)throw new Exception("preincrement progression");
 ForgeHammerBinding hi=new ForgeHammerBinding();w.Publish(hi);Check(hi.Id==65535,"max");
 ForgeHammerBinding zero;if(ordinaryZero){zero=new ForgeHammerBinding();w.Publish(zero);}else{Item z=new Item();w.Spawn(z);zero=w.forgeHammers[z.Hammer];Check(z.Record.HammerId==0&&z.Hammer.active,"challenge zero");}
 Check(zero.Id==0&&w.forgeHammerIds[0]==zero,"zero not skipped");w.Publish(zero);Check(zero.Id==1&&w.forgeHammerIds[1]==zero&&w.forgeHammerIds[0]==zero,"existing zero sentinel behavior");}
}
public static int Run(){Test();return checks;}
}
"@
$tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($model,$opts)
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile([object].Assembly.Location))
$build=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$c=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W1211_'+[guid]::NewGuid().ToString('N'),[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree),$refs,$build)
$ms=[IO.MemoryStream]::new()
try{$e=$c.Emit($ms);if(!$e.Success){throw ($e.Diagnostics -join [Environment]::NewLine)};$checks=[Reflection.Assembly]::Load($ms.ToArray()).GetType('Rig').GetMethod('Run').Invoke($null,$null)}finally{$ms.Dispose()}
"PASS W12-11 sources=$($files.Count) owner=1 rawOutsideReads=0 rawOutsideWrites=0 refOut=0 mutableEscapes=0 producers=2 reset=1 negatives=$neg CSharp5Checks=$checks"
