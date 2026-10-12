param(
    [Parameter(Mandatory)][string]$Plan,
    [Parameter(Mandatory)][string]$PlanHash,
    [Parameter(Mandatory)][string]$Signal,
    [ValidateSet('BeforeDelete', 'AfterDelete')][string]$PauseAt
)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$data = Get-Content -LiteralPath $Plan -Raw | ConvertFrom-Json -AsHashtable
foreach ($target in $data.targets) {
    if ($target.path -cnotmatch '^local/prune-execution-synthetic-[A-Za-z0-9-]+/(il-test|real-api-compile)\.log$') {
        throw 'INTERRUPTION_TEST_SYNTHETIC_TARGETS_ONLY'
    }
}
$signalPath = [IO.Path]::GetFullPath($Signal)
if (-not $signalPath.StartsWith((Join-Path $project 'local/prune-execution-tests-'), [StringComparison]::Ordinal) -or
    (Test-Path -LiteralPath $signalPath)) { throw 'INTERRUPTION_SIGNAL_SCOPE' }
$engine = Join-Path $project 'tools/prune_local_execution.ps1'
$pattern = if ($PauseAt -eq 'BeforeDelete') { '^\s*\$item\.lease\.DeleteVerified\(' }
    else { "^\s*Add-PruneEvent \`$journal 'DELETED_VERIFIED' \`$target$" }
$lines = @(Select-String -LiteralPath $engine -Pattern $pattern)
if ($lines.Count -ne 1) { throw 'INTERRUPTION_BREAKPOINT_NOT_UNIQUE' }
$global:PruneInterruptionSignal = $signalPath
$breakpoint = Set-PSBreakpoint -Script $engine -Line $lines[0].LineNumber -Action {
    $stream = [IO.FileStream]::new($global:PruneInterruptionSignal, [IO.FileMode]::CreateNew,
        [IO.FileAccess]::Write, [IO.FileShare]::Read)
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes('SYNTHETIC_EXECUTION_PAUSED')
        $stream.Write($bytes, 0, $bytes.Length)
        $stream.Flush($true)
    } finally { $stream.Dispose() }
    while ($true) { Start-Sleep -Milliseconds 100 }
}
try {
    & (Join-Path $project 'tools/prune_local.ps1') -ApplyPlan $Plan -ApprovePlanSha256 $PlanHash -ConfirmQuiescent
} finally { $breakpoint | Remove-PSBreakpoint }
