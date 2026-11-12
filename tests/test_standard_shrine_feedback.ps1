#requires -Version 7.0
param(
    [string]$SourceDirectory = '',
    [ValidateSet('Candidate', 'WrongHostVerdict', 'WrongClientVerdict', 'LostStoredVerdict', 'NoBlood', 'NoCleanse', 'NoJunk', 'NoFallenAngel', 'WrongOwner', 'WrongVerdict', 'RequiresSpent', 'EarlySpentReturn', 'AlwaysConsume', 'FailureAsSuccess', 'RepeatAudio', 'NoAudioResume', 'AudioWaitsForGhost', 'NoAccept', 'WrongEmitter', 'GhostNoRetry', 'PrematureAttempt', 'NoSpawn', 'WrongOffset', 'WrongAnchor', 'NoParent', 'NoHeight', 'NoAttach', 'NoQuantize', 'NoPendingRemoval', 'FamilyReuseOnly', 'CopyPreviousAudio', 'FirstStatOnly', 'LostCurseFilter', 'CompanionBeforeJunk')]
    [string]$Variant = 'Candidate',
    [string]$BaselineRevision = '0536c82eb1178357ee95e7b19dbd293bb0cb59c5',
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$tempRoot = [IO.DirectoryInfo]::new([IO.Path]::GetTempPath())
$leaf = [IO.DirectoryInfo]::new($OutputDirectory)
if ($null -eq $leaf.Parent -or $leaf.Parent.FullName.TrimEnd('\') -ine $tempRoot.FullName.TrimEnd('\')) { throw 'Output must be a fresh direct TEMP child.' }
if (Test-Path -LiteralPath $OutputDirectory) { throw 'OutputDirectory already exists.' }
$ancestor = $leaf
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Reparse output ancestor.' }
    $ancestor = $ancestor.Parent
}
[void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll'))
[void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll'))
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Compact($node) { return [regex]::Replace($node.ToString(), '\s+', '') }
$sources = @{}
# BaselineRevision is metadata only. No historical baseline, hash gate or protected output is consumed.
foreach ($filename in @('EtgMultiplayerShrineTransactions.cs', 'EtgMultiplayerShrines.cs', 'EtgMultiplayerShrineRules.cs', 'EtgMultiplayerPlayerPresentation.cs')) {
    $sources[$filename] = [IO.File]::ReadAllText((Join-Path $SourceDirectory $filename))
}
if ($Variant -ne 'Candidate') {
    $filename = if ($Variant -in @('WrongClientVerdict', 'FirstStatOnly', 'LostCurseFilter')) { 'EtgMultiplayerShrines.cs' }
        elseif ($Variant -eq 'CompanionBeforeJunk') { 'EtgMultiplayerShrineRules.cs' } else { 'EtgMultiplayerShrineTransactions.cs' }
    $from, $to = switch ($Variant) {
        WrongHostVerdict { 'NewShrineAcceptedState(key, decision.stateFlags, lease, decision.verdict)'; 'NewShrineAcceptedState(key, decision.stateFlags, lease, ShrineVerdict.Spent)' }
        WrongClientVerdict { 'NewShrineAcceptedState(key, fields.flags, lease, fields.verdict)'; 'NewShrineAcceptedState(key, fields.flags, lease, ShrineVerdict.Granted)' }
        LostStoredVerdict { 'verdict = verdict, '; '' }
        NoBlood { 'kind == ShrineKind.Blood'; 'kind == ShrineKind.Ammo' }
        NoCleanse { 'kind == ShrineKind.Cleanse'; 'kind == ShrineKind.Ammo' }
        NoJunk { 'kind == ShrineKind.Junk'; 'kind == ShrineKind.Ammo' }
        NoFallenAngel { 'kind == ShrineKind.FallenAngel'; 'kind == ShrineKind.Ammo' }
        WrongOwner { 'entry.key.slot != entry.lease.localSlot'; 'entry.key.slot == entry.lease.localSlot' }
        WrongVerdict { 'accepted.verdict == ShrineVerdict.Granted'; 'accepted.verdict == ShrineVerdict.Spent' }
        RequiresSpent { 'accepted.verdict == ShrineVerdict.Granted'; 'accepted.verdict == ShrineVerdict.Granted && (entry.stateFlags & ShrineRules.StateFlagSpent) != 0' }
        EarlySpentReturn { 'accepted.stateDone = previous.stateDone;'; 'accepted.stateDone = previous.stateDone; return accepted.stateDone;' }
        AlwaysConsume { 'if (!accepted.stateAttempted)'; 'if (true)' }
        FailureAsSuccess { "entry.attempted = true;`n                return false;"; "entry.attempted = true;`n                return true;" }
        RepeatAudio { '!accepted.standardShrineAcceptAttempted'; 'true' }
        NoAudioResume { 'entry.attempted = false;'; ';' }
        AudioWaitsForGhost { '!accepted.standardShrineAcceptAttempted'; '!accepted.standardShrineAcceptAttempted && ghosts.ContainsKey(entry.key.slot)' }
        NoAccept { 'AkSoundEngine.PostEvent("Play_OBJ_shrine_accept_01", advanced.gameObject);'; ';' }
        WrongEmitter { '"Play_OBJ_shrine_accept_01", advanced.gameObject'; '"Play_OBJ_shrine_accept_01", accepted.shrine.transform.parent.gameObject' }
        GhostNoRetry { 'if (body == null) return false;'; 'if (body == null) return true;' }
        PrematureAttempt { 'GameObject ghost;'; 'GameObject ghost; entry.attempted = true;' }
        NoSpawn { 'SpawnManager.SpawnVFX(advanced.onPlayerVFX)'; 'null' }
        WrongOffset { 'body.WorldCenter.ToVector3ZUp() + advanced.playerVFXOffset'; 'body.WorldCenter.ToVector3ZUp() + Vector3.zero' }
        WrongAnchor { 'tk2dBaseSprite.Anchor.MiddleCenter'; 'tk2dBaseSprite.Anchor.LowerCenter' }
        NoParent { 'effect.transform.parent = ghost.transform;'; ';' }
        NoHeight { 'sprite.HeightOffGround = 0.2f;'; ';' }
        NoAttach { 'body.AttachRenderer(sprite);'; ';' }
        NoQuantize { 'sprite.transform.localPosition = sprite.transform.localPosition.QuantizeFloor(0.0625f);'; ';' }
        NoPendingRemoval { 'pendingShrineUses.Remove(pending.txn);'; ';' }
        FamilyReuseOnly { 'advanced != null ? advanced.CanBeReused : rule.reusable'; 'rule.reusable' }
        CopyPreviousAudio { 'accepted.stateDone = previous.stateDone;'; 'accepted.stateDone = previous.stateDone; accepted.standardShrineAcceptAttempted = previous.standardShrineAcceptAttempted;' }
        FirstStatOnly { 'foreach (StatModifier modifier in benefit.statMods)'; 'foreach (StatModifier modifier in new StatModifier[] { benefit.statMods[0] })' }
        LostCurseFilter { 'if (modifier.statToBoost == PlayerStats.StatType.Curse)'; 'if (true)' }
        CompanionBeforeJunk { 'if (m.junk) return ShrineKind.Junk;'; 'if (m.hasCompanionBenefit) return ShrineKind.Companion; if (m.junk) return ShrineKind.Junk;' }
    }
    $text = $sources[$filename].Replace("`r`n", "`n")
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $options)
    $nodes = @($tree.GetRoot().DescendantNodes())
    $methodName = switch ($Variant) {
        WrongHostVerdict { 'PublishShrineDecision' }
        WrongClientVerdict { 'HandleShrineStatePacket' }
        LostStoredVerdict { 'NewShrineAcceptedState' }
        NoPendingRemoval { 'RemovePendingShrine' }
        FamilyReuseOnly { 'MakeShrineReservation' }
        FirstStatOnly { 'FillShrineCostMarkers' }
        LostCurseFilter { 'FillShrineCostMarkers' }
        CompanionBeforeJunk { 'Classify' }
        default { 'ApplyShrineStateReplay' }
    }
    $scopes = @($nodes | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $methodName
    })
    if ($scopes.Count -ne 1) { throw 'Mutation method AST range not unique.' }
    $method = $scopes[0]
    if ($Variant -in @('NoBlood', 'NoCleanse', 'NoJunk', 'NoFallenAngel', 'WrongOwner', 'WrongVerdict', 'RequiresSpent')) {
        $scopes = @($method.Body.Statements | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and
            (Compact $_).StartsWith('boolremoteGrantedStandardPrayer=')
        })
    } elseif ($Variant -in @('RepeatAudio', 'NoAudioResume', 'AudioWaitsForGhost', 'NoAccept', 'WrongEmitter')) {
        $scopes = @($method.Body.Statements | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
            (Compact $_.Condition) -ceq 'remoteGrantedStandardPrayer&&!accepted.standardShrineAcceptAttempted'
        })
    } elseif ($Variant -in @('GhostNoRetry', 'PrematureAttempt', 'NoSpawn', 'WrongOffset', 'WrongAnchor', 'NoParent', 'NoHeight', 'NoAttach', 'NoQuantize')) {
        $scopes = @($method.Body.Statements | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Statement).Contains('GameObjectghost;')
        })
    }
    if ($scopes.Count -ne 1) { throw 'Standard mutation AST range not unique.' }
    $start = $scopes[0].SpanStart; $length = $scopes[0].Span.Length
    $scope = $text.Substring($start, $length)
    if ([regex]::Matches($scope, [regex]::Escape($from)).Count -ne 1) { throw 'Mutation site not unique in actual standard/shared range.' }
    # Only in-memory text changes; Glass/Ammo/Peace/YV same-name verdict, owner and accept sites remain untouched.
    $sources[$filename] = $text.Remove($start, $length).Insert($start, $scope.Replace($from, $to))
}
$methods = @{}; $classes = @{}
foreach ($filename in $sources.Keys) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($sources[$filename], $options)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw ($errors -join "`n") }
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetCompilationUnitRoot($tree, [Threading.CancellationToken]::None)
    foreach ($node in $root.DescendantNodes()) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) { $methods[$node.Identifier.ValueText] = $node }
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) { $classes[$node.Identifier.ValueText] = $node }
    }
}
$replay = $methods['ApplyShrineStateReplay']; $body = Compact $replay
$declarations = @($replay.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and
    (Compact $_).StartsWith('boolremoteGrantedStandardPrayer=')
})
$standard = if ($declarations.Count -eq 1) { $declarations[0] } else { $null }
$audios = @($replay.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Condition).StartsWith('remoteGrantedStandardPrayer&&')
})
$audio = if ($audios.Count -eq 1) { $audios[0] } else { $null }
$visuals = @($replay.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Statement).Contains('GameObjectghost;')
})
$visual = if ($visuals.Count -eq 1) { $visuals[0] } else { $null }
$visualBody = if ($null -ne $visual) { Compact $visual.Statement } else { '' }
$coalesces = @($replay.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    (Compact $_.Condition) -ceq 'appliedSpentShrineStates.TryGetValue(entry.shrineId,outprevious)'
})
$coalesce = if ($coalesces.Count -eq 1) { $coalesces[0] } else { $null }
$consumptions = @($replay.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    (Compact $_.Statement).Contains('accepted.stateDone=ApplyShrineConsumedLocally(')
})
$consumption = if ($consumptions.Count -eq 1) { $consumptions[0] } else { $null }
$failures = @($replay.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Condition) -ceq '!accepted.stateDone'
})
$failure = if ($failures.Count -eq 1) { $failures[0] } else { $null }
$posts = if ($null -ne $audio) { @($audio.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and (Compact $_.Expression) -ceq 'AkSoundEngine.PostEvent'
}) } else { @() }
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$passed) { $rows.Add([pscustomobject]@{name=$name;passed=$passed}) }
# Preserve the original 20 contracts and 33 negative-control purposes against the current shared implementation.
Check 'real-verdict-from-both-producers' ((Compact $methods['PublishShrineDecision']).Contains('NewShrineAcceptedState(key,decision.stateFlags,lease,decision.verdict)') -and
    (Compact $methods['HandleShrineStatePacket']).Contains('NewShrineAcceptedState(key,fields.flags,lease,fields.verdict)') -and
    (Compact $classes['ShrineAcceptedState']).Contains('publicShrineVerdictverdict;') -and (Compact $methods['NewShrineAcceptedState']).Contains('verdict=verdict,'))
