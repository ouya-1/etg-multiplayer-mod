function Assert-ProbeRecoveryFaultEvidence {
    param($Evidence, [ValidateSet('A','B')][string]$Role,
        [ValidateSet('HealthCallback','InventoryAfterDestroy','InputRelease','Persistence')][string]$Fault)
    $e = $Evidence
    if ($e.status -cne 'PASS' -or $e.role -cne $Role -or $e.fault -cne $Fault -or
        $e.scope -cne 'controlled-native-failure-after-floor-continuation' -or $e.error) {
        throw "RECOVERY_FAULT_EVIDENCE_INVALID $Role"
    }
    foreach ($name in @('nativeUnityExecution','controlledSetup','samePlayer','secondFloorBeforeFault',
        'boundaryReached','nativeMutationObserved','managedStable','immediateInputProtected','immediateDamageProtected',
        'receiptFailed','journalRetained','inventoryQuarantined','recoveryRequired','recoveryApplied','duplicateInert',
        'saveErrorObserved','durableUnchangedOnFailure','cacheUnchangedOnFailure','retryPersisted','playable')) {
        if ($e.$name -isnot [bool]) { throw "RECOVERY_FAULT_BOOLEAN_INVALID $Role $name" }
    }
    foreach ($name in @('nativeUnityExecution','controlledSetup','samePlayer','secondFloorBeforeFault')) {
        if (-not $e.$name) { throw "RECOVERY_FAULT_BOOLEAN_INVALID $Role $name" }
    }
    foreach ($name in @('participant','process')) {
        $id = [guid]::Empty
        if ($e.$name -isnot [string] -or -not [guid]::TryParseExact($e.$name, 'N', [ref]$id) -or
            $id -eq [guid]::Empty) { throw "RECOVERY_FAULT_IDENTITY_INVALID $Role $name" }
    }
    $counts = @('faultsInjected','inventoryCalls','completionCalls','healthCallbacks','journalCommits',
        'hostNonces','duplicateChecks','writesDuringFailure','writesAfterRetry')
    foreach ($name in (@('pid','playerId','slot','floor','epoch') + $counts)) {
        $value = $e.$name
        if ($null -eq $value -or $value -is [string] -or $value -is [bool] -or
            $value -isnot [ValueType] -or -not [double]::IsFinite([double]$value) -or
            [math]::Truncate([double]$value) -ne [double]$value) {
            throw "RECOVERY_FAULT_NUMBER_INVALID $Role $name"
        }
        $minimum = if ($name -ceq 'playerId') { [int]::MinValue } else { 0 }
        $maximum = if ($name -ceq 'epoch') { [uint32]::MaxValue } else { [int]::MaxValue }
        if ($value -lt $minimum -or $value -gt $maximum) { throw "RECOVERY_FAULT_NUMBER_RANGE $Role $name" }
    }
    if ($e.pid -le 0 -or $e.playerId -eq 0 -or $e.floor -lt 2 -or $e.epoch -le 0 -or
        $e.slot -ne $(if ($Role -ceq 'A') { 0 } else { 1 })) {
        throw "RECOVERY_FAULT_OWNER_INVALID $Role"
    }
    if ($Role -ceq 'A') {
        if ($e.hostNonces -ne $(if ($Fault -ceq 'InventoryAfterDestroy') { 0 } else { 1 })) {
            throw 'RECOVERY_FAULT_HOST_HANDSHAKE_INVALID'
        }
        foreach ($name in $counts) {
            if ($name -cne 'hostNonces' -and $e.$name -ne 0) { throw "RECOVERY_FAULT_HOST_COUNT_INVALID $name" }
        }
    } else {
        foreach ($name in @('boundaryReached','duplicateInert')) {
            if ($e.$name -isnot [bool] -or -not $e.$name) { throw "RECOVERY_FAULT_BOOLEAN_INVALID B $name" }
        }
        if ($e.faultsInjected -ne 1 -or $e.inventoryCalls -ne 1 -or $e.duplicateChecks -ne 3 -or $e.hostNonces -ne 0 -or
            $e.durableBeforeSha256 -cnotmatch '^[0-9A-F]{64}$') {
            throw 'RECOVERY_FAULT_NATIVE_COUNTS_INVALID'
        }
        if ($Fault -ceq 'Persistence') {
            if ($e.boundary -cne 'WriteRecoveryFile-exclusive-native-file-lock' -or
                $e.outcome -cne 'playable-save-error-retry' -or $e.completionCalls -ne 1 -or
                $e.journalCommits -ne 1 -or $e.healthCallbacks -ne 0 -or
                $e.writesDuringFailure -ne 0 -or $e.writesAfterRetry -ne 1 -or
                $e.durableAfterSha256 -cnotmatch '^[0-9A-F]{64}$' -or
                $e.durableAfterSha256 -ceq $e.durableBeforeSha256 -or
                $e.recoveryError -cnotlike 'Cannot save client state: *') {
                throw 'RECOVERY_FAULT_PERSISTENCE_INVALID'
            }
            $required = @('saveErrorObserved','durableUnchangedOnFailure','cacheUnchangedOnFailure','retryPersisted',
                'playable','recoveryApplied')
            $forbidden = @('recoveryRequired','journalRetained','receiptFailed','inventoryQuarantined')
        } else {
            $boundary = switch ($Fault) {
                'InputRelease' { 'PlayerController.ClearInputOverride-postfix' }
                'HealthCallback' { 'HealthHaver.OnHealthChanged-after-native-health-write' }
                'InventoryAfterDestroy' { 'GunInventory.DestroyAllGuns-postfix' }
            }
            if ($e.boundary -cne $boundary -or $e.outcome -cne 'blocked-native-partial-failure' -or
                -not $e.recoveryError) { throw 'RECOVERY_FAULT_QUARANTINE_INVALID' }
            $required = @('nativeMutationObserved','managedStable','receiptFailed','journalRetained',
                'recoveryRequired','immediateInputProtected','immediateDamageProtected')
            $forbidden = @('playable')
            if ($Fault -ceq 'InventoryAfterDestroy') {
                $required += 'inventoryQuarantined'
                $forbidden += 'recoveryApplied'
                if ($e.journalCommits -ne 0 -or $e.completionCalls -ne 0 -or $e.healthCallbacks -ne 0) {
                    throw 'RECOVERY_FAULT_INVENTORY_INVALID'
                }
            } else {
                $required += 'recoveryApplied'
                $forbidden += 'inventoryQuarantined'
                if ($e.journalCommits -ne 1 -or $e.completionCalls -ne 1 -or
                    $e.healthCallbacks -ne $(if ($Fault -ceq 'HealthCallback') { 1 } else { 0 })) {
                    throw 'RECOVERY_FAULT_COMPLETION_INVALID'
                }
            }
        }
        foreach ($name in $required) {
            if ($e.$name -isnot [bool] -or -not $e.$name) { throw "RECOVERY_FAULT_BOOLEAN_INVALID B $name" }
        }
        foreach ($name in $forbidden) {
            if ($e.$name -isnot [bool] -or $e.$name) { throw "RECOVERY_FAULT_BOOLEAN_INVALID B $name" }
        }
    }
    if ($Fault -cne 'InventoryAfterDestroy') {
        $nonce = [guid]::Empty
        if ($e.nonce -isnot [string] -or -not [guid]::TryParseExact($e.nonce, 'N', [ref]$nonce) -or
            $nonce -eq [guid]::Empty) { throw "RECOVERY_FAULT_NONCE_INVALID $Role" }
    } elseif ($e.nonce) { throw "RECOVERY_FAULT_UNEXPECTED_NONCE $Role" }
}

function Assert-ProbeRecoveryFaultPair {
    param($HostEvidence, $ClientEvidence,
        [ValidateSet('HealthCallback','InventoryAfterDestroy','InputRelease','Persistence')][string]$Fault)
    Assert-ProbeRecoveryFaultEvidence -Evidence $HostEvidence -Role A -Fault $Fault
    Assert-ProbeRecoveryFaultEvidence -Evidence $ClientEvidence -Role B -Fault $Fault
    if ($HostEvidence.epoch -ne $ClientEvidence.epoch -or $HostEvidence.floor -ne $ClientEvidence.floor -or
        $HostEvidence.pid -eq $ClientEvidence.pid -or
        [guid]$HostEvidence.process -eq [guid]$ClientEvidence.process -or
        [guid]$HostEvidence.participant -eq [guid]$ClientEvidence.participant -or
        $HostEvidence.nonce -cne $ClientEvidence.nonce) { throw 'RECOVERY_FAULT_PAIR_MISMATCH' }
}
