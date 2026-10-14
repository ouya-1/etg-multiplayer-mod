#requires -Version 7.0
[CmdletBinding()]
param([string]$Run, [string]$OutputPath, [switch]$SelfTest)
$ErrorActionPreference = 'Stop'

function Read-CaseEvents([object[]]$Rows) {
    $stages = @('source_created', 'snapshot_sent', 'snapshot_received', 'replica_created',
        'native_destruction', 'script_vanish', 'remove_received', 'replica_expired')
    $index = @{}
    $events = [Collections.Generic.List[object]]::new()
    $lastFrame = -1
    $lastTime = -1.0
    foreach ($row in $Rows) {
        $id = [uint32]::Parse($row.id, [Globalization.CultureInfo]::InvariantCulture)
        $frame = [int]::Parse($row.frame, [Globalization.CultureInfo]::InvariantCulture)
        $time = [double]::Parse($row.seconds, [Globalization.CultureInfo]::InvariantCulture)
        if ($id -eq 0 -or $row.stage -cnotin $stages -or $frame -lt 0 -or $time -lt 0 -or
            [double]::IsNaN($time) -or [double]::IsInfinity($time) -or
            $frame -lt $lastFrame -or $time -lt $lastTime) { throw 'Invalid or unordered case event.' }
        $event = [pscustomobject]@{id=$id;stage=$row.stage;frame=$frame;seconds=$time;order=$events.Count
            wave=[int]::Parse($row.wave, [Globalization.CultureInfo]::InvariantCulture)
            ordinal=[int]::Parse($row.ordinal, [Globalization.CultureInfo]::InvariantCulture)}
        if (-not $index.ContainsKey($id)) { $index[$id] = @{} }
        if ($index[$id].ContainsKey($event.stage)) { throw 'Duplicate first-event identity/stage.' }
        $index[$id][$event.stage] = $event
        $events.Add($event)
        $lastFrame = $frame
        $lastTime = $time
    }
    [pscustomobject]@{byId=$index;events=$events.ToArray()}
}

function Creation-Percentile([object[]]$Values, [double]$Fraction) {
    if ($Values.Count -eq 0) { return $null }
    $sorted = @($Values | Sort-Object)
    $sorted[[math]::Max(0, [math]::Ceiling($sorted.Count * $Fraction) - 1)]
}

function Creation-Distribution([object[]]$Values) {
    [ordered]@{samples=$Values.Count;p50=Creation-Percentile $Values .5
        p95=Creation-Percentile $Values .95;p99=Creation-Percentile $Values .99
        maximum=Creation-Percentile $Values 1}
}

