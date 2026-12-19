# W11-11: Roslyn C#5 source ownership, call boundaries, and an in-memory projection.
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '../../support/OutlineW709Projection.ps1')
foreach ($parser in 'Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') {
    Add-Type -Path (Join-Path $PSHOME $parser)
}
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$src=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../src')).Path
$files=@(Get-ChildItem -LiteralPath $src -File -Force -Recurse -Filter '*.cs')
$pres='Presentation/EtgMultiplayerPlayerPresentation.cs'
$outlines='Gameplay/ItemsAndOther/UI/EtgMultiplayerOutlines.cs'
$names='Gameplay/ItemsAndOther/UI/EtgMultiplayerNames.cs'
$adapter='Presentation/EtgMultiplayerShadowPlayer.cs'
$runtimeHost='Gameplay/ItemsAndOther/Coop/EtgMultiplayerGhostExploration.cs'
$namesChecked=$false; $adapterChecked=$false
$type='PlayerOutlineColdFrameMarkerCore'; $owner='playerOutlineColdFrameMarker'; $raw='outlineCreatedThisFrame'
$opt=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$parts=@{}; $seen=@{type=0;owner=0;raw=0;local=0;remote=0;sample=0;clear=0;bridge=0;runtimeHost=0}
function Tok($n){$n.DescendantTokens().Text -join ''}
function Up($n,[string]$kind){while($null -ne $n -and $n.GetType().Name -ne $kind){$n=$n.Parent};$n}
function RequireMembers($cls,[string[]]$expected){
 $actual=@(foreach($member in $cls.Members){Tok $member})
 foreach($shape in $expected){if(@($actual -ceq $shape).Count -ne 1){throw "missing or duplicate $($cls.Identifier.ValueText) member: $shape"}}
}
function AuditOutlineAdapter($root,[string]$path){
 $ns=$root.Members[0]; $cls=$ns.Members[0]
 if($ns.Name.ToString() -cne 'EtgMultiplayer'){throw "unexpected outline namespace: $path"}
 if($path -ceq $names){
  if($cls.Identifier.ValueText -cne 'PlayerNamePresentation' -or $cls.Modifiers.ToString() -cne 'internal static' -or
     @($ns.Usings|Where-Object {(Tok $_) -ceq 'usingNamePort=EtgMultiplayerPlugin.PlayerNamePort;'}).Count -ne 1){throw 'W18-03 name service/port alias'}
  $state=@($cls.Members|Where-Object {$_.GetType().Name -eq 'ClassDeclarationSyntax' -and $_.Identifier.ValueText -ceq 'State'})
  if($state.Count -ne 1 -or $state[0].Modifiers.ToString() -cne 'internal sealed'){throw 'W18-03 outline state'}
  RequireMembers $state[0] 'internalreadonlyPlayerOutlinesOutlines=newPlayerOutlines();'
  RequireMembers $cls 'internalstaticvoidTickLocalOutline(NamePortport){boolclient=port.IsClient;PlayerControllerplayer=port.HighlightSelf&&(client?port.ClientSlot>0&&port.Connected:port.Hosting)&&GameManager.HasInstance?GameManager.Instance.PrimaryPlayer:null;port.BindLocalOutline(player,client?port.ClientSlot:0);}'
  return
 }
 if($cls.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or $cls.Modifiers.ToString() -cne 'public partial' -or (Tok $cls.BaseList) -cne ':PlayerOutlines.IView'){throw 'W18-03 outline host'}
 # Every W7-09 adapter member is still required. Only the per-instance storage and the local tick
 # were split across W18-03; verify both replacement chains all the way back to PlayerOutlines.
 $prior=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class Prior { $(Get-W709Adapter) }",$opt).GetRoot().Members[0]
 $expected=@(foreach($m in $prior.Members){
  if($m.GetType().Name -eq 'FieldDeclarationSyntax'){'privatePlayerOutlinesplayerOutlines{get{returnnamePresentation.Outlines;}}'}
  elseif($m.Identifier.ValueText -ceq 'TickLocalOutline'){'privatevoidTickLocalOutline(){PlayerNamePresentation.TickLocalOutline(newPlayerNamePort(this));}'}
  else{Tok $m}
 })
 RequireMembers $cls ($expected+'privatereadonlyPlayerNamePresentation.StatenamePresentation=newPlayerNamePresentation.State();')
 $port=@($cls.Members|Where-Object {$_.GetType().Name -eq 'StructDeclarationSyntax' -and $_.Identifier.ValueText -ceq 'PlayerNamePort'})
 if($port.Count -ne 1){throw 'W18-03 player name port'}
 RequireMembers $port[0] @(
  'privatereadonlyEtgMultiplayerPluginowner;','internalPlayerNamePort(EtgMultiplayerPluginowner){this.owner=owner;}',
  'internalboolIsClient{get{returnowner.IsClient;}}','internalintClientSlot{get{returnowner.mySlot;}}',
  'internalboolConnected{get{returnowner.link==LinkState.Connected;}}','internalboolHosting{get{returnowner.hosting;}}',
  'internalboolHighlightSelf{get{returnowner.cfgHighlightSelf!=null&&owner.cfgHighlightSelf.Value;}}',
  'internalvoidBindLocalOutline(PlayerControllerplayer,intslot){owner.playerOutlines.TickLocalOutline(owner,player,slot,RemoteOverrideColorId);}'
 )
}
function Audit($root,[string]$path,$counts){
 foreach($t in $root.DescendantTokens()){
  $name=$t.ValueText; if($name -cnotin $raw,$owner,$type){continue}
  $p=$t.Parent
  if($path -ceq $runtimeHost -and $name -cin $type,$owner){
   $prop=Up $p PropertyDeclarationSyntax
   if(!$prop -or $prop.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or
     (Tok $prop) -cne 'privateEtgMultiplayer.PlayerPresentationRuntime.PlayerOutlineColdFrameMarkerCoreplayerOutlineColdFrameMarker{get{returnplayerPresentationRuntime.playerOutlineColdFrameMarker;}}'){throw 'unexpected marker runtime bridge'}
   if($p -eq $prop){$counts.runtimeHost++}
   continue
  }
  if($name -ceq $raw){
   $cls=Up $p ClassDeclarationSyntax
   if($path -cne $pres -or !$cls -or $cls.Identifier.ValueText -cne $type){throw 'raw backing access outside Core (read/write/ref/out)'}
   $counts.raw++;continue
  }
  if($name -ceq $type){
   if($path -cne $pres){throw 'unexpected Core type use'}
   if($p.GetType().Name -eq 'ClassDeclarationSyntax'){
    if($p.Parent.Identifier.ValueText -cne 'PlayerPresentationRuntime' -or ($p.Modifiers.Text -join ' ') -cne 'internal sealed' -or $p.Members.Count -ne 4){throw 'Core structure'}
    $shape=@('privatebooloutlineCreatedThisFrame;','internalboolIsMarked{get{returnoutlineCreatedThisFrame;}}','internalvoidMark(){outlineCreatedThisFrame=true;}','internalvoidClear(){outlineCreatedThisFrame=false;}')
    for($i=0;$i -lt $shape.Count;$i++){if((Tok $p.Members[$i]) -cne $shape[$i]){throw "Core member $i (private instance backing, getter and operations)"}}
    $parts.Core=$p.ToString()
   }else{
    $f=Up $p FieldDeclarationSyntax
    if(!$f -or $f.Declaration.Variables[0].Identifier.ValueText -cne $owner){throw 'Core alias/escape'}
   }
   $counts.type++;continue
  }
  if($p.GetType().Name -eq 'VariableDeclaratorSyntax'){
   $f=$p.Parent.Parent
   if($path -cne $pres -or $f.Parent.Identifier.ValueText -cne 'PlayerPresentationRuntime' -or (Tok $f) -cne 'internalreadonlyPlayerOutlineColdFrameMarkerCoreplayerOutlineColdFrameMarker=newPlayerOutlineColdFrameMarkerCore();'){throw 'not a unique private instance owner'}
   $parts.Owner=$f.ToString();$counts.owner++;continue
  }
  $a=$p.Parent
  if($a.GetType().Name -ne 'MemberAccessExpressionSyntax' -or $a.Expression.SpanStart -ne $p.SpanStart){throw 'owner write/ref/out/escape'}
  $m=Up $p MethodDeclarationSyntax
  if(!$m){throw 'owner outside approved method'}
  $call=$a.Name.Identifier.ValueText
  if($call -ceq 'IsMarked'){
   if($path -cne $pres -or $m.Identifier.ValueText -cne 'TickPresentation' -or (Tok $a.Parent) -cne '!playerOutlineColdFrameMarker.IsMarked' -or $a.Parent.Parent.GetType().Name -cne 'ArgumentSyntax'){throw 'not a warm sample'}
   $counts.sample++;continue
  }
  if($a.Parent.GetType().Name -ne 'InvocationExpressionSyntax' -or $a.Parent.Parent.GetType().Name -ne 'ExpressionStatementSyntax' -or (Tok $a.Parent.Parent) -cne "$owner.$call();"){throw 'marker method escape or guarded use'}
  if($path -ceq $adapter -and $call -ceq 'Mark' -and $m.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and (Tok $m) -ceq 'voidPlayerOutlines.IView.MarkCold(){playerOutlineColdFrameMarker.Mark();}'){$counts.bridge++;continue}
  if($path -ceq $outlines -and $call -ceq 'Mark' -and $m.Identifier.ValueText -ceq 'TickLocalOutline'){$counts.local++;continue}
  if($path -ceq $outlines -and $call -ceq 'Mark' -and $m.Identifier.ValueText -ceq 'EnsureRemoteOutline'){$counts.remote++;continue}
  if($path -ceq $pres -and $call -ceq 'Clear' -and $m.Identifier.ValueText -ceq 'TickPresentation'){$counts.clear++;continue}
  throw 'unexpected marker side effect'
 }
}
foreach($f in $files){
 $path=[IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/')
 $s=[IO.File]::ReadAllText($f.FullName)
 if ($path -ceq $pres) { $s=Get-W709PriorPresentation $s }
 if ($path -ceq $outlines) { $s=Get-W709PriorOutlines $s }
 $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$opt);$r=$tree.GetRoot()
 if($r.ContainsDiagnostics){foreach($d in $tree.GetDiagnostics()){if($d.Severity -eq 'Error'){throw "$path : $d"}}}
 if($path -ceq $names){AuditOutlineAdapter $r $path; $namesChecked=$true}
 if($path -ceq $adapter){AuditOutlineAdapter $r $path; $adapterChecked=$true}
 if($path -ceq $runtimeHost){
  $ports=@($r.DescendantNodes()|Where-Object {$_.GetType().Name -ceq 'StructDeclarationSyntax' -and $_.Identifier.ValueText -ceq 'PlayerPresentationPort' -and $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'})
  if($ports.Count -ne 1){throw 'missing unique player presentation port'}
  RequireMembers $ports[0] @(
   'internalvoidRecordOutlineCpu(floatms,boolwarm){owner.RecordOutlineCpu(ms,warm);}',
   'internalvoidTickMeterPresentation(floatdt){owner.TickMeterPresentation(dt);}'
  )
 }
 # Escaped identifiers take the Roslyn token path too. Never filter by basename or plugin partial.
 if($s -cmatch 'outlineCreatedThisFrame|playerOutlineColdFrameMarker|PlayerOutlineColdFrameMarkerCore|\\[uU]'){Audit $r $path $seen}
 if($path -cnotin $pres,$outlines){continue}
 foreach($m in $r.DescendantNodes()){
  if($m.GetType().Name -ne 'MethodDeclarationSyntax'){continue}
  $n=$m.Identifier.ValueText
  if($n -cnotin 'TickLocalOutline','EnsureRemoteOutline','TickPresentation','RecordOutlineCpu'){continue}
  if($n -ceq 'RecordOutlineCpu'){$parts.Record=$m.ToString();continue}
  $stmts=@($m.Body.Statements);$tokens=@(foreach($stmt in $stmts){Tok $stmt})
  if($n -ceq 'TickLocalOutline'){
   $marks=@($m.Body.DescendantNodes()|Where-Object {$_.GetType().Name -eq 'ExpressionStatementSyntax' -and (Tok $_) -ceq 'playerOutlineColdFrameMarker.Mark();'})
   if($marks.Count -ne 1){throw 'missing local bind mark'}
   $block=$marks[0].Parent
   if($block.Parent.GetType().Name -ne 'ElseClauseSyntax' -or $block.Parent.Parent.Parent.SpanStart -ne $m.Body.SpanStart -or (Tok $block.Statements[-1]) -cne 'playerOutlineColdFrameMarker.Mark();' -or (Tok $block.Statements[-2]) -cne 'outlinesDisplayState.localOutlineOriginal=original;' -or (Tok $block) -cnotlike '*if(original!=player.outlineColor)return;outlinesDisplayState.localOutline.sprite=child;outlinesDisplayState.localOutline.renderer=renderer;outlinesDisplayState.localOutline.material=material;outlinesDisplayState.localOutline.shader=material.shader;outlinesDisplayState.localOutlineOriginal=original;playerOutlineColdFrameMarker.Mark();}'){throw 'local bind validation/order/branch'}
   $parts.Local=$marks[0].ToString()
  }elseif($n -ceq 'EnsureRemoteOutline'){
   $i=[Array]::IndexOf($tokens,'playerOutlineColdFrameMarker.Mark();')
   if($i -lt 3 -or $tokens[$i-1] -cne 'if(FindOutlineChild(body)!=null){outlinesDisplayState.outlineForeignSkipped++;return;}' -or $tokens[$i-2] -cne 'if(character==(byte)PlayableCharacters.Eevee){outlinesDisplayState.outlineEeveeSkipped++;return;}' -or $tokens[$i+1] -cne 'longstart=Stopwatch.GetTimestamp();' -or $stmts[$i+2].GetType().Name -ne 'TryStatementSyntax'){throw 'remote mark not after guards and before creation timing/try'}
   $tr=$stmts[$i+2]
   if($tr.Catches.Count -ne 1 -or $null -ne $tr.Finally -or (Tok $tr.Block.Statements[1]) -cne 'SpriteOutlineManager.AddOutlineToSprite(body,color,NativeOutlineZOffset,NativeOutlineLuminanceCutoff,SpriteOutlineManager.OutlineType.NORMAL);' -or (Tok $tr.Block.Statements[-2]) -cne 'outlineCreated++;' -or (Tok $tr.Block.Statements[-1]) -cne 'outlineSpritesLive++;'){throw 'remote attempt/counters/exception boundary'}
   $parts.Remote=$stmts[$i].ToString()
  }else{
   $i=[Array]::IndexOf($tokens,'playerOutlineColdFrameMarker.Clear();')
   if($i -lt 1 -or $tokens[$i-1] -cne 'port.RecordOutlineCpu((float)((Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency),!playerOutlineColdFrameMarker.IsMarked);' -or $tokens[$i+1] -cne 'port.TickMeterPresentation(dt);' -or $tokens[$i+2] -cnotlike 'if(sampleAlloc)*'){throw 'sample -> clear -> meter -> allocation order'}
   $parts.Tail=($stmts[$i-1].ToString(),$stmts[$i].ToString(),$stmts[$i+1].ToString()) -join [Environment]::NewLine
  }
 }
}
if(!$adapterChecked -or !$namesChecked -or $seen.bridge -ne 1 -or $seen.runtimeHost -ne 1){throw 'missing or duplicate W18-03 outline forwarding path'}
if($parts.Count -ne 6 -or $seen.type -ne 3 -or $seen.raw -ne 4 -or $seen.owner -ne 1 -or $seen.local -ne 1 -or $seen.remote -ne 1 -or $seen.sample -ne 1 -or $seen.clear -ne 1){throw "source audit counts: $($seen|Out-String), parts=$($parts.Keys)"}
$neg=0
foreach($stmt in 'outlineCreatedThisFrame=true;','Use(ref outlineCreatedThisFrame);','Use(out \u006futlineCreatedThisFrame);','Use(playerOutlineColdFrameMarker);','playerOutlineColdFrameMarker=null;','playerOutlineColdFrameMarker.Mark();'){
 $r=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class X { void Bad(){ $stmt } }",$opt).GetRoot()
 try{Audit $r 'unowned.cs' @{}}catch{if($_.Exception.Message -notmatch 'raw backing access|owner write/ref/out/escape|unexpected marker side effect'){throw};$neg++;continue}
 throw "negative not detected: $stmt"
}
# Real Core, owner, both mark statements, real sampling tail and RecordOutlineCpu. Only the
# clock, meter and Unity-dependent outline work surrounding those exact statements are stand-ins.
$model=@"
using System;
public sealed class Rig {
$($parts.Core)
$($parts.Owner)
static class Stopwatch {public const long Frequency=1000; public static long GetTimestamp(){return 12;}}
sealed class Counters {public long outlineFrames,outlineCpuOverAll,outlineColdFrames;public int outlineCpuCursor,outlineCpuCount,outlineCpuOver;public float outlineCpuWorstMs;}
readonly Counters outlinesDisplayState=new Counters();
const float OutlineCpuBudgetMs=0.2f;const int OutlineCpuRing=512;readonly float[] outlineCpuMs=new float[OutlineCpuRing];
$($parts.Record)
void Bind(){ $($parts.Local) }
int attempts;
void Attempt(bool fail){ $($parts.Remote) attempts++;if(fail)throw new InvalidOperationException(); }
int meters;bool markInMeter;
void TickMeterPresentation(float dt){Check(!playerOutlineColdFrameMarker.IsMarked&&outlinesDisplayState.outlineFrames==++meters&&dt==0.5f,"meter sees accounted, cleared sample");if(markInMeter)Bind();}
void Tick(){Rig port=this;long start=10L;float dt=0.5f; $($parts.Tail) }
static int checks;static void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
public static int Run(){
 Rig a=new Rig(), b=new Rig();Check(!a.playerOutlineColdFrameMarker.IsMarked&&!b.playerOutlineColdFrameMarker.IsMarked&&!Object.ReferenceEquals(a.playerOutlineColdFrameMarker,b.playerOutlineColdFrameMarker),"defaults and per-instance owner");
 a.Tick();Check(a.outlinesDisplayState.outlineCpuCount==1&&a.outlinesDisplayState.outlineColdFrames==0&&a.outlineCpuMs[0]==2,"initial warm recorded");
 a.Bind();a.Bind();Check(a.playerOutlineColdFrameMarker.IsMarked&&!b.playerOutlineColdFrameMarker.IsMarked,"repeat local mark isolated");b.Tick();a.Tick();
 Check(a.outlinesDisplayState.outlineColdFrames==1&&a.outlinesDisplayState.outlineCpuCount==1&&b.outlinesDisplayState.outlineCpuCount==1,"local bind cold once");
 try{a.Attempt(true);}catch(InvalidOperationException){}Check(a.attempts==1&&a.playerOutlineColdFrameMarker.IsMarked,"failed attempt still cold");a.Attempt(false);a.Attempt(false);Check(a.attempts==3,"marker is not a creation budget");a.Tick();
 Check(a.outlinesDisplayState.outlineColdFrames==2&&a.outlinesDisplayState.outlineCpuCount==1,"many attempts in one cold sample");
 b.Bind();a.Tick();Check(b.playerOutlineColdFrameMarker.IsMarked&&a.outlinesDisplayState.outlineCpuCount==2,"sample clear isolated and next frame warm");
 a.markInMeter=true;a.Tick();Check(a.playerOutlineColdFrameMarker.IsMarked&&a.outlinesDisplayState.outlineCpuCount==3,"post-clear meter mark belongs to next frame");
 a.markInMeter=false;a.Tick();Check(!a.playerOutlineColdFrameMarker.IsMarked&&a.outlinesDisplayState.outlineColdFrames==3&&a.outlinesDisplayState.outlineCpuCount==3,"next sample observes late mark");return checks;
}
}
"@
$tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($model,$opt)
$refs=[Microsoft.CodeAnalysis.MetadataReference[]]@([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile([object].Assembly.Location))
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$comp=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W1111_'+[guid]::NewGuid().ToString('N'),[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree),$refs,$options)
$stream=[IO.MemoryStream]::new()
try{$o=$comp.Emit($stream);if(!$o.Success){throw ($o.Diagnostics -join [Environment]::NewLine)};$checks=[Reflection.Assembly]::Load($stream.ToArray()).GetType('Rig').GetMethod('Run').Invoke($null,$null)}finally{$stream.Dispose()}
Write-Output "PASS W11-11 sources=$($files.Count) owners=1 rawOutsideReads=0 rawOutsideWrites=0 refOut=0 mutableEscapes=0 marks=2 sampleReads=1 clears=1 negatives=$neg CSharp5Checks=$checks"
