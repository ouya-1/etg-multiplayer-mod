param()
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build/probe-network-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$manifest = foreach ($relative in @('tests/ProbeNetworkFaults.ps1','tests/run_real_play_probe.ps1',
    'tests/R1FaultEngine.cs','tools/R1UdpFaultProxy.cs','tests/test_probe_network_faults.ps1')) {
    $path = Join-Path $out (Split-Path -Leaf $relative)
    Copy-Item -LiteralPath (Join-Path $project $relative) -Destination $path
    [ordered]@{ source=$relative; frozen=$path; sha256=(Get-FileHash -LiteralPath $path).Hash }
}
$manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'source-manifest.json') -Encoding utf8NoBOM
. (Join-Path $out 'ProbeNetworkFaults.ps1')
Add-Type -Path (Join-Path $out 'R1FaultEngine.cs'),(Join-Path $out 'R1UdpFaultProxy.cs')
$script:checks = 0
function Assert([bool]$Condition, [string]$Name) {
    if (-not $Condition) { throw "FAIL: $Name" }
    $script:checks++
}
Assert ($null -eq (Get-ProbeNetworkFaultPlan -Profile Direct)) 'default profile creates no proxy plan'
$delay = Get-ProbeNetworkFaultPlan -Profile Delay80
$weak = Get-ProbeNetworkFaultPlan -Profile Weak80
Assert ($delay.latencyMs -eq 80 -and $delay.jitterMs -eq 0 -and $delay.lossPercent -eq 0 -and
    $delay.duplicatePercent -eq 0) 'fixed delay profile'
Assert ($weak.latencyMs -eq 80 -and $weak.jitterMs -eq 30 -and $weak.lossPercent -eq 2 -and
    $weak.duplicatePercent -eq 1) 'weak profile'
Assert ($weak.scope -eq 'datagram' -and $weak.protocol -eq 0 -and $weak.includeControlInOutage -and
    $weak.rules.Count -eq 0) 'all payloads and control affected without decode'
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
$fake = [pscustomobject]@{ Pending=0; Delivered=0; Drops=0; Duplicates=0; Failure='disk failure'; Count=0 }
$fake | Add-Member -MemberType ScriptMethod -Name Dispose -Value { $this.Count++; throw 'close failure' }
$next = [pscustomobject]@{ Pending=0; Delivered=0; Drops=0; Duplicates=0; Failure=''; Count=0 }
$next | Add-Member -MemberType ScriptMethod -Name Dispose -Value { $this.Count++ }
$failed = $false
try { Assert-ProbeNetworkHealth -Links ([ordered]@{ B=$fake }) } catch { $failed = $_.Exception.Message.Contains('NETWORK_PROXY_FAILED B') }
Assert $failed 'proxy health error fails run'
$clean = Stop-ProbeNetworkLinks -Links ([ordered]@{ B=$fake; C=$next })
Assert ($fake.Count -eq 1 -and $next.Count -eq 1 -and $clean.failures.Count -eq 2) 'failed dispose does not skip next link'
$broken = [pscustomobject]@{ Delivered=0; Drops=0; Duplicates=0; Failure=''; Count=0 }
$broken | Add-Member -MemberType ScriptProperty -Name Pending -Value { throw 'getter failure' }
$broken | Add-Member -MemberType ScriptMethod -Name Dispose -Value { $this.Count++ }
$clean = Stop-ProbeNetworkLinks -Links ([ordered]@{ B=$broken; C=$next })
Assert ($broken.Count -eq 1 -and $next.Count -eq 2 -and $clean.failures.Count -gt 0 -and
    $null -eq $clean.links[0].pendingBefore) 'unavailable snapshot cannot skip disposal or report success'
$tokens = $null; $errors = $null
$launcher = Join-Path $out 'run_real_play_probe.ps1'
$ast = [Management.Automation.Language.Parser]::ParseFile($launcher, [ref]$tokens, [ref]$errors)
Assert ($errors.Count -eq 0) 'launcher parses'
$profile = @($ast.ParamBlock.Parameters | Where-Object { $_.Name.VariablePath.UserPath -eq 'NetworkProfile' })[0]
Assert ($profile.DefaultValue.Value -eq 'Direct') 'launcher default remains direct'
$text = [IO.File]::ReadAllText($launcher)
Assert ($text.Contains("if (`$NetworkProfile -ne 'Direct' -and ((-not `$FullRun -and -not `$UiCapture) -or `$RelayRoot -or `$IsolationOnly))")) 'unsupported modes rejected'
Assert ($text.IndexOf("if (-not `$LaunchGame)") -lt $text.IndexOf('[R1UdpFaultProxy]::new')) 'compile-only does not bind proxies'
Assert ($text.IndexOf('$networkLinks[$role] = $link') -lt $text.IndexOf("`$link.Arm('FullRun'")) 'ownership registered before arm'
Assert ($text.Contains("elseif (`$networkLinks.Contains(`$role)) { '127.0.0.1:' + `$networkPorts[`$role].front }")) 'client uses proxy front endpoint'
Assert ($text.Contains('Assert-ProbeNetworkHealth -Links $networkLinks')) 'health loop includes proxy'
Assert ($text.Contains('Stop-ProbeNetworkLinks -Links $networkLinks') -and
    $text.Contains('Invoke-ProbeRunSafetyFinalization -Owners $owners')) 'proxy and existing game safety both retained'
Assert ($text.Contains("`$sourceHashes['network-plan.json']") -and $text.Contains("'network-result.json'")) 'plan and outcome evidence wired'
[ordered]@{ passed=$true; checks=$checks; nativeUnityExecution=$false; realLoopbackSockets=$true; evidence=$out } |
    ConvertTo-Json | Tee-Object -FilePath (Join-Path $out 'result.json')
