<#
.SYNOPSIS
  Issue #14 离线验收缺口矩阵检查器（只读、离线、无 Unity、无网络）。

.DESCRIPTION
  校验 docs/current/issue14-sync-acceptance-matrix-*.md 里的机读 JSON 块与它引用的
  源码身份是否自洽。缺失或不匹配一律返回明确非通过（NON-PASS），并逐条列出原因。

  本检查器不做任何写入、不编译、不启动游戏、不读私有存档、不访问网络。
  它证明的是「矩阵没有说谎」，不是「机制已经完成」。

  明确拒绝的伪完成信号：
    * 以文件存在证明机制完成（必须给出 文件:行号 且行号在文件行数内）；
    * 以断言计数或旧观察行数充当完成率；
    * 伪造百分比分母（denominator 必须字面为 unknown，出现 % 即失败）；
    * 把 input-retired 的行标成 verified；
    * 把未经原生证据支持的实现标成 native-verified。

.PARAMETER MatrixPath
  矩阵文档路径。默认取 docs/current 下最新的 issue14-sync-acceptance-matrix-*.md。

.PARAMETER RepoRoot
  仓库根目录，用于解析相对源码路径与核对工作区文件身份。

.PARAMETER WorkspaceIdentityPath
  可选的 JSON 文件，形如 { "files": { "src/X.cs": "<sha256>" } }。给出时逐条核对
  矩阵证据声明的 SHA256 与该文件是否一致；不一致即非通过。同名键 primaryEvidencePath
  模式下用于为非主证据输入背书。

.PARAMETER ExpectedHead
  **受审源基线提交**（40 位十六进制），由调用方显式冻结。给出时
  sourceIdentity.headCommit 与每行的 evidence.appliesTo 都必须等于它。

  注意语义：受审基线 **不是** 执行时 HEAD。一条矩阵文档不可能包含它自己那次提交的
  哈希（写文档→提交→HEAD 变→再改→再提交……无限追赶，那是猴子把戏）。所以
  headCommit 固定指向被审定的那份产品源码快照，提交本矩阵/本测试本身推进 HEAD
  不影响它。

  未给出时，检查器退而核实该提交在仓库中真实存在（git cat-file -e）——能证明它
  不是凭空编的，但可信度记为「未冻结」。两者都不成立即结构无效。绝不允许
  headCommit 只跟自己声明的值自比。

.PARAMETER AsJson
  以 JSON 输出结果，便于测试脚本机器比对。

.OUTPUTS
  退出码 语义（严格区分「矩阵有没有说谎」和「机制有没有做完」）：
    0 = PASS      矩阵结构有效，且每一行的机制验收证据都成立
    1 = NON-PASS  矩阵结构有效，但有行缺验收证据 / 证据与实物失配 / 机制尚未达标
    3 = INVALID   矩阵本身结构无效（缺字段、枚举非法、路径越界、身份自相矛盾）
    2 = 用法或输入错误（参数指向的文件不存在等）

  关键：结构有效性（3）与机制验收（1）绝不混用同一个退出码。结构无效时禁止报
  PASS，也禁止把「结构坏了」伪装成「机制没做完」。
  另外：overallGoalComplete 永远不由本检查器推定——分母未知，任何 PASS 都只意味
  着「这张矩阵没撒谎」，不意味着「整个 Goal 做完了」。

  JSON 输出另含 reviewedBaseline（受审基线）、baselineFrozen（是否由 -ExpectedHead
  冻结）、runtimeHead（执行时 HEAD）、matrixBehindHead（矩阵是否落后于当前源码，
  仅供参考，不影响判定）。
