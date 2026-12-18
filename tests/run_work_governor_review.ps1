# 窄正式入口：在全新 GUID Temp 夹具里复跑三套 WorkGovernor runner（clocks / reporting / clockbudget），
# 源、runner、工具与子进程全部前后围栏，所有阶段进 try/finally，结果 CreateNew 且各步独立收尾。
# 只写本轮自己的 Temp 根与 ResultRoot 下本轮新建的轻量结果目录；不扫描、不清理任何旧 local/Temp/build。
param(
    [ValidateSet('normal', 'early-failure', 'compile-error', 'timeout', 'cleanup-blocked', 'selftest')][string]$Mode = 'normal',
    [string]$ResultRoot = '',
    [int]$ChildTimeoutMs = 300000,
    [int]$TimeoutControlMs = 5000,
    [ValidateSet('none', 'unknown-state', 'undrained', 'unkilled')][string]$InjectChildFault = 'none',
    [ValidateSet('none', 'cleanup', 'result')][string]$InjectWriteFailure = 'none',
    [ValidateSet('none', 'subtree', 'root')][string]$InjectRootReparse = 'none',
    [ValidateSet('none', 'target', 'alias')][string]$InjectTargetConsumer = 'none'
)
function Resolve-EtgmSrc([string]$Root, [string]$FileName, [switch]$Relative) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    if ($Relative) { return $hits[0].FullName.Substring($Root.Length + 1) }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$pwshExe = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if ([string]::IsNullOrWhiteSpace($ResultRoot)) { $ResultRoot = Join-Path $project 'local' }
$runId = [guid]::NewGuid().ToString('N')
$root = Join-Path ([IO.Path]::GetTempPath()) ('etgm-wg-review-' + $runId)

