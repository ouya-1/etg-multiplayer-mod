#requires -Version 7.0
# In-memory C# 5 syntax and field ownership. No game assemblies or build output.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$names='World PitSweep KickableKickAudio Kickable InteractableInfo AuthoredAudioPlayerImpactRuntime CompatWorldPointVfx EnemyExplosionVisuals ProjectileDestroyAudio'.Split(' ')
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

# Bind operations to instance storage, not to the count, spelling or nesting of unrelated holders.
$pending = 'kickableKickAudioQueue kickableKickAudioPending kickableKickAudioSendNotConnected'.Split(' ')
# Include every partial declaration, even constructors that do not currently mention a tested field.
$files = @(Get-EtgmSourceFile (Join-Path $root 'src') | ForEach-Object FullName)
$index = New-TestInputIndex -SourceFiles $files
$ct = [Threading.CancellationToken]::None
$eq = [Microsoft.CodeAnalysis.SymbolEqualityComparer]::Default
function Symbol($model,$node) {
    if ($node) { [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$node,$ct).Symbol }
}
function Member($comp,$id) { [Microsoft.CodeAnalysis.DocumentationCommentId]::GetFirstSymbolForDeclarationId($id,$comp) }
function Is-Field($s) { $s -and $s.Kind.ToString() -ceq 'Field' -and !$s.IsStatic }
function StorageTypes($t,$plugin) {
    $seen = @{}
    $q = [Collections.Generic.Queue[object]]::new()
    $q.Enqueue($t)
    while ($q.Count) {
        $v = $q.Dequeue()
        if ($seen.ContainsKey($v.ToString()) -or $eq.Equals($v,$plugin)) { continue }
        $seen[$v.ToString()] = $v
        foreach ($m in [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($v,@())) {
            if ((Is-Field $m) -and $m.IsReadOnly -and $m.Type.Kind.ToString() -ceq 'NamedType' -and
                $m.Type.TypeKind.ToString() -in 'Class','Struct' -and $m.Type.DeclaringSyntaxReferences.Length) { $q.Enqueue($m.Type) }
        }
    }
    $seen
}
function Getter($comp,$p) {
    if (!$p -or $p.IsStatic -or $p.SetMethod -or !$p.GetMethod) { throw "Missing instance read-only projection: $p" }
    $ref = $p.DeclaringSyntaxReferences[0]
    $returns = @($ref.GetSyntax($ct).DescendantNodes().Where({$_.Kind().ToString() -ceq 'ReturnStatement'}))
    if ($returns.Count -ne 1) { throw "Ambiguous owner projection: $p" }
    @($comp.GetSemanticModel($ref.SyntaxTree),$returns[0].Expression)
}
function Unwrap-I8($expr) {
    while ($expr -and $expr.Kind().ToString() -ceq 'ParenthesizedExpression') { $expr = $expr.Expression }
    $expr
}
function Test-PitFreshValue($comp,$field,$value) {
    $init = Unwrap-I8 $value
    if (!$init -or $init.Kind().ToString() -cne 'ObjectCreationExpression') { return $false }
    $ctor = Symbol ($comp.GetSemanticModel($init.GetLocation().SourceTree)) $init
    $ctor -and $ctor.MethodKind.ToString() -ceq 'Constructor' -and $eq.Equals($ctor.ContainingType,$field.Type)
}
function Test-PitCtorFreshOnExit($comp,$field,$ctor,$positions) {
    if (!$ctor.Body) { return $false }
    $tree = $ctor.GetLocation().SourceTree
    $model = $comp.GetSemanticModel($tree)
    $cfg = [Microsoft.CodeAnalysis.FlowAnalysis.ControlFlowGraph]::Create($ctor,$model,$ct)
    if (!$cfg.Blocks[-1].IsReachable) { return $true } # Never returns an instance.
    if (!$positions.Count) { return $false }

    # Roslyn tracks definite assignment of locals, not class fields. Mirror each bound
    # fresh write on this into a local in memory; keep the original RHS and control flow.
    $mark = '__i8Fresh' + [guid]::NewGuid().ToString('N')
    $typeName = [Microsoft.CodeAnalysis.CSharp.SymbolDisplay]::ToDisplayString($field.Type,[Microsoft.CodeAnalysis.SymbolDisplayFormat]::FullyQualifiedFormat)
    $text = $tree.GetText($ct).ToString()
    foreach ($at in $positions | Sort-Object -Descending) { $text = $text.Insert($at,"$mark = ") }
    $text = $text.Insert($ctor.Body.OpenBraceToken.Span.End," $typeName $mark; ")
    $proof = $tree.WithChangedText([Microsoft.CodeAnalysis.Text.SourceText]::From($text))
    $body = $proof.GetRoot().FindToken($ctor.Body.OpenBraceToken.SpanStart,$false).Parent
    $flow = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::AnalyzeDataFlow($comp.ReplaceSyntaxTree($tree,$proof).GetSemanticModel($proof),$body)
    $flow.Succeeded -and $flow.AlwaysAssigned.Where({$_.Kind -eq 'Local' -and $_.Name -ceq $mark}).Count -gt 0
}
function Assert-PitStorage($comp,$field,[string]$role='holder') {
    $decl = $field.DeclaringSyntaxReferences[0].GetSyntax($ct)
    $viaCtor = $role -ceq 'child' -and !$decl.Initializer
    $reason = "PitSweep $role not fresh instance storage: $($field.Name)"
    if (!(Is-Field $field) -or !$field.IsReadOnly -or (!$viaCtor -and !(Test-PitFreshValue $comp $field $decl.Initializer.Value))) {
        throw $reason
    }
    if ($viaCtor) {
        $covered = [Collections.Generic.HashSet[Microsoft.CodeAnalysis.ISymbol]]::new($eq)
        $delegates = @{}
    }
    # A readonly initializer can be overwritten by an instance constructor in any partial.
    foreach ($ref in $field.ContainingType.DeclaringSyntaxReferences) {
        $type = $ref.GetSyntax($ct)
        foreach ($ctor in $type.Members.Where({$_.Kind().ToString() -ceq 'ConstructorDeclaration'})) {
            $model = $comp.GetSemanticModel($ref.SyntaxTree)
            foreach ($arg in $ctor.DescendantNodes().Where({
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $_.RefKindKeyword.RawKind
            })) {
                if ($eq.Equals((Symbol $model $arg.Expression),$field)) {
                    $leaf = [IO.Path]::GetFileName($ref.SyntaxTree.FilePath)
                    throw "PitSweep $role constructor exposes instance storage by reference: $($field.Name) ($leaf)"
                }
            }
            if ($viaCtor) { $positions = [Collections.Generic.List[int]]::new() }
            foreach ($write in $ctor.DescendantNodes().Where({$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax]})) {
                if (!$eq.Equals((Symbol $model $write.Left),$field)) { continue }
                if ($write.Kind().ToString() -cne 'SimpleAssignmentExpression' -or !(Test-PitFreshValue $comp $field $write.Right)) {
                    $leaf = [IO.Path]::GetFileName($ref.SyntaxTree.FilePath)
                    throw "PitSweep $role constructor does not assign fresh instance storage: $($field.Name) ($leaf)"
                }
                if ($viaCtor -and $model.GetOperation($write.Left,$ct).Instance.ReferenceKind -eq 'ContainingTypeInstance') {
                    $positions.Add($write.Right.SpanStart)
                }
            }
            if (!$viaCtor) { continue }
            $method = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetDeclaredSymbol($model,$ctor,$ct)
            if ($method.IsStatic) { continue }
            if ($ctor.Initializer -and $ctor.Initializer.ThisOrBaseKeyword.ValueText -ceq 'this') {
                $delegates[$method] = Symbol $model $ctor.Initializer
            } elseif (Test-PitCtorFreshOnExit $comp $field $ctor $positions) {
                $null = $covered.Add($method)
            }
        }
    }
    if ($viaCtor) {
        # A this(...) chain is covered only when it reaches a proven constructor.
        do {
            $before = $covered.Count
            foreach ($edge in $delegates.GetEnumerator()) {
                if ($covered.Contains($edge.Value)) { $null = $covered.Add($edge.Key) }
            }
        } while ($covered.Count -gt $before)
        if ($covered.Count -ne $field.ContainingType.InstanceConstructors.Length) { throw $reason }
    }
    $decl
}
function Test-I8State($index,[string]$only) {
    $comp = $index.Compilation
    $plugin = $comp.GetTypeByMetadataName('EtgMultiplayer.EtgMultiplayerPlugin')
    $pitRefs = $kickRefs = $total = 0
    $pitCalls = [Collections.Generic.List[object]]::new()
    $pitChildren = [Collections.Generic.HashSet[Microsoft.CodeAnalysis.ISymbol]]::new($eq)
    $pitWitness = $pitStorage = $sweep = $null
    for ($i=0; $i -lt $names.Count; $i++) {
        $name = $names[$i]
        if ($only -and $name -cne $only) { continue }
        $owner = $owners[$i]
        $holder = Member $comp "F:EtgMultiplayer.EtgMultiplayerPlugin.$owner"
        if (!$holder) { $holder = Member $comp "P:EtgMultiplayer.EtgMultiplayerPlugin.$owner" }
        if (!$holder -or $holder.IsStatic -or $holder.DeclaredAccessibility.ToString() -cne 'Private') { throw "$name missing per-instance owner" }
        if ($holder.Kind.ToString() -ceq 'Field') {
            if (!$holder.IsReadOnly) { throw "$name replaceable owner" }
            if ($name -ceq 'PitSweep') { $pitStorage = Assert-PitStorage $comp $holder }
        } else {
            # A computed owner must lead back to this plugin through stable instance fields.
            $m,$expr = Getter $comp $holder
            while ($true) {
                $s = Symbol $m $expr
                if (!(Is-Field $s) -or !$s.IsReadOnly) { throw "$name projection is not instance storage: $expr [$s]" }
                if ($name -ceq 'PitSweep') { $pitStorage = Assert-PitStorage $comp $s }
                if ($expr.Kind().ToString() -ceq 'SimpleMemberAccessExpression' -and $expr.Expression.Kind().ToString() -cne 'ThisExpression') {
                    $expr = $expr.Expression; continue
                }
                if (!$eq.Equals($s.ContainingType,$plugin)) { throw "$name projection is not plugin-owned" }
                break
            }
        }
        $types = StorageTypes $holder.Type $plugin
        $runtime = switch ($name) {
            'KickableKickAudio' { 'KickableKickAudio' }
            'AuthoredAudioPlayerImpactRuntime' { 'PlayerImpactAudioRuntime' }
            'ProjectileDestroyAudio' { 'ProjectileDestroyAudio' }
            'EnemyExplosionVisuals' { 'EnemyExplosionVisuals' }
            'PitSweep' { 'PitSweepFlow' }
        }
        $runtimeType = if ($runtime) { $comp.GetTypeByMetadataName("EtgMultiplayer.$runtime") }
        $methods = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($f in $specs[$i].Split(' ')) { $null = $methods.Add($f) }
        $slots = @{}
        if ($name -ceq 'KickableKickAudio') {
            $core = $comp.GetTypeByMetadataName('EtgMultiplayer.KickableAudioPendingDeliveryCore')
            if (!$core -or !$types.ContainsKey($core.ToString())) { throw 'Kick delivery not instance-owned' }
            foreach ($f in $pending) {
                $s = Member $comp "F:EtgMultiplayer.KickableAudioPendingDeliveryCore.$f"
                if (!(Is-Field $s) -or $s.DeclaredAccessibility.ToString() -cne 'Private') { throw "Kick delivery private storage missing: $f" }
                $slots[$f] = $s
                $null = $methods.Add($f)
            }
        }
        if ($name -ceq 'PitSweep') {
            $sweep = Member $comp 'P:EtgMultiplayer.EtgMultiplayerPlugin.PitSweepPort.Sweep'
            $m,$expr = Getter $comp $sweep
            $ownerField = Symbol $m $expr.Expression
            if (!$eq.Equals((Symbol $m $expr),$holder) -or !(Is-Field $ownerField) -or !$ownerField.IsReadOnly -or
                !$eq.Equals($ownerField.ContainingType,$sweep.ContainingType) -or !$eq.Equals($ownerField.Type,$plugin)) {
                throw 'PitSweep getter does not project its plugin storage'
            }
            $decl = $sweep.ContainingType.DeclaringSyntaxReferences[0].GetSyntax($ct)
            $ctors = @($decl.Members.Where({$_.Kind().ToString() -ceq 'ConstructorDeclaration'}))
            $bound = $false
            foreach ($ctor in $ctors) {
                foreach ($write in $ctor.DescendantNodes().Where({$_.Kind().ToString() -ceq 'SimpleAssignmentExpression'})) {
                    $arg = Symbol $m $write.Right
                    if ($eq.Equals((Symbol $m $write.Left),$ownerField) -and $arg -and $arg.Kind.ToString() -ceq 'Parameter' -and $eq.Equals($arg.Type,$plugin)) { $bound = $true }
                }
            }
            if (!$bound) { throw 'PitSweep port not initialized from plugin parameter' }
            # Binding within the port does not prove callers pass their own plugin.
            foreach ($tree in $comp.SyntaxTrees) {
                if (!$tree.GetText($ct).ToString().Contains($sweep.ContainingType.Name)) { continue }
                $model = $comp.GetSemanticModel($tree)
                foreach ($call in $tree.GetRoot().DescendantNodes().Where({$_.Kind().ToString() -ceq 'ObjectCreationExpression'})) {
                    $ctor = Symbol $model $call
                    if (!$ctor -or !$eq.Equals($ctor.ContainingType,$sweep.ContainingType)) { continue }
                    $method = $model.GetEnclosingSymbol($call.SpanStart,$ct)
                    $arg = if ($call.ArgumentList.Arguments.Count -eq 1) { Unwrap-I8 $call.ArgumentList.Arguments[0].Expression }
                    if (!$arg -or $arg.Kind().ToString() -cne 'ThisExpression' -or !$eq.Equals($method.ContainingType,$plugin)) {
                        throw "PitSweep port not constructed with current plugin: $($method.Name)"
                    }
                    $pitCalls.Add([pscustomobject]@{ Tree=$tree; Argument=$arg; Method=$method.Name })
                }
            }
            if (!$pitCalls.Count) { throw 'PitSweep has no bound host construction' }
        }
        $domainRefs = 0
        $filter = [regex]::new('\b(?:' + ($methods -join '|') + ')\b')
        foreach ($tree in $comp.SyntaxTrees) {
            if ($tree.FilePath -ceq 'i8-fixture.cs' -or !$filter.IsMatch($tree.GetText($ct).ToString())) { continue }
            $model = $comp.GetSemanticModel($tree)
            foreach ($token in $tree.GetRoot().DescendantTokens()) {
                $key = $token.ValueText
                if (!$methods.Contains($key)) { continue }
                $id = $token.Parent
                $kind = $id.Kind().ToString()
                if ($kind -notin 'VariableDeclarator','IdentifierName') { continue }
                $scope = $model.GetEnclosingSymbol($id.SpanStart,$ct).ContainingType
                if ($kind -ceq 'VariableDeclarator') {
                    $s = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetDeclaredSymbol($model,$id,$ct)
                } else { $s = Symbol $model $id }
                if ($slots.ContainsKey($key)) {
                    if (!$eq.Equals($s,$slots[$key]) -or ($kind -ceq 'IdentifierName' -and !$eq.Equals($scope,$core))) { throw "Kick delivery non-owner reference: $id" }
                    if ($kind -ceq 'IdentifierName') { $kickRefs++ }
                    continue
                }
                if (!(Is-Field $s) -or !$types.ContainsKey($s.ContainingType.ToString()) -or
                    ($name -ceq 'InteractableInfo' -and $s.DeclaredAccessibility.ToString() -cne 'Private')) { throw "$name non-owner reference: $id" }
                if ($kind -ceq 'VariableDeclarator') { continue }
                $rx = if ($id.Parent.Kind().ToString() -ceq 'SimpleMemberAccessExpression' -and $id.Parent.Name -eq $id) { $id.Parent.Expression }
                $accepted = $false
                # A split can add readonly child containers. Walk through them until an
                # actual owner / domain parameter is reached; spelling alone is not enough.
                $viaPort = $name -ceq 'PitSweep' -and $eq.Equals($scope,$runtimeType)
                while ($rx) {
                    $r = Symbol $model $rx
                    if ($viaPort -and $eq.Equals($r,$sweep)) {
                        $param = Symbol $model $rx.Expression
                        if ($param -and $param.Kind.ToString() -ceq 'Parameter' -and $eq.Equals($param.Type,$sweep.ContainingType)) {
                            $accepted = $true
                            $pitRefs++
                            if (!$pitWitness -and $key -ceq 'floorLootSummaryDirty') {
                                $access = $id.Parent
                                if ($access.Parent.Kind().ToString() -ceq 'SimpleAssignmentExpression' -and $access.Parent.Left -eq $access) {
                                    $pitWitness = [pscustomobject]@{
                                        File = [IO.Path]::GetFileNameWithoutExtension($tree.FilePath)
                                        Type = $scope.Name; Parameter = $rx.Expression.ToString()
                                        Statement = $access.Parent.ToString() + ';'; SweepType = $sweep.Type.ToString(); Field = $s
                                    }
                                }
                            }
                        }
                        break
                    }
                    if (!$viaPort -and ($eq.Equals($r,$holder) -or
                        ($eq.Equals($scope,$runtimeType) -and $r -and ($r.Kind.ToString() -ceq 'Parameter' -or ((Is-Field $r) -and $r.IsReadOnly)) -and $eq.Equals($r.Type,$holder.Type)))) {
                        $accepted = $true; break
                    }
                    if ($rx.Kind().ToString() -ceq 'ThisExpression' -and !$viaPort -and $types.ContainsKey($scope.ToString())) { $accepted = $true; break }
                    if (!(Is-Field $r) -or !$r.IsReadOnly -or !$types.ContainsKey($r.ContainingType.ToString())) { break }
                    if ($name -ceq 'PitSweep' -and $pitChildren.Add($r)) { $null = Assert-PitStorage $comp $r 'child' }
                    if ($rx.Kind().ToString() -cne 'SimpleMemberAccessExpression') {
                        if (!$viaPort -and $eq.Equals($scope,$r.ContainingType)) { $accepted = $true }
                        break
                    }
                    $rx = $rx.Expression
                }
                if (!$rx -and !$viaPort -and $eq.Equals($scope,$s.ContainingType)) { $accepted = $true }
                if (!$accepted) { throw "$name non-owner reference: $id" }
                $domainRefs++
            }
        }
        if (!$domainRefs -or ($name -ceq 'PitSweep' -and !$pitRefs) -or ($name -ceq 'KickableKickAudio' -and !$kickRefs)) { throw "$name no bound production references" }
        $total += $domainRefs
    }
    [pscustomobject]@{
        Summary = "ownershipRefs=$total pitPortRefs=$pitRefs kickPendingRefs=$kickRefs pitHostPorts=$($pitCalls.Count)"
        PitCalls = $pitCalls; PitStorage = $pitStorage; PitWitness = $pitWitness
    }
}

