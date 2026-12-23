#requires -Version 7.0
# #238: [barrage performance] GunNut_Chain chain-spin stutter on the client.
# P1 live-like extension: two staggered GunNut_Chain actors (10 attacks each, 20 total) and a
# client that keeps moving through the attack windows.  The old single-enemy wrapper is untouched.
#
# Two-peer native wrapper for the live-like chain-spin fixture (instance chaingunner-chain-spin-live,
# driver etg-test-lab/offline/Gameplay/RealPlayChainGunnerInstance.cs, two actors + moving client).  It binds a frozen source-bound product candidate,
# freezes every input it reads, launches the existing real-play runner once, and validates only what
# this ticket needs: both peer identities and checks, the completed attack count and ordinal
# continuity, the complete lightweight primary frame table (frame-times.tsv, gc0/gc1/gc2), the driver
# cross table (chaingunner-frames.tsv) and the analyzer recomputation.
#
# FROZEN MEASUREMENT RULE v1 (set before the first native run, never changed after a result):
#   primary = frame-times.tsv in instance mode (two peers, full table, gc0/gc1/gc2);
#   phases  = prep_load / first_attack / repeat_attacks / tail, each interval assigned by its
#             terminating sample time; between-attack rows are auxiliary only;
#   gc      = adjacent gc0 OR gc1 OR gc2 increase, three columns reported separately;
#   cross   = driver-written chaingunner-frames.tsv only, never mixed into primary percentiles;
#   recorder FRAME-SPIKE is only the third cross source.
# This file only measures; it never closes the ticket and never edits the fixture.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ProductPath,
    [Parameter(Mandatory)][string]$Out,
    [ValidateRange(3,90)][int]$Seconds = 90,
    [ValidateRange(1,64)][int]$Attacks = 20,
    [ValidateRange(60,1800)][int]$TimeoutSeconds = 420,
    # P1 legacy regression arm (reserved pre-M product 0459FEF7...): explicit opt-in, a separate
    # read-only admission manifest, and relaxed evidence assertions.  The main arm never enters this.
    [switch]$LegacyArm,
    [string]$LegacyCandidateManifest
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$instance = 'chaingunner-chain-spin-live'
$issue = 238
$projectileId = 'PRJ-ENEMY-GUNNUT-CHAIN-SPIN'
$phaseRuleVersion = '238-chain-gunner-v1'
# P1: -ProductPath may name the current source-bound candidate or the reserved pre-M legacy candidate
# (C P-T3 old live-triple regression arm).  The legacy arm is NOT implemented yet: it still needs a
# retained manifest beside the DLL, so this list only pins which DLLs a future arm may bind.
$mainProductSha256 = '9D2FA938FD1C6A6DF06CF614D953E26EF77BC7057CD262CC3C6BF88C87B11CE7'
$legacyProductSha256 = '0459FEF7C70689117E41C3B56E4B2A71A89F3B30C59020909B4AFD434D4A1F7E'
$allowedProductSha256 = @($mainProductSha256, $legacyProductSha256)
$liveRuleVersion = '238-chain-gunner-live-v1'
$frozenPhaseRule = 'primary=frame-times.tsv; phases=prep_load,first_attack,repeat_attacks,tail by terminating sample time; between-attack rows auxiliary; gc=adjacent gc0/gc1/gc2 increase reported separately; cross=chaingunner-frames.tsv only; recorder FRAME-SPIKE third source'
$frozenPhaseRule = $frozenPhaseRule + '; live extension: two staggered actors with earliest-start overlap assignment, actor/movement/gc tables auxiliary and never merged into the primary percentiles'
$project = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$recordPath = Join-Path $PSScriptRoot "projectile-instances\$instance.json"
if (-not (Test-Path -LiteralPath $recordPath -PathType Leaf)) { throw 'Chain-gunner instance record is missing.' }
$recordHash = (Get-FileHash -LiteralPath $recordPath).Hash
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
if ($record.schema -ne 1 -or $record.issue_id -ne $issue -or $record.test_id -cne $instance -or
    $record.projectile_id -cne $projectileId) { throw 'Chain-gunner instance record identity does not match this wrapper.' }
if ($record.native_entry.admitted -ne $true -or $record.native_entry.instance -cne $instance -or
    $record.native_entry.script -cne 'etg-test-lab/offline/Gameplay/RealPlayChainGunnerInstance.cs' -or
    $record.native_entry.wrapper -cne 'etg-test-lab/offline/Networking/test_chaingunner_chain_spin_live_native.ps1' -or
    $record.native_entry.options_test -cne 'etg-test-lab/offline/Gameplay/test_chaingunner_chain_spin_live_options.ps1') {
    throw 'Chain-gunner instance record is not admitted for this wrapper.'
}
if ([double]$record.native_entry.fixture_health -ne 100.0) { throw 'Chain-gunner fixture health must be frozen at 100.' }
if ([int]$record.native_entry.attacks -ne $Attacks -or [int]$record.native_entry.seconds -ne $Seconds) {
    throw 'The requested attack count/window does not match the frozen instance record.'
}
if ([int]$record.native_entry.actors -ne 2 -or [int]$record.native_entry.per_actor_attacks -ne 10 -or
    [double]$record.native_entry.stagger_seconds -ne 2.2 -or @($record.native_entry.actor_offsets).Count -ne 2) {
    throw 'The live chain-gunner record does not publish the frozen two-actor/10-per-actor/2.2s/2-offset shape.'
}
if ($null -eq $record.native_entry.client_movement -or $record.native_entry.client_movement.enabled -ne $true) {
    throw 'The live chain-gunner record does not admit client movement.'
}
# The output directory gate runs before any product access, process lookup or file creation.
$Out = [IO.Path]::GetFullPath($Out)
$build = [IO.Path]::GetFullPath((Join-Path $project 'build')) + '\'
if (-not $Out.StartsWith($build, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be a fresh build child.'
}
$ancestor = [IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Output has a reparse ancestor.'
    }
    $ancestor = $ancestor.Parent
}
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Existing game; nothing launched.' }
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
if (-not (Test-Path -LiteralPath $pwsh -PathType Leaf)) { throw "PowerShell 7 executable missing: $pwsh" }
$ProductPath = (Resolve-Path -LiteralPath $ProductPath).Path
$productHash = (Get-FileHash -LiteralPath $ProductPath).Hash
$productArm = if ($productHash -ceq $mainProductSha256) { 'main' }
    elseif ($productHash -ceq $legacyProductSha256) { 'legacy-0459' }
    else { 'unknown' }
