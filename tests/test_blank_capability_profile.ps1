#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'max-four', 'force-max', 'deduplicate', 'resolve-first-only')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$sourceRoot = [IO.Path]::GetFullPath($SourceDirectory)
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) {
    throw 'Output must be a fresh direct TEMP child.'
}
function Assert-OutputPath {
    $cursor = [IO.DirectoryInfo]::new($output)
    while ($null -ne $cursor) {
        if ($cursor.Exists -and ($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse output ancestor: $($cursor.FullName)"
        }
        $cursor = $cursor.Parent
    }
}
Assert-OutputPath
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
Write-Output "BLANK_PROFILE_OUTPUT=$output"
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$profilePath = Join-Path $output 'EffectProfilesUnderTest.cs'
$executable = Join-Path $output 'BlankCapabilityProfileTests.exe'
$scratch = @($profilePath, $executable)
$result = [ordered]@{
    status = 'INCOMPLETE'; negativeControl = $NegativeControl; compileExit = $null
    testExit = $null; checks = 0; failures = $null; cleanup = 'NOT_RUN'; gameExecution = $false
    boundary = 'Production BlankEffectSpec, ResolveBlankCapability and CollectBlankCapabilityIds with synthetic database and inventory objects; no Unity or network execution.'
}
try {
    $source = Get-Content -LiteralPath (Join-Path $sourceRoot 'EtgMultiplayerEffectProfiles.cs') -Raw
    $slots = [regex]::Match($source, '        internal const int BlankCapabilitySlots = [^;]+;')
    $spec = [regex]::Match($source, '(?s)        internal sealed class BlankEffectSpec\s*\{.*?(?=        internal static BlankEffectSpec ResolveBlankCapability\()')
    $methods = [regex]::Match($source, '(?s)        internal static BlankEffectSpec ResolveBlankCapability\(.*?(?=        // Host side:)')
    if (-not $slots.Success -or -not $spec.Success -or -not $methods.Success) { throw 'Production profile member boundaries not found.' }
    $profile = @'
using System;
using System.Collections.Generic;
using UnityEngine;
namespace UnityEngine { public static class Mathf { public static float Max(float left, float right) { return left > right ? left : right; } } }
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
'@ + "`n" + $slots.Value + "`n" + $spec.Value + $methods.Value + "`n} }"
    $target = ''; $replacement = ''; $expected = ''
    switch ($NegativeControl) {
        'max-four' {
            $target = 'internal const int BlankCapabilitySlots = byte.MaxValue;'
            $replacement = 'internal const int BlankCapabilitySlots = 4;'
            $expected = 'FAIL capability slots use full byte count'
        }
        'force-max' {
            $target = 'spec.forceMultiplier *= item.BlankForceMultiplier;'
            $replacement = 'if (item.BlankForceMultiplier > spec.forceMultiplier) spec.forceMultiplier = item.BlankForceMultiplier;'
            $expected = 'FAIL force multipliers use native product'
        }
        'deduplicate' {
            $target = '                    ids.Add(item.PickupObjectId);'
            $replacement = "                    if (ids.Contains(item.PickupObjectId)) continue;`n" + $target
            $expected = 'FAIL collect includes every blank modifier only'
        }
        'resolve-first-only' {
            $target = 'i < ids.Length && i < BlankCapabilitySlots'
            $replacement = 'i < ids.Length && i < 1'
            $expected = 'FAIL resolve preserves each repeated item entry'
        }
    }
    if ($target) {
        if ([regex]::Matches($profile, [regex]::Escape($target)).Count -ne 1) { throw 'Mutation anchor missing or ambiguous.' }
        $profile = $profile.Replace($target, $replacement)
    }
    [IO.File]::WriteAllText($profilePath, $profile)
    $compile = @(& $compiler -nologo -noconfig -r:System.dll -r:System.Core.dll -codepage:65001 -langversion:5 -target:exe `
        "-out:$executable" $profilePath (Join-Path $PSScriptRoot 'BlankCapabilityProfileTests.cs') 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw 'Profile fixture compilation failed; see compile.log.' }
    $testOutput = @(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testOutput | Write-Output
    $summary = @($testOutput | Where-Object { $_ -match '^BLANK-CAPABILITY-PROFILE checks=(\d+) failures=(\d+)$' })
    if ($summary.Count -ne 1) { throw 'Missing completed fixture summary.' }
    $null = $summary[0] -match 'checks=(\d+) failures=(\d+)'
    $result.checks = [int]$Matches[1]
    $result.failures = [int]$Matches[2]
    if ($NegativeControl -eq 'none') {
        if ($result.testExit -ne 0) { throw 'Profile fixture failed; see test.log.' }
        $result.status = 'PASS_OFFLINE_ONLY'
    }
    else {
        if ($result.testExit -eq 0 -or -not ($testOutput -contains $expected)) { throw 'Negative control escaped its intended assertion.' }
        $result.status = 'NEGATIVE_CONTROL_REFUTED'
    }
}
catch { $result.status = 'FAILED'; $result.failure = $_.Exception.Message; throw }
finally {
    try {
        Assert-OutputPath
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.Contains($output)))
        })
        if ($consumers.Count) { throw 'Output has active consumers.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'Scratch outside output.' }
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
        }
        $result.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    }
    catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
