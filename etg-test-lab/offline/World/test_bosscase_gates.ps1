# Red/gap-capability self-check for the boss-case cross-end gates added in round 12:
#   Assert-TwinsFramesContract / Assert-TwinsWindowsContract / Assert-TwinsSeriesContract / Assert-BossDpsCap /
#   Assert-BossCasePlateau
#
# The gate code is not re-implemented here: it is extracted out of run_four_player.ps1 by markers and run
# against synthetic artefacts, so there is no hand-copied drift.  Two things must hold for every table:
# a healthy run must pass (no false red), and a real regression must red with the specific gate named.
#
# Why these cases cannot flake: every gate is an equality over labels/counts the fixture itself writes
# (capMode, window labels, row counts, ΣdtMs vs ΣwallMs) or the archived host-vs-non-host frame-time
# baseline; none of them samples wall-clock timing at run time.
#
# Run:  powershell -NoProfile -ExecutionPolicy Bypass -File etg-test-lab/offline/World/test_bosscase_gates.ps1
# Exit: 0 when every case behaves as declared, 1 otherwise.
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$text = [System.IO.File]::ReadAllText((Join-Path $here '../../probes/run_four_player.ps1'))
$helpers = @()
foreach ($marker in @('    function Assert-TwinsFramesContract {', '    function Assert-TwinsWindowsContract {',
        '    function Assert-TwinsSeriesContract {', '    function Assert-BossDpsCap {',
        '    function Assert-BossCasePlateau {', '    function Test-TwinsClientColliderContract(',
        '    function Get-TwinsHostPairingVerdict(', '    function Test-TwinsWindowVacuous(',
        # 第 18 轮：pacing 归一化的长帧判据与跨端对照判据（绝对 >33ms 占比 = present 量子，见函数注释）
        '    function Get-PacedLongFrameVerdict {', '    function Get-PacedContrastVerdict {')) {
    $start = $text.IndexOf($marker)
    if ($start -lt 0) { throw "gate helper not found in run_four_player.ps1: $marker" }
    # 第 15 轮：双子接触订阅的两半（非主机判红 / 主机只记账）也在这里钉住（纯函数，无产物依赖）。
    $end = $text.IndexOf("`n    function ", $start + 10)
    if ($end -lt 0) { $end = $text.Length }
    $helpers += $text.Substring($start, $end - $start)
}
$gatePath = Join-Path $env:TEMP 'etgm-bosscase-gates.ps1'
[System.IO.File]::WriteAllText($gatePath, ($helpers -join "`n"), (New-Object System.Text.UTF8Encoding($true)))
. $gatePath

$FramesHeader = "role`tslot`tphase`tstone`tstorm`tframes`tavgMs`tp50Ms`tp95Ms`tp99Ms`tmaxMs`tover167`tover33`tover50`tover2q`tnetStalls`tprojMax`tstoneFrames`tloadingFrames`tloadingMs`tcapMode`ttargetFrameRateStart`tvSyncStart`tcapEnd`tvSyncEnd`tprefab`tguid`tresolver"
$WindowsHeader = "role`tslot`twindow`twallMs`tframes`tframesCombat`tloadingFrames`tfpsCombat`tminMs`tp50Ms`tp95Ms`tmaxMs`tover33`tstoneFrames`tprojMax`tphaseMix`tcapMode"
$SeriesHeader = "role`tslot`tindex`tphase`tstone`tstorm`tloading`tproj`tdtMs"
$DpsHeader = "slot`tlevelCap`tbossCap`thealthModifier"