function Measure-Creation($Source, $Client) {
    $delays = [Collections.Generic.List[object]]::new()
    $missing = [Collections.Generic.List[object]]::new()
    $unmatched = [Collections.Generic.List[uint32]]::new()
    $violations = [Collections.Generic.List[object]]::new()
    $pending = @{}
    $terminal = @{}
    $pendingPeak = 0
    foreach ($event in $Client.events) {
        if ($event.stage -ceq 'snapshot_received' -and -not $terminal.ContainsKey($event.id)) {
            $pending[$event.id] = $event
            $pendingPeak = [math]::Max($pendingPeak, $pending.Count)
        } elseif ($event.stage -ceq 'replica_created') {
            if (-not $pending.ContainsKey($event.id)) {
                $violations.Add([ordered]@{id=$event.id;kind='create_without_live_receipt';frame=$event.frame})
            }
            $pending.Remove($event.id)
        } elseif ($event.stage -cin @('remove_received', 'replica_expired')) {
            $pending.Remove($event.id)
            $terminal[$event.id] = $true
        }
    }
    foreach ($id in @($Client.byId.Keys | Sort-Object)) {
        $events = $Client.byId[$id]
        $received = $events.snapshot_received
        $created = $events.replica_created
        $removed = $events.remove_received
        $sourceEvents = $Source.byId[$id]
        $born = if ($null -ne $sourceEvents) { $sourceEvents.source_created } else { $null }
        if ($null -eq $born) { $unmatched.Add($id) }
        if ($null -ne $created -and $null -ne $received) {
            $delays.Add([pscustomobject]@{id=$id;wave=if ($null -ne $born) {$born.wave} else {-1}
                milliseconds=1000 * ($created.seconds - $received.seconds)
                frames=$created.frame - $received.frame;frame=$created.frame})
        } elseif ($null -ne $received) {
            $death = if ($null -ne $sourceEvents) { $sourceEvents.native_destruction } else { $null }
            $missing.Add([ordered]@{id=$id;wave=if ($null -ne $born) {$born.wave} else {$null}
                ordinal=if ($null -ne $born) {$born.ordinal} else {$null}
                sourceLifetimeFrames=if ($null -ne $born -and $null -ne $death) {$death.frame-$born.frame} else {$null}
                sourceLifetimeMs=if ($null -ne $born -and $null -ne $death) {1000*($death.seconds-$born.seconds)} else {$null}
                scriptVanishObserved=$null -ne $sourceEvents -and $sourceEvents.ContainsKey('script_vanish')
                terminalObserved=$terminal.ContainsKey($id);removeReceived=$null -ne $removed
                receiveToRemoveMs=if ($null -ne $removed) {1000*($removed.seconds-$received.seconds)} else {$null}})
        }
    }
    $waves = @(foreach ($group in ($delays | Group-Object wave | Sort-Object {[int]$_.Name})) {
        [ordered]@{wave=[int]$group.Name;receiveToCreateMs=Creation-Distribution @($group.Group.milliseconds)
            receiveToCreateFrames=Creation-Distribution @($group.Group.frames)}
    })
    $sourceIds = @($Source.byId.Keys | Where-Object { $Source.byId[$_].ContainsKey('source_created') })
    [ordered]@{
        receivedIds=@($Client.events | Where-Object stage -CEQ 'snapshot_received').Count
        createdIds=@($Client.events | Where-Object stage -CEQ 'replica_created').Count
        sourceCreatedIds=$sourceIds.Count
        sourceIdsWithoutReceipt=@($sourceIds | Where-Object {
            -not $Client.byId.ContainsKey($_) -or -not $Client.byId[$_].ContainsKey('snapshot_received')
        } | Sort-Object)
        clientIdsWithoutSource=$unmatched.ToArray()
        receiveToCreateMs=Creation-Distribution @($delays.milliseconds)
        receiveToCreateFrames=Creation-Distribution @($delays.frames)
        creationsOver75Ms=@($delays | Where-Object milliseconds -GT 75).Count
        creationsOver150Ms=@($delays | Where-Object milliseconds -GT 150).Count
        createsPerFrame=@($delays | Group-Object frame | Group-Object Count |
            Sort-Object {[int]$_.Name} | ForEach-Object { [ordered]@{creates=[int]$_.Name;frames=$_.Count} })
        observedUnmaterializedPeak=$pendingPeak
        observedUnmaterializedAtEnd=$pending.Count
        notCreated=$missing.ToArray();lifecycleViolations=$violations.ToArray();waves=$waves
    }
}

if ($SelfTest) {
    function Event($Id, $Stage, $Frame, $Seconds, $Wave = -1, $Ordinal = -1) {
        [pscustomobject]@{id="$Id";stage=$Stage;frame="$Frame";seconds="$Seconds";wave="$Wave";ordinal="$Ordinal"}
    }
    $source = Read-CaseEvents @(
        (Event 1 source_created 100 30 0 0), (Event 2 source_created 100 30 0 1),
        (Event 3 source_created 100 30 0 2), (Event 3 native_destruction 101 30.02))
    $client = Read-CaseEvents @(
        (Event 1 snapshot_received 1 1), (Event 2 snapshot_received 1 1),
        (Event 3 snapshot_received 1 1), (Event 1 replica_created 1 1.005),
        (Event 3 remove_received 2 1.02), (Event 2 replica_created 3 1.04))
    $result = Measure-Creation $source $client
    if ($result.receivedIds -ne 3 -or $result.createdIds -ne 2 -or
        $result.receiveToCreateFrames.maximum -ne 2 -or
        [math]::Abs($result.receiveToCreateMs.maximum - 40) -gt 1e-6) { throw 'Same-endpoint delay failed.' }
    if ($result.observedUnmaterializedPeak -ne 3 -or $result.observedUnmaterializedAtEnd -ne 0 -or
        $result.createsPerFrame.Count -ne 1 -or $result.createsPerFrame[0].frames -ne 2) { throw 'Queue or frame count failed.' }
    if ($result.notCreated.Count -ne 1 -or $result.notCreated[0].id -ne 3 -or
        -not $result.notCreated[0].removeReceived -or $result.notCreated[0].sourceLifetimeFrames -ne 1 -or
        [math]::Abs($result.notCreated[0].sourceLifetimeMs - 20) -gt 1e-6) { throw 'Terminal-before-create failed.' }
    $late = Measure-Creation $source (Read-CaseEvents @(
        (Event 1 remove_received 1 1), (Event 1 snapshot_received 2 1.02)))
    if ($late.observedUnmaterializedPeak -ne 0 -or $late.notCreated.Count -ne 1) { throw 'Late receipt revived pending.' }
    $revived = Measure-Creation $source (Read-CaseEvents @(
        (Event 1 remove_received 1 1), (Event 1 snapshot_received 2 1.02),
        (Event 1 replica_created 3 1.04)))
    if ($revived.lifecycleViolations.Count -ne 1) { throw 'Creation after terminal was not detected.' }
    $unknown = Measure-Creation $source (Read-CaseEvents @((Event 99 snapshot_received 1 1)))
    if ($unknown.clientIdsWithoutSource.Count -ne 1 -or $unknown.sourceIdsWithoutReceipt.Count -ne 3) {
        throw 'Unmatched endpoint identity failed.'
    }
    $rejected = 0
    foreach ($rows in @(
        @((Event 1 snapshot_received 1 1), (Event 1 snapshot_received 2 1.02)),
        @((Event 1 snapshot_received 1 NaN)),
        @((Event 1 snapshot_received 2 1), (Event 2 snapshot_received 1 1.02)),
        @((Event 1 snapshot_received 1 2), (Event 2 snapshot_received 2 1)),
        @((Event 1 unknown_stage 1 1)))) {
        try { $null = Read-CaseEvents $rows } catch { $rejected++ }
    }
    if ($rejected -ne 5) { throw 'Malformed-event negative controls failed.' }
    if ((Creation-Percentile @(4,1,2,3) .95) -ne 4 -or
        $null -ne (Creation-Percentile @() .95)) { throw 'Nearest-rank or empty percentile failed.' }
    Write-Output 'PROJECTILE-CREATION-ANALYZER self-test=12/0 outputBytes=0'
    return
}

