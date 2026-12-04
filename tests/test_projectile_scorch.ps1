#requires -Version 7.0
param(
    [string]$SourceDirectory = '',
    [ValidateSet('Candidate', 'Baseline', 'NoLayer', 'WrongLayer', 'WrongObject')]
    [string]$Variant = 'Candidate',
    [string]$BaselineRevision = '9c03a039568a1fa124d18fe1d1f525ec6bee6933',
    [string]$OutputDirectory = '',
    [switch]$PrepareOnly
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) ('etgm-654-' + $Variant.ToLowerInvariant() + '-' + [guid]::NewGuid().ToString('N'))
}
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
if (-not $OutputDirectory.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be inside TEMP.' }
if (Test-Path -LiteralPath $OutputDirectory) { throw 'OutputDirectory already exists.' }
$ancestor = [IO.DirectoryInfo]::new($OutputDirectory)
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Reparse output ancestor.' }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $OutputDirectory
[void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll'))
[void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll'))
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Parse-Source([string]$content) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($content, $options)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw ($errors -join "`n") }
    return [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetCompilationUnitRoot($tree, [Threading.CancellationToken]::None)
}
function Compact($node) { return [regex]::Replace($node.ToString(), '\s+', '') }
function One-Method($root, [string]$name) {
    $matches = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if ($matches.Count -ne 1) { throw ('Method not unique: ' + $name) }
    return $matches[0]
}
$filename = 'EtgMultiplayerProjectilePresentation.cs'
if ($Variant -eq 'Baseline') {
    $lines = @(& git -C $project show ($BaselineRevision + ':src/' + $filename))
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read baseline product.' }
    $product = $lines -join "`n"
} else {
    $product = [IO.File]::ReadAllText((Join-Path $SourceDirectory $filename))
}
$root = Parse-Source $product
if ($Variant -in @('NoLayer', 'WrongLayer', 'WrongObject')) {
    $terminal = One-Method $root 'ReplayRemoteProjectileTerminal'
    $assignment = @($terminal.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
        (Compact $_) -ceq 'scorch.gameObject.SetLayerRecursively(LayerMask.NameToLayer("BG_Critical"));'
    })
    if ($assignment.Count -ne 1) { throw 'Layer mutation site not unique.' }
    $replacement = switch ($Variant) {
        NoLayer { ';' }
        WrongLayer { 'scorch.gameObject.SetLayerRecursively(LayerMask.NameToLayer("FG_Critical"));' }
        WrongObject { 'visual.SetLayerRecursively(LayerMask.NameToLayer("BG_Critical"));' }
    }
    $product = $product.Remove($assignment[0].Span.Start, $assignment[0].Span.Length).Insert($assignment[0].Span.Start, $replacement)
    $root = Parse-Source $product
}
$terminal = One-Method $root 'ReplayRemoteProjectileTerminal'
$terminalText = Compact $terminal
$midair = One-Method $root 'ReplayRemoteProjectileMidair'
$prepared = One-Method $root 'ReplayPreparedRemoteProjectileTerminal'
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$passed) { $rows.Add([pscustomobject]@{name=$name;passed=$passed}) }
Check 'original-explosion-resource-and-gates' ($terminalText.Contains('if((effects&1)==0||state==null||state.terminalExplosion==null)return;') -and
    $terminalText.Contains('explosive==null||!explosive.doExplosion||explosive.explosionData==null') -and
    $terminalText.Contains('explosive.explosionData.useDefaultExplosion?GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData:explosive.explosionData') -and
    $terminalText.Contains('if(source.effect!=null)'))
$effectScopes = @($terminal.Body.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Condition) -ceq 'source.effect!=null'
})
$visualScopes = @($effectScopes | ForEach-Object { $_.Statement.Statements } | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Compact $_.Condition) -ceq 'visual!=null'
})
$visualDeclarations = @($effectScopes | ForEach-Object { $_.Statement.Statements } | Where-Object {
    (Compact $_) -ceq 'GameObjectvisual=SpawnManager.SpawnVFX(source.effect,explosionPosition,source.rotateEffectToNormal?Quaternion.Euler(0f,0f,sourceNormal.ToAngle()):Quaternion.identity);'
})
$scorchDeclarations = @($visualScopes | ForEach-Object { $_.Statement.Statements } | Where-Object {
    (Compact $_) -ceq 'Transformscorch=visual.transform.Find("scorch");'
})
Check 'returned-visual-scoped-to-existing-effect' ($effectScopes.Count -eq 1 -and $visualScopes.Count -eq 1 -and
    $visualDeclarations.Count -eq 1 -and $scorchDeclarations.Count -eq 1 -and
    $visualDeclarations[0].Span.Start -lt $visualScopes[0].Span.Start)
