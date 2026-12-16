#requires -Version 7
param([Parameter(Mandatory)][string]$OutputDirectory)
function Resolve-EtgmSrc([string]$srcRoot, [string]$fileName) {
    $direct = Join-Path $srcRoot $fileName
    if (Test-Path -LiteralPath $direct -PathType Leaf) { return $direct }
    $found = @(Get-ChildItem -LiteralPath $srcRoot -File -Recurse -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($found.Count -ne 1) { throw "Expected one $fileName under $srcRoot, found $($found.Count)" }
    return $found[0].FullName
}

$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$outputRoot = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($outputRoot) -ne [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')) { throw 'OUTPUT_NOT_TEMP_CHILD' }
if (Test-Path -LiteralPath $outputRoot) { throw 'OUTPUT_NOT_FRESH' }
function Read-Member([string]$text, [string]$signature) {
    $start = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing member $signature" }
    $brace = $text.IndexOf('{', $start)
    $depth = 0
    for ($offset = $brace; $offset -lt $text.Length; $offset++) {
        if ($text[$offset] -eq '{') { $depth++ }
        elseif ($text[$offset] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $text.Substring($start, $offset - $start + 1) }
        }
    }
    throw "Unclosed member $signature"
}
$ghost = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerGhostShots.cs')
$protocol = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerProtocol.cs')
$parts = [Collections.Generic.List[string]]::new()
$parts.Add('using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($signature in @('private sealed class GhostShot', 'private sealed class GhostShotEmitter',
    'private void AcceptGhostShotIntent(', 'private void BroadcastGhostShotState(', 'private void HandleGhostShotState(',
    'private void HandleGhostShotEnd(', 'private void EndGhostShot(', 'private void ClearGhostShots(')) {
    $parts.Add((Read-Member $ghost $signature))
}
$parts.Add('} public static class SourceTickCodec {')
$parts.Add((Read-Member $protocol 'public static bool IsNewer('))
$parts.Add('} }')
[void](New-Item -ItemType Directory -Path $outputRoot)
$source = Join-Path $outputRoot 'GhostMethods.cs'
$executable = Join-Path $outputRoot 'GhostShotDelivery.exe'
[IO.File]::WriteAllText($source, ($parts -join "`n"), [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$sources = @($source, (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerGhostShotWire.cs'),
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerProjectileWire.cs'),
    (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerPacketSlice.cs'), (Join-Path $PSScriptRoot 'GhostShotDeliveryTests.cs'))
& $compiler /nologo /utf8output /codepage:65001 /target:exe /langversion:5 "/out:$executable" @sources *> (Join-Path $outputRoot 'compile.log')
if ($LASTEXITCODE) { Get-Content (Join-Path $outputRoot 'compile.log'); throw 'COMPILE_FAILED' }
& $executable | Tee-Object -FilePath (Join-Path $outputRoot 'test.log')
$testExit = $LASTEXITCODE
[ordered]@{ exitCode = $testExit; nativeExecution = $false; rendering = 'stub'; transport = 'in-memory' } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $outputRoot 'result.json') -Encoding utf8
exit $testExit
