#requires -Version 7.0
param([string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $root ('build/h4-projectile-buffers-' + [guid]::NewGuid().ToString('N')) }
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Fresh output required' }
$null = New-Item -ItemType Directory -Path $OutputDirectory
$body = [IO.File]::ReadAllText((Join-Path $root 'src/EtgMultiplayerProjectiles.cs'))
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($name in 'ApplyPreparedHide', 'RestorePreparedHideColliders', 'RestorePreparedHideRenderers', 'ReturnPreparedHideState', 'AbandonPreparedHideState') {
    $found = [regex]::Matches($body, '(?ms)^        private [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
    if ($found.Count -ne 1) { throw "Expected one method $name" }
    $pieces.Add($found[0].Value)
}
$pieces.Add([regex]::Match($body, '(?ms)^        private sealed class PreparedHideState\b.*?^        \}').Value)
$tracking = [regex]::Matches($body, '(?s)List<MonoBehaviour> disabled = BeginDisabledComponentTracking\(projectile\);.*?scratchProjectileBehaviours.Clear\(\);')
if ($tracking.Count -ne 1) { throw 'Expected actual replica component tracking block' }
$pieces.Add('private void DisableReplicaComponents(Projectile projectile, GameObject go) {' + $tracking[0].Value + '}')
foreach ($name in 'preparedHidePool', 'preparedHideStates', 'scratchProjectileRenderers', 'scratchProjectileColliders', 'scratchProjectileRigidbodies', 'scratchProjectileBehaviours') {
    $found = [regex]::Matches($body, '(?m)^        private readonly [^;\r\n]*\b' + $name + ' = [^;]+;')
    if ($found.Count -ne 1) { throw "Expected one field $name" }
    $pieces.Add($found[0].Value)
}
$pieces.Add('} }')
$source = $pieces -join "`n"
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
function Invoke-Case([string]$Name, [string]$Text, [string]$Expected = '') {
    $path = Join-Path $OutputDirectory ($Name + '.cs')
    $exe = Join-Path $OutputDirectory ($Name + '.exe')
    [IO.File]::WriteAllText($path, $Text)
    & $compiler -nologo -utf8output -langversion:5 -optimize+ "-out:$exe" $path (Join-Path $PSScriptRoot 'H4ProjectileBuffersTests.cs')
    if ($LASTEXITCODE) { throw "Compilation failed: $Name" }
    $output = @(& $exe)
    $code = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $OutputDirectory ($Name + '.log'))
    if ($Expected) {
        if ($code -eq 0 -or ($output -join "`n") -notmatch [regex]::Escape('FAIL ' + $Expected)) { throw "Mutation survived: $Name" }
        Write-Output "MUTATION-CAUGHT $Name"
    } else {
        $output | Write-Output
        if ($code) { throw 'Positive control failed' }
    }
}
Invoke-Case candidate $source
foreach ($mutation in @(
    @{ Name='creation-array-scans'; Old='go.GetComponentsInChildren<MonoBehaviour>(true, scratchProjectileBehaviours);'; New='scratchProjectileBehaviours.Clear(); scratchProjectileBehaviours.AddRange(go.GetComponentsInChildren<MonoBehaviour>(true));'; Failure='steady real creation component scans allocate zero bytes' },
    @{ Name='array-scans'; Old='go.GetComponentsInChildren<Renderer>(true, scratchProjectileRenderers);'; New='scratchProjectileRenderers.Clear(); scratchProjectileRenderers.AddRange(go.GetComponentsInChildren<Renderer>(true));'; Failure='prepared scans avoid array-returning Unity API' },
    @{ Name='no-pool-reuse'; Old='preparedHidePool.Count > 0 ? preparedHidePool.Pop() : new PreparedHideState()'; New='new PreparedHideState()'; Failure='steady prepared hide and retirement allocate zero bytes' },
    @{ Name='restore-disabled'; Old='if (!renderer.enabled) continue;'; New=''; Failure='restoration preserves disabled components and other prepared projectiles' }
)) {
    if (-not $source.Contains($mutation.Old)) { throw "Missing mutation $($mutation.Name)" }
    Invoke-Case $mutation.Name $source.Replace($mutation.Old, $mutation.New) $mutation.Failure
}
Write-Output "H4-PROJECTILE-EVIDENCE $OutputDirectory"
exit 0
