#requires -Version 7.0
param(
    [string]$SourceDirectory = '',
    [ValidateSet('Candidate', 'Baseline', 'NoDefaultGate', 'WrongPosition', 'WrongEvent', 'WrongEmitter', 'NoRetirement')]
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
if ($Variant -eq 'Baseline') {
    $product = @(& git -C $project show ($BaselineRevision + ':src/' + $filename)) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw 'Cannot read baseline product.' }
} else {
    $product = [IO.File]::ReadAllText((Join-Path $SourceDirectory $filename))
}
if ($Variant -notin @('Candidate', 'Baseline')) {
    $from, $to = switch ($Variant) {
        NoDefaultGate { 'if (source.playDefaultSFX)'; 'if (true)' }
        WrongPosition { 'new Vector3(position.x, position.y, position.y)'; 'new Vector3(position.x, position.y, position.z)' }
        WrongEvent { '"Play_WPN_grenade_blast_01"'; '"Play_WPN_grenade_beep_01"' }
        WrongEmitter { '"Play_WPN_grenade_blast_01", soundSource'; '"Play_WPN_grenade_blast_01", visual' }
        NoRetirement { 'UnityEngine.Object.Destroy(soundSource, 5f);'; ';' }
    }
    if ([regex]::Matches($product, [regex]::Escape($from)).Count -ne 1) { throw 'Mutation site not unique.' }
    $product = $product.Replace($from, $to)
}
$root = Parse-Source $product
$terminal = One-Method $root 'ReplayRemoteProjectileTerminal'
$terminalText = Compact $terminal
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$passed) { $rows.Add([pscustomobject]@{name=$name;passed=$passed}) }
Check 'original-explosion-gates-and-vfx-call' ($terminalText.Contains('if((effects&1)==0||state==null||state.terminalExplosion==null)return;') -and
    $terminalText.Contains('explosive==null||!explosive.doExplosion||explosive.explosionData==null') -and
    $terminalText.Contains('explosive.explosionData.useDefaultExplosion?GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData:explosive.explosionData') -and
    $terminalText.Contains('if(source.effect!=null)') -and
    $terminalText.Contains('Vector3explosionPosition=state.terminalExplosion.position.ToVector3ZUp();') -and
    $terminalText.Contains('Vector2sourceNormal=state.terminalExplosion.sourceNormal;') -and
    $terminalText.Contains('SpawnManager.SpawnVFX(source.effect,explosionPosition,source.rotateEffectToNormal?Quaternion.Euler(0f,0f,sourceNormal.ToAngle()):Quaternion.identity);'))
Check 'returned-visual-and-default-sound-gate' ($terminalText.Contains('GameObjectvisual=SpawnManager.SpawnVFX(') -and
    $terminalText.Contains('if(visual!=null){if(source.playDefaultSFX){'))
Check 'returned-vfx-position-z-is-y' ($terminalText.Contains('Vector3position=visual.transform.position;') -and
    $terminalText.Contains('soundSource.transform.position=newVector3(position.x,position.y,position.y);'))
$invocations = @($terminal.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] })
$soundCalls = @($invocations | Where-Object { $_.Expression.ToString() -ceq 'AkSoundEngine.PostEvent' })
Check 'independent-default-blast-emitter' ($terminalText.Contains('GameObjectsoundSource=newGameObject("EtgmProjectileExplosionSound");') -and
    $terminalText.Contains('AkSoundEngine.PostEvent("Play_WPN_grenade_blast_01",soundSource);') -and $soundCalls.Count -eq 1)
Check 'sound-source-retires-after-five-seconds' ($terminalText.Contains('UnityEngine.Object.Destroy(soundSource,5f);'))
Check 'no-gameplay-or-parented-emitter' (-not (@($invocations | Where-Object {
    $_.Expression.ToString() -match 'Exploder\.Explode|\.Trigger$|\.ApplyDamage$|\.DieInAir$|\.ForceDestruction$|Random\.|SetParent'
}).Count) -and -not $terminalText.Contains('soundSource.transform.parent='))
$live = Compact (One-Method $root 'StopRemoteProjectilePresentation')
$prepared = Compact (One-Method $root 'ReplayPreparedRemoteProjectileTerminal')
Check 'existing-client-live-and-prepared-route' ($live.Contains('if(terminal&&IsClient)ReplayRemoteProjectileTerminal(projectile,effects);') -and
    $live.Contains('remoteProjectilePresentation.Remove(projectile);') -and
    $prepared.Contains('if(state==null||state.projectile==null||effects==0||!IsClient)return;') -and
    $prepared.Contains('ReplayRemoteProjectileTerminal(state.projectile,effects);'))
$model = Parse-Source ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ProjectileCreationTests.cs')))
$modelText = Compact $model
Check 'existing-creation-model-api-shape' ($modelText.Contains('playDefaultSFX;') -and
    $modelText.Contains('GameObject(stringobjectName):this()') -and $modelText.Contains('Destroy(GameObjectvalue,floatdelay)') -and
    $modelText.Contains('uintPostEvent(stringeventName,GameObjectemitter)'))
$failed = @($rows | Where-Object { -not $_.passed })
$result = [ordered]@{
    mode = 'Static'; variant = $Variant; sourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
    baselineRevision = $BaselineRevision; checks = $rows.Count
    failures = @($failed | ForEach-Object { $_.name }); results = @($rows)
    languageVersion = 'CSharp5'; compilerInvoked = $false; typeBindingExecuted = $false
    clrProductExecuted = $false; nativeExecuted = $false; windowUsed = $false
    boundary = 'CSharp5 Parse/AST only. Existing model is API shape only: PostEvent returns zero and delayed Destroy records a delay. No model, Unity, Wwise, native lifetime, audio output or dual-end acceptance has executed.'
}
$null = New-Item -ItemType Directory -Path $OutputDirectory
$result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'result.json') -Encoding utf8NoBOM
Write-Output ('EXPLOSION-SOUND-' + $Variant + ' checks=' + $rows.Count + ' failures=' + $failed.Count + ' compiler=false CLR=false native=false')
if ($failed.Count) { exit 1 }
exit 0
