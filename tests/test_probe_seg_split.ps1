# tests/test_probe_seg_split.ps1  (#272 离线门; 不启动游戏、不跑 native、不写产品 DLL)
# 断言：归因臂默认关时零行为 + 结构合规（C1-C6 关键点）+ 4 个 tests 文件可编译（csc -langversion:5）。
# 用法：pwsh -NoProfile -File tests/test_probe_seg_split.ps1 [-SkipCompile]
[CmdletBinding()]
param(
    [switch]$SkipCompile,
    [string]$ProbePath = (Join-Path $PSScriptRoot 'RealPlayProbe.cs'),
    [string]$LedgerPath = (Join-Path $PSScriptRoot 'RealPlayFrameLedger.cs'),
    [string]$SweepPath = (Join-Path $PSScriptRoot 'RealPlayMethodAllocSweep.cs'),
    [string]$CoroPath = (Join-Path $PSScriptRoot 'RealPlayCoroAllocSweep.cs'),
    [string]$RunnerPath = (Join-Path $PSScriptRoot 'run_real_play_probe.ps1'),
    [string]$ProductPath = (Join-Path (Split-Path $PSScriptRoot -Parent) 'build\EtgMultiplayerMod.dll')
)
$ErrorActionPreference = 'Stop'
$checks = 0
function Check([bool]$ok, [string]$what) {
    if (-not $ok) { throw ("FAIL: " + $what) }
    $script:checks++
}
function Read-Text([string]$p) {
    if (-not (Test-Path -LiteralPath $p)) { throw ("missing file: " + $p) }
    return [IO.File]::ReadAllText($p)
}
function Balance([string]$text) {
    return ([regex]::Matches($text, '\{')).Count -eq ([regex]::Matches($text, '\}')).Count
}

$probe = Read-Text $ProbePath
$ledger = Read-Text $LedgerPath
$sweep = Read-Text $SweepPath
$coro = Read-Text $CoroPath

Check ($probe.Contains('ETGM_PROBE_FRAME_LEDGER')) 'probe parses ETGM_PROBE_FRAME_LEDGER'
Check ($probe.Contains('if (probeLedger)') -and $probe.Contains('RealPlayFrameLedger.Install(output)')) 'ledger Install only under gate'
Check ($probe.Contains('AddComponent<FrameLedgerFirst>()') -and $probe.Contains('AddComponent<FrameLedgerLast>()')) 'ledger markers added under gate'
Check ($probe.Contains('if (probeLedger) probeChunkHeap[index] = GC.GetTotalMemory(false);')) 'ChunkStamp heap stamp gated'
Check ($probe.Contains('if (probeChunks) probeChunkAt[index] = System.Diagnostics.Stopwatch.GetTimestamp();')) 'ChunkStamp keeps HEAD timing line'
Check ($sweep.Contains('ETGM_PROBE_METHOD_ALLOC') -and $sweep.Contains('if (!On) return;')) 'sweep gated by its own flag'
Check ($coro.Contains('ETGM_PROBE_CORO_ALLOC') -and $coro.Contains('if (!On) return;')) 'coro gated by its own flag'

foreach ($n in @('U0h','U1h','Rh','L0h','P0h','P1h','L1h','tU0','tA','tU1','tR','tL0','tP0','tP1','tB','tL1')) {
    Check ($ledger.Contains($n)) ("C1 anchor name present: " + $n)
}
Check ($ledger.Contains('capAtLateFirst')) 'dual read cap sample present'
Check (-not $ledger.Contains('U0 <= A <= U1')) 'no mixed heap/time chain assertion'

Check ($ledger.Contains('probeInPostUpd')) 'probeInPostUpd recorded (C2)'
Check ($ledger.Contains('tP0 >= ta && tP0 <= tb')) 'probeInPostUpd computed from times (C2)'
Check ($ledger.Contains('ResidualLimit = 4096')) 'residual limit 4096B (J5a)'
Check ($ledger.Contains('anchorsAlive')) 'anchor-alive invalid path present (C2)'

Check ($ledger.Contains('j5aKB')) 'CSV carries j5a (C3)'
Check ($ledger.Contains('j5bPct')) 'window line carries j5b (C3)'
Check ($ledger.Contains('CONSTANT-STEP') -and $ledger.Contains('ACCOUNTING-QUANTIZED')) 'J8 dual-step gating present'

Check ($ledger.Contains('FinalizePrevious')) 'previous-frame finalize present (C6)'
Check ($ledger.Contains('ReadPluginLong("allocMarkD")')) 'reads allocMarkD long value (C6)'
Check ($ledger.Contains('ReadPluginLong("allocMarkLate")')) 'reads allocMarkLate long value (C6)'
Check ($probe.Contains('internal static long ReadPluginLong')) 'probe exposes ReadPluginLong (C6)'

