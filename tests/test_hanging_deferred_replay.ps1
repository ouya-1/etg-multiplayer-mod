param(
    [string]$Repository = (Split-Path -Parent $PSScriptRoot),
    [string]$DecompiledDirectory,
    [string]$Baseline = 'a3cf855f1efea9b1628e54c7c918e40182c8ba8b',
    [ValidateSet('Candidate', 'Baseline', 'WithoutHanging', 'FalseDispatchSuccess')][string]$Variant = 'Candidate',
    [switch]$ExpectRegression
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$root = (Resolve-Path -LiteralPath $Repository).Path
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
if ($Variant -eq 'Baseline') {
    $sourceLines = @(& git -C $root show ($Baseline + ':src/EtgMultiplayerEnvironment.cs'))
    if ($LASTEXITCODE -ne 0) { throw 'BASELINE_SOURCE_UNREADABLE' }
    $source = $sourceLines -join "`n"
} else { $source = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerEnvironment.cs')) }
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
$syntaxErrors = @($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
if ($syntaxErrors.Count -gt 0) { throw 'PRODUCT_SOURCE_SYNTAX_ERROR' }
function Method([string]$name) {
    $methods = @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq $name })
    if ($methods.Count -ne 1) { throw ('PRODUCT_METHOD_NOT_UNIQUE_' + $name) }
    return $methods[0]
}
$handler = Method 'HandleEnvironmentState'
$replay = Method 'TryReplayEnvironmentState'
$fall = Method 'CallHangingFall'
$handlerText = $handler.Body.ToString()
$replayText = $replay.Body.ToString()
$fallText = $fall.Body.ToString()
if ($Variant -eq 'WithoutHanging') {
    $branch = @($replay.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'kind == EnvironmentTrap' })
    if ($branch.Count -ne 1 -or -not $branch[0].Statement.ToString().Contains('FindHanging(id, position)')) { throw 'MUTATION_HANGING_BRANCH_UNAVAILABLE' }
    $replayText = $replayText.Replace($branch[0].Statement.ToString(), '{ BasicTrapController trap = FindTrap(id, position); if (trap == null) return false; try { replayingTrap = true; trap.Trigger(); return true; } finally { replayingTrap = false; } }')
} elseif ($Variant -eq 'FalseDispatchSuccess') {
    $needle = 'if (hanging == null) return false;'
    if (-not $fallText.Contains($needle)) { throw 'MUTATION_FALSE_DISPATCH_TARGET_UNAVAILABLE' }
    $fallText = $fallText.Replace($needle, 'if (hanging == null) return true;')
}
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$condition, $method) {
    $status = if ($condition) { 'PASS' } else { 'FAIL' }
    $rows.Add([ordered]@{ name = $name; status = $status; line = $method.GetLocation().GetLineSpan().StartLinePosition.Line + 1 })
    Write-Output ('CHECK ' + $name + ' ' + $status)
}
$ingress = @($handler.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -eq 'status == EnvironmentTriggered && kind == EnvironmentTrap' })
if ($ingress.Count -ne 1) { throw 'TRIGGERED_INGRESS_NOT_UNIQUE' }
$ingressText = $ingress[0].Statement.ToString()
Check 'immediate-shares-retry-dispatch' ($ingressText.Contains('if (!TryReplayEnvironmentState(packet)) DeferEnvironmentReplay(id, packet);') -and $ingressText.Contains('else pendingEnvironmentStates.Remove(id);')) $handler
Check 'retry-dispatches-hanging' ($replayText.Contains('HangingObjectController hanging = FindHanging(id, position);') -and $replayText.Contains('if (!CallHangingFall(hanging)) return false;')) $replay
Check 'ordinary-trap-keeps-priority' ($replayText.Contains('if (trap != null)') -and $replayText.IndexOf('trap.Trigger()') -lt $replayText.IndexOf('FindHanging(id, position)')) $replay
Check 'ordinary-trap-keeps-native-scope' ($replayText.Contains('replayingTrap = true;') -and $replayText.Contains('finally { replayingTrap = false; }')) $replay
Check 'call-reports-dispatch-result' ($fall.ReturnType.ToString() -eq 'bool') $fall
Check 'undispatched-call-is-false' ($fallText.Contains('if (hanging == null) return false;') -and $fallText.Contains('if (hangingFallInteracted == null) return false;')) $fall
Check 'successful-call-is-original-entry' ($fallText.Contains('AccessTools.Method(typeof(HangingObjectController), "TriggerFallInteracted")') -and $fallText.Contains('hangingFallInteracted.Invoke(hanging, null);')) $fall
Check 'success-follows-original-return' ($fallText.Contains('return true;') -and $fallText.IndexOf('hangingFallInteracted.Invoke(') -lt $fallText.IndexOf('hangingTriggerReplays++') -and $fallText.IndexOf('hangingTriggerReplays++') -lt $fallText.LastIndexOf('return true;')) $fall
Check 'fall-call-does-not-swallow-exceptions' (-not $fallText.Contains('catch') -and -not $fallText.Contains('m_hasFallen') -and -not $fallText.Contains('StartCoroutine')) $fall
$locator = Method 'FindHanging'
$locatorText = $locator.Body.ToString()
Check 'hanging-keeps-exact-object-lookup' ($locatorText.Contains('UnityEngine.Object.FindObjectsOfType<HangingObjectController>()') -and $locatorText.Contains('EnvironmentId(EnvironmentTrap, hanging) == id') -and $locatorText.Contains('hanging.transform.position - position).sqrMagnitude > 64f')) $locator
$drain = Method 'DrainEnvironmentReplays'
$drainText = $drain.Body.ToString()
Check 'queue-calls-shared-dispatch' ($drainText.Contains('else done = TryReplayEnvironmentState(packet);') -and $drainText.Contains('else DeferEnvironmentReplay(id, packet);')) $drain
Check 'queue-retains-world-and-budget' ($drainText.Contains('pendingEpoch != sessionEpoch || pendingFloor != myFloor') -and $drainText.Contains('budget--;')) $drain
Check 'queue-retains-original-giveup' ($drainText.Contains('EnvironmentReplayEpisodeExhausted(id)') -and $drainText.Contains('environmentReplaysGaveUp++;')) $drain
Check 'ingress-retains-revision-dedupe' ($handlerText.Contains('if (unchecked((int)(revision - old.revision)) <= 0)') -and $handlerText.Contains('ClearPendingEnvironmentReplay(id);')) $handler
if ($DecompiledDirectory) {
    $nativeSource = [IO.File]::ReadAllText((Join-Path (Resolve-Path -LiteralPath $DecompiledDirectory).Path 'HangingObjectController.cs'))
    $nativeTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($nativeSource)
    $native = @($nativeTree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'TriggerFallInteracted' })
    if ($native.Count -ne 1) { throw 'NATIVE_HANGING_ENTRY_NOT_UNIQUE' }
    $nativeText = $native[0].Body.ToString()
    Check 'original-native-fall-contract' ($nativeText.Contains('if (m_hasFallen)') -and $nativeText.Contains('m_hasFallen = true;') -and $nativeText.Contains('m_room.DeregisterInteractable(this);') -and $nativeText.Contains('StartCoroutine(Fall());')) $native[0]
}
$failed = @($rows | Where-Object { $_.status -eq 'FAIL' })
$expectedFailures = switch ($Variant) {
    'Baseline' { @('immediate-shares-retry-dispatch', 'retry-dispatches-hanging', 'ordinary-trap-keeps-priority', 'call-reports-dispatch-result', 'undispatched-call-is-false', 'success-follows-original-return') }
    'WithoutHanging' { @('retry-dispatches-hanging', 'ordinary-trap-keeps-priority') }
    'FalseDispatchSuccess' { @('undispatched-call-is-false') }
    default { @() }
}
$accepted = if ($ExpectRegression) { $Variant -ne 'Candidate' -and (($failed.name | Sort-Object) -join '|') -ceq (($expectedFailures | Sort-Object) -join '|') } else { $failed.Count -eq 0 }
[ordered]@{ issue = 568; variant = $Variant; baseline = $Baseline; checks = $rows.ToArray(); accepted = $accepted; expectRegression = [bool]$ExpectRegression; compilerInvoked = $false; clrProductExecuted = $false; nativeExecuted = $false; windowUsed = $false; limits = @('AST/source checks and controlled source negatives only, not product behavior execution.', 'No Harmony installation, transport, actual scene objects, fall coroutine, collision, damage, rendering or native timing is tested.') } | ConvertTo-Json -Depth 7
if (-not $accepted) { throw 'HANGING_STATIC_SOURCE_CHECK_FAILED' }
Write-Output ('PASS STATIC_ONLY checks=' + $rows.Count + ' failures=' + $failed.Count + ' variant=' + $Variant)
