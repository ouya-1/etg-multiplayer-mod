#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$ParserDirectory,
    [ValidateSet('Candidate', 'Baseline', 'WrongHostVerdict', 'WrongClientVerdict', 'LostStoredVerdict', 'WrongKind', 'WrongVerdict', 'WrongOwner', 'NoSuccessGate', 'NoMirror', 'NoCrystal', 'NoAccept', 'WrongOrder', 'WrongEmitter', 'NoAttemptGate', 'EarlySpentReturn', 'AlwaysConsume', 'WrongFailureReturn', 'WrongTargetResult')]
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
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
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
        WrongVerdict { "bool remoteGrantedGlassPrayer = advanced != null && advanced.IsGlassShrine`n                && accepted.verdict == ShrineVerdict.Granted && entry.key.slot"; "bool remoteGrantedGlassPrayer = advanced != null && advanced.IsGlassShrine`n                && accepted.verdict == ShrineVerdict.Spent && entry.key.slot" }
        WrongOwner { "bool remoteGrantedGlassPrayer = advanced != null && advanced.IsGlassShrine`n                && accepted.verdict == ShrineVerdict.Granted && entry.key.slot != entry.lease.localSlot;"; "bool remoteGrantedGlassPrayer = advanced != null && advanced.IsGlassShrine`n                && accepted.verdict == ShrineVerdict.Granted && entry.key.slot == entry.lease.localSlot;" }
        NoSuccessGate { 'if (!accepted.stateDone)'; 'if (false)' }
        NoMirror { 'AkSoundEngine.PostEvent("Play_OBJ_mirror_shatter_01", advanced.gameObject);'; ';' }
        NoCrystal { 'AkSoundEngine.PostEvent("Play_OBJ_crystal_shatter_01", advanced.gameObject);'; ';' }
        NoAccept { "AkSoundEngine.PostEvent(`"Play_OBJ_crystal_shatter_01`", advanced.gameObject);`n                    AkSoundEngine.PostEvent(`"Play_OBJ_shrine_accept_01`", advanced.gameObject);"; 'AkSoundEngine.PostEvent("Play_OBJ_crystal_shatter_01", advanced.gameObject);' }
        WrongOrder { "AkSoundEngine.PostEvent(`"Play_OBJ_mirror_shatter_01`", advanced.gameObject);`n                    AkSoundEngine.PostEvent(`"Play_OBJ_crystal_shatter_01`", advanced.gameObject);"; "AkSoundEngine.PostEvent(`"Play_OBJ_crystal_shatter_01`", advanced.gameObject);`n                    AkSoundEngine.PostEvent(`"Play_OBJ_mirror_shatter_01`", advanced.gameObject);" }
        WrongEmitter { 'AkSoundEngine.PostEvent("Play_OBJ_mirror_shatter_01", advanced.gameObject);'; 'AkSoundEngine.PostEvent("Play_OBJ_mirror_shatter_01", advanced.transform.parent.gameObject);' }
        NoAttemptGate { 'if (entry.attempted) return entry.done;'; 'if (false) return entry.done;' }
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
    $parseErrors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($parseErrors.Count) { throw ($parseErrors -join "`n") }
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetCompilationUnitRoot($tree, [Threading.CancellationToken]::None)
    foreach ($method in @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })) { $methods[$method.Identifier.ValueText] = $method }
    foreach ($type in @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] })) { $classes[$type.Identifier.ValueText] = $type }
}
$replay = $methods['ApplyShrineStateReplay']
$body = Compact $replay
$audioBlocks = @($replay.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Condition) -ceq 'remoteGrantedGlassPrayer'
})
$audio = if ($audioBlocks.Count -eq 1) { $audioBlocks[0] } else { $null }
$posts = @()
if ($null -ne $audio) {
    $posts = @($audio.Statement.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
        $_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and (Compact $_.Expression.Expression) -ceq 'AkSoundEngine.PostEvent'
    } | ForEach-Object { $_.Expression })
}
$events = @($posts | ForEach-Object { $_.ArgumentList.Arguments[0].Expression.Token.ValueText })
$emitters = @($posts | ForEach-Object { Compact $_.ArgumentList.Arguments[1].Expression })
$coalesces = @($replay.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Condition) -ceq 'appliedSpentShrineStates.TryGetValue(entry.shrineId,outprevious)'
})
$coalesce = if ($coalesces.Count -eq 1) { $coalesces[0] } else { $null }
$consumptions = @($replay.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Statement).Contains('accepted.stateDone=ApplyShrineConsumedLocally(')
})
$consumption = if ($consumptions.Count -eq 1) { $consumptions[0] } else { $null }
$feedbacks = @($replay.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Condition) -ceq '!accepted.stateFeedbackAttempted'
})
$feedback = if ($feedbacks.Count -eq 1) { $feedbacks[0] } else { $null }
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$passed) { $rows.Add([pscustomobject]@{name=$name;passed=$passed}) }
Check 'host-keeps-real-verdict' ((Compact $methods['PublishShrineDecision']).Contains('NewShrineAcceptedState(key,decision.stateFlags,lease,decision.verdict)'))
Check 'client-keeps-real-verdict' ((Compact $methods['HandleShrineStatePacket']).Contains('NewShrineAcceptedState(key,fields.flags,lease,fields.verdict)'))
Check 'accepted-stores-required-verdict' ((Compact $classes['ShrineAcceptedState']).Contains('publicShrineVerdictverdict;') -and
    (Compact $methods['NewShrineAcceptedState'].ParameterList).Contains('ShrineVerdictverdict') -and (Compact $methods['NewShrineAcceptedState']).Contains('verdict=verdict,'))
