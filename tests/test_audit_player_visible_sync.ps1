<#
.SYNOPSIS
  Issue #14 审计脚本正负控测试（纯内存 / 临时目录，绝不触碰工作区产品文件）。

.DESCRIPTION
  红控（负控）：刻意构造「伪合法」的矩阵与身份，断言审计脚本必须判 NON-PASS，
                且失败原因必须是「我想检的那一条」，不许靠别的理由偶然翻车。
  绿控（正控）分两份、用**真正不同的输入**，不许拿同一份糊弄：
    A. 真实矩阵（29 行 status=implemented-offline/not-started）：断言
       **结构 VALID + 引用绑定全绿 + 行机制验收 NON-PASS**（exit=1）。
       这不是缺陷，是纪律——真实机制还没被原生/实机证据证明过。
    B. 合成「完整证据合同」矩阵（八组每行 verified-native + 完整原生证据 +
       合成身份表）：断言 **PASS**（exit=0）。它证明本合同是**可满足**的，
       防止门禁退化成「永假拒绝」。

  每个用例在独立临时目录里合成一个最小 repo（src/ + tools/），用真脚本审它。
  不需要改动工作区任何文件，也不受同目录其它 worker 改动干扰。

  退出码约定（与审计脚本一致）：
    0 = 结构有效且机制验收通过
    1 = 结构有效，但缺少验收证据（机制未通过）
    3 = 矩阵结构无效 / 用法错误

  临时目录清理：所有临时根一律登记在 $script:TempRoots，只允许删除
  「解析后的绝对路径严格落在本进程 Temp 命名前缀内」的目录；删除前复核
  reparse 点与当前依赖；清理在 finally 中执行，逐项记 before/after/deleted；
  任何一项清理失败一律报 BLOCKED 并以退出码 1 收尾，绝不静默当已清空。

.PARAMETER KeepTemp
  保留临时目录以便人工检查（此时不做任何删除，只打印路径）。

.OUTPUTS
  退出码 0 = 全部用例符合预期，1 = 有用例不符合预期，2 = 用法错误。
#>
[CmdletBinding()]
param(
    [switch]$KeepTemp
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path -LiteralPath (Join-Path (Split-Path -Parent $PSCommandPath) '..')).Path
$AuditScript = Join-Path $RepoRoot 'tools/audit_player_visible_sync.ps1'
$MatrixInRepo = Join-Path $RepoRoot 'docs/current/issue14-sync-acceptance-matrix-20261012.md'
# 真实矩阵的证据身份输入：**受审快照**（随仓库入库，克隆即可复算），不再依赖私有 local/。
# 它固定为受审基线 23dde1d… 的 23 文件表，**不随其他 worker 的产品改动重算**；
# 源码在审核后被改动时，检查器必须如实报出绑定失配，而不是把旧哈希改指新字节。
$IdentityInRepo = Join-Path $RepoRoot 'tests/fixtures/issue14-audit-source-identity-20261013.json'
$Pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'

if (-not (Test-Path -LiteralPath $AuditScript -PathType Leaf)) { throw "找不到审计脚本：$AuditScript" }

$script:Pass = 0
$script:Fail = 0
$script:DropSourceHash = $false
$script:Failures = New-Object System.Collections.Generic.List[string]
$script:TempRoots = New-Object System.Collections.Generic.List[string]

# 本轮临时命名空间：只允许删除在此前缀下、且是本进程创建的目录。
# 删除守卫据此做「解析后绝对路径严格包含」复核，而不是只比字符串。
$script:TempPrefix = 'etgm-issue14-'

# ---------------------------------------------------------------------------
# 两个**互相独立**的集合（这是本轮的关键设计）：
#
#   $script:Ledger    = 完整创建总账。本进程创建/意图创建的一切都登记在此，
#                       包括那些**故意不登记进许可集**的负控生成物。
#                       作用：清理时一个都不能漏账，且能算进本轮总量。
#
#   $script:Permitted = 被测删除器许可集。只有「本该被删掉」的东西才进这里。
#                       作用：被测删除器只认它，未登记的负控才会被正确拒绝。
#
# 为什么必须分开：如果只有一个集合，那么「未登记必须拒绝」的负控就没法造——
# 要么生成物不入账（真漏账、总量算不准），要么为了入账而放行（负控失效）。
# 反过来，如果收尾回收也走被测删除器，那些**故意不许可**的负控生成物就永远
# 收不回来。所以收尾用另一个边界同样严、但允许集不同的回收器（见
# Remove-TrackedArtifact），而不是放宽被测删除器。
# ---------------------------------------------------------------------------
$script:Ledger = New-Object System.Collections.Generic.List[object]
$script:Permitted = New-Object System.Collections.Generic.List[object]
$script:LedgerSeq = 0

# 本轮回收总量（跨测试体与 finally 累加）：测试体内已删掉的东西也必须计入，
# 不能在 finally 里因为「它已经不在了」就记 0。三个计数器都只由回收动作增加。
$script:ReclaimedBefore = [long]0
$script:ReclaimedAfter = [long]0
$script:ReclaimedDeletes = 0

function Add-LedgerEntry {
    <#
      登记一次创建意图。**先登记、再创建**：即便后续创建失败也留在总账里，
      由 finally 交代去向（不静默消失）。
      -Permit 决定它是否同时进入「被测删除器许可集」：
        普通夹具传 -Permit（本来就该被删）；未登记负控**不传**（必须被拒绝）。
    #>
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [Parameter(Mandatory = $true)][ValidateSet('root', 'link', 'file')][string]$Kind,
        [string]$Note = '',
        [switch]$Permit
    )
    $script:LedgerSeq++
    $entry = [pscustomobject]@{
        Seq       = $script:LedgerSeq
        Path      = [System.IO.Path]::GetFullPath($Path)
        Kind      = $Kind
        Note      = $Note
        Actual    = $false
        Permitted = [bool]$Permit
    }
    $script:Ledger.Add($entry) | Out-Null
    if ($Permit) { $script:Permitted.Add($entry) | Out-Null }
    return $entry
}

function Get-CleanupRoot {
    # 解析临时目录的父根（通常是 %TEMP%），作为允许删除的边界根。
    $raw = [System.IO.Path]::GetTempPath()
    return [System.IO.Path]::GetFullPath($raw).TrimEnd([System.IO.Path]::DirectorySeparatorChar)
}

function Test-AncestorsClean {
    <#
      祖先复核：从**盘根**一路查到目标自身，每一级都不允许是 reparse 点。
      与旧版的区别（重要）：
        - 旧版从「目标的父」上溯且 `while ($cursor.Length -gt $rootFull.Length)`，
          因此在抵达 Temp 根时**提前退出**——Temp 根自身及其上游从未被检查，
          却对外声称做了「完整祖先 reparse 核验」。
        - 新版一直走到盘根（`Split-Path -Parent` 收敛处），把 Temp 根自身与
          它的每一级上游都纳入检查；包含目标自身。
      返回 [pscustomobject]@{ Ok; Reason }。
    #>
    param(
        [Parameter(Mandatory = $true)][string]$Target,
        [Parameter(Mandatory = $true)][string]$Root,
        # 摘链场景：目标自身**就是**那个链接（reparse 点），必须放行——否则永远摘不掉。
        # 但它的祖先依旧一级都不许是 reparse。
        [switch]$AllowTargetReparse
    )
    $rootFull = [System.IO.Path]::GetFullPath($Root).TrimEnd([System.IO.Path]::DirectorySeparatorChar)
    $full = [System.IO.Path]::GetFullPath($Target)
    $boundary = $rootFull + [System.IO.Path]::DirectorySeparatorChar
    if (-not $full.StartsWith($boundary, [System.StringComparison]::OrdinalIgnoreCase)) {
        return [pscustomobject]@{ Ok = $false; Reason = '祖先复核：目标不在允许根之下' }
    }
    # 从目标自身开始，逐级上溯直到盘根（含 Temp 根自身及其所有上游）。
    $cursor = $full
    $guard = 0
    $levels = 0
    $checkedRootSelf = $false
    while ($cursor -and $guard -lt 512) {
        $guard++
        $levels++
        $isTargetSelf = [string]::Equals($cursor, $full, [System.StringComparison]::OrdinalIgnoreCase)
        if (Test-Path -LiteralPath $cursor) {
            $item = Get-Item -LiteralPath $cursor -Force -ErrorAction SilentlyContinue
            $isReparse = ($null -ne $item) -and
                (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0)
            if ($isReparse -and -not ($isTargetSelf -and $AllowTargetReparse)) {
                $where = if ($isTargetSelf) { '目标自身' }
                elseif ([string]::Equals($cursor, $rootFull, [System.StringComparison]::OrdinalIgnoreCase)) { '允许根自身' }
                else { '祖先目录' }
                return [pscustomobject]@{ Ok = $false; Reason = "祖先复核：$where $cursor 是 reparse 点"; Levels = $levels; CheckedRootSelf = $checkedRootSelf }
            }
        }
        if ([string]::Equals($cursor, $rootFull, [System.StringComparison]::OrdinalIgnoreCase)) { $checkedRootSelf = $true }
        $parent = Split-Path -Parent $cursor
        if ([string]::IsNullOrEmpty($parent) -or $parent -eq $cursor) { break }
        $cursor = $parent
    }
    # Levels / CheckedRootSelf 让调用方能**断言走查范围**，而不是只听一句「已完整核验」。
    return [pscustomobject]@{ Ok = $true; Reason = 'ok'; Levels = $levels; CheckedRootSelf = $checkedRootSelf }
}

function Test-BoundedPath {
    <#
      边界复核（两个回收器共用，结论一致）：
        1) 必须严格落在允许 Temp 根之下；
        2) 叶子名必须带本轮命名前缀；
        3) 祖先链（含 Temp 根自身及其上游、含目标自身）不得含 reparse 点。
      本函数**不做**账本/许可集判定——那是调用方的事。
    #>
    param(
        [Parameter(Mandatory = $true)][string]$Candidate,
        [Parameter(Mandatory = $true)][string]$Root,
        [switch]$AllowTargetReparse
    )
    if ([string]::IsNullOrWhiteSpace($Candidate)) {
        return [pscustomobject]@{ Ok = $false; Reason = '拒绝：空路径' }
    }
    $full = [System.IO.Path]::GetFullPath($Candidate)
    $rootFull = [System.IO.Path]::GetFullPath($Root).TrimEnd([System.IO.Path]::DirectorySeparatorChar)
    $boundary = $rootFull + [System.IO.Path]::DirectorySeparatorChar
    if (-not $full.StartsWith($boundary, [System.StringComparison]::OrdinalIgnoreCase)) {
        return [pscustomobject]@{ Ok = $false; Reason = '拒绝：目标不在本轮 Temp 命名范围内（越界）' }
    }
    $leaf = Split-Path -Leaf $full
    if (-not $leaf.StartsWith($script:TempPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        return [pscustomobject]@{ Ok = $false; Reason = '拒绝：目标不在本轮 Temp 命名范围内（前缀不符）' }
    }
    return Test-AncestorsClean -Target $full -Root $rootFull -AllowTargetReparse:$AllowTargetReparse
}

function Test-TargetQuiescent {
    <#
      删除**之前**的活跃消费者核验（不是删完再补写「已核验」）：
        1) 本轮登记的同步子进程必须全部已结束且 PID 不再存活；
        2) 目标（及其下每个文件）必须能以 FileShare.None 打开。
      第 2 条的证明强度必须说准：**只证明在该时点该文件不存在与之共享冲突的打开句柄**，
      是必要而不充分的**时点核验**，不是内核级句柄穷举。它不证明：
        - 该时点之后（删除动作之前）不会出现新的占用（TOCTOU 窗口）；
        - 目录层级不存在重命名/删除竞争；
        - 未被枚举到的对象（本函数只枚举目标之下的文件，不含目录项与祖先链上的句柄）。
      目标不存在时视为 ok（无消费者可言）。
    #>
    param([Parameter(Mandatory = $true)][string]$Path)

    $procs = Test-SpawnedProcsExited
    if (-not $procs.Ok) { return $procs }

    $full = [System.IO.Path]::GetFullPath($Path)
    if (-not (Test-Path -LiteralPath $full)) { return [pscustomobject]@{ Ok = $true; Reason = 'ok（目标不存在）' } }

    $item = Get-Item -LiteralPath $full -Force
    if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
        # 链接只做非递归摘除，不读内容，无需独占文件句柄。
        return [pscustomobject]@{ Ok = $true; Reason = 'ok（链接：非递归摘除，不持内容句柄）' }
    }

    $targets = New-Object System.Collections.Generic.List[string]
    $targets.Add($full) | Out-Null
    try {
        foreach ($c in @(Get-ChildItem -LiteralPath $full -Recurse -Force -File -ErrorAction SilentlyContinue)) {
            $targets.Add($c.FullName) | Out-Null
        }
    }
    catch { }

    foreach ($t in $targets) {
        if (-not (Test-Path -LiteralPath $t -PathType Leaf)) { continue }
        # 以 FileShare.None 打开成功**只**证明：在该时点，该文件不存在与之共享冲突的
        # 打开句柄。它是**必要而不充分的时点核验**，不是内核级句柄穷举；它不能证明
        # 随后（删除动作之前，TOCTOU 窗口内）不会出现新的占用，也不覆盖目录层级的
        # 重命名/删除竞争，更不覆盖未被枚举到的对象。
        # 只读文件（如 git 松散对象）不允许 ReadWrite，退化为只读独占即可：
        # 它同样只证明「该时点可以独占打开」，证明强度不因回退而提高。
        $opened = $false
        foreach ($acc in @([System.IO.FileAccess]::ReadWrite, [System.IO.FileAccess]::Read)) {
            try {
                $fs = [System.IO.File]::Open($t, [System.IO.FileMode]::Open, $acc, [System.IO.FileShare]::None)
                $fs.Dispose()
                $opened = $true
                break
            }
            catch {
                if ($acc -eq [System.IO.FileAccess]::Read) {
                    return [pscustomobject]@{ Ok = $false; Reason = "目标仍被占用（无法独占打开）：$t —— $($_.Exception.Message)" }
                }
            }
        }
        if (-not $opened) {
            return [pscustomobject]@{ Ok = $false; Reason = "目标仍被占用（无法独占打开）：$t" }
        }
    }
    return [pscustomobject]@{ Ok = $true; Reason = 'ok（无活跃消费者）' }
}


