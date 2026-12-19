# Offline counterexample suite for etg-test-lab/offline/Gameplay/summarize_shot_lifetime.ps1 (the projectile life / travel gate).
#
# Eleven cases, each on a FRESH synthetic run directory under a fresh TEMP/shot-lifetime-test-<guid>/:
# one healthy four-end run (no false red) plus one counterexample per rule the gate owns - a client
# replica whose life is 40% of the host's, one whose travel is 32%, an under-sampled cell, an instance
# the host authored itself (so no host replica reading exists), a design spawn-and-die entry, a mesh
# (hold-driven) carrier, a declared scan/gap, a rule red that the visibility gate owns, and a run
# directory with no stage tables at all.  Case 11 pins the accounting artefact.
#
# Nothing here builds, deploys or launches the game: every input is a synthetic per-end TSV written by
# this script using the fixture's own 52-column header (etg-test-lab/offline/Gameplay/FourPlayerShotsWeapons.cs ShotClassHeader,
# which carries `travelUnits` between `moveTarget` and `litPixels`), and the only process it starts is
# Windows PowerShell 5.1 running these synthetic cases and their gate.
#
# The layout is the fixture's: each end owns one slot (A=0 B=1 C=2 D=3) and writes four stage files
# shot-class-<1..5>.tsv, one weapon class per stage (1 charge / 2 secondary / 3 beam / 4 summon / 5 tiled), with
# one `receiver` row per slot OTHER than its own - so the author of an instance writes no replica row
# for it, and the gate can only ever compare the three ends that drew it.  The beam stage carries
# `carrier=mesh` by design, which is why the gate's default -ExcludeCarriers accounts the whole class.
#
# Run:  pwsh -NoProfile -NonInteractive -File etg-test-lab/support/contracts-pending/test_shot_lifetime_gate.ps1
# Exit: 0 when all 11 cases behave as declared, 1 otherwise.
$ErrorActionPreference = 'Stop'
$shell = [IO.Path]::GetFullPath((Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'))
if (!(Test-Path -LiteralPath $shell -PathType Leaf) -or
    ((Get-Item -LiteralPath $shell).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw 'Windows PowerShell 5.1 is required for the synthetic gate.'
}
if ($PSVersionTable.PSEdition -eq 'Core') {
    # The lab starts PS7; the compatibility coverage must still run under WinPS 5.1.
    & $shell -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $PSCommandPath
    exit $LASTEXITCODE
}
if ($PSVersionTable.PSVersion.Major -ne 5 -or $PSVersionTable.PSVersion.Minor -lt 1) {
    throw 'Use Windows PowerShell 5.1 for the shot-lifetime gate suite.'
}
$gate = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../offline/Gameplay/summarize_shot_lifetime.ps1'))
if (!(Test-Path -LiteralPath $gate -PathType Leaf) -or
    ((Get-Item -LiteralPath $gate).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw 'The plain offline summarize_shot_lifetime.ps1 is required.'
}
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([char]92)
if ($tempRoot.StartsWith('\\')) { throw 'Local TEMP required.' }
for ($ancestor = Get-Item -LiteralPath $tempRoot; $null -ne $ancestor; $ancestor = $ancestor.Parent) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected TEMP ancestor link.' }
}
$out = Join-Path $tempRoot ('shot-lifetime-test-' + [guid]::NewGuid().ToString('N'))
$owned = New-Item -ItemType Directory -Path $out
$created = $owned.CreationTimeUtc
function Remove-LifetimeOutput {
    $current = Get-Item -LiteralPath $out -Force
    if ($current.FullName -ine $out -or $current.CreationTimeUtc -ne $created -or
        [IO.Path]::GetDirectoryName($out) -ine $tempRoot -or
        $current.Name -notmatch '^shot-lifetime-test-[0-9a-f]{32}$') { throw 'Synthetic output identity changed.' }
    for ($ancestor = $current; $null -ne $ancestor; $ancestor = $ancestor.Parent) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Synthetic output or ancestor became a link.' }
    }
    # Never recursively remove through an unknown reparse point, even inside the owned output.
    $dirs = New-Object 'System.Collections.Generic.List[string]'
    $files = New-Object 'System.Collections.Generic.List[string]'
    $dirs.Add($out)
    for ($i=0; $i -lt $dirs.Count; $i++) {
        foreach ($leaf in Get-ChildItem -LiteralPath $dirs[$i] -Force) {
            if ($leaf.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Link in synthetic output.' }
            if ($leaf.PSIsContainer) { $dirs.Add($leaf.FullName) } else { $files.Add($leaf.FullName) }
        }
    }
    foreach ($leaf in $files) { [IO.File]::Delete($leaf) }
    for ($i=$dirs.Count-1; $i -ge 0; $i--) { [IO.Directory]::Delete($dirs[$i],$false) }
}
try {
$tab = [string][char]9
$bomUtf8 = New-Object System.Text.UTF8Encoding($true)
$script:Passed = 0
$script:Failed = 0
$ends = @('A', 'B', 'C', 'D')
$ownSlot = @{ A = 0; B = 1; C = 2; D = 3 }

# ---------------------------------------------------------------- synthetic run directories

# The fixture's per-end stage-table header, in order.  The gate reads role/slot/class/entry/carrier/
# expect/reason/observedMs/travelUnits/samples/moveTarget/pixelSource out of it and must ignore the rest.
$ShotClassHeader = @('role', 'slot', 'class', 'entry', 'gun', 'gunName', 'route', 'fire', 'expect', 'allowed',
    'carrier', 'targetType', 'collection', 'spriteId', 'tiled', 'selfOwned', 'spawnChild', 'chargeMode', 'chargeFull',
    'captured', 'frameKind', 'frameVariant', 'nrdy', 'unr', 'tiledCaptured', 'frames', 'nospr', 'ownSkip', 'beamSkip',
    'rxpf', 'rxsv', 'rply', 'fired', 'spriteReady', 'templateResolved', 'chargeRequired', 'shared', 'moving',
    'moveTarget', 'travelUnits', 'litPixels', 'changedPixels', 'pixelSource', 'meshVertices', 'scanned',
    'foreignOwners', 'samples', 'observedMs', 'onScreen', 'rendererEnabled', 'verdict', 'reason')
if ($ShotClassHeader.Count -ne 52) { throw ('ShotClassHeader must be the fixture''s 52 columns, has ' + $ShotClassHeader.Count) }

# Columns every row shares.  `slot` and the class columns come from the stage, `observedMs`/`travelUnits`/
# `samples` are the readings the gate judges (and the ones the cases override).
$baseRow = @{ role = 'receiver'; slot = 0; entry = ''; gun = -1; gunName = '-'; route = 'template'; fire = 'press'
    expect = 'visible'; allowed = '-'; carrier = 'sprite'; targetType = 'Projectile'; collection = '-'; spriteId = 4321
    tiled = 0; selfOwned = 1; spawnChild = 0; chargeMode = 'single'; chargeFull = 0; captured = 1; frameKind = 'sprite'
    frameVariant = 0; nrdy = 0; unr = 0; tiledCaptured = 0; frames = 12; nospr = 0; ownSkip = 0; beamSkip = 0; rxpf = 9
    rxsv = 3; rply = 0; fired = 1; spriteReady = 1; templateResolved = 1; chargeRequired = 0; shared = 1; moving = 1
    moveTarget = 'class'; travelUnits = '12.5'; litPixels = 300; changedPixels = -1; pixelSource = 'atlas@native'
    meshVertices = -1; scanned = 0; foreignOwners = 0; samples = 30; observedMs = '900'; onScreen = 1
    rendererEnabled = 1; verdict = 'GREEN'; reason = 'none' }

# One stage per weapon class.  `Carrier` is what the fired projectile is, not what the gun looked like:
# a BeamController rides the mesh channel, everything else is a sprite.
$stages = @{}
$stages[1] = @{ Class = 'charge'; Entry = 'charge:BSG'; Carrier = 'sprite'; Gun = 21; GunName = 'BSG'; Fire = 'charge-release'
    ChargeMode = 'full'; ChargeRequired = 1; ChargeFull = 1; SpawnChild = 0; BeamSkip = 0
    Lit = 320; Changed = -1; Mesh = -1; PixelSource = 'atlas@BSG-release' }
$stages[2] = @{ Class = 'secondary'; Entry = 'secondary:missile'; Carrier = 'sprite'; Gun = 212; GunName = 'Missile_Launcher'
    Fire = 'press'; ChargeMode = 'single'; ChargeRequired = 0; ChargeFull = 0; SpawnChild = 1; BeamSkip = 0
    Lit = 60; Changed = -1; Mesh = -1; PixelSource = 'atlas@missile' }
$stages[3] = @{ Class = 'beam'; Entry = 'beam:straight'; Carrier = 'mesh'; Gun = 154; GunName = 'Future_Beam'; Fire = 'hold'
    ChargeMode = 'hold'; ChargeRequired = 0; ChargeFull = 0; SpawnChild = 0; BeamSkip = 1
    Lit = 0; Changed = 40; Mesh = 350; PixelSource = 'mesh@edge-difference' }
$stages[4] = @{ Class = 'summon'; Entry = 'summon:tiger'; Carrier = 'sprite'; Gun = 137; GunName = 'Bait_Launcher'; Fire = 'press'
    ChargeMode = 'single'; ChargeRequired = 0; ChargeFull = 0; SpawnChild = 0; BeamSkip = 0
    Lit = 44; Changed = -1; Mesh = -1; PixelSource = 'atlas@tiger' }
# 第 27 轮续②：stage 5 = `tiled`（弹丸 sprite 是 `tk2dTiledSprite`）；本套件只判寿命/位移维度。
$stages[5] = @{ Class = 'tiled'; Entry = 'tiled:projectile'; Carrier = 'sprite'; Gun = 339; GunName = 'Tiled_Sprite_Weapon'; Fire = 'press'
    ChargeMode = 'single'; ChargeRequired = 0; ChargeFull = 0; SpawnChild = 0; BeamSkip = 0
    Lit = 32; Changed = -1; Mesh = -1; PixelSource = 'atlas@tiled' }

# One receiver row: the fixture's three `receiver` rows of one stage, i.e. this end watching the other
# three slots.  `over` is keyed '<end>.s<stage>.slot<slot>' and may override any column by name.
function New-Row([string]$end, [int]$stage, [int]$slot, [hashtable]$over) {
    $stageInfo = $stages[$stage]
    $v = @{}
    foreach ($key in $baseRow.Keys) { $v[$key] = $baseRow[$key] }
    $v['slot'] = $slot
    $v['class'] = $stageInfo.Class
    $v['entry'] = $stageInfo.Entry
    $v['gun'] = $stageInfo.Gun
    $v['gunName'] = $stageInfo.GunName
    $v['fire'] = $stageInfo.Fire
    $v['carrier'] = $stageInfo.Carrier
    $v['chargeMode'] = $stageInfo.ChargeMode
    $v['chargeRequired'] = $stageInfo.ChargeRequired
    $v['chargeFull'] = $stageInfo.ChargeFull
    $v['spawnChild'] = $stageInfo.SpawnChild
    $v['beamSkip'] = $stageInfo.BeamSkip
    $v['litPixels'] = $stageInfo.Lit
    $v['changedPixels'] = $stageInfo.Changed
    $v['meshVertices'] = $stageInfo.Mesh
    $v['pixelSource'] = $stageInfo.PixelSource
    $cellKey = $end + '.s' + $stage + '.slot' + $slot
    if ($over -and $over.ContainsKey($cellKey)) {
        foreach ($key in $over[$cellKey].Keys) {
            if (-not $v.ContainsKey($key)) { throw ('override names no column: ' + $cellKey + ' -> ' + $key) }
            $v[$key] = $over[$cellKey][$key]
        }
    }
    $values = New-Object System.Collections.Generic.List[string]
    foreach ($column in $ShotClassHeader) {
        if (-not $v.ContainsKey($column)) { throw ('row builder is missing column ' + $column) }
        $values.Add([string]$v[$column])
    }
    return ($values -join $tab)
}

# A whole four-end run: every end writes its four stage files with one receiver row per foreign slot.
function New-ShotRun([string]$name, [hashtable]$over, [switch]$NoTables) {
    $dir = Join-Path $out ('case-' + $name)
    $null = New-Item -ItemType Directory -Path $dir -Force
    foreach ($end in $ends) { $null = New-Item -ItemType Directory -Path (Join-Path $dir $end) -Force }
    if ($NoTables) { return $dir }
    foreach ($end in $ends) {
        foreach ($stage in 1..5) {
            $lines = New-Object System.Collections.Generic.List[string]
            $lines.Add(($ShotClassHeader -join $tab))
            foreach ($slot in 0..3) {
                if ($slot -eq $ownSlot[$end]) { continue }
                $lines.Add((New-Row $end $stage $slot $over))
            }
            $path = Join-Path (Join-Path $dir $end) ('shot-class-' + $stage + '.tsv')
            [IO.File]::WriteAllText($path, (($lines -join "`r`n") + "`r`n"), $bomUtf8)
        }
    }
    return $dir
}

# ---------------------------------------------------------------- harness

# The gate exits non-zero on purpose and its verdict must not become a terminating error here.
function Invoke-Gate([string]$runDir) {
    $previous = $ErrorActionPreference
    $lines = @()
    $code = 0
    try {
        $ErrorActionPreference = 'Continue'
        $lines = @(& $shell -NoProfile -NonInteractive -ExecutionPolicy Bypass -File $gate -Run $runDir 2>&1)
        $code = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previous }
    $text = New-Object System.Collections.Generic.List[string]
    foreach ($line in $lines) { $text.Add([string]$line) }
    return [pscustomobject]@{ ExitCode = $code; Lines = $text.ToArray() }
}

# <RUNDIR> = this case's run directory, <ACCOUNTING> = the artefact it must have written.
function Expand-Token([string]$line, [string]$dir) {
    return $line.Replace('<RUNDIR>', $dir).Replace('<ACCOUNTING>', (Join-Path $dir 'gate-accounting.tsv'))
}

function Check-Exit([int]$actual, [int]$expected) {
    if ($actual -eq $expected) { return '' }
    return ('expected=exit=' + $expected + ' actual=exit=' + $actual)
}

function Check-Contains([string[]]$lines, [string]$needle) {
    foreach ($line in $lines) { if ($line.Contains($needle)) { return '' } }
    return ('expected=[' + $needle + '] actual=absent-in-' + $lines.Count + '-lines')
}

function Check-Absent([string[]]$lines, [string]$needle) {
    foreach ($line in $lines) { if ($line.Contains($needle)) { return ('expected=[no ' + $needle + '] actual=[' + $line + ']') } }
    return ''
}

# The verdict line is the LAST stdout line: nothing may be printed after it.
function Check-Last([string[]]$lines, [string]$expected) {
    if ($lines.Count -eq 0) { return ('expected=[last=' + $expected + '] actual=no-output') }
    if ($lines[$lines.Count - 1] -ceq $expected) { return '' }
    return ('expected=[last=' + $expected + '] actual=[' + $lines[$lines.Count - 1] + ']')
}

function Check-RowCount([string]$path, [int]$expected, [string]$what) {
    if (-not (Test-Path -LiteralPath $path)) { return ('expected=' + $what + '=' + $expected + ' actual=file-missing') }
    $rows = @(Get-Content -LiteralPath $path -Encoding UTF8)
    if ($rows.Count -eq $expected) { return '' }
    return ('expected=' + $what + '=' + $expected + ' actual=' + $rows.Count)
}

# One (end, class, slot) cell of <Run>/shot-lifetime.tsv, with the columns the caller names.
function Check-Cell([string]$path, [string]$role, [string]$class, [string]$slot, [hashtable]$want) {
    if (-not (Test-Path -LiteralPath $path)) { return 'expected=shot-lifetime.tsv actual=file-missing' }
    $rows = @(Import-Csv -LiteralPath $path -Delimiter $tab | Where-Object { $_.role -eq $role -and $_.class -eq $class -and $_.slot -eq $slot })
    if ($rows.Count -ne 1) { return ('expected=1 cell ' + $role + '/' + $class + '/' + $slot + ' actual=' + $rows.Count) }
    foreach ($column in $want.Keys) {
        if ([string]$rows[0].$column -ne [string]$want[$column]) {
            return ('expected=' + $role + '/' + $class + '/' + $slot + '.' + $column + '=' + $want[$column] + ' actual=' + $rows[0].$column)
        }
    }
    return ''
}

# One (class, end) row of <Run>/shot-lifetime-summary.tsv.
function Check-SummaryRow([string]$path, [string]$class, [string]$role, [hashtable]$want) {
    if (-not (Test-Path -LiteralPath $path)) { return 'expected=shot-lifetime-summary.tsv actual=file-missing' }
    $rows = @(Import-Csv -LiteralPath $path -Delimiter $tab | Where-Object { $_.class -eq $class -and $_.role -eq $role })
    if ($rows.Count -ne 1) { return ('expected=1 summary row ' + $class + '/' + $role + ' actual=' + $rows.Count) }
    foreach ($column in $want.Keys) {
        if ([string]$rows[0].$column -ne [string]$want[$column]) {
            return ('expected=summary ' + $class + '/' + $role + '.' + $column + '=' + $want[$column] + ' actual=' + $rows[0].$column)
        }
    }
    return ''
}

# <Run>/gate-accounting.tsv: the fixed 4-column header, then one row per accounted reading, every row
# pointing back at this run and at the shot-lifetime gate, and at least one whose reading names `mention`.
function Check-Accounting([string]$path, [string]$runDir, [string]$mention, [int]$minRows) {
    if (-not (Test-Path -LiteralPath $path)) { return 'expected=gate-accounting.tsv actual=file-missing' }
    $lines = @(Get-Content -LiteralPath $path -Encoding UTF8)
    $header = @('run', 'kind', 'source', 'reading') -join $tab
    if ($lines.Count -lt 2) { return ('expected=header+>=1 row actual=' + $lines.Count + '-lines') }
    if ($lines[0] -cne $header) { return ('expected=header=' + $header + ' actual=' + $lines[0]) }
    $data = @($lines | Select-Object -Skip 1)
    if ($data.Count -lt $minRows) { return ('expected=>=' + $minRows + ' data rows actual=' + $data.Count) }
    foreach ($row in $data) {
        $fields = $row.Split([char]9)
        if ($fields.Count -ne 4) { return ('expected=4 fields actual=' + $fields.Count + ' row=' + $row) }
        if ($fields[0] -ne $runDir) { return ('expected=run=' + $runDir + ' actual=' + $fields[0]) }
        if ($fields[1] -ne 'reported' -or $fields[2] -ne 'shot-lifetime') { return ('expected=reported/shot-lifetime actual=' + $fields[1] + '/' + $fields[2]) }
    }
    $hits = @($data | Where-Object { $_.Contains($mention) })
    if ($hits.Count -lt 1) { return ('expected=>=1 reading naming [' + $mention + '] actual=0') }
    return ''
}

function Describe-Result($result) {
    $redCount = @($result.Lines | Where-Object { $_ -like 'SHOT-LIFE-RED*' }).Count
    $accountedCount = @($result.Lines | Where-Object { $_ -like 'SHOT-LIFE-ACCOUNTED*' }).Count
    $okCount = @($result.Lines | Where-Object { $_ -like 'SHOT-LIFE-OK*' }).Count
    $failCount = @($result.Lines | Where-Object { $_ -like 'SHOT-LIFE-FAIL*' }).Count
    $notRunCount = @($result.Lines | Where-Object { $_ -like 'SHOT-LIFE-NOT-RUN*' }).Count
    $verdict = 'none'
    if ($okCount -gt 0) { $verdict = 'OK' }
    elseif ($failCount -gt 0) { $verdict = 'FAIL' }
    elseif ($notRunCount -gt 0) { $verdict = 'NOT-RUN' }
    return ('exit=' + $result.ExitCode + ' verdict=' + $verdict + ' red=' + $redCount + ' accounted=' + $accountedCount + ' lines=' + $result.Lines.Count)
}

function Join-Checks($checks) {
    return (@($checks | Where-Object { $_ -ne '' }) -join '; ')
}

function Add-Verdict([string]$name, [string]$expectText, [string]$actualText, [string]$reason) {
    if ($reason -eq '') {
        Write-Output ('SHOT-LIFE-TEST-CASE ' + $name + ' expected=' + $expectText + ' actual=' + $actualText + ' OK')
        $script:Passed++
    }
    else {
        Write-Output ('SHOT-LIFE-TEST-CASE ' + $name + ' expected=' + $expectText + ' actual=' + $actualText + ' MISMATCH ' + ($reason -replace '[\r\n]+', ' '))
        $script:Failed++
    }
}

# Run one case on a fresh synthetic run dir: stdout substrings, absent substrings, the exact last line,
# the exit code, and (through `extra`) the artefacts the gate wrote.
function Invoke-Case([string]$name, [hashtable]$over, [int]$expectedExit, [string]$expectText, [string[]]$mustHave,
    [string[]]$mustNotHave, [string]$lastLine, [scriptblock]$extra) {
    $dir = New-ShotRun $name $over
    $result = Invoke-Gate $dir
    $checks = New-Object System.Collections.Generic.List[string]
    $checks.Add((Check-Exit $result.ExitCode $expectedExit))
    foreach ($needle in $mustHave) { $checks.Add((Check-Contains $result.Lines (Expand-Token $needle $dir))) }
    foreach ($needle in $mustNotHave) { $checks.Add((Check-Absent $result.Lines (Expand-Token $needle $dir))) }
    if ($lastLine) { $checks.Add((Check-Last $result.Lines (Expand-Token $lastLine $dir))) }
    if ($extra) { foreach ($item in @(& $extra $dir)) { $checks.Add([string]$item) } }
    Add-Verdict $name $expectText (Describe-Result $result) (Join-Checks $checks)
}

# ---------------------------------------------------------------- 1. healthy: all four ends agree

Invoke-Case 'healthy' @{} 0 'exit=0,verdict=OK,red=0' @(
    'SHOT-LIFE-OK cells=60 eligible=48 file=<RUNDIR>\shot-lifetime.tsv',
    'SHOT-LIFE-SUMMARY class=charge end=A samples=3 lifeMsP50=900 lifeMsP5=900 travelP50=12.5 travelP5=12.5 earlyRetire=0 lifeRatioVsHost= travelRatioVsHost=',
    'SHOT-LIFE-SUMMARY class=charge end=B samples=3 lifeMsP50=900 lifeMsP5=900 travelP50=12.5 travelP5=12.5 earlyRetire=0 lifeRatioVsHost=1 travelRatioVsHost=1',
    'SHOT-LIFE-SUMMARY class=beam end=C samples=0 lifeMsP50=0 lifeMsP5=0 travelP50=0 travelP5=0 earlyRetire=0 lifeRatioVsHost= travelRatioVsHost=',
    'SHOT-LIFE-ACCOUNTED class=charge slot=0 end=B not-gated reason=host-is-author-or-missing',
    'SHOT-LIFE-ACCOUNTED class=beam slot=0 end=C not-gated reason=carrier-not-flight-driven',
    'SHOT-LIFE-ACCOUNTING file=<ACCOUNTING> rows=21 (never changes a red/green verdict)'
) @(
    'SHOT-LIFE-RED',
    'SHOT-LIFE-FAIL'
) 'SHOT-LIFE-OK cells=60 eligible=48 file=<RUNDIR>\shot-lifetime.tsv' {
    param($dir)
    @(
        (Check-RowCount (Join-Path $dir 'shot-lifetime.tsv') 61 'shot-lifetime.tsv lines'),
        (Check-RowCount (Join-Path $dir 'shot-lifetime-summary.tsv') 21 'shot-lifetime-summary.tsv lines'),
        (Check-Cell (Join-Path $dir 'shot-lifetime.tsv') 'A' 'charge' '1' @{ stage = '1'; lifeMs = '900'; travel = '12.5'; samples = '30'; eligible = 'True'; exclusion = ''; entry = 'charge:BSG'; carrier = 'sprite'; role = 'A' }),
        (Check-Cell (Join-Path $dir 'shot-lifetime.tsv') 'B' 'beam' '2' @{ eligible = 'False'; exclusion = 'carrier-not-flight-driven' }),
        (Check-SummaryRow (Join-Path $dir 'shot-lifetime-summary.tsv') 'charge' 'B' @{ samples = '3'; lifeMsP50 = '900'; travelP50 = '12.5'; earlyRetire = '0'; lifeRatioVsHost = '1'; travelRatioVsHost = '1' })
    )
}

# ---------------------------------------------------------------- 2. a client truncated a life to 40%
# B drew slot 2's charge shot for 360 ms where the host measured 900 ms: red, and the red names the
# class, the slot, the host, the client and the ratio.  Note the class-level P50 stays 900 - the
# per-cell rule is the only thing that can see it (the P5 column and earlyRetire land it in the artefact).

Invoke-Case 'red-truncated-life' @{ 'B.s1.slot2' = @{ observedMs = '360' } } 1 'exit=1,verdict=FAIL,red=1' @(
    'SHOT-LIFE-RED class=charge slot=2 host=A client=B hostLifeMs=900 clientLifeMs=360 lifeRatio=0.4',
    '(criterion: client life below 0.6x host or client travel below 0.6x host)',
    'SHOT-LIFE-SUMMARY class=charge end=B samples=3 lifeMsP50=900 lifeMsP5=360 travelP50=12.5 travelP5=12.5 earlyRetire=1 lifeRatioVsHost=1 travelRatioVsHost=1',
    'SHOT-LIFE-ACCOUNTING file=<ACCOUNTING> rows=21 (never changes a red/green verdict)'
) @(
    'SHOT-LIFE-OK',
    'SHOT-LIFE-ACCOUNTED class=charge slot=2 end=B'
) 'SHOT-LIFE-FAIL reasons=1 cells=60 eligible=48 run=<RUNDIR>' {
    param($dir)
    @(
        (Check-Cell (Join-Path $dir 'shot-lifetime.tsv') 'B' 'charge' '2' @{ lifeMs = '360'; travel = '12.5'; samples = '30'; eligible = 'True'; exclusion = '' }),
        (Check-SummaryRow (Join-Path $dir 'shot-lifetime-summary.tsv') 'charge' 'B' @{ samples = '3'; lifeMsP5 = '360'; earlyRetire = '1'; lifeRatioVsHost = '1' })
    )
}

# ---------------------------------------------------------------- 3. a client truncated travel to 32%
# Life is identical (900/900, ratio 1) and only the displacement is cut: 4.0 units against the host's
# 12.5.  This is the cross-check that the travel dimension gates on its own.

Invoke-Case 'red-truncated-travel' @{ 'B.s4.slot2' = @{ travelUnits = '4' } } 1 'exit=1,verdict=FAIL,red=1' @(
    'SHOT-LIFE-RED class=summon slot=2 host=A client=B hostLifeMs=900 clientLifeMs=900 lifeRatio=1 hostTravel=12.5 clientTravel=4 travelRatio=0.32',
    'SHOT-LIFE-SUMMARY class=summon end=B samples=3 lifeMsP50=900 lifeMsP5=900 travelP50=12.5 travelP5=4 earlyRetire=1 lifeRatioVsHost=1 travelRatioVsHost=1'
) @(
    'SHOT-LIFE-OK',
    'lifeRatio=0.4'
) 'SHOT-LIFE-FAIL reasons=1 cells=60 eligible=48 run=<RUNDIR>' {
    param($dir)
    @(
        (Check-Cell (Join-Path $dir 'shot-lifetime.tsv') 'B' 'summon' '2' @{ travel = '4'; lifeMs = '900'; eligible = 'True'; exclusion = '' }),
        (Check-SummaryRow (Join-Path $dir 'shot-lifetime-summary.tsv') 'summon' 'B' @{ travelP5 = '4'; travelP50 = '12.5'; earlyRetire = '1'; travelRatioVsHost = '1' })
    )
}

# ---------------------------------------------------------------- 4. a cell that only sampled once
# samples=1 means "not measured", not "not moving": the cell must be accounted as insufficient-motion-
# samples and the run must stay green (a one-frame reading may not produce a red).

Invoke-Case 'insufficient-samples' @{ 'B.s2.slot2' = @{ samples = 1 } } 0 'exit=0,verdict=OK,red=0' @(
    'SHOT-LIFE-ACCOUNTED class=secondary slot=2 end=B not-gated reason=insufficient-motion-samples lifeMs=900 travel=12.5 samples=1',
    'SHOT-LIFE-SUMMARY class=secondary end=B samples=2 lifeMsP50=900 lifeMsP5=900 travelP50=12.5 travelP5=12.5 earlyRetire=0 lifeRatioVsHost=1 travelRatioVsHost=1',
    'SHOT-LIFE-ACCOUNTING file=<ACCOUNTING> rows=22 (never changes a red/green verdict)'
) @(
    'SHOT-LIFE-RED',
    'SHOT-LIFE-FAIL'
) 'SHOT-LIFE-OK cells=60 eligible=47 file=<RUNDIR>\shot-lifetime.tsv' {
    param($dir)
    @(
        (Check-Cell (Join-Path $dir 'shot-lifetime.tsv') 'B' 'secondary' '2' @{ samples = '1'; lifeMs = '900'; eligible = 'False'; exclusion = 'insufficient-motion-samples' }),
        (Check-SummaryRow (Join-Path $dir 'shot-lifetime-summary.tsv') 'secondary' 'B' @{ samples = '2'; earlyRetire = '0' })
    )
}

# ---------------------------------------------------------------- 5. the host is the author
# A owns slot 0, so no host replica reading of that instance exists at all.  B's truncated 100 ms
# reading of its own teammate's shot is still a reading (the class-level P5 and earlyRetire see it),
# but it may never red: there is nothing to compare it against.

Invoke-Case 'host-is-author' @{ 'B.s1.slot0' = @{ observedMs = '100' } } 0 'exit=0,verdict=OK,red=0' @(
    'SHOT-LIFE-ACCOUNTED class=charge slot=0 end=B not-gated reason=host-is-author-or-missing (this instance has no host replica reading; the fixture does not measure the author''s own native life)',
    'SHOT-LIFE-ACCOUNTED class=charge slot=0 end=D not-gated reason=host-is-author-or-missing',
    'SHOT-LIFE-SUMMARY class=charge end=B samples=3 lifeMsP50=900 lifeMsP5=100 travelP50=12.5 travelP5=12.5 earlyRetire=1 lifeRatioVsHost=1 travelRatioVsHost=1'
) @(
    'SHOT-LIFE-RED',
    'SHOT-LIFE-FAIL'
) 'SHOT-LIFE-OK cells=60 eligible=48 file=<RUNDIR>\shot-lifetime.tsv' {
    param($dir)
    @(
        (Check-Cell (Join-Path $dir 'shot-lifetime.tsv') 'B' 'charge' '0' @{ lifeMs = '100'; eligible = 'True'; exclusion = '' })
    )
}

# ---------------------------------------------------------------- 6. an entry that dies with its parent
# `secondary:on-death` is short by design (it is spawned by the parent's death), so a truncated client
# reading of it is accounted, never red.

Invoke-Case 'excluded-entry' @{ 'B.s2.slot3' = @{ entry = 'secondary:on-death'; observedMs = '100' } } 0 'exit=0,verdict=OK,red=0' @(
    'SHOT-LIFE-ACCOUNTED class=secondary slot=3 end=B not-gated reason=design-spawn-and-die lifeMs=100 travel=12.5 samples=30',
    'SHOT-LIFE-ACCOUNTING file=<ACCOUNTING> rows=22 (never changes a red/green verdict)'
) @(
    'SHOT-LIFE-RED',
    'SHOT-LIFE-FAIL'
) 'SHOT-LIFE-OK cells=60 eligible=47 file=<RUNDIR>\shot-lifetime.tsv' {
    param($dir)
    @(
        (Check-Cell (Join-Path $dir 'shot-lifetime.tsv') 'B' 'secondary' '3' @{ entry = 'secondary:on-death'; lifeMs = '100'; eligible = 'False'; exclusion = 'design-spawn-and-die' })
    )
}

# ---------------------------------------------------------------- 7. a mesh (hold-driven) carrier
# An explicit carrier=mesh on an otherwise sprite stage: the beam's duration is driven by how long the
# trigger is held and its geometry is judged by the meshes fixture, so the reading is accounted here.

Invoke-Case 'excluded-carrier' @{ 'B.s1.slot3' = @{ carrier = 'mesh'; litPixels = 0; changedPixels = 40
        meshVertices = 350; pixelSource = 'mesh@edge-difference'; observedMs = '100' } } 0 'exit=0,verdict=OK,red=0' @(
    'SHOT-LIFE-ACCOUNTED class=charge slot=3 end=B not-gated reason=carrier-not-flight-driven lifeMs=100 travel=12.5 samples=30'
) @(
    'SHOT-LIFE-RED',
    'SHOT-LIFE-FAIL'
) 'SHOT-LIFE-OK cells=60 eligible=47 file=<RUNDIR>\shot-lifetime.tsv' {
    param($dir)
    @(
        (Check-Cell (Join-Path $dir 'shot-lifetime.tsv') 'B' 'charge' '3' @{ carrier = 'mesh'; lifeMs = '100'; eligible = 'False'; exclusion = 'carrier-not-flight-driven' })
    )
}

# ---------------------------------------------------------------- 8. a declared gap / scan
# expect=reported is the fixture declaring "this class is a scan, not a visible shot": a short reading
# of it is a declared gap, not a truncation.

Invoke-Case 'declared-gap' @{ 'B.s1.slot3' = @{ expect = 'reported'; reason = 'no-capability'; fire = 'scan'
        allowed = 'none,no-capability'; verdict = 'RED(no-capability)'; shared = 0; moving = 0; scanned = 41
        observedMs = '100' } } 0 'exit=0,verdict=OK,red=0' @(
    'SHOT-LIFE-ACCOUNTED class=charge slot=3 end=B not-gated reason=declared-gap-or-scan lifeMs=100 travel=12.5 samples=30'
) @(
    'SHOT-LIFE-RED',
    'SHOT-LIFE-FAIL'
) 'SHOT-LIFE-OK cells=60 eligible=47 file=<RUNDIR>\shot-lifetime.tsv' {
    param($dir)
    @(
        (Check-Cell (Join-Path $dir 'shot-lifetime.tsv') 'B' 'charge' '3' @{ expect = 'reported'; reason = 'no-capability'; eligible = 'False'; exclusion = 'declared-gap-or-scan' }),
        (Check-SummaryRow (Join-Path $dir 'shot-lifetime-summary.tsv') 'charge' 'B' @{ samples = '2' })
    )
}

# ---------------------------------------------------------------- 9. a rule red the visibility gate owns
# reason=no-replica with expect=visible is a visibility failure (the replica never existed), reported by
# the shots-class gate.  Here it must be accounted with the reason spelled out, never double-red.

Invoke-Case 'rule-red' @{ 'B.s2.slot3' = @{ reason = 'no-replica'; verdict = 'RED(no-replica)'; shared = 0
        observedMs = '100' } } 0 'exit=0,verdict=OK,red=0' @(
    'SHOT-LIFE-ACCOUNTED class=secondary slot=3 end=B not-gated reason=rule-red-or-gap:no-replica lifeMs=100 travel=12.5 samples=30'
) @(
    'SHOT-LIFE-RED',
    'SHOT-LIFE-FAIL'
) 'SHOT-LIFE-OK cells=60 eligible=47 file=<RUNDIR>\shot-lifetime.tsv' {
    param($dir)
    @(
        (Check-Cell (Join-Path $dir 'shot-lifetime.tsv') 'B' 'secondary' '3' @{ reason = 'no-replica'; verdict = 'RED(no-replica)'; eligible = 'False'; exclusion = 'rule-red-or-gap:no-replica' })
    )
}

# ---------------------------------------------------------------- 10. a run with no stage tables
# A profile that never reached the shots stage: the gate must say NOT-RUN and exit non-zero instead of
# reporting a green run over zero cells.

$noRunCase = 'no-stage-tables'
$noRunDir = New-ShotRun $noRunCase @{} -NoTables
$noRunResult = Invoke-Gate $noRunDir
$noRunChecks = New-Object System.Collections.Generic.List[string]
$missing = New-Object System.Collections.Generic.List[string]
foreach ($end in $ends) { foreach ($stage in 1..5) { $missing.Add($end + '/shot-class-' + $stage + '.tsv') } }
$notRunLine = 'SHOT-LIFE-NOT-RUN no shot-class stage tables under ' + $noRunDir + ' (' + ($missing -join ', ') + ')'
$noRunChecks.Add((Check-Exit $noRunResult.ExitCode 1))
$noRunChecks.Add((Check-Contains $noRunResult.Lines ('SHOT-LIFE-NOT-RUN no shot-class stage tables under ' + $noRunDir)))
$noRunChecks.Add((Check-Absent $noRunResult.Lines 'SHOT-LIFE-OK'))
$noRunChecks.Add((Check-Absent $noRunResult.Lines 'SHOT-LIFE-ACCOUNTING'))
$noRunChecks.Add((Check-Last $noRunResult.Lines $notRunLine))
Add-Verdict $noRunCase 'exit=1,verdict=NOT-RUN,red=0' (Describe-Result $noRunResult) (Join-Checks $noRunChecks)

# ---------------------------------------------------------------- 11. the accounting artefact
# An accounted reading must land in <Run>/gate-accounting.tsv: the fixed header, one row per reading,
# each row naming the run, the gate and the reading that mentions the class it came from.

Invoke-Case 'accounting-file' @{ 'B.s2.slot2' = @{ samples = 1 } } 0 'exit=0,verdict=OK,red=0' @(
    'SHOT-LIFE-ACCOUNTING file=<ACCOUNTING> rows=22 (never changes a red/green verdict)'
) @(
    'SHOT-LIFE-RED'
) 'SHOT-LIFE-OK cells=60 eligible=47 file=<RUNDIR>\shot-lifetime.tsv' {
    param($dir)
    @(
        (Check-Accounting (Join-Path $dir 'gate-accounting.tsv') $dir 'class=secondary' 1),
        (Check-RowCount (Join-Path $dir 'gate-accounting.tsv') 23 'gate-accounting.tsv lines')
    )
}

Write-Output ('SHOT-LIFE-TEST-DIR ' + $out)
Write-Output ("SHOT_LIFE_TEST {0} cases OK, {1} mismatched" -f $script:Passed, $script:Failed)
if ($script:Failed -ne 0) { exit 1 }
exit 0
}
finally { Remove-LifetimeOutput }