$positive = Test-I8State $index
$pit = $positive.PitWitness
if (!$pit) { throw 'Missing bound PitSweep assignment for same-field fake-port control' }

# Insert a real, compilable use into each production owner's syntax tree in memory.
# Keep the lookalike declarations in a separate tree so rejection must come from
# the reference under test, not from counting an extra same-name declaration.
$decoyText = @'
namespace EtgMultiplayer {
    internal sealed class I8OtherState {
        public bool floorLootSummaryDirty;
        public long kickableKickAudioCaptured, playerImpactFrameDrops, kickableKickAudioSendNotConnected;
    }
    internal sealed class I8OtherPort { internal I8OtherState Sweep { get; set; } }
    internal sealed class I8OtherPortRealState { internal I8_ACTUAL_SWEEP_TYPE Sweep { get; set; } }
}
'@
$decoys = (New-TestInputIndex -VirtualSource @(@{Path='i8-fixture.cs'; Text=$decoyText.Replace('I8_ACTUAL_SWEEP_TYPE',$pit.SweepType)})).Compilation.SyntaxTrees[0]
$probes = @(
    ,@('PitSweep', 'EtgMultiplayerPitSweep', 'PitSweepFlow', 'I8OtherState other', 'other.floorLootSummaryDirty = true;', 'PitSweep non-owner reference: floorLootSummaryDirty')
    ,@('KickableKickAudio', 'EtgMultiplayerKickableKickAudio', 'KickableKickAudio', 'I8OtherState kickAudio', 'kickAudio.kickableKickAudioCaptured++;', 'KickableKickAudio non-owner reference: kickableKickAudioCaptured')
    ,@('AuthoredAudioPlayerImpactRuntime', 'EtgMultiplayerAuthoredAudioPlayerImpactRuntime', 'PlayerImpactAudioRuntime', 'I8OtherState state', 'state.playerImpactFrameDrops++;', 'AuthoredAudioPlayerImpactRuntime non-owner reference: playerImpactFrameDrops')
    ,@('PitSweep', 'EtgMultiplayerPitSweep', 'PitSweepFlow', 'I8OtherPort port', 'port.Sweep.floorLootSummaryDirty = true;', 'PitSweep non-owner reference: floorLootSummaryDirty')
    ,@('PitSweep', $pit.File, $pit.Type, ("I8OtherPortRealState $($pit.Parameter)"), $pit.Statement, 'PitSweep non-owner reference: floorLootSummaryDirty')
    ,@('KickableKickAudio', 'EtgMultiplayerKickableAudioPendingDeliveryCore', 'KickableAudioPendingDeliveryCore', 'I8OtherState other', 'other.kickableKickAudioSendNotConnected++;', 'Kick delivery non-owner reference: kickableKickAudioSendNotConnected')
)
$ct = [Threading.CancellationToken]::None
foreach ($probe in $probes) {
    $domain,$file,$type,$param,$statement,$reason = $probe
    $tree = @($index.Compilation.SyntaxTrees.Where({[IO.Path]::GetFileNameWithoutExtension($_.FilePath) -ceq $file}))[0]
    $typeNode = $tree.GetRoot().DescendantNodes().Where({$_.Kind().ToString() -ceq 'ClassDeclaration' -and $_.Identifier.ValueText -ceq $type})
    if ($typeNode.Count -ne 1) { throw "I8 negative missing target: $type" }
    $body = "private static void I8Probe($param) { $statement }"
    $source = $tree.GetText($ct).ToString().Insert($typeNode[0].OpenBraceToken.Span.End,$body)
    $mutant = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$tree.Options,$tree.FilePath,$null,$ct)
    $comp = $index.Compilation.ReplaceSyntaxTree($tree,$mutant).AddSyntaxTrees($decoys)
    $method = $mutant.GetRoot().DescendantNodes().Where({$_.Kind().ToString() -ceq 'MethodDeclaration' -and $_.Identifier.ValueText -ceq 'I8Probe'})
    $errors = @($comp.GetSemanticModel($mutant).GetDiagnostics($method[0].Span,$ct).Where({$_.Severity.ToString() -ceq 'Error'}))
    if ($errors.Count) { throw "I8 negative did not bind: $errors" }
    try { $null = Test-I8State ([pscustomobject]@{Compilation=$comp}) $domain }
    catch {
        if ($_.Exception.Message -cne $reason) { throw }
        "REJECT $param / $statement : $reason"
        continue
    }
    throw "I8 accepted wrong owner: $param / $statement"
}