function Test-BookedRoot {
    <#
      被测删除器的准入判定：边界复核 + **只认许可集里的精确路径**。
      - 精确相等，不放行嵌套路径（叶子前缀证明不了归属）。
      - 未进入许可集者一律拒绝，包括「总账里有、但故意没许可」的负控生成物。
    #>
    param(
        [Parameter(Mandatory = $true)][string]$Candidate,
        [Parameter(Mandatory = $true)][string]$Root,
        [string]$Kind = 'root',
        [switch]$AllowTargetReparse
    )
    $bounded = Test-BoundedPath -Candidate $Candidate -Root $Root -AllowTargetReparse:$AllowTargetReparse
    if (-not $bounded.Ok) { return $bounded }

    $full = [System.IO.Path]::GetFullPath($Candidate)
    $booked = @($script:Permitted | Where-Object {
            $_.Kind -eq $Kind -and
            [string]::Equals($_.Path, $full, [System.StringComparison]::OrdinalIgnoreCase)
        })
    if ($booked.Count -eq 0) {
        return [pscustomobject]@{ Ok = $false; Reason = '拒绝：路径未经本轮登记（只认本进程创建并许可的直接根）' }
    }
    return [pscustomobject]@{ Ok = $true; Reason = 'ok' }
}

function Test-TrackedPath {
    <#
      收尾回收器的准入判定：边界复核 + **认完整创建总账**（不限 Kind、不要求许可）。
      它比被测删除器宽在「允许集」，但在边界/祖先/前缀上与它**完全同严**，
      因此不会变成无边界的删除通道。
    #>
    param(
        [Parameter(Mandatory = $true)][string]$Candidate,
        [Parameter(Mandatory = $true)][string]$Root,
        [switch]$AllowTargetReparse
    )
    $bounded = Test-BoundedPath -Candidate $Candidate -Root $Root -AllowTargetReparse:$AllowTargetReparse
    if (-not $bounded.Ok) { return $bounded }

    $full = [System.IO.Path]::GetFullPath($Candidate)
    $tracked = @($script:Ledger | Where-Object {
            [string]::Equals($_.Path, $full, [System.StringComparison]::OrdinalIgnoreCase)
        })
    if ($tracked.Count -eq 0) {
        return [pscustomobject]@{ Ok = $false; Reason = '拒绝：路径不在完整创建总账内（收尾回收器也不碰账外路径）' }
    }
    return [pscustomobject]@{ Ok = $true; Reason = 'ok' }
}

function New-BookedDir {
    <#
      创建并**即刻入账 + 许可**的临时目录。
      先登记意图路径，再创建；创建失败也留在总账里，由 finally 报 BLOCKED。
    #>
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [string]$Note = 'temp dir'
    )
    $full = [System.IO.Path]::GetFullPath($Path)
    $entry = Add-LedgerEntry -Path $full -Kind 'root' -Note $Note -Permit
    try {
        New-Item -ItemType Directory -Path $full -Force -ErrorAction Stop | Out-Null
        $entry.Actual = $true
    }
    catch {
        # 不吞异常：标记为未实际创建，并原样抛出由调用方/账本记录。
        $entry.Actual = $false
        $entry.Note = "$Note（创建失败：$($_.Exception.Message)）"
        throw
    }
    return $full
}

function New-UnpermittedDir {
    <#
      负控专用：创建并**只进总账、不进许可集**的目录。
      被测删除器必须拒绝它（因为不在许可集），但收尾回收器仍能凭总账把它收回，
      因此它既不会漏账，也不会成为无边界删除的借口。
    #>
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [string]$Note = 'unpermitted negative-control dir'
    )
    $full = [System.IO.Path]::GetFullPath($Path)
    $entry = Add-LedgerEntry -Path $full -Kind 'root' -Note $Note   # 注意：不传 -Permit
    try {
        New-Item -ItemType Directory -Path $full -Force -ErrorAction Stop | Out-Null
        $entry.Actual = $true
    }
    catch {
        $entry.Actual = $false
        $entry.Note = "$Note（创建失败：$($_.Exception.Message)）"
        throw
    }
    return $full
}

function Add-Reclaimed {
    # 回收动作唯一记账入口：测试体与 finally 都走这里，保证本轮总量不漏。
    param([long]$Before = 0, [long]$After = 0)
    if ($Before -ge 0) { $script:ReclaimedBefore += $Before }
    if ($After -ge 0) { $script:ReclaimedAfter += $After }
    $script:ReclaimedDeletes++
}

function Get-TreeBytes {
    # 目录树字节数。注意：Measure-Object 对空集合返回的对象**没有 Sum 属性**，
    # StrictMode 下直接取 .Sum 会抛 "The property 'Sum' cannot be found on this
    # object"。必须先接住测量结果对象再判断属性是否存在。
    param([Parameter(Mandatory = $true)][string]$Path)
    $m = Get-ChildItem -LiteralPath $Path -Recurse -Force -ErrorAction SilentlyContinue |
        Measure-Object -Property Length -Sum
    if ($null -ne $m -and $m.PSObject.Properties['Sum']) { return [long]$m.Sum }
    return [long]0
}

