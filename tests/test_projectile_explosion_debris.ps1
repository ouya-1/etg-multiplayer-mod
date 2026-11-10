#requires -Version 7.0
param(
    [string]$SourceDirectory = '',
    [ValidateSet('Candidate', 'Baseline', 'NoLaunch', 'RadialOnly', 'WrongObject', 'WrongNormal')]
    [string]$Variant = 'Candidate',
    [string]$BaselineRevision = '5e83d57c4b1acac0c71585e40d552bd094c5e1e9',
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
$baseline = @(& git -C $project show ($BaselineRevision + ':src/' + $filename)) -join "`n"
if ($LASTEXITCODE -ne 0) { throw 'Cannot read baseline product.' }
$product = if ($Variant -eq 'Baseline') { $baseline } else {
    [IO.File]::ReadAllText((Join-Path $SourceDirectory $filename))
}
$root = Parse-Source $product
if ($Variant -in @('NoLaunch', 'RadialOnly', 'WrongObject', 'WrongNormal')) {
    $terminal = One-Method $root 'ReplayRemoteProjectileTerminal'
    $site = @($terminal.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForEachStatementSyntax] -and $_.Identifier.ValueText -ceq 'launcher'
    })
    if ($site.Count -ne 1) { throw 'Launcher mutation site not unique.' }
    $replacement = switch ($Variant) {
        NoLaunch { ';' }
        RadialOnly { 'foreach (ExplosionDebrisLauncher launcher in visual.GetComponentsInChildren<ExplosionDebrisLauncher>()) launcher.Launch();' }
        WrongObject { $site[0].ToString().Replace('visual.GetComponentsInChildren', 'source.effect.GetComponentsInChildren') }
        WrongNormal { $site[0].ToString().Replace('launcher.Launch(sourceNormal)', 'launcher.Launch(Vector2.zero)') }
    }
    $product = $product.Remove($site[0].Span.Start, $site[0].Span.Length).Insert($site[0].Span.Start, $replacement)
    $root = Parse-Source $product
}
$terminal = One-Method $root 'ReplayRemoteProjectileTerminal'
$terminalText = Compact $terminal
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$passed) { $rows.Add([pscustomobject]@{name=$name;passed=$passed}) }
Check 'original-explosion-resource-and-gates' ($terminalText.Contains('if((effects&1)==0)return;') -and
    $terminalText.Contains('explosive==null||!explosive.doExplosion||explosive.explosionData==null') -and
    $terminalText.Contains('explosive.explosionData.useDefaultExplosion?GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData:explosive.explosionData') -and
    $terminalText.Contains('if(source.effect!=null)'))
Check 'returned-effect-owns-active-child-launchers' ($terminalText.Contains('GameObjectvisual=SpawnManager.SpawnVFX(source.effect,center,source.rotateEffectToNormal?Quaternion.Euler(0f,0f,Vector2.zero.ToAngle()):Quaternion.identity);if(visual!=null){') -and
    $terminalText.Contains('foreach(ExplosionDebrisLauncherlauncherinvisual.GetComponentsInChildren<ExplosionDebrisLauncher>())'))
Check 'normal-uses-existing-terminal-state' ($terminalText.Contains('Vector2sourceNormal=state!=null&&state.terminalCollision!=null?newVector2(state.terminalCollision.normalX,state.terminalCollision.normalY):Vector2.zero;'))
Check 'native-radial-and-directional-overloads' ($terminalText.Contains('if(sourceNormal==Vector2.zero)launcher.Launch();elselauncher.Launch(sourceNormal);'))
$invocations = @($terminal.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] })
Check 'no-new-gameplay-prefab-write-or-random-clock' (-not (@($invocations | Where-Object {
    $_.Expression.ToString() -match 'Exploder\.Explode|\.Trigger$|\.ApplyDamage$|\.DieInAir$|\.ForceDestruction$|Random\.|source\.effect\.'
}).Count))
$baselineRoot = Parse-Source $baseline
Check 'unchanged-live-prepared-and-midair-dispatch' ((Compact (One-Method $root 'StopRemoteProjectilePresentation')) -ceq
    (Compact (One-Method $baselineRoot 'StopRemoteProjectilePresentation')) -and
    (Compact (One-Method $root 'ReplayPreparedRemoteProjectileTerminal')) -ceq
    (Compact (One-Method $baselineRoot 'ReplayPreparedRemoteProjectileTerminal')) -and
    (Compact (One-Method $root 'ReplayRemoteProjectileMidair')) -ceq
    (Compact (One-Method $baselineRoot 'ReplayRemoteProjectileMidair')))
$model = Parse-Source ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ProjectileCreationTests.cs')))
$modelText = Compact $model
Check 'existing-creation-model-api-shape' ($modelText.Contains('classExplosionDebrisLauncher:MonoBehaviour') -and
    $modelText.Contains('voidLaunch()') -and $modelText.Contains('voidLaunch(Vector2surfaceNormal)') -and
    $modelText.Contains('GetComponentsInChildren<T>(boolinactive=false)') -and
    $modelText.Contains('typeof(T)==typeof(ExplosionDebrisLauncher)') -and
    $modelText.Contains('operator==(Vector2left,Vector2right)'))
$failed = @($rows | Where-Object { -not $_.passed })
$result = [ordered]@{
    mode = 'Static'; variant = $Variant; sourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
    baselineRevision = $BaselineRevision; checks = $rows.Count
    failures = @($failed | ForEach-Object { $_.name }); results = @($rows)
    languageVersion = 'CSharp5'; compilerInvoked = $false; typeBindingExecuted = $false
    clrProductExecuted = $false; nativeExecuted = $false; windowUsed = $false
    boundary = 'CSharp5 Parse/AST only. Existing creation model API shape is checked, not compiled or executed. Native Launch, random shard counts, particles, scene lifetime and dual-end visuals remain unverified.'
}
$null = New-Item -ItemType Directory -Path $OutputDirectory
$result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'result.json') -Encoding utf8NoBOM
Write-Output ('EXPLOSION-DEBRIS-' + $Variant + ' checks=' + $rows.Count + ' failures=' + $failed.Count + ' compiler=false CLR=false native=false')
if ($failed.Count) { exit 1 }
exit 0
