#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$RunDirectory,
    [switch]$FunctionsOnly
)
$ErrorActionPreference = 'Stop'

function Get-GunFixturePercentiles {
    param([double[]]$Values)
    if (-not $Values.Count) { return $null }
    foreach ($number in $Values) {
        if ([double]::IsNaN($number) -or [double]::IsInfinity($number) -or $number -lt 0) {
            throw 'Invalid sample value; not a zero or a passing frame.'
        }
    }
    $sorted = @($Values | Sort-Object)
    $quantile = { param($q) $sorted[[Math]::Max(0, [Math]::Ceiling($sorted.Count * $q) - 1)] }
    return [ordered]@{samples=$sorted.Count; p50=(& $quantile 0.5);
        p95=(& $quantile 0.95); p99=(& $quantile 0.99); max=$sorted[-1]}
}

function Convert-GunFixtureNumber {
    param([string]$Value)
    $number = 0.0
    if (-not [double]::TryParse($Value, [Globalization.NumberStyles]::Float,
        [Globalization.CultureInfo]::InvariantCulture, [ref]$number) -or
        [double]::IsNaN($number) -or [double]::IsInfinity($number)) {
        throw "Invalid numeric observation: $Value"
    }
    return $number
}

function Get-GunFixtureReceiptErrors {
    param($Request, [object[]]$Receipts)
    $errors = [Collections.Generic.List[string]]::new()
    if ($Receipts.Count -ne 2) { $errors.Add('TWO_PEER_RECEIPTS_REQUIRED') }
    foreach ($role in @('A','B')) {
        $matches = @($Receipts | Where-Object role -CEQ $role)
        if ($matches.Count -ne 1) { $errors.Add("ROLE_IDENTITY_$role"); continue }
        $receipt = $matches[0]
        foreach ($key in @('runId','caseId','variant','ownerRole','candidateSha256','fixtureSha256','gunId','issue')) {
            if ([string]$receipt.$key -cne [string]$Request.$key) { $errors.Add("IDENTITY_${role}_$key") }
        }
        if ($receipt.nativeUnityExecution -isnot [bool] -or -not $receipt.nativeUnityExecution) {
            $errors.Add("NOT_NATIVE_$role")
        }
        if ($receipt.status -cnotin @('OBSERVED_REVIEW_REQUIRED','OBSERVED_PARTIAL')) { $errors.Add("STATUS_$role") }
        if ($receipt.frameRows -le 0 -or $receipt.sampleSeconds -le 0) { $errors.Add("ZERO_SAMPLE_$role") }
        if ($receipt.observationDrops -ne 0 -or -not $receipt.inputRestored) { $errors.Add("INCOMPLETE_$role") }
        if ($receipt.productAcceptance -ne $false) { $errors.Add("UNSUPPORTED_PASS_CLAIM_$role") }
    }
    return @($errors.ToArray())
}

function Get-GunFixtureWireDelay {
    param([object[]]$Source, [object[]]$Receiver)
    $sent = @{}
    foreach ($row in $Source | Where-Object stage -CEQ 'send') {
        if (-not $sent.ContainsKey($row.packetHash)) { $sent[$row.packetHash] = [long]$row.utcTicks }
    }
    $delays = [Collections.Generic.List[double]]::new()
    $seen = [Collections.Generic.HashSet[string]]::new()
    foreach ($row in $Receiver | Where-Object stage -CEQ 'receive') {
        if (-not $sent.ContainsKey($row.packetHash) -or -not $seen.Add($row.packetHash)) { continue }
        $ms = ([long]$row.utcTicks - $sent[$row.packetHash]) / 10000.0
        if ($ms -ge 0 -and $ms -le 2000) { $delays.Add($ms) }
    }
    return Get-GunFixturePercentiles -Values $delays.ToArray()
}

