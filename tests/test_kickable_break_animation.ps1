param(
    [string]$Repository = (Split-Path -Parent $PSScriptRoot),
    [string]$Baseline = 'c9b6bc1eb67e5e5e148492c2215e74353983342a',
    [ValidateSet('Candidate', 'Baseline', 'WithoutWait', 'WithoutSelection', 'WithoutSafe', 'WithoutCachedFrame', 'WithoutPendingClear')][string]$Variant = 'Candidate',
    [switch]$ExpectRegression
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$root = (Resolve-Path -LiteralPath $Repository).Path
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$sources = @{}
foreach ($relative in @('src/EtgMultiplayerKickable.cs', 'src/EtgMultiplayerEnvironment.cs')) {
    if ($Variant -eq 'Baseline') {
        $sources[$relative] = (@(& git -C $root show ($Baseline + ':' + $relative))) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw 'BASELINE_SOURCE_UNREADABLE' }
    } else { $sources[$relative] = [IO.File]::ReadAllText((Join-Path $root $relative)) }
}
$kickable = $sources['src/EtgMultiplayerKickable.cs']
$environment = $sources['src/EtgMultiplayerEnvironment.cs']
switch ($Variant) {
    'WithoutWait' { $environment = $environment.Replace('if (!PrepareKickableBreak(minor, position)) return false;', 'PrepareKickableBreak(minor, position);') }
    'WithoutSelection' { $kickable = $kickable.Replace('binding.minor.breakAnimName = clip.name;', '') }
    'WithoutSafe' { $kickable = $kickable.Replace('binding.minor.explodesOnBreak = !safe && binding.explodesOnBreak;', 'binding.minor.explodesOnBreak = binding.explodesOnBreak;') }
    'WithoutCachedFrame' { $kickable = $kickable.Replace('binding.minor.IsBroken && binding.item.sprite.hasOffScreenCachedUpdate', 'false') }
    'WithoutPendingClear' { $kickable = $kickable.Replace('ClearPendingEnvironmentReplay(value.Id);', '') }
}
$trees = @{}
foreach ($entry in @(@{ name = 'kickable'; source = $kickable }, @{ name = 'environment'; source = $environment })) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($entry.source)
    if (@($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' }).Count) { throw 'PRODUCT_SOURCE_SYNTAX_ERROR' }
    $trees[$entry.name] = $tree
}
function Method([string]$source, [string]$name) {
    $methods = @($trees[$source].GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name })
    if ($methods.Count -ne 1) { throw ('SOURCE_METHOD_NOT_UNIQUE_' + $name) }
    return $methods[0]
}
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$condition, $method) {
    $status = if ($condition) { 'PASS' } else { 'FAIL' }
    $rows.Add([ordered]@{ name = $name; status = $status; line = $method.GetLocation().GetLineSpan().StartLinePosition.Line + 1 })
    Write-Output ('CHECK ' + $name + ' ' + $status)
}
$start = Method 'kickable' 'KickableStartPostfix'
$prepare = Method 'kickable' 'PrepareKickableBreak'
$capture = Method 'kickable' 'CaptureKickable'
$replay = Method 'kickable' 'ReplayKickable'
$generic = Method 'environment' 'TryReplayEnvironmentState'
$body = $prepare.Body.ToString()
Check 'capture-authored-break-settings' ($start.Body.ToString().Contains('breakAnimName = minor.breakAnimName') -and $start.Body.ToString().Contains('destroyOnBreak = minor.destroyOnBreak') -and $start.Body.ToString().Contains('makeParallelOnBreak = minor.makeParallelOnBreak') -and $start.Body.ToString().Contains('explodesOnBreak = minor.explodesOnBreak')) $start
Check 'wait-for-same-id-broken-snapshot' ($prepare.ReturnType.ToString() -eq 'bool' -and $body.Contains('!kickableSnapshots.TryGetValue(binding.id, out snapshot)') -and $body.Contains('(snapshot.value.Flags & KickableWire.Broken) == 0) return false;')) $prepare
Check 'restrict-to-native-break-candidates' ($body.Contains('binding.item.RollingDestroysSafely && clip.name == binding.item.RollingBreakAnim') -and $body.Contains('clip.name != binding.breakAnimName') -and $body.Contains('Array.IndexOf(binding.item.impactAnimations, clip.name) < 0')) $prepare
Check 'match-terminal-frame-and-local-collection' ($body.Contains('frame.spriteCollection != binding.item.sprite.Collection') -and $body.Contains('frame.spriteId != snapshot.value.Sprite) continue;')) $prepare
Check 'native-break-clip-from-terminal-frame' ($body.Contains('binding.minor.breakAnimName = clip.name;')) $prepare
Check 'safe-destruction-preserves-native-branch' ($body.Contains('binding.minor.destroyOnBreak = safe || binding.destroyOnBreak;')) $prepare
Check 'safe-parallel-preserves-native-branch' ($body.Contains('binding.minor.makeParallelOnBreak = !safe && binding.makeParallelOnBreak;')) $prepare
Check 'safe-explosion-preserves-native-branch' ($body.Contains('binding.minor.explodesOnBreak = !safe && binding.explodesOnBreak;')) $prepare
$wait = @($generic.Body.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq '!PrepareKickableBreak(minor, position)' })
Check 'generic-break-waits-before-native-call' ($wait.Count -eq 1 -and $wait[0].Statement.ToString() -eq 'return false;' -and $wait[0].SpanStart -lt $generic.ToString().IndexOf('try { minor.Break(); }') + $generic.SpanStart) $generic
Check 'offscreen-terminal-captures-cached-frame' ($capture.Body.ToString().Contains('binding.minor.IsBroken && binding.item.sprite.hasOffScreenCachedUpdate') -and $capture.Body.ToString().Contains('? binding.item.sprite.offScreenCachedID : binding.item.sprite.spriteId;')) $capture
Check 'position-and-goop-prepared-after-match' ($body.Contains('PositionKickable(binding, new Vector3(position.x, position.y, snapshot.value.Z));') -and $body.Contains('binding.minor.goopsOnBreak = false;') -and $body.IndexOf('frame.spriteId != snapshot.value.Sprite) continue;') -lt $body.IndexOf('PositionKickable(')) $prepare
Check 'unmatched-input-remains-unconsumed' ($prepare.ReturnType.ToString() -eq 'bool' -and $prepare.Body.Statements[-1].ToString() -eq 'return false;' -and $body.Contains('if (binding == null || binding.minor.IsBroken) return true;')) $prepare
Check 'no-extra-native-kick-or-play' (-not $body.Contains('.Kick(') -and -not $body.Contains('.Interact(') -and -not $body.Contains('.Play(') -and -not $body.Contains('try') -and -not $body.Contains('catch')) $prepare
Check 'special-terminal-shares-generic-consumer' ($replay.Body.ToString().Contains('if (!TryReplayEnvironmentState(broken)) return;') -and $replay.Body.ToString().Contains('if (binding.minor.IsBroken) { snapshot.applied = snapshot.value.Sequence; return; }')) $replay
Check 'successful-terminal-retires-generic-pending' ($replay.Body.ToString().Contains('ClearPendingEnvironmentReplay(value.Id);') -and $replay.Body.ToString().IndexOf('if (!TryReplayEnvironmentState(broken)) return;') -lt $replay.Body.ToString().IndexOf('ClearPendingEnvironmentReplay(value.Id);')) $replay
Check 'normal-frame-and-publish-semantics-retained' ($capture.Body.ToString().Contains(': binding.item.specRigidbody.Velocity.sqrMagnitude > 0.01f ? KickableWire.Rolling : (byte)0') -and $replay.Body.ToString().Contains('binding.item.sprite.SetSprite(value.Sprite);')) $capture
$postfix = Method 'environment' 'MinorBreakPostfix'
Check 'existing-generic-first-publication-retained' ($postfix.Body.ToString().IndexOf('PublishBreakable(') -lt $postfix.Body.ToString().IndexOf('CaptureKickableBreak(')) $postfix
$handler = Method 'environment' 'HandleEnvironmentState'
$tick = Method 'environment' 'TickEnvironment'
Check 'existing-defer-and-kickable-tick-retained' ($handler.Body.ToString().Contains('if (!TryReplayEnvironmentState(packet)) DeferEnvironmentReplay(id, packet);') -and $tick.Body.ToString().Contains('TickKickables(dt);') -and $tick.Body.ToString().Contains('DrainEnvironmentReplays(EnvironmentReplayDrainPerFrame);')) $handler
$fixture = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $root 'tests/KickableTests.cs')))
if (@($fixture.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' }).Count) { throw 'FIXTURE_SOURCE_SYNTAX_ERROR' }
$trees['fixture'] = $fixture
$focused = Method 'fixture' 'BreakAnimationTests'
$main = Method 'fixture' 'Main'
Check 'focused-fixture-connected-to-main' ($main.Body.ToString().Contains('BreakAnimationTests();')) $focused
Check 'focused-fixture-covers-branches-and-late-input' ($focused.Body.ToString().Contains('359,361,320,345,339,354,360') -and $focused.Body.ToString().Contains('pending.ReplayMinorForTest') -and $focused.Body.ToString().Contains('pending.ClearKickables();') -and $focused.Body.ToString().Contains('new MinorBreakable()') -and $focused.Body.ToString().Contains('offScreenCachedID=360')) $focused
$failed = @($rows | Where-Object { $_.status -eq 'FAIL' })
$expected = switch ($Variant) {
    'Baseline' { @('capture-authored-break-settings', 'wait-for-same-id-broken-snapshot', 'restrict-to-native-break-candidates', 'match-terminal-frame-and-local-collection', 'native-break-clip-from-terminal-frame', 'safe-destruction-preserves-native-branch', 'safe-parallel-preserves-native-branch', 'safe-explosion-preserves-native-branch', 'generic-break-waits-before-native-call', 'offscreen-terminal-captures-cached-frame', 'position-and-goop-prepared-after-match', 'unmatched-input-remains-unconsumed', 'successful-terminal-retires-generic-pending') }
    'WithoutWait' { @('generic-break-waits-before-native-call') }
    'WithoutSelection' { @('native-break-clip-from-terminal-frame') }
    'WithoutSafe' { @('safe-explosion-preserves-native-branch') }
    'WithoutCachedFrame' { @('offscreen-terminal-captures-cached-frame') }
    'WithoutPendingClear' { @('successful-terminal-retires-generic-pending') }
    default { @() }
}
$accepted = if ($ExpectRegression) { $Variant -ne 'Candidate' -and (($failed.name | Sort-Object) -join '|') -ceq (($expected | Sort-Object) -join '|') } else { $failed.Count -eq 0 }
[ordered]@{ issue = 581; variant = $Variant; baseline = $Baseline; checks = $rows.ToArray(); accepted = $accepted; expectRegression = [bool]$ExpectRegression; compilerInvoked = $false; clrProductExecuted = $false; nativeExecuted = $false; windowUsed = $false; limits = @('AST/source checks with exact controlled source negatives only.', 'The prepared fake-boundary CLR fixture is parsed but not executed.', 'No Harmony installation, transport, scene collision, rendering, native side effects or frame/timing acceptance.') } | ConvertTo-Json -Depth 7
if (-not $accepted) { throw 'KICKABLE_BREAK_STATIC_SOURCE_CHECK_FAILED' }
Write-Output ('PASS STATIC_ONLY checks=' + $rows.Count + ' failures=' + $failed.Count + ' variant=' + $Variant)
