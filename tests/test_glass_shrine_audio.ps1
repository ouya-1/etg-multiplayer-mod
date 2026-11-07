#requires -Version 7.0
param(
    [string]$SourceDirectory = '',
    [ValidateSet('Candidate', 'Baseline', 'WrongHostVerdict', 'WrongClientVerdict', 'LostStoredVerdict', 'WrongKind', 'WrongVerdict', 'WrongOwner', 'NoSuccessGate', 'NoMirror', 'NoCrystal', 'NoAccept', 'WrongOrder', 'WrongEmitter', 'NoAttemptGate', 'EarlySpentReturn', 'AlwaysConsume', 'WrongFailureReturn', 'WrongTargetResult')]
    [string]$Variant = 'Candidate',
    [string]$BaselineRevision = '8437eb87441ee3425a113518ee240a8abcd7e7be',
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
        WrongKind { 'advanced.IsGlassShrine'; 'advanced.IsBloodShrine' }
        WrongVerdict { 'accepted.verdict == ShrineVerdict.Granted'; 'accepted.verdict == ShrineVerdict.Spent' }
        WrongOwner { 'entry.key.slot != entry.lease.localSlot'; 'entry.key.slot == entry.lease.localSlot' }
        NoSuccessGate { 'accepted.stateDone && advanced != null'; 'advanced != null' }
        NoMirror { 'AkSoundEngine.PostEvent("Play_OBJ_mirror_shatter_01", advanced.gameObject);'; ';' }
        NoCrystal { 'AkSoundEngine.PostEvent("Play_OBJ_crystal_shatter_01", advanced.gameObject);'; ';' }
        NoAccept { 'AkSoundEngine.PostEvent("Play_OBJ_shrine_accept_01", advanced.gameObject);'; ';' }
        WrongOrder { "AkSoundEngine.PostEvent(`"Play_OBJ_mirror_shatter_01`", advanced.gameObject);`n                AkSoundEngine.PostEvent(`"Play_OBJ_crystal_shatter_01`", advanced.gameObject);"; "AkSoundEngine.PostEvent(`"Play_OBJ_crystal_shatter_01`", advanced.gameObject);`n                AkSoundEngine.PostEvent(`"Play_OBJ_mirror_shatter_01`", advanced.gameObject);" }
        WrongEmitter { 'AkSoundEngine.PostEvent("Play_OBJ_mirror_shatter_01", advanced.gameObject);'; 'AkSoundEngine.PostEvent("Play_OBJ_mirror_shatter_01", advanced.transform.parent.gameObject);' }
        NoAttemptGate { 'if (accepted.stateAttempted) return accepted.stateDone;'; 'if (false) return accepted.stateDone;' }
        EarlySpentReturn { 'accepted.stateDone = previous.stateDone;'; 'accepted.stateDone = previous.stateDone; return accepted.stateDone;' }
        AlwaysConsume { 'if (!accepted.stateAttempted)'; 'if (true)' }
        WrongFailureReturn { "accepted.stateFailed = entry.failed = true;`n                        return false;"; "accepted.stateFailed = entry.failed = true;`n                        return true;" }
        WrongTargetResult { 'if (!ShrineReplayTargetCurrent(entry) || shrineNativeInvocation != null) return false;'; 'if (!ShrineReplayTargetCurrent(entry) || shrineNativeInvocation != null) return true;' }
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
$audioBlocks = @($replay.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Condition).Contains('advanced!=null')
})
$audio = if ($audioBlocks.Count -eq 1) { $audioBlocks[0] } else { $null }
$posts = @()
if ($null -ne $audio) {
    $posts = @($audio.Statement.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
        $_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        (Compact $_.Expression.Expression) -ceq 'AkSoundEngine.PostEvent'
    } | ForEach-Object { $_.Expression })
}
$events = @($posts | ForEach-Object { $_.ArgumentList.Arguments[0].Expression.Token.ValueText })
$emitters = @($posts | ForEach-Object { Compact $_.ArgumentList.Arguments[1].Expression })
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
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$passed) { $rows.Add([pscustomobject]@{name=$name;passed=$passed}) }
Check 'host-keeps-real-verdict' ((Compact $methods['PublishShrineDecision']).Contains('NewShrineAcceptedState(key,decision.stateFlags,lease,decision.verdict)'))
Check 'client-keeps-real-verdict' ((Compact $methods['HandleShrineStatePacket']).Contains('NewShrineAcceptedState(key,fields.flags,lease,fields.verdict)'))
Check 'accepted-stores-required-verdict' ((Compact $classes['ShrineAcceptedState']).Contains('publicShrineVerdictverdict;') -and
    (Compact $methods['NewShrineAcceptedState'].ParameterList).Contains('ShrineVerdictverdict') -and
    (Compact $methods['NewShrineAcceptedState']).Contains('verdict=verdict,'))
