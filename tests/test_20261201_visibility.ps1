param([switch]$Mutations, [string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { Join-Path $project ('build/visibility-20261201-' + [Guid]::NewGuid().ToString('N')) }
if (-not $run.StartsWith([IO.Path]::GetFullPath((Join-Path $project 'build')) + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be below candidate build directory' }
if (Test-Path -LiteralPath $run) { throw 'Fresh output required' }
New-Item -ItemType Directory -Path $run | Out-Null
Write-Output "VISIBILITY_OUTPUT $run"
$mod = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerMod.cs'))
$parts = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerReplicaParts.cs'))
$world = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerWorld.cs'))
function Extract([string]$Pattern, [string]$Source = $mod) {
    $matches = [regex]::Matches($Source, $Pattern)
    if ($matches.Count -ne 1) { throw "Extraction mismatch: $Pattern" }
    $matches[0].Value
}
$state = Extract '(?ms)^        private sealed class EnemyState\s*\{.*?^        \}'
$presence = Extract '(?ms)^        private void ApplyEnemyPresence\([^)]*\)\s*\{.*?^        \}'
$visibility = Extract '(?ms)^        private static void ApplyEnemyVisibility\([^)]*\)\s*\{.*?^        \}'
$childVisibility = Extract '(?ms)^        private void ApplyEnemyChildVisibility\([^)]*\)\s*\{.*?^        \}'
$tick = Extract '(?ms)^        private void TickEnemyGhosts\([^)]*\)\s*\{.*?^        \}'
$parked = 'if (EnemyReplicaParked(st, localViewport, hasViewport)) continue;'
if ($tick.IndexOf($parked) -lt 0 -or
    $tick.IndexOf($parked) -gt $tick.IndexOf('ApplyEnemyPresence(st);') -or
    -not $tick.Contains('if (collisionChanged || bodyStale)')) { throw 'Existing parked/moving-body gates missing' }
$recovery = Extract '(?ms)^        private void TickEnemyRecovery\([^)]*\)\s*\{.*?^        \}' $world
$broadcast = Extract '(?ms)^        private void BroadcastEnemySnap\([^)]*\)\s*\{.*?^        \}'
$enemyLoop = 'foreach (KeyValuePair<int, EnemyState>'
$viewportRead = 'bool hasViewport = LocalGameplayViewport(out localViewport);'
foreach ($consumer in @($tick, $recovery)) {
    if ([regex]::Matches($consumer, 'LocalGameplayViewport\(').Count -ne 1 -or
        $consumer.IndexOf($viewportRead) -lt 0 -or $consumer.IndexOf($viewportRead) -gt $consumer.IndexOf($enemyLoop)) {
        throw 'Expected one local viewport read before each client enemy loop'
    }
}
$collectViewports = 'int viewportCount = sessionStarted ? CollectEnemyScopeViewports() : 0;'
if (-not $recovery.Contains('if (EnemyReplicaParked(staleState, localViewport, hasViewport)) continue;') -or
    [regex]::Matches($broadcast, 'CollectEnemyScopeViewports\(').Count -ne 1 -or
    $broadcast.IndexOf($collectViewports) -lt 0 -or $broadcast.IndexOf($collectViewports) -gt $broadcast.IndexOf($enemyLoop) -or
    -not $broadcast.Contains('if (ShouldSyncEnemy(kv.Value, viewportCount)) alive.Add(kv);')) {
    throw 'Expected client parking and host viewport union in the enemy loops'
}
Write-Output 'VISIBILITY_GHOST_WIRING PASS shared viewport reads and moving-body gates; staticOnly=True'
$runtime = [IO.File]::ReadAllText((Join-Path $project 'tests/ReplicaBodyMotionTests.cs'))
function Replace-Once([string]$Text, [string]$Before, [string]$After) {
    if ([regex]::Matches($Text, [regex]::Escape($Before)).Count -ne 1) { throw "Fixture adaptation mismatch: $Before" }
    $Text.Replace($Before, $After)
}
foreach ($type in @('Component','Transform','GameObject','Renderer','AIActor','tk2dBaseSprite','SpeculativeRigidbody')) {
    $runtime = Replace-Once $runtime "public class $type :" "public partial class $type :"
}
$runtime = Replace-Once $runtime 'public struct Vector3' 'public partial struct Vector3'
$runtime = Replace-Once $runtime 'public bool activeInHierarchy = true;' 'public bool activeInHierarchy { get { return activeSelf && (transform.parent == null || transform.parent.gameObject.activeInHierarchy); } }'
$runtime = Replace-Once $runtime 'public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }' 'public T GetComponent<T>() where T : class { if (typeof(T) == typeof(GunHandController)) GameObject.gunHandComponentLookups++; return gameObject.GetComponent<T>(); }'
$runtime = Replace-Once $runtime 'public bool enabled = true; public Material material;' 'public Material material;'
$runtime = Replace-Once $runtime 'public void UpdateZDepth() { depthUpdates++; renderedHeight = HeightOffGround; }' 'public void UpdateZDepth() { depthUpdates++; renderedHeight = HeightOffGround; IsZDepthDirty = false; if (simulateDepth) { Vector3 current = transform.position; current.z = current.y - HeightOffGround + (depthUsesTrimmedBounds && IsPerpendicular ? 2f * GetBounds().min.y : 0f); transform.position = current; } }'
$runtime = Replace-Once $runtime 'private sealed class EnemyState { public AIActor actor; public bool hittable = true; }' ''
$runtimePath = Join-Path $run 'Runtime.cs'
[IO.File]::WriteAllText($runtimePath, $runtime)
$fixture = Join-Path $PSScriptRoot 'test_20261201_visibility.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$shared = @('EtgMultiplayerReplaySpriteMesh.cs','EtgMultiplayerBossPartsWire.cs','EtgMultiplayerProtocol.cs',
    'EtgMultiplayerReliableStream.cs','EtgMultiplayerEnemyGunPoseWire.cs') | ForEach-Object { Join-Path $project "src/$_" }
function Run-Case([string]$Name, [string]$Visibility, [string]$Parts, [string]$Expected = '') {
    $slice = Join-Path $run "$Name.cs"
    $partPath = Join-Path $run "$Name-parts.cs"
    $exe = Join-Path $run "$Name.exe"
    [IO.File]::WriteAllText($slice, ('using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
        $state + $presence + $childVisibility + $Visibility + '} }'))
    [IO.File]::WriteAllText($partPath, $Parts)
    $compile = & $compiler -noconfig -nologo -utf8output -codepage:65001 -langversion:5 '-main:Visibility20261201Main' "-out:$exe" `
        "-r:$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/System.dll" `
        "-r:$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/System.Core.dll" $slice $partPath $runtimePath $fixture @shared 2>&1 | Out-String
    [IO.File]::WriteAllText((Join-Path $run "$Name-compile.log"), $compile)
    if ($LASTEXITCODE -ne 0) { throw "Compile failed: $Name; see $run/$Name-compile.log" }
    $output = & $exe 2>&1 | Out-String
    $testExit = $LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $run "$Name.log"), $output)
    if ($Expected) {
        if ($testExit -eq 0 -or -not $output.Contains($Expected)) { throw "Mutation survived or failed unexpectedly: $Name : $output" }
        Write-Output "MUTATION REJECTED $Name"
    } else {
        Write-Output $output.TrimEnd()
        if ($testExit -ne 0) { throw "Tests failed: $Name" }
    }
}
Run-Case 'baseline' $visibility $parts
if ($Mutations) {
    foreach ($mutation in @(
        @('scan-every-frame', 'Time.unscaledTime >= state.visibilityRefreshAt', 'true', 'stable visibility performs no hierarchy scans'),
        @('body-height', 'sprite.HeightOffGround = state.bodyHeight;', '', 'body height changes without visibility changes'),
        @('nested-child', 'state.visibilityHierarchyCount != hierarchyCount', 'false', 'nested attachment hidden immediately'),
        @('gunhand', 'ancestor.GetComponent<GunHandController>() == null', 'true', 'GunHand and particles remain separately controlled'),
        @('inactive-gunhand', 'ancestor.GetComponent<GunHandController>() == null', '(!ancestor.gameObject.activeInHierarchy || ancestor.GetComponent<GunHandController>() == null)', 'inactive mimic cache excludes GunHand descendants'),
        @('inactive-gunhand-discovery', 'GetComponentInChildren<GunHandController>(true)', 'GetComponentInChildren<GunHandController>(false)', 'inactive mimic cache excludes GunHand descendants'),
        @('stale-gunhand-discovery', 'state.visibilityHasGunHandController = state.actor.GetComponentInChildren<GunHandController>(true)', 'if (cacheChanged) state.visibilityHasGunHandController = state.actor.GetComponentInChildren<GunHandController>(true)', 'late inactive GunHand keeps its weapon hidden on wake'),
        @('ordinary-gunhand-walk', 'if (!state.visibilityHasGunHandController) { renderers[kept++] = renderer; continue; }', '', 'ordinary visibility skips per-renderer GunHand lookups'),
        @('native-hide', '|| !sprite.enabled || sprite.renderer.enabled != state.visible;', '|| !sprite.enabled;', 'native forced hide repaired'),
        @('same-count-replacement', 'Time.unscaledTime >= state.visibilityRefreshAt', 'false', 'same-count nested replacement refreshed'),
        @('geometry-depth', '|| state.visibilityDepthOffset != depthOffset', '', 'sprite frame trimmed bounds update depth'),
        @('child-authority', 'if (child.Key != null && child.Key.enabled != child.Value) child.Key.enabled = child.Value;', 'if (child.Key != null) child.Key.enabled = true;', 'root restore retains child hidden authority')
    )) {
        $changed = Replace-Once $visibility $mutation[1] $mutation[2]
        Run-Case $mutation[0] $changed $parts $mutation[3]
    }
    $originalChildVisibility = $childVisibility
    $childVisibility = Replace-Once $childVisibility 'visible &= state.visible;' ''
    Run-Case 'child-root-hidden' $visibility $parts 'root hidden clamps child channel immediately'
    $childVisibility = $originalChildVisibility
    foreach ($mutation in @(
        @('rebuild-every-frame', 'if (!part.collisionPrimed || collisionChanged || shapeChanged', 'if (true || collisionChanged || shapeChanged', 'stationary body does not rebuild'),
        @('collision-change', 'bool collisionChanged = part.body.CollideWithOthers != collides;', 'bool collisionChanged = false;', 'hittability change rebuilds'),
        @('body-movement', '(position - part.bodyPosition).sqrMagnitude >= 0.0009765625f', 'false', 'accumulated subpixel movement rebuilds')
    )) {
        $changed = Replace-Once $parts $mutation[1] $mutation[2]
        Run-Case $mutation[0] $visibility $changed $mutation[3]
    }
}
Write-Output 'VISIBILITY_20261201_SUMMARY failures=0 nativeUnityExecution=False'
