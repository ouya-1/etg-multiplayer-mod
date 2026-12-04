#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src')
)
$ErrorActionPreference = 'Stop'
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory)) { throw 'OUTPUT_MUST_BE_ABSOLUTE' }
$run = [IO.Path]::GetFullPath($OutputDirectory)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
if (-not $run.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'OUTPUT_MUST_BE_TEMP' }
if (Test-Path -LiteralPath $run) { throw 'OUTPUT_NOT_FRESH' }
if (-not [IO.Path]::IsPathFullyQualified($SourceDirectory)) { throw 'SOURCE_MUST_BE_ABSOLUTE' }
$source = [IO.Path]::GetFullPath($SourceDirectory)
$null = New-Item -ItemType Directory -Path $run
$status = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerEnemyStatus.cs'))
$form = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerEnemyForm.cs'))
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using System.Reflection; using EtgMultiplayer; public partial class EtgMultiplayerPlugin {')
$pieces.Add([regex]::Match($status, '(?m)^        private float enemyStatusErrorLogAt;').Value)
foreach ($name in 'EnemyStatusSendLimit', 'enemyStatusPacketScratch', 'enemyStatusRecordScratch', 'localPredictedFlashAt') {
    $pieces.Add([regex]::Match($status, '(?m)^        private (?:static )?readonly [^;\r\n]+\b' + $name + ' = [^;]+;').Value)
}
foreach ($spec in @(
    @{ Body=$status; Methods=@('TickEnemyStatus', 'SendEnemyStatusPacket', 'ResetEnemyStatusState', 'ValidEnemyStatusPacket') +
        @(if ($status.Contains('ValidEnemyStatusPacketSlice(')) { 'ValidEnemyStatusPacketSlice' }) },
    @{ Body=$form; Methods=@('FieldOf', 'ReadEnemyForm', 'ResolveEnemyForm', 'ReadDisplacerVisual', 'FindBehavior', 'Scan', 'ScanGroup', 'IntOf', 'BoolOf',
        'go_IsGone', 'go_Collides', 'TickEnemyForm', 'FlushEnemyForm',
        'HandleEnemyForm', 'ApplyEnemyForm', 'ApplyDisplacerVisual', 'ClearEnemyForm') }
)) {
    foreach ($name in $spec.Methods) {
        $matches = [regex]::Matches($spec.Body, '(?ms)^        private [^\r\n]*\b' + $name + '(?:<[^>]+>)?\([^)]*\)[^\r\n]*\r?\n        \{.*?^        \}')
        $expected = if ($name -eq 'ScanGroup') { 2 } else { 1 }
        if ($matches.Count -ne $expected) { throw "METHOD_EXTRACTION_MISMATCH: $name" }
        foreach ($match in $matches) { $pieces.Add($match.Value) }
    }
}
foreach ($name in @('EnemyStatusSample', 'PendingEnemyStatus')) {
    $matches = [regex]::Matches($status, '(?ms)^        private sealed class ' + $name + '\b.*?^        \}')
    if ($matches.Count -ne 1) { throw "CLASS_EXTRACTION_MISMATCH: $name" }
    $pieces.Add($matches[0].Value)
}
foreach ($spec in @(
    @{ Body=$status; Names=@('MsgEnemyStatus', 'EnemyStatusRecordSize', 'EnemyStatusSendInterval', 'EnemyStatusFastInterval') },
    @{ Body=$form; Names=@('EnemyFormSendInterval', 'EnemyFormMaxRecords', 'DisplacerBeastGuid',
        'DisplacerFadeProperty', 'DisplacerOutlineKeyword') }
)) {
    foreach ($name in $spec.Names) {
        $matches = [regex]::Matches($spec.Body, '(?m)^        private const [^\r\n]*\b' + $name + ' = [^;]+;')
        if ($matches.Count -ne 1) { throw "CONSTANT_EXTRACTION_MISMATCH: $name" }
        $pieces.Add($matches[0].Value)
    }
}
# Refresh constants are absent in the accepted before source; this is not a compilation failure.
foreach ($spec in @(
    @{ Body=$status; Name='EnemyStatusRefreshInterval' },
    @{ Body=$form; Name='EnemyFormRefreshInterval' }
)) {
    $matches = [regex]::Matches($spec.Body, '(?m)^        private const [^\r\n]*\b' + $spec.Name + ' = [^;]+;')
    if ($matches.Count -gt 1) { throw "CONSTANT_EXTRACTION_MISMATCH: $($spec.Name)" }
    if ($matches.Count -eq 1) { $pieces.Add($matches[0].Value) }
}
foreach ($name in @('BloodbulonState', 'BloodbulonTransitioning', 'TBulonState', 'ShelletonState',
    'GripMasterIsEnemy', 'TransformStateField', 'KeybulletState', 'WizardSpinState', 'WizardSpinCharmed')) {
    $matches = [regex]::Matches($form, '(?m)^        private static readonly FieldInfo ' + $name + ' = [^;]+;')
    if ($matches.Count -ne 1) { throw "FIELD_EXTRACTION_MISMATCH: $name" }
    $pieces.Add($matches[0].Value)
}
$pieces.Add('private static bool AcceptsStatusShape(byte[] data) { return ValidEnemyStatusPacket(data); }')
$pieces.Add('}')
$protocol = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerProtocol.cs'))
$constants = @()
foreach ($name in @('EnvelopeSize', 'DatagramBudget', 'MaxInnerPayload', 'Magic')) {
    $matches = [regex]::Matches($protocol, '(?m)^        public const \w+ ' + $name + ' = [^;]+;')
    if ($matches.Count -ne 1) { throw "PROTOCOL_CONSTANT_NOT_UNIQUE: $name" }
    $constants += $matches[0].Value
}
$pieces.Add('namespace EtgMultiplayer { public static class WireProtocol {' + ($constants -join "`n") + '} }')
$baseline = $pieces -join "`r`n"
$extracted = Join-Path $run 'EnemySnapshotMethods.cs'
[IO.File]::WriteAllText($extracted, $baseline)
$fixture = Join-Path $PSScriptRoot 'EnemySnapshotRefreshTests.cs'
$formWire = @((Join-Path $source 'EtgMultiplayerEnemyFormWire.cs'), (Join-Path $source 'EtgMultiplayerProjectileWire.cs'))
if ($status.Contains('ValidEnemyStatusPacketSlice(')) { $formWire += Join-Path $source 'EtgMultiplayerPacketSlice.cs' }
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe = Join-Path $run 'EnemySnapshotRefreshTests.exe'
Write-Output 'BOUNDARY: Wolf debuffVfx remains null; no Wolf sampling, resource, effect or icon coverage.'
& $csc -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture $formWire *> (Join-Path $run 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "Snapshot compilation failed: $run" }
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Snapshot refresh regression failed: $run" }
$mutations = @(
    @{ Name='status-refresh-disabled'; Old='if (!changed && !refresh) continue;'; New='if (!changed) continue;'; Failure='lost poison clear converges from the next full status refresh' },
    @{ Name='status-every-sample'; Old='if (!changed && !refresh) continue;'; New='if (false) continue;'; Failure='stable status is quiet before the one-second deadline' },
    @{ Name='status-heartbeat-counted'; Old='if (changed) enemyStatusChanges++;'; New='enemyStatusChanges++;'; Failure='status heartbeat is not counted as a new change' },
    @{ Name='status-clock-not-reset'; Old='enemyStatusRefreshTimer = 0f;'; New='enemyStatusRefreshTimer += 0f;'; Failure='status refresh clock restarts after the deadline' },
    @{ Name='form-refresh-disabled'; Old='if (!changed && !refresh) continue;'; New='if (!changed) continue;'; Failure='form before entity recovers from the subsequent full refresh'; Method='TickEnemyForm' },
    @{ Name='form-every-sample'; Old='if (!changed && !refresh) continue;'; New='if (false) continue;'; Failure='stable form is quiet before the one-second deadline'; Method='TickEnemyForm' },
    @{ Name='form-change-sequence'; Old='if (changed) seq ='; New='if (false) seq ='; Failure='form state change advances its entity sequence'; Method='TickEnemyForm' },
    @{ Name='form-clear-clock-not-reset'; Old='enemyFormRefreshAt = 0f;'; New=''; Failure='form clear discards the previous refresh deadline'; Method='ClearEnemyForm' }
)
foreach ($mutation in $mutations) {
    # Each mutation targets the named production method, never a fixture implementation.
    $method = if ($mutation.Method) { $mutation.Method } else { 'TickEnemyStatus' }
    $matches = [regex]::Matches($baseline, '(?ms)^        private [^\r\n]*\b' + $method + '\([^)]*\).*?^        \}')
    if ($matches.Count -ne 1) { throw "MUTATION_METHOD_NOT_UNIQUE: $method" }
    $original = $matches[0].Value
    if ([regex]::Matches($original, [regex]::Escape($mutation.Old)).Count -ne 1) { throw "MUTATION_NOT_UNIQUE: $($mutation.Name)" }
    $mutated = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($mutated, $baseline.Replace($original, $original.Replace($mutation.Old, $mutation.New)))
    $mutantExe = Join-Path $run ($mutation.Name + '.exe')
    & $csc -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutated $fixture $formWire *> (Join-Path $run ($mutation.Name + '-compile.log'))
    if ($LASTEXITCODE -ne 0) { throw "Mutation must compile: $($mutation.Name)" }
    $output = & $mutantExe
    $code = $LASTEXITCODE
    $output | Set-Content (Join-Path $run ($mutation.Name + '-result.log')) -Encoding utf8
    if ($code -eq 0 -or ($output -join "`n") -notmatch [regex]::Escape('FAIL ' + $mutation.Failure)) {
        throw "EXPECTED_MUTATION_NOT_DETECTED: $($mutation.Name)"
    }
    Write-Output "MUTATION-CAUGHT $($mutation.Name)"
}
Write-Output "ENEMY-SNAPSHOT-REFRESH-EVIDENCE $run"
exit 0
