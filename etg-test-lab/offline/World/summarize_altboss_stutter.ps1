# Altboss stutter summary + gates.  Single owner of the gates the `altboss` scenario of
# run_four_player.ps1 needs (the runner only calls this script; it no longer gates inline):
#   * every end's per-end frame table must exist, be non-vacuous and carry the same boss key,
#   * p95 <= $WarnP95Ms and died=1 on every end (but `died=0` with `peers=0` is *invalid measurement*,
#     not a death verdict: the end was alone when the boss died - see ALT-BOSS-STUTTER-SESSION-LOST),
#   * a non-host end may not sit more than $ContrastMs / more than 2x the host's (slot 0) p95.
# maxMs is reported, never gated (spikes are not rates; the p95 gates above own the tail): it goes to
# one ALT-BOSS-STUTTER-OUTLINE line and to ONE `<Run>/gate-accounting.tsv` row.
#
# The consolidated table `<Run>/altboss-stutter.tsv` is written even for a red run, because the user
# requirement is "the stutter numbers must land on disk, not only in the log".
#
# Input (written by the fixture; one data row per file):
#   <Run>/<role>/altboss-stutter.tsv  ->  role slot key frames avgMs p50Ms p95Ms p99Ms maxMs over33 died [peers] [remotes]
# Additional TRAILING columns are tolerated (the fixture may append more); only the columns named in
# $requiredColumns are read.
#
# Run:  powershell -NoProfile -ExecutionPolicy Bypass -File etg-test-lab/offline/World/summarize_altboss_stutter.ps1 -Run build/four-player/<runId>
# Exit: 0 when every gate holds; 1 when at least one named gate fired.  Every gate is evaluated, so one
#       red run names every gate that fired instead of only the first one.
param(
    # Four-end run directory (`build/four-player/<runId>`).
    [Parameter(Mandatory = $true)][string]$Run,
    [string[]]$Roles = @('A', 'B', 'C', 'D'),
    # A frame time above this at p95 fails that end (the runner's altboss branch used 50 ms).
    [double]$WarnP95Ms = 50,
    # How much worse than the host (slot 0) a non-host end's p95 may be (archived baseline +6.2~8.3 ms).
    [double]$ContrastMs = 10
)

$ErrorActionPreference = 'Stop'
$tab = [string][char]9
$bomUtf8 = New-Object System.Text.UTF8Encoding($true)

# The ONLY throw: a run directory that does not exist is unusable input, not a gate verdict.  Every
# gate below prints its own named line instead of throwing.
if (-not (Test-Path -LiteralPath $Run -PathType Container)) {
    throw ('The alternate-boss run directory does not exist: ' + $Run)
}

# Readings are printed and written with the invariant culture and at most 3 decimals, so the same run
# reads the same on any machine locale.
function Format-Reading([double]$value) {
    return $value.ToString('0.###', [Globalization.CultureInfo]::InvariantCulture)
}

function Convert-ToDouble([string]$text, [double]$fallback) {
    $parsed = 0.0
    if ([double]::TryParse(([string]$text).Trim(), [Globalization.NumberStyles]::Float,
            [Globalization.CultureInfo]::InvariantCulture, [ref]$parsed)) { return $parsed }
    return $fallback
}

function Convert-ToInt([string]$text, [int]$fallback) {
    $parsed = 0
    if ([int]::TryParse(([string]$text).Trim(), [ref]$parsed)) { return $parsed }
    return $fallback
}

$requiredColumns = @('slot', 'key', 'frames', 'avgMs', 'p50Ms', 'p95Ms', 'p99Ms', 'maxMs', 'over33', 'died')

