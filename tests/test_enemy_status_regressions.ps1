#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory, [string]$BaselineRevision = '', [switch]$AllocationChecks,
    [switch]$IndependentFlashChecks, [string]$NativeRoot = '',
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'))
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
    [IO.File]::ReadAllText((Join-Path $SourceDirectory $name))
}
$status = Read-Product 'EtgMultiplayerEnemyStatus.cs'
$pluginStatus = $status.Substring($status.IndexOf('    public partial class EtgMultiplayerPlugin'))
$visual = Read-Product 'EtgMultiplayerEnemyVisuals.cs'
if (!$BaselineRevision -and $status.Contains('private void DropEnemyFlash(')) {
    $mod = Read-Product 'EtgMultiplayerMod.cs'
    $removal = [regex]::Match($mod, '(?ms)^        private void HandleEnemyRemove\([^)]*\).*?^        \}').Value
    $restoreAt = $removal.IndexOf('DropEnemyFlash(id, hadState ? st.actor : null);')
    $replayAt = $removal.IndexOf('QueueEnemyDeathVisuals(')
    $removeAt = $removal.IndexOf('enemyStates.Remove(id);')
    if ($restoreAt -lt 0 -or $replayAt -le $restoreAt -or $removeAt -le $restoreAt) { throw 'FLASH_HANDOFF_WIRING_MISSING' }
    Write-Output 'FLASH_HANDOFF actual removal restores before death replay and entity removal; static wiring verified'
}
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using System.Reflection; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($match in [regex]::Matches($pluginStatus, '(?ms)^        private (?:static readonly|readonly|const) [^;]+;|^        private (?:float|bool|long|int|uint) [^;\r\n(]+;|^        private (?:sealed class|struct) \w+\s*\{.*?^        \}')) { $pieces.Add($match.Value) }
$pieces.Add([regex]::Match($status, '(?ms)^        private static bool AddEnemyFlashSurface\([^)]*\).*?^        \}').Value)
if ($status.Contains('ValidEnemyStatusPacketSlice(')) {
    $pieces.Add([regex]::Match($status, '(?ms)^        private static bool ValidEnemyStatusPacketSlice\([^)]*\).*?^        \}').Value)
}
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
foreach ($helper in 'OwnedPresentationMaterial', 'ScopedPresentationTint') {
    $pieces.Add([regex]::Match($status, '(?ms)^    internal sealed class ' + $helper + '\b.*?^    \}').Value)
}
if ($IndependentFlashChecks) {
    $capture = @()
    foreach ($name in @('NoteEnemyFlash', 'EnemyIdOfInstance', 'EnemyFlashPrefix', 'ApplyEnemyFlashToBossChild')) {
        $found = [regex]::Matches($status, '(?ms)^        (?:private|public) [^\r\n]*\b' + $name + '\([^)]*\)[^\r\n]*\r?\n        \{.*?^        \}')
        if ($found.Count -eq 0 -and $name -eq 'ApplyEnemyFlashToBossChild') { continue }
        if ($found.Count -ne 1) { throw "CAPTURE_METHOD_NOT_UNIQUE: $name" }
        $capture += $found[0].Value
    }
    $boss = Read-Product 'EtgMultiplayerBossChildren.cs'
    $call = [regex]::Match($boss, 'ApplyEnemyFlashToBossChild\(entry\.Key, actor, [^;]+;').Value
    $callAt = if ($call) { $boss.IndexOf($call) } else { -1 }
    if (!$BaselineRevision -and ($callAt -le $boss.IndexOf('ApplyBossChildOverrideColor(part, packet, overrideAt);'))) { throw 'BOSS_FLASH_MUST_FOLLOW_FINAL_MATERIAL_WRITE' }
    $children = Read-Product 'EtgMultiplayerBeholsterChildren.cs'
    $parts = @([regex]::Match($children, '(?ms)^        private static string BeholsterChildPath\([^)]*\)\s*\{.*?^        \}').Value)
    $parts += [regex]::Matches($children, '(?m)^        private const (?:string BeholsterChildPathRoot|int BeholsterChildTentacles) = [^;]+;').Value
    $sourceOutline = [regex]::Match($children, '(?ms)^        private static tk2dSprite CreateBeholsterChildGun\([^)]*\).*?^        \}').Value
    $outlineCall = [regex]::Match($sourceOutline, 'SpriteOutlineManager\.AddOutlineToSprite\(sprite, [^;]+;')
    if (!$outlineCall.Success) { throw 'BEHOLSTER_GUN_SOURCE_OUTLINE_NOT_FOUND' }
    $parts += 'private static void OutlineGunSourceForTest(tk2dBaseSprite sprite) {' + $outlineCall.Value + '}'
    # Execute the same source-outline copy that runs when the visible 0xAD view is created.
    $copy = [regex]::Match($boss, '(?ms)^                        if \(part\.outlines != null && part\.outlines\.Length > 0.*?(?=^                    \}\r?$)')
    if (!$copy.Success) { throw 'BOSS_VIEW_OUTLINE_CREATION_NOT_FOUND' }
    $parts += 'private static void CopyOutlineForTest(BossChildView part) {' + $copy.Value + '}'
    $prepare = [regex]::Match($boss, '(?ms)^                        if \(part\.path == BeholsterChildPathRoot \+ "pupil/".*?^                        \}')
    $jam = [regex]::Match($boss, '(?ms)^        private static void ApplyBossChildJammedMaterial\([^)]*\).*?^        \}').Value
    # Run the actual baseline choice, transition color writes and final material binding. Shader
    # selection/parameters (#318) are outside this color/keyword fixture; jammed is its input.
    $base = [regex]::Match($jam, '(?s)Material baseline = .*?if \(baseline == null\) return;').Value
    $bind = [regex]::Match($jam, '(?s)if \(!jammed\).*?Material phantom = part\.phantomMaterial;').Value
    $finish = [regex]::Match($jam, '(?s)part\.sprite\.usesOverrideMaterial = true;\s*part\.sprite\.renderer\.sharedMaterial = phantom;').Value
    if (!$base -or !$bind -or !$finish) { throw 'PHANTOM_MATERIAL_TRANSITION_NOT_FOUND' }
    $parts += 'private static void BindBossMaterialForTest(AIActor actor, BossChildView part, bool jammed) {' + $base + $bind + $finish + '}'
    $parts += 'private void PrepareVisibleBodyForTest(AIActor actor, BossChildView part) { var children = bossChildren[10]; ' + $prepare.Value + '}'
    $pieces.Add('public partial class EtgMultiplayerPlugin { ' + (($capture + $parts) -join "`n") + ' }')
    $pieces.Add('public partial class EtgMultiplayerPlugin { private void ReplayBossFlashForTest(int id, AIActor actor, tk2dBaseSprite source, tk2dBaseSprite sprite) { ReplayBossViewForTest(id, actor, new BossChildView { source = source, sprite = sprite, path = "foreign[0]/" }); } private void ReplayBossViewForTest(int id, AIActor actor, BossChildView part) { var entry = new KeyValuePair<int, int>(id, 0); var sprite = part.sprite; ' + $call + '} }')
    Write-Output ('BOSS_FLASH_WIRING static tail check present=' + ($callAt -ge 0))
}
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
$entry = if ($IndependentFlashChecks) { 'EtgMultiplayer.EnemyIndependentFlashEntry' } elseif ($AllocationChecks) { 'EtgMultiplayer.EnemyStatusAllocationEntry' } else { 'EtgMultiplayer.EnemyStatusRegressionEntry' }
[string[]]$extraSources = if ($IndependentFlashChecks) { @(Join-Path $PSScriptRoot 'EnemyIndependentFlashTests.cs') } elseif ($AllocationChecks) { @(Join-Path $PSScriptRoot 'EnemyStatusAllocationTests.cs') } else { @() }
if ($status.Contains('ValidEnemyStatusPacketSlice(')) { $extraSources += Join-Path $SourceDirectory 'EtgMultiplayerPacketSlice.cs' }
$extraSources += Join-Path $PSScriptRoot 'fixtures/PresentationPropertyBlockStub.cs'
$fixturePath = Join-Path $PSScriptRoot 'EnemyStatusVfxPairingTests.cs'
if ($IndependentFlashChecks) {
    if (!$NativeRoot) { throw 'NATIVE_ROOT_REQUIRED_FOR_REGISTRATION_METHOD' }
    $native = [IO.File]::ReadAllText((Join-Path $NativeRoot 'HealthHaver.cs'))
    $register = [regex]::Matches($native, '(?ms)^\tpublic void RegisterBodySprite\([^)]*\)\s*\{.*?^\t\}')
    if ($register.Count -ne 1) { throw 'NATIVE_REGISTER_NOT_UNIQUE' }
    $fixture = [IO.File]::ReadAllText($fixturePath)
    $fixture = [regex]::Replace($fixture, '(?ms)^    public void RegisterBodySprite\([^)]*\)\s*\{[^}]+\}', $register[0].Value)
    $fixture = $fixture.Replace('public sealed partial class HealthHaver', 'public sealed partial class HealthHaver : NativeFlashHaverBoundary').Replace('    public SpeculativeRigidbody specRigidbody;', '')
    $fixture += "`npublic class NativeFlashHaverBoundary { public SpeculativeRigidbody specRigidbody; }"
    $fixturePath = Join-Path $run 'NativeRegistrationFixture.cs'
    [IO.File]::WriteAllText($fixturePath, $fixture, [Text.UTF8Encoding]::new($false))
}
Write-Output 'BOUNDARY: Active effect lists remain empty; Wolf resource access throws. No Wolf status coverage.'
& $compiler -nologo -noconfig -r:System.Core.dll -utf8output -codepage:65001 -langversion:5 "-main:$entry" "-out:$executable" $slice $fixturePath (Join-Path $PSScriptRoot 'EnemyStatusRegressions.cs') (Join-Path $SourceDirectory 'EtgMultiplayerProjectileWire.cs') @extraSources 2>&1 | Tee-Object -FilePath (Join-Path $run 'compile.log')
if ($LASTEXITCODE -ne 0) { throw 'STATUS1288_COMPILE_FAILED' }
& $executable 2>&1 | Tee-Object -FilePath (Join-Path $run 'result.log')
$testExit = $LASTEXITCODE
[ordered]@{ baseline=$BaselineRevision; compileExit=0; testExit=$testExit; native=$false; scope='Actual status fields and methods, actual mimic hand factory; Unity/material/resources/actor endpoints modeled'; cleanup='pending' } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
exit $testExit
