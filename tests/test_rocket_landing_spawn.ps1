param(
    [string]$Repository = (Split-Path -Parent $PSScriptRoot),
    [string]$Baseline = '03e2b73ac22548ac7c9e44910fd0f2eabad26ea8',
    [ValidateSet('Candidate', 'Baseline', 'WrongPosition')][string]$Variant = 'Candidate',
    [switch]$ExpectRegression,
    [switch]$PrepareOnly,
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-boulder-circle-' + [guid]::NewGuid().ToString('N')))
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
if ($Variant -eq 'WrongPosition') {
    $needle = 'UnityEngine.Object.Instantiate(template.SpawnObject, (Vector3)frame.target, Quaternion.identity);'
    if (-not $source.Contains($needle)) { throw 'SPAWN_MUTATION_TARGET_MISSING' }
    $source = $source.Replace($needle, 'UnityEngine.Object.Instantiate(template.SpawnObject, frame.position, Quaternion.identity);')
}
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
if (@($tree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' }).Count) { throw 'PRODUCT_SYNTAX_ERROR' }
function Member([string]$kind, [string]$name) {
    $found = @($tree.GetRoot().DescendantNodes() | Where-Object { $_.GetType().Name -ceq $kind -and $_.Identifier.ValueText -ceq $name })
    if ($found.Count -ne 1) { throw ('MEMBER_NOT_UNIQUE_' + $name) }
    return $found[0]
}
$landing = Member 'MethodDeclarationSyntax' 'ApplyRocketLanding'
$handler = Member 'MethodDeclarationSyntax' 'HandleRocketEnd'
$tick = Member 'MethodDeclarationSyntax' 'TickRocketSync'
$extra = @($tree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'TickActiveRocketSync'
})
if ($extra.Count -eq 1) { $tick = $extra[0] }
$spawns = @($landing.Body.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq 'UnityEngine.Object.Instantiate' })
$hasSpawn = $spawns.Count -eq 1 -and $spawns[0].ArgumentList.Arguments.Count -eq 3
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$condition, $member) {
    $status = if ($condition) { 'PASS' } else { 'FAIL' }
    $rows.Add([ordered]@{ name = $name; status = $status; line = $member.GetLocation().GetLineSpan().StartLinePosition.Line + 1 })
    Write-Output ('CHECK ' + $name + ' ' + $status)
}
Check 'landing-consumes-template-spawn-object' ($hasSpawn -and $spawns[0].ArgumentList.Arguments[0].Expression.ToString() -ceq 'template.SpawnObject') $landing
Check 'spawn-uses-terminal-target' ($hasSpawn -and $spawns[0].ArgumentList.Arguments[1].Expression.ToString() -ceq '(Vector3)frame.target') $landing
Check 'spawn-keeps-identity-rotation' ($hasSpawn -and $spawns[0].ArgumentList.Arguments[2].Expression.ToString() -ceq 'Quaternion.identity') $landing
$last = $landing.Body.Statements[$landing.Body.Statements.Count - 1]
Check 'spawn-after-vfx-independent-of-explosion' ($last -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $last.Condition.ToString() -ceq 'template.SpawnObject != null' -and $landing.Body.Statements[$landing.Body.Statements.Count - 2].ToString() -ceq 'if (template.SpawnVfx != null) template.SpawnVfx.SpawnAtPosition(frame.target);') $landing
Check 'original-explosion-authority-retained' ($landing.Body.ToString().Contains('local.damage = 0f;') -and $landing.Body.ToString().Contains('local.damageToPlayer = frame.damage;') -and $landing.Body.ToString().Contains('local.doDestroyProjectiles = false;') -and $landing.Body.ToString().Contains('Exploder.Explode(frame.target, local, Vector2.zero, null,')) $landing
Check 'terminal-pending-and-completed-dedup-retained' ($handler.Body.ToString().Contains('completedRocketIds.Contains(frame.id)') -and $handler.Body.ToString().Contains('rocketEnds.ContainsKey(frame.id)') -and $handler.Body.ToString().Contains('rocketEnds[frame.id] = end;')) $handler
$tickBody = $tick.Body.ToString()
Check 'only-landed-terminal-resolves-template' ($tickBody.Contains('SkyRocket template = (end.frame.flags & 2) != 0 ? ResolveRocketTemplate(end.frame) : null;') -and $tickBody.Contains('if ((end.frame.flags & 2) != 0 && template == null) continue;')) $tick
Check 'complete-before-single-landing-consumption' ($tickBody.Contains('completedRocketIds.Add(pair.Key);') -and $tickBody.Contains('rocketEnds.Remove(pair.Key);') -and $tickBody.IndexOf('completedRocketIds.Add(pair.Key);') -lt $tickBody.IndexOf('if (template != null) ApplyRocketLanding(end.frame, template);')) $tick
$fixture = [IO.File]::ReadAllText((Join-Path $root 'tests/RocketLandingSpawnTests.cs'))
$fixtureTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixture)
if (@($fixtureTree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' }).Count) { throw 'FIXTURE_SYNTAX_ERROR' }
$methods = @('BuildRocketPacket', 'IsCompleteRocketPacket', 'ReadRocketPacket', 'HandleRocketEnd', 'TickRocketSync', 'ApplyRocketLanding', 'DestroyRocketVisual')
$packetSlice = ''
if ($source.Contains('IsCompleteRocketPacketSlice(')) {
    $methods += 'IsCompleteRocketPacketSlice'
    $sliceText = if ($Variant -eq 'Baseline') {
        $lines = & git -C $root show ($Baseline + ':src/EtgMultiplayerPacketSlice.cs')
        if ($LASTEXITCODE -ne 0) { throw 'Baseline PacketSlice not found' }
        $lines -join "`n"
    } else { [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerPacketSlice.cs')) }
    $packetSlice = ([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($sliceText).GetRoot().Members.ToFullString() -join "`n")
}
$classes = @('RocketFrame', 'HostRocket', 'RocketVisual', 'RocketEnd')
$members = foreach ($name in $classes) { (Member 'ClassDeclarationSyntax' $name).ToString() }
$members += foreach ($name in $methods) { (Member 'MethodDeclarationSyntax' $name).ToString() }
if ($extra.Count -eq 1) {
    $members += $tick.ToString()
    $fields = @('hostRocketTick', 'rocketVisualTick', 'rocketEndTick')
    $members += foreach ($field in $tree.GetRoot().DescendantNodes()) {
        if ($field -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $field.Declaration.Variables[0].Identifier.ValueText -cin $fields) { $field.ToString() }
    }
}
$counter = @($tree.GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq 'rocketLandingsApplied' }).Count -eq 1 })
if ($counter.Count -ne 1) { throw 'COUNTER_NOT_UNIQUE' }
$prepared = $fixture + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($members -join "`n") + "`n" + $counter[0].ToString() + "`n} }`n" + $packetSlice
$preparedTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($prepared)
if (@($preparedTree.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' }).Count) { throw 'PREPARED_SOURCE_SYNTAX_ERROR' }
$failed = @($rows | Where-Object { $_.status -eq 'FAIL' })
$expected = if ($Variant -eq 'Baseline') { @('landing-consumes-template-spawn-object', 'spawn-uses-terminal-target', 'spawn-keeps-identity-rotation', 'spawn-after-vfx-independent-of-explosion') } else { @('spawn-uses-terminal-target') }
$accepted = if ($ExpectRegression) { $Variant -ne 'Candidate' -and (($failed.name | Sort-Object) -join '|') -ceq (($expected | Sort-Object) -join '|') } else { $failed.Count -eq 0 }
$null = New-Item -ItemType Directory -Path $output
if ($PrepareOnly) { [IO.File]::WriteAllText((Join-Path $output 'PreparedSource.cs'), $prepared) }
[ordered]@{
    issue = 596; variant = $Variant; baseline = $Baseline; checks = $rows.ToArray(); accepted = $accepted
    expectRegression = [bool]$ExpectRegression; preparedOnly = [bool]$PrepareOnly; extractedMembers = ($members.Count + 1)
    compilerInvoked = $false; clrProductExecuted = $false; nativeExecuted = $false; windowUsed = $false
    limits = @('AST and prepared source syntax only; no type binding, Emit or CLR execution.', 'Prepared source includes real terminal codec, receive handler, whole TickRocketSync, landing and visual disposal.', 'Unity Instantiate, Exploder, VFX, template resolution, scene gate, ACK transport and unused host branch dependencies are explicit boundary models.', 'No native controller, trigger, coroutine, stone timer, 10-second lifetime, pixels or dual-peer timing is executed.')
} | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
if (-not $accepted) { throw 'ROCKET_LANDING_SPAWN_STATIC_CHECK_FAILED' }
Write-Output ('PASS STATIC_ONLY checks=' + $rows.Count + ' failures=' + $failed.Count + ' variant=' + $Variant + ' output=' + $output)
