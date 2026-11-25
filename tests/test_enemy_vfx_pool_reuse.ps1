#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$NativeRoot,
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$BaselineRevision = '',
    [ValidateSet('', 'NoReferenceBinding', 'RemoveInsteadOfNull', 'RootOnly')][string]$Mutation = ''
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-r10-enemy-vfx-'
$productRoot = Split-Path -Parent $SourceDirectory
$source = if ($BaselineRevision) {
    $lines = & git -C $productRoot show ($BaselineRevision + ':src/EtgMultiplayerEnemyVfx.cs')
    if ($LASTEXITCODE) { throw 'Baseline source unavailable' }
    $lines -join "`n"
} else { [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerEnemyVfx.cs')) }
if ($BaselineRevision -and $Mutation) { throw 'Choose baseline or mutation' }
if ($Mutation -eq 'NoReferenceBinding') {
    if ([regex]::Matches($source, [regex]::Escape('reference.references = references;')).Count -ne 1) { throw 'Binding mutation target mismatch' }
    $source = $source.Replace('reference.references = references;', 'reference.references = null;')
}
if ($Mutation -eq 'RootOnly') {
    if ([regex]::Matches($source, [regex]::Escape('owner = owner.ChildAnimator;')).Count -ne 1) { throw 'Child mutation target mismatch' }
    $source = $source.Replace('owner = owner.ChildAnimator;', 'owner = null;')
}
function Get-Method([string]$Text, [string]$Name, [string]$Indent = '        ') {
    $parameters = if ($Name -eq 'DespawnInstance') { 'Transform xform, bool sendEventMessage' } else { '[^;]*?' }
    $match = [regex]::Matches($Text, '(?ms)^' + $Indent + '(?:private|public|internal) [^\r\n]*\b' + $Name + '\(' + $parameters + '\)\s*\{.*?^' + $Indent + '\}')
    if ($match.Count -ne 1) { throw "Expected one method: $Name; got $($match.Count)" }
    $match[0].Value
}
$members = foreach ($name in @('ReplayEnemyVfx', 'PruneVfxPools', 'EnemyVfxChainAt', 'EnemyVfxResolveName', 'EnemyVfxRootPoolsUnanchored')) {
    Get-Method $source $name
}
$nativePool = [IO.File]::ReadAllText((Join-Path $NativeRoot 'PathologicalGames/PrefabPool.cs'))
$nativeVfx = [IO.File]::ReadAllText((Join-Path $NativeRoot 'VFXComplex.cs'))
$generated = @(
    'using System; using System.Collections.Generic; using UnityEngine; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {',
    ($members -join "`n"),
    '} public static class EnemyVfxWire { public const byte Play=1, Stop=2, KillAll=3, HasPosition=1, HasNormal=2, HasVelocity=4, HasRootOffset=8; public const int ChainMax=7, ChainMask=0x70, ChainShift=4; public struct Record { public ushort id; public byte kind, flags; public uint nameHash, hostMillis; public float positionX, positionY, normalX, normalY, velocityX, velocityY; }',
    (Get-Method ([IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerEnemyVfxWire.cs'))) 'HashName'),
    (Get-Method ([IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerEnemyVfxWire.cs'))) 'ChainDepth'),
    (Get-Method ([IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerEnemyVfxWire.cs'))) 'WithChainDepth'),
    '} } namespace PathologicalGames { public partial class PrefabPool {',
    (Get-Method $nativePool 'SpawnInstance' "`t"),
    (Get-Method $nativePool 'DespawnInstance' "`t" | Select-Object -Last 1),
    '} } public partial class VFXComplex {',
    (Get-Method $nativeVfx 'RemoveDespawnedVfx' "`t"),
    (Get-Method $nativeVfx 'DestroyAll' "`t"),
    (Get-Method $nativeVfx 'ForEach' "`t"),
    '}'
)
$generatedPath = Join-Path $run.Scratch 'ProductAndNative.cs'
[IO.File]::WriteAllText($generatedPath, ($generated -join "`n"))
$assemblyPath = Join-Path $run.Scratch 'EnemyVfxPoolReuseTests.dll'
$fixtureSource = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'EnemyVfxPoolReuseTests.cs'))
$fixtureSource = 'using EtgMultiplayer;' + "`n" + $fixtureSource
$fixturePath = Join-Path $run.Scratch 'Fixture.cs'
[IO.File]::WriteAllText($fixturePath, $fixtureSource)
$referenceSource = Join-Path $SourceDirectory 'EtgMultiplayerEnemyVfxPoolReference.cs'
$inputs = @($generatedPath, $fixturePath)
if (Test-Path -LiteralPath $referenceSource) {
    $referenceText = [IO.File]::ReadAllText($referenceSource)
    if ($Mutation -eq 'RemoveInsteadOfNull') {
        if ([regex]::Matches($referenceText, [regex]::Escape('references[index] = null;')).Count -ne 1) { throw 'Removal mutation target mismatch' }
        $referenceText = $referenceText.Replace('references[index] = null;', 'references.RemoveAt(index);')
    }
    $referencePath = Join-Path $run.Scratch 'EnemyVfxPoolReference.cs'
    [IO.File]::WriteAllText($referencePath, $referenceText)
    $inputs += $referencePath
}
$compileExit = 1
$testExit = -1
$cleanup = 'NOT_RUN'
$originalConsole = [Console]::Out
$testOutput = [IO.StringWriter]::new()
try {
    Add-Type -Path $inputs -OutputAssembly $assemblyPath -IgnoreWarnings 3> (Join-Path $run.Output 'compile.log')
    $compileExit = 0
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($assemblyPath))
    [Console]::SetOut($testOutput)
    $testExit = $assembly.GetType('EnemyVfxPoolReuseTests').GetMethod('Run').Invoke($null, @())
} catch {
    $_ | Out-String | Set-Content -LiteralPath (Join-Path $run.Output 'error.log') -Encoding utf8NoBOM
    throw
} finally {
    [Console]::SetOut($originalConsole)
    [IO.File]::WriteAllText((Join-Path $run.Output 'test.log'), $testOutput.ToString())
    Write-Output $testOutput.ToString()
    try { Remove-OfflineFixtureScratch $run; $cleanup = 'CLEANED' } catch { $cleanup = 'BLOCKED: ' + $_.Exception.Message }
    [ordered]@{ source = $SourceDirectory; baseline = $BaselineRevision; mutation = $Mutation; compileExit = $compileExit;
        testExit = $testExit; cleanup = $cleanup; nativeExecution = $false;
        boundary = 'Actual ReplayEnemyVfx and native PrefabPool/VFXComplex methods; Unity objects, messaging, AIAnimator spawn dispatch and allocation are CLR boundary models' } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run.Output 'result.json') -Encoding utf8NoBOM
}
if ($compileExit -ne 0 -or $testExit -ne 0) { throw 'Enemy VFX pool reuse regression failed' }