Check ($sweep.Contains('Wave("open")')) 'wave open present (C4)'
Check ($sweep.Contains('Wave("boss-room")')) 'wave boss-room present (C4)'
Check ($sweep.Contains('floor-change')) 'wave floor-change present (C4)'
Check ($sweep.Contains('PROBE-METHOD-ALLOC wave=')) 'per-wave install counter line (C4)'
Check ($sweep.Contains('ExpectedListReport')) 'expected list report present (C5)'
Check ($sweep.Contains('PlayParticleSystemDuringBossIntro')) 'half1 must-have type listed (C5)'
Check ($coro.Contains('PatchOwner')) 'coro patches owner state machines (C5/T2coro)'
Check ($probe.Contains('RealPlayCoroAllocSweep.Install()')) 'coro arm installs from probe (T2coro)'
Check ($probe.Contains('RealPlayCoroAllocSweep.Receipt()')) 'coro receipt emitted on close (T2coro)'
Check ($sweep.Contains('GameManager.Instance.AllPlayers')) 'players enumerated for coro owners (T2coro)'

$runnerText = Read-Text $RunnerPath
foreach ($n in @('RealPlayFrameLedger.cs','RealPlayMethodAllocSweep.cs','RealPlayCoroAllocSweep.cs')) {
    Check (([regex]::Matches($runnerText, [regex]::Escape($n))).Count -ge 2) ("runner manifests include " + $n)
}
Check (Balance $ledger) 'ledger braces balanced'
Check (Balance $sweep) 'sweep braces balanced'
Check (Balance $coro) 'coro braces balanced'

Write-Host ("PASS static checks=" + $checks)

if (-not $SkipCompile) {
    $game = 'G:\SteamLibrary\steamapps\common\Enter the Gungeon'
    $managed = Join-Path $game 'EtG_Data\Managed'
    $bepCore = Join-Path $game 'BepInEx\core'
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    Check (Test-Path -LiteralPath $csc) 'csc exists'
    $version = (& $csc 2>&1 | Select-Object -First 1)
    Write-Host ("csc: " + $version)

    $runner = Read-Text $RunnerPath
    $dollar = [char]36
    $start = $runner.IndexOf($dollar + "fixture = Join-Path " + $dollar + "run 'RealPlayProbe.dll'")
    Check ($start -ge 0) 'runner fixture compile block located'
    $end = $runner.IndexOf('@refs', $start)
    Check ($end -gt $start) 'runner fixture compile block terminated'
    foreach ($n in @('RealPlayFrameLedger.cs','RealPlayMethodAllocSweep.cs','RealPlayCoroAllocSweep.cs')) {
        Check (([regex]::Matches($runner, [regex]::Escape($n))).Count -ge 2) ("runner manifests include " + $n)
    }
    $block = $runner.Substring($start, $end - $start)
    $names = [regex]::Matches($block, "([A-Za-z0-9_]+)\.cs") |
        ForEach-Object { $_.Groups[1].Value + '.cs' } | Select-Object -Unique
    $files = @()
    foreach ($n in $names) {
        $p = Join-Path $PSScriptRoot $n
        if (Test-Path -LiteralPath $p) { $files += $p }
    }
    foreach ($extra in @($LedgerPath, $SweepPath, $CoroPath)) { $files += $extra }
    # 与 runner 一致：TestDesktopGuard.cs 截断到 FourPlayerScenario 之前再编译（runner 的 $guard）
    $guardSource = Join-Path $PSScriptRoot 'TestDesktopGuard.cs'
    Check (Test-Path -LiteralPath $guardSource) 'TestDesktopGuard.cs present'
    $guardText = [IO.File]::ReadAllText($guardSource)
    $cut = $guardText.IndexOf('public sealed partial class FourPlayerScenario')
    Check ($cut -gt 0) 'TestDesktopGuard truncation marker found'
    $guardTemp = Join-Path ([IO.Path]::GetTempPath()) ('probe-segsplit-guard-' + [guid]::NewGuid().ToString('N') + '.cs')
    [IO.File]::WriteAllText($guardTemp, $guardText.Substring(0, $cut))
    $files += $guardTemp
    $files = @($files | Select-Object -Unique)
    Check ($files.Count -ge 80) ("fixture source list mirrored (" + $files.Count + " files)")

    $refs = @()
    foreach ($d in @($managed, $bepCore)) {
        if (-not (Test-Path -LiteralPath $d)) { continue }
        foreach ($dll in (Get-ChildItem -LiteralPath $d -Filter *.dll)) {
            if ($dll.Name -ieq '0Harmony20.dll') { continue }
            $refs += ("-r:" + $dll.FullName)
        }
    }
    Check (Test-Path -LiteralPath $ProductPath) 'product reference present for compile-only'
    Write-Host ("product reference: " + $ProductPath + " sha256=" + (Get-FileHash -LiteralPath $ProductPath).Hash)
    $refs += ("-r:" + (Resolve-Path -LiteralPath $ProductPath).Path)
    Check ($refs.Count -ge 20) ("references collected (" + $refs.Count + ")")

    $out = Join-Path ([IO.Path]::GetTempPath()) ('probe-segsplit-' + [guid]::NewGuid().ToString('N') + '.dll')
    & $csc -nologo -noconfig -nostdlib+ -codepage:65001 -langversion:5 -target:library ("-out:" + $out) @refs @files
    $code = $LASTEXITCODE
    Write-Host ("compile-only exit=" + $code + " out=" + $out)
    if ($code -ne 0) { throw 'FAIL: compile-only returned non-zero' }
    Check (Test-Path -LiteralPath $out) 'compile-only produced an assembly'
    Remove-Item -LiteralPath $out -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $guardTemp -Force -ErrorAction SilentlyContinue
}
Write-Host 'PASS probe seg-split gate'
