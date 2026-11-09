#Requires -Version 7.0
# #612 第2项尾句「可见层序正确」缺像素证据：本夹具新增的关键帧截图**请求**的离线结构回归。
# 只读源码文本，不启动游戏、不产物、不判像素、不判产品通过。
#
# 判据来源：票面要求「每端最多 4 张、覆盖稳定后的首个样本与之后至少 1 个间隔点、
# 请求行带 frame/i/png/height/yz/order/layer/trimmed/perp/renderer、不输出 PASS、
# 共享截图泵未被改」。所以本脚本从 driver 源码解析常量与比较符，再用解析出的真实
# 值做调度推演，而不是数「某字符串出现几次」。
$ErrorActionPreference = 'Stop'
$fixtureDir = $PSScriptRoot
$repoRoot = (Resolve-Path (Join-Path $fixtureDir '../../..')).Path
$driverPath = Join-Path $fixtureDir 'RealPlayBossPresentationChallengeDemonWall.cs'
$captureRel = 'tests/RealPlayCapture.cs'
$capturePath = Join-Path $repoRoot $captureRel

$driver = [IO.File]::ReadAllText($driverPath)
$failed = [Collections.Generic.List[string]]::new()
$checks = 0
function Check([string]$Name, [bool]$Pass) {
    $script:checks++
    if (-not $Pass) { $script:failed.Add($Name) }
}
function Read-Method([string]$Text, [string]$Signature) {
    $index = $Text.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($index -lt 0) { throw ('missing method: ' + $Signature) }
    $open = $Text.IndexOf('{', $index + $Signature.Length)
    if ($open -lt 0) { throw ('missing body: ' + $Signature) }
    $depth = 0
    for ($i = $open; $i -lt $Text.Length; $i++) {
        if ($Text[$i] -eq '{') { $depth++ }
        elseif ($Text[$i] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $Text.Substring($index, $i - $index + 1) }
        }
    }
    throw ('unbalanced method: ' + $Signature)
}
function Normalize([string]$Text) { return ($Text -replace '\s+', '') }

# ---- 票面临界：每端最多 4 张（这是票面阈值，不是源码里的计数） ----
$ticketCapPerEnd = 4

# ---- 1) 从源码解析「上限」与「取样点」，两者都是调度常量 ----
$capMatch = [regex]::Match($driver, 'private\s+const\s+int\s+DemonWallShotMax\s*=\s*(?<n>\d+)\s*;')
Check 'shot-cap-constant-readable' $capMatch.Success
$shotCap = if ($capMatch.Success) { [int]$capMatch.Groups['n'].Value } else { -1 }

$offsetsMatch = [regex]::Match($driver, 'DemonWallShotOffsets\s*=\s*new\s+float\[\]\s*\{(?<list>[^}]*)\}')
Check 'shot-offsets-readable' $offsetsMatch.Success
$offsets = @()
if ($offsetsMatch.Success) {
    foreach ($token in ($offsetsMatch.Groups['list'].Value -split ',')) {
        $trimmed = $token.Trim()
        if ($trimmed -match '^(?<v>[0-9]+(?:\.[0-9]+)?)f$') {
            $offsets += [float]::Parse($Matches['v'], [Globalization.CultureInfo]::InvariantCulture)
        }
    }
}
Check 'shot-offsets-parsed' ($offsetsMatch.Success -and $offsets.Count -ge 2)

if ($shotCap -lt 0 -or $offsets.Count -lt 2) {
    # 常量都读不出来时，下面基于它们的推演没有意义：直接以缺常量报红，不伪造通过。
    Write-Output ('OBSERVATION-612-SHOT-STRUCTURE checks=' + $checks + ' failed=[' + ($failed -join ',') + '] (constants unreadable)')
    exit 1
}

