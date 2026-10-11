param(
    # 四端 run 目录（`build/four-player/<runId>`）。
    [Parameter(Mandatory = $true)][string]$Run,
    [string[]]$Roles = @('A', 'B', 'C', 'D'),
    [string]$HostRole = 'A',
    # 判据阈值（写死并给理由）：客户端/主机的寿命或位移比低于它就判"被截断"。
    # 0.6 = 六折。依据：本轮之前实测的客户端-主机帧时差是 +6.2~8.3ms p95（约 1.6~1.9 倍），任何**寿命/距离**
    # 被砍掉 40% 都远超采样抖动（采样量化误差只有一帧 ~16ms，折算到 >=600ms 的飞行上 <3%），
    # 所以 0.6 既不会在抖动边界上红，又能抓住"飞一小段就没了"。
    [double]$LifeRatio = 0.6,
    [double]$TravelRatio = 0.6,
    # 单元内测量下限：连动采样帧数（`samples`）少于它 ⇒ 这一格是"没测到"，记账不判红。
    [int]$MinMotionSamples = 3,
    # 天然短命/不该按飞行寿命比较的类目（理由写在每处的注释里）。排除项照常落盘，只是不判红。
    [string[]]$ExcludeEntries = @('secondary:on-death'),
    # `mesh`（光束）的持续时长由按住时长/权威决定，几何由 meshes 夹具判；这里只报不判。
    [string[]]$ExcludeCarriers = @('mesh'),
    [switch]$Quiet
)
# ============================================================================================
# 弹幕"寿命 / 消失距离"读数与判据（用户 2026-09-21：联机是否让弹幕飞一小段就消失）。
#
# 数据来源：`<run>/<端>/shot-class-<1..5>.tsv` 的 **receiver 行**（夹具对"本类复现体"的读数）。
#   * `lifeMs` := 行里的 `observedMs`（复现体被画的时长；同一个数，不新造重复列）
#   * `travel` := 行里的 `travelUnits`（本类复现体首末采样之间的位移，世界单位；判据只用比值）
#   * 判红粒度是 **(class, slot) 的同一发弹在各端的对照**，不是类级池：四端每格配的是**不同的枪**
#     （武器覆盖矩阵就是一格一把），类级池会被枪械差异污染 ⇒ 类级 p50 只报不判（见 summary 表）。
#
# 判据（分层，写死在参数里）：
#   * **红**：同一发弹（class+slot）在主机端与某客户端端**都**可测（eligible）时，
#     客户端 `lifeMs < LifeRatio × 主机 lifeMs` 或 `travel < TravelRatio × 主机 travel`。
#   * **黄/记账**：单元不可测（没测到/采样 < MinMotionSamples/lifeMs<=0/声明缺口/离屏），或类目在排除表里
#     （例 `secondary:on-death` 是"父弹死时才生成"的设计），或主机端就是作者（作者端没有自己的复现体读数
#     ⇒ 这一发没有主机对照，读数落盘但不判红）。
#
# 绝不改动既有"可见性终判"的任何阈值：本脚本只读同一批列，另加寿命/距离这一维。
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Run)) { throw "summarize_shot_lifetime: run directory not found: $Run" }

$cells = @()
$notRun = @()
foreach ($role in $Roles) {
    foreach ($stage in 1..5) {
        $path = Join-Path $Run "$role\shot-class-$stage.tsv"
        if (-not (Test-Path -LiteralPath $path)) { $notRun += "$role/shot-class-$stage.tsv"; continue }
        $rows = @(Import-Csv -LiteralPath $path -Delimiter "`t")
        $hasTravelColumn = $true
        if ($rows.Count -gt 0) { $hasTravelColumn = ($rows[0].PSObject.Properties.Name -contains 'travelUnits') }
        foreach ($row in $rows) {
            if ($row.role -ne 'receiver') { continue }
            $cells += [pscustomobject]@{
                stage = $stage; role = $role; slot = [int]$row.slot; class = [string]$row.class
                entry = [string]$row.entry; carrier = [string]$row.carrier; expect = [string]$row.expect
                reason = [string]$row.reason; verdict = [string]$row.verdict
                lifeMs = [double]$row.observedMs
                travel = if ($hasTravelColumn) { [double]$row.travelUnits } else { -1.0 }
                samples = [int]$row.samples; moveTarget = [string]$row.moveTarget
                pixelSource = [string]$row.pixelSource; hasTravel = $hasTravelColumn
            }
        }
    }
}
if ($cells.Count -eq 0) {
    Write-Output ("SHOT-LIFE-NOT-RUN no shot-class stage tables under " + $Run + " (" + ($notRun -join ', ') + ")")
    exit 1
}

