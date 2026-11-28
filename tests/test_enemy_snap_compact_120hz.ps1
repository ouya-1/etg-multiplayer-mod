#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src')
)
$ErrorActionPreference = 'Stop'

# Static source contract checks
$modPath = Join-Path $SourceDirectory 'EtgMultiplayerMod.cs'
$statusPath = Join-Path $SourceDirectory 'EtgMultiplayerEnemyStatus.cs'
$protoPath = Join-Path $SourceDirectory 'EtgMultiplayerProtocol.cs'

$modText = [IO.File]::ReadAllText($modPath)
$statusText = [IO.File]::ReadAllText($statusPath)
$protoText = [IO.File]::ReadAllText($protoPath)

if ($statusText -notmatch 'private const float EnemyStatusFastInterval = 0\.033f;') {
    throw 'STATIC_FAIL: EnemyStatusFastInterval must be 0.033f (30 Hz).'
}
if ($protoText -notmatch 'CompatibilityRevision\s*=\s*385;') {
    throw 'STATIC_FAIL: CompatibilityRevision must remain 385 (do not bump in Track 1).'
}
$sampleIdx = $modText.IndexOf('private void SampleAndFilterEnemySnapshots(', [StringComparison]::Ordinal)
if ($sampleIdx -lt 0) { throw 'STATIC_FAIL: SampleAndFilterEnemySnapshots not found.' }
$sampleEnd = $modText.IndexOf('private EnemyDeathDescriptor AssembleHostDeath(', $sampleIdx, [StringComparison]::Ordinal)
if ($sampleEnd -lt 0) { throw 'STATIC_FAIL: SampleAndFilterEnemySnapshots end marker not found.' }
$sampleBody = $modText.Substring($sampleIdx, $sampleEnd - $sampleIdx)

if ($sampleBody -match 'frameIdx != state\.hostSnapFrame') {
    throw 'STATIC_FAIL: SampleAndFilterEnemySnapshots must not mark stationary enemies dirty on frameIdx alone.'
}
if ($sampleBody -match 'Array\.IndexOf\(') {
    throw 'STATIC_FAIL: SampleAndFilterEnemySnapshots must use cached clipIdx lookup, not Array.IndexOf.'
}
if ($sampleBody -match 'a\.ShadowObject\.GetComponent<tk2dBaseSprite>\(\)') {
    throw 'STATIC_FAIL: SampleAndFilterEnemySnapshots must cache ShadowObject tk2dBaseSprite on EnemyState.'
}
Write-Host 'STATIC_CHECKS: PASS (EnemyStatusFastInterval=0.033f, CompatibilityRevision=385, zero hot-path Array.IndexOf/GetComponent/frameIdx-dirty)'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    throw "csc.exe not found at $csc"
}

$tmp = Join-Path ([IO.Path]::GetTempPath()) ('etg-snap-compact-120hz-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path $tmp -Force | Out-Null
try {
    $exe = Join-Path $tmp 'EnemySnapCompact120HzTests.exe'
    $sources = @(
        (Join-Path $SourceDirectory 'EtgMultiplayerProjectileWire.cs'),
        (Join-Path $SourceDirectory 'EtgMultiplayerEnemyGunPoseWire.cs'),
        (Join-Path $SourceDirectory 'EtgMultiplayerEnemySnapWire.cs'),
        (Join-Path $PSScriptRoot 'EnemySnapCompact120HzTests.cs')
    )
    & $csc /nologo /langversion:5 /optimize+ /out:$exe @sources
    if ($LASTEXITCODE -ne 0) {
        throw "COMPILE_FAILED: csc exited with $LASTEXITCODE"
    }
    & $exe
    if ($LASTEXITCODE -ne 0) {
        throw "TESTS_FAILED: exe exited with $LASTEXITCODE"
    }
    Write-Host 'ALL_TESTS_PASSED'
}
finally {
    Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
}