Check 'native-scorch-child-background-layer' ($terminalText.Contains('if(scorch!=null)scorch.gameObject.SetLayerRecursively(LayerMask.NameToLayer("BG_Critical"));'))
Check 'no-root-or-prefab-layer-write' (-not ($terminalText -match '(visual|source\.effect)\.SetLayerRecursively\(') -and
    -not ($terminalText -match '\.layer='))
$invocations = @($terminal.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] })
$launchCalls = @($invocations | Where-Object { $_.Expression.ToString() -match '\.Launch$' })
$debrisLoops = @($visualScopes | ForEach-Object { $_.Statement.Statements } | Where-Object {
    (Compact $_) -ceq 'foreach(ExplosionDebrisLauncherlauncherinvisual.GetComponentsInChildren<ExplosionDebrisLauncher>())if(sourceNormal==Vector2.zero)launcher.Launch();elselauncher.Launch(sourceNormal);'
})
$scopedLaunchCalls = @($debrisLoops | ForEach-Object { $_.DescendantNodes() } | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -match '\.Launch$'
})
Check 'no-added-gameplay-or-unscoped-launch' ($launchCalls.Count -eq $scopedLaunchCalls.Count -and
    -not (@($invocations | Where-Object {
        $_.Expression.ToString() -match 'Exploder\.Explode|\.ApplyDamage$|\.DieInAir$|\.ForceDestruction$|Random\.'
    }).Count))
Check 'prepared-reuses-real-terminal-method' ((Compact $prepared).Contains('ReplayRemoteProjectileTerminal(state.projectile,effects);'))
$fixtureRoot = Parse-Source ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ProjectileScorchTests.cs')))
$creationRoot = Parse-Source ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ProjectileCreationTests.cs')))
$fixtureSites = @($fixtureRoot.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq 'Check'
}).Count
Check 'behavior-model-is-prepared-not-executed' ($fixtureSites -ge 10)
$preparedPath = $null
if ($PrepareOnly) {
    $text = "using System;`nusing System.Collections.Generic;`nusing System.Reflection;`nusing UnityEngine;`n"
    foreach ($member in $creationRoot.Members) {
        if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and $member.Name.ToString() -ceq 'EtgMultiplayer') { continue }
        $text += $member.ToFullString() + "`n"
    }
    foreach ($member in $fixtureRoot.Members) { $text += $member.ToFullString() + "`n" }
    $text += "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n"
    foreach ($method in @($terminal, $midair, $prepared)) { $text += $method.ToFullString() + "`n" }
    $text += "} }`n"
    $null = Parse-Source $text
    $preparedPath = Join-Path $OutputDirectory 'PreparedProjectileScorch.cs'
    [IO.File]::WriteAllText($preparedPath, $text, [Text.UTF8Encoding]::new($false))
}
$failed = @($rows | Where-Object { -not $_.passed })
$result = [ordered]@{
    mode = $(if ($PrepareOnly) { 'PrepareOnly' } else { 'Static' })
    variant = $Variant
    sourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
    baselineRevision = $BaselineRevision
    checks = $rows.Count
    failures = @($failed | ForEach-Object { $_.name })
    results = @($rows)
    fixtureCheckSites = $fixtureSites
    preparedSource = $preparedPath
    languageVersion = 'CSharp5'
    compilerInvoked = $false
    typeBindingExecuted = $false
    clrProductExecuted = $false
    nativeExecuted = $false
    windowUsed = $false
    boundary = 'Parse/AST only. Prepared code uses real terminal/midair/prepared methods. Unity, spawning, layers, identities and native lifetime are explicit existing fixture models; no model assertion has executed.'
}
$result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'result.json') -Encoding utf8NoBOM
Write-Output ('SCORCH-' + $Variant + ' checks=' + $rows.Count + ' failures=' + $failed.Count + ' compiler=false CLR=false native=false')
if ($failed.Count) { exit 1 }
exit 0