# Mutate real host construction and holder provenance, not lookalike field declarations.
$hostCall = @($positive.PitCalls | Where-Object Method -CEQ 'MarkFloorLootSummaryDirty' | Select-Object -First 1)
if (!$hostCall.Count) { $hostCall = @($positive.PitCalls[0]) }
$call = $hostCall[0]
$storage = $positive.PitStorage
$holderInit = $storage.Initializer.Value
$holderField = $storage.Parent.Parent
foreach ($kind in 'dispatch','shared') {
    if ($kind -ceq 'dispatch') {
        $tree = $call.Tree
        $span = $call.Argument.Span
        $source = $tree.GetText($ct).ToString().Remove($span.Start,$span.Length).Insert($span.Start,'new global::EtgMultiplayer.EtgMultiplayerPlugin()')
        $reason = "PitSweep port not constructed with current plugin: $($call.Method)"
    } else {
        $tree = $storage.GetLocation().SourceTree
        $span = $holderInit.Span
        $declaration = " private static readonly $($holderField.Declaration.Type) I8SharedPitProbe = $holderInit;"
        $source = $tree.GetText($ct).ToString().Insert($holderField.Span.End,$declaration).
            Remove($span.Start,$span.Length).Insert($span.Start,'I8SharedPitProbe')
        $reason = "PitSweep holder not fresh instance storage: $($storage.Identifier.ValueText)"
    }
    $mutant = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$tree.Options,$tree.FilePath,$null,$ct)
    $comp = $index.Compilation.ReplaceSyntaxTree($tree,$mutant)
    $model = $comp.GetSemanticModel($mutant)
    $changed = $mutant.GetRoot().FindToken($span.Start,$false).Parent
    if ($kind -ceq 'dispatch') {
        while ($changed -and $changed.Kind().ToString() -cne 'ObjectCreationExpression') { $changed = $changed.Parent }
        $ctor = Symbol $model $changed
        if (!$ctor -or !$eq.Equals($ctor.ContainingType,$comp.GetTypeByMetadataName('EtgMultiplayer.EtgMultiplayerPlugin'))) {
            throw 'I8 cross-instance control did not bind to another plugin'
        }
    } else {
        $alias = Symbol $model $changed
        if (!$alias -or !$alias.IsStatic -or $alias.Name -cne 'I8SharedPitProbe') { throw 'I8 shared-state control did not bind to static storage' }
    }
    $errors = @($model.GetDiagnostics($changed.Span,$ct).Where({$_.Severity.ToString() -ceq 'Error'}))
    if ($errors.Count) { throw "I8 $kind control did not bind: $errors" }
    try { $null = Test-I8State ([pscustomobject]@{Compilation=$comp}) 'PitSweep' }
    catch {
        if ($_.Exception.Message -cne $reason) { throw }
        "REJECT $kind : $reason"
        continue
    }
    throw "I8 accepted $kind ownership regression"
}

