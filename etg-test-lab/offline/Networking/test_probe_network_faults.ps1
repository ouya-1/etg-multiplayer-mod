param([Parameter(Mandatory=$true)][string]$ProxyAssembly, [Parameter(Mandatory=$true)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$project = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$out = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (-not $out.StartsWith([IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $out) { throw 'Output already exists' }
$ProxyAssembly = (Resolve-Path -LiteralPath $ProxyAssembly).Path
$null = New-Item -ItemType Directory -Path $out
. (Join-Path $PSScriptRoot 'ProbeNetworkFaults.ps1')
$script:checks = 0
function Assert([bool]$Condition, [string]$Name) {
    if (-not $Condition) { throw "FAIL: $Name" }
    $script:checks++
}
$tokens = $null; $errors = $null
$launcher = Join-Path $PSScriptRoot '../../probes/run_real_play_probe.ps1'
$ast = [Management.Automation.Language.Parser]::ParseFile($launcher, [ref]$tokens, [ref]$errors)
Assert ($errors.Count -eq 0) 'launcher parses'
$profile = @($ast.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -eq 'NetworkProfile' })[0]
Assert ($profile.DefaultValue.Value -eq 'Direct') 'launcher default remains direct'
$networkInput = $ast.EndBlock.Statements | Where-Object {
    $_ -is [Management.Automation.Language.IfStatementAst] -and
    $_.Clauses[0].Item1.Extent.Text -eq "`$NetworkProfile -ne 'Direct'" -and
    $_.Extent.Text.Contains('PRECOMPILED_NETWORK_PROXY_REQUIRED')
}
$networkAdmission = $ast.EndBlock.Statements | Where-Object {
    $_ -is [Management.Automation.Language.IfStatementAst] -and $_.Extent.Text.Contains('throw ''NetworkProfile impairment requires')
}
$networkLoad = @($ast.FindAll({ param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and
    $node.Clauses[0].Item1.Extent.Text -eq "`$NetworkProfile -ne 'Direct'" -and
    $node.Extent.Text.Contains("if ('R1FaultPlan' -as [type])")
}, $true))
Assert (@($networkInput).Count -eq 1 -and @($networkAdmission).Count -eq 1 -and $networkLoad.Count -eq 1) 'one actual network preflight, admission and load branch'
$preflight = [scriptblock]::Create($ast.ParamBlock.Extent.Text + "`n" + $networkAdmission.Extent.Text + "`n" + $networkInput.Extent.Text)
$PrecompiledProbeDirectory = Join-Path $out 'bundle'
$proxyDirectory = Join-Path $PrecompiledProbeDirectory 'NetworkProxy'
$null = New-Item -ItemType Directory -Path $proxyDirectory
Copy-Item -LiteralPath $ProxyAssembly -Destination (Join-Path $proxyDirectory 'EtgmNetworkProxy.dll')
foreach ($mode in @('FullRun','UiCapture','FrameTimingPair')) {
    $parameters = @{$mode=$true;NetworkProfile='Loss80';PrecompiledProbeDirectory=$PrecompiledProbeDirectory}
    & $preflight @parameters
    Assert $true ('network admitted in ' + $mode)
}
& $preflight -NetworkProfile Direct
Assert $true 'direct has no proxy dependency'
foreach ($case in @(
    @{parameters=@{NetworkProfile='Loss80';FrameTimingPair=$true};error='PRECOMPILED_NETWORK_PROXY_REQUIRED'},
    @{parameters=@{NetworkProfile='Delay80';FullRun=$true;PrecompiledProbeDirectory=$out};error='PRECOMPILED_NETWORK_PROXY_REQUIRED'},
    @{parameters=@{NetworkProfile='Proxy0'};error='NetworkProfile impairment requires'},
    @{parameters=@{NetworkProfile='Loss80';FullRun=$true;RelayRoot='relay'};error='NetworkProfile impairment requires'},
    @{parameters=@{NetworkProfile='Loss80';FullRun=$true;IsolationOnly=$true};error='NetworkProfile impairment requires'}
)) {
    $failure = ''
    $parameters = $case.parameters
    try { & $preflight @parameters } catch { $failure = $_.Exception.Message }
    Assert ($failure.Contains($case.error)) ('network rejects ' + $case.error)
}
$inputs = Join-Path $out 'loaded-input'
$null = New-Item -ItemType Directory -Path $inputs
$NetworkProfile = 'Delay80'
$loadCode = [scriptblock]::Create($networkLoad[0].Extent.Text)
. $loadCode
Assert ($networkPlan.latencyMs -eq 80 -and ('R1UdpFaultProxy' -as [type])) 'actual runner branch loads private library without compilation'
$failure = ''
try { . $loadCode } catch { $failure = $_.Exception.Message }
Assert ($failure.Contains('Fault proxy types already loaded')) 'loaded-type run requires a fresh process'
Assert ($null -eq (Get-ProbeNetworkFaultPlan -Profile Direct)) 'default profile creates no proxy plan'
$cleanPlan = Get-ProbeNetworkFaultPlan -Profile Proxy0
$delay = Get-ProbeNetworkFaultPlan -Profile Delay80
$loss = Get-ProbeNetworkFaultPlan -Profile Loss80
$weak = Get-ProbeNetworkFaultPlan -Profile Weak80
Assert ($cleanPlan.latencyMs -eq 0 -and $cleanPlan.jitterMs -eq 0 -and $cleanPlan.lossPercent -eq 0 -and
    $cleanPlan.duplicatePercent -eq 0) 'zero-fault same-proxy baseline'
Assert ($delay.latencyMs -eq 80 -and $delay.jitterMs -eq 0 -and $delay.lossPercent -eq 0 -and
    $delay.duplicatePercent -eq 0) 'fixed delay profile'
Assert ($loss.latencyMs -eq 80 -and $loss.jitterMs -eq 0 -and $loss.lossPercent -eq 2 -and
    $loss.duplicatePercent -eq 0) 'loss arm changes only loss from delay arm'
Assert ($weak.latencyMs -eq 80 -and $weak.jitterMs -eq 30 -and $weak.lossPercent -eq 2 -and
    $weak.duplicatePercent -eq 1) 'weak profile'
Assert ($weak.scope -eq 'datagram' -and $weak.protocol -eq 0 -and $weak.includeControlInOutage -and
    $weak.rules.Count -eq 0) 'all payloads and control affected without decode'
$seed = 892748981
foreach ($plan in @($cleanPlan,$delay,$loss)) {
    foreach ($direction in @('c2h','h2c')) {
        $scheduler = [R1FaultScheduler]::new($plan, $seed)
        $scheduler.Arm('synthetic', $true, 1000)
        $expected = [Collections.Generic.List[long]]::new()
        for ($sequence = 1; $sequence -le 1000; $sequence++) {
            $scheduler.Accept([BitConverter]::GetBytes($sequence), 'B', $direction, (1000 + $sequence))
            if (([R1FaultScheduler]::Draw([uint32]$seed, 'B', $direction, $sequence) % 100) -ge $plan.lossPercent) { $expected.Add($sequence) }
        }
        $deliveries = @($scheduler.Drain(10000))
        Assert ($deliveries.Count -eq $expected.Count -and $scheduler.Drops -eq (1000 - $expected.Count)) ($plan.id + ' deterministic drop count ' + $direction)
        Assert (@(Compare-Object @($expected) @($deliveries.streamOrdinal)).Count -eq 0) ($plan.id + ' deterministic sequence selection ' + $direction)
        Assert (@($deliveries | Where-Object { $_.due - $_.acceptedMs -ne $plan.latencyMs -or $_.facts.protocol -ne 0 -or $_.facts.parsed }).Count -eq 0) ($plan.id + ' opaque datagram exact configured delay ' + $direction)
    }
}
$cancelScheduler = [R1FaultScheduler]::new($delay, $seed)
$cancelScheduler.Arm('cancel', $true, 0)
$cancelScheduler.Accept([byte[]]@(1), 'B', 'c2h', 0)
Assert ($cancelScheduler.Drain(79).Count -eq 0 -and $cancelScheduler.PendingCount -eq 1) 'delay cannot drain before due'
$cancelScheduler.Cancel()
Assert ($cancelScheduler.Cancelled -eq 1 -and $cancelScheduler.Drops -eq 0 -and $cancelScheduler.PendingCount -eq 0) 'cancelled pending is not random loss'
$loopback = [Collections.Generic.List[object]]::new()
foreach ($profileName in @('Proxy0','Delay80','Loss80')) {
    $plan = Get-ProbeNetworkFaultPlan -Profile $profileName
    $directory = Join-Path $out $profileName
    $hostSocket = [Net.Sockets.UdpClient]::new([Net.IPEndPoint]::new([Net.IPAddress]::Loopback, 0))
    $clientSocket = [Net.Sockets.UdpClient]::new([Net.IPEndPoint]::new([Net.IPAddress]::Loopback, 0))
    $hostSocket.Client.ReceiveBufferSize = 1048576
    $clientSocket.Client.ReceiveBufferSize = 1048576
    $proxy = $null
    $received = @{c2h=[Collections.Generic.List[int]]::new();h2c=[Collections.Generic.List[int]]::new()}
    $expected = @{c2h=[Collections.Generic.List[int]]::new();h2c=[Collections.Generic.List[int]]::new()}
    try {
        $proxy = [R1UdpFaultProxy]::new('B', 0, 0, $hostSocket.Client.LocalEndPoint.Port,
            $clientSocket.Client.LocalEndPoint.Port, $plan, $seed, $directory, $false)
        $proxy.Arm('FrameTimingPair', $true)
        $frontEndpoint = [Net.IPEndPoint]::new([Net.IPAddress]::Loopback, $proxy.ListenPort)
        $backEndpoint = [Net.IPEndPoint]::new([Net.IPAddress]::Loopback, $proxy.HostFacingPort)
        for ($sequence = 1; $sequence -le 256; $sequence++) {
            $payload = [BitConverter]::GetBytes($sequence)
            $null = $clientSocket.Send($payload, $payload.Length, $frontEndpoint)
            $null = $hostSocket.Send($payload, $payload.Length, $backEndpoint)
            foreach ($direction in @('c2h','h2c')) {
                if (([R1FaultScheduler]::Draw([uint32]$seed, 'B', $direction, $sequence) % 100) -ge $plan.lossPercent) { $expected[$direction].Add($sequence) }
            }
            if ($sequence % 8 -eq 0) { Start-Sleep -Milliseconds 3 }
        }
        $clock = [Diagnostics.Stopwatch]::StartNew()
        do {
            Assert-ProbeNetworkHealth -Links ([ordered]@{B=$proxy})
            foreach ($direction in @('c2h','h2c')) {
                $receiver = if ($direction -eq 'c2h') { $hostSocket } else { $clientSocket }
                while ($receiver.Available -gt 0) {
                    $source = [Net.IPEndPoint]::new([Net.IPAddress]::Any, 0)
                    $payload = $receiver.Receive([ref]$source)
                    $received[$direction].Add([BitConverter]::ToInt32($payload, 0))
                }
            }
            $complete = $received.c2h.Count -eq $expected.c2h.Count -and $received.h2c.Count -eq $expected.h2c.Count -and $proxy.Pending -eq 0
            if (-not $complete) { Start-Sleep -Milliseconds 2 }
        } while (-not $complete -and $clock.Elapsed.TotalSeconds -lt 10)
        Assert $complete ($profileName + ' actual two-direction delivery completed')
    } finally {
        try { if ($null -ne $proxy) { $cleanup = Stop-ProbeNetworkLinks -Links ([ordered]@{B=$proxy}) } }
        finally { $hostSocket.Dispose(); $clientSocket.Dispose() }
    }
    Assert ($cleanup.failures.Count -eq 0 -and $cleanup.links[0].pendingAfter -eq 0 -and $cleanup.links[0].cancelled -eq 0) ($profileName + ' proxy cleanup')
    Assert (-not (Test-Path -LiteralPath (Join-Path $directory 'B-packets.bin'))) ($profileName + ' packet capture explicitly off')
    $trace = @(Import-Csv -LiteralPath (Join-Path $directory 'B-delivery.tsv') -Delimiter "`t")
    Assert ($trace.Count -gt 0 -and $trace[0].PSObject.Properties.Name -notcontains 'sha256') ($profileName + ' no packet hash receipts')
    $lastTicks = 0L
    foreach ($row in $trace) {
        if ([long]$row.sourceTicks -lt $lastTicks) { throw 'Trace QPC moved backward' }
        $lastTicks = [long]$row.sourceTicks
    }
    Assert ($lastTicks -gt 0) ($profileName + ' trace carries monotonic source QPC')
    foreach ($direction in @('c2h','h2c')) {
        Assert (@(Compare-Object @($expected[$direction]) @($received[$direction])).Count -eq 0) ($profileName + ' received semantic sequences ' + $direction)
        $events = @($trace | Where-Object direction -eq $direction)
        $ingress = @($events | Where-Object action -eq 'received')
        $drops = @($events | Where-Object action -eq 'dropped')
        $sends = @($events | Where-Object action -eq 'delivered')
        Assert ($ingress.Count -eq 256 -and $drops.Count -eq (256 - $expected[$direction].Count) -and $sends.Count -eq $received[$direction].Count) ($profileName + ' trace matches real receive/drop/send ' + $direction)
        $late = @($sends | ForEach-Object { [double]$_.monotonicMs - [double]$_.dueMs })
        Assert (@($sends | Where-Object { [Math]::Abs([double]$_.dueMs - [double]$_.acceptedMs - $plan.latencyMs) -gt .002 }).Count -eq 0 -and
            @($late | Where-Object { $_ -lt -.002 }).Count -eq 0) ($profileName + ' accept-based delay and no early sends ' + $direction)
        $loopback.Add([pscustomobject]@{profile=$profileName;direction=$direction;ingress=$ingress.Count;drops=$drops.Count;received=$received[$direction].Count;
            configuredDelayMs=$plan.latencyMs;maxDueLatenessMs=($late | Measure-Object -Maximum).Maximum})
    }
}
$links = [ordered]@{}
$ports = @()
try {
    foreach ($role in @('B','C','D')) {
        $link = [R1UdpFaultProxy]::new($role, 0, 0, 18177, 18178, $weak, 83, $out)
        $links[$role] = $link
        $ports += $link.ListenPort,$link.HostFacingPort
        $link.Arm('FullRun', $true)
    }
    Assert-ProbeNetworkHealth -Links $links
    Assert (($ports | Select-Object -Unique).Count -eq 6) 'three clients use six distinct bound ports'
} finally { $clean = Stop-ProbeNetworkLinks -Links $links }
Assert ($clean.failures.Count -eq 0 -and $clean.links.Count -eq 3 -and
    @($clean.links | Where-Object { -not $_.disposed -or $_.pendingAfter -ne 0 }).Count -eq 0) 'all links disposed'
foreach ($port in $ports) {
    $socket = [Net.Sockets.UdpClient]::new([Net.IPEndPoint]::new([Net.IPAddress]::Loopback, $port))
    $socket.Dispose()
    Assert $true 'released port can be rebound'
}
$fake = [pscustomobject]@{ Pending=0; Delivered=0; Drops=0; Duplicates=0; Cancelled=0; Failure='disk failure'; Count=0 }
$fake | Add-Member -MemberType ScriptMethod -Name Dispose -Value { $this.Count++; throw 'close failure' }
$next = [pscustomobject]@{ Pending=0; Delivered=0; Drops=0; Duplicates=0; Cancelled=0; Failure=''; Count=0 }
$next | Add-Member -MemberType ScriptMethod -Name Dispose -Value { $this.Count++ }
$failed = $false
try { Assert-ProbeNetworkHealth -Links ([ordered]@{ B=$fake }) } catch { $failed = $_.Exception.Message.Contains('NETWORK_PROXY_FAILED B') }
Assert $failed 'proxy health error fails run'
$clean = Stop-ProbeNetworkLinks -Links ([ordered]@{ B=$fake; C=$next })
Assert ($fake.Count -eq 1 -and $next.Count -eq 1 -and $clean.failures.Count -eq 2) 'failed dispose does not skip next link'
$broken = [pscustomobject]@{ Delivered=0; Drops=0; Duplicates=0; Cancelled=0; Failure=''; Count=0 }
$broken | Add-Member -MemberType ScriptProperty -Name Pending -Value { throw 'getter failure' }
$broken | Add-Member -MemberType ScriptMethod -Name Dispose -Value { $this.Count++ }
$clean = Stop-ProbeNetworkLinks -Links ([ordered]@{ B=$broken; C=$next })
Assert ($broken.Count -eq 1 -and $next.Count -eq 2 -and $clean.failures.Count -gt 0 -and
    $null -eq $clean.links[0].pendingBefore) 'unavailable snapshot cannot skip disposal or report success'
$text = [IO.File]::ReadAllText($launcher)
Assert ($text.IndexOf("if (-not `$LaunchGame)") -lt $text.IndexOf('[R1UdpFaultProxy]::new')) 'compile-only does not bind proxies'
Assert ($text.IndexOf('$networkLinks[$role] = $link') -lt $text.IndexOf('$link.Arm(')) 'ownership registered before arm'
Assert ($text.Contains("elseif (`$networkLinks.Contains(`$role)) { '127.0.0.1:' + `$networkPorts[`$role].front }")) 'client uses proxy front endpoint'
Assert ($text.Contains('Assert-ProbeNetworkHealth -Links $networkLinks')) 'health loop includes proxy'
Assert ($text.Contains('Stop-ProbeNetworkLinks -Links $networkLinks') -and
    $text.Contains('Invoke-ProbeRunSafetyFinalization -Owners $owners')) 'proxy and existing game safety both retained'
Assert ($text.Contains("'network-plan.json'") -and $text.Contains("'network-result.json'") -and
    $text.Contains('packetCapture=$false; qpcFrequency=[Diagnostics.Stopwatch]::Frequency')) 'plan and outcome evidence wired'
Assert (-not $networkLoad[0].Extent.Text.Contains("'R1FaultEngine.cs'")) 'network runtime does not compile sources'
[ordered]@{ passed=$true; checks=$checks; nativeUnityExecution=$false; compilerInvoked=$false; realLoopbackSockets=$true; loopback=@($loopback); evidence=$out } |
    ConvertTo-Json | Tee-Object -FilePath (Join-Path $out 'result.json')
