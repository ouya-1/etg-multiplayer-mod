$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\fullrun-navigation-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
foreach ($name in @('RealPlayFullRun.cs','RealPlayCombat.cs','RealPlayProbe.cs','run_real_play_probe.ps1','FullRunNavigationTests.cs','test_fullrun_navigation.ps1')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $inputs
}
$source = Join-Path $inputs 'RealPlayFullRun.cs'
$body = [IO.File]::ReadAllText($source)
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections; using System.Collections.Generic; using System.Globalization; using System.IO; public partial class RealPlayProbe {')
foreach ($name in @('FullRunRoomGoal', 'FullRunAimPoint', 'FullRunBridgeReady', 'FullRunRollPlatformsClear', 'FullRunPlatformEnvelopeClear', 'FullRunTrapPathBounds', 'FullRunFindPath', 'FullRunWalkingReachable', 'SelectFullRunWalkGoal', 'FullRunWalkable', 'FullRunRegionAt', 'BuildFullRunRollGraph', 'FullRunRoomClear',
    'FullRunPositionInRoom', 'FullRunBossExitArrived', 'FullRunEvidenceCell', 'WriteFullRunBossExits', 'FinishFullRunBossExits',
    'FullRunStages', 'FullRunBossObserved', 'WriteFullRunStages', 'FinishFullRunStages',
    'FullRunFireplaceShot', 'FullRunFireplaceTurn', 'FullRunBarrelBlockGoal', 'FullRunBarrelBlockStand', 'FullRunIntactWaterBarrel',
    'FullRunBarrelSegmentClear', 'FullRunBarrelNorthClear', 'FullRunBarrelTurnClear',
    'FullRunBarrelActionClear', 'FullRunBarrelInputClear', 'WalkFullRunBarrelBlock', 'TurnFullRunFireplaceBarrel',
    'FullRunBarrelExplosionReach', 'FullRunBarrelEnemyReach', 'FullRunBarrelClearance', 'FullRunBarrelThreats', 'FullRunBarrelFightGoal', 'FullRunBarrelStandClearance',
    'RecordFullRunBarrelObservation', 'ObserveFullRunBarrelContact', 'ObserveFullRunBarrelBreak',
    'ClearFullRunBarrelObservation', 'RecordFullRunBarrelMotion', 'ObserveFullRunBarrelKick',
    'ObserveFullRunBarrelStopBefore', 'ObserveFullRunBarrelStopAfter', 'ObserveFullRunKickResult', 'RecordFullRunKickResult',
    'RunFullRunFireplace',
    'FullRunFireplaceSwitchCandidates', 'RunFullRunFireplaceSwitch',
    'FindFullRunSewerEntrance', 'FullRunSewerPitReady', 'WalkFullRunSewerPit', 'ReleaseFullRunSewerInput',
    'FullRunFireplaceExtinguished', 'FindFullRunFireplace', 'FullRunFireplaceCandidateRows', 'FullRunInteractionReady', 'FullRunNearestInteraction',
    'RecordFullRunFireplace', 'WriteFullRunFireplace', 'FinishFullRunFireplace',
    'FullRunObstacleAllows', 'ObserveFullRunObstacle', 'FireFullRunThroneObstacle', 'FullRunCellAllowed', 'FullRunLeaveArrivalElevator',
    'SelectFullRunWalkCandidate', 'FullRunEndingChestCandidates', 'SelectFullRunEndingChestGoal', 'FullRunRollSectionClear', 'FullRunPlatformCellPixels',
    'FullRunEndingCellAllowed', 'FullRunHasTrigger', 'CaptureFullRunEndingHazards',
    'FullRunBobOffsets', 'FullRunSweptPlatformCellPixels', 'FullRunBobTargetPixels',
    'FullRunBobCarryPixels', 'FullRunCarriedRollPathClear', 'FullRunRollCandidate',
    'FullRunStableSupportPoint', 'FullRunGroundedRollSupported', 'FullRunSnapRollOrigin', 'ObserveFullRunRollWalk',
    'FullRunRollControlReady', 'WalkFullRunRollLaunch', 'FullRunInteractionGoalAllowed', 'ReselectFullRunInteractionGoal',
    'ObserveFullRunInteractionRoute',
    'RefineFullRunEndingRollGraph', 'SelectFullRunRollLaunch', 'FullRunSolidBodyRollClear', 'WalkFullRunEndingChest')) {
    $matches = [regex]::Matches($body, '(?ms)^    (?:private|public) [^\r\n]*\b' + $name + '\([^)]*\).*?^    \}')
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $pieces.Add($matches[0].Value)
}
foreach ($name in @('PrepareFullRunMap', 'RunFullRunEnding')) {
    $lifecycle = [regex]::Matches($body, '(?ms)^    private [^\r\n]*\b' + $name + '\([^)]*\).*?^    \}')
    if ($lifecycle.Count -ne 1 -or -not $lifecycle[0].Value.Contains('fullRunGoalRoom = null; fullRunGoalReachable = null;')) {
        throw "Goal topology invalidation missing: $name"
    }
}
$edge = [regex]::Matches($body, '(?ms)^    private sealed class FullRunRollEdge.*?^    \}')
if ($edge.Count -ne 1) { throw 'Roll edge extraction mismatch' }
$pieces.Add($edge[0].Value)
$obstacle = [regex]::Matches($body, '(?ms)^    private sealed class FullRunObstacle.*?^    \}')
if ($obstacle.Count -ne 1) { throw 'Obstacle extraction mismatch' }
$pieces.Add($obstacle[0].Value)
$hazard = [regex]::Matches($body, '(?ms)^    private sealed class FullRunEndingHazard.*?^    \}')
if ($hazard.Count -ne 1) { throw 'Ending hazard extraction mismatch' }
$pieces.Add($hazard[0].Value)
$exitRecord = [regex]::Matches($body, '(?ms)^    private sealed class FullRunBossExit\b.*?^    \}')
if ($exitRecord.Count -ne 1) { throw 'Boss egress record extraction mismatch' }
$pieces.Add($exitRecord[0].Value)
$stageRecord = [regex]::Matches($body, '(?ms)^    private sealed class FullRunStage\b.*?^    \}')
if ($stageRecord.Count -ne 1) { throw 'Route stage record extraction mismatch' }
$pieces.Add($stageRecord[0].Value)
$stageFields = [regex]::Matches($body, '(?m)^    private (?:string FullRunRouteName|readonly Dictionary<int, string> fullRunStageStatus).*$')
if ($stageFields.Count -ne 2) { throw 'Route stage ledger extraction mismatch' }
foreach ($field in $stageFields) { $pieces.Add($field.Value) }
$exitLedger = [regex]::Matches($body, '(?m)^    private (?:readonly List<FullRunBossExit> fullRunBossExits|FullRunBossExit fullRunBossExit).*$')
if ($exitLedger.Count -ne 2) { throw 'Boss egress ledger extraction mismatch' }
foreach ($field in $exitLedger) { $pieces.Add($field.Value) }
$fireplaceFields = [regex]::Matches($body, '(?m)^    private readonly (?:string\[\] fullRunFireplaceCases|Dictionary<string, string> fullRunFireplace(?:Status|Detail)).*$')
if ($fireplaceFields.Count -ne 3) { throw 'Fireplace evidence ledger extraction mismatch' }
foreach ($field in $fireplaceFields) { $pieces.Add($field.Value) }
$barrelFields = [regex]::Matches($body, '(?m)^    private (?:readonly List<KickableObject> fullRun(?:Route|Observed)Barrels|DungeonData fullRunBarrel(?:Route|Observation)Data|int fullRunBarrel(?:ContactLogs, fullRunBarrelBreakLogs|MotionLogs, fullRunBarrelRequestLogs)|readonly Dictionary<int, float> fullRunBarrelBlastReach|readonly Dictionary<RoomHandler, float> fullRunBarrelStandClearances|Gun fullRunBarrelCombatGun).*$')
if ($barrelFields.Count -ne 9) { throw 'Barrel route scope extraction mismatch' }
foreach ($field in $barrelFields) { $pieces.Add($field.Value) }
$combatBody = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayCombat.cs'))
if (-not $combatBody.Contains('if (FullRunMode) FireFullRunThroneObstacle(phase, enemies.Count);')) {
    throw 'Observed throne input must be connected to the existing native combat tick'
}
$throneInput = [regex]::Match($body, '(?ms)^    private bool FireFullRunThroneObstacle\([^)]*\).*?^    \}').Value
if ($throneInput -match '\.(?:ApplyDamage|Break|Destroy|SetActive)\(|\.HitPoints\s*=(?!=)|PhysicsEngine\.') {
    throw 'Throne navigation must use native gun input without damage or collision overrides'
}
$targetGoal = [regex]::Matches($combatBody, '(?ms)^    private Vector2 CombatTargetGoal\([^)]*\).*?^    \}')
if ($targetGoal.Count -ne 1) { throw 'Combat target goal extraction mismatch' }
$pieces.Add($targetGoal[0].Value)
$actorRoom = [regex]::Matches($combatBody, '(?ms)^    private static string CombatActorRoomName\([^)]*\).*?^    \}')
if ($actorRoom.Count -ne 1) { throw 'Combat actor room diagnostic extraction mismatch' }
$pieces.Add($actorRoom[0].Value)
if (-not $combatBody.Contains('goal = CombatTargetGoal(player.CurrentRoom, here, aim, away, ref tangent, out approach);') -or
    -not $combatBody.Contains('barrelClearance <= 0f && !approach && now >= combatRollAt') -or
    -not $combatBody.Contains('CombatClearLine(here, here + tangent * rollDistance)')) {
    throw 'Combat target movement must retain native roll clearance and barrel guards'
}
foreach ($hook in @('postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunBarrelBreak")',
    'prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunBarrelContact")',
    'postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunBarrelKick")',
    'prefix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunBarrelStopBefore")',
    'postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunBarrelStopAfter")',
    'postfix: new HarmonyMethod(typeof(RealPlayProbe), "ObserveFullRunKickResult")')) {
    if (-not $combatBody.Contains($hook)) { throw "Native barrel observation hook missing: $hook" }
}
if (-not $body.Contains('fullRunBarrelContactLogs = 0; fullRunBarrelBreakLogs = 0;')) {
    throw 'Barrel observation budgets must reset for each route'
}
$barrelObservation = [regex]::Match($body, '(?ms)^    private void RecordFullRunBarrelObservation\([^)]*\).*?^    \}').Value
if ($barrelObservation -match '(?:minor|other|watched)\.[\w.]+\s*=(?!=)|PhysicsEngine\.|\.Break\(|\.Kick\(|\.SetActive\(') {
    throw 'Barrel observation must not change native state'
}
$advance = [regex]::Matches($combatBody, '(?ms)^    private static int CombatAdvancePath\([^)]*\).*?^    \}')
if ($advance.Count -ne 1) { throw 'Combat path advancement extraction mismatch' }
$pieces.Add($advance[0].Value)
$diagnostic = [regex]::Matches($combatBody, '(?ms)^    private void ObserveCombatState\([^)]*\).*?^    \}')
if ($diagnostic.Count -ne 1) { throw 'Combat state diagnostic extraction mismatch' }
$pieces.Add('private float combatStateLogAt;')
$pieces.Add($diagnostic[0].Value)
$pieces.Add('private float fullRunRollWalkLogAt;')
$crossPits = [regex]::Match($body, '(?ms)^    private IEnumerator FullRunCrossPits\([^)]*\).*?^    \}').Value
foreach ($required in @('IEnumerator approach = WalkFullRunRollLaunch(selected.from, selected.to, deadline);',
    'while (approach.MoveNext()) yield return approach.Current;',
    'combatPlayer.ForceStartDodgeRoll(selected.direction)',
    'Vector2.Distance(landed, selected.to) < 0.65f')) {
    if (-not $crossPits.Contains($required)) { throw "Native roll integration contract missing: $required" }
}
if ($crossPits.IndexOf('combatPlayer.forcedInput = Vector2.zero;') -lt 0 -or $crossPits.IndexOf('yield return null;') -lt 0 -or
    $crossPits.IndexOf('combatPlayer.forcedInput = Vector2.zero;') -gt $crossPits.IndexOf('BuildFullRunRollGraph();') -or
    $crossPits.IndexOf('yield return null;') -gt $crossPits.IndexOf('BuildFullRunRollGraph();')) {
    throw 'Native roll graph must start after neutral input frame'
}
$rollWalk = [regex]::Match($body, '(?ms)^    private IEnumerator WalkFullRunRollLaunch\([^)]*\).*?^    \}').Value
$rollControl = [regex]::Match($body, '(?ms)^    private static bool FullRunRollControlReady\([^)]*\).*?^    \}').Value
foreach ($required in @('Vector2.Distance(here, origin) <= 0.04f',
    'if (FullRunRollPlatformsClear(here, destination)) yield break;',
    'ObserveFullRunRollWalk(origin, "approach");',
    'ObserveFullRunRollWalk(origin, "clearance");',
    'if (!FullRunRollControlReady(combatPlayer, data))')) {
    if (-not $rollWalk.Contains($required)) { throw "Native roll launch contract missing: $required" }
}
if (-not $combatBody.Contains('ObserveCombatState(phase, enemies.Count);')) {
    throw 'Combat state diagnostic must observe the existing targeting result'
}
$move = [regex]::Match($combatBody, '(?ms)^    private void CombatMoveTo\([^)]*\).*?^    \}').Value
$pieces.Add($move)
if (-not $move.Contains('CombatAdvancePath(combatPath, combatPathAt, here, goal, finalTolerance)') -or
    -not $move.Contains('float finalTolerance = .55f') -or
    -not $move.Contains('CombatClearLine(here, goal)')) {
    throw 'Combat path advancement must retain default tolerance and native-clear final leg'
}
$interactionWalk = [regex]::Match($body, '(?ms)^    private IEnumerator WalkFullRunInteraction\([^)]*\).*?^    \}').Value
# Keep the workflow boundary stub; execute the unchanged walk body separately.
$pieces.Add($interactionWalk.Replace('IEnumerator WalkFullRunInteraction(', 'IEnumerator WalkFullRunInteractionForTest('))
foreach ($required in @('CombatMoveTo(goal, .2f);',
    'Vector2.Distance(combatPlayer.CenterPosition, goal) > .3f',
    '!FullRunInteractionReady(combatPlayer, data, room, target)',
    'Time.realtimeSinceStartup + 45f')) {
    if (-not $interactionWalk.Contains($required)) { throw "Precise native interaction contract missing: $required" }
}
foreach ($required in @('List<Vector2> candidates = null',
    '!FullRunInteractionGoalAllowed(room, data, target, goal)',
    'yield return ReselectFullRunInteractionGoal(room, data, target, candidates, until, requireStandpoint);',
    'goal = fullRunWalkGoal;')) {
    if (-not $interactionWalk.Contains($required)) { throw "Interaction route invalidation missing: $required" }
}
if (-not $body.Contains('"pedestal net=" + row.netId, candidates, walkDeadline, false)') -or
    -not $body.Contains('ReselectFullRunInteractionGoal(room, data, view, candidates, walkDeadline, false)')) {
    throw 'Pedestal walk must retain alternate native interaction candidates'
}
$probeBody = [IO.File]::ReadAllText((Join-Path $inputs 'RealPlayProbe.cs'))
$fireplaceRoute = [regex]::Match($body, '(?ms)^    private IEnumerator RunFullRunFireplaceObserved\([^)]*\).*?^    \}').Value
if (-not $fireplaceRoute.Contains('ObserveFullRunFireplaceCandidates(data, room, fireplace, "before-route");') -or
    -not $fireplaceRoute.Contains('ObserveFullRunFireplaceCandidates(data, room, fireplace, "after-route");') -or
    $fireplaceRoute.IndexOf('"before-route"') -gt $fireplaceRoute.IndexOf('foreach (RoomHandler next in CombatRoute') -or
    $fireplaceRoute.IndexOf('"after-route"') -lt $fireplaceRoute.IndexOf('yield return Barrier("fullrun-fireplace-room");')) {
    throw 'Fireplace candidate observations must bracket natural room traversal'
}
$runBody = [IO.File]::ReadAllText((Join-Path $inputs 'run_real_play_probe.ps1'))
foreach ($required in @('FullRunStages(FullRunRouteName)', 'stages.Length', 'fullRunStage = stages[floor - 1];',
    'fullRunStageStatus[floor] = "PENDING";', 'fullRunClearedBossRooms.Clear();',
    'dungeonSceneName == fullRunStage.scene', 'FullRunMode ? fullRunStage.departure == "ending" || fullRunStage.departure == "bossrush-victory" : floor == 5',
    'yield return RunCombatFloor(floor, worldCount);', 'fullRunStageStatus[floor] = "PASS";')) {
    if (-not $probeBody.Contains($required)) { throw "Normal route driver contract missing: $required" }
}
foreach ($required in @('fullRunStage.scene == "tt_cathedral"', 'boss.GetRoomName() == "OldBulletKing_Room_01"',
    'yield return DepartFullRunSewer(boss, floor, step);', 'yield return DepartFullRunAbbey(boss, floor, step);',
    'yield return CollectFullRunCrest(floor);', 'yield return FullRunBoardElevator(elevator, floor);',
    'yield return RunFullRunEnding(boss);', 'FullRunStages(FullRunRouteName).Length',
    'FinishFullRunStages()', '&& routePassed', 'if (!clearedBossRevisit) combatBossRooms++;',
    'FullRunBossObserved(combatBossSeen.Count > bossesBefore, clearedBossRevisit, sawEnemy)')) {
    if (-not $combatBody.Contains($required)) { throw "Normal route combat contract missing: $required" }
}
foreach ($required in @("[ValidateSet('Mainline','Abbey','BossRush')]", "'-etgm-real-route',`$FullRunRoute",
    'fullRunRoute=$FullRunRoute', 'expectedWorldCount=$(if ($FullRun -and $FullRunRoute -eq ''Abbey'') { 7 } else { $FloorCount })',
    "if (`$FullRunRoute -ne 'Mainline' -and -not `$FullRun)")) {
    if (-not $runBody.Contains($required)) { throw "Existing runner route contract missing: $required" }
}
foreach ($name in @('CollectFullRunCrest', 'DepartFullRunSewer', 'DepartFullRunAbbey')) {
    $route = [regex]::Match($body, '(?ms)^    private IEnumerator ' + $name + '\([^)]*\).*?^    \}').Value
    if (-not $route -or $route -match '\.WarpToPoint\(|\.OpenDoor\(|\.Interact\(|\.Kick\(|\.Break\(|\.LoadCustomLevel\(|\.DelayedLoadCustomLevel\(|\.position\s*=|\.IsOpen\s*=|\.HasCrest\s*=|\.SetHealthMaximum\(|\.GivePrefabToPlayer\(') {
        throw "Hidden route must use native traversal and input: $name"
    }
    if (-not $route.Contains('yield return Barrier(')) { throw "Hidden route peer barrier missing: $name" }
}
$crestRoute = [regex]::Match($body, '(?ms)^    private IEnumerator CollectFullRunCrest\([^)]*\).*?^    \}').Value
foreach ($required in @('candidate.Owner == null', 'yield return WalkFullRunBranch(', 'yield return PressFullRunInteract(data, room, crest);')) {
    if (-not $crestRoute.Contains($required)) { throw "Natural crest collection missing: $required" }
}
$sewerRoute = [regex]::Match($body, '(?ms)^    private IEnumerator DepartFullRunSewer\([^)]*\).*?^    \}').Value
foreach ($required in @('FinishFullRunFireplace(out fireplaceComplete) && fireplaceComplete', 'room.secretRoomManager.IsOpen',
    'WalkFullRunBossExitRoute(boss, CombatRoute(boss, room, true)', '!target.IsLocked &&',
    'PressFullRunInteract(data, room, target)', 'FindFullRunSewerEntrance(data)',
    'Barrier("sewer-lock-submitted-" + i)', 'FullRunSewerPitReady(data, room, entrance)',
    'if (role == "A") yield return WalkFullRunSewerPit(data, room, entrance);')) {
    if (-not $sewerRoute.Contains($required)) { throw "Native sewer departure missing: $required" }
}
if ($sewerRoute.Contains('PressFullRunInteract(data, room, entrance)') -or
    $sewerRoute.IndexOf('Barrier("sewer-lock-submitted-" + i)') -gt
        $sewerRoute.IndexOf('Wait("FULLRUN sewer lock unlocked on this peer"')) {
    throw 'Sewer pit uses native walking after synchronized lock input, not entrance interaction'
}
foreach ($name in @('FindFullRunSewerEntrance', 'FullRunSewerPitReady', 'WalkFullRunSewerPit', 'ReleaseFullRunSewerInput')) {
    $sewerMethod = [regex]::Match($body, '(?ms)^    private [^\r\n]*\b' + $name + '\([^)]*\).*?^    \}').Value
    if (-not $sewerMethod -or $sewerMethod -match '\.(?:WarpToPoint|OpenDoor|Interact|LoadCustomLevel|DelayedLoadCustomLevel|ForceFall|SetActive)\(|\.(?:position|Velocity|IsLocked|IsFalling|LevelToLoadOnPitfall|fallingPrevented|type|enabled)\s*=(?!=)') {
        throw "Sewer candidate must not modify native state: $name"
    }
}
$abbeyRoute = [regex]::Match($body, '(?ms)^    private IEnumerator DepartFullRunAbbey\([^)]*\).*?^    \}').Value
foreach ($required in @('WalkFullRunBossExitRoute(boss, CombatRoute(boss, room)', 'Check(combatPlayer.healthHaver.HasCrest,',
    'PressFullRunInteract(data, room, door)', 'fullRunBindings[fullRunActions.InteractAction].value = 1f;',
    'Member<bool>(door, "m_isOpen")', 'collider.Enabled && collider.IsTrigger', 'CombatMoveTo(goal)')) {
    if (-not $abbeyRoute.Contains($required)) { throw "Native Abbey departure missing: $required" }
}
if (-not $combatBody.Contains('if (FullRunMode && FullRunRouteName == "Abbey" && floor == 1)') -or
    -not $combatBody.Contains('!FullRunMode || FullRunRouteName != "Abbey" || FinishFullRunFireplace(out fireplaceComplete)') -or
    -not $combatBody.Contains('&& bossExitsPassed && fireplacePassed')) {
    throw 'Abbey-only fireplace route lifecycle missing'
}
$fireplaceRoute = [regex]::Match($body, '(?ms)^    private IEnumerator RunFullRunFireplaceObserved\([^)]*\).*?^    \}').Value
if (-not $fireplaceRoute.Contains('fullRunObservedBarrels.AddRange(fullRunRouteBarrels);') -or
    -not $fireplaceRoute.Contains('fullRunBarrelObservationData = data;') -or
    -not $fireplaceRoute.Contains('RecordFullRunBarrelMotion(barrel, "north-wait moved=" + moved);') -or
    -not $probeBody.Contains('ClearFullRunBarrelObservation();')) {
    throw 'Barrel observation must persist through native kick and stop before logs close'
}
foreach ($required in @('yield return WalkCombatRoom(', 'yield return PressFullRunInteract(data, room, barrel);',
    'yield return RunFullRunFireplaceSwitch(data, room, fireplace, secret, actor);', 'FullRunFireplaceExtinguished(fireplace)',
    'FullRunBossExitArrived(passageSource, secret, data,', '"UNCOVERED"', 'Check(moved,',
    'CombatRoute(combatPlayer.CurrentRoom, secret, true)', 'participant + "-fireplace-selection.txt"')) {
    if (-not $fireplaceRoute.Contains($required)) { throw "Native fireplace route contract missing: $required" }
}
if ($fireplaceRoute -match '\.WarpToPoint\(|\.OpenDoor\(|\.Interact\(|\.Kick\(|\.Break\(|\.LoadCustomLevel\(|\.position\s*=|\.enabled\s*=|\.SetActive\(|\.IsOpen\s*=') {
    throw 'Fireplace route must use native input and observe physical results'
}
$fireplaceSwitch = [regex]::Match($body, '(?ms)^    private IEnumerator RunFullRunFireplaceSwitch\([^)]*\).*?^    \}').Value
if ($fireplaceSwitch -match '\.WarpToPoint\(|\.OpenDoor\(|\.Interact\(|\.position\s*=|\.enabled\s*=|\.SetActive\(|\.IsOpen\s*=') {
    throw 'Fireplace switch must preserve native movement interaction and reveal'
}
foreach ($required in @('yield return ReselectFullRunInteractionGoal(room, data, fireplace, candidates, deadline);',
    '"fireplace switch", candidates, deadline);', 'yield return PressFullRunInteract(data, room, fireplace);')) {
    if (-not $fireplaceSwitch.Contains($required)) { throw "Fireplace switch native route missing: $required" }
}
if (-not $body.Contains('float until = deadline >= 0f ? deadline : Time.realtimeSinceStartup + 45f, logAt = 0f;')) {
    throw 'Interaction walk must honor the original shared deadline'
}
foreach ($required in @('fullRunBarrelRouteData = data;',
    'fullRunBarrelRouteData = null; fullRunRouteBarrels.Clear(); fullRunBarrelBlastReach.Clear();',
    'yield return TurnFullRunFireplaceBarrel(data, room, barrel, start, turn, actor);',
    'start = barrel.specRigidbody.UnitCenter;', '"FULLRUN actual stopped barrel admits north kick"')) {
    if (-not $fireplaceRoute.Contains($required)) { throw "Native barrel route integration missing: $required" }
}
foreach ($required in @('FullRunBarrelNorthClear(data, room, candidate, position, fireA, fireplace.GrateRigidbody)',
    'FullRunBarrelNorthClear(data, room, candidate, position, fireB, fireplace.GrateRigidbody)',
    'FullRunBarrelTurnClear(data, room, candidate, position, fireA, fireplace.GrateRigidbody, out candidateTurn)',
    'FullRunBarrelTurnClear(data, room, candidate, position, fireB, fireplace.GrateRigidbody, out candidateTurn)',
    'FullRunBarrelNorthClear(data, room, barrel, start,')) {
    if (-not $fireplaceRoute.Contains($required)) { throw "Barrel entity route gate missing: $required" }
}
$barrelSegment = [regex]::Match($body, '(?ms)^    private bool FullRunBarrelSegmentClear\([^)]*\).*?^    \}').Value
if ($barrelSegment -match '\.Position\s*=|\.UnitCenter\s*=|\.Velocity\s*=|\.enabled\s*=|\.Reinitialize\(|\.OverlapCast\(|\.Break\(|\.Kick\(') {
    throw 'Barrel route queries must not mutate native physics'
}
if ([regex]::Matches($fireplaceRoute, 'fullRunBarrelStandClearances\.Clear\(\);').Count -ne 2 -or
    $fireplaceRoute -notmatch '(?s)finally\s*\{[^}]*fullRunBarrelStandClearances\.Clear\(\);') {
    throw 'Standing clearance must reset at route entry and in cleanup'
}
if ($combatBody -notmatch '(?s)FullRunBarrelStandClearance\(barrelClearance\);.*?if \(target != null && !nativeControlsInput\)' -or
    $combatBody -notmatch '(?s)else\s*\{\s*CombatTrigger\(false\);\s*if \(!nativeControlsInput && FullRunMode && barrelClearance > 0f\)\s*goal = FullRunBarrelFightGoal' -or
    -not $combatBody.Contains('if (barrelClearance <= 0f && !approach && now >= combatRollAt')) {
    throw 'Standing clearance must cover ordinary enemies and empty waves without automatic tangent rolls'
}
foreach ($required in @('FullRunBarrelInputClear(here, aim - here, 100f, true)',
    'now >= combatReleaseAt || !barrelShotClear', 'if (barrelShotClear && !combatHolding',
    'FullRunBarrelInputClear(here, tangent, rollDistance, false)',
    'bool barrelThreat = FullRunMode && FullRunBarrelThreats(enemies, out barrelClearance);',
    'bool barrelShotClear = !barrelThreat &&',
    'Vector2 retreat = FullRunBarrelFightGoal(player.CurrentRoom, goal, barrelClearance);',
    'approach |= Vector2.Distance(retreat, goal) > .2f;')) {
    if (-not $combatBody.Contains($required)) { throw "Native barrel input avoidance missing: $required" }
}
foreach ($name in @('FullRunBarrelExplosionReach', 'FullRunBarrelEnemyReach', 'FullRunBarrelClearance', 'FullRunBarrelThreats', 'FullRunBarrelFightGoal', 'FullRunBarrelStandClearance')) {
    $tactic = [regex]::Match($body, '(?ms)^    private [^\r\n]*\b' + $name + '\([^)]*\).*?^    \}').Value
    if ($tactic -match '\.(?:pushRadius|damageRadius|doDamage|resistsExplosions|OnlyBrokenByCode|Velocity|PreventAllDamage)\s*=(?!=)|\.Break\(|\.Explode\(|\.ApplyDamage\(') {
        throw "Barrel combat tactic must not alter native gameplay: $name"
    }
}
foreach ($name in @('FullRunBarrelBlockStand', 'WalkFullRunBarrelBlock', 'TurnFullRunFireplaceBarrel')) {
    $route = [regex]::Match($body, '(?ms)^    private [^\r\n]*\b' + $name + '\([^)]*\).*?^    \}').Value
    if ($route -match '\.WarpToPoint\(|\.Interact\(|\.Kick\(|\.StopRolling\(|\.Break\(|\.Reinitialize\(|\.position\s*=|\.Velocity\s*=|\.Enabled\s*=|\.IsTrigger\s*=|\.PreventAllDamage\s*=') {
        throw "Barrel maneuver must not modify native motion/collision: $name"
    }
}
if (-not $combatBody.Contains('yield return WalkFullRunBossExitRoute(boss, CombatRoute(boss, data.Exit), floor, step);') -or
    -not $body.Contains('yield return WalkFullRunBossExitRoute(boss, CombatRoute(boss, dungeon.Exit), fullRunStage.world, 100);') -or
    $combatBody -notmatch 'bool bossExitsPassed = !FullRunMode \|\| \(FullRunBossRush\s*\? FinishFullRunBossRush\(\) : FinishFullRunBossExits\(expectedFloors\)\);' -or
    -not $combatBody.Contains('&& bossExitsPassed') -or -not $probeBody.Contains('ObserveFullRunBossExit();')) {
    throw 'Normal full-run boss egress lifecycle missing'
}
$exitRoute = [regex]::Match($body, '(?ms)^    private IEnumerator WalkFullRunBossExitRoute\([^)]*\).*?^    \}').Value
foreach ($required in @('FullRunPositionInRoom(combatPlayer, data, boss)', 'FullRunBossExitConnectionReady(boss, route[0], egressEnemies.Count)',
    'FullRunBossExitConnectionBlocker(boss, route[0], egressEnemies.Count)', 'blocker=',
    'WriteFullRunBossExits();', 'yield return WalkCombatRoom(room, floor, ++step);',
    'bool arrived = FullRunBossExitArrived(', 'Check(arrived,', 'exit.status = "PASS";')) {
    if (-not $exitRoute.Contains($required)) { throw "Normal boss egress contract missing: $required" }
}
if ($exitRoute -match '\.WarpToPoint\(|\.DoUnseal\(|\.UnsealRoom\(|\.LoadCustomLevel\(|\.position\s*=|\.Enabled\s*=') {
    throw 'Boss egress must observe normal navigation without manipulating position or doors'
}
if ($body -notmatch '(?s)EnsureFullRunBindings\(combatPlayer, "ending scene"\);\s*CaptureFullRunEndingHazards\(\);.*yield return WalkFullRunEndingChest\(ark, walkUntil\);') {
    throw 'Native ending hazards must be observed before planning'
}
if ($body -notmatch '(?s)BuildFullRunRollGraph\(\);\s*yield return RefineFullRunEndingRollGraph\(room, deadline\);' -or
    $body -notmatch '(?s)Stopwatch.Frequency >= 2d\)\s*\{\s*yield return null;') {
    throw 'Ending refinement must be frame-budgeted and precede native route selection'
}
$suspend = [regex]::Matches($body, '(?ms)^    public static void SuspendFullRunInput\([^\r\n]*\).*?^    \}')
if ($suspend.Count -ne 1) { throw 'Input suspension extraction mismatch' }
$pieces.Add($suspend[0].Value)
$pieces.Add('}')
$extracted = Join-Path $run 'NavigationMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"))
$fixture = Join-Path $inputs 'FullRunNavigationTests.cs'
$exe = Join-Path $run 'NavigationTests.exe'
$compileOutput = @(& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture 2>&1)
$compileExit = $LASTEXITCODE
$compileOutput | Set-Content -LiteralPath (Join-Path $run 'compile.log') -Encoding utf8
if ($compileExit -ne 0) { throw "Navigation compilation failed; see compile.log: $run" }
@((Get-ChildItem -LiteralPath $inputs -File).FullName) + @($extracted) | ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
$baselineOutput = @(& $exe $run 2>&1)
$baselineExit = $LASTEXITCODE
$baselineOutput | Set-Content -LiteralPath (Join-Path $run 'result.log') -Encoding utf8
if ($baselineExit -ne 0) { throw "Navigation regression failed; see result.log: $run" }
$checkCount = @($baselineOutput | Where-Object { "$_" -match '^PASS ' }).Count
Write-Output "FULLRUN-NAVIGATION checks=$checkCount failures=0"
$neutralYield = [regex]::Match($body, '(?m)^        // Leave the potentially expensive planning frame before applying walking input\.\r?\n        yield return null;').Value
if (-not $neutralYield) { throw 'Roll approach neutral frame extraction missing' }
$interactionReselect = [regex]::Match($body, '(?ms)^    private IEnumerator ReselectFullRunInteractionGoal\([^)]*\).*?^    \}').Value
$blastReach = [regex]::Match($body, '(?ms)^    private static float FullRunBarrelExplosionReach\([^)]*\).*?^    \}').Value
$barrelThreats = [regex]::Match($body, '(?ms)^    private bool FullRunBarrelThreats\([^)]*\).*?^    \}').Value
$barrelStand = [regex]::Match($body, '(?ms)^    private float FullRunBarrelStandClearance\([^)]*\).*?^    \}').Value
$sewerReady = [regex]::Match($body, '(?ms)^    private static bool FullRunSewerPitReady\([^)]*\).*?^    \}').Value
$sewerWalk = [regex]::Match($body, '(?ms)^    private IEnumerator WalkFullRunSewerPit\([^)]*\).*?^    \}').Value
$sewerFind = [regex]::Match($body, '(?ms)^    private SecretFloorInteractableController FindFullRunSewerEntrance\([^)]*\).*?^    \}').Value
$sewerRelease = [regex]::Match($body, '(?ms)^    private void ReleaseFullRunSewerInput\([^)]*\).*?^    \}').Value
$testedInteractionWalk = $interactionWalk.Replace('IEnumerator WalkFullRunInteraction(', 'IEnumerator WalkFullRunInteractionForTest(')
$mutations = @(
    @{
        Name = 'combat-unreachable-approach'
        Changes = @(,@('if (approach && distance <= 10f && !CombatClearLine(closest, aim)) approach = false;',
            'if (false) approach = false;'))
        Failure = 'FAIL unreachable in-range target keeps moving on connected ground'
    },
    @{
        Name = 'combat-unreachable-range'
        Changes = @(,@('approach && distance <= 10f && !CombatClearLine(closest, aim)',
            'approach && !CombatClearLine(closest, aim)'))
        Failure = 'FAIL distant unreachable target still approaches into range'
    },
    @{
        Name = 'combat-unreachable-endpoint'
        Changes = @(,@('!CombatClearLine(closest, aim)', '!CombatClearLine(here, aim)'))
        Failure = 'FAIL obstructed reachable target retains native approach'
    },
    @{
        Name = 'combat-tangent-reversal'
        Changes = @(,@('tangent = -tangent;', 'tangent = tangent;'))
        Failure = 'FAIL blocked strafe reverses tangent on connected ground'
    },
    @{
        Name = 'interaction-ready-reselection-disabled'
        Changes = @(,@($interactionReselect, $interactionReselect.Replace('!requireStandpoint &&', 'false &&')))
        Failure = 'FAIL native-ready selection avoids an unnecessary route'
    },
    @{
        Name = 'interaction-ready-reselection-without-admission'
        Changes = @(,@($interactionReselect, $interactionReselect.Replace(
            '!requireStandpoint && FullRunInteractionReady(combatPlayer, data, room, target)', '!requireStandpoint')))
        Failure = 'FAIL native-ready selection still rejects a competing target'
    },
    @{
        Name = 'interaction-ready-walk-disabled'
        Changes = @(,@($testedInteractionWalk, $testedInteractionWalk.Replace('requireStandpoint && Vector2.Distance', 'Vector2.Distance')))
        Failure = 'FAIL native-ready walk ends away from the preselected point'
    },
    @{
        Name = 'interaction-ready-walk-without-admission'
        Changes = @(,@($testedInteractionWalk, $testedInteractionWalk.Replace(
            '!FullRunInteractionReady(combatPlayer, data, room, target)', 'false')))
        Failure = 'FAIL native-ready walk still rejects a competing target'
    },
    @{
        Name = 'interaction-ready-default-precision-disabled'
        Changes = @(,@($testedInteractionWalk, $testedInteractionWalk.Replace(
            'bool requireStandpoint = true', 'bool requireStandpoint = false')))
        Failure = 'FAIL lost interaction path reselects despite admissible endpoint'
    },
    @{
        Name = 'interaction-ready-route-mode-not-forwarded'
        Changes = @(,@($testedInteractionWalk, $testedInteractionWalk.Replace(
            'candidates, until, requireStandpoint)', 'candidates, until)')))
        Failure = 'FAIL reselection preserves native-ready arrival mode'
    },
    @{
        Name = 'interaction-lost-route-disabled'
        Changes = @(,@($testedInteractionWalk, $testedInteractionWalk.Replace(
            'candidates != null && combatPathAt >= combatPath.Count', 'false && combatPathAt >= combatPath.Count')))
        Failure = 'FAIL lost interaction path reselects despite admissible endpoint'
    },
    @{
        Name = 'interaction-lost-route-no-alternatives'
        Changes = @(,@($testedInteractionWalk, $testedInteractionWalk.Replace(
            'candidates != null && combatPathAt >= combatPath.Count', 'combatPathAt >= combatPath.Count')))
        Failure = 'FAIL interaction without candidates does not invent a route'
    },
    @{
        Name = 'interaction-lost-route-path-discarded'
        Changes = @(,@($testedInteractionWalk, $testedInteractionWalk.Replace(
            'candidates != null && combatPathAt >= combatPath.Count', 'candidates != null')))
        Failure = 'FAIL interaction preserves remaining native path'
    },
    @{
        Name = 'interaction-lost-route-avoidance-discarded'
        Changes = @(,@($testedInteractionWalk, $testedInteractionWalk.Replace(
            'Time.realtimeSinceStartup >= combatAvoidUntil', 'true')))
        Failure = 'FAIL interaction waits for current native avoidance'
    },
    @{
        Name = 'interaction-lost-route-deadline-reset'
        Changes = @(,@($testedInteractionWalk, $testedInteractionWalk.Replace(
            'candidates, until, requireStandpoint)', 'candidates, Time.realtimeSinceStartup + 45f, requireStandpoint)')))
        Failure = 'FAIL lost interaction path preserves original absolute deadline'
    },
    @{
        Name = 'interaction-lost-route-selected-goal-discarded'
        Changes = @(,@($testedInteractionWalk, $testedInteractionWalk.Replace('goal = fullRunWalkGoal;', '')))
        Failure = 'FAIL reselected interaction finishes only after actual arrival'
    },
    @{
        Name = 'sewer-lookup-active-only'
        Changes = @(,@($sewerFind, $sewerFind.Replace('GetComponentsInChildren<SecretFloorInteractableController>(true)', 'GetComponentsInChildren<SecretFloorInteractableController>(false)')))
        Failure = 'FULLRUN native sewer entrance exists'
    },
    @{
        Name = 'sewer-lookup-world'
        Changes = @(,@($sewerFind, $sewerFind.Replace('GameManager.Instance.Dungeon.data == data', 'true')))
        Failure = 'FAIL sewer lookup rejects replaced world'
    },
    @{
        Name = 'sewer-lookup-ambiguous'
        Changes = @(,@('Check(found == null || found == candidate, "FULLRUN unique native sewer entrance");', ''))
        Failure = 'FAIL sewer lookup rejects ambiguous runtime entrances'
    },
    @{
        Name = 'sewer-pit-locked'
        Changes = @(,@($sewerReady, $sewerReady.Replace('worldLock.IsLocked ||', 'false ||')))
        Failure = 'FAIL sewer readiness validates native state 6'
    },
    @{
        Name = 'sewer-pit-animation'
        Changes = @(,@($sewerReady, $sewerReady.Replace('worldLock.spriteAnimator.IsPlaying(worldLock.spriteAnimator.CurrentClip)', 'false')))
        Failure = 'FAIL sewer readiness validates native state 7'
    },
    @{
        Name = 'sewer-pit-support'
        Changes = @(,@($sewerReady, $sewerReady.Replace('data[x, y].fallingPrevented', 'false')))
        Failure = 'FAIL sewer readiness validates native state 8'
    },
    @{
        Name = 'sewer-pit-terrain'
        Changes = @(,@($sewerReady, $sewerReady.Replace('data[x, y].type != CellType.PIT', 'false')))
        Failure = 'FAIL sewer readiness validates native state 9'
    },
    @{
        Name = 'sewer-pit-room'
        Changes = @(,@($sewerReady, $sewerReady.Replace('data.GetAbsoluteRoomFromPosition(new IntVector2(x, y)) != room', 'false')))
        Failure = 'FAIL sewer readiness validates native state 10'
    },
    @{
        Name = 'sewer-walk-destination'
        Changes = @(,@($sewerWalk, $sewerWalk.Replace('destination == entrance.targetLevelName', 'true')))
        Failure = 'FAIL sewer failure releases driver input 3'
    },
    @{
        Name = 'sewer-walk-cleared-trigger'
        Changes = @(,@($sewerWalk, $sewerWalk.Replace('Member<string>(combatPlayer, "m_cachedLevelToLoadOnPitfall")', 'combatPlayer.LevelToLoadOnPitfall')))
        Failure = 'FULLRUN native sewer trigger assigned pitfall destination'
    },
    @{
        Name = 'sewer-walk-trigger-fallback'
        Changes = @(,@($sewerWalk, $sewerWalk.Replace('destination == entrance.targetLevelName', 'destination == entrance.targetLevelName || combatPlayer.LevelToLoadOnPitfall == entrance.targetLevelName')))
        Failure = 'FAIL sewer failure releases driver input 7'
    },
    @{
        Name = 'sewer-walk-native-fall'
        Changes = @(,@('Check(observedFall, "FULLRUN native sewer fall precedes level loading");', ''))
        Failure = 'FAIL sewer failure releases driver input 4'
    },
    @{
        Name = 'sewer-walk-short-segment'
        Changes = @(,@('Vector2.Distance(here, center) <= 2.5f &&', ''))
        Failure = 'FAIL sewer final direct input is bounded to short native segment'
    },
    @{
        Name = 'sewer-walk-floor-only'
        Changes = @(,@('(ownPit || FullRunWalkable(data, cell.x, cell.y))', 'true'))
        Failure = 'FAIL sewer final segment cannot cross wall before its pit'
    },
    @{
        Name = 'sewer-input-finally'
        Changes = @(,@('finally { ReleaseFullRunSewerInput(player); }', 'finally { }'))
        Failure = 'FAIL sewer failure releases driver input 4'
    },
    @{
        Name = 'sewer-input-forced-vector'
        Changes = @(,@($sewerRelease, $sewerRelease.Replace('player.forcedInput = Vector2.zero;', '')))
        Failure = 'FAIL sewer native fall releases input without requiring native override'
    },
    @{
        Name = 'barrel-blast-push-radius'
        Changes = @(,@($blastReach, $blastReach.Replace('Math.Abs(data.pushRadius)', 'Math.Abs(data.damageRadius)')))
        Failure = 'FAIL barrel blast uses push radius even without damage'
    },
    @{
        Name = 'barrel-blast-default'
        Changes = @(,@('if (data.useDefaultExplosion) data = fallback;', 'if (false) data = fallback;'))
        Failure = 'FAIL barrel blast resolves native default data'
    },
    @{
        Name = 'barrel-blast-squared-radius'
        Changes = @(,@($blastReach, $blastReach.Replace('Math.Abs(data.pushRadius)', 'data.pushRadius')))
        Failure = 'FAIL barrel blast accounts for squared negative radius'
    },
    @{
        Name = 'barrel-blast-chain'
        Changes = @(,@('distance + FullRunBarrelExplosionReach(effect.LinearChainExplosionData, fallback)',
            'FullRunBarrelExplosionReach(effect.LinearChainExplosionData, fallback)'))
        Failure = 'FAIL barrel blast includes chain distance and disabled mirror resources'
    },
    @{
        Name = 'barrel-threat-margin'
        Changes = @(,@('<= reach + 1.5f;', '<= reach;'))
        Failure = 'FAIL barrel threat holds at native center radius plus margin'
    },
    @{
        Name = 'barrel-threat-world'
        Changes = @(,@($barrelThreats, $barrelThreats.Replace('GameManager.Instance.Dungeon.data != fullRunBarrelRouteData', 'false')))
        Failure = 'FAIL barrel threat ignores replaced world'
    },
    @{
        Name = 'barrel-threat-requires-both-rooms'
        Changes = @(,@($barrelThreats, $barrelThreats.Replace('enemy.ParentRoom != room && ', 'enemy.ParentRoom != room || ')))
        Failure = 'FAIL barrel threat includes physical-room mirror with no parent'
    },
    @{
        Name = 'barrel-threat-wrong-clearance-room'
        Changes = @(,@($barrelThreats, $barrelThreats.Replace(
            'FullRunBarrelClearance(room, enemy.specRigidbody.UnitCenter)',
            'FullRunBarrelClearance(enemy.ParentRoom, enemy.specRigidbody.UnitCenter)')))
        Failure = 'FAIL barrel threat includes physical-room mirror with no parent'
    },
    @{
        Name = 'barrel-threat-physical-only'
        Changes = @(,@($barrelThreats, $barrelThreats.Replace('enemy.ParentRoom != room && ', '')))
        Failure = 'FAIL barrel threat preserves native parent-room admission'
    },
    @{
        Name = 'barrel-threat-breakable-center'
        Changes = @(,@('Vector2.Distance(point, barrel.GetComponent<MinorBreakable>().CenterPoint)',
            'Vector2.Distance(point, barrel.specRigidbody.UnitCenter)'))
        Failure = 'FAIL barrel threat holds at native center radius plus margin'
    },
    @{
        Name = 'barrel-fight-no-retreat'
        Changes = @(,@('return FullRunRoomGoal(room, desired);', 'return ordinary;'))
        Failure = 'FAIL barrel fight selects distant connected unoccupied native ground'
    },
    @{
        Name = 'barrel-standing-no-minimum'
        Changes = @(,@($barrelStand, $barrelStand.Replace('Math.Max(8f,', 'Math.Max(0f,')))
        Failure = 'FAIL standing clearance exists before any explosive enemy'
    },
    @{
        Name = 'barrel-standing-no-history'
        Changes = @(,@($barrelStand, $barrelStand.Replace('Math.Max(previous, explosiveClearance)', 'explosiveClearance')))
        Failure = 'FAIL standing clearance survives smaller enemies and empty waves'
    },
    @{
        Name = 'barrel-standing-no-grow'
        Changes = @(,@($barrelStand, $barrelStand.Replace('Math.Max(previous, explosiveClearance)', 'previous')))
        Failure = 'FAIL standing clearance grows with the observed explosion envelope'
    },
    @{
        Name = 'barrel-standing-no-store'
        Changes = @(,@($barrelStand, $barrelStand.Replace('fullRunBarrelStandClearances[room] = clearance;', '')))
        Failure = 'FAIL standing clearance survives smaller enemies and empty waves'
    },
    @{
        Name = 'barrel-standing-old-world'
        Changes = @(,@($barrelStand, $barrelStand.Replace('GameManager.Instance.Dungeon.data != fullRunBarrelRouteData', 'false')))
        Failure = 'FAIL standing clearance ignores replaced dungeon'
    },
    @{
        Name = 'barrel-standing-no-original'
        Changes = @(,@($barrelStand, $barrelStand.Replace('float.IsPositiveInfinity(FullRunBarrelClearance(room, combatPlayer.CenterPosition))', 'false')))
        Failure = 'FAIL standing clearance ignores rooms with no original barrel'
    },
    @{
        Name = 'switch-sample-radius'
        Changes = @(,@('offset.sqrMagnitude <= .8f * .8f', 'offset.sqrMagnitude <= 2f'))
        Failure = 'FAIL switch candidates are bounded distinct quarter-unit samples'
    },
    @{
        Name = 'switch-sample-spacing'
        Changes = @(,@('new Vector2(x * .25f, y * .25f)', 'new Vector2(x * .1f, y * .1f)'))
        Failure = 'FAIL switch candidates are bounded distinct quarter-unit samples'
    },
    @{
        Name = 'switch-sample-order'
        Changes = @(,@('Vector2.Distance(from, a).CompareTo(Vector2.Distance(from, b))',
            'Vector2.Distance(from, b).CompareTo(Vector2.Distance(from, a))'))
        Failure = 'FAIL switch prefers nearer candidate approaches'
    },
    @{
        Name = 'switch-position-barrier'
        Changes = @(,@('yield return Barrier("fullrun-fireplace-switch-positioned");', 'yield return Barrier("incorrect-position-stage");'))
        Failure = 'FAIL switch waits for actor position before submission'
    },
    @{
        Name = 'switch-submitted-barrier'
        Changes = @(,@('yield return Barrier("fullrun-fireplace-switch-submitted");', 'yield return Barrier("incorrect-submission-stage");'))
        Failure = 'FAIL switch acknowledges submission before reveal wait'
    },
    @{
        Name = 'switch-approach-deadline'
        Changes = @(,@($fireplaceSwitch, $fireplaceSwitch.Replace('Time.realtimeSinceStartup + 45f', 'Time.realtimeSinceStartup + 90f')))
        Failure = 'FAIL switch selection and walk share forty-five second deadline'
    },
    @{
        Name = 'switch-reveal-deadline'
        Changes = @(,@($fireplaceSwitch, $fireplaceSwitch.Replace('}, 20f);', '}, 40f);')))
        Failure = 'FAIL switch keeps twenty second reveal deadline and requires native open'
    },
    @{
        Name = 'switch-observed-open'
        Changes = @(,@('return secret.secretRoomManager.IsOpen;', 'return true;'))
        Failure = 'FAIL switch keeps twenty second reveal deadline and requires native open'
    },
    @{
        Name = 'switch-reveal-world'
        Changes = @(,@('Check(GameManager.Instance.Dungeon.data == data, "FULLRUN switch reveal remains in current world");', ''))
        Failure = 'FAIL switch reveal rejects replacement world'
    },
    @{
        Name = 'interaction-diagnostic-world'
        Changes = @(,@('|| GameManager.Instance.Dungeon.data != data) return;', '|| false) return;'))
        Failure = 'FAIL interaction diagnostic rejects replacement world'
    },
    @{
        Name = 'interaction-diagnostic-cap'
        Changes = @(,@('if (emitted++ >= 16) break;', 'if (emitted++ >= 2) break;'))
        Failure = 'FAIL interaction diagnostic caps nearby collider records'
    },
    @{
        Name = 'interaction-diagnostic-log-failure'
        Changes = @(,@('catch (Exception) { /* Diagnostics must not change route admission or its failure. */ }', 'catch (Exception) { throw; }'))
        Failure = 'test log failure'
    },
    @{
        Name = 'interaction-diagnostic-once'
        Changes = @(,@('if (!observedFailure)', 'if (true)'))
        Failure = 'FAIL interaction diagnostic runs once per failed reselection'
    },
    @{
        Name = 'barrel-motion-identity'
        Changes = @(,@('!fullRunObservedBarrels.Contains(barrel) || ', ''))
        Failure = 'FAIL barrel motion requires exact observed instance'
    },
    @{
        Name = 'barrel-motion-budget'
        Changes = @(,@('fullRunBarrelMotionLogs >= 96', 'fullRunBarrelMotionLogs >= 4'))
        Failure = 'FAIL barrel motion bounds event budget'
    },
    @{
        Name = 'barrel-motion-log-failure'
        Changes = @(,@('catch (Exception) { /* Observation must not interrupt native motion. */ }', 'catch (Exception) { throw; }'))
        Failure = 'test log failure'
    },
    @{
        Name = 'kick-result-size'
        Changes = @(,@('packet.Length != 40', 'packet.Length < 16'))
        Failure = 'FAIL kick result ignores invalid packet length'
    },
    @{
        Name = 'kick-result-transaction'
        Changes = @(,@('BitConverter.ToUInt32(packet, 12)', 'BitConverter.ToUInt32(packet, 8)'))
        Failure = 'FAIL kick result records actual id transaction slot and result'
    },
    @{
        Name = 'kick-result-budget'
        Changes = @(,@('fullRunBarrelRequestLogs >= 16', 'fullRunBarrelRequestLogs >= 2'))
        Failure = 'FAIL kick result bounds independent budget'
    },
    @{
        Name = 'kick-result-log-failure'
        Changes = @(,@('catch (Exception) { /* Observation must not interrupt request processing. */ }', 'catch (Exception) { throw; }'))
        Failure = 'test log failure'
    },
    @{
        Name = 'barrel-observation-clear-data'
        Changes = @(,@('fullRunBarrelObservationData = null;', ''))
        Failure = 'FAIL barrel observation clears data and original references'
    },
    @{
        Name = 'barrel-observation-clear-references'
        Changes = @(,@('fullRunObservedBarrels.Clear();', ''))
        Failure = 'FAIL barrel observation clears data and original references'
    },
    @{
        Name = 'barrel-wrapper-cleanup'
        Changes = @(,@('finally { ClearFullRunBarrelObservation(); }', 'finally { }'))
        Failure = 'FAIL barrel wrapper cleans complete exception and cancellation'
    },
    @{
        Name = 'barrel-wrapper-dispose'
        Changes = @(,@('if (route is IDisposable) ((IDisposable)route).Dispose();', ''))
        Failure = 'FAIL barrel wrapper cleans complete exception and cancellation'
    },
    @{
        Name = 'barrel-observation-world'
        Changes = @(,@('|| GameManager.Instance.Dungeon == null || GameManager.Instance.Dungeon.data != fullRunBarrelObservationData',
            '|| GameManager.Instance.Dungeon == null'))
        Failure = 'FAIL barrel observation rejects old world'
    },
    @{
        Name = 'barrel-observation-broken'
        Changes = @(,@('|| (breaking && !minor.IsBroken)', ''))
        Failure = 'FAIL barrel observation ignores unrelated object and unbroken callbacks'
    },
    @{
        Name = 'barrel-observation-identity'
        Changes = @(,@('if (watched == null) return;', 'if (watched == null) watched = fullRunObservedBarrels[0];'))
        Failure = 'FAIL barrel observation ignores unrelated object and unbroken callbacks'
    },
    @{
        Name = 'barrel-observation-contact-budget'
        Changes = @(,@('fullRunBarrelContactLogs >= 32', 'fullRunBarrelContactLogs >= 2'))
        Failure = 'FAIL barrel observation bounds contact logs'
    },
    @{
        Name = 'barrel-observation-break-budget'
        Changes = @(,@('fullRunBarrelBreakLogs >= 8', 'fullRunBarrelBreakLogs >= 1'))
        Failure = 'FAIL barrel observation has independent bounded break budget'
    },
    @{
        Name = 'barrel-observation-log-failure'
        Changes = @(,@('catch (Exception) { /* Observation must not interrupt native damage or collision. */ }',
            'catch (Exception) { throw; }'))
        Failure = 'test log failure'
    },
    @{
        Name = 'barrel-sweep-offset-sign'
        Changes = @(,@('new IntVector2(-offset.x, -offset.y)', 'new IntVector2(offset.x, offset.y)'))
        Failure = 'FAIL barrel sweep rejects prop on hypothetical north leg'
    },
    @{
        Name = 'barrel-sweep-north-gate'
        Changes = @(,@('&& FullRunBarrelNorthClear(data, room, barrel, turn, fire, grate)', '&& true'))
        Failure = 'FAIL barrel sweep rejects prop on hypothetical north leg'
    },
    @{
        Name = 'barrel-sweep-side-gate'
        Changes = @(,@('&& FullRunBarrelSegmentClear(barrel, from, turn, null)', '&& true'))
        Failure = 'FAIL barrel sweep rejects one pixel side obstruction'
    },
    @{
        Name = 'barrel-sweep-endpoints-only'
        Changes = @(,@('i <= steps; i++', 'i <= steps; i += steps'))
        Failure = 'FAIL barrel sweep rejects prop on hypothetical north leg'
    },
    @{
        Name = 'barrel-sweep-bounds-only'
        Changes = @(,@('if (!a.Overlaps(b, new IntVector2(-offset.x, -offset.y))) continue;', ''))
        Failure = 'FAIL barrel sweep uses pixels not only bounds'
    },
    @{
        Name = 'barrel-sweep-native-pair'
        Changes = @(,@('!a.CanCollideWith(b, true)', 'false'))
        Failure = 'FAIL barrel sweep respects native layer pair'
    },
    @{
        Name = 'barrel-sweep-kick-override'
        Changes = @(,@('barrel.AllowTopWallTraversal && b.CollisionLayer.ToString() == "EnemyBlocker"', 'false'))
        Failure = 'FAIL barrel sweep includes native kick layer override'
    },
    @{
        Name = 'barrel-sweep-grate-anywhere'
        Changes = @(,@('other == terminalGrate && Vector2.Distance(sample, to) <= .75f', 'other == terminalGrate'))
        Failure = 'FAIL barrel sweep rejects intermediate grate'
    },
    @{
        Name = 'barrel-sweep-unrelated-terminal'
        Changes = @(,@('other == terminalGrate && Vector2.Distance(sample, to) <= .75f', 'Vector2.Distance(sample, to) <= .75f'))
        Failure = 'FAIL barrel sweep rejects unrelated terminal body'
    },
    @{
        Name = 'barrel-sweep-solid-own'
        Changes = @(,@('if (!hasSolid) return false;', ''))
        Failure = 'FAIL barrel sweep requires solid own collider'
    },
    @{
        Name = 'barrel-sweep-initial-escape-disabled'
        Changes = @(,@('bool escaping = b.CollisionLayer.ToString() != "PlayerCollider"', 'bool escaping = false && b.CollisionLayer.ToString() != "PlayerCollider"'))
        Failure = 'FAIL barrel sweep permits native initial overlap escape'
    },
    @{
        Name = 'barrel-sweep-initial-player-collider'
        Changes = @(,@('b.CollisionLayer.ToString() != "PlayerCollider"', 'true'))
        Failure = 'FAIL barrel initial overlap never exempts player collider'
    },
    @{
        Name = 'barrel-sweep-initial-player-hitbox'
        Changes = @(,@('b.CollisionLayer.ToString() != "PlayerHitBox"', 'true'))
        Failure = 'FAIL barrel initial overlap never exempts player hitbox'
    },
    @{
        Name = 'barrel-sweep-initial-actual-origin'
        Changes = @(,@('new IntVector2(-begin.x, -begin.y)', 'new IntVector2(0, 0)'))
        Failure = 'FAIL barrel initial overlap uses hypothetical kick origin'
    },
    @{
        Name = 'barrel-sweep-initial-exemption-forever'
        Changes = @(,@('if (escaping)', 'if (escaping) continue; if (false)'))
        Failure = 'FAIL barrel overlap exemption ends at separation before reentry'
    },
    @{
        Name = 'barrel-turn-floor'
        Changes = @(,@('|| data[cell].type != CellType.FLOOR || data[cell].isOccupied',
            '|| data[cell].isOccupied'))
        Failure = 'FAIL barrel turn rejects horizontal pit'
    },
    @{
        Name = 'barrel-turn-occupied'
        Changes = @(,@('|| data[cell].type != CellType.FLOOR || data[cell].isOccupied',
            '|| data[cell].type != CellType.FLOOR'))
        Failure = 'FAIL barrel turn rejects occupied lane'
    },
    @{
        Name = 'barrel-turn-spacing'
        Changes = @(,@('Math.Abs(turn.x - from.x) < 2f', 'Math.Abs(turn.x - from.x) < 0f'))
        Failure = 'FAIL barrel turn rejects insufficient blocker spacing'
    },
    @{
        Name = 'barrel-turn-bound'
        Changes = @(,@('Math.Abs(turn.x - from.x) > 40f', 'Math.Abs(turn.x - from.x) > 400f'))
        Failure = 'FAIL barrel turn rejects unbounded sideways travel'
    },
    @{
        Name = 'barrel-blocker-edges'
        Changes = @(,@('turn.x + edge - ownEdge', 'turn.x'))
        Failure = 'FAIL barrel blocker uses asymmetric native edges'
    },
    @{
        Name = 'barrel-avoidance-reach'
        Changes = @(,@('float near = 0f, far = reach;', 'float near = 0f, far = 1000f;'))
        Failure = 'FAIL barrel avoidance respects action reach'
    },
    @{
        Name = 'barrel-avoidance-padding'
        Changes = @(,@('float padding = .75f;', 'float padding = 0f;'))
        Failure = 'FAIL barrel input includes body envelope'
    },
    @{
        Name = 'barrel-avoidance-spread'
        Changes = @(,@('Math.Abs(gun.DefaultModule.angleVariance)', '0f'))
        Failure = 'FAIL barrel avoidance includes firing spread but not roll spread'
    },
    @{
        Name = 'barrel-gun-selection'
        Changes = @(,@('combatPlayer.CurrentGun != fullRunBarrelCombatGun', 'false'))
        Failure = 'FAIL barrel requires selected starter instance'
    },
    @{
        Name = 'barrel-gun-muzzle'
        Changes = @(,@('Vector2.Distance(from, gun.barrelOffset.position)', '0f'))
        Failure = 'FAIL barrel muzzle offset envelope'
    },
    @{
        Name = 'barrel-gun-module-offset'
        Changes = @(,@('((Vector2)gun.DefaultModule.positionOffset).magnitude', '0f'))
        Failure = 'FAIL barrel module offset envelope'
    },
    @{
        Name = 'barrel-gun-angle-offset'
        Changes = @(,@('Math.Abs(gun.DefaultModule.angleFromAim)', '0f'))
        Failure = 'FAIL barrel native angle offset envelope'
    },
    @{
        Name = 'barrel-avoidance-world'
        Changes = @(,@('fullRunBarrelRouteData == null || GameManager.Instance.Dungeon.data != fullRunBarrelRouteData',
            'fullRunBarrelRouteData == null'))
        Failure = 'FAIL barrel avoidance ignores old world'
    },
    @{
        Name = 'barrel-avoidance-broken'
        Changes = @(,@('return minor != null && !minor.IsBroken;', 'return minor != null;'))
        Failure = 'FAIL barrel avoidance ignores broken barrel'
    },
    @{
        Name = 'barrel-stop-drift'
        Changes = @(,@('stableAt < 0f || Vector2.Distance(position, settled) > .05f', 'stableAt < 0f'))
        Failure = 'FAIL barrel turn zero replica velocity is not stop proof'
    },
    @{
        Name = 'barrel-stop-moving'
        Changes = @(,@('&& barrel.specRigidbody.Velocity.sqrMagnitude <= .01f;', ';'))
        Failure = 'FAIL barrel turn retains twenty second deadline'
    },
    @{
        Name = 'barrel-stop-world'
        Changes = @(,@('GameManager.Instance.Dungeon.data == data && FullRunIntactWaterBarrel(barrel)',
            'FullRunIntactWaterBarrel(barrel)'))
        Failure = 'FAIL barrel turn rejects replaced world'
    },
    @{
        Name = 'barrel-blocker-pixel-gap'
        Changes = @(,@('turn.x + edge - ownEdge + direction / 16f', 'turn.x + edge - ownEdge'))
        Failure = 'FAIL barrel blocker uses asymmetric native edges -1'
    },
    @{
        Name = 'barrel-blocker-primary-only'
        Changes = @(,@('foreach (PixelCollider barrelCollider in body.PixelColliders)',
            'foreach (PixelCollider barrelCollider in new PixelCollider[] { body.PrimaryPixelCollider })'))
        Failure = 'FAIL barrel stand uses all native collision pairs'
    },
    @{
        Name = 'barrel-blocker-first-pair'
        Changes = @(,@('!found || direction * candidate.x > direction * goal.x', '!found'))
        Failure = 'FAIL barrel stand uses all native collision pairs'
    },
    @{
        Name = 'barrel-blocker-west-extreme'
        Changes = @(,@('direction * candidate.x > direction * goal.x', 'candidate.x > goal.x'))
        Failure = 'FAIL barrel stand selects west leading pair'
    },
    @{
        Name = 'barrel-blocker-hitbox'
        Changes = @(,@('&& collider.CollisionLayer != CollisionLayer.PlayerHitBox', '&& true'))
        Failure = 'FAIL barrel stand uses all native collision pairs'
    },
    @{
        Name = 'barrel-blocker-barrel-disabled'
        Changes = @(,@('barrelCollider == null || !barrelCollider.Enabled || barrelCollider.IsTrigger', 'barrelCollider == null || barrelCollider.IsTrigger'))
        Failure = 'FAIL barrel stand filters barrel collider 0'
    },
    @{
        Name = 'barrel-blocker-barrel-trigger'
        Changes = @(,@('barrelCollider == null || !barrelCollider.Enabled || barrelCollider.IsTrigger', 'barrelCollider == null || !barrelCollider.Enabled'))
        Failure = 'FAIL barrel stand filters barrel collider 1'
    },
    @{
        Name = 'barrel-blocker-trigger'
        Changes = @(,@('collider == null || !collider.Enabled || collider.IsTrigger',
            'collider == null || !collider.Enabled'))
        Failure = 'FAIL barrel blocker rejects inadmissible collider 1'
    },
    @{
        Name = 'barrel-blocker-pair'
        Changes = @(,@('!barrelCollider.CanCollideWith(collider, false)', 'false'))
        Failure = 'FAIL barrel blocker rejects inadmissible collider 2'
    },
    @{
        Name = 'fireplace-observer-inactive'
        Changes = @(,@('GetComponentsInChildren<KickableObject>(true)', 'GetComponentsInChildren<KickableObject>(false)'))
        Failure = 'FAIL fireplace diagnostic includes inactive authored barrel before entry'
    },
    @{
        Name = 'fireplace-observer-position'
        Changes = @(,@('Vector2 p = body.UnitCenter, v = body.Velocity;', 'Vector2 p = Vector2.zero, v = body.Velocity;'))
        Failure = 'FAIL fireplace diagnostic preserves exact pose goop and separate route results'
    },
    @{
        Name = 'fireplace-observer-bound'
        Changes = @(,@('if (written >= 64)', 'if (written >= 640)'))
        Failure = 'FAIL fireplace diagnostic bounds details and reports omissions'
    },
    @{
        Name = 'empty-path-retry'
        Changes = @(,@('if (Time.realtimeSinceStartup >= combatRepathAt)',
            'if (Time.realtimeSinceStartup >= combatRepathAt || combatPathAt >= combatPath.Count)'))
        Failure = 'FAIL empty route cannot bypass one-second path retry interval'
    },
    @{
        Name = 'interaction-goal-obstacle'
        Changes = @(,@('== room && FullRunCellAllowed(cell)', '== room'))
        Failure = 'FAIL new corpse excludes previous interaction goal but preserves alternate'
    },
    @{
        Name = 'interaction-goal-nearest'
        Changes = @(,@('|| !FullRunNearestInteraction(room, target, combatPlayer, goal)', ''))
        Failure = 'FAIL interaction route retains strict native range'
    },
    @{
        Name = 'interaction-goal-room'
        Changes = @(,@('data.GetAbsoluteRoomFromPosition(cell) == room && FullRunCellAllowed(cell)', 'FullRunCellAllowed(cell)'))
        Failure = 'FAIL interaction route rejects a candidate in another room'
    },
    @{
        Name = 'interaction-reselect-admission'
        Changes = @(,@('if (!FullRunInteractionGoalAllowed(room, data, target, candidate)) continue;', ''))
        Failure = 'FAIL interaction reselection chooses reachable alternative and invalidates old path'
    },
    @{
        Name = 'interaction-reselect-path'
        Changes = @(,@($interactionReselect, $interactionReselect.Replace(
            'if (path != null && path.WillReachFinalGoal)', 'if (path != null)')))
        Failure = 'FAIL interaction reselection requires complete native route in both modes'
    },
    @{
        Name = 'interaction-reselect-deadline'
        Changes = @(,@('if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("FULLRUN interaction route");', ''))
        Failure = 'FAIL interaction reselection retains caller absolute deadline'
    },
    @{
        Name = 'interaction-reselect-recovery'
        Changes = @(,@('if (combatPlayer.IsInputOverridden || combatPlayer.IsFalling || combatPlayer.IsGhost)', 'if (false)'))
        Failure = 'FAIL interaction reselection waits for native recovery'
    },
    @{
        Name = 'ending-input-required'
        Changes = @(,@($rollControl, $rollControl.Replace('player.CurrentInputState == PlayerInputState.FoyerInputOnly', 'false')))
        Failure = 'FAIL ending foyer input permits native roll motion without combat input'
    },
    @{
        Name = 'ending-input-state'
        Changes = @(,@($rollControl, $rollControl.Replace('player.CurrentInputState == PlayerInputState.FoyerInputOnly', 'true')))
        Failure = 'FAIL ending roll does not bypass pit return input'
    },
    @{
        Name = 'ending-input-scope'
        Changes = @(,@($rollControl, $rollControl.Replace('&& GameManager.Instance.CurrentLevelOverrideState == GameManager.LevelOverrideState.END_TIMES', '')))
        Failure = 'FAIL ending input exception excludes foyer lobby'
    },
    @{
        Name = 'ending-input-cutscene'
        Changes = @(,@($rollControl, $rollControl.Replace('&& !GameManager.Instance.PreventPausing', '')))
        Failure = 'FAIL ending roll retains native cutscene prevention'
    },
    @{
        Name = 'roll-recovery-input'
        Changes = @(,@('player.CurrentInputState == PlayerInputState.AllInput && player.AcceptingNonMotionInput', 'player.AcceptingNonMotionInput'))
        Failure = 'FAIL cleared falling flag cannot bypass native recovery input state'
    },
    @{
        Name = 'roll-recovery-accepting'
        Changes = @(,@('&& player.AcceptingNonMotionInput', ''))
        Failure = 'FAIL native roll control respects cutscene input prevention'
    },
    @{
        Name = 'roll-recovery-previous'
        Changes = @(,@('&& !player.IsDodgeRolling', ''))
        Failure = 'FAIL native roll control waits for previous roll'
    },
    @{
        Name = 'roll-recovery-world'
        Changes = @(,@('&& GameManager.Instance.Dungeon.data == data', ''))
        Failure = 'FAIL native roll control retains world identity'
    },
    @{
        Name = 'roll-recovery-bypass'
        Changes = @(,@('if (!FullRunRollControlReady(combatPlayer, data))', 'if (false)'))
        Failure = 'FAIL roll approach waits for native recovery without moving or hiding animation'
    },
    @{
        Name = 'roll-planning-frame'
        Changes = @(,@($neutralYield, ''))
        Failure = 'FAIL roll approach leaves planning frame with neutral input'
    },
    @{
        Name = 'roll-recovery-deadline'
        Changes = @(,@('if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("FullRun walk to roll launch");', ''))
        Failure = 'FAIL roll recovery retains original absolute deadline'
    },
    @{
        Name = 'roll-origin-unapplied'
        Changes = @(,@('if (!FullRunSnapRollOrigin(from, combatPlayer.specRigidbody.HitboxPixelCollider, out from)) return null;', ''))
        Failure = 'FAIL ending refined launch points lie on the native hitbox lattice'
    },
    @{
        Name = 'roll-origin-offset'
        Changes = @(,@('Vector2 center = hitbox.UnitCenter;', 'Vector2 center = Vector2.zero;'))
        Failure = 'FAIL odd-width hitbox keeps half-pixel center offset'
    },
    @{
        Name = 'roll-origin-floor'
        Changes = @(,@('Math.Round(((double)proposed.x - center.x) * 16d)', 'Math.Floor(((double)proposed.x - center.x) * 16d)'))
        Failure = 'FAIL roll origin chooses closest native pixel'
    },
    @{
        Name = 'roll-origin-disabled'
        Changes = @(,@('if (hitbox == null || !hitbox.Enabled) return false;', 'if (hitbox == null) return false;'))
        Failure = 'FAIL roll origin rejects disabled hitbox'
    },
    @{
        Name = 'roll-walk-unthrottled'
        Changes = @(,@('if (now < fullRunRollWalkLogAt) return;', ''))
        Failure = 'FAIL roll walk observer is limited to one-second intervals'
    },
    @{
        Name = 'combat-diagnostic-unthrottled'
        Changes = @(,@('if (now < combatStateLogAt) return;', ''))
        Failure = 'FAIL combat diagnostic is limited to five-second intervals'
    },
    @{
        Name = 'combat-diagnostic-unbounded'
        Changes = @(,@('if (written >= 32)', 'if (written >= 320)'))
        Failure = 'FAIL combat diagnostic bounds detail and reports all omissions'
    },
    @{
        Name = 'combat-diagnostic-hides-dead'
        Changes = @(,@('if (actor == null) { nullActors++; continue; }',
            'if (actor == null || actor.healthHaver == null || actor.healthHaver.IsDead) { nullActors++; continue; }'))
        Failure = 'FAIL combat diagnostic includes rejected actor identity and pose flags'
    },
    @{
        Name = 'fireplace-active-only'
        Changes = @(,@('GetComponentsInChildren<FireplaceController>(true)', 'GetComponentsInChildren<FireplaceController>(false)'))
        Failure = 'FAIL fireplace discovery includes inactive current-room hierarchy'
    },
    @{
        Name = 'fireplace-other-room'
        Changes = @(,@('data.GetAbsoluteRoomFromPosition(cell) != candidateRoom', 'false'))
        Failure = 'FAIL fireplace discovery rejects wrong geometric room'
    },
    @{
        Name = 'fireplace-old-dungeon'
        Changes = @(,@('|| gm.Dungeon.data != data) return null;', ') return null;'))
        Failure = 'FAIL fireplace discovery rejects replaced dungeon'
    },
    @{
        Name = 'fireplace-ambiguous'
        Changes = @(,@('found != null && found != candidate', 'false'))
        Failure = 'FAIL ambiguous fireplaces cannot select arbitrary room'
    },
    @{
        Name = 'interaction-final-coarse'
        Changes = @(,@('? finalTolerance : .55f', '? .55f : .55f'))
        Failure = 'FAIL interaction final leg cannot stop in coarse arrival gap'
    },
    @{
        Name = 'interaction-all-waypoints-precise'
        Changes = @(,@('? finalTolerance : .55f', '? finalTolerance : finalTolerance'))
        Failure = 'FAIL interaction precision leaves intermediate waypoints coarse'
    },
    @{
        Name = 'interaction-incomplete-final'
        Changes = @(,@('index == path.Count - 1 && path[index] == goal', 'index == path.Count - 1'))
        Failure = 'FAIL incomplete path endpoint is not the requested final point'
    },
    @{
        Name = 'interaction-final-inclusive'
        Changes = @(,@('Vector2.Distance(here, path[index]) >= tolerance', 'Vector2.Distance(here, path[index]) > tolerance'))
        Failure = 'FAIL final path arrival retains strict tolerance boundary'
    },
    @{
        Name = 'abbey-not-selected'
        Changes = @(,@('bool abbey = route == "Abbey";', 'bool abbey = false;'))
        Failure = 'FAIL route preserves five main chapters and seven Abbey worlds'
    },
    @{
        Name = 'abbey-scene-order'
        Changes = @(,@('new FullRunStage(4, 2, "tt_cathedral", "elevator")', 'new FullRunStage(4, 2, "tt5", "elevator")'))
        Failure = 'FAIL Abbey stage identity 4'
    },
    @{
        Name = 'abbey-chapter-is-world'
        Changes = @(,@('new FullRunStage(4, 2, "tt_cathedral", "elevator")', 'new FullRunStage(4, 4, "tt_cathedral", "elevator")'))
        Failure = 'FAIL Abbey stage identity 4'
    },
    @{
        Name = 'abbey-mine-world'
        Changes = @(,@('new FullRunStage(stages.Count + 1, 3, "tt_mines", "elevator")', 'new FullRunStage(3, 3, "tt_mines", "elevator")'))
        Failure = 'FAIL Abbey stage identity 5'
    },
    @{
        Name = 'abbey-sewer-departure'
        Changes = @(,@('abbey ? "sewer" : "elevator"', '"elevator"'))
        Failure = 'FAIL Abbey stage identity 1'
    },
    @{
        Name = 'abbey-altar-departure'
        Changes = @(,@('abbey ? "abbey" : "elevator"', '"elevator"'))
        Failure = 'FAIL Abbey stage identity 3'
    },
    @{
        Name = 'route-ending-lost'
        Changes = @(,@('route == "BossRush" ? "bossrush-victory" : "ending"', 'route == "BossRush" ? "bossrush-victory" : "elevator"'))
        Failure = 'FAIL mainline stage identity 5'
    },
    @{
        Name = 'route-unknown-accepted'
        Changes = @(,@('if (route != "Mainline" && route != "Abbey" && route != "BossRush")', 'if (false)'))
        Failure = 'FAIL unknown route rejected null'
    },
    @{
        Name = 'route-missing-accepted'
        Changes = @(,@('if (!fullRunStageStatus.TryGetValue(stage.world, out status)) status = "UNCOVERED";',
            'if (!fullRunStageStatus.TryGetValue(stage.world, out status)) status = "PASS";'))
        Failure = 'FAIL missing mainline stages cannot pass'
    },
    @{
        Name = 'route-pending-accepted'
        Changes = @(,@('fullRunStageStatus[stage.world] = status = "FAIL";', 'fullRunStageStatus[stage.world] = status = "PASS";'))
        Failure = 'FAIL interrupted seventh world fails rather than completing Abbey'
    },
    @{
        Name = 'boss-revisit-unobserved'
        Changes = @(,@('previouslyCleared && !encounteredEnemy', '!encounteredEnemy'))
        Failure = 'FAIL boss revisit evidence truth table 0'
    },
    @{
        Name = 'boss-revisit-new-enemy'
        Changes = @(,@('previouslyCleared && !encounteredEnemy', 'previouslyCleared'))
        Failure = 'FAIL boss revisit evidence truth table 6'
    },
    @{
        Name = 'abbey-old-king-not-required'
        Changes = @(,@('stages[exit.floor - 1].scene == "tt_cathedral"', 'false'))
        Failure = 'FAIL Abbey egress cannot pass without Old King'
    },
    @{
        Name = 'abbey-five-world-gate'
        Changes = @(,@('expectedFloors == stages.Length && ', ''))
        Failure = 'FAIL Abbey egress cannot use the five-world completion gate'
    },
    @{
        Name = 'fireplace-grate'
        Changes = @(,@('&& fireplace.GrateRigidbody != null && !fireplace.GrateRigidbody.enabled', ''))
        Failure = 'FAIL fireplace fire hidden but grate solid cannot pass'
    },
    @{
        Name = 'fireplace-occupied'
        Changes = @(,@('|| (value.isOccupied && !value.IsFireplaceCell)', ''))
        Failure = 'FAIL fireplace rejects occupied candidate'
    },
    @{
        Name = 'fireplace-room'
        Changes = @(,@('|| data.GetAbsoluteRoomFromPosition(cell) != room', ''))
        Failure = 'FAIL fireplace candidate cannot cross room identity'
    },
    @{
        Name = 'interaction-nearest'
        Changes = @(,@('&& room.GetNearestInteractable(point, 1f, player) == target', ''))
        Failure = 'FAIL interaction remains blocked by competing nearest at current position'
    },
    @{
        Name = 'interaction-candidate-point'
        Changes = @(,@('room.GetNearestInteractable(point, 1f, player)', 'room.GetNearestInteractable(player.CenterPosition, 1f, player)'))
        Failure = 'FAIL candidate evaluates native nearest at proposed point instead of current position'
    },
    @{
        Name = 'interaction-body'
        Changes = @(,@('|| !FullRunPositionInRoom(player, expected, room)', ''))
        Failure = 'FAIL interaction rejects body outside native room'
    },
    @{
        Name = 'interaction-distance'
        Changes = @(,@('distance < 1f', 'distance <= 1f'))
        Failure = 'FAIL interaction strict one-unit boundary'
    },
    @{
        Name = 'fireplace-coverage'
        Changes = @(,@('complete &= status == "PASS";', ''))
        Failure = 'FAIL missing fireplace coverage is not completion'
    },
    @{
        Name = 'fireplace-interrupted'
        Changes = @(,@('                status = "FAIL";', '                status = "PASS";'))
        Failure = 'FAIL interrupted fireplace stage must fail'
    },
    @{
        Name = 'egress-body-disagrees'
        Changes = @(,@('&& FullRunPositionInRoom(player, actualData, target)', ''))
        Failure = 'FAIL egress rejects a body still inside the boss room'
    },
    @{
        Name = 'egress-native-room-disagrees'
        Changes = @(,@('player.CurrentRoom == target && ', ''))
        Failure = 'FAIL egress rejects stale CurrentRoom despite body arrival'
    },
    @{
        Name = 'egress-new-dungeon'
        Changes = @(,@('&& expectedData == actualData', ''))
        Failure = 'FAIL egress rejects a different native dungeon'
    },
    @{
        Name = 'egress-new-floor'
        Changes = @(,@('&& expectedFloor == actualFloor', ''))
        Failure = 'FAIL egress rejects a changed network floor'
    },
    @{
        Name = 'egress-unconnected-room'
        Changes = @(,@('&& source.connectedRooms.Contains(target)', ''))
        Failure = 'FAIL egress requires a native adjacent connection'
    },
    @{
        Name = 'egress-out-of-bounds'
        Changes = @(,@('data.CheckInBoundsAndValid(cell.x, cell.y) && data.GetAbsoluteRoomFromPosition(cell) == room',
            'data.GetAbsoluteRoomFromPosition(cell) == room'))
        Failure = 'FAIL egress rejects nearest-room fallback outside map'
    },
    @{
        Name = 'egress-pending-misreported'
        Changes = @(,@('exit.status = "FAIL";', 'exit.status = "PASS";'))
        Failure = 'FAIL interrupted egress records failure'
    },
    @{
        Name = 'egress-observer-after-finish'
        Changes = @(,@('fullRunBossExit = null;', ''))
        Failure = 'FAIL finalization stops egress observation before log shutdown'
    },
    @{
        Name = 'egress-incomplete-coverage'
        Changes = @(,@('return complete && passed.Count == expectedFloors;', 'return true;'))
        Failure = 'FAIL no observed boss exits cannot pass full-run evidence'
    },
    @{
        Name = 'ending-walk-premature-distance'
        Changes = @(,@('combatPlayer.CurrentRoom.GetNearestInteractable(combatPlayer.CenterPosition, 1f, combatPlayer) != ark', 'ark.GetDistanceToPoint(combatPlayer.CenterPosition) > 1.3f'))
        Failure = 'FAIL ending walk continues outside native interaction range at distance 1.2'
    },
    @{
        Name = 'stair-pixel-mask-ignored'
        Changes = @(,@('if (collider.ContainsPixel(new IntVector2(x, y))', 'if (true'))
        Failure = 'FAIL stair polygon leaves both lateral approaches and side passages open'
    },
    @{
        Name = 'ending-walk-observer-missing'
        Changes = @(,@('observedBody.OnCollision += ObserveFullRunObstacle;', ''))
        Failure = 'FAIL ending walk observes new body before route selection'
    },
    @{
        Name = 'ending-walk-observer-leaked'
        Changes = @(,@('if (observedBody != null) observedBody.OnCollision -= ObserveFullRunObstacle;', ''))
        Failure = 'FAIL ending arrival restores preexisting native collision listeners'
    },
    @{
        Name = 'ending-walk-cleanup-wrong-body'
        Changes = @(,@('if (observedBody != null) observedBody.OnCollision -= ObserveFullRunObstacle;', 'if (combatPlayer.specRigidbody != null) combatPlayer.specRigidbody.OnCollision -= ObserveFullRunObstacle;'))
        Failure = 'FAIL cancelled ending walk detaches from captured body after replacement'
    },
    @{
        Name = 'ending-walk-deadline-ignored'
        Changes = @(,@('if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Full-run walk to final chest");', ''))
        Failure = 'FAIL ending walk keeps original deadline and removes observer on timeout'
    },
    @{
        Name = 'solid-body-envelope-bypassed'
        Changes = @(,@('if (fullRunEndingEntered && !FullRunSolidBodyRollClear(from, to, carryDown, carryUp, duration)) return false;', ''))
        Failure = 'FAIL native solid obstacle gate is wired into candidate admission'
    },
    @{
        Name = 'solid-body-player-origin'
        Changes = @(,@('if (FullRunPlatformEnvelopeClear(from, to, min, max,', 'if (FullRunPlatformEnvelopeClear(combatPlayer.CenterPosition, combatPlayer.CenterPosition + (to - from), min, max,'))
        Failure = 'FAIL solid-body query uses candidate launch not current player origin'
    },
    @{
        Name = 'solid-body-secondary-collider-skipped'
        Changes = @(,@('foreach (PixelCollider mine in player.PixelColliders)', 'foreach (PixelCollider mine in new PixelCollider[] { player.PrimaryPixelCollider })'))
        Failure = 'FAIL solid-body sweep includes eligible secondary player collider'
    },
    @{
        Name = 'solid-body-mask-ignored'
        Changes = @(,@('|| !mine.CanCollideWith(other, true)', '|| false'))
        Failure = 'FAIL collision-layer nonparticipants do not reject a roll'
    },
    @{
        Name = 'predodge-duration-instead-of-enabled'
        Changes = @(,@('|| combatPlayer.rollStats.hasPreDodgeDelay',
            '|| combatPlayer.rollStats.preDodgeDelay != 0f'))
        Failure = 'FAIL disabled pre-roll delay ignores stored duration'
    },
    @{
        Name = 'predodge-enabled-ignored'
        Changes = @(,@('|| combatPlayer.rollStats.hasPreDodgeDelay', '|| false'))
        Failure = 'FAIL pre-roll delay is not omitted from forecast'
    },
    @{
        Name = 'launch-selection-ignores-envelope'
        Changes = @(,@('if (FullRunRollPlatformsClear(option.from, option.to))', 'if (true)'))
        Failure = 'FAIL roll selection skips unsafe nearest candidate for safe exact alternative'
    },
    @{
        Name = 'launch-selection-ignores-native-path'
        Changes = @(,@("if (path != null && path.WillReachFinalGoal)`n                {`n                    reachable = true;",
            "if (true)`n                {`n                    reachable = true;"))
        Failure = 'FAIL safe envelope cannot replace native walking reachability'
    },
    @{
        Name = 'launch-selection-ignores-deadline'
        Changes = @(,@("if (Time.realtimeSinceStartup > deadline)`n                {`n                    foreach (KeyValuePair<string, int> rejected in rejections)",
            "if (false)`n                {`n                    foreach (KeyValuePair<string, int> rejected in rejections)"))
        Failure = 'FAIL roll candidate selection retains original deadline even when a safe edge exists'
    },
    @{
        Name = 'grounded-support-still-whole-cell'
        Changes = @(,@('? !FullRunGroundedRollSupported(data, from + direction * airDistance, direction)',
            '? FullRunRegionAt(from + direction * airDistance) != destination'))
        Failure = 'FAIL ending exact candidate accepts native pixel support before whole-cell entry'
    },
    @{
        Name = 'grounded-support-bounds-only'
        Changes = @(,@('if (!collider.ContainsPixel(new IntVector2(pixel.x, pixel.y - shift)))',
            'if (pixel.x / 16f < collider.UnitBottomLeft.x || pixel.x / 16f > collider.UnitTopRight.x || (pixel.y - shift) / 16f < collider.UnitBottomLeft.y || (pixel.y - shift) / 16f > collider.UnitTopRight.y)'))
        Failure = 'FAIL grounded support reads the actual pixel mask instead of its bounds'
    },
    @{
        Name = 'grounded-support-offset-ignored'
        Changes = @(,@(' - combatPlayer.CenterPosition + midpoint', ' + midpoint'))
        Failure = 'FAIL grounded roll can reach native pixel support before its center enters a walkable cell'
    },
    @{
        Name = 'grounded-support-bob-extrema-only'
        Changes = @(,@('if (!collider.ContainsPixel(new IntVector2(pixel.x, pixel.y - shift)))',
            'if ((shift == low || shift == high) && !collider.ContainsPixel(new IntVector2(pixel.x, pixel.y - shift)))'))
        Failure = 'FAIL pixel support checks every bob phase including intermediate mask holes'
    },
    @{
        Name = 'stream-selection-path-bypassed'
        Changes = @(,@('if (path == null || !path.WillReachFinalGoal) return false;', ''))
        Failure = 'FAIL streamed selection cannot bypass native path rejection'
    },
    @{
        Name = 'stream-selection-envelope-bypassed'
        Changes = @(,@('if (!FullRunRollPlatformsClear(option.from, option.to)) return false;', ''))
        Failure = 'FAIL streamed selection still satisfies dynamic envelope'
    },
    @{
        Name = 'refinement-stream-still-capped'
        Changes = @(,@('if (acceptCandidate == null)', 'if (true)'))
        Failure = 'FAIL on-demand refinement searches beyond sixteen cached candidates'
    },
    @{
        Name = 'refinement-unknown-room'
        Changes = @(,@('Check(room != null, "FULLRUN ending refinement has native room");', ''))
        Failure = 'FAIL ending refinement rejects unknown native room'
    },
    @{
        Name = 'refinement-unrelated-destination'
        Changes = @(,@('if (data.GetAbsoluteRoomFromPosition(new IntVector2(x, y)) != room) continue;', ''))
        Failure = 'FAIL ending refinement excludes unrelated rooms before candidate search'
    },
    @{
        Name = 'refinement-unrelated-launch'
        Changes = @(,@('if (data.GetAbsoluteRoomFromPosition(from.ToIntVector2(VectorConversions.Floor)) != room)',
            'if (false)'))
        Failure = 'FAIL ending refinement rejects launch from another native room'
    },
    @{
        Name = 'refinement-outside-ending'
        Changes = @(,@('if (!fullRunEndingEntered) yield break;', ''))
        Failure = 'FAIL ordinary floor does not run ending refinement'
    },
    @{
        Name = 'refinement-deadline-ignored'
        Changes = @(,@('throw new TimeoutException("FullRun ending roll refinement");', '{}'))
        Failure = 'FAIL ending refinement retains caller deadline'
    },
    @{
        Name = 'refinement-position-grid-removed'
        Changes = @(@('px = 2; px <= 14; px += 2', 'px = 8; px <= 8; px += 2'),
            @('py = 2; py <= 14; py += 2', 'py = 8; py <= 8; py += 2'))
        Failure = 'FAIL ending refinement retains legal subcell landing candidates'
    },
    @{
        Name = 'refinement-shared-candidates-skipped'
        Changes = @(,@([regex]::Match($body,
            'FullRunRollCandidate\(data, from, direction, distance,\s*airDistance, Mathf.CeilToInt\(distance \* 16f\)\)').Value,
            'null'))
        Failure = 'FAIL native circle bob receives full-distance roll from starting platform'
    },
    @{
        Name = 'refinement-duplicates-retained'
        Changes = @(,@('if (duplicate) continue;', ''))
        Failure = 'FAIL ending refinement rejects duplicate before region pair is full'
    },
    @{
        Name = 'bob-treated-as-static'
        Changes = @(,@('DFGentleBob bob = body.GetComponent<DFGentleBob>();', 'DFGentleBob bob = null;'))
        Failure = 'FAIL zero-velocity bob edge is not stable walking support'
    },
    @{
        Name = 'bob-extrema-only'
        Changes = @(,@('if (!collider.ContainsPixel(new IntVector2(px, py - offset)))',
            'if ((offset == low || offset == high) && !collider.ContainsPixel(new IntVector2(px, py - offset)))'))
        Failure = 'FAIL bob support checks intermediate pixel masks not only extrema'
    },
    @{
        Name = 'bob-body-owner-ignored'
        Changes = @(,@('|| !ReferenceEquals(Member<SpeculativeRigidbody>(bob, "m_rigidbody"), body)', ''))
        Failure = 'FAIL uninitialized bob cannot certify support'
    },
    @{
        Name = 'bob-ui-branch-ignored'
        Changes = @(,@('|| Member<object>(bob, "m_control") != null', ''))
        Failure = 'FAIL UI bob is not a rigidbody movement model'
    },
    @{
        Name = 'bob-horizontal-drift-ignored'
        Changes = @(,@('|| body.Velocity.x != 0f', ''))
        Failure = 'FAIL horizontal drift is outside native vertical bob model'
    },
    @{
        Name = 'bob-roll-carry-ignored'
        Changes = @(@('if (!FullRunBobCarryPixels(body, bob, duration, out down, out up)) return false;', 'down = up = 0;'),
            @('if (carriers.Count != 0)', 'if (false)'))
        Failure = 'FAIL zero-velocity bob cannot bypass roll carry guard'
    },
    @{
        Name = 'carry-endpoints-only'
        Changes = @(,@('turn < end;', 'false;'))
        Failure = 'FAIL bob carry includes both directions even when endpoints match'
    },
    @{
        Name = 'carry-pending-target-ignored'
        Changes = @(,@('positive += Math.Max(0f, target - current);', ''))
        Failure = 'FAIL bob carry includes current unconsumed native target movement'
    },
    @{
        Name = 'carry-random-phase-accepted'
        Changes = @(,@('|| phase <= 0f', ''))
        Failure = 'FAIL randomizing native phase cannot forecast carry'
    },
    @{
        Name = 'carry-horizon-unknown'
        Changes = @(,@('|| duration > 4f', ''))
        Failure = 'FAIL invalid carry horizons are rejected'
    },
    @{
        Name = 'carry-landing-budget-increased'
        Changes = @(,@('down > 8 || up > 8', 'down > 32 || up > 32'))
        Failure = 'FAIL carry forecast cannot exceed unchanged native landing tolerance'
    },
    @{
        Name = 'carry-displacement-ignored'
        Changes = @(,@('new Vector2(0f, shift / 16f)', 'Vector2.zero'))
        Failure = 'FAIL carry swept path checks displaced wall shoulder'
    },
    @{
        Name = 'carry-path-gate-removed'
        Changes = @(,@('|| !FullRunCarriedRollPathClear(from, to, carryDown, carryUp)', ''))
        Failure = 'FAIL carry approval requires current native support topology'
    },
    @{
        Name = 'carry-pending-player-ignored'
        Changes = @(,@('combatPlayer.specRigidbody.ImpartedPixelsToMove != IntVector2.Zero', 'false'))
        Failure = 'FAIL unconsumed player carry cannot enter a new forecast'
    },
    @{
        Name = 'carry-blink-accepted'
        Changes = @(,@('|| combatPlayer.DodgeRollIsBlink', ''))
        Failure = 'FAIL blink is not a native carried roll trajectory'
    },
    @{
        Name = 'carry-fixed-point-skipped'
        Changes = @(,@('} while (changed);', '} while (false);'))
        Failure = 'FAIL carry expansion discovers a previously separated unknown-clock platform'
    },
    @{
        Name = 'bob-phase-offset-reversed'
        Changes = @(,@('- delta.y * 16f', '+ delta.y * 16f'))
        Failure = 'FAIL native pixel support is invariant at every quantized bob phase'
    },
    @{
        Name = 'bob-offset-rounded-inward'
        Changes = @(,@('Mathf.FloorToInt(-bob.downPixels - delta.y * 16f)',
            'Mathf.CeilToInt(-bob.downPixels - delta.y * 16f)'))
        Failure = 'FAIL bob displacement bounds round outward'
    },
    @{
        Name = 'bob-additional-path-ignored'
        Changes = @(,@('if (pathDriven || bob.GetType()', 'if (bob.GetType()'))
        Failure = 'FAIL bob cannot hide additional native path motion'
    },
    @{
        Name = 'ending-hole-walk-bypassed'
        Changes = @(,@('if (!FullRunEndingCellAllowed(cell)) return false;', 'if (false) return false;'))
        Failure = 'FAIL active native hole blocks walking center'
    },
    @{
        Name = 'ending-hole-roll-bypassed'
        Changes = @(,@('            if (!FullRunEndingCellAllowed(cell)) return false;', ''))
        Failure = 'FAIL native hole also blocks airborne roll path'
    },
    @{
        Name = 'ending-hole-center-only'
        Changes = @(,@('Math.Max(cell.x, Math.Min(cell.x + 1f, hazard.center.x))', 'cell.x + .5f'))
        Failure = 'FAIL hole guard tests whole cell not only center'
    },
    @{
        Name = 'ending-hole-target-ignored'
        Changes = @(,@('ReferenceEquals(callback.Target, zone)', 'true'))
        Failure = 'FAIL native callback requires exact target and method'
    },
    @{
        Name = 'ending-hole-active-ignored'
        Changes = @(,@('&& Member<bool>(zone, "m_holeIsActive")', ''))
        Failure = 'FAIL spent frame handler is not treated as active hole'
    },
    @{
        Name = 'ending-hole-player-offset-ignored'
        Changes = @(,@('collider.UnitTopRight - low + new Vector2(.1f, .1f)', 'collider.UnitTopRight + new Vector2(.1f, .1f)'))
        Failure = 'FAIL first-entry avoidance retains offset native player footprint'
    },
    @{
        Name = 'ending-hole-snapshot-retained'
        Changes = @(,@('fullRunEndingHazards.Clear();', ''))
        Failure = 'FAIL repeated native hazard scan replaces snapshot'
    },
    @{
        Name = 'platform-mask-bypassed'
        Changes = @(,@('&& FullRunPlatformCellPixels(collider, x, y)', ''))
        Failure = 'FAIL platform mask rejects unsupported corner despite full bounds'
    },
    @{
        Name = 'platform-mask-corners-only'
        Changes = @(,@('if (!collider.ContainsPixel(new IntVector2(px, py)))',
            'if ((px == x * 16 || px == (x + 1) * 16 - 1) && (py == y * 16 || py == (y + 1) * 16 - 1) && !collider.ContainsPixel(new IntVector2(px, py)))'))
        Failure = 'FAIL platform mask rejects an interior hole despite supported corners'
    },
    @{
        Name = 'platform-mask-misses-last-pixel'
        Changes = @(,@('py < (y + 1) * 16', 'py < (y + 1) * 16 - 1'))
        Failure = 'FAIL platform mask checks the last native pixel'
    },
    @{
        Name = 'eight-heading-roll-only'
        Changes = @(,@('foreach (Vector2 direction in rollDirections)',
            'foreach (Vector2 direction in new List<Vector2>(rollDirections).GetRange(0, 8))'))
        Failure = 'FAIL ending third platform reaches fourth with native clearance'
    },
    @{
        Name = 'cardinal-roll-only'
        Changes = @(,@('foreach (Vector2 direction in rollDirections)',
            'foreach (Vector2 direction in new Vector2[] { new Vector2(1f, 0f), new Vector2(-1f, 0f), new Vector2(0f, 1f), new Vector2(0f, -1f) })'))
        Failure = 'FAIL ending offset platform has a native-distance diagonal link'
    },
    @{
        Name = 'diagonal-distance-inflated'
        Changes = @(,@('new Vector2(-1f, 1f).normalized', 'new Vector2(-1f, 1f)'))
        Failure = 'FAIL diagonal direction cannot extend native roll distance'
    },
    @{
        Name = 'roll-wall-shoulder-ignored'
        Changes = @(,@('int offset = -1; offset <= 1', 'int offset = 0; offset <= 0'))
        Failure = 'FAIL diagonal cross-section cannot clip a wall shoulder'
    },
    @{
        Name = 'roll-postflight-support-ignored'
        Changes = @(,@('groundedRegion != 0 && FullRunRegionAt(sample) != groundedRegion', 'false'))
        Failure = 'FAIL diagonal cross-section requires support after native flight'
    },
    @{
        Name = 'roll-cross-section-not-used'
        Changes = @(,@('!FullRunRollSectionClear(data, point, side, groundedRegion)', 'false'))
        Failure = 'FAIL roll cross-section rejects a wall between unsupported pit cells'
    },
    @{
        Name = 'diagonal-landing-margin-ignored'
        Changes = @(,@('fraction.x < 0.1f || fraction.x > 0.9f || fraction.y < 0.1f || fraction.y > 0.9f', 'false'))
        Failure = 'FAIL diagonal landing retains both axis margins'
    },
    @{
        Name = 'ending-uses-forge-topology'
        Changes = @(,@('fullRunRegions = null; fullRunRollEdges.Clear();', ''))
        Failure = 'FAIL ending clears Forge navigation caches'
    },
    @{
        Name = 'ending-unsupported-interaction'
        Changes = @(,@('!FullRunWalkable(data, x, y) || data[x, y].isOccupied', '!data.CheckInBoundsAndValid(x, y) || data[x, y].isOccupied'))
        Failure = 'FAIL ending candidates reject unsupported pits'
    },
    @{
        Name = 'ending-occupied-interaction'
        Changes = @(,@(' || data[x, y].isOccupied || data.isTopWall(x, y)', ' || data.isTopWall(x, y)'))
        Failure = 'FAIL ending candidates reject occupied chest cell'
    },
    @{
        Name = 'ending-other-room'
        Changes = @(,@('|| data.GetAbsoluteRoomFromPosition(new IntVector2(x, y)) != room', ''))
        Failure = 'FAIL ending candidates retain native room identity'
    },
    @{
        Name = 'ending-too-far-to-interact'
        Changes = @(,@('ark.GetDistanceToPoint(point) <= 1f', 'true'))
        Failure = 'FAIL ending candidates retain native interaction distance margin'
    },
    @{
        Name = 'ending-without-native-navigation'
        Changes = @(,@('yield return SelectFullRunWalkCandidate(candidates, room, deadline);',
            'if (!fullRunEndingEntered) yield return SelectFullRunWalkCandidate(candidates, room, deadline);'))
        Failure = 'FAIL ending disconnected chest delegates to existing pit planner'
    },
    @{
        Name = 'island-combat-goal-allowed'
        Changes = @(,@('if (reachable != null && !reachable[cell.x, cell.y]) continue;', ''))
        Failure = 'FAIL combat goal stays on connected ground before shooting at island'
    },
    @{
        Name = 'goal-cache-survives-new-region'
        Changes = @(,@(' || !fullRunGoalReachable[start.x, start.y]', ''))
        Failure = 'FAIL combat goal cache follows a new native landing region'
    },
    @{
        Name = 'goal-filter-crosses-room-boundary'
        Changes = @(,@(' && combatPlayer.CurrentRoom == room', ''))
        Failure = 'FAIL cross-room goal retains original selection and pit planner'
    },
    @{
        Name = 'no-connected-goal-uses-room-centre'
        Changes = @(,@('if (reachable != null) best = combatPlayer.CenterPosition;', ''))
        Failure = 'FAIL no eligible connected goal keeps current native position'
    },
    @{
        Name = 'disconnected-candidate-not-pruned'
        Changes = @(,@('reachable != null && (!data.CheckInBoundsAndValid(cell.x, cell.y) || !reachable[cell.x, cell.y])', 'false'))
        Failure = 'FAIL disconnected candidates reach roll planning without native queries'
    },
    @{
        Name = 'connected-candidate-not-native-checked'
        Changes = @(,@('reachable != null && (!data.CheckInBoundsAndValid(cell.x, cell.y) || !reachable[cell.x, cell.y])',
            'reachable != null'))
        Failure = 'FAIL connected candidate still requires native query'
    },
    @{
        Name = 'unsupported-start-filtered'
        Changes = @(,@('if (!FullRunWalkable(data, start.x, start.y)) return null;',
            'if (!FullRunWalkable(data, start.x, start.y)) return new bool[data.Width, data.Height];'))
        Failure = 'FAIL unknown start retains native fallback'
    },
    @{
        Name = 'native-path-bound-ignored'
        Changes = @(,@('&& FullRunTrapPathBounds(body, mover, out pathMin, out pathMax)', '&& false'))
        Failure = 'FAIL horizontal native trap path cannot approach an adjacent row'
    },
    @{
        Name = 'future-corner-ignored'
        Changes = @(,@('i < mover.Path.nodes.Count; i++', 'i < 2; i++'))
        Failure = 'FAIL future path corner retains perpendicular trap motion'
    },
    @{
        Name = 'native-path-target-ignored'
        Changes = @(,@('PhysicsEngine.PixelToUnit(body.PathTarget)', 'origin'))
        Failure = 'FAIL current native target outside serialized path is included'
    },
    @{
        Name = 'alternate-path-ignored'
        Changes = @(,@('mover.IsUsingAlternateTargets || ', ''))
        Failure = 'FAIL alternate path falls back to broad motion bound'
    },
    @{
        Name = 'free-trap-motion-clipped'
        Changes = @(,@('|| (!body.PathMode && body.Velocity.sqrMagnitude != 0f)', ''))
        Failure = 'FAIL free trap velocity cannot be clipped to an inactive path'
    },
    @{
        Name = 'damaging-trap-ignored'
        Changes = @(,@('|| trap.damage <= 0f', '|| trap.damage >= 0f'))
        Failure = 'FAIL stationary damaging trap blocks roll corridor'
    },
    @{
        Name = 'paused-trap-speed-ignored'
        Changes = @(,@('if (mover != null) speed = Math.Max(speed, mover.AbsPathSpeed);', ''))
        Failure = 'FAIL paused path trap retains resume speed bound'
    },
    @{
        Name = 'player-trap-extent-ignored'
        Changes = @(,@('Math.Max(playerMax.y, max.y)', 'playerMax.y'))
        Failure = 'FAIL additional player collider participates in trap clearance'
    },
    @{
        Name = 'stationary-bridge-blocked'
        Changes = @(,@('if (!body.PathMode && mover == null && body.Velocity.sqrMagnitude == 0f) continue;', ''))
        Failure = 'FAIL stationary undriven bridge cannot impart roll movement'
    },
    @{
        Name = 'path-body-carrier-ignored'
        Changes = @(,@('if (!body.PathMode && mover == null && body.Velocity.sqrMagnitude == 0f) continue;',
            'if (mover == null && body.Velocity.sqrMagnitude == 0f) continue;'))
        Failure = 'FAIL native path speed blocks launch'
    },
    @{
        Name = 'paused-mover-carrier-ignored'
        Changes = @(,@('if (!body.PathMode && mover == null && body.Velocity.sqrMagnitude == 0f) continue;',
            'if (!body.PathMode && body.Velocity.sqrMagnitude == 0f) continue;'))
        Failure = 'FAIL paused platform retains resume speed bound'
    },
    @{
        Name = 'moving-carrier-ignored'
        Changes = @(,@('if (!body.PathMode && mover == null && body.Velocity.sqrMagnitude == 0f) continue;',
            'if (!body.PathMode && mover == null) continue;'))
        Failure = 'FAIL observed platform velocity blocks launch'
    },
    @{
        Name = 'moving-support-cached'
        Changes = @(,@('            if (body.Velocity.sqrMagnitude != 0f) continue;', ''))
        Failure = 'FAIL moving platform is not stable walking support'
    },
    @{
        Name = 'path-support-cached'
        Changes = @(,@('if (body.PathMode || body.GetComponent<PathMover>() != null) continue;',
            'if (body.GetComponent<PathMover>() != null) continue;'))
        Failure = 'FAIL path-driven platform is not stable walking support'
    },
    @{
        Name = 'paused-support-cached'
        Changes = @(,@('if (body.PathMode || body.GetComponent<PathMover>() != null) continue;',
            'if (body.PathMode) continue;'))
        Failure = 'FAIL inactive path mover is not stable walking support'
    },
    @{
        Name = 'weak-point-ignored'
        Changes = @(,@('aim = collider.UnitCenter;', 'aim = target.specRigidbody.UnitCenter;'))
        Failure = 'FAIL restricted target aims at nearest allowed weak point'
    },
    @{
        Name = 'disabled-weak-point-selected'
        Method = 'FullRunAimPoint'
        Changes = @(,@('collider == null || !collider.Enabled', 'collider == null'))
        Failure = 'FAIL disabled weak point is not selected'
    },
    @{
        Name = 'bridge-body-readiness-ignored'
        Changes = @(,@('killed && body != null && body.enabled && body.gameObject.activeInHierarchy', 'killed && body != null && body.gameObject.activeInHierarchy'))
        Failure = 'FAIL killed flag before bridge extension is not ready'
    },
    @{
        Name = 'inclusive-platform-max'
        Changes = @(,@('collider.UnitTopRight + new Vector2(1f / 16f, 1f / 16f)', 'collider.UnitTopRight'))
        Failure = 'FAIL active platform supports a complete cell'
    },
    @{
        Name = 'paused-platform-speed-ignored'
        Changes = @(,@('if (mover != null) speed = Mathf.Max(speed, mover.AbsPathSpeed);', ''))
        Failure = 'FAIL paused platform retains resume speed bound'
    },
    @{
        Name = 'platform-motion-ignored'
        Changes = @(,@('speed * duration + 0.15f', '0.15f'))
        Failure = 'FAIL approaching platform blocks roll envelope'
    },
    @{
        Name = 'floor-only-query'
        Changes = @(,@('CellTypes.FLOOR | CellTypes.PIT', 'CellTypes.FLOOR'))
        Failure = 'FAIL native query considers supported pit cells'
    },
    @{
        Name = 'unsupported-pit-query'
        Changes = @(,@('FullRunWalkable(GameManager.Instance.Dungeon.data, cell.x, cell.y)', 'true'))
        Failure = 'FAIL native query validator rejects unsupported pit'
    },
    @{
        Name = 'fixed-clearance'
        Changes = @(
            @('obstacleMin - playerMax - new Vector2(.1f, .1f)', 'obstacleMin - new Vector2(.6f, .6f)'),
            @('obstacleMax - playerMin + new Vector2(.1f, .1f)', 'obstacleMax + new Vector2(.6f, .6f)')
        )
        Failure = 'FAIL asymmetric player bottom blocks a route above a low corpse'
    },
    @{
        Name = 'disabled-obstacle'
        Method = 'FullRunCellAllowed'
        Changes = @(,@('!collider.Enabled || collider.IsTrigger', 'false || collider.IsTrigger'))
        Failure = 'FAIL disabled collider no longer blocks'
    }
)
foreach ($case in @(
    @('mode', '!FullRunMode || ', '', 'throne full run only'),
    @('role', 'role != "A" || ', '', 'throne host input only'),
    @('phase', 'phase != "walk" || ', '', 'throne walk only'),
    @('enemies', 'enemies != 0', 'false', 'throne no living enemies'),
    @('room-clear', '!fullRunClearedBossRooms.Contains(player.CurrentRoom)', 'false', 'throne requires cleared boss room'),
    @('path', 'combatPathAt < combatPath.Count', 'false', 'throne preserves available path'),
    @('override', 'player.IsInputOverridden || ', '', 'throne respects native override'),
    @('dodge', 'player.IsDodgeRolling', 'false', 'throne respects dodge'),
    @('ghost', 'player.IsGhost || ', '', 'throne no ghost input'),
    @('falling', 'player.IsFalling || ', '', 'throne no falling input'),
    @('dead', 'player.healthHaver.IsDead || ', '', 'throne no dead input'),
    @('downed', 'Field<bool>("localDowned")', 'false', 'throne no downed input'),
    @('nonmotion', '!player.AcceptingNonMotionInput', 'false', 'throne requires nonmotion input'),
    @('input', 'player.CurrentInputState != PlayerInputState.AllInput', 'false', 'throne requires all input'),
    @('name', 'body.name != "BulletKingThrone" || ', '', 'throne exact observed name'),
    @('actor', 'body.aiActor != null', 'false', 'throne not actor'),
    @('body-enabled', '!body.enabled || ', '', 'throne active body'),
    @('body-collision', '!body.CollideWithOthers || ', '', 'throne colliding body'),
    @('active', '!body.gameObject.activeInHierarchy', 'false', 'throne active hierarchy'),
    @('collider', '!collider.Enabled || ', '', 'throne active collider'),
    @('trigger', 'collider.IsTrigger', 'false', 'throne not trigger'),
    @('breakable-enabled', '!throne.enabled || ', '', 'throne active breakable'),
    @('destroyed', 'throne.IsDestroyed || ', '', 'throne native destruction stops input'),
    @('explosive', 'throne.OnlyExplosions', 'false', 'throne must accept bullets'),
    @('invulnerable', 'throne.TemporarilyInvulnerable || ', '', 'throne respects invulnerability'),
    @('floor-hp', 'throne.MinHitPointsFromNonExplosions > 0f', 'false', 'throne bullets must finish break'),
    @('secret', 'throne.IsSecretDoor', 'false', 'throne no secret door'),
    @('range', 'Vector2.Distance(here, aim) > 6f', 'false', 'throne nearby only'),
    @('same-room', 'data.GetAbsoluteRoomFromPosition(cell) != player.CurrentRoom', 'false', 'throne same native room'),
    @('bounds', '!data.CheckInBoundsAndValid(cell.x, cell.y)', 'false', 'throne bounded native room'),
    @('loading', 'GameManager.Instance.IsLoadingLevel', 'false', 'throne no loading input'),
    @('barrel', '!FullRunBarrelInputClear(here, aim - here, 100f, true)', 'false', 'throne preserves barrel fire guard'),
    @('trigger-input', 'CombatTrigger(true);', 'CombatTrigger(false);', 'throne uses aim and trigger without native mutation'),
    @('cooldown', 'now >= combatFireAt', 'true', 'throne respects gun cooldown'),
    @('reload', '!player.CurrentGun.IsReloading', 'true', 'throne respects reload')
)) {
    $mutations += @{
        Name = 'throne-' + $case[0]; Method = 'FireFullRunThroneObstacle'
        Changes = @(,@($case[1], $case[2])); Failure = 'FAIL ' + $case[3]
    }
}
foreach ($mutation in $mutations) {
    $text = [IO.File]::ReadAllText($extracted)
    $original = $text
    if ($mutation.Method) {
        $scope = [regex]::Matches($text, '(?ms)^    (?:private|public) [^\r\n]*\b' + [regex]::Escape($mutation.Method) + '\([^)]*\).*?^    \}')
        if ($scope.Count -ne 1) { throw "Mutation method mismatch: $($mutation.Name)" }
        $text = $scope[0].Value
    }
    foreach ($change in $mutation.Changes) {
        if (-not $text.Contains($change[0])) { throw "Mutation target missing: $($mutation.Name)" }
        $text = $text.Replace($change[0], $change[1])
    }
    if ($mutation.Method) { $text = $original.Replace($scope[0].Value, $text) }
    $mutant = Join-Path $run ($mutation.Name + '.cs')
    [IO.File]::WriteAllText($mutant, $text)
    $mutantExe = Join-Path $run ($mutation.Name + '.exe')
    $compileOutput = @(& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $fixture 2>&1)
    $compileExit = $LASTEXITCODE
    $compileOutput | Set-Content -LiteralPath (Join-Path $run ($mutation.Name + '-compile.log')) -Encoding utf8
    if ($compileExit -ne 0) { throw "Mutation did not compile: $($mutation.Name)" }
    $output = @(& $mutantExe $run 2>&1)
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run ($mutation.Name + '.log')) -Encoding utf8
    if ($exit -ne 1 -or -not (($output -join "`n").Contains($mutation.Failure))) {
        throw "Expected navigation mutation was not detected: $($mutation.Name)"
    }
    Write-Output "MUTATION-CAUGHT $($mutation.Name)"
}
Write-Output "FULLRUN-NAVIGATION-EVIDENCE $run"
@{passed=$true; checks=$checkCount; mutationCount=$mutations.Count; nativeUnityExecution=$false} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