Check 'only-successful-glass-granted-observer-posts' ($null -ne $audio -and
    (Compact $audio.Condition) -ceq 'accepted.stateDone&&advanced!=null&&advanced.IsGlassShrine&&accepted.verdict==ShrineVerdict.Granted&&entry.key.slot!=entry.lease.localSlot')
Check 'three-original-events-once-in-order' (($events -join ',') -ceq 'Play_OBJ_mirror_shatter_01,Play_OBJ_crystal_shatter_01,Play_OBJ_shrine_accept_01')
Check 'original-advanced-component-emitter' ($posts.Count -gt 0 -and @($emitters | Where-Object { $_ -cne 'advanced.gameObject' }).Count -eq 0)
Check 'same-accepted-attempt-returns-before-consumption' ($body.Contains('entry.attempted=accepted.stateAttempted;if(accepted.stateAttempted)returnaccepted.stateDone;'))
Check 'coalesced-terminal-state-keeps-success-event' ($null -ne $coalesce -and
    (Compact $coalesce.Statement).Contains('accepted.stateDone=previous.stateDone;') -and
    @($coalesce.Statement.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax] }).Count -eq 0 -and
    $null -ne $coalesce.Else -and (Compact $coalesce.Else.Statement) -ceq 'appliedSpentShrineStates.Add(entry.shrineId,accepted);')
Check 'consumption-is-once-before-audio' ($null -ne $consumption -and $null -ne $audio -and
    (Compact $consumption.Condition) -ceq '!accepted.stateAttempted' -and $consumption.SpanStart -lt $audio.SpanStart -and
    (Compact $consumption.Statement) -ceq '{accepted.stateAttempted=entry.attempted=true;accepted.stateDone=ApplyShrineConsumedLocally(entry.shrineId,entry.stateFlags,accepted.shrine,entry.lease);accepted.stateFailed=!accepted.stateDone;}')
Check 'conflict-and-consumption-failure-stay-failed' ($body.Contains('accepted.stateFailed=entry.failed=true;returnfalse;') -and $body.EndsWith('returnaccepted.stateDone;}'))
Check 'target-lease-queue-and-completion-contract-kept' ($body.Contains('if(!ShrineReplayTargetCurrent(entry)||shrineNativeInvocation!=null)returnfalse;') -and
    (Compact $methods['QueueShrineReplay']).Contains('entry.attempted||entry.done||entry.failed') -and
    (Compact $methods['QueueShrineReplay']).Contains('!ShrineLeaseCurrent(entry.lease)') -and
    (Compact $methods['EnqueueShrineReplay']).Contains('if(entry.done){NoteShrineReplayDone(entry);returntrue;}'))
Check 'no-gameplay-visual-or-second-audio-transport' (-not ($body -match 'DoShrineEffect|ApplyBenefit|ApplyCost|SetFlag|SpawnVFX|ShatterSystem|ShatterSpriteDisable|StartCoroutine|PostAuthoredAudio|BuildUse|BuildState'))
$failed = @($rows | Where-Object { -not $_.passed })
$result = [ordered]@{
    mode = 'Static'; variant = $Variant; sourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
    baselineRevision = $BaselineRevision; checks = $rows.Count; failures = @($failed | ForEach-Object { $_.name }); results = @($rows)
    languageVersion = 'CSharp5'; compilerInvoked = $false; typeBindingExecuted = $false; clrProductExecuted = $false
    nativeExecuted = $false; windowUsed = $false
    boundary = 'Parse/AST only. No game assembly execution, CLR model, Wwise playback, audible or spatial result, packet phase, visual timing, loot, or dual-end acceptance.'
}
$null = New-Item -ItemType Directory -Path $OutputDirectory
$result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'result.json') -Encoding utf8NoBOM
Write-Output ('GLASS-SHRINE-AUDIO-' + $Variant + ' checks=' + $rows.Count + ' failures=' + $failed.Count + ' compiler=false CLR=false native=false')
if ($failed.Count) { exit 1 }
exit 0
