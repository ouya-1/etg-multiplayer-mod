# Offline revival of the one game-free orphan: tests/TransactionCounterexamples.cs.
#
# Background: `tests/run_runtime_smoke.ps1` was deprecated on 2026-09-21 (see
# tests/runtime-smoke-status.md) because its runtime tests key the product peer table with
# IPEndPoint while it is Dictionary<PeerHandle, Peer>.  Its 31 sources are now compiled by
# nothing.  This script proves - and keeps proving - that ONE of them needs no Unity, no BepInEx,
# no deploy and no game launch: the Blank-transaction counterexamples plus the five product
# source files they exercise are plain .NET, so `csc` can compile them and a console Main can run
# the assertions directly.  That is the same shape as tests/ShotsVisibilityCounterexamples.cs.
#
# What it asserts (all offline):
#   1. the five product files stay Unity-free (no `using UnityEngine`) - the moment one of them
#      grows a Unity dependency this offline path dies, and that should be a loud, named failure
#      rather than a silent skip;
#   2. the counterexamples compile with `csc -langversion:5` and no game references at all;
#   3. every check inside them passes (the script's own red counters are 0).
$ErrorActionPreference = 'Stop'

$project = Split-Path -Parent $PSScriptRoot
$OutputDirectory = Join-Path $project ('build\next-round\orphan-counterexamples-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + [IO.Path]::DirectorySeparatorChar
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under build/next-round' }
New-Item -ItemType Directory -Force -Path $out | Out-Null

$productSources = @(
    'src\EtgMultiplayerProjectileTemplateKey.cs',
    'src\EtgMultiplayerTombstoneLedger.cs',
    'tests\fixtures\LegacyTombstoneBloomFilter.cs',
    'src\EtgMultiplayerSampleHistory.cs',
    'src\EtgMultiplayerTransactionLedger.cs')

$failed = $false
foreach ($source in $productSources) {
    $path = Join-Path $project $source
    if (-not (Test-Path $path)) { Write-Output ("ORPHAN-COUNTEREXAMPLES FAIL missing product source " + $source); $failed = $true; continue }
    $unity = Select-String -Path $path -Pattern 'using UnityEngine' -SimpleMatch -Quiet
    if ($unity) {
        Write-Output ("ORPHAN-COUNTEREXAMPLES RED " + $source + " now depends on UnityEngine; the offline revival of TransactionCounterexamples.cs is no longer valid (see tests/runtime-smoke-status.md)")
        $failed = $true
    }
}
if ($failed) { exit 1 }

# A console harness small enough to generate here; it owns the pass/fail counters so the exit code
# is derived from the assertions themselves, not from parsing text.
$harness = Join-Path $out 'OrphanProbeMain.cs'
$harnessText = @'
using System;
public static class OrphanProbeMain
{
    private static int passed;
    private static int failed;
    public static void Main()
    {
        TransactionCounterexamples.Run(Check);
        Console.WriteLine("ORPHAN-COUNTEREXAMPLES passed=" + passed + " failed=" + failed);
        Environment.Exit(failed == 0 ? 0 : 1);
    }
    private static void Check(string what, bool ok)
    {
        if (ok) { passed++; } else { failed++; Console.WriteLine("FAIL " + what); }
    }
}
'@
[IO.File]::WriteAllText($harness, $harnessText, (New-Object Text.UTF8Encoding($true)))

$sources = @($harness, (Join-Path $project 'tests\TransactionCounterexamples.cs'))
foreach ($source in $productSources) { $sources += (Join-Path $project $source) }
$ep = Join-Path $out 'OrphanCounterexamples.exe'
$compilerOutput = & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -langversion:5 -codepage:65001 `
    "-out:$ep" $sources 2>&1
$compileExit = $LASTEXITCODE
if ($compileExit -ne 0) {
    Write-Output 'ORPHAN-COUNTEREXAMPLES FAIL compile'
    $compilerOutput | ForEach-Object { Write-Output ('  ' + $_) }
    exit 1
}

$runOutput = & $ep
$runExit = $LASTEXITCODE
$runOutput | ForEach-Object { Write-Output $_ }
if ($runExit -ne 0) { Write-Output ('ORPHAN-COUNTEREXAMPLES FAIL assertions exit=' + $runExit); exit 1 }
Write-Output ('ORPHAN-COUNTEREXAMPLES OK ' + $out)
exit 0