function Assert-I8ProvenanceControl($comp,[string]$reason,[string]$label) {
    try { $null = Test-I8State ([pscustomobject]@{Compilation=$comp}) 'PitSweep' }
    catch {
        if ($_.Exception.Message -cne $reason) { throw }
        "REJECT $label : $reason"
        return
    }
    throw "I8 accepted $label ownership regression"
}

# Keep the production initializer intact; the actual constructor in another partial
# assigns the same field to a static backing value after instance initialization.
$baseComp = $index.Compilation
$storageTree = $storage.GetLocation().SourceTree
$holderSymbol = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetDeclaredSymbol($baseComp.GetSemanticModel($storageTree),$storage,$ct)
$ctor = @(foreach ($ref in $holderSymbol.ContainingType.DeclaringSyntaxReferences) {
    if ($ref.SyntaxTree -eq $storageTree) { continue }
    $ref.GetSyntax($ct).Members.Where({
        $_.Kind().ToString() -ceq 'ConstructorDeclaration' -and $_.Body -and !$_.Modifiers.ToString().Contains('static')
    })
}) | Select-Object -First 1
if ($ctor) {
    $ctorTree = $ctor.GetLocation().SourceTree
    $at = $ctor.Body.OpenBraceToken.Span.End
    $staticDecl = " private static readonly global::$($holderSymbol.Type) I8SharedCtorProbe = $holderInit;"
    $construction = " this.$($holderSymbol.Name) = I8SharedCtorProbe;"
    $text = $ctorTree.GetText($ct).ToString().Insert($ctor.Span.End,$staticDecl).Insert($at,$construction)
    $mutant = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$ctorTree.Options,$ctorTree.FilePath,$null,$ct)
    $comp = $baseComp.ReplaceSyntaxTree($ctorTree,$mutant)
} else {
    # If a valid refactor removes the distinct partial constructor, keep this
    # counterexample compilable by introducing a virtual constructor overload.
    $text = "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
        private static readonly global::$($holderSymbol.Type) I8SharedCtorProbe = $holderInit;
        private EtgMultiplayerPlugin(string i8ConstructorProbe) { this.$($holderSymbol.Name) = I8SharedCtorProbe; }
    }}"
    $mutant = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$storageTree.Options,'i8-constructor-probe.cs',$null,$ct)
    $comp = $baseComp.AddSyntaxTrees($mutant)
}
$model = $comp.GetSemanticModel($mutant)
$writes = @($mutant.GetRoot().DescendantNodes().Where({
    $_.Kind().ToString() -ceq 'SimpleAssignmentExpression' -and $_.Right.ToString() -ceq 'I8SharedCtorProbe'
}))
if ($writes.Count -ne 1) { throw 'I8 constructor probe assignment missing' }
$write = $writes[0]
$left = Symbol $model $write.Left
$right = Symbol $model $write.Right
$mutantHolder = Member $comp ([Microsoft.CodeAnalysis.DocumentationCommentId]::CreateDeclarationId($holderSymbol))
$errors = @($model.GetDiagnostics($write.Span,$ct).Where({$_.Severity.ToString() -ceq 'Error'}))
if ($errors.Count -or !$eq.Equals($left,$mutantHolder) -or !$right -or !$right.IsStatic) {
    throw "I8 constructor probe did not bind to the real holder and static storage: $errors"
}
$constructorLeaf = [IO.Path]::GetFileName($mutant.FilePath)
Assert-I8ProvenanceControl $comp "PitSweep holder constructor does not assign fresh instance storage: $($holderSymbol.Name) ($constructorLeaf)" 'constructor-shared'

