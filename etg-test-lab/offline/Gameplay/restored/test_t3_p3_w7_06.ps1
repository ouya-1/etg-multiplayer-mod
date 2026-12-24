#requires -Version 7
param([switch]$SmokeFixtureOnly, [switch]$BaselineOnly)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../../../..").Path
. "$PSScriptRoot/../test_track_n2_state.ps1"
$fixtureText = Get-Content "$PSScriptRoot/../../../support/game-dll/Gameplay/test_cannonbalrog_smoke.ps1" -Raw
$syntax = [scriptblock]::Create($fixtureText).Ast
function Import-SmokeNode($pattern) {
    $hit = @($syntax.EndBlock.Statements | Where-Object { $_.Extent.Text -cmatch $pattern })
    if ($hit.Count -ne 1) { throw "Smoke fixture statement: $pattern" }
    . ([scriptblock]::Create($hit[0].Extent.Text))
}
$project = $root
foreach ($pattern in '^function Resolve-EtgmSrc','^\$paths =','^\$caseIndices =','^\$clockMsCanon =','^\$clockMsText =','^\$clockSecCanon =','^\$mutants =') {
    . Import-SmokeNode $pattern
}
$eyes = [IO.File]::ReadAllText((Resolve-EtgmSrc $root 'EtgMultiplayerCannonbalrogEyes.cs'))
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($eyes)
$native = $tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
$bindings = $native.Members | Where-Object { $_.ToString() -cmatch 'CannonbalrogSmoke|SmokeCapture' } | ForEach-Object { $_.ToFullString() }
$adapter = 'using System; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin ' + $native.BaseList.ToString() + ' { ' + ($bindings -join "`n") + '} }'
$sources = @(foreach ($index in $caseIndices) {
    $file = Get-TestInputPlainItem (Join-Path $root $paths[$index])
    [IO.File]::ReadAllText($file.FullName).Replace($clockMsCanon,$clockMsText)
}; $adapter.Replace($clockMsCanon,$clockMsText))
function Run-SmokeCase([string[]]$case) {
    $assembly = Import-N2Assembly (New-N2Compilation $case -Exe)
    $writer = [IO.StringWriter]::new()
    $previous = [Console]::Out
    try {
        [Console]::SetOut($writer)
        $result = $assembly.EntryPoint.Invoke($null,$null)
    } finally { [Console]::SetOut($previous) }
    $log = $writer.ToString()
    $summary = [regex]::Match($log,'(?m)^Cannonbalrog smoke: (\d+) checks, (\d+) failures\.\s*$')
    if (!$summary.Success -or $log.Contains('UNEXPECTED')) { throw "Incomplete fixture: $log" }
    return @{ Code=$result; Checks=[int]$summary.Groups[1].Value; Failures=[int]$summary.Groups[2].Value; Log=$log }
}
$result = Run-SmokeCase $sources
if ($result.Code -ne 0 -or $result.Failures -ne 0 -or $result.Checks -le 0) { throw $result.Log }
Write-Host $result.Log.Trim()
if ($BaselineOnly) { return }
$slot = [array]::IndexOf($caseIndices,19)
$set = @($mutants | Where-Object { $_[1] -eq 19 })
if ($set.Count -ne 43) { throw 'Receiver mutation inventory changed' }
if (!$SmokeFixtureOnly) {
    $set = @($set | Where-Object { $_[0] -in 'client-floor','client-actor-floor','client-hidden-sequence' })
    $set += ,@('batch-time', 'adapter', '>= batchMs', '>= 1000', 'batch time limits sends')
    $set += ,@('control-budget', 'adapter', 'workGovernor.RemainingControlReserveMs', '0.0', 'reserve only unused control time')
}
foreach ($mutation in $set) {
    $case = [string[]]$sources.Clone()
    $target = if ($mutation[1] -eq 'adapter') { $case.Length - 1 } else { $slot }
    if ([regex]::Matches($case[$target],[regex]::Escape($mutation[2])).Count -ne 1) { throw "Missing anchor $($mutation[0])" }
    $case[$target] = $case[$target].Replace($mutation[2],$mutation[3])
    $negative = Run-SmokeCase $case
    if ($negative.Code -ne 1 -or $negative.Checks -ne $result.Checks -or $negative.Failures -le 0 -or !$negative.Log.Contains('FAIL '+$mutation[4])) { throw "Uncaught smoke mutant $($mutation[0]): $($negative.Log)" }
}
"PASS smoke controls: $($set.Count) intended failures; offline only"
