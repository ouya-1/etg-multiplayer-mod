#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$ParserDirectory,
    [ValidateSet('Candidate', 'Baseline', 'OriginalCandidate', 'NoHide', 'NoActivate', 'NoPlay', 'WrongKind', 'NoNativeDoneGate', 'WrongVerdict', 'NoSuccessGate', 'EarlySpentReturn', 'AlwaysConsume', 'WrongHostVerdict', 'WrongClientVerdict', 'LostStoredVerdict')]
    [string]$Variant = 'Candidate',
    [string]$BaselineRevision = '2764a75e045f07be7c869895a00b52a6ba74c3a7',
    [string]$OriginalCandidateRevision = '39896e1a6cb5f5d8072fb539b959b83ec50c3495',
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
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Compact($node) { return [regex]::Replace($node.ToString(), '\s+', '') }
$sources = @{}
foreach ($filename in @('EtgMultiplayerShrineTransactions.cs', 'EtgMultiplayerShrines.cs')) {
    $sources[$filename] = if ($Variant -in @('Baseline', 'OriginalCandidate')) {
        $revision = if ($Variant -eq 'Baseline') { $BaselineRevision } else { $OriginalCandidateRevision }
        $baseline = @(& git -C $project show ($revision + ':src/' + $filename)) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw 'Cannot read baseline product.' }
        $baseline
    } else { [IO.File]::ReadAllText((Join-Path $SourceDirectory $filename)) }
}
if ($Variant -notin @('Candidate', 'Baseline', 'OriginalCandidate')) {
    $filename = if ($Variant -eq 'WrongClientVerdict') { 'EtgMultiplayerShrines.cs' } else { 'EtgMultiplayerShrineTransactions.cs' }
    $from, $to = switch ($Variant) {
        NoHide { 'advanced.ShatterSpriteDisable.renderer.enabled = false;'; ';' }
        NoActivate { 'advanced.ShatterSystem.SetActive(true);'; ';' }
        NoPlay { 'advanced.ShatterSystem.GetComponent<ParticleSystem>().Play();'; ';' }
        WrongKind { 'advanced.IsGlassShrine && advanced.ShattersOnUse'; 'advanced.IsBloodShrine && advanced.ShattersOnUse' }
        NoNativeDoneGate { '&& !advanced.ShatterSystem.activeSelf'; '' }
        WrongVerdict { 'accepted.verdict == ShrineVerdict.Granted && !advanced.ShatterSystem.activeSelf'; 'accepted.verdict == ShrineVerdict.Spent && !advanced.ShatterSystem.activeSelf' }
        NoSuccessGate { 'accepted.stateDone && (entry.stateFlags & ShrineRules.StateFlagSpent) != 0'; 'true && (entry.stateFlags & ShrineRules.StateFlagSpent) != 0' }
        EarlySpentReturn { 'accepted.stateDone = previous.stateDone;'; 'accepted.stateDone = previous.stateDone; return accepted.stateDone;' }
        AlwaysConsume { 'if (!accepted.stateAttempted)'; 'if (true)' }
        WrongHostVerdict { 'NewShrineAcceptedState(key, decision.stateFlags, lease, decision.verdict)'; 'NewShrineAcceptedState(key, decision.stateFlags, lease, ShrineVerdict.Spent)' }
        WrongClientVerdict { 'NewShrineAcceptedState(key, fields.flags, lease, fields.verdict)'; 'NewShrineAcceptedState(key, fields.flags, lease, ShrineVerdict.Granted)' }
        LostStoredVerdict { 'verdict = verdict, '; '' }
    }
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
$gates = @($replay.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString().Contains('StateFlagSpent') -and $_.Statement.ToString().Contains('advanced.ShattersOnUse')
})
$gate = if ($gates.Count -eq 1) { $gates[0] } else { $null }
$visuals = @($replay.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString().Contains('advanced.ShattersOnUse')
})
$visual = if ($visuals.Count -eq 1) { $visuals[0] } else { $null }
$emissions = if ($null -ne $visual) { @($visual.Statement.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] }) } else { @() }
$emission = if ($emissions.Count -eq 1) { $emissions[0] } else { $null }
$coalesces = @($replay.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Condition) -ceq 'appliedSpentShrineStates.TryGetValue(entry.shrineId,outprevious)'
})
$coalesce = if ($coalesces.Count -eq 1) { $coalesces[0] } else { $null }
$consumptions = @($replay.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Condition) -ceq '!accepted.stateAttempted'
})
$consumption = if ($consumptions.Count -eq 1) { $consumptions[0] } else { $null }
$hides = @($replay.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and (Compact $_) -ceq 'advanced.ShatterSpriteDisable.renderer.enabled=false;'
})
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$passed) { $rows.Add([pscustomobject]@{name=$name;passed=$passed}) }
Check 'successful-spent-gate-after-consumption' ($null -ne $gate -and (Compact $gate.Condition) -ceq 'accepted.stateDone&&(entry.stateFlags&ShrineRules.StateFlagSpent)!=0' -and
    $body.IndexOf((Compact $gate)) -gt $body.IndexOf('accepted.stateFailed=!accepted.stateDone;'))
Check 'glass-authored-state-scope' ($null -ne $visual -and $null -ne $gate -and $body.Contains('AdvancedShrineControlleradvanced=accepted.shrineasAdvancedShrineController;') -and
    (Compact $visual.Condition) -ceq 'advanced!=null&&advanced.IsGlassShrine&&advanced.ShattersOnUse' -and $visual.Parent.Parent -eq $gate)