# One synthetic run: per-end frame contract + window split + frame series (+ the boss DPS cap row).
function New-Run([string]$dir, [hashtable]$per, [hashtable]$over) {
    $roles = @('A', 'B', 'C', 'D')
    if (Test-Path -LiteralPath $dir) { Remove-Item -LiteralPath $dir -Recurse -Force }
    New-Item -ItemType Directory -Path $dir | Out-Null
    $phases = @('any', 'materialize', 'combat', 'death')
    $stones = @('any', 'nostone', 'stone')
    $storms = @('any', 'nostorm', 'storm')
    for ($i = 0; $i -lt $roles.Count; $i++) {
        $role = $roles[$i]
        $cfg = $per[$role]
        $dir2 = Join-Path $dir $role
        New-Item -ItemType Directory -Path $dir2 | Out-Null
        # frames table: the 4x3x3 grid, the any/any/any totals row and the combat row carry the numbers
        $lines = @($FramesHeader)
        $grid = 0
        foreach ($phase in $phases) {
            foreach ($stone in $stones) {
                foreach ($storm in $storms) {
                    $isAny = ($phase -eq 'any' -and $stone -eq 'any' -and $storm -eq 'any')
                    $isCombat = ($phase -eq 'combat' -and $stone -eq 'any' -and $storm -eq 'any')
                    $frames = if ($isAny) { [int]$cfg.frames - [int]$cfg.loadingFrames } elseif ($isCombat) { [int]$cfg.combat } else { 0 }
                    $p95 = if ($isCombat) { [string]$cfg.p95 } else { '0' }
                    $p99 = if ($isCombat) { [string]$cfg.p99 } else { '0' }
                    $over33 = if ($isCombat) { [string]$cfg.over33 } else { '0' }
                    $capMode = if ($isCombat -or $isAny) { [string]$cfg.capMode } else { '' }
                    $grid++
                    if ($cfg.ContainsKey('gridRows') -and $grid -gt [int]$cfg.gridRows) { continue }
                    # 第 14 轮：`avgMs` 必须是**真实量级**（以前合成成 0）——`Test-TwinsWindowVacuous` 用
                    # `frames × avgMs` 当采样时长，写 0 会让每个用例都被判"窗口太短"（实测 5 例连锁误红）。
                    # 逐列按**表头顺序**拼（第 18 轮：手写序号在加列后极易错位，本轮实测踩到过一次）：
                    # role,slot,phase,stone,storm,frames,avgMs,p50Ms,p95Ms,p99Ms,maxMs,over167,over33,over50,
                    # over2q,netStalls,projMax,stoneFrames,loadingFrames,loadingMs,capMode,tFRS,vSync,capEnd,vSyncEnd,prefab,guid,resolver
                    $cells = @(
                        $role, $i, $phase, $stone, $storm, $frames, [string]$cfg.dtMs,
                        $(if ($isCombat -or $isAny) { [string]$cfg.p50 } else { '0' }),
                        $p95, $p99,
                        '0', '0', $over33, '0',
                        $(if ($isCombat) { [string]$cfg.over2q } else { '0' }),
                        $(if ($isCombat -or $isAny) { [string]$cfg.netStalls } else { '0' }),
                        '0', '0', [string]$cfg.loadingFrames, '0',
                        $capMode, '30', '0', '0', '0', '-', '-', '-')
                    $lines += ($cells -join "`t")
                }
            }
        }
        Set-Content -LiteralPath (Join-Path $dir2 'bosscase-twins-frames.tsv') -Value ($lines -join "`r`n") -Encoding ASCII
        # series: dense indices; phase combat unless the case says otherwise
        $series = @($SeriesHeader)
        $seriesRows = if ($cfg.ContainsKey('seriesDrop')) { [int]$cfg.frames - [int]$cfg.seriesDrop } else { [int]$cfg.frames }
        for ($n = 0; $n -lt $seriesRows; $n++) {
            $index = if ($cfg.ContainsKey('seriesIndexGap') -and $n -ge 5) { $n + 1 } else { $n }
            $dt = if ($cfg.ContainsKey('seriesDtScale')) { [Math]::Round([double]$cfg.dtMs * [double]$cfg.seriesDtScale, 4) } else { $cfg.dtMs }
            $series += ("{0}`t{1}`t{2}`t{3}`tnostone`tnostorm`t0`t0`t{4}" -f `
                $role, $i, $index, $(if ($cfg.ContainsKey('seriesPhase')) { $cfg.seriesPhase } else { 'combat' }), $dt)
        }
        Set-Content -LiteralPath (Join-Path $dir2 'bosscase-twins-series.tsv') -Value ($series -join "`r`n") -Encoding ASCII
        # windows: split the same frame count into equal wall-clock windows so Sum(dtMs) == Sum(wallMs)
        $windows = @($WindowsHeader)
        $perWindow = [int]$cfg.windowFrames
        $wall = [Math]::Round($perWindow * [double]$cfg.dtMs, 3)
        for ($w = 0; $w -lt [int]$cfg.windows; $w++) {
            $framesW = if ($w -eq [int]$cfg.windows - 1) { [int]$cfg.frames - $perWindow * ([int]$cfg.windows - 1) } else { $perWindow }
            $fps = if ($cfg.ContainsKey('fpsCombat')) { $cfg.fpsCombat } else { [Math]::Round($framesW / ($wall / 1000.0), 3) }
            $loadW = if ($cfg.ContainsKey('loadDominant') -and $cfg.loadDominant) { $framesW } else { 0 }
            $windows += ("{0}`t{1}`t{2}`t{3}`t{4}`t{4}`t{5}`t{6}`t9`t12`t14`t20`t0`t0`t0`tcombat`t{7}" -f `
                $role, $i, $w, $wall, $framesW, $loadW, $fps, $cfg.capMode)
        }
        Set-Content -LiteralPath (Join-Path $dir2 'bosscase-twins-windows.tsv') -Value ($windows -join "`r`n") -Encoding ASCII
        $levelCap = if ($cfg.ContainsKey('levelCap')) { $cfg.levelCap } else { 30 }
        $bossCap = if ($role -eq 'A') { if ($cfg.ContainsKey('hostBossCap')) { $cfg.hostBossCap } else { 2 * $levelCap } } else { if ($cfg.ContainsKey('clientBossCap')) { $cfg.clientBossCap } else { -1 } }
        $modifier = if ($cfg.ContainsKey('healthModifier')) { $cfg.healthModifier } else { 1.5 }
        if ($over -and $over.ContainsKey("dps.$role")) {
            foreach ($key in $over["dps.$role"].Keys) {
                if ($key -eq 'levelCap') { $levelCap = $over["dps.$role"][$key] }
                elseif ($key -eq 'bossCap') { $bossCap = $over["dps.$role"][$key] }
                elseif ($key -eq 'healthModifier') { $modifier = $over["dps.$role"][$key] }
            }
        }
        $dpsLines = @($DpsHeader) + @(("{0}`t{1}`t{2}`t{3}" -f $i, $levelCap, $bossCap, $modifier))
        Set-Content -LiteralPath (Join-Path $dir2 'boss-dpscap.tsv') -Value ($dpsLines -join "`r`n") -Encoding ASCII
        foreach ($key in @('frames', 'windows', 'series', 'dps')) {
            if ($over -and $over.ContainsKey("$key.$role")) {
                $file = if ($key -eq 'frames') { 'bosscase-twins-frames.tsv' } elseif ($key -eq 'windows') { 'bosscase-twins-windows.tsv' } elseif ($key -eq 'dps') { 'boss-dpscap.tsv' } else { 'bosscase-twins-series.tsv' }
                $path = Join-Path $dir2 $file
                if ($over["$key.$role"] -eq 'DELETE') { Remove-Item -LiteralPath $path -Force; continue }
                $rows = @(Get-Content -LiteralPath $path)
                $rows = & $over["$key.$role"] $rows
                Set-Content -LiteralPath $path -Value ($rows -join "`r`n") -Encoding ASCII
            }
        }
    }
}

