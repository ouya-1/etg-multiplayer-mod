#requires -Version 7
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../Gameplay/helpers/GameplayOfflineCompilation.ps1"
$index = Get-H2UnitIndex "$PSScriptRoot/../../../src"
$units = foreach ($unit in 'VitalsEquipmentWire','MeterWire','ProjectileWire','PacketSlice','PlayerPacketRules') {
    $index.get_Item("EtgMultiplayer$unit.cs")
}
$selection = @{
    Vitals = @('MsgVitalsReport','VitalsEquipBytes','VitalsRecordSize','VitalsCoreSize','VitalsPagesPerTick',
        'PlayerVitals','VitalsLocalState','vitalsLocalState','playerVitals','vitalsEquipment','LocalRecoveryVitalsCore',
        'localRecoveryVitals','LocalVitalsCheckpointCore','localVitalsCheckpoint','localVitals','vitalsRevision',
        'vitalsBroadcastTimer','LocalVitalsReady','TickPlayerVitals','BuildVitalsReportPacket','AcceptVitalsReport',
        'ReadVitalsNetworkRecord','WriteVitalsNetworkRecord','ReadVitalsCore','WriteVitalsCore','AssembleVitalsEquipment',
        'AcceptPlayerVitals','ObserveBossFlawlessVitals','NotePlayerCurse','curseBySlot','curseRevision','curseSlotsScratch','AverageCurse')
    WorldLoot = @('RoomRewardCoolness','RoomRewardCoolnessTranspiler','MimicChanceAverageCursePrefix','TryRollMimicWithAverageCurse')
    Lifecycle = @('CoopSlotConnected')
}
$members = foreach ($name in $selection.Keys) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($index.get_Item("EtgMultiplayer$name.cs"))).GetRoot()
    $plugin = $tree.Members[0].Members.Where({$_.Identifier.ValueText -eq 'EtgMultiplayerPlugin'})
    foreach ($member in $plugin.Members) {
        if ($member.Identifier.ValueText -cin $selection[$name] -or $member.Declaration.Variables.Identifier.ValueText -cin $selection[$name]) {
            $member.ToString()
        }
    }
}
$fixture = Get-Content -LiteralPath "$PSScriptRoot/RoomRewardCurseTests.cs" -Raw
$fixture += "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $($members -join "`n") } }"
Invoke-H2Fixture RoomRewardCurse $fixture $units
