#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$BaselineRevision = '',
    [switch]$ExpectRegression,
    [ValidateSet('None', 'NoRestore', 'NoStop', 'ExtraArcCleanup', 'ReplayTerminal')]
    [string]$Mutation = 'None',
    [Parameter(Mandatory)][string]$ParserDirectory
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Output must be an absolute path.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be a fresh direct child of TEMP, outside every worktree and local directory.'
}
if ($BaselineRevision -and $Mutation -ne 'None') { throw 'Baseline and mutation are separate runs.' }
if ($ExpectRegression -and -not $BaselineRevision -and $Mutation -eq 'None') {
    throw 'Expected regression requires a638272f or an explicit mutation.'
}
$ParserDirectory = [IO.Path]::GetFullPath($ParserDirectory)
function Assert-PlainAncestors([string]$Path) {
    $ancestor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse output ancestor: $($ancestor.FullName)"
        }
        $ancestor = $ancestor.Parent
    }
}
function Read-Source([string]$RelativePath, [string]$Revision) {
    if ($Revision) {
        $lines = & git -C $project show ($Revision + ':' + $RelativePath)
        if ($LASTEXITCODE -ne 0) { throw "Cannot read $Revision/$RelativePath" }
        return $lines -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $project $RelativePath))
}
function Get-MemberNode([string]$Text, [string]$ClassName, [string]$MemberName) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text).GetRoot()
    $nodes = @($root.DescendantNodes() | Where-Object {
        if ($_.Parent.Identifier.ValueText -cne $ClassName) { return $false }
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            return $_.Declaration.Variables.Identifier.ValueText -ccontains $MemberName
        }
        return $_.Identifier.ValueText -ceq $MemberName
    })
    if ($nodes.Count -ne 1) { throw "Expected one member: $ClassName.$MemberName, found $($nodes.Count)" }
    return $nodes[0]
}
function Replace-Member([string]$Text, [string]$ClassName, [string]$MemberName, [string]$Replacement) {
    $node = Get-MemberNode $Text $ClassName $MemberName
    return $Text.Remove($node.Span.Start, $node.Span.Length).Insert($node.Span.Start, $Replacement)
}
function Replace-Once([string]$Text, [string]$From, [string]$To) {
    if ([regex]::Matches($Text, [regex]::Escape($From)).Count -ne 1) {
        throw "Expected one boundary adaptation: $From"
    }
    return $Text.Replace($From, $To)
}

Assert-PlainAncestors $Out
$null = New-Item -ItemType Directory -Path $Out
$outputOwner = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
$generatedPaths = [Collections.Generic.List[string]]::new()
$spans = [Collections.Generic.List[object]]::new()
$allCases = @('native-first-restores-before-pool-broadcast', 'native-first-clears-presentation-without-replay',
    'native-first-reborrow-retracks-same-components', 'native-first-next-native-consumer-can-run-animator',
    'normal-remove-first-control', 'host-native-death-control', 'local-native-death-control',
    'unwatched-pool-prefix-control', 'arc-native-first-no-extra-ondespawned',
    'arc-network-retirement-keeps-marker-cleanup')
