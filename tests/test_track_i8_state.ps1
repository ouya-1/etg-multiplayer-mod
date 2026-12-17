#requires -Version 7.0
# In-memory C# 5 syntax and field ownership. No game assemblies or build output.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
. (Join-Path $root 'tools/test_input_index.ps1')
$before = 86,27,24,10,7,31,21,18,7
$names='World PitSweep KickableKickAudio Kickable InteractableInfo AuthoredAudioPlayerImpactRuntime CompatWorldPointVfx EnemyExplosionVisuals ProjectileDestroyAudio'.Split(' ')
$files=0..8|%{"src/$(if($_ -lt 5){'World'}else{'Presentation'})/EtgMultiplayer$($names[$_]).cs"}
$classes=@('WorldCacheState','PitSweepState','KickAudioState','KickableState','InteractableInfoState','PlayerImpactRuntimeState','CompatWorldPointVfxState','EnemyExplosionVisualsState','ProjectileDestroyAudioState')
$owners=@('worldCache','pitSweep','kickAudio','kickableState','interactableInfo','impactRuntime','pointVfx','explosionState','destroyAudio')
$specs=@(
    'enemyCacheMaintainAt enemyCacheLogAt lastEnemyCacheLogTotal scratchGraceIds staleReplicaLogs terminalDescriptorReplies terminalDescriptorRejects terminalReserveRefusals deadEnemyGuidEvictions enemyRecoveryIds catalogRequestTimer catalogBroadcastPending catalogBroadcastCursor catalogBroadcastChunks catalogBroadcastDeferred catalogBroadcastSkipped catalogRequestsSent catalogInstalls terminalDescriptorCatalogMisses catalogRequestReason'
    'cfgPitGuardMode sweepRoundRobinCursor floorLootSummaryDirty cachedHasHighValueLoot cachedHighValueLootCount hostPitGuard remotePitfallConfirmUntil remotePitfallConfirmScene pitFlightLastHoverAt localClaimedPickupNetIds sweepTextBuilder pitBfsQueue pitBfsVisited clientPitSweepWindowActive clientPitSweepWindowUntil'
    'kickableKickAudioEpoch kickableKickAudioSession kickableKickAudioFloor kickableKickAudioNextSeq kickableKickAudioCaptured kickableKickAudioQueueFull kickableKickAudioNoBinding kickableKickAudioSent kickableKickAudioSendAttempts kickableKickAudioBuffered kickableKickAudioSendFailed kickableKickAudioReceived kickableKickAudioReplayed kickableKickAudioRejected kickableKickAudioDuplicate kickableKickAudioMissingEmitter kickableKickAudioReplayFailed kickableKickAudioLogLines kickableKickAudioEmitterCursor'
    'kickableSnapshotList kickableClock kickableCursor kickableResendAt kickableResendCursor kickableSequence requestedKickable requestedKickerPosition'
    'interactableInfoLastId interactableInfoLastState interactableInfoLastEnglish interactableInfoTitle interactableInfoCategory interactableInfoSummary interactableInfoScanAt'
    'playerImpactSlots playerImpactEmitterCursor playerImpactEmittersAttempted playerImpactRuntimeKnown playerImpactRuntimeActive playerImpactRuntimeWire playerImpactRuntimeEpoch playerImpactRuntimeFloor playerImpactRuntimeSlot playerImpactDiagnosticAt playerImpactBytes playerImpactSendNotConnected playerImpactSendWouldBlock playerImpactRecvRejected playerImpactRecvCapacity playerImpactFrameDrops playerImpactPlayTicks playerImpactPlayFailures playerImpactEmitterPoolExhausted'
    'compatWorldPointVfxQueue compatWorldPointVfxSendScratch compatWorldPointVfxRecvScratch compatWorldPointVfxDedup compatWorldPointVfxQueueHead compatWorldPointVfxQueueCount compatWorldPointVfxNextSeq compatWorldPointVfxDefaultRegistered compatWorldPointVfxCaptured compatWorldPointVfxSuppressed compatWorldPointVfxUnregistered compatWorldPointVfxQueueFull compatWorldPointVfxSent compatWorldPointVfxSendFailed compatWorldPointVfxSendNotConnected compatWorldPointVfxReceived compatWorldPointVfxReplayed compatWorldPointVfxRejected compatWorldPointVfxOwnSlot compatWorldPointVfxDuplicate compatWorldPointVfxReplayFailures'
    'explosionSends explosionReplay pendingExplosionVisuals explosionPrefabSafety explosionPulseAt explosionDiagAt explosionReceived explosionRendered explosionExpired explosionResourceMissing explosionSendOverflow explosionSoundPlayed explosionSoundSkipped explosionSoundTicks explosionSoundTicksMax'
    'projectileDestroyAudioSeen projectileDestroyAudioEmitters projectileDestroyAudioReceiverLimiter projectileDestroyAudioReplayed projectileDestroyAudioDuplicates projectileDestroyAudioReplayFailed projectileDestroyAudioReceiveThrottled'
)

