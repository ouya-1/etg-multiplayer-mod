#requires -Version 7.0
# F5: C#5 syntax, declaration and executable differential; memory only.
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$sourceFiles = @(Get-EtgmSourceFile (Join-Path $PSScriptRoot '../../../src'))
function Read-CurrentSource([string]$leaf) {
    $found = @($sourceFiles | Where-Object Name -ieq $leaf)
    if ($found.Count -ne 1) { throw "Expected one $leaf in src, found $($found.Count)" }
    [IO.File]::ReadAllText($found[0].FullName)
}
$root=(Join-Path $PSScriptRoot '../../..')
$base='38454ccdb330697ac6c433d12ff0c0762404e3f3'
$files=@('src/Diagnostics/EtgMultiplayerProfiler.cs',
    'src/Diagnostics/EtgMultiplayerAllocRecorder.cs',
    'src/Gameplay/ItemsAndOther/EtgMultiplayerAllocAttribution.cs')
$classes=@('ProfilerState','AllocRecorderState','AllocAttributionState')
$holders=@('profilerState','allocRecorderState','allocAttributionState')
$expected=@(46,39,22)
$options=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse-Unit($text){
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$options)
    $errors=@($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if($errors.Count){throw ($errors -join '; ')}
    $tree.GetRoot()
}
function Parse-Plugin($text){
    (Parse-Unit $text).DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.Text -eq 'EtgMultiplayerPlugin'
    }
}
function Fields($type){
    $result=@{}
    foreach($d in $type.Members){
        if($d -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
           $d.Modifiers.Text -contains 'static' -or $d.Modifiers.Text -contains 'const'){continue}
        foreach($v in $d.Declaration.Variables){
            $result.Add($v.Identifier.Text,("$($d.Modifiers.Text -contains 'readonly') " + $d.Declaration.Type + " " + $v))
        }
    }
    return $result
}
$before=@()
$after=@()
$net=0
for($i=0;$i -lt 3;$i++){
    $p=$files[$i]
    $old=git -C $root show "$($base):$p"
    if($LASTEXITCODE){throw "Unable to read $p at $base"}
    $a=Parse-Plugin ($old -join [string][char]10)
    $live=(Read-CurrentSource ([IO.Path]::GetFileName($p))).Replace([string][char]13,'')
    $b=Parse-Plugin $live
    $before+=$a
    $after+=$b
    $c=$classes[$i]; $h=$holders[$i]
    if($c -ceq 'ProfilerState'){
        # Undo only Q7 for the historical F5 comparison. Probe still compiles the live members.
        $unit=Parse-Unit (Read-CurrentSource 'EtgMultiplayerReceiveLatencyCore.cs')
        $ns=$unit.Members[0]
        $core=@($ns.Members|Where-Object {$_.Identifier.Text -ceq 'ReceiveLatencyCore'})
        if($unit.Members.Count -ne 1 -or $ns -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -or
           $ns.Name.ToString() -cne 'EtgMultiplayer' -or $ns.Members.Count -ne 1 -or
           $core.Count -ne 1 -or $core[0].Modifiers.ToString() -cne 'internal sealed'){throw 'Q7 core'}
        $storage=@($core[0].Members|Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]})
        $reset=@($core[0].Members|Where-Object {$_.Identifier.Text -ceq 'Reset'})
        $owner='private readonly ReceiveLatencyCore receiveLatencyCore = new ReceiveLatencyCore();'
        $call='receiveLatencyCore.Reset();'
        $perfReset=$b.Members|Where-Object {$_.Identifier.Text -ceq 'PerfReset'}
        $direct=(Fields $b).Count
        if($direct -ne 99 -or @($b.Members|Where-Object {$_.ToString() -ceq $owner}).Count -ne 1 -or
           ($storage.Modifiers.Text -join ',') -cne 'private,private,private' -or
           ($storage.Declaration.Variables.Identifier.Text -join ',') -cne 'perfSlowReceiveFrames,perfWorstHandlerMs,perfWorstHandlerType' -or
           $reset.Count -ne 1 -or $reset[0].Modifiers.ToString() -cne 'internal' -or $reset[0].ReturnType.ToString() -cne 'void' -or
           $reset[0].ParameterList.Parameters.Count -ne 0 -or $reset[0].Body.Statements.Count -ne 3 -or
           @($perfReset.Body.Statements|Where-Object {$_.ToString() -ceq $call}).Count -ne 1){throw 'Q7 profiler projection'}
        $reverse=$live.Replace($owner,(($storage|ForEach-Object ToString) -join ([char]10+'        ')))
        $reverse=$reverse.Replace($call,(($reset[0].Body.Statements|ForEach-Object ToString) -join ([char]10+'            ')))
        $b=Parse-Plugin $reverse
        "Q7 Profiler live=$direct projected=$((Fields $b).Count)"
    }
    # Flatten just the later owners for the declaration/text comparison. The
    # executable probe above keeps the original live plugin in $after.
    if($c -ceq 'ProfilerState'){
        $map=Parse-Plugin (Read-CurrentSource 'EtgMultiplayerMapTeleport.cs')
        $metrics=$map.Members|Where-Object {$_.Identifier.Text -ceq 'MapPadLookupMetricsCore'}
        $resetMap=$metrics.Members|Where-Object {$_.Identifier.Text -ceq 'ResetWindow'}
        $statements=@($resetMap.Body.Statements|ForEach-Object ToString)
        if(($statements -join '|') -cne 'profiledPadLookups = profiledPadSceneScans = 0;|profiledPadLookupTicks = 0;'){throw 'map metrics reset'}
        $call='mapPadLookupMetrics.ResetWindow();'
        if(([regex]::Matches($reverse,[regex]::Escape($call))).Count -ne 1){throw 'map metrics call'}
        $oldReset=($statements -join ([char]10+'            ')).Replace('profiledPad','mapPad')
        $b=Parse-Plugin $reverse.Replace($call,$oldReset)
    } elseif($c -ceq 'AllocAttributionState'){
        $core=$b.Members|Where-Object {$_.Identifier.Text -ceq 'AuthoredAudioHookSampleCore'}
        $owner='private readonly AuthoredAudioHookSampleCore authoredAudioHookSample = new AuthoredAudioHookSampleCore();'
        $f=@($core.Members|Where-Object {$_.Kind() -eq 'FieldDeclaration'})
        $resetHook=$core.Members|Where-Object {$_.Identifier.Text -ceq 'BeginFrame'}
        $record=$core.Members|Where-Object {$_.Identifier.Text -ceq 'RecordCall'}
        if(($f.Declaration.Variables.Identifier.Text -join ',') -cne 'aaHookTicks,aaHookCalls' -or
           ($record.Body.Statements -join '|') -cne 'aaHookTicks += elapsedTicks;|aaHookCalls++;' -or
           ($resetHook.Body.Statements -join '|') -cne 'aaHookTicks = 0;|aaHookCalls = 0;' -or
           !$core.ToString().Contains('return aaHookTicks;') -or !$core.ToString().Contains('return aaHookCalls;') -or
           !$live.Contains($owner)){throw 'audio hook owner'}
        $legacy=(($f|ForEach-Object {$_.ToString().Replace('private ','internal ')}) -join ([char]10+'        '))
        $reverse=$live.Replace($core.ToString(),'').Replace($owner,$legacy)
        $reverse=$reverse.Replace('authoredAudioHookSample.BeginFrame();',($resetHook.Body.Statements -join ([char]10+'            ')))
        $b=Parse-Plugin $reverse.Replace('authoredAudioHookSample.Ticks','aaHookTicks').Replace('authoredAudioHookSample.Calls','aaHookCalls')
    }
    $state=@($b.Members|Where-Object {$_.Identifier.Text -ceq $c})
    if($state.Count -ne 1 -or ($state[0].Modifiers.Text -join ' ') -ne 'private sealed'){throw $c}
    $original=Fields $a
    $current=Fields $b
    $moved=Fields $state[0]
    if($moved.Count -ne $expected[$i] -or $current[$h] -cne "True $c $h = new $c()" -or
       $current.Count+$moved.Count -ne $original.Count+1){throw "field count/holder: $p"}
    foreach($key in $original.Keys){
        if($current.ContainsKey($key) -eq $moved.ContainsKey($key)){throw "duplicate or missing $key"}
        $value=if($moved.ContainsKey($key)){$moved[$key]}else{$current[$key]}
        if($value -cne $original[$key]){throw "changed declaration: $key"}
    }
    $other = {param($node) ($node.Members|Where-Object {
        $_ -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Identifier.Text -cne $c
    } | ForEach-Object ToString) -join '|' }
    $left=(& $other $a).Replace([string][char]13,'')
    $right=(& $other $b).Replace([string][char]13,'').Replace("$h.",'')
    if($left -cne $right){throw "non-field drift: $p"}
    $net+=$original.Count-$current.Count
    "$c $($original.Count) -> $($current.Count), moved $($moved.Count)"
}
if($net -ne 104){throw "net $net"}

