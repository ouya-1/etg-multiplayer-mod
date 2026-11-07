#requires -Version 7.0
param(
    [string]$SourceDirectory = '',
    [ValidateSet('Candidate', 'Baseline', 'WrongHostVerdict', 'WrongClientVerdict', 'LostStoredVerdict', 'WrongKind', 'WrongOwner', 'WrongVerdict', 'EarlySpentReturn', 'AlwaysConsume', 'FailureAsSuccess', 'RepeatAudio', 'NoAudioResume', 'AudioWaitsForGhost', 'NoAccept', 'WrongEmitter', 'GhostNoRetry', 'PrematureAttempt', 'NoSpawn', 'WrongOffset', 'WrongAnchor', 'NoParent', 'NoHeight', 'NoAttach', 'NoQuantize')]
    [string]$Variant = 'Candidate',
    [string]$BaselineRevision = 'fb92a9be868e1c2d102d5d908ecaf6713d86ff0c',
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
if (-not $OutputDirectory.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be inside TEMP.' }
if (Test-Path -LiteralPath $OutputDirectory) { throw 'OutputDirectory already exists.' }
$ancestor = [IO.DirectoryInfo]::new($OutputDirectory)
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
foreach ($filename in @('EtgMultiplayerShrineTransactions.cs', 'EtgMultiplayerShrines.cs')) {
    $sources[$filename] = if ($Variant -eq 'Baseline') {
        $baseline = @(& git -C $project show ($BaselineRevision + ':src/' + $filename)) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw 'Cannot read baseline product.' }
        $baseline
    } else { [IO.File]::ReadAllText((Join-Path $SourceDirectory $filename)) }
}
if ($Variant -notin @('Candidate', 'Baseline')) {
    $filename = if ($Variant -eq 'WrongClientVerdict') { 'EtgMultiplayerShrines.cs' } else { 'EtgMultiplayerShrineTransactions.cs' }
    $from, $to = switch ($Variant) {
        WrongHostVerdict { 'NewShrineAcceptedState(key, decision.stateFlags, lease, decision.verdict)'; 'NewShrineAcceptedState(key, decision.stateFlags, lease, ShrineVerdict.Spent)' }
        WrongClientVerdict { 'NewShrineAcceptedState(key, fields.flags, lease, fields.verdict)'; 'NewShrineAcceptedState(key, fields.flags, lease, ShrineVerdict.Granted)' }
        LostStoredVerdict { 'verdict = verdict, '; '' }
        WrongKind { '== ShrineKind.Ammo'; '== ShrineKind.Peace' }
        WrongOwner { 'entry.key.slot != entry.lease.localSlot'; 'entry.key.slot == entry.lease.localSlot' }
        WrongVerdict { 'accepted.verdict == ShrineVerdict.Granted'; 'accepted.verdict == ShrineVerdict.Spent' }
        EarlySpentReturn { 'accepted.stateDone = previous.stateDone;'; 'accepted.stateDone = previous.stateDone; return accepted.stateDone;' }
        AlwaysConsume { 'if (!accepted.stateAttempted)'; 'if (true)' }
        FailureAsSuccess { "entry.attempted = true;`n                return false;"; "entry.attempted = true;`n                return true;" }
        RepeatAudio { 'if (!accepted.ammoAcceptAttempted)'; 'if (true)' }
        NoAudioResume { 'entry.attempted = false;'; ';' }
        AudioWaitsForGhost { 'if (!accepted.ammoAcceptAttempted)'; 'if (!accepted.ammoAcceptAttempted && ghosts.ContainsKey(entry.key.slot))' }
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
    }
    $sources[$filename] = $sources[$filename].Replace("`r`n", "`n")
    if ([regex]::Matches($sources[$filename], [regex]::Escape($from)).Count -ne 1) { throw 'Mutation site not unique.' }
    $sources[$filename] = $sources[$filename].Replace($from, $to)
}
$methods = @{}
$classes = @{}
foreach ($filename in $sources.Keys) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($sources[$filename], $options)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw ($errors -join "`n") }
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetCompilationUnitRoot($tree, [Threading.CancellationToken]::None)
    foreach ($method in @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })) {
        $methods[$method.Identifier.ValueText] = $method
    }
    foreach ($type in @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] })) {
        $classes[$type.Identifier.ValueText] = $type
    }
}
$replay = $methods['ApplyShrineStateReplay']
$body = Compact $replay
$feedbacks = @($replay.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Statement).Contains('GameObjectghost;')
})
$feedback = if ($feedbacks.Count -eq 1) { $feedbacks[0] } else { $null }
$audio = $null
$visual = $null
if ($null -ne $feedback) {
    foreach ($statement in $feedback.Statement.Statements) {
        if ($statement -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax]) { continue }
        if ((Compact $statement).Contains('ammoAcceptAttempted')) { $audio = $statement }
        if ((Compact $statement.Statement).Contains('GameObjectghost;')) { $visual = $statement }
    }
}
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
$posts = @($replay.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and (Compact $_.Expression) -ceq 'AkSoundEngine.PostEvent'
})
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$passed) { $rows.Add([pscustomobject]@{name=$name;passed=$passed}) }
Check 'real-verdict-from-both-producers' ((Compact $methods['PublishShrineDecision']).Contains('NewShrineAcceptedState(key,decision.stateFlags,lease,decision.verdict)') -and
    (Compact $methods['HandleShrineStatePacket']).Contains('NewShrineAcceptedState(key,fields.flags,lease,fields.verdict)') -and
    (Compact $classes['ShrineAcceptedState']).Contains('publicShrineVerdictverdict;') -and
    (Compact $methods['NewShrineAcceptedState']).Contains('verdict=verdict,'))
