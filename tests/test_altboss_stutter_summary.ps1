# Offline counterexample suite for tests/summarize_altboss_stutter.ps1.
#
# Eight cases, each on a FRESH synthetic run directory under build/next-round/altboss-stutter-test-<stamp>/:
# one healthy run (no false red) plus seven counterexamples (every gate the script owns must red, with
# its own named line and a non-zero exit).  Case 2 omits one end's per-end table AND breaks another
# end, so it also proves the gates are all evaluated instead of stopping at the first one.  Case 7 is
# the "maxMs is evidence, not a gate" contract: extreme spikes alone keep the run green, and the
# reading must land in <Run>/gate-accounting.tsv (created once, then appended to).
#
# Nothing here builds, deploys or launches the game: every input is a synthetic per-end TSV written by
# this script, and the only process it starts is Windows PowerShell 5.1 running the summariser.
#
# Run:  powershell -NoProfile -ExecutionPolicy Bypass -File tests/test_altboss_stutter_summary.ps1
# Exit: 0 when all 8 cases behave as declared, 1 otherwise.
param([string]$OutputDirectory = '')

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -eq 'Core') { throw 'Use Windows PowerShell 5.1 for the altboss stutter suite.' }
$project = Split-Path -Parent $PSScriptRoot
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $project ('build\next-round\altboss-stutter-test-' + $stamp) }
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + [IO.Path]::DirectorySeparatorChar
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under build/next-round' }
if (Test-Path -LiteralPath $out) { throw "Attempt exists, preserved: $out" }
$null = New-Item -ItemType Directory -Path $out

$summarizer = Join-Path $PSScriptRoot 'summarize_altboss_stutter.ps1'
if (-not (Test-Path -LiteralPath $summarizer -PathType Leaf)) { throw 'summarize_altboss_stutter.ps1 is missing next to this suite.' }
$shell = "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe"
$tab = [string][char]9
$bomUtf8 = New-Object System.Text.UTF8Encoding($true)
$script:Passed = 0
$script:Failed = 0

# ---------------------------------------------------------------- synthetic run directories

# The fixture's per-end table header.  `extra` adds one TRAILING column with a value: the summariser
# must tolerate columns it does not know, so case 7 writes the table that way.
function Write-PerEnd([string]$runDir, [string]$role, [int]$slot, [string]$key, [int]$frames, [string]$avg,
    [string]$p50, [string]$p95, [string]$p99, [string]$max, [int]$over33, [int]$died, [string]$extra) {
    $dir = Join-Path $runDir $role
    $null = New-Item -ItemType Directory -Path $dir -Force
    $header = @('role', 'slot', 'key', 'frames', 'avgMs', 'p50Ms', 'p95Ms', 'p99Ms', 'maxMs', 'over33', 'died')
    $values = @($role, $slot, $key, $frames, $avg, $p50, $p95, $p99, $max, $over33, $died)
    if ($extra) { $header += 'note'; $values += $extra }
    $text = (($header -join $tab) + "`r`n" + ($values -join $tab) + "`r`n")
    [IO.File]::WriteAllText((Join-Path $dir 'altboss-stutter.tsv'), $text, $bomUtf8)
}

