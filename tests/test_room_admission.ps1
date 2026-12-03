param([switch]$SealOnly, [string]$ProductRoot, [string]$NativeRoomSource, [string]$GameRoot)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if ($SealOnly) {
    if (!$ProductRoot) { $ProductRoot = $project }
    & (Join-Path $PSScriptRoot 'test_room_entry_seal.ps1') -ProductRoot $ProductRoot -NativeRoomSource $NativeRoomSource
    return
}
if ($ProductRoot -or $NativeRoomSource) { throw 'Use -SealOnly when selecting the room seal inputs.' }
$run = Join-Path $project ('build\room-admission-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputDirectory = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputDirectory
$names = @('EtgMultiplayerRoomAdmission.cs', 'EtgMultiplayerRoomFootprintWire.cs', 'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerRoomMusic.cs',
    'EtgMultiplayerRooms.cs', 'EtgMultiplayerSession.cs', 'EtgMultiplayerTargets.cs',
    'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerSampleHistory.cs',
    'EtgMultiplayerMod.cs', 'EtgMultiplayerPlayout.cs', 'CoopSignalState.cs')
if (Test-Path -LiteralPath (Join-Path $project 'src/EtgMultiplayerRoomEntryScope.cs')) {
    $names += 'EtgMultiplayerRoomEntryScope.cs'
}
$manifest = foreach ($path in @($names | ForEach-Object { Join-Path $project "src\$_" }) +
    @((Join-Path $PSScriptRoot 'RoomAdmissionTests.cs'), (Join-Path $PSScriptRoot 'RoomAdmissionIntegrationTests.cs'),
        (Join-Path $PSScriptRoot 'RoomEntryScopeTests.cs'), $PSCommandPath)) {
    $snapshot = Join-Path $inputDirectory (Split-Path -Leaf $path)
    Copy-Item -LiteralPath $path -Destination $snapshot
    [pscustomobject]@{ source = $path; snapshot = $snapshot; sha256 = (Get-FileHash -LiteralPath $snapshot).Hash }
}
function Read-Input([string]$name) { [IO.File]::ReadAllText((Join-Path $inputDirectory $name)) }
function Extract-Method([string]$body, [string]$name) {
    $matches = [regex]::Matches($body, '(?ms)^        (?:private|public) (?:static )?[^\r\n]*\b' +
        $name + '\([^{}]*\)[^{}]*\{.*?^        \}')
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $matches[0].Value
}
$rooms = Read-Input 'EtgMultiplayerRooms.cs'
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using System.Reflection; using Dungeonator; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
$start = $rooms.IndexOf('        private const byte MsgRoomState')
$end = $rooms.IndexOf('        private void InstallNetworkRoomHooks')
if ($start -lt 0 -or $end -le $start) { throw 'Room field extraction mismatch' }
$pieces.Add($rooms.Substring($start, $end - $start))
foreach ($name in @('ResolveRemoteRoom', 'ObserveNetworkRooms', 'ObserveRemoteRoomEntriesOnClient', 'ClearNetworkRooms',
    'ClientWillSealOnEntry', 'ClientRoomEnteredPostfix', 'TickNetworkRooms', 'HandleRoomState', 'NetworkRoomKey', 'RemoteEntrySealGuard', 'RemoteBossWalkInGuard',
    'GetClientRoomClearWitness', 'ConsumeClientRoomClear')) {
    $pieces.Add((Extract-Method $rooms $name))
}
if ($rooms -match 'private void SetRemoteEntryDoorSealed\(') { $pieces.Add((Extract-Method $rooms 'SetRemoteEntryDoorSealed')) }
foreach ($name in @('IsRemoteTargetEligible', 'IsRemoteTargetBody', 'IsRemoteEnemyTargetInRoom', 'NativeTargetHasObjectPermanence', 'SelectNetworkEnemyTarget',
    'UpdateNetworkEnemyTarget', 'LogTargetDrop')) {
    $pieces.Add((Extract-Method (Read-Input 'EtgMultiplayerTargets.cs') $name))
}
$pieces.Add((Extract-Method (Read-Input 'EtgMultiplayerMod.cs') 'SampleArrivalTime'))
$pieces.Add([regex]::Match((Read-Input 'EtgMultiplayerMod.cs'), '(?m)^        private const byte FlagPetting = [^;]+;').Value)
foreach ($name in @('ResetRemotePoseSpatialState', 'ResetRemotePoseState', 'ReleasePeerPoseNamespace', 'EnsurePoseNamespace',
    'PayloadHash', 'PosePayloadHash', 'ApplyRemotePose', 'LogPoseAvailability')) {
    $pieces.Add((Extract-Method (Read-Input 'EtgMultiplayerSession.cs') $name))
}
# 2026-10-27：ApplyRemotePose 把已准入的姿态喂进播放缓冲（FeedPlayout，源码若有就一起切出）。
if ([regex]::IsMatch((Read-Input 'EtgMultiplayerSession.cs'), '(?m)^        private static void FeedPlayout\(')) {
    $pieces.Add((Extract-Method (Read-Input 'EtgMultiplayerSession.cs') 'FeedPlayout'))
}
$pieces.Add('} }')
$extracted = Join-Path $run 'RoomMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"))
@($manifest) + @([pscustomobject]@{ source = 'extracted product methods'; snapshot = $extracted;
    sha256 = (Get-FileHash -LiteralPath $extracted).Hash }) |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
$sources = @($extracted) + @(@('EtgMultiplayerRoomAdmission.cs', 'EtgMultiplayerRoomFootprintWire.cs', 'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerRoomMusic.cs',
    'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerSampleHistory.cs', 'EtgMultiplayerPlayout.cs', 'CoopSignalState.cs',
    'RoomAdmissionTests.cs', 'RoomAdmissionIntegrationTests.cs', 'RoomEntryScopeTests.cs') | ForEach-Object { Join-Path $inputDirectory $_ })
if ($names -contains 'EtgMultiplayerRoomEntryScope.cs') { $sources += Join-Path $inputDirectory 'EtgMultiplayerRoomEntryScope.cs' }
if (Test-Path -LiteralPath (Join-Path $project 'src/RoomEntrySealRules.cs')) { $sources += Join-Path $project 'src/RoomEntrySealRules.cs' }
if (!$GameRoot) { $GameRoot = Split-Path -Parent $project }
$core = Join-Path $GameRoot 'BepInEx/core'
Get-ChildItem -LiteralPath $core -Filter '*.dll' -File | Copy-Item -Destination $run
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
function Compile-Case([string]$name, [string[]]$files) {
    $exe = Join-Path $run ($name + '.exe')
    & $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-r:$core/0Harmony.dll" "-out:$exe" @files 2>&1 |
        Set-Content -LiteralPath (Join-Path $run ($name + '-compile.log')) -Encoding utf8
    if ($LASTEXITCODE -ne 0) {
        Get-Content -LiteralPath (Join-Path $run ($name + '-compile.log')) | Write-Host
        throw "Room admission compilation failed: $name ($run)"
    }
    return $exe
}
$exe = Compile-Case 'baseline' $sources
$baselineOutput = @(& $exe)
$baselineExit = $LASTEXITCODE
$baselineOutput | Tee-Object -FilePath (Join-Path $run 'result.log') | Write-Output
if ($baselineExit -ne 0) { throw "Room admission regression failed: $run" }
$baselineResult = [regex]::Match(($baselineOutput -join "`n"), 'ROOM-ADMISSION checks=(\d+) failures=0 nativeUnityExecution=false')
if (-not $baselineResult.Success) { throw "Missing terminal room admission result: $run" }
$mutations = @(
    @{ Name = 'native-target-permanence-lost'; File = 'RoomMethods.cs';
       Before = 'NativeTargetHasObjectPermanence(actor) && IsRemoteEnemyTargetInRoom(previous, room)';
       After = 'false && IsRemoteEnemyTargetInRoom(previous, room)';
       Expected = 'FAIL native object permanence retains established remote without sight' },
    @{ Name = 'native-target-policy-ignored'; File = 'RoomMethods.cs';
       Before = 'return target != null && target.ObjectPermanence;'; After = 'return target != null;';
       Expected = 'FAIL disabled object permanence still requires sight' },
    @{ Name = 'mixed-native-target-policy-inferred'; File = 'RoomMethods.cs';
       Before = 'actor.behaviorSpeculator.TargetBehaviors.Count != 1'; After = 'actor.behaviorSpeculator.TargetBehaviors.Count == 0';
       Expected = 'FAIL mixed native target policy is not inferred' },
    @{ Name = 'retained-target-overrides-closer-local'; File = 'RoomMethods.cs';
       Before = 'if (retainedDistance < distance)'; After = 'if (true)';
       Expected = 'FAIL closer living local still wins target selection' },
    @{ Name = 'doorframe-admitted'; File = 'EtgMultiplayerRoomAdmission.cs';
       Before = ' || cell.isDoorFrameCell'; After = '';
       Expected = 'FAIL doorframe rejects first admission 0,0' },
    @{ Name = 'exit-admitted'; File = 'EtgMultiplayerRoomAdmission.cs';
       Before = ' || cell.isExitCell'; After = '';
       Expected = 'FAIL exit rejects first admission 0,0' },
    @{ Name = 'one-corner-admitted'; File = 'EtgMultiplayerRoomAdmission.cs';
       Before = ' && InteriorRoom(b) == room && InteriorRoom(c) == room && InteriorRoom(d) == room'; After = '';
       Expected = 'FAIL doorframe rejects first admission 1,0' },
    @{ Name = 'nearest-room-admitted'; File = 'EtgMultiplayerRoomAdmission.cs';
       Before = ': cell.parentRoom;'; After = ': cell.parentRoom ?? cell.nearestRoom;';
       Expected = 'FAIL nearest corridor room is not admission' },
    @{ Name = 'hitbox-instead-of-primary'; File = 'EtgMultiplayerRoomAdmission.cs';
       Before = 'PixelCollider collider = player.specRigidbody.PrimaryPixelCollider;';
       After = 'PixelCollider collider = player.specRigidbody.HitboxPixelCollider;';
       Expected = 'FAIL sample primary collider not hitbox' },
    @{ Name = 'visibility-auto-engages'; File = 'EtgMultiplayerRoomAdmission.cs';
       Before = 'allowEngagement = false;'; After = 'allowEngagement = true;';
       Expected = 'FAIL unoccupied visibility defers engagement' },
    @{ Name = 'replay-not-engaging'; File = 'EtgMultiplayerRoomAdmission.cs';
       Before = 'actor.HasBeenEngaged = true;'; After = 'actor.HasBeenEngaged = false;';
       Expected = 'FAIL live remote full entry replays engagement' },
    @{ Name = 'reset-retains-footprint'; File = 'EtgMultiplayerRoomAdmission.cs';
       Before = 'player.roomFootprint = new RoomFootprint();'; After = '';
       Expected = 'FAIL session clears entire room state' },
    @{ Name = 'reset-retains-activation'; File = 'EtgMultiplayerRoomAdmission.cs';
       Before = 'activatedPlayerRooms.Remove(player.assignedSlot);'; After = '';
       Expected = 'FAIL release clears entire room state' },
    @{ Name = 'reset-erases-pending-exit'; File = 'EtgMultiplayerRoomAdmission.cs';
       Before = 'activatedPlayerRooms.Remove(player.assignedSlot);';
       After = 'observedPlayerRooms.Remove(player.assignedSlot); activatedPlayerRooms.Remove(player.assignedSlot);';
       Expected = 'FAIL release observer emits native exit after namespace reset' },
    @{ Name = 'boss-hold-ignored'; File = 'EtgMultiplayerRoomAdmission.cs';
       Before = 'if (room == null || BossAssemblyHolding(room))'; After = 'if (room == null)';
       Expected = 'FAIL boss assembly holds admission' },
    @{ Name = 'client-entry-consumed'; File = 'RoomMethods.cs';
       Before = 'if (!living || BossAssemblyHolding(pair.Value)) continue;';
       After = 'activatedPlayerRooms[pair.Key] = pair.Value; if (!living || BossAssemblyHolding(pair.Value)) continue;';
       Expected = 'FAIL client holding does not consume pending entry' },
    @{ Name = 'host-entry-consumed'; File = 'RoomMethods.cs';
       Before = 'if (living && !BossAssemblyHolding(pair.Value))'; After = 'if (living)';
       Expected = 'FAIL host holding does not consume pending entry' },
    @{ Name = 'floor-keeps-admission'; File = 'RoomMethods.cs';
       Before = 'admittedCombatRooms.Clear();'; After = '';
       Expected = 'FAIL floor reset clears admission' },
    @{ Name = 'corners-not-hashed'; File = 'RoomMethods.cs';
       Before = 'for (int i = RoomFootprintWire.Offset; i < data.Length; i++)';
       After = 'for (int i = data.Length; i < data.Length; i++)';
       Expected = 'FAIL same sample corner revision refreshes arrival freshness only' },
    @{ Name = 'wire-accepts-tail'; File = 'EtgMultiplayerRoomFootprintWire.cs';
       Before = 'packet.Length != Offset + Size'; After = 'packet.Length < Offset + Size';
       Expected = 'FAIL exact wire length 88' },
    @{ Name = 'wire-ignores-bounds'; File = 'EtgMultiplayerRoomFootprintWire.cs';
       Before = 'if (!Valid(candidate)) return false;'; After = '';
       Expected = 'FAIL malformed received bounds rejected' },
    @{ Name = 'delayed-room-not-sealed'; File = 'RoomMethods.cs';
       Before = 'SealClientEnteredRoom(room, state);'; After = '';
       Expected = 'FAIL unknown delayed authoritative enemies seal own entered room once' },
    @{ Name = 'corpse-counted-as-occupied'; File = 'RoomMethods.cs';
       Before = 'RoomHandler local = IsLivingLocalRoomOccupant(gm.PrimaryPlayer) ? visibleLocal : null;';
       After = 'RoomHandler local = visibleLocal;';
       Expected = 'FAIL dead local body does not retain living occupancy after survivor leaves' },
    @{ Name = 'corpse-not-prewarmed'; File = 'RoomMethods.cs';
       Before = 'awakeNetworkRooms.Add(visibleLocal);'; After = '';
       Expected = 'FAIL dead local corpse visibility stays separate from occupied set' },
    @{ Name = 'downed-local-admitted'; File = 'EtgMultiplayerRoomAdmission.cs';
       Before = 'return !localDowned && player != null'; After = 'return player != null';
       Expected = 'FAIL downed local body cannot first-activate combat' },
    @{ Name = 'client-seals-dead-local'; File = 'EtgMultiplayerRoomAdmission.cs';
       Before = '!IsLivingLocalRoomOccupant(local) || local.CurrentRoom != room';
       After = 'local == null || local.CurrentRoom != room';
       Expected = 'FAIL dead cannot trigger own-room seal' },
    @{ Name = 'client-seals-during-boss-hold'; File = 'EtgMultiplayerRoomAdmission.cs';
       Before = '                || BossAssemblyHolding(room)'; After = '';
       Expected = 'FAIL boss-holding cannot trigger own-room seal' },
    @{ Name = 'queued-pose-renewed'; File = 'RoomMethods.cs';
       Before = 'float arrivalTime = SampleArrivalTime();'; After = 'float arrivalTime = Time.unscaledTime;';
       Expected = 'FAIL queued stale pose cannot admit room or target' },
    @{ Name = 'render-clock-used-as-freshness'; File = 'RoomMethods.cs';
       Before = 'player.lastPacketTime = arrivalTime;'; After = 'player.lastPacketTime = renderTime;';
       Expected = 'FAIL source-ahead pose expires on receiver arrival clock' },
    @{ Name = 'arrival-clock-used-as-velocity'; File = 'RoomMethods.cs';
       Before = 'float interval = renderTime - player.lastPoseRenderTime;';
       After = 'float interval = renderTime - player.lastPacketTime;';
       Expected = 'FAIL same-frame drain derives velocity from source render intervals' },
    @{ Name = 'floor-keeps-spatial-history'; File = 'RoomMethods.cs';
       Before = 'if (accepted.Discontinuity) ResetRemotePoseSpatialState(player);'; After = '';
       Expected = 'FAIL floor transition clears spatial history without resetting sequence floor=3' },
    @{ Name = 'local-floor-keeps-spatial-history'; File = 'RoomMethods.cs';
       Before = 'foreach (Peer peer in remotePlayers.Values) ResetRemotePoseSpatialState(peer);';
       After = 'foreach (Peer peer in remotePlayers.Values) { peer.remoteOccupiedRoom = null; peer.remoteOccupiedFloor = -1; }';
       Expected = 'FAIL local floor teardown clears spatial state but retains watermark floor=3' },
    @{ Name = 'floor-truncated-to-byte'; File = 'RoomMethods.cs';
       Before = 'BitConverter.ToUInt16(data, 22), arrivalTime, out renderTime);';
       After = '(byte)BitConverter.ToUInt16(data, 22), arrivalTime, out renderTime);';
       Expected = 'FAIL floor transition clears spatial history without resetting sequence floor=258' },
    @{ Name = 'revision-changes-floor'; File = 'EtgMultiplayerProtocol.cs';
       Before = 'if (HasFloor && floor != Floor)'; After = 'if (false)';
       Expected = 'FAIL same sequence cannot revise into another floor floor=3' },
    @{ Name = 'target-room-from-transform'; File = 'RoomMethods.cs';
       Before = 'ResolveRemoteRoom(peer) != room';
       After = 'GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(pair.Value.transform.position.XY().ToIntVector2(VectorConversions.Floor)) != room';
       Expected = 'FAIL target selection uses primary footprint room rather than transform room' },
    @{ Name = 'retained-target-room-from-transform'; File = 'RoomMethods.cs';
       Before = 'ResolveRemoteRoom(peer) == room';
       After = 'GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(body.transform.position.XY().ToIntVector2(VectorConversions.Floor)) == room';
       Expected = 'FAIL suppressed target switch shares primary footprint occupancy' },
    @{ Name = 'ordinary-target-ignores-stealth'; File = 'RoomMethods.cs';
       Before = '|| peer.remoteStealthed || !IsRemoteTargetEligible'; After = '|| !IsRemoteTargetEligible';
       Expected = 'FAIL ordinary selection excludes stealthed remote' },
    @{ Name = 'retained-target-ignores-stealth'; File = 'RoomMethods.cs';
       Before = '&& !peer.remoteStealthed'; After = '';
       Expected = 'FAIL suppressed target switch cannot retain stealthed remote' },
    @{ Name = 'gone-actor-keeps-ineligible-target'; File = 'RoomMethods.cs';
       Before = '&& IsRemoteEnemyTargetInRoom(previous, actor.GetAbsoluteParentRoom())'; After = '';
       Expected = 'FAIL temporarily gone actor cannot retain newly stealthed target' },
    @{ Name = 'synthetic-corpse-authorizes-host-seal'; File = 'RoomMethods.cs';
       Before = 'plugin.IsLivingLocalRoomOccupant(local) && local.CurrentRoom == __instance';
       After = 'local != null && local.CurrentRoom == __instance';
       Expected = 'FAIL dead local body cannot authorize synthetic host seal' },
    @{ Name = 'synthetic-doorframe-authorizes-host-seal'; File = 'RoomMethods.cs';
       Before = '&& plugin.ResolveFootprintRoom(SampleRoomFootprint(local), null) == __instance'; After = '';
       Expected = 'FAIL doorframe local body cannot authorize synthetic host seal' },
    @{ Name = 'remote-entry-uses-global-depth'; File = 'EtgMultiplayerRoomEntryScope.cs';
       Before = 'return activeNativeRoomEntry != null ? activeNativeRoomEntry.remote : remoteRoomEntryDepth > 0;';
       After = 'return remoteRoomEntryDepth > 0;';
       Expected = 'FAIL nested genuine native entry retains original seal even with corpse sameRoom=False' },
    @{ Name = 'remote-entry-token-reused'; File = 'EtgMultiplayerRoomEntryScope.cs';
       Before = 'plugin.pendingRemoteRoomEntry = null;'; After = '';
       Expected = 'FAIL remote invocation token is single-use and nested scope restores sameRoom=True' },
    @{ Name = 'remote-entry-scope-not-restored'; File = 'EtgMultiplayerRoomEntryScope.cs';
       Before = 'if (scope != null) scope.owner.activeNativeRoomEntry = scope.previous;'; After = '';
       Expected = 'FAIL native entry exception restores remote scope and depth' },
    @{ Name = 'remote-entry-pending-token-leaked'; File = 'EtgMultiplayerRoomEntryScope.cs';
       Before = 'finally { pendingRemoteRoomEntry = previous; remoteRoomEntryDepth--; }';
       After = 'finally { remoteRoomEntryDepth--; }';
       Expected = 'FAIL pre-prefix invocation failure cannot leak pending synthetic token' },
    @{ Name = 'remote-physics-block-not-skipped'; File = 'EtgMultiplayerRoomEntryScope.cs';
       Before = 'return scope != null && scope.remote'; After = 'return scope != null && false && scope.remote';
       Expected = 'FAIL synthetic remote entry leaves local TileMap and cache untouched override=False' },
    @{ Name = 'remote-physics-gate-wrong-room'; File = 'EtgMultiplayerRoomEntryScope.cs';
       Before = ' && Object.ReferenceEquals(scope.room, room)'; After = '';
       Expected = 'FAIL synthetic physics gate matches exact room and player sameRoom=False' },
    @{ Name = 'remote-physics-gate-wrong-player'; File = 'EtgMultiplayerRoomEntryScope.cs';
       Before = '&& Object.ReferenceEquals(scope.player, player)'; After = '';
       Expected = 'FAIL synthetic physics gate matches exact room and player sameRoom=False' },
    @{ Name = 'remote-physics-branch-inverted'; File = 'EtgMultiplayerRoomEntryScope.cs';
       Before = 'new CodeInstruction(OpCodes.Brtrue, resume)'; After = 'new CodeInstruction(OpCodes.Brfalse, resume)';
       Expected = 'FAIL ordinary local entry keeps original physics block override=False' },
    @{ Name = 'remote-entry-without-physics-hook'; File = 'EtgMultiplayerRoomEntryScope.cs';
       Before = 'if (!remoteRoomEntryPhysicsReady)'; After = 'if (false)';
       Expected = 'FAIL missing physics hook refuses synthetic entry before any native event' },
    @{ Name = 'earlier-prefix-order-ignored'; File = 'EtgMultiplayerRoomEntryScope.cs';
       Before = 'if (sorted.Count == 0 || sorted[0] != expected)'; After = 'if (false)';
       Expected = 'FAIL earlier prefix refuses synthetic invocation before any callback constraint=False' },
    @{ Name = 'prefix-order-checked-too-late'; File = 'EtgMultiplayerRoomEntryScope.cs';
       Before = "            AssertRemoteRoomEntryPrefixFirst();`n            RemoteRoomEntryToken previous";
       After = '            RemoteRoomEntryToken previous';
       Expected = 'FAIL earlier prefix refuses synthetic invocation before any callback constraint=False' },
    @{ Name = 'boss-walkin-uses-global-depth'; File = 'RoomMethods.cs';
       Before = 'return !Instance.IsSyntheticRemoteRoomEvent()'; After = 'return Instance.remoteRoomEntryDepth == 0';
       Expected = 'FAIL nested genuine entry retains native boss walk-in sameRoom=False' },
    @{ Name = 'boss-walkin-ignores-assembly'; File = 'RoomMethods.cs';
       Before = '                && !Instance.BossAssemblyOwnsArrival(BossIntroRoom(__instance));'; After = ';';
       Expected = 'FAIL nested walk-in still respects boss assembly arrival sameRoom=False' }
)
foreach ($mutation in $mutations) {
    $originalPath = @($sources | Where-Object { (Split-Path -Leaf $_) -eq $mutation.File })[0]
    $original = [IO.File]::ReadAllText($originalPath)
    if (-not $original.Contains($mutation.Before)) { throw "Mutation target missing: $($mutation.Name)" }
    $mutant = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($mutant, $original.Replace($mutation.Before, $mutation.After))
    $files = @($sources | ForEach-Object { if ($_ -eq $originalPath) { $mutant } else { $_ } })
    $exe = Compile-Case $mutation.Name $files
    $output = @(& $exe)
    $code = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run ($mutation.Name + '.log')) -Encoding utf8
    if ($code -eq 0 -or $output -notcontains $mutation.Expected) { throw "Mutation not detected: $($mutation.Name)" }
    if (-not ($output -match '^ROOM-ADMISSION checks=')) { throw "Mutation crashed instead of completing: $($mutation.Name)" }
    Write-Output "MUTATION-REJECTED $($mutation.Name)"
}
$mod = Read-Input 'EtgMultiplayerMod.cs'
$session = Read-Input 'EtgMultiplayerSession.cs'
$wiring = @(
    @($mod.Contains('PacketSize + 8 + WeaponFooterSize + RoomFootprintWire.Size'), 'pose allocation includes footprint'),
    @($mod.Contains('RoomFootprintWire.ValidPacket(data)'), 'complete packet validates footprint'),
    @($mod.Contains('WriteRoomFootprint(inner)'), 'send path writes footprint'),
    @($rooms.Contains('hooks.GetMethod("NativeRoomVisibilityEngagementGuard")'), 'native visibility prefix installed'),
    @((Read-Input 'EtgMultiplayerTargets.cs').Contains('!CanEngageNetworkRoom(actor.GetAbsoluteParentRoom())'), 'target selection requires admission'),
    @((Read-Input 'EtgMultiplayerProtocol.cs').Contains('public const byte Revision = 255;'), 'current wire revision is pinned to 255')
)
foreach ($case in $wiring) { if (-not $case[0]) { throw "Wiring check failed: $($case[1])" } }
[pscustomobject]@{ checks = [int]$baselineResult.Groups[1].Value; mutationCount = $mutations.Count; wiringChecks = $wiring.Count;
    nativeUnityExecution = $false; passed = $true } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Write-Output "ROOM-ADMISSION-EVIDENCE $run"
