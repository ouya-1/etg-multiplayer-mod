#requires -Version 7.0
param([string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$source = Join-Path $project 'src'
. (Join-Path $PSScriptRoot '../../support/steam-evidence/OfflineFixture.ps1')
. (Join-Path $project 'tools/test_input_index.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-state-hot-'
try {
    $slice = Join-Path $run.Scratch 'StateHotPaths.cs'
    & (Join-Path $project 'tools/extract_product_members.ps1') -Source $source -Out $slice -Members @{
        'EtgMultiplayerMod.cs' = @('Magic', 'MaxPeers')
        'EtgMultiplayerEnvironment.cs' = @('environmentState', 'EnvironmentState', 'EnvironmentLedger', 'EnvironmentDue',
            'EnvironmentPacketSize', 'TableFlipPacketSize',
            'MsgEnvironmentState', 'MsgEnvironmentAck', 'MsgTableFlip', 'EnvironmentMajor', 'EnvironmentDamaged',
            'EnvironmentTrap', 'EnvironmentTrapRequest', 'EnvironmentFlipRequest', 'EnvironmentFlipDirectionOffset',
            'EnvironmentChest', 'EnvironmentTableSpawn', 'EnvironmentSpawned', 'EnvironmentAckBusy',
            'EnvironmentAckUnknown', 'EnvironmentRequestTotalTimeout', 'EnvironmentTriggered', 'EnvironmentBroken',
            'EnvironmentChestFuseLit', 'ChestFuseDuration',
            'BuildEnvironmentRequestPacket', 'BuildEnvironmentTrapRequestPacket', 'BuildEnvironmentFlipRequestPacket',
            'BuildEnvironmentStatePacket', 'SendEnvironmentAck', 'SendTablePushReport')
        'EtgMultiplayerChestCarrySource.cs' = @('EnvironmentChestCarried')
        'EtgMultiplayerBossRewardChest.cs' = @('BossRewardChestPacketSize')
        'EtgMultiplayerCombat.cs' = @('IsFinite')
        'EtgMultiplayerVitals.cs' = @('PlayerVitals', 'VitalsRecordSize', 'VitalsCoreSize', 'VitalsEquipBytes',
            'playerVitals', 'vitalsSnapshotIncoming', 'vitalsEquipment', 'hasReceivedVitals', 'receivedVitalsRevision',
            'ReadVitalsCore', 'WriteVitalsCore', 'ReadVitalsNetworkRecord', 'AssembleVitalsEquipment',
            'ClearSlotVitalsEquipment', 'HandleVitalsSnapshot')
        'EtgMultiplayerWorldLoot.cs' = @('personalSlotSeenPickups')
        'EtgMultiplayerPersonalLootDedup.cs' = @('recordedSlotEquipment', 'RecordPersonalSlotEquipmentText', 'ResetPersonalLootRunHistory')
        'EtgMultiplayerCompanions.cs' = @('RelayCompanionPacket')
    }
    $files = @{}
    foreach ($file in Get-EtgmSourceFile $source) { $files[$file.Name] = $file.FullName }
    $index = New-TestInputIndex -SourceFiles $files['EtgMultiplayerEnvironmentState.cs']
    $fields = foreach ($name in 'tablePendingPushRevisions','resolvingEnvironmentTrap','environmentAcksSent','environmentStates') {
        (Get-TestMember -Index $index -TypeName 'EtgMultiplayer.EtgMultiplayerEnvironmentState' -Kind Field -Name $name).Source
    }
    $state = Join-Path $run.Scratch 'EnvironmentFields.cs'
    [IO.File]::WriteAllText($state, "using System.Collections.Generic; namespace EtgMultiplayer { internal sealed class EtgMultiplayerEnvironmentState { $($fields -join [Environment]::NewLine) } }")
    $sources = @($slice, $state, (Join-Path $PSScriptRoot '../World/StateHotPathsTests.cs'), $files['EnvironmentWire.cs'])
    foreach ($name in 'ProjectileWire','PacketSlice','CompanionsWire','MeterWire','VitalsEquipmentWire','PersonalLootDedupRules',
        'Protocol','ReliableStream','TrapAndFuseRules') {
        $sources += $files["EtgMultiplayer$name.cs"]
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