# A healthy four-end run: p95 12/14/13/15 against the host's 12, all ends died, one boss key.
function New-FakeRun([string]$name, [hashtable]$overrides, [string[]]$omit) {
    $dir = Join-Path $out ('case-' + $name)
    $null = New-Item -ItemType Directory -Path $dir -Force
    $defaults = @{ key = 'Gorgun'; frames = 900; avg = '11.1'; p50 = '10'; p99 = '20'; max = '30'; over33 = 1
        died = 1; extra = '' }
    $p95ByRole = @{ A = '12'; B = '14'; C = '13'; D = '15' }
    foreach ($role in @('A', 'B', 'C', 'D')) {
        if ($omit -contains $role) { continue }
        $cfg = @{}
        foreach ($key in $defaults.Keys) { $cfg[$key] = $defaults[$key] }
        $cfg['p95'] = $p95ByRole[$role]
        if ($overrides -and $overrides.ContainsKey($role)) {
            foreach ($key in $overrides[$role].Keys) { $cfg[$key] = $overrides[$role][$key] }
        }
        Write-PerEnd $dir $role ([array]::IndexOf(@('A', 'B', 'C', 'D'), $role)) $cfg.key $cfg.frames $cfg.avg `
            $cfg.p50 $cfg.p95 $cfg.p99 $cfg.max $cfg.over33 $cfg.died $cfg.extra
    }
    return $dir
}

# ---------------------------------------------------------------- expectations

# One ALT-BOSS-STUTTER-ROW line as the summariser must print it.
function Row-Line([string]$role, [int]$slot, [string]$key, [int]$frames, [string]$avg, [string]$p50,
    [string]$p95, [string]$p99, [string]$max, [int]$over33, [int]$died, [string]$tail) {
    return (@('ALT-BOSS-STUTTER-ROW role=' + $role, 'slot=' + $slot, 'key=' + $key, 'frames=' + $frames,
            'avgMs=' + $avg, 'p50Ms=' + $p50, 'p95Ms=' + $p95, 'p99Ms=' + $p99, 'maxMs=' + $max,
            'over33=' + $over33, 'died=' + $died, $tail) -join ' ')
}

# One consolidated-table line.  Empty contrast cells are what the host row (slot 0) must carry.
function Table-Row([string]$role, [int]$slot, [string]$key, [int]$frames, [string]$avg, [string]$p50,
    [string]$p95, [string]$p99, [string]$max, [int]$over33, [int]$died, [string]$dP95, [string]$ratio) {
    return (@($role, $slot, $key, $frames, $avg, $p50, $p95, $p99, $max, $over33, $died, $dP95, $ratio) -join $tab)
}

$tableHeader = (@('role', 'slot', 'key', 'frames', 'avgMs', 'p50Ms', 'p95Ms', 'p99Ms', 'maxMs', 'over33', 'died',
        'dP95VsHostMs', 'p95VsHostRatio') -join $tab)
$summaryLine = 'ALT-BOSS-STUTTER-SUMMARY rows={0} worstP95Ms={1} worstMaxMs={2} worstDP95Ms={3} file=altboss-stutter.tsv'
$outlinePrefix = 'ALT-BOSS-STUTTER-OUTLINE maxMs is reported, NOT gated: '

# <RUNDIR> = this case's run directory, <RUNFILE> = its consolidated table (`file=` of the OK line).
function Expand-RunToken([string[]]$lines, [string]$dir) {
    $expanded = New-Object System.Collections.Generic.List[string]
    foreach ($line in $lines) {
        $expanded.Add($line.Replace('<RUNFILE>', (Join-Path $dir 'altboss-stutter.tsv')).Replace('<RUNDIR>', $dir))
    }
    return $expanded.ToArray()
}

# ---------------------------------------------------------------- harness

function Invoke-Summarizer([string]$runDir) {
    $previous = $ErrorActionPreference
    $lines = @()
    $code = 0
    try {
        # A gate script exits non-zero on purpose, and its stderr must not become a terminating error
        # in this suite (the repo's other offline suites do the same).
        $ErrorActionPreference = 'Continue'
        $lines = @(& $shell -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $summarizer -Run $runDir 2>&1)
        $code = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previous }
    $text = New-Object System.Collections.Generic.List[string]
    foreach ($line in $lines) { $text.Add([string]$line) }
    return [pscustomobject]@{ ExitCode = $code; Lines = $text.ToArray() }
}

function Check-Lines([string[]]$actual, [string[]]$expected) {
    if ($null -eq $actual) { $actual = @() }
    if ($null -eq $expected) { $expected = @() }
    if ($actual.Count -ne $expected.Count) {
        return ('lines=' + $actual.Count + ' expected=' + $expected.Count)
    }
    for ($index = 0; $index -lt $expected.Count; $index++) {
        if ($actual[$index] -cne $expected[$index]) {
            return ('line ' + ($index + 1) + '=[' + $actual[$index] + '] expected=[' + $expected[$index] + ']')
        }
    }
    return ''
}

function Check-Exit([int]$actual, [int]$expected) {
    if ($actual -eq $expected) { return '' }
    return ('exit=' + $actual + ' expected=' + $expected)
}

function Join-Checks($checks) {
    return (@($checks | Where-Object { $_ -ne '' }) -join '; ')
}

function Add-Verdict([string]$name, [string]$reason) {
    if ($reason -eq '') {
        Write-Output ('ALTBOSS-STUTTER-CASE name=' + $name + ' OK')
        $script:Passed++
    }
    else {
        Write-Output ('ALTBOSS-STUTTER-CASE name=' + $name + ' MISMATCH ' + ($reason -replace '[\r\n]+', ' '))
        $script:Failed++
    }
}

# Run one case: fresh run dir from `overrides` (minus `omit`), then compare the exact stdout lines, the
# exit code and the consolidated table the summariser wrote.
function Invoke-Case([string]$name, [hashtable]$overrides, [string[]]$omit, [int]$expectedExit,
    [string[]]$expectedLines, [string[]]$expectedTable) {
    $dir = New-FakeRun $name $overrides $omit
    $result = Invoke-Summarizer $dir
    $checks = New-Object System.Collections.Generic.List[string]
    $checks.Add((Check-Exit $result.ExitCode $expectedExit))
    $checks.Add((Check-Lines $result.Lines (Expand-RunToken $expectedLines $dir)))
    if ($null -ne $expectedTable) {
        $table = @(Get-Content -LiteralPath (Join-Path $dir 'altboss-stutter.tsv') -Encoding UTF8)
        $checks.Add((Check-Lines $table (Expand-RunToken $expectedTable $dir)))
    }
    Add-Verdict $name (Join-Checks $checks)
}

# ---------------------------------------------------------------- 1. healthy

Invoke-Case 'healthy' @{} $null 0 @(
    (Row-Line 'A' 0 'Gorgun' 900 '11.1' '10' '12' '20' '30' 1 1 'dP95VsHostMs='),
    (Row-Line 'B' 1 'Gorgun' 900 '11.1' '10' '14' '20' '30' 1 1 'dP95VsHostMs=2 ratio=1.167'),
    (Row-Line 'C' 2 'Gorgun' 900 '11.1' '10' '13' '20' '30' 1 1 'dP95VsHostMs=1 ratio=1.083'),
    (Row-Line 'D' 3 'Gorgun' 900 '11.1' '10' '15' '20' '30' 1 1 'dP95VsHostMs=3 ratio=1.25'),
    ($summaryLine -f 4, 15, 30, 3),
    ($outlinePrefix + 'slot0=30 slot1=30 slot2=30 slot3=30'),
    'ALT-BOSS-STUTTER-OK rows=4 file=<RUNFILE>'
) @(
    $tableHeader,
    (Table-Row 'A' 0 'Gorgun' 900 '11.1' '10' '12' '20' '30' 1 1 '' ''),
    (Table-Row 'B' 1 'Gorgun' 900 '11.1' '10' '14' '20' '30' 1 1 '2' '1.167'),
    (Table-Row 'C' 2 'Gorgun' 900 '11.1' '10' '13' '20' '30' 1 1 '1' '1.083'),
    (Table-Row 'D' 3 'Gorgun' 900 '11.1' '10' '15' '20' '30' 1 1 '3' '1.25')
)

# ---------------------------------------------------------------- 2. one end never wrote its table
# B's per-end table is missing AND C is broken: NOT-RUN and the C gates must both be reported, so a
# missing end can never mask the rest of the run.

Invoke-Case 'missing-end' @{ C = @{ p95 = '60'; p99 = '70'; max = '120' } } @('B') 1 @(
    (Row-Line 'A' 0 'Gorgun' 900 '11.1' '10' '12' '20' '30' 1 1 'dP95VsHostMs='),
    (Row-Line 'C' 2 'Gorgun' 900 '11.1' '10' '60' '70' '120' 1 1 'dP95VsHostMs=48 ratio=5'),
    (Row-Line 'D' 3 'Gorgun' 900 '11.1' '10' '15' '20' '30' 1 1 'dP95VsHostMs=3 ratio=1.25'),
    ($summaryLine -f 3, 60, 120, 48),
    'ALT-BOSS-STUTTER-NOT-RUN role=B (no per-end frame table; the profile did not write it)',
    'ALT-BOSS-STUTTER-P95-FAIL role=C p95Ms=60',
    'ALT-BOSS-STUTTER-CONTRAST-FAIL role=C dP95VsHostMs=48 ratio=5',
    ($outlinePrefix + 'slot0=30 slot2=120 slot3=30'),
    'ALT-BOSS-STUTTER-FAIL reasons=3 run=<RUNDIR>'
) @(
    $tableHeader,
    (Table-Row 'A' 0 'Gorgun' 900 '11.1' '10' '12' '20' '30' 1 1 '' ''),
    (Table-Row 'C' 2 'Gorgun' 900 '11.1' '10' '60' '70' '120' 1 1 '48' '5'),
    (Table-Row 'D' 3 'Gorgun' 900 '11.1' '10' '15' '20' '30' 1 1 '3' '1.25')
)

# ---------------------------------------------------------------- 3. the four ends disagree on the boss

Invoke-Case 'key-mismatch' @{ D = @{ key = 'GatlingGull' } } $null 1 @(
    (Row-Line 'A' 0 'Gorgun' 900 '11.1' '10' '12' '20' '30' 1 1 'dP95VsHostMs='),
    (Row-Line 'B' 1 'Gorgun' 900 '11.1' '10' '14' '20' '30' 1 1 'dP95VsHostMs=2 ratio=1.167'),
    (Row-Line 'C' 2 'Gorgun' 900 '11.1' '10' '13' '20' '30' 1 1 'dP95VsHostMs=1 ratio=1.083'),
    (Row-Line 'D' 3 'GatlingGull' 900 '11.1' '10' '15' '20' '30' 1 1 'dP95VsHostMs=3 ratio=1.25'),
    ($summaryLine -f 4, 15, 30, 3),
    'ALT-BOSS-STUTTER-KEY-FAIL keys=GatlingGull,Gorgun',
    ($outlinePrefix + 'slot0=30 slot1=30 slot2=30 slot3=30'),
    'ALT-BOSS-STUTTER-FAIL reasons=1 run=<RUNDIR>'
) @(
    $tableHeader,
    (Table-Row 'A' 0 'Gorgun' 900 '11.1' '10' '12' '20' '30' 1 1 '' ''),
    (Table-Row 'B' 1 'Gorgun' 900 '11.1' '10' '14' '20' '30' 1 1 '2' '1.167'),
    (Table-Row 'C' 2 'Gorgun' 900 '11.1' '10' '13' '20' '30' 1 1 '1' '1.083'),
    (Table-Row 'D' 3 'GatlingGull' 900 '11.1' '10' '15' '20' '30' 1 1 '3' '1.25')
)

# ---------------------------------------------------------------- 4. a client end over the p95 ceiling

Invoke-Case 'p95-60' @{ C = @{ p95 = '60'; p99 = '70'; max = '120' } } $null 1 @(
    (Row-Line 'A' 0 'Gorgun' 900 '11.1' '10' '12' '20' '30' 1 1 'dP95VsHostMs='),
    (Row-Line 'B' 1 'Gorgun' 900 '11.1' '10' '14' '20' '30' 1 1 'dP95VsHostMs=2 ratio=1.167'),
    (Row-Line 'C' 2 'Gorgun' 900 '11.1' '10' '60' '70' '120' 1 1 'dP95VsHostMs=48 ratio=5'),
    (Row-Line 'D' 3 'Gorgun' 900 '11.1' '10' '15' '20' '30' 1 1 'dP95VsHostMs=3 ratio=1.25'),
    ($summaryLine -f 4, 60, 120, 48),
    'ALT-BOSS-STUTTER-P95-FAIL role=C p95Ms=60',
    'ALT-BOSS-STUTTER-CONTRAST-FAIL role=C dP95VsHostMs=48 ratio=5',
    ($outlinePrefix + 'slot0=30 slot1=30 slot2=120 slot3=30'),
    'ALT-BOSS-STUTTER-FAIL reasons=2 run=<RUNDIR>'
) @(
    $tableHeader,
    (Table-Row 'A' 0 'Gorgun' 900 '11.1' '10' '12' '20' '30' 1 1 '' ''),
    (Table-Row 'B' 1 'Gorgun' 900 '11.1' '10' '14' '20' '30' 1 1 '2' '1.167'),
    (Table-Row 'C' 2 'Gorgun' 900 '11.1' '10' '60' '70' '120' 1 1 '48' '5'),
    (Table-Row 'D' 3 'Gorgun' 900 '11.1' '10' '15' '20' '30' 1 1 '3' '1.25')
)

# ---------------------------------------------------------------- 5. a client end drifts 15 ms over the host
# p95 27 stays under the 50 ms ceiling, so the CONTRAST gate is the only one that may fire.

Invoke-Case 'contrast-15' @{ B = @{ p95 = '27'; p99 = '35'; max = '45' } } $null 1 @(
    (Row-Line 'A' 0 'Gorgun' 900 '11.1' '10' '12' '20' '30' 1 1 'dP95VsHostMs='),
    (Row-Line 'B' 1 'Gorgun' 900 '11.1' '10' '27' '35' '45' 1 1 'dP95VsHostMs=15 ratio=2.25'),
    (Row-Line 'C' 2 'Gorgun' 900 '11.1' '10' '13' '20' '30' 1 1 'dP95VsHostMs=1 ratio=1.083'),
    (Row-Line 'D' 3 'Gorgun' 900 '11.1' '10' '15' '20' '30' 1 1 'dP95VsHostMs=3 ratio=1.25'),
    ($summaryLine -f 4, 27, 45, 15),
    'ALT-BOSS-STUTTER-CONTRAST-FAIL role=B dP95VsHostMs=15 ratio=2.25',
    ($outlinePrefix + 'slot0=30 slot1=45 slot2=30 slot3=30'),
    'ALT-BOSS-STUTTER-FAIL reasons=1 run=<RUNDIR>'
) @(
    $tableHeader,
    (Table-Row 'A' 0 'Gorgun' 900 '11.1' '10' '12' '20' '30' 1 1 '' ''),
    (Table-Row 'B' 1 'Gorgun' 900 '11.1' '10' '27' '35' '45' 1 1 '15' '2.25'),
    (Table-Row 'C' 2 'Gorgun' 900 '11.1' '10' '13' '20' '30' 1 1 '1' '1.083'),
    (Table-Row 'D' 3 'Gorgun' 900 '11.1' '10' '15' '20' '30' 1 1 '3' '1.25')
)

# ---------------------------------------------------------------- 6. an end that hardly sampled the boss

Invoke-Case 'frames-120' @{ D = @{ frames = 120 } } $null 1 @(
    (Row-Line 'A' 0 'Gorgun' 900 '11.1' '10' '12' '20' '30' 1 1 'dP95VsHostMs='),
    (Row-Line 'B' 1 'Gorgun' 900 '11.1' '10' '14' '20' '30' 1 1 'dP95VsHostMs=2 ratio=1.167'),
    (Row-Line 'C' 2 'Gorgun' 900 '11.1' '10' '13' '20' '30' 1 1 'dP95VsHostMs=1 ratio=1.083'),
    (Row-Line 'D' 3 'Gorgun' 120 '11.1' '10' '15' '20' '30' 1 1 'dP95VsHostMs=3 ratio=1.25'),
    ($summaryLine -f 4, 15, 30, 3),
    'ALT-BOSS-STUTTER-VACUOUS role=D frames=120',
    ($outlinePrefix + 'slot0=30 slot1=30 slot2=30 slot3=30'),
    'ALT-BOSS-STUTTER-FAIL reasons=1 run=<RUNDIR>'
) @(
    $tableHeader,
    (Table-Row 'A' 0 'Gorgun' 900 '11.1' '10' '12' '20' '30' 1 1 '' ''),
    (Table-Row 'B' 1 'Gorgun' 900 '11.1' '10' '14' '20' '30' 1 1 '2' '1.167'),
    (Table-Row 'C' 2 'Gorgun' 900 '11.1' '10' '13' '20' '30' 1 1 '1' '1.083'),
    (Table-Row 'D' 3 'Gorgun' 120 '11.1' '10' '15' '20' '30' 1 1 '3' '1.25')
)

# ---------------------------------------------------------------- 8. an end that never saw the boss die

Invoke-Case 'died-0' @{ C = @{ died = 0 } } $null 1 @(
    (Row-Line 'A' 0 'Gorgun' 900 '11.1' '10' '12' '20' '30' 1 1 'dP95VsHostMs='),
    (Row-Line 'B' 1 'Gorgun' 900 '11.1' '10' '14' '20' '30' 1 1 'dP95VsHostMs=2 ratio=1.167'),
    (Row-Line 'C' 2 'Gorgun' 900 '11.1' '10' '13' '20' '30' 1 0 'dP95VsHostMs=1 ratio=1.083'),
    (Row-Line 'D' 3 'Gorgun' 900 '11.1' '10' '15' '20' '30' 1 1 'dP95VsHostMs=3 ratio=1.25'),
    ($summaryLine -f 4, 15, 30, 3),
    'ALT-BOSS-STUTTER-DEATH-FAIL role=C died=0',
    ($outlinePrefix + 'slot0=30 slot1=30 slot2=30 slot3=30'),
    'ALT-BOSS-STUTTER-FAIL reasons=1 run=<RUNDIR>'
) @(
    $tableHeader,
    (Table-Row 'A' 0 'Gorgun' 900 '11.1' '10' '12' '20' '30' 1 1 '' ''),
    (Table-Row 'B' 1 'Gorgun' 900 '11.1' '10' '14' '20' '30' 1 1 '2' '1.167'),
    (Table-Row 'C' 2 'Gorgun' 900 '11.1' '10' '13' '20' '30' 1 0 '1' '1.083'),
    (Table-Row 'D' 3 'Gorgun' 900 '11.1' '10' '15' '20' '30' 1 1 '3' '1.25')
)

# ---------------------------------------------------------------- 7. maxMs is evidence, not a gate
# Extreme spikes (900 ms) with healthy p95/died/frames keep the run green; the reading must be printed
# as ALT-BOSS-STUTTER-OUTLINE and appended to <Run>/gate-accounting.tsv (created, then appended to, so
# a second run on the same directory adds a row instead of rewriting the file).  This case also writes
# one extra TRAILING column (`note`) that the summariser must ignore.

$case7 = New-FakeRun 'max-only' @{
    A = @{ max = '900'; extra = 'healthy' }; B = @{ max = '900'; extra = 'healthy' }
    C = @{ max = '900'; extra = 'healthy' }; D = @{ max = '900'; extra = 'healthy' }
} $null
$first = Invoke-Summarizer $case7
$second = Invoke-Summarizer $case7
$expected7 = Expand-RunToken @(
    (Row-Line 'A' 0 'Gorgun' 900 '11.1' '10' '12' '20' '900' 1 1 'dP95VsHostMs='),
    (Row-Line 'B' 1 'Gorgun' 900 '11.1' '10' '14' '20' '900' 1 1 'dP95VsHostMs=2 ratio=1.167'),
    (Row-Line 'C' 2 'Gorgun' 900 '11.1' '10' '13' '20' '900' 1 1 'dP95VsHostMs=1 ratio=1.083'),
    (Row-Line 'D' 3 'Gorgun' 900 '11.1' '10' '15' '20' '900' 1 1 'dP95VsHostMs=3 ratio=1.25'),
    ($summaryLine -f 4, 15, 900, 3),
    ($outlinePrefix + 'slot0=900 slot1=900 slot2=900 slot3=900'),
    'ALT-BOSS-STUTTER-OK rows=4 file=<RUNFILE>'
) $case7
$accountingPath = Join-Path $case7 'gate-accounting.tsv'
$accounting = @(Get-Content -LiteralPath $accountingPath -Encoding UTF8)
$checks7 = New-Object System.Collections.Generic.List[string]
$checks7.Add((Check-Exit $first.ExitCode 0))
$checks7.Add((Check-Lines $first.Lines $expected7))
# The second run on the same directory must print the same readings again...
$checks7.Add((Check-Exit $second.ExitCode 0))
$checks7.Add((Check-Lines $second.Lines $expected7))
# ...and its accounting table must be the header plus ONE appended row per run (never rewritten).
$checks7.Add((Check-Lines $accounting @(
    (@('run', 'kind', 'source', 'reading') -join $tab),
    (@($case7, 'reported', 'altboss-stutter.tsv', 'slot0=900,slot1=900,slot2=900,slot3=900') -join $tab),
    (@($case7, 'reported', 'altboss-stutter.tsv', 'slot0=900,slot1=900,slot2=900,slot3=900') -join $tab)
)))
$checks7.Add((Check-Lines @(Get-Content -LiteralPath (Join-Path $case7 'altboss-stutter.tsv') -Encoding UTF8) @(
    $tableHeader,
    (Table-Row 'A' 0 'Gorgun' 900 '11.1' '10' '12' '20' '900' 1 1 '' ''),
    (Table-Row 'B' 1 'Gorgun' 900 '11.1' '10' '14' '20' '900' 1 1 '2' '1.167'),
    (Table-Row 'C' 2 'Gorgun' 900 '11.1' '10' '13' '20' '900' 1 1 '1' '1.083'),
    (Table-Row 'D' 3 'Gorgun' 900 '11.1' '10' '15' '20' '900' 1 1 '3' '1.25')
)))
Add-Verdict 'max-only' (Join-Checks $checks7)

Write-Output ('ALTBOSS-STUTTER-TEST-DIR ' + $out)
Write-Output ("ALTBOSS_STUTTER_TEST {0} cases OK, {1} mismatched" -f $script:Passed, $script:Failed)
if ($script:Failed -ne 0) { exit 1 }
exit 0
