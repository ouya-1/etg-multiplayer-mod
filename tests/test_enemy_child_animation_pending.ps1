#requires -Version 7.0
# #826: offline only. Compile this checkout's complete child-animation sources plus
# verbatim dependency declarations. No mutation, prebuilt product, or identity manifest.
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src')
)
$ErrorActionPreference = 'Stop'
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory)) { throw 'OUTPUT_MUST_BE_ABSOLUTE' }
$out = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($out) -ne $tempRoot) { throw 'OUTPUT_NOT_TEMP_CHILD' }
if (Test-Path -LiteralPath $out) { throw 'OUTPUT_NOT_FRESH' }
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw 'CSC_NOT_FOUND' }
Write-Output "ENEMY_CHILD_PENDING output=$out (exclusive TEMP; retains result.log)"
$null = Get-Item -LiteralPath $tempRoot
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
$exe = Join-Path $out 'EnemyChildAnimationPendingTests.exe'
$dependencies = Join-Path $out 'ProductDependencies.cs'
$null = Start-Transcript -LiteralPath (Join-Path $out 'result.log')
try {
    # These two short members close at their declaration indentation. Copy the
    # whole declaration unchanged; never reimplement the sequence comparator.
    $modPath = Join-Path $SourceDirectory 'EtgMultiplayerMod.cs'
    $mod = [IO.File]::ReadAllText($modPath)
    $members = @()
    foreach ($signature in @('private static bool IsEnemySampleNewer(uint incoming, uint previous)', 'private bool IsClient')) {
        $matches = [regex]::Matches($mod, '(?ms)^        ' + [regex]::Escape($signature) + '\r?\n.*?^        \}')
        if ($matches.Count -ne 1) { throw "PRODUCT_MEMBER_NOT_UNIQUE: $signature" }
        $members += $matches[0].Value
        Write-Output "PRODUCT member=$signature source=$modPath"
    }
    $identityPath = Join-Path $SourceDirectory 'EtgMultiplayerIdentity.cs'
    $identity = [IO.File]::ReadAllText($identityPath)
    $revision = [regex]::Matches($identity, '(?m)^        private const byte ProtocolRevision = [^;]+;')
    if ($revision.Count -ne 1) { throw 'PROTOCOL_REVISION_NOT_UNIQUE' }
    $members += $revision[0].Value
    $protocolPath = Join-Path $SourceDirectory 'EtgMultiplayerProtocol.cs'
    $protocol = [IO.File]::ReadAllText($protocolPath)
    $constants = @()
    foreach ($name in @('Revision', 'EnvelopeSize', 'DatagramBudget', 'MaxInnerPayload', 'Magic')) {
        $matches = [regex]::Matches($protocol, '(?m)^        public const \w+ ' + $name + ' = [^;]+;')
        if ($matches.Count -ne 1) { throw "PROTOCOL_CONSTANT_NOT_UNIQUE: $name" }
        $constants += $matches[0].Value
    }
    $generated = "namespace EtgMultiplayer { public static class WireProtocol {`n" + ($constants -join "`n") +
        "`n} public partial class EtgMultiplayerPlugin {`n" + ($members -join "`n") + "`n} }`n"
    [IO.File]::WriteAllText($dependencies, $generated, [Text.UTF8Encoding]::new($false))
    $inputs = @((Join-Path $SourceDirectory 'EtgMultiplayerEnemyChildAnimation.cs'),
        (Join-Path $SourceDirectory 'EtgMultiplayerEnemyChildAnimationWire.cs'),
        (Join-Path $SourceDirectory 'EtgMultiplayerEnemyChildPose.cs'),
        (Join-Path $SourceDirectory 'EtgMultiplayerEnemyChildPoseWire.cs'),
        (Join-Path $SourceDirectory 'EtgMultiplayerEnemyChildPlayback.cs'),
        (Join-Path $SourceDirectory 'EtgMultiplayerProjectileWire.cs'),
        (Join-Path $PSScriptRoot 'EnemyChildAnimationPendingTests.cs'), $dependencies)
    Write-Output "ENEMY_CHILD_PENDING candidate=$SourceDirectory"
    Write-Output "PRODUCT constants=$protocolPath revision=$identityPath"
    $arguments = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5', '-target:exe',
        '-main:EtgMultiplayer.EtgMultiplayerPlugin', "-out:$exe",
        ('-r:' + (Join-Path (Split-Path -Parent $csc) 'System.dll')))
    Write-Output ('COMPILE ' + $csc + ' ' + ($arguments -join ' ') + ' ' + ($inputs -join ' '))
    & $csc @arguments @inputs
    $compileExit = $LASTEXITCODE
    Write-Output "ENEMY_CHILD_PENDING compileExit=$compileExit"
    if ($compileExit -ne 0) { throw 'ENEMY_CHILD_PENDING_COMPILE_FAILED' }
    Write-Output "RUN $exe"
    & $exe
    $testExit = $LASTEXITCODE
    Write-Output "ENEMY_CHILD_PENDING testExit=$testExit"
    if ($testExit -ne 0) { throw 'ENEMY_CHILD_PENDING_TEST_FAILED' }
} catch {
    Write-Output "ENEMY_CHILD_PENDING FAILED: $_"
    throw
} finally {
    # Remove only this invocation's two generated files, after checking location,
    # ownership and live consumers. Never touch source, local/, or other runs.
    try {
        $ancestor = Get-Item -LiteralPath $out
        while ($null -ne $ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE_ANCESTOR' }
            $ancestor = $ancestor.Parent
        }
        if ((Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0)) })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($generatedPath in @($exe, $dependencies)) {
            if (-not (Test-Path -LiteralPath $generatedPath)) { continue }
            if ((Get-Item -LiteralPath $generatedPath).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'SCRATCH_REPARSE' }
            if ((Get-Acl -LiteralPath $generatedPath).Owner -ne $owner) { throw 'SCRATCH_OWNER_MISMATCH' }
            Remove-Item -LiteralPath $generatedPath -Confirm:$false
            Write-Output "ENEMY_CHILD_PENDING cleanup: removed $generatedPath"
        }
        Write-Output "ENEMY_CHILD_PENDING retained $out\result.log"
    } finally { $null = Stop-Transcript }
}