function Get-GunFixtureNearestRow {
    param([object[]]$Rows, [long]$Ticks, [long]$WindowTicks)
    if (-not $Rows.Count) { return $null }
    $best = $null
    $bestDelta = [long]::MaxValue
    foreach ($row in $Rows) {
        $delta = [Math]::Abs([long]$row.utcTicks - $Ticks)
        if ($delta -lt $bestDelta) { $bestDelta = $delta; $best = $row }
    }
    if ($best -ne $null -and $bestDelta -le $WindowTicks) { return $best }
    return $null
}

# #225 dual-wield evidence.  The second gun is judged from its own observation line, never from
# the primary gun's rows: a receiver-secondary row that copies the primary identity is a failure,
# a retirement that comes back is a failure, and the primary may not disappear with the secondary.
# Identity/retirement/wire-block checks are hard errors; angle/sprite/offset/operation alignment is
# recorded for review (first native window registers alignment, per plan §5.3).
function Get-GunFixtureDualReport {
    param($Request, [hashtable]$Visuals, [hashtable]$Wire)
    $errors = [Collections.Generic.List[string]]::new()
    $roles = @('A','B')
    $allSecondary = @()
    $visibleSecondary = @()
    $visiblePrimary = @()
    $copiesPrimary = 0
    foreach ($role in $roles) {
        if (-not $Visuals.ContainsKey($role)) { continue }
        $rows = @($Visuals[$role])
        $secondaryRows = @($rows | Where-Object { [string]$_.side -ceq 'receiver-secondary' })
        $allSecondary += $secondaryRows
        $roleSecondaryVisible = @($secondaryRows | Where-Object {
            [string]$_.visible -ceq 'True' -and [int]$_.gunId -ge 0 })
        $rolePrimaryVisible = @($rows | Where-Object {
            [string]$_.side -ceq 'receiver-primary' -and [string]$_.visible -ceq 'True' -and [int]$_.gunId -ge 0 })
        $visibleSecondary += $roleSecondaryVisible
        $visiblePrimary += $rolePrimaryVisible
        $primaryKeys = @($rolePrimaryVisible | ForEach-Object { "$($_.gunId)/$($_.collection)" } |
            Sort-Object -Unique)
        foreach ($row in $roleSecondaryVisible) {
            if ($primaryKeys -contains "$($row.gunId)/$($row.collection)") { $copiesPrimary++ }
        }
    }
    $variant = [string]$Request.variant
    if ($visibleSecondary.Count -eq 0) { $errors.Add('DUAL_SECONDARY_NEVER_DRAWN') }
    if ($visiblePrimary.Count -eq 0) { $errors.Add('DUAL_PRIMARY_NEVER_DRAWN') }
    if ($copiesPrimary -gt 0) { $errors.Add('DUAL_SECONDARY_COPIES_PRIMARY') }
    $identities = @($visibleSecondary | ForEach-Object { "$($_.gunId)/$($_.collection)" } |
        Sort-Object -Unique)
    if ($identities.Count -gt 1 -and $variant -cnotin @('swap','reconnect-handoff')) {
        $errors.Add('DUAL_SECONDARY_IDENTITY_SPLIT')
    }
    if ($variant -ceq 'drop-partner') {
        $absent = @($allSecondary | Where-Object { [int]$_.gunId -lt 0 })
        if ($absent.Count -eq 0) {
            $errors.Add('DUAL_SECONDARY_RETIRE_NOT_OBSERVED')
        } else {
            $firstAbsent = [long]((@($absent | Sort-Object { [long]$_.utcTicks }) | Select-Object -First 1).utcTicks)
            $resurrected = @($visibleSecondary | Where-Object { [long]$_.utcTicks -gt $firstAbsent })
            if ($resurrected.Count -gt 0) { $errors.Add('DUAL_SECONDARY_RESURRECTED_AFTER_RETIRE') }
            $primaryAfterRetire = @($visiblePrimary | Where-Object { [long]$_.utcTicks -gt $firstAbsent })
            if ($primaryAfterRetire.Count -eq 0) { $errors.Add('DUAL_PRIMARY_REMOVED_WITH_SECONDARY') }
        }
    }
    $owner = [string]$Request.ownerRole
    $other = if ($owner -ceq 'A') { 'B' } else { 'A' }
    $ownerWire = @()
    if ($Wire.ContainsKey($owner)) { $ownerWire = @($Wire[$owner]) }
    $otherWire = @()
    if ($Wire.ContainsKey($other)) { $otherWire = @($Wire[$other]) }
    $sendRows = @($ownerWire | Where-Object { [string]$_.stage -ceq 'send' })
    $presentSend = @($sendRows | Where-Object { (([int]$_.secondaryFlags) -band 1) -eq 1 })
    $receiveRows = @($otherWire | Where-Object { [string]$_.stage -ceq 'receive' })
    if ($presentSend.Count -eq 0) { $errors.Add('DUAL_SECONDARY_NEVER_ON_WIRE') }
    $sendByHash = @{}
    foreach ($row in $sendRows) {
        $key = [string]$row.packetHash
        if (-not $sendByHash.ContainsKey($key)) { $sendByHash[$key] = $row }
    }
    $matchedPairs = 0
    $wireMismatch = ''
    foreach ($row in $receiveRows) {
        $key = [string]$row.packetHash
        if (-not $sendByHash.ContainsKey($key)) { continue }
        $sent = $sendByHash[$key]
        $matchedPairs++
        foreach ($column in @('secondaryFlags','secondarySpriteId','secondaryAngle','secondaryPhase','secondaryOperation')) {
            if ([string]$sent.$column -cne [string]$row.$column) { $wireMismatch = $column; break }
        }
        if ($wireMismatch -ne '') { break }
    }
    if ($matchedPairs -eq 0) { $errors.Add('DUAL_WIRE_NO_MATCHED_PACKETS') }
    if ($wireMismatch -ne '') { $errors.Add('DUAL_WIRE_PAYLOAD_MISMATCH_' + $wireMismatch) }
    $operations = [Collections.Generic.HashSet[int]]::new()
    foreach ($row in $presentSend) {
        $phaseValue = [int]$row.secondaryPhase
        # 0..7: #223 added PhaseSlash=7 as a valid value on the existing phase byte.
        if ($phaseValue -lt 0 -or $phaseValue -gt 7) { $errors.Add('DUAL_SECONDARY_PHASE_INVALID'); break }
        $null = $operations.Add([int]$row.secondaryOperation)
    }
    $ownerSource = @()
    if ($Visuals.ContainsKey($owner)) {
        $ownerSource = @($Visuals[$owner] | Where-Object {
            [string]$_.side -ceq 'source-secondary' -and [string]$_.visible -ceq 'True' -and [int]$_.gunId -ge 0 })
    }
    $angleDeltas = [Collections.Generic.List[double]]::new()
    $rootDeltas = [Collections.Generic.List[double]]::new()
    $spriteSamples = 0
    $spriteMismatches = 0
    $operationSamples = 0
    $operationMismatches = 0
    foreach ($role in $roles) {
        if (-not $Visuals.ContainsKey($role)) { continue }
        $receiverRows = @($Visuals[$role] | Where-Object {
            [string]$_.side -ceq 'receiver-secondary' -and [string]$_.visible -ceq 'True' -and [int]$_.gunId -ge 0 })
        if (-not $receiverRows.Count) { continue }
        $roleReceive = @()
        if ($Wire.ContainsKey($role)) {
            $roleReceive = @($Wire[$role] | Where-Object { [string]$_.stage -ceq 'receive' })
        }
        foreach ($row in $receiverRows) {
            $wireRow = Get-GunFixtureNearestRow -Rows $roleReceive -Ticks ([long]$row.utcTicks) -WindowTicks 20000000
            if ($wireRow -ne $null) {
                $wireAngle = [double]$wireRow.secondaryAngle * 360.0 / 65535.0
                $delta = [Math]::Abs([double]$row.angle - $wireAngle)
                if ($delta -gt 180.0) { $delta = 360.0 - $delta }
                $angleDeltas.Add($delta)
                $spriteSamples++
                if ([int]$row.spriteId -ne [int]$wireRow.secondarySpriteId) { $spriteMismatches++ }
                $additional = [string]$row.additionalHands
                if ($additional -match 'op=([0-9]+):phase=([0-9]+)') {
                    $operationSamples++
                    if ([int]$Matches[1] -ne [int]$wireRow.secondaryOperation -or
                        [int]$Matches[2] -ne [int]$wireRow.secondaryPhase) { $operationMismatches++ }
                }
            }
            $sourceRow = Get-GunFixtureNearestRow -Rows $ownerSource -Ticks ([long]$row.utcTicks) -WindowTicks 20000000
            if ($sourceRow -ne $null) {
                $dx = [double]$row.rootX - [double]$sourceRow.rootX
                $dy = [double]$row.rootY - [double]$sourceRow.rootY
                $rootDeltas.Add([Math]::Sqrt($dx * $dx + $dy * $dy))
            }
        }
    }
    $maxAngle = 0.0
    foreach ($value in $angleDeltas) { if ($value -gt $maxAngle) { $maxAngle = $value } }
    $maxRoot = 0.0
    foreach ($value in $rootDeltas) { if ($value -gt $maxRoot) { $maxRoot = $value } }
    return [ordered]@{
        errors = @($errors.ToArray());
        receiverSecondaryRows = $allSecondary.Count;
        receiverSecondaryVisibleRows = $visibleSecondary.Count;
        receiverPrimaryVisibleRows = $visiblePrimary.Count;
        receiverSecondaryIdentities = $identities;
        secondaryCopiesPrimaryRows = $copiesPrimary;
        wireSecondaryPresentSamples = $presentSend.Count;
        wireMatchedPacketPairs = $matchedPairs;
        secondaryOperationDistinct = $operations.Count;
        alignedAngleSamples = $angleDeltas.Count;
        maxAlignedAngleDeltaDeg = $maxAngle;
        alignedSpriteSamples = $spriteSamples;
        alignedSpriteMismatches = $spriteMismatches;
        alignedRootSamples = $rootDeltas.Count;
        maxAlignedRootDeltaPx = $maxRoot;
        alignedOperationSamples = $operationSamples;
        alignedOperationMismatches = $operationMismatches;
    }
}