Check 'five-shrines-use-four-actual-kinds' ($null -ne $standard -and $null -ne $audio -and $null -ne $visual -and
    $body.Contains('ShrineKindkind=ShrineRules.Classify(ShrineMarkersOf(advanced));') -and
    (Compact $standard) -ceq 'boolremoteGrantedStandardPrayer=advanced!=null&&(kind==ShrineKind.Blood||kind==ShrineKind.Cleanse||kind==ShrineKind.Junk||kind==ShrineKind.FallenAngel)&&accepted.verdict==ShrineVerdict.Granted&&entry.key.slot!=entry.lease.localSlot;' -and
    (Compact $visual.Condition) -ceq '(remoteGrantedGlassPrayer||remoteGrantedAmmoPrayer||remoteGrantedReusablePrayer||remoteGrantedStandardPrayer)&&advanced.onPlayerVFX!=null')
Check 'entry-independent-of-consumption' ($body.Contains('if(entry.attempted)returnentry.done;') -and
    -not $body.Contains('entry.attempted=accepted.stateAttempted') -and -not $body.Contains('accepted.stateAttempted=entry.attempted=true;'))
Check 'coalesced-state-does-not-swallow-live' ($null -ne $coalesce -and (Compact $coalesce.Statement).Contains('accepted.stateDone=previous.stateDone;') -and
    @($coalesce.Statement.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax] }).Count -eq 0 -and
    $null -ne $coalesce.Else -and (Compact $coalesce.Else.Statement) -ceq 'appliedSpentShrineStates.Add(entry.shrineId,accepted);')
