# #110 Hunter Past: replay the authored death and HandleBossKilled presentation on the client.
# Only the native ending's three persistence calls are fenced, and only during the replay's own
# synchronous MoveNext. Source-shape gate, not a native Unity execution or product acceptance.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$replay = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerGuideDeathReplay.cs'))
$death = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerBossDeath.cs'))
$mod = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerMod.cs'))
$bosses = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerBosses.cs'))
$childWire = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerEnemyChildAnimWire.cs'))
$checks = 0
function Check([bool]$ok, [string]$name) { if (-not $ok) { throw ('FAIL ' + $name) }; $script:checks++ }

Check ($death.Contains('|| actor.GetComponent("BossFinalGuideDeathController") != null')) 'controller not admitted on host'
Check ($death.Contains('ReplayGuideDeathShow(actor, controller, token)')) 'replay not wired'
# The dedicated branch must run BEFORE the generic reflection loop.
$branch = $death.IndexOf('ReplayGuideDeathShow(actor, controller, token)', [StringComparison]::Ordinal)
$generic = $death.IndexOf('controller.GetType().GetMethods(', [StringComparison]::Ordinal)
Check ($branch -ge 0 -and $generic -ge 0 -and $branch -lt $generic) 'replay wired after the generic reflection entry'

Check ($replay.Contains('public static bool GuideClientEndingPrefix(')) 'ending prefix missing'
Check ($replay.Contains('if (plugin == null || !plugin.IsClient) return true;')) 'ending fence not client scoped'
Check ($replay.Contains('return false;')) 'ending fence never refuses'
Check ($replay.Contains('guideEndingRefusals++')) 'ending refusal not counted'
# The native ending is replayed only inside a synchronous client MoveNext. Everywhere else,
# the original entry remains refused. This is the same authority boundary as Gunon.
Check ($replay.Contains('GuideEndingRoutine.Invoke(controller, null)')) 'native HandleBossKilled not invoked'
Check ($replay.Contains('typeof(GuidePastController), "OnBossKilled"')) 'native ending hook missing'
Check ($replay.Contains('guideEndingMoveNextDepth != 0 && plugin.guideEndingReplay != null')) 'native visual replay not admitted'
Check ($replay.Contains('guideEndingRefusals++')) 'out-of-replay ending refusal not counted'
Check ($replay.Contains('public static bool GuideClientFlagWritePrefix(')) 'GungeonFlags fence missing'
Check ($replay.Contains('public static bool GuideClientCharacterFlagWritePrefix(')) 'character flag fence missing'
Check ($replay.Contains('public static bool GuideClientStatWritePrefix(')) 'tracked stat fence missing'
Check ($replay.Contains('new Type[] { typeof(PlayableCharacters), typeof(CharacterSpecificGungeonFlags), typeof(bool) }')) 'exact character flag overload missing'
Check ($replay.Contains('new Type[] { typeof(TrackedStats), typeof(float) }')) 'exact stat overload missing'
Check ($replay.Contains('StartGuideEndingReplay(past)')) 'death replay does not enter native ending'
Check ($replay.Contains('new BossNativePresentationDriver(routine,')) 'ending watchdog missing'
Check ($replay.Contains('yield return GuideUnscaledWait(pending);')) 'zero-time freeze can park ending'
Check ($replay.Contains('ClearInputOverride("past");')) 'owned Past input not restored on abort'
Check ($replay.Contains('ClearInputOverride("time tube");')) 'owned credits input not restored on abort'
Check ($replay.Contains('BraveTime.ClearMultiplier(lease.Controller.gameObject)')) 'owned zero multiplier not cleared'
Check ($replay.Contains('exit == BossNativePresentationDriver.Exit.Completed && lease.NativeVictoryReached')) 'native ending completion not recognized'
Check ($replay.Contains('if (completed) TryCompleteClientVictory();')) 'normal team settlement handoff not coordinated'
Check ($bosses.Contains('ClearGuideReplays();')) 'floor/session cleanup missing'

# #110 client Past aborted every run: GuidePastController.HandleDogGoingNuts opens with
# m_dog.ClearPath() on m_guide.companions[0], and a client's dog is a companion-wire proxy that
# never enters PlayerController.companions. The client must not run that coroutine unless the
# exact objects it dereferences exist locally; its motion already arrives over the companion wire.
Check ($replay.Contains('public static bool GuideClientDogPrefix(')) 'client dog beat not fenced'
Check ($replay.Contains('GuideDogAvailable(__instance)')) 'client dog beat not guarded on real objects'
Check ($replay.Contains('__result = GuideClientDogSkipped();')) 'client dog beat does not return a finished enumerator'
Check ($replay.Contains('(UnityEngine.Object)dog.behaviorSpeculator != null')) 'dog guard ignores the dereferenced behaviorSpeculator'
Check ($replay.Contains('AccessTools.Method(typeof(GuidePastController), "HandleDogGoingNuts")')) 'dog coroutine not hooked'

