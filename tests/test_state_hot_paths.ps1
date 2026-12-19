#requires -Version 7.0
param([string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$source = Join-Path $project 'src'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-state-hot-'
try {
    $slice = Join-Path $run.Scratch 'StateHotPaths.cs'
    & (Join-Path $project 'tools/extract_product_members.ps1') -Source $source -Out $slice -Members @{
        'EtgMultiplayerMod.cs' = @('Magic', 'MaxPeers')
        'EtgMultiplayerEnvironment.cs' = @('EnvironmentBroken', 'ChestFuseDuration', 'EnvironmentState', 'EnvironmentLedger', 'EnvironmentDue',
            'EnvironmentPacketSize', 'TableFlipPacketSize',
            'MsgEnvironmentState', 'MsgEnvironmentAck', 'MsgTableFlip', 'EnvironmentMajor', 'EnvironmentDamaged',
            'EnvironmentTrap', 'EnvironmentTrapRequest', 'EnvironmentFlipRequest', 'EnvironmentFlipDirectionOffset',
            'EnvironmentChest', 'EnvironmentTableSpawn', 'EnvironmentSpawned', 'EnvironmentAckBusy',
            'EnvironmentAckUnknown', 'EnvironmentRequestTotalTimeout', 'tablePendingPushRevisions',
            'BuildEnvironmentRequestPacket', 'BuildEnvironmentTrapRequestPacket', 'BuildEnvironmentFlipRequestPacket',
            'BuildEnvironmentStatePacket', 'SendEnvironmentAck', 'SendTablePushReport')
        'EtgMultiplayerTrapAndFuseRules.cs' = @('EnvironmentChestFuseLit')
        'EtgMultiplayerChestCarrySource.cs' = @('EnvironmentChestCarried')
        'EtgMultiplayerBossRewardChest.cs' = @('BossRewardChestPacketSize')
        'EtgMultiplayerCombat.cs' = @('IsFinite')
        'EtgMultiplayerVitals.cs' = @('PlayerVitals', 'VitalsRecordSize', 'VitalsCoreSize', 'VitalsEquipBytes',
            'playerVitals', 'vitalsSnapshotIncoming', 'vitalsEquipment', 'hasReceivedVitals', 'receivedVitalsRevision',
            'ReadVitalsCore', 'WriteVitalsCore', 'ReadVitalsNetworkRecord', 'AssembleVitalsEquipment',
            'ClearSlotVitalsEquipment', 'HandleVitalsSnapshot')
        'EtgMultiplayerWorldLoot.cs' = @('personalSlotSeenPickups', 'personalRewardRolls')
        'EtgMultiplayerPersonalLootDedup.cs' = @('recordedSlotEquipment', 'RecordPersonalSlotEquipmentText', 'ResetPersonalLootRunHistory', 'ReleasePersonalLootSlot')
        'EtgMultiplayerCompanions.cs' = @('RelayCompanionPacket')
    }
    $sources = @($slice, (Join-Path $PSScriptRoot 'StateHotPathsTests.cs'))
    foreach ($name in 'ProjectileWire','PacketSlice','CompanionsWire','MeterWire','VitalsEquipmentWire','PersonalLootDedupRules') {
        $sources += Join-Path $source "EtgMultiplayer$name.cs"
    }
    $exe = Join-Path $run.Scratch 'StateHotPathsTests.exe'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compile = Invoke-OfflineFixtureProcess $run $compiler (@('/nologo','/langversion:5','/codepage:65001','/utf8output',
        '/optimize+','/nowarn:0649,0414,0169',"/out:$exe") + $sources) 'compile'
    if ($compile.ExitCode) { throw $compile.Text }
    $test = Invoke-OfflineFixtureProcess $run $exe @() 'test'
    Write-Output $test.Text
    if ($test.ExitCode) { throw 'State hot paths failed.' }
} finally {
    Remove-OfflineFixtureScratch $run
}
