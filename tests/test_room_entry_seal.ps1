param([Parameter(Mandatory)][string]$ProductRoot, [string]$NativeRoomSource)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$src = (Resolve-Path -LiteralPath (Join-Path $ProductRoot 'src')).Path
if (!$NativeRoomSource) {
    $common = git -C $ProductRoot rev-parse --path-format=absolute --git-common-dir
    if ($LASTEXITCODE) { throw 'Specify -NativeRoomSource for a non-Git source tree.' }
    $main = Split-Path -Parent $common
    $NativeRoomSource = @($main, (Split-Path -Parent $main)) | ForEach-Object {
        Join-Path $_ 'decompiled/Dungeonator/RoomHandler.cs'
    } | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
    if (!$NativeRoomSource) { throw 'Specify the local decompiled Dungeonator/RoomHandler.cs with -NativeRoomSource.' }
}
function Get-Method([string]$text, [string]$name) {
    $m = [regex]::Matches($text, "(?ms)^(?<indent>[ \t]+)(?:private|public) [^;{}\r\n]*\b$name\([^;{}]*\)[^;{}]*\{.*?^\k<indent>\}")
    if ($m.Count -ne 1) { throw "Expected one complete method: $name" }; $m[0].Value
}
function Get-Region([string]$text, [string]$start, [string]$end) {
    $a = $text.IndexOf($start, [StringComparison]::Ordinal); $b = $text.IndexOf($end, [StringComparison]::Ordinal)
    if ($a -lt 0 -or $b -le $a) { throw "Missing source region: $start .. $end" }; $text.Substring($a, $b - $a)
}
$rooms = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerRooms.cs'))
$admission = [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerRoomAdmission.cs'))
$standins = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RoomAdmissionTests.cs'))
$integration = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RoomAdmissionIntegrationTests.cs'))
$native = Get-Method ([IO.File]::ReadAllText((Resolve-Path -LiteralPath $NativeRoomSource))) 'WillSealOnEntry'
# This runner compiles only room logic. Do not run the broad suite's legacy hash/mutation path.
$rule = Join-Path $src 'RoomEntrySealRules.cs'
$parts = @(
    Get-Region $standins 'using System;' 'namespace EtgMultiplayer'
    "namespace Dungeonator { public partial class RoomHandler { $native } }"
    [IO.File]::ReadAllText((Join-Path $src 'EtgMultiplayerRoomFootprintWire.cs'))
    if (Test-Path -LiteralPath $rule) { [IO.File]::ReadAllText($rule) }
    'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
    Get-Region $rooms '        private const byte MsgRoomState' '        private static readonly MethodInfo NativeRoomEntered'
    Get-Region $rooms '        private readonly Dictionary<int, NetworkRoom> networkRooms' '        private void InstallNetworkRoomHooks'
    foreach ($n in 'LiveRoomClearEnemies','BuildRoomStatePacket','HandleRoomState','NetworkRoomKey','ClientRoomMutationGuard','ClientWillSealOnEntry','ClientRoomEnteredPostfix','TickNetworkRooms') { Get-Method $rooms $n }
    Get-Region $admission '        private bool IsLivingLocalRoomOccupant(' '        private bool CanEngageNetworkRoom('
    foreach ($n in 'SampleRoomFootprint','FootprintCell','InteriorRoom','TouchesRoom','ResolveFootprintRoom') { Get-Method $admission $n }
    foreach ($n in 'Setup','Check','Box','Collider','Fill','Four') { Get-Method $standins $n }
    foreach ($n in 'SetLocal','PublishRoom','DelayedClientSealCases') { Get-Method $integration $n }
    '} }'
    [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RoomEntrySealTests.cs'))
)
# Keep native source and the compiled fixture in process memory only. No Unity or game DLL.
$code = "using System; using System.Collections.Generic; using System.Reflection; using Dungeonator; using UnityEngine;`n" + (($parts -replace '(?m)^using [^;\r\n]+;', '') -join "`n")
Write-Output "ROOM-ENTRY-SEAL product=$src native=$NativeRoomSource output=in-memory"
Add-Type -TypeDefinition $code -CompilerOptions '/warn:0','/define:ROOM_ENTRY_SEAL'
if ([EtgMultiplayer.EtgMultiplayerPlugin]::RunSealCases() -ne 0) { throw 'Room entry seal regression failed.' }