Check 'consume-once-before-feedback' ($null -ne $consumption -and $null -ne $audio -and $consumption.SpanStart -lt $audio.SpanStart -and
    (Compact $consumption.Condition) -ceq '!accepted.stateAttempted' -and
    (Compact $consumption.Statement) -ceq '{accepted.stateAttempted=true;accepted.stateDone=ApplyShrineConsumedLocally(entry.shrineId,entry.stateFlags,accepted.shrine,entry.lease);accepted.stateFailed=!accepted.stateDone;}')
Check 'failed-consumption-remains-terminal' ($null -ne $failure -and $null -ne $audio -and
    (Compact $failure.Statement) -ceq '{entry.attempted=true;returnfalse;}' -and $failure.SpanStart -lt $audio.SpanStart -and $body.Contains('accepted.stateFailed=entry.failed=true;returnfalse;'))
Check 'audio-progress-independent-before-ghost' ($null -ne $audio -and $null -ne $visual -and
    (Compact $classes['ShrineAcceptedState']).Contains('publicboolstandardShrineAcceptAttempted;') -and
    (Compact $audio.Condition) -ceq 'remoteGrantedStandardPrayer&&!accepted.standardShrineAcceptAttempted' -and $audio.SpanStart -lt $visual.SpanStart -and
    (Compact $audio.Statement.Statements[0]) -ceq 'entry.attempted=accepted.standardShrineAcceptAttempted=true;' -and
    (Compact $audio.Statement.Statements[$audio.Statement.Statements.Count - 1]) -ceq 'entry.attempted=false;')