# ClearGuideReplays is reached from ClearBossState inside OnDestroy, after the scene's GameManager is
# gone. GameManager.Instance then instantiates `_GameManager(temp)` and runs Awake, which starts the
# Steam platform interface twice and throws. Every teardown-time restore must read HasInstance first.
$restore = $replay.Substring($replay.IndexOf('private void RestoreGuideEnding('))
Check ($restore.Contains('GameManager.HasInstance ? GameManager.Instance : null')) 'teardown restore may instantiate a GameManager'
$observe = $replay.Substring($replay.IndexOf('private void ObserveGuideEnding('))
Check ($observe.Contains('GameManager.HasInstance ? GameManager.Instance : null')) 'ending observer may instantiate a GameManager'

# HandleBossKilled yields StartCoroutine(HandleTimeTubeCredits) (GuidePastController.cs:327). The
# parent cannot MoveNext until Unity ends that child, so a MoveNext-silence watchdog reported
# Stalled in the middle of the credits. The lease must declare that instruction Unity-owned.
Check ($replay.Contains('instruction => instruction is Coroutine')) 'credits coroutine not declared Unity-owned'
Check (-not $replay.Contains('new BossNativePresentationDriver(routine,
                () => controller != null && controller.gameObject != null,
                () => Time.unscaledTime, () => Time.timeScale,
                instruction => lease.UnityResumed && ReferenceEquals(lease.ResumedInstruction, instruction),
                180f, 900f);')) 'ending driver still uses the silence-only watchdog'

# OnBossDeath is never invoked: it also applies 10000 damage to the Dr. Wolf companion.
$replayCode = [regex]::Replace($replay, '//[^
]*', '')
Check (-not $replayCode.Contains('OnBossDeath", BindingFlags')) 'OnBossDeath invoked reflectively'
Check (-not $replayCode.Contains('ApplyDamage')) 'replay damages the companion'
Check ($replay.Contains('actor.healthHaver.OnPreDeath -=')) 'OnPreDeath not unsubscribed'

# The replay body must not re-enter the native death settlement or the ending.
$routine = $replay.Substring($replay.IndexOf('private IEnumerator ReplayGuideDeathShowRoutine('))
# Strip comments first: the routine's comments legitimately NAME these methods while explaining
# why they are not called. A raw Contains() would fail on the explanation itself.
$codeOnly = [regex]::Replace($routine, '//[^
]*', '')
Check (-not $codeOnly.Contains('DeathAnimationComplete')) 'replay re-enters native death settlement'
Check (-not $routine.Contains('KILLED_PAST')) 'replay writes a persistent flag'
Check ($replay.Contains('StartGuideEndingReplay(past)')) 'client does not replay authored player/dog ending actions'
Check ($routine.Contains('Pixelator.Instance.FadeToColor(2f, Color.white)')) 'authored white fade missing'
Check ($routine.Contains('RetireBossBody(actor, token, RetiringVisualReason.ClipDone)')) 'body not retired'
Check ($mod.Contains('InstallGuideReplayHooks(h)')) 'hook not installed'
Check ($replay.Contains('private void RevealGuideCombatActor(AIActor actor)')) 'host combat reveal hook missing'
Check ($replay.Contains('actor.IsGone = false;')) 'host boss remains excluded from collision mask'
Check ($replay.Contains('actor.specRigidbody.CollideWithOthers = true;')) 'host collision not restored'
Check ($replay.Contains('if (IsClient || !sessionStarted || actor == null')) 'combat reveal can run on replica'
Check ($replay.Contains('actor.State != AIActor.ActorState.Normal')) 'combat reveal can run before combat'
Check ($replay.Contains('GenericIntroDoer intro = actor.GetComponent<GenericIntroDoer>()')) 'native intro driver identity missing'
Check ($replay.Contains('!(bool)BossIntroRunning.GetValue(intro)')) 'reveal does not wait for native driver'
Check ($death.Replace('BOSS-FIXTURE','').Contains('RevealGuideCombatActor') -or $mod.Contains('RevealGuideCombatActor') -or [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerBosses.cs')).Contains('RevealGuideCombatActor(actor);')) 'reveal not wired to authority sampling'
Check ($replay.Contains('guideCombatReveals++')) 'combat reveal is not counted'
Check ($childWire.Contains('public const string GuideBossGuid = "8d441ad4e9924d91b6070d5b3438d066";')) 'WolfBot child identity missing'
Check ($childWire.Contains('public const string GuideBossChildPath = "top half";')) 'authored upper-body path missing'
Check ($childWire.Contains('path = GuideBossChildPath;')) 'WolfBot upper body not registered'
Check ($childWire.Contains('path = SnakeGuyChildPath;')) 'SnakeGuy registration regressed'
Check ($childWire.Contains('public const int RecordSize = 32;')) 'existing child wire layout changed'


[pscustomobject]@{ status = 'PASS'; checks = $checks; nativeUnityExecution = $false
    coverage = 'Admitted host; death presentation; native ending replay; three scoped persistence fences; no companion damage; no DeathAnimationComplete; abort cleanup' }
