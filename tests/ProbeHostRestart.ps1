function Get-ProbeHostRestartArguments {
    param([string[]]$Original, [string]$Runtime)
    foreach ($name in @('--doorstop-target','-logFile','-etgm-listen','-etgm-client-id',
        '-etgm-recovery-dir','-etgm-host-restart','-etgm-tag','-etgm-real-floors')) {
        if (@($Original | Where-Object { $_ -ceq $name }).Count -ne 1) { throw "HOST_RESTART_ARGUMENT_INVALID $name" }
        $at = [Array]::IndexOf($Original, $name)
        if ($at + 1 -ge $Original.Count -or [string]::IsNullOrWhiteSpace($Original[$at + 1]) -or
            $Original[$at + 1].StartsWith('-')) { throw "HOST_RESTART_ARGUMENT_VALUE_MISSING $name" }
    }
    if (@($Original | Where-Object { $_ -ceq '-etgm-autohost' }).Count -ne 1 -or
        $Original -contains '-etgm-connect' -or $Original -contains '-etgm-host-restarted' -or
        $Original[[Array]::IndexOf($Original, '-etgm-tag') + 1] -cne 'A' -or
        $Original[[Array]::IndexOf($Original, '-etgm-listen') + 1] -cne '18177' -or
        $Original[[Array]::IndexOf($Original, '-etgm-real-floors') + 1] -cne '3' -or
        $Original[[Array]::IndexOf($Original, '-etgm-host-restart') + 1] -cne 'true') {
        throw 'HOST_RESTART_ARGUMENT_ROLE_INVALID'
    }
    $values = [Collections.Generic.List[string]]::new()
    for ($i = 0; $i -lt $Original.Count; $i++) {
        $name = $Original[$i]
        if ($name -ceq '-etgm-autohost') { continue }
        $values.Add($name)
        if ($name -ceq '--doorstop-target') {
            $values.Add('"' + (Join-Path $Runtime 'BepInEx\core\BepInEx.Preloader.dll') + '"'); $i++
        } elseif ($name -ceq '-logFile') {
            $values.Add('"' + (Join-Path $Runtime 'player.log') + '"'); $i++
        }
    }
    $values.Add('-etgm-host-restarted'); $values.Add('true')
    return $values.ToArray()
}

function Assert-HostRestartGuid {
    param($Value, [string]$Name)
    $id = [guid]::Empty
    if ($Value -isnot [string] -or $Value.Length -ne 32 -or
        -not [guid]::TryParseExact($Value, 'N', [ref]$id) -or $id -eq [guid]::Empty) {
        throw "HOST_RESTART_GUID_INVALID $Name"
    }
}

function Assert-HostRestartNumber {
    param($Value, [string]$Name, [double]$Minimum, [double]$Maximum, [switch]$Fractional)
    if ($null -eq $Value -or $Value.GetType() -notin @([int],[long],[uint32],[uint64],[single],[double],[decimal]) -or
        [double]::IsNaN([double]$Value) -or [double]::IsInfinity([double]$Value) -or
        $Value -lt $Minimum -or $Value -gt $Maximum -or
        (-not $Fractional -and [math]::Truncate([double]$Value) -ne $Value)) {
        throw "HOST_RESTART_NUMBER_INVALID $Name"
    }
}

function Assert-ProbeHostRestartBefore {
    param($Evidence, [string]$Role)
    if ($Role -cnotin @('A','B') -or $Evidence.status -cne 'READY' -or $Evidence.role -cne $Role -or
        $Evidence.scope -cne 'native-host-process-restart-preserved-client' -or
        $Evidence.inventory -isnot [string] -or [string]::IsNullOrWhiteSpace($Evidence.inventory)) {
        throw "HOST_RESTART_BEFORE_INVALID $Role"
    }
    foreach ($name in @('participant','process','wire')) { Assert-HostRestartGuid $Evidence.$name $name }
    foreach ($name in @('pid','floor')) { Assert-HostRestartNumber $Evidence.$name $name 1 ([int]::MaxValue) }
    foreach ($name in @('epoch','layout')) { Assert-HostRestartNumber $Evidence.$name $name 1 ([uint32]::MaxValue) }
    Assert-HostRestartNumber $Evidence.playerId 'playerId' ([int]::MinValue) ([int]::MaxValue)
    Assert-HostRestartNumber $Evidence.slot 'slot' 0 1
    Assert-HostRestartNumber $Evidence.connectionHandle 'connectionHandle' 0 ([int]::MaxValue)
    if ($Evidence.playerId -eq 0 -or $Evidence.floor -ne 2 -or
        $Evidence.slot -ne $(if ($Role -ceq 'A') {0} else {1})) { throw "HOST_RESTART_BEFORE_IDENTITY_INVALID $Role" }
    if ($Role -ceq 'A') {
        Assert-HostRestartGuid $Evidence.checkpoint 'checkpoint'
        if ($Evidence.checkpointPath -isnot [string] -or [string]::IsNullOrWhiteSpace($Evidence.checkpointPath) -or
            $Evidence.connectionHandle -ne 0) { throw 'HOST_RESTART_BEFORE_CHECKPOINT_INVALID' }
    } elseif ($Evidence.connectionHandle -le 0) { throw 'HOST_RESTART_BEFORE_CONNECTION_INVALID' }
}

