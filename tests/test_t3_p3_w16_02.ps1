#requires -Version 7
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$script:opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Tree([string]$s) {
    $t=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s,$script:opt)
    if($t.GetRoot().ContainsDiagnostics){throw ($t.GetDiagnostics() -join [Environment]::NewLine)}
    $t
}
function Src([string]$part) {
    $files=@(Get-ChildItem "$root/src" -Recurse -File -Filter "EtgMultiplayer$part.cs")
    if($files.Count -ne 1){throw "Expected exactly one source: $part"}
    [IO.File]::ReadAllText($files[0].FullName)
}
$flow=Src 'CannonbalrogSmokeHost'
$eyes=Src 'CannonbalrogEyes'
$life=Src 'ModEnemyLifecycle'
if($flow -match 'partial\s+class\s+EtgMultiplayerPlugin' -or $flow -notmatch 'internal static class CannonbalrogSmokeHostFlow') {throw 'Wrong W16-02 owner'}
if($life -notmatch 'ClearCannonbalrogSmokeCaptures\(\);\s*ClearCannonbalrogSmokeStreams\(\);\s*ClearCannonbalrogSmokeSender\(\);'){throw 'World cleanup no longer clears capture / receive / send in order'}
$eyeType=(Tree $eyes).GetRoot().Members[0].Members[0]
# Keep the literal production bases and members, excluding only unrelated eye VFX hooks.
$marker=$eyes.IndexOf('// W16-02: native smoke ports and per-instance storage.')
if($marker -le 0){throw 'Missing native smoke binding marker'}
$members=@($eyeType.Members|Where-Object { $_.SpanStart -gt $marker }|ForEach-Object { $_.ToFullString() })
if(!$members.Count -or $eyeType.BaseList.Types.Count -ne 3){throw 'Missing smoke port or holder'}
$adapter='using System; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin '+$eyeType.BaseList.ToString()+' {' + ($members -join [Environment]::NewLine) + '} }'
$clock='(System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency)'
if(([regex]::Matches($adapter,[regex]::Escape($clock))).Count -ne 4){throw 'Changed governor timing sites'}
$adapter=$adapter.Replace($clock,'Time.realtimeSinceStartup * 1000.0')
$common=@(
    foreach($suffix in 'CannonbalrogSmokeResources','CannonbalrogSmokeSampler','CannonbalrogSmokeCodec','CannonbalrogSmokeVisual','CannonbalrogSmokeCapture','CannonbalrogSmokeWire','CannonbalrogSmokeReplay','Protocol','ReliableStream','CannonbalrogSmokeSender','Transport','CannonbalrogSmokeTransport','WorkScheduler'){ Src $suffix }
    foreach($suffix in 'Tests','CodecTests','VisualTests','CaptureTests','WireTests','SenderTests','TransportTests','HostTests'){
        [IO.File]::ReadAllText((Join-Path $PSScriptRoot ("CannonbalrogSmoke"+$suffix+".cs")))
    }
    $adapter
)
$commonTrees=@($common|ForEach-Object { Tree $_ })
$refs=@([IO.Directory]::GetFiles("$PSHOME/ref",'*.dll')|ForEach-Object {[Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_)})
function Run-Case([string]$subject) {
    $comp=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create([guid]::NewGuid().ToString('N'),[Microsoft.CodeAnalysis.SyntaxTree[]]($commonTrees+@(Tree $subject)),[Microsoft.CodeAnalysis.MetadataReference[]]$refs,[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication))
    $ms=[IO.MemoryStream]::new()
    try{$res=$comp.Emit($ms); if(!$res.Success){throw (($res.Diagnostics|Where-Object Severity -eq Error|Select-Object -First 12) -join [Environment]::NewLine)}; $asm=[Reflection.Assembly]::Load($ms.ToArray())}finally{$ms.Dispose()}
    $out=[Console]::Out;$log=[IO.StringWriter]::new()
    try{[Console]::SetOut($log);$exit=$asm.EntryPoint.Invoke($null,$null)}finally{[Console]::SetOut($out)}
    @{Code=$exit;Log=$log.ToString()}
}
$r=Run-Case $flow
if($r.Code -ne 0 -or $r.Log -notmatch 'Cannonbalrog smoke: (\d+) checks, 0 failures\.' -or [int]$Matches[1] -lt 611){throw $r.Log}
$r.Log.Trim()
$negatives=@(
    ,@('now < state.cannonbalrogSmokeHostClock','false','host invalid clock')
    ,@('state.cannonbalrogSmokeEpoch != port.Epoch','false','host changed scope')
    ,@('if (state.cannonbalrogSmokeHostBound) port.ClearCaptures();','if (false) port.ClearCaptures();','host invalidation')
    ,@('if (!port.Reserve(out estimate, out start)) break;','if (!port.Reserve(out estimate, out start)) { }','host budget defers encoding')
)
foreach($n in $negatives){
    if([regex]::Matches($flow,[regex]::Escape($n[0])).Count -ne 1){throw "Missing mutant anchor $($n[0])"}
    $r=Run-Case ($flow.Replace($n[0],$n[1]))
    if($r.Code -ne 1 -or !$r.Log.Contains("FAIL "+$n[2])){throw "Missed mutant $($n[2]): $($r.Log)"}
}
'PASS W16-02: real C#5 flow, adapter, sender, capture and transport; lifecycle order and 4/4 targeted mutants.'
