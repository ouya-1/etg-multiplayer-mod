param([string]$SourceDirectory)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$source = if ($SourceDirectory) { (Resolve-Path -LiteralPath $SourceDirectory).Path } else { Join-Path (Split-Path -Parent $PSScriptRoot) 'src' }
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$product = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerMirrorShatter.cs')), $options)
$environment = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerEnvironment.cs')), $options)
$root = $product.GetRoot()
$environmentRoot = $environment.GetRoot()
$script:checks = 0
function Check([bool]$condition, [string]$name) {
    $script:checks++
    if (-not $condition) { throw ('STATIC_CHECK_FAILED: ' + $name) }
    Write-Output ('CHECK ' + $name + ' PASS')
}
Check (@($product.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' }).Count -eq 0) 'product-csharp5-syntax'
Check (@($environment.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' }).Count -eq 0) 'environment-csharp5-syntax'
$methods = @{}
foreach ($node in $root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] }) { $methods[$node.Identifier.ValueText] = $node }
Check ($methods.Count -eq 4) 'only-install-factory-break-and-tail'
$install = $methods['InstallMirrorShatterHooks'].Body.ToString()
Check ($install.Contains('typeof(MirrorController), "HandleShatter"') -and $install.Contains('prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MirrorShatterFactoryPrefix")')) 'factory-hook-installed'
Check ($install.Contains('Type.EmptyTypes') -and $install.Contains('new Type[] { typeof(Vector2) }') -and $install.Contains('postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MirrorShatterBreakPostfix")')) 'both-native-break-overloads'
$factory = $methods['MirrorShatterFactoryPrefix']
Check ($factory.ReturnType.ToString() -eq 'void' -and $factory.Body.ToString().Contains('plugin.sessionStarted') -and $factory.Body.ToString().Contains('plugin.mirrorShatters.Add(__instance)')) 'factory-marks-without-suppressing-native'
Check (@($factory.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] }).Count -eq 1) 'factory-only-registers-original'
$breakBody = $methods['MirrorShatterBreakPostfix'].Body.ToString()
Check ($breakBody.Contains('!plugin.sessionStarted') -and $breakBody.Contains('!__instance.IsBroken')) 'success-and-session-boundary'
Check (-not $breakBody.Contains('IsClient') -and -not $breakBody.Contains('replayingEnvironment')) 'host-proxy-and-client-replay-share-tail'
Check ($breakBody.Contains('__instance.GetComponentInParent<MirrorController>()') -and $breakBody.Contains('!plugin.mirrorShatters.Add(mirror)')) 'same-parent-and-existing-native-tail-consumed'
Check ($breakBody.IndexOf('GetComponentInParent') -lt $breakBody.IndexOf('StartCoroutine') -and $breakBody.Contains('mirror.StartCoroutine(ReplayMirrorShatter(mirror, __instance))')) 'capture-parent-before-child-destroy'
Check ($breakBody.Contains('mirror.GetAbsoluteParentRoom().DeregisterInteractable(mirror)') -and $breakBody.IndexOf('DeregisterInteractable') -lt $breakBody.IndexOf('StartCoroutine')) 'observer-parent-interaction-retired'
$tail = $methods['ReplayMirrorShatter']
$statements = @($tail.Body.Statements)
Check ($tail.ReturnType.ToString() -eq 'IEnumerator' -and $statements[0] -is [Microsoft.CodeAnalysis.CSharp.Syntax.WhileStatementSyntax] -and $statements[0].Condition.ToString() -eq 'childBreakable') 'tail-waits-for-real-unity-child-destroy'
$tailBody = $tail.Body.ToString()
Check ($tailBody.Contains('mirror.GetComponentInChildren<tk2dSpriteAnimator>()') -and $tailBody.Contains('eyeBall.Play("haunted_mirror_eye")')) 'original-eye-animator-and-clip'
Check ($tailBody.Contains('mirror.ShatterSystem.SetActive(true)') -and $tailBody.Contains('new WaitForSeconds(2.5f)') -and $tailBody.Contains('mirror.ShatterSystem.GetComponent<ParticleSystem>().Pause(false)')) 'original-particle-activation-and-pause'
Check ($tailBody.IndexOf('yield return null') -lt $tailBody.IndexOf('eyeBall.Play') -and $tailBody.IndexOf('eyeBall.Play') -lt $tailBody.IndexOf('SetActive') -and $tailBody.IndexOf('SetActive') -lt $tailBody.IndexOf('WaitForSeconds') -and $tailBody.IndexOf('WaitForSeconds') -lt $tailBody.IndexOf('Pause(false)')) 'original-tail-operation-order'
$calls = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] } | ForEach-Object { $_.Expression.ToString() })
Check (@($calls | Where-Object { $_ -match '(^|\.)(Break|ForceOpen|PostEvent|RecalculateStats|ApplyDamage|HandleShatter|StopCoroutine)$' }).Count -eq 0) 'no-repeated-break-reward-curse-or-audio'
Check (@($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TryStatementSyntax] -or $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.CatchClauseSyntax] }).Count -eq 0) 'no-new-catch-or-fallback'
$environmentMethods = @{}
foreach ($node in $environmentRoot.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] }) { $environmentMethods[$node.Identifier.ValueText] = $node }
Check ($environmentMethods['InstallEnvironmentHooks'].Body.ToString().Contains('InstallMirrorShatterHooks(harmony);')) 'existing-environment-installs-hooks'
Check ($environmentMethods['ClearEnvironmentState'].Body.ToString().Contains('mirrorShatters.Clear();') -and $root.ToString().Contains('HashSet<MirrorController> mirrorShatters')) 'existing-scene-reset-clears-reference-set'
Write-Output ('SUMMARY static-checks=' + $script:checks + ' compiler-invoked=false native-execution=false window-used=false')
