param(
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [Parameter(Mandatory)][string]$GameRoot,
    [string]$OutputDirectory = '',
    [string]$SourceRevision = '',
    [switch]$ExpectRegression
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-boss-music-lifecycle-'
$result = [ordered]@{
    issue = 1682; status = 'blocked'; sourceRoot = $SourceRoot; sourceRevision = $SourceRevision
    expectRegression = [bool]$ExpectRegression
    runs = $run.Runs; nativeUnityExecution = $false; windowUsed = $false
    boundary = 'Complete BossMusic and BossMusicWire production files, actual GunSoulRoomShouldReset, and verbatim decompiled HealthHaver.EndBossState. Room reset/re-entry, native controller, and transport are modeled; no native coroutine, Harmony installation, Unity or Wwise execution.'
}
$failure = $null
try {
    foreach ($name in @('EtgMultiplayerBossMusic.cs', 'EtgMultiplayerBossMusicWire.cs')) {
        $text = if ($SourceRevision) {
            $content = & git -C $SourceRoot show "${SourceRevision}:src/$name"
            if ($LASTEXITCODE -ne 0) { throw "Cannot read $SourceRevision/$name" }
            $content -join "`n"
        } else { [IO.File]::ReadAllText((Join-Path $SourceRoot "src/$name")) }
        [IO.File]::WriteAllText((Join-Path $run.Scratch $name), $text)
    }
    $gunSoulPath = Join-Path $SourceRoot 'src/EtgMultiplayerGunSoulWorld.cs'
    $gunSoulText = if ($SourceRevision) {
        $content = & git -C $SourceRoot show "${SourceRevision}:src/EtgMultiplayerGunSoulWorld.cs"
        if ($LASTEXITCODE -ne 0) { throw "Cannot read $SourceRevision/EtgMultiplayerGunSoulWorld.cs" }
        $content -join "`n"
    } else { [IO.File]::ReadAllText($gunSoulPath) }
    $gunSoulMethod = [regex]::Matches($gunSoulText,
        '(?ms)^        public static bool GunSoulRoomShouldReset\(RoomHandler room\)\r?\n        \{.*?^        \}')
    if ($gunSoulMethod.Count -ne 1) { throw 'GunSoulRoomShouldReset product method not unique.' }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'GunSoulRoomShouldReset.cs'),
        "using System; using System.Collections.Generic; using System.Reflection; using Dungeonator; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
        $gunSoulMethod[0].Value + "`n} }`n")
    $result.gunSoulPredicateSource = $gunSoulPath
    $nativePath = Join-Path $GameRoot 'multiplayer_mod/decompiled/HealthHaver.cs'
    $native = [regex]::Matches([IO.File]::ReadAllText($nativePath), '(?ms)^\tpublic void EndBossState\(bool triggerKillCam\)\r?\n\t\{.*?^\t\}')
    if ($native.Count -ne 1) { throw 'Native EndBossState method not unique.' }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'NativeEndBossState.cs'),
        "using System.Collections.Generic; using Dungeonator; public partial class HealthHaver {`n" + $native[0].Value + "`n}")
    $result.nativeSource = $nativePath
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path $run.Scratch 'BossMusicLifecycleTests.exe'
    $sources = @((Join-Path $run.Scratch 'EtgMultiplayerBossMusic.cs'),
        (Join-Path $run.Scratch 'EtgMultiplayerBossMusicWire.cs'),
        (Join-Path $run.Scratch 'NativeEndBossState.cs'),
        (Join-Path $run.Scratch 'GunSoulRoomShouldReset.cs'),
        (Join-Path $PSScriptRoot 'BossMusicLifecycleTests.cs'))
    $compile = Invoke-OfflineFixtureProcess $run $compiler (@('-nologo', '-noconfig', '-utf8output',
        '-codepage:65001', '-langversion:5', '-target:exe', "-out:$exe",
        ('-r:' + (Join-Path (Split-Path -Parent $compiler) 'System.dll')),
        ('-r:' + (Join-Path (Split-Path -Parent $compiler) 'System.Core.dll'))) + $sources) 'compile'
    if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'Music lifecycle compilation failed.' }
    $result.status = 'failed'
    # Keep the frozen victory-only negative control separate from later scope cases.
    $testArgs = if ($ExpectRegression) { @('--victory-only') } else { @() }
    $test = Invoke-OfflineFixtureProcess $run $exe $testArgs 'test'
    Write-Output $test.Text
    $result.failedCases = @([regex]::Matches($test.Text, '(?m)^FAIL ([^ ]+)') | ForEach-Object { $_.Groups[1].Value })
    if ($ExpectRegression) {
        $expected = @('dropped', 'same-pump', 'loading' | ForEach-Object {
            "FAIL reset-refight-victory-$_ :: victory-only terminal change suppressed after $_"
        })
        $actual = @($test.Text -split '\r?\n' | Where-Object { $_.StartsWith('FAIL ') })
        if ($test.ExitCode -ne 1 -or ($actual -join '|') -cne ($expected -join '|')) {
            throw 'Baseline did not reproduce only the named victory-ending regression.'
        }
        $result.status = 'expected-regression'
    } else {
        if ($test.ExitCode -ne 0) { throw 'Music lifecycle regression failed.' }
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
