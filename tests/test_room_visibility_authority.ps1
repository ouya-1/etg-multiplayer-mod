param(
    [string]$OutputRoot,
    [switch]$KeepOutput,
    # 跨声明类负控默认关；显式打开只用于在需要时复核夹具注入合同的边界。
    [switch]$CrossDeclaringTypeControl
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }

# Offline, source-bound counterexample for Issue #21.
#
# It never runs Unity, never runs a native body, never deploys, and never runs
# the shared BuildOnly.  It compiles the owned product sources plus this round's
# test into a throwaway fixture assembly, then reads the REAL native
# Assembly-CSharp.dll IL to prove where room visibility is actually written.
#
# Output discipline (Issue #20 schema), stated as it really is:
#   * Start-PruneOutputRun runs BEFORE anything is generated.  It declares the
#     **reviewable generated artifacts of this round** — the compile/run text
#     logs — not "everything that will appear in the directory".
#   * Files that must be KEPT are never declared and never marked currentUse
#     NONE: run-start.json / run-completed.json (the provenance receipts),
#     source-manifest.json (input identity) and summary.json (the result).
#     inputs/ holds necessary source snapshots.  None of these are deletion
#     candidates, at any point, by any plan.
#   * Compiled binaries live in an exclusive per-round Temp directory and are
#     deleted by this script when the round closes.  Identity of every binary is
#     recorded (path + bytes + SHA256) inside source-manifest.json before it is
#     removed, so nothing about them is "kept alive by renaming".
#   * Artifact names reflect what the artifact really is: the fixture is a
#     library, so it is a .dll; JSON evidence stays .json; only real text logs
#     are .log.  The prune extension whitelist is never used to justify a name.
#   * tools/prune_local.ps1 (schema 3) deletes individual reviewed files and
#     NEVER deletes directories.  Nothing here relies on it removing the round
#     directory.

$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
$now = Get-Date

# --- declared, bounded, dated output scope -------------------------------
if (-not $OutputRoot) {
    $OutputRoot = Join-Path $project ('local\dsh-roomvis-' + $now.ToString('yyyyMMdd') + '-' + $now.ToString('HHmmss'))
}
$generated = @()

# 早失败也要能收尾：这些变量在任何可能抛出的步骤之前就定型，
# 否则 finally 里读不到它们，连"这一轮到底删没删干净"都记不下来。
$tempRoot = $null
$fixture = $null
$exe = $null
$diagExe = $null
$tempRemoved = $null
$tempBinaries = @()
$tempChildren = @()
# PID 与终态登记表由 Invoke-RecordedProcess 在**进程一启动**就写入（$script: 作用域），
# 所以即使后面读流/等待抛异常，cleanup 门禁依然看得到这个进程。
$childProcessIds = [System.Collections.Generic.List[int]]::new()
$childProcessRecords = [System.Collections.Generic.List[object]]::new()
$liveAfter = @()
$identityAfter = @()
$identityIntact = $false
$cleanupBlocked = ''
# 收集型错误：finally 里**绝不**用 Write-Error（ErrorActionPreference=Stop 下会立刻抛，
# 把 summary 与 Complete 回执整段跳过）。所有问题进这张表，最后统一结算。
$problems = [System.Collections.Generic.List[string]]::new()

if (-not (Test-Path -LiteralPath (Join-Path $PSScriptRoot '..\tools\prune_local_outputs.ps1'))) {
    throw 'Prune output receipt helper missing'
}
. (Join-Path $PSScriptRoot '..\tools\prune_local_outputs.ps1')

# 绝对路径链核验：从目标一路查到所在盘的根，逐层拒绝重解析点。
# 只在"根 + 上游"全干净时才算干净——临时目录本身也可能是链接出来的。
function Get-ReparseAncestor {
    param([string]$Path)
    if ([string]::IsNullOrWhiteSpace($Path)) { return 'path is empty' }
    $cursor = [IO.Path]::GetFullPath($Path).TrimEnd('\')
    while ($cursor) {
        $item = $null
        try { $item = Get-Item -LiteralPath $cursor -Force -ErrorAction Stop }
        catch {
            # 读不出来就是**未知**，绝不能当成"干净"放行。
            return ('cannot read path component (unknown, treated unsafe): ' + $cursor + ' :: ' + $_)
        }
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            return $cursor
        }
        $parent = Split-Path -Parent $cursor
        if (-not $parent -or $parent -eq $cursor) { break }
        $cursor = $parent
    }
    return ''
}

# 进程存活判定：只把"确实查无此进程"当成已退出；其它读取失败一律抛出，
# 由调用方按 BLOCKED 处理——不能静默当成安全。
function Test-ProcessAlive {
    param([int]$ProcessId)
    try {
        $null = Get-Process -Id $ProcessId -ErrorAction Stop
        return $true
    } catch {
        if ($_.FullyQualifiedErrorId -like '*NoProcessFound*' -or $_.FullyQualifiedErrorId -like '*CannotFindProcess*') {
            return $false
        }
        throw ('process liveness could not be determined for pid=' + $ProcessId + ': ' + $_)
    }
}

