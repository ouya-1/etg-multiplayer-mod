$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'audit-storage-policy.ps1')
$checks = [Collections.Generic.List[string]]::new()
function Check($name, $condition) {
    if (-not $condition) { throw "FAIL: $name" }
    $checks.Add($name)
}
$ledger = (Resolve-Path -LiteralPath $PSScriptRoot).Path
$scratch = Join-Path $ledger ('storage-policy-fixture-' + [guid]::NewGuid().ToString('N'))
$local = Join-Path $scratch 'local'
$runs = Join-Path $local 'ledger'
$null = New-Item -ItemType Directory -Path $runs
try {
    foreach ($n in 1..8) {
        $null = New-Item -ItemType Directory -Path (Join-Path $local ('sync-audit-20261010-0{0}0000-000' -f $n))
    }
    $audit = @{path='local/sync-audit-20261010-060000-000'; priorAudit='local/sync-audit-20261010-050000-000'}
    $keep = @(Get-AuditStorageKeep -Ledger $runs -Local $local -Audit $audit)
    foreach ($n in 5..8) {
        Check "latest four retained: $n" (('sync-audit-20261010-0{0}0000-000' -f $n) -in $keep)
    }
    Check 'baseline retained' ('sync-audit-20261009-000500' -in $keep)
    Check 'ordinary old audit eligible' ('sync-audit-20261010-020000-000' -notin $keep)
    $audit.path='local/sync-audit-20261010-020000-000'
    $keep = @(Get-AuditStorageKeep -Ledger $runs -Local $local -Audit $audit)
    Check 'unpublished older-than-latest-four audit retained' ('sync-audit-20261010-030000-000' -in $keep)
    $audit.path='local/sync-audit-20261010-060000-000'
    $fail = Join-Path $runs 'audit-integration-fixture'
    $null = New-Item -ItemType Directory -Path $fail
    $result = Join-Path $fail 'result.json'
    [IO.File]::WriteAllText($result, (@{status='FAIL';command=@('verify.py','--audit','local/sync-audit-20261010-020000-000')} | ConvertTo-Json))
    $keep = @(Get-AuditStorageKeep -Ledger $runs -Local $local -Audit $audit)
    Check 'independent failure retained despite age' ('sync-audit-20261010-020000-000' -in $keep)
    [IO.File]::WriteAllText($result, (@{status='RUNNING';command=@('verify.py','--audit','local/sync-audit-20261010-030000-000')} | ConvertTo-Json))
    $keep = @(Get-AuditStorageKeep -Ledger $runs -Local $local -Audit $audit)
    Check 'running integration retained' ('sync-audit-20261010-030000-000' -in $keep)
    [IO.File]::WriteAllText($result, '{"status":"FAIL","command":[]}')
    $threw = $false
    try { $null = Get-AuditStorageKeep -Ledger $runs -Local $local -Audit $audit } catch { $threw = $true }
    Check 'unidentified failure blocks cleanup' $threw
    [IO.File]::WriteAllText($result, '{"status":"PASS","command":[]}')
    $null = New-Item -ItemType Directory -Path (Join-Path $local 'sync-audit-entry-reuse-check')
    $keep = @(Get-AuditStorageKeep -Ledger $runs -Local $local -Audit $audit)
    Check 'nonstandard audit retained' ('sync-audit-entry-reuse-check' -in $keep)
    foreach ($name in @('audit-storage-policy','cleanup-audit-caches-v2','remove-duplicate-audit-artifacts-v2',
        'retain-audit-history-v2','cleanup-validation-caches','finish-audit-storage')) {
        $tokens = $null; $errors = $null
        $null = [Management.Automation.Language.Parser]::ParseFile((Join-Path $ledger ($name + '.ps1')), [ref]$tokens, [ref]$errors)
        Check "syntax: $name" ($errors.Count -eq 0)
    }
    $actualLocal = Split-Path -Parent $ledger
    $project = Split-Path -Parent $actualLocal
    $actualAudit = (Get-Content -LiteralPath (Join-Path $project 'tools/sync_implementation_progress.json') -Raw | ConvertFrom-Json).phaseZero.currentFullAudit
    $keep = @(Get-AuditStorageKeep -Ledger $ledger -Local $actualLocal -Audit $actualAudit)
    foreach ($dir in Get-ChildItem -LiteralPath $actualLocal -Directory -Filter 'sync-audit-*' |
        Where-Object Name -Match '^sync-audit-\d{8}-\d{6}(-\d{3})?$' | Sort-Object Name -Descending | Select-Object -First 4) {
        Check "actual recent audit retained: $($dir.Name)" ($dir.Name -in $keep)
    }
    Check 'actual failed v43 audit retained' ('sync-audit-20261010-154341-851' -in $keep)
    @{status='PASS';checks=$checks.Count;names=$checks.ToArray();nativeExecuted=$false;keepAudits=$keep} | ConvertTo-Json -Depth 5
} finally {
    $target = (Resolve-Path -LiteralPath $scratch).Path
    if ((Split-Path -Parent $target) -ne $ledger -or (Split-Path -Leaf $target) -notmatch '^storage-policy-fixture-[a-f0-9]{32}$') {
        throw 'Unexpected fixture cleanup path'
    }
    Remove-Item -LiteralPath $target -Recurse -Force
}
