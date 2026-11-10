#requires -Version 7.0
param(
    [string]$SourceDirectory = '',
    [ValidateSet('Candidate', 'Baseline', 'NoReplay', 'WrongKind', 'WrongTarget', 'WrongArgument', 'NoDuplicateGuard')]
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
$filename = 'EtgMultiplayerEnvironment.cs'
$product = if ($Variant -eq 'Baseline') {
    $baseline = @(& git -C $project show ($BaselineRevision + ':src/' + $filename)) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read baseline product.' }
    $baseline
} else { [IO.File]::ReadAllText((Join-Path $SourceDirectory $filename)) }
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($product, $options)
$root = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetCompilationUnitRoot($tree, [Threading.CancellationToken]::None)
$methods = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })
$replay = @($methods | Where-Object { $_.Identifier.ValueText -ceq 'TryReplayChestOpen' })
if ($replay.Count -ne 1) { throw 'Chest replay method not unique.' }
$replayText = $replay[0].ToString()
if ($Variant -notin @('Candidate', 'Baseline')) {
    $from, $to = switch ($Variant) {
        NoReplay { 'subAnimator.Play();'; ';' }
        WrongKind { 'chest.ChestIdentifier == Chest.SpecialChestIdentifier.RAT'; 'chest.ChestIdentifier == Chest.SpecialChestIdentifier.NORMAL' }
        WrongTarget { 'subAnimator.Play();'; 'chest.spriteAnimator.Play();' }
        WrongArgument { 'subAnimator.Play();'; 'subAnimator.Play(anim);' }
        NoDuplicateGuard { 'if (chest.pickedUp && chest.IsOpen) return true;'; ';' }
    }
    if ([regex]::Matches($replayText, [regex]::Escape($from)).Count -ne 1) { throw 'Mutation site not unique.' }
    $changed = $replayText.Replace($from, $to)
    $product = $product.Remove($replay[0].SpanStart, $replay[0].Span.Length).Insert($replay[0].SpanStart, $changed)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($product, $options)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetCompilationUnitRoot($tree, [Threading.CancellationToken]::None)
    $methods = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })
}
$errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
if ($errors.Count) { throw ($errors -join "`n") }
$replay = @($methods | Where-Object { $_.Identifier.ValueText -ceq 'TryReplayChestOpen' })[0]
$body = Compact $replay
$loops = @($replay.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForEachStatementSyntax] -and (Compact $_.Expression) -ceq 'chest.SubAnimators'
})
$loop = if ($loops.Count -eq 1) { $loops[0] } else { $null }
$calls = @($replay.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] })
$childCalls = @($calls | Where-Object { $_.Expression.ToString() -ceq 'subAnimator.Play' })
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$passed) { $rows.Add([pscustomobject]@{name=$name;passed=$passed}) }
Check 'rat-scoped-authored-subanimator-loop' ($null -ne $loop -and (Compact $loop.Type) -ceq 'tk2dSpriteAnimator' -and
    $loop.Identifier.ValueText -ceq 'subAnimator' -and $loop.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    (Compact $loop.Parent.Condition) -ceq 'chest.ChestIdentifier==Chest.SpecialChestIdentifier.RAT')
Check 'one-parameterless-play-on-each-child' ($null -ne $loop -and $childCalls.Count -eq 1 -and
    $childCalls[0].ArgumentList.Arguments.Count -eq 0 -and (Compact $loop.Statement) -ceq 'subAnimator.Play();')
Check 'original-open-root-audio-and-return-order' ($body.Contains('chest.pickedUp=true;chest.IsOpen=true;') -and
    $body.Contains('if(!string.IsNullOrEmpty(anim)&&chest.spriteAnimator!=null)chest.spriteAnimator.Play(anim);') -and
    $body.Contains('AkSoundEngine.PostEvent("play_obj_chest_open_01",chest.gameObject);') -and
    $body.EndsWith('catch(Exceptione){LogBoth("Chestreplayfailed:"+e.Message);returnfalse;}}') -and
    $null -ne $loop -and $body.IndexOf((Compact $loop)) -gt $body.IndexOf('AkSoundEngine.PostEvent(') -and
    $body.IndexOf('returnchest.IsOpen;') -gt $body.IndexOf((Compact $loop)))
Check 'already-open-short-circuits-before-effects' ($body.Contains('if(chest.pickedUp&&chest.IsOpen)returntrue;') -and
    $body.IndexOf('if(chest.pickedUp&&chest.IsOpen)') -lt $body.IndexOf('chest.pickedUp=true;'))
Check 'no-gameplay-clone-or-lifetime-side-effects' (-not (@($calls | Where-Object {
    $_.Expression.ToString() -match '\.(Open|ForceOpen|Unlock|DetermineContents|PresentItem|SpewContentsOntoGround|SetActive|Destroy|Instantiate|SetSprite)$'
}).Count) -and -not ($body -match 'ResourcefulRatKeys|KeyBullets|forceContentIds|\.enabled=|PlayAndDestroyObject|PlayFromFrame'))
$immediate = @($methods | Where-Object { $_.Identifier.ValueText -ceq 'HandleEnvironmentState' })
$deferred = @($methods | Where-Object { $_.Identifier.ValueText -ceq 'DrainEnvironmentReplays' })
Check 'immediate-and-deferred-use-same-replay' ($immediate.Count -eq 1 -and $deferred.Count -eq 1 -and
    (Compact $immediate[0]).Contains('if(!TryReplayChestOpen(position))DeferEnvironmentReplay(id,packet);') -and
    (Compact $deferred[0]).Contains('TryReplayChestOpen(newVector2(BitConverter.ToSingle(packet,16),BitConverter.ToSingle(packet,20)))'))
$failed = @($rows | Where-Object { -not $_.passed })
$result = [ordered]@{
    mode = 'Static'; variant = $Variant; sourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
    baselineRevision = $BaselineRevision; checks = $rows.Count; failures = @($failed | ForEach-Object { $_.name }); results = @($rows)
    languageVersion = 'CSharp5'; compilerInvoked = $false; typeBindingExecuted = $false; clrProductExecuted = $false
    nativeExecuted = $false; windowUsed = $false
    boundary = 'Parse/AST only. No game assembly execution, type binding, CLR replay model, animation frames, native pixels, timing, loot or dual-end acceptance.'
}
$null = New-Item -ItemType Directory -Path $OutputDirectory
$result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'result.json') -Encoding utf8NoBOM
Write-Output ('RAT-CHEST-SUBANIMATION-' + $Variant + ' checks=' + $rows.Count + ' failures=' + $failed.Count + ' compiler=false CLR=false native=false')
if ($failed.Count) { exit 1 }
exit 0
