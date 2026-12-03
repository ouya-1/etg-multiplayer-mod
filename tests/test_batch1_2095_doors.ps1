#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot

function Read-Product([string]$file, [bool]$baseline) {
    if (!$baseline) { return [IO.File]::ReadAllText((Join-Path $project "src/$file")) }
    $lines = & git -C $project show "31e4cd65:src/$file"
    if ($LASTEXITCODE) { throw "Cannot read baseline source: $file" }
    return $lines -join "`n"
}

function Get-Members([string]$text, [string[]]$names) {
    foreach ($name in $names) {
        $matches = [regex]::Matches($text, '(?ms)^        (?:private|public) [^\r\n]*?\b' + $name + '\([^;{}]*\)\s*\{.*?^        \}')
        if ($matches.Count -ne 1) { throw "Expected one product member: $name" }
        $matches[0].Value
    }
}

function Compile-Ready([bool]$baseline) {
    $namespace = if ($baseline) { 'FloorReady2095Before' } else { 'FloorReady2095After' }
    $floors = Read-Product 'EtgMultiplayerFloors.cs' $baseline
    $layout = Read-Product 'EtgMultiplayerLayoutBarrier.cs' $baseline
    $members = @(Get-Members $floors 'HandleFloorReady') +
        @(Get-Members $layout @('AcceptPeerLayoutHash', 'JudgePeerLayout', 'PeerLayoutAllowsBegin'))
    $template = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'FloorReady2095Tests.cs'))
    $source = $template.Replace('__TEST_NAMESPACE__', $namespace).Replace('// __PRODUCTION_MEMBERS__', ($members -join "`n"))
    Add-Type -Language CSharp -TypeDefinition $source -PassThru | Where-Object Name -CEQ EtgMultiplayerPlugin
}

function Compile-Doors([bool]$baseline) {
    $namespace = if ($baseline) { 'DoorIndex2095Before' } else { 'DoorIndex2095After' }
    $doors = Read-Product 'EtgMultiplayerDoorLock.cs' $baseline
    $wire = Read-Product 'EtgMultiplayerDoorLockWire.cs' $baseline
    $mastery = Read-Product 'EtgMultiplayerMasteryHiddenFloor.cs' $baseline
    $fieldNames = 'DoorLockIndexLimit|DoorIndexRefreshSeconds|doorControllers|doorObjectById|doorObjectOrder|doorIndex\w*|placedDoorLocks|doorReplayTargets'
    $fields = [regex]::Matches($doors, '(?m)^        private [^;\r\n]*?\b(?:' + $fieldNames + ')\b(?: = [^;]+|, doorIndexRoomCount)?;') |
        ForEach-Object { $_.Value }
    $names = @('DescribeDoor', 'DoorIdFor', 'CollectDoorSnapshotTargetsInto', 'ReplayDoorLockSnapshotsTo',
        'TryResolveDoorObject', 'IsDoorObjectLive')
    $postfixes = @('CollectSleepingDoorSnapshotTargetsPostfix', 'CollectSleepingDoorSnapshotsPostfix')
    $masteryNames = @('TryResolveSleepingDoorObjectPostfix')
    $rules = ''
    if ($baseline) {
        $names += 'CacheDoorObject', 'IsCachedDoorValid'
        $masteryNames += $postfixes
        foreach ($postfix in $postfixes) {
            if (!$mastery.Contains(('new HarmonyMethod(hooks, "{0}")' -f $postfix))) { throw "Baseline missing hookup: $postfix" }
        }
        $rules = (Get-Members (Read-Product 'EtgMultiplayerMasteryHiddenFloorRules.cs' $true) @(
            'ShouldWakeSleepingTargetOnHost', 'ShouldIncludeSleepingDoorInSnapshot')) -join "`n"
        $resolve = 'TryResolveSleepingDoorObjectPostfix(this, kind, mode, id, position, ref result, ref found);'
    } else {
        if ($mastery.Contains('"CollectDoorSnapshotTargetsInto"')) { throw 'Candidate still patches the indexed collector' }
        $names += 'DoorControllerStartPostfix', 'DoorControllerDestroyPostfix', 'DoorLockAwakePostfix', 'RebuildDoorIndex', 'DoorIndexIsCurrent',
            'IndexDoorLock', 'DoorInIndexScene', 'IsIndexedDoorMatch'
        $resolve = 'TryResolveSleepingDoorObjectPostfix(this, result, found);'
    }
    if (!$mastery.Contains('new HarmonyMethod(hooks, "TryResolveSleepingDoorObjectPostfix")')) { throw 'Missing sleeping resolve hookup' }
    $members = @(Get-Members $doors $names) + @(Get-Members $mastery $masteryNames)
    $memberText = $members -join "`n"
    if ($baseline) {
        $collectCall = 'CollectDoorSnapshotTargetsInto(snapshotTargets);'
        if (!$memberText.Contains($collectCall)) { throw 'Missing replay collector call' }
        $combinedCalls = ($postfixes | ForEach-Object { "${_}(this, snapshotTargets);" }) -join "`n"
        $memberText = $memberText.Replace($collectCall, "$collectCall`n$combinedCalls")
    }
    $template = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'DoorIndex2095Tests.cs'))
    $source = $template.Replace('__TEST_NAMESPACE__', $namespace).Replace('// __PRODUCTION_FIELDS__', ($fields -join "`n"))
    $source = $source.Replace('// __PRODUCTION_MEMBERS__', $memberText)
    $source = $source.Replace('// __MASTERY_RULES__', $rules).Replace('// __MASTERY_RESOLVE__', $resolve)
    $source += "`n" + ($wire -replace '(?m)^using System;\r?\n', '' -creplace 'namespace EtgMultiplayer\b', "namespace $namespace")
    Add-Type -Language CSharp -TypeDefinition $source -PassThru | Where-Object Name -CEQ EtgMultiplayerPlugin
}