function Assert-ProbeHostRestartOffline {
    param($Evidence, $Before)
    Assert-ProbeHostRestartBefore $Before 'B'
    if ($Evidence.status -cne 'OFFLINE' -or $Evidence.role -cne 'B' -or
        $Evidence.connectionSource -cne 'peers' -or $Evidence.endpoint -cne '127.0.0.1:18177') {
        throw 'HOST_RESTART_OFFLINE_INVALID'
    }
    foreach ($name in @('oldConnectionAbsent','sameNativePlayer','inputProtected','damageProtected')) {
        if ($Evidence.$name -isnot [bool] -or -not $Evidence.$name) { throw "HOST_RESTART_OFFLINE_FLAG_INVALID $name" }
    }
    foreach ($name in @('participant','process','wire')) {
        Assert-HostRestartGuid $Evidence.$name $name
        if ([guid]$Evidence.$name -ne [guid]$Before.$name) { throw "HOST_RESTART_OFFLINE_IDENTITY_CHANGED $name" }
    }
    foreach ($name in @('pid','oldConnectionHandle')) {
        Assert-HostRestartNumber $Evidence.$name $name 1 ([int]::MaxValue)
    }
    Assert-HostRestartNumber $Evidence.playerId 'playerId' ([int]::MinValue) ([int]::MaxValue)
    Assert-HostRestartNumber $Evidence.epoch 'epoch' 1 ([uint32]::MaxValue)
    Assert-HostRestartNumber $Evidence.slot 'slot' 0 0
    Assert-HostRestartNumber $Evidence.sinceLastRx 'sinceLastRx' 8 ([single]::MaxValue) -Fractional
    Assert-HostRestartNumber $Evidence.connectionTimeout 'connectionTimeout' 8 8
    if ($Evidence.pid -ne $Before.pid -or $Evidence.playerId -ne $Before.playerId -or
        $Evidence.epoch -ne $Before.epoch -or $Evidence.oldConnectionHandle -ne $Before.connectionHandle) {
        throw 'HOST_RESTART_OFFLINE_OWNER_CHANGED'
    }
}

