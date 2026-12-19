#Requires -Version 7.0
param([string]$Out = '')
function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$run = if ($Out) { [IO.Path]::GetFullPath($Out) } else {
    Join-Path $project ('build\gunon-replay-integration-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
if (Test-Path -LiteralPath $run) { throw 'Out must be fresh.' }
$null = New-Item -ItemType Directory -Path $run
$workspace = Split-Path -Parent $project
$nativePath = Join-Path $workspace 'multiplayer_mod\decompiled\GunonDeathController.cs'
if (-not (Test-Path -LiteralPath $nativePath -PathType Leaf)) {
    $nativePath = Join-Path $workspace 'decompiled\GunonDeathController.cs'
}
if (-not (Test-Path -LiteralPath $nativePath)) { throw "Native Gunon source not found: $nativePath" }
$native = [IO.File]::ReadAllText($nativePath)
$countMatch = [regex]::Match($native, 'explosionCount\s*=\s*(\d+)')
$delayMatch = [regex]::Match($native, 'explosionMidDelay\s*=\s*([0-9.]+)f')
$count = $countMatch.Groups[1].Value
$delay = $delayMatch.Groups[1].Value
$tail = @([regex]::Matches($native, 'yield return new WaitForSeconds\(([0-9.]+)f\);') | ForEach-Object { $_.Groups[1].Value })
if (-not $countMatch.Success) { throw 'Native Gunon explosionCount missing.' }
if (-not $delayMatch.Success) { throw 'Native Gunon explosionMidDelay missing.' }
if ($tail.Count -ne 4) { throw 'Expected four fixed post-explosion Gunon waits; regenerate the fixture.' }
$tail = @($tail | Select-Object -Last 4)
if ($tail.Count -ne 4) { throw 'Expected four post-explosion Gunon waits.' }
$sequence = (@($delay) * [int]$count) + $tail
$fixture = @'
// Generated from decompiled/GunonDeathController.cs by test_gunon_replay_integration.ps1.
// This is a timing/side-effect test double, not copied native product source.
using System.Collections;
using System.Collections.Generic;
public sealed class GunonNativeTimingFixture
{
    public static readonly float[] Yields = new float[] { __YIELDS__ };
    public static IEnumerator Routine()
    {
        for (int i = 0; i < Yields.Length; i++) yield return new UnityEngine.WaitForSeconds(Yields[i]);
    }
}
'@
[IO.File]::WriteAllText((Join-Path $run 'GunonNativeTimingFixture.cs'),
    $fixture.Replace('__YIELDS__', ($sequence -join 'f, ') + 'f'), [Text.UTF8Encoding]::new($false))

$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$common = @(
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerBossNativePresentationDriver.cs'),
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerBossNativePresentationScheduler.cs'),
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerGunonDeathReplay.cs'),
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerRetiring.cs'),
    (Join-Path $PSScriptRoot '../GunonReplayIntegrationStubs.cs'),
    (Join-Path $PSScriptRoot '../../offline/Presentation/GunonReplayIntegrationTests.cs'),
    (Join-Path $run 'GunonNativeTimingFixture.cs'))
$exe = Join-Path $run 'GunonReplayIntegrationTests.exe'
$framework = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$references = @("-r:$framework\mscorlib.dll", "-r:$framework\System.dll", "-r:$framework\System.Core.dll")
& $compiler -nologo -noconfig -codepage:65001 -langversion:5 "-out:$exe" @references @common
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_FAILED(GunonReplayIntegrationTests)' }
& $exe | Tee-Object -FilePath (Join-Path $run 'integration.log')
if ($LASTEXITCODE -ne 0) { throw 'GUNON_INTEGRATION_FAILED' }

$mutations = @(
    @{Name='duplicate-native-ending'; Before='// Native MoveNext(false) is the only successful completion. Its own final step has'; After='if (completed) { foreach (BulletPastRoomController room in UnityEngine.Object.FindObjectsOfType<BulletPastRoomController>()) room.TriggerBulletmanEnding(); }
            // Native MoveNext(false) is the only successful completion. Its own final step has'; Expected='native ending entry exactly once'},
    @{Name='client-flag-authority-lost'; Before='if (endingLease == null) return true;'; After='if (endingLease == null) return true;
            if (System.Environment.GetEnvironmentVariable("ETGM_TEST_NO_AUTH_GUARD") == "1") return true;'; Expected='client never writes KILLED_PAST'},
    @{Name='watchdog-advances-pending'; Before='if (!lease.Driver.Tick(allowAdvance: false)) gunonReplayFinished.Add(lease);'; After='if (!lease.Driver.Tick(allowAdvance: true)) gunonReplayFinished.Add(lease);'; Expected='independent Update reclaims never-resumed native wait'},
    @{Name='duplicate-clear-dispose'; Before='if (lease.Finished) return;'; After='if (lease.Finished) { RetireBossBody(lease.Actor, lease.Token, RetiringVisualReason.Reset); return; }'; Expected='repeat terminal remains idempotent'},
    @{Name='legacy-six-second-cutoff'; Before='if (!lease.Driver.Tick(allowAdvance: false)) gunonReplayFinished.Add(lease);'; After='if (Time.unscaledTime >= 6f || !lease.Driver.Tick(allowAdvance: false)) { if (Time.unscaledTime >= 6f) lease.Driver.Abort(); gunonReplayFinished.Add(lease); }'; Expected='Gunon survives old six-second cutoff'},
    # An independent reviewer found the adoption window could undo its own loss detection: the clear at
    # CameraOwned=false was followed in the same call by re-adopting. This mutant restores exactly that.
    @{Name='camera-readopts-after-loss'; Before='if (!lease.CameraLost && gm.MainCameraController != null && gm.MainCameraController.ManualControl'; After='if (gm.MainCameraController != null && gm.MainCameraController.ManualControl'; Expected='abort inside the adoption window leaves a later camera owner untouched'},
    # The same reviewer found a failed visual start still counted as a handoff, so the restore was skipped.
    @{Name='failed-ending-counts-as-handoff'; Before='if (!completed || lease.EndingFailed) { if (!lease.EndingHandedOff) RestoreGunonReplayGlobals(lease); }'; After='if (!completed) { if (!lease.EndingHandedOff) RestoreGunonReplayGlobals(lease); }'; Expected='failed ending still restores the native input lock'},
    # Handing the raw routine to StartCoroutine is what Unity itself does, and Unity swallows a
    # first-step exception -- so this mutant restores exactly the invisible-failure shape.
    # Unity swallows a first-step exception, so skipping the explicit advance reproduces the invisible
    # failure this fix removed: the ending is recorded as handed off even though it never ran.
    # The replica's facing is unpinned (0), where the directional "death" resolves to no clip and the
    # native play silently does nothing. Dropping the pin restores exactly the live R20 symptom.
    @{Name='replica-facing-unpinned'; Before='actor.aiAnimator.FacingDirection = GunonAuthoredFacingDirection;'; After=''; Expected='replay pins facing to the native -90 constant'},
    # Re-yielding the native scaled wait is exactly the old behaviour: at BraveTime's zero multiplier
    # the ending parks on it until a human closes the victory page, so the replay never cleans up.
    @{Name='ending-scaled-wait-restored'; Before='object pending = GunonUnscaledWait(ending.Current);'; After='object pending = ending.Current;'; Expected='ending replay yields unscaled waits while timeScale is zero'},
    @{Name='ending-first-step-unobserved'; Before='bool running;
                try { running = ending.MoveNext(); }
                catch (Exception error)
                {
                    throw new InvalidOperationException(
                        "BulletPastRoomController.TriggerBulletmanEnding_CR failed on its first step", error);
                }'; After='bool running = false;'; Expected=''}
)
foreach ($mutation in $mutations) {
    $sourcePath = Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerGunonDeathReplay.cs'
    $original = [IO.File]::ReadAllText($sourcePath)
    if (-not $original.Contains($mutation.Before)) { throw "Mutation target missing: $($mutation.Name)" }
    $mutant = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($mutant, $original.Replace($mutation.Before, $mutation.After))
    $mutantExe = Join-Path $run ($mutation.Name + '.exe')
    $sources = @($common | ForEach-Object { if ($_ -eq $sourcePath) { $mutant } else { $_ } })
    if ($mutation.Name -eq 'watchdog-advances-pending') {
        $driverPath = Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerBossNativePresentationDriver.cs'
        $driverMutant = Join-Path $run 'watchdog-advances-pending-driver.cs'
        [IO.File]::WriteAllText($driverMutant, [IO.File]::ReadAllText($driverPath).
            Replace('if (elapsed >= maximumSeconds)', 'if (false && elapsed >= maximumSeconds)').
            Replace('if (lastProgressElapsed >= stallSeconds)', 'if (false && lastProgressElapsed >= stallSeconds)'))
        $sources = @($sources | ForEach-Object { if ($_ -eq $driverPath) { $driverMutant } else { $_ } })
    }
    & $compiler -nologo -noconfig -codepage:65001 -langversion:5 "-out:$mutantExe" @references @sources
    if ($LASTEXITCODE -ne 0) { throw "Mutation compilation failed: $($mutation.Name)" }
    $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    if ($mutation.Name -eq 'client-flag-authority-lost') { $env:ETGM_TEST_NO_AUTH_GUARD = '1' }
    try {
        $testMode = if ($mutation.Name -eq 'watchdog-advances-pending') { 'pending-only' }
            elseif ($mutation.Name -eq 'legacy-six-second-cutoff') { 'old-six-second' } else { '' }
        if ($testMode) { $text = @(& $mutantExe $testMode 2>&1) -join "`n"; $code = $LASTEXITCODE }
        else { $text = @(& $mutantExe 2>&1) -join "`n"; $code = $LASTEXITCODE }
    } finally { Remove-Item Env:ETGM_TEST_NO_AUTH_GUARD -ErrorAction SilentlyContinue }
    $ErrorActionPreference = $old
    $text | Set-Content -LiteralPath (Join-Path $run ($mutation.Name + '.log'))
    if ($code -eq 0 -or ($mutation.Expected -and -not $text.Contains($mutation.Expected))) { throw "Mutation not detected: $($mutation.Name)" }
    Write-Output "MUTATION-REJECTED $($mutation.Name)"
}
@($common + $PSCommandPath) | ForEach-Object { Get-FileHash -LiteralPath $_ } | ConvertTo-Json |
    Set-Content -LiteralPath (Join-Path $run 'source-manifest.json')
[IO.File]::WriteAllText((Join-Path $run 'native-timing.json'),
    (@{source=$nativePath; sha256=(Get-FileHash -LiteralPath $nativePath).Hash; yields=$sequence} | ConvertTo-Json))
Write-Output "GUNON_REPLAY_INTEGRATION_EVIDENCE $run"
