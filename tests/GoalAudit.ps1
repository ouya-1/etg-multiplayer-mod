function Get-GoalAudit([string]$Json, [string[]]$TaskIds, [string[]]$ClosedTaskIds) {
    $audit = ConvertFrom-Json -InputObject $Json -AsHashtable
    if ($audit.schemaVersion -ne 1 -or $audit.reviewedProductHash -cnotmatch '^[A-F0-9]{64}$' -or
        $audit.tasks -isnot [array] -or $audit.scenarios -isnot [array]) {
        throw 'Invalid goal audit schema or product identity'
    }
    if ($TaskIds.Count -ne 83 -or @($TaskIds | Select-Object -Unique).Count -ne 83) {
        throw 'Goal audit requires all 83 unique ledger IDs'
    }
    $scenarios = @{}
    foreach ($scenario in $audit.scenarios) {
        if (-not $scenario.id -or $scenarios.ContainsKey($scenario.id) -or
            $scenario.readiness -cnotin @('AVAILABLE','PARTIAL','NEEDS_FIXTURE','STOPPED') -or
            [string]::IsNullOrWhiteSpace($scenario.scope) -or
            [string]::IsNullOrWhiteSpace($scenario.entry)) { throw 'Invalid or duplicate audit scenario' }
        $scenarios[$scenario.id] = $scenario
    }
    $rows = @{}
    foreach ($row in $audit.tasks) {
        if ($row.id -cnotin $TaskIds -or $rows.ContainsKey($row.id)) { throw "Unknown or duplicate audit task: $($row.id)" }
        if ($row.implementation -cnotin @('ACCEPTED','IMPLEMENTED_REGRESSION_PENDING','PARTIAL','EVIDENCE_GAP','STOPPED') -or
            [string]::IsNullOrWhiteSpace($row.basis) -or [string]::IsNullOrWhiteSpace($row.nextCheck) -or
            $row.scenarios -isnot [array] -or $row.evidence -isnot [array] -or
            @($row.scenarios).Count -eq 0 -or @($row.evidence).Count -eq 0) { throw "Incomplete audit task: $($row.id)" }
        if (@($row.scenarios | Select-Object -Unique).Count -ne $row.scenarios.Count) { throw "Duplicate task scenario: $($row.id)" }
        foreach ($scenario in $row.scenarios) {
            if (-not $scenarios.ContainsKey($scenario)) { throw "Unknown scenario: $scenario" }
        }
        foreach ($path in $row.evidence) {
            if ($path -cnotmatch '^(src|tests|docs)/[^\\:]+$' -or $path.Split('/') -contains '..') {
                throw "Invalid audit evidence path: $path"
            }
        }
        if (($row.id -eq 'SAFE-01') -ne ($row.implementation -ceq 'STOPPED') -or
            (($row.id -eq 'SAFE-01') -and (($row.scenarios -join ',') -cne 'STOPPED'))) {
            throw 'SAFE-01 must remain stopped; no other task may be silently stopped'
        }
        if ($row.id -ne 'SAFE-01' -and $row.scenarios -contains 'STOPPED') { throw 'Active task assigned to stopped research' }
        if ($PSBoundParameters.ContainsKey('ClosedTaskIds') -and
            (($row.implementation -ceq 'ACCEPTED') -ne ($row.id -cin $ClosedTaskIds))) {
            throw "Audit acceptance differs from ledger: $($row.id)"
        }
        $rows[$row.id] = $row
    }
    if ($rows.Count -ne $TaskIds.Count) { throw 'Missing goal audit task' }
    $audit
}
