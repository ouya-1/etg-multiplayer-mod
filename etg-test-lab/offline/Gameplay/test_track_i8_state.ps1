#requires -Version 7.0
# In-memory C# 5 syntax and field ownership. No game assemblies or build output.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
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
$after = $physicalAfter = 0
$moved = 0
for ($i = 0; $i -lt $paths.Count; $i++) {
    $name = $names[$i]
    $class = $classes[$i]
    $owner = $owners[$i]
    $expected = $specs[$i].Split(' ')
    $tree = $index.Compilation.SyntaxTrees[$i]
    $node = $tree.GetCompilationUnitRoot($ct)
    if ($name -ceq 'InteractableInfo') {
        # W10-04 promoted the state box itself. Follow the actual readonly panel
        # holder and resolve every old field reference to its private domain field.
        $types = @($node.Members[0].Members)
        if ($types.Count -ne 1 -or $types[0].Identifier.ValueText -cne $name -or
            $types[0].Modifiers.ToString() -cne 'internal sealed') { throw "$name domain ownership" }
        $storage = @($types[0].Members.Where({$_.Kind().ToString() -ceq 'FieldDeclaration' -and $_.Modifiers.ToString() -notmatch '\b(static|const)\b'}))
        $actual = @($storage.Declaration.Variables.Identifier.ValueText)
        if (($actual -join ' ') -cne $specs[$i] -or @($storage.Where({$_.Modifiers.ToString() -cne 'private'})).Count) { throw "$name storage or order" }
        $model = $index.Compilation.GetSemanticModel($tree)
        foreach ($id in $node.DescendantNodes().Where({$_.Kind().ToString() -ceq 'IdentifierName' -and $_.Identifier.ValueText -cin $expected})) {
            $symbol = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$id,$ct).Symbol
            if (!$symbol -or $symbol.Kind.ToString() -cne 'Field' -or $symbol.IsStatic -or $symbol.ContainingType.Name -cne $name -or
                ($id.Parent.Kind().ToString() -ceq 'SimpleMemberAccessExpression' -and $id.Parent.Expression.ToString() -cne 'this')) {
                throw "$name non-owner reference: $id"
            }
        }
        $panelFile = Join-Path $root 'src/Gameplay/ItemsAndOther/UI/EtgMultiplayerDropInfoPanel.cs'
        $panel = (New-TestInputIndex -SourceFiles @($panelFile)).Compilation.SyntaxTrees[0].GetRoot().Members[0].Members.Where({$_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'})
        $holders = @($panel.Members.Where({$_.ToString() -ceq "private readonly $name $owner = new $name();"}))
        if ($panel.Count -ne 1 -or $holders.Count -ne ($before[$i] - $expected.Count + 1) -or
            @($panel[0].DescendantTokens().Where({$_.ValueText -cin $expected})).Count) { throw "$name panel holder / leaked state" }
        $physicalAfter += $holders.Count
        $after += $holders.Count
        $moved += $actual.Count
        "$name $($before[$i]) -> $($holders.Count), moved $($actual.Count)"
        continue
    }
    # The W7 and W9 audio/visual owners keep their actual CLR boxes on the plugin.
    # Also audit the extracted domain's references; it cannot carry a plugin partial.
    $domain = $null
    $visibility = 'private sealed'
    $hostFile = switch ($name) {
        'EnemyExplosionVisuals' { 'src/Gameplay/ItemsAndOther/Environment/EtgMultiplayerNativeExplosionCapture.cs' }
        'ProjectileDestroyAudio' { 'src/Gameplay/Combat/EtgMultiplayerProjectiles.cs' }
    }
    if ($hostFile) {
        $domain = $node
        $mod = if ($name -ceq 'ProjectileDestroyAudio') {'internal static'} else {'internal sealed'}
        $defs = @($domain.Members[0].Members.Where({$_.Identifier.ValueText -ceq $name -and $_.Modifiers.ToString() -ceq $mod}))
        if ($defs.Count -ne 1 -or @($domain.DescendantNodes().Where({$_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $_.Kind().ToString() -ceq 'ClassDeclaration'})).Count) { throw "$name domain ownership" }
        $tree = (New-TestInputIndex -SourceFiles @((Join-Path $root $hostFile))).Compilation.SyntaxTrees[0]
        $node = $tree.GetCompilationUnitRoot($ct)
        $visibility = 'internal sealed'
    }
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
    if ($hostFile) {
        # Validate all co-located fields before attributing this track's share.
        $others = if ($name -ceq 'ProjectileDestroyAudio') {
            'projectilesState'
            # This partial also hosts W10's independently transferred pooling owner.
            # Exclude it from I8 only when the sealed domain and its real holder agree.
            $poolFile = Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerProjectilePooling.cs'
            $pool = @((New-TestInputIndex -SourceFiles @($poolFile)).Compilation.SyntaxTrees[0].GetRoot().Members[0].Members)
            if ($pool.Count -ne 1) { throw 'Projectile pooling domain count' }
            if ($pool[0].Identifier.ValueText -ceq 'ProjectilePooling' -and $pool[0].Modifiers.ToString() -ceq 'internal sealed') {
                if (@($fields.Where({$_.ToString() -ceq 'private readonly ProjectilePooling projectilePooling = new ProjectilePooling();'})).Count -ne 1) {
                    throw 'Projectile pooling transferred holder'
                }
                'projectilePooling'
            } elseif ($pool[0].Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or $pool[0].Modifiers.ToString() -cne 'public partial') {
                throw 'Unexpected projectile pooling domain'
            }
        } else {
            'nativeExplosionLifetime explosionSequence explosionObserved explosionWarningsObserved explosionObservationErrors explosionTriggers explosionChains'.Split(' ')
        }
        $here = if ($name -ceq 'ProjectileDestroyAudio') { @('destroyAudio') } else {
            'explosionState explosionViews explosionViewIdsScratch explosionSoundErrors enemyExplosionVisuals'.Split(' ')
        }
        if (Compare-Object (@($others) + @($here)) $direct -CaseSensitive) { throw "$name co-located fields: $direct" }
        $direct = @($direct | Where-Object {$_ -cnotin $others})
    }
    $physicalAfter += $direct.Count
    if ($name -ceq 'EnemyExplosionVisuals') { $direct = @($direct | Where-Object {$_ -cne 'enemyExplosionVisuals'}) }
    $state = @($plugin[0].Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq $class -and $_.Modifiers.ToString() -ceq $visibility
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
    # P2 handed retained fields to dedicated owners; expand the actual private
    # declarations for this historical I8 count, never the migrated I8 list.
    $delegates = [Collections.Generic.List[object]]::new()
    if ($null -ne $domain) { $delegates.Add($domain) }
    $plans = @(switch ($name) {
        'World' {
            ,@('enemyReplicaRecovery','EnemyReplicaRecoveryCore','enemyMissingClears enemyRecoveryTimer evictedEnemyTombstoneCount replicaTargetDungeon replicaTargetFrame worldPacketsDroppedNoSession')
            ,@('projectileCatalogAssembly','ProjectileCatalogAssemblyCore','descriptorCatalogFingerprint catalogAssembly')
        }
        'KickableKickAudio' { ,@('kickableAudioDelivery','KickableAudioPendingDeliveryCore','kickableKickAudioQueue kickableKickAudioPending kickableKickAudioSendNotConnected') }
    })
    foreach ($plan in $plans) {
        $ref,$core,$slots = $plan
        if (@($fields.Where({$_.ToString() -ceq "private readonly $core $ref = new $core();"})).Count -ne 1) { throw "$name missing $ref" }
        $p = Join-Path $root "src/World/EtgMultiplayer$core.cs"
        $unit = (New-TestInputIndex -SourceFiles @($p)).Compilation.SyntaxTrees[0].GetRoot()
        $def = @($unit.DescendantNodes().Where({$_.Kind().ToString() -ceq 'ClassDeclaration' -and $_.Identifier.ValueText -ceq $core}))
        $physical = @($def.Members.Where({$_.Kind().ToString() -ceq 'FieldDeclaration'}))
        $namesInCore = @($physical.Declaration.Variables.Identifier.ValueText)
        if ($def.Count -ne 1 -or @($physical.Where({$_.Modifiers.ToString() -cnotin 'private','private readonly'})).Count -ne 0 -or
            ($namesInCore -join ' ') -cne $slots) { throw "$name storage in $core" }
        $direct = @($direct | Where-Object {$_ -cne $ref}) + $namesInCore
        $delegates.Add($unit)
    }
    if ($name -ceq 'World') {
        $admission = [IO.File]::ReadAllText((Join-Path $root 'src/Session/EtgMultiplayerSessionAdmissionTransitionsCore.cs')) -creplace '\s',''
        if (-not ($node.ToString() -creplace '\s','').Contains('privatelongenvelopeRejects{get{returnsessionAdmission.EnvelopeRejects;}}') -or
            !$admission.Contains('privatelongenvelopeRejects;') -or !$admission.Contains('longEnvelopeRejects{get{returnenvelopeRejects;}}')) {
            throw 'World session envelope rejection projection'
        }
        $direct += 'envelopeRejects'
    }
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
    foreach ($token in @(foreach ($scan in @($node) + $delegates.ToArray()) { $scan.DescendantTokens() })) {
        if ($expected -cnotcontains $token.ValueText -or ($token.SyntaxTree -eq $tree -and $state[0].Span.Contains($token.Span))) { continue }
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
"TRACK_I8_STATE_PASS C#5 files=9 moved=$moved holders=9 historicalDirect=231->$after delta=-122 physicalAfterP2=$physicalAfter"
