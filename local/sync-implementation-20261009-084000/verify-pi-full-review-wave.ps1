Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$ledger = $PSScriptRoot
$project = (Resolve-Path -LiteralPath (Join-Path $ledger '..\..')).Path
$out = Join-Path $ledger ('pi-full-review-validation-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
[void](New-Item -ItemType Directory -Path $out)
$tasks = @(
    @{ name = 'full-inventory'; task = 'task_375cd2ca236c'; dispatch = 'ctx_752e3b50ef8b'; expectedRows = 30 },
    @{ name = 'authority-recovery'; task = 'task_072196305140'; dispatch = 'ctx_10d258837493'; expectedRows = 39 },
    @{ name = 'presentation-readiness'; task = 'task_7dcd8636bd90'; dispatch = 'ctx_21215fc97b6b'; expectedRows = 61 },
    @{ name = 'native-acceptance'; task = 'task_b6e85e93579d'; dispatch = 'ctx_7ae76196eebe'; expectedRows = 34 }
)
function Identity([string]$Path) {
    $item = Get-Item -LiteralPath $Path
    @{ path = $item.FullName; size = $item.Length; sha256 = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash }
}
$result = [ordered]@{
    status = 'RUNNING'; meaning = 'report-input identity and accepted worker settlement only'
    nativeExecuted = $false; counterexamplesExecuted = $false; itemsClosed = 0
    reports = @(); script = Identity $PSCommandPath
}
try {
    $fleetRaw = & orca orchestration worker-list --run run_31e67095b23d --json
    if ($LASTEXITCODE -ne 0) { throw 'Orca worker-list failed' }
    $fleet = ($fleetRaw -join "`n") | ConvertFrom-Json
    if (-not $fleet.ok) { throw 'Orca worker-list rejected' }
    $fleet | ConvertTo-Json -Depth 50 | Set-Content -LiteralPath (Join-Path $out 'workers.json') -Encoding utf8NoBOM
    $result.fleet = Identity (Join-Path $out 'workers.json')
    $freeze = Join-Path $ledger 'progress-before-v45-20261010-194527-218.json'
    $currentProgress = Join-Path $project 'tools\sync_implementation_progress.json'
    $frozenProgress = Identity $freeze
    foreach ($task in $tasks) {
        $workers = @($fleet.result.workers | Where-Object { $_.dispatchId -ceq $task.dispatch })
        if ($workers.Count -ne 1 -or $workers[0].taskId -cne $task.task -or
            $workers[0].workerState -cne 'succeeded' -or $workers[0].dispatchStatus -cne 'completed' -or
            $workers[0].terminalState -cne 'released' -or $workers[0].resource.archive.status -cne 'captured') {
            throw "Unsettled or mismatched worker: $($task.name)"
        }
        $path = Join-Path $ledger ("pi-" + $task.name + '-review-20261010-1940.md')
        $record = [ordered]@{ name = $task.name; task = $task.task; dispatch = $task.dispatch
            report = Identity $path; inputs = @(); historicalProgress = @() }
        $result.reports += $record
        foreach ($line in Get-Content -LiteralPath $path) {
            # These reports publish Markdown identity tables, not executable manifests.
            if ($line -notmatch '^\|\s*`([^`]+)`[^|]*\|(?:\s*(\d+)\s*\|)?\s*`([A-Fa-f0-9]{64})`\s*\|$') { continue }
            $relative, $size, $hash = $Matches[1], $Matches[2], $Matches[3].ToUpperInvariant()
            $inputPath = if ($relative.StartsWith('L/')) {
                Join-Path $ledger $relative.Substring(2)
            } elseif ([IO.Path]::IsPathRooted($relative)) { $relative }
            else { Join-Path $project $relative }
            $actual = Identity $inputPath
            $entry = @{ observed = @{ path = $actual.path; sha256 = $hash }; current = $actual }
            if ($size) { $entry.observed.size = [long]$size }
            if ($actual.sha256 -ceq $hash -and (-not $size -or $actual.size -eq [long]$size)) {
                $record.inputs += $entry
            } elseif ($actual.path -ceq $currentProgress -and $hash -ceq $frozenProgress.sha256 -and
                      (-not $size -or [long]$size -eq $frozenProgress.size)) {
                $entry.retainedExactInput = $frozenProgress
                $record.historicalProgress += $entry
            } else { throw "Report input drift: $($task.name): $inputPath" }
        }
        $count = $record.inputs.Count + $record.historicalProgress.Count
        if ($count -ne $task.expectedRows -or $record.historicalProgress.Count -ne 1) {
            throw "Identity table row count: $($task.name): $count expected $($task.expectedRows)"
        }
    }
    $result.status = 'PASS'
} catch {
    $result.status = 'FAIL'
    $result.error = $_.Exception.Message
    throw
} finally {
    Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $out 'verify-pi-full-review-wave.ps1')
    $result | ConvertTo-Json -Depth 30 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
    [ordered]@{ status = $result.status; out = $out } | ConvertTo-Json -Compress | Write-Output
}
