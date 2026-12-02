param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [string]$SourceDirectory = '',
    [string]$NativeDirectory = '',
    [string]$OutputDirectory = '',
    [Parameter(Mandatory)][string]$ResourceJson,
    [string]$SourceRevision = '',
    [switch]$CompileOnly,
    [switch]$DropSelfIgnitionField,
    [switch]$DropTotalOnFireTime,
    [switch]$DropFireOutro,
    [switch]$IgnoreReactionRleComparison,
    [switch]$KeepOldPartPayload,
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
$resourcePath = (Resolve-Path -LiteralPath $ResourceJson).Path
$resourceSnapshot = Get-Content -LiteralPath $resourcePath -Raw | ConvertFrom-Json
if ($resourceSnapshot.schema -ne 1) { throw 'Unexpected Goop resource snapshot schema.' }
function Get-ResourceDefinition([string]$Name) {
    $definition = @($resourceSnapshot.definitions | Where-Object name -ceq $Name)
    if ($definition.Count -ne 1) { throw "Expected one resource definition: $Name" }
    return $definition[0]
}
function Get-ResourceField($Definition, [string]$Name) {
    $property = $Definition.fields.PSObject.Properties | Where-Object Name -ceq $Name
    if ($null -eq $property) { throw "Missing resource field $Name on $($Definition.name)." }
    return $property.Value
}
function Resource-BoolText($Value) {
    return ($(if ([int]$Value -eq 0) { 'false' } else { 'true' }))
}
$oilResource = Get-ResourceDefinition 'Oil Goop'
$waterResource = Get-ResourceDefinition 'Water Goop'
$resourceArguments = @(
    ([float](Get-ResourceField $oilResource 'igniteSpreadTime')).ToString([Globalization.CultureInfo]::InvariantCulture),
    ([float](Get-ResourceField $oilResource 'fadePeriod')).ToString([Globalization.CultureInfo]::InvariantCulture),
    (Resource-BoolText (Get-ResourceField $oilResource 'usesLifespan')),
    ([float](Get-ResourceField $oilResource 'lifespan')).ToString([Globalization.CultureInfo]::InvariantCulture),
    (Resource-BoolText (Get-ResourceField $oilResource 'ignitionChangesLifetime')),
    ([float](Get-ResourceField $oilResource 'ignitedLifetime')).ToString([Globalization.CultureInfo]::InvariantCulture),
    ([float](Get-ResourceField $waterResource 'freezeSpreadTime')).ToString([Globalization.CultureInfo]::InvariantCulture),
    ([float](Get-ResourceField $waterResource 'freezeLifespan')).ToString([Globalization.CultureInfo]::InvariantCulture),
    ([float](Get-ResourceField $waterResource 'fadePeriod')).ToString([Globalization.CultureInfo]::InvariantCulture),
    (Resource-BoolText (Get-ResourceField $waterResource 'usesLifespan')),
    ([float](Get-ResourceField $waterResource 'lifespan')).ToString([Globalization.CultureInfo]::InvariantCulture)
)
$run = New-OfflineFixture $OutputDirectory 'etgm-goop-electrified-'
$result = [ordered]@{
    status = 'blocked'; sourceDirectory = $sourceRoot; sourceRevision = $SourceRevision
    nativeDirectory = $nativeRoot; runs = $run.Runs; nativeUnityExecution = $false; windowUsed = $false
    resourceJson = $resourcePath
    resourceContract = [ordered]@{ observedDefinitionCount = $resourceSnapshot.definitionCount
        unresolvedScriptBindingCount = $resourceSnapshot.unresolvedScriptBindings.count
        oil = $oilResource.name; water = $waterResource.name }
    testStatus = 'NOTRUN'
    resetCooldownOnEveryWrite = [bool]$ResetCooldownOnEveryWrite
    keepCooldownOnElectricEntry = [bool]$KeepCooldownOnElectricEntry
    compileOnly = [bool]$CompileOnly
    dropSelfIgnitionField = [bool]$DropSelfIgnitionField
    dropTotalOnFireTime = [bool]$DropTotalOnFireTime
    dropFireOutro = [bool]$DropFireOutro
    ignoreReactionRleComparison = [bool]$IgnoreReactionRleComparison
    keepOldPartPayload = [bool]$KeepOldPartPayload
    boundary = 'Actual full/light capture, cell codec, baseline cell conversion/RLE and RestoreBatch execute against storage fixtures. Roslyn extracts the native LateUpdate life-positive gate, fire/frozen reaction branches, fire timer/lifespan progression, fire particle gate and consumed-outro branch; native FreezeCell/IgniteCell and the same-manager AddGoopedPosition update execute. Particle storage and random draws are deterministic fixtures. No Unity/game/Steam execution, damage, full LateUpdate, pixels, network or particle-phase acceptance.'
}
$failure = $null
try {
    foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $PSHOME $assembly)
    }
    function Read-Product([string]$File) {
        if (-not $SourceRevision) { return [IO.File]::ReadAllText((Join-Path $sourceRoot $File)) }
        return Read-ProductRevision $SourceRevision $File
    }
    function Read-ProductRevision([string]$Revision, [string]$File) {
        $lines = @(& git -C (Split-Path -Parent $sourceRoot) show "${Revision}:src/$File")
        if ($LASTEXITCODE -ne 0) { throw "Cannot read ${Revision}:src/$File" }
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
    $legacyWire = Read-ProductRevision '2b66ee87' 'EtgMultiplayerGoopWire.cs'
    $legacyBaseline = Read-ProductRevision '2b66ee87' 'EtgMultiplayerGoopBaseline.cs'
    $legacyRecordSize = [regex]::Match($legacyWire, 'CellRecordSize\s*=\s*(\d+)').Groups[1].Value
    $legacyMissingTimer = !$legacyWire.Contains('selfIgnitionTimer') -and
        !$legacyBaseline.Contains('remainingTimeTilSelfIgnition = wire.selfIgnitionTimer')
    if ($legacyRecordSize -ne '19' -or !$legacyMissingTimer) {
        throw 'Legacy goop baseline negative control no longer identifies the missing self-ignition field.'
    }
    $result.legacySchemaStaticContrast = [ordered]@{
        kind = 'STATIC_ONLY'
        baselineRevision = '2b66ee87'; oldCellRecordSize = [int]$legacyRecordSize
        oldBaselineOmitsSelfIgnitionTimer = $legacyMissingTimer
    }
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
    $adapterText = Read-Product 'EtgMultiplayerGoopNativeAdapter.cs'
    if ($DropSelfIgnitionField) {
        $mutatedAdapterText = $adapterText.Replace(
            'wire.selfIgnitionTimer = QuantizeSeconds(cell.remainingTimeTilSelfIgnition);', '')
        if ($mutatedAdapterText -ceq $adapterText) { throw 'Self-ignition projection mutation found no product writes.' }
        $adapterText = $mutatedAdapterText
    }
    if ($DropTotalOnFireTime) {
        $needle = 'wire.totalOnFireTime = cell.totalOnFireTime;'
        if ([regex]::Matches($adapterText, [regex]::Escape($needle)).Count -ne 2) {
            throw 'Expected full and light totalOnFireTime projections for the negative control.'
        }
        $adapterText = $adapterText.Replace($needle, '')
    }
    if ($DropFireOutro) {
        $needle = 'wire.hasPlayedFireOutro = cell.hasPlayedFireOutro;'
        if ([regex]::Matches($adapterText, [regex]::Escape($needle)).Count -ne 2) {
            throw 'Expected full and light fire-outro projections for the negative control.'
        }
        $adapterText = $adapterText.Replace($needle, '')
    }
    $adapter = Read-Declaration $adapterText 'EtgMultiplayerPlugin'
    $typed = $adapterText.Contains('bool goopNativeAdapterReady;')
    $storage = if ($typed) { @('goopNativeAdapterReady', 'GoopCellComparer', 'GoopNativeCollectCells') } else {
        @('GoopNativeLens', 'goopLens', 'GoopField', 'GoopMethod', 'ProbeGoopNativeAdapter')
    }
    if ($adapterText.Contains('ReadGoopAddRefreshFast')) {
        $storage += @('ReadGoopLightFast', 'BuildGoopLightFastReader',
            'GoopNativeAddRefresh', 'ReadGoopAddRefreshFast', 'BuildGoopAddRefreshReader')
    }
    $baselineText = Read-Product 'EtgMultiplayerGoopBaseline.cs'
    if ($KeepOldPartPayload) {
        $mutatedBaselineText = $baselineText.Replace(
            '40 * (1 + GoopWire.CellRecordSize)', '800')
        if ($mutatedBaselineText -ceq $baselineText) { throw 'Old payload-capacity mutation found no product constant.' }
        $baselineText = $mutatedBaselineText
    }
    if ($IgnoreReactionRleComparison) {
        $mutatedBaselineText = $baselineText.Replace(
            '&& a.totalOnFireTime == b.totalOnFireTime', '').Replace(
            '&& a.hasPlayedFireOutro == b.hasPlayedFireOutro', '')
        if ($mutatedBaselineText -ceq $baselineText) {
            throw 'Reaction RLE comparison mutation found no product comparison.'
        }
        $baselineText = $mutatedBaselineText
    }
    $baseline = Read-Declaration $baselineText 'EtgMultiplayerPlugin'
    $protocol = Read-Declaration (Read-Product 'EtgMultiplayerProtocol.cs') 'WireProtocol'
    $generated = [Text.StringBuilder]::new()
    $null = $generated.AppendLine('using System; using System.Collections.Generic; using System.Reflection; using System.Reflection.Emit; using UnityEngine;')
    $null = $generated.AppendLine('namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($name in $storage + @('GoopNativeCell', 'GoopNativeCells', 'GoopNativeTryRead', 'GoopNativeToWire',
        'GoopNativeLightCell', 'GoopNativeTryReadLight', 'GoopNativeLightToWire',
        'QuantizeSeconds', 'GoopNativeChunkKey',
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
    $null = $generated.AppendLine((Read-Members $baseline 'GoopBaselinePartPayload'))
    $null = $generated.AppendLine((Read-Members $baseline 'goopBaselinePartCellCounts'))
    $null = $generated.AppendLine((Read-Members $baseline 'EncodeCellParts'))
    $null = $generated.AppendLine((Read-Members $baseline 'SameCell'))
    $null = $generated.AppendLine('} }')
    $null = $generated.AppendLine('namespace EtgMultiplayer { public static class GoopFixtureProtocol {')
    foreach ($name in @('Revision', 'CompatibilityRevision', 'EnvelopeSize', 'DatagramBudget')) {
        $null = $generated.AppendLine((Read-Members $protocol $name))
    }
    $null = $generated.AppendLine('} }')
    $native = Read-Declaration ([IO.File]::ReadAllText((Join-Path $nativeRoot 'DeadlyDeadlyGoopManager.cs'))) 'DeadlyDeadlyGoopManager'
    $null = $generated.AppendLine('public partial class DeadlyDeadlyGoopManager {')
    foreach ($name in @('GOOP_GRID_SIZE', 'CHUNK_SIZE', 'SetDirty', 'ElectrifyCell', 'FreezeCell', 'IgniteCell')) {
        $null = $generated.AppendLine((Read-Members $native $name).Replace('private void SetDirty(', 'public void SetDirty('))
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
    $null = $generated.AppendLine('}')
    $selfIgnites = @($lateSource.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
            $_.Condition.ToString() -ceq 'goopPositionData.selfIgnites'
    })
    if ($selfIgnites.Count -ne 1) { throw 'Expected one native selfIgnites update branch.' }
    $null = $generated.AppendLine('public void TickSelfIgnition(IntVector2 goopedPosition, float elapsed) {')
    $null = $generated.AppendLine('GoopPositionData goopPositionData = m_goopedCells[goopedPosition]; float num = elapsed;')
    $null = $generated.AppendLine($selfIgnites[0].ToFullString())
    $null = $generated.AppendLine('}')

    $frozen = @($lateSource.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
            $_.Condition.ToString() -ceq 'goopPositionData.IsFrozen'
    })
    $onFire = @($lateSource.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
            $_.Condition.ToString() -ceq 'goopPositionData.IsOnFire'
    })
    $lifePositive = @($lateSource.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
            $_.Condition.ToString() -ceq 'goopPositionData.remainingLifespan > 0f'
    })
    $lifeTick = @($lateSource.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
            $_.Condition.ToString() -ceq '!goopPositionData.IsFrozen'
    })
    $fireParticleGate = @($lateSource.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
            $_.Condition.ToString().StartsWith('!(m_fireSystem != null) || !goopPositionData.IsOnFire ||')
    })
    $fireOutro = @($lateSource.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
            $_.Condition.ToString() -ceq '!goopPositionData.HasPlayedFireOutro'
    })
    if ($frozen.Count -ne 1 -or $onFire.Count -ne 1 -or $lifePositive.Count -ne 1 -or
        $lifeTick.Count -ne 1 -or $fireParticleGate.Count -ne 1 -or $fireOutro.Count -ne 1) {
        throw 'Expected the native frozen/fire, positive-lifespan and fire-outro LateUpdate branches.'
    }
    $null = $generated.AppendLine('public void TickFrozenReaction(IntVector2 goopedPosition, float elapsed) {')
    $null = $generated.AppendLine('GoopPositionData goopPositionData = m_goopedCells[goopedPosition]; float num = elapsed;')
    $null = $generated.AppendLine($frozen[0].ToFullString())
    $null = $generated.AppendLine('}')

    $null = $generated.AppendLine('public void TickFireFrame(IntVector2 goopedPosition, float elapsed) {')
    $null = $generated.AppendLine('GoopPositionData goopPositionData = m_goopedCells[goopedPosition]; float num = elapsed; bool flag = false; bool flag2 = false;')
    $null = $generated.AppendLine($lifePositive[0].ToFullString().Replace('continue;', 'return;'))
    $null = $generated.AppendLine('} }')
    $definition = Read-Declaration ([IO.File]::ReadAllText((Join-Path $nativeRoot 'GoopDefinition.cs'))) 'GoopDefinition'
    $null = $generated.AppendLine('public sealed partial class GoopDefinition {')
    $null = $generated.AppendLine((Read-Members $definition 'GetLifespan'))
    $null = $generated.AppendLine('}')
    if ($typed) {
        $comparer = [IO.File]::ReadAllText((Join-Path $nativeRoot 'IntVector2EqualityComparer.cs'))
        $null = $generated.AppendLine((Read-Declaration $comparer 'IntVector2EqualityComparer').ToFullString())
    }
    $slice = Join-Path $run.Scratch 'GoopElectrifiedRestoreProduct.cs'
    $wire = Join-Path $run.Scratch 'GoopWire.cs'
    [IO.File]::WriteAllText($slice, $generated.ToString())
    [IO.File]::WriteAllText($wire, (Read-Product 'EtgMultiplayerGoopWire.cs'))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $framework = Split-Path -Parent $compiler
    $exe = Join-Path $run.Scratch 'GoopElectrifiedRestoreTests.exe'
    $options = @()
    if ($typed) { $options += '-define:GOOP_TYPED_NATIVE' }
    $compile = Invoke-OfflineFixtureProcess $run $compiler (@('-nologo', '-noconfig', '-utf8output', '-codepage:65001',
        '-langversion:5', '-target:exe', ('-out:' + $exe), ('-r:' + (Join-Path $framework 'System.dll')),
        ('-r:' + (Join-Path $framework 'System.Core.dll')), $slice, $wire,
        (Join-Path $PSScriptRoot 'GoopElectrifiedRestoreTests.cs')) + $options) 'compile'
    if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'Goop electrified restore fixture compilation failed.' }
    if ($CompileOnly) {
        $result.status = 'compiled-not-run'
    } else {
        $result.status = 'failed'
        $test = Invoke-OfflineFixtureProcess $run $exe $resourceArguments 'test'
        Write-Output $test.Text
        if ($test.Text -match 'GOOP_ELECTRIFIED_RESTORE checks=(\d+) failures=(\d+)') {
            $result.checks = [int]$Matches[1]
            $result.failures = [int]$Matches[2]
        }
        $result.testStatus = if ($test.ExitCode -eq 0) { 'passed' } else { 'failed' }
        if ($test.ExitCode -ne 0 -or $test.Text -notmatch 'GOOP_ELECTRIFIED_RESTORE checks=\d+ failures=0') {
            throw 'Goop electrified restore regression failed.'
        }
        $result.status = 'passed'
    }
} catch {
    $failure = $_
    $result.error = $_.Exception.Message
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'passed' }
    catch { $result.cleanup = 'blocked'; $result.cleanupReason = $_.Exception.Message; if ($null -eq $failure) { $failure = $_ } }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
}
if ($null -ne $failure) { Write-Error $failure; exit 1 }
