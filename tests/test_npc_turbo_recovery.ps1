param(
    [Parameter(Mandatory)][string]$DecompiledRoot,
    [string]$SourceRevision = '',
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-npc-turbo-recovery-run-' + [guid]::NewGuid().ToString('N')))
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; invoke with -NoProfile.' }
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$decompiled = (Resolve-Path -LiteralPath $DecompiledRoot).Path
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\', '/')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\', '/')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot) { throw 'Output must be a fresh direct child of TEMP.' }
if (Test-Path -LiteralPath $output) { throw 'Output already exists; prior results must be preserved.' }
function Assert-NoReparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
function Read-Product {
    if ($SourceRevision) {
        $text = & git -C $project show ($SourceRevision + ':src/EtgMultiplayerRecoveryState.cs')
        if ($LASTEXITCODE -ne 0) { throw 'Cannot read selected product revision.' }
        return $text -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerRecoveryState.cs'))
}
function Read-Unique([string]$Text, [string]$Pattern, [string]$Label) {
    $found = [regex]::Matches($Text, $Pattern)
    if ($found.Count -ne 1) { throw "Source member not unique: $Label" }
    return $found[0].Value
}
Assert-NoReparse $output
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$fixture = Join-Path $PSScriptRoot 'NpcTurboRecoveryTests.cs'
foreach ($path in @($compiler, $fixture)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing input: $path" }
}
$product = Read-Product
$productMembers = @('CaptureRecoveryInventory', 'CaptureRecoveryChallengeMode', 'RequireRecovery',
    'ValidateRecoveryInventory', 'WriteRecoveryEquipment', 'ReadRecoveryEquipment', 'EncodeRecoveryInventory',
    'DecodeRecoveryInventory', 'ValidateRecoveryAssets', 'ApplyRecoveryInventory')
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using System.IO; using System.Reflection; using System.Text; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($name in $productMembers) {
    $pieces.Add((Read-Unique $product ('(?ms)^        private [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}') $name))
}
foreach ($name in @('RecoveryEquipment', 'RecoveryInventory')) {
    $pieces.Add((Read-Unique $product ('(?ms)^        private sealed class ' + $name + '\b.*?^        \}') $name))
}
foreach ($name in @('MaxRecoveryBytes', 'RecoverySelectedItem', 'applyingRecovery', 'recoveryInventoryQuarantine',
    'recoveryChallengeNoneKnown', 'recoveryChallengeChangeDepth')) {
    $pieces.Add((Read-Unique $product ('(?m)^        private [^;\r\n]*\b' + $name + '\b[^;]*;') $name))
}
$pieces.Add('} }')

$player = [IO.File]::ReadAllText((Join-Path $decompiled 'PlayerController.cs'))
$manager = [IO.File]::ReadAllText((Join-Path $decompiled 'GameManager.cs'))
$modifier = [IO.File]::ReadAllText((Join-Path $decompiled 'StatModifier.cs'))
$stats = [IO.File]::ReadAllText((Join-Path $decompiled 'PlayerStats.cs'))
$turbo = [IO.File]::ReadAllText((Join-Path $decompiled 'TurboModeController.cs'))
$null = Read-Unique $player '(?m)^\tprivate void LateUpdate\(\)\s*\{\s*UpdateTurboModeStats\(\);' 'LateUpdate calls UpdateTurboModeStats first'
$native = [Collections.Generic.List[string]]::new()
$native.Add('using System; using System.Collections.Generic; public partial class PlayerController {')
$native.Add((Read-Unique $player '(?ms)^\tprivate void UpdateTurboModeStats\(\).*?^\t\}' 'UpdateTurboModeStats'))
foreach ($name in @('m_turboSpeedModifier', 'm_turboRollSpeedModifier', 'm_turboEnemyBulletModifier')) {
    $native.Add((Read-Unique $player ('(?m)^\tprivate StatModifier ' + $name + ';') $name))
}
$native.Add((Read-Unique $player '(?m)^\tpublic int PlayerIDX[^;]*;' 'PlayerIDX'))
$primary = Read-Unique $player '(?m)^\tpublic bool IsPrimaryPlayer => [^;\r\n]+;' 'IsPrimaryPlayer'
$native.Add(($primary -replace '=>\s*([^;]+);', '{ get { return $1; } }'))
$native.Add('} public partial class GameManager {')
$native.Add((Read-Unique $manager '(?ms)^\tpublic static bool IsTurboMode\s*\{.*?^\t\}' 'IsTurboMode'))
$native.Add('} public partial class PlayerStats {')
$native.Add((Read-Unique $stats '(?ms)^\tpublic enum StatType\s*\{.*?^\t\}' 'StatType'))
$native.Add('} public class StatModifier {')
$native.Add((Read-Unique $modifier '(?ms)^\tpublic enum ModifyMethod\s*\{.*?^\t\}' 'ModifyMethod'))
foreach ($name in @('statToBoost', 'modifyType', 'amount', 'ignoredForSaveData', 'isMeatBunBuff')) {
    $native.Add((Read-Unique $modifier ('(?m)^\tpublic [^;\r\n]*\b' + $name + ';') $name))
}
$native.Add((Read-Unique $modifier '(?ms)^\tpublic static StatModifier Create\([^)]*\).*?^\t\}' 'StatModifier.Create'))
$native.Add('} public static class TurboModeController {')
foreach ($name in @('sPlayerSpeedMultiplier', 'sPlayerRollSpeedMultiplier', 'sEnemyBulletSpeedMultiplier')) {
    $native.Add((Read-Unique $turbo ('(?m)^\tpublic static float ' + $name + '[^;]*;') $name))
}
$native.Add('}')

$productPath = Join-Path $output 'ProductMembers.cs'
$nativePath = Join-Path $output 'NativeMembers.cs'
$fixturePath = Join-Path $output 'NpcTurboRecoveryTests.cs'
$executable = Join-Path $output 'NpcTurboRecoveryTests.exe'
$scratch = @($productPath, $nativePath, $fixturePath, $executable)
$processes = [Collections.Generic.List[System.Diagnostics.Process]]::new()
$report = [ordered]@{
    status = 'NOT_RUN'
    sourceDirectory = $project
    sourceRevision = $(if ($SourceRevision) { $SourceRevision } else { 'WORKTREE' })
    decompiledRoot = $decompiled
    outputDirectory = $output
    compileExit = $null
    testExit = $null
    checks = $null
    failures = $null
    failedCases = @()
    cleanup = 'NOT_RUN'
    productMembers = $productMembers
    nativeMembers = @('PlayerController.UpdateTurboModeStats', 'PlayerController.IsPrimaryPlayer',
        'PlayerController.PlayerIDX', 'PlayerController.m_turbo*', 'GameManager.IsTurboMode',
        'StatModifier.Create/fields/ModifyMethod', 'PlayerStats.StatType', 'TurboModeController.s* defaults')
    nativeUnity = $false
    window = 'NOT_USED'
    boundaries = @(
        'Product capture, inventory codec, validation and full ApplyRecoveryInventory execute without replacement.'
        'Extracted native UpdateTurboModeStats executes; LateUpdate first-call binding is inspected, its remaining Unity frame work is excluded.'
        'IsPrimaryPlayer expression body is converted to equivalent C#5 getter syntax; PlayerIDX and all three private Turbo cache fields come from native source.'
        'Stats use a fixture base-times-product-plus-sum model of the ownerless list; Unity, timing, achievements and equipment are not executed.'
        'Equipment arrays are empty. Equipment callbacks and item codecs throw if reached; persistent modifier capture and recovery codec are real product methods.'
        'Turbo coefficients are native source defaults, not independently loaded serialized asset values.'
        'The same current fixture can select pre-fix product source with SourceRevision. Behavioral failures remain FAIL and exit 1; compilation errors are separate.'
    )
}
$failure = $null
Write-Output "NPC_TURBO_RECOVERY_OUTPUT=$output"
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
try {
    [IO.File]::WriteAllText($productPath, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($nativePath, ($native -join "`n"), [Text.UTF8Encoding]::new($false))
    Copy-Item -LiteralPath $fixture -Destination $fixturePath
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/r:System.dll', '/r:System.Core.dll', ('/out:"{0}"' -f $executable)) +
        @(@($productPath, $nativePath, $fixturePath) | ForEach-Object { '"{0}"' -f $_ })
    $compile = Start-Process -FilePath $compiler -ArgumentList $arguments -WorkingDirectory $output -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output 'compile.log') -RedirectStandardError (Join-Path $output 'compile.err.log')
    $processes.Add($compile)
    $compile.WaitForExit()
    $report.compileExit = $compile.ExitCode
    if ($compile.ExitCode -ne 0) {
        $report.status = 'COMPILE_FAILED'
        throw "Fixture compilation failed: $output/compile.log"
    }
    $test = Start-Process -FilePath $executable -WorkingDirectory $output -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput (Join-Path $output 'run.log') -RedirectStandardError (Join-Path $output 'run.err.log')
    $processes.Add($test)
    $test.WaitForExit()
    $report.testExit = $test.ExitCode
    $log = [IO.File]::ReadAllText((Join-Path $output 'run.log'))
    Write-Output $log
    $summary = [regex]::Match($log, '(?m)^NPC-TURBO-RECOVERY checks=(\d+) failures=(\d+) nativeUnity=false\r?$')
    if (-not $summary.Success) { throw 'Missing behavioral summary; see run logs.' }
    $report.checks = [int]$summary.Groups[1].Value
    $report.failures = [int]$summary.Groups[2].Value
    $report.failedCases = @($log -split '\r?\n' | Where-Object { $_ -like 'FAIL *' })
    $report.status = if ($test.ExitCode -eq 0 -and $report.failures -eq 0) { 'PASS' } else { 'FAIL' }
} catch {
    $failure = $_
    if ($report.status -eq 'NOT_RUN') { $report.status = 'ERROR' }
    $report.error = $_.Exception.Message
} finally {
    try {
        foreach ($process in $processes) {
            if (-not $process.HasExited) { throw "Owned process still active: $($process.Id)" }
        }
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($output)) -ne $tempRoot) { throw 'Cleanup outside TEMP.' }
        Assert-NoReparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Output has a live consumer.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'Scratch outside owned output.' }
            if (Test-Path -LiteralPath $path) {
                Assert-NoReparse $path
                if ((Get-Item -LiteralPath $path -Force).PSIsContainer) { throw 'Scratch is a directory.' }
                if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Scratch owner changed.' }
            }
        }
        foreach ($path in $scratch) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
        }
        $report.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch {
        $report.cleanup = 'BLOCKED'
        $report.cleanupError = $_.Exception.Message
        if ($null -eq $failure) { $failure = $_ }
    }
    $report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_TURBO_RECOVERY_RESULT=$output/result.json status=$($report.status) cleanup=$($report.cleanup)"
}
if ($null -ne $failure) { throw $failure }
if ($report.status -ne 'PASS') { exit 1 }
