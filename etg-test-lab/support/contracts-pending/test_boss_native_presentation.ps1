#Requires -Version 7.0
param([string]$Out = '')
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$project = (Join-Path $PSScriptRoot '../../..')
$run = if ($Out) { [IO.Path]::GetFullPath($Out) } else {
    Join-Path $project ('build\boss-native-presentation-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
if (Test-Path -LiteralPath $run) { throw 'Out must be fresh.' }
$null = New-Item -ItemType Directory -Path $run
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$driver = Resolve-EtgmSrc $project 'EtgMultiplayerBossNativePresentationDriver.cs'
$scheduler = Resolve-EtgmSrc $project 'EtgMultiplayerBossNativePresentationScheduler.cs'
$test = Join-Path $PSScriptRoot '../../offline/World/BossNativePresentationDriverTests.cs'
$stubs = Join-Path $run 'WaitForSecondsStub.cs'
[IO.File]::WriteAllText($stubs, 'namespace UnityEngine { public sealed class WaitForSeconds { public WaitForSeconds(float seconds) { Seconds = seconds; } public float Seconds; } }')
$exe = Join-Path $run 'BossNativePresentationDriverTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $driver $scheduler $test $stubs
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_FAILED(BossNativePresentationDriverTests)' }
& $exe | Tee-Object -FilePath (Join-Path $run 'driver.log')
if ($LASTEXITCODE -ne 0) { throw 'DRIVER_REGRESSION_FAILED' }

$mutations = @(
    @{Name='no-progress-refresh'; Before='lastProgressElapsed = 0f;'; After=''; Expected='FAIL '},
    @{Name='complete-on-first-yield'; Before='current = scheduler.Current;'; After='return Finish(Exit.Completed);'; Expected='FAIL '},
    @{Name='scaled-stall-disabled'; Before='if (lastProgressElapsed >= stallSeconds)'; After='if (false && lastProgressElapsed >= stallSeconds)'; Expected='FAIL unscaled stall remains live'},
    @{Name='no-overall-bound'; Before='if (elapsed >= maximumSeconds)'; After='if (false && elapsed >= maximumSeconds)'; Expected='FAIL surface progress cannot defeat overall bound'},
    @{Name='frozen-wait-not-exempt'; Before='if (!(current is UnityEngine.WaitForSeconds) || !ScaledWaitSuspended())'; After='if (true)'; Expected='FAIL independent monitor permits frozen scaled wait'},
    @{Name='monitor-advances-pending-wait'; Before='if (!allowAdvance) return true;'; After=''; Expected='FAIL monitor never advances a pending native wait'},
    @{Name='abort-not-terminal'; Before='if (!finished) Finish(Exit.Aborted);'; After=''; Expected='FAIL abort is idempotent'},
    # Reviewer finding: ScaledWaitSuspended() performs the Finish itself, so without an explicit
    # finished check the enclosing Tick answered "still running" for one frame after the failure.
    @{Name='failed-scale-reports-running'; Before='if (finished) return false;'; After=''; Expected='FAIL NaN time scale fails in the same tick it is observed'},
    @{Name='unadvanced-tick-counts-as-progress'; Before='if (scheduler.AdvanceCalls != advancesBefore)'; After='if (true)'; Expected='FAIL '}
)
foreach ($mutation in $mutations) {
    $original = [IO.File]::ReadAllText($driver)
    if (-not $original.Contains($mutation.Before)) { throw "Mutation target missing: $($mutation.Name)" }
    $mutant = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($mutant, $original.Replace($mutation.Before, $mutation.After))
    $mutantExe = Join-Path $run ($mutation.Name + '.exe')
    & $compiler -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $scheduler $test $stubs
    if ($LASTEXITCODE -ne 0) { throw "Mutation compilation failed: $($mutation.Name)" }
    $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    $text = @(& $mutantExe 2>&1) -join "`n"; $code = $LASTEXITCODE
    $ErrorActionPreference = $old
    $text | Set-Content -LiteralPath (Join-Path $run ($mutation.Name + '.log'))
    if ($code -eq 0 -or -not $text.Contains($mutation.Expected)) { throw "Mutation not detected: $($mutation.Name)" }
    Write-Output "MUTATION-REJECTED $($mutation.Name)"
}
@($driver,$scheduler,$test,$PSCommandPath,$stubs) | ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json')
Write-Output "BOSS_NATIVE_PRESENTATION_EVIDENCE $run"