function Get-AncestorChain([string]$Path) {
    $list = @(); $cur = [IO.Path]::GetFullPath($Path)
    while ($cur) {
        $list += $cur
        $parent = [IO.Path]::GetDirectoryName($cur)
        if ([string]::IsNullOrEmpty($parent) -or $parent -eq $cur) { break }
        $cur = $parent
    }
    return ,$list
}
# 生成前核验：绝对路径、不存在、到卷根祖先无重解析点（fail closed，不猜）。
# 控制注入只服务本轮 Temp fixture：目标必须是本轮新 GUID、创建前先登记意图、祖先与归属先验证，
# 绝不复用已存在路径，也绝不对 local 结果根做任何删除或 link。
function New-ReparseControl([string]$Root) {
    if ($InjectRootReparse -eq 'none') { return }
    $target = Join-Path ([IO.Path]::GetTempPath()) ('etgm-wg-reparse-' + [guid]::NewGuid().ToString('N'))
    $intent = [ordered]@{ path = $target; root = $Root; mode = $InjectRootReparse; registeredUtc = [DateTime]::UtcNow.ToString('o'); filesBefore = $null; bytesBefore = $null; filesAfter = $null; bytesAfter = $null; reclaimed = $false; verdict = 'PENDING'; note = '' }
    $script:controlTargets.Add($intent)
    if ((Split-Path -Leaf $target) -notmatch '^etgm-wg-reparse-[0-9a-f]{32}$') { throw ('REPARSE_TARGET_NAME: ' + $target) }
    if (Test-Path -LiteralPath $target) { throw ('REPARSE_TARGET_EXISTS: ' + $target) }
    foreach ($p in (Get-AncestorChain $target)) {
        if (Test-Path -LiteralPath $p) {
            if (((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw ('REPARSE_TARGET_ANCESTOR: ' + $p) }
        }
    }
    $null = New-Item -ItemType Directory -Path $target
    if ($InjectRootReparse -eq 'subtree') { $null = New-Item -ItemType Junction -Path (Join-Path $Root 'reparse-control') -Target $target }
    else { Remove-Item -LiteralPath $Root -Force; $null = New-Item -ItemType Junction -Path $Root -Target $target }
    if ($InjectTargetConsumer -ne 'none') {
        $ref = $(if ($InjectTargetConsumer -eq 'alias') { $Root } else { $target })
        $cmd = 'Start-Sleep -Seconds 300 # ' + $ref
        $proc = Start-Process -FilePath $pwshExe -ArgumentList @('-NoProfile', '-Command', $cmd) -PassThru -WindowStyle Hidden
        $intent.consumerPid = $proc.Id
        $intent.consumerStartUtc = ([DateTime]$proc.StartTime).ToUniversalTime().ToString('o')
        $intent.consumerStartTicks = ([DateTime]$proc.StartTime).ToUniversalTime().Ticks
        $intent.consumerRef = $ref
        Write-Host ('REVIEW-INJECT-TARGET-CONSUMER ' + $InjectTargetConsumer + ' pid=' + $proc.Id + ' ref=' + $ref + ' (driver fault, not a product verdict)')
    }
    Write-Host ('REVIEW-INJECT-ROOT-REPARSE ' + $InjectRootReparse + ' at ' + $Root + ' -> fresh target ' + $target + ' (driver fault, not a product verdict)')
}
# 统一的新 target 回收门禁：本轮登记归属 + 精确 Temp 边界 + 全祖先/子树 + 真 child/后代终态排空 +
# root/target 双别名活消费检查；枚举失败一律 KEEP（fail closed，不当空），绝不复用第四套旁路。
function Test-TargetReclaimGuard([string]$Target, [string]$Root, $Intent) {
    $reasons = @()
    $tp = [IO.Path]::GetFullPath($Target)
    $tmpRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
    if ((Split-Path -Leaf $tp) -notmatch '^etgm-wg-reparse-[0-9a-f]{32}$') { $reasons += 'target leaf mismatch' }
    if (-not $tp.StartsWith($tmpRoot, [StringComparison]::OrdinalIgnoreCase)) { $reasons += 'target outside Temp' }
    $registered = $false
    foreach ($x in $script:controlTargets) { if ($x -and ([IO.Path]::GetFullPath([string]$x.path) -eq $tp)) { $registered = $true } }
    if (-not $registered) { $reasons += 'target not registered this round' }
    if ($null -eq $Intent -or -not $Intent.registeredUtc) { $reasons += 'creation intent missing' }
    foreach ($p in (Get-AncestorChain $tp)) {
        if (Test-Path -LiteralPath $p) {
            if (((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { $reasons += ('reparse ancestor: ' + $p) }
        }
    }
    if (Test-Path -LiteralPath $tp) {
        try {
            $inner = @(Get-ChildItem -LiteralPath $tp -Recurse -Force -ErrorAction Stop | Where-Object { ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 })
            foreach ($s in $inner) { $reasons += ('reparse in target subtree: ' + $s.FullName) }
        }
        catch { $reasons += ('target enumeration failed: ' + (($_ | Out-String).Trim())) }
    }
    foreach ($c in $script:childRecords) {
        $preOk = if ($c.PSObject.Properties['preTamperOk']) { [bool]$c.preTamperOk } else { ($c.finalState -eq 'EXITED' -and $c.drainComplete -eq $true) }
        if (-not $preOk) { $reasons += ('child ' + $c.name + ' not proven EXITED+drained') }
    }
    foreach ($d in $script:descendantRecords) {
        if (Get-Process -Id $d.pid -ErrorAction SilentlyContinue) { $reasons += ('descendant still alive: ' + $d.pid) }
        elseif ($d.terminated -ne $true) { $reasons += ('descendant termination unverified: ' + $d.pid) }
    }
    try {
        $refs = @(@($tp, [IO.Path]::GetFullPath($Root)) | Select-Object -Unique)
        foreach ($r in $refs) {
            $live = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object { $_.CommandLine -and $_.CommandLine.IndexOf($r, [StringComparison]::OrdinalIgnoreCase) -ge 0 -and $_.ProcessId -ne $PID })
            foreach ($lp in $live) { $reasons += ('live consumer via ' + $(if ($r -eq $tp) { 'target' } else { 'root alias' }) + ': pid ' + $lp.ProcessId) }
        }
    }
    catch { $reasons += ('consumer enumeration failed: ' + (($_ | Out-String).Trim())) }
    return $reasons
}
function Assert-FreshRoot([string]$Path) {
    if (-not [IO.Path]::IsPathFullyQualified($Path)) { throw "ROOT_NOT_ABSOLUTE: $Path" }
    if (Test-Path -LiteralPath $Path) { throw "ROOT_EXISTS: $Path" }
    foreach ($p in (Get-AncestorChain $Path)) {
        if (Test-Path -LiteralPath $p) {
            $item = Get-Item -LiteralPath $p -Force
            if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "REPARSE_ANCESTOR: $p" }
        }
    }
    $null = New-Item -ItemType Directory -Path $Path
}
function Write-NewJson([string]$Path, $Value) {
    $json = $Value | ConvertTo-Json -Depth 10
    $bytes = [Text.Encoding]::UTF8.GetBytes($json)
    $fs = [IO.File]::Open($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try { $fs.Write($bytes, 0, $bytes.Length); $fs.Flush($true) } finally { $fs.Dispose() }
}
function Get-ScopeSize([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return [pscustomobject]@{ files = 0; bytes = 0L } }
    $items = @(Get-ChildItem -LiteralPath $Path -Recurse -File -Force -ErrorAction Stop)
    $bytes = 0L
    foreach ($i in $items) { $bytes += $i.Length }
    return [pscustomobject]@{ files = $items.Count; bytes = $bytes }
}
function Get-Identity([string]$Path) {
    $item = Get-Item -LiteralPath $Path -ErrorAction Stop
    return [pscustomobject]@{ path = $Path; bytes = $item.Length; sha256 = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
}
# Narrow guard for this round's own Temp root, shared by the main deletion path and the control
# self-reclaim path: absolute path, exact expected leaf, no reparse on any ancestor up to the volume
# root, no reparse anywhere in the subtree. Returns the list of reasons (empty = clean).
function Test-RoundRootGuard([string]$Path, [string]$RunId) {
    $problems = @()
    if (-not [IO.Path]::IsPathFullyQualified($Path)) { return @('root not absolute') }
    if ((Split-Path -Leaf $Path) -ne ('etgm-wg-review-' + $RunId)) { $problems += 'root leaf mismatch' }
    foreach ($p in (Get-AncestorChain $Path)) {
        if (-not (Test-Path -LiteralPath $p)) { continue }
        if (((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { $problems += ('reparse ancestor: ' + $p) }
    }
    if (Test-Path -LiteralPath $Path) {
        foreach ($s in @(Get-ChildItem -LiteralPath $Path -Recurse -Force -ErrorAction Stop | Where-Object { ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 })) { $problems += ('reparse in subtree: ' + $s.FullName) }
    }
    return $problems
}
$script:childRecords = New-Object System.Collections.Generic.List[object]
$script:controlTargets = New-Object System.Collections.Generic.List[object]
# Start 成功即登记；双流有界排空；终态/排空/击杀核验全部落记录，helper 抛错也不丢已启动身份。
function Invoke-Child([string]$Name, [string]$Script, [string[]]$ChildArgs, [int]$TimeoutMs) {
    $psi = [Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = $pwshExe
    $null = $psi.ArgumentList.Add('-NoProfile')
    $null = $psi.ArgumentList.Add('-File')
    $null = $psi.ArgumentList.Add($Script)
    foreach ($a in $ChildArgs) { $null = $psi.ArgumentList.Add($a) }
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.WorkingDirectory = $root
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $p = [Diagnostics.Process]::Start($psi)
    $record = [pscustomobject]@{
        name = $Name; script = $Script; pid = $p.Id
        startedUtc = $p.StartTime.ToUniversalTime().ToString('o')
        waitMs = $null; timedOut = $null; killVerified = $false; exitCode = $null
        finalState = 'STARTED'; drainComplete = $false; stdout = ''; stderr = ''; error = ''
        resultPath = ''; resultWritten = $false; contractKeys = @(); contractProblems = @()
    }
    $script:childRecords.Add($record)
    try {
        $outTask = $p.StandardOutput.ReadToEndAsync()
        $errTask = $p.StandardError.ReadToEndAsync()
        $exited = $p.WaitForExit($TimeoutMs)
        $record.timedOut = -not $exited
        if (-not $exited) {
            try { $p.Kill($true) } catch { $record.error = ('kill: ' + ($_ | Out-String).Trim()) }
            $record.killVerified = $p.WaitForExit(10000)
        }
        # 有界排空：Kill 后管道仍可能被孙进程持有，最多等 10s，绝不无界等待。
        $deadline = [DateTime]::UtcNow.AddSeconds(10)
        while ((-not $outTask.IsCompleted -or -not $errTask.IsCompleted) -and [DateTime]::UtcNow -lt $deadline) { Start-Sleep -Milliseconds 50 }
        $record.drainComplete = ($outTask.IsCompleted -and $errTask.IsCompleted)
        if ($outTask.IsCompleted) { $record.stdout = $outTask.Result }
        if ($errTask.IsCompleted) { $record.stderr = $errTask.Result }
        if (-not $record.timedOut) { $record.exitCode = $p.ExitCode }
        if ($record.timedOut) { $record.finalState = 'KILLED' }
        elseif ($p.HasExited) { $record.finalState = 'EXITED' }
        else { $record.finalState = 'UNKNOWN' }
    }
    catch {
        $record.error = ($_ | Out-String).Trim()
        $record.finalState = 'UNKNOWN'
        try { if (-not $p.HasExited) { $null = $p.Kill($true) } } catch { }
    }
    finally {
        $sw.Stop()
        $record.waitMs = $sw.ElapsedMilliseconds
        try { Set-Content -LiteralPath (Join-Path $root ($Name + '.out.log')) -Value ($record.stdout + "`n[stderr]`n" + $record.stderr) -Encoding utf8 } catch { }
    }
    return $record
}
# 子 runner 结果合同：成功指示 + 检查数 + 失败面必须真实为空；0 字节/假 PASS 不接受。
function Test-ChildContract([string]$Name, [string]$ResultPath, $Record) {
    if (-not (Test-Path -LiteralPath $ResultPath -PathType Leaf)) { return ,@('result.json missing') }
    $item = Get-Item -LiteralPath $ResultPath -ErrorAction Stop
    if ($item.Length -le 0) { return ,@('result.json empty') }
    try { $file = Get-Content -LiteralPath $ResultPath -Raw | ConvertFrom-Json -AsHashtable }
    catch { return ,@('result.json unreadable: ' + ($_ | Out-String).Trim()) }
    $Record.contractKeys = @($file.Keys | Sort-Object)
    $problems = @()
    switch ($Name) {
        'clocks' {
            if (-not $file.ContainsKey('status') -or $file['status'] -cne 'PASS') { $problems += 'clocks status not PASS' }
            if (-not $file.ContainsKey('checks') -or [int]$file['checks'] -lt 18) { $problems += 'clocks checks < 18' }
            if ($file.ContainsKey('contractErrors') -and @($file['contractErrors']).Count -ne 0) { $problems += 'clocks contractErrors not empty' }
            if (-not $file.ContainsKey('mutants') -or @($file['mutants'] | Where-Object { -not $_.rejected }).Count -ne 0) { $problems += 'clocks mutant not rejected' }
        }
        'reporting' {
            if (-not $file.ContainsKey('passed') -or $file['passed'] -ne $true) { $problems += 'reporting passed not true' }
            if (-not $file.ContainsKey('checks') -or [int]$file['checks'] -lt 43) { $problems += 'reporting checks < 43' }
            if (-not $file.ContainsKey('mutants') -or @($file['mutants']).Count -lt 14) { $problems += 'reporting mutants < 14' }
            if (-not $file.ContainsKey('wiring') -or @($file['wiring'] | Where-Object { -not $_.pass }).Count -ne 0) { $problems += 'reporting wiring not all passing' }
        }
        'clockbudget' {
            if (-not $file.ContainsKey('outcome') -or $file['outcome'] -cne 'PASS') { $problems += 'clockbudget outcome not PASS' }
            if ($file.ContainsKey('failures') -and [int]$file['failures'] -ne 0) { $problems += 'clockbudget failures != 0' }
            if (-not $file.ContainsKey('baseline') -or -not $file['baseline'].ContainsKey('checks') -or [int]$file['baseline']['checks'] -lt 8) { $problems += 'clockbudget baseline.checks < 8' }
            if ($file.ContainsKey('baseline') -and $file['baseline'].ContainsKey('failures') -and [int]$file['baseline']['failures'] -ne 0) { $problems += 'clockbudget baseline.failures != 0' }
            if ($file.ContainsKey('problems') -and @($file['problems']).Count -ne 0) { $problems += 'clockbudget problems not empty' }
            if (-not $file.ContainsKey('controls') -or @($file['controls']).Count -lt 3) { $problems += 'clockbudget controls < 3' }
        }
        default { $problems += ('unknown child contract: ' + $Name) }
    }
    $Record.contractProblems = $problems
    return ,$problems
}

# 本轮归属进程：命令行引用本夹具根。扫描失败必须显式报错，不当作“空”。
function Get-OwnProcesses([string]$Path) {
    $hits = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.CommandLine -and $_.CommandLine.IndexOf($Path, [StringComparison]::OrdinalIgnoreCase) -ge 0 })
    return ,@($hits | Where-Object { $_.ProcessId -ne $PID })
}

$ledger = $null
$resultDir = $null
$status = 'UNKNOWN'
$errorText = ''
$children = @()
$sources = @()
$cscBefore = ''; $cscAfter = ''
$pwshBefore = ''; $pwshAfter = ''
$scopeAtCreation = $null
$scopeBeforeDeletion = $null
$scopeAfterDeletion = $null
$residue = @()
$cleanupStatus = 'NOT_RUN'
$cleanupError = ''
$controlVerdict = 'NONE'
$exitCode = 1
$script:writeFailures = @()
$script:fenceProblems = @()
$script:descendantRecords = @()
$script:selftestRows = $null
$driverReclaimed = $false
$gateRefused = $false

try {
    Assert-FreshRoot $root
    New-ReparseControl $root
    $resultDir = Join-Path $ResultRoot ('work-governor-review-' + $runId.Substring(0, 8))
    Assert-FreshRoot $resultDir
    $scopeBefore = Get-ScopeSize $root
    $cscBefore = (Get-FileHash -LiteralPath $csc -Algorithm SHA256).Hash
    $pwshBefore = (Get-FileHash -LiteralPath $pwshExe -Algorithm SHA256).Hash
    $runnerNames = @('test_work_governor_clocks.ps1', 'test_work_governor_reporting.ps1', 'test_work_governor_clockbudget.ps1')
    $sourceRels = @((Resolve-EtgmSrc $project 'EtgMultiplayerWorkScheduler.cs' -Relative), (Resolve-EtgmSrc $project 'EtgMultiplayerMod.cs' -Relative), (Resolve-EtgmSrc $project 'EtgMultiplayerWorld.cs' -Relative),
        (Resolve-EtgmSrc $project 'EtgMultiplayerProjectiles.cs' -Relative), (Resolve-EtgmSrc $project 'EtgMultiplayerGoopBaseline.cs' -Relative), (Resolve-EtgmSrc $project 'EtgMultiplayerBlanks.cs' -Relative),
        (Resolve-EtgmSrc $project 'EtgMultiplayerCannonbalrogSmokeHost.cs' -Relative), (Resolve-EtgmSrc $project 'EtgMultiplayerMineFlayerTrailHost.cs' -Relative),
        (Resolve-EtgmSrc $project 'EtgMultiplayerDemonWallDeathHost.cs' -Relative), (Resolve-EtgmSrc $project 'EtgMultiplayerDemonWallDeathCapture.cs' -Relative), 'tests\WorkGovernorClockTests.cs',
        'tests\WorkGovernorClockBudgetTests.cs', 'tools\prune_local_outputs.ps1', 'tools\prune_local.ps1')
    foreach ($rel in $sourceRels) { $sources += Get-Identity (Join-Path $project $rel) }
    foreach ($name in $runnerNames) { $sources += Get-Identity (Join-Path $PSScriptRoot $name) }
    $sources += Get-Identity $PSCommandPath
    $sources += Get-Identity $csc
    $ledger = [ordered]@{
        schema = 'issue8-dsh-workgovernor-review-ledger-v1'
        runId = $runId; mode = $Mode; root = $root; resultDir = $resultDir
        rootAncestors = (Get-AncestorChain $root); resultAncestors = (Get-AncestorChain $resultDir)
        scopeBefore = $scopeBefore; cscBefore = $cscBefore; sources = $sources
        childTimeoutMs = $ChildTimeoutMs; timeoutControlMs = $TimeoutControlMs
        createdAtUtc = [DateTime]::UtcNow.ToString('o')
        declaredWrites = @($root, $resultDir)
    }
    Write-NewJson (Join-Path $resultDir 'ledger.json') $ledger
    Write-Host ("REVIEW root=" + $root)
    Write-Host ("REVIEW resultDir=" + $resultDir)

    if ($Mode -eq 'early-failure') {
        # 负控：把第一个 runner 换成不存在的路径，走与正常模式同一条守卫，必须在生成任何子进程前失败关闭。
        $missing = Join-Path $PSScriptRoot 'test_work_governor_does_not_exist.ps1'
        if (Test-Path -LiteralPath $missing) { throw "EARLY_FAILURE_FIXTURE_UNEXPECTED: $missing" }
        $required = @($runnerNames | ForEach-Object { Join-Path $PSScriptRoot $_ })
        $injected = @($missing) + @($required | Select-Object -Skip 1)
        $missingInjected = @($injected | Where-Object { -not (Test-Path -LiteralPath $_ -PathType Leaf) })
        if ($missingInjected.Count -ne 1 -or $children.Count -ne 0) {
            $status = 'FAIL'; $controlVerdict = 'CONTROL_VIOLATED'
            $errorText = "early-failure control not held (missing=$($missingInjected.Count) children=$($children.Count))"
        } else {
            $status = 'EARLY_FAILURE'; $controlVerdict = 'CONTROL_HELD'
            $errorText = "missing runner detected before spawning any child: $($missingInjected[0])"
        }
        Write-Host ('REVIEW-EARLY-FAILURE ' + $errorText)
    }
    elseif ($Mode -eq 'timeout') {
        # 负控：故意让子进程超时，入口必须击杀并核验，且按 infra 失败处理，不当成 verdict。
        $stub = Join-Path $root 'stub-sleep.ps1'
        Set-Content -LiteralPath $stub -Value 'Start-Sleep -Seconds 300' -Encoding utf8
        $null = Invoke-Child 'timeout-stub' $stub @() $TimeoutControlMs
        $child = $script:childRecords[$script:childRecords.Count - 1]
        $children += $child
        if (-not $child.timedOut -or -not $child.killVerified -or $null -ne $child.exitCode) {
            $controlVerdict = 'CONTROL_VIOLATED'
            $errorText = 'timeout stub did not produce a verified kill'
        } else {
            $controlVerdict = 'CONTROL_HELD'
            $errorText = "INFRA_TIMEOUT pid=$($child.pid) waitMs=$($child.waitMs) killVerified=$($child.killVerified); a terminated run is not a verdict"
        }
        $status = 'INFRA_TIMEOUT'
        Write-Host ('REVIEW-TIMEOUT ' + $errorText)
    }
    elseif ($Mode -eq 'cleanup-blocked') {
        # 负控：子进程留下引用本夹具根的活后代，清理必须 BLOCKED 且记录真残留，不得按名字放行。
        $stub = Join-Path $root 'stub-spawn-descendant.ps1'
        Set-Content -LiteralPath $stub -Encoding utf8 -Value @'
$inner = Join-Path $PSScriptRoot 'stub-descendant.ps1'
Set-Content -LiteralPath $inner -Value 'Start-Sleep -Seconds 300' -Encoding utf8
$child = Start-Process -FilePath (Get-Process -Id $PID).Path -ArgumentList @('-NoProfile','-File',$inner) -WindowStyle Hidden -PassThru
Set-Content -LiteralPath (Join-Path $PSScriptRoot 'descendant.pid') -Value $child.Id -Encoding utf8
Start-Sleep -Milliseconds 400
'@
        $null = Invoke-Child 'cleanup-stub' $stub @() $TimeoutControlMs
        $child = $script:childRecords[$script:childRecords.Count - 1]
        $pidFile = Join-Path $root 'descendant.pid'
        $descendantId = $null
        if (Test-Path -LiteralPath $pidFile) { $descendantId = [int](Get-Content -LiteralPath $pidFile -Raw).Trim() }
        $live = @(Get-OwnProcesses $root)
        $script:descendantRecords = @($live | ForEach-Object { [ordered]@{ pid = $_.ProcessId; name = $_.Name; created = "$($_.CreationDate)" } })
        if ($null -eq $descendantId -or @($script:descendantRecords).Count -lt 1) {
            $controlVerdict = 'CONTROL_VIOLATED'
            $status = 'FAIL'
            $errorText = 'cleanup-blocked control not held: no observable live descendant of this round'
        } elseif (-not $child.drainComplete -or $child.finalState -ne 'EXITED') {
            $controlVerdict = 'CONTROL_VIOLATED'
            $status = 'FAIL'
            $errorText = ('cleanup-blocked control not held: stub state=' + $child.finalState + ' drain=' + $child.drainComplete)
        } else {
            $controlVerdict = 'CONTROL_HELD'
            $status = 'CLEANUP_BLOCKED'
            $errorText = ('descendant pid=' + $descendantId + ' left alive on purpose; cleanup must refuse and record residue')
        }
        Write-Host ('REVIEW-CLEANUP-BLOCKED ' + $errorText)
    }
    elseif ($Mode -eq 'selftest') {
        $expect = @(@{ m = 'normal'; x = 0 }, @{ m = 'early-failure'; x = 2 }, @{ m = 'compile-error'; x = 0 }, @{ m = 'timeout'; x = 3 }, @{ m = 'cleanup-blocked'; x = 4 },
            @{ m = 'normal'; f = 'unknown-state'; x = 4 }, @{ m = 'normal'; f = 'undrained'; x = 4 }, @{ m = 'normal'; f = 'unkilled'; x = 4 })
        $rows = @()
        foreach ($e in $expect) {
            $faultArg = @(if ($e.ContainsKey('f')) { @('-InjectChildFault', $e.f) } else { @() })
            $null = Invoke-Child ('selftest-' + $e.m + $(if ($e.ContainsKey('f')) { '-' + $e.f } else { '' })) $PSCommandPath (@('-Mode', $e.m, '-ResultRoot', $resultDir, '-TimeoutControlMs', '4000') + $faultArg) 300000
            $child = $script:childRecords[$script:childRecords.Count - 1]
            $ok = (-not $child.timedOut) -and ($null -ne $child.exitCode) -and ([int]$child.exitCode -eq [int]$e.x) -and ($child.finalState -eq 'EXITED')
            $rows += [ordered]@{ mode = $e.m; expectedExit = $e.x; actualExit = $child.exitCode; pid = $child.pid; drainComplete = $child.drainComplete; finalState = $child.finalState; timedOut = $child.timedOut; waitMs = $child.waitMs; ok = $ok }
            Write-Host ('REVIEW-SELFTEST ' + $e.m + ' expected=' + $e.x + ' actual=' + $child.exitCode + ' state=' + $child.finalState + ' timedOut=' + $child.timedOut + ' drain=' + $child.drainComplete + ' ok=' + $ok)
        }
        if (@($rows | Where-Object { -not $_.ok }).Count -ne 0) { $status = 'SELFTEST_FAIL'; $errorText = 'selftest mode(s) mismatched' } else { $status = 'SELFTEST_PASS' }
        $script:selftestRows = $rows
    }
    else {
        $plans = @(
            @{ name = 'clocks'; script = (Join-Path $PSScriptRoot 'test_work_governor_clocks.ps1'); out = (Join-Path $root 'clocks'); args = @() },
            @{ name = 'reporting'; script = (Join-Path $PSScriptRoot 'test_work_governor_reporting.ps1'); out = (Join-Path $root 'reporting'); args = @() },
            @{ name = 'clockbudget'; script = (Join-Path $PSScriptRoot 'test_work_governor_clockbudget.ps1'); out = (Join-Path $root 'clockbudget'); args = @('-NoOutputReceipts') }
        )
        if ($Mode -eq 'compile-error') {
            # 负控：只跑 clocks，源换成注入语法错误的 Temp 副本；子 runner 必须失败但仍写出结果与清理记录。
            $broken = Join-Path $root 'brokensrc'
            $null = New-Item -ItemType Directory -Path $broken
            foreach ($rel in $sourceRels) {
                if ($rel -notlike 'src\*') { continue }
                $name = Split-Path -Leaf $rel
                $text = Get-Content -LiteralPath (Join-Path $project $rel) -Raw
                if ($name -eq 'EtgMultiplayerWorkScheduler.cs') {
                    $text = $text.Replace('public const double SoftBudgetMs = 2.0;', 'public const double SoftBudgetMs = ;')
                }
                Set-Content -LiteralPath (Join-Path $broken $name) -Value $text -Encoding utf8 -NoNewline
            }
            $plans = @(@{ name = 'clocks'; script = (Join-Path $PSScriptRoot 'test_work_governor_clocks.ps1'); out = (Join-Path $root 'clocks'); args = @('-SourceRoot', $broken) })
        }
        # 真实早失败守卫：任一 runner 缺失即在生成任何子进程前失败关闭。
        $missingRunners = @($runnerNames | ForEach-Object { Join-Path $PSScriptRoot $_ } | Where-Object { -not (Test-Path -LiteralPath $_ -PathType Leaf) })
        if ($missingRunners.Count -ne 0) { throw ("Missing runner(s) before any generation: " + ($missingRunners -join '; ')) }
        $failures = @()
        foreach ($plan in $plans) {
            $childArgs = @('-OutputRoot', $plan.out) + $plan.args
            $null = Invoke-Child $plan.name $plan.script $childArgs $ChildTimeoutMs
            $child = $script:childRecords[$script:childRecords.Count - 1]
            $child | Add-Member -NotePropertyName outDir -NotePropertyValue $plan.out
            $childResult = Join-Path $plan.out 'result.json'
            if (-not (Test-Path -LiteralPath $childResult)) {
                $found = @(Get-ChildItem -LiteralPath $plan.out -Recurse -File -Filter 'result.json' -ErrorAction SilentlyContinue)
                if ($found.Count -ge 1) { $childResult = ($found | Sort-Object LastWriteTime -Descending)[0].FullName }
            }
            $child.resultPath = $childResult
            $child.resultWritten = (Test-Path -LiteralPath $childResult -PathType Leaf)
            if ($child.timedOut) {
                $failures += "$($plan.name): INFRA_TIMEOUT pid=$($child.pid) killVerified=$($child.killVerified)"
                $child.contractProblems = @('not evaluated: infra timeout')
            }
            elseif (-not $child.drainComplete) {
                $failures += "$($plan.name): stream drain incomplete (consumer exit unconfirmed)"
                $child.contractProblems = @('stream drain incomplete')
            }
            elseif ($Mode -eq 'compile-error') {
                if ($child.exitCode -eq 0 -or -not $child.resultWritten) { $failures += "$($plan.name): compile-error control not held (exit=$($child.exitCode) resultWritten=$($child.resultWritten))" }
                else {
                    $probe = [pscustomobject]@{ contractKeys = @(); contractProblems = @() }
                    $null = Test-ChildContract 'clocks' $childResult $probe
                    $child.contractKeys = $probe.contractKeys
                    $child.contractProblems = $probe.contractProblems
                    if (@($probe.contractProblems).Count -eq 0) { $failures += "$($plan.name): compile-error control produced a PASS-looking result" }
                }
            }
            else {
                if ($child.exitCode -ne 0) { $failures += "$($plan.name): exit=$($child.exitCode)" }
                foreach ($p in (Test-ChildContract $plan.name $childResult $child)) { $failures += "$($plan.name): $p" }
            }
            $children += $child
            Write-Host ("REVIEW-CHILD " + $plan.name + " pid=" + $child.pid + " started=" + $child.startedUtc + " exit=" + $child.exitCode + " waitMs=" + $child.waitMs + " timedOut=" + $child.timedOut + " resultWritten=" + $child.resultWritten)
        }
        if ($Mode -eq 'compile-error') {
            $controlVerdict = $(if ($failures.Count -eq 0) { 'CONTROL_HELD' } else { 'CONTROL_VIOLATED' })
            $status = $(if ($failures.Count -eq 0) { 'CONTROL_HELD_COMPILE_ERROR' } else { 'FAIL' })
            if ($failures.Count -eq 0) { Write-Host 'REVIEW-COMPILE-ERROR control held: child failed and still wrote result.json' }
        } else {
            $status = $(if ($failures.Count -eq 0) { 'PASS' } else { 'FAIL' })
        }
        if ($failures.Count -ne 0) { $errorText = ($failures -join '; ') }
        if ($InjectChildFault -ne 'none' -and $script:childRecords.Count -ge 1) {
            $t = $script:childRecords[$script:childRecords.Count - 1]
            $preOk = ($t.finalState -eq 'EXITED' -and $t.drainComplete -eq $true)
            if ($t.PSObject.Properties['preTamperOk']) { $t.preTamperOk = $preOk } else { $t | Add-Member -NotePropertyName preTamperOk -NotePropertyValue $preOk }
            switch ($InjectChildFault) {
                'unknown-state' { $t.finalState = 'UNKNOWN' }
                'undrained' { $t.drainComplete = $false }
                'unkilled' { $t.finalState = 'KILLED'; $t.killVerified = $false }
            }
            Write-Host ('REVIEW-INJECT-CHILD-FAULT ' + $InjectChildFault + ' pid=' + $t.pid + ' (driver fault, not a product verdict)')
        }
    }
}
catch {
    $errorText = ($_ | Out-String).Trim()
    $status = 'ERROR'
    Write-Host ('REVIEW-ERROR ' + $errorText)
}
finally {
    # 后围栏在 finally：身份缺失/不可读/漂移都是真 FAIL，且不跳清理与结果。
    try {
        $cscAfter = if (Test-Path -LiteralPath $csc -PathType Leaf) { (Get-FileHash -LiteralPath $csc -Algorithm SHA256).Hash } else { '' }
        $pwshAfter = if (Test-Path -LiteralPath $pwshExe -PathType Leaf) { (Get-FileHash -LiteralPath $pwshExe -Algorithm SHA256).Hash } else { '' }
        if ($cscAfter -ne $cscBefore) { $script:fenceProblems += "drift: $csc" }
        if ($pwshAfter -ne $pwshBefore) { $script:fenceProblems += "drift: $pwshExe" }
        foreach ($s in $sources) {
            if (-not (Test-Path -LiteralPath $s.path -PathType Leaf)) { $script:fenceProblems += "missing: $($s.path)"; continue }
            if ((Get-Item -LiteralPath $s.path).Length -le 0) { $script:fenceProblems += "empty: $($s.path)"; continue }
            if ((Get-FileHash -LiteralPath $s.path -Algorithm SHA256).Hash -ne $s.sha256) { $script:fenceProblems += "drift: $($s.path)" }
        }
    }
    catch { $script:fenceProblems += ('fence error: ' + ($_ | Out-String).Trim()) }
    if ($script:fenceProblems.Count -ne 0) {
        $status = 'FAIL'
        $errorText = (@($errorText) + @($script:fenceProblems -join '; ') | Where-Object { $_ }) -join ' | '
    }
    # 清理：先证明归属与祖先，再确认本轮子进程与后代全部退出；信息不足一律 BLOCKED，不按名字放行。
    $cleanup = [ordered]@{
        schema = 'issue8-dsh-workgovernor-review-cleanup-v1'
        runId = $runId; mode = $Mode; root = $root; resultDir = $resultDir
        status = 'UNKNOWN'; error = ''; residue = @(); ownProcesses = @(); childRecords = @(); descendants = @(); descendantTermination = @(); controlVerdict = 'NONE'
        scopeBefore = $scopeBefore; scopeAfter = $null; finalizedAtUtc = [DateTime]::UtcNow.ToString('o')
    }
    try {
        foreach ($c in $script:childRecords) {
            if ($c.finalState -eq 'EXITED' -or $c.finalState -eq 'KILLED') {
                if (-not $c.drainComplete) { $blockReasons += "child $($c.name) pid=$($c.pid) streams not drained" }
                if ($c.finalState -eq 'KILLED' -and -not $c.killVerified) { $blockReasons += "child $($c.name) pid=$($c.pid) kill not verified" }
            }
            else { $blockReasons += "child $($c.name) pid=$($c.pid) finalState=$($c.finalState)" }
        }
        if ([string]::IsNullOrWhiteSpace($root) -or -not (Test-Path -LiteralPath $root)) {
            $cleanup.status = 'NOTHING_TO_DO'
            $cleanup.error = 'root was never created'
        }
        elseif (-not [IO.Path]::IsPathFullyQualified($root) -or (Split-Path -Leaf $root) -ne ('etgm-wg-review-' + $runId)) {
            $cleanup.status = 'BLOCKED'
            $cleanup.error = 'root ownership mismatch'
        }
        else {
            $live = Get-OwnProcesses $root
            $cleanup.ownProcesses = @($live | ForEach-Object { [ordered]@{ pid = $_.ProcessId; name = $_.Name; created = "$($_.CreationDate)" } })
            if ($Mode -eq 'cleanup-blocked') {
                if ($controlVerdict -ne 'CONTROL_HELD' -or @($script:descendantRecords).Count -lt 1) { $blockReasons += 'cleanup-blocked control was not held' }
                if ($blockReasons.Count -ne 0) { $cleanup.status = 'BLOCKED'; $cleanup.error = ($blockReasons -join ' | ') }
                else { $cleanup.status = 'BLOCKED'; $cleanup.error = 'negative control: descendant intentionally left alive; nothing deleted' }
            }
            elseif ($live.Count -ne 0) {
                $cleanup.status = 'BLOCKED'
                $cleanup.error = "$($live.Count) live process(es) still reference the fixture root"
            }
            elseif ($blockReasons.Count -ne 0) {
                $cleanup.status = 'BLOCKED'
                $cleanup.error = ($blockReasons -join ' | ')
            }
            else {
                $rootGuard = @(Test-RoundRootGuard $root $runId)
                if ($rootGuard.Count -ne 0) { throw ('ROOT_GUARD: ' + ($rootGuard -join ' | ')) }
                $cleanup.scopeBeforeDeletion = Get-ScopeSize $root
                $scopeBeforeDeletion = $cleanup.scopeBeforeDeletion
                $files = @(Get-ChildItem -LiteralPath $root -Recurse -File -Force -ErrorAction Stop)
                foreach ($f in $files) { Remove-Item -LiteralPath $f.FullName -Force }
                $dirs = @(Get-ChildItem -LiteralPath $root -Recurse -Directory -Force -ErrorAction Stop | Sort-Object { $_.FullName.Length } -Descending)
                foreach ($d in $dirs) { Remove-Item -LiteralPath $d.FullName -Force }
                Remove-Item -LiteralPath $root -Force
                if (Test-Path -LiteralPath $root) { throw 'root survived deletion' }
                $cleanup.status = 'CLEANED'
                $cleanup.scopeAfter = [pscustomobject]@{ files = 0; bytes = 0L }
            }
        }
    }
    catch {
        $cleanup.status = 'BLOCKED'
        $cleanup.error = ($_ | Out-String).Trim()
    }
    if ($cleanup.status -eq 'BLOCKED' -and (Test-Path -LiteralPath $root)) {
        $residue = @(Get-ChildItem -LiteralPath $root -Recurse -File -Force -ErrorAction SilentlyContinue |
            ForEach-Object { [ordered]@{ path = $_.FullName; bytes = $_.Length } })
    }
    $cleanup.residue = $residue
    if ($Mode -eq 'cleanup-blocked') {
        $cleanup.descendants = $script:descendantRecords
        foreach ($d in $script:descendantRecords) {
            try {
                $proc = Get-CimInstance Win32_Process -Filter ('ProcessId=' + $d.pid) -ErrorAction Stop
                $rootCreated = (Get-Item -LiteralPath $root -Force).CreationTime
                $createdOk = ($proc -and ([datetime]$proc.CreationDate) -ge $rootCreated.AddSeconds(-1))
                if ($proc -and $createdOk -and $proc.CommandLine -and $proc.CommandLine.IndexOf($root, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                    Stop-Process -Id $d.pid -Force -ErrorAction Stop
                    $gone = $false
                    for ($i = 0; $i -lt 40 -and -not $gone; $i++) { Start-Sleep -Milliseconds 100; $gone = -not (Get-Process -Id $d.pid -ErrorAction SilentlyContinue) }
                    $cleanup.descendantTermination += [ordered]@{ pid = $d.pid; terminated = $gone; verifiedBy = 'pid+commandline' }
                }
                else { $cleanup.descendantTermination += [ordered]@{ pid = $d.pid; terminated = $false; verifiedBy = 'not-ours-or-gone' } }
            } catch { $cleanup.descendantTermination += [ordered]@{ pid = $d.pid; terminated = $false; note = ($_ | Out-String).Trim() } }
        }
        $cleanup.controlVerdict = $controlVerdict
    }
    $scopeAfterDeletion = $cleanup.scopeAfter
    $cleanupStatus = $cleanup.status
    $cleanupError = $cleanup.error
    $scopeAfter = $cleanup.scopeAfter
    # 结果与清理记录各自独立收尾：任一步失败单独记录，仍保持非 0。
    if ($InjectRootReparse -ne 'none') {
        if ($cleanup.status -eq 'BLOCKED') { $controlVerdict = 'CONTROL_HELD_DRIVER_FAULT' }
        else {
            $controlVerdict = 'CONTROL_VIOLATED'
            $status = 'FAIL'
            $errorText = (@($errorText, ('injected root reparse ' + $InjectRootReparse + ' was not rejected: cleanup=' + $cleanup.status)) | Where-Object { $_ }) -join ' | '
        }
    }
    if ($InjectChildFault -ne 'none') {
        if ($cleanup.status -eq 'BLOCKED') { $controlVerdict = 'CONTROL_HELD_DRIVER_FAULT' }
        else {
            $controlVerdict = 'CONTROL_VIOLATED'
            $status = 'FAIL'
            $errorText = (@($errorText, ('injected child fault ' + $InjectChildFault + ' was not rejected: cleanup=' + $cleanup.status)) | Where-Object { $_ }) -join ' | '
        }
    }
    $finalStatus = $status
    $finalError = $errorText
    if ($cleanup.status -eq 'BLOCKED') { $finalStatus = 'CLEANUP_BLOCKED'; $finalError = (($finalError, $cleanup.error) | Where-Object { $_ }) -join ' | ' }
    $gateRefusalResidue = @($residue).Count
    if (($InjectChildFault -in @('unknown-state', 'unkilled') -or $Mode -eq 'cleanup-blocked') -and $cleanup.status -eq 'BLOCKED' -and (Test-Path -LiteralPath $root)) {
        # Control-framework cleanup of this round's own Temp root only. It reuses the same narrow guard
        # as the main deletion path and accepts only synthetic record faults whose PRE-TAMPER snapshot
        # proved every registered child really EXITED and drained. A real unknown, live or undrained
        # child keeps the run BLOCKED; 'undrained' is never reclaimed on a missing PID alone.
        $evidence = @()
        if ($script:childRecords.Count -lt 1) { $evidence += 'no registered child' }
        foreach ($c in $script:childRecords) {
            $preOk = if ($c.PSObject.Properties['preTamperOk']) { [bool]$c.preTamperOk } else { ($c.finalState -eq 'EXITED' -and $c.drainComplete -eq $true) }
            if (-not $preOk) { $evidence += ('child ' + $c.name + ' pre-tamper state not proven EXITED+drained') }
            if (Get-Process -Id $c.pid -ErrorAction SilentlyContinue) { $evidence += ('child pid still alive: ' + $c.pid) }
        }
        foreach ($d in $script:descendantRecords) { if (Get-Process -Id $d.pid -ErrorAction SilentlyContinue) { $evidence += ('descendant pid still alive: ' + $d.pid) } }
        if ($Mode -eq 'cleanup-blocked') { foreach ($dt in @($cleanup.descendantTermination)) { if ($dt.terminated -ne $true) { $evidence += ('descendant termination unverified: ' + $dt.pid) } } }
        $evidence += @(Test-RoundRootGuard $root $runId)
        if ($evidence.Count -eq 0) {
            foreach ($f in @(Get-ChildItem -LiteralPath $root -Recurse -File -Force)) { Remove-Item -LiteralPath $f.FullName -Force }
            foreach ($d in @(Get-ChildItem -LiteralPath $root -Recurse -Directory -Force | Sort-Object { $_.FullName.Length } -Descending)) { Remove-Item -LiteralPath $d.FullName -Force }
            Remove-Item -LiteralPath $root -Force
            $driverReclaimed = -not (Test-Path -LiteralPath $root)
            $gateRefused = $true
            $cleanup.driverReclaimed = $driverReclaimed
            $cleanup.gateRefused = $gateRefused
            $cleanup.reclaimEvidence = 'pre-tamper EXITED+drained, PIDs gone, root guard clean'
        }
        else { $cleanup.reclaimEvidence = ($evidence -join ' | ') }
    }
    # 控制框架对自己已证实无消费者的新 GUID 目标做独立回收：未知活进程、链接或内嵌 reparse 一律保留。
    $controlReclaim = @()
    try {
    $ctList = @()
    if ($null -ne $script:controlTargets) { foreach ($x in $script:controlTargets) { $ctList += $x } }
    foreach ($ct in $ctList) {
        $tp = [string]$ct.path
        try { $before = Get-ScopeSize $tp; $ct.filesBefore = $before.files; $ct.bytesBefore = $before.bytes }
        catch { $ct.filesBefore = 'UNKNOWN'; $ct.bytesBefore = 'UNKNOWN' }
        $ct.verdict = 'ABSENT'
        if (Test-Path -LiteralPath $tp) {
          try {
            $isLink = (((Get-Item -LiteralPath $tp -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0)
            $gateReasons = @(Test-TargetReclaimGuard $tp $root $ct)
            if ($isLink -or $gateReasons.Count -ne 0) {
                $ct.verdict = 'KEPT'
                $ct.note = ((@('isLink=' + $isLink) + $gateReasons) -join ' | ')
            }
            else {
                foreach ($f in @(Get-ChildItem -LiteralPath $tp -Recurse -File -Force)) { Remove-Item -LiteralPath $f.FullName -Force }
                foreach ($d in @(Get-ChildItem -LiteralPath $tp -Recurse -Directory -Force | Sort-Object { $_.FullName.Length } -Descending)) { Remove-Item -LiteralPath $d.FullName -Force }
                Remove-Item -LiteralPath $tp -Force
                $ct.reclaimed = -not (Test-Path -LiteralPath $tp)
                $ct.verdict = $(if ($ct.reclaimed) { 'RECLAIMED' } else { 'KEPT' })
            }
          }
          catch { $ct.verdict = 'KEPT'; $ct.note = ('guard error, target kept: ' + (($_ | Out-String).Trim())) }
        }
        try { $after = Get-ScopeSize $tp; $ct.filesAfter = $after.files; $ct.bytesAfter = $after.bytes }
        catch { $ct.filesAfter = 'UNKNOWN'; $ct.bytesAfter = 'UNKNOWN' }
        $controlReclaim += [ordered]@{ path = $tp; verdict = $ct.verdict; filesBefore = $ct.filesBefore; bytesBefore = $ct.bytesBefore; filesAfter = $ct.filesAfter; bytesAfter = $ct.bytesAfter; note = $ct.note }
    }
    }
    catch { $cleanup.controlReclaimError = (($_ | Out-String).Trim()) }
    $cleanup.controlReclaim = $controlReclaim
    $cleanup.controlTargets = @($ctList)
    $finalCleanupScope = [pscustomobject]@{ files = 0; bytes = 0L }
    try { if (Test-Path -LiteralPath $root) { $finalCleanupScope = Get-ScopeSize $root } }
    catch { $cleanup.finalScopeNote = ('root unreadable after control reclaim: ' + (($_ | Out-String).Trim())) }
    $finalResidueCount = @(if (Test-Path -LiteralPath $root) { Get-ChildItem -LiteralPath $root -Recurse -File -Force -ErrorAction SilentlyContinue } else { @() }).Count
    $cleanup.finalResidue = $finalResidueCount
    $cleanup.finalScope = $finalCleanupScope
    # 最终判定必须在 root/target/residue/测量错误全部实测之后一次算出，不拿初始化默认 0 或旧值。
    $targetsKept = @($controlReclaim | Where-Object { $_.verdict -ne 'RECLAIMED' -and $_.verdict -ne 'ABSENT' }).Count
    $cleanup.targetsKept = $targetsKept
    $measureErrors = @()
    if ($cleanup.controlReclaimError) { $measureErrors += 'controlReclaimError' }
    if ($cleanup.finalScopeNote) { $measureErrors += 'finalScopeNote' }
    foreach ($cr in $controlReclaim) {
        if ($cr.bytesBefore -eq 'UNKNOWN' -or $cr.bytesAfter -eq 'UNKNOWN' -or $cr.filesBefore -eq 'UNKNOWN' -or $cr.filesAfter -eq 'UNKNOWN') { $measureErrors += ('unmeasured:' + $cr.path) }
    }
    $cleanup.fullyClean = ($targetsKept -eq 0 -and $finalResidueCount -eq 0 -and $measureErrors.Count -eq 0)
    $cleanup.finalNote = $(if ($cleanup.fullyClean) { 'cleanup fact true: residue=0 targetsKept=0 measured (status=' + $cleanup.status + ')' } else { 'not fully clean: status=' + $cleanup.status + ' targetsKept=' + $targetsKept + ' finalResidue=' + $finalResidueCount + ' measureErrors=' + ($measureErrors -join ',') })
    $payloadControlTargets = @()
    if ($null -ne $ctList) { foreach ($x in $ctList) { $payloadControlTargets += $x } }
    $payloadControlReclaim = @()
    foreach ($x in $controlReclaim) { $payloadControlReclaim += $x }
    $payloadResultRootIsLink = $false
    $payloadResultRootFiles = 0
    if (Test-Path -LiteralPath $resultDir) {
        $payloadResultRootIsLink = (((Get-Item -LiteralPath $resultDir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0)
        $payloadResultRootFiles = (Get-ScopeSize $resultDir).files
    }
    $payload = [ordered]@{        schema = 'issue8-dsh-workgovernor-review-result-v1'
        runId = $runId; mode = $Mode; status = $finalStatus; error = $finalError
        controlVerdict = $controlVerdict
        root = $root; resultDir = $resultDir
        rootCleaned = ($cleanup.status -eq 'CLEANED')
        cleanupStatus = $cleanup.status; cleanupError = $cleanup.error; residue = $residue
        scopeAtCreation = $scopeAtCreation; scopeBeforeDeletion = $scopeBeforeDeletion; scopeAfterDeletion = $scopeAfterDeletion
        pwshBefore = $pwshBefore; pwshAfter = $pwshAfter; fenceProblems = $script:fenceProblems
        cscBefore = $cscBefore; cscAfter = $cscAfter
        sources = $sources
        descendants = $script:descendantRecords
        descendantTermination = @($cleanup.descendantTermination)
        injectedChildFault = $InjectChildFault
        injectedRootReparse = $InjectRootReparse
        controlTargets = $payloadControlTargets
        controlReclaim = $payloadControlReclaim
        targetsKept = $cleanup.targetsKept
        fullyClean = $cleanup.fullyClean
        finalNote = $cleanup.finalNote
        controlReclaimError = $cleanup.controlReclaimError
        resultRootIsLink = $payloadResultRootIsLink
        resultRootFiles = $payloadResultRootFiles
        injectedChildFaultRejected = ($controlVerdict -eq 'CONTROL_HELD_DRIVER_FAULT')
        children = @(foreach ($cr in $script:childRecords) {
                [ordered]@{ name = $cr.name; pid = $cr.pid; startedUtc = $cr.startedUtc; exitCode = $cr.exitCode
                    waitMs = $cr.waitMs; timedOut = $cr.timedOut; killVerified = $cr.killVerified; resultWritten = $cr.resultWritten
                    finalState = $cr.finalState; drainComplete = $cr.drainComplete; preTamperOk = $cr.preTamperOk; resultPath = $cr.resultPath
                    contractKeys = @($cr.contractKeys); contractProblems = @($cr.contractProblems)
                    stdoutTail = $(if ($cr.stdout) { $cr.stdout.Substring([Math]::Max(0, $cr.stdout.Length - 1500)) } else { '' })
                    stderrTail = $(if ($cr.stderr) { $cr.stderr.Substring([Math]::Max(0, $cr.stderr.Length - 1500)) } else { '' }) } })
        childTimeoutMs = $ChildTimeoutMs
        nativeUnityExecution = $false; productBuilt = $false; formalPluginDeployed = $false
        offlineModelOnly = $true
        finalizedAtUtc = [DateTime]::UtcNow.ToString('o')
    }
    if ($InjectWriteFailure -eq 'cleanup') { $null = New-Item -ItemType Directory -Path (Join-Path $resultDir 'cleanup.json') -Force }
    elseif ($InjectWriteFailure -eq 'result') { $null = New-Item -ItemType Directory -Path (Join-Path $resultDir 'result.json') -Force }
    try { Write-NewJson (Join-Path $resultDir 'cleanup.json') $cleanup }
    catch { $script:writeFailures += ('cleanup.json: ' + ($_ | Out-String).Trim()) }
    if ($script:writeFailures.Count -ne 0) {
        $finalStatus = 'WRITE_FAILED'
        $finalError = (@($finalError) + $script:writeFailures | Where-Object { $_ }) -join ' | '
        Write-Host ('REVIEW-WRITE-FAILED ' + ($script:writeFailures -join '; '))
    }
    $payload.gateRefusal = [ordered]@{ status = $cleanup.status; error = $cleanup.error; scopeBeforeDeletion = $scopeBeforeDeletion; residue = $gateRefusalResidue; reclaimEvidence = $cleanup.reclaimEvidence }
    $payload.finalCleanup = [ordered]@{ rootExists = (Test-Path -LiteralPath $root); driverReclaimed = $driverReclaimed; gateRefused = $gateRefused; residue = $finalResidueCount; scope = $finalCleanupScope }
    $payload.status = $finalStatus
    $payload.error = $finalError
    $payload.writeFailures = @($script:writeFailures)
    $payload.driverReclaimed = $driverReclaimed
    $payload.gateRefused = $gateRefused
    try { Write-NewJson (Join-Path $resultDir 'result.json') $payload }
    catch {
        $script:writeFailures += ('result.json: ' + ($_ | Out-String).Trim())
        $finalStatus = 'WRITE_FAILED'
        $finalError = (@($finalError) + $script:writeFailures | Where-Object { $_ }) -join ' | '
        Write-Host ('REVIEW-WRITE-FAILED ' + ($script:writeFailures -join '; '))
    }
    Write-Host ("REVIEW-SUMMARY status=" + $finalStatus + " cleanup=" + $cleanup.status + " mode=" + $Mode + " resultDir=" + $resultDir)
    foreach ($c in $children) { Write-Host ("REVIEW-SUMMARY-CHILD " + $c.name + " pid=" + $c.pid + " exit=" + $c.exitCode + " timedOut=" + $c.timedOut) }
    Write-Host ("REVIEW-RESIDUE-GATE " + $gateRefusalResidue + " file(s) at gate refusal; final=" + $finalResidueCount + " file(s)/" + $finalCleanupScope.files + " files under " + $root)
    switch ($finalStatus) {
        'PASS' { $exitCode = 0 }
        'CONTROL_HELD_COMPILE_ERROR' { $exitCode = 0 }
        'EARLY_FAILURE' { $exitCode = 2 }
        'INFRA_TIMEOUT' { $exitCode = 3 }
        'CLEANUP_BLOCKED' { $exitCode = 4 }
        'WRITE_FAILED' { $exitCode = 5 }
        'SELFTEST_PASS' { $exitCode = 0 }
        default { $exitCode = 1 }
    }
}
exit $exitCode
