param([Parameter(Mandatory=$true)][string]$OutputDirectory)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (-not $output.StartsWith([IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under TEMP' }
if (Test-Path -LiteralPath $output) { throw 'Output already exists' }
$null = New-Item -ItemType Directory -Path $output
$tokens = $null; $errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'run_real_play_probe.ps1'), [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw ($errors | Out-String) }
$admission = @($ast.EndBlock.Statements | Where-Object {
    $_ -is [Management.Automation.Language.IfStatementAst] -and $_.Clauses[0].Item1.Extent.Text -eq '$FrameTimingPair'
})
if ($admission.Count -ne 1) { throw 'One pair boundary branch expected' }
$code = [scriptblock]::Create($ast.ParamBlock.Extent.Text + "`n" + $admission[0].Extent.Text + @'

[pscustomobject]@{ frames=$PairFrames; fps=$PairFrameRate; seed=$Seed; profile=$ProbeProfile; camera=$CameraView; clock=$ClockSource; capture=$ScreenshotCapture }
'@)
$cases = [Collections.Generic.List[string]]::new()
function Test-PairAdmission {
    param([string]$Name, [hashtable]$Changes, [string]$Expected='')
    $parameters = @{ FrameTimingPair=$true; LaunchGame=$true; UserAuthorizedLive=$true; SaveProtectionWaived=$true; PrecompiledProbeDirectory='bundle' }
    foreach ($key in $Changes.Keys) { $parameters[$key] = $Changes[$key] }
    $failure = ''; $result = $null
    try { $result = & $code @parameters } catch { $failure = $_.Exception.Message }
    if ($Expected) {
        if (-not $failure.Contains($Expected)) { throw ('Wrong pair rejection: ' + $Name + ': ' + $failure) }
    } else {
        $capture = if ($Changes.ContainsKey('ScreenshotCapture')) { $Changes.ScreenshotCapture } else { 'desktop' }
        if ($failure -or $result.profile -ne 'Performance' -or $result.camera -ne 'native' -or
            $result.clock -ne 'product' -or $result.capture -ne $capture) { throw ('Pair settings mismatch: ' + $Name + ': ' + $failure) }
        $expectedSeed = if ($Changes.ContainsKey('Seed')) { $Changes.Seed } else { 892748981 }
        if ($result.seed -ne $expectedSeed) { throw ('Pair seed mismatch: ' + $Name) }
    }
    $cases.Add($Name)
}
Test-PairAdmission 'default 3120 frames 60 fps' @{}
Test-PairAdmission 'explicit frame/fps plan' @{PairFrames=6000;PairFrameRate=60;TimeoutSeconds=360}
Test-PairAdmission 'natural combat scenario' @{PairScenario='Combat'}
Test-PairAdmission 'native Unity image with combat timings' @{PairScenario='Combat';ScreenshotCapture='unity';PerfCounters=$true}
Test-PairAdmission 'seeded external network proxy' @{PairScenario='Combat';NetworkProfile='Loss80';NetworkSeed=892748981}
Test-PairAdmission 'natural boss scenario' @{PairScenario='Boss';TimeoutSeconds=900}
Test-PairAdmission 'later natural boss floor' @{PairScenario='Boss';PairFloor=2;TimeoutSeconds=1800}
Test-PairAdmission 'explicit seed keeps existing boundary' @{PairScenario='Boss';PairFloor=2;Seed=892748982;TimeoutSeconds=1800}
Test-PairAdmission 'later idle floor rejected' @{PairFloor=2} 'FRAME_TIMING_PAIR_LATER_FLOOR_REQUIRES_BOSS'
Test-PairAdmission 'later combat floor rejected' @{PairScenario='Combat';PairFloor=2} 'FRAME_TIMING_PAIR_LATER_FLOOR_REQUIRES_BOSS'
foreach ($name in @('PassiveClient','RoleCount','Combat','FloorProgression','HostRestart','ReplicaNoProjectileClient','ProbeProfile','ClockSource')) {
    $value = if ($name -eq 'RoleCount') {2} elseif ($name -eq 'ProbeProfile') {'Performance'} elseif ($name -eq 'ClockSource') {'product'} else {$true}
    Test-PairAdmission ('conflict '+$name) @{$name=$value} 'FRAME_TIMING_PAIR_PARAMETER_UNSUPPORTED'
}
foreach ($name in @('LaunchGame','UserAuthorizedLive','SaveProtectionWaived','PrecompiledProbeDirectory')) {
    $value = if ($name -eq 'PrecompiledProbeDirectory') {''} else {$false}
    Test-PairAdmission ('required '+$name) @{$name=$value} 'FRAME_TIMING_PAIR_REQUIRES'
}
Test-PairAdmission 'bounded timeout' @{TimeoutSeconds=180} 'FRAME_TIMING_PAIR_TIMEOUT_TOO_SHORT'
$roleNode = $ast.Find({param($node) $node -is [Management.Automation.Language.AssignmentStatementAst] -and $node.Left.Extent.Text -eq '$roles'},$true)
$doneNode = $ast.Find({param($node) $node -is [Management.Automation.Language.AssignmentStatementAst] -and $node.Left.Extent.Text -eq '$expectedDone'},$true)
$PassiveClient=$false; $FrameTimingPair=$true; $RoleCount=2
. ([scriptblock]::Create($roleNode.Extent.Text)); . ([scriptblock]::Create($doneNode.Extent.Text))
if (($roles -join ',') -cne 'A,B' -or $expectedDone -cne 'RECORDED frame-timing-pair') { throw 'Pair roles/completion differ' }
$cases.Add('actual A B and non-product completion')
$source = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayFrameTimingPair.cs'))
$probe = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayProbe.cs'))
$combat = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayCombat.cs'))
$passive = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayPassiveClient.cs'))
$nativeGc = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RealPlayNativeGc.cs'))
$runner = $ast.Extent.Text
$walkCondition = [regex]::Match($source, 'while \(combatPlayer.CurrentRoom != room \|\| \(\(!pairBoss \|\| room == pairCombatRoom\)\s*&& Vector2.Distance\(combatPlayer.CenterPosition, goal\) > 1f\)\)')
if (-not $walkCondition.Success) { throw 'Pair room traversal condition missing' }
$condition = $walkCondition.Value.Replace('while (', '').Substring(0, $walkCondition.Value.Replace('while (', '').Length - 1)
$condition = $condition.Replace('combatPlayer.CurrentRoom != room', '$sameRoom -eq $false').Replace('!pairBoss', '-not $pairBoss')
$condition = $condition.Replace('room == pairCombatRoom', '$targetRoom').Replace('Vector2.Distance(combatPlayer.CenterPosition, goal) > 1f', '$distance -gt 1')
$condition = [regex]::Replace($condition.Replace('||', '-or').Replace('&&', '-and'), '\s+', ' ')
foreach ($branch in @(
    @{boss=$true;target=$false;same=$false;distance=12;waiting=$true},
    @{boss=$true;target=$false;same=$true;distance=12;waiting=$false},
    @{boss=$true;target=$true;same=$true;distance=12;waiting=$true},
    @{boss=$true;target=$true;same=$true;distance=.5;waiting=$false},
    @{boss=$false;target=$false;same=$true;distance=12;waiting=$true}
)) {
    $pairBoss=$branch.boss; $targetRoom=$branch.target; $sameRoom=$branch.same; $distance=$branch.distance
    if ((. ([scriptblock]::Create($condition))) -ne $branch.waiting) { throw 'Pair intermediate-room traversal branch differs' }
}
$checks = [ordered]@{
    'no spawn teleport damage shortcut' = ($source -notmatch 'WarpToPoint|LoadCustomLevel|AIActor\.Spawn|ApplyDamage|ForceKill|TriggerInvulnerability|RequestFixtureHealth|InstanceApplyFixtureHealth|SetHealthMaximum|SetCurrentHealth|PreventAllDamage\s*=')
    'normal native entrance forced walk' = ($source.Contains('CombatMoveTo(entrance);') -and $source.Contains('ReleaseCombatInput();'))
    'native collision informs existing pixel navigation' = ($source.Contains('combatPlayer.specRigidbody.OnCollision += ObserveFullRunObstacle;') -and $source.Contains('combatPlayer.specRigidbody.OnCollision -= ObserveFullRunObstacle;') -and $combat.Contains('if (FullRunMode || frameTimingPair) return FullRunCellAllowed(cell);'))
    'actual product role read' = ($source.Contains('passiveClientState() == (role == "B")'))
    'both native floors ready before measurement' = ($source.Contains('NativeFloorReady') -and $source.Contains('Barrier("pair-floor-one")'))
    'screenshot drained before window' = ($source.IndexOf('DrainProbeCaptures();') -lt $source.IndexOf('firstFrame = Time.frameCount + 1'))
    'frame settings restored after native loading' = ($source.LastIndexOf('QualitySettings.vSyncCount = 0;') -gt $source.IndexOf('Barrier("pair-capture-complete")'))
    'exact consecutive frame window' = ($source.Contains('recording.lastFrame = recording.firstFrame + frames - 1;') -and $source.Contains('while (Time.frameCount <= recording.lastFrame)'))
    'real clock and scenario at both ends' = ($source.Contains('startTicks = System.Diagnostics.Stopwatch.GetTimestamp()') -and $source.Contains('"frame-timing-pair-start.json"') -and $source.Contains('"frame-timing-pair-end.json"') -and $source.Contains('JsonUtility.ToJson(ReadFrameTimingPairState(), true)'))
    'light observer skips regular drivers' = ($probe.Contains('lightRecording = passiveClient || frameTimingPair;') -and $probe.Contains('if (lightRecording)'))
    'pair uses existing opt-in phase recorder boundaries' = ($passive.Contains('RealPlayFramePhase.Install(typeof(EtgMultiplayerPlugin), typeof(GameManager), output, role, LogPublic);') -and $passive.Contains('PhaseTraceLateStart(tick);') -and $passive.Contains('RealPlayFramePhase.MarkLateEnd(') -and $passive.Contains('RealPlayFramePhase.Close("recording-close");'))
    'no product PASS' = ($source.Contains('productAcceptance = false') -and -not $source.Contains('PASS real play'))
    'source copy compile both registered' = ([regex]::Matches($runner,"'RealPlayFrameTimingPair.cs'").Count -eq 2)
    'combat uses natural graph and product actor table' = ($source.Contains('candidate.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)') -and $source.Contains('WalkPairCombatRoute(CombatRoute(combatPlayer.CurrentRoom, pairCombatRoom))') -and $source.Contains('Field<IDictionary>("enemyStates")'))
    'combat avoids existing clear and warp driver' = ($source -notmatch 'WalkCombatRoom\(|CombatWalkStuckEscape\(|RunCombatFloor\(')
    'combat load buffered until end' = ($source.Contains('pairCombatSamples[index] = sample;') -and $source.IndexOf('"pair-combat-load.tsv"') -gt $source.IndexOf('recording.status = "RECORDED";'))
    'combat scope registered in runtime result and argv' = ($runner.Contains('pairScenario=$(if ($FrameTimingPair) { $PairScenario } else { $null });') -and $runner.Contains("'-etgm-pair-scenario',`$PairScenario"))
    'ordinary combat keeps no-fire and native health' = ($source.Contains('if (pairBoss)') -and $source.Contains('amount = 97f') -and $source.Contains('ApplyHealing(100f);') -and $source -notmatch 'MaskGun|AIActor\.Spawn|PreventAllDamage\s*=')
    'boss route uses native clear and product meeting' = ($source.Contains('CombatTick("pair-boss-route-fight", goal);') -and $source.Contains('FullRunBossWalkGoal(room, goal)') -and $source.Contains('"pair native boss attacking"') -and $source -notmatch 'RealPlayBossRoomEntry\.Gather\(')
    'boss intermediate-room entry hands walk to unchanged native fight' = ($source.Contains('CombatWalkDisarm();') -and $source.IndexOf('CombatWalkDisarm();', $source.IndexOf('private IEnumerator WalkPairCombatRoute')) -lt $source.IndexOf('while (room.IsSealed || CombatEnemies(room).Count > 0)', $source.IndexOf('private IEnumerator WalkPairCombatRoute')))
    'path diagnostic default-off one pre-window stalled room read' = ($source.Contains('Environment.GetEnvironmentVariable("ETGM_PAIR_PATH_DIAG_ROOM")') -and $source.Contains('pairPathDiagnosticWritten || pairPathDiagnosticRoom == null || !combatWalkStallHeld') -and $source.Contains('pairPathDiagnosticWritten = true;') -and $source.IndexOf('RecordPairPathDiagnostic();') -lt $source.IndexOf('firstFrame = Time.frameCount + 1') -and $source.Contains('candidate probes are read-only and do not prove a roll attempt or historical refusal'))
    'route gun opt-in native inventory before recording without stat override' = ($source.Contains('Environment.GetEnvironmentVariable("ETGM_PAIR_ROUTE_GUN_ID")') -and $source.Contains('if (pairBoss && routeGunId != null)') -and $source.Contains('combatPlayer.inventory.AddGunToInventory(prefab, true)') -and $source.IndexOf('AddGunToInventory(prefab, true)') -lt $source.IndexOf('firstFrame = Time.frameCount + 1') -and $source -notmatch '\.(InfiniteAmmo|cooldownTime|damage)\s*=')
    'middle platform opt-in uses native roll and actual floor landing' = ($source.Contains('Environment.GetEnvironmentVariable("ETGM_PAIR_MIDDLE_ROLL") == "1"') -and $source.Contains('CombatRollCrossProbe(start, start + Vector2.right * 8f') -and $source.Contains('ForceStartDodgeRoll(Vector2.right)') -and $source.Contains('pair middle platform actual floor landing') -and $source.Contains('new Vector2(4.75f, 9.5f), new Vector2(10.75f, 9.5f)'))
    'middle roll failed landing is logged before unchanged predicate' = ($source.IndexOf('Log("PAIR-MIDDLE-ROLL landed=') -lt $source.IndexOf('Check(!combatPlayer.IsFalling && standable,') -and $source.Contains('nextRollTrace = Time.realtimeSinceStartup + .05f;') -and $source.Contains('" standable=" + standable + " falling=" + combatPlayer.IsFalling'))
    'middle physics opt-in reuses observers and removes hooks before landing' = ($source.Contains('Environment.GetEnvironmentVariable("ETGM_PAIR_MIDDLE_PHYSICS") == "1"') -and $source.Contains('rollBody.OnPreMovement += ObserveFullRunPreMovement;') -and $source.Contains('rollBody.OnPostRigidbodyMovement -= ObserveFullRunPostMovement;') -and $source.IndexOf('physicsHooks.UnpatchSelf();') -lt $source.IndexOf('Vector2 landed = combatPlayer.CenterPosition;'))
    'middle physics observes native contact without changing collision flow' = ($source.Contains('rollBody.OnCollision += ObserveFullRunRollCollision;') -and $source.Contains('rollBody.OnCollision -= ObserveFullRunRollCollision;') -and $source.Contains('"ObserveFullRunKnockback"') -and $source.Contains('"BeforeFullRunRestriction"') -and $source.Contains('"AfterFullRunRestriction"') -and $source.Contains('" lockedDirection=" + Member<Vector2>(combatPlayer, "lockedDodgeRollDirection")'))
    'middle clearance opt-in waits for actual carrier and existing full roll envelope' = ($source.Contains('Environment.GetEnvironmentVariable("ETGM_PAIR_MIDDLE_CLEARANCE") == "1"') -and $source.Contains('if (!pairMiddleClearance) break;') -and $source.Contains('platform.specRigidbody.CarriedRigidbodies.Contains(combatPlayer.specRigidbody)') -and $source.Contains('if (!carrying && FullRunRollPlatformsClear(here, rollEnd)) break;') -and $source.Contains('Vector2.right * combatPlayer.rollStats.GetModifiedDistance(combatPlayer)') -and $source -notmatch '\.CanBeCarried\s*=')
    'client module probe default-off and eight current targets' = ($nativeGc.Contains('Environment.GetEnvironmentVariable("ETGM_NATIVE_CLIENT_MODULES") != "1"') -and $nativeGc.Contains('"PumpReceive", "TickGhosts", "TickEnemySync", "TickEnemyGhosts",') -and $nativeGc.Contains('"TickCombat", "TickProjectileSync", "TickRemoteTargets", "TickPlayerVitals"') -and $nativeGc.Contains('"Begin" + names[index]') -and $nativeGc.Contains('prefix: new HarmonyMethod(prefix)') -and $nativeGc.Contains('finalizer: new HarmonyMethod(typeof(RealPlayClientModules), "EndSpan")') -and $source.Contains('RealPlayClientModules.Begin(recording.firstFrame, frames, output') -and $source.Contains('RealPlayClientModules.Close();'))
    'client module harmony binding compiles without allocation trace' = ($nativeGc.Contains('MethodInfo prefix = typeof(RealPlayClientModules).GetMethod(') -and $nativeGc.Contains('if (prefix == null)') -and $nativeGc.Contains('throw new MissingMethodException("client module prefix missing: Begin" + names[index]);') -and -not $nativeGc.Contains('StackTrace'))
    'client module prefixes bind each target without trace allocation' = (@('PumpReceive','TickGhosts','TickEnemySync','TickEnemyGhosts','TickCombat','TickProjectileSync','TickRemoteTargets','TickPlayerVitals').Where({
        -not $nativeGc.Contains('private static void Begin' + $_ + '(out ModuleSpan __state) { Begin(' + [array]::IndexOf(@('PumpReceive','TickGhosts','TickEnemySync','TickEnemyGhosts','TickCombat','TickProjectileSync','TickRemoteTargets','TickPlayerVitals'), $_) + ', out __state); }')
    }).Count -eq 0 -and -not $nativeGc.Contains('ResolveGroup') -and -not $nativeGc.Contains('StackTrace') -and $nativeGc.Contains('private static void Begin(int group, out ModuleSpan state)'))
    'boss no-fire observation uses original fixed boundary' = ($source.Contains('scenario = pairBoss ? "Boss"') -and $source.IndexOf('ReleaseCombatInput();', $source.IndexOf('yield return WalkPairCombatRoute(CombatRoute(combatPlayer.CurrentRoom')) -lt $source.IndexOf('"pair native boss attacking"'))
    'later floors clear native boss and board native exit elevator' = ($source.Contains('floor < pairFloor') -and $source.Contains('CombatTick("pair-prior-floor-boss"') -and $source.Contains('FindFloorProgressionElevator(GameManager.Instance.Dungeon.data)') -and $source.Contains('FullRunBoardElevator(elevator, floor)') -and $source.Contains('Barrier("pair-native-floor-f"'))
    'diagnostic initial health only once and no FullRun driver' = ($source.Contains('pairBoss && combatTrace == null') -and [regex]::Matches($source,'ApplyHealing\(100f\)').Count -eq 1 -and $source -notmatch 'fullRunMode\s*=|PrepareFullRunPlayer\(|RunFullRunCoop|WalkFullRunBossExitRoute\(')
    'later floor output and boundaries declare target' = ($runner.Contains('pairFloor=$(if ($FrameTimingPair) { $PairFloor } else { $null });') -and $runner.Contains("'-etgm-pair-floor',`$PairFloor.ToString()") -and $runner.Contains('$pairStart.floor -ne $PairFloor'))
    'boss raw presence preserves attackable count' = ($source.Contains('sample.bossPresent++;') -and $source.Contains('if (actor.IsGone) sample.bossGone++;') -and $source.Contains('actor.gameObject.activeInHierarchy && !actor.healthHaver.IsDead && !actor.IsGone && inRoom') -and $source.Contains('bossPresent\tbossGone\tbossActive\tbossLiving\tbossInRoom\tbossInstance'))
    'seed uses existing launch and result path' = ($runner.Contains("'-etgm-real-seed',`$Seed.ToString()") -and $runner.Contains('seed=$Seed; roles=$roles;'))
}
foreach ($name in $checks.Keys) {if(-not $checks[$name]){throw ('Pair static contract failed: '+$name)}}
[ordered]@{ok=$true;executedBranchCases=$cases.Count;actualConditionBranchCases=5;staticChecks=$checks.Count;compilerInvoked=$false;gameLaunched=$false;runnerExecuted=$false;scope='Actual runner AST parameter/role/completion branches and C# source contracts, not actual floor/role/runtime validation'} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
Write-Output ('PASS pair branch cases='+$cases.Count+' static='+$checks.Count+'; no native execution; '+(Join-Path $output 'result.json'))
