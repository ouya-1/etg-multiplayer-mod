#requires -Version 7.0
param(
    [string]$SourceDirectory = '',
    [ValidateSet('Candidate', 'Baseline', 'NoHide', 'NoActivate', 'NoPlay', 'WrongKind', 'NoNativeDoneGate', 'WrongRepeat', 'NoSuccessGate')]
    [string]$Variant = 'Candidate',
    [string]$BaselineRevision = '2764a75e045f07be7c869895a00b52a6ba74c3a7',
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
$filename = 'EtgMultiplayerShrineTransactions.cs'
$product = $sources[$filename]
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($product, $options)
$root = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetCompilationUnitRoot($tree, [Threading.CancellationToken]::None)
$replays = @($root.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ApplyShrineStateReplay'
})
if ($replays.Count -ne 1) { throw 'Shrine state replay method not unique.' }
$replayText = $replays[0].ToString()
if ($Variant -notin @('Candidate', 'Baseline')) {
    $from, $to = switch ($Variant) {
        NoHide { 'advanced.ShatterSpriteDisable.renderer.enabled = false;'; ';' }
        NoActivate { 'advanced.ShatterSystem.SetActive(true);'; ';' }
        NoPlay { 'advanced.ShatterSystem.GetComponent<ParticleSystem>().Play();'; ';' }
        WrongKind { 'advanced.IsGlassShrine'; 'advanced.IsBloodShrine' }
        NoNativeDoneGate { '&& advanced.ShatterSpriteDisable.renderer.enabled'; '' }
        WrongRepeat { 'entry.key.txn != ShrineRepeatTxn'; 'entry.key.txn == ShrineRepeatTxn' }
        NoSuccessGate { 'accepted.stateDone && (entry.stateFlags & ShrineRules.StateFlagSpent) != 0'; 'true && (entry.stateFlags & ShrineRules.StateFlagSpent) != 0' }
    }
    if ([regex]::Matches($replayText, [regex]::Escape($from)).Count -ne 1) { throw 'Mutation site not unique.' }
    $changed = $replayText.Replace($from, $to)
    $sources[$filename] = $product.Remove($replays[0].SpanStart, $replays[0].Span.Length).Insert($replays[0].SpanStart, $changed)
}
$methods = @{}
foreach ($filename in $sources.Keys) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($sources[$filename], $options)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw ($errors -join "`n") }
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetCompilationUnitRoot($tree, [Threading.CancellationToken]::None)
    foreach ($method in @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })) {
        $methods[$method.Identifier.ValueText] = $method
    }
}
$replay = $methods['ApplyShrineStateReplay']
$body = Compact $replay
$gates = @($replay.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString().Contains('StateFlagSpent') -and
    $_.Statement.ToString().Contains('ShatterSpriteDisable')
})
$gate = if ($gates.Count -eq 1) { $gates[0] } else { $null }
$visuals = @($replay.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString().Contains('advanced.ShattersOnUse')
})
$visual = if ($visuals.Count -eq 1) { $visuals[0] } else { $null }
$repeats = @($replay.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    $_.Condition -is [Microsoft.CodeAnalysis.CSharp.Syntax.BinaryExpressionSyntax] -and
    (Compact $_.Condition.Left) -ceq 'entry.key.txn'
})
$repeat = if ($repeats.Count -eq 1) { $repeats[0] } else { $null }
$hides = @($replay.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
    (Compact $_) -ceq 'advanced.ShatterSpriteDisable.renderer.enabled=false;'
})
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$passed) { $rows.Add([pscustomobject]@{name=$name;passed=$passed}) }
Check 'successful-spent-gate-after-consumption' ($null -ne $gate -and
    (Compact $gate.Condition) -ceq 'accepted.stateDone&&(entry.stateFlags&ShrineRules.StateFlagSpent)!=0' -and
    $body.IndexOf((Compact $gate)) -gt $body.IndexOf('accepted.stateFailed=!accepted.stateDone;'))