Check 'authored-top-hidden-before-emission-branch' ($hides.Count -eq 1 -and $null -ne $emission -and $null -ne $visual -and $hides[0].Parent -eq $visual.Statement -and $hides[0].SpanStart -lt $emission.SpanStart)
Check 'only-granted-and-unplayed-system-emits' ($null -ne $emission -and $null -ne $visual -and
    (Compact $emission.Condition) -ceq 'accepted.verdict==ShrineVerdict.Granted&&!advanced.ShatterSystem.activeSelf' -and $emission.Parent -eq $visual.Statement)
Check 'activate-then-play-authored-system' ($null -ne $emission -and (Compact $emission.Statement) -ceq '{advanced.ShatterSystem.SetActive(true);advanced.ShatterSystem.GetComponent<ParticleSystem>().Play();}')
Check 'coalesced-state-still-reaches-first-event' ($null -ne $coalesce -and (Compact $coalesce.Statement).Contains('accepted.stateDone=previous.stateDone;') -and
    @($coalesce.Statement.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax] }).Count -eq 0 -and
    $null -ne $coalesce.Else -and (Compact $coalesce.Else.Statement) -ceq 'appliedSpentShrineStates.Add(entry.shrineId,accepted);')
# Prayer dependency retries keep the entry pending; consumption and feedback each have their own once-only progress.
Check 'same-entry-dedupe-and-once-only-consumption' ($body.Contains('if(entry.attempted)returnentry.done;') -and $body.Contains('if(!accepted.stateFeedbackAttempted){accepted.stateFeedbackAttempted=true;') -and
    $null -ne $consumption -and (Compact $consumption.Statement) -ceq '{accepted.stateAttempted=true;accepted.stateDone=ApplyShrineConsumedLocally(entry.shrineId,entry.stateFlags,accepted.shrine,entry.lease);accepted.stateFailed=!accepted.stateDone;}')
Check 'consumption-result-without-benefit-or-lifetime-clone' ($body.Contains('accepted.stateDone=ApplyShrineConsumedLocally(entry.shrineId,entry.stateFlags,accepted.shrine,entry.lease);accepted.stateFailed=!accepted.stateDone;') -and
    $body.Contains('if(!accepted.stateDone){entry.attempted=true;returnfalse;}') -and $body.EndsWith('entry.attempted=true;returntrue;}') -and
    -not ($body -match 'DoShrineEffect|ApplyBenefit|ApplyCost|SetFlag|Instantiate|Destroy|Stop\(|Clear\(|\.Simulate\('))
Check 'host-and-client-retain-state-replay-path' ((Compact $methods['PublishShrineDecision']).Contains('if(applyNativeState){EnqueueShrineReplay(key,decision.stateFlags,false,IntVector2.Zero,ShrineOutcome.None,lease);}') -and
    (Compact $methods['HandleShrineStatePacket']).Contains('EnqueueShrineReplay(key,fields.flags,false,IntVector2.Zero,ShrineOutcome.None,lease);') -and
    (Compact $methods['DrainShrineReplays']).Contains('entry.spawn?ReplayShrineOutcome(entry):ApplyShrineStateReplay(entry)'))
Check 'host-keeps-authoritative-verdict' ((Compact $methods['PublishShrineDecision']).Contains('NewShrineAcceptedState(key,decision.stateFlags,lease,decision.verdict)'))
Check 'client-keeps-received-verdict' ((Compact $methods['HandleShrineStatePacket']).Contains('NewShrineAcceptedState(key,fields.flags,lease,fields.verdict)'))
Check 'accepted-state-stores-verdict' ((Compact $classes['ShrineAcceptedState']).Contains('publicShrineVerdictverdict;') -and
    (Compact $methods['NewShrineAcceptedState'].ParameterList).Contains('ShrineVerdictverdict') -and (Compact $methods['NewShrineAcceptedState'].Body).Contains('verdict=verdict,'))
$failed = @($rows | Where-Object { -not $_.passed })
$result = [ordered]@{
    mode='Static'; variant=$Variant; sourceDirectory=$SourceDirectory; parserDirectory=$ParserDirectory
    baselineRevision=$BaselineRevision; originalCandidateRevision=$OriginalCandidateRevision; checks=$rows.Count; failures=@($failed | ForEach-Object { $_.name }); results=@($rows)
    languageVersion='CSharp5'; compilerInvoked=$false; typeBindingExecuted=$false; clrProductExecuted=$false; nativeExecuted=$false; windowUsed=$false
    boundary='Parse/AST only. Current combined contract retains #677 hide/fragment predicates, ordinary Spent and repeat-first distinction. No type binding, CLR model, Unity particles, native pixels, timing, loot, or dual-end acceptance.'
}
$null = New-Item -ItemType Directory -Path $OutputDirectory
[IO.File]::WriteAllText((Join-Path $OutputDirectory 'result.json'), ($result | ConvertTo-Json -Depth 7))
Write-Output ('GLASS-SHRINE-SHATTER-' + $Variant + ' checks=' + $rows.Count + ' failures=' + $failed.Count + ' compiler=false CLR=false native=false')
if ($failed.Count) { exit 1 }
exit 0