$reasons = New-Object System.Collections.Generic.List[string]
$accounting = New-Object System.Collections.Generic.List[string]
function Add-Accounting([string]$reading) {
    $accounting.Add($reading)
    if (-not $Quiet) { Write-Output ("SHOT-LIFE-ACCOUNTED " + $reading) }
}
function Cell-Exclusion($cell) {
    if ($ExcludeEntries -contains $cell.entry) { return 'design-spawn-and-die' }
    if ($ExcludeCarriers -contains $cell.carrier) { return 'carrier-not-flight-driven' }
    if ($cell.expect -ne 'visible') { return 'declared-gap-or-scan' }
    if ($cell.reason -ne 'none') { return ('rule-red-or-gap:' + $cell.reason) }
    if (-not $cell.hasTravel) { return 'no-travel-column-legacy-run' }
    if ($cell.lifeMs -le 0) { return 'life-not-measured' }
    if ($cell.samples -lt $MinMotionSamples) { return 'insufficient-motion-samples' }
    if ($cell.travel -lt 0) { return 'travel-not-measured' }
    return ''
}
foreach ($cell in $cells) {
    $exclusion = Cell-Exclusion $cell
    $cell | Add-Member -NotePropertyName eligible -NotePropertyValue ($exclusion -eq '') -Force
    $cell | Add-Member -NotePropertyName exclusion -NotePropertyValue $exclusion -Force
}