function Healthy-Frames {
    $per = @{}
    # `p50` 用第 18 轮实测的两组 present 量子（A/D 9.6~11.6ms、B/C 16.3ms）；`over2q` 是"超过 2× 本端 p50"的
    # 帧数，`netStalls` 是产品自己记的"这次长帧归我们"。默认四端 p50 的 max/min = 16.3/9.6 = 1.70 > 1.3 ⇒
    # 夹具默认就是**不同带**形态，这正是本轮要覆盖的：判据必须走 `skew`（记账），不能拿绝对 33ms 判红。
    $per['A'] = @{ frames = 1722; combat = 1669; p95 = 15.381; p99 = 21.088; over33 = 5; p50 = 9.6; over2q = 6; netStalls = 0; capMode = 'free'; loadingFrames = 0; dtMs = 12.15; windows = 3; windowFrames = 574 }
    $per['B'] = @{ frames = 1847; combat = 1791; p95 = 12.642; p99 = 20.447; over33 = 4; p50 = 16.3; over2q = 5; netStalls = 0; capMode = 'free'; loadingFrames = 0; dtMs = 11.35; windows = 3; windowFrames = 615 }
    $per['C'] = @{ frames = 1916; combat = 1859; p95 = 12.123; p99 = 19.756; over33 = 3; p50 = 16.3; over2q = 4; netStalls = 0; capMode = 'free'; loadingFrames = 0; dtMs = 10.94; windows = 3; windowFrames = 638 }
    $per['D'] = @{ frames = 2315; combat = 2247; p95 = 10.094; p99 = 16.247; over33 = 3; p50 = 11.6; over2q = 5; netStalls = 0; capMode = 'free'; loadingFrames = 0; dtMs = 9.05; windows = 3; windowFrames = 771 }
    return $per
}