# Hand-rolled `\t` split instead of Import-Csv: additional TRAILING columns must be tolerated, and a
# missing file / unreadable file / empty table all come back as $null so the caller can say NOT-RUN.
function Read-StutterTable([string]$path) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return $null }
    try { $lines = @(Get-Content -LiteralPath $path -Encoding UTF8) }
    catch { return $null }
    if ($lines.Count -lt 2) { return $null }
    $header = @(($lines[0] -split $tab) | ForEach-Object { $_.Trim() })
    foreach ($name in $requiredColumns) {
        if ($header -notcontains $name) { return $null }
    }
    $rows = New-Object System.Collections.Generic.List[object]
    for ($index = 1; $index -lt $lines.Count; $index++) {
        $line = ([string]$lines[$index]).Trim()
        if ($line.Length -eq 0) { continue }
        $fields = @($line -split $tab)
        $map = @{}
        for ($column = 0; $column -lt $header.Count; $column++) {
            if ($column -lt $fields.Count) { $map[$header[$column]] = $fields[$column] }
            else { $map[$header[$column]] = '' }
        }
        $rows.Add([pscustomobject]@{ Field = $map })
    }
    if ($rows.Count -eq 0) { return $null }
    # The fixture writes exactly one data row per file; the first one is this end's row.
    return $rows
}

$observed = New-Object System.Collections.Generic.List[object]
$missing = New-Object System.Collections.Generic.List[string]
foreach ($role in $Roles) {
    $path = Join-Path $Run (Join-Path $role 'altboss-stutter.tsv')
    $rows = Read-StutterTable $path
    if ($null -eq $rows) { $missing.Add($role); continue }
    $row = @($rows)[0]
    $observed.Add([pscustomobject]@{
        role     = $role
        slot     = (Convert-ToInt $row.Field['slot'] ([int]-1))
        key      = ([string]$row.Field['key']).Trim()
        frames   = (Convert-ToInt $row.Field['frames'] 0)
        avgMs    = (Convert-ToDouble $row.Field['avgMs'] 0)
        p50Ms    = (Convert-ToDouble $row.Field['p50Ms'] 0)
        p95Ms    = (Convert-ToDouble $row.Field['p95Ms'] 0)
        p99Ms    = (Convert-ToDouble $row.Field['p99Ms'] 0)
        maxMs    = (Convert-ToDouble $row.Field['maxMs'] 0)
        over33   = (Convert-ToInt $row.Field['over33'] 0)
        died     = (Convert-ToInt $row.Field['died'] 0)
        diedText = ([string]$row.Field['died']).Trim()
        # 第 14 轮：尾部会话列（老产物没有 ⇒ -1 = 未知 ⇒ 保持原来的判定；0 = 这一端孤身一人）。
        peers     = (Convert-ToInt $row.Field['peers'] -1)
        remotes   = (Convert-ToInt $row.Field['remotes'] -1)
        peersText = if ($row.Field.ContainsKey('peers')) { ([string]$row.Field['peers']).Trim() } else { 'unknown' }
        dP95Ms   = $null
        p95Ratio = $null
    })
}

# The host is slot 0, whatever role letter it wears.  Without a host row there is no baseline, so the
# contrast cells stay empty and the contrast gate cannot fire (NOT-RUN already names the missing end).
$hostRow = $null
foreach ($entry in $observed) {
    if ($entry.slot -eq 0) { $hostRow = $entry; break }
}
if ($null -ne $hostRow) {
    foreach ($entry in $observed) {
        if ($entry.slot -eq 0) { continue }
        $entry.dP95Ms = $entry.p95Ms - $hostRow.p95Ms
        if ($hostRow.p95Ms -gt 0) { $entry.p95Ratio = $entry.p95Ms / $hostRow.p95Ms }
    }
}

$tableLines = New-Object System.Collections.Generic.List[string]
$tableLines.Add((@('role', 'slot', 'key', 'frames', 'avgMs', 'p50Ms', 'p95Ms', 'p99Ms', 'maxMs', 'over33',
            'died', 'dP95VsHostMs', 'p95VsHostRatio') -join $tab))
# The host line stops at the empty dP95 cell (there is no host-vs-host contrast to report).
$rowFormat = 'ALT-BOSS-STUTTER-ROW role={0} slot={1} key={2} frames={3} avgMs={4} p50Ms={5} p95Ms={6} ' +
    'p99Ms={7} maxMs={8} over33={9} died={10}'