$paths = @($files | ForEach-Object { Join-Path $root $_ })
$index = New-TestInputIndex -SourceFiles $paths
$ct = [Threading.CancellationToken]::None
$after = 0
$moved = 0
for ($i = 0; $i -lt $paths.Count; $i++) {
    $name = $names[$i]
    $class = $classes[$i]
    $owner = $owners[$i]
    $expected = $specs[$i].Split(' ')
    $tree = $index.Compilation.SyntaxTrees[$i]
    $node = $tree.GetCompilationUnitRoot($ct)
    $plugin = @($node.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    if ($plugin.Count -ne 1) { throw "$name plugin declaration" }
    $fields = @($plugin[0].Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Modifiers.ToString() -notmatch '\b(static|const)\b'
    })
    $direct = @($fields.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText })
    $state = @($plugin[0].Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq $class -and $_.Modifiers.ToString() -ceq 'private sealed'
    })
    $declaration = "private readonly $class $owner = new $class();"
    if ($state.Count -ne 1 -or @($fields | Where-Object { $_.ToString() -ceq $declaration }).Count -ne 1) {
        throw "$name state or holder missing"
    }
    $inner = @($state[0].Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Modifiers.ToString() -notmatch '\b(static|const)\b'
    })
    $actual = @($inner.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText })
    # N4 extracted a second independent holder. Reconstruct the direct I8 count only.
    if ($name -ceq 'PitSweep') {
        $n4 = @($plugin[0].Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'PitSweepTransactionState'
        })
        if ($n4.Count -ne 1 -or $direct.Count -ne 2 -or $direct -cnotcontains 'pitSweepTransaction') {
            throw 'PitSweep N4 holder'
        }
        $n4Fields = @($n4[0].Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $_.Modifiers.ToString() -notmatch '\b(static|const)\b'
        })
        $prior = @($n4Fields.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText })
        if ($prior.Count -ne 12) { throw 'PitSweep N4 field count' }
        $direct = @($direct | Where-Object { $_ -cne 'pitSweepTransaction' }) + $prior
    }
    if (($actual -join ' ') -cne $specs[$i] -or $direct.Count -ne ($before[$i] - $expected.Count + 1)) {
        throw "$name wrong fields or order: $actual / $($direct.Count) direct"
    }
    foreach ($field in $expected) {
        if ($direct -ccontains $field) { throw "$name still owns $field" }
    }
    foreach ($token in $node.DescendantTokens()) {
        if ($expected -cnotcontains $token.ValueText -or $state[0].Span.Contains($token.Span)) { continue }
        if (!$token.Parent.Parent.ToString().EndsWith("$owner.$($token.ValueText)", [StringComparison]::Ordinal)) {
            throw "$name unqualified reference: $token"
        }
    }
    if ($name -eq 'Kickable') {
        # Same slice as test_kickable_deregister_idempotent.ps1:23.
        $slice = [regex]::Match($node.ToString(), '(?ms)^        private const int KickableCapacity.*?^        private int requestedKickSlot;')
        if (!$slice.Success -or !$slice.Value.Contains($state[0].ToString()) -or
            !$slice.Value.Contains($declaration) -or $direct -cnotcontains 'kickableSnapshots') {
            throw 'Kickable legacy slice incomplete'
        }
    }
    $after += $direct.Count
    $moved += $actual.Count
    "$name $($before[$i]) -> $($direct.Count), moved $($actual.Count)"
}
if ($after -ne 109 -or $moved -ne 131) { throw 'I8 totals' }
"TRACK_I8_STATE_PASS C#5 files=9 moved=$moved holders=9 direct=231->$after delta=-122"