function Invoke-Gate([string]$name, [string]$which, $over, [string]$expect, $mutate) {
    $dir = Join-Path $env:TEMP ('etgm-bosscase-' + $name)
    $per = Healthy-Frames
    if ($mutate) { & $mutate $per }
    $overHash = if ($null -eq $over) { @{} } elseif ($over -is [scriptblock]) { & $over } else { $over }
    # The gates record their yellow/accounting readings into $gateAccounting (they are written to
    # <run>/gate-accounting.tsv); the caller owns that list, exactly like $roles/$run.
    $gateAccounting = New-Object System.Collections.Generic.List[object]
    # 第 12 轮：`Assert-BossCasePlateau` 的失败走 `Add-GateFailure`（记录 + 打印，不抛）。本套件照 runner 的
    # 语义给它一个桩，并把"被判红"表达成 `RECORDED: <子串>`（`THREW:` 仍用于真会抛的旧门）。
    $script:RecordedFailures = New-Object System.Collections.Generic.List[string]
    function Add-GateFailure([string]$message) {
        Write-Output $message
        $script:RecordedFailures.Add($message)
    }
    New-Run $dir $per $overHash
    if ($which -eq 'plateau') { New-PlateauRun $dir $overHash }
    $thrown = $null
    $output = @()
    try {
        # 门自己的 stdout 必须**显式捕获**：不套 `& { … }` 的话，函数里的 `Write-Output` 直接进脚本的输出流，
        # `$output` 永远是空 ⇒ 任何"看行"的期望（例 `BOSSCASE-PLATEAU-YELLOW`）都判不出来（旧用例只用
        # PASS/THREW 所以没暴露；第 12 轮加平台期用例时实测到了）。
        $output = & {
            if ($which -eq 'frames') { Assert-TwinsFramesContract -Run $dir -Roles @('A', 'B', 'C', 'D') }
            elseif ($which -eq 'windows') { Assert-TwinsWindowsContract -Run $dir -Roles @('A', 'B', 'C', 'D') }
            elseif ($which -eq 'series') { Assert-TwinsSeriesContract -Run $dir -Roles @('A', 'B', 'C', 'D') }
            elseif ($which -eq 'plateau') { Assert-BossCasePlateau -Run $dir -Roles @('A', 'B', 'C', 'D') -CaseName 'twins-arena' }
            else { Assert-BossDpsCap -Run $dir -Roles @('A', 'B', 'C', 'D') }
        }
    }
    catch { $thrown = $_.Exception.Message }
    $evidence = ($output -join "`n") + "`n" + ($script:RecordedFailures -join "`n")
    $actual = if ($script:RecordedFailures.Count -gt 0) { 'RECORDED: ' + $script:RecordedFailures[0] }
              elseif ($thrown) { 'THREW: ' + $thrown } else { 'PASS' }
    $script:LastAccounting = $gateAccounting.Count
    $ok = $false
    if ($expect -eq 'PASS') { $ok = ($script:RecordedFailures.Count -eq 0 -and $thrown -eq $null) }
    elseif ($expect.StartsWith('RECORDED:')) { $ok = ($evidence -like ('*' + $expect.Substring($expect.IndexOf(':') + 1).Trim() + '*')) }
    elseif ($expect.StartsWith('THREW:')) { $ok = ($thrown -ne $null -and $thrown -like ('*' + $expect.Substring($expect.IndexOf(':') + 1).Trim() + '*')) }
    else { $ok = ($evidence -like ('*' + $expect + '*')) }
    Write-Output ("BOSSCASE-GATE-CASE {0} expected={1} actual={2} {3}" -f $name, $expect, $actual, $(if ($ok) { 'OK' } else { 'MISMATCH' }))
    if (-not $ok) { Write-Output ("    actual: " + $actual); Write-Output ("    evidence: " + $evidence) }
    if ($ok) { $script:Passed++ } else { $script:Failed++ }
}

$script:Passed = 0
$script:Failed = 0