# Compile actual recorder, hit sampling and report methods with only their
# dependencies. No game hooks, native imports or clock sampling in this probe.
function Probe($types,$new){
    $parts=@()
    $prefix=@('','','')
    for($i=0;$i -lt 3;$i++){
        $current=$types[$i]
        $nested=$after[$i].Members|Where-Object {$_.Identifier.Text -ceq $classes[$i]}
        $names=Fields $nested
        if($new){
            $parts+=$nested.ToString()
            $prefix[$i]=$holders[$i]+'.'
        }
        foreach($m in $current.Members){
            if($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]){
                $vars=@($m.Declaration.Variables|Where-Object {
                    $_.Identifier.Text -in @('QueueBuckets','AllocRecorderSlots','profileEnabled','allocFrames','allocProbeNs',$holders[$i]) -or
                    (!$new -and $names.ContainsKey($_.Identifier.Text))
                })
                if($vars.Count){$parts+=($m.Modifiers.Text -join ' ')+' '+$m.Declaration.Type+' '+(($vars|ForEach-Object ToString) -join ', ')+';'}
            }elseif($m.Identifier.Text -in @('CoalescedChildProfile','AllocRec','ProfileCombatHit','ProfileSend','AllocRecorderStore','AllocReport')){
                $parts+=$m.ToString()
            }
        }
    }
    $src=@"
