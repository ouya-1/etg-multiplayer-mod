#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$ParserDirectory,
    [ValidateSet('Candidate', 'Baseline', 'WrongHostVerdict', 'WrongClientVerdict', 'LostStoredVerdict', 'WrongKind', 'WrongOwner', 'WrongVerdict', 'EarlySpentReturn', 'AlwaysConsume', 'FailureAsSuccess', 'GhostNoRetry', 'PrematureAttempt', 'NoSpawn', 'WrongOffset', 'WrongAnchor', 'NoParent', 'NoHeight', 'NoAttach', 'NoQuantize')]
    [string]$Variant = 'Candidate',
    [string]$BaselineRevision = 'feadca7103731e567bbab08e5e7b54e3d17d795e',
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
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
[void][Reflection.Assembly]::LoadFrom((Join-Path $ParserDirectory 'Microsoft.CodeAnalysis.dll'))
[void][Reflection.Assembly]::LoadFrom((Join-Path $ParserDirectory 'Microsoft.CodeAnalysis.CSharp.dll'))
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
        WrongKind { 'bool remoteGrantedGlassPrayer = advanced != null && advanced.IsGlassShrine'; 'bool remoteGrantedGlassPrayer = advanced != null && advanced.IsBloodShrine' }
        WrongOwner { "bool remoteGrantedGlassPrayer = advanced != null && advanced.IsGlassShrine`n                && accepted.verdict == ShrineVerdict.Granted && entry.key.slot != entry.lease.localSlot;"; "bool remoteGrantedGlassPrayer = advanced != null && advanced.IsGlassShrine`n                && accepted.verdict == ShrineVerdict.Granted && entry.key.slot == entry.lease.localSlot;" }
        WrongVerdict { "bool remoteGrantedGlassPrayer = advanced != null && advanced.IsGlassShrine`n                && accepted.verdict == ShrineVerdict.Granted && entry.key.slot"; "bool remoteGrantedGlassPrayer = advanced != null && advanced.IsGlassShrine`n                && accepted.verdict == ShrineVerdict.Spent && entry.key.slot" }
        EarlySpentReturn { 'accepted.stateDone = previous.stateDone;'; 'accepted.stateDone = previous.stateDone; return accepted.stateDone;' }
        AlwaysConsume { 'if (!accepted.stateAttempted)'; 'if (true)' }
        FailureAsSuccess { "entry.attempted = true;`n                return false;"; "entry.attempted = true;`n                return true;" }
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
    $parseErrors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($parseErrors.Count) { throw ($parseErrors -join "`n") }
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetCompilationUnitRoot($tree, [Threading.CancellationToken]::None)
    foreach ($method in @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })) { $methods[$method.Identifier.ValueText] = $method }
    foreach ($type in @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] })) { $classes[$type.Identifier.ValueText] = $type }
}
$replay = $methods['ApplyShrineStateReplay']
$body = Compact $replay
$visuals = @($replay.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Statement).Contains('GameObjectghost;')
})
$visual = if ($visuals.Count -eq 1) { $visuals[0] } else { $null }
$visualBody = if ($null -ne $visual) { Compact $visual.Statement } else { '' }
$coalesces = @($replay.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Condition) -ceq 'appliedSpentShrineStates.TryGetValue(entry.shrineId,outprevious)'
})
$coalesce = if ($coalesces.Count -eq 1) { $coalesces[0] } else { $null }
$consumptions = @($replay.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Statement).Contains('accepted.stateDone=ApplyShrineConsumedLocally(')
})
$consumption = if ($consumptions.Count -eq 1) { $consumptions[0] } else { $null }
$failures = @($replay.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Condition) -ceq '!accepted.stateDone'
})
$failure = if ($failures.Count -eq 1) { $failures[0] } else { $null }
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$passed) { $rows.Add([pscustomobject]@{name=$name;passed=$passed}) }
Check 'host-client-and-accepted-keep-real-verdict' ((Compact $methods['PublishShrineDecision']).Contains('NewShrineAcceptedState(key,decision.stateFlags,lease,decision.verdict)') -and
    (Compact $methods['HandleShrineStatePacket']).Contains('NewShrineAcceptedState(key,fields.flags,lease,fields.verdict)') -and
    (Compact $classes['ShrineAcceptedState']).Contains('publicShrineVerdictverdict;') -and (Compact $methods['NewShrineAcceptedState']).Contains('verdict=verdict,'))
Check 'only-granted-glass-observer-uses-authored-effect' ($null -ne $visual -and
    $body.Contains('boolremoteGrantedGlassPrayer=advanced!=null&&advanced.IsGlassShrine&&accepted.verdict==ShrineVerdict.Granted&&entry.key.slot!=entry.lease.localSlot;') -and
    (Compact $visual.Condition) -ceq '(remoteGrantedGlassPrayer||remoteGrantedAmmoPrayer||remoteGrantedReusablePrayer||remoteGrantedStandardPrayer)&&advanced.onPlayerVFX!=null' -and
    $body.Contains('boolremoteGrantedAmmoPrayer=advanced!=null&&ShrineRules.Classify(ShrineMarkersOf(advanced))==ShrineKind.Ammo&&accepted.verdict==ShrineVerdict.Granted&&entry.key.slot!=entry.lease.localSlot;'))
