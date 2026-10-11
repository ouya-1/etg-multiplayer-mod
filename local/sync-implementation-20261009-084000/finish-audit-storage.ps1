$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$ledger = (Resolve-Path -LiteralPath $PSScriptRoot).Path
$local = Split-Path -Parent $ledger
$project = Split-Path -Parent $local
$policy = Join-Path $project 'tools/migrations/test-output-retention.json'
if (-not (Test-Path -LiteralPath $policy)) { throw 'Missing minimal-retention policy.' }
# The historical content-store cleaners are no longer automatic checkpoint steps.
Write-Output 'STORAGE_POLICY=MINIMAL_NECESSARY'
Write-Output 'No files deleted by this callback. Review and remove disposable outputs at each task closeout.'
Write-Output 'The 2026-10-12 bulk retirement plan is one-time evidence, not a reusable deletion schedule.'