function Assert-ProbeHostRestartEvidence {
    param($HostEvidence, $ClientEvidence, $HostBefore, $ClientBefore, $Offline, $Interruption)
    Assert-ProbeHostRestartBefore $HostBefore 'A'
    Assert-ProbeHostRestartBefore $ClientBefore 'B'
    Assert-ProbeHostRestartOffline $Offline $ClientBefore
    if ($HostBefore.pid -eq $ClientBefore.pid -or [guid]$HostBefore.process -eq [guid]$ClientBefore.process -or
        [guid]$HostBefore.participant -eq [guid]$ClientBefore.participant -or
        [guid]$HostBefore.wire -ne [guid]$ClientBefore.wire -or $HostBefore.epoch -ne $ClientBefore.epoch -or
        $HostBefore.layout -ne $ClientBefore.layout) { throw 'HOST_RESTART_BASELINE_PAIR_INVALID' }
    foreach ($row in @(@{Role='A'; Evidence=$HostEvidence; Before=$HostBefore},
        @{Role='B'; Evidence=$ClientEvidence; Before=$ClientBefore})) {
        $e = $row.Evidence; $before = $row.Before; $role = $row.Role
        if ($e.status -cne 'PASS' -or $e.role -cne $role -or
            $e.scope -cne 'native-host-process-restart-preserved-client' -or $e.connectionSource -cne 'peers' -or
            $e.endpoint -cne $(if ($role -ceq 'A') {'127.0.0.1:18178'} else {'127.0.0.1:18177'})) {
            throw "HOST_RESTART_EVIDENCE_INVALID $role"
        }
        foreach ($name in @('nativeUnityExecution','controlledFloorTransitions','offlineObserved','inventoryPreserved',
            'playable','freshPhysicalConnection','continuationComplete','nativeFloorReady')) {
            if ($e.$name -isnot [bool] -or -not $e.$name) { throw "HOST_RESTART_FLAG_INVALID $role $name" }
        }
        foreach ($name in @('checkpointLoaded','nativeMenuClicked','peerConfirmed','sameNativeClient')) {
            $expected = if ($name -ceq 'sameNativeClient') {$role -ceq 'B'} else {$role -ceq 'A'}
            if ($e.$name -isnot [bool] -or $e.$name -ne $expected) { throw "HOST_RESTART_ROLE_FLAG_INVALID $role $name" }
        }
        foreach ($name in @('participant','process','oldHostProcess','newHostProcess','oldWire','newWire','checkpoint')) {
            Assert-HostRestartGuid $e.$name $name
        }
        foreach ($name in @('pid','oldHostPid','newHostPid','restoredFloor','continuedFloor','inventoryRestores',
            'playerRestores','continuationRestores','connectionHandle')) {
            Assert-HostRestartNumber $e.$name $name 1 ([int]::MaxValue)
        }
        foreach ($name in @('oldEpoch','newEpoch','layout')) { Assert-HostRestartNumber $e.$name $name 1 ([uint32]::MaxValue) }
        Assert-HostRestartNumber $e.playerId 'playerId' ([int]::MinValue) ([int]::MaxValue)
        Assert-HostRestartNumber $e.slot 'slot' 0 1
        Assert-HostRestartNumber $e.connectionLastRx 'connectionLastRx' 0 8 -Fractional
        Assert-HostRestartNumber $e.connectionTimeout 'connectionTimeout' 8 8
        if ($e.playerId -eq 0 -or $e.slot -ne $before.slot -or $e.restoredFloor -ne 2 -or $e.continuedFloor -ne 3 -or
            $e.inventoryRestores -ne 1 -or $e.playerRestores -ne 1 -or $e.continuationRestores -ne 1 -or
            $e.connectionLastRx -ge 8 -or $e.inventory -cne $before.inventory -or
            [guid]$e.participant -ne [guid]$before.participant -or
            [guid]$e.oldHostProcess -ne [guid]$HostBefore.process -or $e.oldHostPid -ne $HostBefore.pid -or
            [guid]$e.oldWire -ne [guid]$HostBefore.wire -or $e.oldEpoch -ne $HostBefore.epoch -or
            [guid]$e.newWire -eq [guid]$e.oldWire -or $e.newEpoch -eq $e.oldEpoch -or
            [guid]$e.newHostProcess -eq [guid]$e.oldHostProcess -or $e.newHostPid -eq $e.oldHostPid -or
            [guid]$e.checkpoint -ne [guid]$HostBefore.checkpoint -or $e.layout -ne $HostBefore.layout -or
            $e.checkpointSha256 -isnot [string] -or $e.checkpointSha256 -cnotmatch '\A[0-9A-F]{64}\z') {
            throw "HOST_RESTART_RESTORE_INVALID $role"
        }
        if ($role -ceq 'B') {
            if ($e.pid -ne $before.pid -or [guid]$e.process -ne [guid]$before.process -or $e.playerId -ne $before.playerId) {
                throw 'HOST_RESTART_CLIENT_NOT_PRESERVED'
            }
        } elseif ($e.pid -ne $e.newHostPid -or [guid]$e.process -ne [guid]$e.newHostProcess) {
            throw 'HOST_RESTART_NEW_HOST_IDENTITY_INVALID'
        }
    }
    foreach ($name in @('newWire','newEpoch','newHostProcess','newHostPid','checkpoint','checkpointSha256')) {
        if ($HostEvidence.$name -cne $ClientEvidence.$name) { throw "HOST_RESTART_PAIR_MISMATCH $name" }
    }
    Assert-HostRestartNumber $Interruption.pid 'interruption.pid' 1 ([int]::MaxValue)
    Assert-HostRestartNumber $Interruption.exitCode 'interruption.exitCode' -1 -1
    if ($HostEvidence.pid -eq $ClientEvidence.pid -or [guid]$HostEvidence.process -eq [guid]$ClientEvidence.process -or
        $Interruption.status -cne 'OWNED_PROCESS_TERMINATED' -or $Interruption.pid -ne $HostBefore.pid -or
        $Interruption.checkpointPath -ine $HostBefore.checkpointPath -or
        $Interruption.checkpointSha256 -cne $HostEvidence.checkpointSha256) { throw 'HOST_RESTART_INTERRUPTION_INVALID' }
}

