# Gull (#80) transport verdict - fixture-local judgement.
# Deliberately NOT in the shared gates: tests/ProbeRunRules.ps1 and tests/run_real_play_probe.ps1 stay
# untouched by this issue. GO-80d was rejected because the old verdict demanded floorAfter == targetFloor,
# yet this fixture starts ON floor 1 (the target) and never descends: transport=none / floorAfter=-1 is
# the correct evidence there, not a failure. descendNeeded = targetFloor > entryFloor drives the branch,
# and the wrapper writes transport.descendNeeded / transport.reason into the receipt.
function Get-GullTransportVerdict {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory=$true)]$Receipt,
        [Parameter(Mandatory=$true)][int]$TargetFloor,
        [int]$EntryFloor = 1,
        [Parameter(Mandatory=$true)][string]$ExpectedRoom
    )
    $descendNeeded = $TargetFloor -gt $EntryFloor
    $entry = if ($null -ne $Receipt) { $Receipt.roomEntry } else { $null }
    $transport = if ($null -ne $entry) { $entry.transport } else { $null }
    $room = if ($null -ne $entry) { $entry.room } else { $null }
    $mode = if ($null -ne $transport) { [string]$transport.mode } else { '' }
    $departPath = if ($null -ne $transport) { [string]$transport.departPath } else { '' }
    $floorBefore = -1000
    $floorAfter = -1000
    if ($null -ne $transport) {
        if ($null -ne $transport.floorBefore) { $floorBefore = [int]$transport.floorBefore }
        if ($null -ne $transport.floorAfter) { $floorAfter = [int]$transport.floorAfter }
    }
    $roomName = if ($null -ne $room) { [string]$room.roomName } else { '' }
    $roomEntered = ($roomName -eq $ExpectedRoom)
    $descendObserved = (($mode -ne '') -and ($mode -ne 'none')) -or (($departPath -ne '') -and ($departPath -ne 'none'))
    if ($descendNeeded) {
        $passed = $roomEntered -and $descendObserved -and ($floorAfter -eq $TargetFloor)
        $reason = if ($passed) { 'descended-to-target-floor' } elseif (-not $descendObserved) { 'descend-required-but-absent' } else { 'descended-to-wrong-floor' }
    } else {
        # Already on the target floor: no descend is expected, so transport=none plus floorAfter=-1 is
        # correct evidence. A descend that did happen must still land on the target floor.
        $landedByDescend = $descendObserved -and ($floorAfter -eq $TargetFloor)
        $stayedOnTarget = (-not $descendObserved) -and (($floorAfter -eq -1) -or ($floorAfter -eq $TargetFloor))
        $passed = $roomEntered -and ($landedByDescend -or $stayedOnTarget)
        $reason = if ($passed) { 'already-on-target-floor' } elseif (-not $roomEntered) { 'wrong-room' } else { 'unexpected-descend-floor' }
    }
    [pscustomobject]@{
        passed = [bool]$passed
        descendNeeded = [bool]$descendNeeded
        reason = [string]$reason
        mode = $mode
        departPath = $departPath
        floorBefore = $floorBefore
        floorAfter = $floorAfter
        roomEntered = [bool]$roomEntered
        roomName = $roomName
        targetFloor = $TargetFloor
        entryFloor = $EntryFloor
    }
}