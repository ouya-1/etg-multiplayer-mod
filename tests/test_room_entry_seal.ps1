param([Parameter(Mandatory)][string]$ProductRoot, [string]$NativeRoomSource, [string]$ProductRevision, [switch]$RoomStateScratchOnly)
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
    $m = [regex]::Matches($text, "(?ms)^(?<indent>[ \t]+)(?:private|public|protected) [^;{}\r\n]*\b$name\([^;{}]*\)[^;{}]*\{.*?^\k<indent>\}")
    if ($m.Count -ne 1) { throw "Expected one complete method: $name" }; $m[0].Value
}
function Get-Region([string]$text, [string]$start, [string]$end) {
    $a = $text.IndexOf($start, [StringComparison]::Ordinal); $b = $text.IndexOf($end, [StringComparison]::Ordinal)
    if ($a -lt 0 -or $b -le $a) { throw "Missing source region: $start .. $end" }; $text.Substring($a, $b - $a)
}
# -ProductRevision reads every product slice from one Git version without resetting a checkout.
function Get-Product([string]$name) {
    if (!$ProductRevision) { return [IO.File]::ReadAllText((Join-Path $src $name)) }
    $text = git -C $ProductRoot show "${ProductRevision}:src/$name"
    if ($LASTEXITCODE) { throw "Missing $name in $ProductRevision" }; $text -join "`n"
}
$rooms = Get-Product 'EtgMultiplayerRooms.cs'
$admission = Get-Product 'EtgMultiplayerRoomAdmission.cs'
$standins = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RoomAdmissionTests.cs'))
$integration = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RoomAdmissionIntegrationTests.cs'))
$nativeText = [IO.File]::ReadAllText((Resolve-Path -LiteralPath $NativeRoomSource))
$native = (Get-Method $nativeText 'WillSealOnEntry') + "`n" + (Get-Method $nativeText 'ProcessRoomEvents')
$prototype = Join-Path (Split-Path -Parent (Split-Path -Parent $NativeRoomSource)) 'RuntimePrototypeRoomData.cs'
$unsealPolicy = Get-Method ([IO.File]::ReadAllText($prototype)) 'DoesUnsealOnClear'
$hasRules = if ($ProductRevision) { git -C $ProductRoot ls-tree --name-only $ProductRevision -- src/RoomEntrySealRules.cs } else { Test-Path (Join-Path $src 'RoomEntrySealRules.cs') }
$parts = @(
    Get-Region $standins 'using System;' 'namespace EtgMultiplayer'
    "public partial class RuntimePrototypeRoomData { $unsealPolicy }"
    "namespace Dungeonator { public partial class RoomHandler { $native } }"
    Get-Product 'EtgMultiplayerRoomFootprintWire.cs'
    Get-Product 'EtgMultiplayerProjectileWire.cs'
    if ($hasRules) { Get-Product 'RoomEntrySealRules.cs' }
    'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
    Get-Region $rooms '        private const byte MsgRoomState' '        private static readonly MethodInfo NativeRoomEntered'
    Get-Region $rooms '        private readonly Dictionary<int, NetworkRoom> networkRooms' '        private void InstallNetworkRoomHooks'
    foreach ($n in 'LiveRoomClearEnemies','BuildRoomStatePacket','PublishNetworkRoom','HandleRoomState','NetworkRoomKey','RemoteEntrySealGuard','ClientRoomMutationGuard','ClientWillSealOnEntry','ClientRoomEnteredPostfix','TickRemoteRoomEvents','TickNetworkRooms') { Get-Method $rooms $n }
    foreach ($n in 'GetClientRoomClearWitness','ConsumeClientRoomClear') {
        if ($rooms -match ('private [^\r\n]*\b' + $n + '\(')) { Get-Method $rooms $n }
    }
    if ($rooms -match 'private void SetRemoteEntryDoorSealed\(') { Get-Method $rooms 'SetRemoteEntryDoorSealed' }
    $mod = Get-Product 'EtgMultiplayerMod.cs'
    foreach ($n in 'SealRoomPostfix','UnsealRoomPostfix') { Get-Method $mod $n }
    $scope = Get-Product 'EtgMultiplayerRoomEntryScope.cs'
    (Get-Region $scope '        private sealed class NativeRoomEntryScope' '        private static bool remoteRoomEntryPhysicsReady')
    Get-Method $scope 'IsSyntheticRemoteRoomEvent'
    Get-Region $admission '        private bool IsLivingLocalRoomOccupant(' '        private bool CanEngageNetworkRoom('
    foreach ($n in 'SampleRoomFootprint','FootprintCell','InteriorRoom','TouchesRoom','ResolveFootprintRoom') { Get-Method $admission $n }
    foreach ($n in 'Setup','Check','Box','Collider','Fill','Four') { Get-Method $standins $n }
    foreach ($n in 'SetLocal','PublishRoom','DelayedClientSealCases') { Get-Method $integration $n }
    '} }'
    [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RoomEntrySealTests.cs'))
)
# Keep native source and the compiled fixture in process memory only. No Unity or game DLL.
$code = "using System; using System.Collections.Generic; using System.Reflection; using System.Runtime.InteropServices; using Dungeonator; using UnityEngine;`n" + (($parts -replace '(?m)^using [^;\r\n]+;', '') -join "`n")
Write-Output "ROOM-ENTRY-SEAL product=$src revision=$ProductRevision native=$NativeRoomSource output=in-memory"
$defines = if ((Get-Method $mod 'UnsealRoomPostfix') -match 'bool __runOriginal') { 'ROOM_ENTRY_SEAL;DOOR_ACTION_POSTFIX' } else { 'ROOM_ENTRY_SEAL' }
if ($rooms.Contains('bool reuseBuffer = false')) { $defines += ';ROOM_STATE_SCRATCH' }
Add-Type -TypeDefinition $code -CompilerOptions '/warn:0',"/define:$defines"
if ($RoomStateScratchOnly) {
    if ([EtgMultiplayer.EtgMultiplayerPlugin]::RunRoomStateScratchCases() -ne 0) { throw 'Room state scratch regression failed.' }
    return
}
if ([EtgMultiplayer.EtgMultiplayerPlugin]::RunSealCases() -ne 0) { throw 'Room entry seal regression failed.' }