foreach ($entry in $observed) {
    $dText = ''
    $rText = ''
    if ($null -ne $entry.dP95Ms) { $dText = Format-Reading $entry.dP95Ms }
    if ($null -ne $entry.p95Ratio) { $rText = Format-Reading $entry.p95Ratio }
    $rowLine = $rowFormat -f `
        $entry.role, $entry.slot, $entry.key, $entry.frames, (Format-Reading $entry.avgMs), (Format-Reading $entry.p50Ms), `
        (Format-Reading $entry.p95Ms), (Format-Reading $entry.p99Ms), (Format-Reading $entry.maxMs), $entry.over33, `
        $entry.diedText
    if ($entry.slot -eq 0) { Write-Output ($rowLine + ' dP95VsHostMs=') }
    else { Write-Output ($rowLine + ' dP95VsHostMs=' + $dText + ' ratio=' + $rText) }
    $tableLines.Add((@($entry.role, $entry.slot, $entry.key, $entry.frames, (Format-Reading $entry.avgMs),
                (Format-Reading $entry.p50Ms), (Format-Reading $entry.p95Ms), (Format-Reading $entry.p99Ms),
                (Format-Reading $entry.maxMs), $entry.over33, $entry.died, $dText, $rText) -join $tab))
}

# The consolidated table is the artefact the user's "numbers must land on disk" requirement asks for,
# so it is written even when a gate below is red (the per-end rows are the raw input and stay put).
$consolidatedPath = Join-Path $Run 'altboss-stutter.tsv'
[IO.File]::WriteAllLines($consolidatedPath, $tableLines.ToArray(), $bomUtf8)

$worstP95 = 0.0
$worstMax = 0.0
$worstD = 0.0
foreach ($entry in $observed) {
    if ($entry.p95Ms -gt $worstP95) { $worstP95 = $entry.p95Ms }
    if ($entry.maxMs -gt $worstMax) { $worstMax = $entry.maxMs }
    if ($null -ne $entry.dP95Ms -and $entry.dP95Ms -gt $worstD) { $worstD = $entry.dP95Ms }
}
Write-Output ("ALT-BOSS-STUTTER-SUMMARY rows={0} worstP95Ms={1} worstMaxMs={2} worstDP95Ms={3} file=altboss-stutter.tsv" -f `
    $observed.Count, (Format-Reading $worstP95), (Format-Reading $worstMax), (Format-Reading $worstD))

# Every gate is evaluated before any verdict is printed, so a red run names every gate that fired.
$failures = New-Object System.Collections.Generic.List[string]
$sessionLost = New-Object System.Collections.Generic.List[string]
foreach ($role in $missing) {
    $failures.Add('ALT-BOSS-STUTTER-NOT-RUN role=' + $role + ' (no per-end frame table; the profile did not write it)')
}
if ($observed.Count -gt 0) {
    $keys = @($observed | ForEach-Object { $_.key } | Sort-Object -Unique)
    if ($keys.Count -ne 1) { $failures.Add('ALT-BOSS-STUTTER-KEY-FAIL keys=' + ($keys -join ',')) }
}
foreach ($entry in $observed) {
    if ($entry.frames -lt 600) {
        $failures.Add('ALT-BOSS-STUTTER-VACUOUS role=' + $entry.role + ' frames=' + $entry.frames)
    }
    if ($entry.p95Ms -gt $WarnP95Ms) {
        $failures.Add('ALT-BOSS-STUTTER-P95-FAIL role=' + $entry.role + ' p95Ms=' + (Format-Reading $entry.p95Ms))
    }
    if ($entry.died -ne 1) {
        if ($entry.peers -eq 0) {
            # 第 14 轮实测（20260921-022838-915 的 B）：`died=0` 且 `connections=0 remotes=0 ghosts=0`
            # （world 还 `paused=True`）⇒ 这一端**孤身一人**，这一格是**无效测量**，不是"Boss 没死"。
            # 会话丢失本身仍由 runner 的 `FOUR-PLAYER-ROLE-FAIL` / `FOUR-PLAYER-SESSION-EVIDENCE` 记红留证，
            # 所以这里只**具名**记一条 accounting 读数，绝不静默、也不冒充产品结论。
            # 注：PS 5.1 **不允许把方法调用的实参表跨行拆开**（实测 8 个 ParseFile 错误），所以下面两条
            # `.Add(...)` 各自写成一行——这是本文件的书写约束，不是风格偏好。
            $sessionLost.Add('ALT-BOSS-STUTTER-SESSION-LOST role=' + $entry.role + ' died=' + $entry.diedText + ' peers=0 remotes=' + $entry.remotes + ' (this end was alone when the boss died, so its death reading is invalid; the session loss itself is reported by FOUR-PLAYER-SESSION-EVIDENCE)')
        }
        else {
            $failures.Add('ALT-BOSS-STUTTER-DEATH-FAIL role=' + $entry.role + ' died=' + $entry.diedText + ' peers=' + $entry.peersText + ' (connected, and the boss is still alive on this end)')
        }
    }
    if ($entry.slot -eq 0 -or $null -eq $entry.dP95Ms) { continue }
    $overContrast = ($entry.dP95Ms -gt $ContrastMs)
    if ($null -ne $entry.p95Ratio -and $entry.p95Ratio -gt 2) { $overContrast = $true }
    if ($overContrast) {
        $ratioText = ''
        if ($null -ne $entry.p95Ratio) { $ratioText = Format-Reading $entry.p95Ratio }
        $failures.Add('ALT-BOSS-STUTTER-CONTRAST-FAIL role=' + $entry.role + ' dP95VsHostMs=' +
            (Format-Reading $entry.dP95Ms) + ' ratio=' + $ratioText)
    }
}

