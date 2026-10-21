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

function Get-GunFixtureDualWindow {
    # 窗口锚点（momus addendum C1）：起点=该 role 自己 gun-events.tsv 的 kind=native-dual-pair；
    # 终点优先 native-dual-end，其次 action-end，再退回该 role wire 最后一条 secondary present 行；
    # 终点后追加 lead-out（实测尾长，封顶 BudgetTicks=2000ms）。超预算只记 evidence，不是产品失败。
    param([string]$Role, [hashtable]$Events, [hashtable]$Wire, [long]$BudgetTicks)
    if ($Events -eq $null) { $Events = @{} }
    if ($Wire -eq $null) { $Wire = @{} }
    $evidence = [Collections.Generic.List[string]]::new()
    $roleEvents = @()
    if ($Events.ContainsKey($Role)) { $roleEvents = @($Events[$Role]) }
    $startTick = [long]0
    $startAnchor = ''
    foreach ($row in $roleEvents) {
        if ([string]$row.kind -ceq 'native-dual-pair') {
            $startTick = [long]$row.utcTicks
            $startAnchor = 'native-dual-pair'
            break
        }
    }
    if ($startAnchor -eq '') { return $null }
    $endTick = [long]0
    $endAnchor = ''
    foreach ($row in $roleEvents) {
        if ([string]$row.kind -cne 'native-dual-end') { continue }
        $tick = [long]$row.utcTicks
        if ($tick -ge $startTick -and ($endTick -eq 0 -or $tick -lt $endTick)) {
            $endTick = $tick
            $endAnchor = 'native-dual-end'
        }
    }
    if ($endAnchor -eq '') {
        foreach ($row in $roleEvents) {
            if ([string]$row.kind -cne 'action-end') { continue }
            $tick = [long]$row.utcTicks
            if ($tick -ge $startTick -and ($endTick -eq 0 -or $tick -lt $endTick)) {
                $endTick = $tick
                $endAnchor = 'action-end'
            }
        }
    }
    $roleWire = @()
    if ($Wire.ContainsKey($Role)) { $roleWire = @($Wire[$Role]) }
    $lastSecondaryTick = [long]0
    foreach ($row in $roleWire) {
        if ((([int]$row.secondaryFlags) -band 1) -ne 1) { continue }
        $tick = [long]$row.utcTicks
        if ($tick -gt $lastSecondaryTick) { $lastSecondaryTick = $tick }
    }
    if ($endAnchor -eq '') {
        if ($lastSecondaryTick -ge $startTick) {
            $endTick = $lastSecondaryTick
            $endAnchor = 'last-wire-secondary'
        } else {
            return $null
        }
    }
    $endAnchorTick = $endTick
    $naturalTail = $lastSecondaryTick - $endAnchorTick
    if ($naturalTail -lt 0) { $naturalTail = 0 }
    $leadOut = $naturalTail
    if ($leadOut -gt $BudgetTicks) {
        $leadOut = $BudgetTicks
        $evidence.Add('WINDOW_BUDGET_EXCEEDED')
    }
    return [ordered]@{
        startTick = $startTick;
        endTick = ($endAnchorTick + $leadOut);
        startAnchor = $startAnchor;
        endAnchor = $endAnchor;
        endAnchorTick = $endAnchorTick;
        naturalTailTicks = $naturalTail;
        leadOutTicks = $leadOut;
        startLeadInTicks = [long]0;
        evidence = @($evidence.ToArray());
    }
}

