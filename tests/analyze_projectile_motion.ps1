#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Run,
    [Parameter(Mandatory)][string]$OutputPath
)
$ErrorActionPreference = 'Stop'
$runRoot = (Resolve-Path -LiteralPath $Run).Path
if (Test-Path -LiteralPath $OutputPath) { throw 'Use a new analysis output.' }
$identity = Get-Content -LiteralPath (Join-Path $runRoot 'result.json') -Raw | ConvertFrom-Json
$inputs = @()
$roleResults = @()
foreach ($role in $identity.roles) {
    $path = Join-Path $runRoot "$role/projectile-motion.tsv"
    $status = Get-Content -LiteralPath (Join-Path $runRoot "$role/projectile-motion-status.json") -Raw | ConvertFrom-Json
    $rows = @(Import-Csv -LiteralPath $path -Delimiter "`t")
    if ($status.failed -or $rows.Count -ne $status.rows) { throw "Incomplete motion trace $role" }
    $inputs += [pscustomobject]@{role=$role;path=$path;bytes=(Get-Item -LiteralPath $path).Length
        sha256=(Get-FileHash -LiteralPath $path).Hash;status=$status}
    $worldBefore = @{}
    $worldSource = @{}
    $teammateBefore = @{}
    $jumps = [Collections.Generic.List[object]]::new()
    $zeroMoving = [Collections.Generic.List[object]]::new()
    $reversals = [Collections.Generic.List[object]]::new()
    $replayMoving = [Collections.Generic.List[object]]::new()
    foreach ($row in $rows) {
        $key = "$($row.floor):$($row.owner):$($row.id)"
        if ($row.phase -ceq 'TickProjectileSync-before') {
            $worldBefore[$key] = $row
        } elseif ($row.phase -ceq 'TickProjectileSync-after' -and $worldBefore.ContainsKey($key)) {
            $previous = $worldBefore[$key]
            if ($previous.frame -ceq $row.frame -and $previous.objectId -ceq $row.objectId -and $row.objectId -cne '0') {
                $distance = [math]::Sqrt([math]::Pow(([double]$row.ax - [double]$previous.ax),2) +
                    [math]::Pow(([double]$row.ay - [double]$previous.ay),2))
                if ($distance -gt 0.01) {
                    $jumps.Add([pscustomobject]@{key=$key;distance=$distance;before=$previous;after=$row})
                }
            }
        } elseif ($row.phase -ceq 'world-packet-build') {
            if ($worldSource.ContainsKey($key)) {
                $previous = $worldSource[$key]
                $distance = [math]::Sqrt([math]::Pow(([double]$row.px - [double]$previous.px),2) +
                    [math]::Pow(([double]$row.py - [double]$previous.py),2))
                if ($distance -gt 0.01 -and [double]$row.vx -eq 0 -and [double]$row.vy -eq 0) {
                    $zeroMoving.Add([pscustomobject]@{key=$key;distance=$distance;before=$previous;after=$row})
                }
            }
            $worldSource[$key] = $row
        } elseif ($row.phase -ceq 'player-packet-build') {
            if ([double]$row.replayUntil -gt [double]$row.unscaledTime -and
                ([double]$row.vx -ne 0 -or [double]$row.vy -ne 0)) { $replayMoving.Add($row) }
        } elseif ($row.phase -ceq 'late' -and $row.channel -ceq 'teammate' -and $row.objectId -cne '0') {
            if ($teammateBefore.ContainsKey($key)) {
                $previous = $teammateBefore[$key]
                $speed = [math]::Sqrt([math]::Pow([double]$previous.vx,2) + [math]::Pow([double]$previous.vy,2))
                if ($speed -gt 0.1 -and $previous.objectId -ceq $row.objectId) {
                    $advance = (([double]$row.ax - [double]$previous.ax) * [double]$previous.vx +
                        ([double]$row.ay - [double]$previous.ay) * [double]$previous.vy) / $speed
                    if ($advance -lt -0.01) {
                        $reversals.Add([pscustomobject]@{key=$key;backwardsDistance=-$advance
                            repeatedSample=($previous.px -ceq $row.px -and $previous.py -ceq $row.py)
                            newSequence=($previous.sequence -cne $row.sequence);before=$previous;after=$row})
                    }
                }
            }
            $teammateBefore[$key] = $row
        }
    }
    $roleResults += [pscustomobject]@{
        role=$role;rows=$rows.Count
        phases=@($rows | Group-Object channel,phase | Select-Object Count,Name)
        worldSyncPositionWrites=$jumps.Count
        worldSyncLargePositionWrites=@($jumps | Where-Object distance -gt 4).Count
        largestWorldSyncWrites=@($jumps | Sort-Object distance -Descending | Select-Object -First 8)
        zeroVelocityMovingSourceSamples=$zeroMoving.Count
        largestZeroVelocitySourceMoves=@($zeroMoving | Sort-Object distance -Descending | Select-Object -First 8)
        replayPacketsWithNonzeroVelocity=$replayMoving.Count
        replayExamples=@($replayMoving | Select-Object -First 8)
        teammateBackwardsSteps=$reversals.Count
        teammateRepeatedSampleBackwardsSteps=@($reversals | Where-Object { $_.repeatedSample -and $_.newSequence }).Count
        largestTeammateBackwardsSteps=@($reversals | Sort-Object backwardsDistance -Descending | Select-Object -First 8)
    }
}
$result = [pscustomobject]@{
    schema=1;scope='observed-motion-only-not-gameplay-acceptance';run=$runRoot
    productSha256=$identity.productHash;fixtureSha256=$identity.fixtureHash
    nativeRunStatus=$identity.status;traceInputs=$inputs;roles=$roleResults
}
$result | ConvertTo-Json -Depth 9 | Set-Content -LiteralPath $OutputPath -Encoding utf8NoBOM
$roleResults | Select-Object role,rows,worldSyncPositionWrites,worldSyncLargePositionWrites,
    zeroVelocityMovingSourceSamples,replayPacketsWithNonzeroVelocity,teammateBackwardsSteps,
    teammateRepeatedSampleBackwardsSteps | ConvertTo-Json