# 生成前建目录：祖先链必须先干净，且**新根一律拒绝已存在**（不用 -Force 盖过去）。
function New-OwnedDirectory {
    param([string]$Path, [string]$What)
    $reparse = Get-ReparseAncestor -Path (Split-Path -Parent $Path)
    if ($reparse) { throw ("$What refused: reparse point in the absolute path chain: " + $reparse) }
    if (Test-Path -LiteralPath $Path) { throw ("$What refused: target already exists: " + $Path) }
    $null = New-Item -ItemType Directory -Path $Path
    return $Path
}

# 本轮的实际子进程助手：同步跑、限时、记录 PID / 起始 / 终态 / 退出码 / 是否超时，
# 并把 stdout+stderr 交给调用方落盘。不是通用框架，只服务本轮那五个进程。
function Invoke-RecordedProcess {
    param([string]$FilePath, [string[]]$Arguments, [int]$TimeoutMs = 600000)
    $psi = [Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = $FilePath
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    # 显式 UTF8：两个宿主已把 Console.OutputEncoding 设为 UTF8，读码必须对上，
    # 否则中文异常在日志里还是乱码。
    $utf8 = [Text.UTF8Encoding]::new($false)
    $psi.StandardOutputEncoding = $utf8
    $psi.StandardErrorEncoding = $utf8
    foreach ($argument in $Arguments) { $psi.ArgumentList.Add($argument) }
    $proc = [Diagnostics.Process]::new()
    $proc.StartInfo = $psi
    $record = [pscustomobject]@{
        file            = $FilePath
        pid             = $null
        startedUtc      = (Get-Date).ToUniversalTime().ToString('o')
        endedUtc        = $null
        exitCode        = $null
        timedOut        = $false
        exited          = $false
        stateKnown      = $false
        streamsComplete = $false
        # 有界性证据：三个耗时字段必须**预先声明**，否则脚本级
        # ErrorActionPreference=Stop 会让 "在此对象上找不到属性" 直接中断函数，
        # 把 exited/stateKnown 留在未赋值状态。
        waitMs          = -1
        streamWaitMs    = -1
        streamBudgetMs  = -1
        note            = ''
    }
    # 记录**先**进登记表：哪怕 Start 抛异常、PID 未知，cleanup 门禁也看得见这个未知终态。
    $script:childProcessRecords.Add($record)
    try {
        if (-not $proc.Start()) {
            $record.note = 'Process.Start() returned false'
            $record.endedUtc = (Get-Date).ToUniversalTime().ToString('o')
            $proc.Dispose()
            return [pscustomobject]@{ record = $record; text = '' }
        }
    } catch {
        $record.note = 'Process.Start() threw: ' + $_
        $record.endedUtc = (Get-Date).ToUniversalTime().ToString('o')
        $proc.Dispose()
        return [pscustomobject]@{ record = $record; text = '' }
    }
    # Start 成功后**立即**登记 PID：之后读流/等待即使抛异常，这个 PID 也已经交出去了。
    $record.pid = $proc.Id
    $script:childProcessIds.Add([int]$proc.Id)
    $outTask = $proc.StandardOutput.ReadToEndAsync()
    $errTask = $proc.StandardError.ReadToEndAsync()
    $exited = $false
    $waitStarted = [Diagnostics.Stopwatch]::StartNew()
    try { $exited = $proc.WaitForExit($TimeoutMs) }
    catch { $record.note += ' WaitForExit threw: ' + $_ }
    if (-not $exited) {
        $record.timedOut = $true
        try { $proc.Kill() } catch { }
        try { $null = $proc.WaitForExit(30000) } catch { }
    }
    $record.waitMs = [int]$waitStarted.ElapsedMilliseconds
    # 双流**有界**取回：先 Wait(budget) 再取结果，**绝不**在未完成时碰 .Result/.GetResult()。
    # 未在预算内拿全的流一律标 streamsComplete=false，由 cleanup 门禁拒绝删根。
    $streamBudgetMs = 15000
    $record.streamBudgetMs = $streamBudgetMs
    $outText = ''
    $errText = ''
    $both = $true
    $streamStarted = [Diagnostics.Stopwatch]::StartNew()
    try {
        if ($outTask.Wait($streamBudgetMs) -and $outTask.IsCompleted) { $outText = $outTask.Result }
        else { $both = $false }
    } catch { $both = $false; $record.note += ' stdout read failed: ' + $_ }
    try {
        if ($errTask.Wait($streamBudgetMs) -and $errTask.IsCompleted) { $errText = $errTask.Result }
        else { $both = $false }
    } catch { $both = $false; $record.note += ' stderr read failed: ' + $_ }
    $record.streamWaitMs = [int]$streamStarted.ElapsedMilliseconds
    $record.streamsComplete = $both
    try { $record.exited = $proc.HasExited } catch { $record.exited = $false }
    if ($record.exited -and -not $record.timedOut) {
        try { $record.exitCode = $proc.ExitCode; $record.stateKnown = $true }
        catch { $record.note += ' exit code unreadable: ' + $_ }
    }
    $record.endedUtc = (Get-Date).ToUniversalTime().ToString('o')
    $proc.Dispose()
    $text = $outText + $errText
    if (-not $both) {
        $text += "`n[runner] streams not fully drained within " + $streamBudgetMs + "ms; text may be truncated`n"
    }
    return [pscustomobject]@{ record = $record; text = $text }
}

# 本轮 Temp 夹具的**归属核验 + 受控删除**。只认本轮 GUID 目录，只删自己生成的
# 三个产物；任何一条不满足就返回 BLOCKED 原因，交给调用方记进结果，
# 绝不对旧 local / 旧 Temp 目录下手，也不做递归猜测。
function Remove-OwnedTempTree {
    param([string]$Path, [int[]]$RecordedProcessIds, [object[]]$ChildRecords, [string[]]$ExpectedFiles)
    $tempBase = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
    if ([string]::IsNullOrWhiteSpace($Path)) { return 'temp path is empty' }
    # 只认本轮 leaf 名，杜绝"传错路径就删掉别人东西"
    if ((Split-Path -Leaf $Path) -notmatch '^etg-roomvis-[0-9a-f]{32}$') {
        return ('refusing: leaf name is not an owned round fixture: ' + (Split-Path -Leaf $Path))
    }
    if (-not (Test-Path -LiteralPath $Path)) { return '' }   # 本来就不在 = 已清干净
    # 1) 绝对边界：解析后的真实路径必须正好落在系统 Temp 根下，且不在仓库内。
    $resolved = (Get-Item -LiteralPath $Path -Force).FullName.TrimEnd('\')
    if ($resolved -ne ([IO.Path]::Combine($tempBase, (Split-Path -Leaf $Path)))) {
        return ('refusing: resolved path escapes the temp boundary: ' + $resolved)
    }
    if (-not $resolved.StartsWith($tempBase + '\', [StringComparison]::OrdinalIgnoreCase)) {
        return ('refusing: resolved path is not under the temp root: ' + $resolved)
    }
    if ($resolved.StartsWith([IO.Path]::GetFullPath($project).TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
        return ('refusing: resolved path is inside the repository: ' + $resolved)
    }
    # 2) 完整绝对路径链 reparse 核验：从目标一路查到**所在盘的根**（含 Temp 根与其上游，
    #    不含目标自身——目标的自重解析点由下面的子树检查负责），任一层是重解析点就拒绝
    #    （否则 -Recurse 可能顺着链接跑到别处）。
    $reparse = Get-ReparseAncestor -Path (Split-Path -Parent $resolved)
    if ($reparse) {
        return ('refusing: reparse point in the absolute path chain: ' + $reparse)
    }
    $self = Get-Item -LiteralPath $resolved -Force
    if ($self.Attributes -band [IO.FileAttributes]::ReparsePoint) {
        return ('refusing: the target itself is a reparse point: ' + $resolved)
    }
    # 3) 子树 reparse 核验：内部任何一个链接点都拒绝递归删除。
    foreach ($child in (Get-ChildItem -LiteralPath $resolved -Recurse -Force)) {
        if ($child.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            return ('refusing: reparse point inside the subtree: ' + $child.FullName)
        }
    }
    # 4) 本轮实际进程核验：本轮用 Invoke-RecordedProcess 同步跑过 compiler 与两个宿主。
    #    终态**未知**（Start 抛异常、超时、退出码读不到）一律不许当安全，直接拒绝。
    foreach ($rec in @($ChildRecords)) {
        if ($null -eq $rec) { continue }
        $label = (Split-Path -Leaf ([string]$rec.file))
        if (-not $rec.stateKnown) {
            return ('refusing: a child process from this round has no proven terminal state: ' +
                $label + ' pid=' + $rec.pid + ' note=' + $rec.note)
        }
        if (-not $rec.exited) {
            return ('refusing: a child process from this round has not exited: ' + $label + ' pid=' + $rec.pid)
        }
        if (-not $rec.streamsComplete) {
            return ('refusing: a child process output stream was not fully drained: ' + $label + ' pid=' + $rec.pid)
        }
        try {
            if (Test-ProcessAlive -ProcessId ([int]$rec.pid)) {
                return ('refusing: a process started by this round is still alive: pid=' + $rec.pid)
            }
        } catch {
            return ('refusing: process liveness unknown (treated unsafe): ' + $label + ' :: ' + $_)
        }
    }
    foreach ($childPid in @($RecordedProcessIds)) {
        if ($childPid -le 0) { continue }
        try {
            if (Test-ProcessAlive -ProcessId ([int]$childPid)) {
                return ('refusing: a process started by this round is still alive: pid=' + $childPid)
            }
        } catch {
            return ('refusing: process liveness unknown (treated unsafe): pid=' + $childPid + ' :: ' + $_)
        }
    }
    # 镜像路径兜底扫描：枚举本身读不到就是未知，同样拒绝，不静默放行。
    $live = $null
    try { $live = @(Get-Process -ErrorAction Stop) }
    catch { return ('refusing: process list could not be read (treated unsafe): ' + $_) }
    foreach ($proc in $live) {
        $imagePath = $null
        try { $imagePath = $proc.Path } catch { $imagePath = $null }
        if ($null -eq $imagePath) { continue }   # 系统进程等读不到路径的，不属于本目录
        if ($imagePath.StartsWith($resolved + '\', [StringComparison]::OrdinalIgnoreCase)) {
            return ('refusing: process still running from the fixture: pid=' + $proc.Id + ' ' + $proc.ProcessName)
        }
    }
    # 5) 用途核验：目录里只允许出现本轮**显式生成**的那几个名字；任何陌生文件
    #    都说明这不是"我们自己的可再生产物"，拒绝删除并如实留残留。
    $allow = @($ExpectedFiles)
    foreach ($file in (Get-ChildItem -LiteralPath $resolved -Recurse -File -Force)) {
        if ($allow -notcontains $file.Name) {
            return ('refusing: unexpected file in the fixture, not produced by this round: ' + $file.Name)
        }
    }
    Remove-Item -LiteralPath $resolved -Recurse -Force -ErrorAction Stop
    if (Test-Path -LiteralPath $resolved) { return ('removal did not take effect: ' + $resolved) }
    return ''
}

$run = $null
$code = 1
$terminal = $null
$nativeHash = $null
$manifest = @()
# 诊断组（真实产品 partial 的正负控）的独立结算状态；与权威性测试的
# $code/$terminal 分开保存，避免任一组的结果覆盖另一组。
$diagOk = $false
$diagChecks = 0
$diagFailures = -1
$diagCode = -1
try {
    # 声明的是本轮**可再审的产品生成物**，不是目录清单，也不是"目录里会出现的一切"。
    # inputs/ 下的源快照是必要输入，run-start.json / run-completed.json 是来源回执，
    # 二者都保留、都不进声明、都不参与删除。schema 3 是**逐文件**删除、不删目录。
    # 下面只声明真正是纯文本日志的产物：名字按产物真实形态定，
    # 不为迁就清理入口改扩展名。
    # 生成前先核验输出目录所在链：上游任一层是重解析点就拒绝（Start-PruneOutputRun
    # 自己也会拒已存在的目录，但那管不到路径链）。
    $outputParentReparse = Get-ReparseAncestor -Path (Split-Path -Parent $OutputRoot)
    if ($outputParentReparse) {
        throw ('output scope refused: reparse point in the absolute path chain: ' + $outputParentReparse)
    }
    $run = Start-PruneOutputRun -Output $OutputRoot -Producer $PSCommandPath -GeneratedNames @(
        'fixture-compile.log', 'test-compile.log', 'diag-compile.log', 'result.log'
    )
    $OutputRoot = Join-Path $project $run.record.output

    $inputs = Join-Path $OutputRoot 'inputs'
    $null = New-OwnedDirectory -Path $inputs -What 'inputs directory'

    # 三个编译产物都是可再生的中间物，一律落在**本轮独占 GUID 的 Temp 目录**：
    # fixture 是 `-target:library`，真实形态就是 `RoomVisibilityFixture.dll`（配合两个
    # 测试宿主 `.exe`），不留在 local、不改名、也不动既有 local 库。
    # 两个测试宿主的 AssemblyResolve 用实参数路径探 managed -> core -> BaseDirectory，
    # 夹具由参数传入绝对路径，放在 Temp 不影响加载。
    # Temp 目录在生成前先做完整绝对路径链核验，且**拒绝已存在**（不用 -Force 盖过去）。
    $tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('etg-roomvis-' + [guid]::NewGuid().ToString('N'))
    $null = New-OwnedDirectory -Path $tempRoot -What 'round temp fixture'
    $fixture = Join-Path $tempRoot 'RoomVisibilityFixture.dll'

    $managed = Join-Path $game 'EtG_Data\Managed'
    if (-not (Test-Path -LiteralPath (Join-Path $managed 'Assembly-CSharp.dll'))) {
        throw "Native assembly missing: $managed"
    }
    $core = Join-Path $game 'BepInEx\core'
    $harmony = Join-Path $core '0Harmony.dll'
    if (-not (Test-Path -LiteralPath $harmony)) { throw "Harmony missing: $harmony" }

    # 编译实物与全部引用程序集：它们决定产物的字节身份，必须进身份清单，
    # 不能只登记被测源码而漏掉"拿什么编的、链到哪些程序集"。
    $compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (-not (Test-Path -LiteralPath $compiler)) { throw "csc.exe missing: $compiler" }
    $references = @(
        $harmony,
        (Join-Path $core 'BepInEx.dll'),
        (Join-Path $managed 'Assembly-CSharp.dll'),
        (Join-Path $managed 'UnityEngine.dll'),
        (Join-Path $managed 'UnityEngine.CoreModule.dll')
    )
    $recorderPath = Join-Path $PSScriptRoot '..\tools\prune_local_outputs.ps1'

    # Owned sources + the round's own test.  RoomVisibilityStubs supplies the
    # small stub surface the owned files reference but that this offline fixture
    # never executes.
    $owned = @(
        'src\EtgMultiplayerRooms.cs',
        'src\EtgMultiplayerRoomAdmission.cs',
        'src\EtgMultiplayerRoomEntryScope.cs',
        'src\EtgMultiplayerRoomVisibilityDiagnostics.cs'
    )
    $files = @()
    $liveSources = @()
    foreach ($relative in $owned) {
        $source = Join-Path $project $relative
        if (-not (Test-Path -LiteralPath $source)) { throw "Owned source missing: $source" }
        $snapshot = Join-Path $inputs (Split-Path -Leaf $source)
        Copy-Item -LiteralPath $source -Destination $snapshot
        # 复制时一致性：快照必须与复制那一刻的活源逐字节相等，否则这一轮的被测对象
        # 本身就说不清是哪一份，直接拒绝。
        if ((Get-FileHash -LiteralPath $snapshot).Hash -cne (Get-FileHash -LiteralPath $source).Hash) {
            throw "Source changed while it was snapshotted: $source"
        }
        $files += $snapshot
        $liveSources += [pscustomobject]@{ role = 'sut-live'; path = $source }
    }
    foreach ($name in @('RoomVisibilityAuthorityTests.cs', 'RoomVisibilityDiagnosticsTests.cs', 'RoomVisibilityStubs.cs', 'test_room_visibility_authority.ps1')) {
        $source = Join-Path $PSScriptRoot $name
        if (-not (Test-Path -LiteralPath $source)) { throw "Test input missing: $source" }
        $snapshot = Join-Path $inputs $name
        Copy-Item -LiteralPath $source -Destination $snapshot
        if ((Get-FileHash -LiteralPath $snapshot).Hash -cne (Get-FileHash -LiteralPath $source).Hash) {
            throw "Test input changed while it was snapshotted: $source"
        }
        # The driver script is an evidence input, not a compilation unit.
        if ($name -like '*.cs') { $files += $snapshot }
        $liveSources += [pscustomobject]@{
            role = $(if ($name -eq 'test_room_visibility_authority.ps1') { 'driver-live' } else { 'test-live' })
            path = $source
        }
    }

    # 身份清单必须覆盖**真正决定这次产物的每一件实物**，而不是只列被测源码：
    #   sut-snapshot  本轮被测的受控源码
    #   test-source   测试源码
    #   driver        驱动脚本本身（它变了整轮结果就不可比）
    #   compiler      csc.exe 实物（版本漂移会直接改变 IL 与二进制）
    #   reference     全部 -r: 引用程序集（Harmony / BepInEx / Unity / 原生程序集）
    #   recorder      prune 回执写入器
    # 每一件都按真实路径 + 字节数 + SHA256 记录，不写"目录/名字"了事。
    $manifest = [ordered]@{ schema = 'roomvis-source-manifest-v2'; role = @() }
    foreach ($snapshot in $files) {
        $manifest.role += [pscustomobject]@{
            role = 'sut-snapshot'; path = $snapshot
            bytes = (Get-Item -LiteralPath $snapshot).Length
            sha256 = (Get-FileHash -LiteralPath $snapshot).Hash
        }
    }
    $driverSnapshot = Join-Path $inputs 'test_room_visibility_authority.ps1'
    if (Test-Path -LiteralPath $driverSnapshot) {
        $manifest.role += [pscustomobject]@{
            role = 'driver-snapshot'; path = $driverSnapshot
            bytes = (Get-Item -LiteralPath $driverSnapshot).Length
            sha256 = (Get-FileHash -LiteralPath $driverSnapshot).Hash
        }
    }
    # 活源绑定：快照只证明"复制那一刻是什么"，**发现不了轮内活 src/runner 被改**。
    # 所以对实际源、测试源、驱动脚本各记一次事前哈希，finally 再复核一遍；
    # 再叠加"复制时快照必须等于活源"，复制前后两次变化都拒。
    $liveBefore = @()
    foreach ($live in $liveSources) {
        $liveBefore += [pscustomobject]@{
            role = $live.role; path = $live.path
            bytes = (Get-Item -LiteralPath $live.path).Length
            sha256 = (Get-FileHash -LiteralPath $live.path).Hash
        }
    }
    $manifest['live'] = $liveBefore
    foreach ($reference in @($references)) {
        $manifest.role += [pscustomobject]@{
            role = 'reference'; path = $reference
            bytes = (Get-Item -LiteralPath $reference).Length
            sha256 = (Get-FileHash -LiteralPath $reference).Hash
        }
    }
    $manifest.role += [pscustomobject]@{
        role = 'compiler'; path = $compiler
        bytes = (Get-Item -LiteralPath $compiler).Length
        sha256 = (Get-FileHash -LiteralPath $compiler).Hash
    }
    $manifest.role += [pscustomobject]@{
        role = 'recorder'; path = (Resolve-Path -LiteralPath $recorderPath).Path
        bytes = (Get-Item -LiteralPath $recorderPath).Length
        sha256 = (Get-FileHash -LiteralPath $recorderPath).Hash
    }
    $manifest.role += [pscustomobject]@{
        role = 'native-readonly'; path = (Join-Path $managed 'Assembly-CSharp.dll'); readOnly = $true
        bytes = (Get-Item -LiteralPath (Join-Path $managed 'Assembly-CSharp.dll')).Length
        sha256 = (Get-FileHash -LiteralPath (Join-Path $managed 'Assembly-CSharp.dll')).Hash
    }
    $manifest | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $OutputRoot 'source-manifest.json') -Encoding utf8

    # Fixture assembly: the owned product sources must compile against the real
    # native assembly, which is what makes the counterexample source-bound rather
    # than a paraphrase of the decompiler output.
    $referenceArgs = @(foreach ($reference in $references) { "-r:$reference" })
    $fixtureSources = @($files | Where-Object { $_ -notmatch 'RoomVisibilityAuthorityTests\.cs$' -and $_ -notmatch 'RoomVisibilityDiagnosticsTests\.cs$' })
    $compileArgs = @('-nologo', '-utf8output', '-codepage:65001', '-langversion:5', '-target:library',
        "-out:$fixture") + $referenceArgs + $fixtureSources
    $toolRun = Invoke-RecordedProcess -FilePath $compiler -Arguments $compileArgs
    $toolRun.text | Set-Content -LiteralPath (Join-Path $OutputRoot 'fixture-compile.log') -Encoding utf8
    if ($toolRun.record.timedOut) { throw 'fixture compilation timed out' }
    if ($toolRun.record.exitCode -ne 0) {
        throw "Room visibility fixture compilation failed: $OutputRoot"
    }

    $exe = Join-Path $tempRoot 'RoomVisibilityAuthorityTests.exe'
    $testArgs = @('-nologo', '-utf8output', '-codepage:65001', '-langversion:5',
        "-out:$exe") + $referenceArgs +
        @((Join-Path $inputs 'RoomVisibilityAuthorityTests.cs'))
    $toolRun = Invoke-RecordedProcess -FilePath $compiler -Arguments $testArgs
    $toolRun.text | Set-Content -LiteralPath (Join-Path $OutputRoot 'test-compile.log') -Encoding utf8
    if ($toolRun.record.timedOut) { throw 'test compilation timed out' }
    if ($toolRun.record.exitCode -ne 0) {
        throw "Room visibility test compilation failed: $OutputRoot"
    }

    # 这里**不再**把 0Harmony / MonoMod / Mono.Cecil 复制到输出目录。
    # 那些拷贝会变成 local 里无法按 prune schema 3 清理的 DLL 垃圾堆。
    # 依赖改由测试 exe 自己在 Main 里注册的 AssemblyResolve 解析（Main 不引用
    # Harmony 类型，因此 JIT 不会被解析顺序卡住），探测顺序为
    # managed -> core -> exe 所在目录。

    # 真实产品诊断的正负控。必须与 fixture 同一次编译面（因此引用同一个 fixture），
    # 否则测的就不是被测对象。这里显式 -r:RoomVisibilityFixture.dll，与权威性测试
    # 靠运行时 LoadFrom 的形态不同：诊断测试要直接反射产品私有成员。
    $diagExe = Join-Path $tempRoot 'RoomVisibilityDiagnosticsTests.exe'
    $diagArgs = @('-nologo', '-utf8output', '-codepage:65001', '-langversion:5',
        "-out:$diagExe") + $referenceArgs +
        @("-r:$fixture", (Join-Path $inputs 'RoomVisibilityDiagnosticsTests.cs'))
    $toolRun = Invoke-RecordedProcess -FilePath $compiler -Arguments $diagArgs
    $toolRun.text | Set-Content -LiteralPath (Join-Path $OutputRoot 'diag-compile.log') -Encoding utf8
    if ($toolRun.record.timedOut) { throw 'diagnostics compilation timed out' }
    if ($toolRun.record.exitCode -ne 0) {
        throw "Room visibility diagnostics test compilation failed: $OutputRoot"
    }

    $diagArgList = @($managed, $fixture, $OutputRoot, $core)
    if ($CrossDeclaringTypeControl) { $diagArgList += 'crossclass' }
    $diagRun = Invoke-RecordedProcess -FilePath $diagExe -Arguments $diagArgList
    $diagOutput = @($diagRun.text -split "`r?`n")
    $diagCode = $diagRun.record.exitCode
    $diagOutput | ForEach-Object { Write-Output $_ }
    $diagOutput | Add-Content -LiteralPath (Join-Path $OutputRoot 'result.log') -Encoding utf8
    $diagTerminal = [regex]::Match(($diagOutput -join "`n"),
        'ROOM-VISIBILITY-DIAGNOSTICS checks=(\d+) failures=(\d+) .*nativeUnityExecution=false deployed=false')

    # 诊断结果单独结算，绝不写进 $code/$terminal：那两只是权威性测试的结论，
    # 曾经因为随后被权威测试赋值覆盖，把诊断失败整个吞掉（RUNNER_EXIT 仍为 0）。
    # 两组测试必须各自留证、分别报告，最后由 finally 合并判定。
    $diagOk = $diagTerminal.Success -and $diagCode -eq 0 -and [int]$diagTerminal.Groups[2].Value -eq 0
    if ($diagTerminal.Success) {
        $diagChecks = [int]$diagTerminal.Groups[1].Value
        $diagFailures = [int]$diagTerminal.Groups[2].Value
    }
    if (-not $diagOk) {
        $diagMessage = "Room visibility diagnostics regression: exitCode=" + $diagCode +
            " terminalMatched=" + $diagTerminal.Success + " failures=" + $diagFailures
        Write-Error $diagMessage
    }
    else {
        Write-Output ("ROOM-VISIBILITY-DIAGNOSTICS-PASS checks=" + $diagChecks + " failures=0 exitCode=0")
    }

    $authorityRun = Invoke-RecordedProcess -FilePath $exe -Arguments @($managed, $fixture, $OutputRoot, $core)
    $output = @($authorityRun.text -split "`r?`n")
    $code = $authorityRun.record.exitCode
    # AppendTo：诊断轮的输出已经先写入同一个 result.log，这里是追加而不是
    # 截断，否则 diagnostics 的证据行会被权威测试的输出整个盖掉。
    $output | Tee-Object -FilePath (Join-Path $OutputRoot 'result.log') -Append | Write-Output
    $terminal = [regex]::Match(($output -join "`n"),
        'ROOM-VISIBILITY-AUTHORITY checks=(\d+) failures=0 .*nativeBodyReadOnly=true nativeUnityExecution=false')
} finally {
    # 诊断组的失败在这里并入总结论；权威性测试的 $code/$terminal 保持原义。
    if (-not $diagOk) { $code = 1; $terminal = $null }
    # 身份集后置复验：源 / csc / 全部引用 / 驱动 / 回执写入器 逐件重算，与事前
    # 记录构成前后 fence；任何一件在轮内被动过，intact=false 且本轮不计通过。
    # 全过程只**收集**问题：finally 里写 Write-Error 会在 ErrorActionPreference=Stop
    # 下立刻抛出，把后面的 summary 与 Complete 回执整段跳过，收尾就不成立了。
    try {
        $identityIntact = $true
        foreach ($entry in @($manifest.role)) {
            $nowHash = (Get-FileHash -LiteralPath $entry.path -ErrorAction Stop).Hash
            $identityAfter += [pscustomobject]@{ role = $entry.role; path = $entry.path; sha256 = $nowHash }
            if ($nowHash -cne $entry.sha256) {
                $identityIntact = $false
                $problems.Add('source/identity drift: ' + $entry.path)
            }
        }
        if (@($identityAfter).Count -ne @($manifest.role).Count) {
            $identityIntact = $false
            $problems.Add('identity recheck produced fewer entries than the manifest')
        }
        # 活源复核：快照哈希相等**不代表**轮内 src/runner 没被改。活路径单独事前记录、
        # 事后重算，任一漂移即作废本轮。
        foreach ($live in @($manifest.live)) {
            $nowHash = (Get-FileHash -LiteralPath $live.path -ErrorAction Stop).Hash
            $liveAfter += [pscustomobject]@{ role = $live.role; path = $live.path; sha256 = $nowHash }
            if ($nowHash -cne $live.sha256) {
                $identityIntact = $false
                $problems.Add('live source/driver changed during the round: ' + $live.path)
            }
        }
        if (@($liveAfter).Count -ne @($manifest.live).Count) {
            $identityIntact = $false
            $problems.Add('live recheck produced fewer entries than the manifest')
        }
    } catch {
        $identityIntact = $false
        $problems.Add('identity recheck failed: ' + $_)
    }
    if (-not $identityIntact) { $code = 1; $terminal = $null }
    if ($run) {
        # --- 1) Temp 夹具身份记账（**删除之前**，否则删完就无从记账） ---
        try {
            if ($tempRoot -and (Test-Path -LiteralPath $tempRoot)) {
                foreach ($file in (Get-ChildItem -LiteralPath $tempRoot -Recurse -File -Force | Sort-Object FullName)) {
                    $tempBinaries += [pscustomobject]@{
                        name   = $file.Name
                        bytes  = $file.Length
                        sha256 = (Get-FileHash -LiteralPath $file.FullName -ErrorAction Stop).Hash
                    }
                }
            }
        } catch { $problems.Add('temp fixture identity capture failed: ' + $_) }

        # --- 2) 受控删除：归属核验（绝对边界 / 祖先与子树 reparse / 进程 / 用途）
        #     任一不通过就记 cleanup BLOCKED 并留下残留，绝不硬删 ---
        try {
            $cleanupBlocked = Remove-OwnedTempTree -Path $tempRoot `
                -RecordedProcessIds @($childProcessIds) `
                -ChildRecords @($childProcessRecords) `
                -ExpectedFiles @('RoomVisibilityFixture.dll', 'RoomVisibilityAuthorityTests.exe', 'RoomVisibilityDiagnosticsTests.exe')
            if ($cleanupBlocked) {
                $tempRemoved = $false
                $problems.Add('cleanup BLOCKED: ' + $cleanupBlocked)
            } else {
                $tempRemoved = $true
            }
        } catch {
            $tempRemoved = $false
            $cleanupBlocked = 'cleanup threw: ' + $_
            $problems.Add($cleanupBlocked)
        }
        if ($tempRemoved -ne $true) {
            $problems.Add('temp fixture residue kept at ' + $tempRoot)
        }

        # --- 3) 后置 fence：本轮实际落盘的每个文件按字节 + SHA256 记账 ---
        try {
            $after = @(
                foreach ($file in (Get-ChildItem -LiteralPath $OutputRoot -Recurse -File -Force | Sort-Object FullName)) {
                    [pscustomobject]@{
                        path = [IO.Path]::GetRelativePath($OutputRoot, $file.FullName).Replace('\', '/')
                        bytes = $file.Length
                        sha256 = (Get-FileHash -LiteralPath $file.FullName -ErrorAction Stop).Hash
                    }
                }
            )
            $manifest | Add-Member -NotePropertyName fence -NotePropertyValue ([ordered]@{
                outputRoot = $OutputRoot
                declaredBeforeAbsent = @($run.record.declared | ForEach-Object { $_.name })
                identityIntact = $identityIntact
                identityBefore = @($manifest.role | ForEach-Object {
                    [pscustomobject]@{ role = $_.role; path = $_.path; sha256 = $_.sha256 } })
                identityAfter = $identityAfter
                liveBefore = @($manifest.live)
                liveAfter = $liveAfter
                after = $after
                # 三个编译产物（library .dll + 两个宿主 .exe）同在本轮 GUID Temp 目录，
                # 记账后一起受控清理；不动既有 local 库，也不改名。
                tempFixtureRoot = $tempRoot
                tempFixtureExpected = @('RoomVisibilityFixture.dll', 'RoomVisibilityAuthorityTests.exe', 'RoomVisibilityDiagnosticsTests.exe')
                tempBinaries = $tempBinaries
                tempRemoved = $tempRemoved
                cleanupBlocked = $cleanupBlocked
                toolRuns = @($childProcessRecords)
                problems = @($problems)
            }) -Force
            $manifest | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $OutputRoot 'source-manifest.json') -Encoding utf8
        } catch { $problems.Add('source-manifest fence write failed: ' + $_) }

        # nativeAssembly 不再是空字段：直接取身份清单里那条只读原生程序集记录的哈希。
        $nativeEntry = @($manifest.role | Where-Object { $_.role -eq 'native-readonly' })[0]
        $nativeHash = $(if ($nativeEntry) { $nativeEntry.sha256 } else { $null })

        # --- 4) 统一结算：所有因素（含源漂移、身份不可读、cleanup BLOCKED、
        #     结果写失败）都在这之后才定 outcome，tempRemoved 不是 true 一律 FAIL ---
        $outcome = 'FAIL'
        if ($problems.Count -eq 0 -and $code -eq 0 -and $terminal -and $terminal.Success `
                -and $diagOk -and $identityIntact -and $tempRemoved -eq $true) { $outcome = 'PASS' }

        # --- 5) 结果 JSON：写失败**本身**也是失败，会改写 outcome 并补写一次 ---
        $summaryPath = Join-Path $OutputRoot 'summary.json'
        $buildSummary = {
            param([string]$Verdict)
            [ordered]@{
                passed            = ($Verdict -eq 'PASS')
                outcome           = $Verdict
                problems          = @($problems)
                # 两组分别留证：权威性（原生/产品 IL 反例）与诊断（真实 partial 正负控）。
                # checks 保持原义 = 权威性测试的检查数，不把两组混成一个数字。
                checks            = $(if ($terminal -and $terminal.Success) { [int]$terminal.Groups[1].Value } else { 0 })
                authorityPassed   = ($code -eq 0 -and $terminal -and $terminal.Success)
                diagnosticsPassed = $diagOk
                diagnosticsChecks = $diagChecks
                diagnosticsFailures = $diagFailures
                diagnosticsExitCode = $diagCode
                # fixture 是 -target:library，真实形态就是 .dll；与两个宿主同在本轮
                # GUID Temp 目录，记账后一起清理。
                fixtureAssembly   = 'RoomVisibilityFixture.dll'
                fixtureBinaries   = $tempBinaries
                fixtureTempRemoved = $tempRemoved
                cleanupBlocked    = $cleanupBlocked
                identityIntact    = $identityIntact
                nativeAssembly    = $nativeHash
                nativeUnityExecution = $false
                nativeBodyReadOnly   = $true
                sharedBuildOnly      = $false
                deployed             = $false
                exitCode          = $code
            }
        }
        try {
            & $buildSummary $outcome | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $summaryPath -Encoding utf8
        } catch {
            $problems.Add('summary.json write failed: ' + $_)
            $outcome = 'FAIL'
            try {
                & $buildSummary $outcome | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $summaryPath -Encoding utf8
            } catch { $problems.Add('summary.json retry also failed: ' + $_) }
        }

        # 出口码与结论一致：problems 非空 / outcome 非 PASS 一律非 0。
        if ($outcome -ne 'PASS') { $code = 1; $terminal = $null }
        # 关闭回执失败也**必须**反映到最终 summary：否则会出现 exit 1 却在结果里
        # 写着 PASS 的自相矛盾。失败后改写一次 summary，把这条已知关闭失败记进去。
        $closureFailed = $false
        try { $null = Complete-PruneOutputRun $run $outcome }
        catch {
            $closureFailed = $true
            $problems.Add('run-completed receipt write failed: ' + $_)
            $outcome = 'FAIL'
            $code = 1
            $terminal = $null
            try {
                & $buildSummary $outcome | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $summaryPath -Encoding utf8
            } catch { $problems.Add('summary.json closure-failure rewrite failed: ' + $_) }
        }
    }
}

if ($problems.Count -gt 0) {
    $detail = ($problems | ForEach-Object { ' - ' + $_ }) -join "`n"
    throw ("Room visibility round did not close cleanly (problems=" + $problems.Count + "):`n" + $detail + "`nresidue/evidence: " + $OutputRoot)
}
if ($code -ne 0 -or -not $terminal -or -not $terminal.Success) {
    throw "Room visibility authority regression failed: $OutputRoot"
}
if (-not $diagOk) {
    $diagFailure = "Room visibility diagnostics regression failed (exitCode=" + $diagCode +
        " failures=" + $diagFailures + "): " + $OutputRoot
    throw $diagFailure
}
if (-not $KeepOutput) {
    Write-Output "ROOM-VISIBILITY-AUTHORITY-EVIDENCE $OutputRoot"
}