# #225 dual-wield evidence.  The second gun is judged from its own observation line, never from
# the primary gun's rows.  Identity checks are time-paired and window-bounded: a row only "copies
# the primary" when the receiver-primary observation at the SAME moment carries the same identity,
# and receiver identity is compared with the source only inside the native dual window anchored by
# gun-events.tsv (momus addendum C1/C2).  Transition rows within the measured latency of the
# receiver's own identity change are recorded, not failed; every other row must match.  The
# binding pair from cases.json is a hard requirement for the stable window identity.  Retirement
# and wire checks stay hard.  Window evidence and per-role boundaries are reported for review.
function Get-GunFixtureDualReport {
    param($Request, [hashtable]$Visuals, [hashtable]$Wire, [hashtable]$Events = @{}, $Cases = $null)
    if ($Visuals -eq $null) { $Visuals = @{} }
    if ($Wire -eq $null) { $Wire = @{} }
    if ($Events -eq $null) { $Events = @{} }
    $errors = [Collections.Generic.List[string]]::new()
    $roles = @('A','B')
    $allSecondary = @()
    $visibleSecondary = @()
    $visiblePrimary = @()
    $secondaryByRole = @{}
    foreach ($role in $roles) {
        if (-not $Visuals.ContainsKey($role)) { continue }
        $rows = @($Visuals[$role])
        $secondaryRows = @($rows | Where-Object { [string]$_.side -ceq 'receiver-secondary' })
        $secondaryByRole[$role] = $secondaryRows
        $allSecondary += $secondaryRows
        $visibleSecondary += @($secondaryRows | Where-Object {
            [string]$_.visible -ceq 'True' -and [int]$_.gunId -ge 0 })
        $visiblePrimary += @($rows | Where-Object {
            [string]$_.side -ceq 'receiver-primary' -and [string]$_.visible -ceq 'True' -and [int]$_.gunId -ge 0 })
    }
    $variant = [string]$Request.variant
    if ($visibleSecondary.Count -eq 0) { $errors.Add('DUAL_SECONDARY_NEVER_DRAWN') }
    if ($visiblePrimary.Count -eq 0) { $errors.Add('DUAL_PRIMARY_NEVER_DRAWN') }

    # 源端（owner 自己的 source-secondary）身份时间线：只用于报告稳定身份与 swap 诊断；
    # 真正的判定窗口来自 gun-events.tsv 锚点（C1），不再用身份 run 反推窗口。
    $owner = [string]$Request.ownerRole
    $other = if ($owner -ceq 'A') { 'B' } else { 'A' }
    $ownerSource = @()
    if ($Visuals.ContainsKey($owner)) {
        $ownerSource = @($Visuals[$owner] | Where-Object {
            [string]$_.side -ceq 'source-secondary' -and [string]$_.visible -ceq 'True' -and [int]$_.gunId -ge 0 } |
            Sort-Object { [long]$_.utcTicks })
    }
    $runs = [Collections.Generic.List[object]]::new()
    foreach ($row in $ownerSource) {
        $key = "$($row.gunId)/$($row.collection)"
        $ticks = [long]$row.utcTicks
        if ($runs.Count -eq 0 -or $runs[$runs.Count - 1].id -cne $key) {
            $runs.Add([pscustomobject]@{id=$key; startTicks=$ticks; endTicks=$ticks; rows=1})
        } else {
            $run = $runs[$runs.Count - 1]
            $run.endTicks = $ticks
            $run.rows = $run.rows + 1
        }
    }
    $changes = @()
    for ($index = 1; $index -lt $runs.Count; $index++) { $changes += [long]$runs[$index].startTicks }
    $variantAllowsIdentityChanges = $variant -cin @('swap','reconnect-handoff')
    $dominant = $null
    foreach ($run in $runs) {
        if ($dominant -eq $null -or $run.rows -gt $dominant.rows) { $dominant = $run }
    }
    $sourceSecondaryIdentities = @($ownerSource | ForEach-Object { "$($_.gunId)/$($_.collection)" } |
        Sort-Object -Unique)
    $stableSourceIdentity = if ($dominant -ne $null) { [string]$dominant.id } else { '' }
    if ($ownerSource.Count -eq 0) { $errors.Add('DUAL_SOURCE_SECONDARY_NEVER_DRAWN') }

    # cases.json binding pair：双持身份必须落在 {gunId, partnerGunId} 内（dual-pair 22↔35/143↔379，
    # dual-break 22↔35）；swap 允许顺序变化但仍须是配对内身份。缺绑定只记 evidence，不误判失败。
    $bindingPartnerGunId = -1
    $bindingVariant = ''
    if ($Cases -ne $null) {
        foreach ($caseItem in @($Cases.cases)) {
            if ([string]$caseItem.id -cne [string]$Request.caseId) { continue }
            foreach ($bindItem in @($caseItem.variantBindings)) {
                if ([int]$bindItem.gunId -ne [int]$Request.gunId) { continue }
                if ([string]$bindItem.variant -ceq [string]$Request.variant) { $bindingPartnerGunId = [int]$bindItem.partnerGunId; $bindingVariant = [string]$bindItem.variant; break }
            }
            if ($bindingPartnerGunId -lt 0) {
                foreach ($bindItem in @($caseItem.variantBindings)) {
                    if ([int]$bindItem.gunId -ne [int]$Request.gunId) { continue }
                    $bindingPartnerGunId = [int]$bindItem.partnerGunId
                    $bindingVariant = [string]$bindItem.variant
                    break
                }
            }
            break
        }
    }
    $expectedPairGunIds = @([int]$Request.gunId)
    if ($bindingPartnerGunId -ge 0) { $expectedPairGunIds += $bindingPartnerGunId }

    # 每 role 独立求窗（C1）：role 自己或 owner 的 native-dual-pair 锚点；无锚时才回退到
    # source-secondary 可见跨度，并把 NATIVE_DUAL_PAIR_ANCHOR_MISSING 记成 evidence。
    $budgetTicks = [long]20000000
    $ownerWindow = Get-GunFixtureDualWindow -Role $owner -Events $Events -Wire $Wire -BudgetTicks $budgetTicks
    $roleWindows = [ordered]@{}
    $windowEvidence = [Collections.Generic.List[string]]::new()
    if ($Cases -eq $null) { $windowEvidence.Add('CASES_CATALOG_MISSING') }
    foreach ($windowRole in $roles) {
        $roleWindow = Get-GunFixtureDualWindow -Role $windowRole -Events $Events -Wire $Wire -BudgetTicks $budgetTicks
        $propagated = $false
        if ($roleWindow -eq $null -and $ownerWindow -ne $null) {
            $roleWindow = $ownerWindow
            $propagated = $true
            $windowEvidence.Add('ROLE_WINDOW_PROPAGATED_FROM_OWNER:' + $windowRole)
        }
        if ($roleWindow -eq $null) {
            if ($ownerSource.Count -eq 0) { continue }
            $roleWindow = [ordered]@{
                startTick = [long]$ownerSource[0].utcTicks;
                endTick = [long]$ownerSource[$ownerSource.Count - 1].utcTicks;
                startAnchor = 'source-secondary-visible';
                endAnchor = 'source-secondary-visible';
                endAnchorTick = [long]$ownerSource[$ownerSource.Count - 1].utcTicks;
                naturalTailTicks = [long]0;
                leadOutTicks = [long]0;
                startLeadInTicks = [long]0;
                evidence = @('NATIVE_DUAL_PAIR_ANCHOR_MISSING');
            }
            $windowEvidence.Add('NATIVE_DUAL_PAIR_ANCHOR_MISSING:' + $windowRole)
        }
        $roleWindows[$windowRole] = [ordered]@{
            startTick = $roleWindow.startTick;
            endTick = $roleWindow.endTick;
            startAnchor = $roleWindow.startAnchor;
            endAnchor = $roleWindow.endAnchor;
            endAnchorTick = $roleWindow.endAnchorTick;
            naturalTailTicks = $roleWindow.naturalTailTicks;
            leadOutTicks = $roleWindow.leadOutTicks;
            propagated = $propagated;
            evidence = @($roleWindow.evidence);
        }
        foreach ($item in @($roleWindow.evidence)) {
            if (-not $windowEvidence.Contains([string]$item)) { $windowEvidence.Add([string]$item) }
        }
    }

    # 窗口内/外 receiver-secondary 行（C3 的非清空证据）：每 role 独立过滤。
    $windowEntries = @()
    $inWindowRows = 0
    $outOfWindowRows = 0
    $inWindowByRole = [ordered]@{}
    $outOfWindowByRole = [ordered]@{}
    $receiverChangesByRole = @{}
    foreach ($windowRole in $roles) {
        if (-not $roleWindows.Contains($windowRole)) { continue }
        if (-not $Visuals.ContainsKey($windowRole)) { continue }
        $roleWindow = $roleWindows[$windowRole]
        $roleSecondaryVisible = @($Visuals[$windowRole] | Where-Object {
            [string]$_.side -ceq 'receiver-secondary' -and [string]$_.visible -ceq 'True' -and [int]$_.gunId -ge 0 } |
            Sort-Object { [long]$_.utcTicks })
        $roleChanges = @()
        $previousReceiverIdentity = ''
        foreach ($row in $roleSecondaryVisible) {
            $receiverKey = "$($row.gunId)/$($row.collection)"
            if ($previousReceiverIdentity -ne '' -and $receiverKey -cne $previousReceiverIdentity) {
                $roleChanges += [long]$row.utcTicks
            }
            $previousReceiverIdentity = $receiverKey
        }
        $receiverChangesByRole[$windowRole] = $roleChanges
        $inCount = 0
        $outCount = 0
        foreach ($row in $roleSecondaryVisible) {
            $ticks = [long]$row.utcTicks
            if ($ticks -ge [long]$roleWindow.startTick -and $ticks -le [long]$roleWindow.endTick) {
                $windowEntries += [pscustomobject]@{role=$windowRole; row=$row}
                $inCount++
            } else {
                $outCount++
            }
        }
        $inWindowRows += $inCount
        $outOfWindowRows += $outCount
        $inWindowByRole[$windowRole] = $inCount
        $outOfWindowByRole[$windowRole] = $outCount
    }
    $windowRows = @($windowEntries | ForEach-Object { $_.row })
    $receiverChangeCount = 0
    foreach ($changeRole in $receiverChangesByRole.Keys) {
        $receiverChangeCount += @($receiverChangesByRole[$changeRole]).Count
    }
    if ($windowEntries.Count -eq 0 -and $ownerSource.Count -gt 0 -and $roleWindows.Count -gt 0) {
        $errors.Add('DUAL_RECEIVER_SECONDARY_MISSING_IN_WINDOW')
    }

    # 同刻配对（C2）：只在窗口内比较；同 frame 优先，否则 utcTicks 最近邻且 ≤100ms。
    $sameTimePairs = 0
    $sameTimeCopies = 0
    foreach ($pairRole in $roles) {
        $rolePrimary = @()
        if ($Visuals.ContainsKey($pairRole)) {
            $rolePrimary = @($Visuals[$pairRole] | Where-Object {
                [string]$_.side -ceq 'receiver-primary' -and [string]$_.visible -ceq 'True' -and [int]$_.gunId -ge 0 })
        }
        $roleWindowSecondary = @($windowEntries | Where-Object { $_.role -ceq $pairRole } | ForEach-Object { $_.row })
        if (-not $rolePrimary.Count -or -not $roleWindowSecondary.Count) { continue }
        $primaryByFrame = @{}
        foreach ($row in $rolePrimary) { $primaryByFrame[[string]$row.frame] = "$($row.gunId)/$($row.collection)" }
        $primarySorted = @($rolePrimary | Sort-Object { [long]$_.utcTicks })
        foreach ($row in $roleWindowSecondary) {
            $paired = $null
            $frameKey = [string]$row.frame
            if ($primaryByFrame.ContainsKey($frameKey)) {
                $paired = $primaryByFrame[$frameKey]
            } else {
                $nearestPrimary = Get-GunFixtureNearestRow -Rows $primarySorted -Ticks ([long]$row.utcTicks) -WindowTicks 1000000
                if ($nearestPrimary -ne $null) { $paired = "$($nearestPrimary.gunId)/$($nearestPrimary.collection)" }
            }
            if ($paired -ne $null) {
                $sameTimePairs++
                if ($paired -ceq "$($row.gunId)/$($row.collection)") { $sameTimeCopies++ }
            }
        }
    }
    if ($sameTimeCopies -gt 0) { $errors.Add('DUAL_SECONDARY_COPIES_PRIMARY') }

    # 窗口内逐行与源端-secondary 身份对齐；过渡帧按 receiver 自己身份切换时刻 ±250ms 豁免。
    $latencySettleTicks = [long]2500000
    $excusedTransitions = 0
    $identityMismatches = 0
    $matchedSourceRows = 0
    $stableIdentities = @{}
    foreach ($entry in $windowEntries) {
        $row = $entry.row
        $key = "$($row.gunId)/$($row.collection)"
        $roleChanges = @()
        if ($receiverChangesByRole.ContainsKey($entry.role)) { $roleChanges = $receiverChangesByRole[$entry.role] }
        $bestChangeDistance = [long]::MaxValue
        foreach ($changeTicks in $roleChanges) {
            $distance = [Math]::Abs([long]$changeTicks - [long]$row.utcTicks)
            if ($distance -lt $bestChangeDistance) { $bestChangeDistance = $distance }
        }
        $excused = $bestChangeDistance -le $latencySettleTicks
        $mismatch = $false
        $nearestSource = Get-GunFixtureNearestRow -Rows $ownerSource -Ticks ([long]$row.utcTicks) -WindowTicks 10000000
        if ($nearestSource -eq $null) {
            $mismatch = $true
        } else {
            $matchedSourceRows++
            if ("$($nearestSource.gunId)/$($nearestSource.collection)" -cne $key) { $mismatch = $true }
        }
        if ($excused) { $excusedTransitions++ }
        if ($mismatch -and -not $excused) { $identityMismatches++ }
        if (-not $excused) { $stableIdentities[$key] = $true }
    }
    if ($identityMismatches -gt 0 -and $ownerSource.Count -gt 0) { $errors.Add('DUAL_SECONDARY_IDENTITY_MISMATCH_SOURCE') }
    if (-not $variantAllowsIdentityChanges -and $stableIdentities.Count -gt 1) {
        $errors.Add('DUAL_SECONDARY_IDENTITY_SPLIT')
    }
    if ($expectedPairGunIds.Count -gt 1 -and [int]$Request.gunId -gt 0) {
        foreach ($stableKey in $stableIdentities.Keys) {
            $stableGunId = -1
            [void][int]::TryParse((([string]$stableKey).Split('/'))[0], [ref]$stableGunId)
            if ($expectedPairGunIds -notcontains $stableGunId) {
                $errors.Add('DUAL_SECONDARY_IDENTITY_NOT_IN_BINDING')
                break
            }
        }
        if ($stableSourceIdentity -ne '') {
            $sourceGunId = -1
            [void][int]::TryParse(($stableSourceIdentity.Split('/'))[0], [ref]$sourceGunId)
            if ($expectedPairGunIds -notcontains $sourceGunId) {
                $errors.Add('DUAL_SOURCE_SECONDARY_IDENTITY_NOT_IN_BINDING')
            }
        }
    }

    # 退役判据整体后移到窗口变量之后（A1/A2：退役锚+leeway 窗口化），见本函数尾部。

    # Wire block: the appended secondary bytes must exist on the dual cases and travel unchanged.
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

    # Alignment evidence: recorded for review, not a product pass/fail on the first native window.
    $angleDeltas = [Collections.Generic.List[double]]::new()
    $rootDeltas = [Collections.Generic.List[double]]::new()
    $spriteSamples = 0
    $spriteMismatches = 0
    $operationSamples = 0
    $operationMismatches = 0
    foreach ($alignRole in $roles) {
        if (-not $Visuals.ContainsKey($alignRole)) { continue }
        $alignRows = @($Visuals[$alignRole] | Where-Object {
            [string]$_.side -ceq 'receiver-secondary' -and [string]$_.visible -ceq 'True' -and [int]$_.gunId -ge 0 })
        if (-not $alignRows.Count) { continue }
        $roleReceive = @()
        if ($Wire.ContainsKey($alignRole)) {
            $roleReceive = @($Wire[$alignRole] | Where-Object { [string]$_.stage -ceq 'receive' })
        }
        foreach ($row in $alignRows) {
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
    $windowIdentities = @($windowRows | ForEach-Object { "$($_.gunId)/$($_.collection)" } | Sort-Object -Unique)
    $windowCounts = [ordered]@{}
    foreach ($row in $windowRows) {
        $key = "$($row.gunId)/$($row.collection)"
        if (-not $windowCounts.Contains($key)) { $windowCounts[$key] = 0 }
        $windowCounts[$key] = [int]$windowCounts[$key] + 1
    }
    $allReceiverIdentities = @($visibleSecondary | ForEach-Object { "$($_.gunId)/$($_.collection)" } | Sort-Object -Unique)
    $ownerWindowReport = $null
    if ($roleWindows.Contains($owner)) { $ownerWindowReport = $roleWindows[$owner] }
    elseif ($roleWindows.Count -gt 0) { $ownerWindowReport = $roleWindows[$roles[0]] }
    $ownerWindowStart = [long]0
    $ownerWindowEnd = [long]0
    $windowStartAnchor = ''
    $windowEndAnchor = ''
    $windowEndAnchorTick = [long]0
    $leadOutTicks = [long]0
    $naturalTailTicks = [long]0
    if ($ownerWindowReport -ne $null) {
        $ownerWindowStart = [long]$ownerWindowReport.startTick
        $ownerWindowEnd = [long]$ownerWindowReport.endTick
        $windowStartAnchor = [string]$ownerWindowReport.startAnchor
        $windowEndAnchor = [string]$ownerWindowReport.endAnchor
        $windowEndAnchorTick = [long]$ownerWindowReport.endAnchorTick
        $leadOutTicks = [long]$ownerWindowReport.leadOutTicks
        $naturalTailTicks = [long]$ownerWindowReport.naturalTailTicks
    }
    # 退役窗口（A1/A2）：per-role 锚 = gun-events.tsv 的 input-drop(ForceDropGun) >
    # action-stage(dual-drop-partner) > native-dual-end，取该优先级下最早一条；无事件的 role
    # 用 owner 锚传播（propagated）。候选行从锚 + retireLeewayMs（≤2000ms）开始，锚前/预窗口
    # 自然缺失行显式忽略；锚到 firstAbsent 之间的 visible 行记为 excused transition，不判错。
    # firstAbsent 之后仍见 visible 副枪 = RESURRECTED；其后 receiver-primary visible 为 0 =
    # PRIMARY_REMOVED。错误名与方向与原硬判据一致。
    $retireLeewayMs = 250
    $retireAnchorType = ''
    $retireAnchorUtcTicks = [long]0
    $retireAnchorPropagated = $false
    $retireAnchorsByRole = [ordered]@{}
    $retirePreWindowAbsentRows = 0
    $retiredAbsentRows = 0
    $excusedTransitionRows = 0
    $firstAbsentUtcTicks = [long]0
    $resurrectedRows = 0
    $primaryAfterRetireRows = 0
    $retireEvidence = [Collections.Generic.List[string]]::new()
    if ($variant -ceq 'drop-partner') {
        $ownerRetireType = ''
        $ownerRetireTick = [long]0
        foreach ($anchorRole in $roles) {
            $roleEventRows = @()
            if ($Events.ContainsKey($anchorRole)) { $roleEventRows = @($Events[$anchorRole]) }
            $inputDropTick = [long]0
            $actionStageTick = [long]0
            $dualEndTick = [long]0
            foreach ($eventRow in $roleEventRows) {
                $kindText = [string]$eventRow.kind
                $detailText = [string]$eventRow.detail
                $tickValue = [long]$eventRow.utcTicks
                if ($kindText -ceq 'input-drop') {
                    if ($detailText.Contains('ForceDropGun') -and ($inputDropTick -eq 0 -or $tickValue -lt $inputDropTick)) {
                        $inputDropTick = $tickValue
                    }
                } elseif ($kindText -ceq 'action-stage') {
                    if ($detailText -ceq 'dual-drop-partner' -and ($actionStageTick -eq 0 -or $tickValue -lt $actionStageTick)) {
                        $actionStageTick = $tickValue
                    }
                } elseif ($kindText -ceq 'native-dual-end') {
                    if ($dualEndTick -eq 0 -or $tickValue -lt $dualEndTick) { $dualEndTick = $tickValue }
                }
            }
            $anchorType = ''
            $anchorTick = [long]0
            if ($inputDropTick -gt 0) { $anchorType = 'input-drop'; $anchorTick = $inputDropTick }
            elseif ($actionStageTick -gt 0) { $anchorType = 'action-stage'; $anchorTick = $actionStageTick }
            elseif ($dualEndTick -gt 0) { $anchorType = 'native-dual-end'; $anchorTick = $dualEndTick }
            $retireAnchorsByRole[$anchorRole] = [ordered]@{type=$anchorType; tick=$anchorTick; propagated=$false}
            if ($anchorRole -ceq $owner -and $anchorType -ne '') { $ownerRetireType = $anchorType; $ownerRetireTick = $anchorTick }
        }
        if ($ownerRetireTick -gt 0) {
            $retireAnchorType = $ownerRetireType
            $retireAnchorUtcTicks = $ownerRetireTick
        }
        foreach ($anchorRole in $roles) {
            $anchorInfo = $retireAnchorsByRole[$anchorRole]
            if ([long]$anchorInfo.tick -le 0 -and $retireAnchorUtcTicks -gt 0) {
                $anchorInfo.type = $retireAnchorType
                $anchorInfo.tick = $retireAnchorUtcTicks
                $anchorInfo.propagated = $true
                $retireEvidence.Add('RETIRE_ANCHOR_PROPAGATED_FROM_OWNER:' + $anchorRole)
            }
        }
        if ($retireAnchorUtcTicks -le 0) {
            $retireEvidence.Add('RETIRE_ANCHOR_MISSING')
            if ($ownerWindowStart -gt 0) {
                $retireAnchorUtcTicks = $ownerWindowStart
                $retireAnchorType = 'dual-window-start'
                $retireEvidence.Add('RETIRE_ANCHOR_FALLBACK_DUAL_WINDOW_START')
            }
        }
        $firstAbsentCandidate = [long]0
        foreach ($retireRole in $roles) {
            if (-not $secondaryByRole.ContainsKey($retireRole)) { continue }
            $anchorInfo = $retireAnchorsByRole[$retireRole]
            $roleAnchorTick = [long]$anchorInfo.tick
            if ($roleAnchorTick -le 0) { continue }
            $candidateStart = $roleAnchorTick + ([long]$retireLeewayMs * 10000)
            foreach ($row in @($secondaryByRole[$retireRole])) {
                $rowTick = [long]$row.utcTicks
                if ([int]$row.gunId -lt 0) {
                    if ($rowTick -lt $candidateStart) { $retirePreWindowAbsentRows++ }
                    elseif ($firstAbsentCandidate -eq 0 -or $rowTick -lt $firstAbsentCandidate) { $firstAbsentCandidate = $rowTick }
                }
            }
        }
        if ($firstAbsentCandidate -eq 0) {
            $errors.Add('DUAL_SECONDARY_RETIRE_NOT_OBSERVED')
        } else {
            $firstAbsentUtcTicks = $firstAbsentCandidate
            foreach ($retireRole in $roles) {
                if (-not $secondaryByRole.ContainsKey($retireRole)) { continue }
                $anchorInfo = $retireAnchorsByRole[$retireRole]
                $roleAnchorTick = [long]$anchorInfo.tick
                if ($roleAnchorTick -le 0) { continue }
                $candidateStart = $roleAnchorTick + ([long]$retireLeewayMs * 10000)
                foreach ($row in @($secondaryByRole[$retireRole])) {
                    $rowTick = [long]$row.utcTicks
                    if ([int]$row.gunId -lt 0) {
                        if ($rowTick -ge $candidateStart) { $retiredAbsentRows++ }
                    } elseif ([string]$row.visible -ceq 'True' -and $rowTick -gt $roleAnchorTick -and $rowTick -lt $firstAbsentUtcTicks) {
                        $excusedTransitionRows++
                    }
                }
            }
            $resurrectedRows = @($visibleSecondary | Where-Object { [long]$_.utcTicks -gt $firstAbsentUtcTicks }).Count
            if ($resurrectedRows -gt 0) { $errors.Add('DUAL_SECONDARY_RESURRECTED_AFTER_RETIRE') }
            $primaryAfterRetireRows = @($visiblePrimary | Where-Object { [long]$_.utcTicks -gt $firstAbsentUtcTicks }).Count
            if ($primaryAfterRetireRows -eq 0) { $errors.Add('DUAL_PRIMARY_REMOVED_WITH_SECONDARY') }
        }
    }
    return [ordered]@{
        errors = @($errors.ToArray());
        receiverSecondaryRows = $allSecondary.Count;
        receiverSecondaryVisibleRows = $visibleSecondary.Count;
        receiverPrimaryVisibleRows = $visiblePrimary.Count;
        receiverSecondaryIdentities = $allReceiverIdentities;
        sourceSecondaryIdentities = $sourceSecondaryIdentities;
        sourceWindowStableIdentity = $stableSourceIdentity;
        dualWindowVariantPolicy = $(if ($variantAllowsIdentityChanges) {'identity-changes-allowed'} else {'stable-identity'});
        dualWindowStartUtcTicks = $ownerWindowStart;
        dualWindowEndUtcTicks = $ownerWindowEnd;
        windowAnchor = $windowStartAnchor;
        windowEndAnchor = $windowEndAnchor;
        windowEndAnchorUtcTicks = $windowEndAnchorTick;
        leadInMs = 0;
        leadOutMs = [Math]::Round($leadOutTicks / 10000.0, 3);
        naturalTailMs = [Math]::Round($naturalTailTicks / 10000.0, 3);
        windowBudgetMs = [Math]::Round($budgetTicks / 10000.0, 3);
        windowEvidence = @($windowEvidence.ToArray());
        roleWindows = $roleWindows;
        inWindowRows = $inWindowRows;
        outOfWindowRows = $outOfWindowRows;
        inWindowRowsByRole = $inWindowByRole;
        outOfWindowRowsByRole = $outOfWindowByRole;
        dualWindowRows = $windowRows.Count;
        dualWindowSourceRows = @($ownerSource | Where-Object {
            [long]$_.utcTicks -ge $ownerWindowStart -and [long]$_.utcTicks -le $ownerWindowEnd }).Count;
        receiverSecondaryIdentitiesInWindow = $windowIdentities;
        receiverSecondaryIdentityCountsInWindow = $windowCounts;
        sourceSecondaryIdentityChanges = $changes.Count;
        receiverSecondaryIdentityChanges = $receiverChangeCount;
        expectedPairGunIds = $expectedPairGunIds;
        bindingGunId = [int]$Request.gunId;
        bindingPartnerGunId = $bindingPartnerGunId;
        bindingVariant = $bindingVariant;
        sameTimePairs = $sameTimePairs;
        sameTimeCopiesPrimary = $sameTimeCopies;
        identityMatchedSourceRows = $matchedSourceRows;
        identityMismatchPairs = $identityMismatches;
        transitionExcusedPairs = $excusedTransitions;
        retireAnchorType = $retireAnchorType;
        retireAnchorUtcTicks = $retireAnchorUtcTicks;
        retireAnchorPropagated = $retireAnchorPropagated;
        retireAnchorByRole = $retireAnchorsByRole;
        retireLeewayMs = $retireLeewayMs;
        retireWindowStartUtcTicks = $retireAnchorUtcTicks;
        retirePreWindowAbsentRows = $retirePreWindowAbsentRows;
        retiredAbsentRows = $retiredAbsentRows;
        retireAbsentRowsInWindow = $retiredAbsentRows;
        excusedTransitionRows = $excusedTransitionRows;
        firstAbsentUtcTicks = $firstAbsentUtcTicks;
        resurrectedRows = $resurrectedRows;
        primaryAfterRetireRows = $primaryAfterRetireRows;
        retireEvidence = @($retireEvidence.ToArray());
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


function Get-GunFixtureHoverNumber {
    param($Value)
    if ($null -eq $Value) { return [double]::NaN }
    $text = [string]$Value
    if ($text -ceq 'NA' -or [string]::IsNullOrEmpty($text)) { return [double]::NaN }
    $number = 0.0
    if (-not [double]::TryParse($text, [Globalization.NumberStyles]::Float,
            [Globalization.CultureInfo]::InvariantCulture, [ref]$number)) { return [double]::NaN }
    return $number
}

# #261: receiver SFX/VFX hover attribution.  A token hit is attributed-token; a paired known
# family hit (wwise event-family x emitter-family, vfx attach-family x pool-family) is
# known-non-hover; everything else is unknown and fails closed through
# HOVER_RECEIVER_SFX_WINDOW.  Read-only classification of observed event rows.
function Get-GunFixtureHoverSfxClass {
    param($Row, [string[]]$Tokens)
    $detail = [string]$Row.detail
    if ([string]::IsNullOrEmpty($detail)) { return 'unknown' }
    foreach ($token in $Tokens) {
        if ($token -and $detail.Contains([string]$token)) { return 'attributed-token' }
    }
    $kind = [string]$Row.kind
    if ($kind -ceq 'wwise-post') {
        $eventMatch = [regex]::Match($detail, '(?:^| )event=([^ ]+)')
        $emitterMatch = [regex]::Match($detail, '(?:^| )emitter=([^ ]+)')
        if (-not $eventMatch.Success -or -not $emitterMatch.Success) { return 'unknown' }
        $eventName = $eventMatch.Groups[1].Value
        $emitter = $emitterMatch.Groups[1].Value -replace '#.*$', ''
        $knownEvents = @('Play_MUS_','Play_OBJ_','Play_CHR_','Play_FS_','Play_ENM_','Play_BOSS_','Play_UI_','Play_AMB_','Play_WPN_','Stop_')
        $knownEmitters = @('_GameManager','Candle','Door_Vertical_Castle','Sconce_Light','EtgmEnemy','EtgmAudioUp','EtgmAudio','BulletMan','PlayerRogue','ShellCasing','ShotgunShellCasing','SpaceShotgunShellCasing')
        $eventOk = $false
        foreach ($prefix in $knownEvents) { if ($eventName.StartsWith($prefix)) { $eventOk = $true; break } }
        $emitterOk = $false
        foreach ($prefix in $knownEmitters) { if ($emitter.StartsWith($prefix)) { $emitterOk = $true; break } }
        if ($eventOk -and $emitterOk) { return 'known-non-hover' }
        return 'unknown'
    }
    if ($kind -ceq 'native-vfx-pool') {
        $poolMatch = [regex]::Match($detail, '(?:^| )pool=([^ ]*)')
        $argsMatch = [regex]::Match($detail, '(?:^| )args=([^;]*);([^;]*);([^;]*)')
        if (-not $poolMatch.Success -or -not $argsMatch.Success) { return 'unknown' }
        $pool = $poolMatch.Groups[1].Value
        $attach = $argsMatch.Groups[3].Value -replace '#.*$', ''
        $poolOk = $pool -match 'MuzzleFlash|Impact|BulletHole|Dust|Trail|Smoke'
        $knownAttach = @('EtgmAudioUp','EtgmAudio','EtgmEnemy','EtgmRemoteGun','EtgmImpactAudio','BulletMan')
        $attachOk = $false
        foreach ($prefix in $knownAttach) { if ($attach.StartsWith($prefix)) { $attachOk = $true; break } }
        if ($poolOk -and $attachOk) { return 'known-non-hover' }
        return 'unknown'
    }
    return 'unknown'
}

# #226 hover evidence (gun-hover.tsv).  Owner rows are native hover instances enumerated from the
# real creation-entry lists; receiver rows are the product's owned presentation proxies.  Owner
# keys come from the product registry, so a key mismatch is a real identity/spawn/retire defect;
# rows without a key are counted as presence evidence only and never used for identity pairing.
# Pose deltas are registered as percentiles for the first-round review thresholds (plan ⑤ B4):
# aim p95<=2deg / root p95<=0.25px are review thresholds, not automatic product acceptance.
function Get-GunFixtureHoverReport {
    param($Request, $Hover, $Events, $Cases)
    $errors = [Collections.Generic.List[string]]::new()
    $evidence = [Collections.Generic.List[string]]::new()
    $ownerRole = [string]$Request.ownerRole
    $other = if ($ownerRole -ceq 'A') { 'B' } else { 'A' }
    $ownerRows = @()
    $receiverRows = @()
    if ($Hover -and $Hover.ContainsKey($ownerRole)) { $ownerRows = @($Hover[$ownerRole]) }
    if ($Hover -and $Hover.ContainsKey($other)) { $receiverRows = @($Hover[$other]) }
    $ownerHover = @($ownerRows | Where-Object { [string]$_.side -match '^owner-hover-[0-9]+$' })
    $ownerItem = @($ownerRows | Where-Object { [string]$_.side -match '^owner-hover-item-[0-9]+$' })
    $receiverHover = @($receiverRows | Where-Object { [string]$_.side -match '^receiver-hover-[0-9]+$' })
    $visibleOwner = @($ownerHover | Where-Object { [int]$_.gunId -ge 0 -and [string]$_.visible -ceq 'True' })
    $visibleReceiver = @($receiverHover | Where-Object { [int]$_.gunId -ge 0 -and [string]$_.visible -ceq 'True' })
    # Item-created hovers (OnActiveItemUsedSynergyProcessor) are ticket-boundary evidence only: they
    # are counted but never used for hard identity/retire assertions, and their receiver keys are
    # legitimate live keys (not stale) because the product registers both creator kinds.
    $visibleOwnerItem = @($ownerItem | Where-Object { [int]$_.gunId -ge 0 -and [string]$_.visible -ceq 'True' })
    if ($ownerHover.Count -eq 0) { $errors.Add('MISSING_OWNER_HOVER_SAMPLES') }
    if ($receiverHover.Count -eq 0) { $errors.Add('MISSING_RECEIVER_HOVER_SAMPLES') }
    if ($ownerHover.Count -gt 0 -and $visibleOwner.Count -eq 0) { $errors.Add('OWNED_KEY_MISSING') }
    # Binding: the exact gun/variant row in cases.json names the expected target set and count.
    $binding = $null
    try {
        if ($Cases -and $Cases.cases) {
            $case = @($Cases.cases | Where-Object { [string]$_.id -ceq [string]$Request.caseId })[0]
            if ($case -and $case.variantBindings) {
                $binding = @($case.variantBindings | Where-Object {
                    [int]$_.gunId -eq [int]$Request.gunId -and
                    [string]$_.variant -ceq [string]$Request.variant })[0]
            }
        }
    } catch { }
    $expectedTargets = @()
    $expectedCount = 1
    if ($binding) {
        if ([bool]$binding.usesMultipleGuns -and $binding.targetGunIds) {
            $expectedTargets = @($binding.targetGunIds | ForEach-Object { [int]$_ })
        } elseif ([int]$binding.targetGunId -gt 0) {
            $expectedTargets = @([int]$binding.targetGunId)
        }
        if ([int]$binding.numToTrigger -gt 1) { $expectedCount = [int]$binding.numToTrigger }
    }
    $observedTargets = @($visibleOwner | ForEach-Object { [int]$_.gunId } | Sort-Object -Unique)
    $observedInstances = @($visibleOwner | ForEach-Object { [string]$_.side } | Sort-Object -Unique).Count
    if ($expectedTargets.Count -gt 0 -and (@(Compare-Object @($expectedTargets | Sort-Object -Unique) $observedTargets).Count -gt 0)) {
        $errors.Add('HOVER_TARGET_SET')
    }
    if ($expectedCount -gt $observedInstances) { $errors.Add('HOVER_COUNT') }
    # Owner key set (keys come from the product's own registry join).
    $ownerKeys = [Collections.Generic.HashSet[long]]::new()
    foreach ($row in $visibleOwner) {
        $keyNumber = Get-GunFixtureHoverNumber $row.key
        if (-not [double]::IsNaN($keyNumber) -and $keyNumber -ge 0) { $null = $ownerKeys.Add([long]$keyNumber) }
    }
    $keyedOwnerRows = @($visibleOwner | Where-Object { [long]$_.key -ge 0 })
    if ($visibleOwner.Count -gt 0 -and $keyedOwnerRows.Count -eq 0) { $errors.Add('OWNED_KEY_MISSING') }
    $ownerItemKeys = [Collections.Generic.HashSet[long]]::new()
    foreach ($row in $visibleOwnerItem) {
        $itemKey = Get-GunFixtureHoverNumber $row.key
        if (-not [double]::IsNaN($itemKey) -and $itemKey -ge 0) { $null = $ownerItemKeys.Add([long]$itemKey) }
    }
    $ownerAllKeys = [Collections.Generic.HashSet[long]]::new()
    foreach ($key in $ownerKeys) { $null = $ownerAllKeys.Add($key) }
    foreach ($key in $ownerItemKeys) { $null = $ownerAllKeys.Add($key) }
    $keyedReceiverRows = @($visibleReceiver | Where-Object { [long]$_.key -ge 0 })
    foreach ($key in @($ownerKeys)) {
        $present = @($keyedReceiverRows | Where-Object { [long]$_.key -eq $key })
        if ($present.Count -eq 0) { $errors.Add('OWNED_KEY_MISSING') ; break }
    }
    $staleKeys = @($keyedReceiverRows | Where-Object { -not $ownerAllKeys.Contains([long]$_.key) } |
        ForEach-Object { [long]$_.key } | Sort-Object -Unique)
    if ($staleKeys.Count -gt 0) { $errors.Add('OWNED_KEY_STALE') }
    # Identity: receiver row paired with the nearest owner row for the same key.
    $identitySamples = 0
    $identityMismatches = 0
    $spriteInvalid = 0
    $poseAims = [Collections.Generic.List[double]]::new()
    $poseRoots = [Collections.Generic.List[double]]::new()
    foreach ($row in $keyedReceiverRows) {
        $key = [long]$row.key
        $ownerCandidates = @($visibleOwner | Where-Object { [long]$_.key -eq $key })
        if ($ownerCandidates.Count -eq 0) { continue }
        $tick = [long]$row.utcTicks
        $nearest = Get-GunFixtureNearestRow -Rows $ownerCandidates -Ticks $tick -WindowTicks 5000000
        if ($null -eq $nearest) { continue }
        $identitySamples++
        if ([int]$nearest.gunId -ne [int]$row.gunId -or [string]$nearest.collection -cne [string]$row.collection) {
            $identityMismatches++
        }
        if ([string]$row.additionalHands -match 'spriteValid=False') { $spriteInvalid++ }
        $rotationAim = Get-GunFixtureHoverNumber $row.angle
        $rotationOwnerAim = Get-GunFixtureHoverNumber $nearest.angle
        $rootX = Get-GunFixtureHoverNumber $row.rootX
        $rootY = Get-GunFixtureHoverNumber $row.rootY
        $ownerRootX = Get-GunFixtureHoverNumber $nearest.rootX
        $ownerRootY = Get-GunFixtureHoverNumber $nearest.rootY
        if (-not [double]::IsNaN($rotationAim) -and -not [double]::IsNaN($rotationOwnerAim)) {
            $delta = [math]::Abs((($rotationAim - $rotationOwnerAim) % 360.0))
            if ($delta -gt 180.0) { $delta = 360.0 - $delta }
            $poseAims.Add($delta)
        }
        if (-not [double]::IsNaN($rootX) -and -not [double]::IsNaN($rootY) -and
            -not [double]::IsNaN($ownerRootX) -and -not [double]::IsNaN($ownerRootY) -and
            $rootX -gt -900000 -and $ownerRootX -gt -900000) {
            $dx = $rootX - $ownerRootX
            $dy = $rootY - $ownerRootY
            $poseRoots.Add([math]::Sqrt($dx * $dx + $dy * $dy))
        }
    }
    if ($identityMismatches -gt 0) { $errors.Add('HOVER_IDENTITY_MISMATCH') }
    if ($spriteInvalid -gt 0) { $errors.Add('HOVER_SPRITE_INVALID') }
    # Retirement: no receiver row for a retired owner key may stay visible after 2.0s.
    $residue = 0
    $retireWindows = 0
    foreach ($key in @($ownerKeys)) {
        $ownerKeyRows = @($visibleOwner | Where-Object { [long]$_.key -eq $key })
        if ($ownerKeyRows.Count -eq 0) { continue }
        $lastOwnerTick = [long](@($ownerKeyRows | Sort-Object { [long]$_.utcTicks })[-1].utcTicks)
        $deadline = $lastOwnerTick + 20000000
        $late = @($keyedReceiverRows | Where-Object { [long]$_.key -eq $key -and [long]$_.utcTicks -gt $deadline })
        $retireWindows++
        $residue += $late.Count
    }
    if ($residue -gt 0) { $errors.Add('HOVER_RETIRE_RESIDUE') }
    $duplicateKeys = @($keyedReceiverRows | Group-Object key | Where-Object {
        @($_.Group | ForEach-Object { [string]$_.side } | Sort-Object -Unique).Count -gt 1 }).Count
    if ($duplicateKeys -gt 0) { $errors.Add('HOVER_DUP_KEY') }
    # Receiver-side side effects (#261): only rows attributable to a native hover controller count
    # as a failure.  Attribution order is token first (HoveringGun / EtgmHoverGun / Synergy_Poof and
    # the owner native hover controller names), then paired known-non-hover families (wwise
    # event x emitter, vfx attach x pool); unmatched rows are unknown and fail closed through the
    # existing HOVER_RECEIVER_SFX_WINDOW code.  Generic ambient and the receiver's own combat /
    # remote-primary-gun presentation rows stay evidence-only.  baseline=0 is structural on a live
    # run (pre-action setup segment), so it is recorded but never used for pass/fail.
    $receiverNativeHoverEvents = 0
    $ownerNativeHoverEvents = 0
    $receiverSfxWindow = 0
    $receiverSfxBaseline = 0
    $receiverSfxWindowAttributed = 0
    $receiverSfxBaselineAttributed = 0
    $receiverSfxWindowUnknown = 0
    $receiverSfxBaselineUnknown = 0
    $receiverSfxWindowGeneric = 0
    $receiverSfxBaselineGeneric = 0
    $receiverSfxUnknownSamples = [Collections.Generic.List[string]]::new()
    $hoverWindowWidthMs = 0.0
    $receiverFirstGameplaySfxUtcTicks = [long]-1
    $receiverFirstGameplaySfxOffsetMs = -1.0
    $receiverBaselineContainsGameplaySfx = $false
    $receiverSfxBaselineAllKindRows = 0
    # A1 正控：同一窗口/同长基线在**持有端**也应看到 hover 可归属的 SFX/VFX（原生 poof/收尾音）。
    # 没有正控样本时不得宣称“接收端无副作用已验证”，只记 uncovered。正控只用 token 归属，
    # unknown 不抬高正控（#261 momus 裁决）。
    $ownerSfxWindow = 0
    $ownerSfxBaseline = 0
    $ownerSfxWindowAttributed = 0
    $ownerSfxBaselineAttributed = 0
    $ownerSfxPositiveControl = 'not-applicable'
    $hoverTokens = [Collections.Generic.List[string]]::new()
    foreach ($token in @('HoveringGun','EtgmHoverGun','Synergy_Poof')) { $hoverTokens.Add($token) }
    $sfxKinds = @('native-vfx-pool','wwise-post')
    if ($Events) {
        $ownerEvents = @($Events[$ownerRole])
        $receiverEvents = @($Events[$other])
        if ($ownerEvents) {
            $ownerNativeHoverEvents = @($ownerEvents | Where-Object { [string]$_.kind -like 'native-hover-*' }).Count
            # 只从 init/fire/retire 的 controller=Name#id 派生 token；native-hover-input 里的
            # controller=0/identity=... 是采样字段，不是 controller 名（explore §10.1）。
            foreach ($row in @($ownerEvents | Where-Object {
                [string]$_.kind -in @('native-hover-init','native-hover-fire','native-hover-retire') })) {
                $controller = [regex]::Match([string]$row.detail, 'controller=([^# ]+)#')
                if ($controller.Success -and $controller.Groups[1].Value -and
                    -not $hoverTokens.Contains($controller.Groups[1].Value)) {
                    $hoverTokens.Add($controller.Groups[1].Value)
                }
            }
        }
        if ($receiverEvents) {
            $receiverNativeHoverEvents = @($receiverEvents | Where-Object { [string]$_.kind -like 'native-hover-*' }).Count
        }
        if ($ownerHover.Count -gt 0) {
            $ticks = @($ownerHover | ForEach-Object { [long]$_.utcTicks })
            $windowStart = [long]($ticks | Measure-Object -Minimum).Minimum
            $windowEnd = [long]($ticks | Measure-Object -Maximum).Maximum
            $width = $windowEnd - $windowStart
            $baselineStart = $windowStart - $width
            if ($width -gt 0) {
                $hoverWindowWidthMs = [math]::Round($width / 10000.0, 3)
                $receiverWindowRows = @($receiverEvents | Where-Object {
                    [string]$_.kind -in $sfxKinds -and
                    [long]$_.utcTicks -ge $windowStart -and [long]$_.utcTicks -le $windowEnd })
                $receiverBaselineRows = @($receiverEvents | Where-Object {
                    [string]$_.kind -in $sfxKinds -and
                    [long]$_.utcTicks -ge $baselineStart -and [long]$_.utcTicks -lt $windowStart })
                $ownerWindowRows = @($ownerEvents | Where-Object {
                    [string]$_.kind -in $sfxKinds -and
                    [long]$_.utcTicks -ge $windowStart -and [long]$_.utcTicks -le $windowEnd })
                $ownerBaselineRows = @($ownerEvents | Where-Object {
                    [string]$_.kind -in $sfxKinds -and
                    [long]$_.utcTicks -ge $baselineStart -and [long]$_.utcTicks -lt $windowStart })
                $receiverSfxWindow = $receiverWindowRows.Count
                $receiverSfxBaseline = $receiverBaselineRows.Count
                $receiverSfxBaselineAllKindRows = @($receiverEvents | Where-Object {
                    [long]$_.utcTicks -ge $baselineStart -and [long]$_.utcTicks -lt $windowStart }).Count
                $tokenArray = $hoverTokens.ToArray()
                foreach ($row in $receiverWindowRows) {
                    switch (Get-GunFixtureHoverSfxClass $row $tokenArray) {
                        'attributed-token' { $receiverSfxWindowAttributed++ }
                        'known-non-hover' { $receiverSfxWindowGeneric++ }
                        default {
                            $receiverSfxWindowUnknown++
                            if ($receiverSfxUnknownSamples.Count -lt 5) {
                                $receiverSfxUnknownSamples.Add([string]$row.kind + ' ' + [string]$row.detail)
                            }
                        }
                    }
                }
                foreach ($row in $receiverBaselineRows) {
                    switch (Get-GunFixtureHoverSfxClass $row $tokenArray) {
                        'attributed-token' { $receiverSfxBaselineAttributed++ }
                        'known-non-hover' { $receiverSfxBaselineGeneric++ }
                        default { $receiverSfxBaselineUnknown++ }
                    }
                }
                $ownerSfxWindow = $ownerWindowRows.Count
                $ownerSfxBaseline = $ownerBaselineRows.Count
                foreach ($row in $ownerWindowRows) {
                    if ((Get-GunFixtureHoverSfxClass $row $tokenArray) -ceq 'attributed-token') { $ownerSfxWindowAttributed++ }
                }
                foreach ($row in $ownerBaselineRows) {
                    if ((Get-GunFixtureHoverSfxClass $row $tokenArray) -ceq 'attributed-token') { $ownerSfxBaselineAttributed++ }
                }
                if ($ownerSfxWindowAttributed -gt 0) { $ownerSfxPositiveControl = 'observed' }
                else { $ownerSfxPositiveControl = 'absent-marked-uncovered' }
                # baseline 覆盖事实（momus A3）：baseline 段是否存在 gameplay SFX、全 kind 行数、
                # window 内首条 receiver gameplay SFX 相对 windowStart 的偏移（1 ms = 10000 ticks）。
                if ($receiverSfxBaseline -gt 0) { $receiverBaselineContainsGameplaySfx = $true }
                $firstWindowSfx = @($receiverWindowRows | Sort-Object { [long]$_.utcTicks } | Select-Object -First 1)
                if ($firstWindowSfx.Count -gt 0) {
                    $receiverFirstGameplaySfxUtcTicks = [long]$firstWindowSfx[0].utcTicks
                    $receiverFirstGameplaySfxOffsetMs = [math]::Round(($receiverFirstGameplaySfxUtcTicks - $windowStart) / 10000.0, 1)
                }
            }
        }
    }
    if ($receiverNativeHoverEvents -gt 0) { $errors.Add('HOVER_RECEIVER_NATIVE_EVENTS') }
    # #261：只有 hover 可归属行或 fail-closed unknown 行才失败；baseline 只作证据
    # （实机 baseline 是动作前 setup 段，结构上为 0，不能当“无副作用”证明）。
    if (($receiverSfxWindowAttributed + $receiverSfxWindowUnknown) -gt 0) { $errors.Add('HOVER_RECEIVER_SFX_WINDOW') }
    $aimPercentiles = Get-GunFixturePercentiles -Values $poseAims.ToArray()
    $rootPercentiles = Get-GunFixturePercentiles -Values $poseRoots.ToArray()
    if ($ownerHover.Count -gt 0) {
        $evidence.Add('owner-rows=' + $ownerHover.Count + ' item-rows=' + $ownerItem.Count +
            ' receiver-rows=' + $receiverHover.Count + ' owner-visible=' + $visibleOwner.Count +
            ' receiver-visible=' + $visibleReceiver.Count)
        $evidence.Add('native-hover-events owner=' + $ownerNativeHoverEvents +
            ' receiver=' + $receiverNativeHoverEvents + ' retire-windows=' + $retireWindows +
            ' residue=' + $residue + ' duplicate-keys=' + $duplicateKeys)
        $evidence.Add('identity-samples=' + $identitySamples + ' mismatches=' + $identityMismatches +
            ' sprite-invalid=' + $spriteInvalid + ' pose-aim-samples=' + $poseAims.Count +
            ' pose-root-samples=' + $poseRoots.Count)
    }
    $evidence.Add('receiver-sfx window=' + $receiverSfxWindow + ' baseline=' + $receiverSfxBaseline +
        ' attributed-token=' + $receiverSfxWindowAttributed + '/' + $receiverSfxBaselineAttributed +
        ' attributed-unknown=' + $receiverSfxWindowUnknown + '/' + $receiverSfxBaselineUnknown +
        ' known-non-hover=' + $receiverSfxWindowGeneric + '/' + $receiverSfxBaselineGeneric +
        ' tokens=' + ($hoverTokens.ToArray() -join ',') +
        ' samples=' + $(if ($receiverSfxUnknownSamples.Count -gt 0) { $receiverSfxUnknownSamples.ToArray() -join ' | ' } else { 'none' }) +
        ' (native-vfx-pool/wwise-post counts; window=owner hover row span; unknown counts as failure; #261)')
    $evidence.Add('receiver-sfx-baseline width-ms=' + $hoverWindowWidthMs +
        ' all-kind-rows=' + $receiverSfxBaselineAllKindRows + ' baseline-sfx=' + $receiverSfxBaseline +
        ' first-gameplay-sfx-offset-ms=' + $receiverFirstGameplaySfxOffsetMs +
        ' baseline-contains-gameplay-sfx=' + $receiverBaselineContainsGameplaySfx +
        '; baseline=0 alone is not absence evidence (pre-action setup segment)')
    $evidence.Add('owner-sfx-token-attribution window=' + $ownerSfxWindowAttributed + ' baseline=' + $ownerSfxBaselineAttributed +
        ' owner-window=' + $ownerSfxWindow + ' owner-baseline=' + $ownerSfxBaseline +
        ' owner-poof-audio-positive-control=' + $ownerSfxPositiveControl +
        ' (token/controller attribution only; unknown never elevates the positive control)')
    return [ordered]@{
        errors = @($errors.ToArray());
        ownerRows = $ownerHover.Count; ownerItemRows = $ownerItem.Count;
        receiverRows = $receiverHover.Count;
        ownerVisibleRows = $visibleOwner.Count; receiverVisibleRows = $visibleReceiver.Count;
        ownerKeys = @($ownerKeys | Sort-Object); ownerItemKeys = @($ownerItemKeys | Sort-Object);
        observedTargets = $observedTargets; expectedTargets = $expectedTargets;
        observedInstances = $observedInstances; expectedCount = $expectedCount;
        identitySamples = $identitySamples; identityMismatches = $identityMismatches;
        spriteInvalidRows = $spriteInvalid;
        poseAim = $aimPercentiles; poseRoot = $rootPercentiles;
        poseAimReviewThresholdDeg = 2.0; poseRootReviewThresholdPx = 0.25;
        retireWindows = $retireWindows; retireResidueRows = $residue; duplicateKeys = $duplicateKeys;
        ownerNativeHoverEvents = $ownerNativeHoverEvents;
        receiverNativeHoverEvents = $receiverNativeHoverEvents;
        receiverSfxWindowRows = $receiverSfxWindow; receiverSfxBaselineRows = $receiverSfxBaseline;
        receiverSfxWindowAttributedRows = $receiverSfxWindowAttributed;
        receiverSfxBaselineAttributedRows = $receiverSfxBaselineAttributed;
        receiverSfxWindowUnknownRows = $receiverSfxWindowUnknown;
        receiverSfxBaselineUnknownRows = $receiverSfxBaselineUnknown;
        receiverSfxWindowGenericRows = $receiverSfxWindowGeneric;
        receiverSfxBaselineGenericRows = $receiverSfxBaselineGeneric;
        receiverSfxUnknownSamples = @($receiverSfxUnknownSamples.ToArray());
        receiverFirstGameplaySfxUtcTicks = $receiverFirstGameplaySfxUtcTicks;
        receiverFirstGameplaySfxOffsetMs = $receiverFirstGameplaySfxOffsetMs;
        receiverBaselineContainsGameplaySfx = $receiverBaselineContainsGameplaySfx;
        receiverSfxBaselineAllKindRows = $receiverSfxBaselineAllKindRows;
        ownerSfxWindowRows = $ownerSfxWindow; ownerSfxBaselineRows = $ownerSfxBaseline;
        ownerSfxWindowAttributedRows = $ownerSfxWindowAttributed;
        ownerSfxBaselineAttributedRows = $ownerSfxBaselineAttributed;
        ownerSfxPositiveControl = $ownerSfxPositiveControl;
        hoverIdentityTokens = @($hoverTokens.ToArray());
        orbitalPositiveControl = 'not-applicable-in-hover-case';
        evidence = @($evidence.ToArray())
    }
}

function Get-GunFixturePunchoutReport {
    param($Request, $Visuals, $Wire, $Events, $Cases)
    $errors = [Collections.Generic.List[string]]::new()
    $uncovered = [Collections.Generic.List[string]]::new()
    $evidence = [Collections.Generic.List[string]]::new()
    $owner = [string]$Request.ownerRole
    $other = if ($owner -ceq 'A') { 'B' } else { 'A' }
    $ownerEvents = @(); if ($Events -ne $null -and $Events.ContainsKey($owner)) { $ownerEvents = @($Events[$owner]) }
    $ownerWire = @(); if ($Wire -ne $null -and $Wire.ContainsKey($owner)) { $ownerWire = @($Wire[$owner]) }
    $otherWire = @(); if ($Wire -ne $null -and $Wire.ContainsKey($other)) { $otherWire = @($Wire[$other]) }
    function DetailValue([object]$Row, [string]$Key) {
        if ($Row -eq $null) { return $null }
        foreach ($token in ([string]$Row.detail).Split(' ')) {
            $parts = $token.Split('=')
            if ($parts.Length -ge 2 -and $parts[0] -ceq $Key) { return $parts[1] }
        }
        return $null
    }
    function EventRows([string]$Kind) { return @($ownerEvents | Where-Object { [string]$_.kind -ceq $Kind }) }

    # 1) OWNER_STARS: GatherActionStars notes one row per successful fire and ActionPunchout
    #    adds duplicate notes per star, so intermediate sequences are noisy; judge the LAST
    #    native-star-count only (stars-N -> N; stars-0 -> 0; charged -> 3; clear-* -> 0;
    #    default -> 0).  consumed/sequence are evidence only.
    $variant = [string]$Request.variant
    $stars = @(EventRows 'native-star-count' | ForEach-Object { [string]$_.detail })
    $lastRaw = if ($stars.Count -gt 0) { [string]$stars[$stars.Count - 1] } else { $null }
    # After DropActionGun the controller may be disabled/destroyed, so the last note is
    # "controller retired" (Actions.cs); for clear-drop/default that means cleared (0).
    $lastValue = $lastRaw
    if (($variant -ceq 'clear-drop' -or $variant -ceq 'default') -and $lastRaw -ceq 'controller retired') {
        $lastValue = '0'
    }
    $consumed = (EventRows 'native-stars-consumed' | Select-Object -First 1)
    $lastTarget = switch ($variant) {
        'stars-0' { '0' } 'stars-1' { '1' } 'stars-2' { '2' } 'stars-3' { '3' }
        'charged' { '3' } 'clear-damage' { '0' } 'clear-drop' { '0' } default { '0' }
    }
    $uncoveredRows = @($ownerEvents | Where-Object { [string]$_.kind -ceq 'uncovered' })
    if ($uncoveredRows.Count -gt 0) {
        $uncovered.Add('OWNER_STARS_UNCOVERED_' + $variant)
    } elseif ($lastValue -eq $null) {
        $uncovered.Add('OWNER_STARS_NO_SAMPLES_' + $variant)
    } elseif ($lastValue -cne $lastTarget) {
        $errors.Add('OWNER_STARS_LAST_' + $variant + '_GOT_' + $lastValue)
    } else { $evidence.Add('OWNER_STARS_' + $variant + '_LAST=' + $lastValue) }
    if ($consumed -ne $null) { $evidence.Add('STARS_CONSUMED=' + [string]$consumed.detail) }
    $evidence.Add('OWNER_STARS_SEQUENCE=' + ($stars -join ','))

    # 2) REBUILD (depends on F1 row): ownerRole B delivered>0, A delivered==0.
    $rebuild = EventRows 'punchout-rebuild' | Select-Object -First 1
    if ($rebuild -eq $null) {
        $uncovered.Add('REBUILD_ROW_MISSING_' + $owner)
    } else {
        $delivered = DetailValue $rebuild 'delivered'
        if ([string]$delivered -ceq 'NA' -or $delivered -eq $null) {
            $uncovered.Add('REBUILD_FIELD_NA_' + $owner)
        } elseif ($owner -ceq 'B' -and [long]$delivered -le 0) {
            $errors.Add('REBUILD_NOT_DELIVERED_B')
        } elseif ($owner -ceq 'A' -and [long]$delivered -ne 0) {
            $errors.Add('REBUILD_HOST_DELIVERED_NONZERO')
        } else { $evidence.Add('REBUILD_' + $owner + '_delivered=' + $delivered) }
    }

    # 3) PREFIRE (depends on F2 rows): per-row judgement.  The postfix runs AFTER the native
    #    prefire handler: on the override path the handler consumes/removes all stars before
    #    returning OverrideProjectile, so an override row always samples stars=0.  Judge the
    #    invariant that is actually observable from the returned projectile: entry=override
    #    requires stars==0, entry=base requires stars<=2, anything else stays a hard failure.
    $prefireRows = @(EventRows 'punchout-prefire')
    if ($prefireRows.Count -eq 0) {
        $uncovered.Add('PREFIRE_ROW_MISSING_' + $owner)
    } else {
        $prefireBad = 0; $overrideRows = 0
        foreach ($row in $prefireRows) {
            $entry = DetailValue $row 'entry'
            $rowStars = DetailValue $row 'stars'
            if ([string]$rowStars -notmatch '^[0-9]+$') { continue }
            if ([string]$entry -ceq 'override') {
                if ([int]$rowStars -ne 0) { $prefireBad++ }
                $overrideRows++
            } elseif ([string]$entry -ceq 'base') {
                if ([int]$rowStars -gt 2) { $prefireBad++ }
            } else { $prefireBad++ }
        }
        if ($prefireBad -gt 0) { $errors.Add('PREFIRE_ENTRY_MISMATCH_' + $variant + '_' + $prefireBad) }
        else { $evidence.Add('PREFIRE_' + $variant + '_rows=' + $prefireRows.Count + '_override=' + $overrideRows) }
    }

    # 4) RECEIVER_FRAMES: pair send/receive by packetHash, compare spriteId (20Hz footer).
    $sent = @{}
    foreach ($row in $ownerWire | Where-Object { [string]$_.stage -ceq 'send' }) {
        $key = [string]$row.packetHash
        if (-not $sent.ContainsKey($key)) { $sent[$key] = $row }
    }
    $paired = 0; $mismatch = 0
    foreach ($row in $otherWire | Where-Object { [string]$_.stage -ceq 'receive' }) {
        $key = [string]$row.packetHash
        if (-not $sent.ContainsKey($key)) { continue }
        $paired++
        if ([string]$row.spriteId -cne [string]$sent[$key].spriteId) { $mismatch++ }
    }
    if ($paired -lt 10) { $uncovered.Add('RECEIVER_FRAMES_FEW_PAIRS_' + $paired) }
    elseif ($mismatch -gt 0) { $errors.Add('RECEIVER_FRAMES_MISMATCH_' + $mismatch + '_OF_' + $paired) }
    else { $evidence.Add('RECEIVER_FRAMES_PAIRS=' + $paired) }

    # 5) OWNER_CLIP: charge/fire override clips in visual-children rows (10Hz soft).
    $childRows = @(EventRows 'visual-children')
    $chargeClip = @($childRows | Where-Object { ([string]$_.detail).Contains('boxing_glove_charge_super') }).Count
    $fireClip = @($childRows | Where-Object { ([string]$_.detail).Contains('boxing_glove_fire_super') }).Count
    if ($chargeClip -le 0 -or $fireClip -le 0) {
        $uncovered.Add('OWNER_CLIP_SAMPLING_charge=' + $chargeClip + '_fire=' + $fireClip)
    } else { $evidence.Add('OWNER_CLIP_charge=' + $chargeClip + '_fire=' + $fireClip) }

    # 6) HUD: owner-private by design, fixed N/A (never a failure).
    $evidence.Add('receiver HUD not broadcast (owner-private): N/A')

    $consumedText = if ($consumed -ne $null) { [string]$consumed.detail } else { 'NA' }
    return [ordered]@{
        variant=$variant; ownerRole=$owner; ownerStars=($stars -join ',');
        starsConsumed=$consumedText; prefireRows=$prefireRows.Count;
        paired=$paired; spriteMismatches=$mismatch;
        chargeClipRows=$chargeClip; fireClipRows=$fireClip;
        uncovered=@($uncovered.ToArray()); evidence=@($evidence.ToArray());
        errors=@($errors.ToArray())
    }
}

function Get-GunFixtureSuckNumber {
    param($Value)
    if ($null -eq $Value) { return [double]::NaN }
    $text = [string]$Value
    if ($text -ceq 'NA' -or [string]::IsNullOrEmpty($text)) { return [double]::NaN }
    $number = 0.0
    if (-not [double]::TryParse($text, [Globalization.NumberStyles]::Float,
            [Globalization.CultureInfo]::InvariantCulture, [ref]$number)) { return [double]::NaN }
    return $number
}

# #230 detail columns are slash-separated key=value pairs written by GunSyncFixtureObservers.cs.
# Values are plain ASCII keys ("startX", "handX", ...) and the parser tolerates unknown keys.
function Get-GunFixtureSuckDetail {
    param($Detail)
    $map = @{}
    foreach ($part in ([string]$Detail -split '/')) {
        $index = $part.IndexOf('=')
        if ($index -le 0) { continue }
        $map[$part.Substring(0, $index)] = $part.Substring($index + 1)
    }
    return $map
}

# #230 Big Shotgun reload-suck evidence (momus R3), review-only in the first round.
# Owner rows: native-suck-create/sample/destroy written by the case-scoped postfix + 0.1s sampler.
#   The wrapper row carries creation/destruction and its world position is the native animated
#   object (last value converges on PrimaryHandAttachPoint); the child tk2dSprite row carries the
#   visual/resource identity and the world transform an observer sees.
# Receiver rows: remote-suck-sample/destroy walk the product's own proxies under the drawn gun.
#   The receiver proxy is a single object; the analyzer only checks its presence/identity/lifetime/
#   destroy/no-residue (nearest owner create for collection+spriteId identity; early retirement and
#   residue are recorded).  Receiver trajectory and duration windows are raw-row manual comparisons,
#   never an automatic world-row comparison against the owner sprite row.  The endpoint judgment is
#   owner-side only: the owner destroy row's last position against handX/handY.
# Hard errors are reserved for contradictions that cannot be a sampling artifact: duration outside
# 0.5+-0.15s (early/late retirement would pollute the native window), scale that does not shrink,
# a static rotation, unstable sprite identity, receiver collection mismatch, and a proxy alive
# beyond 0.8s.  Endpoint tolerance is derived from the measured hand/muzzle margin and from the
# last sampled age against the 0.5s quadratic curve (no fixed 0.5-world-unit constant); the
# direction check is hard, the tolerance excess is recorded for review.
function Get-GunFixtureSuckReport {
    param($Request, $Events)
    $errors = [Collections.Generic.List[string]]::new()
    $evidence = [Collections.Generic.List[string]]::new()
    $ownerRole = [string]$Request.ownerRole
    $other = if ($ownerRole -ceq 'A') { 'B' } else { 'A' }
    $gunId = 0
    if ($null -ne $Request.gunId) { $gunId = [int]$Request.gunId }
    $ownerEvents = @()
    $receiverEvents = @()
    if ($Events) {
        if ($Events.ContainsKey($ownerRole)) { $ownerEvents = @($Events[$ownerRole]) }
        if ($Events.ContainsKey($other)) { $receiverEvents = @($Events[$other]) }
    }
    $ownerRows = @()
    foreach ($row in $ownerEvents) {
        $kind = [string]$row.kind
        if ($kind -cnotlike 'native-suck-*') { continue }
        $detail = Get-GunFixtureSuckDetail $row.detail
        $rowGun = 0
        if ($detail.ContainsKey('gun')) { $rowGun = [int](Get-GunFixtureSuckNumber $detail['gun']) }
        if ($gunId -gt 0 -and $rowGun -ne $gunId) { continue }
        $ownerRows += [pscustomobject]@{ Kind=$kind; Tick=[long]$row.utcTicks; Detail=$detail }
    }
    $receiverRows = @()
    foreach ($row in $receiverEvents) {
        $kind = [string]$row.kind
        if ($kind -cnotlike 'remote-suck-*') { continue }
        $receiverRows += [pscustomobject]@{
            Kind=$kind; Tick=[long]$row.utcTicks; Detail=(Get-GunFixtureSuckDetail $row.detail) }
    }
    $creates = @($ownerRows | Where-Object Kind -CEQ 'native-suck-create')
    $samples = @($ownerRows | Where-Object Kind -CEQ 'native-suck-sample')
    $destroys = @($ownerRows | Where-Object Kind -CEQ 'native-suck-destroy')
    $receiverSamples = @($receiverRows | Where-Object Kind -CEQ 'remote-suck-sample')
    $receiverDestroys = @($receiverRows | Where-Object Kind -CEQ 'remote-suck-destroy')
    $durations = [Collections.Generic.List[double]]::new()
    $endpointDistances = [Collections.Generic.List[double]]::new()
    $endpointTolerances = [Collections.Generic.List[double]]::new()
    $startToHand = [Collections.Generic.List[double]]::new()
    $lastScales = [Collections.Generic.List[double]]::new()
    $rotationTotals = [Collections.Generic.List[double]]::new()
    $sampleShort = 0
    $durationOutOfWindow = 0
    $endpointWrongDirection = 0
    $endpointOverTolerance = 0
    $scaleNotShrinking = 0
    $rotationStatic = 0
    $identityMismatches = 0
    $guids = @($creates | ForEach-Object { [string]$_.Detail['guid'] } | Sort-Object -Unique)
    foreach ($guid in $guids) {
        $guidText = [string]$guid
        if ([string]::IsNullOrEmpty($guidText)) { continue }
        $guidCreates = @($creates | Where-Object { [string]$_.Detail['guid'] -ceq $guidText })
        if ($guidCreates.Count -eq 0) { continue }
        $create = $guidCreates[0]
        $guidSamples = @($samples | Where-Object { [string]$_.Detail['guid'] -ceq $guidText } |
            Sort-Object Tick)
        $destroy = @($destroys | Where-Object { [string]$_.Detail['guid'] -ceq $guidText })[0]
        $createCollection = [string]$create.Detail['collection']
        $createSprite = Get-GunFixtureSuckNumber $create.Detail['spriteId']
        foreach ($sample in $guidSamples) {
            $sampleCollection = [string]$sample.Detail['collection']
            $sampleSprite = Get-GunFixtureSuckNumber $sample.Detail['spriteId']
            if ($sampleCollection -cne $createCollection -or
                (-not [double]::IsNaN($sampleSprite) -and -not [double]::IsNaN($createSprite) -and
                 [math]::Abs($sampleSprite - $createSprite) -gt 0.5)) {
                $identityMismatches++
            }
        }
        $rotation = 0.0
        for ($i = 1; $i -lt $guidSamples.Count; $i++) {
            $before = Get-GunFixtureSuckNumber $guidSamples[$i - 1].Detail['rotZ']
            $after = Get-GunFixtureSuckNumber $guidSamples[$i].Detail['rotZ']
            if ([double]::IsNaN($before) -or [double]::IsNaN($after)) { continue }
            $delta = [math]::Abs($after - $before)
            if ($delta -gt 180.0) { $delta = 360.0 - $delta }
            $rotation += $delta
        }
        if ($guidSamples.Count -ge 2) {
            $rotationTotals.Add($rotation)
        }
        if ($guidSamples.Count -ge 2 -and $rotation -lt 10.0) { $rotationStatic++ }
        $firstScale = Get-GunFixtureSuckNumber $guidSamples[0].Detail['sx']
        $lastScale = Get-GunFixtureSuckNumber $guidSamples[$guidSamples.Count - 1].Detail['sx']
        if (-not [double]::IsNaN($lastScale)) { $lastScales.Add($lastScale) }
        if (-not [double]::IsNaN($firstScale) -and -not [double]::IsNaN($lastScale) -and
            ($lastScale -ge $firstScale -or $lastScale -gt 0.7)) { $scaleNotShrinking++ }
        if (-not $destroy) { continue }
        $duration = Get-GunFixtureSuckNumber $destroy.Detail['duration']
        if (-not [double]::IsNaN($duration)) {
            $durations.Add($duration)
            if ($duration -lt 0.35 -or $duration -gt 0.65) { $durationOutOfWindow++ }
        }
        $lastX = Get-GunFixtureSuckNumber $destroy.Detail['lastX']
        $lastY = Get-GunFixtureSuckNumber $destroy.Detail['lastY']
        $startX = Get-GunFixtureSuckNumber $destroy.Detail['startX']
        $startY = Get-GunFixtureSuckNumber $destroy.Detail['startY']
        $handX = Get-GunFixtureSuckNumber $destroy.Detail['handX']
        $handY = Get-GunFixtureSuckNumber $destroy.Detail['handY']
        $muzzleX = Get-GunFixtureSuckNumber $destroy.Detail['muzzleX']
        $muzzleY = Get-GunFixtureSuckNumber $destroy.Detail['muzzleY']
        if ([double]::IsNaN($lastX) -or [double]::IsNaN($lastY) -or
            [double]::IsNaN($startX) -or [double]::IsNaN($startY) -or
            [double]::IsNaN($handX) -or [double]::IsNaN($handY)) { continue }
        $initial = [math]::Sqrt(($startX - $handX) * ($startX - $handX) +
            ($startY - $handY) * ($startY - $handY))
        $endDistance = [math]::Sqrt(($lastX - $handX) * ($lastX - $handX) +
            ($lastY - $handY) * ($lastY - $handY))
        # Measured hand/muzzle margin: the copy converges on the hand, so the residual it may still
        # show is bounded by the weapon's own hand-to-muzzle geometry, not by a fixed world constant.
        $margin = 0.0
        if (-not [double]::IsNaN($muzzleX) -and -not [double]::IsNaN($muzzleY)) {
            $margin = [math]::Sqrt(($handX - $muzzleX) * ($handX - $muzzleX) +
                ($handY - $muzzleY) * ($handY - $muzzleY))
        }
        $tolerance = [math]::Max(0.5 * $margin, 0.05)
        if ($guidSamples.Count -gt 0) {
            # The last sample is up to one sampling period before the native end; the quadratic
            # curve (t = (elapsed/0.5)^2) leaves (1 - t) of the start-to-hand distance at that age.
            $age = Get-GunFixtureSuckNumber $guidSamples[$guidSamples.Count - 1].Detail['age']
            if (-not [double]::IsNaN($age) -and $age -lt 0.5) {
                $progress = $age / 0.5
                $remaining = (1.0 - $progress * $progress) * $initial
                $tolerance = [math]::Max($tolerance, 1.5 * $remaining)
            }
        }
        $endpointDistances.Add($endDistance)
        $endpointTolerances.Add($tolerance)
        $startToHand.Add($initial)
        if ($initial -gt 0.05 -and $endDistance -gt $initial) { $endpointWrongDirection++ }
        if ($endDistance -gt $tolerance) { $endpointOverTolerance++ }
        $sampleShort += [int]($guidSamples.Count -lt 3)
    }
    if ($durationOutOfWindow -gt 0) { $errors.Add('SUCK_DURATION_WINDOW') }
    if ($endpointWrongDirection -gt 0) { $errors.Add('SUCK_ENDPOINT_DIRECTION') }
    if ($scaleNotShrinking -gt 0) { $errors.Add('SUCK_SCALE') }
    if ($rotationStatic -gt 0) { $errors.Add('SUCK_ROTATION') }
    if ($identityMismatches -gt 0) { $errors.Add('SUCK_SPRITE_IDENTITY') }
    # Receiver proxies: group by the product's own name id; pair each start with the nearest owner
    # creation (same machine clock, so utcTicks are comparable) and compare identity, never time of
    # flight.  A proxy that is still alive more than 0.8s after its sample window means retirement
    # did not run; a missing destroy row is recorded as review evidence, not as a hard error.
    $proxyGroups = @($receiverSamples | Group-Object { [string]$_.Detail['id'] })
    $proxyLifetimes = [Collections.Generic.List[double]]::new()
    $receiverLateResidue = 0
    $receiverLifetimeOver = 0
    $residueWithoutDestroy = 0
    $collectionMismatches = 0
    $spriteResiduals = [Collections.Generic.List[double]]::new()
    $identityPairs = 0
    $ownerLastTick = 0
    if ($destroys.Count -gt 0) {
        $ownerLastTick = [long](@($destroys | ForEach-Object Tick | Measure-Object -Maximum).Maximum)
    }
    foreach ($group in $proxyGroups) {
        $groupRows = @($group.Group | Sort-Object Tick)
        if ($groupRows.Count -eq 0) { continue }
        $first = $groupRows[0]
        $id = [string]$first.Detail['id']
        if ([string]::IsNullOrEmpty($id)) { continue }
        $destroy = @($receiverDestroys | Where-Object { [string]$_.Detail['id'] -ceq $id })[0]
        if ($destroy) {
            $age = Get-GunFixtureSuckNumber $destroy.Detail['age']
            if (-not [double]::IsNaN($age)) {
                $proxyLifetimes.Add($age)
                if ($age -gt 0.8) { $receiverLifetimeOver++ }
            }
        } else {
            $residueWithoutDestroy++
            if ($ownerLastTick -gt 0 -and $first.Tick -gt 0) {
                $late = @($groupRows | Where-Object { $_.Tick -gt ($ownerLastTick + 20000000) })
                if ($late.Count -gt 0) { $receiverLateResidue++ }
            }
        }
        $nearest = $null
        $best = [long]::MaxValue
        foreach ($ownerCreate in $creates) {
            $distance = [math]::Abs([long]$ownerCreate.Tick - [long]$first.Tick)
            if ($distance -lt $best) { $best = $distance; $nearest = $ownerCreate }
        }
        if ($null -eq $nearest) { continue }
        $identityPairs++
        $receiverCollection = [string]$first.Detail['collection']
        $ownerCollection = [string]$nearest.Detail['collection']
        if (-not [string]::IsNullOrEmpty($receiverCollection) -and
            -not [string]::IsNullOrEmpty($ownerCollection) -and
            $receiverCollection -cne $ownerCollection) { $collectionMismatches++ }
        $receiverSprite = Get-GunFixtureSuckNumber $first.Detail['spriteId']
        $ownerSprite = Get-GunFixtureSuckNumber $nearest.Detail['spriteId']
        if (-not [double]::IsNaN($receiverSprite) -and -not [double]::IsNaN($ownerSprite)) {
            $spriteResiduals.Add([math]::Abs($receiverSprite - $ownerSprite))
        }
    }
    if ($collectionMismatches -gt 0) { $errors.Add('SUCK_IDENTITY_COLLECTION') }
    if ($receiverLifetimeOver -gt 0) { $errors.Add('SUCK_RECEIVER_LIFETIME') }
    $status = 'OBSERVED_PARTIAL'
    if ($creates.Count -eq 0) {
        $status = 'NO_OWNER_SAMPLE'
        $evidence.Add('no native-suck-create row: UNCOVERED, not a zero and not a pass')
    } elseif ($errors.Count -eq 0 -and $proxyGroups.Count -gt 0 -and
        $destroys.Count -ge $creates.Count) {
        $status = 'OBSERVED_REVIEW_REQUIRED'
    }
    $evidence.Add('owner creates=' + $creates.Count + ' samples=' + $samples.Count +
        ' destroys=' + $destroys.Count + ' guids=' + $guids.Count)
    $evidence.Add('receiver proxies=' + $proxyGroups.Count + ' samples=' + $receiverSamples.Count +
        ' dest-rows=' + $receiverDestroys.Count + ' identity-pairs=' + $identityPairs +
        ' collection-mismatch=' + $collectionMismatches + ' lifetime-over=' + $receiverLifetimeOver +
        ' residue-no-destroy=' + $residueWithoutDestroy + ' late-residue=' + $receiverLateResidue)
    $evidence.Add('endpoint samples=' + $endpointDistances.Count +
        ' over-tolerance=' + $endpointOverTolerance +
        ' tolerance=derived(hand/muzzle margin + last-sample age)')
    $evidence.Add('review thresholds: owner wrapper row=create/destroy/endpoint (destroy last position vs handX/handY); owner sprite rows=identity/resource (+raw trajectory record); receiver proxy=presence/identity/lifetime/destroy/no-residue (never a world-row comparison with the owner sprite row; trajectory/duration windows are raw-row manual); duration window 0.5+-0.15s; review evidence only, productAcceptance stays false')
    return [ordered]@{
        status = $status;
        errors = @($errors.ToArray());
        ownerCreates = $creates.Count; ownerSamples = $samples.Count; ownerDestroys = $destroys.Count;
        receiverProxies = $proxyGroups.Count; receiverSamples = $receiverSamples.Count;
        identityPairs = $identityPairs; collectionMismatches = $collectionMismatches;
        receiverLifetimeOver = $receiverLifetimeOver; residueWithoutDestroy = $residueWithoutDestroy;
        lateResidue = $receiverLateResidue; endpointOverTolerance = $endpointOverTolerance;
        sampleShort = $sampleShort;
        durations = Get-GunFixturePercentiles -Values $durations.ToArray();
        endpointDistance = Get-GunFixturePercentiles -Values $endpointDistances.ToArray();
        endpointTolerance = Get-GunFixturePercentiles -Values $endpointTolerances.ToArray();
        startToHand = Get-GunFixturePercentiles -Values $startToHand.ToArray();
        lastScale = Get-GunFixturePercentiles -Values $lastScales.ToArray();
        rotationTotal = Get-GunFixturePercentiles -Values $rotationTotals.ToArray();
        spriteResidual = Get-GunFixturePercentiles -Values $spriteResiduals.ToArray();
        evidence = @($evidence.ToArray())
    }
}

if ($FunctionsOnly) { return }
if (-not $RunDirectory) { throw 'RunDirectory is required.' }
$run = (Resolve-Path -LiteralPath $RunDirectory).Path
$request = Get-Content -LiteralPath (Join-Path $run 'request.json') -Raw | ConvertFrom-Json
$outer = Get-Content -LiteralPath (Join-Path $run 'run-result.json') -Raw | ConvertFrom-Json
$catalog = $null
$catalogPath = Join-Path $run 'cases.json'
if (Test-Path -LiteralPath $catalogPath) {
    $catalog = Get-Content -LiteralPath $catalogPath -Raw | ConvertFrom-Json
}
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
$allEvents = @{}
$allFrames = @{}
$allVisuals = @{}
$allWire = @{}
$allHover = @{}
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
    # #226 hover: the dedicated observation file is required for hover cases; other cases do
    # not ship it and must not be failed for its absence.
    $hoverPath = Join-Path $run "$role\gun-hover.tsv"
    if (Test-Path -LiteralPath $hoverPath) {
        $allHover[$role] = @(Import-Csv -LiteralPath $hoverPath -Delimiter "`t")
    } elseif ($request.caseId -like 'gun-sync/hover-*' -and $request.observation -ceq 'functional') {
        $errors += "MISSING_HOVER_SAMPLES_$role"
    }
    $eventPath = Join-Path $run "$role\gun-events.tsv"
    if (Test-Path -LiteralPath $eventPath) {
        $eventRows = @(Import-Csv -LiteralPath $eventPath -Delimiter "`t")
        $allEvents[$role] = $eventRows
        $nativeEvents[$role] = @($eventRows |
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
    $dual = Get-GunFixtureDualReport -Request $request -Visuals $allVisuals -Wire $allWire -Events $allEvents -Cases $catalog
    $errors += @($dual.errors)
}
$hoverReport = $null
if ($request.caseId -like 'gun-sync/hover-*' -and $request.observation -ceq 'functional') {
    $hoverReport = Get-GunFixtureHoverReport -Request $request -Hover $allHover -Events $allEvents -Cases $catalog
    $errors += @($hoverReport.errors)
}
# #250 T-6：audio-player-impact 专用报告。只读 [impact-audio] 周期诊断行 + fixture 只读
# impact-audio-probe 行（产品计数采样时点补正）+ 现有帧样本；缺证显式 error/UNCOVERED，
# 不用 report-only 或 tile 顶替；既有 checks/字段不改。
function Get-GunFixtureImpactProbe {
    param($RunDirectory)
    $result = @{}
    foreach ($role in @('A','B')) {
        $probe = @{ ownerRows = 0; replayRows = 0; ownerCaptured = $null; ownerSent = $null;
            recv = $null; played = $null }
        $path = Join-Path $RunDirectory ($role + '\gun-events.tsv')
        if (Test-Path -LiteralPath $path) {
            foreach ($line in @(Select-String -LiteralPath $path -Pattern '\timpact-audio-probe\t' |
                ForEach-Object { [string]$_.Line })) {
                $detail = [string](($line -split "`t")[-1])
                $values = @{}
                foreach ($m in [regex]::Matches($detail, '([A-Za-z][A-Za-z0-9_]*)=([^ ]+)')) {
                    $values[$m.Groups[1].Value] = $m.Groups[2].Value
                }
                if (-not $values.ContainsKey('captured')) { continue }
                $emitter = if ($values.ContainsKey('emitter')) { [string]$values['emitter'] } else { '' }
                if ($emitter.StartsWith('EtgmImpactAudio_')) {
                    $probe.replayRows++
                    $probe.recv = Get-GunFixtureProbeMax $probe.recv $values['recv']
                    $probe.played = Get-GunFixtureProbeMax $probe.played $values['played']
                }
                else {
                    $probe.ownerRows++
                    $probe.ownerCaptured = Get-GunFixtureProbeMax $probe.ownerCaptured $values['captured']
                    $probe.ownerSent = Get-GunFixtureProbeMax $probe.ownerSent $values['sent']
                }
            }
        }
        $result[$role] = $probe
    }
    return $result
}

function Get-GunFixtureProbeMax {
    param($Current, $Value)
    if ($null -eq $Value) { return $Current }
    $parsed = 0.0
    if (-not [double]::TryParse([string]$Value, [ref]$parsed)) { return $Current }
    if ($null -eq $Current -or $parsed -gt [double]$Current) { return $parsed }
    return $Current
}
function Get-GunFixtureImpactAudioReport {
    param($RunDirectory, $Request, [hashtable]$Frames, [object[]]$Receipts)
    $errors = [Collections.Generic.List[string]]::new()
    $evidence = [Collections.Generic.List[string]]::new()
    $parsed = @{}
    foreach ($role in @('A','B')) {
        $last = $null
        $paths = @((Join-Path $RunDirectory ($role + '\BepInEx\LogOutput.log')),
            (Join-Path $RunDirectory ($role + '\player.log'))) +
            @(Get-ChildItem -LiteralPath (Join-Path $RunDirectory ($role + '\BepInEx\plugins\etgm_logs')) -Filter 'etgm_pid*.log' -File -ErrorAction SilentlyContinue | ForEach-Object FullName)
        foreach ($path in $paths) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $line = @(Select-String -LiteralPath $path -Pattern '\[impact-audio\] ' | ForEach-Object { [string]$_.Line }) | Select-Object -Last 1
            if ($line) { $last = [string]$line }
        }
        if (-not $last) { $errors.Add('MISSING_IMPACT_AUDIO_DIAG_' + $role); continue }
        $values = @{}
        foreach ($m in [regex]::Matches($last, '([A-Za-z][A-Za-z0-9]*)=([-0-9.]+)')) { $values[$m.Groups[1].Value] = $m.Groups[2].Value }
        if (-not $values.ContainsKey('captured')) { $errors.Add('MALFORMED_IMPACT_AUDIO_DIAG_' + $role); continue }
        $parsed[$role] = $values
    }
    if ($parsed.Count -ne 2) { $errors.Add('IMPACT_AUDIO_TWO_PEER_DIAG_REQUIRED') }
    # fixture 只读探针补正周期诊断的采样时点：owner 行给出 captured/sent，receiver 回放
    # emitter（EtgmImpactAudio_*）行给出 recv/played；无探针行时保持旧 [impact-audio] 口径。
    $probe = Get-GunFixtureImpactProbe -RunDirectory $RunDirectory
    $probeOwner = [string]$Request.ownerRole
    $probeOther = if ($probeOwner -ceq 'A') { 'B' } else { 'A' }
    if ($probe.ContainsKey($probeOwner) -and $probe[$probeOwner].ownerRows -gt 0) {
        if (-not $parsed.ContainsKey($probeOwner)) { $parsed[$probeOwner] = @{} }
        if ($null -ne $probe[$probeOwner].ownerCaptured) {
            $parsed[$probeOwner]['captured'] = [string]$probe[$probeOwner].ownerCaptured
        }
        if ($null -ne $probe[$probeOwner].ownerSent) {
            $parsed[$probeOwner]['sent'] = [string]$probe[$probeOwner].ownerSent
        }
    }
    if ($probe.ContainsKey($probeOther) -and $probe[$probeOther].replayRows -gt 0) {
        if (-not $parsed.ContainsKey($probeOther)) { $parsed[$probeOther] = @{} }
        if ($null -ne $probe[$probeOther].recv) {
            $parsed[$probeOther]['recv'] = [string]$probe[$probeOther].recv
        }
        if ($null -ne $probe[$probeOther].played) {
            $parsed[$probeOther]['played'] = [string]$probe[$probeOther].played
        }
    }
    $keys = @('captured','sent','recv','played','bytes','packets','queueFull','stale','capacity','dup','outOfOrder','oldBinding','ownSlot','nameRejected','ownerRejected','originRejects','streamEvicted','ordinalExhausted','captureFailures','frameDrops','pumpOverflow','notConnected','wouldBlock','sendFailed','emitterPoolExhausted','playFailures')
    $totals = @{}
    foreach ($key in $keys) {
        $totals[$key] = 0.0
        foreach ($role in @('A','B')) { if ($parsed.ContainsKey($role) -and $parsed[$role].ContainsKey($key)) { $totals[$key] += [double]$parsed[$role][$key] } }
    }
    $ms = { param($k) [math]::Round($totals[$k] * 1000.0 / [Diagnostics.Stopwatch]::Frequency, 3) }
    $frame = [Collections.Generic.List[double]]::new(); $times = [Collections.Generic.List[double]]::new(); $gcLong = 0
    foreach ($role in @('A','B')) {
        if (-not $Frames.ContainsKey($role)) { continue }
        $prevGc = $null
        foreach ($row in @($Frames[$role])) {
            if ([string]$row.deltaMs -ceq 'NA') { continue }
            $delta = Convert-GunFixtureNumber ([string]$row.deltaMs); $frame.Add($delta)
            $times.Add((Convert-GunFixtureNumber ([string]$row.seconds)))
            $gc = 0
            if ([int]::TryParse([string]$row.gc0, [ref]$gc)) {
                if ($null -ne $prevGc -and $gc -gt $prevGc -and $delta -gt 50) { $gcLong++ }
                $prevGc = $gc
            }
        }
    }
    $stats = if ($frame.Count) { Get-GunFixturePercentiles -Values $frame.ToArray() } else { $null }
    $span = if ($times.Count) { ($times | Measure-Object -Maximum).Maximum - ($times | Measure-Object -Minimum).Minimum } else { 0 }
    $over50 = @($frame | Where-Object { $_ -gt 50 }).Count; $over100 = @($frame | Where-Object { $_ -gt 100 }).Count
    $owner = [string]$Request.ownerRole; $other = if ($owner -ceq 'A') { 'B' } else { 'A' }
    if ($Request.variant -ceq 'air-end') { $errors.Add('IMPACT_AUDIO_AIR_END_CONSTRUCT_UNCONFIRMED') }
    else {
        if ($parsed.ContainsKey($owner)) {
            if ([double]$parsed[$owner]['captured'] -le 0) { $errors.Add('NO_SOURCE_IMPACT_EVENTS') }
            if ([double]$parsed[$owner]['played'] -gt 0) { $errors.Add('IMPACT_OWNER_REPLAYED') }
        }
        if ($parsed.ContainsKey($other) -and [double]$parsed[$other]['played'] -le 0 -and [double]$parsed[$other]['recv'] -le 0) { $errors.Add('NO_RECEIVER_IMPACT_EVIDENCE') }
        if ($probe.ContainsKey($owner) -and $probe[$owner].replayRows -gt 0) { $errors.Add('IMPACT_OWNER_REPLAYED') }
    }
    if ($probe.ContainsKey($owner) -and $probe[$owner].ownerRows -gt 0) {
        $ownerProbe = $probe[$owner]
        $otherProbe = if ($probe.ContainsKey($other)) { $probe[$other] } else { @{ recv = 'n/a'; played = 'n/a' } }
        $probeDetail = 'probe impact-audio rows owner=' + $ownerProbe.ownerRows + ' replay=' + $ownerProbe.replayRows
        $probeDetail += ' ownerCaptured/Sent=' + $ownerProbe.ownerCaptured + '/' + $ownerProbe.ownerSent
        $probeDetail += ' receiverRecv/Played=' + $otherProbe.recv + '/' + $otherProbe.played
        $probeDetail += ' (played observed pre-increment; fixture observation only, no product PASS)'
        $evidence.Add($probeDetail)
    }
    $receiptDrops = 0; foreach ($receipt in $Receipts) { $receiptDrops += [int]$receipt.observationDrops }
    if ($receiptDrops -gt 0) { $errors.Add('IMPACT_OBSERVATION_DROPS') }
    $rate = if ($span -gt 0) { [math]::Round([double]$totals['captured'] / [double]$span, 3) } else { 0 }
    $evidence.Add('captured/sent/recv/played=' + $totals['captured'] + '/' + $totals['sent'] + '/' + $totals['recv'] + '/' + $totals['played'] + ' packets/bytes=' + $totals['packets'] + '/' + $totals['bytes'] + ' eventsPerSecond=' + $rate + ' sampleSeconds=' + [math]::Round([double]$span, 3))
    $evidence.Add('apiMs capture/send/play=' + (& $ms 'captureTicks') + '/' + (& $ms 'sendTicks') + '/' + (& $ms 'playTicks') + ' (Stopwatch ticks/Frequency; not product defect)')
    $evidence.Add('drops queueFull/stale/capacity/dup/outOfOrder/oldBinding/ownSlot/frameDrops/notConnected/wouldBlock/sendFailed/playFailures/emitterPoolExhausted=' + $totals['queueFull'] + '/' + $totals['stale'] + '/' + $totals['capacity'] + '/' + $totals['dup'] + '/' + $totals['outOfOrder'] + '/' + $totals['oldBinding'] + '/' + $totals['ownSlot'] + '/' + $totals['frameDrops'] + '/' + $totals['notConnected'] + '/' + $totals['wouldBlock'] + '/' + $totals['sendFailed'] + '/' + $totals['playFailures'] + '/' + $totals['emitterPoolExhausted'])
    $evidence.Add('frames/over50/over100/gcLongFrames/observationDrops/pumpOverflow=' + ($(if ($stats) { $stats.samples } else { 0 })) + '/' + $over50 + '/' + $over100 + '/' + $gcLong + '/' + $receiptDrops + '/' + $totals['pumpOverflow'])
    return [ordered]@{ errors=@($errors.ToArray()); evidence=@($evidence.ToArray()); perRole=$parsed; totals=$totals;
        apiMs=[ordered]@{capture=(& $ms 'captureTicks'); send=(& $ms 'sendTicks'); play=(& $ms 'playTicks')};
        frameTimeMs=$stats; over50Ms=$over50; over100Ms=$over100; gcLongFrames=$gcLong; observationDrops=$receiptDrops;
        eventsPerSecond=$rate; sampleSeconds=[math]::Round([double]$span, 3) }
}

$impactAudio = $null
if ($request.caseId -ceq 'gun-sync/audio-player-impact' -and $request.observation -ceq 'functional') {
    $impactAudio = Get-GunFixtureImpactAudioReport -RunDirectory $run -Request $request -Frames $allFrames -Receipts $receipts
    $errors += @($impactAudio.errors)
}
$punchout = $null
if ($request.caseId -ceq 'gun-sync/punchout-stars' -and $request.observation -ceq 'functional') {
    $punchout = Get-GunFixturePunchoutReport -Request $request -Visuals $allVisuals -Wire $allWire -Events $allEvents -Cases $catalog
    $errors += @($punchout.errors)
}

# #230 Big Shotgun reload-suck: cross-end review evidence only (owner native rows vs receiver
# product proxies); a case with no native sample is recorded as UNCOVERED, not as success.
$suckReport = $null
if ($request.caseId -ceq 'gun-sync/big-shotgun-reload' -and $request.observation -ceq 'functional') {
    $suckReport = Get-GunFixtureSuckReport -Request $request -Events $allEvents
    $errors += @($suckReport.errors)
}
$report = [ordered]@{
    schema=1; runId=$request.runId; issue=$request.issue; caseId=$request.caseId;
    gunId=$request.gunId; variant=$request.variant; ownerRole=$request.ownerRole;
    status=$(if ($errors.Count) {'INCOMPLETE_EVIDENCE'} else {'READY_FOR_CASE_REVIEW'});
    closeEligible=$false; productAcceptance=$false; errors=$errors;
    frameTimeMs=$timing; observationMode=$request.observation;
    weaponPacketDelayMs=$delay; visualIdentitySamples=$visualCounts; nativeEventCounts=$nativeEvents;
    dual=$dual; hover=$hoverReport; impactAudio=$impactAudio; punchout=$punchout; suck=$suckReport;
    uncovered=@($receipts | ForEach-Object uncovered);
    reviewRequired=@(
        '按本票具名输入确认每个原生分支真实触发，未触发不算产品失败。',
        '用同一packetHash的发送/接收和operation对齐源帧及观察帧，扣除实测延迟后逐段核对。',
        'VFX调用数不等于可见效果；核对截图、资源、挂点和退休。音效另需真实Wwise输出与听感。',
        'Functional详细观测有额外开销；Timing仅用于同夹具负载下的帧耗时，不代证画面正确。',
        'dual 窗口锚点=native-dual-pair（gun-events.tsv），终点=native-dual-end→action-end→last-wire-secondary，lead-out 封顶 2000ms，超预算只记 WINDOW_BUDGET_EXCEEDED evidence；receiver-secondary“复制主枪”只在窗口内按同刻配对判定（同 frame 或最近 100ms）；窗口内稳定身份必须与源端-secondary 最近邻一致且落在 cases.json 绑定对 {gunId,partnerGunId} 内（swap 允许顺序变化），真分裂/不在绑定对为硬失败；副枪从未进入表示/源端有副枪而 receiver 窗口内无/退休未观测/退休后复活/主枪被误删/线上副枪块缺失或不一致均为硬失败；angle/sprite/root/operation 对齐先登记（review 阈值 angle≤2°、root≤0.25px）。',
        'punchout-stars：OWNER_STARS 按最后一条 native-star-count 判变体目标（drop/default 的 controller retired 归一化 0）；PREFIRE 按行内 stars 判 base/override；REBUILD 依赖 F1 行（B delivered>0/A==0）；RECEIVER 按同 packetHash 配对 spriteId；HUD 属 owner 私有固定 N/A。F1/F2 未批或缺行一律 UNCOVERED，不硬失败。',
        'big-shotgun-reload 吸入证据（#230）：owner native-suck-create/sample/destroy 的 wrapper 行=创建/销毁/终点（末值收敛 PrimaryHandAttachPoint），子 sprite 行=视觉/资源身份与轨迹；receiver proxy 为单对象，自动判定仅覆盖存在性/身份/寿命/销毁/无残留（不与该 owner sprite 世界行自动比较；owner collection/spriteId 以最近创建行配对，receiver collection 需一致、spriteId 残差登记；轨迹与时长窗口仅 raw-row 人工对照）；端点判定为 owner 侧 destroy 行末位置对 handX/handY；时长 0.5+-0.15s（提前退休即污染），scale 收缩/rotation 累积/销毁并存；端点容差由实测 hand/muzzle 余量与最后采样 age 推导，越差只登记 review；本分支不自动通过，productAcceptance=false。',
        '本工具不自动关闭Issue；缺样本、异常、未覆盖或局部成功保留原票开放状态。')
}
$report | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath (Join-Path $run 'analysis.json') -Encoding utf8NoBOM
$report | ConvertTo-Json -Depth 20
