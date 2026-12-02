param(
    [string]$SourceDirectory = '',
    [Parameter(Mandatory)][string]$NativeDirectory,
    [string]$OutputDirectory = '',
    [string]$SourceRevision = ''
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$nativeRoot = (Resolve-Path -LiteralPath $NativeDirectory).Path
$run = New-OfflineFixture $OutputDirectory 'etgm-goop-native-dirty-'
$result = [ordered]@{
    status = 'blocked'; sourceDirectory = $sourceRoot; sourceRevision = $SourceRevision
    nativeDirectory = $nativeRoot; runs = $run.Runs; nativeUnityExecution = $false; windowUsed = $false
    boundary = 'Actual adapter restore/write and replay aging execute against native storage endpoints. Shipping SetDirty body, CHUNK_SIZE and GOOP_GRID_SIZE are extracted from the supplied decompiled tree. AddGoopedPosition models only existing/new occupancy and the native fade dirty condition; no Unity mesh, physical damage, Steam, baseline transport or issue860 interleaving acceptance.'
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
    function Read-Member($Declaration, [string]$Name) {
        $members = @($Declaration.Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $Name }).Count -gt 0
            } else { $_.Identifier.ValueText -ceq $Name }
        })
        if ($Name -ceq 'GoopNativeRestoreBatch') {
            $members = @($members | Where-Object { $_.ParameterList.Parameters.Count -eq 8 })
        }
        if ($members.Count -ne 1) { throw "Expected one member: $Name" }
        return $members[0].ToFullString()
    }
    $adapter = Read-Declaration (Read-Product 'EtgMultiplayerGoopNativeAdapter.cs') 'EtgMultiplayerPlugin'
    $typed = $adapter.ToString().Contains('bool goopNativeAdapterReady;')
    $storage = if ($typed) { @('goopNativeAdapterReady', 'GoopCellComparer') } else {
        @('GoopNativeLens', 'goopLens', 'GoopField', 'GoopMethod', 'ProbeGoopNativeAdapter')
    }
    if ($adapter.ToString().Contains('ReadGoopAddRefreshFast')) {
        $storage += @('GoopNativeLightCell', 'ReadGoopLightFast', 'BuildGoopLightFastReader',
            'GoopNativeAddRefresh', 'ReadGoopAddRefreshFast', 'BuildGoopAddRefreshReader')
    }
    $generated = [Text.StringBuilder]::new()
    $null = $generated.AppendLine('using System; using System.Collections.Generic; using System.Reflection; using System.Reflection.Emit; using UnityEngine;')
    $null = $generated.AppendLine('namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($name in $storage + @('GoopNativeCell', 'GoopNativeCells', 'GoopNativeWrite', 'GoopNativeChunkKey',
        'GoopNativeRestoreBatch', 'MarkGoopCellDirty', 'GoopOpBox',
        'GoopOpCoversCell', 'GoopNativeAgeBoxCap')) {
        $null = $generated.AppendLine((Read-Member $adapter $name))
    }
    $ageCells = Read-Member $adapter 'GoopNativeAgeCells'
    $null = $generated.AppendLine($ageCells)
    if ($ageCells -match '\bGoopHasNewerCellCreation\s*\(') {
        $causality = Read-Declaration (Read-Product 'EtgMultiplayerGoopCausality.cs') 'EtgMultiplayerPlugin'
        foreach ($name in @('GoopCellCreation', 'goopCellCreations', 'GoopHasNewerCellCreation')) {
            $null = $generated.AppendLine((Read-Member $causality $name))
        }
    }
    $wireText = Read-Product 'EtgMultiplayerGoopWire.cs'
    $null = $generated.AppendLine('} ')
    $null = $generated.AppendLine((Read-Declaration $wireText 'GoopOpWire').ToFullString())
    $null = $generated.AppendLine('public static class GoopWire {')
    $wire = Read-Declaration $wireText 'GoopWire'
    foreach ($name in @('OpCircle', 'OpRing', 'OpLine', 'OpRect', 'OpAddCell', 'EternalRemainingTicks')) {
        $null = $generated.AppendLine((Read-Member $wire $name))
    }
    $null = $generated.AppendLine('} }')
    $native = Read-Declaration ([IO.File]::ReadAllText((Join-Path $nativeRoot 'DeadlyDeadlyGoopManager.cs'))) 'DeadlyDeadlyGoopManager'
    $null = $generated.AppendLine('public partial class DeadlyDeadlyGoopManager {')
    foreach ($name in @('GOOP_GRID_SIZE', 'CHUNK_SIZE', 'SetDirty')) {
        $null = $generated.AppendLine((Read-Member $native $name).Replace('private void SetDirty(', 'public void SetDirty('))
    }
    $null = $generated.AppendLine('}')
    if ($typed) {
        $comparer = [IO.File]::ReadAllText((Join-Path $nativeRoot 'IntVector2EqualityComparer.cs'))
        $null = $generated.AppendLine((Read-Declaration $comparer 'IntVector2EqualityComparer').ToFullString())
    }
    $slice = Join-Path $run.Scratch 'GoopNativeDirtyProduct.cs'
    [IO.File]::WriteAllText($slice, $generated.ToString())
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $framework = Split-Path -Parent $compiler
    $exe = Join-Path $run.Scratch 'GoopNativeDirtyTests.exe'
    $options = @()
    if ($typed) { $options += '-define:GOOP_TYPED_NATIVE' }
    $compile = Invoke-OfflineFixtureProcess $run $compiler (@('-nologo', '-noconfig', '-utf8output', '-codepage:65001',
        '-langversion:5', '-target:exe', ('-out:' + $exe), ('-r:' + (Join-Path $framework 'System.dll')),
        ('-r:' + (Join-Path $framework 'System.Core.dll')), $slice,
        (Join-Path $PSScriptRoot 'GoopNativeDirtyTests.cs')) + $options) 'compile'
    if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'Goop native dirty fixture compilation failed.' }
    $result.status = 'failed'
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    Write-Output $test.Text
    if ($test.Text -match 'GOOP_NATIVE_DIRTY checks=(\d+) failures=(\d+)') {
        $result.checks = [int]$Matches[1]
        $result.failures = [int]$Matches[2]
    }
    if ($test.ExitCode -ne 0 -or $test.Text -notmatch 'GOOP_NATIVE_DIRTY checks=\d+ failures=0') {
        throw 'Goop native dirty regression failed.'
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
