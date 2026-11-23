#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$SourceDirectory,
    [string]$DecompiledDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled',
    [ValidateSet('', 'effect-list-only', 'clr-null', 'wrong-type', 'skip-terminal-drop', 'skip-clear', 'gone-clears-bit', 'skip-follow', 'skip-pending', 'skip-sequence')][string]$Mutation = '',
    [switch]$ExpectRegression
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or
    -not $output.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'ABSOLUTE_TEMP_OUTPUT_REQUIRED' }
if (Test-Path -LiteralPath $output) { throw 'FRESH_OUTPUT_REQUIRED' }
function Assert-OutputPath {
    $ancestor = $output
    while ($ancestor) {
        if ((Test-Path -LiteralPath $ancestor) -and
            ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "REPARSE_PATH: $ancestor" }
        $ancestor = [IO.Path]::GetDirectoryName($ancestor)
    }
}
Assert-OutputPath
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$generated = [Collections.Generic.List[string]]::new()
$compileExit = -1
$testExit = -1
$testOutput = @()
$cleanup = 'NOT_RUN'
function Write-Generated([string]$name, [string]$text) {
    $path = Join-Path $output $name
    [IO.File]::WriteAllText($path, $text, [Text.UTF8Encoding]::new($false))
    $generated.Add($path)
    return $path
}
function Extract-Method([string]$text, [string]$name) {
    $matches = [regex]::Matches($text, '(?ms)^        private [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
    if ($matches.Count -ne 1) { throw "EXTRACTION_NOT_UNIQUE: $name" }
    return $matches[0].Value
}
try {
    $compileSources = [Collections.Generic.List[string]]::new()
    foreach ($name in @('EtgMultiplayerEnemyStatus.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerProjectileWire.cs')) {
        $body = [IO.File]::ReadAllText((Join-Path $SourceDirectory $name))
        if ($name -eq 'EtgMultiplayerEnemyStatus.cs' -and $Mutation -and $Mutation -ne 'skip-terminal-drop') {
            $from = switch ($Mutation) {
                'effect-list-only' { 'effectData[index].instanceOverheadVFX != null' }
                'clr-null' { 'effectData[index].instanceOverheadVFX != null' }
                'wrong-type' { 'AIActorDebuffEffect debuff = effects[index] as AIActorDebuffEffect;' }
                'skip-clear' { 'else if ((flags & StatusWolfDebuffBit) == 0 && entry.debuffVfx != null)' }
                'gone-clears-bit' { 'flags |= StatusWolfDebuffBit;' }
                'skip-follow' { 'debuffVfx.transform.position = position;' }
                'skip-pending' { 'ApplyEnemyStatusToActor(id, actor, pending.flags, pending.tint);' }
                'skip-sequence' { '&& unchecked((int)(sequence - seen)) <= 0) continue;' }
            }
            $to = switch ($Mutation) {
                'effect-list-only' { 'true' }
                'clr-null' { '!object.ReferenceEquals(effectData[index].instanceOverheadVFX, null)' }
                'wrong-type' { 'GameActorEffect debuff = effects[index];' }
                'skip-clear' { 'else if (false && entry.debuffVfx != null)' }
                'gone-clears-bit' { 'if (!actor.IsGone) flags |= StatusWolfDebuffBit;' }
                'skip-follow' { '' }
                'skip-pending' { '' }
                'skip-sequence' { '&& false) continue;' }
            }
            if ([regex]::Matches($body, [regex]::Escape($from)).Count -ne 1) { throw "MUTATION_SITE_NOT_UNIQUE: $Mutation" }
            $body = $body.Replace($from, $to)
        }
        $compileSources.Add((Write-Generated $name $body))
    }
    $mod = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerMod.cs'))
    $wolf = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerWolfHits.cs'))
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($name in @('EnemyIdForActor', 'HandleEnemyRemove', 'EnemyGuidFromSpawnPacket', 'SilentRetireCompanionReplica')) {
        $method = Extract-Method $mod $name
        if ($name -eq 'HandleEnemyRemove' -and $Mutation -eq 'skip-terminal-drop') {
            if ([regex]::Matches($method, [regex]::Escape('DropEnemyStatusVfx(id);')).Count -ne 1) { throw 'TERMINAL_MUTATION_NOT_UNIQUE' }
            $method = $method.Replace('DropEnemyStatusVfx(id);', '')
        }
        $pieces.Add($method)
    }
    $pieces.Add((Extract-Method $wolf 'ResolveWolfDebuff'))
    foreach ($pattern in @('(?ms)^        private bool IsClient\s*\{.*?^        \}', '(?m)^        public const string PluginVersion = [^;]+;')) {
        $matches = [regex]::Matches($mod, $pattern)
        if ($matches.Count -ne 1) { throw 'MOD_MEMBER_NOT_UNIQUE' }
        $pieces.Add($matches[0].Value)
    }
    $pieces.Add('private const byte ProtocolRevision = WireProtocol.Revision;')
    $pieces.Add('private static bool AdmitStatusPacket(byte[] data) { return ValidEnemyStatusPacket(data); }')
    $pieces.Add('} }')
    $compileSources.Add((Write-Generated 'WolfStatusIntegration.cs' ($pieces -join "`n")))
    $fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'EnemyStunVfxTests.cs'))
    $fixture = $fixture.Replace('public class GameActor : Component', 'public partial class GameActor : Component')
    $fixture = $fixture.Replace('public sealed class BehaviorSpeculator', 'public sealed partial class BehaviorSpeculator')
    $fixture = $fixture.Replace('public static class PickupObjectDatabase', 'public static partial class PickupObjectDatabase')
    $fixture = $fixture.Replace('public class GameActorEffect {', 'public partial class GameActorEffect {')
    $fixture = $fixture.Replace('public sealed class AIActor :', 'public sealed partial class AIActor :')
    $fixture = $fixture.Replace('public sealed class HealthHaver', 'public sealed partial class HealthHaver')
    $fixture = $fixture.Replace('public sealed class SpeculativeRigidbody', 'public sealed partial class SpeculativeRigidbody')
    $fixture = $fixture.Replace('public GameActorEffect GetEffect(string identifier) { return null; }', '')
    $fixture = $fixture.Replace('public static bool operator ==(Object left, Object right)', 'public static implicit operator bool(Object value) { return value != null; } public static bool operator ==(Object left, Object right)')
    $fixture = $fixture.Replace('public static float Abs(float value)', 'public static float Max(float first, float second) { return Math.Max(first, second); } public static float Abs(float value)')
    $fixture = $fixture.Replace('public static object GetById(int id) { throw new InvalidOperationException("Green-fire resource is outside the stun fixture"); }', '')
    $fixture = $fixture.Replace('public static Vector2 Quantize(this Vector2 value, float step)', 'public static Vector3 Quantize(this Vector3 value, float step) { return new Vector3((float)Math.Round(value.x / step) * step, (float)Math.Round(value.y / step) * step, (float)Math.Round(value.z / step) * step); } public static Vector2 Quantize(this Vector2 value, float step)')
    $compileSources.Add((Write-Generated 'ExistingStunFixture.cs' $fixture))
    $native = [IO.File]::ReadAllText((Join-Path $DecompiledDirectory 'GameActor.cs'))
    $nativePieces = [Collections.Generic.List[string]]::new()
    $nativePieces.Add('using System; using UnityEngine; public partial class GameActor {')
    foreach ($signature in @('public void ApplyEffect\(', 'public GameActorEffect GetEffect\(string ', 'public void RemoveEffect\(string ', 'private void RemoveEffect\(int ')) {
        $matches = [regex]::Matches($native, '(?ms)^\t' + $signature + '[^\r\n]*\r?\n\t\{.*?^\t\}')
        if ($matches.Count -ne 1) { throw "NATIVE_METHOD_NOT_UNIQUE: $signature" }
        $nativePieces.Add($matches[0].Value.Replace('base.', 'this.'))
    }
    $overhead = [regex]::Matches($native, '(?ms)^\t{4}if \(runtimeGameActorEffectData.instanceOverheadVFX != null\)\r?\n\t{4}\{.*?^\t{4}\}')
    if ($overhead.Count -ne 1) { throw 'NATIVE_OVERHEAD_BLOCK_NOT_UNIQUE' }
    $nativePieces.Add('public void NativeOverheadTick() { for (int index = 0; index < m_activeEffects.Count; index++) { GameActorEffect gameActorEffect = m_activeEffects[index]; RuntimeGameActorEffectData runtimeGameActorEffectData = m_activeEffectData[index];')
    $nativePieces.Add($overhead[0].Value.Replace('base.', 'this.'))
    $nativePieces.Add('} } }')
    $compileSources.Add((Write-Generated 'NativeActorEffectMethods.cs' ($nativePieces -join "`n")))
    $compileSources.Add((Join-Path $PSScriptRoot 'WolfStatusTests.cs'))
    $executable = Join-Path $output 'WolfStatusTests.exe'
    $generated.Add($executable)
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compileOutput = @(& $compiler -nologo -noconfig -r:System.dll -r:System.Core.dll -utf8output -codepage:65001 -langversion:5 -main:WolfStatusRunner "-out:$executable" @compileSources 2>&1)
    $compileExit = $LASTEXITCODE
    $compileOutput | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8NoBOM
    if ($compileExit -ne 0) { $compileOutput | Write-Output; throw 'WOLF_STATUS_COMPILE_FAILED' }
    $testOutput = @(& $executable 2>&1)
    $testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8NoBOM
    $testOutput | Write-Output
} finally {
    try {
        Assert-OutputPath
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'OWNER_CHANGED' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.Contains($output)))
        })
        if ($consumers.Count) { throw 'ACTIVE_OUTPUT_CONSUMERS' }
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'CLEANUP_OUTSIDE_OWNED_OUTPUT' }
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
        }
        $cleanup = 'REMOVED_OWN_GENERATED_SOURCE_AND_EXE'
    } catch { $cleanup = 'BLOCKED: ' + $_.Exception.Message }
    $summary = [regex]::Match(($testOutput -join "`n"), 'WOLF_STATUS checks=(\d+) failures=(\d+)')
    [ordered]@{
        sourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
        sourceHead = (& git -C (Split-Path -Parent $SourceDirectory) rev-parse HEAD)
        compileExit = $compileExit; testExit = $testExit
        checks = $(if ($summary.Success) { [int]$summary.Groups[1].Value } else { 0 })
        failures = $(if ($summary.Success) { [int]$summary.Groups[2].Value } else { $null })
        cleanup = $cleanup; nativeEngine = $false; window = 'NOT_USED'; mutation = $Mutation; expectedRegression = [bool]$ExpectRegression
        failedCases = @($testOutput | Where-Object { $_ -like 'FAIL *' })
        scope = 'Full EnemyStatus, actual Mod removal and Wolf resolver. Native GameActor ApplyEffect/GetEffect/RemoveEffect and Update overhead block; base-to-this adapts flattened BraveBehaviour fixture fields. Unity objects, resources, death grace, effect gameplay and transport are modeled. Destroy is immediate in model: no engine timing or pixel claim.'
    } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
}
Write-Output ('WOLF_STATUS_RESULT ' + (Join-Path $output 'result.json'))
if (-not $summary.Success) { throw 'WOLF_STATUS_RESULT_MISSING' }
if ($ExpectRegression) {
    if ($testExit -eq 0 -or [int]$summary.Groups[2].Value -eq 0) { throw 'EXPECTED_REGRESSION_NOT_OBSERVED' }
} elseif ($testExit -ne 0) { throw 'WOLF_STATUS_TEST_FAILED' }
