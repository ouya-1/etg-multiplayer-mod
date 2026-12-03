#requires -Version 7
param(
    [ValidateSet('Death', 'Explosion', 'DropOwner')][string]$Suite = 'Death',
    [switch]$CorpseTimeline,
    [switch]$MechClock,
    [switch]$BossRetirement,
    [string]$Revision,
    [string]$SourceDirectory = (Join-Path $PSScriptRoot '../src'),
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$outputRoot = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($outputRoot) -ne $tempRoot) { throw 'OUTPUT_NOT_TEMP_CHILD' }
if (Test-Path -LiteralPath $outputRoot) { throw 'OUTPUT_NOT_FRESH' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
function Read-Product([string]$name) {
    if (!$Revision) { return Get-Content -Raw -LiteralPath (Join-Path $sourceRoot $name) }
    $content = @(& git -C (Split-Path $sourceRoot -Parent) show "${Revision}:src/$name")
    if ($LASTEXITCODE -ne 0) { throw "Cannot read product revision: $name" }
    $content -join "`n"
}
if ($Revision -and $Suite -ne 'Death') { throw 'REVISION_REQUIRES_DEATH_SUITE' }

function Read-Method([string]$text, [string]$signature) {
    $match = [regex]::Match($text, '(?ms)^        ' + [regex]::Escape($signature) + '\(.*?^        \}')
    if (!$match.Success) { throw "Missing product method $signature" }
    $match.Value
}
function Read-Span([string]$text, [string]$start, [string]$end) {
    $first = $text.IndexOf($start, [StringComparison]::Ordinal)
    $last = $text.IndexOf($end, [StringComparison]::Ordinal)
    if ($first -lt 0 -or $last -le $first) { throw "Missing product span $start / $end" }
    $text.Substring($first, $last - $first)
}

$members = [Collections.Generic.List[string]]::new()
$inputs = [Collections.Generic.List[string]]::new()
$clearBinding = 'not applicable'
if ($Suite -eq 'Death') {
    $death = Read-Product 'EtgMultiplayerDeathFx.cs'
    $boss = Read-Product 'EtgMultiplayerBossDeath.cs'
    $world = Read-Product 'EtgMultiplayerWorld.cs'
    $mod = Read-Product 'EtgMultiplayerMod.cs'
    $clear = Read-Method $mod 'private void ClearEnemies'
    $members.Add((Read-Span $death 'private const float DeathFxLifetime' 'private void ReplayEnemyDeathVisuals'))
    foreach ($method in @('private void ReplayEnemyDeathVisuals', 'private static bool IsDisplacerImage',
        'private void PresentDeathParticles',
        'private IEnumerator PlayDeathAnimationThenCorpse', 'private void ClearDeathFx')) {
        $members.Add((Read-Method $death $method))
    }
    $queuedDeath = $death.Contains('private void QueueEnemyDeathVisuals(')
    if ($queuedDeath) {
        $members.Add((Read-Method $death 'private void PrewarmCorpseShaders'))
        $floors = Read-Method (Read-Product 'EtgMultiplayerFloors.cs') 'private void TickExplicitFloor'
        $nativeReadyAt = $floors.IndexOf('TraceFloorTransition("native-ready");')
        $readyPacketAt = $floors.IndexOf('byte[] ready = BuildPacket(MsgFloorReady,')
        $firstWarmAt = $floors.IndexOf('PrewarmCorpseShaders();')
        $lastWarmAt = $floors.LastIndexOf('PrewarmCorpseShaders();')
        if ($nativeReadyAt -lt 0 -or $firstWarmAt -le $nativeReadyAt -or $lastWarmAt -le $firstWarmAt -or $lastWarmAt -ge $readyPacketAt) {
            throw 'Corpse shaders must prewarm at native readiness and before the first floor-ready packet.'
        }
        $enemyTick = Read-Method $mod 'private void TickEnemySync'
        if ($enemyTick.IndexOf('PrewarmCorpseShaders();') -lt 0 -or
            $enemyTick.IndexOf('PrewarmCorpseShaders();') -ge $enemyTick.IndexOf('TickEnemyDeathPresentations();')) {
            throw 'Legacy-floor prewarm must precede the first death presentation.'
        }
    }
    foreach ($method in @('private IEnumerator ReplayRatBurrowDeathShowRoutine',
        'private static Vector2 RatBurrowTarget', 'private bool PlayRetiringBossClip', 'private void RetireBossBody')) {
        $members.Add((Read-Method $boss $method))
    }
    foreach ($match in [regex]::Matches($boss,
        '(?m)^        private (?:const float (?:RatBurrowWarmupSeconds|BossShowDeadlineSeconds) = [^;]+|long ratBurrowShows);')) {
        $members.Add($match.Value)
    }
    $members.Add((Read-Span $world 'private const float CorpseGraceSeconds' '// P3-2 根因修复：主机侧'))
    if (!$world.Contains('private void ClearCorpseGraces(')) {
        $statement = [regex]::Match($clear, '(?m)^\s*corpseGraces\.Clear\(\);').Value
        if (!$statement) { throw 'Missing baseline grace clear statement' }
        $members.Add("private void ClearCorpseGraces() { $statement }")
        $clearBinding = 'baseline ClearEnemies corpseGraces.Clear statement'
    } else {
        if ($clear -notmatch '(?m)^\s*ClearCorpseGraces\(\);') { throw 'Missing ClearEnemies grace cleanup call' }
        $clearBinding = 'product ClearCorpseGraces; ClearEnemies call statically verified'
    }
    $generated = "using System; using System.Collections; using System.Collections.Generic; using UnityEngine;`npublic partial class DeathTimingFixture {`n" +
        ($members -join "`n") + "`n}`npublic static class Issue1293Runner { public static int Main() { return DeathTimingFixture.RunIssue1293(); } }"
    $inputs.Add((Join-Path $PSScriptRoot 'EnemyDeathAnimationTimingTests.cs'))
    $inputs.Add((Join-Path $PSScriptRoot 'EnemyDeathRetirementTests.cs'))
    if ($CorpseTimeline) {
        $inputs.Add((Join-Path $PSScriptRoot 'EnemyCorpseAnimationTests.cs'))
        $generated = $generated.Replace('return DeathTimingFixture.RunIssue1293();', 'return DeathTimingFixture.RunIssue1297Timeline();')
    }
    if ($MechClock) {
        $mechEntry = [regex]::Match($boss, '(?ms)^                if \(controller\.GetType\(\)\.Name == "MetalGearRatDeathController"\)\s*\{(?<body>.*?)^                \}')
        if (!$mechEntry.Success) { throw 'MECH_ENTRY_NOT_FOUND' }
        $generated += "`npublic partial class DeathTimingFixture { private long mechDeathShows;`n" +
            (Read-Method $boss 'private IEnumerator ReplayMechDeathShowRoutine') + "`n" +
            'private void BeginMechForTest(AIActor actor, int token) {' + $mechEntry.Groups['body'].Value + "`n} }"
        $inputs.Add((Join-Path $PSScriptRoot 'EnemyMechDeathClockTests.cs'))
        $generated = $generated.Replace('return DeathTimingFixture.RunIssue1293();', 'return DeathTimingFixture.RunMechClock();')
    }
    if ($BossRetirement) {
        $ratEntry = [regex]::Match($boss, '(?ms)^                if \(controller\.GetType\(\)\.Name == "ResourcefulRatDeathController"\)\s*\{(?<body>.*?)^                \}')
        $meduziEntry = [regex]::Match($boss, '(?ms)^                if \(controller\.GetType\(\)\.Name == "MeduziDeathController"\)\s*\{(?<body>.*?)^                \}')
        $watchEntry = [regex]::Match($boss, '(?ms)^                    // The persistent plugin owns only the watchdog, not the authored show\.\r?\n(?<body>.*?)^                    return;')
        if (!$ratEntry.Success -or !$meduziEntry.Success -or !$watchEntry.Success) { throw 'BOSS_RETIREMENT_ENTRY_NOT_FOUND' }
        $generated = "using System.Reflection; using HarmonyLib;`n" + $generated
        $generated += "`npublic partial class DeathTimingFixture {`n" +
            ((@('private void ReplayMeduziDeathShow', 'private IEnumerator ReplayMeduziDeathShowRoutine',
                'private IEnumerator WatchBossDeathShow') | ForEach-Object {
                    Read-Method $boss $_
                }) -join "`n") + "`n" +
            'private void BeginMeduziForTest(EnemyState st, Component controller, int token) { AIActor actor = st.actor;' + $meduziEntry.Groups['body'].Value + "`n}" +
            'private void BeginRatForTest(AIActor actor, int token) {' + $ratEntry.Groups['body'].Value + "`n}" +
            'private void BeginWatcherForTest(AIActor actor, int token) {' + $watchEntry.Groups['body'].Value + "`n} }"
        foreach ($name in @('Guide', 'Convict')) {
            $past = Read-Product "EtgMultiplayer${name}DeathReplay.cs"
            $generated += "`npublic partial class DeathTimingFixture {`n" +
                (Read-Method $past "private void Replay${name}DeathShow") + "`n" +
                (Read-Method $past "private IEnumerator Replay${name}DeathShowRoutine") + "`n}"
        }
        $inputs.Add((Join-Path $PSScriptRoot 'EnemyBossDeathRetirementTests.cs'))
        $generated = $generated.Replace('return DeathTimingFixture.RunIssue1293();', 'return DeathTimingFixture.RunBossRetirement();')
    }
} elseif ($Suite -eq 'DropOwner') {
    $drop = Get-Content -Raw -LiteralPath (Join-Path $sourceRoot 'EtgMultiplayerEnemyDeathDrop.cs')
    $members.Add((Read-Span $drop 'private const float DeathDropDeathIdSeconds' 'private int deathDropLogLines'))
    $members.Add((Read-Method $drop 'private void NoteDeathDropDeathId'))
    $members.Add((Read-Method $drop 'private int DeathDropIdForInstance'))
    $generated = "using System; using System.Collections.Generic; using UnityEngine;`npublic partial class DeathDropClockFixture {`n" +
        ($members -join "`n") + "`n}"
    $inputs.Add((Join-Path $PSScriptRoot 'EnemyDeathDropOwnerClockTests.cs'))
} else {
    $capture = Get-Content -Raw -LiteralPath (Join-Path $sourceRoot 'EtgMultiplayerNativeExplosionCapture.cs')
    $visuals = Get-Content -Raw -LiteralPath (Join-Path $sourceRoot 'EtgMultiplayerEnemyExplosionVisuals.cs')
    $members.Add((Read-Span $capture 'private sealed class NativeExplosionScope' 'private void InstallNativeExplosionHooks'))
    foreach ($method in @('private void NativeExplosionObservationFailed', 'private bool NativeExplosionScopeCurrent',
        'private static IEnumerator ScopeNativeExplosion', 'private static void NativeMechDeathExplosionsPostfix',
        'private static void NativeExplosionSpawnPostfix', 'private EnemyExplosionWire.Frame NativeExplosionFrame',
        'private void FlushNativeExplosionSpawns', 'private static void NativeExplosionDespawnPrefix')) {
        $members.Add((Read-Method $capture $method))
    }
    $members.Add((Read-Span $visuals 'private sealed class ExplosionSend' 'private void QueueEnemyExplosionVisual'))
    foreach ($method in @('private void QueueEnemyExplosionVisual', 'private void TickEnemyExplosionVisuals',
        'private void HandleEnemyExplosionVisual', 'private static bool ExplosionVisualPrefabSafe',
        'private void DrainPendingEnemyExplosionVisuals', 'private string ExplosionVisualPrefabRejection',
        'private void PresentNativeExplosionVisual', 'private void DestroyExplosionView', 'private void ClearEnemyExplosionVisuals')) {
        $members.Add((Read-Method $visuals $method))
    }
    $generated = "using System; using System.Collections; using System.Collections.Generic; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
        ($members -join "`n") + "`n} }`npublic static class Issue1293Runner { public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunIssue1293(); } }"
    $inputs.Add((Join-Path $PSScriptRoot 'EnemyExplosionLifecycleTests.cs'))
    $inputs.Add((Join-Path $PSScriptRoot 'EnemyExplosionGameClockTests.cs'))
    $inputs.Add((Join-Path $sourceRoot 'EtgMultiplayerEnemyExplosionWire.cs'))
    $inputs.Add((Join-Path $sourceRoot 'EtgMultiplayerWorkScheduler.cs'))
    $inputs.Add((Join-Path $sourceRoot 'EtgMultiplayerScopedNativeIterator.cs'))
}

$null = New-Item -ItemType Directory -Path $outputRoot
$owner = (Get-Acl -LiteralPath $outputRoot).Owner
$generatedPath = Join-Path $outputRoot 'Product.generated.cs'
$executable = Join-Path $outputRoot 'Issue1293Tests.exe'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$testExit = 1
Write-Output "ISSUE1293 suite=$Suite output=$outputRoot binding=$clearBinding"
try {
    [IO.File]::WriteAllText($generatedPath, $generated)
    $compileArguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5',
        '/nowarn:0169,0649,0414', '/reference:System.dll', '/reference:System.Core.dll', '/main:Issue1293Runner', "/out:$executable", $generatedPath) + $inputs.ToArray()
    if ($queuedDeath) { $compileArguments += '/define:QUEUED_ENEMY_DEATH' }
    $compileLog = @(& $compiler @compileArguments 2>&1)
    $compileExit = $LASTEXITCODE
    $compileLog | Set-Content -LiteralPath (Join-Path $outputRoot 'compile.log') -Encoding utf8
    $compileLog | Write-Output
    if ($compileExit -ne 0) { throw "Fixture compile failed: $compileExit" }
    $testLog = @(& $executable 2>&1)
    $testExit = $LASTEXITCODE
    $testLog | Set-Content -LiteralPath (Join-Path $outputRoot 'test.log') -Encoding utf8
    $testLog | Write-Output
    [ordered]@{ issue = 1293; suite = $Suite; sourceDirectory = $sourceRoot; revision = $Revision; compileExit = $compileExit
        testExit = $testExit; clearBinding = $clearBinding; nativeExecution = $false; window = 'NOT_USED' } |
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
    foreach ($path in @($generatedPath, $executable)) {
        if (Test-Path -LiteralPath $path) {
            $item = Get-Item -LiteralPath $path
            if ($item.DirectoryName -ne $outputRoot -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw "CLEANUP_TARGET_INVALID: $path"
            }
            if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "SCRATCH_OWNER_MISMATCH: $path" }
            Remove-Item -LiteralPath $path -Confirm:$false
        }
    }
    Write-Output "ISSUE1293 cleanup=generated source/executable removed; retained logs and result in $outputRoot"
}
exit $testExit
