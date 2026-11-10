param(
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$BaselineRevision = '',
    [switch]$ExpectRegression
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (-not $output.StartsWith($temp + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Fresh output required' }
$ancestor = $output
while ($ancestor) {
    if (Test-Path -LiteralPath $ancestor) {
        if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse ancestor: $ancestor" }
    }
    $parent = [IO.Path]::GetDirectoryName($ancestor)
    if ($parent -eq $ancestor) { break }
    $ancestor = $parent
}
$null = New-Item -ItemType Directory -Path $output
$extracted = Join-Path $output 'MetronomeRecoveryProductMethods.cs'
$executable = Join-Path $output 'MetronomeRecoveryTests.exe'
$compileExit = -1
$testExit = -1
$testOutput = @()
$cleanup = 'NOT_ATTEMPTED'
try {
    $sources = @{}
    foreach ($file in @('EtgMultiplayerRecoveryState.cs', 'EtgMultiplayerPickupState.cs', 'EtgMultiplayerCombat.cs')) {
        $sources[$file] = if ($BaselineRevision) {
            $text = & git -C $project show ($BaselineRevision + ':src/' + $file)
            if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline source: $file" }
            $text -join "`n"
        } else { [IO.File]::ReadAllText((Join-Path $project ('src\' + $file))) }
    }
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using System.IO; using System.Reflection; using System.Text; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    $methodGroups = @{
        'EtgMultiplayerRecoveryState.cs' = @('CaptureRecoveryEquipment', 'CaptureRecoveryInventory', 'RequireRecovery',
            'ValidateRecoveryInventory', 'WriteRecoveryEquipment', 'ReadRecoveryEquipment', 'EncodeRecoveryInventory',
            'DecodeRecoveryInventory', 'ValidateRecoveryAssets', 'CreateRecoveryItem', 'RecoveryItemMounted',
            'MountRecoveryItem', 'MountRecoveryGun', 'DeserializeRecoveryItem', 'ApplyRecoveryInventory',
            'CaptureRecoveryChallengeMode')
        'EtgMultiplayerPickupState.cs' = @('EquipmentKind', 'CapturePickupStateCore', 'EncodePickupState',
            'DecodePickupState', 'ReconstructMergedVolley', 'ApplyPickupState')
        'EtgMultiplayerCombat.cs' = @('IsFinite')
    }
    foreach ($file in $methodGroups.Keys) {
        foreach ($name in $methodGroups[$file]) {
            $matches = [regex]::Matches($sources[$file], '(?ms)^        private [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
            if ($matches.Count -ne 1) { throw "Method extraction mismatch: $file $name" }
            $pieces.Add($matches[0].Value)
        }
    }
    foreach ($entry in @(
        @('EtgMultiplayerRecoveryState.cs', 'RecoveryEquipment'), @('EtgMultiplayerRecoveryState.cs', 'RecoveryInventory'),
        @('EtgMultiplayerPickupState.cs', 'PickupState')
    )) {
        $matches = [regex]::Matches($sources[$entry[0]], '(?ms)^        private sealed class ' + $entry[1] + '\b.*?^        \}')
        if ($matches.Count -ne 1) { throw "Class extraction mismatch: $($entry[1])" }
        $pieces.Add($matches[0].Value)
    }
    $fieldGroups = @{
        'EtgMultiplayerRecoveryState.cs' = @('MaxRecoveryBytes', 'RecoverySelectedItem', 'applyingRecovery', 'recoveryInventoryQuarantine',
            'recoveryChallengeNoneKnown', 'recoveryChallengeChangeDepth')
        'EtgMultiplayerPickupState.cs' = @('MaxPickupStateBytes', 'PickupStateMinimum', 'PassivePickedThisRun', 'ActivePickedThisRun', 'applyingPickupState')
    }
    foreach ($file in $fieldGroups.Keys) {
        foreach ($name in $fieldGroups[$file]) {
            $matches = [regex]::Matches($sources[$file], '(?m)^        private [^;\r\n]*\b' + $name + '\b[^;]*;')
            if ($matches.Count -ne 1) { throw "Field extraction mismatch: $file $name" }
            $pieces.Add($matches[0].Value)
        }
    }
    $pieces.Add('} }')
    [IO.File]::WriteAllText($extracted, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $fixture = Join-Path $PSScriptRoot 'MetronomeRecoveryTests.cs'
    $compilerOutput = @(& $compiler -nologo -codepage:65001 -langversion:5 "-out:$executable" $extracted $fixture 2>&1)
    $compileExit = $LASTEXITCODE
    if ($compileExit -ne 0) { $compilerOutput | Write-Output; throw "Static CLR compilation failed: $compileExit" }
    $testOutput = @(& $executable 2>&1)
    $testExit = $LASTEXITCODE
    $testOutput | Write-Output
} finally {
    foreach ($path in @($executable, $extracted)) {
        $resolved = [IO.Path]::GetFullPath($path)
        if (-not $resolved.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Cleanup escapes owned output' }
        if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Force }
    }
    $cleanup = 'REMOVED_TEST_EXECUTABLE_AND_EXTRACTED_SOURCES'
    $summary = [regex]::Match(($testOutput -join "`n"), 'METRONOME_RECOVERY_STATIC_CLR checks=(\d+) failures=(\d+) native=false')
    [ordered]@{
        issue = 444
        sourceHead = $(if ($BaselineRevision) { $BaselineRevision } else { (& git -C $project rev-parse HEAD) })
        sourceMode = $(if ($BaselineRevision) { 'COMMITTED_BASELINE' } else { 'CURRENT_WORKTREE_FILES' })
        scope = 'EXTRACTED_MOD_CAPTURE_CODEC_AND_APPLYRECOVERYINVENTORY_WITH_STUBBED_GAME_AND_METRONOME'
        native = $false
        window = 'NOT_USED'
        compileExit = $compileExit
        testExit = $testExit
        checks = $(if ($summary.Success) { [int]$summary.Groups[1].Value } else { 0 })
        failures = $(if ($summary.Success) { [int]$summary.Groups[2].Value } else { $null })
        failedCases = @($testOutput | Where-Object { $_ -like 'FAIL *' })
        expectedRegression = [bool]$ExpectRegression
        cleanup = $cleanup
    } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
}
if (-not $summary.Success) { throw 'Missing static CLR result' }
Write-Output ('METRONOME_RECOVERY_RESULT ' + (Join-Path $output 'result.json'))
if ($ExpectRegression) {
    if ($testExit -eq 0 -or [int]$summary.Groups[2].Value -eq 0) { throw 'Expected baseline regression was not observed' }
} elseif ($testExit -ne 0 -or [int]$summary.Groups[2].Value -ne 0) { throw 'Metronome recovery static CLR regression failed' }
