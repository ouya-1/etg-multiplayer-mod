#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [switch]$ApplyRootWiring
)
$ErrorActionPreference = 'Stop'
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory)) { throw 'OUTPUT_MUST_BE_ABSOLUTE' }
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $out) { throw 'OUTPUT_NOT_FRESH' }
$null = New-Item -ItemType Directory -Path $out
$text = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerMod.cs'))
$method = [regex]::Matches($text, '(?ms)^        private void ApplyEnemyBodyFrame\([^)]*\).*?^        \}')
if ($method.Count -ne 1) { throw 'BODY_CONSUMER_NOT_UNIQUE' }
$root = $method[0].Value
if ($ApplyRootWiring -and -not $root.Contains('ApplyMeduziRootFrame(')) {
    $start = $root.IndexOf('                if (st.guid == MeduziMuzzleGuid')
    $end = $root.IndexOf('                if (!bossPresentation', $start)
    if ($start -lt 0 -or $end -le $start) { throw 'ROOT_WIRING_ANCHOR_MISSING' }
    $root = $root.Substring(0, $start) + @'
                if (st.guid == MeduziMuzzleGuid
                    && ApplyMeduziRootFrame(enemyId, st, liveAnim, clip)) return;

'@ + $root.Substring($end)
    Write-Output 'ROOT_WIRING_OVERLAY applied to generated consumer only'
}
$members = @($root)
$boss = Get-Content -Raw -LiteralPath (Join-Path $SourceDirectory 'EtgMultiplayerBosses.cs')
$members += [regex]::Match($boss, '(?ms)^        private void TryStartClientMeduziIntro\([^)]*\).*?^        \}').Value
$meduzi = Get-Content -Raw -LiteralPath (Join-Path $SourceDirectory 'EtgMultiplayerMeduziBodyAnimation.cs')
foreach ($signature in 'sealed class MeduziBodyReplay','MeduziBodyReplay MeduziBodyReplayFor','void ReleaseMeduziRootAudio','void EndClientMeduziIntro','void DropMeduziRoot','bool ApplyMeduziRootFrame') {
    $members += [regex]::Match($meduzi, '(?ms)^        private ' + $signature + '\b.*?^        \}').Value
}
foreach ($name in @('ReplicaFrameDriftMax', 'ReplicaFrameNudgeSeconds')) {
    $constant = [regex]::Matches($text, '(?m)^        private const \w+ ' + $name + ' = [^;]+;')
    if ($constant.Count -ne 1) { throw "BODY_CONSTANT_NOT_UNIQUE: $name" }
    $members += $constant[0].Value
}
$file = Join-Path $out 'BodyConsumer.cs'
[IO.File]::WriteAllText($file, 'using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($members -join "`n") + '} }', [Text.UTF8Encoding]::new($false))
$playbackText = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerEnemyChildPlayback.cs'))
$seek = [regex]::Matches($playbackText, '(?ms)^        (?:private|internal) static void Seek\([^)]*\).*?^        \}')
if ($seek.Count -ne 1) { throw 'BODY_SEEK_NOT_UNIQUE' }
$drift = [regex]::Matches($playbackText, '(?ms)^        public static int Drift\([^)]*\).*?^        \}')
if ($drift.Count -ne 1) { throw 'BODY_DRIFT_NOT_UNIQUE' }
$playbackFile = Join-Path $out 'BodyPlayback.cs'
[IO.File]::WriteAllText($playbackFile, 'using System; namespace EtgMultiplayer { internal static class EnemyChildPlayback {' + $seek[0].Value + "`n" + $drift[0].Value + '} }', [Text.UTF8Encoding]::new($false))
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'EnemyBodyAnimationClockTests.exe'
$compile = @(& $csc -nologo -noconfig -utf8output -codepage:65001 -langversion:5 "-out:$exe" ("-r:" + (Join-Path (Split-Path -Parent $csc) 'System.dll')) ("-r:" + (Join-Path (Split-Path -Parent $csc) 'System.Core.dll')) $file $playbackFile (Join-Path $SourceDirectory 'EtgMultiplayerReplicaRootPlayback.cs') (Join-Path $PSScriptRoot 'EnemyBodyAnimationClockTests.cs') 2>&1)
$compileExit = $LASTEXITCODE
$compile | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
if ($compileExit -ne 0) { $compile; throw 'BODY_CLOCK_COMPILE_FAILED' }
$log = @(& $exe 2>&1)
$runExit = $LASTEXITCODE
$log | Set-Content -LiteralPath (Join-Path $out 'result.log') -Encoding utf8
$log
if ($runExit -ne 0) { throw 'BODY_CLOCK_TEST_FAILED' }
exit 0
