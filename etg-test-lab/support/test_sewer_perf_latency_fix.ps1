#requires -Version 7.0
param(
    [string]$GameRoot = (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)),
    [string]$Product = (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'build/EtgMultiplayerMod.dll')
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$projectRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not (Test-Path (Join-Path $GameRoot 'BepInEx/core/BepInEx.dll'))) {
    $GameRoot = Split-Path -Parent $projectRoot
}

$checks = 0
function Check([bool]$cond, [string]$name) {
    if (-not $cond) { throw "FAIL $name" }
    $script:checks++
}

# 1. Static check: zero Resources.FindObjectsOfTypeAll left in EtgMultiplayerEnvironment.cs.
$envSource = [IO.File]::ReadAllText((Join-Path $projectRoot 'src/World/EtgMultiplayerEnvironment.cs'))
Check (-not $envSource.Contains('Resources.FindObjectsOfTypeAll')) 'no-resources-find-objects-of-type-all-in-environment'

# 2. Direct product DLL test for ExtraTrapLookupPolicy.
foreach ($file in 'BepInEx/core/BepInEx.dll', 'BepInEx/core/0Harmony.dll') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $GameRoot $file))
}
$managed = Join-Path $GameRoot 'EtG_Data/Managed'
Get-ChildItem -LiteralPath $managed -File | Where-Object Name -match '^(UnityEngine(\..+)?|Assembly-CSharp(-firstpass)?|PlayMaker)\.dll$' |
    ForEach-Object { [void][Reflection.Assembly]::LoadFrom($_.FullName) }
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Product).Path)
$policy = $assembly.GetType('EtgMultiplayer.ExtraTrapLookupPolicy')
Check ($null -ne $policy) 'extra-trap-lookup-policy-type-exists'
$needsRefresh = $policy.GetMethod('NeedsRefresh')
$nextRefreshAt = $policy.GetMethod('NextRefreshAt')
$resolveDelay = $policy.GetMethod('ResolveReplayDelay')
Check ([bool]$needsRefresh.Invoke($null, @($false, [single]10.0, [single]12.0))) 'different-dungeon-forces-refresh'
Check ([bool]$needsRefresh.Invoke($null, @($true, [single]10.0, [single]10.0))) 'expired-window-forces-refresh'
Check (-not [bool]$needsRefresh.Invoke($null, @($true, [single]11.5, [single]12.0))) 'within-cooldown-skips-rescan'
$t0 = 25.0
$refreshAt = [single]$nextRefreshAt.Invoke($null, @([single]$t0))
$scans = 0
for ($i = 0; $i -lt 30000; $i++) {
    $now = [single]($t0 + ($i % 1999) * 0.0005)
    if ([bool]$needsRefresh.Invoke($null, @($true, $now, $refreshAt))) {
        $scans++
        $refreshAt = [single]$nextRefreshAt.Invoke($null, @($now))
    }
}
Check ($scans -eq 0) '30000-misses-within-2s-trigger-zero-extra-scans'
Check ([Math]::Abs([single]$resolveDelay.Invoke($null, @([int]7, [int]8, [single]0.25, [single]5.0)) - 0.25) -lt 0.001) 'policy-delay-fast-before-cap'
Check ([Math]::Abs([single]$resolveDelay.Invoke($null, @([int]8, [int]8, [single]0.25, [single]5.0)) - 5.0) -lt 0.001) 'policy-delay-slow-at-cap'

