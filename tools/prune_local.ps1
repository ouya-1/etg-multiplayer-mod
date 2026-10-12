[CmdletBinding()]
param(
    [string]$ProjectRoot = (Split-Path $PSScriptRoot -Parent),
    [string]$Before,
    [string]$ApplyPlan,
    [string]$ReviewManifest,
    [string]$PrepareManifest,
    [string]$ApprovePlanSha256,
    [switch]$ConfirmQuiescent,
    [string]$InspectPlan
)

# local/ 的统一审查入口。日期/扩展名仅用于盘点，不构成删除授权。
# schema 2 和只读清单始终不授权删除；schema 3 另需逐文件用途审查、
# 精确计划哈希、静默确认和同一排他句柄复验/删除。详见 Issue #20。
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
$mutex = $null
$mutexHeld = $false
$executionMode = $false
$result = [ordered]@{ schema = 2; status = 'BLOCKED'; applyEnabled = $false; approvedToDelete = $false; deletedCount = 0; deletedLogicalBytes = 0 }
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
        if (-not $PSBoundParameters.ContainsKey('ApprovePlanSha256') -or
            $ApprovePlanSha256 -cnotmatch '^[A-Fa-f0-9]{64}$' -or -not $ConfirmQuiescent) {
            throw 'APPLY_DISABLED_REVIEW_REQUIRED：旧计划不授权删除；schema 3 另需精确计划哈希和 ConfirmQuiescent。未读取目标。'
        }
        if ($PSBoundParameters.ContainsKey('Before') -or $PSBoundParameters.ContainsKey('ReviewManifest') -or
            $PSBoundParameters.ContainsKey('PrepareManifest') -or $PSBoundParameters.ContainsKey('InspectPlan')) {
            throw 'EXECUTION_MODE_PARAMETER_CONFLICT'
        }
    }
    $executionModes = @('PrepareManifest', 'ApplyPlan', 'InspectPlan' | Where-Object { $PSBoundParameters.ContainsKey($_) })
    if ($executionModes.Count) {
        if ($executionModes.Count -ne 1 -or $PSBoundParameters.ContainsKey('Before') -or
            $PSBoundParameters.ContainsKey('ReviewManifest') -or
            (-not $PSBoundParameters.ContainsKey('ApplyPlan') -and
                ($PSBoundParameters.ContainsKey('ApprovePlanSha256') -or $ConfirmQuiescent))) {
            throw 'EXECUTION_MODE_PARAMETER_CONFLICT'
        }
        $gitRoot = (Resolve-Path -LiteralPath (Split-Path $PSScriptRoot -Parent)).Path
        if ($project -cne $gitRoot) { throw 'EXECUTION_REQUIRES_TOOL_WORKSPACE_ROOT' }
        . (Join-Path $PSScriptRoot 'prune_local_admission.ps1')
        . (Join-Path $PSScriptRoot 'prune_local_execution.ps1')
        Initialize-PruneExecution
        $executionMode = $true
        $mutexName = 'Local\EtgPrune_' + [Convert]::ToHexString(
            [Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($project.ToUpperInvariant()))).Substring(0, 24)
        if (-not $PSBoundParameters.ContainsKey('InspectPlan')) {
            $mutex = [Threading.Mutex]::new($false, $mutexName)
            try { $mutexHeld = $mutex.WaitOne(0) }
            catch [Threading.AbandonedMutexException] { $mutexHeld = $true; throw 'PREVIOUS_EXECUTION_INTERRUPTED_INSPECT_REQUIRED' }
            if (-not $mutexHeld) { throw 'PRUNE_EXECUTION_ALREADY_RUNNING' }
        }
        if ($PSBoundParameters.ContainsKey('PrepareManifest')) {
            New-PruneExecutionPlan $PrepareManifest $project $gitRoot $receipt $result
        } elseif ($PSBoundParameters.ContainsKey('ApplyPlan')) {
            Invoke-PruneExecutionApply $ApplyPlan $ApprovePlanSha256.ToUpperInvariant() $project $gitRoot $receipt $result
        } else {
            Get-PruneExecutionAttempt $InspectPlan $project $result
        }
    } elseif ($PSBoundParameters.ContainsKey('ApprovePlanSha256') -or $ConfirmQuiescent) {
        throw 'EXECUTION_CONFIRMATION_WITHOUT_APPLY'
    } elseif ($PSBoundParameters.ContainsKey('ReviewManifest')) {
        if ($PSBoundParameters.ContainsKey('Before')) { throw 'REVIEW_MODE_PARAMETER_CONFLICT：截止只允许来自窄清单，不与大盘点参数混用。' }
        . (Join-Path $PSScriptRoot 'prune_local_admission.ps1')
        $result.admission = Invoke-PruneAdmission -ManifestPath $ReviewManifest -Project $project -GitRoot (Split-Path $PSScriptRoot -Parent)
        $result.status = $result.admission.status
    } else {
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
    }
} catch {
    $result.error = $_.Exception.Message
}
$result.completedAt = [datetime]::UtcNow.ToString('o')
if ($receipt) {
    try {
        $null = Assert-PrunePath $receipt $local $true
        $result.result = Join-Path $receipt 'result.json'
        if ($executionMode) {
            $receiptGuard = [PruneLocal.LeaseSet]::new($project)
            try {
                $receiptGuard.PinDirectory($receipt)
                Write-PruneDurableJson $result.result $result
            } finally { $receiptGuard.Dispose() }
        } else {
            $result | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $result.result -Encoding utf8NoBOM
        }
    } catch {
        $result.receiptError = '无法安全落盘；仅标准输出 BLOCKED 回执，不另选路径绕过。'
        $result.error = $result.receiptError
        $result.status = 'BLOCKED'
    }
}
if ($mutexHeld) { $mutex.ReleaseMutex() }
if ($mutex) { $mutex.Dispose() }
$result | ConvertTo-Json -Depth 12
if ($result.status -in @('BLOCKED', 'PARTIAL_FAILURE', 'INDETERMINATE')) { throw $result.error }