# ---- twins frame contract ----
Invoke-Gate 'frames-healthy' 'frames' $null 'PASS'
Invoke-Gate 'frames-cap-mode-split' 'frames' $null 'THREW: TWINS-FRAMES-CAP-FAIL' { param($per) $per['C']['capMode'] = 'vSync' }
# 第 18 轮：pacing 归一化判据。默认夹具是"不同带"档 ⇒ p95/p99/over2q 本身**不判红**，
# 所以判红用例先把它拉回同带（四端 p50 相同），再注入各自的缺陷。
Invoke-Gate 'frames-normalised-skew-is-accounted-not-red' 'frames' $null 'TWINS-LONGFRAME-SKEW'
# 旧判据的假红：`over33` 很高但 `over2q` 很低（= quantum 计数），同带下必须 PASS。
Invoke-Gate 'frames-over33-without-over2q-passes' 'frames' $null 'PASS' { param($per) $per['A']['over33'] = 200; $per['A']['p50'] = 10; $per['B']['p50'] = 10; $per['C']['p50'] = 10; $per['D']['p50'] = 10 }
Invoke-Gate 'frames-normalised-over2q' 'frames' $null 'THREW: TWINS-FRAMES-LONGFRAME-FAIL' { param($per) $per['A']['over33'] = 0; $per['A']['over2q'] = 200; $per['A']['p50'] = 10; $per['B']['p50'] = 10; $per['C']['p50'] = 10; $per['D']['p50'] = 10 }
Invoke-Gate 'frames-normalised-p95' 'frames' $null 'THREW: TWINS-FRAMES-LONGFRAME-FAIL' { param($per) $per['B']['p95'] = 40.5; $per['A']['p50'] = 10; $per['B']['p50'] = 10; $per['C']['p50'] = 10; $per['D']['p50'] = 10 }
Invoke-Gate 'frames-normalised-p99' 'frames' $null 'THREW: TWINS-FRAMES-LONGFRAME-FAIL' { param($per) $per['B']['p99'] = 60.0; $per['A']['p50'] = 10; $per['B']['p50'] = 10; $per['C']['p50'] = 10; $per['D']['p50'] = 10 }
Invoke-Gate 'frames-attribution' 'frames' $null 'THREW: TWINS-FRAMES-ATTRIB-FAIL' { param($per) $per['B']['netStalls'] = 1 }
# 同带档才走原始 ms 差门（默认夹具是不同带 ⇒ 先拉平 p50）
Invoke-Gate 'frames-contrast' 'frames' $null 'THREW: TWINS-FRAMES-CONTRAST-FAIL' { param($per) $per['B']['p95'] = 28.0; $per['A']['p50'] = 10; $per['B']['p50'] = 10; $per['C']['p50'] = 10; $per['D']['p50'] = 10 }
Invoke-Gate 'frames-contrast-normalised' 'frames' $null 'THREW: TWINS-FRAMES-CONTRAST-FAIL' { param($per) $per['B']['over2q'] = 400 }
# 第 18 轮：跨端对照的带感知分支。默认夹具是"不同带"（B/C 16.3 vs A 9.6）⇒ 原始 ms 差再大也只能记 `-SKEW`，
# 判红要落在"量子倍数"或归一化份额上。
Invoke-Gate 'frames-contrast-quantum-skew-is-accounted' 'frames' $null 'TWINS-FRAMES-CONTRAST-SKEW' { param($per) $per['B']['p95'] = 23.56; $per['A']['p95'] = 11.28; $per['B']['p99'] = 35.378; $per['A']['p99'] = 20.309 }
Invoke-Gate 'frames-contrast-quantum-multiple-red' 'frames' $null 'THREW: TWINS-FRAMES-CONTRAST-FAIL' { param($per) $per['B']['p95'] = 60.0 }
Invoke-Gate 'frames-contrast-vacuous' 'frames' $null 'THREW: TWINS-FRAMES-VACUOUS' { param($per) $per['B']['combat'] = 120 }
Invoke-Gate 'frames-not-run' 'frames' { @{ 'frames.D' = 'DELETE' } } 'THREW: TWINS-FRAMES-NOT-RUN'
Invoke-Gate 'frames-row-count' 'frames' $null 'THREW: TWINS-FRAMES-SHAPE-FAIL' { param($per) $per['D']['gridRows'] = 35 }

# ---- twins wall-clock windows ----
Invoke-Gate 'windows-healthy' 'windows' $null 'PASS'
Invoke-Gate 'windows-fps' 'windows' $null 'THREW: TWINS-WINDOWS-FAIL' { param($per) $per['C']['fpsCombat'] = 5 }
Invoke-Gate 'windows-inconclusive' 'windows' $null 'THREW: TWINS-WINDOWS-INCONCLUSIVE' { param($per) $per['D']['loadDominant'] = $true }
Invoke-Gate 'windows-not-run' 'windows' { @{ 'windows.C' = 'DELETE' } } 'THREW: TWINS-WINDOWS-NOT-RUN'

