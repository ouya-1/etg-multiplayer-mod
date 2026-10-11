param([switch]$Execute)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$snapshot = 'f57ff66de9e827a2a2ef5c0863ce9c5c8d4667fd'
$fixture = 'tests/fixtures/legacy-goal-20261008'
$planPath = Join-Path $root 'local/gitea-migration-20261011/document-retirement-plan.json'
$resultPath = Join-Path $root 'local/gitea-migration-20261011/document-retirement-result.json'
$catalogPath = Join-Path $root 'docs/history/catalog.json'

function Checked-Path([string]$Relative, [switch]$Missing) {
    $path = [IO.Path]::GetFullPath((Join-Path $root $Relative))
    if (-not $path.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "Outside document boundary: $Relative"
    }
    $ancestor = $path
    while ($ancestor) {
        if (Test-Path -LiteralPath $ancestor) {
            $item = Get-Item -LiteralPath $ancestor -Force
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Reparse point: $ancestor"
            }
        }
        $ancestor = Split-Path -Parent $ancestor
    }
    if (-not $Missing -and -not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Missing document: $path"
    }
    $path
}
function Hash([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
function Write-Fresh([string]$Path, $Value) {
    $stream = [IO.File]::Open($Path, [IO.FileMode]::CreateNew)
    $writer = [IO.StreamWriter]::new($stream, [Text.UTF8Encoding]::new($false))
    try { $writer.WriteLine(($Value | ConvertTo-Json -Depth 12)) } finally { $writer.Dispose() }
}
function Git-Identity([string]$Relative) {
    $blob = & git -C $root rev-parse "$snapshot`:$Relative"
    if ($LASTEXITCODE -ne 0) { throw "Document absent from verified Git snapshot: $Relative" }
    $actual = & git -C $root hash-object --no-filters -- (Checked-Path $Relative)
    if ($LASTEXITCODE -ne 0 -or $blob -cne $actual) {
        throw "Uncommitted document content must be reviewed first: $Relative"
    }
    [string]$blob
}

if (-not $Execute) {
    if (Test-Path -LiteralPath $planPath) { throw 'Retirement plan already exists' }
    $catalog = Get-Content -LiteralPath $catalogPath -Raw | ConvertFrom-Json
    $audit = Get-Content -LiteralPath (Join-Path $root 'tests/goal-audit.json') -Raw | ConvertFrom-Json
    $inputs = @($audit.tasks.evidence | Where-Object { $_ -like 'docs/*' } | Sort-Object -Unique) +
        @('GOAL.md', 'GOAL_HISTORY_2026-10-06_before_priority_cleanup.md')
    $retain = @($catalog.documents | Where-Object {
        $_.path -like 'docs/lobby-v1/review-tests/evidence/*'
    } | ForEach-Object { $_.path })
    $candidates = @($catalog.documents.path | Where-Object { $_ -notin $retain }) +
        @('GOAL.md', 'PROGRESS.md', 'PROJECT_STATUS.md',
          'docs/history/requirements-20261008.md', 'docs/history/root-status/archive-manifest.json') +
        @(Get-ChildItem -LiteralPath $root -File -Filter 'GOAL_HISTORY*.md' | ForEach-Object { $_.Name })
    $records = @(
        foreach ($relative in $candidates | Sort-Object -Unique) {
            $path = Checked-Path $relative
            $blob = Git-Identity $relative
            $file = Get-Item -LiteralPath $path
            $target = if ($relative -in $inputs) { "$fixture/$relative" } else { $null }
            [ordered]@{
                path = $relative
                sha256 = Hash $path
                bytes = $file.Length
                gitBlob = $blob
                action = $(if ($target) { 'fixture' } else { 'git-history-only' })
                fixturePath = $target
            }
        }
    )
    foreach ($record in $records | Where-Object fixturePath) {
        $destination = Checked-Path $record.fixturePath -Missing
        if (Test-Path -LiteralPath $destination) { throw "Fixture already exists: $destination" }
        $null = New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force
        Copy-Item -LiteralPath (Checked-Path $record.path) -Destination $destination
        if ((Hash $destination) -cne $record.sha256) { throw 'Fixture copy identity mismatch' }
    }
    $fixtureManifest = [ordered]@{
        schemaVersion = 1
        purpose = '仅供旧审核与覆盖率分析器的兼容测试，不是当前开发任务或验收分母。'
        archiveCommit = $snapshot
        inputs = @($records | Where-Object fixturePath)
    }
    Write-Fresh (Join-Path $root "$fixture/manifest.json") $fixtureManifest
    Write-Fresh $planPath ([ordered]@{
        schemaVersion = 1
        created = (Get-Date).ToString('o')
        project = $root
        archiveCommit = $snapshot
        currentBaseline = 'V47'
        reason = '用户明确废止九月及十月初旧计划；当前开发从 V47 继续。旧文从当前分支实际删除，原始字节保留于已回读验证的 Git 历史。'
        retainedRawEvidence = $retain
        records = $records
    })
    [pscustomobject]@{status='PREPARED'; files=$records.Count; fixtures=$inputs.Count; plan=$planPath}
    return
}

$plan = Get-Content -LiteralPath $planPath -Raw | ConvertFrom-Json
if ($plan.project -cne $root -or $plan.archiveCommit -cne $snapshot) { throw 'Plan boundary mismatch' }
if (Test-Path -LiteralPath $resultPath) { throw 'Retirement result already exists' }
if (@(Get-Process -Name EtG -ErrorAction SilentlyContinue).Count) { throw 'Game is running' }
foreach ($record in $plan.records) {
    $path = Checked-Path $record.path
    if ((Hash $path) -cne $record.sha256 -or (Git-Identity $record.path) -cne $record.gitBlob) {
        throw "Document changed after preparation: $($record.path)"
    }
    if ($record.fixturePath -and (Hash (Checked-Path $record.fixturePath)) -cne $record.sha256) {
        throw "Fixture changed: $($record.fixturePath)"
    }
}
$removed = [Collections.Generic.List[object]]::new()
$failure = $null
try {
    foreach ($record in $plan.records) {
        $path = Checked-Path $record.path
        if ((Hash $path) -cne $record.sha256) { throw "Deletion input drift: $path" }
        Remove-Item -LiteralPath $path -ErrorAction Stop
        if (Test-Path -LiteralPath $path) { throw "Document not removed: $path" }
        $removed.Add($record)
    }
    $catalog = [ordered]@{
        schemaVersion = 2
        scope = '已实际删除的旧文档恢复映射，不是待办清单。当前开发仅从 V47 或后续合法检查点继续。'
        archiveCommit = $snapshot
        records = $plan.records
        retainedRawEvidence = $plan.retainedRawEvidence
    }
    [IO.File]::WriteAllText($catalogPath, ($catalog | ConvertTo-Json -Depth 12) + "`n",
        [Text.UTF8Encoding]::new($false))
} catch { $failure = $_.ToString() } finally {
    $result = [ordered]@{
        status = $(if ($null -eq $failure) { 'PASS' } else { 'FAIL' })
        error = $failure
        removedFiles = $removed.Count
        removedBytes = ($removed | Measure-Object bytes -Sum).Sum
        fixtureFiles = @($plan.records | Where-Object fixturePath).Count
        archiveCommit = $snapshot
        planSha256 = Hash $planPath
        productChanged = $false
        nativeExecuted = $false
    }
    Write-Fresh $resultPath $result
    $result
}
if ($failure) { throw $failure }
