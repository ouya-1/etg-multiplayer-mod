#requires -Version 7.0
param(
    [string]$CecilPath = 'C:\workbase\挺进地牢mod开发社区推荐工具\tools\ILSpy_11.2\Mono.Cecil.dll'
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
Add-Type -Path $CecilPath
$assemblies = [ordered]@{
    game = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'))
    publicized = [Mono.Cecil.AssemblyDefinition]::ReadAssembly('C:\workbase\挺进地牢mod开发社区推荐工具\publicized-dll\Assembly-CSharp.dll')
    mod = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $project 'build/EtgMultiplayerMod.dll'))
}
$targets = @{
    game = @{
        'Chest' = @('BecomeCoopChest', 'Open', 'GetRidOfBowler')
        'HutongGames.PlayMaker.Actions.SetExoticPlayerFlag' = @('OnEnter')
        'HutongGames.PlayMaker.Actions.EndConversation' = @('ForceEndConversation')
        'GunQueueChallengeModifier' = @('Update', 'QueueLogic')
        'PlayerController' = @('ChangeToRandomGun')
        'GameManager' = @('get_IsTurboMode')
        'MetalGearRatDeathController' = @('OnDestroy')
    }
    mod = @{
        'EtgMultiplayer.EtgMultiplayerPlugin' = @('SendEarlyFloorDescriptor', 'BroadcastSessionState', 'BuildFloorDescriptor', 'AcceptFloorDescriptor', 'WriteVitalsCore', 'ReadVitalsCore', 'ApplyCheckpointNativeContext', 'RoomChallengeBlobImpactPrefix', 'ApplyOwnerRoomChallengeEvent')
        'EtgMultiplayer.MeterWire' = @('Mask', 'Read')
        'EtgMultiplayer.ChallengeRoomWire' = @('WriteSnapshot', 'IsValidSlice')
    }
}
foreach ($entry in $assemblies.GetEnumerator()) {
    '{0} assembly={1} path={2}' -f $entry.Key, $entry.Value.Name, $entry.Value.MainModule.FileName
    if (-not $targets.ContainsKey($entry.Key)) { continue }
    foreach ($type in $entry.Value.MainModule.Types) {
        if (-not $targets[$entry.Key].ContainsKey($type.FullName)) { continue }
        foreach ($method in $type.Methods) {
            if ($method.Name -notin $targets[$entry.Key][$type.FullName]) { continue }
            '{0} {1} token={2}' -f $entry.Key, $method.FullName, $method.MetadataToken
            foreach ($instruction in $method.Body.Instructions) {
                if ($type.Name -eq 'MeterWire' -or $instruction.OpCode.Name -match '^(call|ldfld|stfld|ldc|stelem)' -or $instruction.Operand -match '25|IsRainbow|GunLocked|Finish|Turbo|Mode') {
                    '  {0}' -f $instruction
                }
            }
        }
    }
}
$nativeRoom = $assemblies.game.MainModule.Types | Where-Object FullName -eq 'Dungeonator.RoomHandler'
$publicRoom = $assemblies.publicized.MainModule.Types | Where-Object FullName -eq 'Dungeonator.RoomHandler'
'Entered backing field: game={0} publicized={1}' -f (@($nativeRoom.Fields | Where-Object Name -eq 'Entered').Count), (@($publicRoom.Fields | Where-Object Name -eq 'Entered').Count)
$probe = @'
using System;
using System.Collections.Generic;
namespace EtgMultiplayer {
internal static class WireProtocol {
    internal const uint Magic = 0x4D475445;
    internal const int MaxInnerPayload = 1164;
}
public static class SpecialModeAuditProbe {
    public static string[] Run() {
        var results = new List<string>();
        int nextEnemy = 0;
        ushort enemyId;
        bool allocated = EntityIdAllocator.TryAllocate(ref nextEnemy, out enemyId);
        results.Add(String.Format("PROBE first enemy allocated={0} id={1}", allocated, enemyId));
        results.Add(String.Format("PROBE Meter 0x20 write={0} read={1}", MeterWire.Mask(0x20), MeterWire.Read(0x20)));
        byte[] lobby = new byte[148];
        lobby[4] = 0xA6; lobby[6] = 1; lobby[7] = 255; lobby[8] = 1; lobby[12] = 1;
        results.Add(String.Format("PROBE Lobby base={0}", FoyerLobbyRules.ValidateShape(lobby, 255)));
        lobby[146] = 1;
        results.Add(String.Format("PROBE Lobby mode byte 1={0}", FoyerLobbyRules.ValidateShape(lobby, 255)));
        var groups = new List<ChallengeRoomWire.GroupRecord>();
        for (int room = 0; room < 4; room++) groups.Add(new ChallengeRoomWire.GroupRecord {
            Room = room, Generation = 1, Mode = 2, Modifiers = new ushort[26],
            ZonePositions = new ChallengeRoomWire.Vector2Record[11], ZoneOccupied = new bool[11]
        });
        byte[] packet = ChallengeRoomWire.WriteSnapshot(1, 2, groups);
        results.Add(String.Format("PROBE Challenge max inner={0} valid={1} outer={2}", packet.Length, ChallengeRoomWire.IsValid(packet), packet.Length + 36));
        results.Add(String.Format("PROBE Challenge +9/group inner={0} outer={1}", packet.Length + 36, packet.Length + 72));
        byte proposed = 0x56;
        byte overwritten = false ? (byte)1 : (byte)0;
        results.Add(String.Format("PROBE peer resume rewrite 0x{0:X2}->0x{1:X2}", proposed, overwritten));
        for (int boxes = 7; boxes <= 11; boxes++) {
            float net = 4f - (4f * boxes - 4f) * 0.1875f;
            results.Add(String.Format("PROBE Zone 4P boxes={0} distinct total-rate={1}", boxes, net));
        }
        return results.ToArray();
    }
}
}
'@
. (Join-Path $project 'tools/test_input_index.ps1')
$byLeaf = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($item in Get-EtgmSourceFile (Join-Path $project 'src')) { $byLeaf.Add($item.Name, $item.FullName) }
$sources = @('EtgMultiplayerMeterWire.cs', 'EtgMultiplayerLobbyRules.cs', 'EtgMultiplayerPacketSlice.cs', 'EtgMultiplayerChallengeRoomWire.cs', 'EtgMultiplayerEntityIds.cs') | ForEach-Object {
    [IO.File]::ReadAllText($byLeaf.get_Item($_))
}
$combined = (($sources + $probe) -join "`n") -replace '(?m)^using [^;]+;\r?\n', ''
Add-Type -TypeDefinition ("using System;`nusing System.Collections.Generic;`nusing System.Text;`n" + $combined)
[EtgMultiplayer.SpecialModeAuditProbe]::Run()
$consumer = [IO.File]::ReadAllText($byLeaf.get_Item('EtgMultiplayerChallengeConsumers.cs'))
$zoneMethod = [regex]::Match($consumer, '(?ms)^        public static bool RoomChallengeZoneUpdatePrefix\(.*?^        \}').Value
$zoneFixture = [IO.File]::ReadAllText((Join-Path $project 'etg-test-lab/support/ChallengeZoneProgressTests.cs'))
$zoneProbe = @'
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    public static string[] AuditZoneLayouts() {
        var results = new List<string>();
        foreach (bool overlapping in new[] { false, true }) {
            var modifier = Modifier(5f, 10f, 0.1875f);
            var players = new PlayerController[4];
            for (int slot = 0; slot < 4; slot++) players[slot] = new PlayerController {
                CenterPosition = new Vector2(overlapping ? 3f : slot * 20f, 0f)
            };
            var group = Group(players);
            for (int slot = 0; slot < 4; slot++) group.Participants.Add(Participant(players[slot].CenterPosition.x, 0f));
            var boxes = new FlippableCover[7];
            for (int index = 0; index < boxes.Length; index++) boxes[index] = Box(overlapping && index == 1 ? 6f : index * 20f, 0f);
            Bind(modifier, group, false);
            float elapsed = 0f;
            for (int tick = 0; tick < 10000 && ZoneCalls.Pops == 0; tick++) elapsed = RunUpdate(modifier, boxes, elapsed);
            int unlocked = 0;
            foreach (var player in players) if (!player.IsGunLocked) unlocked++;
            results.Add(String.Format("PROBE actual Zone 7boxes overlap={0} progress={1} pops={2} unlocked={3}/4", overlapping, elapsed, ZoneCalls.Pops, unlocked));
        }
        return results.ToArray();
    }
}
}
'@
$zoneCombined = ($zoneFixture + "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + $zoneMethod + "`n} }`n" + $zoneProbe) -replace '(?m)^using [^;]+;\r?\n', ''
Add-Type -TypeDefinition ("using System;`nusing System.Collections;`nusing System.Collections.Generic;`nusing UnityEngine;`n" + $zoneCombined)
[EtgMultiplayer.EtgMultiplayerPlugin]::AuditZoneLayouts()
Add-Type -Path $byLeaf.get_Item('EtgMultiplayerMasteryHiddenFloorRules.cs')
$threshold = [single]4
$firstSwap = [EtgMultiplayer.MasteryHiddenFloorRules]::CountClientBlessedRunGunSwaps($true, $false, 0, $threshold, 1.5, [ref]$threshold)
$secondSwap = [EtgMultiplayer.MasteryHiddenFloorRules]::CountClientBlessedRunGunSwaps($true, $false, 0, $threshold, 1.5, [ref]$threshold)
$aggregateThreshold = [single]4
$aggregateSwap = [EtgMultiplayer.MasteryHiddenFloorRules]::CountClientBlessedRunGunSwaps($true, $false, 0, $aggregateThreshold, 3, [ref]$aggregateThreshold)
'PROBE Blessed split swaps={0} threshold={1}; aggregated swaps={2} threshold={3}' -f ($firstSwap + $secondSwap), $threshold, $aggregateSwap, $aggregateThreshold
foreach ($assembly in $assemblies.Values) { $assembly.Dispose() }
