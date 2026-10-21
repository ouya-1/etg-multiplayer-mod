#requires -Version 7.0
# g259 R3（关联 Gitea #259）：analyze_hybrid_source_clock.ps1 的契约红→绿自测（唯一新增测试脚本）。
#
# 覆盖（全部离线，不启动游戏/不部署/不构建；子进程只跑真 analyzer）：
#   ① 合法成对 CSV：旧版（a5c37ac 冻结副本）必崩（红证据原文入 result.json），新版 PASS 且 metrics 为数值；
#   ② 真 N3-B CSV（evidence GZip 解压）：PENDING source-role-rows-missing、roleCounts A=0/B=99325、
#      截断尾行(17/28)不崩且计入 invalidSampleReasons、exit 3；
#   ③ 0 字节 CSV：PENDING empty-csv + expectedRoles，exit 3；
#   ④ 缺列 CSV：INVALID_INPUT + missingColumns，exit 2；
#   ⑤ 整型列 NaN/越界：不崩、invalidSampleReasons 计数、verdict 可判定；
#   ⑥ 多文件 -Csv A,B（F2：单参数逗号串，由 analyzer 自拆）：roleCounts 双侧非空 + inputs[] 两份 sha256；
#   ⑦ -AllowPending：②/③ 从 exit 3 变 exit 0 且 pendingReason 保留；
#   ⑧ 静态契约（F8 正则）：[string[]]$Csv、$positionError 存在，且 $error（后不接字母）计数为 0。
# 边界：本脚本 PASS 只代表 analyzer 契约与离线红→绿成立；不代表 native 采集、时基对齐(D3/P1)、
#       ②③ 通过或 #259 关闭。真 native 复算需 #246 两文件契约。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$EvidenceCsvGz = ""
)
$ErrorActionPreference = "Stop"
if ($PSVersionTable.PSVersion.Major -lt 7) { throw "PowerShell 7 required." }
# git show 抽取 a5c37ac 冻结副本时按 UTF-8 解码（避免 CJK 注释按本地代码页解码后破坏语法）。
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$OutputEncoding = [Text.UTF8Encoding]::new($false)
$project = Split-Path -Parent $PSScriptRoot
$Out = [IO.Path]::GetFullPath($Out)
$buildRoot = Join-Path $project "build"
if (-not $Out.StartsWith($buildRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Output must be a fresh build child: $Out"
}
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite existing output: $Out" }
$null = New-Item -ItemType Directory -Path $Out

$ps7 = $env:ETGM_PS7
if (-not $ps7) { $ps7 = "C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe" }
if (-not (Test-Path -LiteralPath $ps7)) { throw "pwsh not found: $ps7" }
$analyzer = Join-Path $project "tests/analyze_hybrid_source_clock.ps1"
$analyzerSha = (Get-FileHash -LiteralPath $analyzer -Algorithm SHA256).Hash

$checks = 0
$failures = [Collections.Generic.List[string]]::new()
$cases = [Collections.Generic.List[object]]::new()
$redEvidence = [Collections.Generic.List[object]]::new()
$uncovered = [Collections.Generic.List[object]]::new()
$inputManifest = [Collections.Generic.List[object]]::new()

function Check([bool]$Condition, [string]$Message) {
    if ($Condition) { $script:checks++; Write-Output "PASS $Message" }
    else { $script:failures.Add($Message); Write-Output "FAIL $Message" }
}
function Invoke-Analyzer([string[]]$Arguments) {
    $merged = (& $ps7 @Arguments 2>&1 | Out-String)
    $code = if ($null -eq $LASTEXITCODE) { -999 } else { $LASTEXITCODE }
    return [ordered]@{ exit = $code; output = $merged }
}
function Read-Json([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    return (Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json)
}
function New-SyntheticCsv([string]$Path, [string[]]$Rows) {
    $columns = "role,channel,id,sourceMillis,sourceTick,receivedAt,queueDelayMs,targetDisplaySourceMs,mode,errCorrectionPx,errExtrapPx,budgetPx,px,py,pz,vx,vy,angle,scaleX,scaleY,flags,netGap,sourceStall,sourceReverse,coalesced,clockAnomaly,frame"
    Set-Content -LiteralPath $Path -Value (@($columns) + $Rows) -Encoding utf8NoBOM
}
function Row([string]$Role, [string]$Id, [string]$SourceMs, [string]$TargetMs, [string]$Px, [string]$ReceivedAt, [string]$Mode) {
    return (@($Role, "0", $Id, $SourceMs, "0", $ReceivedAt, "0", $TargetMs, $Mode, "NaN", "NaN", "0",
        $Px, "0", "0", "100", "0", "0", "1", "1", "0", "0", "0", "0", "0", "0", "0") -join ",")
}

$legalPair = Join-Path $Out "legal-pair.csv"
$legalRows = @(
    (Row "A" "1001" "1000" "0" "0" "0.5" "0"),
    (Row "A" "1001" "1100" "0" "10" "0.6" "0"),
    (Row "B" "1001" "0" "1000" "0" "1.0" "0"),
    (Row "B" "1001" "0" "1050" "5" "1.05" "0"),
    (Row "B" "1001" "0" "1100" "10" "1.1" "0"))
New-SyntheticCsv $legalPair $legalRows
$inputManifest.Add([ordered]@{ role = "synthetic-legal-pair"; path = $legalPair; bytes = (Get-Item $legalPair).Length; sha256 = (Get-FileHash $legalPair -Algorithm SHA256).Hash })

try {
    # --- 0. 旧版红证据（F4：git show a5c37ac 冻结副本，不在仓库新增文件） -----------------------
    $oldAnalyzer = Join-Path $Out "analyzer-a5c37ac.ps1"
    $oldLines = @(& git -C $project show "a5c37ac:tests/analyze_hybrid_source_clock.ps1" 2>$null)
    if ($LASTEXITCODE -ne 0 -or $oldLines.Count -eq 0) { throw "cannot extract a5c37ac analyzer" }
    [IO.File]::WriteAllText($oldAnalyzer, (($oldLines -join [Environment]::NewLine) + [Environment]::NewLine), [Text.UTF8Encoding]::new($false))
    $oldSha = (Get-FileHash -LiteralPath $oldAnalyzer -Algorithm SHA256).Hash
    $oldJson = Join-Path $Out "old-legal-pair.analysis.json"
    $oldRun = Invoke-Analyzer @("-NoProfile", "-File", $oldAnalyzer, "-Csv", $legalPair, "-Out", $oldJson, "-Variant", "enemy-ring")
    $redEvidence.Add([ordered]@{ case = "legal-pair-old-analyzer"; analyzerSha256 = $oldSha; exit = $oldRun.exit;
        wroteAnalysisJson = (Test-Path -LiteralPath $oldJson); output = $oldRun.output })
    Check ($oldRun.exit -ne 0) "red evidence: the frozen a5c37ac analyzer exits non-zero on a legal pair (exit=$($oldRun.exit))"
    Check ($oldRun.output -match "Cannot overwrite variable Error") "red evidence: the frozen analyzer fails with the automatic-variable error"
    Check (-not (Test-Path -LiteralPath $oldJson)) "red evidence: the frozen analyzer writes no analysis.json"

    # --- ① 合法成对 CSV 新版绿 ---------------------------------------------------------------
    $newJson = Join-Path $Out "legal-pair.analysis.json"
    $run = Invoke-Analyzer @("-NoProfile", "-File", $analyzer, "-Csv", $legalPair, "-Out", $newJson, "-Variant", "enemy-ring")
    $j = Read-Json $newJson
    $cases.Add([ordered]@{ case = "legal-pair"; exit = $run.exit; output = $run.output; verdict = $j.verdict; pendingReason = $j.pendingReason })
    Check ($run.exit -eq 0) "legal pair: fixed analyzer exits 0"
    Check ($null -ne $j -and $j.verdict -eq "PASS") "legal pair: verdict PASS"
    Check ($null -ne $j -and [int]$j.samples.alignedFrames -ge 1) "legal pair: alignedFrames >= 1"
    Check ($null -ne $j -and $null -ne $j.metrics.positionP95Px -and $null -ne $j.metrics.budgetP95Px) "legal pair: metrics carry numeric p95/budget"
    Check ($null -ne $j -and $j.inputSha256 -eq (Get-FileHash $legalPair -Algorithm SHA256).Hash) "legal pair: single-file inputSha256 retained"

    # --- ③ 0 字节 CSV → PENDING empty-csv exit 3 ------------------------------------------------
    $emptyCsv = Join-Path $Out "empty.csv"
    [IO.File]::WriteAllBytes($emptyCsv, [byte[]]::new(0))
    $emptyJson = Join-Path $Out "empty.analysis.json"
    $emptyRun = Invoke-Analyzer @("-NoProfile", "-File", $analyzer, "-Csv", $emptyCsv, "-Out", $emptyJson, "-Variant", "enemy-ring")
    $ej = Read-Json $emptyJson
    $cases.Add([ordered]@{ case = "empty-csv"; exit = $emptyRun.exit; verdict = $ej.verdict; pendingReason = $ej.pendingReason })
    Check ($emptyRun.exit -eq 3) "empty csv: exit 3 (PENDING contract)"
    Check ($ej.verdict -eq "PENDING" -and $ej.pendingReason -eq "empty-csv") "empty csv: verdict PENDING with pendingReason empty-csv"
    Check (@($ej.expectedRoles).Count -eq 2) "empty csv: expectedRoles recorded"
    Check ([long]$ej.csvBytes -eq 0) "empty csv: csvBytes recorded as 0"

    # --- ⑦ -AllowPending 对 empty-csv：exit 0 且 pendingReason 保留 ------------------------------
    $allowJson = Join-Path $Out "empty-allow.analysis.json"
    $allowRun = Invoke-Analyzer @("-NoProfile", "-File", $analyzer, "-Csv", $emptyCsv, "-Out", $allowJson, "-Variant", "enemy-ring", "-AllowPending")
    $aj = Read-Json $allowJson
    Check ($allowRun.exit -eq 0) "-AllowPending: empty csv exits 0"
    Check ($aj.verdict -eq "PENDING" -and $aj.pendingReason -eq "empty-csv") "-AllowPending: pendingReason retained"

    # --- ④ 缺列 CSV → INVALID_INPUT exit 2 -----------------------------------------------------
    $missingCsv = Join-Path $Out "missing-columns.csv"
    Set-Content -LiteralPath $missingCsv -Value @("role,channel,id", "A,0,1001") -Encoding utf8NoBOM
    $missingJson = Join-Path $Out "missing.analysis.json"
    $missingRun = Invoke-Analyzer @("-NoProfile", "-File", $analyzer, "-Csv", $missingCsv, "-Out", $missingJson, "-Variant", "enemy-ring")
    $mj = Read-Json $missingJson
    $cases.Add([ordered]@{ case = "missing-columns"; exit = $missingRun.exit; verdict = $mj.verdict; missingColumns = @($mj.missingColumns) })
    Check ($missingRun.exit -eq 2) "missing columns: exit 2 (INVALID_INPUT contract)"
    Check ($mj.verdict -eq "INVALID_INPUT" -and @($mj.missingColumns).Count -gt 0) "missing columns: INVALID_INPUT with named missingColumns"

    # --- ⑤ 整型列 NaN/越界：不崩 + invalidSampleReasons 计数 + verdict 可判定 -------------------
    $nanCsv = Join-Path $Out "nan-ints.csv"
    $nanRows = @($legalRows) + @((Row "B" "1001" "0" "1060" "6" "1.06" "NaN"))
    New-SyntheticCsv $nanCsv $nanRows
    $nanJson = Join-Path $Out "nan-ints.analysis.json"
    $nanRun = Invoke-Analyzer @("-NoProfile", "-File", $analyzer, "-Csv", $nanCsv, "-Out", $nanJson, "-Variant", "enemy-ring")
    $nj = Read-Json $nanJson
    $cases.Add([ordered]@{ case = "nan-int-columns"; exit = $nanRun.exit; verdict = $nj.verdict; invalidSampleReasons = $nj.invalidSampleReasons })
    Check ($nanRun.exit -ne -999 -and $nanRun.exit -ne 2) "nan ints: analyzer does not crash or reject the file (exit=$($nanRun.exit))"
    Check ($null -ne $nj -and [int]$nj.samples.invalidSamples -ge 1 -and @($nj.invalidSampleReasons.PSObject.Properties).Count -ge 1) "nan ints: invalidSamples and per-column reasons counted"
    Check ($null -ne $nj -and $nj.verdict -in @("PASS", "FAIL", "PENDING")) "nan ints: verdict remains determinable"

    # --- ⑥ 多文件（F2：单参数逗号串）-------------------------------------------------------------
    $peerA = Join-Path $Out "peer-A.csv"
    $peerB = Join-Path $Out "peer-B.csv"
    New-SyntheticCsv $peerA @($legalRows[0], $legalRows[1])
    New-SyntheticCsv $peerB @($legalRows[2], $legalRows[3], $legalRows[4])
    $multiJson = Join-Path $Out "multi.analysis.json"
    $commaArg = $peerA + "," + $peerB
    $multiRun = Invoke-Analyzer @("-NoProfile", "-File", $analyzer, "-Csv", $commaArg, "-Out", $multiJson, "-Variant", "enemy-ring")
    $mult = Read-Json $multiJson
    $cases.Add([ordered]@{ case = "multi-file-comma"; exit = $multiRun.exit; verdict = $mult.verdict; inputs = @($mult.inputs).Count })
    Check ($multiRun.exit -eq 0 -and $mult.verdict -eq "PASS") "multi-file: comma-joined single arg is split and analyzed (PASS, exit 0)"
    Check (@($mult.inputs).Count -eq 2) "multi-file: inputs[] lists both files"
    Check ([int]$mult.roleCounts.A -gt 0 -and [int]$mult.roleCounts.B -gt 0) "multi-file: roleCounts has both sides non-empty"
    Check ($null -eq $mult.inputSha256) "multi-file: inputSha256 only for single-file input"

    # --- ②a 时基不匹配（target-domain-not-source-millis）----------------------------------------
    $domainCsv = Join-Path $Out "target-domain-mismatch.csv"
    New-SyntheticCsv $domainCsv @(
        (Row "A" "1001" "1000" "0" "0" "0.5" "0"),
        (Row "A" "1001" "1060" "0" "6" "0.56" "0"),
        (Row "A" "1001" "1120" "0" "12" "0.62" "0"),
        (Row "B" "1001" "0" "31000" "0" "1.0" "0"),
        (Row "B" "1001" "0" "31060" "6" "1.06" "0"),
        (Row "B" "1001" "0" "31120" "12" "1.12" "0"))
    $domainJson = Join-Path $Out "target-domain-mismatch.analysis.json"
    $domainRun = Invoke-Analyzer @("-NoProfile", "-File", $analyzer, "-Csv", $domainCsv, "-Out", $domainJson, "-Variant", "enemy-ring")
    $dj = Read-Json $domainJson
    $cases.Add([ordered]@{ case = "target-domain-mismatch"; exit = $domainRun.exit; verdict = $dj.verdict
        pendingReason = $dj.pendingReason; medianDomainOffsetMs = $dj.medianDomainOffsetMs })
    Check ($domainRun.exit -eq 3) "target-domain-mismatch: exit 3 (PENDING contract)"
    Check ($dj.verdict -eq "PENDING" -and $dj.pendingReason -eq "target-domain-not-source-millis") "target-domain-mismatch: pendingReason names the time-base mismatch"
    Check ([double]$dj.medianDomainOffsetMs -gt 1000.0) "target-domain-mismatch: the median target-source offset is recorded"

    # --- ②b 无匹配 id（no-matching-ids）---------------------------------------------------------
    $idsCsv = Join-Path $Out "no-matching-ids.csv"
    New-SyntheticCsv $idsCsv @(
        (Row "A" "1" "1000" "0" "0" "0.5" "0"),
        (Row "A" "1" "1060" "0" "6" "0.56" "0"),
        (Row "A" "2" "1000" "0" "0" "0.5" "0"),
        (Row "A" "2" "1060" "0" "6" "0.56" "0"),
        (Row "A" "3" "1000" "0" "0" "0.5" "0"),
        (Row "A" "3" "1060" "0" "6" "0.56" "0"),
        (Row "B" "9001" "0" "1000" "0" "1.0" "0"),
        (Row "B" "9002" "0" "1000" "0" "1.0" "0"),
        (Row "B" "9003" "0" "1000" "0" "1.0" "0"))
    $idsJson = Join-Path $Out "no-matching-ids.analysis.json"
    $idsRun = Invoke-Analyzer @("-NoProfile", "-File", $analyzer, "-Csv", $idsCsv, "-Out", $idsJson, "-Variant", "enemy-ring")
    $ij = Read-Json $idsJson
    $cases.Add([ordered]@{ case = "no-matching-ids"; exit = $idsRun.exit; verdict = $ij.verdict
        pendingReason = $ij.pendingReason; roleCounts = $ij.roleCounts })
    Check ($idsRun.exit -eq 3) "no-matching-ids: exit 3 (PENDING contract)"
    Check ($ij.verdict -eq "PENDING" -and $ij.pendingReason -eq "no-matching-ids") "no-matching-ids: pendingReason names the missing id join"
    Check ([int]$ij.roleCounts.A -gt 0 -and [int]$ij.roleCounts.B -gt 0) "no-matching-ids: both role sides are present, only the ids disagree"

    # --- ② 真 N3-B CSV（含 17/28 列截断尾行）-----------------------------------------------------
    $gzPath = $EvidenceCsvGz
    if (-not $gzPath) {
        $gameRoot = Split-Path -Parent $project
        $gzPath = Join-Path $gameRoot "multiplayer_mod/build/lane-246-a1-evidence/attempt2/033924-N3-enemy-ring-Direct-Motion/B/hybrid-source-clock.csv.gz"
    }
    if (-not (Test-Path -LiteralPath $gzPath)) {
        $uncovered.Add([ordered]@{ item = "real N3-B CSV"; reason = "evidence gzip missing: $gzPath" })
        Check $false "real csv: evidence gzip present"
    } else {
        $realCsv = Join-Path $Out "N3-B.csv"
        $inStream = [IO.File]::OpenRead($gzPath)
        try {
            $gzStream = [IO.Compression.GZipStream]::new($inStream, [IO.Compression.CompressionMode]::Decompress)
            $outStream = [IO.File]::Create($realCsv)
            try { $gzStream.CopyTo($outStream) } finally { $outStream.Dispose(); $gzStream.Dispose() }
        } finally { $inStream.Dispose() }
        $realSha = (Get-FileHash $realCsv -Algorithm SHA256).Hash
        $realBytes = (Get-Item $realCsv).Length
        $inputManifest.Add([ordered]@{ role = "evidence-N3-B"; path = $realCsv; bytes = $realBytes; sha256 = $realSha })
        $realJson = Join-Path $Out "N3-B.analysis.json"
        $realRun = Invoke-Analyzer @("-NoProfile", "-File", $analyzer, "-Csv", $realCsv, "-Out", $realJson, "-Variant", "enemy-ring")
        $rj = Read-Json $realJson
        $cases.Add([ordered]@{ case = "real-N3-B"; exit = $realRun.exit; verdict = $rj.verdict; pendingReason = $rj.pendingReason; roleCounts = $rj.roleCounts; invalidSamples = $rj.samples.invalidSamples; invalidSampleReasons = $rj.invalidSampleReasons })
        Check ($realRun.exit -eq 3) "real csv: exit 3 (PENDING, old exit 0 was red)"
        Check ($rj.verdict -eq "PENDING" -and $rj.pendingReason -eq "source-role-rows-missing") "real csv: PENDING source-role-rows-missing"
        Check ([int]$rj.roleCounts.A -eq 0 -and [int]$rj.roleCounts.B -eq 99325) "real csv: roleCounts A=0 B=99325 (truncated tail row excluded from roleRows)"
        Check ([int]$rj.samples.invalidSamples -ge 1 -and @($rj.invalidSampleReasons.PSObject.Properties).Count -ge 1) "real csv: truncated tail row counted in invalidSamples with per-column reasons"
        Check ((@($rj.unavailableColumns) -contains "errCorrectionPx") -and (@($rj.unavailableColumns) -contains "errExtrapPx")) "real csv: hardcoded-NaN err columns recorded as unavailableColumns"

        $realAllowJson = Join-Path $Out "N3-B-allow.analysis.json"
        $realAllowRun = Invoke-Analyzer @("-NoProfile", "-File", $analyzer, "-Csv", $realCsv, "-Out", $realAllowJson, "-Variant", "enemy-ring", "-AllowPending")
        $raj = Read-Json $realAllowJson
        Check ($realAllowRun.exit -eq 0 -and $raj.pendingReason -eq "source-role-rows-missing") "-AllowPending: real csv exits 0 and retains pendingReason"

        # 大 CSV 不保留：记录 bytes/sha256 后删除。
        Remove-Item -LiteralPath $realCsv -Force
        $cases.Add([ordered]@{ case = "real-csv-cleanup"; removedBytes = $realBytes; sha256 = $realSha })
    }

    # --- ⑧ 静态契约（F8 正则，避免误计 $ErrorActionPreference）-----------------------------------
    $text = Get-Content -LiteralPath $analyzer -Raw
    Check ($text -match '\[string\[\]\]\$Csv') "static: -Csv is [string[]]"
    Check ($text -match '\$positionError') "static: renamed positionError variable present"
    $errorHits = [regex]::Matches($text, '(?i)\$error(?![A-Za-z])').Count
    Check ($errorHits -eq 0) "static: no read-only \$error assignment or reference remains (F8 regex, hits=$errorHits)"

    $uncovered.Add([ordered]@{ item = "attempt2 per-turn evidence"; reason = "turnRows not published at run time; 2/24 and 3/24 cannot be replayed offline" })
    $uncovered.Add([ordered]@{ item = "A-side 0B exact trigger"; reason = "player.log cleaned; no status.json/closed line; only the interrupted-close window can be inferred" })
    $uncovered.Add([ordered]@{ item = "②③ time-base alignment"; reason = "targetDisplaySourceMs is a local-domain value and sourceMillis is a source-domain value; P1 (two files + offset + HOLD) is out of #259 scope" })
} catch {
    $failures.Add("exception: " + $_.Exception.Message)
}

$verdict = if ($failures.Count -eq 0) { "PASS" } else { "FAIL" }
$result = [ordered]@{
    schema = 1
    status = $verdict
    checks = $checks
    failures = @($failures)
    cases = @($cases)
    redEvidence = @($redEvidence)
    uncovered = @($uncovered)
    inputs = @($inputManifest)
    analyzer = [ordered]@{ path = "tests/analyze_hybrid_source_clock.ps1"; sha256 = $analyzerSha; a5c37acFrozenSha256 = $(if ($redEvidence.Count -gt 0) { $redEvidence[0].analyzerSha256 } else { $null }) }
    invocation = [ordered]@{ command = $MyInvocation.Line; cwd = $PWD.Path; ps7 = $ps7 }
    powerShell = $PSVersionTable.PSVersion.ToString()
}
$result | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $Out "result.json") -Encoding utf8NoBOM
Write-Output ("EVIDENCE-CHAIN " + $verdict + " checks=" + $checks + " failures=" + $failures.Count + " out=" + $Out)
if ($verdict -ne "PASS") { exit 1 }
exit 0