function Get-ReparseChildren {
    param([Parameter(Mandatory = $true)][string]$Path)
    return @(Get-ChildItem -LiteralPath $Path -Recurse -Force -ErrorAction SilentlyContinue |
        Where-Object { ($_.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0 })
}

<#
  ===== 被测删除器（system under test）=====
  递归删除前做强制边界复核（许可集 + 边界 + 完整祖先）+ reparse 复核。
  返回 [pscustomobject]@{ Ok; Reason; Before; After }。任何一步不通过都不删。
  成功时通过 Add-Reclaimed 计入本轮总量——因此测试体内删掉的东西不会漏账。
#>
function Remove-LinkGuarded {
    <#
      受控摘链：只摘「许可集登记 + 边界/祖先复核通过」的 reparse 点，且**非递归**。
      绝不用 Remove-Item -Recurse（那会穿透到目标）。
    #>
    param([Parameter(Mandatory = $true)][string]$Path)

    $cleanupRoot = Get-CleanupRoot
    # 摘链：目标自身就是那个链接（reparse 点），必须放行自身、但祖先依旧一级不许是 reparse。
    $chk = Test-BookedRoot -Candidate $Path -Root $cleanupRoot -Kind 'link' -AllowTargetReparse
    if (-not $chk.Ok) {
        return [pscustomobject]@{ Ok = $false; Reason = "摘链拒绝：$($chk.Reason)"; Before = -1; After = -1 }
    }
    $full = [System.IO.Path]::GetFullPath($Path)
    if (-not (Test-Path -LiteralPath $full)) {
        Add-Reclaimed -Before 0 -After 0
        return [pscustomobject]@{ Ok = $true; Reason = '链接已不存在（无需摘除）'; Before = 0; After = 0 }
    }
    try {
        # 非递归摘除：只去掉链接本身，不碰目标内容。
        [System.IO.Directory]::Delete($full, $false)
    }
    catch {
        $occ = @()
        try {
            $item = Get-Item -LiteralPath $full -Force -ErrorAction Stop
            $occ += "属性=$($item.Attributes)"
        }
        catch { $occ += "属性读取失败" }
        return [pscustomobject]@{
            Ok = $false; Before = -1; After = -1
            Reason = "摘链失败：$($_.Exception.Message)（绝对路径=$full；占用=$($occ -join ';')）"
        }
    }
    if (Test-Path -LiteralPath $full) {
        return [pscustomobject]@{ Ok = $false; Reason = "摘链后链接仍存在（绝对路径=$full）"; Before = -1; After = -1 }
    }
    Add-Reclaimed -Before 0 -After 0
    return [pscustomobject]@{ Ok = $true; Reason = 'ok'; Before = 0; After = 0 }
}

function Remove-TempRootGuarded {
    param([Parameter(Mandatory = $true)][string]$Path)

    $root = Get-CleanupRoot
    $chk = Test-BookedRoot -Candidate $Path -Root $root -Kind 'root'
    if (-not $chk.Ok) {
        return [pscustomobject]@{ Ok = $false; Reason = "拒绝：$($chk.Reason)"; Before = -1; After = -1 }
    }
    $full = [System.IO.Path]::GetFullPath($Path)
    if (-not (Test-Path -LiteralPath $full -PathType Container)) {
        Add-Reclaimed -Before 0 -After 0
        return [pscustomobject]@{ Ok = $true; Reason = '目标已不存在（无需删除）'; Before = 0; After = 0 }
    }

    # reparse 复核：根目录与每个子项都不允许是重解析点（防止顺藤摸瓜删到别处）。
    $target = Get-Item -LiteralPath $full -Force
    if (($target.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) {
        return [pscustomobject]@{ Ok = $false; Reason = "拒绝：根目录本身是 reparse 点"; Before = -1; After = -1 }
    }
    $reparseChildren = @(Get-ReparseChildren -Path $full)
    if ($reparseChildren.Count -gt 0) {
        return [pscustomobject]@{ Ok = $false; Reason = "拒绝：目标内含 $($reparseChildren.Count) 个 reparse 子项"; Before = -1; After = -1 }
    }

    # 活跃消费者核验：必须在删除**之前**给出，且不是删完再补写「已核验」。
    $quiescent = Test-TargetQuiescent -Path $full
    if (-not $quiescent.Ok) {
        return [pscustomobject]@{ Ok = $false; Reason = "BLOCKED：$($quiescent.Reason)"; Before = -1; After = -1 }
    }

    $before = Get-TreeBytes -Path $full
    try {
        Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction Stop
    }
    catch {
        return [pscustomobject]@{ Ok = $false; Reason = "删除失败：$($_.Exception.Message)"; Before = $before; After = -1 }
    }
    $after = if (Test-Path -LiteralPath $full) { Get-TreeBytes -Path $full } else { [long]0 }
    if ($after -ne 0 -or (Test-Path -LiteralPath $full)) {
        return [pscustomobject]@{ Ok = $false; Reason = "删除后仍有残留"; Before = $before; After = $after }
    }
    Add-Reclaimed -Before $before -After $after
    return [pscustomobject]@{ Ok = $true; Reason = "ok"; Before = $before; After = $after }
}

<#
  ===== 收尾回收器（test teardown）=====
  与上面的被测删除器**边界、前缀、祖先复核完全同严**（共用 Test-BoundedPath），
  唯一区别在「允许集」：它认完整创建总账，因此负控生成物也能被收回。
  它绝不会成为无边界删除通道——账外路径一律拒绝（见 Test-TrackedPath）。
#>
function Remove-TrackedArtifact {
    param([Parameter(Mandatory = $true)][string]$Path)

    $root = Get-CleanupRoot
    # 目标自身可能是链接（reparse 点）：本函数按 $isReparse 分派，链接一律非递归摘除，
    # 因此放行「目标自身是 reparse」是安全的；祖先链依旧一级都不许是 reparse。
    $chk = Test-TrackedPath -Candidate $Path -Root $root -AllowTargetReparse
    if (-not $chk.Ok) {
        return [pscustomobject]@{ Ok = $false; Reason = "收尾拒绝：$($chk.Reason)"; Before = -1; After = -1 }
    }
    $full = [System.IO.Path]::GetFullPath($Path)
    if (-not (Test-Path -LiteralPath $full)) {
        return [pscustomobject]@{ Ok = $true; Reason = '目标已不存在（无需回收）'; Before = 0; After = 0 }
    }

    $item = Get-Item -LiteralPath $full -Force
    $isReparse = ($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0

    # 活跃消费者核验：删除前完成（本轮同步子进程已结束 + 目标可独占打开）。
    $quiescent = Test-TargetQuiescent -Path $full
    if (-not $quiescent.Ok) {
        return [pscustomobject]@{ Ok = $false; Reason = "BLOCKED：$($quiescent.Reason)"; Before = -1; After = -1 }
    }

    if ($isReparse) {
        # 链接一律非递归摘除，不穿透目标。
        try { [System.IO.Directory]::Delete($full, $false) }
        catch {
            return [pscustomobject]@{ Ok = $false; Reason = "收尾摘链失败：$($_.Exception.Message)（绝对路径=$full）"; Before = -1; After = -1 }
        }
        if (Test-Path -LiteralPath $full) {
            return [pscustomobject]@{ Ok = $false; Reason = "收尾摘链后仍存在（绝对路径=$full）"; Before = -1; After = -1 }
        }
        Add-Reclaimed -Before 0 -After 0
        return [pscustomobject]@{ Ok = $true; Reason = 'ok（链接）'; Before = 0; After = 0 }
    }

    if ($item.PSObject.Properties['PSIsContainer'] -and $item.PSIsContainer) {
        $reparseChildren = @(Get-ReparseChildren -Path $full)
        if ($reparseChildren.Count -gt 0) {
            return [pscustomobject]@{ Ok = $false; Reason = "收尾拒绝：目标内含 $($reparseChildren.Count) 个 reparse 子项"; Before = -1; After = -1 }
        }
        $before = Get-TreeBytes -Path $full
        try { Remove-Item -LiteralPath $full -Recurse -Force -ErrorAction Stop }
        catch {
            return [pscustomobject]@{ Ok = $false; Reason = "收尾删除失败：$($_.Exception.Message)"; Before = $before; After = -1 }
        }
        $after = if (Test-Path -LiteralPath $full) { Get-TreeBytes -Path $full } else { [long]0 }
        if ($after -ne 0 -or (Test-Path -LiteralPath $full)) {
            return [pscustomobject]@{ Ok = $false; Reason = "收尾删除后仍有残留"; Before = $before; After = $after }
        }
        Add-Reclaimed -Before $before -After $after
        return [pscustomobject]@{ Ok = $true; Reason = 'ok'; Before = $before; After = $after }
    }

    # 普通文件（如负控占位文件）：计入长度后删除。
    $fileBytes = [long]$item.Length
    try { Remove-Item -LiteralPath $full -Force -ErrorAction Stop }
    catch {
        return [pscustomobject]@{ Ok = $false; Reason = "收尾删除文件失败：$($_.Exception.Message)"; Before = $fileBytes; After = -1 }
    }
    if (Test-Path -LiteralPath $full) {
        return [pscustomobject]@{ Ok = $false; Reason = "收尾删除文件后仍存在"; Before = $fileBytes; After = $fileBytes }
    }
    Add-Reclaimed -Before $fileBytes -After 0
    return [pscustomobject]@{ Ok = $true; Reason = 'ok（文件）'; Before = $fileBytes; After = 0 }
}

function New-TempRepo {
    param(
        # 方便夹具造「候选 DLL 与其声明哈希一致」的情形：默认给一份固定内容的候选 DLL。
        [string]$CandidateBody = "SYNTHETIC-CANDIDATE-DLL"
    )
    $dir = Join-Path ([System.IO.Path]::GetTempPath()) ("etgm-issue14-" + [Guid]::NewGuid().ToString('N'))
    # 先入账再创建：即便下面建子目录失败，根也已登记，finally 能报 BLOCKED。
    $null = New-BookedDir -Path $dir -Note 'test temp repo root'
    foreach ($sub in @('', 'docs/current', 'src', 'tools', 'build')) {
        New-Item -ItemType Directory -Path (Join-Path $dir $sub) -Force | Out-Null
    }
    if ($CandidateBody) {
        Set-Content -LiteralPath (Join-Path $dir 'build/EtgMultiplayerMod.dll') -Value $CandidateBody -Encoding UTF8
    }
    return $dir
}

function Get-CandidateHash {
    param([Parameter(Mandatory = $true)][string]$Dir)
    return (Get-FileHash -LiteralPath (Join-Path $Dir 'build/EtgMultiplayerMod.dll') -Algorithm SHA256).Hash
}

function New-Sample {
    param([string]$Dir, [string]$Rel = 'src/sample.cs', [string]$Body = "// sample`nline2`nline3")
    $full = Join-Path $Dir ($Rel -replace '/', [System.IO.Path]::DirectorySeparatorChar)
    $parent = Split-Path -Parent $full
    if (-not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
    Set-Content -LiteralPath $full -Value $Body -Encoding UTF8
    return $full
}

$GoodHead = '23dde1d70818ccaa98ef4d8f2dcb44d7ab62c076'
$GoodDll = '0305E2F29D0D5BC2D56F48C287A15E9AF8AE3047823432C82F38023DBF696293'
$GoodNative = '81D7F345754C1ADC5265B95E2FDFB4F950578641B1FA9926EEAA0E9D0FA5D683'

$AllGroups = @(
    'authority-events', 'recovery-namespace', 'clock-and-budget', 'goop-authority',
    'transaction-result', 'lease-aware-visual', 'floor-readiness', 'owned-presentation'
)

<#
  合成一组结构完整的行：八组齐全，每行都是合法形状。
  红控只允许「坏一处」——把要测的那一处单独破坏，其余全部合法。
  这样失败原因必然是我想检的那条，而不是被别的结构问题淹没。
#>
function Rows-For {
    param(
        [string]$RefName = 'src/sample.cs',
        [string]$SrcHash = '<SRC_HASH>',
        [string]$AppliesTo = $GoodHead,
        [string]$Status = 'implemented-offline',
        [string]$GapClass = 'unverified',
        [string]$PointsJson = '',
        [string]$ExtraEvidence = '',
        # 兼容旧调用：headCommit 现在由 New-Matrix 的 -HeadCommit 控制，这里忽略。
        [string]$HeadCommit = ''
    )

    $pointRef = "$RefName`:1"
    if ($PointsJson -eq '') { $PointsJson = "`"$pointRef`"" }

    $srcLine = if ($script:DropSourceHash) { '' } else { "`"sourceHash`": `"$SrcHash`"," }

    $sb = New-Object System.Text.StringBuilder
    $i = 0
    foreach ($g in $AllGroups) {
        $i++
        $sep = if ($i -lt $AllGroups.Count) { ',' } else { '' }
        $null = $sb.Append(@"
    {
      "id": "$g::probe",
      "group": "$g",
      "visible": "探针可见行为",
      "entry": "$RefName`:1",
      "nativeMeta": "none",
      "authority": "$RefName`:1",
      "copy": "$RefName`:1",
      "recovery": "$RefName`:1",
      "presentation": "$RefName`:1",
      "evidence": {
        "points": [$PointsJson],
        $srcLine
        "appliesTo": "$AppliesTo"$ExtraEvidence
      },
      "gapClass": "$GapClass",
      "status": "$Status",
      "productGap": "探针缺口说明"
    }$sep

"@)
    }
    return $sb.ToString()
}

function New-Matrix {
    param(
        [string]$Dir,
        [string]$Name,
        [string]$Rows,
        [string]$HeadCommit = $GoodHead,
        [string]$DllSha = $GoodDll,
        # 候选路径：默认指向合成 repo 里的 build/EtgMultiplayerMod.dll（由 New-TempRepo 造）。
        [string]$CandidatePath = 'build/EtgMultiplayerMod.dll',
        # 省略该参数 => 不输出 candidatePluginPath 字段（用于负控「缺候选路径」）。
        [switch]$OmitCandidatePath,
        # 部署身份：默认不声明；传入绝对路径才输出 deployedPluginPath/Sha256。
        [string]$DeployedPath = '',
        [string]$DeployedSha = '',
        [string[]]$ExtraLines = @()
    )
    $extra = if ($ExtraLines.Count -gt 0) { ($ExtraLines -join ",`n  ") + ",`n  " } else { '' }
    $candLine = if ($OmitCandidatePath) { '' } else { "`"candidatePluginPath`": `"$CandidatePath`",`n    " }
    $depLine = if ($DeployedPath) { "`"deployedPluginPath`": `"$($DeployedPath -replace '\\', '\\\\')`",`n    `"deployedPluginSha256`": `"$DeployedSha`",`n    " } else { '' }
    # 矩阵文档必须是带 ```json 围栏的 markdown（检查器只从围栏里取机读块）。
    # 行尾统一成 LF（本函数的输出契约即 LF；检查器本身对 LF/CRLF/裸 CR 都已兼容，
    # 这里统一只是为了让 fixture 的期望值稳定，不是为了让产品正则能匹配）。
    $body = @"
# 合成红控矩阵 $Name

分母：完整分母未知（denominator: unknown）。

``````json
{
  "schema": "etgm-issue14-acceptance-matrix",
  "denominator": "unknown",
  "sourceIdentity": {
    "headCommit": "$HeadCommit",
    $candLine`"candidatePluginSha256": "$DllSha",
    "candidateAccepted": false,
    $depLine`"lastAcceptedNative": "V47",
    "releaseBundleSha256": "$GoodNative"
  },
  "rows": [
$Rows
  ]
}
``````
"@
    $body = ($body -replace "`r`n", "`n")
    $path = Join-Path $Dir $Name
    [System.IO.File]::WriteAllText($path, $body, (New-Object System.Text.UTF8Encoding($false)))
    return $path
}

# 本轮由本进程启动过的同步子进程台账（删除前要证明它们都已结束）。
$script:SpawnedProcs = New-Object System.Collections.Generic.List[object]

function Invoke-ChildCapture {
    <#
      同步启动一个子进程并捕获输出，**登记 PID**。
      登记的目的：统一收尾/删除前可以证明「本轮同步子进程已结束」，
      而不是删完之后再列一遍系统里所有 pwsh。
    #>
    param([string]$FileName, [string[]]$Arguments)
    $psi = [System.Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = $FileName
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    # 关键：pwsh 被重定向时按**系统 ANSI 代码页**编码输出（本机 CP936），
    # 而本进程的 Console.OutputEncoding 是 UTF-8。不显式对齐就会解出乱码，
    # 于是「原因命中」类断言会假失败（退出码却是对的）。
    $ansi = [System.Text.Encoding]::GetEncoding(
        [System.Globalization.CultureInfo]::CurrentCulture.TextInfo.ANSICodePage)
    $psi.StandardOutputEncoding = $ansi
    $psi.StandardErrorEncoding = $ansi
    foreach ($a in $Arguments) { $psi.ArgumentList.Add($a) | Out-Null }
    $p = $null
    try { $p = [System.Diagnostics.Process]::Start($psi) }
    catch { return [pscustomobject]@{ ExitCode = -1; StdOut = ''; StdErr = "$($_.Exception.Message)"; Pid = -1 } }
    $pid0 = $p.Id
    $so = $p.StandardOutput.ReadToEnd()
    $se = $p.StandardError.ReadToEnd()
    $p.WaitForExit(120000) | Out-Null
    $exited = $p.HasExited
    $code = if ($exited) { $p.ExitCode } else { -1 }
    $script:SpawnedProcs.Add([pscustomobject]@{ Pid = $pid0; Name = $FileName; Exited = $exited }) | Out-Null
    $p.Dispose()
    return [pscustomobject]@{ ExitCode = $code; StdOut = $so; StdErr = $se; Pid = $pid0 }
}

function Test-SpawnedProcsExited {
    # 删除前核验：本轮登记的每个子进程都已结束，且 PID 不再存活。
    $live = @()
    foreach ($sp in $script:SpawnedProcs) {
        if ($sp.Pid -le 0) { continue }
        $alive = $null -ne (Get-Process -Id $sp.Pid -ErrorAction SilentlyContinue)
        if ($alive) { $live += "$($sp.Name)(pid=$($sp.Pid))" }
    }
    if ($live.Count -gt 0) {
        return [pscustomobject]@{ Ok = $false; Reason = "本轮同步子进程仍在运行：$($live -join '、')" }
    }
    return [pscustomobject]@{ Ok = $true; Reason = 'ok' }
}

function Invoke-Audit {
    param(
        [string]$Dir,
        [string]$MatrixPath,
        [string]$IdentityPath,
        [string]$ExpectedHead = $GoodHead,
        # 不传冻结基线，让检查器自己核实（走 git cat-file -e 路径）。
        [switch]$NoExpectedHead,
        # 显式传一个假的/不存在的基线（用于「伪造基线仍拒绝」）。
        [string]$ExplicitHead = ''
    )
    $a = @('-NoProfile', '-File', $AuditScript, '-MatrixPath', $MatrixPath, '-RepoRoot', $Dir, '-AsJson')
    if ($IdentityPath) { $a += @('-WorkspaceIdentityPath', $IdentityPath) }
    if ($ExplicitHead) { $a += @('-ExpectedHead', $ExplicitHead) }
    elseif (-not $NoExpectedHead) { $a += @('-ExpectedHead', $ExpectedHead) }
    $cap = Invoke-ChildCapture -FileName $Pwsh -Arguments $a
    return [pscustomobject]@{ Exit = $cap.ExitCode; Raw = (($cap.StdOut + $cap.StdErr) -join "`n") }
}

function Get-AuditJson {
    param([object]$Result)
    try { return ($Result.Raw | ConvertFrom-Json -Depth 8) } catch { return $null }
}

# 从检查器 JSON 输出里把 failures 数组摘出来逐条打印（排查用，避免贴整段 JSON）。
function Get-FailureLines {
    param([object]$Result)
    $lines = New-Object System.Collections.Generic.List[string]
    $inside = $false
    foreach ($ln in ($Result.Raw -split "`n")) {
        if (-not $inside -and $ln -match '"failures"\s*:\s*\[') { $inside = $true; continue }
        if ($inside) {
            if ($ln -match '^\s*\]') { break }
            $t = $ln.Trim().Trim(',').Trim('"')
            if ($t) { $lines.Add($t) | Out-Null }
        }
    }
    return $lines
}

# 在一个临时目录里建一个最小 git 仓库，用于「受审基线」类用例。
# 返回 $null 表示该环境没有 git（用例应报 SKIP，不伪报通过）。
function New-GitRepo {
    param([string]$Dir)
    $probe = Invoke-GitCleanForTest -RepoRoot $Dir -GitArgs @('init')
    if ($probe.ExitCode -ne 0) { return $null }
    $null = New-Sample -Dir $Dir -Rel 'src/sample.cs'
    $null = Invoke-GitCleanForTest -RepoRoot $Dir -GitArgs @('add', '.')
    $r = Invoke-GitCleanForTest -RepoRoot $Dir -GitArgs @('-c', 'user.email=t@e', '-c', 'user.name=t', 'commit', '-m', 'base')
    if ($r.ExitCode -ne 0) { return $null }
    $h = Invoke-GitCleanForTest -RepoRoot $Dir -GitArgs @('rev-parse', 'HEAD')
    if ($h.ExitCode -ne 0) { return $null }
    return $h.StdOut
}

function Invoke-GitCleanForTest {
    # 与检查器同款：隔离环境，剔除 GIT_CONFIG_* 注入键。
    param([string]$RepoRoot, [string[]]$GitArgs)
    $psi = [System.Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = 'git'
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $psi.ArgumentList.Add('-C') | Out-Null
    $psi.ArgumentList.Add($RepoRoot) | Out-Null
    foreach ($a in $GitArgs) { $psi.ArgumentList.Add($a) | Out-Null }
    $psi.EnvironmentVariables.Clear()
    foreach ($k in [System.Environment]::GetEnvironmentVariables('Process').Keys) {
        $key = [string]$k
        if ($key -like 'GIT_CONFIG_*') { continue }
        $psi.EnvironmentVariables[$key] = [System.Environment]::GetEnvironmentVariable($key, 'Process')
    }
    $psi.EnvironmentVariables['GIT_TERMINAL_PROMPT'] = '0'
    $psi.EnvironmentVariables['GIT_PAGER'] = 'cat'
    $p = $null
    try {
        $p = [System.Diagnostics.Process]::Start($psi)
        $pid0 = $p.Id
        $so = $p.StandardOutput.ReadToEnd()
        $se = $p.StandardError.ReadToEnd()
        $p.WaitForExit(20000) | Out-Null
        $exited = $p.HasExited
        $code = if ($exited) { $p.ExitCode } else { -1 }
        $script:SpawnedProcs.Add([pscustomobject]@{ Pid = $pid0; Name = 'git'; Exited = $exited }) | Out-Null
        $p.Dispose()
        return [pscustomobject]@{ ExitCode = $code; StdOut = $so.Trim(); StdErr = $se.Trim(); Pid = $pid0 }
    }
    catch {
        return [pscustomobject]@{ ExitCode = -1; StdOut = ''; StdErr = "$($_.Exception.Message)"; Pid = -1 }
    }
}

function Assert-Verdict {
    param(
        [string]$Name,
        [object]$Result,
        [int]$WantExit,
        [string]$MustMention = $null
    )
    $ok = ($Result.Exit -eq $WantExit)
    $why = "exit=$($Result.Exit) 期望 $WantExit"
    if ($ok -and $MustMention) {
        $ok = ($Result.Raw -match [regex]::Escape($MustMention))
        if (-not $ok) { $why = "exit 对了但没有命中原因「$MustMention」" }
    }
    if ($ok) {
        $script:Pass++
        Write-Output "RED-OK   $Name  (exit=$($Result.Exit)$(if($MustMention){" 原因命中：$MustMention"}))"
    }
    else {
        $script:Fail++
        $script:Failures.Add("$Name : $why") | Out-Null
        Write-Output "RED-BAD  $Name  -- $why"
        Write-Output ($Result.Raw -split "`n" | Select-Object -First 14 | ForEach-Object { "         $_" })
    }
}

$script:RunFailed = $false
$script:CleanupBlocked = 0
try {

Write-Output "== 审计脚本：$AuditScript"
Write-Output "== 真矩阵  ：$MatrixInRepo"
Write-Output ""

# ============================================================================
# 源位移判定（绿控 A 与负控共用）
# ============================================================================

function Get-IdentityMovement {
    <#
      独立发现「受审快照 vs 现盘」的位移：逐文件实算，不读检查器输出。
      返回 Moved（每项 Path/Expected/Actual）+ Unverifiable（无法核实的原因）。
      受审文件缺失时**不**算作可放行的位移：无法确认结构失败仅来自位移。
    #>
    param([Parameter(Mandatory = $true)][string]$IdentityPath, [Parameter(Mandatory = $true)][string]$Root)
    $moved = @()
    try {
        $doc = Get-Content -LiteralPath $IdentityPath -Raw | ConvertFrom-Json
    }
    catch {
        return [pscustomobject]@{ Moved = @(); Unverifiable = "身份快照无法解析：$($_.Exception.Message)" }
    }
    if ($null -eq $doc -or -not ($doc.PSObject.Properties['files'])) {
        return [pscustomobject]@{ Moved = @(); Unverifiable = '身份快照缺少 files 节点' }
    }
    foreach ($p in $doc.files.PSObject.Properties) {
        $rel = $p.Name
        $fp = Join-Path $Root ($rel -replace '/', '\')
        if (-not (Test-Path -LiteralPath $fp)) {
            return [pscustomobject]@{ Moved = @(); Unverifiable = "受审文件缺失：$rel（无法确认结构失败仅来自身份位移）" }
        }
        $h = (Get-FileHash -LiteralPath $fp -Algorithm SHA256).Hash
        if ($h -ne $p.Value) {
            $moved += [pscustomobject]@{ Path = $rel; Expected = $p.Value; Actual = $h }
        }
    }
    return [pscustomobject]@{ Moved = @($moved); Unverifiable = $null }
}

function Test-SourceMovedVerdict {
    <#
      源位移分支的**严格**判定。只有下列事实**全部**成立才算通过：
        1) 输出非空且可解析（$Json 非 null）；
        2) exit=3 且 structurallyValid=false；
        3) 结构失败集合**恰好等于**已独立发现的位移集合（逐条精确匹配，一条不多一条不少）；
        4) 行数 = 29、组数 = 8（真实矩阵事实未被顺带破坏）；
        5) 验收侧仍是 NON-PASS（acceptancePass=false）。
      任意额外结构错误、无法解析输出、行数/组数变化、验收被刷成 PASS，一律**不**放行——
      「只看到 INVALID 就算源位移」是把任意结构错误洗成绿，本函数专门堵它。
    #>
    param(
        $Moved,
        $Raw,
        $Json,
        $Exit,
        [int]$ExpectedRows = 29,
        [int]$ExpectedGroups = 8
    )
    if ([string]::IsNullOrWhiteSpace($Raw)) {
        return [pscustomobject]@{ Ok = $false; Reason = '输出为空，无法核实结构失败的来源' }
    }
    if ($null -eq $Json) {
        return [pscustomobject]@{ Ok = $false; Reason = '输出无法解析为 JSON，不得当作源位移放行' }
    }
    if ($Exit -ne 3) {
        return [pscustomobject]@{ Ok = $false; Reason = "期望 exit=3，实得 exit=$Exit" }
    }
    if ($Json.structurallyValid -ne $false) {
        return [pscustomobject]@{ Ok = $false; Reason = '期望 structurallyValid=false' }
    }
    if ($Json.acceptancePass -eq $true) {
        return [pscustomobject]@{ Ok = $false; Reason = '验收侧被刷成 PASS，源位移分支不得放行' }
    }
    if ($Json.rowCount -ne $ExpectedRows) {
        return [pscustomobject]@{ Ok = $false; Reason = "行数 $($Json.rowCount) ≠ $ExpectedRows（矩阵事实被顺带破坏）" }
    }
    $grpCount = -1
    if ($null -ne $Json.PSObject.Properties['groups'] -and $null -ne $Json.groups) {
        $grpCount = @($Json.groups.PSObject.Properties).Count
    }
    if ($grpCount -ne $ExpectedGroups) {
        return [pscustomobject]@{ Ok = $false; Reason = "组数 $grpCount ≠ $ExpectedGroups" }
    }

    $want = @()
    foreach ($m in @($Moved)) {
        $want += "身份表与实物不符：$($m.Path) 期望 $($m.Expected) 实际 $($m.Actual)"
    }
    $got = @()
    if ($null -ne $Json.PSObject.Properties['structuralFailures']) { $got = @($Json.structuralFailures) }

    foreach ($w in $want) {
        $hit = $false
        foreach ($g in $got) { if ("$g" -eq $w) { $hit = $true; break } }
        if (-not $hit) {
            return [pscustomobject]@{ Ok = $false; Reason = "结构失败缺少已独立发现的位移条目：$w" }
        }
    }
    if ($got.Count -ne @($want).Count) {
        $extra = @()
        foreach ($g in $got) {
            $isWant = $false
            foreach ($w in $want) { if ("$g" -eq $w) { $isWant = $true; break } }
            if (-not $isWant) { $extra += "$g" }
        }
        return [pscustomobject]@{ Ok = $false; Reason = "结构失败含 $(@($extra).Count) 条**非位移**条目（不得当作源位移放行）：$($extra -join ' | ')" }
    }
    return [pscustomobject]@{ Ok = $true; Reason = "结构失败恰好等于 $(@($want).Count) 条身份不符，且行数/组数/验收侧事实未变" }
}

# ============================================================================
# 0. 绿控 A：真实矩阵预期 NON-PASS（不是缺陷，是纪律）
#    真实矩阵当前 29 行全部 status=implemented-offline / not-started，
#    按「行机制验收仅认 verified-native / verified-live」的合同，
#    它必须：结构 VALID + 引用绑定全绿 + 行机制验收 NON-PASS。
#    这里断言的是「三档分开」：结构侧通过、验收侧不通过。
#    谁要是把它刷成 PASS，说明合同被放松了，本控立刻翻红。
# ============================================================================
Write-Output "-- 0. 绿控 A：真实矩阵预期 NON-PASS（结构 VALID + 验收 NON-PASS）--"
$r0 = Invoke-Audit -Dir $RepoRoot -MatrixPath $MatrixInRepo -IdentityPath $IdentityInRepo
$r0j = $null
try { $r0j = ($r0.Raw | ConvertFrom-Json -Depth 8) } catch { }
$r0StructOk = ($null -ne $r0j) -and ($r0j.structurallyValid -eq $true)
$r0AcceptOk = ($null -ne $r0j) -and ($r0j.acceptancePass -eq $false)
$r0Open = if ($null -ne $r0j -and $r0j.openAcceptanceRows) { @($r0j.openAcceptanceRows).Count } else { -1 }

# 受审快照（tests/fixtures/issue14-audit-source-identity-20261013.json）是否仍与磁盘一致？
# 必须**先分清两类事实**再断言，否则会把「源在审核后被别的 worker 改动」误报成「检查器回归」：
#   A) 身份表与实物不符 ⇒ SOURCE-MOVED：检查器判 INVALID(3) 是**正确**行为；
#   B) 身份表全对上     ⇒ 回到原合同：exit=1 + 结构 VALID + 机制验收 NON-PASS。
# 无论哪一类，都**不**改旧哈希去刷绿。
$r0Move = Get-IdentityMovement -IdentityPath $IdentityInRepo -Root $RepoRoot
$r0Moved = @($r0Move.Moved)

if ($null -ne $r0Move.Unverifiable) {
    $script:Fail++
    $script:Failures.Add("受审身份快照无法核实位移：$($r0Move.Unverifiable)") | Out-Null
    Write-Output "GREEN-BAD 真实矩阵：受审身份快照无法核实位移 -- $($r0Move.Unverifiable)"
}
elseif ($r0Moved.Count -gt 0) {
    # A) 源已变：受审身份表本就该「对不上」。但**不能只看到 INVALID 就放行**——
    #    必须核实结构失败恰好等于已独立发现的位移集合，且矩阵事实（29 行/八组/NON-PASS）未变。
    $r0v = Test-SourceMovedVerdict -Moved $r0Moved -Raw $r0.Raw -Json $r0j -Exit $r0.Exit
    if ($r0v.Ok) {
        $script:Pass++
        Write-Output "GREEN-OK 真实矩阵（受审快照之后源已变）：检查器正确判 INVALID，且结构失败**恰好**是已独立发现的位移"
        Write-Output "         SOURCE-MOVED $($r0Moved.Count) 个受审文件在 2026-10-13 审核后被改动："
        foreach ($m in $r0Moved) { Write-Output "           - $($m.Path)（受审 $($m.Expected.Substring(0,12))… 现盘 $($m.Actual.Substring(0,12))…）" }
        Write-Output "         核实：$($r0v.Reason)"
        Write-Output "         这是源位移，不是检查器回归；旧哈希**不**回改（回改即为刷绿）。"
    }
    else {
        $script:Fail++
        $script:Failures.Add("源已变但判定不成立：$($r0v.Reason)") | Out-Null
        Write-Output "GREEN-BAD 真实矩阵（源已变）判定不成立 -- $($r0v.Reason)"
        Write-Output ($r0.Raw -split "`n" | Select-Object -First 25 | ForEach-Object { "         $_" })
    }
}
elseif ($r0.Exit -eq 1 -and $r0StructOk -and $r0AcceptOk) {
    $script:Pass++
    Write-Output "GREEN-OK 真实矩阵：结构 VALID、引用绑定全绿、行机制验收 NON-PASS（$r0Open 行未闭环）"
}
else {
    $script:Fail++
    $script:Failures.Add("真实矩阵期望 exit=1 且 structurallyValid=true/acceptancePass=false，实得 exit=$($r0.Exit) struct=$r0StructOk accept=$r0AcceptOk") | Out-Null
    Write-Output "GREEN-BAD 真实矩阵 exit=$($r0.Exit) struct=$r0StructOk accept=$r0AcceptOk"
    Write-Output ($r0.Raw -split "`n" | Select-Object -First 25 | ForEach-Object { "         $_" })
}

# ============================================================================
# 0a. 源位移分支的负控与正控：**不许把任意 INVALID 洗成绿**
#     真实矩阵那一侧只可能给出「恰好是位移」的情形，所以额外的负控必须直接
#     打在被判函数上（合成输出），否则永远测不到「额外结构错误」这一类。
# ============================================================================
Write-Output ""
Write-Output "-- 0a. 源位移分支：只认「恰好是已独立发现的位移」，额外结构错误一律拒绝 --"

$smMoved = @([pscustomobject]@{ Path = 'src/sample.cs'; Expected = 'AA'; Actual = 'BB' })

function New-SmJson {
    param([int]$Rows = 29, [bool]$Accept = $false, $Failures = $null)
    if ($null -eq $Failures) { $Failures = @('身份表与实物不符：src/sample.cs 期望 AA 实际 BB') }
    return [pscustomobject]@{
        structurallyValid  = $false
        acceptancePass     = $Accept
        rowCount           = $Rows
        groups             = [pscustomobject]@{
            'authority-events'   = 4; 'recovery-namespace' = 3; 'clock-and-budget' = 2; 'goop-authority' = 4
            'transaction-result' = 3; 'lease-aware-visual' = 3; 'floor-readiness'  = 3; 'owned-presentation' = 7
        }
        structuralFailures = @($Failures)
    }
}

$smCases = @(
    @{ N = 'R22 源位移 + 额外结构错误（损坏矩阵）不得放行'; J = (New-SmJson -Failures @('身份表与实物不符：src/sample.cs 期望 AA 实际 BB', '矩阵缺少 ```json 机读块')); Raw = '{"x":1}'; Exit = 3; Want = $false; Must = '非位移' },
    @{ N = 'R23 源位移 + 输出无法解析（JSON=null）不得放行'; J = $null; Raw = 'not-json-at-all'; Exit = 3; Want = $false; Must = 'JSON' },
    @{ N = 'R23b 源位移 + 输出为空不得放行'; J = (New-SmJson); Raw = ''; Exit = 3; Want = $false; Must = '空' },
    @{ N = 'R24 源位移 + 行数被改（29→28）不得放行'; J = (New-SmJson -Rows 28); Raw = '{"x":1}'; Exit = 3; Want = $false; Must = '行数' },
    @{ N = 'R25 源位移 + 验收侧被刷成 PASS 不得放行'; J = (New-SmJson -Accept $true); Raw = '{"x":1}'; Exit = 3; Want = $false; Must = '刷成' },
    @{ N = 'R22b 源位移且结构失败恰好等于位移 → 放行（正控，证明该合同可满足）'; J = (New-SmJson); Raw = '{"x":1}'; Exit = 3; Want = $true; Must = '' }
)

foreach ($c in $smCases) {
    $v = Test-SourceMovedVerdict -Moved $smMoved -Raw $c.Raw -Json $c.J -Exit $c.Exit
    $reasonHit = ($c.Must -eq '') -or ("$($v.Reason)" -like "*$($c.Must)*")
    if (($v.Ok -eq $c.Want) -and $reasonHit) {
        $script:Pass++
        Write-Output "RED-OK   $($c.N)  (Ok=$($v.Ok))"
    }
    else {
        $script:Fail++
        $script:Failures.Add("$($c.N)：Ok=$($v.Ok)（期望 $($c.Want)）原因=$($v.Reason)") | Out-Null
        Write-Output "RED-BAD  $($c.N) -- Ok=$($v.Ok)（期望 $($c.Want)）原因=$($v.Reason)"
    }
}

# ============================================================================
# 0b. 绿控 B：合成「完整证据合同」必须 PASS（证明合同是可满足的）
#     这是与真实矩阵**完全不同**的输入：一份专门的合成矩阵，八组每行都
#     status=verified-native、gapClass=unverified，且每行都带
#     evidence.nativePoint + nativeArtifactSha256（哈希绑定到合成实物），
#     evidence.sourceHash 绑定到合成主证据文件，appliesTo 绑定到冻结提交，
#     并由合成身份表覆盖非主证据点。
#     若本合同不可满足，本控会永远翻红——这正是要防的「永假门禁」。
# ============================================================================
Write-Output ""
Write-Output "-- 0b. 绿控 B：合成完整证据合同必须 PASS（证明合同可满足）--"

function New-GoldenRepo {
    # 与真实矩阵无关的独立合成仓库：主证据文件 + 原生实物文件 + 冻结提交
    # + 候选插件实物（candidatePluginSha256 必须能对到实际 DLL）。
    $dir = New-TempRepo
    $null = New-Sample -Dir $dir -Rel 'src/primary.cs' -Body "// golden primary`nline2"
    $null = New-Sample -Dir $dir -Rel 'src/secondary.cs' -Body "// golden secondary"
    $null = New-Sample -Dir $dir -Rel 'src/native-artifact.bin' -Body "GOLDEN-NATIVE-ARTIFACT"
    New-Item -ItemType Directory -Path (Join-Path $dir 'build') -Force | Out-Null
    $null = New-Sample -Dir $dir -Rel 'build/EtgMultiplayerMod.dll' -Body "GOLDEN-PLUGIN-BINARY"
    return $dir
}

$dg = New-GoldenRepo
$primaryHash = (Get-FileHash -LiteralPath (Join-Path $dg 'src/primary.cs') -Algorithm SHA256).Hash
$secondaryHash = (Get-FileHash -LiteralPath (Join-Path $dg 'src/secondary.cs') -Algorithm SHA256).Hash
$artifactHash = (Get-FileHash -LiteralPath (Join-Path $dg 'src/native-artifact.bin') -Algorithm SHA256).Hash
$goldenDllHash = (Get-FileHash -LiteralPath (Join-Path $dg 'build/EtgMultiplayerMod.dll') -Algorithm SHA256).Hash

# 八组齐全、每行都闭环（verified-native + unverified + 完整原生证据）。
# 新契约：多证据点必须显式声明 primaryEvidencePath（且它必须是 points 之一），
# sourceHash 绑定主证据实物；其余证据点由合成身份表逐个背书。
# 这是与真实矩阵**完全不同**的输入：真实矩阵 29 行全部未闭环，本合成矩阵 8 行全部闭环。
$goldenRows = Rows-For -RefName 'src/primary.cs' -SrcHash $primaryHash `
    -Status 'verified-native' -GapClass 'unverified' `
    -PointsJson "`"src/primary.cs:1`", `"src/secondary.cs:1`"" `
    -ExtraEvidence (",`n        `"primaryEvidencePath`": `"src/primary.cs`",`n        `"nativePoint`": `"src/primary.cs:1`",`n        `"nativeArtifactSha256`": `"$artifactHash`",`n        `"nativeArtifactPath`": `"src/native-artifact.bin`"")
$gm = New-Matrix -Dir $dg -Name 'golden.md' -Rows $goldenRows -DllSha $goldenDllHash
# 合成身份表覆盖全部证据点（primary + secondary），使多证据点模式逐个绑定实物。
$gid = [ordered]@{ files = [ordered]@{
        'src/primary.cs'   = $primaryHash
        'src/secondary.cs' = $secondaryHash
    } } | ConvertTo-Json -Depth 5
$gidPath = Join-Path $dg 'identity.json'
[System.IO.File]::WriteAllText($gidPath, $gid, (New-Object System.Text.UTF8Encoding($false)))

$rg = Invoke-Audit -Dir $dg -MatrixPath $gm -IdentityPath $gidPath
$rgj = $null
try { $rgj = ($rg.Raw | ConvertFrom-Json -Depth 8) } catch { }
$rgStructOk = ($null -ne $rgj) -and ($rgj.structurallyValid -eq $true)
$rgAcceptOk = ($null -ne $rgj) -and ($rgj.acceptancePass -eq $true)
$rgClosed = if ($null -ne $rgj -and $rgj.closedAcceptanceRows) { @($rgj.closedAcceptanceRows).Count } else { -1 }
if ($rg.Exit -eq 0 -and $rgStructOk -and $rgAcceptOk) {
    $script:Pass++
    Write-Output "GREEN-OK 合成完整证据合同 PASS（$rgClosed 行闭环；结构+绑定+行验收三档同时通过）"
}
else {
    $script:Fail++
    $script:Failures.Add("合成完整证据合同应当 PASS，实得 exit=$($rg.Exit) struct=$rgStructOk accept=$rgAcceptOk") | Out-Null
    Write-Output "GREEN-BAD 合成完整证据合同 exit=$($rg.Exit) struct=$rgStructOk accept=$rgAcceptOk"
    # 摘要化打印：只关心 failures 数组内容，避免被 JSON 头部淹没。
    $failLines = @()
    $inFail = $false
    foreach ($ln in ($rg.Raw -split "`n")) {
        if ($ln -match '"failures"\s*:\s*\[') { $inFail = $true; continue }
        if ($inFail) {
            if ($ln -match '^\s*\]') { break }
            $failLines += $ln.Trim()
        }
    }
    Write-Output "         failures = $($failLines -join ' | ')"
}

Write-Output ""
Write-Output "-- 1. 红控：伪造哈希必须对实物校验 --"

# R1: 候选 DLL 哈希格式合法但非候选实物（矩阵其余部分全部合法）
$d = New-TempRepo
$null = New-Sample -Dir $d
$srcHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
$rows = Rows-For -SrcHash $srcHash
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows -DllSha ('DEADBEEF' + ('0' * 56))
Assert-Verdict -Name 'R1 伪造合法格式 candidatePluginSha256' -Result (Invoke-Audit -Dir $d -MatrixPath $m) -WantExit 1 -MustMention '候选实物'

# R1b（新契约）：候选路径必须显式声明；缺 candidatePluginPath 必须结构无效。
$d = New-TempRepo
$null = New-Sample -Dir $d
$srcHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
$rows = Rows-For -SrcHash $srcHash
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows -OmitCandidatePath
Assert-Verdict -Name 'R1b 缺 candidatePluginPath 必须结构无效' `
    -Result (Invoke-Audit -Dir $d -MatrixPath $m) -WantExit 3 -MustMention 'candidatePluginPath'

# R1c（新契约）：候选与部署解析到同一物理文件 —— 两件产物不许互相顶替。
$d = New-TempRepo
$null = New-Sample -Dir $d
$srcHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
$rows = Rows-For -SrcHash $srcHash
$dllHash = Get-CandidateHash -Dir $d
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows `
    -DeployedPath (Join-Path $d 'build/EtgMultiplayerMod.dll') -DeployedSha $dllHash
Assert-Verdict -Name 'R1c 候选与部署指同一文件必须拒绝' `
    -Result (Invoke-Audit -Dir $d -MatrixPath $m) -WantExit 1 -MustMention '不许互相顶替'

# R2: evidence.sourceHash 格式合法但非实物
$d = New-TempRepo
$null = New-Sample -Dir $d
$rows = Rows-For -SrcHash ('BADC0FFE' + ('0' * 56))
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows
Assert-Verdict -Name 'R2 伪造合法格式 evidence.sourceHash' -Result (Invoke-Audit -Dir $d -MatrixPath $m) -WantExit 1 -MustMention '实物不符'

# R3: appliesTo 指向别的提交
$d = New-TempRepo
$null = New-Sample -Dir $d
$srcHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
$rows = Rows-For -SrcHash $srcHash -AppliesTo ('f' * 40)
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows
Assert-Verdict -Name 'R3 evidence.appliesTo 错提交' -Result (Invoke-Audit -Dir $d -MatrixPath $m) -WantExit 1 -MustMention 'appliesTo'

# R4: 指错源码（哈希是对的，但那个哈希属于 sample.cs，而证据点指向 other.cs）
$d = New-TempRepo
$null = New-Sample -Dir $d
$null = New-Sample -Dir $d -Rel 'src/other.cs' -Body "// other"
$srcHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
$rows = Rows-For -RefName 'src/other.cs' -SrcHash $srcHash
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows
Assert-Verdict -Name 'R4 指错源码（哈希对但文件错）' -Result (Invoke-Audit -Dir $d -MatrixPath $m) -WantExit 1 -MustMention '实物不符'

# R5: 外部 identity 表伪造 hash，且矩阵 evidence 没有对应该文件
$d = New-TempRepo
$null = New-Sample -Dir $d
$srcHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
$rows = Rows-For -SrcHash $srcHash
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows
$id = Join-Path $d 'identity.json'
Set-Content -LiteralPath $id -Value ('{ "files": { "src/sample.cs": "' + ('A' * 64) + '" } }') -Encoding UTF8
Assert-Verdict -Name 'R5 identity 表伪造 hash' -Result (Invoke-Audit -Dir $d -MatrixPath $m -IdentityPath $id) -WantExit 3 -MustMention '身份表与实物不符'

Write-Output ""
Write-Output "-- 2. 红控：缺证据不得算通过 --"

# R6: points 全是 unknown —— 八组齐全、格式全合法，就是没证据
$d = New-TempRepo
$null = New-Sample -Dir $d
$rows = Rows-For -PointsJson '"unknown"' -SrcHash $GoodNative
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows
Assert-Verdict -Name 'R6 points=[unknown] 不得算通过' -Result (Invoke-Audit -Dir $d -MatrixPath $m) -WantExit 1 -MustMention '没有可验证的证据点'

# R7: 退役输入 claim verified-native
$d = New-TempRepo
$null = New-Sample -Dir $d
$srcHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
$rows = Rows-For -SrcHash $srcHash -GapClass 'input-retired' -Status 'verified-native' `
    -ExtraEvidence (",`n        `"nativePoint`": `"src/sample.cs:1`",`n        `"nativeArtifactSha256`": `"$srcHash`"")
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows
Assert-Verdict -Name 'R7 input-retired 标 verified-native' -Result (Invoke-Audit -Dir $d -MatrixPath $m) -WantExit 1 -MustMention 'input-retired'

# R7b: 未退役但声称 verified-native 却没有原生证据字段
$d = New-TempRepo
$null = New-Sample -Dir $d
$srcHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
$rows = Rows-For -SrcHash $srcHash -Status 'verified-native'
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows
Assert-Verdict -Name 'R7b verified-native 缺原生证据字段' -Result (Invoke-Audit -Dir $d -MatrixPath $m) -WantExit 1 -MustMention 'nativePoint'

# R8: 缺 requiredField（无 productGap）不得崩，必须稳定 INVALID(3)
$d = New-TempRepo
$null = New-Sample -Dir $d
$rows = (Rows-For -SrcHash $GoodNative) -replace '\s*"productGap": "探针缺口说明",?', ''
$rows = $rows -replace ',\s*\n\s*\}', "`n    }"
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows
Assert-Verdict -Name 'R8 缺字段不得崩（StrictMode）' -Result (Invoke-Audit -Dir $d -MatrixPath $m) -WantExit 3 -MustMention '缺字段'

# R9: 越界读取 ../ 之外的私有文件
$d = New-TempRepo
$null = New-Sample -Dir $d
# R9: 相对路径越界必须拒绝。
# 合成越界文件放进**独立且事前登记**的夹具根（仍在被测 repo 之外），
# 不再直接在 Temp 里裸写裸删——那样未进总账，异常时残留与容量都漏账。
$r9Root = New-BookedDir -Path (Join-Path (Get-CleanupRoot) ($script:TempPrefix + 'r9-escape-' + [Guid]::NewGuid().ToString('N'))) -Note 'R9 越界目标夹具根（事前登记）'
$secretName = "etgm-secret-" + [Guid]::NewGuid().ToString('N') + ".txt"
$secret = Join-Path $r9Root $secretName
Set-Content -LiteralPath $secret -Value "SECRET" -Encoding UTF8
# JSON 里必须用正斜杠，反斜杠会被当转义符
$rel = "../$(Split-Path -Leaf $r9Root)/$secretName"
$rows = Rows-For -RefName $rel -SrcHash ('D' * 64)
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows
$r9 = Invoke-Audit -Dir $d -MatrixPath $m
Assert-Verdict -Name 'R9 相对路径越界必须拒绝' -Result $r9 -WantExit 3 -MustMention '越界'

# R10: evidence 缺 sourceHash（只写文件存在）
$d = New-TempRepo
$null = New-Sample -Dir $d
$script:DropSourceHash = $true
$rows = Rows-For
$script:DropSourceHash = $false
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows
Assert-Verdict -Name 'R10 evidence 缺 sourceHash' -Result (Invoke-Audit -Dir $d -MatrixPath $m) -WantExit 1 -MustMention 'sourceHash'

Write-Output ""
Write-Output "-- 3. 红控：实物绑定 / 不许自比 / 不许 OR --"

# R11: headCommit 自比 —— 矩阵声明一个伪造的 40hex commit，appliesTo 也跟着伪造。
#      以前「声明跟声明自己比」会过；现在必须对权威源身份（-ExpectedHead / Git HEAD）
#      核对，所以权威给真提交、矩阵写假提交 → 必须翻车且理由命中 headCommit。
$d = New-TempRepo
$null = New-Sample -Dir $d
$srcHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
$fakeHead = '0badc0de' * 5
$rows = Rows-For -SrcHash $srcHash -AppliesTo $fakeHead
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows -HeadCommit $fakeHead
Assert-Verdict -Name 'R11 伪造 headCommit 必须对权威源身份核对（不许自比）' `
    -Result (Invoke-Audit -Dir $d -MatrixPath $m -ExpectedHead $GoodHead) -WantExit 3 -MustMention 'headCommit'

# R11b: 完全没有任何权威源身份（无 -ExpectedHead 且无 .git）时，
#      headCommit 无法核对 → 结构无效，禁止放行。
$d = New-TempRepo
$null = New-Sample -Dir $d
$srcHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
$rows = Rows-For -SrcHash $srcHash
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows
Assert-Verdict -Name 'R11b 无法核实 headCommit 必须 NON-PASS（不许自比）' `
    -Result (Invoke-Audit -Dir $d -MatrixPath $m -NoExpectedHead) -WantExit 3 -MustMention '无法核实'

# R12: evidence.appliesTo 与权威源身份不一致（矩阵内部自相矛盾）
$d = New-TempRepo
$null = New-Sample -Dir $d
$srcHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
$rows = Rows-For -SrcHash $srcHash -AppliesTo ('1' * 40)
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows
Assert-Verdict -Name 'R12 appliesTo 与权威源身份不一致' `
    -Result (Invoke-Audit -Dir $d -MatrixPath $m) -WantExit 1 -MustMention 'appliesTo'

# R13: 无 identity 表 + 伪造 nativeArtifactSha256 —— 原先 identityFiles.Count=0
#      时整段跳过实物检查；现在必须精确绑定本行原生文件，缺实际对象即 NON-PASS。
$d = New-TempRepo
$null = New-Sample -Dir $d
$srcHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
$rows = Rows-For -SrcHash $srcHash -Status 'verified-native' `
    -ExtraEvidence (",`n        `"nativePoint`": `"src/sample.cs:1`",`n        `"nativeArtifactSha256`": `"$(('F' * 64))`",`n        `"nativeArtifactPath`": `"src/artifact.bin`"")
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows
Assert-Verdict -Name 'R13 无 identity 时伪造 nativeArtifactSha256' `
    -Result (Invoke-Audit -Dir $d -MatrixPath $m) -WantExit 1 -MustMention 'native'

# R14: identity 表里有两个文件，nativeArtifactSha256 匹配的是「别的文件」的哈希。
#      原先 Values 任一匹配就绿；现在要求 nativeArtifactPath 指向的原生实物哈希一致。
$d = New-TempRepo
$null = New-Sample -Dir $d
$null = New-Sample -Dir $d -Rel 'src/artifact.bin' -Body "ARTIFACT"
$null = New-Sample -Dir $d -Rel 'src/other.bin' -Body "OTHER"
$srcHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
$otherHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/other.bin') -Algorithm SHA256).Hash
# 声明的是 other.bin 的哈希，却把 nativeArtifactPath 指向 artifact.bin → 必须翻车
$rows = Rows-For -SrcHash $srcHash -Status 'verified-native' `
    -ExtraEvidence (",`n        `"nativePoint`": `"src/sample.cs:1`",`n        `"nativeArtifactSha256`": `"$otherHash`",`n        `"nativeArtifactPath`": `"src/artifact.bin`"")
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows
Assert-Verdict -Name 'R14 nativeArtifactSha256 必须绑定本行声明的原生实物' `
    -Result (Invoke-Audit -Dir $d -MatrixPath $m) -WantExit 1 -MustMention 'nativeArtifactSha256'

# R14b: 正向 —— nativeArtifactPath 指向的实物哈希确实等于声明值，其余全合法 → PASS
#       注意 gapClass 必须是 unverified（$NativeEvidenceAllowed 只允许它配 verified-native）；
#       合成 repo 还要有候选插件实物，candidatePluginSha256 才能对到实际 DLL。
$d = New-TempRepo
$null = New-Sample -Dir $d
$null = New-Sample -Dir $d -Rel 'src/artifact.bin' -Body "ARTIFACT"
New-Item -ItemType Directory -Path (Join-Path $d 'build') -Force | Out-Null
$null = New-Sample -Dir $d -Rel 'build/EtgMultiplayerMod.dll' -Body "R14B-PLUGIN-BINARY"
$srcHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
$artHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/artifact.bin') -Algorithm SHA256).Hash
$dllHash = (Get-FileHash -LiteralPath (Join-Path $d 'build/EtgMultiplayerMod.dll') -Algorithm SHA256).Hash
$rows = Rows-For -SrcHash $srcHash -Status 'verified-native' -GapClass 'unverified' `
    -ExtraEvidence (",`n        `"nativePoint`": `"src/sample.cs:1`",`n        `"nativeArtifactSha256`": `"$artHash`",`n        `"nativeArtifactPath`": `"src/artifact.bin`"")
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows -DllSha $dllHash
Assert-Verdict -Name 'R14b nativeArtifactPath 与实物一致才算 PASS' `
    -Result (Invoke-Audit -Dir $d -MatrixPath $m) -WantExit 0

# R15: 多证据点却没有 primaryEvidencePath —— 此时 sourceHash 谁都不比，
#      退化成被忽略的假声明，必须显式失败（新契约）。
$d = New-TempRepo
$null = New-Sample -Dir $d
$null = New-Sample -Dir $d -Rel 'src/stale.cs' -Body "// STALE VERSION"
$good = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
$rows = Rows-For -SrcHash $good `
    -PointsJson "`"src/sample.cs:1`", `"src/stale.cs:1`""
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows
Assert-Verdict -Name 'R15 多证据点无 primaryEvidencePath 必须拒绝（不许假声明混过）' `
    -Result (Invoke-Audit -Dir $d -MatrixPath $m) -WantExit 1 -MustMention 'primaryEvidencePath'

# R16: 有 primaryEvidencePath，但 sourceHash 是 64 位**全错**——它必须参与比对并翻车，
#      不许当被忽略的假声明混过去（新契约）。
$d = New-TempRepo
$null = New-Sample -Dir $d
$null = New-Sample -Dir $d -Rel 'src/second.cs' -Body "// second"
$secondHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/second.cs') -Algorithm SHA256).Hash
$rows = Rows-For -SrcHash ('AB' * 32) `
    -PointsJson "`"src/sample.cs:1`", `"src/second.cs:1`"" `
    -ExtraEvidence (",`n        `"primaryEvidencePath`": `"src/sample.cs`"")
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows
Assert-Verdict -Name 'R16 sourceHash 全错且声明了 primary 必须翻车' `
    -Result (Invoke-Audit -Dir $d -MatrixPath $m) -WantExit 1 -MustMention 'sourceHash'

# R16b: primaryEvidencePath 不在 points 之内 —— 指向无关文件也不许（新契约）。
$d = New-TempRepo
$null = New-Sample -Dir $d
$null = New-Sample -Dir $d -Rel 'src/other.cs' -Body "// unrelated"
$srcHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
$rows = Rows-For -SrcHash $srcHash `
    -ExtraEvidence (",`n        `"primaryEvidencePath`": `"src/other.cs`"")
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows
Assert-Verdict -Name 'R16b primaryEvidencePath 不在 points 内必须拒绝' `
    -Result (Invoke-Audit -Dir $d -MatrixPath $m) -WantExit 1 -MustMention 'points'

# R17: nativePoint 写成 none/unknown —— 原生证据点不许用未知值充数（新契约）。
#      与独立 nativeArtifactPath 是两码事：证据点必须真实可解析。
$d = New-TempRepo
$null = New-Sample -Dir $d
$null = New-Sample -Dir $d -Rel 'src/artifact.bin' -Body "ARTIFACT"
$srcHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
$artHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/artifact.bin') -Algorithm SHA256).Hash
$rows = Rows-For -SrcHash $srcHash -Status 'verified-native' -GapClass 'unverified' `
    -ExtraEvidence (",`n        `"nativePoint`": `"unknown`",`n        `"nativeArtifactSha256`": `"$artHash`",`n        `"nativeArtifactPath`": `"src/artifact.bin`"")
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows
Assert-Verdict -Name 'R17 nativePoint 写 unknown 必须拒绝' `
    -Result (Invoke-Audit -Dir $d -MatrixPath $m) -WantExit 3 -MustMention 'nativePoint'

# ============================================================================
# 3b. 受审源基线的语义拆分（新契约）
#     headCommit = 受审源基线（不要求等于执行时 HEAD）；
#     提交只新增矩阵/测试自身 → 基线仍成立，不得因此判失败；
#     真实源输入变更 → 必须拒绝；伪造基线 → 必须拒绝。
# ============================================================================
Write-Output ""
Write-Output "-- 3b. 受审源基线与执行时 HEAD 的语义拆分 --"

# R18: 冻结基线 + 执行时 HEAD 已推进（提交只新增矩阵/测试自身）
#      期望：合法核验通过（不能要求 headCommit == 当前 HEAD）。
$d = New-TempRepo
$baseHead = New-GitRepo -Dir $d
if ($null -eq $baseHead) {
    Write-Output "RED-SKIP R18 本环境无可用 git（无法构造真实提交，不伪报通过）"
    Write-Output "RED-SKIP R19 本环境无可用 git"
    Write-Output "RED-SKIP R20 本环境无可用 git"
}
else {
    # 在基线之后，追加一次「只新增矩阵/测试自身」的提交 → HEAD 推进。
    $null = New-Sample -Dir $d -Rel 'docs/current/issue14-sync-acceptance-matrix-probe.md' -Body "probe"
    $null = Invoke-GitCleanForTest -RepoRoot $d -GitArgs @('add', '.')
    $null = Invoke-GitCleanForTest -RepoRoot $d -GitArgs @('-c', 'user.email=t@e', '-c', 'user.name=t', 'commit', '-m', 'matrix only')
    $headNow = (Invoke-GitCleanForTest -RepoRoot $d -GitArgs @('rev-parse', 'HEAD')).StdOut

    $srcHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
    $rows = Rows-For -SrcHash $srcHash -Status 'verified-native' -GapClass 'unverified' `
        -AppliesTo $baseHead -HeadCommit $baseHead `
        -ExtraEvidence (",`n        `"nativePoint`": `"src/sample.cs:1`",`n        `"nativeArtifactSha256`": `"$srcHash`",`n        `"nativeArtifactPath`": `"src/sample.cs`"")
    $m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows -HeadCommit $baseHead -DllSha (Get-CandidateHash -Dir $d)
    $r18 = Invoke-Audit -Dir $d -MatrixPath $m -ExplicitHead $baseHead
    $j18 = Get-AuditJson -Result $r18
    $r18Ok = ($r18.Exit -eq 0) -and ($null -ne $j18) -and ($j18.reviewedBaseline -eq $baseHead) -and
    ($j18.runtimeHead -eq $headNow) -and ($j18.matrixBehindHead -eq $true)
    if ($r18Ok) {
        $script:Pass++
        Write-Output "RED-OK   R18 提交仅新增矩阵/测试后，受审基线仍成立（基线=$($baseHead.Substring(0,8)) HEAD=$($headNow.Substring(0,8)) behind=true）"
    }
    else {
        $script:Fail++
        $script:Failures.Add("R18 期望 exit=0 且 reviewedBaseline=基线、runtimeHead=已推进 HEAD、matrixBehindHead=true，实得 exit=$($r18.Exit)") | Out-Null
        Write-Output "RED-BAD  R18 受审基线与执行时 HEAD 拆分失效  -- exit=$($r18.Exit) 期望 0"
        Write-Output "         reviewedBaseline=$(if($j18){$j18.reviewedBaseline}else{'<解析失败>'}) runtimeHead=$(if($j18){$j18.runtimeHead}else{'<解析失败>'}) behind=$(if($j18){$j18.matrixBehindHead}else{'<解析失败>'})"
        foreach ($fl in (Get-FailureLines -Result $r18)) { Write-Output "         FAIL: $fl" }
    }

    # R19: 真实源输入变更 —— 基线之后 src/sample.cs 被改动，证据哈希对不上实物。
    $null = New-Sample -Dir $d -Rel 'src/sample.cs' -Body "// CHANGED SOURCE`nline2`nline3"
    $rows19 = Rows-For -SrcHash $srcHash -Status 'verified-native' -GapClass 'unverified' `
        -AppliesTo $baseHead `
        -ExtraEvidence (",`n        `"nativePoint`": `"src/sample.cs:1`",`n        `"nativeArtifactSha256`": `"$srcHash`",`n        `"nativeArtifactPath`": `"src/sample.cs`"")
    $m19 = New-Matrix -Dir $d -Name 'm19.md' -Rows $rows19 -HeadCommit $baseHead
    Assert-Verdict -Name 'R19 真实源输入变更后证据哈希必须失配' `
        -Result (Invoke-Audit -Dir $d -MatrixPath $m19 -ExplicitHead $baseHead) -WantExit 1 -MustMention '实物不符'

    # R20: 伪造基线 —— 声明一个 40hex 但仓库里不存在的提交，且不做冻结。
    $fakeBase = 'f' * 40
    $rows20 = Rows-For -SrcHash $srcHash -Status 'verified-native' -GapClass 'unverified' -AppliesTo $fakeBase
    $m20 = New-Matrix -Dir $d -Name 'm20.md' -Rows $rows20 -HeadCommit $fakeBase
    Assert-Verdict -Name 'R20 伪造受审基线（仓库不存在、未冻结）必须拒绝' `
        -Result (Invoke-Audit -Dir $d -MatrixPath $m20 -NoExpectedHead) -WantExit 3 -MustMention '无法核实'
}

# ============================================================================
# 3b. 待调查状态合同：needs-investigation 必须「可满足但不闭环」
#     这一档是给「原先写的是否定性结论、但未经机制链查证」的行用的。
#     它必须：结构上合法（exit 1 而不是 3），且绝不算已验收（exit 不为 0）。
#     两种 gapClass 各测一遍，证明它是与缺口类型正交的状态，而不是只有
#     某一个 gapClass 能用的特例。
# ============================================================================
Write-Output ""
Write-Output "-- 3b. 红控：needs-investigation 可满足但永不闭环 --"

# R21: implementation-missing + needs-investigation → 结构合法、机制验收 NON-PASS
$d = New-TempRepo
$null = New-Sample -Dir $d
$srcHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
$rows = Rows-For -SrcHash $srcHash -GapClass 'implementation-missing' -Status 'needs-investigation'
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows -DllSha (Get-CandidateHash -Dir $d)
$r21 = Invoke-Audit -Dir $d -MatrixPath $m
$j21 = Get-AuditJson -Result $r21
$r21StructOk = ($null -ne $j21) -and ($j21.structurallyValid -eq $true)
$r21Open = if ($null -ne $j21 -and $j21.openAcceptanceRows) { @($j21.openAcceptanceRows).Count } else { -1 }
if ($r21.Exit -eq 1 -and $r21StructOk -and $r21Open -eq 8) {
    $script:Pass++
    Write-Output "RED-OK   R21 needs-investigation 结构合法且 8/8 行计入未闭环  (exit=1 结构 VALID)"
}
else {
    $script:Fail++
    $script:Failures.Add("R21 期望 exit=1 且 struct=true 且 8 行未闭环，实得 exit=$($r21.Exit) struct=$r21StructOk open=$r21Open") | Out-Null
    Write-Output "RED-BAD  R21 needs-investigation 合同不对  -- exit=$($r21.Exit) struct=$r21StructOk open=$r21Open"
    foreach ($fl in (Get-FailureLines -Result $r21)) { Write-Output "         FAIL: $fl" }
}

# R21b: unverified + needs-investigation → 同样结构合法且不闭环
$d = New-TempRepo
$null = New-Sample -Dir $d
$srcHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
$rows = Rows-For -SrcHash $srcHash -GapClass 'unverified' -Status 'needs-investigation'
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows -DllSha (Get-CandidateHash -Dir $d)
$r21b = Invoke-Audit -Dir $d -MatrixPath $m
$j21b = Get-AuditJson -Result $r21b
$r21bStructOk = ($null -ne $j21b) -and ($j21b.structurallyValid -eq $true)
$r21bClosed = -1
if ($null -ne $j21b -and $j21b.PSObject.Properties['closedAcceptanceRows']) {
    $r21bClosed = @($j21b.closedAcceptanceRows).Count
}
if ($r21b.Exit -eq 1 -and $r21bStructOk -and $r21bClosed -eq 0) {
    $script:Pass++
    Write-Output "RED-OK   R21b unverified+needs-investigation 不计入闭环  (exit=1 closed=0)"
}
else {
    $script:Fail++
    $script:Failures.Add("R21b 期望 exit=1 且 struct=true 且 closed=0，实得 exit=$($r21b.Exit) struct=$r21bStructOk closed=$r21bClosed") | Out-Null
    Write-Output "RED-BAD  R21b needs-investigation 被误算闭环  -- exit=$($r21b.Exit) struct=$r21bStructOk closed=$r21bClosed"
    foreach ($fl in (Get-FailureLines -Result $r21b)) { Write-Output "         FAIL: $fl" }
}

# R21c: 非法 status 仍必须结构失败（证明不是把状态集放宽成什么都收）
$d = New-TempRepo
$null = New-Sample -Dir $d
$srcHash = (Get-FileHash -LiteralPath (Join-Path $d 'src/sample.cs') -Algorithm SHA256).Hash
$rows = Rows-For -SrcHash $srcHash -GapClass 'unverified' -Status 'probably-fine'
$m = New-Matrix -Dir $d -Name 'm.md' -Rows $rows -DllSha (Get-CandidateHash -Dir $d)
Assert-Verdict -Name 'R21c 自造 status 必须结构失败' `
    -Result (Invoke-Audit -Dir $d -MatrixPath $m) -WantExit 3 -MustMention 'status 非法'

# ============================================================================
# 4. 删除守卫自证：边界复核不许软，越界/错前缀/reparse 一律拒绝
#    只证明「删对了」不够，必须证明「该拒的真拒」。
# ============================================================================
Write-Output ""
Write-Output "-- 4. 删除守卫自证 --"

function Assert-Guard {
    param(
        [string]$Name,
        [object]$Result,
        [bool]$WantOk,
        [string]$MustMention = $null
    )
    $ok = ($Result.Ok -eq $WantOk)
    $why = "Ok=$($Result.Ok) 期望 $WantOk"
    if ($ok -and $MustMention) {
        $ok = ("$($Result.Reason)" -match [regex]::Escape($MustMention))
        if (-not $ok) { $why = "Ok 对了但原因未命中「$MustMention」（实得：$($Result.Reason)）" }
    }
    if ($ok) {
        $script:Pass++
        Write-Output "GUARD-OK $Name"
    }
    else {
        $script:Fail++
        $script:Failures.Add("$Name : $why") | Out-Null
        Write-Output "GUARD-BAD $Name -- $why"
    }
}

$guardRoot = Get-CleanupRoot

# G1: 账本登记 + 范围内 → 必须删掉且 after=0
$g1 = New-BookedDir -Path (Join-Path $guardRoot ($script:TempPrefix + [Guid]::NewGuid().ToString('N'))) -Note 'G1'
New-Item -ItemType Directory -Path (Join-Path $g1 'sub') -Force | Out-Null
Set-Content -LiteralPath (Join-Path $g1 'sub/a.txt') -Value "guard" -Encoding UTF8
Assert-Guard -Name 'G1 已登记范围内的目录必须删除且 after=0' `
    -Result (Remove-TempRootGuarded -Path $g1) -WantOk $true

# G2: 前缀不符（未登记）→ 必须拒绝
$g2 = Join-Path ([System.IO.Path]::GetTempPath()) ('NOT-' + $script:TempPrefix + 'outside')
Assert-Guard -Name 'G2 前缀不符必须拒绝' `
    -Result (Remove-TempRootGuarded -Path $g2) -WantOk $false -MustMention '命名范围'

# G3: 前缀对但不在允许根下 → 必须拒绝（越界）
$otherRoot = if ($env:SystemDrive) { "$($env:SystemDrive)\" } else { '\' }
$g3 = Join-Path $otherRoot ($script:TempPrefix + 'escape-probe')
Assert-Guard -Name 'G3 前缀对但根越界必须拒绝' `
    -Result (Remove-TempRootGuarded -Path $g3) -WantOk $false -MustMention '命名范围'

# G6（收紧）：前缀对、根也对，但**从未进入许可集** → 必须拒绝。
# 关键构造：它进**完整创建总账**（所以收尾能收回、字节能进本轮总量），
# 但**不进许可集**（所以被测删除器必须拒绝它）。两集合分开就是为了这个。
$g6 = New-UnpermittedDir -Path (Join-Path $guardRoot ($script:TempPrefix + 'unbooked-' + [Guid]::NewGuid().ToString('N'))) -Note 'G6 未许可负控'
Set-Content -LiteralPath (Join-Path $g6 'payload.txt') -Value "unbooked payload" -Encoding UTF8
Assert-Guard -Name 'G6 前缀/根都对但未登记必须拒绝' `
    -Result (Remove-TempRootGuarded -Path $g6) -WantOk $false -MustMention '未经本轮登记'
if (Test-Path -LiteralPath $g6) {
    $script:Pass++
    Write-Output "GUARD-OK G6b 未登记目标未被删除"
}
else {
    $script:Fail++
    $script:Failures.Add("G6b 未登记目标被删除了") | Out-Null
    Write-Output "GUARD-BAD G6b 未登记目标被删除"
}
# G6c：用收尾回收器（认总账）收回它 —— 证明负控生成物不漏账、不进垃圾堆。
$g6Res = Remove-TrackedArtifact -Path $g6
if ($g6Res.Ok) {
    $script:Pass++
    Write-Output "GUARD-OK G6c 未许可负控生成物由收尾回收器收回（before=$($g6Res.Before)）"
}
else {
    $script:Fail++
    $script:Failures.Add("G6c 收尾回收器未能收回未许可负控：$($g6Res.Reason)") | Out-Null
    Write-Output "GUARD-BAD G6c 收尾回收器未能收回未许可负控 -- $($g6Res.Reason)"
}

# G7（收紧）：已登记的根之下再套一层 → 嵌套路径必须拒绝（叶子前缀证明不了归属）
$g7root = New-BookedDir -Path (Join-Path $guardRoot ($script:TempPrefix + 'nested-' + [Guid]::NewGuid().ToString('N'))) -Note 'G7'
$g7nested = Join-Path $g7root ($script:TempPrefix + 'child')
New-Item -ItemType Directory -Path $g7nested -Force | Out-Null
Set-Content -LiteralPath (Join-Path $g7nested 'x.txt') -Value "nested" -Encoding UTF8
Assert-Guard -Name 'G7 已登记根之下的嵌套路径必须拒绝（不放行嵌套）' `
    -Result (Remove-TempRootGuarded -Path $g7nested) -WantOk $false -MustMention '未经本轮登记'
# 收尾：删掉已登记的根本身
Assert-Guard -Name 'G7b 已登记的根本身仍可删' `
    -Result (Remove-TempRootGuarded -Path $g7root) -WantOk $true

# G4: 受控摘链 —— 账本登记的 link，非递归摘除，且不穿透目标
$g4Target = New-BookedDir -Path (Join-Path $guardRoot ($script:TempPrefix + 'reparse-target-' + [Guid]::NewGuid().ToString('N'))) -Note 'G4 target'
Set-Content -LiteralPath (Join-Path $g4Target 'keep.txt') -Value "MUST SURVIVE" -Encoding UTF8
$g4Link = Join-Path $guardRoot ($script:TempPrefix + 'reparse-link-' + [Guid]::NewGuid().ToString('N'))
$g4Entry = Add-LedgerEntry -Path $g4Link -Kind 'link' -Note 'G4 junction link' -Permit
$junctionMade = $false
try {
    New-Item -ItemType Junction -Path $g4Link -Target $g4Target -ErrorAction Stop | Out-Null
    $junctionMade = $true
    $g4Entry.Actual = $true
}
catch {
    $junctionMade = $false
    $g4Entry.Actual = $false
    $g4Entry.Note = "G4 junction link（创建失败：$($_.Exception.Message)）"
}
if ($junctionMade) {
    # (a) 对 link 走「根删除」路径必须拒绝：根删除器不认 reparse 目标（这是比账本更早的硬门），
    #     且绝不许穿透到目标。理由必须命中 reparse。
    Assert-Guard -Name 'G4 reparse 点走根删除必须拒绝（不得穿透）' `
        -Result (Remove-TempRootGuarded -Path $g4Link) -WantOk $false -MustMention 'reparse'
    # (b) 目标未被穿透删除
    if (Test-Path -LiteralPath (Join-Path $g4Target 'keep.txt')) {
        $script:Pass++
        Write-Output "GUARD-OK G4b reparse 目标未被穿透删除"
    }
    else {
        $script:Fail++
        $script:Failures.Add("G4b reparse 目标被穿透删除了") | Out-Null
        Write-Output "GUARD-BAD G4b reparse 目标被穿透删除"
    }
    # (c) 受控摘链：非递归，只摘链接本身，目标保持完好
    Assert-Guard -Name 'G4c 受控摘链必须成功且非递归' `
        -Result (Remove-LinkGuarded -Path $g4Link) -WantOk $true
    if ((Test-Path -LiteralPath (Join-Path $g4Target 'keep.txt')) -and -not (Test-Path -LiteralPath $g4Link)) {
        $script:Pass++
        Write-Output "GUARD-OK G4d 摘链后目标完好、链接已去"
    }
    else {
        $script:Fail++
        $script:Failures.Add("G4d 摘链后状态不对（目标丢失或链接残留）") | Out-Null
        Write-Output "GUARD-BAD G4d 摘链后状态不对"
    }
}
else {
    Write-Output "GUARD-SKIP G4 本环境无法创建 Junction（跳过，不伪报通过）"
}

# G9: 未许可的 link 必须拒绝摘链（许可集之外的链接一律不碰）。
# 同样走「进总账、不进许可集」：链接本体也登记，收尾由回收器非递归摘除。
$g9Target = New-BookedDir -Path (Join-Path $guardRoot ($script:TempPrefix + 'unbooked-link-target-' + [Guid]::NewGuid().ToString('N'))) -Note 'G9 target'
$g9Link = Join-Path $guardRoot ($script:TempPrefix + 'unbooked-link-' + [Guid]::NewGuid().ToString('N'))
$g9Entry = Add-LedgerEntry -Path $g9Link -Kind 'link' -Note 'G9 未许可链接'   # 注意：不传 -Permit
$g9Made = $false
try {
    New-Item -ItemType Junction -Path $g9Link -Target $g9Target -ErrorAction Stop | Out-Null
    $g9Made = $true
    $g9Entry.Actual = $true
}
catch {
    $g9Made = $false
    $g9Entry.Actual = $false
    $g9Entry.Note = "G9 未许可链接（创建失败：$($_.Exception.Message)）"
}
if ($g9Made) {
    Assert-Guard -Name 'G9 未登记的链接必须拒绝摘链' `
        -Result (Remove-LinkGuarded -Path $g9Link) -WantOk $false -MustMention '未经本轮登记'
    # G9c：收尾回收器非递归摘除它，且不得穿透目标
    $g9Res = Remove-TrackedArtifact -Path $g9Link
    if ($g9Res.Ok -and -not (Test-Path -LiteralPath $g9Link) -and (Test-Path -LiteralPath $g9Target)) {
        $script:Pass++
        Write-Output "GUARD-OK G9c 未许可链接由收尾回收器非递归摘除、目标完好"
    }
    else {
        $script:Fail++
        $script:Failures.Add("G9c 收尾回收器摘链结果不对：Ok=$($g9Res.Ok) 链接残留=$(Test-Path -LiteralPath $g9Link) 目标存活=$(Test-Path -LiteralPath $g9Target)") | Out-Null
        Write-Output "GUARD-BAD G9c 收尾回收器摘链结果不对 -- Ok=$($g9Res.Ok) $($g9Res.Reason)"
    }
}
else {
    Write-Output "GUARD-SKIP G9 本环境无法创建 Junction（跳过，不伪报通过）"
}
Assert-Guard -Name 'G9b G9 目标收尾可删' -Result (Remove-TempRootGuarded -Path $g9Target) -WantOk $true

# G5: 已登记但不存在 → 视为无需删除，Ok=true 且不得报错
$g5 = Add-LedgerEntry -Path (Join-Path $guardRoot ($script:TempPrefix + 'never-created-' + [Guid]::NewGuid().ToString('N'))) -Kind 'root' -Note 'G5 never created（许可但从未创建）' -Permit
Assert-Guard -Name 'G5 已登记但不存在的目标视为无需删除' `
    -Result (Remove-TempRootGuarded -Path $g5.Path) -WantOk $true -MustMention '无需删除'

# G8: 部分创建失败必须仍在账本里（不静默消失）——用一个不可能成功的创建路径。
$g8 = Join-Path $guardRoot ($script:TempPrefix + 'partial-' + [Guid]::NewGuid().ToString('N'))
$g8Entry = Add-LedgerEntry -Path $g8 -Kind 'root' -Note 'G8 部分创建失败探针'
try {
    # 故意把父当成文件，使目录创建必然失败
    Set-Content -LiteralPath $g8 -Value "i am a file, not a dir" -Encoding UTF8 -ErrorAction Stop
    New-Item -ItemType Directory -Path (Join-Path $g8 'child') -Force -ErrorAction Stop | Out-Null
    # 若某些平台允许，则本控不适用
    Write-Output "GUARD-SKIP G8 该环境允许在文件下建目录（跳过）"
}
catch {
    $g8Entry.Actual = $false
    $g8Entry.Note = "G8 部分创建失败探针（失败：$($_.Exception.Message)）"
    $inLedger = @($script:Ledger | Where-Object { [string]::Equals($_.Path, $g8, [System.StringComparison]::OrdinalIgnoreCase) }).Count
    if ($inLedger -ge 1) {
        $script:Pass++
        Write-Output "GUARD-OK G8 部分创建失败的目标仍在账本（不会被静默漏账）"
    }
    else {
        $script:Fail++
        $script:Failures.Add("G8 部分创建失败的目标从账本消失了") | Out-Null
        Write-Output "GUARD-BAD G8 部分创建失败的目标从账本消失"
    }
    # 收尾：删掉那个占位文件 —— 走收尾回收器，字节进本轮总量（不静默丢账）。
    if (Test-Path -LiteralPath $g8 -PathType Leaf) {
        $g8Del = Remove-TrackedArtifact -Path $g8
        if ($g8Del.Ok) {
            Write-Output "GUARD-OK G8b G8 占位文件由收尾回收器删除（before=$($g8Del.Before)）"
        }
        else {
            $script:Fail++
            $script:Failures.Add("G8b G8 占位文件未被收回：$($g8Del.Reason)") | Out-Null
            Write-Output "GUARD-BAD G8b G8 占位文件未被收回 -- $($g8Del.Reason)"
        }
    }
}

# G5c（收紧）：前缀/根都对但**未登记**且不存在 → 仍必须拒绝。
# 不存在不等于可以删：只认本进程登记过的直接根，未登记者一律拒绝，
# 不能因为「反正它不在」就放行（那是给任意路径发通行证）。
$g5c = Join-Path $guardRoot ($script:TempPrefix + 'never-created-unbooked-' + [Guid]::NewGuid().ToString('N'))
Assert-Guard -Name 'G5c 未登记且不存在的目标仍必须拒绝' `
    -Result (Remove-TempRootGuarded -Path $g5c) -WantOk $false -MustMention '未经本轮登记'

# G10: 收尾回收器**不是**无边界删除通道 —— 对「不存在且未登记」的路径必须拒绝。
#      全程**不创建任何东西**，因此不存在「创建后异常导致漏账」的可能。
$g10 = Join-Path $guardRoot ($script:TempPrefix + 'out-of-ledger-' + [Guid]::NewGuid().ToString('N'))
Assert-Guard -Name 'G10 收尾回收器对账外路径必须拒绝（不是无边界删除）' `
    -Result (Remove-TrackedArtifact -Path $g10) -WantOk $false -MustMention '总账'

# G10b: 正控 —— 另取一份**事前登记（先入账再创建）**的输入，收尾回收器可以回收。
$g10b = New-BookedDir -Path (Join-Path $guardRoot ($script:TempPrefix + 'booked-reclaim-' + [Guid]::NewGuid().ToString('N'))) -Note 'G10b 事前登记输入（先入账再创建）'
Set-Content -LiteralPath (Join-Path $g10b 'x.txt') -Value "booked" -Encoding UTF8
Assert-Guard -Name 'G10b 事前登记的输入由收尾回收器回收' `
    -Result (Remove-TrackedArtifact -Path $g10b) -WantOk $true

# G11: 祖先核验必须覆盖到**允许根自身及其上游**，不能走到根就提前退出。
#      这里断言走查的层数确实越过了 Temp 根（CheckedRootSelf=true 且层数 ≥ 3）。
$g11Probe = Join-Path $guardRoot ($script:TempPrefix + 'ancestor-probe-' + [Guid]::NewGuid().ToString('N'))
$null = Add-LedgerEntry -Path $g11Probe -Kind 'root' -Note 'G11 祖先走查探针（不实际创建）'
$g11Anc = Test-AncestorsClean -Target $g11Probe -Root $guardRoot
$g11Levels = if ($g11Anc.PSObject.Properties['Levels']) { [int]$g11Anc.Levels } else { -1 }
$g11RootSelf = if ($g11Anc.PSObject.Properties['CheckedRootSelf']) { [bool]$g11Anc.CheckedRootSelf } else { $false }
if ($g11Anc.Ok -and $g11RootSelf -and $g11Levels -ge 3) {
    $script:Pass++
    Write-Output "GUARD-OK G11 祖先核验覆盖允许根自身及其上游（走查 $g11Levels 层，CheckedRootSelf=$g11RootSelf）"
}
else {
    $script:Fail++
    $script:Failures.Add("G11 祖先核验未覆盖允许根自身/上游：Ok=$($g11Anc.Ok) Levels=$g11Levels CheckedRootSelf=$g11RootSelf") | Out-Null
    Write-Output "GUARD-BAD G11 祖先核验未覆盖允许根自身/上游 -- Ok=$($g11Anc.Ok) Levels=$g11Levels CheckedRootSelf=$g11RootSelf"
}

Write-Output ""
Write-Output "== 汇总: PASS=$($script:Pass) FAIL=$($script:Fail)"
if ($script:Fail -gt 0) {
    foreach ($f in $script:Failures) { Write-Output "   - $f" }
}

}
finally {
    # 唯一清理出口：无论通过、失败还是中途 throw，都走这里。
    # 遍历**完整创建总账**（不是许可集），用收尾回收器逐项回收——边界/前缀/祖先
    # 复核与允许被删的东西完全同严，但允许集是总账，因此负控生成物也收得回来。
    # 任何一项失败一律 BLOCKED 且不改退出码为 0。
    $cleanupBlocked = New-Object System.Collections.Generic.List[string]
    $cleanupCleaned = New-Object System.Collections.Generic.List[string]
    $skipped = New-Object System.Collections.Generic.List[string]

    # 进入 finally 之前的账（测试体内已经回收掉的部分）——单独记，避免被当成 0。
    $bodyBefore = [long]$script:ReclaimedBefore
    $bodyAfter = [long]$script:ReclaimedAfter
    $bodyDeletes = [int]$script:ReclaimedDeletes

    if ($KeepTemp) {
        foreach ($e in $script:Ledger) { Write-Output "KEPT [$($e.Kind)] $($e.Path)（-KeepTemp，未做任何删除）" }
        Write-Output "-- 测试体内已回收（未做 finally 回收）：before=$bodyBefore after=$bodyAfter 项=$bodyDeletes --"
    }
    else {
        $root = Get-CleanupRoot
        Write-Output ""
        Write-Output "-- 临时目录清理（Temp 根：$root；命名前缀：$($script:TempPrefix)*；总账 $($script:Ledger.Count) 项，其中许可 $($script:Permitted.Count) 项）--"
        foreach ($e in $script:Ledger) {
            # 未实际创建、且磁盘上也不存在 → 无需动作，但仍要出现在账里（不静默消失）。
            $exists = Test-Path -LiteralPath $e.Path
            if (-not $e.Actual -and -not $exists) {
                $skipped.Add("[$($e.Kind)] $($e.Path)") | Out-Null
                Write-Output "LEDGER   [$($e.Kind)] $($e.Path)  note=$($e.Note)  磁盘无此路径（无需动作）"
                continue
            }
            $res = Remove-TrackedArtifact -Path $e.Path
            if ($res.Ok) {
                $cleanupCleaned.Add("[$($e.Kind)] $($e.Path)") | Out-Null
                Write-Output "CLEAN    [$($e.Kind)] $($e.Path)  before=$($res.Before) after=$($res.After) deleted=$(if($res.Before -ge 0 -and $res.After -ge 0){$res.Before - $res.After}else{'n/a'})"
            }
            else {
                $cleanupBlocked.Add("[$($e.Kind)] $($e.Path) : $($res.Reason)") | Out-Null
                Write-Output "BLOCKED  [$($e.Kind)] $($e.Path)  before=$($res.Before) after=$($res.After) 原因=$($res.Reason)"
            }
        }
        # 总账闭合核对：每个条目必须落在「已回收」「已 BLOCKED」「磁盘无此路径」之一。
        $accounted = $cleanupCleaned.Count + $cleanupBlocked.Count + $skipped.Count
        if ($accounted -ne $script:Ledger.Count) {
            $missing = $script:Ledger.Count - $accounted
            $cleanupBlocked.Add("总账闭合失败：$missing 项既未回收也未 BLOCKED，也未标记为无需动作") | Out-Null
            Write-Output "BLOCKED  总账闭合失败：$missing 项未交代去向"
        }
        $roundBefore = [long]$script:ReclaimedBefore
        $roundAfter = [long]$script:ReclaimedAfter
        Write-Output "-- 清理总量（本轮全额，含测试体内已回收项）：before=$roundBefore after=$roundAfter deleted=$($roundBefore - $roundAfter)；回收动作 $($script:ReclaimedDeletes) 次 --"
        Write-Output "--   其中测试体内（finally 之前）已完成：before=$bodyBefore after=$bodyAfter 项=$bodyDeletes；finally 本段：before=$($roundBefore - $bodyBefore) after=$($roundAfter - $bodyAfter) --"
        Write-Output "--   总账 $($script:Ledger.Count) 项交代情况：CLEAN=$($cleanupCleaned.Count) BLOCKED=$($cleanupBlocked.Count) 无需动作=$($skipped.Count) --"
        if ($cleanupBlocked.Count -gt 0) {
            Write-Output "清理 BLOCKED 共 $($cleanupBlocked.Count) 项，残留用途：本轮测试临时 repo（src/tools/docs 合成夹具）与受控链接；需人工按上文绝对路径处置，不静默当已清空。"
        }
        else {
            Write-Output "清理完成：总账 $($script:Ledger.Count) 项全部交代，after=0。"
        }
    }
    $script:CleanupBlocked = $cleanupBlocked.Count
}

if ($script:Fail -gt 0 -or $script:CleanupBlocked -gt 0) { exit 1 } else { exit 0 }
