function Assert-ProbeHostContinuationFaultEvidence {
    param([Parameter(Mandatory)]$Evidence, [Parameter(Mandatory)][ValidateSet('A','B')][string]$Role)
    if ($Evidence.status -cne 'PASS' -or $Evidence.role -cne $Role -or
        $Evidence.scope -cne 'controlled-native-host-checkpoint-failure-after-floor-continuation' -or
        $Evidence.boundary -cne 'ApplyCheckpointNativeContext-postfix') { throw 'HOST_CONTINUATION_FAULT_SCOPE' }
    $flags = @('nativeUnityExecution','controlledSetup','samePlayer','secondFloorBeforeFault','checkpointFromDisk',
        'nativeBoundaryReached','nativeInventoryChanged','immediateInputProtected','immediateDamageProtected',
        'receiptFailed','checkpointRetained','pending','prepared','duplicateInert','durableUnchanged')
    foreach ($name in $flags) {
        if ($Evidence.$name -isnot [bool]) { throw "HOST_CONTINUATION_FAULT_FLAG $name" }
        $expected = $name -in @('nativeUnityExecution','controlledSetup','samePlayer','secondFloorBeforeFault') -or
            ($Role -ceq 'A' -and $name -cne 'prepared')
        if ($Evidence.$name -ne $expected) { throw "HOST_CONTINUATION_FAULT_FLAG_VALUE $name" }
    }
    foreach ($name in @('pid','playerId','slot','floor','inventoryCallsAtFailure','inventoryCalls','contextCalls','duplicateChecks','restores','epoch')) {
        $value = $Evidence.$name
        if ($null -eq $value -or $value -is [string] -or $value -is [bool] -or
            $value -isnot [ValueType] -or [double]::IsNaN([double]$value) -or
            [double]::IsInfinity([double]$value) -or [math]::Truncate([double]$value) -ne [double]$value -or
            [double]$value -gt $(if ($name -ceq 'epoch') { [uint32]::MaxValue } else { [int32]::MaxValue }) -or
            [double]$value -lt $(if ($name -ceq 'playerId') { [int32]::MinValue } else { 0 })) {
            throw "HOST_CONTINUATION_FAULT_NUMBER $name"
        }
    }
    if ($Evidence.pid -le 0 -or $Evidence.playerId -eq 0 -or $Evidence.floor -lt 2 -or $Evidence.epoch -eq 0 -or
        $Evidence.slot -ne $(if ($Role -ceq 'A') { 0 } else { 1 }) -or $Evidence.restores -ne 0 -or
        $Evidence.inventoryCallsAtFailure -ne $(if ($Role -ceq 'A') { 1 } else { 0 }) -or
        $Evidence.inventoryCalls -ne $(if ($Role -ceq 'A') { 1 } else { 0 }) -or
        $Evidence.contextCalls -ne $(if ($Role -ceq 'A') { 1 } else { 0 }) -or
        $Evidence.duplicateChecks -ne $(if ($Role -ceq 'A') { 3 } else { 0 })) { throw 'HOST_CONTINUATION_FAULT_COUNTER' }
    foreach ($name in @('participant','process')) {
        $id = [guid]::Empty
        if ($Evidence.$name -isnot [string] -or $Evidence.$name.Length -ne 32 -or
            -not [guid]::TryParseExact($Evidence.$name, 'N', [ref]$id) -or
            $id -eq [guid]::Empty) { throw "HOST_CONTINUATION_FAULT_ID $name" }
    }
    if ($Role -ceq 'A') {
        $id = [guid]::Empty
        if ($Evidence.checkpoint -isnot [string] -or $Evidence.checkpoint.Length -ne 32 -or
            -not [guid]::TryParseExact($Evidence.checkpoint, 'N', [ref]$id) -or
            $id -eq [guid]::Empty -or $Evidence.checkpointSha256 -isnot [string] -or
            $Evidence.checkpointSha256 -cnotmatch '\A[0-9A-F]{64}\z' -or $Evidence.recoveryError -isnot [string] -or
            -not $Evidence.recoveryError.Contains('ETGM_PROBE_EXPECTED_HOST_NATIVE_CONTEXT')) {
            throw 'HOST_CONTINUATION_FAULT_DURABLE_OR_FAILURE'
        }
    } elseif ($Evidence.checkpoint -or $Evidence.checkpointSha256 -or $Evidence.recoveryError) {
        throw 'HOST_CONTINUATION_FAULT_OBSERVER_ONLY'
    }
}

function Assert-ProbeHostContinuationFaultPair {
    param([Parameter(Mandatory)]$HostEvidence, [Parameter(Mandatory)]$ClientEvidence)
    Assert-ProbeHostContinuationFaultEvidence $HostEvidence 'A'
    Assert-ProbeHostContinuationFaultEvidence $ClientEvidence 'B'
    if ($HostEvidence.epoch -ne $ClientEvidence.epoch -or $HostEvidence.floor -ne $ClientEvidence.floor -or
        $HostEvidence.pid -eq $ClientEvidence.pid -or [guid]$HostEvidence.process -eq [guid]$ClientEvidence.process -or
        [guid]$HostEvidence.participant -eq [guid]$ClientEvidence.participant) { throw 'HOST_CONTINUATION_FAULT_PAIR' }
}