# Every gate that fired is named before the maxMs reading, so a red run reads top-down: rows, summary,
# reasons, the never-gated outline, verdict.  The gates themselves were all evaluated above.
foreach ($line in $failures) { Write-Output $line }
# 具名、**不判红**（理由见上面 DEATH-FAIL 分支）：无效测量必须说出来，但不能冒充产品结论。
$accountingPath = Join-Path $Run 'gate-accounting.tsv'
foreach ($line in $sessionLost) {
    Write-Output $line
    $accountingRow = (@($Run, 'reported', 'altboss-stutter.tsv', ($line -replace "[`r`n`t]", ' ')) -join $tab)
    if (Test-Path -LiteralPath $accountingPath -PathType Leaf) {
        [IO.File]::AppendAllText($accountingPath, $accountingRow + "`r`n", $bomUtf8)
    }
    else {
        [IO.File]::AppendAllText($accountingPath, ((@('run', 'kind', 'source', 'reading') -join $tab) + "`r`n" + $accountingRow + "`r`n"), $bomUtf8)
    }
}

# maxMs is evidence, not a gate: print it and record it once in the run's gate-accounting table
# (created if absent, appended to otherwise, never rewritten).
$maxParts = New-Object System.Collections.Generic.List[string]
foreach ($entry in ($observed | Sort-Object slot)) {
    $maxParts.Add('slot' + $entry.slot + '=' + (Format-Reading $entry.maxMs))
}
$maxText = ($maxParts.ToArray() -join ' ')
$maxReading = ($maxParts.ToArray() -join ',')
Write-Output ('ALT-BOSS-STUTTER-OUTLINE maxMs is reported, NOT gated: ' + $maxText)
$accountingPath = Join-Path $Run 'gate-accounting.tsv'
$accountingRow = (@($Run, 'reported', 'altboss-stutter.tsv', $maxReading) -join $tab)
if (Test-Path -LiteralPath $accountingPath -PathType Leaf) {
    [IO.File]::AppendAllText($accountingPath, $accountingRow + "`r`n", $bomUtf8)
}
else {
    $header = (@('run', 'kind', 'source', 'reading') -join $tab)
    [IO.File]::AppendAllText($accountingPath, $header + "`r`n" + $accountingRow + "`r`n", $bomUtf8)
}

if ($failures.Count -gt 0) {
    Write-Output ("ALT-BOSS-STUTTER-FAIL reasons={0} run={1}" -f $failures.Count, $Run)
    exit 1
}
Write-Output ("ALT-BOSS-STUTTER-OK rows={0} file={1}" -f $observed.Count, $consolidatedPath)
exit 0