# 每个取样点都会消费一次 stage；两端（A/B 各自进程）各自独立消费。
# driver 里有两道独立的门：stage 对取样点数量、requests 对常量上限。实际请求数取两者较小值，
# 所以**两道门各自**都不许超过票面的 4 张 —— 只判有效值会让「把常量抬到 8」这种改动蒙混过关。
$effectiveCap = [Math]::Min($shotCap, $offsets.Count)
Check 'cap-within-ticket-limit' ($shotCap -le $ticketCapPerEnd)
Check 'offsets-within-ticket-limit' ($offsets.Count -le $ticketCapPerEnd)
Check 'effective-cap-within-ticket-limit' ($effectiveCap -le $ticketCapPerEnd)
Check 'first-offset-is-first-stable-sample' ($offsets[0] -eq 0)
$intervals = @($offsets | Where-Object { $_ -gt 0 })
Check 'has-later-interval-point' ($intervals.Count -ge 1)
$strictlyIncreasing = $true
for ($i = 1; $i -lt $offsets.Count; $i++) { if (-not ($offsets[$i] -gt $offsets[$i - 1])) { $strictlyIncreasing = $false } }
Check 'offsets-strictly-increasing' $strictlyIncreasing

# ---- 2) driver 里真正做门的比较符（不是字符串计数：两条门的操作数都取自源码常量） ----
$shotMethod = Read-Method $driver 'private void DemonWallRequestShots(int sniperCount)'
Check 'guard-stage-against-offsets' ($shotMethod.Contains('demonWallShotStage >= DemonWallShotOffsets.Length'))
Check 'guard-requests-against-cap' ($shotMethod.Contains('demonWallShotRequests >= DemonWallShotMax'))
Check 'advance-gate-uses-offset' ($shotMethod.Contains('if (elapsed < offset) return;'))
Check 'stage-consumed-once-per-request' ($shotMethod.Contains('demonWallShotStage++;') -and $shotMethod.Contains('demonWallShotRequests++;'))

# ---- 3) 只在「两具都稳定」之后才请求 ----
$sampleMethod = Read-Method $driver 'private void SampleDemonWallSnipers(RoomHandler room, AIActor boss)'
Check 'stable-requires-two-snipers' ($sampleMethod.Contains('bool stableAll = snipers.Count >= 2;'))
Check 'stable-requires-height7-and-renderer' ($sampleMethod.Contains('if (!height7 || !rendererOn) stableAll = false;'))
Check 'request-gated-by-stability' ($sampleMethod.Contains('if (stableAll) DemonWallRequestShots(sampled);'))
Check 'request-called-exactly-once' ([regex]::Matches($sampleMethod, 'DemonWallRequestShots\(').Count -eq 1)
Check 'stable-frame-recorded-once' ($shotMethod.Contains('if (!demonWallStableSeen)'))

# ---- 4) 请求行的键：与同拍 DWROW 读数同源，可直接按 (frame, i, png) 对照 ----
# 键都写在字符串字面量里（首键贴引号、其余带前导空格），所以按「字面量内出现 key=」判。
function Test-RowKey([string]$Method, [string]$Key) {
    return [regex]::IsMatch($Method, '"[^"]*\b' + [regex]::Escape($Key) + '"')
}
foreach ($key in @('i=', 'frame=', 'png=', 'height=', 'yz=', 'order=', 'layer=', 'trimmed=', 'perp=', 'renderer=',
    'scaleY=', 'sid=', 'laserH=', 'laserD=', 'stage=', 'offset=')) {
    Check ('shot-row-has-' + $key.TrimEnd('=')) (Test-RowKey $shotMethod $key)
}
Check 'shot-row-names-the-kind' ($shotMethod.Contains('DemonWallRow("shot"'))
Check 'shot-row-says-request-not-pixel' ($shotMethod.Contains('pixels=request-async-unverified'))
Check 'summary-says-request-not-pixel' ($driver.Contains('" shotRequests="') -and $driver.Contains('" pixels=request-async-unverified"'))
Check 'shot-name-carries-role-and-frame' ($shotMethod.Contains('"dw612-" + role + "-f"') -and $shotMethod.Contains('"-s"'))
Check 'shot-written-under-owned-output' ($shotMethod.Contains('System.IO.Path.Combine(output, "screenshots")'))
Check 'uses-existing-capture-api' ($shotMethod.Contains('CaptureProbeScreenshot('))
Check 'shot-request-per-sniper' ($shotMethod -match '(?s)for \(int i = 0; i < sniperCount; i\+\+\).*?DemonWallRow\("shot"')

