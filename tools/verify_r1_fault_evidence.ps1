param(
    [Parameter(Mandatory=$true)][string[]]$RunDirectories,
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$runRoot = [IO.Path]::GetFullPath((Join-Path $project 'build\four-player')) + '\'
$outputRoot = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + '\'
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $outputRoot ('r1-fault-audit-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (-not $output.StartsWith($outputRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Audit output must stay under build/next-round.' }
if (Test-Path -LiteralPath $output) { throw "Existing audit preserved: $output" }
$null = New-Item -ItemType Directory -Path $output
$inputs = New-Object 'System.Collections.Generic.HashSet[string]'
$rows = New-Object 'System.Collections.Generic.List[object]'
$runs = New-Object 'System.Collections.Generic.List[object]'
$issues = New-Object 'System.Collections.Generic.List[string]'
$profiles = @{}
function Read-Json([string]$Path) {
    $value = Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json
    $null = $inputs.Add($Path)
    return ,$value
}
function Read-Tsv([string]$Path) {
    $value = @(Import-Csv -LiteralPath $Path -Delimiter "`t")
    $null = $inputs.Add($Path)
    return $value
}
function Assert-Evidence([bool]$Passed, [string]$Message) {
    if (-not $Passed) { $issues.Add($Message) }
}
try {
    foreach ($path in $RunDirectories) {
        $run = [IO.Path]::GetFullPath($path)
        if (-not $run.StartsWith($runRoot, [StringComparison]::OrdinalIgnoreCase)) { throw "Not a workspace run: $run" }
        $result = Read-Json (Join-Path $run 'result.json')
        $plan = Read-Json (Join-Path $run 'inputs\effective-fault.json')
        $facts = Read-Json (Join-Path $run 'fault-results.json')
        if ($profiles.ContainsKey($plan.id)) { throw "Duplicate profile evidence: $($plan.id)" }
        $profiles[$plan.id] = $true
        Assert-Evidence ($result.infraResult -eq 'PASS' -and $result.protectedInputsUnchanged) "$run is not valid isolated evidence"
        $keys = New-Object 'System.Collections.Generic.HashSet[string]'
        foreach ($role in @('A','B','C','D')) {
            $roleResult = @($result.roles | Where-Object role -eq $role)
            Assert-Evidence ($roleResult.Count -eq 1 -and $roleResult[0].infraResult -eq 'PASS') "$run/$role missing independent result"
            $events = @()
            foreach ($file in Get-ChildItem -LiteralPath (Join-Path $run $role) -Filter '*-observations.tsv') {
                $events += @(Read-Tsv $file.FullName)
            }
            $finals = @($events | Where-Object kind -eq 'native-final')
            Assert-Evidence ($finals.Count -gt 0) "$run/$role has no native final observation"
            foreach ($event in $finals) { $null = $keys.Add($event.key) }
            $cleanup = @(Read-Tsv (Join-Path $run "$role\fixture-cleanup.tsv"))
            Assert-Evidence ($cleanup.Count -eq 1 -and $cleanup[0].surviving -eq '0' -and $cleanup[0].hooks -eq '0') "$run/$role did not clean up"
        }
        $totalDrop = $totalDuplicate = $totalOrder = $totalOutage = 0
        $directedDrops = New-Object 'System.Collections.Generic.List[object]'
        foreach ($role in @('B','C','D')) {
            $trace = @(Read-Tsv (Join-Path $run "fault\$role-delivery.tsv"))
            $null = $inputs.Add((Join-Path $run "fault\$role-packets.bin"))
            $received = @{}
            $scheduled = @{}
            $previousTrace = $previousDelivery = 0L
            $drop = $duplicate = $outage = 0
            $ordered = New-Object 'System.Collections.Generic.List[object]'
            $lateness = New-Object 'System.Collections.Generic.List[double]'
            foreach ($entry in $trace) {
                Assert-Evidence ([long]$entry.traceOrdinal -eq $previousTrace + 1) "$run/$role trace ordinal gap"
                $previousTrace = [long]$entry.traceOrdinal
                if ($entry.action -eq 'received') {
                    Assert-Evidence (-not $received.ContainsKey($entry.inputOrdinal)) "$run/$role duplicate receive identity"
                    $received[$entry.inputOrdinal] = $entry
                    continue
                }
                $original = $received[$entry.inputOrdinal]
                Assert-Evidence ($null -ne $original -and $original.bytes -eq $entry.bytes -and
                    $original.identity -eq $entry.identity -and $original.direction -eq $entry.direction) "$run/$role packet length/identity/direction differs from receive"
                if ($entry.reason -notin @('clean','unaffected','case-reset') -and $entry.action -ne 'held') {
                    Assert-Evidence ($keys.Contains($entry.stage)) "$run/$role fault cannot be linked to a native case"
                }
                if ($entry.action -eq 'scheduled') {
                    Assert-Evidence (-not $scheduled.ContainsKey($entry.scheduleOrdinal)) "$run/$role duplicate schedule identity"
                    $scheduled[$entry.scheduleOrdinal] = $entry
                    if ($entry.reason -in @('seeded-duplicate','directed-duplicate')) { $duplicate++ }
                } elseif ($entry.action -eq 'dropped') {
                    $drop++
                    if ($entry.reason -eq 'outage') { $outage++ }
                    if ($entry.reason -eq 'directed-first') { $directedDrops.Add($entry) }
                } elseif ($entry.action -eq 'delivered') {
                    $pending = $scheduled[$entry.scheduleOrdinal]
                    Assert-Evidence ($null -ne $pending -and $pending.inputOrdinal -eq $entry.inputOrdinal -and
                        $pending.bytes -eq $entry.bytes -and $pending.direction -eq $entry.direction) "$run/$role actual send without matching scheduled metadata"
                    Assert-Evidence ([long]$entry.deliveryOrdinal -eq $previousDelivery + 1) "$run/$role actual delivery ordinal gap"
                    $previousDelivery = [long]$entry.deliveryOrdinal
                    if ($null -ne $pending) { $scheduled.Remove($entry.scheduleOrdinal) }
                    $late = [double]::Parse($entry.monotonicMs,[Globalization.CultureInfo]::InvariantCulture) -
                        [double]::Parse($entry.dueMs,[Globalization.CultureInfo]::InvariantCulture)
                    Assert-Evidence ($late -ge -0.01) "$run/$role delivered before its deadline"
                    if ($entry.reason -ne 'unaffected') { $lateness.Add($late) }
                    if ($entry.reason -in @('order21','order132')) { $ordered.Add($entry) }
                } elseif ($entry.action -eq 'cancelled') {
                    $pending = $scheduled[$entry.scheduleOrdinal]
                    Assert-Evidence ($null -eq $pending -or $pending.reason -eq 'unaffected') "$run/$role cancelled a case fault before delivery"
                    if ($null -ne $pending) { $scheduled.Remove($entry.scheduleOrdinal) }
                }
            }
            Assert-Evidence ($scheduled.Count -eq 0) "$run/$role has undelivered scheduled packets"
            $summary = @($facts | Where-Object role -eq $role)
            Assert-Evidence ($summary.Count -eq 1 -and [long]$summary[0].delivered -eq $previousDelivery -and
                [int]$summary[0].dropped -eq $drop -and [int]$summary[0].duplicates -eq $duplicate -and
                $summary[0].pending -eq 0 -and $summary[0].incompleteWindows -eq 0 -and -not $summary[0].failure) "$run/$role raw trace and proxy summary disagree"
            $orderText = ''
            if ($ordered.Count) {
                $sorted = @($ordered | Sort-Object { [long]$_.inputOrdinal })
                $orderText = ($ordered | ForEach-Object { ([array]::IndexOf($sorted,$_) + 1).ToString() }) -join ''
                $expected = if ($ordered[0].reason -eq 'order21') { '21' } else { '132' }
                Assert-Evidence ($orderText -eq $expected) "$run/$role explicit window was not actually delivered as $expected"
            }
            $totalDrop += $drop; $totalDuplicate += $duplicate; $totalOrder += $ordered.Count; $totalOutage += $outage
            $rows.Add([pscustomobject]@{profile=$plan.id; role=$role; delivered=$previousDelivery; dropped=$drop
                duplicated=$duplicate; explicitOrder=$orderText; outageDrops=$outage
                scheduledSendLatenessMaxMs=$(if ($lateness.Count) { [Math]::Round(($lateness | Measure-Object -Maximum).Maximum,3) } else { 0 })
                pending=$scheduled.Count; run=$run})
        }
        if ($plan.lossPercent -gt 0) { Assert-Evidence ($totalDrop -gt 0) "$run random loss was not exercised" }
        if ($plan.duplicatePercent -gt 0) { Assert-Evidence ($totalDuplicate -gt 0) "$run duplicates were not exercised" }
        if ($plan.outageMs -gt 0) { Assert-Evidence ($totalOutage -gt 0) "$run outage was not exercised" }
        foreach ($rule in $plan.rules) {
            if ($rule.action -eq 'drop') {
                $matched = @($directedDrops | Where-Object {
                    $_.message -eq ([int]$rule.message).ToString('X2') -and
                    ($rule.role -eq '*' -or $_.role -eq $rule.role) -and
                    ($rule.direction -eq '*' -or $_.direction -eq $rule.direction)
                })
                $expectedCount = if ($rule.role -ne '*' -and $rule.direction -ne '*') {
                    $matched.Count -eq [int]$rule.limit
                } else { $matched.Count -ge [int]$rule.limit }
                Assert-Evidence $expectedCount "$run directed drop has the wrong message/role/direction/count"
            }
            elseif ($rule.action -like 'order*') { Assert-Evidence ($totalOrder -gt 0) "$run explicit order was not exercised" }
        }
        $runs.Add([pscustomobject]@{profile=$plan.id; run=$run; infraResult=$result.infraResult
            productResult=$result.productResult; roles=$result.roles})
    }
    foreach ($required in @('weak80','bad150','blank-first-ack','coin-first-request','projectile-terminal',
        'pose-order21','pose-order132','duplicate5','outage500','outage2000')) {
        Assert-Evidence ($profiles.ContainsKey($required)) "Required R1 fault profile missing: $required"
    }
}
catch { $issues.Add($_.Exception.Message) }
finally {
    $rows | Export-Csv -LiteralPath (Join-Path $output 'delivery-summary.csv') -NoTypeInformation -Encoding UTF8
    $null = $inputs.Add($PSCommandPath)
    $inputs | ForEach-Object { [pscustomobject]@{ path=$_ } } |
        Export-Csv -LiteralPath (Join-Path $output 'inputs.csv') -NoTypeInformation -Encoding UTF8
    [pscustomobject]@{schema=1; acceptance='R1-O06'; infraResult=$(if ($issues.Count) {'INVALID'} else {'PASS'})
        productResult=$(if (@($runs | Where-Object productResult -eq 'FAIL').Count) {'FAIL'}
            elseif (@($runs | Where-Object productResult -eq 'PASS').Count) {'PASS'} else {'NOT_RUN'})
        issues=$issues.ToArray(); runs=$runs.ToArray(); scope='Raw UDP delivery order and packet metadata linked to independent native case observations; no payload-content verification or product repair.'} |
        ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding UTF8
}
Write-Output "R1_FAULT_AUDIT issues=$($issues.Count) $output"
if ($issues.Count) { $issues | Select-Object -First 12 | Write-Output; exit 2 }
