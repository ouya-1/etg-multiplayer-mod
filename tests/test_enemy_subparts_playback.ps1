#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or (Test-Path -LiteralPath $out)) { throw 'FRESH_ABSOLUTE_OUTPUT_REQUIRED' }
$null = New-Item -ItemType Directory -Path $out
$source = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerEnemySubParts.cs'))
$members = foreach ($name in @('SubPartView', 'PendingSubPart', 'ToadieScepterView')) {
    $matches = [regex]::Matches($source, '(?ms)^        private sealed class ' + $name + '\b.*?^        \}')
    if ($matches.Count -ne 1) { throw "CLASS_NOT_UNIQUE: $name" }
    $matches[0].Value
}
foreach ($name in @('ApplyEnemySubPartVfx', 'ApplyToadieScepterPart', 'FindEnemySubPartClip', 'ApplyEnemySubPartTransform', 'GetEnemySubPartRecord', 'QueueEnemySubPartRecord', 'FillEnemySubPartTransform', 'FlushEnemySubPartsBatch', 'CommitEnemySubPartHost', 'HandleEnemySubParts')) {
    $matches = [regex]::Matches($source, '(?ms)^        private (?:static )?[\w.]+ ' + $name + '\([^)]*\).*?^        \}')
    if ($matches.Count -ne 1) { throw "METHOD_NOT_UNIQUE: $name" }
    $members += $matches[0].Value
}
$constant = [regex]::Matches($source, '(?m)^        private const int EnemySubPartsFrameTolerance = [^;]+;')
if ($constant.Count -ne 1) { throw 'TOLERANCE_NOT_UNIQUE' }
$members += $constant[0].Value
$playback = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerEnemyChildPlayback.cs'))
$seek = [regex]::Matches($playback, '(?ms)^        internal static void Seek\([^)]*\).*?^        \}')
if ($seek.Count -ne 1) { throw 'SEEK_NOT_UNIQUE' }
$drift = [regex]::Matches($playback, '(?ms)^        public static int Drift\([^)]*\).*?^        \}')
if ($drift.Count -ne 1) { throw 'DRIFT_NOT_UNIQUE' }
$product = Join-Path $out 'Product.cs'
$common = git -C $PSScriptRoot rev-parse --path-format=absolute --git-common-dir
$native = Join-Path (Split-Path $common -Parent) 'decompiled'
$ai = Get-Content (Join-Path $native 'AIAnimator.cs') -Raw
$effect = Get-Content (Join-Path $native 'GameActorFreezeEffect.cs') -Raw
$scale = [regex]::Match($ai, '(?ms)^\s*public float FpsScale\s*\{.*?^\t\}').Value
$tick = [regex]::Match($effect, 'float num6 = [^;]+;').Value
$write = [regex]::Match($effect, 'actor\.aiAnimator\.FpsScale = \(\(!actor\.IsFalling\)[^;]+;').Value
$thaw = [regex]::Match($effect.Substring($effect.IndexOf('public override void OnEffectRemoved(')), 'actor\.aiAnimator\.FpsScale = 1f;').Value
if (!$scale -or !$tick -or !$write -or !$thaw) { throw 'Native freeze source missing' }
$nativeMembers = "public partial class AIAnimator { $scale } public partial class AIActor { public void Accumulate() { var actor=this; $tick $write } public void Thaw() { var actor=this; $thaw } }"
[IO.File]::WriteAllText($product, 'using System; using UnityEngine; ' + $nativeMembers + ' namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($members -join "`n") + '} internal static class EnemyChildPlayback {' + $seek[0].Value + $drift[0].Value + '} }', [Text.UTF8Encoding]::new($false))
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'EnemySubPartsPlaybackTests.exe'
$dependencies = 'EtgMultiplayerEnemySubPartsWire.cs','EtgMultiplayerBossChildrenWire.cs','EtgMultiplayerProjectileWire.cs' | ForEach-Object { Join-Path $SourceDirectory $_ }
& $csc -nologo -noconfig -utf8output -codepage:65001 -langversion:5 -r:System.dll -r:System.Core.dll "-out:$exe" $product @dependencies (Join-Path $PSScriptRoot 'EnemySubPartsPlaybackTests.cs') 2>&1 | Tee-Object -FilePath (Join-Path $out 'compile.log')
if ($LASTEXITCODE -ne 0) { throw 'SUBPART_PLAYBACK_COMPILE_FAILED' }
& $exe 2>&1 | Tee-Object -FilePath (Join-Path $out 'tests.log')
if ($LASTEXITCODE -ne 0) { throw 'SUBPART_PLAYBACK_TEST_FAILED' }
