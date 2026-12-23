#requires -Version 7.0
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
$before = foreach ($path in $files) {
    $original = git --no-optional-locks -C $root show "${base}:$path"
    if ($LASTEXITCODE) { throw "Missing historical input $path" }
    Parse-Plugin ($original -join "`n")
}
$after = foreach ($path in $files[0..1]) { Parse-Plugin (Read-CurrentSource ([IO.Path]::GetFileName($path))) }
$hooks = Parse-Plugin (Read-CurrentSource 'EtgMultiplayerAllocHooks.cs')
$attribution = Parse-Unit (Read-CurrentSource 'EtgMultiplayerAllocAttribution.cs')
$after += $attribution.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'FrameAllocationAttribution'
}
function Probe($types,$new){
    $parts = @()
    $prefix = @('','','')
    $window = @()
    $samples = 'profileSendBytes','profileSends','perfCombatHitSamples','perfCombatHitApplyMs',
        'perfCombatHitApplyMaxMs','perfCombatHitIndexMs','perfCombatHitIndexMaxMs','allocRecTop','allocRecCount','allocRecPrevUsed'
    $metrics = 'allocFrames','allocPrevD','allocReportAt','allocModSum','allocOtherSum','allocPreSum',
        'allocMidSum','allocTailSum','allocLateSum','allocRenderSum','allocPreRenderSum','allocInRenderSum',
        'allocPostRenderSum','allocGcCount','allocNegativeFrames','allocProbeNs'
    foreach ($owner in $types) {
        foreach ($member in $owner.Members) {
            if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $names = $member.Declaration.Variables.Identifier.ValueText
                if (@($names | Where-Object {$_ -in $metrics}).Count) { $window += $member.ToString() }
                elseif (@($names | Where-Object {
                    $_ -in 'QueueBuckets','AllocRecorderSlots','profileEnabled','profilerState','allocRecorderState' -or
                    (!$new -and $_ -in $samples)
                }).Count) { $parts += $member.ToString() }
            } elseif ($member.Identifier.ValueText -in 'ProfilerState','AllocRecorderState','CoalescedChildProfile',
                'AllocRec','ProfileCombatHit','ProfileSend','AllocRecorderStore') {
                $parts += $member.ToString()
            } elseif ($member.Identifier.ValueText -in 'AllocReport','ProbeNs' -or
                ($new -and $owner -eq $types[2] -and $member.Identifier.ValueText -in 'IsClient','LogBoth')) {
                $window += $member.ToString()
            }
        }
    }
    if ($new) {
        $prefix = @('profilerState.','allocRecorderState.','allocAttributionState.')
        $parts += ($hooks.Members | Where-Object {
            $_.Declaration.Variables.Identifier.ValueText -contains 'allocAttributionState'
        }).ToString()
        $parts += 'sealed class FrameAllocationAttribution {'
    }
    $parts += $window
    if ($new) { $parts += 'Probe host;' }
    $parts += @"
    public void Report(Probe receiver) {
        $(if($new){'host=receiver;'})
        if(allocPrevD!=-1 || allocReportAt!=-100f || allocFrames!=0 || allocModSum!=0)
            throw new Exception("initial allocation window");
        allocFrames=2; allocModSum=4096;
        AllocReport(15f); string first=receiver.lines;
        AllocReport(16f);
        if(receiver.lines!=first || !first.Contains("modKB/f=2.0 ") || allocFrames!=0 ||
           allocModSum!=0 || allocReportAt!=16f) throw new Exception("report/reset");
    }
"@
    if ($new) { $parts += '}' }
    $src=@"
using System;
using System.Collections.Generic;
using System.Diagnostics;
public class Probe {
$($parts -join [Environment]::NewLine)
    bool IsClient;
    string lines="";
    string DescribeAllocHooks(double frames){return DescribeHooks(frames);}
    string DescribeHooks(double frames){if(frames!=2)throw new Exception("frame count");return " hooks";}
    void LogBoth(string s){lines+=s;}
    public static string Run(){
        var first = new Probe(); var second = new Probe();
        second.IsClient=true;
        string hostReport=first.Sample(), clientReport=second.Sample();
        if(!hostReport.Contains("role=host") || !clientReport.Contains("role=client") || first.lines!=hostReport)
            throw new Exception("report ownership");
        return hostReport + clientReport;
    }
    string Sample(){
        if($($prefix[1])allocRecPrevUsed!=-1 || $($prefix[0])profileSendBytes!=0 || $($prefix[1])allocRecCount!=0)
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
        $($prefix[2])Report(this);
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
"F5 PASS C#5 host/client repeated=22 reset/empty window/output equal"
