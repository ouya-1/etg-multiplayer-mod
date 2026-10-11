function Get-AuditStorageKeep {
    param([string]$Ledger, [string]$Local, $Audit)
    $current = Split-Path -Leaf $Audit.path
    $keep = @('sync-audit-20261009-000500', $current, (Split-Path -Leaf $Audit.priorAudit))
    $directories = @(Get-ChildItem -LiteralPath $Local -Directory -Filter 'sync-audit-*')
    $dated = @($directories | Where-Object Name -Match '^sync-audit-\d{8}-\d{6}(-\d{3})?$' |
        Sort-Object Name -Descending)
    $keep += @($dated | Select-Object -First 4 -ExpandProperty Name)
    # A pipeline PASS is not an independent checkpoint acceptance.
    $keep += @($directories | Where-Object {
        $_.Name -notmatch '^sync-audit-\d{8}-\d{6}(-\d{3})?$' -or $_.Name -ge $current
    } | Select-Object -ExpandProperty Name)
    foreach ($run in Get-ChildItem -LiteralPath $Ledger -Directory -Filter 'audit-integration-*') {
        $resultPath = Join-Path $run.FullName 'result.json'
        if (-not (Test-Path -LiteralPath $resultPath)) { continue }
        $result = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json -AsHashtable
        if ($result.status -eq 'PASS') { continue }
        $command = @($result.command)
        $position = [Array]::IndexOf($command, '--audit')
        if ($position -ge 0 -and $position + 1 -lt $command.Count) {
            $keep += Split-Path -Leaf ([string]$command[$position + 1])
        } else {
            throw "Cannot identify non-PASS integration audit: $resultPath"
        }
    }
    return @($keep | Select-Object -Unique)
}
