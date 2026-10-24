#Requires -Version 7.0
# Offline positive/negative controls for the Gull transport verdict (no game, no native window).
# Case 1 mirrors GO-80d exactly (floor-1 fixture, no descend); case 2 is the required negative control
# (targetFloor=2 variant must demand a real descend and fail without one); cases 3-4 cover a real
# descend and a wrong room.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'transport-judgement.ps1')
$checks = 0
$failures = [System.Collections.Generic.List[string]]::new()
function Check([string]$name, [bool]$ok, [string]$detail) {
    $script:checks++
    if ($ok) { Write-Output ('field-ok ' + $name + ' | ' + $detail) }
    else { $script:failures.Add($name); Write-Output ('field-FAIL ' + $name + ' | ' + $detail) }
}
function New-Receipt([string]$mode, [string]$departPath, [int]$floorBefore, [int]$floorAfter, [string]$roomName, [int]$elevatorScanned) {
    return [pscustomobject]@{
        roomEntry = [pscustomobject]@{
            transport = [pscustomobject]@{ mode = $mode; departPath = $departPath; floorBefore = $floorBefore; floorAfter = $floorAfter; elevatorScanned = $elevatorScanned }
            room = [pscustomobject]@{ roomName = $roomName }
        }
    }
}
# case 1: GO-80d shape - already on floor 1, no descend, floor not sampled (-1)
$c1 = Get-GullTransportVerdict -Receipt (New-Receipt 'none' 'none' -1 -1 'GatlingGullRoom05' 0) -TargetFloor 1 -EntryFloor 1 -ExpectedRoom 'GatlingGullRoom05'
Check 'floor1-no-descend-accepted' ($c1.passed -eq $true -and $c1.descendNeeded -eq $false -and $c1.reason -eq 'already-on-target-floor') ('passed=' + $c1.passed + ' descendNeeded=' + $c1.descendNeeded + ' reason=' + $c1.reason)
# case 2: negative control - targetFloor=2 variant must demand a real descend and reject none
$c2 = Get-GullTransportVerdict -Receipt (New-Receipt 'none' 'none' -1 -1 'GatlingGullRoom05' 0) -TargetFloor 2 -EntryFloor 1 -ExpectedRoom 'GatlingGullRoom05'
Check 'floor2-missing-descend-rejected' ($c2.passed -eq $false -and $c2.descendNeeded -eq $true -and $c2.reason -eq 'descend-required-but-absent') ('passed=' + $c2.passed + ' descendNeeded=' + $c2.descendNeeded + ' reason=' + $c2.reason)
# case 3: targetFloor=2 with a real descend to floor 2
$c3 = Get-GullTransportVerdict -Receipt (New-Receipt 'descend' 'elevator' 1 2 'GatlingGullRoom05' 1) -TargetFloor 2 -EntryFloor 1 -ExpectedRoom 'GatlingGullRoom05'
Check 'floor2-descend-accepted' ($c3.passed -eq $true -and $c3.reason -eq 'descended-to-target-floor') ('passed=' + $c3.passed + ' reason=' + $c3.reason)
# case 4: wrong room is never accepted
$c4 = Get-GullTransportVerdict -Receipt (New-Receipt 'none' 'none' -1 -1 'GatlingGullRoom01' 0) -TargetFloor 1 -EntryFloor 1 -ExpectedRoom 'GatlingGullRoom05'
Check 'wrong-room-rejected' ($c4.passed -eq $false -and $c4.reason -eq 'wrong-room') ('passed=' + $c4.passed + ' reason=' + $c4.reason)
if ($failures.Count -eq 0) { Write-Output ('TRANSPORT-GATE-PASS checked=' + $checks + ' failed=[]'); exit 0 }
Write-Output ('TRANSPORT-GATE-FAIL checked=' + $checks + ' failed=[' + ($failures -join ',') + ']')
exit 1