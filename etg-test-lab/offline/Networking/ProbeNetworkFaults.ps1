function Get-ProbeNetworkFaultPlan {
    param([ValidateSet('Direct','Proxy0','Delay80','Loss80','Weak80')][string]$Profile)
    if ($Profile -eq 'Direct') { return $null }
    $plan = [R1FaultPlan]::new()
    $plan.id = $Profile
    $plan.scope = 'datagram'
    $plan.protocol = 0
    $plan.latencyMs = if ($Profile -eq 'Proxy0') { 0 } else { 80 }
    if ($Profile -eq 'Loss80') { $plan.lossPercent = 2 }
    if ($Profile -eq 'Weak80') {
        $plan.jitterMs = 30
        $plan.lossPercent = 2
        $plan.duplicatePercent = 1
    }
    $plan.Validate()
    return $plan
}

function Assert-ProbeNetworkHealth {
    param([Collections.IDictionary]$Links)
    foreach ($role in $Links.Keys) {
        if ($Links[$role].Failure) { throw "NETWORK_PROXY_FAILED ${role}: $($Links[$role].Failure)" }
    }
}

function Stop-ProbeNetworkLinks {
    param([Collections.IDictionary]$Links)
    $rows = [Collections.Generic.List[object]]::new()
    $failures = [Collections.Generic.List[string]]::new()
    foreach ($role in $Links.Keys) {
        $link = $Links[$role]
        $row = [ordered]@{ role=$role; disposed=$false; pendingBefore=$null; pendingAfter=$null;
            delivered=$null; drops=$null; duplicates=$null; cancelled=$null; failure='' }
        # A failed getter must not prevent disposal of this or another link.
        try { $row.pendingBefore = $link.Pending }
        catch { $failures.Add("NETWORK_PROXY_SNAPSHOT_FAILED ${role}: $($_.Exception.Message)") }
        try { $link.Dispose(); $row.disposed = $true }
        catch { $failures.Add("NETWORK_PROXY_DISPOSE_FAILED ${role}: $($_.Exception.Message)") }
        try {
            $row.pendingAfter = $link.Pending
            $row.delivered = $link.Delivered
            $row.drops = $link.Drops
            $row.duplicates = $link.Duplicates
            $row.cancelled = $link.Cancelled
            $row.failure = $link.Failure
            if ($row.failure) { $failures.Add("NETWORK_PROXY_FAILED ${role}: $($row.failure)") }
            if ($row.pendingAfter -ne 0) { $failures.Add("NETWORK_PROXY_PENDING_AFTER_DISPOSE $role") }
        } catch { $failures.Add("NETWORK_PROXY_SNAPSHOT_FAILED ${role}: $($_.Exception.Message)") }
        $rows.Add([pscustomobject]$row)
    }
    [pscustomobject]@{ links=@($rows); failures=@($failures) }
}