if (-not $Run -or -not $OutputPath) { throw 'Run and a fresh OutputPath are required.' }
$runRoot = (Resolve-Path -LiteralPath $Run).Path
$project = Split-Path $PSScriptRoot -Parent
$out = [IO.Path]::GetFullPath($OutputPath)
if (-not $out.StartsWith((Join-Path $project 'build') + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Test-Path -LiteralPath $out)) { throw 'Output must be a fresh file below this repository build directory.' }
$ancestor = [IO.DirectoryInfo]::new((Split-Path $out -Parent))
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Reparse output ancestor.'
    }
    $ancestor = $ancestor.Parent
}
$paths = @($PSCommandPath, (Join-Path $runRoot 'result.json'))
foreach ($role in @('A','B')) {
    $paths += Join-Path $runRoot "$role/projectile-case.json"
    $paths += Join-Path $runRoot "$role/projectile-case-events.tsv"
}
$inputs = @($paths | ForEach-Object {
    [ordered]@{path=$_;bytes=(Get-Item -LiteralPath $_).Length;sha256=(Get-FileHash -LiteralPath $_).Hash}
})
$identity = Get-Content -LiteralPath $paths[1] -Raw | ConvertFrom-Json
$endpoints = @{}
$statuses = @{}
foreach ($role in @('A','B')) {
    $status = Get-Content -LiteralPath (Join-Path $runRoot "$role/projectile-case.json") -Raw | ConvertFrom-Json
    if ($status.role -cne $role -or $status.caseId -cne $identity.projectileCase -or
        $status.lifecycleObservationDrops -ne 0) { throw 'Missing, mismatched or truncated case evidence.' }
    $trace = Join-Path $runRoot "$role/projectile-case-events.tsv"
    if ((Get-Content -LiteralPath $trace -TotalCount 1) -cne "id`tstage`tframe`tseconds`twave`tordinal") {
        throw 'Unexpected lifecycle trace schema.'
    }
    $endpoints[$role] = Read-CaseEvents @(Import-Csv -LiteralPath $trace -Delimiter "`t")
    if ($endpoints[$role].byId.Count -ne $status.uniqueWorldIds) { throw 'Case identity count mismatch.' }
    $statuses[$role] = $status.status
}
$summary = Measure-Creation $endpoints.A $endpoints.B
foreach ($input in $inputs) {
    if ((Get-FileHash -LiteralPath $input.path).Hash -cne $input.sha256) { throw 'Input changed during analysis.' }
}
$report = [ordered]@{schema=1;status='DIAGNOSTIC_ONLY';issue=25;caseId=$identity.projectileCase
    productHash=$identity.productHash;fixtureHash=$identity.fixtureHash;inputStatuses=$statuses
    inputs=$inputs;summary=$summary
    boundary='First-event observer only, not the product pending table or first rendered frame. Durations use one endpoint clock; IDs only join endpoints. No network transit-time, performance-pass, native destruction-cause or issue-closure claim.'
    cleanup=[ordered]@{status='NO_TEMP_OUTPUTS';beforeBytes=0;removedBytes=0
        retained='Only this lightweight report. Existing run inputs remain required and are not copied or modified.'}}
$null = New-Item -ItemType Directory -Path (Split-Path $out -Parent) -Force
$report | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $out -Encoding utf8NoBOM
$summary | ConvertTo-Json -Depth 7