$readyBefore = Compile-Ready $true
$readyAfter = Compile-Ready $false
$doorsBefore = Compile-Doors $true
$doorsAfter = Compile-Doors $false
$null = $readyAfter.GetMethod('VerifyRetention').Invoke($null, [object[]]@())
$null = $doorsAfter.GetMethod('VerifyChanges').Invoke($null, [object[]]@())
$null = $doorsAfter.GetMethod('VerifyMissCooldown').Invoke($null, [object[]]@())
$null = $doorsAfter.GetMethod('VerifyAdditiveRoomsScene').Invoke($null, [object[]]@())
'PASS 64 door misses share one rebuild; late active lock resolves now, late dormant door after cooldown'
'PASS 0x0C admission/retention/ACK, combined snapshot/resolve and indexed never-started sleepers'
foreach ($inputLocks in @($false, $true)) {
    $before = $readyBefore.GetMethod('Measure').Invoke($null, [object[]]@(2048, $inputLocks))
    $after = $readyAfter.GetMethod('Measure').Invoke($null, [object[]]@(2048, $inputLocks))
    $expected = if ($inputLocks) { '1024,1024,2048,1024' } else { '2048,0,2048,2048' }
    $expectedAfter = if ($inputLocks) { '1024,0,2048,1024' } else { $expected }
    if (($before -join ',') -ne $expected -or ($after -join ',') -ne $expectedAfter) {
        throw "Unexpected 0x0C work: $before -> $after"
    }
    "PASS inputLocks=$inputLocks work=[heart snapshots,door replays,native readiness polls,drill attempts] packets=2048 before=$($before -join ',') after=$($after -join ',')"
}
'PASS first heart snapshot dropped in fixture; next 0x0C resends with no transport gate'
$before = $doorsBefore.GetMethod('Measure').Invoke($null, [object[]]@(2048))
$after = $doorsAfter.GetMethod('Measure').Invoke($null, [object[]]@(2048))
if ($before[0] -ne 6144 -or $after[0] -ne 0 -or $before[1] -ne 45056 -or $after[1] -ne $before[1] -or
    $before[2] -le 0 -or $after[2] -ne 0 -or $after[3] -ne 0) {
    throw "Unexpected snapshot work: $before -> $after"
}
"PASS combined work=[global door searches,snapshot messages,allocated bytes,scene-root reads] replays=2048 before=$($before -join ',') after=$($after -join ',')"
$beforeSearches = $doorsBefore.GetMethod('MeasureLookupSearches').Invoke($null, [object[]]@(2048))
$afterSearches = $doorsAfter.GetMethod('MeasureLookupSearches').Invoke($null, [object[]]@(2048))
if ($beforeSearches -ne 2048 -or $afterSearches -ne 0) { throw "Unexpected lookup searches: $beforeSearches -> $afterSearches" }
"PASS rotating 80 doors, lookups=2048 global searches before=$beforeSearches after=$afterSearches"
