# #111 Convict Past: replay the authored death and the convnative HandleBossKilled ending on the
# client. Only the ending's three persistence calls are fenced, and only during the replay's own
# synchronous MoveNext. Source-shape gate, not a native Unity execution or product acceptance.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$replay = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerConvictDeathReplay.cs'))
$death = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerBossDeath.cs'))
$mod = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerMod.cs'))
$bosses = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerBosses.cs'))
$reconnect = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerReconnect.cs'))
$admission = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerRoomAdmission.cs'))
$rooms = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerRooms.cs'))
$checks = 0
function Check([bool]$ok, [string]$name) { if (-not $ok) { throw ('FAIL ' + $name) }; $script:checks++ }

# BossFinalConvictDeathController never sets ManualDeathHandling, so the generic
# "if (!actor.healthHaver.ManualDeathHandling) return false" gate would drop this boss entirely on
# the host too. The controller-name test has to come first.
Check ($death.Contains('if (actor.GetComponent("BossFinalConvictDeathController") != null) return true;')) 'convict not admitted on host'
Check ($death.Contains('if (controller.GetType().Name == "BossFinalConvictDeathController")')) 'convict branch missing'
Check ($death.Contains('ReplayConvictDeathShow(actor, controller, token);')) 'replay not wired'
$branch = $death.IndexOf('ReplayConvictDeathShow(actor, controller, token)', [StringComparison]::Ordinal)
$generic = $death.IndexOf('controller.GetType().GetMethods(', [StringComparison]::Ordinal)
Check ($branch -ge 0 -and $generic -ge 0 -and $branch -lt $generic) 'replay wired after the generic reflection entry'