$result = [ordered]@{
    issue = 1005
    status = 'INCOMPLETE'
    sourceHead = $null
    sourceMode = $(if ($BaselineRevision) { 'COMMITTED_BASELINE' } else { 'CURRENT_WORKTREE_FILES' })
    boundaryFixtureRevision = 'a638272f'
    mutation = $Mutation
    expectedRegression = [bool]$ExpectRegression
    native = $false
    window = 'NOT_USED'
    boundary = 'Extracted product create/watch/death/reuse/remove members and complete pooling/presentation sources. Unity objects, prefab cloning, Arc marker lifecycle, pool broadcasts, animator, clock, reflection and local-shot hooks are modeled boundaries. NetworkProjectileReused is called explicitly; Harmony installation, real native side effects, network delivery and pixels are not validated.'
    compilerExit = $null
    testExit = $null
    checks = 0
    failures = @()
    failureAssertions = [ordered]@{}
    errors = @()
}
try {
    if ($BaselineRevision) {
        $baselineCommit = & git -C $project rev-parse --verify ($BaselineRevision + '^{commit}')
        if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve baseline revision.' }
        $knownBaseline = & git -C $project rev-parse --verify 'a638272f^{commit}'
        if ($LASTEXITCODE -ne 0 -or $baselineCommit -cne $knownBaseline) {
            throw 'Only a638272f is characterized as the complete baseline negative control.'
        }
        $BaselineRevision = $baselineCommit
        $result.sourceHead = $baselineCommit
    } else {
        $result.sourceHead = & git -C $project rev-parse --verify HEAD
        if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve source HEAD.' }
    }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $product = Read-Source 'src/EtgMultiplayerProjectiles.cs' $BaselineRevision
    $pooling = Read-Source 'src/EtgMultiplayerProjectilePooling.cs' $BaselineRevision
    $presentation = Read-Source 'src/EtgMultiplayerProjectilePresentation.cs' $BaselineRevision
    if ($Mutation -ne 'None') {
        if ($BaselineRevision) { throw 'Run candidate mutations separately from the complete baseline.' }
        $node = Get-MemberNode $product 'EtgMultiplayerPlugin' 'OnNetworkProjectileDestroyed'
        $death = $product.Substring($node.Span.Start, $node.Span.Length)
        switch ($Mutation) {
            'NoRestore' { $death = Replace-Once $death 'RestoreReusedComponentState(projectile);' '' }
            'NoStop' { $death = Replace-Once $death 'StopRemoteProjectilePresentation(projectile, false, 0, true);' '' }
            'ExtraArcCleanup' {
                $death = Replace-Once $death 'StopRemoteProjectilePresentation(projectile, false, 0, true);' 'StopRemoteProjectilePresentation(projectile, false, 0);'
            }
            'ReplayTerminal' {
                $death = Replace-Once $death 'StopRemoteProjectilePresentation(projectile, false, 0, true);' 'StopRemoteProjectilePresentation(projectile, true, 7, true);'
            }
        }
        $product = $product.Remove($node.Span.Start, $node.Span.Length).Insert($node.Span.Start, $death)
    }
    $names = @('NetworkProjectile', 'RemoteProjectileCollision', 'PreparedHideState', 'TrapOwnerFamily',
        'TrapBulletKindModule', 'remoteProjectiles', 'remoteProjectileIds',
        'pendingProjectiles', 'removedProjectileIds', 'watchedProjectiles', 'projectileUnknownRemovals',
        'preparedProjectiles', 'preparedProjectileIds', 'preparedHideStates', 'birthGroupLedger',
        'birthGroupLastCreateDeferred', 'CreateRemoteProjectile', 'CreateRemoteProjectileCore',
        'PrefabNeedsDeferredReplicaInit', 'HasCustomStart', 'customStartTypes', 'customStartTypeReflections',
        'SeedReplicaSubclassState', 'ApplyProjectileVisual', 'IsTrapOwner', 'HandleProjectileRemove',
        'DestroyRemoteProjectile', 'WatchProjectile', 'OnNetworkProjectileDestroyed', 'NetworkProjectileReused',
        'RemoveHostProjectile', 'AbandonPreparedProjectile', 'AbandonPreparedHideState',
        'RestorePreparedHideColliders', 'RestorePreparedHideRenderers', 'RemoteProjectileExtrapolationLimit',
        'InitialRemoteProjectileVelocity', 'projectileExplosionPacket', 'projectileRemovePacket', 'projectileImpactPacket')
    if ($product.Contains('private void ReturnPreparedHideState(')) {
        $names += 'ReturnPreparedHideState', 'preparedHidePool', 'scratchProjectileBehaviours',
            'scratchProjectileRenderers', 'scratchProjectileColliders', 'scratchProjectileRigidbodies'
    }
    if ($product.Contains('private void RestorePreparedDestroyedState(')) {
        $names += 'RestorePreparedDestroyedState'
    }
    if ($product.Contains('FieldInfo projectileTrailStoppingField')) { $names += 'projectileTrailStoppingField' }
    if ($product.Contains('private sealed class RemoteProjectileExplosion')) {
        $names += 'RemoteProjectileExplosion'
    }
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using System.Reflection; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($name in $names) {
        $node = Get-MemberNode $product 'EtgMultiplayerPlugin' $name
        $pieces.Add($product.Substring($node.Span.Start, $node.Span.Length))
        $spans.Add([ordered]@{file='EtgMultiplayerProjectiles.cs';member=$name;line=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
    }
    $pieces.Add('} }')
    $sources = [ordered]@{
        'NativeRetirementProduct.cs' = $pieces -join "`n"
        'ProjectilePooling.cs' = $pooling
        'ProjectilePresentation.cs' = $presentation
    }
    foreach ($file in @('EtgMultiplayerWorkScheduler.cs', 'EtgMultiplayerProjectileMotion.cs',
        'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerBirthGroupPolicy.cs')) {
        $sources[$file] = Read-Source ('src/' + $file) $BaselineRevision
    }
    $boundary = Read-Source 'tests/ProjectileCreationTests.cs' 'a638272f'
    $boundary = $boundary.Replace('public static float unscaledTime;', 'public static float unscaledTime; public static float timeScale = 1f, unscaledDeltaTime = 1f / 60f; public static int frameCount;')
    $boundary = $boundary.Replace('public GameObject overrideMidairDeathVFX;', 'public GameObject overrideMidairDeathVFX, overrideEarlyDeathVfx;')
    $boundary = $boundary.Replace('private bool isStopping;', 'internal bool isStopping;')
    $boundary = $boundary.Replace('public sealed class SpeculativeRigidbody : MonoBehaviour', 'public sealed class PixelCollider { public int CollisionLayerIgnoreOverride; } public sealed class SpeculativeRigidbody : MonoBehaviour')
    $boundary = $boundary.Replace('public int reinitializations, ignoredLayers;', 'public int reinitializations, ignoredLayers; public List<PixelCollider> PixelColliders = new List<PixelCollider> { new PixelCollider() };')
    $boundary = $boundary.Replace('private void RetireHostProjectileReflection(Projectile projectile) { }', 'private void RetireHostProjectileReflection(Projectile projectile, bool releaseLease = true) { }')
    $boundary = $boundary.Replace('public T GetComponent<T>() where T : class { return explosive as T; }', 'public bool IsReflectedBySword; public void GetComponentsInChildren<T>(bool inactive, List<T> result) where T : class { gameObject.GetComponentsInChildren<T>(inactive, result); } public T GetComponent<T>() where T : class { return explosive as T; }')
    $boundary += ' namespace EtgMultiplayer { internal static class ProjectileReflectionAgunimNative { public static bool IsReflectable(Projectile projectile) { return false; } } public partial class EtgMultiplayerPlugin { private int spawningRemoteProjectileReplica; private readonly HashSet<Projectile> firedShotSources = new HashSet<Projectile>(); private static void ForgetShadowProjectile(Projectile projectile) {} private bool BroadcastProjectilePacket(byte[] packet) { return BroadcastWorldPacket(packet); } } }'
    foreach ($name in @('Main', 'Receive', 'WatchProjectile', 'FixtureNativeDeath', 'LogBoth', 'Check', 'Require')) {
        $boundary = Replace-Member $boundary 'EtgMultiplayerPlugin' $name ''
    }
    $boundary = Replace-Once $boundary 'public sealed class ArcProjectile : Projectile { }' ''
    $boundary = Replace-Once $boundary 'public class Projectile : MonoBehaviour' 'public partial class Projectile : MonoBehaviour'
    $boundary = Replace-Once $boundary 'public static class SpawnManager' 'public static partial class SpawnManager'
    $boundary = Replace-Once $boundary 'return robotechTemplate ? robotechPrefab : prefab;' 'return retirementPrefab;'
    $boundary = Replace-Member $boundary 'SpawnManager' 'CloneOf' @'
private static Projectile CloneOf(Projectile template)
{
    Projectile clone = template is ArcProjectile ? (Projectile)new ArcProjectile() : new Projectile();
    clone.enabled = template.enabled;
    clone.gameObject.other.enabled = template.gameObject.other.enabled;
    clone.gameObject.preDisabled.enabled = template.gameObject.preDisabled.enabled;
    clone.retirementAnimator.enabled = template.retirementAnimator.enabled;
    clone.BulletScriptSettings.preventPooling = template.BulletScriptSettings.preventPooling;
    clone.TrailRenderer = template.TrailRenderer == null ? null : new TrailRenderer();
    clone.CustomTrailRenderer = template.CustomTrailRenderer == null ? null : new CustomTrailRenderer();
    clone.ParticleTrail = template.ParticleTrail == null ? null : new ParticleSystem();
    clone.hitEffects = template.hitEffects == null ? null : new ProjectileImpactVFXPool {
        HasProjectileDeathVFX = template.hitEffects.HasProjectileDeathVFX };
    clone.spawnedTrail = template.spawnedTrail == null ? null : new ProjectileSpawnedTrailModifier {
        TrailPrefab = template.spawnedTrail.TrailPrefab, SpawnPeriod = template.spawnedTrail.SpawnPeriod,
        InFlightSpawnTransform = template.spawnedTrail.InFlightSpawnTransform,
        WorldSpaceSpawnOffset = template.spawnedTrail.WorldSpaceSpawnOffset };
    clone.trailController = template.trailController == null ? null : new ProjectileTrailRendererController();
    clone.explosive = template.explosive == null ? null : new ExplosiveModifier {
        doExplosion = template.explosive.doExplosion, explosionData = template.explosive.explosionData };
    return clone;
}
'@
    $boundary = Replace-Once $boundary 'else freshCreated.Add(projectile);' 'else { freshCreated.Add(projectile); pooledObjects.Add(projectile.gameObject); }'
    $boundary = Replace-Member $boundary 'GameObject' 'GetComponentsInChildren' @'
public T[] GetComponentsInChildren<T>(bool inactive = false) where T : class
{
    if (typeof(T) == typeof(ExplosionDebrisLauncher)) return (T[])(object)debrisLaunchers;
    MonoBehaviour[] components = new MonoBehaviour[] { projectile, projectile.specRigidbody,
        projectile.sprite, other, preDisabled, projectile.retirementAnimator,
        projectile.spawnedTrail, projectile.trailController, projectile.explosive, projectile.tiledTrail };
    List<T> matches = new List<T>();
    foreach (MonoBehaviour component in components)
        if (component is T) matches.Add(component as T);
    return matches.ToArray();
}
public void GetComponentsInChildren<T>(bool inactive, List<T> result) where T : class
{
    result.Clear();
    result.AddRange(GetComponentsInChildren<T>(inactive));
}
'@
    $boundary = Replace-Once $boundary 'public class tk2dSpriteAnimator : MonoBehaviour { }' @'
public class tk2dSpriteAnimator : MonoBehaviour
{
    public int starts;
    public void OnSpawned() { if (enabled) starts++; }
    public void OnDespawned() { }
}
'@
    $boundary = Replace-Member $boundary 'Projectile' 'OnSpawned' @'
public void OnSpawned()
{
    RetirementSpawnPrefix();
    if (enabled) Start();
}
'@
    $boundary = Replace-Member $boundary 'Projectile' 'OnDespawned' @'
public virtual void OnDespawned()
{
    RetirementDespawnPrefix();
    despawns++;
    m_initialized = false;
}
'@
    $boundary = Replace-Once $boundary 'try { projectile.OnSpawned(); }' @'
try
{
    if (retirementBeforeSpawn != null) retirementBeforeSpawn(projectile);
    projectile.OnSpawned();
    projectile.retirementAnimator.OnSpawned();
}
'@
    $boundary = Replace-Member $boundary 'SpawnManager' 'Despawn' @'
public static bool Despawn(GameObject instance)
{
    retirementDespawnCalls++;
    Projectile.retireOrder.Add("despawn");
    Projectile projectile = instance.projectile;
    if (projectile == null || !freshCreated.Contains(projectile))
    {
        UnityEngine.Object.Destroy(instance);
        return false;
    }
    if (despawned.Contains(projectile)) return true;
    retirementPoolReturns++;
    despawned.Add(projectile);
    if (retirementBeforeDespawn != null) retirementBeforeDespawn(projectile);
    descriptorBroadcast(instance);
    instance.activeInHierarchy = false;
    projectile.transform.parent = LastPrefabPool.spawnPool.group;
    return true;
}
'@
    $sources['NativeRetirementBoundaries.cs'] = $boundary
    foreach ($entry in $sources.GetEnumerator()) {
        $path = Join-Path $Out $entry.Key
        $generatedPaths.Add($path)
        [IO.File]::WriteAllText($path, $entry.Value, [Text.UTF8Encoding]::new($false))
    }
    $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $exe = Join-Path $Out 'native-projectile-retirement.exe'
    $compileSources = @($generatedPaths.ToArray()) + (Join-Path $PSScriptRoot 'NativeProjectileRetirementTests.cs') + (Join-Path $PSScriptRoot 'H4ProjectileExternalSeams.cs')
    $generatedPaths.Add($exe)
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $compiler /nologo /utf8output /codepage:65001 /langversion:5 /main:NativeProjectileRetirementTests "/out:$exe" @compileSources 2>&1 |
        Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    $result.compilerExit = $LASTEXITCODE
    if ($LASTEXITCODE -ne 0) { throw 'Fixture compilation failed; compilation failure is not a negative control.' }
    & $exe 2>&1 | Tee-Object -Variable testOutput | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.testExit = $LASTEXITCODE
    $testLines = @($testOutput | ForEach-Object { $_.ToString() })
    $summaries = @($testLines | Where-Object { $_ -match '^NATIVE_PROJECTILE_RETIREMENT ' })
    if ($summaries.Count -ne 1) { throw 'Expected exactly one retirement fixture summary.' }
    $summary = [regex]::Match($summaries[0], '^NATIVE_PROJECTILE_RETIREMENT checks=(\d+) failures=(\d+) errors=(\d+) native=false$')
    if (-not $summary.Success) { throw 'Invalid retirement fixture summary.' }
    $result.checks = [int]$summary.Groups[1].Value
    $outcomes = @($testLines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
    $actualCases = @($outcomes | ForEach-Object { ($_ -split ' ', 3)[1] })
    $result.failures = @($testLines | Where-Object { $_ -match '^FAIL ' } | ForEach-Object { ($_ -split ' ', 3)[1] })
    $result.errors = @($testLines | Where-Object { $_ -match '^ERROR ' })
    foreach ($line in $outcomes) {
        $outcome = [regex]::Match($line, '^(?:PASS ([a-z0-9-]+)|FAIL ([a-z0-9-]+) \| (.+)|ERROR ([a-z0-9-]+) .+)$')
        if (-not $outcome.Success) { throw 'Malformed retirement case outcome.' }
        if ($outcome.Groups[2].Success) {
            $result.failureAssertions[$outcome.Groups[2].Value] = $outcome.Groups[3].Value
        }
    }
    $expectedAssertions = [ordered]@{}
    if ($BaselineRevision) {
        $expectedAssertions = [ordered]@{
            'native-first-restores-before-pool-broadcast' = 'mod-disabled components were not restored before pool broadcast'
            'native-first-clears-presentation-without-replay' = 'presentation tables leaked'
            'native-first-reborrow-retracks-same-components' = 'product creation did not track the animator'
            'native-first-next-native-consumer-can-run-animator' = 'native consumer inherited a disabled animator'
            'arc-native-first-no-extra-ondespawned' = 'mod-disabled components were not restored'
        }
    } else {
        switch ($Mutation) {
            'NoRestore' { $expectedAssertions = [ordered]@{
                'native-first-restores-before-pool-broadcast' = 'mod-disabled components were not restored before pool broadcast'
                'native-first-reborrow-retracks-same-components' = 'product creation did not track the animator'
                'native-first-next-native-consumer-can-run-animator' = 'native consumer inherited a disabled animator'
                'arc-native-first-no-extra-ondespawned' = 'mod-disabled components were not restored'
            } }
            'NoStop' { $expectedAssertions = [ordered]@{
                'native-first-restores-before-pool-broadcast' = 'presentation survived before pool broadcast'
                'native-first-clears-presentation-without-replay' = 'presentation tables leaked'
                'native-first-next-native-consumer-can-run-animator' = 'native consumer inherited replica bookkeeping'
                'arc-native-first-no-extra-ondespawned' = 'presentation registration survived retirement'
            } }
            'ExtraArcCleanup' { $expectedAssertions = [ordered]@{
                'arc-native-first-no-extra-ondespawned' = 'native Arc death ran extra OnDespawned cleanup'
            } }
            'ReplayTerminal' { $expectedAssertions = [ordered]@{
                'native-first-clears-presentation-without-replay' = 'native death replayed terminal effects'
                'arc-native-first-no-extra-ondespawned' = 'native Arc death replayed terminal visuals'
            } }
        }
    }
    $result.expectedAssertions = $expectedAssertions
    if ($result.checks -ne $allCases.Count -or $outcomes.Count -ne $allCases.Count -or
        @(Compare-Object ($allCases | Sort-Object) ($actualCases | Sort-Object)).Count -ne 0 -or
        [int]$summary.Groups[2].Value -ne $result.failures.Count -or
        [int]$summary.Groups[3].Value -ne $result.errors.Count) {
        throw 'Incomplete retirement case execution.'
    }
    if ($result.errors.Count -ne 0) { throw 'Fixture or runtime errors are not product negative controls.' }
    if ($ExpectRegression) {
        if ($expectedAssertions.Count -eq 0 -or $result.testExit -ne 1 -or
            $result.failures.Count -ne $expectedAssertions.Count -or
            @(Compare-Object ($expectedAssertions.Keys | Sort-Object) ($result.failures | Sort-Object)).Count -ne 0) {
            throw 'Expected targeted behavioral failures and passing controls were not observed.'
        }
        foreach ($name in $expectedAssertions.Keys) {
            if ($result.failureAssertions[$name] -cne $expectedAssertions[$name]) {
                throw "Unexpected assertion for negative control: $name"
            }
        }
        $result.status = 'EXPECTED_PRODUCT_REGRESSION'
    } else {
        if ($result.testExit -ne 0 -or $result.failures.Count -ne 0) { throw 'Retirement fixture failed.' }
        $result.status = 'PASS_OFFLINE'
    }
}
catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
    throw
}
finally {
    $result.cleanup = 'NOT_ATTEMPTED'
    $canWriteResult = $false
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Out)) -ine $tempRoot) {
            throw 'Cleanup output is outside the owned TEMP child.'
        }
        Assert-PlainAncestors $Out
        $outputItem = Get-Item -LiteralPath $Out -Force
        if (-not $outputItem.PSIsContainer -or
            (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) {
            throw 'Output directory ownership changed.'
        }
        $canWriteResult = $true
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $candidateProcess = $_
            $usesOutput = $candidateProcess.ExecutablePath -and
                $candidateProcess.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)
            if (-not $usesOutput -and $candidateProcess.CommandLine) {
                foreach ($generatedPath in $generatedPaths) {
                    if ($candidateProcess.CommandLine.IndexOf($generatedPath, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                        $usesOutput = $true
                        break
                    }
                }
            }
            $candidateProcess.ProcessId -ne $PID -and $usesOutput
        })
        if ($live.Count -gt 0) { throw 'A live process still references generated output.' }
        $removable = [Collections.Generic.List[string]]::new()
        foreach ($path in $generatedPaths) {
            $resolved = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($resolved) -ine $Out) { throw 'Cleanup escapes owned output.' }
            if (-not (Test-Path -LiteralPath $resolved)) { continue }
            $item = Get-Item -LiteralPath $resolved -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw 'Generated file is a directory or reparse point.'
            }
            if ((Get-Acl -LiteralPath $resolved).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) {
                throw 'Generated file ownership changed.'
            }
            $removable.Add($resolved)
        }
        foreach ($path in $removable) { Remove-Item -LiteralPath $path }
        $result.cleanup = 'REMOVED_GENERATED_SOURCES_AND_EXECUTABLE; RETAINED_LOGS_SPANS_RESULT'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    if ($canWriteResult) {
        try {
            $resultPath = Join-Path $Out 'result.json'
            if (Test-Path -LiteralPath $resultPath) { throw 'Result path unexpectedly already exists.' }
            $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $resultPath -Encoding utf8NoBOM
        } catch { $result.evidenceWrite = 'BLOCKED: ' + $_.Exception.Message }
    } else { $result.evidenceWrite = 'BLOCKED: output path or ownership could not be verified.' }
    $result | ConvertTo-Json -Depth 6
}
