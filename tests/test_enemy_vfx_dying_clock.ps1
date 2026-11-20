#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src')
)
$ErrorActionPreference = 'Stop'
$run = [IO.Path]::GetFullPath($OutputDirectory)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
if (-not $run.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'OUTPUT_MUST_BE_TEMP' }
if (Test-Path -LiteralPath $run) { throw 'OUTPUT_NOT_FRESH' }
$null = New-Item -ItemType Directory -Path $run
$source = Get-Content -LiteralPath (Join-Path $SourceDirectory 'EtgMultiplayerEnemyVfx.cs') -Raw
$members = foreach ($name in @('NoteEnemyVfxDying', 'EnemyVfxDyingBodyFor', 'EnemyVfxDyingIdFor', 'PruneEnemyVfxDying', 'EvictOldestEnemyVfxDying')) {
    $match = [regex]::Match($source, '(?ms)^        private [^\r\n]+ ' + $name + '\([^\r\n]*\)\s*\{.*?^        \}')
    if (-not $match.Success) { throw "METHOD_NOT_FOUND: $name" }
    $match.Value.Replace('private ', 'public ')
}
$constants = foreach ($name in @('EnemyVfxDyingSeconds', 'EnemyVfxDyingMax')) {
    $match = [regex]::Match($source, '(?m)^        private const \w+ ' + $name + ' = [^;]+;')
    if (-not $match.Success) { throw "CONSTANT_NOT_FOUND: $name" }
    $match.Value
}
$wrapper = @'
using System;
using System.Collections.Generic;
using UnityEngine;
namespace EtgMultiplayer {
public sealed class EtgMultiplayerPlugin {
    private bool IsClient = false;
    private bool hosting = true;
    private sealed class EnemyVfxDyingBody { public AIActor actor; public float until; }
    private readonly Dictionary<ushort, EnemyVfxDyingBody> enemyVfxDying = new Dictionary<ushort, EnemyVfxDyingBody>();
    private readonly List<ushort> enemyVfxDyingStale = new List<ushort>();
    private int enemyVfxDyingNoted;
    public int Count { get { return enemyVfxDying.Count; } }
    public void DestroyActorForTest(ushort id) { enemyVfxDying[id].actor = null; }
'@
$generated = Join-Path $run 'EnemyVfxDyingProduct.cs'
($wrapper + ($constants -join "`n") + ($members -join "`n") + '}}') |
    Set-Content -LiteralPath $generated -Encoding utf8NoBOM
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $run 'EnemyVfxDyingClockTests.exe'
$compile = @(& $csc /nologo /noconfig /langversion:5 /target:exe ("/out:" + $exe) $generated (Join-Path $PSScriptRoot 'EnemyVfxDyingClockTests.cs') 2>&1)
$compileExit = $LASTEXITCODE
$compile | Set-Content -LiteralPath (Join-Path $run 'compile.log') -Encoding utf8NoBOM
if ($compileExit -ne 0) { $compile; throw 'COMPILE_FAILED' }
$output = @(& $exe 2>&1)
$runExit = $LASTEXITCODE
$output | Set-Content -LiteralPath (Join-Path $run 'result.log') -Encoding utf8NoBOM
[ordered]@{ source = $SourceDirectory; compileExit = $compileExit; runExit = $runExit; boundary = 'actual five lifetime methods; Unity body and clocks are boundary stubs'; output = $output } |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8NoBOM
$output
if ($runExit -ne 0) { throw 'TEST_FAILED' }