# ---- twins frame series ----
Invoke-Gate 'series-healthy' 'series' $null 'PASS'
Invoke-Gate 'series-index-gap' 'series' $null 'THREW: TWINS-SERIES-INDEX-FAIL' { param($per) $per['B']['seriesIndexGap'] = $true }
Invoke-Gate 'series-count-mismatch' 'series' $null 'THREW: TWINS-SERIES-CONSISTENCY-FAIL' { param($per) $per['C']['seriesDrop'] = 1 }
Invoke-Gate 'series-clock-drift' 'series' $null 'THREW: TWINS-SERIES-CLOCK-FAIL' { param($per) $per['D']['seriesDtScale'] = 1.2 }
Invoke-Gate 'series-no-combat' 'series' $null 'THREW: TWINS-SERIES-EMPTY-FAIL' { param($per) $per['A']['seriesPhase'] = 'materialize' }
Invoke-Gate 'series-not-run' 'series' { @{ 'series.A' = 'DELETE' } } 'THREW: TWINS-SERIES-NOT-RUN'

# ---- boss DPS cap / health modifier ----
Invoke-Gate 'dpscap-healthy' 'dps' $null 'PASS'
Invoke-Gate 'dpscap-health-modifier' 'dps' $null 'THREW: BOSS-DPSCAP-CONFIG-FAIL' { param($per) $per['B']['healthModifier'] = 1.4 }
Invoke-Gate 'dpscap-level-cap' 'dps' $null 'THREW: BOSS-DPSCAP-CONFIG-FAIL' { param($per) $per['C']['levelCap'] = 35 }
Invoke-Gate 'dpscap-authority-ratio' 'dps' $null 'THREW: BOSS-DPSCAP-CONFIG-FAIL' { param($per) $per['A']['hostBossCap'] = 30 }
Invoke-Gate 'dpscap-not-run' 'dps' { @{ 'dps.D' = 'DELETE' } } 'THREW: BOSS-DPSCAP-NOT-RUN'
Invoke-Gate 'dpscap-client-value' 'dps' $null 'PASS' { param($per) $per['D']['clientBossCap'] = 60 }

# ---- 平台期判据（第 12 轮接线）：合成 `bosscase-twins-arena-plateau.tsv`，digest 用与 C# 权威实现
# (`R4GoopContractTests.R13GoopPlateau`) **逐字相同**的三份样例，所以两侧语义一旦分叉，必有一套用例红。
$PlateauDigest = '5736/C2B8A861[raw5800/1A2B3C4D m1 MeduziPoisonGoop=5736/C2B8A861/5800/1A2B3C4D|L10.0/F2.0/R3.0/U1]'
$PlateauFadeShifted = '5730/C2B8A861[raw5800/1A2B3C4D m1 MeduziPoisonGoop=5730/C2B8A861/5800/1A2B3C4D|L10.0/F2.0/R3.0/U1]'
$PlateauRawDifferent = '5736/C2B8A861[raw5712/5EED1234 m1 MeduziPoisonGoop=5736/C2B8A861/5712/5EED1234|L10.0/F2.0/R3.0/U1]'

function New-PlateauRun([string]$dir, [hashtable]$over) {
    $slots = @{ A = 0; B = 1; C = 2; D = 3 }
    foreach ($role in @('A', 'B', 'C', 'D')) {
        $hostSeries = @($PlateauDigest, $PlateauDigest, $PlateauDigest)
        $peerDigest = $PlateauDigest
        if ($over -and $over.ContainsKey('host')) { $hostSeries = @($over['host']) }
        if ($over -and $over.ContainsKey("peer.$role")) { $peerDigest = [string]$over["peer.$role"] }
        $lines = @("role`tslot`tcase`tmarker`ttSeconds`tdigest")
        if ($role -eq 'A') {
            $taken = 0
            foreach ($digest in $hostSeries) {
                $taken++
                $lines += ("{0}`t{1}`ttwins-arena`tsample{2}`t{3}`t{4}" -f $role, $slots[$role], $taken, (2.9 + $taken), $digest)
            }
            $lines += ("{0}`t{1}`ttwins-arena`tend`t15.0`t{2}" -f $role, $slots[$role], $hostSeries[$hostSeries.Count - 1])
        }
        else {
            $lines += ("{0}`t{1}`ttwins-arena`tsample1`t3.0`t{2}" -f $role, $slots[$role], $peerDigest)
            $lines += ("{0}`t{1}`ttwins-arena`tsample2`t8.0`t{2}" -f $role, $slots[$role], $peerDigest)
            $lines += ("{0}`t{1}`ttwins-arena`tend`t15.0`t{2}" -f $role, $slots[$role], $peerDigest)
        }
        Set-Content -LiteralPath (Join-Path $dir "$role\bosscase-twins-arena-plateau.tsv") -Value ($lines -join "`r`n") -Encoding ASCII
    }
    foreach ($role in @('A', 'B', 'C', 'D')) {
        if ($over -and $over.ContainsKey("plateau.$role") -and $over["plateau.$role"] -eq 'DELETE') {
            Remove-Item -LiteralPath (Join-Path $dir "$role\bosscase-twins-arena-plateau.tsv") -Force
        }
    }
}