Check 'only-granted-ammo-observer' ($null -ne $feedback -and (Compact $feedback.Condition) -ceq
    'advanced!=null&&ShrineRules.Classify(ShrineMarkersOf(advanced))==ShrineKind.Ammo&&accepted.verdict==ShrineVerdict.Granted&&entry.key.slot!=entry.lease.localSlot')
Check 'entry-independent-of-consumption' ($body.Contains('if(entry.attempted)returnentry.done;') -and
    -not $body.Contains('entry.attempted=accepted.stateAttempted') -and -not $body.Contains('accepted.stateAttempted=entry.attempted=true;'))
Check 'coalesced-state-does-not-swallow-live' ($null -ne $coalesce -and
    (Compact $coalesce.Statement).Contains('accepted.stateDone=previous.stateDone;') -and
    @($coalesce.Statement.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax] }).Count -eq 0 -and
    $null -ne $coalesce.Else -and (Compact $coalesce.Else.Statement) -ceq 'appliedSpentShrineStates.Add(entry.shrineId,accepted);')
Check 'consume-once-before-feedback' ($null -ne $consumption -and (Compact $consumption.Condition) -ceq '!accepted.stateAttempted' -and
    (Compact $consumption.Statement) -ceq '{accepted.stateAttempted=true;accepted.stateDone=ApplyShrineConsumedLocally(entry.shrineId,entry.stateFlags,accepted.shrine,entry.lease);accepted.stateFailed=!accepted.stateDone;}')
Check 'failed-consumption-remains-terminal' ($null -ne $failure -and $null -ne $feedback -and
    (Compact $failure.Statement) -ceq '{entry.attempted=true;returnfalse;}' -and $failure.SpanStart -lt $feedback.SpanStart -and
    $body.Contains('accepted.stateFailed=entry.failed=true;returnfalse;'))
Check 'audio-progress-independent-before-ghost' ($null -ne $audio -and $null -ne $visual -and
    (Compact $classes['ShrineAcceptedState']).Contains('publicboolammoAcceptAttempted;') -and
    (Compact $audio.Condition) -ceq '!accepted.ammoAcceptAttempted' -and $audio.SpanStart -lt $visual.SpanStart -and
    (Compact $audio.Statement.Statements[0]) -ceq 'entry.attempted=accepted.ammoAcceptAttempted=true;' -and
    (Compact $audio.Statement.Statements[$audio.Statement.Statements.Count - 1]) -ceq 'entry.attempted=false;')
