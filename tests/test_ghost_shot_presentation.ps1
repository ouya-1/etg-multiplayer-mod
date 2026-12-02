#requires -Version 7
param(
    [string]$Revision = '',
    [Parameter(Mandatory)][string]$NativeSourceDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory
)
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
if ($Revision) {
    $lines = & git -C $project show "${Revision}:src/EtgMultiplayerGhostShots.cs"
    if ($LASTEXITCODE) { throw 'MISSING_REVISION' }
    $ghost = $lines -join "`n"
} else { $ghost = Get-Content -Raw -LiteralPath (Join-Path $project 'src/EtgMultiplayerGhostShots.cs') }
$protocol = Get-Content -Raw -LiteralPath (Join-Path $project 'src/EtgMultiplayerProtocol.cs')
$life = Get-Content -Raw -LiteralPath (Join-Path $project 'src/EtgMultiplayerLifecycle.cs')
$native = (Resolve-Path -LiteralPath $NativeSourceDirectory).Path
$parts = [Collections.Generic.List[string]]::new()
$parts.Add('using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($signature in @('private sealed class GhostShot', 'private sealed class GhostShotEmitter',
    'private void CreateGhostShotView(', 'private void TickGhostShots(', 'private void HandleGhostShotState(',
    'private void HandleGhostShotEnd(', 'private void EndGhostShot(', 'private void ClearGhostShots(')) {
    $parts.Add((Read-Member $ghost $signature))
}
$parts.Add((Read-Member $life 'private bool CoopSlotConnected('))
$parts.Add('} public static class SourceTickCodec {')
$parts.Add((Read-Member $protocol 'public static bool IsNewer('))
$parts.Add('} } public partial class BraveBehaviour {')
$parts.Add((Read-Member (Get-Content -Raw -LiteralPath (Join-Path $native 'BraveBehaviour.cs')) 'public tk2dBaseSprite sprite'))
$parts.Add('} public partial class Projectile {')
$parts.Add((Read-Member (Get-Content -Raw -LiteralPath (Join-Path $native 'Projectile.cs')) 'public void Awake('))
$parts.Add('}')
[void](New-Item -ItemType Directory -Path $outputRoot)
$source = Join-Path $outputRoot 'GhostPresentationMethods.cs'
$executable = Join-Path $outputRoot 'GhostShotPresentation.exe'
[IO.File]::WriteAllText($source, ($parts -join "`n"), [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$sources = @($source, (Join-Path $project 'src/EtgMultiplayerGhostShotWire.cs'),
    (Join-Path $project 'src/EtgMultiplayerPacketSlice.cs'), (Join-Path $PSScriptRoot 'GhostShotPresentationTests.cs'))
& $compiler /nologo /utf8output /codepage:65001 /target:exe /langversion:5 "/out:$executable" @sources *> (Join-Path $outputRoot 'compile.log')
if ($LASTEXITCODE) { Get-Content (Join-Path $outputRoot 'compile.log'); throw 'COMPILE_FAILED' }
& $executable | Tee-Object -FilePath (Join-Path $outputRoot 'test.log')
$testExit = $LASTEXITCODE
[ordered]@{ revision = $Revision; exitCode = $testExit; nativeExecution = $false; rendering = 'engine seams, native getter and Awake source'; transport = 'in-memory' } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $outputRoot 'result.json') -Encoding utf8
exit $testExit
