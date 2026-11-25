param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [string]$SourceDirectory = '',
    [string]$NativeDirectory = '',
    [string]$OutputDirectory = '',
    [string]$SourceRevision = '',
    [switch]$ResetCooldownOnEveryWrite,
    [switch]$KeepCooldownOnElectricEntry
)
$ErrorActionPreference = 'Stop'
if ($ResetCooldownOnEveryWrite -and $KeepCooldownOnElectricEntry) { throw 'Choose one negative control.' }
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
if (-not $NativeDirectory) { $NativeDirectory = Join-Path $GameDirectory 'multiplayer_mod/decompiled' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$nativeRoot = (Resolve-Path -LiteralPath $NativeDirectory).Path
$gameRoot = (Resolve-Path -LiteralPath $GameDirectory).Path
$run = New-OfflineFixture $OutputDirectory 'etgm-goop-electrified-'
$result = [ordered]@{
    status = 'blocked'; sourceDirectory = $sourceRoot; sourceRevision = $SourceRevision
    nativeDirectory = $nativeRoot; runs = $run.Runs; nativeUnityExecution = $false; windowUsed = $false
    resetCooldownOnEveryWrite = [bool]$ResetCooldownOnEveryWrite
    keepCooldownOnElectricEntry = [bool]$KeepCooldownOnElectricEntry
    boundary = 'Actual light capture, wire codec, baseline cell conversion and RestoreBatch execute against storage fixtures. Native same-manager AddGoopedPosition update is extracted without its suppressed splash branch; SetDirty, GetLifespan, ElectrifyCell, FreezeCell, IgniteCell and the electric branch of LateUpdate are extracted. New-cell creation and particle storage use fixtures with deterministic random draws. No Unity, damage execution, full LateUpdate, pixel, network or equal particle phase acceptance.'
}
$failure = $null
try {
    foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $PSHOME $assembly)
    }
    function Read-Product([string]$File) {
        if (-not $SourceRevision) { return [IO.File]::ReadAllText((Join-Path $sourceRoot $File)) }
        $lines = @(& git -C (Split-Path -Parent $sourceRoot) show "${SourceRevision}:src/$File")
        if ($LASTEXITCODE -ne 0) { throw "Cannot read ${SourceRevision}:src/$File" }
        return $lines -join [Environment]::NewLine
    }
    function Read-Declaration([string]$Text, [string]$Name) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
        $errors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -ceq 'Error' })
        if ($errors.Count) { throw "Source syntax error: $Name" }
        $types = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
        })
        if ($types.Count -ne 1) { throw "Expected one type: $Name" }
        return $types[0]
    }
    function Read-Members($Declaration, [string]$Name) {
        $members = @($Declaration.Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $Name }).Count -gt 0
            } else { $_.Identifier.ValueText -ceq $Name }
        })
        if (-not $members.Count) { throw "Missing member: $Name" }
        return ($members | ForEach-Object ToFullString) -join [Environment]::NewLine
    }
    Add-Type -Path (Join-Path $gameRoot 'BepInEx/core/Mono.Cecil.dll')
    $module = [Mono.Cecil.ModuleDefinition]::ReadModule((Join-Path $gameRoot 'EtG_Data/Managed/Assembly-CSharp.dll'))
    try {
        $manager = $module.GetType('DeadlyDeadlyGoopManager')
        $electrify = $manager.Methods | Where-Object Name -eq 'ElectrifyCell'
        $reset = @($electrify.Body.Instructions | Where-Object {
            $_.OpCode.Name -eq 'stfld' -and $_.Operand.Name -eq 'remainingElecTimer'
        })
        if ($reset.Count -ne 1 -or $reset[0].Previous.OpCode.Name -ne 'ldc.r4' -or
            $reset[0].Previous.Operand -ne 0) { throw 'Native electrification does not reset particle delay to zero.' }
        $late = $manager.Methods | Where-Object Name -eq 'LateUpdate'
        $decrement = @($late.Body.Instructions | Where-Object {
            $_.OpCode.Name -eq 'stfld' -and $_.Operand.Name -eq 'remainingElecTimer' -and
                $_.Previous.OpCode.Name -eq 'sub'
        })
        if (-not $decrement.Count) { throw 'Native electric particle delay decrement missing.' }
        $expiry = @($late.Body.Instructions | Where-Object {
            $_.Offset -gt $decrement[0].Offset -and $_.OpCode.Name -eq 'stfld' -and
                $_.Operand.Name -eq 'IsElectrified' -and $_.Previous.OpCode.Name -eq 'ldc.i4.0'
        })
        $gate = @($late.Body.Instructions | Where-Object {
            $_.Offset -gt $decrement[0].Offset -and $_.OpCode.Name -eq 'ldfld' -and
                $_.Operand.Name -eq 'remainingElecTimer'
        })
        if (-not $expiry.Count -or -not $gate.Count -or $expiry[0].Offset -ge $gate[0].Offset) {
            throw 'Native electric expiry/emission ordering differs.'
        }
        $add = $manager.Methods | Where-Object Name -eq 'AddGoopedPosition'
        $unexpectedElectricWrites = @($add.Body.Instructions | Where-Object {
            $_.OpCode.Name -eq 'stfld' -and $_.Operand.Name -in @('IsElectrified', 'remainingElecTimer')
        })
        if ($unexpectedElectricWrites.Count) { throw 'Native terrain refresh writes electric status/cooldown directly.' }
        $result.nativeIl = [ordered]@{ particleDelayReset = $reset[0].Offset;
            particleDelayDecrement = $decrement[0].Offset; electricExpiry = $expiry[0].Offset;
            particleDelayGate = $gate[0].Offset; addGoopedPositionElectricWrites = 0 }
    } finally { $module.Dispose() }
    $adapter = Read-Declaration (Read-Product 'EtgMultiplayerGoopNativeAdapter.cs') 'EtgMultiplayerPlugin'
    $baseline = Read-Declaration (Read-Product 'EtgMultiplayerGoopBaseline.cs') 'EtgMultiplayerPlugin'
    $generated = [Text.StringBuilder]::new()
    $null = $generated.AppendLine('using System; using System.Collections.Generic; using System.Reflection; using UnityEngine;')
    $null = $generated.AppendLine('namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($name in @('GoopNativeCell', 'GoopNativeLens', 'goopLens', 'GoopField', 'GoopMethod',
        'ProbeGoopNativeAdapter', 'GoopNativeCells', 'GoopNativeLightCell', 'GoopNativeTryReadLight',
        'GoopNativeLightToWire', 'QuantizeSeconds', 'GoopNativeChunkKey',
        'MarkGoopCellDirty')) {
        $null = $generated.AppendLine((Read-Members $adapter $name))
    }
    $nativeWrite = Read-Members $adapter 'GoopNativeWrite'
    if ($ResetCooldownOnEveryWrite -or $KeepCooldownOnElectricEntry) {
        $condition = 'if (!record.isElectrified || !wasElectrified)'
        if (!$nativeWrite.Contains($condition)) { throw 'Cannot construct the electric cooldown negative control.' }
        $replacement = if ($KeepCooldownOnElectricEntry) { 'if (!record.isElectrified)' } else { '' }
        $nativeWrite = $nativeWrite.Replace($condition, $replacement)
    }
    $null = $generated.AppendLine($nativeWrite)
    $restoreBatch = $adapter.Members | Where-Object { $_.Identifier.ValueText -ceq 'GoopNativeRestoreBatch' -and
        $_.ParameterList.Parameters.Count -eq 8 }
    if (@($restoreBatch).Count -ne 1) { throw 'Expected one eight-parameter native restore batch.' }
    $null = $generated.AppendLine($restoreBatch.ToFullString())
    $null = $generated.AppendLine((Read-Members $baseline 'GoopWireCellToNative'))
    $null = $generated.AppendLine('} }')
    $native = Read-Declaration ([IO.File]::ReadAllText((Join-Path $nativeRoot 'DeadlyDeadlyGoopManager.cs'))) 'DeadlyDeadlyGoopManager'
    $null = $generated.AppendLine('public partial class DeadlyDeadlyGoopManager {')
    foreach ($name in @('GOOP_GRID_SIZE', 'CHUNK_SIZE', 'SetDirty', 'ElectrifyCell', 'FreezeCell', 'IgniteCell')) {
        $null = $generated.AppendLine((Read-Members $native $name))
    }
    $addSource = $native.Members | Where-Object { $_.Identifier.ValueText -ceq 'AddGoopedPosition' }
    $addStatements = @($addSource.Body.Statements)
    $create = @($addStatements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
            $_.Condition.ToString() -ceq '!m_goopedCells.ContainsKey(pos)'
    })
    if ($create.Count -ne 1) { throw 'Expected one native new-cell branch.' }
    $firstUpdate = [array]::IndexOf($addStatements, $create[0]) + 1
    $update = $addStatements[$firstUpdate..($addStatements.Count - 1)]
    $splash = @($update | Where-Object { $_.Else } | ForEach-Object { $_.Else.Statement.Statements[0] })
    if ($splash.Count -ne 1 -or !$splash[0].Condition.ToString().StartsWith('!suppressSplashes && ')) {
        throw 'Expected one suppressed splash branch in native same-manager update.'
    }
    $updateSource = ($update | ForEach-Object ToFullString) -join [Environment]::NewLine
    $null = $generated.AppendLine('private void RefreshExistingCell(IntVector2 pos, float radiusFraction, int sourceId) {')
    $null = $generated.AppendLine($updateSource.Replace($splash[0].ToFullString(), ''))
    $null = $generated.AppendLine('}')
    $lateSource = $native.Members | Where-Object { $_.Identifier.ValueText -ceq 'LateUpdate' }
    $electric = @($lateSource.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
            $_.Condition.ToString() -ceq 'goopPositionData.IsElectrified'
    })
    if ($electric.Count -ne 1) { throw 'Expected one native electric update branch.' }
    $null = $generated.AppendLine('public void TickElectric(IntVector2 goopedPosition, float elapsed) {')
    $null = $generated.AppendLine('GoopPositionData goopPositionData = m_goopedCells[goopedPosition]; float num = elapsed;')
    $null = $generated.AppendLine($electric[0].ToFullString())
    $null = $generated.AppendLine('} }')
    $definition = Read-Declaration ([IO.File]::ReadAllText((Join-Path $nativeRoot 'GoopDefinition.cs'))) 'GoopDefinition'
    $null = $generated.AppendLine('public sealed partial class GoopDefinition {')
    $null = $generated.AppendLine((Read-Members $definition 'GetLifespan'))
    $null = $generated.AppendLine('}')
    $slice = Join-Path $run.Scratch 'GoopElectrifiedRestoreProduct.cs'
    $wire = Join-Path $run.Scratch 'GoopWire.cs'
    [IO.File]::WriteAllText($slice, $generated.ToString())
    [IO.File]::WriteAllText($wire, (Read-Product 'EtgMultiplayerGoopWire.cs'))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $framework = Split-Path -Parent $compiler
    $exe = Join-Path $run.Scratch 'GoopElectrifiedRestoreTests.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler @('-nologo', '-noconfig', '-utf8output', '-codepage:65001',
        '-langversion:5', '-target:exe', ('-out:' + $exe), ('-r:' + (Join-Path $framework 'System.dll')),
        ('-r:' + (Join-Path $framework 'System.Core.dll')), $slice, $wire,
        (Join-Path $PSScriptRoot 'GoopElectrifiedRestoreTests.cs')) 'compile'
    if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'Goop electrified restore fixture compilation failed.' }
    $result.status = 'failed'
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    Write-Output $test.Text
    if ($test.Text -match 'GOOP_ELECTRIFIED_RESTORE checks=(\d+) failures=(\d+)') {
        $result.checks = [int]$Matches[1]
        $result.failures = [int]$Matches[2]
    }
    if ($test.ExitCode -ne 0 -or $test.Text -notmatch 'GOOP_ELECTRIFIED_RESTORE checks=\d+ failures=0') {
        throw 'Goop electrified restore regression failed.'
    }
    $result.status = 'passed'
} catch {
    $failure = $_
    $result.error = $_.Exception.Message
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'passed' }
    catch { $result.cleanup = 'blocked'; $result.cleanupReason = $_.Exception.Message; if ($null -eq $failure) { $failure = $_ } }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
}
if ($null -ne $failure) { Write-Error $failure; exit 1 }