# Extract the bound field into a readonly child, changing only the parent source
# of that child to static storage. Keep the real operations, field and value.
$cell = $pit.Field
$cellDecl = $cell.DeclaringSyntaxReferences[0].GetSyntax($ct)
$cellTree = $cellDecl.GetLocation().SourceTree
$cellMember = $cellDecl.Parent.Parent
if ($cellDecl.Parent.Variables.Count -ne 1) { throw 'I8 nested probe needs a single bound field declaration' }
$nested = " internal sealed class I8NestedLootProbe { $cellMember }
    private static readonly I8NestedLootProbe I8SharedLootProbe = new I8NestedLootProbe();
    internal readonly I8NestedLootProbe I8Loot = I8SharedLootProbe;"
$comp = $baseComp
$cellRefs = 0
$rewired = [Collections.Generic.List[object]]::new()
foreach ($tree in $baseComp.SyntaxTrees) {
    $text = $tree.GetText($ct).ToString()
    if ($tree -ne $cellTree -and !$text.Contains($cell.Name)) { continue }
    $model = $baseComp.GetSemanticModel($tree)
    $edits = [Collections.Generic.List[object]]::new()
    if ($tree -eq $cellTree) {
        $edits.Add([pscustomobject]@{ Span=$cellMember.Span; Text=$nested })
    }
    foreach ($id in $tree.GetRoot().DescendantNodes().Where({
        $_.Kind().ToString() -ceq 'IdentifierName' -and $_.Identifier.ValueText -ceq $cell.Name
    })) {
        if (!$eq.Equals((Symbol $model $id),$cell)) { continue }
        $edits.Add([pscustomobject]@{ Span=$id.Span; Text=('I8Loot.'+$id.ToString()) })
        $cellRefs++
    }
    if (!$edits.Count) { continue }
    foreach ($edit in $edits | Sort-Object { $_.Span.Start } -Descending) {
        $text = $text.Remove($edit.Span.Start,$edit.Span.Length).Insert($edit.Span.Start,$edit.Text)
    }
    $newTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$tree.Options,$tree.FilePath,$null,$ct)
    $comp = $comp.ReplaceSyntaxTree($tree,$newTree)
    $rewired.Add($newTree)
    if ($tree -eq $cellTree) { $newCellTree = $newTree }
}
$boundRefs = 0
foreach ($tree in $rewired) {
    $model = $comp.GetSemanticModel($tree)
    foreach ($id in $tree.GetRoot().DescendantNodes().Where({
        $_.Kind().ToString() -ceq 'IdentifierName' -and $_.Identifier.ValueText -ceq $cell.Name -and
        $_.Parent.Kind().ToString() -ceq 'SimpleMemberAccessExpression' -and
        $_.Parent.Name -eq $_ -and $_.Parent.Expression.ToString().Split('.')[-1] -ceq 'I8Loot'
    })) {
        $binding = Symbol $model $id
        $errors = @($model.GetDiagnostics($id.Parent.Span,$ct).Where({$_.Severity.ToString() -ceq 'Error'}))
        if (!$binding -or $binding.ContainingType.Name -cne 'I8NestedLootProbe' -or $errors.Count) {
            throw "I8 nested shared probe has an unbound reference: $id $errors"
        }
        $boundRefs++
    }
}
if ($boundRefs -ne $cellRefs) { throw 'I8 nested shared probe changed the number of virtual uses' }
$model = $comp.GetSemanticModel($newCellTree)
$child = @($newCellTree.GetRoot().DescendantNodes().Where({
    $_.Kind().ToString() -ceq 'VariableDeclarator' -and $_.Identifier.ValueText -ceq 'I8Loot'
}))[0]
$shared = Symbol $model $child.Initializer.Value
$errors = @($model.GetDiagnostics($child.Span,$ct).Where({$_.Severity.ToString() -ceq 'Error'}))
if (!$cellRefs -or $errors.Count -or !$shared -or !$shared.IsStatic -or $shared.Name -cne 'I8SharedLootProbe') {
    throw "I8 nested shared probe did not bind: $errors"
}
Assert-I8ProvenanceControl $comp 'PitSweep child not fresh instance storage: I8Loot' 'nested-shared'

$negatives = $probes.Count + 4
"TRACK_I8_STATE_PASS $($positive.Summary) domains=$($names.Count) negatives=$negatives/$negatives"