Check 'one-authored-accept-on-original-emitter' ($posts.Count -eq 1 -and (Compact $posts[0]) -ceq 'AkSoundEngine.PostEvent("Play_OBJ_shrine_accept_01",advanced.gameObject)')
Check 'missing-ghost-or-body-defers-only-visual' ($null -ne $visual -and $null -ne $consumption -and $visual.SpanStart -gt $consumption.SpanStart -and
    (Compact $visual.Condition) -ceq '(remoteGrantedGlassPrayer||remoteGrantedAmmoPrayer||remoteGrantedReusablePrayer||remoteGrantedStandardPrayer)&&advanced.onPlayerVFX!=null' -and
    $visualBody.Contains('if(!ghosts.TryGetValue(entry.key.slot,outghost)||ghost==null)returnfalse;') -and
    $visualBody.Contains('tk2dBaseSpritebody=BodySpriteFor(entry.key.slot,ghost);if(body==null)returnfalse;') -and
    (Compact $methods['BodySpriteFor']).Contains('returnGhostBodyFor(key,ghost).sprite;') -and
    (Compact $methods['GhostBodyFor']).Contains('if(ghostBodies.TryGetValue(key,outcached)&&cached.ghost==ghost)returncached;'))
Check 'visual-attempt-starts-after-dependencies' ($null -ne $visual -and $visualBody.IndexOf('entry.attempted=true;') -gt $visualBody.IndexOf('if(body==null)') -and
    $visualBody.Contains('entry.attempted=true;GameObjecteffect=') -and $body.EndsWith('entry.attempted=true;returntrue;}'))
Check 'spawn-instance-authored-prefab-once' ($visualBody.Contains('GameObjecteffect=SpawnManager.SpawnVFX(advanced.onPlayerVFX);') -and [regex]::Matches($body, 'SpawnManager\.SpawnVFX\(').Count -eq 1)
Check 'original-center-instance-offset-anchor' ($visualBody.Contains('sprite.PlaceAtPositionByAnchor(body.WorldCenter.ToVector3ZUp()+advanced.playerVFXOffset,tk2dBaseSprite.Anchor.MiddleCenter);'))
Check 'original-parent-height-attach-quantize' ($visualBody.Contains('effect.transform.parent=ghost.transform;sprite.HeightOffGround=0.2f;body.AttachRenderer(sprite);sprite.transform.localPosition=sprite.transform.localPosition.QuantizeFloor(0.0625f);'))
Check 'existing-entry-refill-and-failure-contract' ((Compact $methods['QueueShrineReplay']).Contains('entry.attempted||entry.done||entry.failed') -and
    (Compact $methods['RefillShrineReplays']).Contains('QueueShrineReplay(RenewShrineReplay(accepted.stateReplay));') -and
    (Compact $methods['RenewShrineReplay']).Contains('if(entry==null||entry.attempted||entry.done||entry.failed)returnentry;') -and
    (Compact $methods['EnqueueShrineReplay']).Contains('ShrineReplayEntryentry=spawn?accepted.outcomeReplay:accepted.stateReplay;') -and
    (Compact $methods['DrainShrineReplays']).Contains('elseif(entry.attempted)entry.failed=true;'))
