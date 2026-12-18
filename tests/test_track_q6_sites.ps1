#requires -Version 7.3
# Compile the product replay core and tick dispatcher in memory. Native actor/clip adapters only.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
. (Join-Path $root 'tools/test_input_index.ps1')
$plugin='EtgMultiplayer.EtgMultiplayerPlugin'
$base='e115444077693bc4af056f5dc2097820b7dfb90d'
$prefix='src/Presentation/EtgMultiplayerMeduzi'
$files=@("$($prefix)Animation.cs","$($prefix)BodyAnimation.cs")
$prior=foreach($file in $files){
    $lines=git --no-optional-locks -C $root show "$($base):$file"
    if($LASTEXITCODE){throw "No baseline: $file"}
    @{Path=(Join-Path $root $file);Text=($lines -join [char]10)}
}
$old=New-TestInputIndex -VirtualSource $prior
$idx=New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
function Fields($index){
    $type=$index.Compilation.GetTypeByMetadataName($plugin)
    [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($type,[object[]]@()) |
        Where-Object {$_.Kind.ToString() -eq 'Field' -and !$_.IsStatic -and !$_.IsImplicitlyDeclared}
}
$before=@(Fields $old)
$after=@(Fields $idx)
$name='EtgMultiplayer.MeduziReplayCore'
$core=Get-TestMember -Index $idx -Id "T:$name"
$holder=Get-TestMember -Index $idx -Id "F:$plugin.meduziReplayCore"
if($core.Path -ne (Join-Path $root "$($prefix)ReplayCore.cs") -or
   $core.Node.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -or
   $core.Node.Parent.Name.ToString() -cne 'EtgMultiplayer' -or
   ($core.Node.Modifiers.Text -join ' ') -cne 'internal sealed' -or
   $holder.Path -ne $prior[0].Path -or ($holder.Node.Modifiers.Text -join ' ') -cne 'private readonly' -or
   $holder.Node.Declaration.Variables[0].Initializer.Value.ToString() -cne 'new MeduziReplayCore()' -or
   @($after | Where-Object {$_.Type.ToString() -ceq $name}).Count -ne 1 -or
   @($after | Where-Object {$_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -eq $core.Path}).Count){throw 'Core ownership'}
foreach($i in 0,1){
    $path=$prior[$i].Path
    $b=@($before | Where-Object {$_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -eq $path})
    $a=@($after | Where-Object {$_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -eq $path})
    if($b.Count -ne @(8,6)[$i] -or $a.Count -ne @(5,6)[$i]){throw "Fields: $path"}
}
$legacy='meduziUnderwaterSamples','meduziUnitySamples','meduziAnimationExpired','meduziAnimationReplayDepth'
foreach($f in $before){
    $target=if($f.Name -cin $legacy){$name}else{$plugin}
    $a=Get-TestMember -Index $idx -Id "F:$target.$($f.Name)"
    $b=Get-TestMember -Index $old -Id "F:$plugin.$($f.Name)"
    if($a.Node.ToString() -cne $b.Node.ToString()){throw "Changed field $($f.Name)"}
}
$commands='EnterReplay','ExitReplay','StoreUnity','StoreUnderwater','TickUnity','TickUnderwater','Drop','ClearSamples','ClearExpired'
$prop=Get-TestMember -Index $idx -Id "P:$name.IsReplaying"
if(($prop.Node.AccessorList.Accessors.Keyword.Text -join ',') -cne 'get' -or $prop.Node.Type.ToString() -cne 'bool'){throw 'Writable guard'}
foreach($m in $core.Node.Members){
    if($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]){
        if($m.Declaration.Variables.Count -ne 1 -or $m.Declaration.Variables[0].Identifier.ValueText -cnotin $legacy){throw 'Mirror'}
    }elseif($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]){
        if($m.ReturnType.ToString() -cne 'void' -or $m.ParameterList.ToString() -match '\b(ref|out)\b' -or
           ($m.Identifier.ValueText -cnotin $commands -and ($m.Identifier.ValueText -cne 'Tick' -or $m.Modifiers[0].Text -cne 'private'))){throw "Core API: $m"}
    }elseif($m -ne $prop.Node){throw 'Unexpected core member'}
}
function Violations($index){
    foreach($tree in $index.Compilation.SyntaxTrees){
        if($tree.ToString() -cnotmatch 'meduzi(UnderwaterSamples|UnitySamples|AnimationExpired|AnimationReplayDepth|ReplayCore)|\\[uU]'){continue}
        foreach($t in $tree.GetRoot().DescendantTokens()){
            if($t.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken){continue}
            if($tree.FilePath -eq $core.Path -and $core.Node.Span.Contains($t.Span)){continue}
            if($t.ValueText -cin $legacy){"legacy:$($t.ValueText)";continue}
            if($t.ValueText -cne 'meduziReplayCore'){continue}
            if($tree.FilePath -eq $holder.Path -and $t.Parent -eq $holder.Node.Declaration.Variables[0]){continue}
            $x=$t.Parent
            if($x.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $x.Parent.Name -eq $x){$x=$x.Parent}
            $use=$x.Parent
            if($use -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax]){'alias/write';continue}
            if($use.Name.ToString() -cin $commands -and $use.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]){continue}
            if($use.Name.ToString() -ceq 'IsReplaying' -and $use.Parent.Kind().ToString() -eq 'LogicalOrExpression'){continue}
            "unexpected:$use"
        }
    }
}
$bad=New-TestInputIndex -VirtualSource @(@{Path='bad.cs';Text=@'
class Bad { void M(){
    meduziUnderwaterSamples.Clear(); meduziUnitySamples[1]=null;
    meduziAnimationExpired.Add(2); meduziAnimationReplay\u0044epth++;
    var alias=meduziReplayCore; this.meduziReplayCore=null;
    meduziReplayCore.IsReplaying=true; Call(ref meduziReplayCore, out meduziReplayCore.IsReplaying);
} }
'@})
$neg=@(Violations $bad)
$historic=@(Violations $old)
$issues=@(Violations $idx)
if($neg.Count -ne 9 -or $historic.Count -ne 28 -or $issues.Count){throw "Controls=$($neg.Count), baseline=$($historic.Count), issues=$issues"}
$ani=[IO.File]::ReadAllText($prior[0].Path)
$body=[IO.File]::ReadAllText($prior[1].Path)
foreach($pair in @(@($ani,3,1),@($body,2,2))){
    if([regex]::Matches($pair[0],'plugin\.meduziReplayCore\.IsReplaying').Count -ne $pair[1] -or
       [regex]::Matches($pair[0],'meduziReplayCore\.EnterReplay\(\);\s*try').Count -ne $pair[2] -or
       [regex]::Matches($pair[0],'finally\s*\{\s*meduziReplayCore\.ExitReplay\(\);').Count -ne $pair[2]){throw 'Replay scope'}
}
if($body -notmatch 'meduziReplayCore\.Drop\(id\);' -or $body -notmatch 'meduziReplayCore\.StoreUnderwater\(id, sample\);' -or
   $ani -notmatch 'meduziReplayCore\.StoreUnity\(id, sample\);' -or $ani -notmatch 'meduziReplayCore\.ClearSamples\(\);[\s\S]*?meduziReplayCore\.ClearExpired\(\);'){throw 'Replay sites'}
$sample=Get-TestMember -Index $idx -Id "T:$plugin.MeduziAnimationSample"
$tick=Get-TestMember -Index $idx -Id "M:$plugin.TickMeduziAnimations"
if ($sample.Node.Parent.Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or
    $sample.Node.Modifiers.ToString() -cne 'internal sealed' -or
    $sample.Node.Parent.BaseList.Types.ToString() -cne 'IMeduziReplayHost') { throw 'Reflected sample identity / host interface' }
$census=Get-Content -Raw -LiteralPath (Join-Path $root 'src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerCacheCensus.cs')
if (!$census.Contains('{ "meduziReplayCore", "EtgMultiplayer.MeduziReplayCore" }')) { throw 'Census owner' }
# These methods are reflected by the native GC scenario or define the wire.
# Compare the exact pre-Q6 bodies, undoing only the new depth commands.
function Slice-Q6($text,$begin,$end){
    $i=$text.IndexOf($begin,[StringComparison]::Ordinal)
    if($i -lt 0){throw "Missing $begin"}
    $j=$text.IndexOf($end,$i,[StringComparison]::Ordinal)
    if($j -lt 0){throw "Missing $end"}
    $text.Substring($i,$j-$i).Replace([string][char]13,'').Trim()
}
$plain=$ani.Replace('meduziReplayCore.EnterReplay();','meduziAnimationReplayDepth++;').Replace('meduziReplayCore.ExitReplay();','meduziAnimationReplayDepth--;')
# The sample remains nested and nonpublic for the native GC hook.
$plain=$plain.Replace('internal sealed class MeduziAnimationSample','private sealed class MeduziAnimationSample')
$next=Get-TestMember -Index $idx -Id "M:$plugin.MeduziEventSequenceCore.Next"
if (($next.Node.Body.DescendantTokens().Text -join '') -cne '{returnunchecked(++lastMeduziEventSequence);}') { throw 'Shared sequence advance' }
$plain=$plain.Replace('new MeduziAnimationBytes { U = meduziEventSequenceCore.Next() }.Write4(packet, 8);','new MeduziAnimationBytes { U = ++meduziSequence }.Write4(packet, 8);')
foreach($pair in @(@('private bool TryApplyMeduziAnimation','private void TickMeduziAnimations'),
                   @('private sealed class MeduziAnimationSample','// A Unity sample'),
                   @('[StructLayout(LayoutKind.Explicit)]','private void HandleMeduziAnimation'))){
    if((Slice-Q6 $plain $pair[0] $pair[1]) -cne (Slice-Q6 $prior[0].Text $pair[0] $pair[1])){throw "Changed $($pair[0])"}
}
$protocol=Get-Content -Raw -LiteralPath (Join-Path $root 'src/Networking/EtgMultiplayerProtocol.cs')
if($protocol -notmatch 'public const byte Revision = 255;' -or $protocol -notmatch 'public const int CompatibilityRevision = 410;'){throw 'Wire/compat changed'}
$wire=Get-TestMember -Index $idx -Id 'T:EtgMultiplayer.MeduziPresentationWire'
if($wire.Source -notmatch 'AnimationSize = 24;' -or $wire.Source -notmatch 'UnderwaterDisappear = 1, UnderwaterReappear = 2, UnityAnimation = 3;'){throw 'Meduzi wire changed'}
$code=@"
using System;
$([IO.File]::ReadAllText($core.Path))
namespace UnityEngine { public static class Time { public static float unscaledTime; } }
namespace EtgMultiplayer {
using UnityEngine;
public partial class EtgMultiplayerPlugin : IMeduziReplayHost {
    $($sample.Source)
    $($holder.Source)
    $($tick.Source)
    $(Slice-Q6 $ani 'bool IMeduziReplayHost.AdvanceReplaySample' 'private void LogMeduziBodyFrame')
    class AIActor { public tk2dSpriteAnimator spriteAnimator=new tk2dSpriteAnimator(); }
    class tk2dSpriteAnimator {
        public Clip CurrentClip=new Clip(); public bool playing=true;
        public bool IsPlaying(string name){return playing;}
    }
    class Clip { public string name="dive"; }
    class MeduziPresentationWire { public const int UnityAnimation=3; }
    static bool MeduziAnimationTraceEnabled;
    AIActor actor=new AIActor();
    bool missing, nullActor, failNextApply;
    int traces;
    string order="";
    int checks;
    void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
    bool TryGetBossChildrenActor(int id,out AIActor found){found=nullActor?null:actor;return !missing;}
    void LogMeduziBodyFrame(int id,AIActor a,MeduziAnimationSample s,bool playing){traces++;}
    void TickMeduziBodyAnimations(){order+="B";}
    bool TryApplyMeduziAnimation(int id,AIActor a,MeduziAnimationSample s){
        order+=s.kind==3?"U":"W";
        if(failNextApply){failNextApply=false;return false;}
        s.applied=true;return true;
    }
    int Count(string field){
        return ((System.Collections.ICollection)typeof(MeduziReplayCore).GetField(field,
            System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(meduziReplayCore)).Count;
    }
    public int Run(){
        var c=meduziReplayCore;
        const string w="meduziUnderwaterSamples",u="meduziUnitySamples",e="meduziAnimationExpired";
        var water=new MeduziAnimationSample{kind=1,name="dive"};
        var shot=new MeduziAnimationSample{kind=3};
        var oldW=new MeduziAnimationSample();var oldU=new MeduziAnimationSample();
        c.StoreUnity(9,oldU);c.StoreUnderwater(9,oldW);
        c.StoreUnderwater(9,water);c.StoreUnity(9,shot);
        Time.unscaledTime=5f;
        TickMeduziAnimations();TickMeduziAnimations();
        Check(!oldW.applied && !oldU.applied && water.observedClip && shot.applied && order=="WUBB","replace/order/once");
        Check(Count(w)==1 && Count(u)==1 && Count(e)==0,"5s inclusive");
        actor.spriteAnimator.playing=false;
        TickMeduziAnimations();
        Check(water.completed && Count(w)==0 && Count(u)==1 && Count(e)==0,"finish/scratch");
        missing=true;Time.unscaledTime=5.001f;
        c.StoreUnderwater(9,water);TickMeduziAnimations();
        Check(Count(w)==1 && Count(u)==1,"missing actor");
        missing=false;nullActor=true;TickMeduziAnimations();
        Check(Count(w)==1 && Count(u)==1,"null actor");
        nullActor=false;TickMeduziAnimations();
        Check(Count(w)==0 && Count(u)==0 && Count(e)==0,"strict expiry");
        c.StoreUnderwater(1,water);c.StoreUnity(1,shot);c.StoreUnity(2,shot);
        c.Drop(1);c.Drop(1);
        Check(Count(w)==0 && Count(u)==1,"drop both by id");
        c.EnterReplay();
        try {
            c.EnterReplay();
            try {
                var scratch=(List<int>)typeof(MeduziReplayCore).GetField(e,
                    System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(c);
                scratch.Add(2); c.ClearSamples();
                Check(Count(e)==1 && Count(u)==0,"sample reset independent of scratch");
                c.ClearExpired();
                Check(Count(e)==0,"clear scratch");
                Check(c.IsReplaying && Count(w)==0 && Count(u)==0,"clear during replay");
                throw new InvalidOperationException();
            } finally {c.ExitReplay();}
        } catch(InvalidOperationException){Check(c.IsReplaying,"outer replay retained");}
        finally {c.ExitReplay();}
        Check(!c.IsReplaying,"exception unwound");
        for(int i=0;i<10;i++)c.StoreUnity(i,shot);
        c.TickUnity(this);
        Check(Count(u)==0 && Count(e)==0,"collect then delete");
        Check(typeof(EtgMultiplayerPlugin).GetNestedType("MeduziAnimationSample",System.Reflection.BindingFlags.NonPublic)==typeof(MeduziAnimationSample),
            "native reflection still resolves the sample");
        var retry=new MeduziAnimationSample{kind=1,name="dive"};
        order="";actor.spriteAnimator.playing=true;failNextApply=true;MeduziAnimationTraceEnabled=true;
        Time.unscaledTime=0f;c.StoreUnderwater(7,retry);TickMeduziAnimations();
        Check(!retry.applied && !retry.observedClip && order=="WB" && traces==1 && retry.lastTraceAt==0f,"failed apply is retained and traced");
        Time.unscaledTime=0.049f;TickMeduziAnimations();
        Check(retry.applied && retry.observedClip && !retry.completed && order=="WBWB" && traces==1,"retry once below trace boundary");
        Time.unscaledTime=0.05f;TickMeduziAnimations();TickMeduziAnimations();
        Check(order=="WBWBBB" && traces==2 && retry.lastTraceAt==0.05f && Count(w)==1,"inclusive trace boundary; no replay after application");
        MeduziAnimationTraceEnabled=false;
        return checks;
    }
}
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
$n=[EtgMultiplayer.EtgMultiplayerPlugin]::new().Run()
"PASS Q6: sources=$($idx.Sources.Count) Animation=8->5 Body=6->6 net=-3 externalWrites=0 baselineRefs=$($historic.Count) negatives=$($neg.Count) checks=$n C#5"
