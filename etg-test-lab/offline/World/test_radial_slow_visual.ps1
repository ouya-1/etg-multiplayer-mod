#requires -Version 7
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../../..").Path
. "$root/tools/test_input_index.ps1"
$src = "$root/src"
$files = @(
    "$src/World/EtgMultiplayerRoomDamageControlSummons.cs"
    "$src/World/EtgMultiplayerEnvironmentReplayViews.cs"
    "$src/World/EtgMultiplayerEnvironment.cs"
    "$src/World/EtgMultiplayerEnvironmentRequests.cs"
    "$src/World/EtgMultiplayerEnvironmentState.cs"
    "$src/Presentation/EtgMultiplayerCompatProjectileImpactVfx.cs"
)
$sources = foreach ($file in $files) { @{Path=$file;Text=[IO.File]::ReadAllText($file)} }
$index = New-TestInputIndex -VirtualSource ($sources + @{Path='Unity.cs';Text='class RadialSlowInterface {} struct Vector2 {} class RoomHandler {}'})
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$fields = 'EnvironmentPacketSize','EnvironmentTrap','EnvironmentTriggered','EnvironmentFlipDirectionOffset',
    'MsgEnvironmentState','RadialSlowInterfaceTrapAction','radialSlowVisualRevision',
    'RadialSlowProcessEnsepiaMethod','RadialSlowProcessCirclePassMethod','radialSlowVisualEvents',
    'EnvironmentIndexCapacity','EnvironmentTerminalReplayRetrySeconds','EnvironmentReplayRetrySeconds',
    'EnvironmentReplayMaxAttempts','EnvironmentSnapshotReplayMaxBackoffSeconds','EnvironmentReplayGiveUpLogCap',
    'EnvironmentReplayAttemptWindowSeconds','EnvironmentChest','EnvironmentMinor','EnvironmentMajor',
    'EnvironmentColumn','EnvironmentColumnCracked','EnvironmentPedestal','EnvironmentOpened','EnvironmentAlive',
    'EnvironmentBroken','EnvironmentTableSpawn','EnvironmentSpawned'
$methods = 'ClientRadialSlowInterfacePostfix','PublishRadialSlowVisualTrap','PlayRadialSlowVisualEffects',
    'DeferEnvironmentReplay','DrainEnvironmentReplays','EnvironmentReplayEpisodeClear','EnvironmentReplayEpisodeExhausted',
    'BuildEnvironmentStatePacket','TryReplayRadialSlowVisualTrapPrefix','ReceiveRadialSlowVisualTrap'
$receive = (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name HandleEnvironmentState).Node.Body.Statements
$clear = (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name ClearEnvironmentState).Node.Body.Statements
$members = @(
    foreach ($name in $fields) {
        (Get-TestMember -Index $index -TypeName $plugin -Kind Field -Name $name).Source
    }
    foreach ($name in $methods) {
        (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name $name).Source
    }
    # Run the common state validation and radial dispatch, stopping before object lookup.
    'void Receive(byte[] packet) {'
    $active = $false
    foreach ($statement in $receive) {
        if ($statement.ToString().StartsWith('int id = ')) { $active = $true }
        if (!$active) { continue }
        $statement.ToString()
        if ($statement.ToString().Contains('ReceiveRadialSlowVisualTrap(')) { break }
    }
    'throw new Exception("fell through to environment object lookup"); }'
    'void ClearEnvironmentState() {'
    $clear | Where-Object { $_.ToString() -match 'pendingEnvironmentReplay|radialSlowVisualEvents' } | ForEach-Object ToString
    '}'
    'partial class EnvironmentState {'
    foreach ($name in 'pendingEnvironmentReplays','pendingEnvironmentReplayAt','pendingEnvironmentReplayDeferredAt',
        'pendingEnvironmentReplayAttempts','pendingEnvironmentReplayFirstAt','pendingEnvironmentReplayEpoch','pendingEnvironmentReplayFloor') {
        (Get-TestMember -Index $index -TypeName 'EtgMultiplayer.EtgMultiplayerEnvironmentState' -Kind Field -Name $name).Source
    }
    '}'
)
$code = @(
    'using System; using System.Collections; using System.Collections.Generic; using System.Reflection;'
    Get-Content -Raw "$src/Gameplay/ItemsAndOther/Items/EtgMultiplayerClientItemAuthority.cs"
    Get-Content -Raw "$src/Gameplay/ItemsAndOther/Traversal/EtgMultiplayerMasteryHiddenFloorRules.cs"
    Get-Content -Raw "$src/Networking/EnvironmentWire.cs"
    'namespace EtgMultiplayer {'
    'internal static class CompatProjectileImpactVfxRules {'
    (Get-TestMember -Index $index -TypeName 'EtgMultiplayer.CompatProjectileImpactVfxRules' -Kind NestedType -Name EventWindow).Source
    '}'
    'public partial class EtgMultiplayerPlugin {'
    $members
    Get-Content -Raw "$PSScriptRoot/RadialSlowVisualTests.cs"
    '}}'
) -join [Environment]::NewLine
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0414'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
Write-Output 'PASS radial slow visual replay (recording Pixelator)'