$classes = @($cells | ForEach-Object { $_.class } | Sort-Object -Unique)
foreach ($class in $classes) {
    $slots = @($cells | Where-Object { $_.class -eq $class } | ForEach-Object { $_.slot } | Sort-Object -Unique)
    foreach ($slot in $slots) {
        foreach ($client in @($Roles | Where-Object { $_ -ne $HostRole })) {
            $clientCells = @($cells | Where-Object { $_.class -eq $class -and $_.slot -eq $slot -and $_.role -eq $client })
            if ($clientCells.Count -ne 1) { continue }
            $clientCell = $clientCells[0]
            if (-not $clientCell.eligible) {
                Add-Accounting ("class=" + $class + " slot=" + $slot + " end=" + $client + " not-gated reason=" + $clientCell.exclusion + " lifeMs=" + $clientCell.lifeMs + " travel=" + $clientCell.travel + " samples=" + $clientCell.samples)
                continue
            }
            $hostCells = @($cells | Where-Object { $_.class -eq $class -and $_.slot -eq $slot -and $_.role -eq $HostRole })
            if ($hostCells.Count -ne 1) {
                Add-Accounting ("class=" + $class + " slot=" + $slot + " end=" + $client + " not-gated reason=host-is-author-or-missing (this instance has no host replica reading; the fixture does not measure the author's own native life)")
                continue
            }
            $hostCell = $hostCells[0]
            if (-not $hostCell.eligible) {
                Add-Accounting ("class=" + $class + " slot=" + $slot + " end=" + $client + " not-gated reason=host-" + $hostCell.exclusion + " hostLifeMs=" + $hostCell.lifeMs + " hostTravel=" + $hostCell.travel + " hostSamples=" + $hostCell.samples)
                continue
            }
            if ($hostCell.lifeMs -le 0 -or $hostCell.travel -le 0) {
                Add-Accounting ("class=" + $class + " slot=" + $slot + " end=" + $client + " not-gated reason=host-zero-reading hostLifeMs=" + $hostCell.lifeMs + " hostTravel=" + $hostCell.travel)
                continue
            }
            # 注意（血的教训）：PowerShell 变量名**大小写不敏感**，所以量出来的比值绝不能叫 `$lifeRatio`
            # / `$travelRatio`——那会覆盖参数 `$LifeRatio`/`$TravelRatio`，使比较变成"拿自己和比自己"而**恒假**
            # （第一版就是这样，判据永远绿）。这里用 `measured*` 前缀。
            $measuredLifeRatio = $clientCell.lifeMs / $hostCell.lifeMs
            $measuredTravelRatio = $clientCell.travel / $hostCell.travel
            if ($measuredLifeRatio -lt $LifeRatio -or $measuredTravelRatio -lt $TravelRatio) {
                $attribution = '(attribution: client replicas do not run the native Projectile.Update, so an early client-side despawn is a mod-side path, not a native range/out-of-map end)'
                $reasons.Add(("SHOT-LIFE-RED class={0} slot={1} host={2} client={3} hostLifeMs={4} clientLifeMs={5} lifeRatio={6} hostTravel={7} clientTravel={8} travelRatio={9} (criterion: client life below {10}x host or client travel below {11}x host) {12}" -f `
                    $class, $slot, $HostRole, $client, $hostCell.lifeMs, $clientCell.lifeMs, [Math]::Round($measuredLifeRatio, 3),
                    $hostCell.travel, $clientCell.travel, [Math]::Round($measuredTravelRatio, 3), $LifeRatio, $TravelRatio, $attribution))
            }
        }
    }
}

# ---- 逐端逐类聚合（含主机对照列；类级只报不判，理由见文件头） ----
$summaryRows = @()
foreach ($class in $classes) {
    $hostEligible = @($cells | Where-Object { $_.class -eq $class -and $_.role -eq $HostRole -and $_.eligible })
    $hostLifeSorted = @($hostEligible | ForEach-Object { $_.lifeMs } | Sort-Object)
    $hostTravelSorted = @($hostEligible | ForEach-Object { $_.travel } | Sort-Object)
    $hostLife = if ($hostLifeSorted.Count -gt 0) { $hostLifeSorted[[int][Math]::Floor($hostLifeSorted.Count / 2)] } else { 0.0 }
    $hostTravel = if ($hostTravelSorted.Count -gt 0) { $hostTravelSorted[[int][Math]::Floor($hostTravelSorted.Count / 2)] } else { 0.0 }
    foreach ($role in $Roles) {
        $set = @($cells | Where-Object { $_.class -eq $class -and $_.role -eq $role -and $_.eligible })
        $life = @($set | ForEach-Object { $_.lifeMs } | Sort-Object)
        $travel = @($set | ForEach-Object { $_.travel } | Sort-Object)
        $earlyRetire = 0
        if ($hostLife -gt 0 -and $hostTravel -gt 0) {
            foreach ($cell in $set) {
                if ($cell.lifeMs -lt $LifeRatio * $hostLife -or $cell.travel -lt $TravelRatio * $hostTravel) { $earlyRetire++ }
            }
        }
        $lifeP50 = if ($life.Count -gt 0) { $life[[int][Math]::Floor($life.Count / 2)] } else { 0.0 }
        $lifeP5 = if ($life.Count -gt 0) { $life[[Math]::Min($life.Count - 1, [int][Math]::Floor($life.Count * 0.05))] } else { 0.0 }
        $travelP50 = if ($travel.Count -gt 0) { $travel[[int][Math]::Floor($travel.Count / 2)] } else { 0.0 }
        $travelP5 = if ($travel.Count -gt 0) { $travel[[Math]::Min($travel.Count - 1, [int][Math]::Floor($travel.Count * 0.05))] } else { 0.0 }
        $lifeRatioColumn = if ($role -ne $HostRole -and $hostLife -gt 0 -and $lifeP50 -gt 0) { [Math]::Round($lifeP50 / $hostLife, 3) } else { '' }
        $travelRatioColumn = if ($role -ne $HostRole -and $hostTravel -gt 0 -and $travelP50 -gt 0) { [Math]::Round($travelP50 / $hostTravel, 3) } else { '' }
        $summaryRows += [pscustomobject]@{
            class = $class; role = $role; samples = $set.Count
            lifeMsP50 = [Math]::Round($lifeP50, 1); lifeMsP5 = [Math]::Round($lifeP5, 1)
            travelP50 = [Math]::Round($travelP50, 3); travelP5 = [Math]::Round($travelP5, 3)
            earlyRetire = $earlyRetire; lifeRatioVsHost = $lifeRatioColumn; travelRatioVsHost = $travelRatioColumn
        }
    }
}
$cellsPath = Join-Path $Run 'shot-lifetime.tsv'
$cells | Select-Object stage, role, slot, class, entry, carrier, expect, reason, verdict, lifeMs, travel, samples, moveTarget, pixelSource, eligible, exclusion |
    Export-Csv -LiteralPath $cellsPath -NoTypeInformation -Delimiter "`t" -Encoding UTF8
$summaryPath = Join-Path $Run 'shot-lifetime-summary.tsv'
$summaryRows | Export-Csv -LiteralPath $summaryPath -NoTypeInformation -Delimiter "`t" -Encoding UTF8
foreach ($row in $summaryRows) {
    Write-Output ("SHOT-LIFE-SUMMARY class={0} end={1} samples={2} lifeMsP50={3} lifeMsP5={4} travelP50={5} travelP5={6} earlyRetire={7} lifeRatioVsHost={8} travelRatioVsHost={9}" -f `
        $row.class, $row.role, $row.samples, $row.lifeMsP50, $row.lifeMsP5, $row.travelP50, $row.travelP5, $row.earlyRetire, $row.lifeRatioVsHost, $row.travelRatioVsHost)
}
foreach ($line in $reasons) { Write-Output $line }
if ($accounting.Count -gt 0) {
    $accountingPath = Join-Path $Run 'gate-accounting.tsv'
    $lines = New-Object System.Collections.Generic.List[string]
    if (Test-Path -LiteralPath $accountingPath) { foreach ($existing in @(Get-Content -LiteralPath $accountingPath -Encoding UTF8)) { $lines.Add($existing) } }
    else { $lines.Add("run`tkind`tsource`treading") }
    foreach ($reading in $accounting) { $lines.Add(($Run + "`treported`tshot-lifetime`t" + ($reading -replace "[\r\n\t]", ' '))) }
    [IO.File]::WriteAllLines($accountingPath, $lines)
    Write-Output ("SHOT-LIFE-ACCOUNTING file=" + $accountingPath + " rows=" + $accounting.Count + " (never changes a red/green verdict)")
}
$cellsCount = $cells.Count
$eligibleCount = @($cells | Where-Object { $_.eligible }).Count
if ($reasons.Count -gt 0) {
    Write-Output ("SHOT-LIFE-FAIL reasons=" + $reasons.Count + " cells=" + $cellsCount + " eligible=" + $eligibleCount + " run=" + $Run)
    exit 1
}
Write-Output ("SHOT-LIFE-OK cells=" + $cellsCount + " eligible=" + $eligibleCount + " file=" + $cellsPath)
exit 0
