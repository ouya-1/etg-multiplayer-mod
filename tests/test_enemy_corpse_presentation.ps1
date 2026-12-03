#requires -Version 7
param(
    [string]$SourceDirectory = (Join-Path $PSScriptRoot '../src'),
    [string]$Revision = '',
    [switch]$TerminalCapture,
    [switch]$BulletScript,
    [string]$NativeAnimatorSource,
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$outputRoot = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($outputRoot) -ne $tempRoot) { throw 'OUTPUT_NOT_TEMP_CHILD' }
if (Test-Path -LiteralPath $outputRoot) { throw 'OUTPUT_NOT_FRESH' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
function Read-Method([string]$text, [string]$name) {
    $match = [regex]::Match($text, '(?ms)^        (?:private|public) [^\r\n(]+ ' + [regex]::Escape($name) + '\(.*?^        \}')
    if (!$match.Success) { throw "Missing product method $name" }
    $match.Value
}
function Read-Product([string]$name) {
    if (!$Revision) { return Get-Content -Raw -LiteralPath (Join-Path $sourceRoot $name) }
    $text = & git -C (Split-Path $sourceRoot -Parent) show "${Revision}:src/$name"
    if ($LASTEXITCODE -ne 0) { throw "Revision source missing: $name" }
    return $text -join "`n"
}
$death = Read-Product 'EtgMultiplayerDeathFx.cs'
$mod = Read-Product 'EtgMultiplayerMod.cs'
$world = Read-Product 'EtgMultiplayerWorld.cs'
$members = @(
    (Read-Method $death 'BuildNativeCorpse'),
    (Read-Method $death 'IsDisplacerImage'),
    (Read-Method $death 'TransferNativeCorpseShadow'),
    (Read-Method $mod 'CorpseExpectedNatively'),
    (Read-Method $mod 'AssembleHostDeath'),
    (Read-Method $mod 'EnemyErasePrefix'),
    (Read-Method $mod 'NativeDeathTint'),
    (Read-Method $mod 'EnemyIdForActor'),
    (Read-Method $mod 'CaptureFinalizedDeath'),
    (Read-Method $mod 'HealthHaverFinalizeDeathPostfix'),
    (Read-Method $mod 'BroadcastEnemySnap'),
    (Read-Method $mod 'HandleEnemyRemove'),
    (Read-Method $world 'BuildEnemyRemovalPacket'),
    (Read-Method $world 'BuildEnemyDeathPacket'),
    (Read-Method $world 'ParseDeathRecords')
)
$eraseFields = [regex]::Match($mod, '(?ms)^        private struct ErasedEnemy\s*\{.*?^        private readonly Dictionary<int, ErasedEnemy> erasedEntities = new Dictionary<int, ErasedEnemy>\(\);')
if (!$eraseFields.Success) { throw 'Missing erase role capture fields' }
$members += $eraseFields.Value
$eraseHooks = [regex]::Match($mod, '(?ms)^        private long deathPolicyEraseHits, deathPolicyNoActor, deathEraseHookFires;\r?\n        private bool eraseHookLogged;')
if (!$eraseHooks.Success) { throw 'Missing erase hook fields' }
$members += $eraseHooks.Value
$displacerGuid = [regex]::Match($death, '(?m)^        private const string DeathFxDisplacerGuid = "[^"]+";')
if (!$displacerGuid.Success) { throw 'Missing Displacer image GUID' }
$members += $displacerGuid.Value
$inputs = @((Join-Path $PSScriptRoot 'EnemyCorpsePresentationTests.cs'),
    (Join-Path $PSScriptRoot 'EnemyCorpseTerminalTests.cs'),
    (Join-Path $sourceRoot 'EtgMultiplayerDeathStreamWire.cs'))
$finalized = [regex]::Match($mod, '(?ms)^        private sealed class FinalizedHostDeath.*?^        private bool finalizedDeathHookLogged;')
if (!$finalized.Success) { throw 'Missing finalized death product fields' }
$members += $finalized.Value
if ($BulletScript) {
    $resolveCall = [regex]::Match($death, '(?s)clip = EnemyDeathProfiles\.Resolve\(actor, health, animator, descriptor\.Value\.angle,.*?;')
    if (!$resolveCall.Success) { throw 'DESCRIPTOR_RESOLVE_CALL_MISSING' }
    $repeatPlay = [regex]::Match($death, '(?ms)^                if \(clip != null && !clipPlayed\)\r?\n                \{.*?^                \}')
    if (!$repeatPlay.Success) { throw 'DESCRIPTOR_PLAY_CALL_MISSING' }
    $members += 'private static tk2dSpriteAnimationClip ResolveForDescriptor(AIActor actor, HealthHaver health, tk2dSpriteAnimator animator, EnemyDeathDescriptor? descriptor, out bool played, out bool directional, out string path) { tk2dSpriteAnimationClip clip; bool clipPlayed = false; ' +
        $resolveCall.Value + $repeatPlay.Value + ' return clip; }'
    if (!$NativeAnimatorSource) { throw 'BULLET_SCRIPT_REQUIRES_NATIVE_ANIMATOR_SOURCE' }
    $nativeAnimator = Get-Content -Raw -LiteralPath $NativeAnimatorSource
    $nativePlay = [regex]::Match($nativeAnimator, '(?ms)^\tpublic void Play\(tk2dSpriteAnimationClip clip, float clipStartTime, float overrideFps, bool skipEvents = false\).*?^\t\}')
    if (!$nativePlay.Success) { throw 'NATIVE_PLAY_METHOD_MISSING' }
    $inputs += Join-Path $PSScriptRoot 'EnemyBulletScriptDeathTests.cs'
}
$policy = Join-Path $sourceRoot 'EtgMultiplayerCorpsePresentation.cs'
$captureBinding = 'baseline has no allowCorpse observer or black death playback'
if ((!$Revision -or $BulletScript) -and (Test-Path -LiteralPath $policy)) {
    $inputs += $policy
    $members += 'private void CaptureAllowance(AIActor actor, Vector2 direction, bool allow) { NativeCorpsePolicyPrefix(actor, direction, allow); }'
    if ($mod -notmatch '(?m)^\s*InstallCorpsePresentationHooks\(h\);') { throw 'Missing corpse presentation hook installation' }
    $captureBinding = 'actual prefix/postfix; main installation statically verified'
} else {
    $members += 'private void CaptureAllowance(AIActor actor, Vector2 direction, bool allow) { }'
    $members += 'private void PresentBlackPhantomDeath(AIActor actor, EnemyDeathDescriptor? descriptor) { }'
    $members += 'private void InstallCorpsePresentationHooks(HarmonyLib.Harmony harmony) { }'
}
$members += 'private void QueuePendingClientRoomClearTerminal(int id, byte[] definition, string guid) { }'
$generated = "using System; using System.Reflection; using System.Collections.Generic; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    ($members -join "`n") + "`n} }"
if ($BulletScript) { $generated += "`npublic partial class tk2dSpriteAnimator {`n" + $nativePlay.Value + "`n}" }
$null = New-Item -ItemType Directory -Path $outputRoot
$owner = (Get-Acl -LiteralPath $outputRoot).Owner
$generatedPath = Join-Path $outputRoot 'Product.generated.cs'
$profilesPath = Join-Path $outputRoot 'Profiles.generated.cs'
$executable = Join-Path $outputRoot 'CorpsePresentationTests.exe'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$testExit = 1
Write-Output "CORPSE1297 output=$outputRoot"
try {
    [IO.File]::WriteAllText($generatedPath, $generated)
    [IO.File]::WriteAllText($profilesPath, (Read-Product 'EtgMultiplayerEnemyDeathProfiles.cs'))
    $compileArguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5',
        '/nowarn:0169,0649,0414', '/reference:System.dll', '/reference:System.Core.dll', "/out:$executable", $generatedPath, $profilesPath) + $inputs
    if ($BulletScript) { $compileArguments += @('/main:EtgMultiplayer.BulletScriptDeathRunner', '/define:BULLET_SCRIPT_NATIVE_PLAY') }
    elseif ($TerminalCapture) { $compileArguments += '/main:EtgMultiplayer.CorpseTerminalRunner' }
    else { $compileArguments += '/main:EtgMultiplayer.EtgMultiplayerPlugin' }
    $compileLog = @(& $compiler @compileArguments 2>&1)
    $compileExit = $LASTEXITCODE
    $compileLog | Set-Content -LiteralPath (Join-Path $outputRoot 'compile.log') -Encoding utf8
    $compileLog | Write-Output
    if ($compileExit -ne 0) { throw "Fixture compile failed: $compileExit" }
    $testLog = @(& $executable 2>&1)
    $testExit = $LASTEXITCODE
    $testLog | Set-Content -LiteralPath (Join-Path $outputRoot 'test.log') -Encoding utf8
    $testLog | Write-Output
    [ordered]@{ issue = 1297; sourceDirectory = $sourceRoot; revision = $Revision; compileExit = $compileExit
        testExit = $testExit; terminalCapture = [bool]$TerminalCapture; bulletScript = [bool]$BulletScript; nativeExecution = $false; window = 'NOT_USED'
        capture = $captureBinding } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $outputRoot 'result.json') -Encoding utf8
} finally {
    $ancestor = Get-Item -LiteralPath $outputRoot
    while ($null -ne $ancestor) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "REPARSE_ANCESTOR: $($ancestor.FullName)" }
        $ancestor = $ancestor.Parent
    }
    if ((Get-Acl -LiteralPath $outputRoot).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
    $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
        (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($outputRoot + '\', [StringComparison]::OrdinalIgnoreCase)) -or
         ($_.CommandLine -and $_.CommandLine.IndexOf($outputRoot, [StringComparison]::OrdinalIgnoreCase) -ge 0)) })
    if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
    foreach ($path in @($generatedPath, $profilesPath, $executable)) {
        if (Test-Path -LiteralPath $path) {
            $item = Get-Item -LiteralPath $path
            if ($item.DirectoryName -ne $outputRoot -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw "CLEANUP_TARGET_INVALID: $path"
            }
            if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "SCRATCH_OWNER_MISMATCH: $path" }
            Remove-Item -LiteralPath $path -Confirm:$false
        }
    }
    Write-Output "CORPSE1297 cleanup=generated source/executable removed; retained logs in $outputRoot"
}
exit $testExit
