#requires -Version 7.0
param(
    [ValidateSet('None', 'PrefabStrength', 'NoEnd', 'FrozenCenter', 'ForgetOnPoseFloor', 'NoHostCore',
        'ClientReplicaMutation', 'WrongPhysicsCenter', 'WrongNovaDamageFlag', 'NoScopeMapClear')][string]$Mutation = 'None',
    [string]$SourceDirectory = '',
    [Parameter(Mandatory)][string]$ResourceFile,
    [string]$GameRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$productSource = if ($SourceDirectory) { (Resolve-Path -LiteralPath $SourceDirectory).Path } else { Join-Path $project 'src' }
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-r17-black-hole-'
$result = [ordered]@{ status = 'blocked'; mutation = $Mutation; sourceDirectory = $productSource;
    nativeExecution = $false; networkExecution = $false; runs = $run.Runs;
    cleanup = 'NOT_ATTEMPTED'; compileExit = $null; testExit = $null;
    boundary = 'Four actual product files, codec/ProjectileWire/Magic and installed Harmony prefix/transpiler/finalizer execute in CLR. Native BlackHoleDoer core, acceleration, body/debris adjustments and OuterLimitsProcessEnemy are extracted unchanged from local decompiled input. Unity objects/math, rigidbody state, health damage endpoint, debris state, room enumeration, BeforeEnemyDamage forwarding endpoint, VFX/audio, material/camera, animator, clock and transport are substitutes. No Unity/Steam/Wwise/game execution, pixels, real network or same-frame timing acceptance. No WINDOW.' }
$failure = $null
try {
    $resourceProbe = Invoke-OfflineFixtureProcess $run (Get-Command python -ErrorAction Stop).Source @(
        '-B', (Join-Path $PSScriptRoot 'BlackHoleResources.py'), $ResourceFile) 'resources'
    if ($resourceProbe.ExitCode -ne 0) { Write-Output $resourceProbe.Text; throw 'Actual resource snapshot check failed.' }
    $result.resources = $resourceProbe.Text | ConvertFrom-Json
    foreach ($assembly in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        Add-Type -Path (Join-Path $PSHOME ($assembly + '.dll'))
    }
    function Read-Node([string]$Text, [string]$Kind, [string]$Name, [string]$Parent) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
        $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_.GetType().Name -eq ($Kind + 'Syntax') -and (!$Parent -or $_.Parent.Identifier.ValueText -eq $Parent) -and
            $(if ($Kind -eq 'FieldDeclaration') { $_.Declaration.Variables.Identifier.ValueText -contains $Name }
              else { $_.Identifier.ValueText -eq $Name })
        })
        if ($nodes.Count -ne 1) { throw "Expected one actual source node: $Parent.$Name" }
        return $Text.Substring($nodes[0].Span.Start, $nodes[0].Span.Length)
    }
    $nativeText = [IO.File]::ReadAllText((Join-Path $GameRoot 'multiplayer_mod/decompiled/BlackHoleDoer.cs'))
    $nativeClass = Read-Node $nativeText 'ClassDeclaration' 'BlackHoleDoer' ''
    $nativeTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($nativeClass)
    $fields = @($nativeTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Parent.Identifier.ValueText -eq 'BlackHoleDoer'
    } | ForEach-Object { $_.Modifiers.ToString() + ' ' + $_.Declaration.ToString() + ';' })
    $methods = @('Start', 'GetCenterPointInScreenUV', 'HoldPortalOpen', 'GetFrameAccelerationForRigidbody',
        'AdjustDebrisVelocity', 'AdjustRigidbodyVelocity', 'LateUpdate', 'LateUpdateIntro', 'LateUpdateCore',
        'LateUpdateOutro', 'LateUpdateOutro_Fade', 'LateUpdateOutro_Nova', 'OuterLimitsProcessEnemy', 'OnDestroy')
    $chunks = @('using System.Collections; using Dungeonator; using UnityEngine; public partial class BlackHoleDoer : SpawnObjectItem {') + $fields
    $chunks += @('BlackHoleIntroStyle', 'BlackHoleOutroStyle') | ForEach-Object { Read-Node $nativeText 'EnumDeclaration' $_ 'BlackHoleDoer' }
    $chunks += $methods | ForEach-Object { Read-Node $nativeText 'MethodDeclaration' $_ 'BlackHoleDoer' }
    $chunks += '}'
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'BlackHoleNative.cs'), ($chunks -join "`n"))
    $result.extracted = @('BlackHoleDoer native fields without inspector attributes, both enums',
        ('BlackHoleDoer.' + ($methods -join '/')), 'WireProtocol.Magic from requested product source')
    $protocolText = [IO.File]::ReadAllText((Join-Path $productSource 'EtgMultiplayerProtocol.cs'))
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'ProtocolMagic.cs'),
        ('namespace EtgMultiplayer { public static class WireProtocol {' + (Read-Node $protocolText 'FieldDeclaration' 'Magic' 'WireProtocol') + '}}'))
    function Scalar($value) { return ([double]$value).ToString('R', [Globalization.CultureInfo]::InvariantCulture) + 'f' }
    $entries = foreach ($resource in $result.resources.cases) {
        'new BlackHoleResource { Id=' + $resource.id + ',Strength=' + (Scalar $resource.strength) +
        ',TimePulse=' + (Scalar $resource.timePulse) + ',RadiusFactor=' + (Scalar $resource.radiusFactor) +
        ',IntroDuration=' + (Scalar $resource.introDuration) + ',CoreDuration=' + (Scalar $resource.coreDuration) +
        ',OutroDuration=' + (Scalar $resource.outroDuration) + ',IntroStyle=' + $resource.introStyle +
        ',OutroStyle=' + $resource.outroStyle + ',Radius=' + (Scalar $resource.radius) +
        ',DamageRadius=' + (Scalar $resource.damageRadius) + ',Gravity=' + (Scalar $resource.gravity) +
        ',ActorGravity=' + (Scalar $resource.actorGravity) + ',EnemyDps=' + (Scalar $resource.enemyDps) +
        ',DestroysBullets=' + $resource.destroysBullets.ToString().ToLowerInvariant() +
        ',AffectsBullets=' + $resource.affectsBullets.ToString().ToLowerInvariant() +
        ',AffectsDebris=' + $resource.affectsDebris.ToString().ToLowerInvariant() +
        ',DestroysDebris=' + $resource.destroysDebris.ToString().ToLowerInvariant() +
        ',AffectsEnemies=' + $resource.affectsEnemies.ToString().ToLowerInvariant() + '}'
    }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'BlackHoleResource.cs'),
        ('internal static class BlackHoleResources { internal static readonly BlackHoleResource[] All = {' + ($entries -join ',') + '}; }'))
    $runtime = [IO.File]::ReadAllText((Join-Path $productSource 'EtgMultiplayerBlackHolePresentation.cs'))
    $visual = [IO.File]::ReadAllText((Join-Path $productSource 'BlackHolePresentationVisual.cs'))
    $authority = [IO.File]::ReadAllText((Join-Path $productSource 'EtgMultiplayerBlackHoleAuthority.cs'))
    $result.mutationMatches = 0
    if ($Mutation -ne 'None') {
        $runtime = $runtime -replace "`r`n?", "`n"
        $authority = $authority -replace "`r`n?", "`n"
        $target = switch ($Mutation) {
            'PrefabStrength' { 'Strength = ___m_distortMaterial.GetFloat("_Strength")' }
            'NoEnd' { 'if (frame.Ended) ClearBlackHoleView(view);' }
            'FrozenCenter' { 'foreach (BlackHoleView view in plugin.blackHoleViews.Values) view.Visual.RefreshCenter();' }
            'ForgetOnPoseFloor' { "else if (owner.floor != (IsClient ? myFloor : hostFloorCounter)`n                    || (!view.Ended && Time.unscaledTime - view.LastReceived > BlackHoleLeaseSeconds)) ClearBlackHoleView(view);" }
            'NoHostCore' { "private void TickBlackHoleAuthority()`n        {" }
            'ClientReplicaMutation' { 'if (other.aiActor != null || (projectile != null && plugin.remoteProjectileIds.ContainsKey(projectile))) return false;' }
            'WrongPhysicsCenter' { '? view.Frame.PhysicsCenter : source.specRigidbody.UnitCenter' }
            'WrongNovaDamageFlag' { 'ignoreFrames, collider, ignoreCaps, EnemyHitBlackHoleNova, ref observation)' }
            'NoScopeMapClear' { 'blackHoleNativeFields.Clear();' }
        }
        $replacement = switch ($Mutation) {
            'PrefabStrength' { 'Strength = __instance.distortStrength' }
            'NoEnd' { 'if (!frame.Ended) ClearBlackHoleView(view);' }
            'FrozenCenter' { 'return;' }
            'ForgetOnPoseFloor' { "else if (owner.floor != (IsClient ? myFloor : hostFloorCounter)) { ClearBlackHoleView(view); blackHoleRetiredViews.Add(pair.Key); }`n                else if (!view.Ended && Time.unscaledTime - view.LastReceived > BlackHoleLeaseSeconds) ClearBlackHoleView(view);" }
            'NoHostCore' { "private void TickBlackHoleAuthority()`n        {`n            if (!IsClient) return;" }
            'ClientReplicaMutation' { 'if (false) return false;' }
            'WrongPhysicsCenter' { '? view.Frame.Center : source.specRigidbody.UnitCenter' }
            'WrongNovaDamageFlag' { 'ignoreFrames, collider, ignoreCaps, 0, ref observation)' }
            'NoScopeMapClear' { '' }
        }
        $result.mutationMatches = [regex]::Matches(($runtime + $visual + $authority), [regex]::Escape($target)).Count
        if ($result.mutationMatches -ne 1) { throw 'Negative control must change exactly one actual product target.' }
        $runtime = $runtime.Replace($target, $replacement)
        $visual = $visual.Replace($target, $replacement)
        $authority = $authority.Replace($target, $replacement)
    }
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'EtgMultiplayerBlackHolePresentation.cs'), $runtime)
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'BlackHolePresentationVisual.cs'), $visual)
    [IO.File]::WriteAllText((Join-Path $run.Scratch 'EtgMultiplayerBlackHoleAuthority.cs'), $authority)
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $core = Join-Path $GameRoot 'BepInEx/core'
    $exe = Join-Path $run.Scratch 'BlackHolePresentationOffline.exe'
    $sources = @((Join-Path $PSScriptRoot 'BlackHolePresentationFixture.cs'),
        (Join-Path $run.Scratch 'BlackHoleNative.cs'), (Join-Path $run.Scratch 'BlackHoleResource.cs'),
        (Join-Path $run.Scratch 'ProtocolMagic.cs'), (Join-Path $run.Scratch 'EtgMultiplayerBlackHolePresentation.cs'),
        (Join-Path $run.Scratch 'BlackHolePresentationVisual.cs'),
        (Join-Path $run.Scratch 'EtgMultiplayerBlackHoleAuthority.cs'),
        (Join-Path $productSource 'BlackHolePresentationWire.cs'),
        (Join-Path $productSource 'EtgMultiplayerProjectileWire.cs'))
    $coreCases = Join-Path (Split-Path -Parent $productSource) 'tests/BlackHoleAuthorityCoreCases.cs'
    if (!(Test-Path -LiteralPath $coreCases)) { $coreCases = Join-Path $PSScriptRoot 'BlackHoleAuthorityCoreCases.cs' }
    $sources += $coreCases
    $arguments = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5', '-target:exe',
        '-nowarn:0649,0414,0169', "-out:$exe", "-r:$framework/System.dll", "-r:$framework/System.Core.dll",
        ('-r:' + (Join-Path $core '0Harmony.dll'))) + $sources
    $compile = Invoke-OfflineFixtureProcess $run (Join-Path $framework 'csc.exe') $arguments 'compile'
    $result.compileExit = $compile.ExitCode
    if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'CLR compilation failed; not a rejected negative control.' }
    foreach ($dependency in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll')) {
        Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $run.Scratch
    }
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    $result.testExit = $test.ExitCode
    Write-Output ($test.Text -split "`r?`n" | Where-Object { $_ -match '^(FAIL |ERROR |BLACK_HOLE |CASE )' })
    if ($test.Text -notmatch 'BLACK_HOLE checks=(\d+) failures=(\d+)') { Write-Output $test.Text; throw 'Behavior summary missing.' }
    $result.checks = [int]$Matches[1]; $result.failures = [int]$Matches[2]
    if ($Mutation -eq 'None') {
        if ($test.ExitCode -ne 0 -or $result.failures -ne 0) { throw 'Black hole CLR behavior failed.' }
        $result.status = 'passed'
    } else {
        $expectedFailure = switch ($Mutation) {
            'PrefabStrength' { 'FAIL native fade current material reaches receiver 169' }
            'NoEnd' { 'FAIL source End stops physics and retires the executor' }
            'FrozenCenter' { 'FAIL local camera UV recomputes every render without packets' }
            'ForgetOnPoseFloor' { 'FAIL lagging peer-floor update preserves End tombstone' }
            'NoHostCore' { 'FAIL host native core deals source DPS times host delta' }
            'ClientReplicaMutation' { 'FAIL client source cannot damage or pull its network enemy replica' }
            'WrongPhysicsCenter' { 'FAIL host native core deals source DPS times host delta' }
            'WrongNovaDamageFlag' { 'FAIL nova uses owner damage forwarding or host attribution exactly once' }
            'NoScopeMapClear' { 'FAIL scene-destroyed helper leaves no full-scope registry entry' }
        }
        if ($test.ExitCode -ne 1 -or !$test.Text.Contains($expectedFailure) -or $test.Text.Contains('ERROR ')) {
            throw 'Negative control failed to reach its specific behavior assertion.'
        }
        $result.status = 'negative-control-rejected'; $result.target = $expectedFailure
    }
} catch {
    $failure = $_; $result.error = $_.Exception.Message
    $result.status = if ($null -ne $result.testExit) { 'failed' } else { 'blocked' }
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'REMOVED_SCRATCH' }
    catch {
        $result.cleanup = 'BLOCKED'; $result.cleanupError = $_.Exception.Message
        if (!$failure) { $failure = $_; $result.status = 'blocked' }
    }
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json')
}
if ($failure) { Write-Error $failure; exit 1 }