# ---- 5) 两端各拍各的：请求状态必须是实例字段，不能跨端共享 ----
$stateFields = @('demonWallStableSeen', 'demonWallStableAt', 'demonWallStableFrame',
    'demonWallShotStage', 'demonWallShotRequests', 'demonWallShotErrors')
foreach ($field in $stateFields) {
    Check ('state-instance-' + $field) ([regex]::IsMatch($driver, '(?m)^\s*private\s+(?!static)[A-Za-z<>\[\], ]+\s*' + $field + '\s*[;=]'))
}
Check 'request-method-is-instance' (-not ($driver -match 'private\s+static\s+void\s+DemonWallRequestShots'))

# ---- 6) 不输出 PASS：观察状态保持 INCOMPLETE ----
$statusAssignments = [regex]::Matches($driver, 'DemonWallSniperObservation\.status\s*=\s*"(?<v>[^"]*)"')
Check 'status-assigned' ($statusAssignments.Count -ge 1)
$anyPass = @($statusAssignments | Where-Object { $_.Groups['v'].Value -match 'PASS' })
Check 'status-never-pass' ($anyPass.Count -eq 0)
$anyIncomplete = @($statusAssignments | Where-Object { $_.Groups['v'].Value -match '^INCOMPLETE\(' })
Check 'status-incomplete' ($anyIncomplete.Count -eq $statusAssignments.Count)
Check 'notes-declare-layer-order-unverified' ($driver.Contains('visible layer order stays unverified'))
Check 'driver-never-claims-pass-text' (-not ($driver -match 'DemonWallSniperObservation\.status\s*=\s*"[^"]*PASS'))

# ---- 7) 共享截图泵未被改：driver 不调用它，且文件内容与 HEAD 一致 ----
Check 'driver-does-not-call-shared-pump' (-not ($driver -match '\bBossShots(?:Tick|Stop)\s*\('))
$headCapture = @(& git -C $repoRoot show ('HEAD:' + $captureRel) 2>&1)
$gitOk = $LASTEXITCODE -eq 0
Check 'shared-pump-git-readable' $gitOk
if ($gitOk) {
    $headText = ($headCapture -join "`n")
    Check 'shared-pump-unmodified' ((Normalize $headText) -ceq (Normalize ([IO.File]::ReadAllText($capturePath))))
}

# ---- 8) 调度推演：用解析出的常量跑时间线，验证「首个稳定样本 + 至少一个间隔点」「不超过上限」 ----
function Measure-ShotRequests([float[]]$Samples) {
    $stage = 0; $requests = 0
    foreach ($sample in $Samples) {
        while ($stage -lt $offsets.Count -and $requests -lt $shotCap -and $sample -ge $offsets[$stage]) {
            $stage++; $requests++
        }
    }
    return $requests
}
$dense = @(0, 0.25, 0.5, 0.75, 1.0, 1.5, 2.0, 3.0, 4.0, 6.0, 9.0)
$firstOnly = @(0, 0.5)
$firstAndOneInterval = @(0, 1.0)
$subInterval = @(0, 0.4, 0.9)
Check 'sim-first-sample-captured' ((Measure-ShotRequests $firstOnly) -eq 1)
Check 'sim-first-plus-one-interval' ((Measure-ShotRequests $firstAndOneInterval) -eq 2)
Check 'sim-below-second-offset-holds-one' ((Measure-ShotRequests $subInterval) -eq 1)
Check ('sim-dense-capped-at-' + $effectiveCap) ((Measure-ShotRequests $dense) -eq $effectiveCap)
Check 'sim-never-exceeds-ticket-cap' ((Measure-ShotRequests $dense) -le $ticketCapPerEnd)

$summaryLine = 'OBSERVATION-612-SHOT-STRUCTURE checks=' + $checks
$summaryLine += ' failed=[' + ($failed -join ',') + ']'
$summaryLine += ' cap=' + $shotCap + ' offsets=' + ($offsets -join '/') + ' effective=' + $effectiveCap + ' (offline structure only)'
Write-Output $summaryLine
if ($failed.Count) { exit 1 }
exit 0