function Update-ProbeHostRestart {
    if (-not $HostRestart) { return }
    if (-not $script:hostRestartInterrupted -and (Test-Path -LiteralPath (Join-Path $run 'A\host-restart-kill-ready.ok'))) {
        Assert-ProbeHealth
        $old = @($script:owners | Where-Object Role -CEQ 'A')
        if ($old.Count -ne 1 -or $old[0].Process.HasExited) { throw 'HOST_RESTART_ORIGINAL_OWNER_MISSING' }
        $old = $old[0]
        $before = Get-Content -LiteralPath (Join-Path $old.Runtime 'host-restart-before.json') -Raw | ConvertFrom-Json
        Assert-ProbeHostRestartBefore $before 'A'
        $identity = [guid]$old.Arguments[[Array]::IndexOf($old.Arguments, '-etgm-client-id') + 1]
        $checkpoint = [IO.Path]::GetFullPath((Join-Path $run ('recovery\A\host-' + $identity.ToString('N') + '.bin')))
        if ($before.pid -ne $old.Pid -or $before.participant -cne $identity.ToString('N') -or
            $before.checkpointPath -ine $checkpoint) { throw 'HOST_RESTART_INTERRUPTION_SOURCE_INVALID' }
        [ordered]@{status='OWNED_TERMINATION_REQUESTED';pid=$old.Pid;start=$old.Start.ToString('o');
            executable=$exe;checkpointPath=$checkpoint} | ConvertTo-Json |
            Set-Content -LiteralPath (Join-Path $run 'host-interruption-intent.json') -Encoding utf8NoBOM
        $stop = Stop-ProbeOwnedProcess -Process $old.Process -StartedAt $old.Start -Executable $exe -WaitMilliseconds 10000
        $old.Process.Refresh()
        if ($stop -or -not $old.Process.HasExited -or $old.Process.ExitCode -ne -1) { throw "HOST_RESTART_TERMINATION_FAILED $stop" }
        $frozen = Join-Path $run 'host-interruption-checkpoint.bin'
        Copy-Item -LiteralPath $checkpoint -Destination $frozen
        $hash = (Get-FileHash -LiteralPath $checkpoint).Hash
        if ((Get-FileHash -LiteralPath $frozen).Hash -cne $hash) { throw 'HOST_RESTART_CHECKPOINT_FREEZE_MISMATCH' }
        [ordered]@{status='OWNED_PROCESS_TERMINATED';pid=$old.Pid;start=$old.Start.ToString('o');executable=$exe;
            exitCode=$old.Process.ExitCode;checkpointPath=$checkpoint;checkpointSha256=$hash;
            frozenCheckpoint=$frozen;stoppedAt=(Get-Date).ToString('o')} | ConvertTo-Json |
            Set-Content -LiteralPath (Join-Path $run 'host-interruption.json') -Encoding utf8NoBOM
        $old.Interrupted = $true
        $script:hostRestartInterrupted = $true
        Write-Output "INTERRUPTED A PID=$($old.Pid) verified owned host termination; checkpoint retained"
    }
    if ($script:hostRestartInterrupted -and -not $script:hostRestartLaunched -and
        (Test-Path -LiteralPath (Join-Path $run 'B\host-restart-offline.ok'))) {
        Assert-ProbeHealth
        $clientBefore = Get-Content -LiteralPath (Join-Path $run 'B\host-restart-before.json') -Raw | ConvertFrom-Json
        $offline = Get-Content -LiteralPath (Join-Path $run 'B\host-restart-offline.json') -Raw | ConvertFrom-Json
        Assert-ProbeHostRestartOffline $offline $clientBefore
        if (Get-Process EtG -ErrorAction SilentlyContinue | Where-Object { $_.Id -notin @($script:owners | ForEach-Object Pid) }) {
            throw 'Unowned game appeared; host restart cancelled.'
        }
        $socket = [Net.Sockets.UdpClient]::new()
        try { $socket.Client.Bind([Net.IPEndPoint]::new([Net.IPAddress]::Any, 18177)) } finally { $socket.Dispose() }
        $old = @($script:owners | Where-Object Interrupted)[0]
        $runtime = Join-Path $run 'A-restarted'
        $arguments = @(Get-ProbeHostRestartArguments -Original $old.Arguments -Runtime $runtime)
        $process = Start-Process -FilePath $exe -WorkingDirectory $runtime -ArgumentList $arguments -WindowStyle Hidden -PassThru
        $owner = [pscustomobject]@{Role='A';Process=$process;Start=$null;Pid=0;Runtime=$runtime;HangAt=$null;
            Capture=$null;CaptureStart=$null;CapturePath=$captureTool;Arguments=$arguments;Interrupted=$false;
            SelectedPath=(Join-Path $run 'A-restarted-selected.ok')}
        $script:owners += $owner
        $owner.Pid = $process.Id
        $owner.Start = $process.StartTime
        if ($owner.Start -isnot [datetime] -or $owner.Start -eq [datetime]::MinValue) { throw 'HOST_RESTART_LAUNCH_IDENTITY_MISSING' }
        [ordered]@{pid=$owner.Pid;start=$owner.Start.ToString('o');executable=$exe;arguments=$arguments;
            productHash=(Get-FileHash -LiteralPath $product).Hash;fixtureHash=$fixtureHash} | ConvertTo-Json |
            Set-Content -LiteralPath (Join-Path $runtime 'launch.json') -Encoding utf8NoBOM
        $script:hostRestartLaunched = $true
        Write-Output "RESTARTED A PID=$($owner.Pid) same endpoint; native continue-host menu required"
    }
}
