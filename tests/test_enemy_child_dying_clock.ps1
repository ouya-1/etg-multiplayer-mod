#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or (Test-Path -LiteralPath $out)) { throw 'FRESH_ABSOLUTE_OUTPUT_REQUIRED' }
$null = New-Item -ItemType Directory -Path $out
$child = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerEnemyChildAnimator.cs'))
$vfx = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerEnemyVfx.cs'))
$members = foreach ($name in 'TickEnemyChildAnimator','ObserveEnemyChildren','TrackHostEnemyChildAnimator','EnemyChildTableRetry') {
    $found = [regex]::Matches($child, '(?ms)^        private (?:static )?\w+ ' + $name + '\([^)]*\).*?^        \}')
    if ($found.Count -ne 1) { throw "CHILD_METHOD_NOT_UNIQUE $name" }
    $found[0].Value
}
foreach ($name in 'NoteEnemyVfxDying','EnemyVfxDyingBodyFor','PruneEnemyVfxDying','EvictOldestEnemyVfxDying') {
    $found = [regex]::Matches($vfx, '(?ms)^        private \w+ ' + $name + '\([^)]*\).*?^        \}')
    if ($found.Count -ne 1) { throw "VFX_METHOD_NOT_UNIQUE $name" }
    $members += $found[0].Value
}
foreach ($name in 'EnemyVfxDyingMax','EnemyVfxDyingSeconds','EnemyVfxAdvancedDragunDyingSeconds','AdvancedDraGunEnemyGuid') {
    $found = [regex]::Matches($vfx, '(?m)^        private const \w+ ' + $name + ' = [^;]+;')
    if ($found.Count -ne 1) { throw "VFX_CONSTANT_NOT_UNIQUE $name" }
    $members += $found[0].Value
}
$found = [regex]::Matches($vfx, '(?ms)^        private sealed class EnemyVfxDyingBody\b.*?^        \}')
if ($found.Count -ne 1) { throw 'DYING_BODY_NOT_UNIQUE' }
$members += $found[0].Value
$source = Join-Path $out 'Product.cs'
[IO.File]::WriteAllText($source, 'using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($members -join "`n") + '} }', [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'EnemyChildDyingClockTests.exe'
& $compiler -nologo -noconfig -utf8output -codepage:65001 -langversion:5 -r:System.dll -r:System.Core.dll "-out:$exe" $source (Join-Path $PSScriptRoot 'EnemyChildDyingClockTests.cs') 2>&1 | Tee-Object -FilePath (Join-Path $out 'compile.log')
if ($LASTEXITCODE -ne 0) { throw 'CHILD_DYING_CLOCK_COMPILE_FAILED' }
& $exe 2>&1 | Tee-Object -FilePath (Join-Path $out 'tests.log')
if ($LASTEXITCODE -ne 0) { throw 'CHILD_DYING_CLOCK_TEST_FAILED' }
