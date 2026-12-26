param([string]$SourceDirectory, [string]$NativeDirectory, [string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = (Join-Path $PSScriptRoot '../../..')
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
if (-not $NativeDirectory) { $NativeDirectory = Join-Path $project 'decompiled' }
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path $env:TEMP ('etgm-heart-coins-' + [guid]::NewGuid().ToString('N'))
}
$null = New-Item -ItemType Directory -Path $out
function Member([string]$text, [string]$signature) {
    $start = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $text.IndexOf($signature, $start + 1, [StringComparison]::Ordinal) -ge 0) { throw "Method is not unique: $signature" }
    $brace = $text.IndexOf('{', $start); $depth = 1
    for ($end = $brace + 1; $end -lt $text.Length -and $depth -gt 0; $end++) {
        if ($text[$end] -eq '{') { $depth++ }; if ($text[$end] -eq '}') { $depth-- }
    }
    if ($depth -ne 0) { throw "Unbalanced method: $signature" }
    $text.Substring($start, $end - $start)
}
$text = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'World/EtgMultiplayerWorldLoot.cs'))
$native = [IO.File]::ReadAllText((Join-Path $NativeDirectory 'HealthPickup.cs'))
$source = 'using System; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
$source += Member $text 'private static bool CanCollectWorldConsumable('
$source += Member $text 'private bool TryAcquireWorldConsumable('
$source += '}} public partial class HealthPickup {'
$source += Member $native 'public void OnTrigger('
$source += Member $native 'private void PrePickupLogic('
$source += '}'
$generated = Join-Path $out 'HeartConversionProduct.cs'
[IO.File]::WriteAllText($generated, $source)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'HeartCoinConversionTests.exe'
$grant = Join-Path $SourceDirectory 'Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickupGrantAndIdentityCore.cs'
& $compiler -nologo -noconfig -utf8output -langversion:5 -r:System.dll -r:System.Core.dll "-out:$exe" $generated $grant (Join-Path $PSScriptRoot '../../offline/Gameplay/HeartCoinConversionTests.cs') 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'compile.log')
$compileExit = $LASTEXITCODE; $runExit = $null
if ($compileExit -eq 0) {
    & $exe 2>&1 | Tee-Object -FilePath (Join-Path $out 'run.log'); $runExit = $LASTEXITCODE
}
[ordered]@{ passed = $compileExit -eq 0 -and $runExit -eq 0; compileExit = $compileExit; runExit = $runExit;
    sourceDirectory = $SourceDirectory; nativeUnityExecution = $false;
    scope = 'Product eligibility and acquisition with extracted native heart collision, simulated rat key pickup, coins, RNG and Unity objects.' } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
if ($compileExit -ne 0 -or $runExit -ne 0) { throw "Heart conversion regression failed: $out" }
