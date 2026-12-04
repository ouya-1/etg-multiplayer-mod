param(
    [string]$SourceDirectory,
    [string]$GameDirectory,
    [string]$OutputDirectory,
    [string]$SourceRevision
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
if (-not $GameDirectory) { $GameDirectory = Split-Path -Parent $project }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$GameDirectory = (Resolve-Path -LiteralPath $GameDirectory).Path
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path $env:TEMP ('etgm-coin-entry-' + [guid]::NewGuid().ToString('N'))
}
$null = New-Item -ItemType Directory -Path $out
$pickups = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerPickups.cs'))
$currency = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerCurrency.cs'))
$worldLoot = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerWorldLoot.cs'))
if ($SourceRevision) {
    $pickups = (& git -C $project show "${SourceRevision}:src/EtgMultiplayerPickups.cs") -join "`n"
    if ($LASTEXITCODE) { throw 'Cannot read pickup revision' }
    $currency = (& git -C $project show "${SourceRevision}:src/EtgMultiplayerCurrency.cs") -join "`n"
    if ($LASTEXITCODE) { throw 'Cannot read currency revision' }
    $worldLoot = (& git -C $project show "${SourceRevision}:src/EtgMultiplayerWorldLoot.cs") -join "`n"
    if ($LASTEXITCODE) { throw 'Cannot read world loot revision' }
}
$nativePath = Join-Path $GameDirectory 'multiplayer_mod/decompiled/CurrencyPickup.cs'
$native = [IO.File]::ReadAllText($nativePath)
function Member([string]$text, [string]$signature) {
    $start = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $text.IndexOf($signature, $start + 1, [StringComparison]::Ordinal) -ge 0) {
        throw "Method is not unique: $signature"
    }
    $brace = $text.IndexOf('{', $start)
    $depth = 1
    for ($end = $brace + 1; $end -lt $text.Length -and $depth -gt 0; $end++) {
        if ($text[$end] -eq '{') { $depth++ }
        if ($text[$end] -eq '}') { $depth-- }
    }
    if ($depth -ne 0) { throw "Unbalanced method: $signature" }
    '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]' +
        $text.Substring($start, $end - $start)
}
$source = 'using System; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
$source += Member $pickups 'public static bool EquipmentPickupPrefix('
$source += Member $pickups 'private bool FilterEquipmentPickup('
$source += Member $currency 'public static bool CurrencyPickupPrefix('
$source += Member $currency 'private void ResetCoinPickupLatch('
$source += Member $worldLoot 'public static bool WorldConsumableCollisionPrefix('
$source += Member $worldLoot 'private bool IsNetworkGroundPickup('
$source += '} public partial class CurrencyPickup {'
$source += Member $native 'private void OnPreCollision('
$source += '}}'
$generated = Join-Path $out 'CoinPickupEntryProduct.cs'
[IO.File]::WriteAllText($generated, $source)
$core = Join-Path $GameDirectory 'BepInEx/core'
foreach ($name in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')) {
    Copy-Item -LiteralPath (Join-Path $core $name) -Destination $out
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'CoinPickupEntryTests.exe'
$fixture = Join-Path $PSScriptRoot 'CoinPickupEntryTests.cs'
& $compiler -nologo -noconfig -utf8output -langversion:5 -optimize- -r:System.dll -r:System.Core.dll "-r:$out/0Harmony.dll" "-out:$exe" $generated $fixture (Join-Path $SourceDirectory 'EtgMultiplayerMetaCoinRules.cs') 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'compile.log')
$compileExit = $LASTEXITCODE
$runExit = $null
if ($compileExit -eq 0) {
    & $exe 2>&1 | Tee-Object -FilePath (Join-Path $out 'run.log')
    $runExit = $LASTEXITCODE
}
[ordered]@{
    passed = $compileExit -eq 0 -and $runExit -eq 0
    compileExit = $compileExit
    runExit = $runExit
    realHarmony = $compileExit -eq 0 -and $null -ne $runExit
    nativeUnityExecution = $false
    scope = 'Actual collision/equipment/currency prefixes, admission filter and extracted native collision; Unity, transport, wallet and NPC dependencies are stubs.'
    sourceDirectory = $SourceDirectory
    sourceRevision = $SourceRevision
    nativeSource = $nativePath
    outputDirectory = $out
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
if ($compileExit -ne 0) { throw "Coin entry compilation failed: $out" }
if ($runExit -ne 0) { throw "Coin entry regression failed: $out" }
Write-Output "COIN_ENTRY_EVIDENCE $out"
