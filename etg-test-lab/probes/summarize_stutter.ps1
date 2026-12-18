param(
    # 四端 run 目录（`build/four-player/<runId>`）。
    [Parameter(Mandatory = $true)][string]$Run,
    # p95 超过它告警；超过它 + 60ms 直接判失败（默认 50ms 告警 / 110ms 失败）。
    [double]$WarnP95Ms = 50,
    [double]$FailP95Ms = 110,
    [string]$OutputPath = ''
)

# 每跑必看卡顿（用户重申 2026-09-20）：从四端各自 player.log 里读调制解调器周期写的
# `FRAME-STATS tag=… frames=… avgMs=… p95Ms=… maxMs=…`，输出逐端摘要并落 `stutter-summary.csv`。
# 这个脚本独立于 runner 的作用域，既能被 runner 调用，也能在事后对任意历史 run 手动补看。

$ErrorActionPreference = 'Stop'
$rows = @()
foreach ($role in @('A', 'B', 'C', 'D')) {
    $path = Join-Path $Run "$role\player.log"
    if (-not (Test-Path -LiteralPath $path)) { continue }
    $lines = @(Get-Content -LiteralPath $path -Encoding UTF8 |
        Where-Object { $_ -match 'FRAME-STATS tag=' })
    if ($lines.Count -eq 0) { Write-Output "STUTTER role=$role (no FRAME-STATS line; profiler channel missing)"; continue }
    $samples = @(
        foreach ($line in $lines) {
            $fields = @{}
            foreach ($token in ($line -split ' ')) {
                $kv = $token -split '=', 2
                if ($kv.Count -eq 2) { $fields[$kv[0]] = $kv[1] }
            }
            if ($fields['tag'] -ne $role -or -not $fields.ContainsKey('p95Ms')) { continue }
            [pscustomobject]@{
                frames = [int]$fields['frames']; avg = [double]$fields['avgMs']
                p95 = [double]$fields['p95Ms']; max = [double]$fields['maxMs']
            }
        }
    )
    if ($samples.Count -eq 0) { Write-Output "STUTTER role=$role (unparsable FRAME-STATS)"; continue }
    # Session resets can restart counters; overlapping windows cannot be combined into a global percentile.
    $latest = $samples[-1]
    $row = [pscustomobject]@{
        role = $role
        frames = $latest.frames
        avg = $latest.avg
        p95 = ($samples | Measure-Object -Property p95 -Maximum).Maximum
        max = ($samples | Measure-Object -Property max -Maximum).Maximum
        samples = $samples.Count
        latestP95 = $latest.p95
        latestMax = $latest.max
        scope = 'max-reported-windows;frames-and-avg-latest'
    }
    $rows += $row
    Write-Output ("STUTTER role={0} latestFrames={1} latestAvgMs={2} worstReportedP95Ms={3} peakReportedMaxMs={4} samples={5}" -f $row.role, $row.frames, $row.avg, $row.p95, $row.max, $row.samples)
}
if ($rows.Count -eq 0) { Write-Output 'STUTTER (no per-end frame stats found)'; return }

$out = if ($OutputPath -ne '') { $OutputPath } else { Join-Path $Run 'stutter-summary.csv' }
$rows | Export-Csv -LiteralPath $out -NoTypeInformation -Encoding UTF8
$worstP95 = ($rows | Measure-Object -Property p95 -Maximum).Maximum
$worstMax = ($rows | Measure-Object -Property max -Maximum).Maximum
Write-Output ("STUTTER-SUMMARY worstReportedWindowP95Ms={0} peakReportedMaxMs={1} file={2}" -f $worstP95, $worstMax, $out)
if ($worstP95 -gt $FailP95Ms) { throw ("Stutter ceiling exceeded: worst p95 = $worstP95 ms (limit $FailP95Ms)") }
if ($worstP95 -gt $WarnP95Ms) { Write-Warning ("Stutter noticed: worst p95 = $worstP95 ms (worst single frame $worstMax ms)") }