Check ($replay.Contains('public static bool ConvictClientEndingPrefix(')) 'ending prefix missing'
Check ($replay.Contains('if (plugin == null || !plugin.IsClient || __instance == null) return true;')) 'ending fence not client scoped'
Check ($replay.Contains('convictEndingRefusals++')) 'ending refusal not counted'
Check ($replay.Contains('ConvictEndingRoutine.Invoke(controller, new object[] { probe.transform })')) 'native HandleBossKilled not invoked'
Check ($replay.Contains('typeof(ConvictPastController).GetMethod(
            "HandleBossKilled"')) 'native ending routine lookup missing'
Check ($replay.Contains('plugin.convictEndingMoveNextDepth != 0 && plugin.convictEndingReplay != null')) 'native visual replay not admitted'
Check ($replay.Contains('public static bool ConvictClientFlagWritePrefix(')) 'GungeonFlags fence missing'
Check ($replay.Contains('public static bool ConvictClientCharacterFlagWritePrefix(')) 'character flag fence missing'
Check ($replay.Contains('public static bool ConvictClientStatWritePrefix(')) 'tracked stat fence missing'
Check ($replay.Contains('new Type[] { typeof(PlayableCharacters), typeof(CharacterSpecificGungeonFlags), typeof(bool) }')) 'exact character flag overload missing'
Check ($replay.Contains('new Type[] { typeof(TrackedStats), typeof(float) }')) 'exact stat overload missing'
Check ($replay.Contains('StartConvictEndingReplay(past, bossPosition)')) 'death replay does not enter native ending'
Check ($replay.Contains('new BossNativePresentationDriver(routine,')) 'ending watchdog missing'
Check ($replay.Contains('instruction => instruction is Coroutine')) 'credits coroutine not declared Unity-owned'
Check ($replay.Contains('yield return ConvictUnscaledWait(pending);')) 'zero-time freeze can park ending'
Check ($replay.Contains('ClearInputOverride("past");')) 'owned Past input not restored on abort'
Check ($replay.Contains('ClearInputOverride("time tube");')) 'owned credits input not restored on abort'
Check ($replay.Contains('BraveTime.ClearMultiplier(lease.Controller.gameObject)')) 'owned zero multiplier not cleared'
Check ($replay.Contains('exit == BossNativePresentationDriver.Exit.Completed && lease.NativeVictoryReached')) 'native ending completion not recognized'
Check ($replay.Contains('if (completed) TryCompleteClientVictory();')) 'normal team settlement handoff not coordinated'
Check ($mod.Contains('InstallConvictReplayHooks(h)')) 'hook not installed'
Check ($mod.Contains('TickConvictReplays();')) 'replay watchdog not ticked'
Check ($bosses.Contains('ClearConvictReplays();')) 'floor/session cleanup missing'

# The replica's prefab BossFinalConvictDeathController subscribed its own OnBossDeath in Start();
# leaving it attached would run the host-only ending from the replica's health chain.
Check ($replay.Contains('actor.healthHaver.OnPreDeath -=')) 'OnPreDeath not unsubscribed'
$replayCode = [regex]::Replace($replay, '//[^\r\n]*', '')
Check (-not $replayCode.Contains('ApplyDamage')) 'replay damages something'
Check (-not $replayCode.Contains('SetFlag(GungeonFlags')) 'replay writes a persistent flag itself'

# An anchor object carries the boss transform because the replica is retired before the ending
# starts. It must be destroyed on every exit path.
Check ($replay.Contains('new GameObject("EtgmConvictBossAnchor")')) 'detached boss anchor missing'
Check ($replay.Contains('DestroyConvictAnchor(lease);')) 'boss anchor not destroyed'
$restore = $replay.Substring($replay.IndexOf('private void RestoreConvictEnding('))
Check ($restore.Contains('GameManager.HasInstance ? GameManager.Instance : null')) 'teardown restore may instantiate a GameManager'
$observe = $replay.Substring($replay.IndexOf('private void ObserveConvictEnding('))
Check ($observe.Contains('GameManager.HasInstance ? GameManager.Instance : null')) 'ending observer may instantiate a GameManager'

# #111 product fix found by the native window: fs_convict sets its own "past" input override in
# Start and only UnlockConversation clears it, so NativeFloorReady never became true, the host never
# published 0xAE generation authority and the client never became ready (GEN-DIAG closed=timeout).
# The readiness probe must recognise that scene-owned lock as ready WITHOUT clearing or re-setting it.
Check ($reconnect.Contains('bool pastCutsceneLock = Instance != null && Instance.IsPastSceneCutsceneScene();')) 'Past scene lock not recognised'
Check ($reconnect.Contains('PlayerHasOnlyInputOverride(player, "past")')) 'Past lock not narrowed to the scene-owned key'
Check (-not [regex]::Replace($reconnect, '//[^
]*', '').Contains('SetInputOverride("past")')) 'readiness probe re-applies the Past lock'

# #111 product fix found by the native window: ConvictPastController.HandleBossStart reveals the boss
# through ObjectVisibilityManager.ChangeToVisibility (ConvictPastController.cs:288). A client replica
# reaches it before its own Start() ran, so the private owner is still null and AcquireRenderers throws
# out of the native coroutine, aborting the whole scene boss start on this end.
Check ($admission.Contains('public static void NativeRoomVisibilityOwnerPrefix(ObjectVisibilityManager __instance)')) 'visibility owner prefix missing'
Check ($admission.Contains('NativeVisibilityOwner.GetValue(__instance) as GameObject')) 'visibility owner not read before use'
Check ($admission.Contains('NativeVisibilityOwner.SetValue(__instance, __instance.gameObject);')) 'visibility owner not restored for the client replica'
Check ($admission.Contains('if (__instance == null || plugin == null || !plugin.IsClient) return;')) 'visibility owner fix not client scoped'
Check ($rooms.Contains('AccessTools.Method(typeof(ObjectVisibilityManager), "ChangeToVisibility")')) 'visibility owner hook not registered'

[pscustomobject]@{ status = 'PASS'; checks = $checks; nativeUnityExecution = $false
    coverage = 'Admitted host; client death show; native HandleBossKilled ending replay; three scoped persistence fences; no companion damage; anchor cleanup; Past readiness lock fix; client replica visibility owner' }
