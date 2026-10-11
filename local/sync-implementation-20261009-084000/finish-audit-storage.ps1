$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
$ledger = (Resolve-Path -LiteralPath $PSScriptRoot).Path
$local = Split-Path -Parent $ledger
$project = Split-Path -Parent $local
$progress = Get-Content -LiteralPath (Join-Path $project 'tools\sync_implementation_progress.json') -Raw | ConvertFrom-Json
. (Join-Path $ledger 'audit-storage-policy.ps1')
$keep = @(Get-AuditStorageKeep -Ledger $ledger -Local $local -Audit $progress.phaseZero.currentFullAudit)
& $pwsh -NoProfile -File (Join-Path $ledger 'cleanup-validation-caches.ps1') -Execute
if ($LASTEXITCODE -ne 0) { throw 'Validation cache cleanup failed' }
$hasCache = $false
foreach ($dir in Get-ChildItem -LiteralPath $local -Directory -Filter 'sync-audit-*') {
    if ($dir.Name -in $keep -or -not (Test-Path -LiteralPath (Join-Path $dir.FullName 'audit.sqlite'))) { continue }
    $validation = Join-Path $dir.FullName 'audit-validation.json'
    if ((Test-Path -LiteralPath $validation) -and
        (Get-Content -LiteralPath $validation -Raw | ConvertFrom-Json).status -eq 'PASS') {
        $hasCache = $true
    }
}
# Cache reconstruction inputs must still be loose when the cache is retired.
if ($hasCache) {
    & $pwsh -NoProfile -File (Join-Path $ledger 'cleanup-audit-caches-v2.ps1') -Execute
    if ($LASTEXITCODE -ne 0) { throw 'Cache cleanup failed' }
}
& $pwsh -NoProfile -File (Join-Path $ledger 'remove-duplicate-audit-artifacts-v2.ps1') -Execute
if ($LASTEXITCODE -ne 0) { throw 'Duplicate cleanup failed' }
& $pwsh -NoProfile -File (Join-Path $ledger 'retain-audit-history-v2.ps1') -Execute
if ($LASTEXITCODE -ne 0) { throw 'Historical retention failed' }
Write-Output 'STORAGE_CLEANUP_COMPLETE'