if ($FunctionsOnly) { return }
if (-not $RunDirectory) { throw 'RunDirectory is required.' }
$run = (Resolve-Path -LiteralPath $RunDirectory).Path
$request = Get-Content -LiteralPath (Join-Path $run 'request.json') -Raw | ConvertFrom-Json
$outer = Get-Content -LiteralPath (Join-Path $run 'run-result.json') -Raw | ConvertFrom-Json
$roles = @('A','B')
$receipts = @()
$missing = @()
foreach ($role in $roles) {
    $file = Join-Path $run "$role\gun-result.json"
    if (Test-Path -LiteralPath $file) { $receipts += Get-Content -LiteralPath $file -Raw | ConvertFrom-Json }
    else { $missing += "MISSING_$role" }
}
$errors = @($missing) + @(Get-GunFixtureReceiptErrors -Request $request -Receipts $receipts)
if (-not $outer.nativeUnityExecution) { $errors += 'OUTER_NOT_NATIVE' }
if ($outer.runId -cne $request.runId) { $errors += 'OUTER_RUN_ID' }
$timing = [ordered]@{}
$visualCounts = [ordered]@{}
$nativeEvents = [ordered]@{}
$allFrames = @{}
$allVisuals = @{}
$allWire = @{}
foreach ($role in $roles) {
    $framePath = Join-Path $run "$role\gun-frames.tsv"
    if (-not (Test-Path -LiteralPath $framePath)) { $errors += "MISSING_FRAMES_$role"; continue }
    $rows = @(Import-Csv -LiteralPath $framePath -Delimiter "`t")
    $allFrames[$role] = $rows
    $numbers = @($rows | Where-Object deltaMs -CNE 'NA' |
        ForEach-Object { Convert-GunFixtureNumber $_.deltaMs })
    $timing[$role] = Get-GunFixturePercentiles $numbers
    if (-not $timing[$role]) { $errors += "NO_TIMING_$role" }
    $receipt = @($receipts | Where-Object role -CEQ $role)
    if ($receipt.Count -eq 1 -and $rows.Count -ne $receipt[0].frameRows) { $errors += "TRUNCATED_FRAMES_$role" }
    $visualPath = Join-Path $run "$role\gun-visuals.tsv"
    $allVisuals[$role] = @()
    if (Test-Path -LiteralPath $visualPath) {
        $visualRows = @(Import-Csv -LiteralPath $visualPath -Delimiter "`t")
        $allVisuals[$role] = $visualRows
        $visualCounts[$role] = @($visualRows | Group-Object side,gunId,collection | ForEach-Object {
            [ordered]@{identity=$_.Name; samples=$_.Count;
                visible=@($_.Group | Where-Object visible -CEQ 'True').Count}
        })
    }
    $wirePath = Join-Path $run "$role\gun-wire.tsv"
    if (Test-Path -LiteralPath $wirePath) { $allWire[$role] = @(Import-Csv -LiteralPath $wirePath -Delimiter "`t") }
    $eventPath = Join-Path $run "$role\gun-events.tsv"
    if (Test-Path -LiteralPath $eventPath) {
        $nativeEvents[$role] = @(Import-Csv -LiteralPath $eventPath -Delimiter "`t" |
            Where-Object kind -In @('native-gun','wwise-post','native-vfx-pool','uncovered') |
            Group-Object kind | ForEach-Object { [ordered]@{kind=$_.Name; rows=$_.Count} })
    }
}
$delay = $null
$other = if ($request.ownerRole -eq 'A') {'B'} else {'A'}
if ($allWire.ContainsKey($request.ownerRole) -and $allWire.ContainsKey($other)) {
    $delay = Get-GunFixtureWireDelay $allWire[$request.ownerRole] $allWire[$other]
}
if ($request.observation -ceq 'functional' -and -not $delay) { $errors += 'NO_MATCHED_WEAPON_PACKETS' }
$dual = $null
if ($request.caseId -like 'gun-sync/dual-*' -and $request.observation -ceq 'functional') {
    $dual = Get-GunFixtureDualReport -Request $request -Visuals $allVisuals -Wire $allWire
    $errors += @($dual.errors)
}
$report = [ordered]@{
    schema=1; runId=$request.runId; issue=$request.issue; caseId=$request.caseId;
    gunId=$request.gunId; variant=$request.variant; ownerRole=$request.ownerRole;
    status=$(if ($errors.Count) {'INCOMPLETE_EVIDENCE'} else {'READY_FOR_CASE_REVIEW'});
    closeEligible=$false; productAcceptance=$false; errors=$errors;
    frameTimeMs=$timing; observationMode=$request.observation;
    weaponPacketDelayMs=$delay; visualIdentitySamples=$visualCounts; nativeEventCounts=$nativeEvents;
    dual=$dual;
    uncovered=@($receipts | ForEach-Object uncovered);
    reviewRequired=@(
        '按本票具名输入确认每个原生分支真实触发，未触发不算产品失败。',
        '用同一packetHash的发送/接收和operation对齐源帧及观察帧，扣除实测延迟后逐段核对。',
        'VFX调用数不等于可见效果；核对截图、资源、挂点和退休。音效另需真实Wwise输出与听感。',
        'Functional详细观测有额外开销；Timing仅用于同夹具负载下的帧耗时，不代证画面正确。',
        'dual 断言：receiver-secondary 复制主枪身份/副枪从未进入表示/退休后复活/主枪被误删/线上副枪块缺失或不一致为硬失败；angle/sprite/root/operation 对齐在本工具先登记（review 阈值 angle≤2°、root≤0.25px），首轮 native 不据其对产品判失败。',
        '本工具不自动关闭Issue；缺样本、异常、未覆盖或局部成功保留原票开放状态。')
}
$report | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath (Join-Path $run 'analysis.json') -Encoding utf8NoBOM
$report | ConvertTo-Json -Depth 20