if ($productArm -ceq 'unknown') { throw "ProductPath SHA256 is not in the admitted live-arm product list: $productHash" }
if ($LegacyArm -and $productArm -cne 'legacy-0459') { throw 'LegacyArm requires the reserved legacy product SHA256 0459FEF7...' }
if (-not $LegacyArm -and $productArm -ceq 'legacy-0459') { throw 'The reserved legacy product requires the explicit -LegacyArm switch.' }
if ($LegacyArm) {
    if ([string]::IsNullOrEmpty($LegacyCandidateManifest)) { throw 'LegacyArm requires -LegacyCandidateManifest <derived retained manifest>.' }
    $manifestPath = (Resolve-Path -LiteralPath $LegacyCandidateManifest).Path
    if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) { throw 'LegacyCandidateManifest not found.' }
} else {
    $manifestPath = Join-Path (Split-Path $ProductPath -Parent) 'result.json'
}
if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) { throw 'ProductPath has no sibling result.json manifest.' }
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
$retainedPathComparison = 'exact'
$retainedPathStored = [string]$manifest.retained.path
$retainedPathResolved = $null
if ($LegacyArm) {
    # The P1 derived manifest stores the retained path with the mixed separators produced by the
    # Python derivation; Resolve-Path normalizes those, so a raw -ine compare false-fails.  Accept a
    # normalized absolute-path match, or a hash+byte-size match with an explicit recorded fallback.
    $retainedPathResolved = [IO.Path]::GetFullPath($retainedPathStored)
    $productFullPath = [IO.Path]::GetFullPath($ProductPath)
    $pathMatch = ($retainedPathResolved -ieq $productFullPath)
    $productBytes = (Get-Item -LiteralPath $ProductPath).Length
    $hashBytesMatch = ($manifest.retained.sha256 -ceq $productHash -and
        $null -ne $manifest.retained.bytes -and [long]$manifest.retained.bytes -eq [long]$productBytes)
    if (-not $pathMatch -and -not $hashBytesMatch) {
        throw 'Legacy ProductPath does not match the derived retained manifest (normalized path, sha256 and byte size all differ).'
    }
    if (-not $manifest.ok -or $manifest.stage -cne 'compiled' -or
        $manifest.retained.state -cne 'RETAINED' -or
        $manifest.retained.sha256 -cne $productHash) {
        throw 'Legacy ProductPath must match its derived retained admission manifest.'
    }
    $retainedPathComparison = if ($pathMatch) { 'normalized-absolute' } else { 'accepted-by-sha256-and-bytes' }
} elseif (-not $manifest.ok -or $manifest.stage -cne 'compiled' -or
    $manifest.retained.state -cne 'RETAINED' -or
    $manifest.retained.path -ine $ProductPath -or
    $manifest.retained.sha256 -cne $productHash) {
    throw 'ProductPath must match its successful retained source-bound manifest.'
}
if ($manifest.baseline.head -cnotmatch '^[0-9a-f]{40}$' -or
    $manifest.identityFence.sources.count -lt 1 -or
    $manifest.identityFence.sources.digest -cnotmatch '^[0-9A-F]{64}$') {
    throw 'Product manifest carries no frozen source identity.'
}
if ($manifest.identityFence.sources.count -ne @($manifest.identityFence.sources.rows).Count) {
    throw 'Product manifest source fence count does not match its rows.'
}
$runnerPath = Join-Path $PSScriptRoot '../../probes/run_real_play_probe.ps1'
$analyzerPath = Join-Path $PSScriptRoot '../Gameplay/analyze_chaingunner_frames.py'
foreach ($required in @($runnerPath, $analyzerPath)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Frozen input missing: $required" }
}
$python = (Get-Command python -ErrorAction Stop).Source
$nativeRun = Join-Path $Out 'native'
$receipt = [ordered]@{
    schema = 1; issue = $issue; projectileId = $projectileId; case = $instance; mode = 'Native'
    status = 'INCOMPLETE'; measurement = 'Performance'; attacksRequested = $Attacks; seconds = $Seconds
    actorsRequested = 2; perActorAttacks = 10; staggerSeconds = 2.2; clientMovement = $true
    timeoutSeconds = $TimeoutSeconds
    head = (git -C $project rev-parse HEAD)
    productSourceCommit = $manifest.baseline.head; productPath = $ProductPath; productSha256 = $productHash
    productArm = $productArm; allowedProductSha256 = $allowedProductSha256; legacyArm = [bool]$LegacyArm
    legacyCandidateManifest = $(if ($LegacyArm) { $manifestPath } else { $null })
    retainedPathComparison = $retainedPathComparison; retainedPathStored = $retainedPathStored
    retainedPathResolved = $retainedPathResolved
    productManifest = @{
        path = $manifestPath; sha256 = (Get-FileHash -LiteralPath $manifestPath).Hash
        sources = $manifest.identityFence.sources.digest
        sourceCount = $manifest.identityFence.sources.count
    }
    instanceCaseSha256 = $recordHash
    wrapperSha256 = (Get-FileHash -LiteralPath $PSCommandPath).Hash
    runnerSha256 = (Get-FileHash -LiteralPath $runnerPath).Hash
    analyzerSha256 = (Get-FileHash -LiteralPath $analyzerPath).Hash
    frozenPhaseRule = @{
        version = $phaseRuleVersion; liveVersion = $liveRuleVersion; rule = $frozenPhaseRule
        primarySource = 'frame-times.tsv'; crossSource = 'chaingunner-frames.tsv'
        phases = @('prep_load', 'first_attack', 'repeat_attacks', 'tail')
        auxiliary = @('between_attacks')
        gcRule = 'frame gc-related when the adjacent (previous sample -> this sample) gc0, gc1 or gc2 count increased; three columns reported separately'
        thirdCrossSource = 'realplay.log FRAME-SPIKE lines (never used for a percentile or a frame boundary)'
        frozenAt = (Get-Date).ToString('o')
        note = 'The rule was frozen before the first native run and must not be changed by a result.'
    }
    fixtureHealth = @{ environmentVariable = 'ETGM_FIXTURE_HEALTH'; requested = 100; noRefill = $true }
    startedAt = (Get-Date).ToString('o'); nativeRun = $nativeRun; issueClosureEligible = $false
}
$null = New-Item -ItemType Directory -Path $Out
. (Join-Path $PSScriptRoot '../../probes/ProbeRunRules.ps1')
. (Join-Path $PSScriptRoot '../../probes/ProbeAuthorizedLive.ps1')
$formal = Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon'
$backup = Join-Path $Out 'formal-save-backup'
$null = New-Item -ItemType Directory -Path $backup
$before = @(Get-ProbeSaveSnapshot -Directory $formal)
Copy-ProbeFullSaveBackup -Directory $formal -Before $before -Destination $backup
$before | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'save-before.json') -Encoding utf8NoBOM
function Test-EmptyEvidenceList($Value) {
    # JSON null, boolean false, empty string and empty arrays all mean "no entries"; a non-empty
    # array/string/object means entries were published.  @($null).Count is 1 in PowerShell, so a
    # raw @() count would turn a null field into a false failure.
    if ($null -eq $Value) { return $true }
    if ($Value -is [bool]) { return -not $Value }
    if ($Value -is [string]) { return [string]::IsNullOrWhiteSpace($Value) }
    $items = @($Value | Where-Object { $null -ne $_ -and -not ($_ -is [string] -and [string]::IsNullOrWhiteSpace($_)) })
    return $items.Count -eq 0
}
function Assert-Peer($Peer, $Name, $ExpectedRole) {
    if ($null -eq $Peer) { throw "Peer $Name evidence missing." }
    if ($Peer.schema -ne 1) { throw "Peer $Name published an unexpected evidence schema." }
    if ($Peer.role -cne $ExpectedRole) { throw "Peer $Name published role '$($Peer.role)' instead of '$ExpectedRole'." }
    if ($Peer.issue -ne $issue -or $Peer.instanceId -cne $instance) { throw "Peer $Name identity does not match the ticket." }
    if ($Peer.measurement -cne 'Performance') { throw "Peer $Name was not a Performance measurement." }
    if (-not $Peer.validated -or -not $Peer.passed -or $Peer.harnessFailed) {
        throw "Peer $Name native checks failed, were not validated, or a harness failure was recorded."
    }
    if (-not $Peer.checks -or @($Peer.checks).Count -eq 0) { throw "Peer $Name published no native checks." }
    $failed = @($Peer.checks | Where-Object { $_.passed -ne $true })
    if ($failed.Count -ne 0) { throw "Peer $Name failed $($failed.Count) native check(s)." }
    if (-not (Test-EmptyEvidenceList $Peer.unobserved) -or -not (Test-EmptyEvidenceList $Peer.unobservedItems)) {
        throw "Peer $Name left required observations unobserved: $((@($Peer.unobservedItems)) -join '; ')"
    }
    if (-not (Test-EmptyEvidenceList $Peer.uncovered) -or -not (Test-EmptyEvidenceList $Peer.uncoveredItems)) {
        throw "Peer $Name reached no verdict for a required condition: $((@($Peer.uncoveredItems)) -join '; ')"
    }
    # FullSerializer writes a "$type" pseudo-property alongside the dictionary entries, so the raw
    # PSObject.Properties count is 5 for a valid four-group evidence object. Only the four semantic
    # groups count (and are visited); a '$'-prefixed key is serializer metadata, never a conclusion.
    $groups = @($Peer.conclusions.PSObject.Properties | Where-Object { $_.Name -notlike '$*' })
    if ($groups.Count -ne 4) { throw "Peer $Name published $($groups.Count) conclusion group(s) instead of the required four." }
    foreach ($expectedGroup in @($record.native_entry.groups)) {
        if (@($groups | Where-Object { $_.Name -ceq [string]$expectedGroup }).Count -ne 1) {
            throw "Peer $Name published no '$expectedGroup' conclusion group."
        }
    }
    foreach ($group in $groups) {
        if ($null -eq $group.Value) { throw "Peer $Name conclusion group '$($group.Name)' is null." }
        if (-not $group.Value.passed) { throw "Peer $Name conclusion group '$($group.Name)' did not pass." }
        if (@($group.Value.checks).Count -eq 0) { throw "Peer $Name conclusion group '$($group.Name)' has no checks." }
    }
    $attackRows = @($Peer.attacks)
    if ($null -eq $Peer.attacksCompleted -or [int]$Peer.attacksCompleted -ne $Attacks) {
        throw "Peer $Name completed $($Peer.attacksCompleted) attack(s) instead of the requested $Attacks."
    }
    if ($attackRows.Count -ne $Attacks) { throw "Peer $Name published $($attackRows.Count) attack row(s) instead of $Attacks." }
    $actorAttackRows = @{}
    $actorLastEnd = @{}
    $actorLastOrdinal = @{}
    $lastGlobalStart = [double]::NegativeInfinity
    $lastGlobalOrdinal = 0
    $worldIdTotal = 0
    $worldIdSet = New-Object 'System.Collections.Generic.HashSet[uint32]'
    for ($i = 0; $i -lt $attackRows.Count; $i++) {
        $attack = $attackRows[$i]
        if ($null -eq $attack.actorId) { throw "Peer $Name attack row $($i + 1) published no actorId." }
        $actor = [int]$attack.actorId
        if ($actor -lt 1 -or $actor -gt 2) { throw "Peer $Name attack row $($i + 1) carries actorId $actor outside the two admitted actors." }
        if ($null -ne $attack.ordinal) {
            if ([int]$attack.ordinal -le $lastGlobalOrdinal) { throw "Peer $Name attack ordinals are not strictly increasing." }
            $lastGlobalOrdinal = [int]$attack.ordinal
            if ($actorLastOrdinal.ContainsKey($actor) -and [int]$attack.ordinal -le [int]$actorLastOrdinal[$actor]) {
                throw "Peer $Name actor $actor ordinal is not increasing inside the actor."
            }
            $actorLastOrdinal[$actor] = [int]$attack.ordinal
        }
        if ($null -eq $attack.startSeconds -or $null -eq $attack.endSeconds) {
            throw "Peer $Name attack $($i + 1) published no absolute startSeconds/endSeconds."
        }
        if ([double]$attack.endSeconds -lt [double]$attack.startSeconds) {
            throw "Peer $Name attack $($i + 1) ends before it starts."
        }
        if ([double]$attack.startSeconds -lt $lastGlobalStart - 0.001) {
            throw "Peer $Name attack $($i + 1) starts before the previous attack start; global starts must be monotonic."
        }
        $lastGlobalStart = [double]$attack.startSeconds
        if ($actorLastEnd.ContainsKey($actor) -and [double]$attack.startSeconds -lt [double]$actorLastEnd[$actor] - 0.001) {
            throw "Peer $Name actor $actor attack $($i + 1) overlaps its own previous attack window."
        }
        $actorLastEnd[$actor] = [double]$attack.endSeconds
        if (-not $actorAttackRows.ContainsKey($actor)) { $actorAttackRows[$actor] = 0 }
        $actorAttackRows[$actor] = [int]$actorAttackRows[$actor] + 1
        $ids = @($attack.worldIds)
        if ($Peer.role -ceq 'A') {
            if ($ids.Count -ne 14) { throw "Peer $Name attack $($i + 1) published $($ids.Count) chain world ids instead of the 14 the original attack spawns." }
            foreach ($id in $ids) {
                if ([uint32]$id -eq 0) { throw "Peer $Name attack $($i + 1) published a zero chain world id." }
                $worldIdTotal++
                if (-not $worldIdSet.Add([uint32]$id)) { throw "Peer $Name published duplicate chain world id $id." }
            }
        }
    }
    if ($actorAttackRows.Count -ne 2) { throw "Peer $Name published $($actorAttackRows.Count) actor(s) instead of the admitted two." }
    foreach ($actor in @(1, 2)) {
        if (-not $actorAttackRows.ContainsKey($actor) -or [int]$actorAttackRows[$actor] -ne 10) {
            throw "Peer $Name actor $actor published $($actorAttackRows[$actor]) attack row(s) instead of 10."
        }
    }
    if ($LegacyArm) {
        # Legacy regression arm: the pre-M product may reproduce C P-T3's client-only stall and the
        # old client may still run the chain script locally.  Record the actual counts; do not fail
        # the run on them.  The only hard requirement is the completed attack count (checked above).
        $Peer | Add-Member -NotePropertyName legacyActualRootsSeen -NotePropertyValue ([int]$Peer.rootsSeen) -Force
        $Peer | Add-Member -NotePropertyName legacyActualRemoteReceived -NotePropertyValue $Peer.remoteReceived -Force
        $Peer | Add-Member -NotePropertyName legacyActualRemoteCreated -NotePropertyValue $Peer.remoteCreated -Force
        $Peer | Add-Member -NotePropertyName legacyActualRemoteUnbound -NotePropertyValue $Peer.remoteUnbound -Force
        $Peer | Add-Member -NotePropertyName legacyActualWorldIds -NotePropertyValue ([int]$worldIdSet.Count) -Force
    } elseif ($Peer.role -ceq 'A') {
        if ([int]$Peer.rootsSeen -ne 20) { throw "Peer $Name saw $($Peer.rootsSeen) original root execution(s) instead of 20." }
        if ($worldIdTotal -ne 280 -or $worldIdSet.Count -ne 280) {
            throw "Peer $Name published $worldIdTotal chain world id(s) ($($worldIdSet.Count) unique) instead of 280 non-zero ids."
        }
    } else {
        if ([int]$Peer.remoteReceived -ne 280) { throw "Peer $Name received $($Peer.remoteReceived) chain id(s) instead of 280." }
        if ($null -eq $Peer.remoteCreated -or [int]$Peer.remoteCreated -ne 280) {
            throw "Peer $Name created $($Peer.remoteCreated) remote chain projectile(s) instead of 280."
        }
        if ([int]$Peer.rootsSeen -ne 0) {
            throw "Peer $Name (client) ran $($Peer.rootsSeen) original root execution(s); the client must never run the chain script locally."
        }
        if ($null -eq $Peer.remoteCreated -or [int]$Peer.remoteCreated -ne [int]$Peer.remoteReceived) {
            throw "Peer $Name created $($Peer.remoteCreated) remote chain projectile(s) for $($Peer.remoteReceived) received id(s)."
        }
        if ($null -eq $Peer.remoteUnbound -or [int]$Peer.remoteUnbound -ne 0) {
            throw "Peer $Name left $($Peer.remoteUnbound) received chain id(s) unbound."
        }
    }
    if ([double]$attackRows[0].startSeconds -le 0) { throw "Peer $Name first attack start time is not a real clock reading." }
    # Host A's windows and phase2Start live on the same clock.  Client B receives the host manifest
    # phase2Start but reconstructs attack windows from its own receive clock, so comparing them is not
    # meaningful (the analyzer joins the two clocks by attack ordinal); record it for B instead.
    if ($Peer.role -ceq 'A' -and $null -ne $Peer.phase2StartSeconds -and [double]$Peer.phase2StartSeconds -gt [double]$attackRows[0].startSeconds) {
        throw "Peer $Name phase2StartSeconds is after the first attack start."
    }
    if ([double]$Peer.fixtureHealthMaximum -ne 20.0 -or $Peer.fixtureHealthAdjusted -ne $true -or
        $Peer.fixtureHealthRestored -ne $true -or [int]$Peer.fixtureHealthPlayers -lt 1) {
        throw "Peer $Name fixture health was not raised to 20, observed on a player and restored."
    }
    $observed = @($Peer.fixtureHealthObserved)
    if ($observed.Count -lt 1 -or @($observed | Where-Object { [double]$_ -ne 20.0 }).Count -ne 0) {
        throw "Peer $Name fixture health observed maximum is not 20 for every player."
    }
    # Host-static contract (frozen P1 design): host A stays still and may publish a zero-row movement
    # table; client B must publish movement samples inside the attack windows and none in the tail.
    $movementName = 'chaingunner-movement.tsv'
    if ($Peer.movementTable) { $movementName = [string]$Peer.movementTable }
    $movementPath = Join-Path $Peer.__Dir $movementName
    if (-not (Test-Path -LiteralPath $movementPath -PathType Leaf)) {
        if ($Peer.role -ceq 'B') { throw "Peer $Name live movement table '$movementName' missing." }
        $movementRows = @()
    } else {
        $movementRows = @(Import-Csv -LiteralPath $movementPath -Delimiter ([char]9) | Where-Object { $null -ne $_ })
    }
    if ($Peer.role -ceq 'B' -and $movementRows.Count -lt 1) { throw "Peer $Name live movement table has no data rows." }
    $movementAttackRows = 0
    $movementTailRows = 0
    $movementDistances = @()
    $lastAttackEnd = [double]$attackRows[$attackRows.Count - 1].endSeconds
    foreach ($movementRow in $movementRows) {
        if ([string]::IsNullOrEmpty([string]$movementRow.seconds)) { continue }
        $seconds = [double]$movementRow.seconds
        $speed = 0.0
        if ($movementRow.PSObject.Properties.Name -contains 'speed' -and -not [string]::IsNullOrEmpty([string]$movementRow.speed)) { $speed = [double]$movementRow.speed }
        $segment = ''
        if ($movementRow.PSObject.Properties.Name -contains 'segment') { $segment = [string]$movementRow.segment }
        $source = ''
        if ($movementRow.PSObject.Properties.Name -contains 'source') { $source = [string]$movementRow.source }
        $moving = ($segment -ceq 'move') -or ($speed -gt 0.05)
        if ($movementRow.PSObject.Properties.Name -contains 'distanceToAnchor' -and -not [string]::IsNullOrEmpty([string]$movementRow.distanceToAnchor)) {
            $movementDistances += [double]$movementRow.distanceToAnchor
        }
        $inAttack = $false
        foreach ($window in $attackRows) {
            if ($seconds -ge [double]$window.startSeconds -and $seconds -le [double]$window.endSeconds) { $inAttack = $true; break }
        }
        if ($inAttack) {
            if ($Peer.role -ceq 'B') {
                if ($moving) { $movementAttackRows++ }
            } elseif ($source -match 'pose|remote') {
                $movementAttackRows++
            }
        }
        if (-not $inAttack -and $seconds -gt $lastAttackEnd -and $segment -ceq 'move') { $movementTailRows++ }
    }
    if ($LegacyArm) {
        $Peer | Add-Member -NotePropertyName legacyActualMovementAttackRows -NotePropertyValue $movementAttackRows -Force
        $Peer | Add-Member -NotePropertyName legacyActualMovementTailRows -NotePropertyValue $movementTailRows -Force
    } elseif ($Peer.role -ceq 'B') {
        if ($movementAttackRows -lt 1) { throw "Peer $Name recorded no moving client sample inside the attack windows." }
        if ($movementTailRows -ne 0) { throw "Peer $Name kept moving after the last attack ended (tail moving rows=$movementTailRows)." }
    }
    $Peer | Add-Member -NotePropertyName movementAttackRows -NotePropertyValue $movementAttackRows -Force
    $Peer | Add-Member -NotePropertyName movementTailRows -NotePropertyValue $movementTailRows -Force
    $hostStatic = $null
    if ($null -ne $Peer.movement -and $null -ne $Peer.movement.hostStatic) { $hostStatic = [bool]$Peer.movement.hostStatic }
    $hostSamples = $null
    if ($null -ne $Peer.movement -and $null -ne $Peer.movement.hostSamples) { $hostSamples = [int]$Peer.movement.hostSamples }
    $Peer | Add-Member -NotePropertyName hostStatic -NotePropertyValue $hostStatic -Force
    $Peer | Add-Member -NotePropertyName hostSamples -NotePropertyValue $hostSamples -Force
    # Deterministic scene: the frozen arena must be the room this peer really measured in.
    if ($Peer.arenaRequested -ne $true -or $Peer.arenaIdentityOk -ne $true -or $Peer.arenaEntrance -ne $true) {
        throw "Peer $Name did not establish the deterministic fixture arena (requested=$($Peer.arenaRequested) identity=$($Peer.arenaIdentityOk) entrance=$($Peer.arenaEntrance))."
    }
    if ([string]::IsNullOrEmpty($Peer.arenaIdentity) -or [string]::IsNullOrEmpty($Peer.arenaLayoutHash)) {
        throw "Peer $Name published no arena identity/layout hash."
    }
    $primaryPath = Join-Path $Peer.__Dir 'frame-times.tsv'
    if (-not (Test-Path -LiteralPath $primaryPath -PathType Leaf)) { throw "Peer $Name primary frame table missing." }
    $primaryLines = @(Get-Content -LiteralPath $primaryPath)
    if ($primaryLines.Count -lt 2) { throw "Peer $Name primary frame table has no data rows." }
    $header = $primaryLines[0].Split([char]9)
    foreach ($column in @('seconds', 'deltaMs', 'frame', 'gc0', 'gc1', 'gc2')) {
        if ($column -notin $header) { throw "Peer $Name primary frame table misses the '$column' column." }
    }
    $primaryRows = $primaryLines.Count - 1
    $crossName = 'chaingunner-frames.tsv'
    if ($Peer.frameTable) { $crossName = [string]$Peer.frameTable }
    $crossPath = Join-Path $Peer.__Dir $crossName
    if (-not (Test-Path -LiteralPath $crossPath -PathType Leaf)) { throw "Peer $Name driver cross table '$crossName' missing." }
    $crossRows = @(Get-Content -LiteralPath $crossPath).Count - 1
    if ($crossRows -lt 1) { throw "Peer $Name driver cross table has no data rows." }
    if ($null -ne $Peer.frameRows -and [int]$Peer.frameRows -ne $crossRows) {
        throw "Peer $Name published frameRows=$($Peer.frameRows) but its cross table has $crossRows data rows."
    }
    if ($null -eq $Peer.frameDrops -or [int]$Peer.frameDrops -ne 0) {
        throw "Peer $Name recorded frameDrops=$($Peer.frameDrops); the bounded frame buffer must not overflow."
    }
    # Minimal receive/create/defer observer: required by the ticket's open question, never silently
    # absent.  The three core points must be installed; the defer point (NoteCreateDeferred) is the
    # one optional point and its absence is allowed only when the evidence says the defer count is
    # unavailable, which the receipt records.
    if ($Peer.createObserverInstalled -ne $true) {
        throw "Peer $Name did not install the receive/create/defer observer: $($Peer.createObserverFailure)"
    }
    $points = @($Peer.createObserverPoints)
    if ($points.Count -lt 4) { throw "Peer $Name published $($points.Count) observer point(s) instead of the required four." }
    foreach ($point in $points) {
        if ($point.installed -eq $true) { continue }
        $optional = ($point.name -match 'defer') -and ($Peer.createObserverDeferCountAvailable -eq $false)
        if (-not $optional) { throw "Peer $Name observer point '$($point.name)' is not installed: $($point.reason)" }
    }
    $createFramesName = 'chaingunner-create-frames.tsv'
    if ($Peer.createObserverFrameTable) { $createFramesName = [string]$Peer.createObserverFrameTable }
    $createFramesPath = Join-Path $Peer.__Dir $createFramesName
    if (-not (Test-Path -LiteralPath $createFramesPath -PathType Leaf)) { throw "Peer $Name observer frame table '$createFramesName' missing." }
    $createFrameRows = @(Get-Content -LiteralPath $createFramesPath).Count - 1
    if ($createFrameRows -lt 1) { throw "Peer $Name observer frame table has no data rows." }
    if ($null -ne $Peer.createObserverFrameRows -and [int]$Peer.createObserverFrameRows -ne $createFrameRows) {
        throw "Peer $Name published createObserverFrameRows=$($Peer.createObserverFrameRows) but its table has $createFrameRows data rows."
    }
    if ($null -eq $Peer.createObserverFrameDrops -or [int]$Peer.createObserverFrameDrops -ne 0) {
        throw "Peer $Name recorded createObserverFrameDrops=$($Peer.createObserverFrameDrops); the bounded observer buffer must not overflow."
    }
    $createEventsName = 'chaingunner-create-events.tsv'
    if ($Peer.createObserverEventTable) { $createEventsName = [string]$Peer.createObserverEventTable }
    $createEventsPath = Join-Path $Peer.__Dir $createEventsName
    if (-not (Test-Path -LiteralPath $createEventsPath -PathType Leaf)) { throw "Peer $Name observer event table '$createEventsName' missing." }
    $createEventRows = @(Get-Content -LiteralPath $createEventsPath).Count - 1
    if ($createEventRows -lt 1) { throw "Peer $Name observer event table has no data rows." }
    if ($null -ne $Peer.createObserverEventRows -and [int]$Peer.createObserverEventRows -ne $createEventRows) {
        throw "Peer $Name published createObserverEventRows=$($Peer.createObserverEventRows) but its table has $createEventRows data rows."
    }
    if ($null -eq $Peer.createObserverEventDrops -or [int]$Peer.createObserverEventDrops -ne 0) {
        throw "Peer $Name recorded createObserverEventDrops=$($Peer.createObserverEventDrops); the bounded observer buffer must not overflow."
    }
    $Peer | Add-Member -NotePropertyName primaryFrameRows -NotePropertyValue $primaryRows -Force
    $Peer | Add-Member -NotePropertyName crossFrameRows -NotePropertyValue $crossRows -Force
    $Peer | Add-Member -NotePropertyName observerFrameRows -NotePropertyValue $createFrameRows -Force
    $Peer | Add-Member -NotePropertyName observerEventRows -NotePropertyValue $createEventRows -Force
    return $Peer
}
try {
    $arguments = @(
        '-NoProfile', '-File', $runnerPath,
        '-LaunchGame', '-UserAuthorizedLive', '-SaveProtectionWaived', '-ProductPath', $ProductPath,
        '-ProjectileInstance', $instance, '-ProjectileInstanceArena',
        '-ProjectileSeconds', $Seconds, '-ProjectileCount', $Attacks,
        '-ProjectileObservation', 'Performance', '-ProjectileActors', 2, '-ProjectilePerActorAttacks', 10,
        '-ProjectileStaggerSeconds', 2.2, '-ProjectileClientMove', '-ProjectileFrameRate', 60,
        '-OutputDirectory', $nativeRun, '-RoleCount', 2, '-TimeoutSeconds', $TimeoutSeconds
    )
    $env:ETGM_FIXTURE_HEALTH = '100'
    $env:ETGM_FIXTURE_HEALTH_NO_REFILL = '1'
    $receipt.fixtureHealth.processEnvironment = $env:ETGM_FIXTURE_HEALTH
    try {
        & $pwsh @arguments 2>&1 | Tee-Object -FilePath (Join-Path $Out 'runner.log')
        $receipt.childExit = $LASTEXITCODE
    } finally {
        Remove-Item Env:\ETGM_FIXTURE_HEALTH -ErrorAction SilentlyContinue
        Remove-Item Env:\ETGM_FIXTURE_HEALTH_NO_REFILL -ErrorAction SilentlyContinue
    }
    if ($LASTEXITCODE -ne 0) { throw "Native runner exited $LASTEXITCODE; inspect the original runner.log." }
    if (-not (Test-Path -LiteralPath (Join-Path $nativeRun 'result.json') -PathType Leaf)) { throw 'Native runner wrote no result.json.' }
    $native = Get-Content -LiteralPath (Join-Path $nativeRun 'result.json') -Raw | ConvertFrom-Json
    if ($native.status -cne 'PASS' -or $native.projectileInstance -cne $instance -or
        $native.projectileInstanceIssue -ne $issue -or [bool]$native.projectileInstanceArena -ne $true) {
        throw 'Native runner receipt does not describe this admitted instance/arena launch.'
    }
    if ([int]$native.projectileInstanceActors -ne 2 -or [int]$native.projectileInstancePerActorAttacks -ne 10 -or
        [double]$native.projectileInstanceStaggerSeconds -ne 2.2 -or [bool]$native.projectileInstanceClientMove -ne $true) {
        throw 'Native runner receipt does not carry the admitted actors/per-actor/stagger/client-move values.'
    }
# `projectileInstanceCaseSha256` 自 7a9556e0（取消当前测试哈希校验）起在 runner 里恒为 $null，
# 拿它比任何真实哈希都恒为假，原生一跑成功就必然抛。按同一口径去掉这条断言，
# 保留用例文件与候选 DLL 的真实前后一致性检查。
    if ((Get-FileHash -LiteralPath $recordPath).Hash -cne $recordHash -or
        (Get-FileHash -LiteralPath $ProductPath).Hash -cne $productHash) { throw 'Frozen input changed during the run.' }
    if ($native.productHash -cne $productHash) { throw 'Native runner compiled against a different product.' }
    # The run's own frozen source list must name the driver and the instance record this wrapper bound.
    $sourceHashesPath = Join-Path $nativeRun 'source-hashes.json'
    if (-not (Test-Path -LiteralPath $sourceHashesPath -PathType Leaf)) { throw 'Native runner wrote no source-hashes.json.' }
    $sourceHashes = Get-Content -LiteralPath $sourceHashesPath -Raw | ConvertFrom-Json
    foreach ($frozen in @('run_real_play_probe.ps1', 'RealPlayProbe.cs', 'RealPlayProjectileInstanceArena.cs', 'RealPlayChainGunnerInstance.cs', 'projectile-instance.json')) {
        if ([string]::IsNullOrEmpty([string]$sourceHashes.$frozen)) { throw "Native run did not freeze $frozen in its source list." }
    }
    if ([string]$sourceHashes.'projectile-instance.json' -cne $recordHash) { throw 'Native run froze a different instance record.' }
    $driverPath = Join-Path $PSScriptRoot '../Gameplay/RealPlayChainGunnerInstance.cs'
    if ([string]$sourceHashes.'RealPlayChainGunnerInstance.cs' -cne (Get-FileHash -LiteralPath $driverPath).Hash) {
        throw 'The driver changed after the native run froze it.'
    }
    if ([string]$sourceHashes.'run_real_play_probe.ps1' -cne $receipt.runnerSha256 -or
        [string]$sourceHashes.'RealPlayProbe.cs' -cne (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot '../../probes/RealPlayProbe.cs')).Hash -or
        [string]$sourceHashes.'RealPlayProjectileInstanceArena.cs' -cne (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot '../Gameplay/RealPlayProjectileInstanceArena.cs')).Hash) {
        throw 'A probe host source changed after the native run froze it.'
    }
    $receipt.probeSources = @{
        sourceHashesSha256 = (Get-FileHash -LiteralPath $sourceHashesPath).Hash
        driverSha256 = [string]$sourceHashes.'RealPlayChainGunnerInstance.cs'
        instanceRecordFrozenSha256 = [string]$sourceHashes.'projectile-instance.json'
        probeHostSha256 = [string]$sourceHashes.'RealPlayProbe.cs'
        arenaSha256 = [string]$sourceHashes.'RealPlayProjectileInstanceArena.cs'
    }
    $a = Get-Content -LiteralPath (Join-Path $nativeRun 'A\projectile-instance.json') -Raw | ConvertFrom-Json
    $b = Get-Content -LiteralPath (Join-Path $nativeRun 'B\projectile-instance.json') -Raw | ConvertFrom-Json
    $a | Add-Member -NotePropertyName __Dir -NotePropertyValue (Join-Path $nativeRun 'A') -Force
    $b | Add-Member -NotePropertyName __Dir -NotePropertyValue (Join-Path $nativeRun 'B') -Force
    $a = Assert-Peer $a 'A' 'A'
    $b = Assert-Peer $b 'B' 'B'
    if ([int]$a.attacksCompleted -ne [int]$b.attacksCompleted) { throw 'The two peers disagree on the completed attack count.' }
    if ([int]$a.fixtureHealthMaximum -ne [int]$b.fixtureHealthMaximum) { throw 'The two peers measured different fixture health.' }
    if ([string]$a.arenaLayoutHash -cne [string]$b.arenaLayoutHash -or
        [string]$a.arenaIdentity -cne [string]$b.arenaIdentity -or
        [int]$a.arenaRoomIndex -ne [int]$b.arenaRoomIndex) { throw 'The two peers measured different fixture arenas.' }
    $analysisDir = Join-Path $Out 'analysis'
    & $python '-X' 'utf8' '-B' $analyzerPath '--run' $nativeRun '--peers' 'A,B' '--out' $analysisDir | Tee-Object -FilePath (Join-Path $Out 'analysis.log')
    if ($LASTEXITCODE -ne 0) { throw "Frame analyzer exited $LASTEXITCODE." }
    $analysisPath = Join-Path $analysisDir 'chaingunner-analysis.json'
    if (-not (Test-Path -LiteralPath $analysisPath -PathType Leaf)) { throw 'Frame analyzer wrote no JSON report.' }
    $analysis = Get-Content -LiteralPath $analysisPath -Raw | ConvertFrom-Json
    if ($analysis.phaseRuleVersion -cne $phaseRuleVersion -or $analysis.primarySource -cne 'frame-times.tsv' -or
        $analysis.crossSource -cne 'chaingunner-frames.tsv') { throw 'Frame analyzer did not use the frozen measurement rule.' }
    if (@($analysis.peers).Count -ne 2) { throw 'Frame analyzer did not report both peers.' }
    if ($analysis.liveRuleVersion -cne $liveRuleVersion) { throw 'Frame analyzer did not report the live rule version.' }
    $analysisLive = $analysis.live
    if ($null -eq $analysisLive -or $null -eq $analysisLive.movementAlignment) { throw 'Frame analyzer did not report the live movement alignment.' }
    # Host-static contract: with no host remote-pose samples the analyzer cannot align a host-follow
    # distance.  That is expected and is recorded, not treated as a harness failure; the client-path
    # movement checks below are the frozen live requirements.
    if ($analysisLive.movementAlignment.available -ne $true) {
        $receipt.analysisHostFollow = @{ available = $false; reason = $analysisLive.movementAlignment.reason }
    } else {
        $receipt.analysisHostFollow = @{ available = $true; worstDistance = $analysisLive.movementAlignment.worstDistance
            matchedSamples = $analysisLive.movementAlignment.matchedSamples }
    }
    foreach ($peerName in @('A', 'B')) {
        $result = @($analysis.peers | Where-Object { $_.peer -ceq $peerName })
        if ($result.Count -ne 1) { throw "Frame analyzer reported no peer $peerName result." }
        $result = $result[0]
        $windowTotal = 0
        foreach ($window in @('prep_load', 'first_attack', 'repeat_attacks', 'tail', 'between_attacks')) {
            $value = $result.primary.windows.$window
            if ($null -eq $value) { throw "Frame analyzer peer $peerName published no '$window' window." }
            $windowTotal += [int]$value.frames
        }
        if ($windowTotal -ne [int]$result.primary.rows) { throw "Frame analyzer peer $peerName windows do not cover every primary row." }
        if (-not $result.cross.available) { throw "Frame analyzer peer $peerName could not join the driver cross table." }
        $peerEvidence = $a
        if ($peerName -ceq 'B') { $peerEvidence = $b }
        if ([int]$result.primary.rows -ne [int]$peerEvidence.primaryFrameRows) {
            throw "Frame analyzer peer $peerName primary row count differs from the wrapper's own count."
        }
        if ([int]$result.cross.matchedFrames -lt 1 -or [int]$result.cross.framesOverTolerance -ne 0) {
            throw "Frame analyzer peer $peerName frame-boundary cross check failed."
        }
        if ([int]$result.frameDropsEvidence -ne 0) { throw "Frame analyzer peer $peerName crossed frameDrops other than 0." }
        $live = $result.live
        if ($null -eq $live) { throw "Frame analyzer peer $peerName published no live block." }
        if (@($live.actors).Count -ne 2) { throw "Frame analyzer peer $peerName published $((@($live.actors)).Count) actor(s) instead of 2." }
        foreach ($actor in @($live.actors)) {
            if ([int]$actor.attacksSeen -ne 10) { throw "Frame analyzer peer $peerName actor $($actor.actorId) saw $($actor.attacksSeen) attack window(s) instead of 10." }
            if ([int]$actor.worldIds -ne 140) { throw "Frame analyzer peer $peerName actor $($actor.actorId) published $($actor.worldIds) world id(s) instead of 140." }
        }
        $movement = $live.movement
        if ($peerName -ceq 'B') {
            if ($movement.available -ne $true) { throw "Frame analyzer peer $peerName live movement table unavailable: $($movement.reason)" }
            if ([int]$movement.rows -lt 1 -or [int]$movement.movingRows -lt 1) { throw "Frame analyzer peer $peerName live movement table has no moving samples." }
        } elseif ($movement.available -eq $true) {
            # host-static: record the actual row/moving counts, never require host pose rows.
            $receipt.analysisHostMovement = @{ rows = [int]$movement.rows; movingRows = [int]$movement.movingRows }
        } else {
            $receipt.analysisHostMovement = @{ available = $false; reason = $movement.reason }
        }
        $separation = $live.attackWindowSlowFrames
        foreach ($key in @('over100Ms', 'over150Ms', 'over250Ms')) {
            $item = $separation.$key
            if ($null -eq $item) { throw "Frame analyzer peer $peerName published no $key slow-frame separation." }
            if ([int]$item.total -ne ([int]$item.gc + [int]$item.nonGc)) { throw "Frame analyzer peer $peerName $key total does not equal gc+nonGc." }
            if ($null -eq $item.nonGcFrames) { throw "Frame analyzer peer $peerName $key published no non-GC frame list." }
        }
        if ($null -eq $live.gcFrames) { throw "Frame analyzer peer $peerName published no GC frame list." }
        $repro = $live.reproductionCriteria
        if ($null -eq $repro -or $repro.criteriaVersion -cne '238-chain-gunner-live-repro-v1') {
            throw "Frame analyzer peer $peerName published no reproduction-criteria block."
        }
        if ($null -eq $repro.clusters -or $null -eq $repro.slowThresholdsMs) {
            throw "Frame analyzer peer $peerName reproduction block misses clusters/thresholds."
        }
        if ($null -eq $live.oldBugResidual) { throw "Frame analyzer peer $peerName published no old-bug residual markers." }
    }
    $diagnosis = $analysisLive.reproductionDiagnosis
    if ($null -eq $diagnosis -or $null -eq $diagnosis.hostHasSameShape) {
        throw 'Frame analyzer did not publish the cross-peer reproduction diagnosis.'
    }
    $receipt.analysis = @{
        path = $analysisPath; sha256 = (Get-FileHash -LiteralPath $analysisPath).Hash
        phaseRuleVersion = $analysis.phaseRuleVersion; liveRuleVersion = $analysis.liveRuleVersion
        movementAlignment = $analysisLive.movementAlignment
        reproductionDiagnosis = $analysisLive.reproductionDiagnosis
        peers = @(
            foreach ($result in @($analysis.peers)) {
                [ordered]@{
                    peer = $result.peer; attacksCompleted = $result.attacksCompleted
                    primaryRows = $result.primary.rows
                    crossRows = $result.cross.rows; crossMatchedFrames = $result.cross.matchedFrames
                    crossMaxAbsMsDiff = $result.cross.maxAbsMsDiff
                    frameDrops = $result.frameDropsEvidence
                    windows = $result.primary.windows; longFrames = $result.longFrames
                    live = @{
                        actors = @($result.live.actors); movement = $result.live.movement
                        attackWindowSlowFrames = $result.live.attackWindowSlowFrames
                        gcFrames = @($result.live.gcFrames).Count; overlapFrames = $result.live.overlapFrames
                        reproductionCriteria = $result.live.reproductionCriteria
                        oldBugResidual = $result.live.oldBugResidual
                    }
                }
            }
        )
    }
    $receipt.observer = @(
        foreach ($peer in @($a, $b)) {
            [ordered]@{
                role = $peer.role; installed = $peer.createObserverInstalled
                points = @($peer.createObserverPoints)
                deferCountAvailable = $peer.createObserverDeferCountAvailable
                failure = $peer.createObserverFailure
                frameTable = $peer.createObserverFrameTable; frameRows = [int]$peer.observerFrameRows
                frameDrops = [int]$peer.createObserverFrameDrops
                eventTable = $peer.createObserverEventTable; eventRows = [int]$peer.observerEventRows
                eventDrops = [int]$peer.createObserverEventDrops
                overhead = $peer.createObserverOverhead
            }
        }
    )
    $receipt.arena = @{
        identity = $a.arenaIdentity; layoutHash = $a.arenaLayoutHash
        roomIndex = $a.arenaRoomIndex; prototypeIndex = $a.arenaPrototypeIndex
        requested = $a.arenaRequested; identityOk = $a.arenaIdentityOk; entrance = $a.arenaEntrance
    }
    if ($LegacyArm) {
        $receipt.legacyEvidence = @(
            foreach ($peer in @($a, $b)) {
                [ordered]@{
                    role = $peer.role
                    rootsSeen = $peer.legacyActualRootsSeen
                    remoteReceived = $peer.legacyActualRemoteReceived
                    remoteCreated = $peer.legacyActualRemoteCreated
                    remoteUnbound = $peer.legacyActualRemoteUnbound
                    worldIds = $peer.legacyActualWorldIds
                    movementAttackRows = $peer.legacyActualMovementAttackRows
                    movementTailRows = $peer.legacyActualMovementTailRows
                }
            }
        )
    }
    $receipt.peerSummaries = @($a, $b)
    $receipt.status = if ($LegacyArm) { 'NATIVE_OBSERVED_LEGACY_ARM_REVIEW_REQUIRED' } else { 'NATIVE_OBSERVED_REVIEW_REQUIRED' }
} catch {
    $receipt.status = 'FAIL_NATIVE'
    $receipt.error = $_.Exception.ToString()
    throw
} finally {
    $audit = Get-ProbeSaveAudit -Directory $formal -Before $before
    $audit | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'save-after-audit.json') -Encoding utf8NoBOM
    $receipt.saveAudit = $audit; $receipt.backup = $backup
    $receipt.backupBytes = [long]((Get-ChildItem -LiteralPath $backup -Recurse -File | Measure-Object Length -Sum).Sum)
    $receipt.remainingGamePids = @(Get-Process -Name EtG -ErrorAction SilentlyContinue | ForEach-Object Id)
    $receipt.completedAt = (Get-Date).ToString('o')
    $receipt | ConvertTo-Json -Depth 24 | Set-Content -LiteralPath (Join-Path $Out 'case-result.json') -Encoding utf8NoBOM
}
$receipt | ConvertTo-Json -Depth 24
