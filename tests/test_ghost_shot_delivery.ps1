#requires -Version 7
param([string]$OutputDirectory)
. (Join-Path $PSScriptRoot 'test_track_n3_state.ps1')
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
# Include the actual classes, holder, reference and cross-partial receive sequence.
$first = $ghost.IndexOf('private sealed class GhostShot', [StringComparison]::Ordinal)
$last = $ghost.IndexOf('private void TickGhostShots(', [StringComparison]::Ordinal)
if ($first -lt 0 -or $last -le $first) { throw 'Ghost state slice missing' }
$parts.Add($ghost.Substring($first,$last-$first))
foreach ($signature in @(
    'private void AcceptGhostShotIntent(', 'private void BroadcastGhostShotState(', 'private void HandleGhostShotState(',
    'private void HandleGhostShotEnd(', 'private void EndGhostShot(', 'private void ClearGhostShots(')) {
    $parts.Add((Read-Member $ghost $signature))
}
$parts.Add('} public static class SourceTickCodec {')
$parts.Add((Read-Member $protocol 'public static bool IsNewer('))
$parts.Add('} }')
$code = @(($parts -join "`n"))
foreach ($file in 'EtgMultiplayerGhostShotWire.cs','EtgMultiplayerProjectileWire.cs','EtgMultiplayerPacketSlice.cs') {
    $code += [IO.File]::ReadAllText((Resolve-N3Source (Join-Path $project 'src') $file))
}
$code += [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'GhostShotDeliveryTests.cs'))
$run = Invoke-N3Fixture $code 'EtgMultiplayer.EtgMultiplayerPlugin'
$run.Lines
if ($run.ExitCode -ne 0) { throw 'Ghost delivery failed' }
