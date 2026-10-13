# Gitea #12 · 楼层/前厅 readiness 回归的**受审驱动**（tracked，唯一正式入口）
#
# 职责边界：
#   * 唯一正式入口：独占全新 GUID 的 **Temp 直接子目录**，跑 tracked runner，跑完即清。
#   * 只留**轻量结果**（判据 + 身份），写成 review-<label>-<guid8>.json（每轮新文件，CreateNew 不覆盖）。
#   * 全部实际输入（含本 driver、runner、夹具、抽取核验器、csc、pwsh）前后各一次 SHA256 逐项比对；
#     并发别的 worker 改动导致漂移时**如实报 DRIFT**（exit 4），不忽略、不豁免。
#   * 结束 fence / 清理 / 记录**都在真 finally 里各自受控**：任何一段失败都不吞另外两段，且都影响最终非 0 出口。
#   * 结果合同严格：非空可解析 + 必需字段与**真实类型** + 真实 compiler/test/runner/VerifySpans 全部出口。
#   * 超时是 **infra fail（exit 7）**，不是产品红；只终止**确证由本 driver 启动**的进程树，且必须有界确认终态：
#     未确认退出时**不删**它消费过的输出根。
#
# 用法：
#   pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d7-review -VerifySpans
#   pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d7-neg-expect -ExpectFailure          # 负控：绿套件不得算红
#   pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d7-neg-result -InjectBadResult missing-test-exit
#   pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d7-neg-fence -InjectFenceDrift
#   pwsh -NoProfile -File tests/run_floor_readiness_review.ps1 -Label d7-neg-prefix -TempBaseOverride <某个 junction 路径>
param(
    [Parameter(Mandatory = $true)][string]$Label,
    [ValidateSet('floor', 'seat-lifecycle')][string]$Mode = 'floor',
    [ValidateSet('', 'drop-identity-guard', 'shrink-by-connected-mask')][string]$Mutate = '',
    [switch]$InjectDescendantUnknown,
    [switch]$InjectDescendantMissing,
    [ValidateSet('', 'zero', 'negative', 'missing', 'null', 'string', 'overflow', 'valid-int', 'valid-long')][string]$InjectDescendantPid = '',
    [switch]$VerifySpans,
    [switch]$ExpectFailure,
    [switch]$InjectFenceDrift,
    [ValidateSet('', 'missing-test-exit', 'null-test-exit', 'broken-json', 'missing-compile-exit', 'string-passed', 'scalar-failures')][string]$InjectBadResult = '',
    [ValidateSet('', 'linger')][string]$InjectChildMode = '',
    [ValidateSet('', 'nonzero', 'hang')][string]$InjectSpanMode = '',
    [string]$RecordDir = '',
    [string]$TempBaseOverride = '',
    [int]$TimeoutSeconds = 600,
    [int]$SpanTimeoutSeconds = 600
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
foreach ($pair in @(@('TimeoutSeconds', $TimeoutSeconds, 600), @('SpanTimeoutSeconds', $SpanTimeoutSeconds, 600))) {
    if ($pair[1] -lt 1 -or $pair[1] -gt $pair[2]) { throw ("{0} 必须在 1..{1}（有界，不许无界等待）：{2}" -f $pair[0], $pair[2], $pair[1]) }
}
if ($Label -notmatch '^[A-Za-z0-9][A-Za-z0-9._-]{0,39}$' -or $Label.Contains('..')) {
    throw "unsafe label (只允许 [A-Za-z0-9._-]，不许 .. 或路径分隔)：$Label"
}
$project = Split-Path -Parent $PSScriptRoot
$pwshExe = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
if (-not (Test-Path -LiteralPath $pwshExe)) { throw "missing pwsh: $pwshExe" }
$runner = if ($Mode -eq 'seat-lifecycle') { Join-Path $PSScriptRoot 'test_first_floor_seat_lifecycle.ps1' } else { Join-Path $PSScriptRoot 'test_floor_readiness_product.ps1' }
$spanVerifier = Join-Path $PSScriptRoot 'verify_floor_product_spans.ps1'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if ($Mode -eq 'seat-lifecycle' -and $VerifySpans) { throw '-VerifySpans 只适用于 floor 模式（seat 模式没有 spans 抽取合同）' }
if ($Mode -eq 'floor' -and $Mutate) { throw '-Mutate 只适用于 seat-lifecycle 模式（floor 模式的变异合同不同）' }

$src = Join-Path $project 'src'
$inputs = if ($Mode -eq 'seat-lifecycle') {
    @(
        (Join-Path $src 'EtgMultiplayerFloors.cs'),
        (Join-Path $src 'EtgMultiplayerFoyerLobby.cs'),
        (Join-Path $src 'EtgMultiplayerSession.cs'),
        (Join-Path $src 'EtgMultiplayerIdentity.cs'),
        (Join-Path $src 'EtgMultiplayerBossRushFloors.cs'),
        (Join-Path $src 'BossRushRoutes.cs'),
        (Join-Path $src 'EtgMultiplayerFloorTransitionTrace.cs'),
        (Join-Path $src 'EtgMultiplayerLayoutBarrier.cs'),
        (Join-Path $src 'EtgMultiplayerGenerationAuthority.cs'),
        (Join-Path $src 'EtgMultiplayerReconnect.cs'),
        (Join-Path $src 'EtgMultiplayerProtocol.cs'),
        (Join-Path $src 'EtgMultiplayerLobbyRules.cs'),
        (Join-Path $src 'EtgMultiplayerMod.cs'),
        (Join-Path $project 'decompiled/GameManager.cs'),
        (Join-Path $project 'tools/sync_audit/bin/Debug/net8.0/Microsoft.CodeAnalysis.dll'),
        (Join-Path $project 'tools/sync_audit/bin/Debug/net8.0/Microsoft.CodeAnalysis.CSharp.dll'),
        (Join-Path $PSScriptRoot 'FirstFloorSeatLifecycleTests.cs'),
        $runner, $csc, $pwshExe, $PSCommandPath
    ) | Sort-Object -Unique
}
else {
    @(
        (Join-Path $src 'EtgMultiplayerFloors.cs'),
        (Join-Path $src 'EtgMultiplayerBossRushFloors.cs'),
        (Join-Path $src 'BossRushRoutes.cs'),
        (Join-Path $src 'EtgMultiplayerFloorTransitionTrace.cs'),
        (Join-Path $src 'EtgMultiplayerLayoutBarrier.cs'),
        (Join-Path $src 'EtgMultiplayerGenerationAuthority.cs'),
        (Join-Path $src 'EtgMultiplayerReconnect.cs'),
        (Join-Path $src 'EtgMultiplayerProtocol.cs'),
        (Join-Path $src 'EtgMultiplayerLobbyRules.cs'),
        (Join-Path $src 'EtgMultiplayerMod.cs'),
        (Join-Path $project 'decompiled/GameManager.cs'),
        (Join-Path $PSScriptRoot 'FloorReadinessProductRegression.cs'),
        $runner, $spanVerifier, $csc, $pwshExe, $PSCommandPath
    ) | Sort-Object -Unique
}
foreach ($p in $inputs) { if (-not (Test-Path -LiteralPath $p)) { throw "missing real input: $p" } }

$tempBase = if ($TempBaseOverride) { [IO.Path]::GetFullPath($TempBaseOverride).TrimEnd('\') } else { [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') }
$root = [IO.Path]::GetFullPath((Join-Path $tempBase ('etgm-issue12-review-' + $Label + '-' + [guid]::NewGuid().ToString('N'))))
if (-not [string]::Equals([IO.Path]::GetDirectoryName($root), $tempBase, [StringComparison]::OrdinalIgnoreCase)) {
    throw "output root 必须是 tempBase 的直接子目录：$root"
}

function Get-PathChainReparse([string]$Start, [switch]$SkipMissing) {
    # 从 Start 自身一路走到盘根，逐级查重解析点。返回第一个坏路径（无则 $null）与检查层级数。
    $levels = 0; $bad = $null
    $cur = [IO.Path]::GetFullPath($Start)
    while ($true) {
        if (Test-Path -LiteralPath $cur) {
            $item = Get-Item -LiteralPath $cur -Force -ErrorAction Stop
            if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -and $null -eq $bad) { $bad = $cur }
        }
        elseif (-not $SkipMissing) { throw "path chain unreadable: $cur" }
        $parent = [IO.Path]::GetDirectoryName($cur)
        if ([string]::IsNullOrEmpty($parent) -or $parent -eq $cur) { break }
        $levels++; $cur = $parent
    }
    return [pscustomobject]@{ Levels = $levels; Bad = $bad }
}
function Get-ReparseChildren([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return @() }
    return @(Get-ChildItem -LiteralPath $Path -Recurse -Force -ErrorAction Stop |
        Where-Object { ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 })
}
function Get-TreeBytes([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return 0 }
    $sum = 0
    foreach ($f in @(Get-ChildItem -LiteralPath $Path -Recurse -Force -File -ErrorAction Stop)) { $sum += $f.Length }
    return $sum
}

