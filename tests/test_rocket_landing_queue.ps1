param(
    [string]$Repository = (Split-Path -Parent $PSScriptRoot),
    [string]$Baseline = '03e2b73ac22548ac7c9e44910fd0f2eabad26ea8',
    [ValidateSet('Candidate', 'Baseline', 'ForceQueued')][string]$Variant = 'Candidate',
    [switch]$ExpectRegression,
    [switch]$PrepareOnly,
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-rocket-queue-' + [guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$root = (Resolve-Path -LiteralPath $Repository).Path
$output = [IO.Path]::GetFullPath($OutputDirectory)
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not $output.StartsWith($tempRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'OUTPUT_MUST_BE_UNDER_TEMP' }
if (Test-Path -LiteralPath $output) { throw 'OUTPUT_ALREADY_EXISTS' }
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$source = if ($Variant -eq 'Baseline') {
    (@(& git -C $root show ($Baseline + ':src/EtgMultiplayerRocketSync.cs'))) -join "`n"
} else { [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerRocketSync.cs')) }
if ($Variant -eq 'Baseline' -and $LASTEXITCODE -ne 0) { throw 'BASELINE_UNREADABLE' }
if ($Variant -eq 'ForceQueued') {
    $needle = 'Exploder.Explode(frame.target, local, Vector2.zero, null, template.IgnoreExplosionQueues);'
    if (-not $source.Contains($needle)) { throw 'QUEUE_MUTATION_TARGET_MISSING' }
    $source = $source.Replace($needle, 'Exploder.Explode(frame.target, local, Vector2.zero, null, false);')
}
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
if (@($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' }).Count) { throw 'PRODUCT_SYNTAX_ERROR' }
$nodes = @($tree.GetRoot().DescendantNodes())
$landing = @($nodes | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'ApplyRocketLanding' })
$frame = @($nodes | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'RocketFrame' })
$counter = @($nodes | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq 'rocketLandingsApplied' }).Count -eq 1 })
if ($landing.Count -ne 1 -or $frame.Count -ne 1 -or $counter.Count -ne 1) { throw 'PRODUCT_MEMBERS_NOT_UNIQUE' }
$landing = $landing[0]
$calls = @($landing.Body.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq 'Exploder.Explode' })
if ($calls.Count -ne 1 -or $calls[0].ArgumentList.Arguments.Count -ne 5) { throw 'EXPLOSION_CALL_SHAPE_CHANGED' }
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$condition) {
    $status = if ($condition) { 'PASS' } else { 'FAIL' }
    $rows.Add([ordered]@{ name = $name; status = $status; line = $landing.GetLocation().GetLineSpan().StartLinePosition.Line + 1 })
    Write-Output ('CHECK ' + $name + ' ' + $status)
}
Check 'landing-forwards-template-queue-setting' ($calls[0].ArgumentList.Arguments[4].Expression.ToString() -ceq 'template.IgnoreExplosionQueues')
$body = $landing.Body.ToString()
Check 'original-explosion-availability-branch' ($body.Contains('if ((frame.flags & 4) != 0 && template.ExplosionData != null)'))
Check 'original-template-data-selection' ($body.Contains('template.ExplosionData.useDefaultExplosion') -and $body.Contains('GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData : template.ExplosionData') -and $body.Contains('local.CopyFrom(source);'))
Check 'frame-parameters-retained' ($body.Contains('local.damageToPlayer = frame.damage;') -and $body.Contains('local.damageRadius = frame.radius;') -and $body.Contains('local.explosionDelay = frame.delay;') -and $body.Contains('local.doDamage = frame.damage > 0f;'))
Check 'existing-local-authority-limits-retained' ($body.Contains('local.damage = 0f;') -and $body.Contains('local.doForce = false;') -and $body.Contains('local.breakSecretWalls = false;') -and $body.Contains('local.forcePreventSecretWallDamage = true;') -and $body.Contains('local.doDestroyProjectiles = false;') -and $body.Contains('local.isFreezeExplosion = false;'))
$statements = @($landing.Body.Statements)
$vfx = @($statements | Where-Object { $_.ToString() -ceq 'if (template.SpawnVfx != null) template.SpawnVfx.SpawnAtPosition(frame.target);' })
$explosion = @($statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq '(frame.flags & 4) != 0 && template.ExplosionData != null' })
Check 'native-vfx-boundary-after-explosion-branch' ($vfx.Count -eq 1 -and $explosion.Count -eq 1 -and $vfx[0].SpanStart -gt $explosion[0].Span.End)
$fixture = [IO.File]::ReadAllText((Join-Path $root 'tests/RocketLandingQueueTests.cs'))
$fixtureTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixture)
if (@($fixtureTree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' }).Count) { throw 'FIXTURE_SYNTAX_ERROR' }
$prepared = $fixture + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + $frame[0].ToString() + "`n" + $counter[0].ToString() + "`n" + $landing.ToString() + "`n} }`n"
$preparedTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($prepared)
if (@($preparedTree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' }).Count) { throw 'PREPARED_SOURCE_SYNTAX_ERROR' }
$failed = @($rows | Where-Object { $_.status -eq 'FAIL' })
$accepted = if ($ExpectRegression) { $Variant -ne 'Candidate' -and $failed.Count -eq 1 -and $failed[0].name -ceq 'landing-forwards-template-queue-setting' } else { $failed.Count -eq 0 }
$null = New-Item -ItemType Directory -Path $output
if ($PrepareOnly) { [IO.File]::WriteAllText((Join-Path $output 'PreparedSource.cs'), $prepared) }
[ordered]@{
    issue = 592; variant = $Variant; baseline = $Baseline; checks = $rows.ToArray(); accepted = $accepted
    expectRegression = [bool]$ExpectRegression; preparedOnly = [bool]$PrepareOnly; extractedMembers = 3
    compilerInvoked = $false; clrProductExecuted = $false; nativeExecuted = $false; windowUsed = $false
    limits = @('AST checks and prepared C# syntax only; no type binding or CLR execution.', 'The prepared fixture invokes the real landing method but models Unity, CopyFrom, VFX and Exploder argument capture.', 'The fixture does not simulate ExplosionManager, coroutines, transport timing, pixels, audio or player damage.', 'Restoring the template queue flag does not synchronize host and client queue phases.')
} | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
if (-not $accepted) { throw 'ROCKET_LANDING_QUEUE_STATIC_CHECK_FAILED' }
Write-Output ('PASS STATIC_ONLY checks=' + $rows.Count + ' failures=' + $failed.Count + ' variant=' + $Variant + ' output=' + $output)
