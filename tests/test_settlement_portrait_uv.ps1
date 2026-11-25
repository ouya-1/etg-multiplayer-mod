param([string]$SourceDirectory = '', [string]$OutputDirectory = '', [string]$ScoreboardRevision = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$run = New-OfflineFixture $OutputDirectory 'etgm-settlement-portrait-uv-'
$result = [ordered]@{ status = 'blocked'; sourceDirectory = $sourceRoot; scoreboardRevision = $ScoreboardRevision; runs = $run.Runs
    boundary = 'Actual atlas/body resolvers, portrait capture, native portrait lookup, RowStatsOf and DrawCardPortrait. Native object/resource availability, Wiki priority, GUI texture draw and row data are boundary stubs. No Unity rendering, real resources, rotated atlas pixel validation or network/settlement timing execution.' }
$failure = $null
try {
    $source = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerScoreboard.cs'))
    if ($ScoreboardRevision) {
        $source = (git -C (Split-Path -Parent $sourceRoot) show "${ScoreboardRevision}:src/EtgMultiplayerScoreboard.cs") -join "`n"
        if ($LASTEXITCODE -ne 0) { throw 'Cannot read scoreboard revision.' }
    }
    $members = [Collections.Generic.List[string]]::new()
    foreach ($name in @('NativeWinPortraitName', 'NativePortraitName', 'ResolveNativePortraits', 'TryMakePortrait',
        'CaptureSettlementPortraits', 'TryResolveBodyPortrait', 'DrawCardPortrait', 'TryResolveAtlasSprite', 'RowStatsOf')) {
        $matches = [regex]::Matches($source, '(?ms)^        private [^\r\n]+\b' + $name + '\([^\r\n]*\)\r?\n        \{.*?^        \}')
        if ($matches.Count -ne 1) { throw "Product method extraction failed: $name" }
        $members.Add($matches[0].Value)
    }
    $slice = Join-Path $run.Scratch 'SettlementPortraitProduct.cs'
    [IO.File]::WriteAllText($slice, "using System; using System.Collections.Generic; using System.Globalization; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {" + ($members -join "`n") + '} }')
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path $run.Scratch 'SettlementPortraitUvTests.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler @('-nologo', '-noconfig', '-codepage:65001', '-langversion:5',
        '-target:exe', ('-out:' + $exe), $slice, (Join-Path $PSScriptRoot 'SettlementPortraitUvTests.cs')) 'compile'
    if ($compile.ExitCode -ne 0) { throw 'Portrait UV regression compilation failed.' }
    $result.status = 'failed'
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    Write-Output $test.Text
    if ($test.ExitCode -ne 0 -or $test.Text -notmatch 'SETTLEMENT_PORTRAIT_UV checks=16 failures=0') { throw 'Portrait UV regression failed.' }
    $result.status = 'passed'
} catch {
    $failure = $_
    $result.error = $_.Exception.Message
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'passed' }
    catch { $result.cleanup = 'blocked'; $result.cleanupReason = $_.Exception.Message; if ($null -eq $failure) { $failure = $_ } }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8
}
if ($null -ne $failure) { Write-Error $failure; exit 1 }
