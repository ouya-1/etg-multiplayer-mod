#requires -Version 7.0
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$f=[IO.File]::ReadAllText((Join-Path $root 'src/World/EtgMultiplayerRoomPresentation.cs'))
$m=[IO.File]::ReadAllText((Join-Path $root 'src/World/EtgMultiplayerRoomMusic.cs'))
function Ordered($s,[string[]]$tokens) {
  $i=0; foreach($t in $tokens){$n=$s.IndexOf($t,$i,[StringComparison]::Ordinal); if($n -lt 0){throw "Missing or reordered: $t"}; $i=$n+$t.Length}
}
if($f -match 'partial class EtgMultiplayerPlugin|HarmonyMethod|TryPatch\('){throw 'Unexpected plugin/patch site'}
Ordered $f @('internal static class RoomPresentationFlow','RoomPresentationInterval = 0.5f','RoomPresentationBossLogInterval = 2f','RoomPresentationQuietLogInterval = 10f','RoomPresentationRescanInterval = 10f')
Ordered $f @('if (gm == null) return 1 << 0','gm.IsLoadingLevel','gm.IsPaused','GameManager.IsBossIntro','p.State.zoom.ActiveLeases','p.ClientBossIntro','p.HasBossDeath','p.PastSceneActive','p.MinigameActive','p.PunchoutActive','p.ClientMechCameraApplied','p.BossCombatViewLeaseApplied','RoomCategory.BOSS','p.HasBossChildrenRetirements')
Ordered $f @('if (p.ClientMechCameraApplied) p.ReleaseMechCamera();','p.ReleaseCombatView();','p.State.zoom.RestoreAndClearLeases();','p.ResetCombatView();','p.ResetMechLease();','p.State.zoom.FinishReset();')
Ordered $f @('if (!p.SessionStarted) return','roomPresentationTimer -= dt','gm.IsLoadingLevel || Dungeon.IsGenerating','bossRoom ? ResolveRoomWater(p, room) : null','ReassertRoomWaterPresentation(p, entry, reflections)','if (roomDiagEnabled)')
Ordered $f @('if (NativeWaterHelperType == null || NativeWaterToggle == null)','roomPresentationMissingLogged = true','return null;','TryGetValue(key, out cached)','cached.room == room','cached.scanned && Time.unscaledTime < cached.nextScanAt','new RoomWater()','entry.room = room','entry.nextScanAt = Time.unscaledTime + RoomPresentationRescanInterval','roomWaterHelpers[key] = entry')
Ordered $m @('class RoomPresentationState','readonly CameraZoom.Service zoom = new CameraZoom.Service()','readonly Dictionary<int, RoomPresentationFlow.RoomWater> roomWaterHelpers','private readonly RoomPresentationState roomPresentationState = new RoomPresentationState()')
$z=[IO.File]::ReadAllText((Join-Path $root 'src/Presentation/EtgMultiplayerCameraZoom.cs'))
Ordered $z @('activeZoomLeases |= leaseBit','if ((activeZoomLeases & leaseBit) == 0) return','activeZoomLeases &= ~leaseBit','if (activeZoomLeases != 0) return','activeZoomLeases = 0')
Write-Output 'PASS: source contracts for gates, overlapping leases, reset order, missing helper, room identity and rescan timing.'