Check 'one-authored-accept-on-original-emitter' ($posts.Count -eq 1 -and
    (Compact $posts[0]) -ceq 'AkSoundEngine.PostEvent("Play_OBJ_shrine_accept_01",advanced.gameObject)')
Check 'missing-ghost-or-body-defers-only-prayer' ($null -ne $visual -and $null -ne $consumption -and
    $visual.SpanStart -gt $consumption.SpanStart -and (Compact $visual.Condition) -ceq 'advanced.onPlayerVFX!=null' -and
    $visualBody.Contains('if(!ghosts.TryGetValue(entry.key.slot,outghost)||ghost==null)returnfalse;') -and
    $visualBody.Contains('tk2dBaseSpritebody=BodySpriteFor(entry.key.slot,ghost);if(body==null)returnfalse;'))
Check 'visual-attempt-starts-after-dependencies' ($null -ne $visual -and
    $visualBody.IndexOf('entry.attempted=true;') -gt $visualBody.IndexOf('if(body==null)') -and
    $visualBody.Contains('entry.attempted=true;GameObjecteffect=') -and $body.EndsWith('entry.attempted=true;returntrue;}'))
Check 'spawn-authored-prayer-once' ($visualBody.Contains('GameObjecteffect=SpawnManager.SpawnVFX(advanced.onPlayerVFX);') -and
    [regex]::Matches($visualBody, 'SpawnManager\.SpawnVFX\(').Count -eq 1)
Check 'original-center-offset-anchor' ($visualBody.Contains('sprite.PlaceAtPositionByAnchor(body.WorldCenter.ToVector3ZUp()+advanced.playerVFXOffset,tk2dBaseSprite.Anchor.MiddleCenter);'))
Check 'original-parent-height-attach-quantize' ($visualBody.Contains('effect.transform.parent=ghost.transform;sprite.HeightOffGround=0.2f;body.AttachRenderer(sprite);sprite.transform.localPosition=sprite.transform.localPosition.QuantizeFloor(0.0625f);'))
Check 'existing-entry-refill-and-failure-contract' ((Compact $methods['QueueShrineReplay']).Contains('entry.attempted||entry.done||entry.failed') -and
    (Compact $methods['QueueShrineReplay']).Contains('!ShrineLeaseCurrent(entry.lease)') -and
    (Compact $methods['RefillShrineReplays']).Contains('QueueShrineReplay(RenewShrineReplay(accepted.stateReplay));') -and
    (Compact $methods['RenewShrineReplay']).Contains('if(entry==null||entry.attempted||entry.done||entry.failed)returnentry;') -and
    (Compact $methods['EnqueueShrineReplay']).Contains('ShrineReplayEntryentry=spawn?accepted.outcomeReplay:accepted.stateReplay;') -and
    (Compact $methods['DrainShrineReplays']).Contains('elseif(entry.attempted)entry.failed=true;'))
Check 'no-gameplay-shatter-or-manual-lifetime-replay' (-not ($body -match 'DoShrineEffect|ApplyBenefit|ApplyCost|SetFlag|ShatterSystem|ShatterSpriteDisable|\.Destroy\(|\.Stop\(|PlayAndDestroyObject|WaitForSeconds|StartCoroutine'))
$failed = @($rows | Where-Object { -not $_.passed })
$result = [ordered]@{
    mode = 'Static'; variant = $Variant; sourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
    baselineRevision = $BaselineRevision; checks = $rows.Count; failures = @($failed | ForEach-Object { $_.name }); results = @($rows)
    languageVersion = 'CSharp5'; compilerInvoked = $false; typeBindingExecuted = $false; clrProductExecuted = $false
    nativeExecuted = $false; windowUsed = $false
    boundary = 'Parse/AST only. No CLR product, game assembly, native attachment, audio, pixel, phase or dual-end acceptance.'
}
$null = New-Item -ItemType Directory -Path $OutputDirectory
$result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'result.json') -Encoding utf8NoBOM
Write-Output ('AMMO-SHRINE-FEEDBACK-' + $Variant + ' checks=' + $rows.Count + ' failures=' + $failed.Count + ' compiler=false CLR=false native=false')
if ($failed.Count) { exit 1 }
exit 0