# Glass fragments/audio, Ammo accept and Peace/YV accept are accepted neighbors; exclude shatter only from standard audio/shared VFX.
Check 'no-gameplay-or-manual-lifetime-replay' (-not ($body -match 'DoShrineEffect|ApplyBenefit|ApplyCost|SetFlag|\.Destroy\(|\.Stop\(|PlayAndDestroyObject|WaitForSeconds|StartCoroutine') -and
    $null -ne $audio -and -not (((Compact $audio.Statement) + $visualBody) -match 'ShatterSystem|ShatterSpriteDisable'))
Check 'normal-completion-releases-next-transaction' ((Compact $methods['NoteShrineReplayDone']).Contains('if(pending.effectDone&&pending.stateApplied&&(!pending.expectRelay||pending.relayReceived))RemovePendingShrine(pending,false);') -and
    (Compact $methods['RemovePendingShrine']).Contains('pendingShrineUses.Remove(pending.txn);') -and (Compact $methods['RequestShrineConsumption']).Contains('uinttxn=NextShrineTxn();'))
Check 'instance-reusability-and-zero-spent-state-kept' ((Compact $methods['MakeShrineReservation']).Contains('advanced!=null?advanced.CanBeReused:rule.reusable') -and
    (Compact $methods['ApplyShrineConsumedLocally']).Contains('if((stateFlags&ShrineRules.StateFlagSpent)==0)returntrue;'))
Check 'audio-progress-is-per-accepted-key' ((Compact $methods['NewShrineAcceptedState']).Contains('newShrineAcceptedState{key=key,') -and
    -not (Compact $methods['NewShrineAcceptedState']).Contains('standardShrineAcceptAttempted') -and $null -ne $coalesce -and -not (Compact $coalesce).Contains('standardShrineAcceptAttempted'))
Check 'curse-marker-visits-every-stat-and-filters-curse' ((Compact $methods['FillShrineCostMarkers']).Contains('if(benefit.statMods!=null)foreach(StatModifiermodifierinbenefit.statMods)if(modifier.statToBoost==PlayerStats.StatType.Curse)markers.benefitIsCurse=true;'))
$classification = Compact $methods['Classify']
Check 'installed-companion-keeps-junk-priority' ($classification.Contains('if(m.junk)returnShrineKind.Junk;') -and $classification.IndexOf('if(m.junk)') -lt $classification.IndexOf('if(m.hasCompanionBenefit)') -and
    (Compact $methods['ShrineMarkersOf']).Contains('markers.junk=advanced.IsJunkShrine;'))
$failed = @($rows | Where-Object { -not $_.passed })
$result = [ordered]@{
    mode = 'Static'; variant = $Variant; sourceDirectory = $SourceDirectory; baselineRevision = $BaselineRevision
    baselineRole = 'metadata-only'; originalPortRevision = '3e6ce642ac7ea8d8a7b8c107582a88173a032154'
    checks = $rows.Count; failures = @($failed | ForEach-Object { $_.name }); results = @($rows)
    languageVersion = 'CSharp5'; compilerInvoked = $false; typeBindingExecuted = $false; clrProductExecuted = $false; nativeExecuted = $false; windowUsed = $false
    boundary = 'Current Parse/AST only, including actual BodySpriteFor/GhostBodyFor cache contract. No CLR product, actual repeated interaction, native late-component lifecycle, Unity attachment, Wwise/audio, pixel, phase or dual-end acceptance. Historical 20/33 and failed baseline results are not rewritten.'
}
$null = New-Item -ItemType Directory -Path $OutputDirectory
[IO.File]::WriteAllText((Join-Path $OutputDirectory 'result.json'), ($result | ConvertTo-Json -Depth 7))
Write-Output ('STANDARD-SHRINE-FEEDBACK-' + $Variant + ' checks=' + $rows.Count + ' failures=' + $failed.Count + ' compiler=false CLR=false native=false')
if ($failed.Count) { exit 1 }
exit 0
