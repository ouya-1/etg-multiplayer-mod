#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory, [string]$BaselineRevision = '', [switch]$AllocationChecks)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$run = [IO.Path]::GetFullPath($OutputDirectory)
$temporaryRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or -not $run.StartsWith($temporaryRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'OUTPUT_MUST_BE_TEMP' }
if (Test-Path -LiteralPath $run) { throw 'OUTPUT_NOT_FRESH' }
$null = New-Item -ItemType Directory -Path $run
function Read-Product([string]$name) {
    if ($BaselineRevision) {
        $content = @(& git -C $project show ($BaselineRevision + ':src/' + $name))
        if ($LASTEXITCODE -ne 0) { throw "BASELINE_READ_FAILED: $name" }
        return $content -join "`n"
    }
    [IO.File]::ReadAllText((Join-Path $project ('src/' + $name)))
}
$status = Read-Product 'EtgMultiplayerEnemyStatus.cs'
$visual = Read-Product 'EtgMultiplayerEnemyVisuals.cs'
if (!$BaselineRevision -and $status.Contains('private void DropEnemyFlash(')) {
    $mod = Read-Product 'EtgMultiplayerMod.cs'
    $removal = [regex]::Match($mod, '(?ms)^        private void HandleEnemyRemove\([^)]*\).*?^        \}').Value
    $restoreAt = $removal.IndexOf('DropEnemyFlash(id, hadState ? st.actor : null);')
    $replayAt = $removal.IndexOf('ReplayEnemyDeathVisuals(')
    $removeAt = $removal.IndexOf('enemyStates.Remove(id);')
    if ($restoreAt -lt 0 -or $replayAt -le $restoreAt -or $removeAt -le $restoreAt) { throw 'FLASH_HANDOFF_WIRING_MISSING' }
    Write-Output 'FLASH_HANDOFF actual removal restores before death replay and entity removal; static wiring verified'
}
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using System.Reflection; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($match in [regex]::Matches($status, '(?ms)^        private (?:static readonly|readonly|const) [^;]+;|^        private (?:float|bool|long|int|uint) [^;\r\n(]+;|^        private sealed class \w+\s*\{.*?^        \}')) { $pieces.Add($match.Value) }
foreach ($name in @('ReadEnemyStatus', 'TickEnemyStatus', 'SendEnemyStatusPacket', 'HandleEnemyStatus', 'ReceiveEnemyFlashSequence', 'FlashSeqOf', 'TickEnemyFlash', 'ApplyEnemyStatusToActor', 'SyncMirrorOverrideMaterial', 'StatusEffectFor', 'SyncEnemyStatusVfx', 'TickBurningSparks', 'DropEnemyStatusVfx', 'DeferEnemyStatus', 'ApplyPendingEnemyStatus', 'TickPendingEnemyStatus', 'ResetEnemyStatusState', 'RestoreEnemyFlash', 'ValidEnemyStatusPacket', 'DropEnemyFlash', 'AddEnemyFlashSprite', 'SyncRegisteredEnemyStatusBodies')) {
    $found = [regex]::Matches($status, '(?ms)^        private [^\r\n]*\b' + $name + '\([^)]*\)[^\r\n]*\r?\n        \{.*?^        \}')
    if ($found.Count -eq 0 -and $name -in @('RestoreEnemyFlash', 'ValidEnemyStatusPacket', 'DropEnemyFlash', 'AddEnemyFlashSprite', 'SyncRegisteredEnemyStatusBodies')) { continue }
    if ($found.Count -ne 1) { throw "METHOD_NOT_UNIQUE: $name" }
    $pieces.Add($found[0].Value)
}
foreach ($name in @('ReplicaGunHandStack', 'BuildReplicaGunHandStack')) {
    $found = [regex]::Matches($visual, '(?ms)^        private [^\r\n]*\b' + $name + '(?:\([^)]*\))?\s*\{.*?^        \}')
    if ($found.Count -ne 1) { throw "VISUAL_MEMBER_NOT_UNIQUE: $name" }
    $pieces.Add($found[0].Value)
}
$registration = [regex]::Matches($visual, '(?ms)^                if \(actor.healthHaver != null\)\s*\{.*?Sync(?:MirrorOverrideMaterial|RegisteredEnemyStatusBodies)\(actor\);\s*\}')
if ($registration.Count -gt 1) { throw 'BODY_REGISTRATION_NOT_UNIQUE' }
$pieces.Add('private void RegisterStatusBodiesForTest(AIActor actor) {' + $(if ($registration.Count) { $registration[0].Value } else { '' }) + '}')
$pieces.Add('} ')
foreach ($spec in @(
    @{ File='EtgMultiplayerProtocol.cs'; Class='WireProtocol'; Names=@('Revision','Magic','EnvelopeSize','DatagramBudget','MaxInnerPayload') },
    @{ File='EtgMultiplayerEnemyDeathProfiles.cs'; Class='EnemyDeathProfiles'; Names=@('StatusFrozen','StatusBurning','StatusPoisoned') }
)) {
    $body = Read-Product $spec.File
    $pieces.Add('internal static class ' + $spec.Class + ' {')
    foreach ($name in $spec.Names) {
        $found = [regex]::Matches($body, '(?m)^        public const \w+ ' + $name + ' = [^;]+;')
        if ($found.Count -ne 1) { throw "CONSTANT_NOT_UNIQUE: $name" }
        $pieces.Add($found[0].Value)
    }
    $pieces.Add('}')
}
$pieces.Add('}')
$slice = Join-Path $run 'Status1288Product.cs'
[IO.File]::WriteAllText($slice, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$executable = Join-Path $run 'Status1288.exe'
$entry = if ($AllocationChecks) { 'EtgMultiplayer.EnemyStatusAllocationEntry' } else { 'EtgMultiplayer.EnemyStatusRegressionEntry' }
[string[]]$extraSources = if ($AllocationChecks) { @(Join-Path $PSScriptRoot 'EnemyStatusAllocationTests.cs') } else { @() }
& $compiler -nologo -noconfig -r:System.Core.dll -utf8output -codepage:65001 -langversion:5 "-main:$entry" "-out:$executable" $slice (Join-Path $PSScriptRoot 'EnemyStatusVfxPairingTests.cs') (Join-Path $PSScriptRoot 'EnemyStatusRegressions.cs') (Join-Path $project 'src/EtgMultiplayerProjectileWire.cs') @extraSources 2>&1 | Tee-Object -FilePath (Join-Path $run 'compile.log')
if ($LASTEXITCODE -ne 0) { throw 'STATUS1288_COMPILE_FAILED' }
& $executable 2>&1 | Tee-Object -FilePath (Join-Path $run 'result.log')
$testExit = $LASTEXITCODE
[ordered]@{ baseline=$BaselineRevision; compileExit=0; testExit=$testExit; native=$false; scope='Actual status fields and methods, actual mimic hand factory; Unity/material/resources/actor endpoints modeled'; cleanup='pending' } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
exit $testExit
