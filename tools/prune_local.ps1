[CmdletBinding()]
param(
    [string]$ProjectRoot = (Split-Path $PSScriptRoot -Parent),
    [string]$Before,
    [string]$ApplyPlan
)

# local/ 的统一审查入口。日期/扩展名仅用于盘点，不构成删除授权。
# 当前 schema 2 只产生 PLAN_ONLY；Apply 无条件 BLOCKED，绝不重试旧策略拒绝。
# 恢复删除前必须另行审查逐文件生成来源、当前依赖、回退/活跃用途、
# 旧 BLOCKED 集合及进程/路径/身份的逐文件复验。详见 Issue #20。
$ErrorActionPreference = 'Stop'

function Assert-PrunePath([string]$Path, [string]$Root, [bool]$Directory) {
    $full = [IO.Path]::GetFullPath($Path)
    $prefix = [IO.Path]::GetFullPath($Root).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    if (-not $full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw "路径越界：$full"
    }
    $item = Get-Item -LiteralPath $full -Force
    if ([bool]$item.PSIsContainer -ne $Directory) { throw "路径类型错误：$full" }
    $current = $item
    while ($null -ne $current) {
        if (($current.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "拒绝重解析点：$($current.FullName)"
        }
        if ($current -is [IO.FileInfo]) { $current = $current.Directory }
        else { $current = $current.Parent }
    }
    return $item
}

function Get-PruneBatchDate([string]$Name) {
    # 支持 -20261012-01、-r1、-1629、-before 及原有 HHmmss-fff；只盘点。
    if ($Name -notmatch '^.+?-(?<date>\d{8})(?:-[a-zA-Z0-9]+)*$') { return $null }
    $date = [datetime]::MinValue
    if (-not [datetime]::TryParseExact($Matches.date, 'yyyyMMdd',
            [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::None, [ref]$date)) {
        return $null
    }
    return $date
}

function Get-PruneProcessObservation([string]$LocalRoot) {
    # 仅只读诊断。看不到命令行、相对工作目录、打开句柄等，不能据此授权 Apply。
    $processMatches = [Collections.Generic.List[object]]::new()
    $unknown = 0
    try {
        foreach ($p in Get-CimInstance Win32_Process -ErrorAction Stop) {
            if (-not $p.ExecutablePath -or -not $p.CommandLine) { $unknown++ }
            $text = "$($p.ExecutablePath) $($p.CommandLine)".Replace('/', '\')
            if ($text.IndexOf($LocalRoot.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase) -ge 0 -or
                $text -match '(?i)(?:^|[\s"''])local\\') {
                $processMatches.Add([ordered]@{ pid = $p.ProcessId; name = $p.Name })
            }
        }
        return [ordered]@{ status = 'OBSERVATION_ONLY'; matches = @($processMatches.ToArray()); unreadable = $unknown
            limitation = '命令行/工作目录/句柄及并发变化不能被完整排除；不得当成删除许可。' }
    } catch {
        return [ordered]@{ status = 'UNKNOWN'; matches = @(); unreadable = $null
            errorType = $_.Exception.GetType().FullName
            limitation = '进程查询失败；只读计划可继续，Apply 仍被禁用。' }
    }
}

$receipt = $null
$result = [ordered]@{ schema = 2; status = 'BLOCKED'; deletedCount = 0; deletedLogicalBytes = 0 }
try {
    if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
    $project = (Resolve-Path -LiteralPath $ProjectRoot).Path
    $local = (Resolve-Path -LiteralPath (Join-Path $project 'local')).Path
    $null = Assert-PrunePath $local $project $true
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
    $newReceipt = Join-Path $local "prune-$stamp"
    # 不覆盖旧计划、不复制脚本（旧复制脚本的默认 ProjectRoot 会指向错误根）。
    $null = New-Item -ItemType Directory -Path $newReceipt
    $receipt = $newReceipt
    $null = Assert-PrunePath $receipt $local $true
    if ($PSBoundParameters.ContainsKey('ApplyPlan')) {
        throw 'APPLY_DISABLED_REVIEW_REQUIRED：现有计划均不授权删除；先完成 Issue #20 执行准入审查。未读取或重试计划中的目标。'
    }
    $cutoff = [datetime]::MinValue
    if (-not [datetime]::TryParseExact($Before, 'yyyy-MM-dd',
            [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::None, [ref]$cutoff)) {
        throw 'PLAN 需要显式 -Before yyyy-MM-dd；没有默认删除截止日期。'
    }
    $review = [Collections.Generic.List[object]]::new()
    $reviewBytes = [long]0
    $retained = [Collections.Generic.List[object]]::new()
    $batches = [Collections.Generic.List[object]]::new()
    $excluded = [Collections.Generic.List[object]]::new()
    foreach ($batch in Get-ChildItem -LiteralPath $local -Directory -Force | Sort-Object Name) {
        $date = Get-PruneBatchDate $batch.Name
        if ($null -eq $date -or $date -ge $cutoff) {
            $excluded.Add([ordered]@{ path = $batch.FullName; reason = '无有效批次日期或不早于截止；未深入读取。' })
            continue
        }
        $null = Assert-PrunePath $batch.FullName $local $true
        $directBytes = [long]0
        $directCount = 0
        $nested = 0
        foreach ($file in Get-ChildItem -LiteralPath $batch.FullName -Force | Sort-Object Name) {
            if ($file.PSIsContainer) { $nested++; continue }
            $null = Assert-PrunePath $file.FullName $local $false
            $directBytes += $file.Length
            $directCount++
            if ($file.Extension.ToLowerInvariant() -in @('.exe', '.log', '.cs')) {
                $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
                $after = Get-Item -LiteralPath $file.FullName -Force
                if ($after.Length -ne $file.Length -or $after.LastWriteTimeUtc -ne $file.LastWriteTimeUtc) {
                    throw "盘点期间文件变化：$($file.FullName)"
                }
                $reviewBytes += $file.Length
                $review.Add([ordered]@{ path = $file.FullName; batch = $batch.Name; bytes = $file.Length
                    sha256 = $hash; disposition = 'REVIEW_REQUIRED'; deletable = $false
                    reason = '扩展名命中不证明工具生成、无当前依赖、无活跃用途或未曾策略阻塞。' })
            } else {
                $retained.Add([ordered]@{ path = $file.FullName; bytes = $file.Length; reason = '不属于本入口盘点扩展名；保留。' })
            }
        }
        $batches.Add([ordered]@{ batch = $batch.Name; date = $date.ToString('yyyy-MM-dd')
            directFileCount = $directCount; directLogicalBytes = $directBytes; uninspectedSubdirectories = $nested })
    }
    $plan = [ordered]@{ schema = 2; status = 'PLAN_ONLY'; createdAt = [datetime]::UtcNow.ToString('o')
        localRoot = $local; before = $cutoff.ToString('yyyy-MM-dd')
        script = [ordered]@{ path = $PSCommandPath; sha256 = (Get-FileHash -LiteralPath $PSCommandPath).Hash }
        applyEnabled = $false; count = 0; candidateLogicalBytes = 0; candidates = @()
        reviewCount = $review.Count; reviewLogicalBytes = $reviewBytes
        reviewRequired = @($review.ToArray()); retained = @($retained.ToArray()); batches = @($batches.ToArray())
        excludedBatches = @($excluded.ToArray()); processes = (Get-PruneProcessObservation $local)
        limitations = @('仅直接文件；子目录未深入检查，不代表已清理或无依赖。',
            '不判断手写/生成 .cs，不把旧 pin 当永久保留，也不把无引用当可删证明。',
            '所有旧 BLOCKED 不重试。需要另行审核执行准入，schema 1 计划不可应用。') }
    $planPath = Join-Path $receipt 'plan.json'
    $plan | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $planPath -Encoding utf8NoBOM
    $result.status = 'PLAN_ONLY'
    $result.plan = $planPath
    $result.reviewCount = $plan.reviewCount
    $result.reviewLogicalBytes = $plan.reviewLogicalBytes
    $result.inspectedBatches = $batches.Count
} catch {
    $result.error = $_.Exception.Message
}
$result.completedAt = [datetime]::UtcNow.ToString('o')
if ($receipt) {
    try {
        $null = Assert-PrunePath $receipt $local $true
        $result.result = Join-Path $receipt 'result.json'
        $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $result.result -Encoding utf8NoBOM
    } catch {
        $result.receiptError = '无法安全落盘；仅标准输出 BLOCKED 回执，不另选路径绕过。'
        $result.error = $result.receiptError
        $result.status = 'BLOCKED'
    }
}
$result | ConvertTo-Json -Depth 6
if ($result.status -eq 'BLOCKED') { throw $result.error }