Check 'only-successful-glass-granted-observer-posts' ($null -ne $audio -and
    $body.Contains('if(!accepted.stateDone){entry.attempted=true;returnfalse;}') -and
    $body.Contains('boolremoteGrantedGlassPrayer=advanced!=null&&advanced.IsGlassShrine&&accepted.verdict==ShrineVerdict.Granted&&entry.key.slot!=entry.lease.localSlot;'))
Check 'three-original-events-once-in-order' (($events -join ',') -ceq 'Play_OBJ_mirror_shatter_01,Play_OBJ_crystal_shatter_01,Play_OBJ_shrine_accept_01')
Check 'original-advanced-component-emitter' ($posts.Count -gt 0 -and @($emitters | Where-Object { $_ -cne 'advanced.gameObject' }).Count -eq 0)
# Consumption cannot mark the entry attempted: #682 may still need to wait for its body.
Check 'same-accepted-attempt-returns-before-consumption' ($body.Contains('if(entry.attempted)returnentry.done;') -and
    $null -ne $feedback -and $null -ne $audio -and $audio.Parent.Parent -eq $feedback -and
    (Compact $feedback.Statement).StartsWith('{accepted.stateFeedbackAttempted=true;'))
Check 'coalesced-terminal-state-keeps-success-event' ($null -ne $coalesce -and
    (Compact $coalesce.Statement).Contains('accepted.stateDone=previous.stateDone;') -and
    @($coalesce.Statement.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax] }).Count -eq 0 -and
    $null -ne $coalesce.Else -and (Compact $coalesce.Else.Statement) -ceq 'appliedSpentShrineStates.Add(entry.shrineId,accepted);')
Check 'consumption-is-once-before-audio' ($null -ne $consumption -and $null -ne $audio -and (Compact $consumption.Condition) -ceq '!accepted.stateAttempted' -and
    $consumption.SpanStart -lt $audio.SpanStart -and (Compact $consumption.Statement) -ceq '{accepted.stateAttempted=true;accepted.stateDone=ApplyShrineConsumedLocally(entry.shrineId,entry.stateFlags,accepted.shrine,entry.lease);accepted.stateFailed=!accepted.stateDone;}')
Check 'conflict-and-consumption-failure-stay-failed' ($body.Contains('accepted.stateFailed=entry.failed=true;returnfalse;') -and
    $body.Contains('if(!accepted.stateDone){entry.attempted=true;returnfalse;}') -and $body.EndsWith('entry.attempted=true;returntrue;}'))
Check 'target-lease-queue-and-completion-contract-kept' ($body.Contains('if(!ShrineReplayTargetCurrent(entry)||shrineNativeInvocation!=null)returnfalse;') -and
    (Compact $methods['QueueShrineReplay']).Contains('entry.attempted||entry.done||entry.failed') -and (Compact $methods['QueueShrineReplay']).Contains('!ShrineLeaseCurrent(entry.lease)') -and
    (Compact $methods['EnqueueShrineReplay']).Contains('if(entry.done){NoteShrineReplayDone(entry);returntrue;}'))
# The integrated #682 prayer and accepted #677 fragment emission are not a second audio transport.
Check 'no-gameplay-visual-or-second-audio-transport' (-not ($body -match 'DoShrineEffect|ApplyBenefit|ApplyCost|SetFlag|StartCoroutine|PostAuthoredAudio|BuildUse|BuildState') -and
    $body.Contains('if((remoteGrantedGlassPrayer||remoteGrantedAmmoPrayer||remoteGrantedReusablePrayer||remoteGrantedStandardPrayer)&&advanced.onPlayerVFX!=null)') -and
    [regex]::Matches($body, 'SpawnManager\.SpawnVFX\(').Count -eq 1)
Check 'audio-precedes-body-and-does-not-retry' ($null -ne $feedback -and $body.IndexOf('AkSoundEngine.PostEvent') -lt $body.IndexOf('GameObjectghost;') -and
    (Compact $classes['ShrineAcceptedState']).Contains('publicboolstateFeedbackAttempted;'))
$failed = @($rows | Where-Object { -not $_.passed })
$result = [ordered]@{
    mode='Static'; variant=$Variant; sourceDirectory=$SourceDirectory; parserDirectory=$ParserDirectory; baselineRevision=$BaselineRevision
    checks=$rows.Count; failures=@($failed | ForEach-Object { $_.name }); results=@($rows)
    languageVersion='CSharp5'; compilerInvoked=$false; typeBindingExecuted=$false; clrProductExecuted=$false; nativeExecuted=$false; windowUsed=$false
    boundary='Parse/AST only. No CLR product, Wwise playback, audible/spatial result, packet phase, native visual timing, loot, or dual-end acceptance.'
}
$null = New-Item -ItemType Directory -Path $OutputDirectory
[IO.File]::WriteAllText((Join-Path $OutputDirectory 'result.json'), ($result | ConvertTo-Json -Depth 7))
Write-Output ('GLASS-SHRINE-AUDIO-' + $Variant + ' checks=' + $rows.Count + ' failures=' + $failed.Count + ' compiler=false CLR=false native=false')
if ($failed.Count) { exit 1 }
exit 0
