[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$run = 'run_b65f0cca9a6b'
$coordinator = 'term_d0dfd485-d309-4035-8cc1-42d1890b23d3'
$out = Join-Path $PSScriptRoot ('pi-quota-settlement-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$utf8 = [Text.UTF8Encoding]::new($false)
function Record([string]$Name, $Value) {
    $path = Join-Path $out $Name
    $stream = [IO.File]::Open($path, 'CreateNew', 'Write', 'None')
    try {
        $bytes = $utf8.GetBytes(($Value | ConvertTo-Json -Depth 40) + "`n")
        $stream.Write($bytes, 0, $bytes.Length)
    } finally { $stream.Dispose() }
}
function Orca-Json([string[]]$Arguments) {
    $text = & orca @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Orca command failed: $Arguments" }
    $value = ($text -join "`n") | ConvertFrom-Json
    if (-not $value.ok) { throw "Orca rejected command: $Arguments" }
    return $value
}
$before = Orca-Json @('orchestration', 'worker-list', '--run', $run, '--json')
Record 'fleet-before.json' $before
$inbox = Orca-Json @('orchestration', 'check', '--terminal', $coordinator, '--json')
Record 'inbox-before.json' $inbox
if ($inbox.result.count -ne 0) { throw 'Process pending deliveries before settlement.' }
$workers = @(
    @{task='task_02256d26b915'; dispatch='ctx_f8b5f0bd4460'; terminal='term_d9d54c7b-346c-4b0f-899d-489d05953b96'},
    @{task='task_1c0ad90f9d96'; dispatch='ctx_1e4ebe4fa425'; terminal='term_04d20867-67a2-41d8-85bb-10627b6ed916'},
    @{task='task_ff043528f21d'; dispatch='ctx_bcf778b12f17'; terminal='term_15cdf6ac-57aa-484b-bad3-96bdef73d062'}
)
foreach ($worker in $workers) {
    $row = @($before.result.workers | Where-Object dispatchId -eq $worker.dispatch)
    if ($row.Count -ne 1 -or $row[0].taskId -ne $worker.task -or
        $row[0].agentTerminalHandle -ne $worker.terminal -or
        $row[0].resource.ownershipState -ne 'owned') {
        throw "Exact supervised ownership not established: $($worker.dispatch)"
    }
    $read = Orca-Json @('orchestration', 'worker-read', '--dispatch', $worker.dispatch, '--limit', '24', '--json')
    Record ($worker.dispatch + '-final-output.json') $read
    $tail = $read.result.terminal.tail -join "`n"
    if ($tail -notmatch 'agentrouter API error \(402\)' -or
        $tail -notmatch 'Budget pool quota has been exhausted' -or
        $read.result.projection.stage.activity -ne 'done') {
        throw "Positive final-turn quota failure missing: $($worker.dispatch)"
    }
    # The observed final provider error is positive stop evidence, not silence.
    $stop = Orca-Json @('orchestration', 'worker-stop', '--dispatch', $worker.dispatch, '--json')
    Record ($worker.dispatch + '-stop.json') $stop
}
$after = Orca-Json @('orchestration', 'worker-list', '--run', $run, '--json')
Record 'fleet-after.json' $after
Record 'result.json' ([ordered]@{
    status='QUOTA_FAILURE_SETTLEMENT_RECORDED'
    time=(Get-Date).ToString('o')
    run=$run
    workers=$workers
    reason='Observed final agentrouter 402 Budget pool quota has been exhausted; no worker_done.'
    noRetryOrWake=$true
    noPoolOrProviderSwitch=$true
    evidenceAndOwnedWorkspaceFilesRetained=$true
    acceptedProductReportRemainsIndependentOfWorkerLifecycle=$true
    nextPermittedRefresh='2026-10-12T10:00:00+08:00'
})
Write-Output "QUOTA_SETTLEMENT $out"