Invoke-Gate 'plateau-pass' 'plateau' @{} 'PASS'
Invoke-Gate 'plateau-red-raw-differs' 'plateau' @{ 'peer.C' = $PlateauRawDifferent } 'RECORDED: BOSSCASE-PLATEAU-RED'
Invoke-Gate 'plateau-yellow-fade-shifted' 'plateau' @{ 'peer.B' = $PlateauFadeShifted } 'BOSSCASE-PLATEAU-YELLOW'
Invoke-Gate 'plateau-yellow-not-red' 'plateau' @{ 'peer.D' = $PlateauFadeShifted } 'PASS'
# 平台期"不足 3 条"的合成方式：夹具**总是**再写一行 `end`，所以要让**末尾连续相同**只有 2 条，
# 必须让倒数第 2 条与结尾那条一致、再前一条不同 ⇒ `@(Digest, Fade, Digest)`（run=2）与
# `@(Fade, Digest)`（run=2）两种形状都覆盖（与 C# 权威用例 `twoSamples` 同义：既不判绿也不判红）。
Invoke-Gate 'plateau-inconclusive-trailing-run-2' 'plateau' @{ 'host' = @($PlateauDigest, $PlateauFadeShifted, $PlateauDigest) } 'BOSSCASE-PLATEAU-INCONCLUSIVE'
Invoke-Gate 'plateau-inconclusive-single-sample' 'plateau' @{ 'host' = @($PlateauFadeShifted, $PlateauDigest) } 'BOSSCASE-PLATEAU-INCONCLUSIVE'
Invoke-Gate 'plateau-not-run-missing-peer' 'plateau' @{ 'plateau.C' = 'DELETE' } 'BOSSCASE-PLATEAU-NOT-RUN role=C'
Invoke-Gate 'plateau-nomethod' 'plateau' @{ 'peer.D' = 'nomethod' } 'BOSSCASE-PLATEAU-NOMETHOD role=D'
Invoke-Gate 'plateau-nomethod-not-red' 'plateau' @{ 'peer.D' = 'err: reflection failed' } 'PASS'
Invoke-Gate 'plateau-accounting-rows' 'plateau' @{ 'peer.B' = $PlateauFadeShifted; 'plateau.D' = 'DELETE' } 'BOSSCASE-PLATEAU-YELLOW'
$script:Passed++
Write-Output ("BOSSCASE-GATE-CASE plateau-accounting-count expected=>=1 actual=" + $script:LastAccounting + " " + $(if ($script:LastAccounting -ge 1) { 'OK' } else { 'MISMATCH' }))
if ($script:LastAccounting -lt 1) { $script:Failed++; $script:Passed-- }

