function Get-ProbeRecoveryRestartArguments {
    param([string[]]$Original, [string]$Runtime)
    $required = @('--doorstop-target','-logFile','-etgm-listen','-etgm-client-id','-etgm-recovery-dir','-etgm-connect')
    foreach ($name in $required) {
        if (@($Original | Where-Object { $_ -ceq $name }).Count -ne 1) { throw "RESTART_ARGUMENT_INVALID $name" }
        $at = [Array]::IndexOf($Original, $name)
        if ($at + 1 -ge $Original.Count -or [string]::IsNullOrWhiteSpace($Original[$at + 1])) {
            throw "RESTART_ARGUMENT_VALUE_MISSING $name"
        }
    }
    if ($Original -contains '-etgm-recovery-restarted' -or $Original -contains '-etgm-autohost') {
        throw 'RESTART_ARGUMENT_ALREADY_RESTARTED_OR_HOST'
    }
    $values = [Collections.Generic.List[string]]::new()
    for ($i = 0; $i -lt $Original.Count; $i++) {
        $name = $Original[$i]
        if ($name -ceq '-etgm-connect') { $i++; continue }
        $values.Add($name)
        if ($name -ceq '--doorstop-target') {
            $values.Add('"' + (Join-Path $Runtime 'BepInEx\core\BepInEx.Preloader.dll') + '"'); $i++
        } elseif ($name -ceq '-logFile') {
            $values.Add('"' + (Join-Path $Runtime 'player.log') + '"'); $i++
        } elseif ($name -ceq '-etgm-listen') {
            $values.Add('18181'); $i++
        }
    }
    $values.Add('-etgm-recovery-restarted'); $values.Add('true')
    return $values.ToArray()
}

function Assert-ProbeRecoveryRestartEvidence {
    param($HostEvidence, $ClientEvidence, $Before, $Interruption)
    if ($Before.status -cne 'READY' -or $Before.role -cne 'B' -or
        $Before.scope -cne 'native-client-process-restart-same-floor' -or
        $Before.pid -le 0 -or $Before.slot -ne 1 -or $Before.floor -ne 1 -or $Before.epoch -le 0 -or
        $Before.endpoint -cne '18178') {
        throw 'RECOVERY_RESTART_BEFORE_INVALID'
    }
    foreach ($entry in @(@{Role='A'; Evidence=$HostEvidence}, @{Role='B'; Evidence=$ClientEvidence})) {
        $e = $entry.Evidence
        if ($e.status -cne 'PASS' -or $e.role -cne $entry.Role -or
            $e.scope -cne 'native-client-process-restart-same-floor' -or
            $e.nativeUnityExecution -isnot [bool] -or -not $e.nativeUnityExecution -or
            $e.participant -cne $Before.participant -or $e.oldProcess -cne $Before.process -or
            $e.oldPid -ne $Before.pid -or $e.newPid -le 0 -or $e.newPid -eq $e.oldPid -or
            $e.slot -ne $Before.slot -or $e.floor -ne $Before.floor -or $e.epoch -ne $Before.epoch -or
            $e.oldEndpoint -ceq $e.newEndpoint -or -not $e.newEndpoint) {
            throw "RECOVERY_RESTART_EVIDENCE_INVALID $($entry.Role)"
        }
        foreach ($name in @('participant','oldProcess','newProcess')) {
            $guid = [guid]::Empty
            if ($e.$name -isnot [string] -or -not [guid]::TryParseExact($e.$name, 'N', [ref]$guid) -or $guid -eq [guid]::Empty) {
                throw "RECOVERY_RESTART_GUID_INVALID $($entry.Role) $name"
            }
        }
        if ($e.newProcess -ceq $e.oldProcess) { throw 'RECOVERY_RESTART_PROCESS_NOT_NEW' }
    }
    if ($HostEvidence.newProcess -cne $ClientEvidence.newProcess -or
        $HostEvidence.newPid -ne $ClientEvidence.newPid -or
        $HostEvidence.offlineObserved -isnot [bool] -or -not $HostEvidence.offlineObserved -or
        $ClientEvidence.oldEndpoint -cne $Before.endpoint -or $ClientEvidence.newEndpoint -cne '18181' -or
        $HostEvidence.oldEndpoint -cne "127.0.0.1:$($Before.endpoint)" -or
        $HostEvidence.newEndpoint -cne "127.0.0.1:$($ClientEvidence.newEndpoint)") {
        throw 'RECOVERY_RESTART_HOST_CONFIRMATION_INVALID'
    }
    $numberTypes = @([int], [long], [single], [double], [decimal])
    if ($HostEvidence.connectionSource -cne 'peers' -or
        ($HostEvidence.oldConnectionHandle -isnot [int] -and $HostEvidence.oldConnectionHandle -isnot [long]) -or
        $HostEvidence.oldConnectionHandle -le 0 -or $HostEvidence.oldConnectionHandle -gt [int]::MaxValue -or
        ($HostEvidence.newConnectionHandle -isnot [int] -and $HostEvidence.newConnectionHandle -isnot [long]) -or
        $HostEvidence.newConnectionHandle -le 0 -or $HostEvidence.newConnectionHandle -gt [int]::MaxValue -or
        $HostEvidence.newConnectionHandle -eq $HostEvidence.oldConnectionHandle -or
        $HostEvidence.connectionContentVerified -isnot [bool] -or -not $HostEvidence.connectionContentVerified -or
        $HostEvidence.connectionRecoveryRequired -isnot [bool] -or $HostEvidence.connectionRecoveryRequired -or
        $HostEvidence.connectionHostResumeRequired -isnot [bool] -or $HostEvidence.connectionHostResumeRequired -or
        $null -eq $HostEvidence.connectionLastRx -or $null -eq $HostEvidence.connectionTimeout -or
        $HostEvidence.connectionLastRx.GetType() -notin $numberTypes -or
        $HostEvidence.connectionTimeout.GetType() -notin $numberTypes -or
        -not ($HostEvidence.connectionLastRx -ge 0 -and
            $HostEvidence.connectionLastRx -lt $HostEvidence.connectionTimeout) -or
        $HostEvidence.connectionTimeout -ne 8) {
        throw 'RECOVERY_RESTART_PHYSICAL_CONNECTION_INVALID'
    }
    foreach ($name in @('journalLoaded','nativeMenuClicked','inventoryPreserved','playable','receiptsRetired')) {
        if ($ClientEvidence.$name -isnot [bool] -or -not $ClientEvidence.$name) {
            throw "RECOVERY_RESTART_CLIENT_CONFIRMATION_INVALID $name"
        }
    }
    if ($HostEvidence.journalRestores -ne 0 -or $HostEvidence.inventoryRestores -ne 0 -or
        $ClientEvidence.journalRestores -ne 1 -or $ClientEvidence.inventoryRestores -ne 1 -or
        $Interruption.status -cne 'OWNED_PROCESS_TERMINATED' -or
        $Interruption.pid -ne $Before.pid -or $Interruption.exitCode -ne -1 -or
        $Interruption.journalSha256 -cnotmatch '^[0-9A-F]{64}$') {
        throw 'RECOVERY_RESTART_INTERRUPTION_INVALID'
    }
}