Check 'entry-completion-independent-of-consumption' ($body.Contains('if(entry.attempted)returnentry.done;') -and
    -not $body.Contains('entry.attempted=accepted.stateAttempted') -and -not $body.Contains('accepted.stateAttempted=entry.attempted=true;'))
Check 'coalesced-state-does-not-skip-event' ($null -ne $coalesce -and
    (Compact $coalesce.Statement).Contains('accepted.stateDone=previous.stateDone;') -and
    @($coalesce.Statement.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax] }).Count -eq 0 -and
    $null -ne $coalesce.Else -and (Compact $coalesce.Else.Statement) -ceq 'appliedSpentShrineStates.Add(entry.shrineId,accepted);')
Check 'consume-once-without-ending-pending-visual' ($null -ne $consumption -and (Compact $consumption.Condition) -ceq '!accepted.stateAttempted' -and
    (Compact $consumption.Statement) -ceq '{accepted.stateAttempted=true;accepted.stateDone=ApplyShrineConsumedLocally(entry.shrineId,entry.stateFlags,accepted.shrine,entry.lease);accepted.stateFailed=!accepted.stateDone;}')
Check 'failed-consumption-is-terminal-before-effect' ($null -ne $failure -and $null -ne $visual -and
    (Compact $failure.Statement) -ceq '{entry.attempted=true;returnfalse;}' -and $failure.SpanStart -lt $visual.SpanStart -and $body.Contains('accepted.stateFailed=entry.failed=true;returnfalse;'))
Check 'missing-owner-ghost-or-body-defers-after-consumption' ($null -ne $visual -and $null -ne $consumption -and $visual.SpanStart -gt $consumption.SpanStart -and
    $visualBody.Contains('if(!ghosts.TryGetValue(entry.key.slot,outghost)||ghost==null)returnfalse;') -and
    $visualBody.Contains('tk2dBaseSpritebody=BodySpriteFor(entry.key.slot,ghost);if(body==null)returnfalse;'))
Check 'attempt-starts-after-dependencies-and-before-spawn' ($null -ne $visual -and
    $visualBody.IndexOf('entry.attempted=true;') -gt $visualBody.IndexOf('if(body==null)') -and $visualBody.Contains('entry.attempted=true;GameObjecteffect=') -and $body.EndsWith('entry.attempted=true;returntrue;}'))
Check 'spawns-authored-prayer-prefab-once' ($visualBody.Contains('GameObjecteffect=SpawnManager.SpawnVFX(advanced.onPlayerVFX);') -and ([regex]::Matches($visualBody, 'SpawnManager\.SpawnVFX\(').Count -eq 1))
Check 'original-center-offset-and-anchor' ($visualBody.Contains('sprite.PlaceAtPositionByAnchor(body.WorldCenter.ToVector3ZUp()+advanced.playerVFXOffset,tk2dBaseSprite.Anchor.MiddleCenter);'))
Check 'original-parent-height-renderer-and-quantization' ($visualBody.Contains('effect.transform.parent=ghost.transform;sprite.HeightOffGround=0.2f;body.AttachRenderer(sprite);sprite.transform.localPosition=sprite.transform.localPosition.QuantizeFloor(0.0625f);'))
Check 'existing-refill-failure-and-owner-scope-kept' ((Compact $methods['QueueShrineReplay']).Contains('entry.attempted||entry.done||entry.failed') -and
    (Compact $methods['QueueShrineReplay']).Contains('!ShrineLeaseCurrent(entry.lease)') -and (Compact $methods['RefillShrineReplays']).Contains('QueueShrineReplay(RenewShrineReplay(accepted.stateReplay));') -and
    (Compact $methods['DrainShrineReplays']).Contains('elseif(entry.attempted)entry.failed=true;') -and (Compact $methods['EnqueueShrineReplay']).Contains('if(entry.done){NoteShrineReplayDone(entry);returntrue;}'))
# The combined candidate also contains #677 fragments and #685 audio; those are not forbidden by this prayer contract.
Check 'no-gameplay-shatter-or-manual-lifetime-replay' (-not ($body -match 'DoShrineEffect|ApplyBenefit|ApplyCost|SetFlag|\.Destroy\(|\.Stop\(|PlayAndDestroyObject|WaitForSeconds|StartCoroutine'))
$failed = @($rows | Where-Object { -not $_.passed })
$result = [ordered]@{
    mode='Static'; variant=$Variant; sourceDirectory=$SourceDirectory; parserDirectory=$ParserDirectory; baselineRevision=$BaselineRevision
    checks=$rows.Count; failures=@($failed | ForEach-Object { $_.name }); results=@($rows)
    languageVersion='CSharp5'; compilerInvoked=$false; typeBindingExecuted=$false; clrProductExecuted=$false; nativeExecuted=$false; windowUsed=$false
    boundary='Parse/AST only. No CLR product, Unity attachment, native pixels, animation timing, actor motion, loot, or dual-end acceptance.'
}
$null = New-Item -ItemType Directory -Path $OutputDirectory
[IO.File]::WriteAllText((Join-Path $OutputDirectory 'result.json'), ($result | ConvertTo-Json -Depth 7))
Write-Output ('GLASS-SHRINE-PRAYER-' + $Variant + ' checks=' + $rows.Count + ' failures=' + $failed.Count + ' compiler=false CLR=false native=false')
if ($failed.Count) { exit 1 }
exit 0