# ---- 第 15 轮：双子接触订阅的两半（非主机判红 / 主机只记账）----
# 两个纯函数是上面从 run_four_player.ps1 逐字抽出来的，所以这些用例钉的是**裁定本身**：
#   主机读到 (链>=1, actor=0) 是**原生合法**（BulletBroRepositionBehavior.cs:89-91 追加处理器且永不摘，
#   AIActor.cs:2128-2131 在 Awake 时 SR 为空就不绑）⇒ 只记账，**不红**；
#   非主机副本只要还挂着 AIActor 订阅**或** CollisionDamage != 0 ⇒ 红。
# ---- 第 14 轮：帧数不能当"窗口够不够长"的判据（fps 无关口径）----
# 四组数字都取自真实归档跑局：`20260921-021200-690` 的 B（502 帧 × 16.612 ms = 8339 ms）在那轮被
# `TWINS-FRAMES-VACUOUS` 误判，而它的窗口与 A（856 × 9.806 = 8394 ms）只差 0.7% ⇒ 必须以"时长"判。
$vacuousCases = @(
    @{ name = 'round14-B-502-frames-8339ms'; frames = 502; avgMs = 16.612; expect = $false },
    @{ name = 'round14-A-856-frames-8394ms'; frames = 856; avgMs = 9.806; expect = $false },
    @{ name = 'too-few-frames'; frames = 120; avgMs = 16.0; expect = $true },
    @{ name = 'too-short-window'; frames = 600; avgMs = 5.0; expect = $true },
    @{ name = 'boundary-200-frames-40ms'; frames = 200; avgMs = 40.0; expect = $false }
)
foreach ($case in $vacuousCases) {
    $actual = Test-TwinsWindowVacuous $case.frames $case.avgMs
    $ok = ($actual -eq $case.expect)
    Write-Output ("BOSSCASE-GATE-CASE window-vacuity-{0} expected={1} actual={2} {3}" -f `
        $case.name, $(if ($case.expect) { 'vacuous' } else { 'measured' }), $(if ($actual) { 'vacuous' } else { 'measured' }), $(if ($ok) { 'OK' } else { 'MISMATCH' }))
    if ($ok) { $script:Passed++ } else { $script:Failed++ }
}
$clientCases = @(
    @{ name = 'client-neutralized'; row = @{ onCollisionAIActorSubscribers = 0; collisionDamage = 0; collideWithOthers = 0 }; expect = '' },
    @{ name = 'client-still-subscribed'; row = @{ onCollisionAIActorSubscribers = 1; collisionDamage = 0.5; collideWithOthers = 1 }; expect = 'AIActor subscriber' },
    @{ name = 'client-zero-subscriber-but-live-damage'; row = @{ onCollisionAIActorSubscribers = 0; collisionDamage = 0.5; collideWithOthers = 1 }; expect = 'CollisionDamage=' },
    @{ name = 'client-probe-missing'; row = @{ onCollisionAIActorSubscribers = -1; collisionDamage = 0; collideWithOthers = 0 }; expect = 'probe is missing' }
)
foreach ($case in $clientCases) {
    $problem = Test-TwinsClientColliderContract $case.row
    $ok = if ($case.expect -eq '') { $null -eq $problem } else { $null -ne $problem -and $problem -like ('*' + $case.expect + '*') }
    Write-Output ("BOSSCASE-GATE-CASE twins-client-collider-{0} expected={1} actual={2} {3}" -f `
        $case.name, $(if ($case.expect -eq '') { 'no-problem' } else { $case.expect }), `
        $(if ($null -eq $problem) { 'no-problem' } else { 'problem' }), $(if ($ok) { 'OK' } else { 'MISMATCH' }))
    if ($ok) { $script:Passed++ } else { $script:Failed++ }
}
$hostCases = @(
    @{ name = 'steady-contract'; chain = 3; actor = 1; paired = $true; chain2 = 3; actor2 = 1; expect = 'steady-contract' },
    @{ name = 'host-legal-no-actor-handler'; chain = 1; actor = 0; paired = $true; chain2 = 1; actor2 = 0; expect = 'host-legal-no-actor-handler' },
    @{ name = 'host-empty-chain'; chain = 0; actor = 0; paired = $true; chain2 = 0; actor2 = 0; expect = 'needs-escalation' },
    @{ name = 'host-readings-disagree'; chain = 3; actor = 1; paired = $true; chain2 = 2; actor2 = 1; expect = 'needs-escalation' },
    @{ name = 'host-unpaired-legal'; chain = 1; actor = 0; paired = $false; chain2 = -1; actor2 = -1; expect = 'host-legal-no-actor-handler' }
)
foreach ($case in $hostCases) {
    $verdict = Get-TwinsHostPairingVerdict $case.chain $case.actor $case.paired $case.chain2 $case.actor2
    $ok = ($verdict -eq $case.expect) -and (@('steady-contract', 'host-legal-no-actor-handler', 'needs-escalation') -contains $verdict)
    Write-Output ("BOSSCASE-GATE-CASE twins-host-pairing-{0} expected={1} actual={2} {3}" -f `
        $case.name, $case.expect, $verdict, $(if ($ok) { 'OK' } else { 'MISMATCH' }))
    if ($ok) { $script:Passed++ } else { $script:Failed++ }
}
Write-Output ("BOSSCASE-GATES {0} cases OK, {1} mismatched" -f $script:Passed, $script:Failed)
if ($script:Failed -ne 0) { exit 1 }
exit 0