#>
[CmdletBinding()]
param(
    [string]$MatrixPath,
    [string]$RepoRoot,
    [string]$WorkspaceIdentityPath,
    [string]$ExpectedHead,
    [switch]$AsJson
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:Failures = New-Object System.Collections.Generic.List[string]
$script:StructuralFailures = New-Object System.Collections.Generic.List[string]
$script:Checks = 0
$script:RowCount = 0
$script:BaselineFrozen = $false
$script:RuntimeHead = $null

function Add-Failure {
    param([string]$Text)
    $script:Failures.Add($Text) | Out-Null
}

<#
  结构失败：矩阵本身不合法（缺字段、枚举外取值、路径越界、身份自相矛盾）。
  这类失败意味着「矩阵没说清自己在说什么」，绝不能被当成「机制还没做完」。
#>
function Add-StructuralFailure {
    param([string]$Text)
    $script:StructuralFailures.Add($Text) | Out-Null
    $script:Failures.Add($Text) | Out-Null
}

<#
  机制验收失败：矩阵结构没问题，但这一行的验收证据不成立（缺证据、与实物失配、
  机制尚未达标）。这是 Issue #14 真正要暴露的缺口。
#>
function Add-AcceptanceFailure {
    param([string]$Text)
    $script:Failures.Add($Text) | Out-Null
}

function Test-Structural {
    param([bool]$Condition, [string]$Message)
    $script:Checks++
    if (-not $Condition) { Add-StructuralFailure $Message }
}

function Test-Acceptance {
    param([bool]$Condition, [string]$Message)
    $script:Checks++
    if (-not $Condition) { Add-AcceptanceFailure $Message }
}

function Test-Check {
    param([bool]$Condition, [string]$Message)
    $script:Checks++
    if (-not $Condition) { Add-Failure $Message }
}

# --- 固定枚举：任何枚举外取值都是非通过，防止矩阵悄悄扩权 -------------------
$ValidGroups = @(
    'authority-events',
    'recovery-namespace',
    'clock-and-budget',
    'goop-authority',
    'transaction-result',
    'lease-aware-visual',
    'floor-readiness',
    'owned-presentation'
)

$ValidGapClasses = @(
    'implementation-missing',
    'test-missing',
    'input-retired',
    'unverified'
)

$ValidStatuses = @(
    'implemented-offline',
    'verified-native',
    'verified-live',
    'not-started',
    'needs-investigation',
    'unknown'
)

# gapClass -> 允许出现的 status 合同（必须自洽：不能写出不可满足的规则）。
#
# 语义：
#   implementation-missing  产品实现还没写 → 只能 not-started / unknown / needs-investigation
#   test-missing            实现有了但缺测试证据 → implemented-offline / unknown / needs-investigation
#   input-retired           依赖的输入已退役 → 只能 not-started / unknown / needs-investigation（永不允许 verified-*）
#   unverified              实现与测试都在，但还没经过原生/实机验收 → 允许 implemented-offline
#                           （若要声称 verified-native，必须另有 nativePoint + nativeArtifactPath
#                            + nativeArtifactSha256，并由 NativeEvidenceAllowed 单独把关）
#
# needs-investigation 是**待调查**：表示「这一行原本写的是否定性结论（如『没有入口』、
# 『零实现』），但该否定性结论未经机制链证据查证」，因此既不能算实现缺失、也不能算
# implemented-offline。它出现在每个 gapClass 的允许集里，因为「前提未经查证」这个状态
# 与缺口类型正交。它**不在** $AcceptanceClosedStatuses 里，所以永远是未闭环。
#
# verified-native / verified-live 出现在上表之外，因为它们需要额外的原生证据字段；
# 由 $NativeEvidenceAllowed + native 字段检查共同决定，属于「可满足但门槛更高」的路径。
$AllowedStatusByGapClass = @{
    'implementation-missing' = @('not-started', 'unknown', 'needs-investigation')
    'test-missing'           = @('implemented-offline', 'unknown', 'needs-investigation')
    'input-retired'          = @('not-started', 'unknown', 'needs-investigation')
    'unverified'             = @('implemented-offline', 'unknown', 'needs-investigation', 'verified-native', 'verified-live')
}

# 只有这些 gapClass 才允许声称原生运行时证据。
$NativeEvidenceAllowed = @('unverified')

function Resolve-RepoRoot {
    param([string]$Candidate)
    if ($Candidate) {
        if (-not (Test-Path -LiteralPath $Candidate -PathType Container)) {
            throw "RepoRoot 不存在：$Candidate"
        }
        return (Resolve-Path -LiteralPath $Candidate).Path
    }
    # 脚本位于 <repo>/tools/ 下
    $here = Split-Path -Parent $PSCommandPath
    return (Resolve-Path -LiteralPath (Join-Path $here '..')).Path
}

function Resolve-MatrixPath {
    param([string]$Explicit, [string]$Root)
    if ($Explicit) {
        if (-not (Test-Path -LiteralPath $Explicit -PathType Leaf)) {
            throw "矩阵文件不存在：$Explicit"
        }
        return (Resolve-Path -LiteralPath $Explicit).Path
    }
    $dir = Join-Path $Root 'docs/current'
    if (-not (Test-Path -LiteralPath $dir -PathType Container)) {
        throw "找不到 docs/current：$dir"
    }
    $found = @(Get-ChildItem -LiteralPath $dir -Filter 'issue14-sync-acceptance-matrix-*.md' -File |
        Sort-Object -Property Name)
    if ($found.Count -eq 0) {
        throw "docs/current 下没有 issue14-sync-acceptance-matrix-*.md"
    }
    return $found[-1].FullName
}

function Invoke-GitClean {
    <#
      在**隔离的干净环境**里调用 git，取权威 HEAD。
      为什么不用手解析 .git/HEAD：
        - 标准 linked worktree 的 .git 是**文件**（gitfile，内容 "gitdir: …"），
          手解析 HEAD 直接失效；还要跟 commondir 走。
        - packed-refs / 符号引用 / 大小写 / LF 与 CRLF 都得自己兜。
        git rev-parse 才是权威 API，不该重造解析器。
      为什么必须隔离环境：本进程树被注入了 GIT_CONFIG_COUNT=2 与
      GIT_CONFIG_VALUE_0/1=false，却**没有** GIT_CONFIG_KEY_0/1，
      任何继承该环境的 git 调用都会 exit 128
      （error: missing config key GIT_CONFIG_KEY_0
        fatal: unable to parse command-line config）。
      做法：ProcessStartInfo + UseShellExecute=false，先 Clear() 再按白名单拷贝，
      并剔除所有 GIT_CONFIG_* 注入键。
    #>
    param(
        [Parameter(Mandatory = $true)][string]$RepoRoot,
        [Parameter(Mandatory = $true)][string[]]$GitArgs,
        [int]$TimeoutMs = 20000
    )

    $psi = [System.Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = 'git'
    $psi.UseShellExecute = $false          # 必须：否则 EnvironmentVariables 被忽略
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $psi.StandardOutputEncoding = [System.Text.Encoding]::UTF8
    $psi.StandardErrorEncoding = [System.Text.Encoding]::UTF8

    $psi.ArgumentList.Add('-C') | Out-Null
    $psi.ArgumentList.Add($RepoRoot) | Out-Null
    foreach ($a in $GitArgs) { $psi.ArgumentList.Add($a) | Out-Null }

    # 丢掉全部继承变量（含被注入的 GIT_CONFIG_COUNT / GIT_CONFIG_VALUE_*），
    # 再按白名单逐条拷回，最后剔除所有 GIT_CONFIG_* 键。
    $psi.EnvironmentVariables.Clear()
    foreach ($k in [System.Environment]::GetEnvironmentVariables('Process').Keys) {
        $key = [string]$k
        if ($key -like 'GIT_CONFIG_*') { continue }
        $psi.EnvironmentVariables[$key] = [System.Environment]::GetEnvironmentVariable($key, 'Process')
    }
    $psi.EnvironmentVariables['GIT_TERMINAL_PROMPT'] = '0'
    $psi.EnvironmentVariables['GIT_PAGER'] = 'cat'
    $psi.EnvironmentVariables['GIT_CONFIG_NOSYSTEM'] = '1'

    $p = [System.Diagnostics.Process]::Start($psi)
    $so = $p.StandardOutput.ReadToEnd()
    $se = $p.StandardError.ReadToEnd()
    if (-not $p.WaitForExit($TimeoutMs)) {
        try { $p.Kill() } catch { }
        return [pscustomobject]@{ ExitCode = -1; StdOut = ''; StdErr = 'git timeout' }
    }
    return [pscustomobject]@{ ExitCode = $p.ExitCode; StdOut = $so.Trim(); StdErr = $se.Trim() }
}

function Get-MatrixJsonBlocks {
    param([string]$Text)
    $blocks = New-Object System.Collections.Generic.List[string]
    # 围栏解析必须兼容合法 Markdown 的全部行尾与围栏写法：
    #   * 开启围栏行尾：LF / CRLF / 裸 CR（老 Mac 风格），都必须消费掉；
    #   * 关闭围栏允许 0-3 个前导空格（CommonMark 规定 ≤3 空格仍算围栏）；
    #   * 关闭围栏行尾同样允许 LF / CRLF / 裸 CR，且行尾 CR 不能残留进捕获组；
    #   * 关闭围栏之后允许尾随空白。
    # 关键：$(...) 前的 \r? 之外还要用 [\r\n] 显式吃裸 CR，否则 `^```[ \t]*$`
    # 在 CR 结尾的行上永远失配——这正是「合法 CRLF 文档被判成缺机读块」的根因。
    $rx = [regex]'(?ms)^[ \t]{0,3}```json[ \t]*(?:\r\n|\r|\n)(.*?)(?:\r\n|\r|\n)?^[ \t]{0,3}```[ \t]*\r?(?=\r?\n|$)'
    foreach ($m in $rx.Matches($Text)) {
        $blocks.Add($m.Groups[1].Value) | Out-Null
    }
    return , $blocks
}

function Get-LineCount {
    param([string]$FullPath)
    # 用物理行数：最后一行无换行也算一行。
    $count = 0
    $reader = [System.IO.File]::OpenText($FullPath)
    try {
        while ($null -ne $reader.ReadLine()) { $count++ }
    }
    finally { $reader.Dispose() }
    return $count
}

<#
  把矩阵里的相对路径规范化，并强制限制在仓库内。
  越界（../ 逃出 Root、绝对路径、重解析点）一律判结构失败——这既能拒绝读私有
  存档/配置，也能防止矩阵引用了仓库外的「证据」。
  返回 $null 表示该路径不可用。
#>
function Resolve-InRepoPath {
    param([string]$Rel, [string]$Root, [string]$Label, [ref]$Structural)

    if ([string]::IsNullOrWhiteSpace($Rel)) {
        Add-StructuralFailure "$Label 路径为空"
        $Structural.Value = $true
        return $null
    }
    $trimmed = $Rel.Trim()

    # 绝对路径（含盘符与 UNC）直接拒绝：矩阵只允许仓库内相对路径
    if ($trimmed -match '^[A-Za-z]:' -or $trimmed.StartsWith('\\') -or $trimmed.StartsWith('/')) {
        Add-StructuralFailure "$Label 使用了绝对路径（只允许仓库内相对路径）：$trimmed"
        $Structural.Value = $true
        return $null
    }

    $normalized = $trimmed -replace '/', [System.IO.Path]::DirectorySeparatorChar
    $full = Join-Path $Root $normalized

    # 规范化后必须仍在 Root 之内
    try {
        $resolvedFull = [System.IO.Path]::GetFullPath($full)
        $resolvedRoot = [System.IO.Path]::GetFullPath($Root)
    }
    catch {
        Add-StructuralFailure "$Label 路径无法规范化：$trimmed"
        $Structural.Value = $true
        return $null
    }
    $rootWithSep = $resolvedRoot.TrimEnd([System.IO.Path]::DirectorySeparatorChar) +
        [System.IO.Path]::DirectorySeparatorChar

    if (-not $resolvedFull.StartsWith($rootWithSep, [System.StringComparison]::OrdinalIgnoreCase)) {
        Add-StructuralFailure "$Label 相对路径越界（逃出仓库根）：$trimmed"
        $Structural.Value = $true
        return $null
    }

    return $resolvedFull
}

function Test-SourceReference {
    param(
        [string]$Reference,
        [string]$Root,
        [string]$Label,
        [System.Collections.IDictionary]$LineCache,
        # AllowUnknown：入口/四段链路允许显式写 none/unknown（表示尚未定位）。
        # 但**原生证据点**（nativePoint）不允许——它必须真实可解析，否则「原生行为
        # 被证明」就成了空话。调用方按需传 -AllowUnknown:$false。
        [bool]$AllowUnknown = $true
    )

    if ([string]::IsNullOrWhiteSpace($Reference)) {
        Add-StructuralFailure "$Label 为空"
        return $false
    }
    if ($Reference -eq 'none' -or $Reference -eq 'unknown') {
        if ($AllowUnknown) { return $true }
        Add-StructuralFailure "$Label 不允许 none/unknown：原生证据点必须指向真实可解析的位置"
        return $false
    }

    # 支持 "a.cs:12" 与 "a.cs:12, b.cs:34" 与 "a.cs:12-18"
    $ok = $true
    foreach ($part in ($Reference -split ',')) {
        $token = $part.Trim()
        if ($token -eq '') { continue }
        if ($token -eq 'none' -or $token -eq 'unknown') {
            if ($AllowUnknown) { continue }
            Add-StructuralFailure "$Label 的引用 token 不允许 none/unknown：$token"
            $ok = $false
            continue
        }

        if ($token -notmatch '^(?<path>[^:]+):(?<line>\d+)(?:-(?<end>\d+))?$') {
            Add-StructuralFailure "$Label 引用格式非法（需要 文件:行号）：$token"
            $ok = $false
            continue
        }
        $rel = $Matches['path'].Trim()
        $line = [int]$Matches['line']
        $end = if ($Matches['end']) { [int]$Matches['end'] } else { $line }

        $structural = $false
        $full = Resolve-InRepoPath -Rel $rel -Root $Root -Label $Label -Structural ([ref]$structural)
        if ($null -eq $full) { $ok = $false; continue }

        if (-not (Test-Path -LiteralPath $full -PathType Leaf)) {
            Add-StructuralFailure "$Label 引用的文件不存在：$rel"
            $ok = $false
            continue
        }
        if (-not $LineCache.Contains($full)) {
            $LineCache[$full] = Get-LineCount -FullPath $full
        }
        $total = [int]$LineCache[$full]
        if ($line -lt 1 -or $end -lt $line -or $end -gt $total) {
            Add-StructuralFailure "$Label 行号越界：${rel}:$line-$end（该文件共 $total 行）"
            $ok = $false
            continue
        }
    }
    return $ok
}

$Root = Resolve-RepoRoot -Candidate $RepoRoot
$Matrix = Resolve-MatrixPath -Explicit $MatrixPath -Root $Root

Write-Verbose "仓库根：$Root"
Write-Verbose "矩阵：$Matrix"

$text = Get-Content -LiteralPath $Matrix -Raw -Encoding UTF8

# --- 1. 分母纪律：必须显式 unknown，且不得出现百分比 -------------------------
$denominatorUnknown = [regex]::IsMatch($text, '(?m)^\s*"?denominator"?\s*[:：]\s*"?unknown"?\s*,?\s*$')
Test-Structural $denominatorUnknown "矩阵必须显式声明 denominator: unknown（完整分母未知不得捏造）"

$percentMatches = @([regex]::Matches($text, '\d+(?:\.\d+)?\s*%'))
Test-Acceptance ($percentMatches.Count -eq 0) ("矩阵不得出现百分比（发现 $($percentMatches.Count) 处）")

$pctWord = [regex]::IsMatch($text, '(?i)(\d+(?:\.\d+)?\s*%\s*(完成|同步|cover)|完成率[:：]?\s*\d|completion\s*rate\s*[:=]?\s*\d|percent\s*complete\s*[:=]?\s*\d)')
Test-Acceptance (-not $pctWord) "矩阵出现完成率/完成百分比的具体数值"

# --- 2. 机读块必须存在且可解析 ------------------------------------------------
$blocks = Get-MatrixJsonBlocks -Text $text
Test-Check ($blocks.Count -ge 1) "矩阵缺少 ```json 机读块"

$rows = @()
$declaredIdentity = $null
$parsedDoc = $null

foreach ($block in $blocks) {
    $parsed = $null
    try {
        $parsed = $block | ConvertFrom-Json -Depth 32
    }
    catch {
        Add-Failure "机读 JSON 块无法解析：$($_.Exception.Message)"
        continue
    }
    if ($null -eq $parsed) { continue }
    $parsedDoc = $parsed

    if ($parsed.PSObject.Properties.Name -contains 'sourceIdentity') {
        $declaredIdentity = $parsed.sourceIdentity
    }
    if ($parsed.PSObject.Properties.Name -contains 'denominator') {
        Test-Check ($parsed.denominator -eq 'unknown') "机读块 denominator 必须是 unknown，实际：$($parsed.denominator)"
    }
        if ($parsed.PSObject.Properties.Name -contains 'rows') {
            foreach ($r in @($parsed.rows)) { $rows += $r }
        }
}

Test-Check ($rows.Count -ge 1) "机读块里没有任何 rows"

# --- 3. 源码身份声明（必须对实物强绑定，不接受「格式像」） -------------------
Test-Structural ($null -ne $declaredIdentity) "矩阵必须声明 sourceIdentity"

# 身份表：每个被引用的仓库内文件 -> 期望 SHA256。用于逐行绑定。
$identityFiles = @{}
$identityVerified = $false

if ($WorkspaceIdentityPath) {
    if (-not (Test-Path -LiteralPath $WorkspaceIdentityPath -PathType Leaf)) {
        Add-StructuralFailure "WorkspaceIdentityPath 不存在：$WorkspaceIdentityPath"
    }
    else {
        $identity = Get-Content -LiteralPath $WorkspaceIdentityPath -Raw -Encoding UTF8 |
            ConvertFrom-Json -Depth 16
        if ($identity.PSObject.Properties.Name -notcontains 'files') {
            Add-StructuralFailure "身份表缺 files 字段（无法逐行绑定证据）"
        }
        else {
            $identityVerified = $true
            foreach ($prop in $identity.files.PSObject.Properties) {
                $rel = "$($prop.Name)"
                $expected = "$($prop.Value)"
                if ($expected -notmatch '^[0-9A-Fa-f]{64}$') {
                    Add-StructuralFailure "身份表 $rel 的 SHA256 不是 64 位十六进制：$expected"
                    continue
                }
                $structural = $false
                $full = Resolve-InRepoPath -Rel $rel -Root $Root -Label "身份表 $rel" -Structural ([ref]$structural)
                if ($null -eq $full) { continue }
                if (-not (Test-Path -LiteralPath $full -PathType Leaf)) {
                    Add-StructuralFailure "身份表引用的文件不存在：$rel"
                    continue
                }
                $actual = (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash
                Test-Structural ($actual -eq $expected.ToUpperInvariant()) `
                    "身份表与实物不符：$rel 期望 $expected 实际 $actual"
                $identityFiles[$rel -replace '\\', '/'] = $expected.ToUpperInvariant()
            }
        }
    }
}

if ($declaredIdentity) {
    $headField = $declaredIdentity.PSObject.Properties['headCommit']
    Test-Structural ($null -ne $headField -and "$($headField.Value)" -match '^[0-9a-f]{40}$') `
        "sourceIdentity.headCommit 必须是 40 位十六进制提交"
    $script:DeclaredHead = if ($headField) { "$($headField.Value)" } else { $null }

    # --- 语义拆分：受审源基线提交 ≠ 执行时 HEAD --------------------------------
    #
    # 一条矩阵文档**不可能**包含它自己那次提交的哈希：写文档 → 提交 → HEAD 变了 →
    # 再改文档 → 再提交 → HEAD 又变。若把 headCommit 定义成「必须等于执行时 HEAD」，
    # 就只能靠提交后反复回改自身 SHA 无限追赶，那是猴子把戏，不是验收。
    #
    # 因此：
    #   * sourceIdentity.headCommit = **受审源基线提交**，即本矩阵所审定的那份
    #     产品源码快照。它必须在本次执行时依然可被独立核实（见下），但**不要求**
    #     等于执行时 HEAD —— 提交本矩阵/本测试本身就会推进 HEAD。
    #   * evidence.appliesTo = 证据作用于哪份源码，同样必须指向该受审基线。
    #   * 执行时 HEAD 单独取来记录与对比，只用于报告「矩阵是否落后于当前源码」，
    #     不参与「必须相等」的判定。
    #
    # 受审基线仍然不许自比，它必须由**外部可信输入**背书，二选一：
    #   a) -ExpectedHead <40hex>：调用方显式冻结的基线（提交后仍稳定，是首选）；
    #   b) 该提交在 .git 里**真实存在**（git cat-file -e <sha>^{commit} 成功）——
    #      证明它不是凭空编的字符串，同时记为【未冻结】可信度。
    # 两者都不成立 → 结构无效，禁止放行。
    $authorityHead = $null
    $authoritySource = $null
    $baselineFrozen = $false
    if (-not [string]::IsNullOrWhiteSpace($ExpectedHead)) {
        if ($ExpectedHead -notmatch '^[0-9a-f]{40}$') {
            Add-StructuralFailure "ExpectedHead 不是 40 位十六进制提交：$ExpectedHead"
        }
        else {
            $authorityHead = $ExpectedHead.ToLowerInvariant()
            $authoritySource = 'ExpectedHead（冻结基线）'
            $baselineFrozen = $true
        }
    }
    elseif ($script:DeclaredHead) {
        # 未提供冻结基线：退而验证该提交在本仓库中真实存在（不是编的）。
        $ce = Invoke-GitClean -RepoRoot $Root -GitArgs @('cat-file', '-e', "$($script:DeclaredHead)^{commit}")
        if ($ce.ExitCode -eq 0) {
            $authorityHead = $script:DeclaredHead
            $authoritySource = 'git cat-file -e（该提交在仓库中真实存在，未冻结）'
        }
        else {
            $script:GitHeadError = "cat-file exit=$($ce.ExitCode) err=$($ce.StdErr)"
        }
    }

    # 执行时 HEAD：仅作参考记录，不参与必须相等的判定。
    $script:RuntimeHead = $null
    $rh = Invoke-GitClean -RepoRoot $Root -GitArgs @('rev-parse', '--verify', 'HEAD')
    if ($rh.ExitCode -eq 0 -and $rh.StdOut -match '^[0-9a-f]{40}$') {
        $script:RuntimeHead = $rh.StdOut.ToLowerInvariant()
    }

    if ($script:DeclaredHead) {
        if ($authorityHead) {
            Test-Structural ($script:DeclaredHead -eq $authorityHead) `
                "sourceIdentity.headCommit=$($script:DeclaredHead) 与受审基线不符（$authoritySource = $authorityHead）——受审基线必须由外部可信输入背书，不许自比"
            $script:AuthorityHead = $authorityHead
            $script:BaselineFrozen = $baselineFrozen
        }
        else {
            Add-StructuralFailure "sourceIdentity.headCommit=$($script:DeclaredHead) 无法核实：既未提供 -ExpectedHead 冻结基线，该提交在仓库中也不存在（$($script:GitHeadError)；受审基线不许自比）"
        }
    }

    # --- 候选身份与部署身份必须分开，且各自显式绑定绝对路径 ----------------
    # 上轮的「build 或 repo/BepInEx 任一匹配即过」是错的：
    #   1) 正式插件实际部署在**父游戏目录**（..\..\BepInEx\plugins\），不在 repo 内；
    #   2) 候选（build 产物）与部署（游戏目录现役）是两件不同的产物，
    #      任一匹配就放行等于让它们互相顶替。
    # 现在：candidatePluginSha256 必须由 sourceIdentity.candidatePluginPath 显式绑定；
    #      部署身份另用 sourceIdentity.deployedPluginPath + deployedPluginSha256 记录。
    $dllField = $declaredIdentity.PSObject.Properties['candidatePluginSha256']
    Test-Structural ($null -ne $dllField -and "$($dllField.Value)" -match '^[0-9A-Fa-f]{64}$') `
        "sourceIdentity.candidatePluginSha256 必须是 64 位十六进制"

    $candPathField = $declaredIdentity.PSObject.Properties['candidatePluginPath']
    if ($dllField) {
        $declaredDll = "$($dllField.Value)".ToUpperInvariant()

        # (1) 候选路径必须显式声明
        if ($null -eq $candPathField -or [string]::IsNullOrWhiteSpace("$($candPathField.Value)")) {
            Add-StructuralFailure "sourceIdentity 缺 candidatePluginPath：候选身份必须显式绑定路径，不许靠「在若干候选位置里任找一个」来碰运气"
        }
        else {
            $candRel = "$($candPathField.Value)"
            $candStructural = $false
            $candFull = Resolve-InRepoPath -Rel $candRel -Root $Root -Label '候选 DLL 路径' -Structural ([ref]$candStructural)
            if ($null -eq $candFull -or -not (Test-Path -LiteralPath $candFull -PathType Leaf)) {
                Add-AcceptanceFailure "sourceIdentity.candidatePluginPath 指向的候选实物不存在：$candRel（候选身份必须对实物校验）"
            }
            else {
                $candActual = (Get-FileHash -LiteralPath $candFull -Algorithm SHA256).Hash
                Test-Acceptance ($candActual -eq $declaredDll) `
                    "sourceIdentity.candidatePluginSha256 与候选实物不符：声明 $declaredDll 实物 $candActual（$candRel）"
            }
        }

        # (2) 部署身份：若声明了 deployedPluginSha256，就必须给出 deployedPluginPath 并绑实物。
        #     部署产物可以在 repo 之外（父游戏目录），因此允许绝对路径，但要求它确实存在。
        $depField = $declaredIdentity.PSObject.Properties['deployedPluginSha256']
        $depPathField = $declaredIdentity.PSObject.Properties['deployedPluginPath']
        if ($null -ne $depField) {
            $declaredDep = "$($depField.Value)"
            Test-Structural ($declaredDep -match '^[0-9A-Fa-f]{64}$') `
                "sourceIdentity.deployedPluginSha256 必须是 64 位十六进制"
            if ($null -eq $depPathField -or [string]::IsNullOrWhiteSpace("$($depPathField.Value)")) {
                Add-StructuralFailure "sourceIdentity 声明了 deployedPluginSha256 却缺 deployedPluginPath（部署身份必须显式绑定绝对路径）"
            }
            else {
                $depPath = "$($depPathField.Value)"
                if (-not [System.IO.Path]::IsPathRooted($depPath)) {
                    Add-StructuralFailure "deployedPluginPath 必须是绝对路径（部署产物在 repo 之外）：$depPath"
                }
                elseif (-not (Test-Path -LiteralPath $depPath -PathType Leaf)) {
                    Add-AcceptanceFailure "deployedPluginPath 指向的部署实物不存在：$depPath（部署身份必须对实物校验）"
                }
                else {
                    $depActual = (Get-FileHash -LiteralPath $depPath -Algorithm SHA256).Hash
                    Test-Acceptance ($depActual -eq $declaredDep.ToUpperInvariant()) `
                        "sourceIdentity.deployedPluginSha256 与部署实物不符：声明 $($declaredDep.ToUpperInvariant()) 实物 $depActual（$depPath）"
                }
            }
        }

        # (3) 候选与部署是两件产物：若两者解析到**同一个物理文件**，就是互相顶替。
        #     必须先把候选（repo 内相对路径）解析成绝对路径再比，否则「相对 vs 绝对」
        #     的同一文件会被当成两个不同路径而漏判。
        if ($null -ne $depField -and $null -ne $candPathField -and $null -ne $depPathField) {
            $candAbs = $null
            $cStructural = $false
            $cResolved = Resolve-InRepoPath -Rel "$($candPathField.Value)" -Root $Root -Label '候选 DLL 路径' -Structural ([ref]$cStructural)
            if ($cResolved) { $candAbs = [System.IO.Path]::GetFullPath($cResolved) }
            $depAbs = [System.IO.Path]::GetFullPath("$($depPathField.Value)")
            $candIsDep = ($null -ne $candAbs) -and
                [string]::Equals($candAbs, $depAbs, [System.StringComparison]::OrdinalIgnoreCase)
            Test-Acceptance (-not $candIsDep) `
                "candidatePluginPath 与 deployedPluginPath 指向同一文件：候选（build 产物）与部署（游戏目录现役）是两件不同产物，不许互相顶替"
        }
    }

    # --- 接受状态：只验证「字段与证据自洽」，不把某个版本号钉成永恒常量 ---------
    #
    # 旧写法硬编码 candidateAccepted 必须 false、lastAcceptedNative 必须是 'V47'。
    # 那会**永久拒绝**后续任何合法的已接受检查点：下一轮真的接受了 V48，矩阵如实
    # 写 V48 反而被判非法，等于用检查器冻结历史。这与「按实时状态接续」直接冲突。
    #
    # 正确做法：字段必须有、必须自洽，并与本矩阵的实际证据对齐：
    #   * candidateAccepted 必须是布尔；若为 true，则本矩阵必须至少有一行
    #     status=verified-native/verified-live（否则「已接受」没有任何行为证据支撑）。
    #   * lastAcceptedNative 必须是非空字符串；若它等值于本矩阵声明的候选版本，
    #     则 candidateAccepted 必须为 true（自洽性）。
    #   * 若声明了 acceptedCheckpointPath（接受记录/证据文件），则必须存在且哈希匹配。
    # 具体是 V47 还是 V48 由**文档与证据**决定，不由检查器写死。
    $accField = $declaredIdentity.PSObject.Properties['candidateAccepted']
    Test-Structural ($null -ne $accField) "sourceIdentity 缺 candidateAccepted"
    if ($null -ne $accField) {
        Test-Structural ($accField.Value -is [bool]) `
            "sourceIdentity.candidateAccepted 必须是布尔值，实际：$($accField.Value)"
    }
    $nativeField = $declaredIdentity.PSObject.Properties['lastAcceptedNative']
    Test-Structural ($null -ne $nativeField -and -not [string]::IsNullOrWhiteSpace("$($nativeField.Value)")) `
        "sourceIdentity 缺 lastAcceptedNative（必须声明最近已接受的原生检查点）"

    # 自洽 1：自称已接受，就必须有闭环行为证据支撑。
    if ($null -ne $accField -and $accField.Value -is [bool] -and $accField.Value -eq $true) {
        $acceptedEvidence = @($rows | Where-Object {
                $null -ne $_ -and ($_ -is [psobject]) -and
                ($_.PSObject.Properties.Name -contains 'status') -and
                (@('verified-native', 'verified-live') -contains "$($_.status)")
            })
        Test-Acceptance ($acceptedEvidence.Count -ge 1) `
            "sourceIdentity.candidateAccepted=true，但没有任何一行 status 为 verified-native/verified-live（已接受必须有行为证据，不能只靠自称）"
    }

    # 自洽 2：候选被标记为「已接受」与「最近已接受检查点」不该互相矛盾。
    if ($null -ne $accField -and $null -ne $nativeField) {
        $acceptedName = "$($nativeField.Value)"
        $candNameField = $declaredIdentity.PSObject.Properties['candidateVersion']
        if ($null -ne $candNameField) {
            $candName = "$($candNameField.Value)"
            if (-not [string]::IsNullOrWhiteSpace($candName) -and $candName -eq $acceptedName) {
                Test-Structural ($accField.Value -eq $true) `
                    "candidateVersion=$candName 与 lastAcceptedNative 同名，却标 candidateAccepted=$($accField.Value)（自相矛盾）"
            }
        }
    }

    # 可选：接受记录/证据文件的真实绑定（给了就必须对实物）。
    $acceptedPathField = $declaredIdentity.PSObject.Properties['acceptedCheckpointPath']
    if ($null -ne $acceptedPathField -and -not [string]::IsNullOrWhiteSpace("$($acceptedPathField.Value)")) {
        $acceptedRel = "$($acceptedPathField.Value)"
        $acceptedShaField = $declaredIdentity.PSObject.Properties['acceptedCheckpointSha256']
        Test-Structural ($null -ne $acceptedShaField -and "$($acceptedShaField.Value)" -match '^[0-9A-Fa-f]{64}$') `
            "声明了 acceptedCheckpointPath 就必须同时给出 64 位 acceptedCheckpointSha256"
        $accStructural = $false
        $accFull = Resolve-InRepoPath -Rel $acceptedRel -Root $Root -Label '接受记录' -Structural ([ref]$accStructural)
        if ($null -eq $accFull -or -not (Test-Path -LiteralPath $accFull -PathType Leaf)) {
            Add-AcceptanceFailure "acceptedCheckpointPath 指向的接受记录不存在：$acceptedRel"
        }
        elseif ($null -ne $acceptedShaField) {
            $accActual = (Get-FileHash -LiteralPath $accFull -Algorithm SHA256).Hash
            Test-Acceptance ($accActual -eq "$($acceptedShaField.Value)".ToUpperInvariant()) `
                "acceptedCheckpointSha256 与接受记录实物不符：声明 $($acceptedShaField.Value) 实物 $accActual（$acceptedRel）"
        }
    }
}

# --- 4. 逐行校验 --------------------------------------------------------------
$lineCache = @{}
$seenIds = @{}
$groupCounts = @{}
foreach ($g in $ValidGroups) { $groupCounts[$g] = 0 }

$requiredFields = @('id', 'group', 'visible', 'entry', 'nativeMeta', 'authority', 'copy',
    'recovery', 'presentation', 'evidence', 'gapClass', 'status', 'productGap')

foreach ($row in @($rows)) {
    $script:RowCount = $script:RowCount + 1
    $names = @($row.PSObject.Properties.Name)
    $id = if ($names -contains 'id') { "$($row.id)" } else { "<row $($script:RowCount) 无 id>" }

    $missing = @()
    foreach ($field in $requiredFields) {
        if ($names -notcontains $field) { $missing += $field }
    }
    if ($missing.Count -gt 0) {
        # 缺字段就是结构无效。这里直接跳过本行后续取值——StrictMode 下读缺失属性
        # 会抛未处理异常，检查器必须稳定地给出 NON-PASS(3) 而不是崩。
        Add-StructuralFailure "行 $id 缺字段：$($missing -join ', ')"
        continue
    }

    $group = "$($row.group)"
    Test-Structural ($ValidGroups -contains $group) "行 $id 的 group 非法：$group"
    if ($ValidGroups -contains $group) { $groupCounts[$group] = [int]$groupCounts[$group] + 1 }

    Test-Structural (-not $seenIds.ContainsKey($id)) "行 id 重复：$id"
    $seenIds[$id] = $true

    $gapClass = "$($row.gapClass)"
    Test-Structural ($ValidGapClasses -contains $gapClass) "行 $id 的 gapClass 非法：$gapClass"

    $status = "$($row.status)"
    Test-Structural ($ValidStatuses -contains $status) "行 $id 的 status 非法：$status"

    Test-Structural (-not [string]::IsNullOrWhiteSpace("$($row.visible)")) "行 $id 缺玩家可见行为描述"
    Test-Structural (-not [string]::IsNullOrWhiteSpace("$($row.productGap)")) "行 $id 缺 productGap 说明"

    # 入口与四段链路：必须可解析到真实文件与行号
    Test-SourceReference -Reference "$($row.entry)" -Root $Root -Label "行 $id entry" -LineCache $lineCache | Out-Null
    foreach ($seg in @('authority', 'copy', 'recovery', 'presentation')) {
        $value = "$($row.$seg)"
        if ([string]::IsNullOrWhiteSpace($value)) {
            Add-Failure "行 $id 的 $seg 为空（未知请显式写 unknown）"
            continue
        }
        Test-SourceReference -Reference $value -Root $Root -Label "行 $id $seg" -LineCache $lineCache | Out-Null
    }

    # gapClass 与 status 的相容性
    if ($ValidGapClasses -contains $gapClass -and $ValidStatuses -contains $status) {
        $allowed = $AllowedStatusByGapClass[$gapClass]
        Test-Check ($allowed -contains $status) `
            "行 $id gapClass=$gapClass 不允许 status=$status（退役/缺失/未验证不得标成已完成）"
    }

    # 原生证据的硬约束
    if ($status -eq 'verified-native' -or $status -eq 'verified-live') {
        Test-Acceptance ($NativeEvidenceAllowed -contains $gapClass) `
            "行 $id 声称 $status 但 gapClass=$gapClass（未经原生验收不得标成已验证）"
        $evNames = if ($row.evidence) { $row.evidence.PSObject.Properties.Name } else { @() }
        Test-Acceptance ($evNames -contains 'nativePoint') "行 $id 声称 $status 但缺 evidence.nativePoint"
        Test-Acceptance ($evNames -contains 'nativeArtifactSha256') "行 $id 声称 $status 但缺 evidence.nativeArtifactSha256"
        if ($evNames -contains 'nativeArtifactSha256') {
            $nas = "$($row.evidence.nativeArtifactSha256)"
            Test-Acceptance ($nas -match '^[0-9A-Fa-f]{64}$') `
                "行 $id 的 nativeArtifactSha256 不是 64 位十六进制"
            if ($nas -match '^[0-9A-Fa-f]{64}$') {
                # 原生产物哈希必须精确绑定本行的原生对象：
                #   * 必须显式声明 nativeArtifactPath；
                #   * 该文件必须真实存在；
                #   * 其实际 SHA256 必须等于 nativeArtifactSha256。
                # 禁止「身份表里随便哪个文件对上就算」以及「没有身份表就跳过」。
                $napRel = if ($evNames -contains 'nativeArtifactPath') { "$($row.evidence.nativeArtifactPath)" } else { $null }
                if (-not $napRel) {
                    Add-AcceptanceFailure "行 $id 声称 $status 但缺 evidence.nativeArtifactPath（nativeArtifactSha256 必须精确绑定本行的原生实物文件）"
                }
                else {
                    $structural = $false
                    $napFull = Resolve-InRepoPath -Rel $napRel -Root $Root -Label "行 $id nativeArtifactPath" -Structural ([ref]$structural)
                    if ($null -eq $napFull -or -not (Test-Path -LiteralPath $napFull -PathType Leaf)) {
                        Add-AcceptanceFailure "行 $id 的 nativeArtifactPath 实物不存在：$napRel（缺实际对象即非通过）"
                    }
                    else {
                        $napActual = (Get-FileHash -LiteralPath $napFull -Algorithm SHA256).Hash
                        Test-Acceptance ($napActual -eq $nas.ToUpperInvariant()) `
                            "行 $id 的 nativeArtifactSha256 与本行原生实物不符：声明 $nas 实物 $napActual（$napRel）"
                    }
                }
            }
        }
        if ($evNames -contains 'nativePoint') {
            # 原生证据点**不允许** none/unknown：它必须指向真实可解析的位置，
            # 否则「原生行为被证明」就成了空话。这与独立 nativeArtifactPath 是两码事：
            # 前者是证据点，后者是产物绑定，两者都必须真实存在。
            Test-SourceReference -Reference "$($row.evidence.nativePoint)" -Root $Root `
                -Label "行 $id evidence.nativePoint" -LineCache $lineCache -AllowUnknown $false | Out-Null
        }
        else {
            Test-Acceptance $false "行 $id 声称 $status 但缺 evidence.nativePoint"
        }
    }

    # 证据结构：points / sourceHash / appliesTo 三件套，全部对实物强绑定
    if ($names -contains 'evidence') {
        $ev = $row.evidence
        Test-Structural ($null -ne $ev) "行 $id 的 evidence 为空"
        $evNames = if ($ev) { @($ev.PSObject.Properties.Name) } else { @() }

        # --- points：每条必须是真实 文件:行号，且不许用 none/unknown 充数 ---
        $realPoints = @()
        if ($evNames -contains 'points') {
            $points = @($ev.points)
            Test-Structural ($points.Count -ge 1) "行 $id 的 evidence.points 为空（不许用文件存在或断言计数冒充）"
            foreach ($p in $points) {
                $ps = "$p".Trim()
                if ($ps -eq 'none' -or $ps -eq 'unknown') {
                    # P1：unknown 不是证据。它使本行「无有效证据」→ 机制验收不通过。
                    continue
                }
                Test-SourceReference -Reference $ps -Root $Root `
                    -Label "行 $id evidence.point" -LineCache $lineCache | Out-Null
                if ($ps -match '^(?<path>[^:]+):\d+') {
                    $realPoints += ($Matches['path'].Trim() -replace '\\', '/')
                }
            }
        }
        else {
            Add-StructuralFailure "行 $id 的 evidence 缺 points"
        }
        Test-Acceptance ($realPoints.Count -ge 1) `
            "行 $id 没有可验证的证据点（points 全为 none/unknown 或为空）"

        # --- sourceHash：每一个证据文件都必须各自绑定实物哈希（禁止 OR） ---
        # 旧写法用 anyMatch：多个证据点里只要有一个匹配就放行，其余可以陈旧或指错
        # 源码。这里改成「逐文件全绑定」——声明哈希必须与每个证据文件的实物哈希
        # 一致；不能一致就必须显式声明唯一 primaryEvidencePath，并由完整身份表为
        # 其余输入背书。任何一条不成立即验收失败。
        if ($evNames -contains 'sourceHash') {
            $sha = "$($ev.sourceHash)"
            $shaOk = ($sha -match '^[0-9A-Fa-f]{64}$')
            Test-Structural $shaOk "行 $id 的 evidence.sourceHash 不是 64 位十六进制：$sha"

            $primary = if ($evNames -contains 'primaryEvidencePath') { "$($ev.primaryEvidencePath)" } else { $null }

            if ($shaOk -and $realPoints.Count -ge 1) {
                $upper = $sha.ToUpperInvariant()
                $uniquePoints = @($realPoints | Select-Object -Unique)

                # 每个证据文件的实际哈希
                $pointHashes = @{}
                foreach ($rp in $uniquePoints) {
                    $structural = $false
                    $full = Resolve-InRepoPath -Rel $rp -Root $Root -Label "行 $id evidence" -Structural ([ref]$structural)
                    if ($null -eq $full -or -not (Test-Path -LiteralPath $full -PathType Leaf)) { continue }
                    $pointHashes[$rp] = (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash
                }

                if ($primary) {
                    # 显式主证据路径：主文件必须匹配声明哈希，其余证据点必须在身份表里
                    # 有各自的、与实物一致的哈希记录。
                    $structural = $false
                    $primaryFull = Resolve-InRepoPath -Rel $primary -Root $Root -Label "行 $id primaryEvidencePath" -Structural ([ref]$structural)

                    # primaryEvidencePath 必须**就是 points 里的某一条**：否则它可以指向一个
                    # 与证据无关的文件，把 sourceHash 变成自说自话的假声明。
                    $primaryKeyLoose = ($primary -replace '\\', '/').Trim()
                    $pointsKeys = @($realPoints | ForEach-Object { ($_ -replace '\\', '/').Trim() })
                    $primaryInPoints = $false
                    foreach ($pk in $pointsKeys) {
                        if ([string]::Equals($pk, $primaryKeyLoose, [System.StringComparison]::OrdinalIgnoreCase)) { $primaryInPoints = $true; break }
                    }
                    Test-Acceptance $primaryInPoints `
                        "行 $id 的 primaryEvidencePath=$primary 不在 evidence.points 之内（主证据必须是证据点之一，不许另指无关文件）"

                    if ($null -eq $primaryFull -or -not (Test-Path -LiteralPath $primaryFull -PathType Leaf)) {
                        Add-StructuralFailure "行 $id 的 primaryEvidencePath 不存在：$primary"
                    }
                    else {
                        $primaryActual = (Get-FileHash -LiteralPath $primaryFull -Algorithm SHA256).Hash
                        Test-Acceptance ($primaryActual -eq $upper) `
                            "行 $id 的 evidence.sourceHash 与 primaryEvidencePath 实物不符：声明 $sha 实物 $primaryActual（$primary）"
                    }
                    $primaryKey = $primary -replace '\\', '/'
                    foreach ($rp in $uniquePoints) {
                        $key = $rp -replace '\\', '/'
                        if ($key -eq $primaryKey) { continue }
                        if (-not $identityFiles.ContainsKey($key)) {
                            Add-AcceptanceFailure "行 $id 的非主证据 $key 未出现在身份表中（primaryEvidencePath 模式下其余输入必须由完整身份表背书）"
                            continue
                        }
                        if ($pointHashes.ContainsKey($rp)) {
                            Test-Acceptance ($identityFiles[$key] -eq $pointHashes[$rp]) `
                                "行 $id 的非主证据 $key 身份表哈希与实物不符：身份表 $($identityFiles[$key]) 实物 $($pointHashes[$rp])"
                        }
                    }
                }
                else {
                    # 没有 primaryEvidencePath：
                    # - 单证据点：声明哈希必须绑定该文件的实物。
                    # - 多证据点：**强制要求** primaryEvidencePath（见下方硬失败），因为此时
                    #   sourceHash 无法同时等于多个不同文件的哈希，若不指定主文件，它就
                    #   退化成一条谁都不比的假声明。这一点必须显式失败，不许默默忽略。
                    if ($uniquePoints.Count -eq 1) {
                        $only = $uniquePoints[0]
                        if ($pointHashes.ContainsKey($only)) {
                            Test-Acceptance ($pointHashes[$only] -eq $upper) `
                                "行 $id 的 evidence.sourceHash 与实物不符：声明 $sha 实物 $($pointHashes[$only])（$only）"
                        }
                    }
                    else {
                        Add-AcceptanceFailure "行 $id 有 $($uniquePoints.Count) 个证据点却没有 primaryEvidencePath：sourceHash 在这种形状下无法参与任何比对，等同于被忽略的假声明（多文件必须显式声明主证据）"
                    }
                }
            }
            elseif ($shaOk) {
                Add-AcceptanceFailure "行 $id 的 evidence.sourceHash 无法对实物校验（没有有效证据点）"
            }
        }
        else {
            # 没有源码哈希就等于没绑定源码身份，机制验收不通过
            Add-AcceptanceFailure "行 $id 的 evidence 缺 sourceHash（必须对实物源码强绑定，不许只写文件存在）"
        }

        # --- appliesTo：必须等于「受审源基线」，而不是矩阵自己的声明 -----------
        # 受审源基线由 -ExpectedHead（显式冻结）给出；未给出时退而核实该提交在仓库中
        # 真实存在（git cat-file -e，记为「未冻结」）——见上方 $script:AuthorityHead。
        # 注意：这里比的是**受审基线**，不是执行时 HEAD（两者语义不同，见上文拆分）。
        # 若基线完全无法核实，本行属于未验证，不能因为与自声明一致就放行。
        if ($evNames -contains 'appliesTo') {
            $applies = "$($ev.appliesTo)"
            Test-Structural ($applies -match '^[0-9a-f]{40}$') `
                "行 $id 的 evidence.appliesTo 不是 40 位十六进制提交：$applies"
            if ($applies -match '^[0-9a-f]{40}$') {
                if ($script:AuthorityHead) {
                    Test-Acceptance ($applies -eq $script:AuthorityHead) `
                        "行 $id 的 evidence.appliesTo=$applies 与受审源基线不符（基线=$($script:AuthorityHead)）——证据必须作用于被审定的那份源码，不能只跟矩阵自声明的提交对齐"
                }
                else {
                    Add-AcceptanceFailure "行 $id 的 evidence.appliesTo=$applies 无法核实（没有可用的受审源基线；声明不许自比）"
                }
            }
        }
        else {
            Add-AcceptanceFailure "行 $id 的 evidence 缺 appliesTo（证据必须声明适用于哪个源码身份）"
        }
    }
    else {
        Add-StructuralFailure "行 $id 缺 evidence 字段"
    }

    # 退役输入不得声称完成，且必须写明还缺什么
    if ($gapClass -eq 'input-retired') {
        Test-Acceptance ($status -notmatch '^verified-') `
            "行 $id 标 input-retired 却声称 status=$status（退役输入永不算已验证）"
        $pg = "$($row.productGap)"
        # input-retired 的含义是「不能据旧输入证明当前实现」，**不是**「历史结论作废」。
        # 所以只禁止把旧输入当成当前实现已完成的证明，不禁止陈述历史事实。
        Test-Acceptance ($pg -notmatch '(?i)(据|由|按)?\s*(旧输入|退役输入|旧产物)[^\n]{0,20}(证明|佐证|可用|有效)') `
            "行 $id 标 input-retired 却声称旧输入可用于证明当前实现"
    }
}

# --- 5. 八组覆盖：每组至少一行，不许整组缺失 ---------------------------------
foreach ($g in $ValidGroups) {
    Test-Check ($groupCounts[$g] -ge 1) "矩阵缺组：$g（八组必须齐全）"
}

# --- 6. 禁止伪分母：旧项与旧观察数不得作为分母或完成率 ------------------------
# 注意：矩阵正文里出现「禁止完成率」这类纪律声明是允许的；这里只抓真正的伪分母
# 用法（旧观察数被当作分母/完成率的分子分母），不做关键词一刀切。
$bannedDenominator = [regex]::IsMatch($text, '(?i)(分母|denominator)[^\n]{0,40}(83|644550|379556|1353035|86358|168862)\s*(项|条|个)?\s*(的)?\s*(机制|分母|完成)')
Test-Acceptance (-not $bannedDenominator) "矩阵把旧项/旧观察数当作分母"
$bannedCount = [regex]::IsMatch($text, '(?i)(assert(ion)?\s*count|断言(数|计数))[^\n]{0,30}(证明|proves|等价于完成|当完成)')
Test-Acceptance (-not $bannedCount) "矩阵用断言计数证明完成"

# --- 结果（结构有效性与机制验收严格分离） -------------------------------------
$structurallyValid = ($script:StructuralFailures.Count -eq 0)

# 机制验收硬门禁：只要矩阵里还存在「尚未被真实行为证明」的行，机制验收就绝不允许
# 通过。源码文件存在、哈希对得上，都只说明「引用绑对了」，不说明「行为被证明了」。
# 这三件事必须分开算，各自可独立通过/失败：
#   * 结构有效（structure） = 字段齐全、枚举合法、引用可解析、身份自洽 —— 属结构侧。
#   * 引用绑定（binding）   = 声明的文件/哈希/提交确实对得上实物       —— 属结构侧。
#   * 行机制验收（acceptance）= 该可见行为的 status 真的被证据证明过    —— 属验收侧。
#
# 行机制验收是「可满足」的：一行的 status 属于 $AcceptanceClosedStatuses
# （verified-native / verified-live，且原生证据字段另经硬校验）即视为该行闭环。
# gapClass 只是「这行原本缺什么」的分类标签，不参与「是否已验收」的判定——
# 否则把 gapClass 全集当成"永不通过"，门禁就变成永假，正控永远无法变绿，
# 那是闭眼拒，不是门禁。
#
# 因此下列任一情况出现，acceptancePass 强制为 false（即便每一条引用都绑对了）：
#   - 存在任何一行的 status 不在 $AcceptanceClosedStatuses 内（未经真实行为证明）；
#   - 矩阵一行都没有（空矩阵不得算通过）；
#   - denominator 不是 unknown 却拿旧计数充数（伪分母一律非通过）；
#   - overallGoalComplete 被矩阵自己声称为 true（分母未知时不许自称全 Goal 完成）。
$AcceptanceClosedStatuses = @(
    'verified-native',
    'verified-live'
)
$openRows = New-Object System.Collections.Generic.List[string]
$closedRows = New-Object System.Collections.Generic.List[string]
$rowTotal = 0
foreach ($row in @($rows)) {
    if ($null -eq $row -or -not ($row -is [psobject])) { continue }
    $props = $row.PSObject.Properties
    if ($null -eq $props) { continue }
    $names = @($props.Name)
    if ($names -notcontains 'status' -or $names -notcontains 'id') { continue }
    $rowTotal++
    $st = "$($row.status)"
    $gc = if ($names -contains 'gapClass') { "$($row.gapClass)" } else { '' }
    if ($AcceptanceClosedStatuses -contains $st) {
        $closedRows.Add("$($row.id) [status=$st gapClass=$gc]") | Out-Null
    }
    else {
        $openRows.Add("$($row.id) [status=$st gapClass=$gc]") | Out-Null
    }
}
Test-Acceptance ($rowTotal -ge 1) "矩阵没有任何可验收的行（空矩阵不得算通过）"
Test-Acceptance ($openRows.Count -eq 0) `
    "机制验收不得通过：仍有 $($openRows.Count)/$rowTotal 行未经真实行为证明（源码存在与引用绑定不等于行为被证明）：$((@($openRows) | Select-Object -First 6) -join '; ')$(if($openRows.Count -gt 6){' …'})"

# 分母未知时，任何「整体完成」的自称都无效。
if ($parsedDoc) {
    $ogc = $parsedDoc.PSObject.Properties['overallGoalComplete']
    if ($ogc) {
        Test-Acceptance ($ogc.Value -ne $true) `
            "矩阵自称 overallGoalComplete=true，但分母未知，整体完成不可由本矩阵推定"
    }
}

$acceptancePass = ($script:Failures.Count -eq 0)
$verdict = if (-not $structurallyValid) { 'INVALID' } elseif ($acceptancePass) { 'PASS' } else { 'NON-PASS' }

$result = [ordered]@{
    matrix              = $Matrix
    repoRoot            = $Root
    groups              = $groupCounts
    rowCount            = $script:RowCount
    checkCount          = $script:Checks
    structurallyValid   = $structurallyValid
    acceptancePass      = $acceptancePass
    openAcceptanceRows  = @($openRows)
    closedAcceptanceRows = @($closedRows)
    reviewedBaseline    = $script:AuthorityHead
    baselineFrozen      = $script:BaselineFrozen
    runtimeHead         = $script:RuntimeHead
    matrixBehindHead    = ($null -ne $script:RuntimeHead -and $null -ne $script:AuthorityHead -and $script:RuntimeHead -ne $script:AuthorityHead)
    structuralFailures  = @($script:StructuralFailures)
    failures            = @($script:Failures)
    verdict             = $verdict
}

if ($AsJson) {
    ($result | ConvertTo-Json -Depth 8) | Write-Output
}
else {
    Write-Output "MATRIX   = $Matrix"
    Write-Output "REPO     = $Root"
    Write-Output "ROWS     = $($script:RowCount)"
    Write-Output "CHECKS   = $($script:Checks)"
    Write-Output "GROUPS   = $((($ValidGroups | ForEach-Object { "$_=$($groupCounts[$_])" }) -join ' '))"
    Write-Output "VERDICT  = $verdict"
    Write-Output "BASELINE = $($script:AuthorityHead)$(if($script:BaselineFrozen){'（冻结）'}else{'（仓库存在，未冻结）'})"
    Write-Output "HEAD     = $($script:RuntimeHead)（执行时；不要求等于受审基线）"
    if (-not $structurallyValid) {
        Write-Output "  [结构无效 $($script:StructuralFailures.Count) 项]"
        foreach ($f in $script:StructuralFailures) { Write-Output "  - $f" }
    }
    if (-not $acceptancePass) {
        Write-Output "  [验收未通过 $($script:Failures.Count) 项]"
        foreach ($f in $script:Failures) { Write-Output "  - $f" }
    }
}

# 0 = 结构有效且机制验收通过；1 = 结构有效但机制未通过；3 = 结构无效。
if (-not $structurallyValid) { exit 3 }
if ($acceptancePass) { exit 0 } else { exit 1 }