using System;
using System.Collections.Generic;
using System.Diagnostics;
public class Probe {
$($parts -join [Environment]::NewLine)
    bool IsClient;
    string lines="";
    string DescribeAllocHooks(double n){return "";}
    void LogBoth(string s){lines+=s;}
    public static string Run(){return new Probe().Sample();}
    string Sample(){
        if($($prefix[1])allocRecPrevUsed!=-1 || $($prefix[2])allocPrevD!=-1 || $($prefix[2])allocReportAt!=-100f)
            throw new Exception("initial sentinels");
        for(int i=0;i<22;i++){
            ProfileCombatHit(-1,2);
            ProfileSend(7);
            AllocRec r=new AllocRec(); r.wallMs=i;
            AllocRecorderStore(r);
        }
        if($($prefix[0])profileSendBytes!=154 || $($prefix[0])perfCombatHitIndexMs!=44 ||
           $($prefix[0])perfCombatHitApplyMs!=0 || $($prefix[1])allocRecCount!=20 ||
           $($prefix[1])allocRecTop[0].wallMs!=20 || $($prefix[1])allocRecTop[1].wallMs!=21)
            throw new Exception("samples");
        allocFrames=2; $($prefix[2])allocModSum=4096;
        AllocReport(15f); string first=lines;
        AllocReport(16f);
        if(lines!=first || !lines.Contains("modKB/f=2.0 ") || allocFrames!=0 ||
           $($prefix[2])allocModSum!=0 || $($prefix[2])allocReportAt!=16f)
            throw new Exception("report/reset");
        return lines;
    }
}
"@
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($src,$options)
    $refs=[Microsoft.CodeAnalysis.MetadataReference[]]@([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)|
        Where-Object {$_ -match '[\\/](System\.(Private\.CoreLib|Runtime|Collections|Diagnostics\.Process)|netstandard)\.dll$'} |
        ForEach-Object {[Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_)})
    $opts=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
    $comp=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create("F5$new",[Microsoft.CodeAnalysis.SyntaxTree[]]@($tree),$refs,$opts)
    $stream=[IO.MemoryStream]::new()
    $emit=$comp.Emit($stream)
    if(!$emit.Success){throw (($emit.Diagnostics | Where-Object Severity -eq Error) -join '; ')}
    [Reflection.Assembly]::Load($stream.ToArray()).GetType('Probe').GetMethod('Run').Invoke($null,$null)
}
$baseline=Probe $before $false
$actual=Probe $after $true
if(!$actual -or $baseline -cne $actual){throw 'report changed'}
"F5 PASS C#5 net=$net repeated=22 reset/empty window/output equal"
