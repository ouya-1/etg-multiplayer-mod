#requires -Version 7.0
param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (![IO.Path]::IsPathFullyQualified($OutputDirectory) -or (Test-Path -LiteralPath $out)) { throw 'Use fresh absolute output' }
[void](New-Item -ItemType Directory -Path $out)
function Member([string]$file,[string]$pattern) {
    $text = [IO.File]::ReadAllText((Join-Path $root "src/EtgMultiplayer$file.cs"))
    $find = [regex]::Matches($text,$pattern)
    if ($find.Count -ne 1) { throw "Missing or ambiguous product member $file / $pattern" }
    $find[0].Value
}
$owner = Member 'EnemyStatus' '(?ms)^    internal sealed class OwnedPresentationMaterial\b.*?^    \}'
$members = @(
    Member 'Targets' '(?ms)^        private void ClearRemoteTargets\(.*?^        \}'
    Member 'BossChildren' '(?ms)^        private static Color SampleBossChildOverrideColor\(.*?^        \}'
    Member 'Companions' '(?ms)^        private void SetCompanionProxyVisible\(.*?^        \}'
    Member 'Companions' '(?ms)^        private static void SetCompanionRendererVisibility\(.*?^        \}'
    Member 'Companions' '(?ms)^        private void DestroyCompanionProxy\(.*?^        \}'
)
$product = Join-Path $out 'ProductPresentationLifetimes.cs'
[IO.File]::WriteAllText($product,"using UnityEngine; using System.Collections.Generic; namespace EtgMultiplayer { $owner public partial class EtgMultiplayerPlugin { $($members -join "`n") } }")
$exe = Join-Path $out 'PresentationLifetimes.exe'
$compile = @(& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /utf8output /codepage:65001 /langversion:5 "/out:$exe" $product (Join-Path $PSScriptRoot 'PresentationLifetimes2106Tests.cs') 2>&1)
$rc=$LASTEXITCODE
$compile | Set-Content -LiteralPath (Join-Path $out 'compile.log')
if ($rc) { $compile; throw 'PRESENTATION_LIFETIMES_COMPILE' }
& $exe | Tee-Object -FilePath (Join-Path $out 'checks.txt')
exit $LASTEXITCODE