# 3. Extracted DeferEnvironmentReplay + GoopForceClear* product methods test.
$out = Join-Path ([IO.Path]::GetTempPath()) ('sewer-perf-fix-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $out | Out-Null
try {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $framework = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319"
    $extractor = Join-Path $projectRoot 'tools/extract_product_members.ps1'
    $sourceDir = Join-Path $projectRoot 'src'
    $members = Join-Path $out 'ProductMembers.cs'
    $exe = Join-Path $out 'SewerPerfLatencyFixTests.exe'
    & $extractor -Source $sourceDir -Out $members -Usings @() -Members @{
        'EtgMultiplayerEnvironment.cs' = @(
            'EnvironmentIndexCapacity', 'EnvironmentReplayMaxAttempts',
            'EnvironmentReplayRetrySeconds', 'EnvironmentTerminalReplayRetrySeconds',
            'DeferEnvironmentReplay')
        'EtgMultiplayerGoop.cs' = @('GoopLiveLimit','GoopJournalCapacity','GoopJournalPruneSlack')
        'EtgMultiplayerGoopCausality.cs' = @('GoopRecordCell')
        'EtgMultiplayerGoopReplayApply.cs' = @('CanCaptureGoopCell')
        'EtgMultiplayerGoopCaptureHooks.cs' = @(
            'GoopCellCaptureGate',
            'GoopRemovePositionPrefix', 'GoopForceClearPrefix', 'GoopForceClearPostfix')
    }
    . (Join-Path $projectRoot 'tools/test_input_index.ps1')
    $sources = Get-EtgmSourceFile $sourceDir | Group-Object Name -AsHashTable -AsString
    $projection = Join-Path $out 'GoopPolicies.cs'
    $types = @{
        GoopCaptureReplayCore = @('goopPrimitiveDepth','goopTransformDepth','goopAddPointsDepth','goopAddPositionDepth',
            'goopForceClearDepth','goopRemoveCellPublishable','goopForceClearPublishable','goopPrimitiveChanged',
            'goopDeferredLiveFrom','nextGoopOpId','goopFlushAt','goopExpiredReplayRejects','goopDefinitionOverflow','goopCutCollecting',
            'PrimitiveDepth','TransformDepth','AddPointsDepth','AddPositionDepth','ForceClearDepth','PrimitiveChanged','NotePrimitiveChange',
            'EnterForceClear','ExitForceClear','PublishForceClear','ForceClearPublishable','ConsumeForceClear',
            'RemoveCellPublishable','ClearCellRemoval','PublishCellRemoval','AllocateOpId','DeferredLiveFrom','DeferLive',
            'CutCollecting','FlushAt','ScheduleFlush','RecordDefinitionOverflow','RejectExpired')
        GoopLiveJournalPolicy = @('RecordCell','Append')
    }
    $policies = foreach ($type in $types.Keys) {
        $leaf = if ($type -eq 'GoopLiveJournalPolicy') { 'EtgMultiplayerGoopLiveJournal.cs' } else { 'EtgMultiplayerGoopCaptureReplayCore.cs' }
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($sources[$leaf][0].FullName))
        $owner = @($tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq $type })
        if ($owner.Count -ne 1) { throw "Missing or ambiguous Goop policy: $type" }
        $body = $owner[0].Members | Where-Object {
            $_.Identifier.ValueText -cin $types[$type] -or $_.Declaration.Variables.Identifier.ValueText -cin $types[$type]
        } | ForEach-Object ToString
        "internal class $type {`n$($body -join "`n")`n}"
    }
    [IO.File]::WriteAllText($projection, "using System; using UnityEngine; using Port = EtgMultiplayer.EtgMultiplayerPlugin.GoopLiveJournalPort;`nnamespace EtgMultiplayer {`n$($policies -join "`n")`n}")
    $compile = @(& $csc /nologo /noconfig /utf8output /langversion:5 /optimize+ /target:exe `
        "/out:$exe" "-r:$framework/System.dll" "-r:$framework/System.Core.dll" `
        $sources['EtgMultiplayerGoopWire.cs'][0].FullName $members $projection (Join-Path $PSScriptRoot 'SewerPerfLatencyFixTests.cs') 2>&1)
    if ($LASTEXITCODE -ne 0) { $compile | Write-Output; throw "COMPILATION_FAILED: exit=$LASTEXITCODE" }
    $runOut = @(& $exe 2>&1)
    if ($LASTEXITCODE -ne 0) { $runOut | Write-Output; throw "EXE_FAILED: exit=$LASTEXITCODE" }
    $extLine = ($runOut | Where-Object { $_ -like 'EXTRACTED_CHECKS=*' } | Select-Object -First 1)
    Check (-not [string]::IsNullOrEmpty($extLine)) 'extracted-exe-reported-checks'
    $checks += [int]($extLine.Split('=')[1])
}
finally {
    if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force }
}

Write-Host ("SEWER_PERF_LATENCY_FIX checks=" + $checks + " failures=0")