# ---- 生成前预检：Temp 根到盘根逐级查重解析点；任何一级是 junction/reparse 就**不生成**（exit 9）----
$preflight = Get-PathChainReparse -Start $tempBase
if ($null -ne $preflight.Bad -or (Test-Path -LiteralPath $root)) {
    Write-Output ("PREFLIGHT-REFUSE tempBase={0} badChain={1} levels={2} rootExists={3}（未创建任何输出）" -f `
            $tempBase, $preflight.Bad, $preflight.Levels, (Test-Path -LiteralPath $root))
    exit 9
}
Write-Output ("PREFLIGHT-OK tempBase={0} levels={1} 无重解析点" -f $tempBase, $preflight.Levels)

$fenceBefore = @{}
foreach ($p in $inputs) { $fenceBefore[$p] = (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash }
$script:blocked = $false; $script:fenceFail = $false; $script:recordFail = $false
$script:contractFail = $false; $script:infraFail = $false; $script:runFail = $false
$script:child = $null; $script:childConfirmed = $true; $script:liveChildren = @()
$script:drainFail = $false
$script:drift = @(); $script:residual = 'not-created'; $script:residualBytes = 0; $script:residualBytesKnown = $true
$script:bytesBefore = 0; $script:bytesAfter = 0; $script:childExited = $false
$script:spansMembers = $null; $script:spansExit = -1
$script:contractErrors = @(); $script:checks = 0; $script:executableSha = ''
$descendantsOk = $true; $descendantReport = @()
$script:childExit = -1; $result = $null

function Test-IntField($obj, [string]$name) {
    $p = $obj.PSObject.Properties[$name]
    if ($null -eq $p -or $null -eq $p.Value) { return $false }
    return ($p.Value -is [int] -or $p.Value -is [long] -or $p.Value -is [int16] -or $p.Value -is [byte])
}
function Get-IntField($obj, [string]$name) { return [int]$obj.PSObject.Properties[$name].Value }
# D15：严格 PID 验证（**契约检查与清理门共用同一个**，不许两处各写一份）：
# 必须是整数类型、> 0、且不超过 int32 上限（Windows PID 范围）；否则返回 $null 表示**未知**。
function Get-ValidPid($obj, [string]$name) {
    if (-not (Test-IntField $obj $name)) { return $null }
    try {
        # 直接读原值再转 long：越界值（如 4294967296）绝不能先转 [int] —— 那会抛异常，
        # 把「越界=未知」变成「运行失败」，反而不是我们要的保守判定。
        $v = [long]$obj.PSObject.Properties[$name].Value
    }
    catch { return $null }
    if ($v -le 0 -or $v -gt [int]::MaxValue) { return $null }
    return [int]$v
}

# 本轮唯一子进程助手：**Start 成功即登记**（不是 helper 返回后才记），有界等待 + 有界排空 + 终态确认，
# 进程对象及时 Dispose，但身份/等待/退出记录保留。任何一个 child 未确认终态或管道未排空 ⇒ 清理 BLOCKED。
function Invoke-BoundedChild {
    param([string]$File, [string]$Arguments, [int]$TimeoutSec, [int]$DrainMs = 10000, [string]$Tag)
    $psi = [System.Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = $File
    $psi.Arguments = $Arguments
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $psi.StandardOutputEncoding = [Text.Encoding]::UTF8
    $psi.StandardErrorEncoding = [Text.Encoding]::UTF8
    $proc = $null; $outTask = $null; $errTask = $null
    $started = $false
    $sw = [Diagnostics.Stopwatch]::StartNew()
    try {
        $proc = [System.Diagnostics.Process]::Start($psi)
        $started = $true
        # 立刻登记：此后任何异常都不会退化成"没有 child / confirmed=true"。
        $record = [pscustomobject]@{ tag = $Tag; pid = $proc.Id; file = $File; args = $Arguments; startedByThisDriver = $true
                                     startedAt = (Get-Date).ToString('o'); terminated = $false; timedOut = $false
                                     streamsDrained = $false; exitCode = $null; waitMs = $null; note = '' }
        $script:liveChildren += $record
        $outTask = $proc.StandardOutput.ReadToEndAsync()
        $errTask = $proc.StandardError.ReadToEndAsync()
        $timedOut = $false; $terminated = $false
        if ($proc.WaitForExit($TimeoutSec * 1000)) { $terminated = $true }
        else {
            $timedOut = $true
            try { $proc.Kill($true) } catch { try { $proc.Kill() } catch { } }
            $terminated = $proc.WaitForExit(10000)   # 有界确认终态；未确认就保持 false
        }
        $record.terminated = $terminated
        $record.timedOut = $timedOut
        $record.waitMs = $sw.ElapsedMilliseconds
        if ($terminated) { $record.exitCode = $proc.ExitCode }
        # 只在任务**确实完成**时取结果；否则明确 drain 超时，绝不 GetResult 无界等。
        $outDone = $outTask.Wait($DrainMs)
        $errDone = $errTask.Wait($DrainMs)
        $stdout = ''; $stderr = ''
        if ($outDone) { $stdout = $outTask.GetAwaiter().GetResult() } else { $record.note += 'stdout-drain-timeout;' }
        if ($errDone) { $stderr = $errTask.GetAwaiter().GetResult() } else { $record.note += 'stderr-drain-timeout;' }
        if ($outDone -and $errDone) { $record.streamsDrained = $true }
        $record.waitMs = $sw.ElapsedMilliseconds
        return [pscustomobject]@{
            identity = $record; timedOut = $timedOut; terminated = $terminated
            stdoutDrained = $outDone; stderrDrained = $errDone
            exitCode = $(if ($terminated) { $proc.ExitCode } else { $null }); stdout = $stdout; stderr = $stderr
        }
    }
    catch {
        # Start 之后出的任何错：记录保持 confirmed=false ⇒ 清理必须 BLOCKED，不许当"没 child"。
        if ($started -and $null -ne $proc) {
            try { $proc.Kill($true) } catch { }
            $stillThere = $null -ne (Get-Process -Id $proc.Id -ErrorAction SilentlyContinue)
            foreach ($r in $script:liveChildren) { if ($r.pid -eq $proc.Id) { $r.note += ('exception:' + $_.Exception.Message + ';'); $r.terminated = -not $stillThere } }
        }
        throw
    }
    finally {
        if ($null -ne $proc) { try { $proc.Dispose() } catch { } }
    }
}

Write-Output ("REVIEW label={0} mode={1} mutate={2} selfPid={3} out={4} timeoutSec={5}" -f $Label, $Mode, $(if ($Mutate) { $Mutate } else { 'none' }), $PID, $root, $TimeoutSeconds)

try {
    try {
        $childArgs = '-NoProfile -File "' + $runner + '" -Out "' + $root + '"' +
            $(if ($ExpectFailure) { ' -ExpectFailure' } else { '' }) +
            $(if ($Mutate) { ' -Mutate ' + $Mutate } else { '' }) +
            $(if ($Mode -eq 'seat-lifecycle' -and $InjectDescendantUnknown) { ' -InjectDescendantUnknown' } else { '' }) +
            $(if ($Mode -eq 'seat-lifecycle' -and $InjectDescendantMissing) { ' -InjectDescendantMissing' } else { '' })
        $run = Invoke-BoundedChild -File $pwshExe -TimeoutSec $TimeoutSeconds -Tag 'runner' -Arguments $childArgs
        $script:child = $run.identity
        $script:childConfirmed = $run.terminated
        if (-not ($run.stdoutDrained -and $run.stderrDrained)) {
            $script:drainFail = $true; $script:infraFail = $true
            Write-Output ("INFRA-FAIL 输出管道未在 {0}ms 内排空（父进程退出≠后代关掉继承管道）pid={1} terminated={2} note={3}" -f 10000, $run.identity.pid, $run.terminated, $run.identity.note)
        }
        if ($run.timedOut) {
            $script:infraFail = $true
            Write-Output ("INFRA-FAIL 子进程超时（{0}s）pid={1} 终态已确认={2}；只终止本 driver 启动的进程树" -f $TimeoutSeconds, $run.identity.pid, $run.terminated)
        }
        elseif (-not $script:infraFail) {
            $script:childExit = $run.exitCode
            $script:childExited = $true
            Write-Output ("CHILD pid={0} exit={1} terminal=true drained={2}" -f $run.identity.pid, $run.exitCode, $run.identity.streamsDrained)
        }
        if ($run.stdout) { Write-Output $run.stdout }
        if ($run.stderr) { Write-Output ("RUNNER-STDERR: {0}" -f $run.stderr) }

        $resultPath = Join-Path $root 'result.json'
        # D15：从**外层 cleanup 入口**验证 PID 选择——把 result.json 的 children[0].pid 改写成指定形态，
        # 之后仍然走同一个清理门（不绕过、不另写 helper）。
        if ($Mode -eq 'seat-lifecycle' -and $InjectDescendantPid -and -not $script:infraFail) {
            if (Test-Path -LiteralPath $resultPath) {
                $node = [System.Text.Json.Nodes.JsonNode]::Parse([IO.File]::ReadAllText($resultPath))
                $kidsNode = $node['children']
                if ($null -ne $kidsNode -and $kidsNode.AsArray().Count -gt 0) {
                    $child0 = $kidsNode.AsArray()[0]
                    $realPid = [int]([string]$child0['pid'])
                    switch ($InjectDescendantPid) {
                        'zero' { $child0['pid'] = [System.Text.Json.Nodes.JsonValue]::Create(0) }
                        'negative' { $child0['pid'] = [System.Text.Json.Nodes.JsonValue]::Create(-1) }
                        'missing' { $null = $child0.AsObject().Remove('pid') }
                        'null' { $child0['pid'] = $null }
                        'string' { $child0['pid'] = [System.Text.Json.Nodes.JsonValue]::Create('not-a-pid') }
                        'overflow' { $child0['pid'] = [System.Text.Json.Nodes.JsonValue]::Create([long]4294967296) }
                        'valid-int' { $child0['pid'] = [System.Text.Json.Nodes.JsonValue]::Create($realPid) }
                        'valid-long' { $child0['pid'] = [System.Text.Json.Nodes.JsonValue]::Create([long]$realPid) }
                    }
                    [IO.File]::WriteAllText($resultPath, $node.ToJsonString(), [Text.UTF8Encoding]::new($false))
                    Write-Output ("INJECT-DESCENDANT-PID {0}（改写 children[0].pid={1}；仍走同一清理门）" -f $InjectDescendantPid, [string]$child0['pid'])
                }
                else { Write-Output 'INJECT-DESCENDANT-PID 跳过：结果里没有 children' }
            }
            else { Write-Output 'INJECT-DESCENDANT-PID 跳过：result.json 不存在' }
        }
        if ($InjectChildMode -eq 'linger' -and -not $script:infraFail) {
            # 真实负控（不靠把 helper 假返回 true）：父进程自己很快退出，但后代继承 stdout 管道继续持有它。
            $grand = "'" + $pwshExe + "','-NoProfile','-Command','Start-Sleep -Seconds 8'"
            $lingerCmd = "Start-Process -FilePath '" + $pwshExe + "' -ArgumentList " + $grand + " -NoNewWindow; Start-Sleep -Milliseconds 400"
            $linger = Invoke-BoundedChild -File $pwshExe -TimeoutSec $TimeoutSeconds -DrainMs 1500 -Tag 'linger-holder' -Arguments ('-NoProfile -Command "' + $lingerCmd + '"')
            Write-Output ("LINGER pid={0} terminated={1} drained={2} note={3}" -f $linger.identity.pid, $linger.terminated, $linger.identity.streamsDrained, $linger.identity.note)
            if (-not ($linger.stdoutDrained -and $linger.stderrDrained)) {
                $script:drainFail = $true; $script:infraFail = $true
                Write-Output 'INFRA-FAIL linger：父已退出但继承管道仍被后代持有 ⇒ 有界排空超时，不删其消费根'
            }
        }
        if (-not (Test-Path -LiteralPath $resultPath)) {
            if (-not $script:infraFail) { $script:contractFail = $true; $script:contractErrors += 'result.json 缺失（runner 结果没写成）' }
        }
        else {
            if ($InjectBadResult) {
                $bad = switch ($InjectBadResult) {
                    'missing-test-exit' { '{"compileExit":1,"failures":[],"passed":null}' }
                    'null-test-exit' { '{"compileExit":0,"testExit":null,"passed":true,"failures":[]}' }
                    'broken-json' { '{"compileExit":0,"testExit":' }
                    'missing-compile-exit' { '{"testExit":0,"passed":true,"failures":[],"executableSha256":"' + ('a' * 64) + '","protocol":131}' }
                    'string-passed' { '{"compileExit":0,"testExit":0,"passed":"True","failures":[],"executableSha256":"' + ('a' * 64) + '","protocol":131,"output":["PASS x"]}' }
                    'scalar-failures' { '{"compileExit":0,"testExit":0,"passed":true,"failures":"none","executableSha256":"' + ('a' * 64) + '","protocol":131,"output":["PASS x"]}' }
                }
                Set-Content -LiteralPath $resultPath -Value $bad -Encoding utf8NoBOM
                Write-Output ("INJECT-BAD-RESULT {0}" -f $InjectBadResult)
            }
            $raw = Get-Content -LiteralPath $resultPath -Raw
            try { $result = $raw | ConvertFrom-Json }
            catch { $result = $null; $script:contractFail = $true; $script:contractErrors += ('result.json 不可解析：' + $_.Exception.Message) }
            if ($null -eq $result) {
                $script:contractFail = $true
                if ($script:contractErrors -notcontains 'result.json 为空或不可解析') { $script:contractErrors += 'result.json 为空或不可解析' }
            }
            else {
                foreach ($need in @('compileExit', 'testExit', 'passed', 'failures', 'executableSha256', 'protocol', 'output')) {
                    if ($null -eq $result.PSObject.Properties[$need]) { $script:contractFail = $true; $script:contractErrors += ("缺字段 " + $need) }
                }
                # 类型必须是**真实类型**：布尔就是布尔、数组就是数组（不许字符串 True / 数字 1 / 标量冒充）。
                if ($result.PSObject.Properties['passed']) {
                    if ($null -eq $result.passed) { $script:contractFail = $true; $script:contractErrors += 'passed 为 null（不得当通过）' }
                    elseif ($result.passed -isnot [bool]) { $script:contractFail = $true; $script:contractErrors += ('passed 类型不是布尔（实际 ' + $result.passed.GetType().Name + '）') }
                    elseif ($result.passed -ne $true) { $script:contractFail = $true; $script:contractErrors += 'passed != true（结果不符合本轮预期合同）' }
                }
                foreach ($arrField in @('failures', 'output')) {
                    $p = $result.PSObject.Properties[$arrField]
                    if ($null -ne $p -and $null -eq $p.Value) { $script:contractFail = $true; $script:contractErrors += ($arrField + ' 为 null（必须是数组）') }
                    elseif ($null -ne $p -and $p.Value -isnot [Array]) { $script:contractFail = $true; $script:contractErrors += ($arrField + ' 类型不是数组（实际 ' + $p.Value.GetType().Name + '）') }
                }
                $logLines = @($result.output)
                $script:checks = @($logLines | Where-Object { $_ -like 'PASS *' -or $_ -like 'FAIL *' }).Count
                if ($script:checks -le 0) { $script:contractFail = $true; $script:contractErrors += 'PASS/FAIL 行数为 0（结果日志缺失）' }
                $script:executableSha = [string]$result.executableSha256
                if ($script:executableSha -notmatch '^[0-9A-Fa-f]{64}$') { $script:contractFail = $true; $script:contractErrors += 'executableSha256 不是 64 位十六进制' }
                if (Test-IntField $result 'protocol') {
                    if ((Get-IntField $result 'protocol') -le 0) { $script:contractFail = $true; $script:contractErrors += 'protocol <= 0' }
                }
                else { $script:contractFail = $true; $script:contractErrors += 'protocol 缺失/类型非法' }
                if (Test-IntField $result 'compileExit') {
                    if ((Get-IntField $result 'compileExit') -ne 0) { $script:contractFail = $true; $script:contractErrors += 'compileExit != 0（编译失败不得 PASS）' }
                }
                elseif ($null -ne $result.PSObject.Properties['compileExit']) { $script:contractFail = $true; $script:contractErrors += 'compileExit 类型非法或为 null' }
                if (Test-IntField $result 'testExit') {
                    $te = Get-IntField $result 'testExit'
                    if ($ExpectFailure) { if ($te -ne 1) { $script:contractFail = $true; $script:contractErrors += 'ExpectFailure 模式 testExit != 1' } }
                    elseif ($te -ne 0) { $script:contractFail = $true; $script:contractErrors += 'testExit != 0' }
                }
                else { $script:contractFail = $true; $script:contractErrors += 'testExit 缺失或为 null（此前会被 [int]$null 折成 0）' }
                $failCount = @($result.failures).Count
                if ($ExpectFailure) {
                    if ($failCount -le 0) { $script:contractFail = $true; $script:contractErrors += 'ExpectFailure 模式没有任何失败项' }
                }
                elseif ($failCount -ne 0) { $script:contractFail = $true; $script:contractErrors += ("失败项 " + $failCount + " 条") }
            }
        }
        # D13：seat 模式下 runner 内部的真实 child（csc / 测试 exe）必须逐个报告 pid/终态/排空；
        # 缺报告或任一项未确认 ⇒ 契约失败。**不得**用「runner 已退出」推断其后代已退出。
        if ($Mode -eq 'seat-lifecycle' -and $null -ne $result) {
            $kidsProp = $result.PSObject.Properties['children']
            $kidsConfirmedProp = $result.PSObject.Properties['childrenAllConfirmed']
            if ($null -eq $kidsProp -or $null -eq $kidsProp.Value -or @($kidsProp.Value).Count -eq 0) {
                $script:contractFail = $true; $script:contractErrors += 'seat 模式：runner 未报告内部真实 child（children 为空）'
            }
            else {
                $idx = 0
                foreach ($kid in @($kidsProp.Value)) {
                    $idx++
                    if ($null -eq (Get-ValidPid $kid 'pid')) {
                        $script:contractFail = $true; $script:contractErrors += ("seat child #{0} 缺合法 pid（严格：整数类型、1..int32 上限）" -f $idx)
                    }
                    foreach ($flag in @('terminated', 'drained')) {
                        $fp = $kid.PSObject.Properties[$flag]
                        if ($null -eq $fp -or $fp.Value -isnot [bool]) {
                            $script:contractFail = $true; $script:contractErrors += ("seat child #{0} 的 {1} 不是布尔" -f $idx, $flag)
                        }
                        elseif ($fp.Value -ne $true) {
                            $script:contractFail = $true; $script:contractErrors += ("seat child #{0} {1}=false（终态/排空未确认）" -f $idx, $flag)
                        }
                    }
                }
                if ($null -ne $kidsConfirmedProp -and $kidsConfirmedProp.Value -is [bool] -and $kidsConfirmedProp.Value -ne $true) {
                    $script:contractFail = $true; $script:contractErrors += 'seat 模式：childrenAllConfirmed != true'
                }
            }
        }
        # runner 子进程退出合同：**测试执行码**（result.testExit）与 **wrapper/基础设施码**（childExit）分开看。
        # 真实 runner 合同（test_floor_readiness_product.ps1:150-161）：结果符合预期 → passed=true → 正常收尾 exit 0；
        # 不符合预期 → 结果已经写盘，然后 throw ⇒ childExit=1。所以两种模式都要求 childExit=0，
        # 非 0 一律是"结果写完后 runner 又抛错"或 wrapper 基础设施错，**不得**当验收成功。
        if (-not $script:infraFail) {
            if ($script:childExit -ne 0) {
                $script:contractFail = $true
                $script:contractErrors += ("runner childExit=" + $script:childExit + "（wrapper/基础设施非 0：结果写后抛错也算）")
            }
        }
        if ($VerifySpans -and -not $script:infraFail) {
            $spanOut = Join-Path $root 'spans.json'
            $spanArgs = switch ($InjectSpanMode) {
                'nonzero' { '-NoProfile -File "' + $spanVerifier + '" -Run "' + (Join-Path $root 'no-such-run') + '" -Out "' + $spanOut + '"' }
                'hang' { '-NoProfile -Command "Start-Sleep -Seconds 600"' }
                default { '-NoProfile -File "' + $spanVerifier + '" -Run "' + $root + '" -Out "' + $spanOut + '"' }
            }
            $spans = Invoke-BoundedChild -File $pwshExe -TimeoutSec $SpanTimeoutSeconds -Tag 'span-verifier' -Arguments $spanArgs
            $script:spansExit = if ($null -ne $spans.exitCode) { $spans.exitCode } else { -1 }
            if ($spans.stdout) { Write-Output $spans.stdout }
            if (-not ($spans.stdoutDrained -and $spans.stderrDrained)) {
                $script:drainFail = $true; $script:infraFail = $true
                Write-Output ("INFRA-FAIL span 输出管道未排空 pid={0} terminated={1} note={2}" -f $spans.identity.pid, $spans.terminated, $spans.identity.note)
            }
            if ($spans.timedOut -or -not $spans.terminated) {
                $script:infraFail = $true
                Write-Output ("INFRA-FAIL VerifySpans 超时/终态未确认 pid={0} terminated={1}" -f $spans.identity.pid, $spans.terminated)
            }
            Write-Output ("SPANS exit={0} pid={1} terminal={2} drained={3}" -f $script:spansExit, $spans.identity.pid, $spans.terminated, $spans.identity.streamsDrained)
            if (-not $script:infraFail) {
                if ($script:spansExit -ne 0) { $script:contractFail = $true; $script:contractErrors += ("VerifySpans exit=" + $script:spansExit) }
                elseif (-not (Test-Path -LiteralPath $spanOut)) { $script:contractFail = $true; $script:contractErrors += 'VerifySpans 没写出 spans.json（未完成）' }
                else {
                    try { $script:spansMembers = @((Get-Content -LiteralPath $spanOut -Raw | ConvertFrom-Json).members).Count }
                    catch { $script:contractFail = $true; $script:contractErrors += 'spans.json 不可解析' }
                    if ($null -ne $script:spansMembers -and $script:spansMembers -le 0) { $script:contractFail = $true; $script:contractErrors += 'spans members <= 0' }
                }
            }
        }
    }
    catch {
        $script:runFail = $true
        Write-Output ("RUN-FAIL: {0}" -f $_.Exception.Message)
    }
}
finally {
    # ---- 结束 fence（独立受控；并发 worker 的合法改动照样如实报 DRIFT）----
    try {
        foreach ($p in $inputs) {
            $now = (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash
            if ($now -cne $fenceBefore[$p]) { $script:drift += $p }
        }
        if ($InjectFenceDrift -and $script:drift.Count -eq 0) { $script:drift += '<injected-fence-drift-negative-control>' }
        if ($script:drift.Count -gt 0) { $script:fenceFail = $true }
        Write-Output ("FENCE inputs={0} {1}" -f $inputs.Count,
            $(if ($script:fenceFail) { 'DRIFT ' + ($script:drift -join ';') } else { 'OK 全部实际输入逐字节未变（含本 driver 与 pwsh）' }))
    }
    catch {
        $script:fenceFail = $true
        Write-Output ("FENCE-FAIL 身份重算抛错（不许当通过）：{0}" -f $_.Exception.Message)
    }

    # ---- 清理（独立受控；目标与**所有祖先**都不豁免重解析点检查）----
    try {
        if (-not (Test-Path -LiteralPath $root)) {
            $script:residual = 'none'; Write-Output 'CLEANUP none: 目标从未建立'
        }
        else {
            $script:bytesBefore = Get-TreeBytes $root
            $chain = Get-PathChainReparse -Start $root
            $links = @(Get-ReparseChildren -Path $root)
            # D14：seat 模式下 runner 报告的**每个内部后代**（csc / 测试 exe）必须逐个严格验证后进入拒删条件：
            # 缺字段、类型不对、无合法 pid、未终止、未排空、进程仍在 ⇒ 一律视为**未知** ⇒ 拒删。
            # 只有「测试红但所有进程终态已证」才允许回收；不用宽松 cast、不给缺字段默认 true。
            $descendantsOk = $true
            $descendantReport = @()
            if ($Mode -eq 'seat-lifecycle') {
                $kidsProp = if ($null -ne $result) { $result.PSObject.Properties['children'] } else { $null }
                if ($null -eq $kidsProp -or $null -eq $kidsProp.Value -or @($kidsProp.Value).Count -eq 0) {
                    $descendantsOk = $false
                    $descendantReport += [pscustomobject]@{ tag = '<missing>'; pid = $null; terminated = $null; drained = $null; gone = $null }
                }
                else {
                    foreach ($kid in @($kidsProp.Value)) {
                        $kp = $kid.PSObject.Properties
                        $kidPid = Get-ValidPid $kid 'pid'
                        $term = if ($null -ne $kp['terminated'] -and $kp['terminated'].Value -is [bool]) { [bool]$kp['terminated'].Value } else { $null }
                        $drain = if ($null -ne $kp['drained'] -and $kp['drained'].Value -is [bool]) { [bool]$kp['drained'].Value } else { $null }
                        $gone = if ($null -ne $kidPid) { $null -eq (Get-Process -Id $kidPid -ErrorAction SilentlyContinue) } else { $null }
                        $ok = ($null -ne $kidPid) -and ($term -eq $true) -and ($drain -eq $true) -and ($gone -eq $true)
                        if (-not $ok) { $descendantsOk = $false }
                        $descendantReport += [pscustomobject]@{ tag = [string]$kp['tag'].Value; pid = $kidPid; terminated = $term; drained = $drain; gone = $gone }
                    }
                }
                $confirmedProp = if ($null -ne $result) { $result.PSObject.Properties['childrenAllConfirmed'] } else { $null }
                if ($null -eq $confirmedProp -or $confirmedProp.Value -isnot [bool] -or $confirmedProp.Value -ne $true) { $descendantsOk = $false }
                Write-Output ("DESCENDANTS ok={0} reported={1}（未知后代 ⇒ 拒删，不以父退出代替）" -f $descendantsOk, $descendantReport.Count)
            }
            # 清理门禁覆盖**本轮启动的全部 child**（runner + span + 任何注入子进程），逐个确认终态与排空。
            $childReport = @()
            $allConfirmed = $true
            foreach ($c in @($script:liveChildren)) {
                $live = Get-Process -Id $c.pid -ErrorAction SilentlyContinue
                $gone = ($null -eq $live)
                $ok = $gone -and $c.terminated -and $c.streamsDrained
                if (-not $ok) { $allConfirmed = $false }
                $childReport += [pscustomobject]@{ tag = $c.tag; pid = $c.pid; startedAt = $c.startedAt; gone = $gone; terminated = $c.terminated
                                                   timedOut = $c.timedOut; drained = $c.streamsDrained; exitCode = $c.exitCode }
            }
            # 枚举失败（拿不到进程列表）也算不可确认 ⇒ BLOCKED，不许当成"没有 child"。
            try { $null = @(Get-Process -ErrorAction Stop | Select-Object -First 1) } catch { $allConfirmed = $false }
            $canDelete = ($null -eq $chain.Bad) -and $links.Count -eq 0 -and $allConfirmed -and $descendantsOk
            if (-not $canDelete) {
                $script:blocked = $true; $script:residual = $root
                # 未被删除的残留**实测**字节；测不到就写 UNKNOWN，绝不写 0。
                try { $script:bytesAfter = Get-TreeBytes $root; $script:residualBytesKnown = $true }
                catch { $script:bytesAfter = $null; $script:residualBytesKnown = $false }
                Write-Output ("BLOCKED badChain={0} ancestorsChecked={1} reparseChildren={2} children={3} allConfirmed={4} descendantsOk={5} bytesBefore={6} residualBytes={7} root={8}" -f `
                        $chain.Bad, $chain.Levels, $links.Count, $childReport.Count, $allConfirmed, $descendantsOk, $script:bytesBefore,
                    $(if ($script:residualBytesKnown) { $script:bytesAfter } else { 'UNKNOWN' }), $root)
            }
            else {
                [System.IO.Directory]::Delete($root, $true)
                $script:bytesAfter = Get-TreeBytes $root
                $script:residual = $(if (Test-Path -LiteralPath $root) { $root } else { 'none' })
                if ($script:residual -ne 'none') { $script:blocked = $true }
                Write-Output ("CLEANUP before={0} after={1} deleted={2} ancestorsChecked={3} reparseChildren=0 children={4} allConfirmed={5} descendantsOk={6} residual={7}" -f `
                        $script:bytesBefore, $script:bytesAfter, ($script:bytesBefore - $script:bytesAfter), $chain.Levels, $childReport.Count, $allConfirmed, $descendantsOk, $script:residual)
            }
        }
    }
    catch {
        $script:blocked = $true; $script:residual = $root
        try { $script:bytesAfter = Get-TreeBytes $root; $script:residualBytesKnown = $true } catch { $script:bytesAfter = $null; $script:residualBytesKnown = $false }
        Write-Output ("CLEANUP-FAIL（不许假装清干净）：{0} residual={1} residualBytes={2}" -f $_.Exception.Message, $root,
            $(if ($script:residualBytesKnown) { $script:bytesAfter } else { 'UNKNOWN' }))
    }

    # ---- 轻量结果（独立受控；FileMode::CreateNew，写失败必须传播）----
    try {
        if (-not $RecordDir) { $RecordDir = Join-Path $project 'local\issue12' }
        if (-not (Test-Path -LiteralPath $RecordDir)) { $null = New-Item -ItemType Directory -Path $RecordDir }
        $recordPath = Join-Path $RecordDir ('review-' + $Label + '-' + [guid]::NewGuid().ToString('N').Substring(0, 8) + '.json')
        $record = [ordered]@{
            label = $Label; mode = $Mode; mutate = $Mutate
            expectFailure = [bool]$ExpectFailure; verifySpans = [bool]$VerifySpans
            childExit = $script:childExit; spansExit = $script:spansExit; spansMembers = $script:spansMembers
            checks = $script:checks
            failures = @($(if ($null -ne $result) { $result.failures } else { @() }))
            executableSha256 = $script:executableSha
            contractErrors = @($script:contractErrors)
            contractFail = $script:contractFail; infraFail = $script:infraFail; runFail = $script:runFail
            childProcess = $script:child; children = @($childReport); childTerminalConfirmed = $script:childConfirmed
            runnerChildren = @($(if ($null -ne $result -and $null -ne $result.PSObject.Properties['children']) { $result.children } else { @() }))
            drainFail = $script:drainFail; injectedChildMode = $InjectChildMode; injectedSpanMode = $InjectSpanMode
            fence = [ordered]@{ inputs = $inputs.Count; drift = @($script:drift); ok = -not $script:fenceFail
                                before = @($inputs | ForEach-Object { [pscustomobject]@{ path = $_; sha256 = $fenceBefore[$_] } }) }
            cleanup = [ordered]@{ blocked = $script:blocked; bytesBefore = $script:bytesBefore; bytesAfter = $script:bytesAfter
                                  residualBytesKnown = $script:residualBytesKnown; residual = $script:residual
                                  descendantsOk = $descendantsOk; descendants = @($descendantReport) }
            tempBase = $tempBase; preflightLevels = $preflight.Levels
            injectedFenceDrift = [bool]$InjectFenceDrift; injectedBadResult = $InjectBadResult
            injectedDescendantPid = $InjectDescendantPid
        }
        $json = $record | ConvertTo-Json -Depth 8
        $bytes = [Text.Encoding]::UTF8.GetBytes($json)
        $fs = [IO.File]::Open($recordPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try { $fs.Write($bytes, 0, $bytes.Length); $fs.Flush($true) } finally { $fs.Dispose() }
        Write-Output ("RECORD {0} bytes={1} mode=CreateNew" -f $recordPath, $bytes.Length)
    }
    catch {
        $script:recordFail = $true
        Write-Output ("RECORD-FAIL（轻量结果没写成，记为失败）：{0}" -f $_.Exception.Message)
    }
}

$verdict = if ($script:contractFail) { 'CONTRACT' } elseif ($script:infraFail) { 'INFRA' } elseif ($script:runFail) { 'RUN' } else { 'OK' }
Write-Output ("CONTRACT verdict={0} errors={1}" -f $verdict, $(if ($script:contractErrors.Count) { $script:contractErrors -join ' | ' } else { 'none' }))
if ($script:infraFail) { Write-Output 'EXIT-NONZERO reason=infra-timeout-or-unconfirmed'; exit 7 }
if ($script:contractFail) { Write-Output 'EXIT-NONZERO reason=result-contract'; exit 6 }
if ($script:runFail) { Write-Output 'EXIT-NONZERO reason=run-fail'; exit 8 }
if ($script:blocked) { Write-Output 'EXIT-NONZERO reason=cleanup-BLOCKED'; exit 3 }
if ($script:fenceFail) { Write-Output 'EXIT-NONZERO reason=source-DRIFT'; exit 4 }
if ($script:recordFail) { Write-Output 'EXIT-NONZERO reason=record-FAIL'; exit 5 }
exit 0