Check 'glass-and-native-unplayed-state-gate' ($null -ne $visual -and $null -ne $gate -and
    $body.Contains('AdvancedShrineControlleradvanced=accepted.shrineasAdvancedShrineController;') -and
    (Compact $visual.Condition) -ceq 'advanced!=null&&advanced.IsGlassShrine&&advanced.ShattersOnUse&&advanced.ShatterSpriteDisable.renderer.enabled' -and
    $visual.Parent.Parent -eq $gate)
Check 'authored-top-hidden-before-repeat-branch' ($hides.Count -eq 1 -and $null -ne $repeat -and $null -ne $visual -and
    $hides[0].Parent -eq $visual.Statement -and $hides[0].SpanStart -lt $repeat.SpanStart)
Check 'repeat-suppresses-activation-and-play' ($null -ne $repeat -and $null -ne $visual -and
    (Compact $repeat.Condition) -ceq 'entry.key.txn!=ShrineRepeatTxn' -and $repeat.Parent -eq $visual.Statement)
Check 'activate-then-play-authored-system' ($null -ne $repeat -and
    (Compact $repeat.Statement) -ceq '{advanced.ShatterSystem.SetActive(true);advanced.ShatterSystem.GetComponent<ParticleSystem>().Play();}')
Check 'existing-dedupe-before-effects' ($body.Contains('if(accepted.stateAttempted)returnaccepted.stateDone;') -and
    $body.Contains('if(appliedSpentShrineStates.TryGetValue(entry.shrineId,outprevious))') -and
    $body.Contains('returnaccepted.stateDone;}appliedSpentShrineStates.Add(entry.shrineId,accepted);') -and
    $body.IndexOf('accepted.stateAttempted') -lt $body.IndexOf('ApplyShrineConsumedLocally('))
Check 'consumption-result-without-benefit-or-lifetime-clone' ($body.Contains('accepted.stateDone=ApplyShrineConsumedLocally(entry.shrineId,entry.stateFlags,accepted.shrine,entry.lease);accepted.stateFailed=!accepted.stateDone;') -and
    $body.EndsWith('returnaccepted.stateDone;}') -and
    -not ($body -match 'DoShrineEffect|ApplyBenefit|ApplyCost|PostEvent|SetFlag|Instantiate|Destroy|Stop\(|Clear\(|\.Simulate\(|onPlayerVFX'))
Check 'host-and-client-retain-state-replay-path' ((Compact $methods['PublishShrineDecision']).Contains('if(applyNativeState){EnqueueShrineReplay(key,decision.stateFlags,false,IntVector2.Zero,ShrineOutcome.None,lease);}') -and
    (Compact $methods['HandleShrineStatePacket']).Contains('EnqueueShrineReplay(key,fields.flags,false,IntVector2.Zero,ShrineOutcome.None,lease);') -and
    (Compact $methods['DrainShrineReplays']).Contains('entry.spawn?ReplayShrineOutcome(entry):ApplyShrineStateReplay(entry)'))
$failed = @($rows | Where-Object { -not $_.passed })
$result = [ordered]@{
    mode = 'Static'; variant = $Variant; sourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
    baselineRevision = $BaselineRevision; checks = $rows.Count; failures = @($failed | ForEach-Object { $_.name }); results = @($rows)
    languageVersion = 'CSharp5'; compilerInvoked = $false; typeBindingExecuted = $false; clrProductExecuted = $false
    nativeExecuted = $false; windowUsed = $false
    boundary = 'Parse/AST only. No type binding, CLR model, Unity particle execution, native pixels, timing, loot, or dual-end acceptance. Repeat-first ordering remains unverified.'
}
$null = New-Item -ItemType Directory -Path $OutputDirectory
$result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'result.json') -Encoding utf8NoBOM
Write-Output ('GLASS-SHRINE-SHATTER-' + $Variant + ' checks=' + $rows.Count + ' failures=' + $failed.Count + ' compiler=false CLR=false native=false')
if ($failed.Count) { exit 1 }
exit 0
