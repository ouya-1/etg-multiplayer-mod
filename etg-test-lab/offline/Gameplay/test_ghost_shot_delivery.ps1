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
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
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
function Select-SourceMembers([string]$source, [string]$owner, [string[]]$names) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
    $type = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $owner
    })
    if ($type.Count -ne 1) { throw "Expected one owner: $owner" }
    foreach ($name in $names) {
        $found = @($type[0].Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            } else { $_.Identifier.ValueText -ceq $name }
        })
        if ($found.Count -ne 1) { throw "Expected one member: $owner.$name" }
        $found[0].ToString()
    }
}
$hostSource = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc (Join-Path $project 'src') 'EtgMultiplayerGhostDamage.cs')
$aliases = [regex]::Matches($hostSource, '(?m)^using GhostShot\w* = [^;]+;').Value -join [Environment]::NewLine
$methods = 'AcceptGhostShotIntent','BroadcastGhostShotState','HandleGhostShotState','HandleGhostShotEnd','EndGhostShot','ClearGhostShots'
$parts = [Collections.Generic.List[string]]::new()
$parts.Add("using System; using System.Collections.Generic; using UnityEngine; $aliases")
$parts.Add('namespace EtgMultiplayer { internal static class GhostShotReplication {')
foreach ($member in (Select-SourceMembers $ghost GhostShotReplication (@('GhostShot','GhostShotEmitter','GhostShotReceiveSequenceCore') + $methods))) { $parts.Add($member) }
# Unity object creation is the existing observable seam; all delivery and host routing are product members.
$parts.Add('private static void CreateGhostShotView(EtgMultiplayerPlugin host, GhostShot shot, bool physical) { host.CreateGhostShotView(shot, physical); }')
$parts.Add('} public partial class EtgMultiplayerPlugin {')
$ports = 'GhostShotState','ghostShotState','ghostShotReceiveSequence','GhostShotData','GhostShotSequence','GhostShotClient','GhostShotGameOver','GhostShotSettlementPending','GhostShotSettlementFinalized','GhostShotHosting','GhostShotHostFloor','GhostShotClientFloor','GhostShotLocalSlot','GhostShotSessionStarted','BroadcastGhostShotPacket','GhostShotTryPosition','GhostShotAcceptOwner','GhostShotClientOwner'
foreach ($member in (Select-SourceMembers $hostSource EtgMultiplayerPlugin ($ports + $methods))) { $parts.Add($member) }
$parts.Add('} public static class SourceTickCodec {')
$parts.Add((Read-Member $protocol 'public static bool IsNewer('))
$parts.Add('} }')
$code = @(($parts -join "`n"))
foreach ($file in 'EtgMultiplayerGhostShotWire.cs','EtgMultiplayerProjectileWire.cs','EtgMultiplayerPacketSlice.cs') {
    $code += [IO.File]::ReadAllText((Resolve-N3Source (Join-Path $project 'src') $file))
}
$revision = Select-SourceMembers $protocol WireProtocol @('Revision')
$harness = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'GhostShotDeliveryTests.cs'))
$code += $aliases + [Environment]::NewLine + $harness.Replace('private void CreateGhostShotView(', 'internal void CreateGhostShotView(').Replace('public const uint Magic', "$revision public const uint Magic")
$run = Invoke-N3Fixture $code 'EtgMultiplayer.EtgMultiplayerPlugin'
$run.Lines
if ($run.ExitCode -ne 0) { throw 'Ghost delivery failed' }
