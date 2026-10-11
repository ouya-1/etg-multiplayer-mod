function Assert-ProbeHostRestartWorld {
    param([string]$Run, $HostEvidence, $ClientEvidence)
    $target = Get-Content -LiteralPath (Join-Path $Run 'host-restart-world-target.json') -Raw | ConvertFrom-Json
    Assert-HostRestartGuid $target.checkpoint 'world.checkpoint'
    Assert-HostRestartNumber $target.id 'world.id' 1 ([int]::MaxValue)
    foreach ($name in @('epoch','layout')) {
        Assert-HostRestartNumber $target.$name "world.$name" 1 ([uint32]::MaxValue)
    }
    foreach ($name in @('name','room')) {
        if ($target.$name -isnot [string] -or [string]::IsNullOrWhiteSpace($target.$name) -or
            $target.$name -cne $target.$name.Trim() -or $target.$name.IndexOfAny([char[]]"`r`n`0") -ge 0) {
            throw "HOST_WORLD_TARGET_TEXT_INVALID $name"
        }
    }
    foreach ($name in @('x','y')) {
        $value = $target.$name
        if ($null -eq $value -or $value -is [bool] -or $value -is [string] -or
            $value -isnot [ValueType] -or [double]::IsNaN([double]$value) -or
            [double]::IsInfinity([double]$value) -or [Math]::Abs([double]$value) -gt [single]::MaxValue) {
            throw "HOST_WORLD_TARGET_POSITION_INVALID $name"
        }
    }
    if ($target.checkpointSha256 -isnot [string] -or $target.checkpointSha256 -cnotmatch '\A[0-9A-F]{64}\z' -or
        (Get-FileHash -LiteralPath (Join-Path $Run 'host-restart-world-checkpoint.bin')).Hash -cne $target.checkpointSha256 -or
        $target.checkpointSha256 -cne $HostEvidence.checkpointSha256 -or
        $target.checkpointSha256 -cne $ClientEvidence.checkpointSha256 -or
        [guid]$target.checkpoint -ne [guid]$HostEvidence.checkpoint -or
        $target.epoch -ne $HostEvidence.oldEpoch -or $target.epoch -ne $ClientEvidence.oldEpoch -or
        $target.layout -ne $HostEvidence.layout -or $target.layout -ne $ClientEvidence.layout) {
        throw 'HOST_WORLD_CHECKPOINT_INVALID'
    }
    foreach ($role in @('A','B')) {
        $native = if ($role -ceq 'A') { $HostEvidence } else { $ClientEvidence }
        $before = Get-Content -LiteralPath (Join-Path $Run "$role\host-restart-before.json") -Raw | ConvertFrom-Json
        $intact = Get-Content -LiteralPath (Join-Path $Run "$role\host-restart-world-intact.json") -Raw | ConvertFrom-Json
        $mutated = Get-Content -LiteralPath (Join-Path $Run "$role\host-restart-world-before.json") -Raw | ConvertFrom-Json
        $runtime = if ($role -ceq 'A') { 'A-restarted' } else { 'B' }
        $restored = Get-Content -LiteralPath (Join-Path $Run "$runtime\host-restart-world-restored.json") -Raw | ConvertFrom-Json
        foreach ($row in @(@{Value=$intact;Status='INTACT';Present=$true;Owner=$before;Epoch=$before.epoch;Wire=$before.wire},
            @{Value=$mutated;Status='MUTATED';Present=$false;Owner=$before;Epoch=$before.epoch;Wire=$before.wire},
            @{Value=$restored;Status='PASS';Present=$true;Owner=$native;Epoch=$native.newEpoch;Wire=$native.newWire})) {
            $e = $row.Value
            if ($e.status -cne $row.Status -or $e.role -cne $role -or
                $e.scope -cne 'native-host-restart-post-checkpoint-world-reset') { throw 'HOST_WORLD_STATUS_INVALID' }
            foreach ($name in @('nativeUnityExecution','controlledNativeBreak','present','broken','inputReady')) {
                $expected = if ($name -ceq 'present') { $row.Present } else { $name -cne 'broken' }
                if ($e.$name -isnot [bool] -or $e.$name -ne $expected) { throw "HOST_WORLD_FLAG_INVALID $name" }
            }
            foreach ($name in @('participant','process','wire','checkpoint')) { Assert-HostRestartGuid $e.$name $name }
            foreach ($name in @('pid','targetId','floor')) { Assert-HostRestartNumber $e.$name $name 1 ([int]::MaxValue) }
            foreach ($name in @('playerId','dungeonId','targetInstance')) {
                Assert-HostRestartNumber $e.$name $name ([int]::MinValue) ([int]::MaxValue)
            }
            foreach ($name in @('epoch','layout')) { Assert-HostRestartNumber $e.$name $name 1 ([uint32]::MaxValue) }
            Assert-HostRestartNumber $e.nativeBreakCalls 'nativeBreakCalls' 0 ([int]::MaxValue)
            if ($e.pid -ne $row.Owner.pid -or $e.playerId -ne $row.Owner.playerId -or $e.playerId -eq 0 -or
                $e.dungeonId -eq 0 -or [guid]$e.participant -ne [guid]$row.Owner.participant -or
                [guid]$e.process -ne [guid]$row.Owner.process -or [guid]$e.wire -ne [guid]$row.Wire -or
                $e.epoch -ne $row.Epoch -or $e.targetId -ne $target.id -or $e.floor -ne 2 -or
                $e.layout -ne $target.layout -or [guid]$e.checkpoint -ne [guid]$target.checkpoint -or
                $e.checkpointSha256 -cne $target.checkpointSha256 -or
                (($e.targetInstance -ne 0) -ne $row.Present)) { throw 'HOST_WORLD_IDENTITY_INVALID' }
        }
        if ($intact.nativeBreakCalls -ne 0 -or $mutated.nativeBreakCalls -lt 1 -or
            $intact.dungeonId -ne $mutated.dungeonId -or
            ($role -ceq 'A' -and $restored.nativeBreakCalls -ne 0) -or
            ($role -ceq 'B' -and $restored.nativeBreakCalls -ne $mutated.nativeBreakCalls)) {
            throw 'HOST_WORLD_NATIVE_TRANSITION_INVALID'
        }
    }
}
