// g197 (#33, parent #23): the independent pressure entry for the original BashelliskSideWave1.
//
// It is selected by the admitted instance `bashellisk-side-wave` plus the wave mode
// `script-overlap`, the same shape the red shotgun entry uses for its own overlap schedule, so the
// enemy GUID binding, the AttackBehaviors selector discovery, the non-spawning dry run of the
// configured original script, the deterministic 40x30 fixture arena, the lane clearance
// measurement, the real AIActor/BulletBank, the phase barriers and the cross-peer receipt exchange
// are the accepted single-wave entry's own pieces. Nothing here re-implements the wave bullet or
// the bank: every volley is one more real `BashelliskSideWave1` fired through the actor's own bank
// and the bullets keep their original motion, lifetime, damage, collision and animation.
//
// Two measurements share this entry and are selected by -etgm-projectile-observation:
//   motion        per-bullet trajectory rows plus the per-tick profile and lane checks, written
//                 for a deterministic sample keyed by the product's real world ID (worldId %
//                 stride == 0), so host and client sample the same bullets and the offline
//                 same-time geometry comparison can pair them. The stride is derived from the real
//                 measured lifetime and a fixed row budget; the host writes at most one row per
//                 native tick per sampled bullet (its checks still run every frame) and the client
//                 stops admitting new sampled replicas once half of the bounded row series is used,
//                 so neither peer's series overflows at any frame rate.
//   performance   no per-bullet trajectory rows and no per-bullet resource identity (prefab, owner,
//                 sprite, component inventory, prefab base data) are written. The run reuses the
//                 existing low-overhead per-frame series (`projectileCaseFrames`, the same
//                 LateUpdate-to-LateUpdate probe samples the case driver publishes) and reports its
//                 load-window frame-cost percentiles. Real IDs, per-bullet initial state, ends, the
//                 volley schedule and the simultaneous-alive peak are recorded in both modes.
//
// A launch that produced no target bullets, did not dispatch every requested volley, ended a
// bullet by collision, or never drained fails loudly through the instance checks; nothing here
// papers over an empty or short load.
//
// NOT claimed here: that the run is smooth, that #33 passed, or that the frame distribution is an
// acceptance. This file makes the native pressure entry runnable and its numbers reviewable;
// physical execution and the acceptance decision are the coordinator's.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Brave.BulletScript;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    // The pressure entry is the same admitted instance as the accepted single-wave observation.
    private const string PressureInstanceId = "bashellisk-side-wave";
    private const string PressureWavesArgument = "-etgm-projectile-wave-count";
    private const string PressureObservationArgument = "-etgm-projectile-observation";
    // Its own receipt sub-root under the shared run root, so a pressure run and any other entry can
    // never read each other's load-complete files.
    private const string PressureReceiptFolder = "bashellisk-pressure-load-complete";
    // A bounded wait for the authority's real receipt, not a second lifetime: the observing peer
    // waits long enough for the whole schedule plus its drain and no longer.
    private const float PressureReceiptSeconds = 300f;
    // The bounded drain wait the observing peer applies to its own replicas before it reports.
    private const float PressureDrainSeconds = 20f;
    // How often the detailed motion observation names a bullet in its own row series. The stride is
    // volleys, derived from the plan, so a 256-volley Motion run stays inside the shared row bound.
    private const int PressureLogStride = 64;

    private bool pressureResolved, pressureMode;
    private string pressureObservation = BashelliskPressurePlan.ObservationPerformance;
    private BashelliskPressurePlan pressurePlan;
    private List<BashelliskPressureVolley> pressureVolleys;
    // Index-aligned with instanceBullets: the volley ordinal that created each captured bullet, so
    // the frame observer can decide the motion sample without searching the volley records.
    private readonly List<int> pressureVolleyOfBullet = new List<int>();
    private int pressureDispatchOrdinal, pressureLive, pressurePeak, pressureOverlapTransitions;
    private ProjectileCaseScriptClock pressureClock;
    private string pressureClockType;
    private int pressureFinalTick, pressureScriptTicksAtEnd;
    private bool pressureTicksCoverLifetime, pressureScheduleInterrupted, pressureDrained, pressureCompleteObserved;
    private float pressureLoadSeconds;
    private string pressureLoadFailure;
    private int pressureLoadFirstFrame, pressureLoadLastFrame;
    private int pressureLoadFrames, pressureLoadOver50, pressureLoadOver100, pressureLoadPeakCount;
    private float pressureLoadP50, pressureLoadP95, pressureLoadP99, pressureLoadMaximum;
    private int pressureMotionStride = 1;
    // The replicas the detailed motion measurement writes rows for, decided once at first sight
    // from the replica's real world ID (the same key the host samples by) instead of a per-frame
    // search. New replicas are admitted only while half of the bounded row series is unused, so
    // the replicas already admitted can always finish their rows.
    private readonly HashSet<uint> pressureReplicaSample = new HashSet<uint>();
    private bool pressureReplicaSampleClosed;
    // Index-aligned with instanceBullets: the native tick of the last row the host wrote for the
    // bullet, so a sampled bullet gets at most one row per native tick whatever the frame rate.
    private readonly List<int> pressureRowTick = new List<int>();

    // Selected by the admitted instance id plus the requested wave mode alone, so the dispatch in
    // ProjectileInstanceChecks and the per-frame branches never depend on a later parse.
    private bool BashelliskPressureMode
    {
        get
        {
            if (pressureResolved) return pressureMode;
            pressureResolved = true;
            string requested = Arg("-etgm-projectile-wave-mode");
            string mode = null;
            try { mode = ProjectileCaseWavePlan.ParseMode(requested); }
            catch (ArgumentException) { mode = null; }
            pressureMode = projectileInstanceId == PressureInstanceId && mode == ProjectileCaseWavePlan.ModeScriptOverlap;
            return pressureMode;
        }
    }

    // True when this run writes per-bullet detail: the resource identity snapshot at spawn and the
    // per-bullet trajectory rows with their per-tick checks. Every entry keeps writing it; only the
    // pressure entry's performance measurement omits it, so the low-overhead load measurement is
    // not diluted by the observer's own per-bullet work.
    private bool InstanceWritesBulletDetail
    {
        get { return !BashelliskPressureMode || pressureObservation == BashelliskPressurePlan.ObservationMotion; }
    }

    private string PressureExchangeRoot()
    {
        return Path.Combine(root, PressureReceiptFolder);
    }

    // The detailed motion sample key, shared by both peers: the product's real world ID.
    private bool PressureMotionSamples(uint worldId)
    {
        return pressurePlan != null && pressurePlan.MotionSamplesWorldId(worldId);
    }

    private IEnumerator BashelliskPressureInstanceChecks()
    {
        PlayerController player = null;
        float oldMaximum = 0f, oldHealth = 0f;
        bool healthAdjusted = false;
        try
        {
            int issue = int.Parse(Arg("-etgm-projectile-issue"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
            int waves = BashelliskPressurePlan.ParseWaveCount(Arg(PressureWavesArgument));
            pressureObservation = BashelliskPressurePlan.ParseObservation(Arg(PressureObservationArgument));
            projectileInstanceIssue = issue;
            player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
            InstanceFatal(player != null && player.healthHaver != null && player.CurrentRoom != null
                && player.CurrentRoom.area != null, "NOT_OBSERVED",
                "bashellisk pressure instance has a native current room");
            RoomHandler room = player.CurrentRoom;
            instanceRoomName = room.GetRoomName();
            if (ProjectileInstanceArena.Enabled)
            {
                // The pressure entry measures in the same deterministic fixture arena the accepted
                // single-wave entry uses; a room that is not that prototype fails the run instead
                // of falling back to a natural room.
                instanceArenaRequested = true;
                string arenaProblem;
                instanceArenaIdentityOk = ProjectileInstanceArena.Validate(room, out arenaProblem,
                    out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
                instanceArenaProblem = arenaProblem;
                instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
                ProjectileInstanceArena.CountGeneratedCells(room, out instanceArenaOpenCells, out instanceArenaTotalCells);
                instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
                instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
                Log("PROJECTILE-INSTANCE-ARENA room=" + instanceRoomName + " " + instanceArenaIdentity
                    + " roomIndex=" + instanceArenaRoomIndex.ToString(CultureInfo.InvariantCulture)
                    + " prototypeIndex=" + instanceArenaPrototypeIndex.ToString(CultureInfo.InvariantCulture)
                    + " entrance=" + (instanceArenaEntrance ? 1 : 0)
                    + " openCells=" + instanceArenaOpenCells.ToString(CultureInfo.InvariantCulture)
                    + "/" + instanceArenaTotalCells.ToString(CultureInfo.InvariantCulture)
                    + " layout=" + instanceArenaLayoutHash
                    + " identity=" + (instanceArenaIdentityOk ? 1 : 0)
                    + (instanceArenaIdentityOk ? "" : " problem=" + instanceArenaProblem));
                InstanceFatal(instanceArenaIdentityOk, "FAIL_ARENA",
                    "bashellisk pressure instance runs in the generated fixture arena: "
                    + (instanceArenaProblem ?? "identity verified"));
                InstanceFatal(instanceArenaEntrance, "FAIL_ARENA",
                    "bashellisk pressure instance arena is the generated entrance room room=" + instanceRoomName);
            }
            InstanceFatal(!player.healthHaver.PreventAllDamage, "NOT_OBSERVED",
                "bashellisk pressure instance keeps normal damage authority");
            Vector2 center = room.area.UnitCenter;
            instanceAxis = new Vector2(room.area.dimensions.x, room.area.dimensions.y).normalized;
            instancePerpendicular = new Vector2(-instanceAxis.y, instanceAxis.x);
            instanceFirePoint = center;
            oldMaximum = player.healthHaver.GetMaxHealth();
            oldHealth = player.healthHaver.GetCurrentHealth();
            AIActor prefab = EnemyDatabase.GetOrLoadByGuid(InstanceEnemyGuid);
            InstanceFatal(prefab != null, "NOT_OBSERVED", "Bashellisk pressure instance original enemy GUID resolves");
            BulletScriptSelector selector = null;
            string selectorSource = null;
            int attackBehaviors = 0;
            string failure = null;
            bool found = false, dry = false;
            try
            {
                found = FindInstanceSelector(prefab, out selector, out selectorSource, out attackBehaviors);
                instanceSelectorName = found ? selector.scriptTypeName : null;
                instanceSelectorSource = selectorSource;
                instanceAttackBehaviors = attackBehaviors;
                if (found) dry = DryRunInstanceScript(selector, out failure);
            }
            catch (Exception setupError)
            {
                failure = setupError.ToString();
            }
            InstanceFatal(found && dry, "NOT_OBSERVED", "original " + InstanceScriptType
                + " selector/dry run unavailable: " + (failure ?? "missing or ambiguous selector"));
            // The lane and the schedule both come from the measured original script: the required
            // clearance is the dry excursion plus a margin and the schedule's lifetime is the dry
            // tick count, so neither the arena bound nor the volley lifetime is hand-written here.
            instanceRequiredClearance = instanceDryExcursion + InstanceSafetyMargin;
            instanceArenaValidated = SelectInstanceLane(room);
            instancePerpendicular = new Vector2(-instanceAxis.y, instanceAxis.x);
            float perpendicularClearance = instanceObserverClearance;
            float playerOffset = Mathf.Clamp(perpendicularClearance * 0.5f, 1.5f, 5f);
            Vector2 observer = instanceFirePoint + instancePerpendicular * (role == "A" ? playerOffset : -playerOffset);
            Log("PROJECTILE-INSTANCE bashellisk-pressure arena room=" + instanceRoomName
                + " dimensions=" + room.area.dimensions.x + "x" + room.area.dimensions.y
                + " origin=" + Vec(instanceFirePoint) + " candidate=" + instanceLaneCandidate
                + " candidates=" + instanceLaneCandidates + " scans=" + instanceLaneScans
                + " axis=" + Vec(instanceAxis)
                + " positive=" + instancePositiveClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " negative=" + instanceNegativeClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " required=" + instanceRequiredClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " dryTicks=" + instanceDryTicks + " dryReverse=" + instanceDryReverseSegments
                + " selector=" + instanceSelectorName + " source=" + instanceSelectorSource
                + " behaviors=" + instanceAttackBehaviors
                + " observerOffset=" + playerOffset.ToString("F3", CultureInfo.InvariantCulture));
            InstanceFatal(instanceArenaValidated && perpendicularClearance >= 2f, "FAIL_ARENA",
                "bashellisk pressure fixed lane search has sufficient flight and observer clearance");
            healthAdjusted = true;
            RequestFixtureHealth();
            player.WarpToPoint(observer, false, true);
            if (role == "A")
            {
                try
                {
                    instanceActor = AIActor.Spawn(prefab, instanceFirePoint - instanceAxis * 1.5f, room, false,
                        AIActor.AwakenAnimationType.Default, false);
                }
                catch (Exception spawnError)
                {
                    instanceStatus = "NOT_OBSERVED";
                    Log("PROJECTILE-INSTANCE spawn-error " + spawnError);
                }
                InstanceFatal(instanceActor != null, "NOT_OBSERVED", "bashellisk pressure native bank actor spawned");
                BashelliskHeadController head = instanceActor.GetComponent<BashelliskHeadController>();
                InstanceFatal(head != null && instanceActor.bulletBank != null, "NOT_OBSERVED",
                    "bashellisk pressure native head and bullet bank");
                head.enabled = false;
                if (instanceActor.behaviorSpeculator != null) instanceActor.behaviorSpeculator.enabled = false;
                if (instanceActor.aiShooter != null) instanceActor.aiShooter.enabled = false;
                BashelliskIntroDoer intro = instanceActor.GetComponent<BashelliskIntroDoer>();
                if (intro != null) intro.enabled = false;
                GenericIntroDoer generic = instanceActor.GetComponent<GenericIntroDoer>();
                if (generic != null) generic.enabled = false;
                instanceActor.State = AIActor.ActorState.Normal;
                instanceActor.IsGone = false;
                instanceActorName = instanceActor.name;
                instanceBankName = instanceActor.bulletBank.name;
                Log("PROJECTILE-INSTANCE source prefab=" + instanceActorName + " bank=" + instanceBankName
                    + " guid=" + instanceActor.EnemyGuid + " head=" + head.name
                    + " disabled=head,behaviorSpeculator,aiShooter,intro");
            }
            if (role == "A")
            {
                WriteProjectileInstanceEvidence(null);
                yield return Wait("bashellisk pressure source registered by product", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == instanceActor)
                        { instanceActorNetworkId = Convert.ToInt32(entry.Key); return true; }
                    return false;
                }, 10f);
            }
            WriteProjectileInstanceEvidence("PENDING_OBSERVATION");
            yield return Barrier("projectile-instance-ready");
            yield return Barrier("projectile-instance-lane-" + instanceLaneCandidate.ToString(CultureInfo.InvariantCulture));
            instanceChecks.Clear();
            instanceEventRows.Clear();
            instanceFrameRows.Clear();
            instanceRows = 0;
            instanceDrops = 0;
            instancePhase = 1;
            instanceStarted = Time.realtimeSinceStartup;
            // The shared low-cost frame series the case driver also publishes: the series is armed
            // here (phase 1) so the idle tail and the load share one real, bounded probe series, and
            // the instance entry no longer depends on another driver having initialised it.
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseFrameDrops = 0;
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1);
            yield return new WaitForSeconds(2f);
            yield return Barrier("projectile-instance-idle");
            instancePositiveClearance = InstanceClearance(room, instanceFirePoint, instanceAxis);
            instanceNegativeClearance = InstanceClearance(room, instanceFirePoint, -instanceAxis);
            instanceArenaValidated = instancePositiveClearance >= instanceRequiredClearance
                && instanceNegativeClearance >= instanceRequiredClearance;
            InstanceFatal(instanceArenaValidated, "FAIL_ARENA", "bashellisk pressure final arena clearance positive="
                + instancePositiveClearance.ToString("F3", CultureInfo.InvariantCulture) + " negative="
                + instanceNegativeClearance.ToString("F3", CultureInfo.InvariantCulture) + " required="
                + instanceRequiredClearance.ToString("F3", CultureInfo.InvariantCulture) + " room=" + instanceRoomName);
            instancePhase = 2;
            instanceStarted = Time.realtimeSinceStartup;
            instanceObservationStartedTick = Stopwatch.GetTimestamp();
            BeginProjectileCasePhase(2);
            BashelliskPressurePlan plan = BashelliskPressurePlan.Create(waves, instanceDryTicks, seconds);
            pressurePlan = plan;
            pressureMotionStride = plan.MotionSampleStride;
            if (!Directory.Exists(PressureExchangeRoot())) Directory.CreateDirectory(PressureExchangeRoot());
            Log("PROJECTILE-INSTANCE bashellisk-pressure begin id=" + projectileInstanceId + " issue=" + issue
                + " seconds=" + seconds + " observation=" + pressureObservation
                + " waves=" + plan.waves + " volley=" + plan.volleySize + " targetBullets=" + plan.RequestedTotal
                + " spacing-ticks=" + plan.spacingTicks + " lifetime-ticks=" + plan.lifetimeTicks
                + " motion-sample-stride=" + plan.MotionSampleStride
                + " normal-damage=true original-bullet=true");
            if (role == "A")
            {
                // One real source object for the whole schedule: every volley re-initialises it, so
                // the schedule does not leak one source object per volley and every volley goes
                // through the same real BulletScriptSource creation path as the single-wave entry.
                instanceSourceObject = new GameObject("etgm-bashellisk-pressure-source");
                instanceSourceObject.transform.position = new Vector3(instanceFirePoint.x, instanceFirePoint.y, 0f);
                instanceSourceObject.transform.rotation = Quaternion.Euler(0f, 0f,
                    Mathf.Atan2(instanceAxis.y, instanceAxis.x) * Mathf.Rad2Deg + 90f);
                instanceSource = instanceSourceObject.AddComponent<BulletScriptSource>();
                instanceSource.BulletManager = instanceActor.bulletBank;
                instanceSource.BulletScript = selector;
                // The real bank event is subscribed for the whole load, exactly like the accepted
                // single-wave entry; the per-volley arming keeps non-volley spawns out of the record.
                instanceActor.bulletBank.OnBulletSpawned += OnInstanceBulletSpawned;
            }
            yield return Barrier(ProjectileCaseHandshake.StagePhase2Ready);
            yield return RunBashelliskPressureVolleys(plan);
            yield return ExchangeBashelliskPressureCompletion(plan);
            instancePhase = 3;
            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(3f);
            BashelliskPressureCollectChecks();
            WriteBashelliskPressureVolleyTiming();
            WriteBashelliskPressureFrameTiming();
            WriteProjectileInstanceEvidence(instanceFailures == 0 ? "OBSERVED_PENDING_CHECKS" : instanceStatus);
            yield return Barrier("projectile-instance-evidence");
            instanceStatus = instanceFailures == 0 ? "OBSERVED_REVIEW_REQUIRED" : instanceStatus;
            WriteProjectileInstanceEvidence(instanceStatus);
            Check(instanceFailures == 0, "bashellisk pressure native observation checks "
                + (instanceFirstFailure == null ? string.Empty : instanceFirstFailure));
            instancePhase = 0;
            yield return Barrier("projectile-instance-complete");
        }
        finally
        {
            BeginProjectileCasePhase(0);
            instancePhase = 0;
            if (pressureClock != null) { pressureClock.Stop(); pressureClock = null; }
            if (instanceStatus == null) instanceStatus = instanceObservationStartedTick == 0
                ? "NOT_OBSERVED" : "FAIL_OR_INTERRUPTED";
            try
            {
                if (instanceActor != null && instanceActor.bulletBank != null)
                    instanceActor.bulletBank.OnBulletSpawned -= OnInstanceBulletSpawned;
                instanceCaptureArmed = false;
                if (instanceSourceObject != null) UnityEngine.Object.Destroy(instanceSourceObject);
                instanceSourceObject = null;
                instanceSource = null;
                if (instanceActor != null) UnityEngine.Object.Destroy(instanceActor.gameObject);
                instanceActor = null;
                instanceClearanceTargets = null;
                if (healthAdjusted && player != null && player.healthHaver != null && player.healthHaver.IsAlive)
                {
                    player.healthHaver.SetHealthMaximum(oldMaximum);
                    player.healthHaver.ForceSetCurrentHealth(Mathf.Min(oldHealth, player.healthHaver.GetCurrentHealth()));
                }
            }
            finally
            {
                WriteProjectileInstanceEvidence(instanceStatus);
            }
        }
    }

    // One more real volley through the same native bank entry the product observes: the single
    // source object is re-initialised, which creates a fresh original script instance whose two
    // bullets are spawned by the actor's own bank. No bullet is created or moved by this fixture.
    private void FireBashelliskPressureVolley()
    {
        pressureDispatchOrdinal = pressureVolleys == null ? 0 : pressureVolleys.Count;
        int first = instanceBullets.Count;
        // Read before this volley exists: the honest overlap measure is how many of the run's own
        // bullets from earlier volleys were still alive, not a count that includes the two this
        // volley is about to create.
        int aliveBefore = pressureLive;
        instanceCaptureArmed = true;
        try { instanceSource.Initialize(); }
        finally { instanceCaptureArmed = false; }
        instanceRootEndedImmediately = instanceSource.IsEnded;
        BashelliskPressureVolley record = new BashelliskPressureVolley();
        record.wave = pressureDispatchOrdinal;
        record.count = instanceBullets.Count - first;
        record.first = first;
        record.tick = pressureClock == null ? -1 : pressureClock.Ticks;
        record.frame = Time.frameCount;
        record.qpc = Stopwatch.GetTimestamp();
        record.seconds = Time.realtimeSinceStartup - instanceStarted;
        record.aliveAtDispatch = aliveBefore;
        if (pressureVolleys.Count > 0)
        {
            // The real overlap: the previous volley's own bullets were still alive when this one
            // went out, measured from live identity and not extrapolated from the schedule.
            BashelliskPressureVolley previous = pressureVolleys[pressureVolleys.Count - 1];
            previous.aliveAtNextDispatch = aliveBefore;
            previous.overlappedWithPrevious = aliveBefore > 0;
            if (previous.overlappedWithPrevious) pressureOverlapTransitions++;
        }
        pressureVolleys.Add(record);
        InstanceRefreshWorldIds();
        bool named = pressureVolleys.Count == 1 || pressureVolleys.Count % PressureLogStride == 0
            || (pressurePlan != null && pressureVolleys.Count == pressurePlan.waves);
        if (pressureObservation == BashelliskPressurePlan.ObservationMotion || named)
            Log("PROJECTILE-INSTANCE bashellisk-pressure volley=" + record.wave + " native-created=" + record.count
                + " tick=" + record.tick + " frame=" + record.frame + " alive=" + pressureLive
                + " peak=" + pressurePeak);
    }

    // The dispatch loop. Only role A owns the actor, the bank and the schedule, so only role A
    // creates the native tick clock and fires; role B has no actor (the enemy exists only on the
    // host) and therefore no bank, and must never read instanceActor.bulletBank or wait on a volley
    // count it never grows. B stays in phase 2 observing the replicas and leaves only after it has
    // really read role A's completion receipt (see ExchangeBashelliskPressureCompletion), so both
    // peers end on their own bounded terms.
    private IEnumerator RunBashelliskPressureVolleys(BashelliskPressurePlan plan)
    {
        float started = Time.realtimeSinceStartup;
        pressureVolleys = new List<BashelliskPressureVolley>();
        pressureLoadFirstFrame = Time.frameCount;
        pressureLoadLastFrame = Time.frameCount;
        if (role != "A")
        {
            pressureClock = null;
            pressureClockType = null;
            pressureLoadSeconds = Time.realtimeSinceStartup - started;
            Log("PROJECTILE-INSTANCE bashellisk-pressure schedule-observer role=" + role
                + " waves=" + plan.waves + " volleys=0 actor=null");
            yield break;
        }
        pressureClock = ProjectileCaseScriptClock.Create(instanceActor.bulletBank, instanceFirePoint);
        if (!pressureClock.Ready)
            throw new InvalidOperationException("Native script clock unavailable: " + pressureClock.Error);
        pressureClockType = pressureClock.ScriptTypeName;
        Log("PROJECTILE-INSTANCE bashellisk-pressure schedule-clock script=" + pressureClockType);
        int lastTick = plan.FinalLifecycleTick;
        // Both bounds are real deadlines, not lifetimes: the dispatch deadline covers the schedule's
        // own expected length (the requested observation seconds only extend the observation, they
        // never truncate a volley), and the drain deadline covers the last volley's lifetime.
        float dispatchDeadline = started + plan.ExpectedSeconds + DrainGraceSeconds;
        float drainDeadline = started + Mathf.Max(plan.minimumSeconds, plan.ExpectedSeconds) + DrainGraceSeconds;
        while (true)
        {
            float elapsed = Time.realtimeSinceStartup - started;
            int tick = pressureClock.Ticks;
            pressureLoadLastFrame = Time.frameCount;
            bool sawAllWaves = pressureVolleys.Count >= plan.waves;
            bool lifetimeDone = tick >= lastTick;
            bool drainDone = InstanceAllPressureDrained();
            if (sawAllWaves && lifetimeDone && drainDone && elapsed >= plan.minimumSeconds) break;
            if (!sawAllWaves && Time.realtimeSinceStartup >= dispatchDeadline)
            {
                pressureScheduleInterrupted = true;
                pressureLoadFailure = "only " + pressureVolleys.Count + "/" + plan.waves
                    + " volleys dispatched within the schedule's bounded window; tick=" + tick;
                Log("PROJECTILE-INSTANCE bashellisk-pressure dispatch-timeout volleys="
                    + pressureVolleys.Count + "/" + plan.waves + " tick=" + tick);
                break;
            }
            if (sawAllWaves && lifetimeDone && !drainDone && Time.realtimeSinceStartup >= drainDeadline)
            {
                pressureScheduleInterrupted = true;
                pressureLoadFailure = "drain not observed within " + DrainGraceSeconds
                    + "s after the last volley's lifetime; still alive=" + PressureAliveCount();
                Log("PROJECTILE-INSTANCE bashellisk-pressure drain-timeout alive=" + PressureAliveCount()
                    + " tick=" + tick);
                break;
            }
            if (plan.WaveDue(pressureVolleys.Count, tick)) FireBashelliskPressureVolley();
            if (pressureLive > pressurePeak) pressurePeak = pressureLive;
            yield return null;
        }
        pressureScriptTicksAtEnd = pressureClock.Ticks;
        pressureFinalTick = lastTick;
        pressureTicksCoverLifetime = pressureScriptTicksAtEnd >= lastTick;
        pressureDrained = InstanceAllPressureDrained();
        pressureLoadSeconds = Time.realtimeSinceStartup - started;
        InstanceRefreshWorldIds();
        // The product registers each real host projectile on its own path; the wait for the last
        // registrations is bounded and does not extend the recorded load window, so a registration
        // that never arrives is reported by the ID check instead of being papered over here.
        float idDeadline = Time.realtimeSinceStartup + 2f;
        while (PressureUnresolvedIds() > 0 && Time.realtimeSinceStartup < idDeadline)
        {
            InstanceRefreshWorldIds();
            yield return null;
        }
        Log("PROJECTILE-INSTANCE bashellisk-pressure schedule-end waves=" + pressureVolleys.Count
            + "/" + plan.waves + " observed-seconds=" + pressureLoadSeconds.ToString("F3", CultureInfo.InvariantCulture)
            + " script-ticks=" + pressureScriptTicksAtEnd.ToString(CultureInfo.InvariantCulture)
            + " final-tick=" + pressureFinalTick.ToString(CultureInfo.InvariantCulture)
            + " ticks-cover-lifetime=" + pressureTicksCoverLifetime
            + " overlap-transitions=" + pressureOverlapTransitions + " peak-alive=" + pressurePeak
            + " drained=" + pressureDrained + " live=" + PressureAliveCount());
        // The clock is a counter, not part of the load: it is retired before the later drain checks
        // so it cannot appear in the projectile maps this entry inspects.
        if (pressureClock != null) { pressureClock.Stop(); pressureClock = null; }
    }

    private bool InstanceAllPressureDrained()
    {
        for (int i = 0; i < instanceBullets.Count; i++)
            if (instanceBullets[i] != null && !instanceEnded[i]) return false;
        return true;
    }

    // How many captured bullets the product has not registered a real host world ID for yet.
    private int PressureUnresolvedIds()
    {
        int unresolved = 0;
        for (int i = 0; i < instanceWorldIds.Count; i++)
            if (instanceWorldIds[i] == 0u) unresolved++;
        return unresolved;
    }

    // How many of this run's own bullets are still alive right now, from the real end events the
    // native termination hooks recorded; never a plan extrapolation.
    private int PressureAliveCount()
    {
        int alive = 0;
        for (int i = 0; i < instanceBullets.Count; i++)
            if (instanceBullets[i] != null && !instanceEnded[i]) alive++;
        return alive;
    }

    // How many projectiles the product itself still tracks for this role. Role A's own bullets are
    // in hostProjectileIds and role B's replicas in remoteProjectileIds; the receipt publishes it
    // and the observing peer waits for it to empty.
    private int PressureLiveWorldCount()
    {
        IDictionary ids = Field<IDictionary>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        if (ids == null) return 0;
        int live = 0;
        foreach (DictionaryEntry entry in ids)
        {
            Projectile projectile = entry.Key as Projectile;
            if (projectile == null) continue;
            if (projectile.gameObject == null || !projectile.gameObject.activeInHierarchy) continue;
            if (projectile.specRigidbody == null) continue;
            live++;
        }
        return live;
    }

    // The real two-peer completion. Role A publishes the completion it really produced (its volley
    // count, whether the last volley's measured lifetime elapsed and whether the world drained);
    // role B has no volleys of its own, so it waits -- bounded -- for role A's real file, reads it
    // back through the same exchange entry, confirms its own replicas drained, and writes its own
    // observer receipt. Both peers then read every peer's real file before the completion check, so
    // neither side's local idea of "the schedule is over" can complete the run.
    private IEnumerator ExchangeBashelliskPressureCompletion(BashelliskPressurePlan plan)
    {
        string exchangeRoot = PressureExchangeRoot();
        if (role == "A")
        {
            ProjectileCaseLoadComplete.Receipt receipt = new ProjectileCaseLoadComplete.Receipt {
                role = role,
                waves = pressureVolleys == null ? 0 : pressureVolleys.Count,
                expectedWaves = plan.waves,
                dispatched = instanceBullets.Count,
                peakAlive = pressurePeak,
                staticAlive = PressureLiveWorldCount(),
                wavesDispatched = pressureVolleys != null && pressureVolleys.Count >= plan.waves,
                lifetimeElapsed = pressureTicksCoverLifetime,
                drained = pressureDrained,
                receiptSeconds = PressureReceiptSeconds,
                qpc = Stopwatch.GetTimestamp()
            };
            ProjectileCaseReceiptExchange.Write(exchangeRoot, receipt, true);
            Log("PROJECTILE-INSTANCE bashellisk-pressure load-complete-sent volleys=" + receipt.waves
                + "/" + receipt.expectedWaves + " bullets=" + receipt.dispatched + " peak=" + receipt.peakAlive
                + " lifetime=" + receipt.lifetimeElapsed + " drained=" + receipt.drained + " qpc=" + receipt.qpc);
        }
        else
        {
            ProjectileCaseLoadComplete.Receipt authority;
            string readFailure;
            float readDeadline = Time.realtimeSinceStartup + PressureReceiptSeconds;
            while (!ProjectileCaseReceiptExchange.TryRead(exchangeRoot, "A", out authority, out readFailure))
            {
                pressureLoadLastFrame = Time.frameCount;
                if (!(readFailure == null || readFailure.StartsWith("no receipt file", StringComparison.Ordinal)))
                {
                    pressureLoadFailure = "authority receipt unreadable: " + readFailure;
                    Log("PROJECTILE-INSTANCE bashellisk-pressure load-complete-read-failed " + readFailure);
                    break;
                }
                if (Time.realtimeSinceStartup >= readDeadline)
                {
                    pressureLoadFailure = "authority receipt not received within " + PressureReceiptSeconds + "s";
                    Log("PROJECTILE-INSTANCE bashellisk-pressure load-complete-timeout waiting for A receipt");
                    break;
                }
                yield return null;
            }
            if (pressureLoadFailure == null)
            {
                // B's own drain is bounded and read from the product's replica map, so the receipt
                // it writes is its own real observation plus the authority's real numbers.
                float drainDeadline = Time.realtimeSinceStartup + PressureDrainSeconds;
                while (InstanceTrackedReplicasPresent() && Time.realtimeSinceStartup < drainDeadline)
                {
                    pressureLoadLastFrame = Time.frameCount;
                    yield return null;
                }
                bool replicaDrained = !InstanceTrackedReplicasPresent();
                pressureDrained = authority.drained && replicaDrained;
                pressureTicksCoverLifetime = authority.lifetimeElapsed;
                ProjectileCaseLoadComplete.Receipt observer = new ProjectileCaseLoadComplete.Receipt {
                    role = role,
                    waves = authority.waves,
                    expectedWaves = authority.expectedWaves,
                    dispatched = authority.dispatched,
                    peakAlive = pressurePeak,
                    staticAlive = PressureLiveWorldCount(),
                    wavesDispatched = authority.wavesDispatched,
                    lifetimeElapsed = authority.lifetimeElapsed,
                    drained = pressureDrained,
                    receiptSeconds = PressureReceiptSeconds,
                    qpc = Stopwatch.GetTimestamp()
                };
                ProjectileCaseReceiptExchange.Write(exchangeRoot, observer, false);
                Log("PROJECTILE-INSTANCE bashellisk-pressure load-complete-observed volleys=" + observer.waves
                    + "/" + observer.expectedWaves + " replica-drained=" + replicaDrained
                    + " observed=" + instanceReplicaOrder.Count + " peak=" + pressurePeak + " qpc=" + observer.qpc);
            }
        }
        yield return Barrier("projectile-instance-load-complete");
        ProjectileCaseLoadComplete completed = new ProjectileCaseLoadComplete(roles);
        string readAllFailure;
        bool settled = ProjectileCaseReceiptExchange.TryReadAll(exchangeRoot, completed, roles, out readAllFailure);
        pressureCompleteObserved = settled && completed.Complete;
        if (pressureLoadFailure == null) pressureLoadFailure = readAllFailure;
        if (!pressureCompleteObserved && pressureLoadFailure == null)
            pressureLoadFailure = "load-complete not established: " + completed.DescribePending();
        Log("PROJECTILE-INSTANCE bashellisk-pressure load-complete-exchange observed=" + pressureCompleteObserved
            + (pressureLoadFailure == null ? "" : " failure=" + pressureLoadFailure));
    }

    // The frame observation for this entry. Role A's detailed motion sample is one row per live
    // sampled bullet per frame with the per-tick continuity checks; the performance measurement
    // writes no per-bullet row at all and only advances the live/peak counters. Role B tracks every
    // replica it really saw (IDs, frames, axis span, removals) in both modes and writes per-frame
    // rows only for the deterministic motion sample.
    private void ObserveBashelliskPressureFrame()
    {
        if (role == "A")
        {
            if (InstanceWritesBulletDetail) ObserveBashelliskPressureBullets();
        }
        else
        {
            ObserveBashelliskPressureReplicas();
        }
        if (pressureLive > pressurePeak) pressurePeak = pressureLive;
    }

    private void ObserveBashelliskPressureBullets()
    {
        if (instanceBullets.Count == 0) return;
        InstanceRefreshWorldIds();
        float seconds = Time.realtimeSinceStartup - instanceStarted;
        for (int i = 0; i < instanceBullets.Count; i++)
        {
            Bullet bullet = instanceBullets[i];
            if (bullet == null || instanceEnded[i]) continue;
            if (i >= pressureVolleyOfBullet.Count || i >= instanceWorldIds.Count) continue;
            if (!PressureMotionSamples(instanceWorldIds[i])) continue;
            while (pressureRowTick.Count <= i) pressureRowTick.Add(int.MinValue);
            Projectile projectile = i < instanceProjectiles.Count ? instanceProjectiles[i] : null;
            int tickValue = bullet.Tick;
            float axis = Vector2.Dot(bullet.Position - instanceFirePoint, instanceAxis);
            bool alive = projectile != null;
            string rigidX = "-", rigidY = "-", rigidVX = "-", rigidVY = "-";
            string spriteX = "-", spriteY = "-", renderEnabled = "-";
            Vector2 rigid = Vector2.zero;
            if (alive)
            {
                rigid = projectile.specRigidbody.UnitCenter;
                rigidX = rigid.x.ToString("F5", CultureInfo.InvariantCulture);
                rigidY = rigid.y.ToString("F5", CultureInfo.InvariantCulture);
                rigidVX = projectile.specRigidbody.Velocity.x.ToString("F5", CultureInfo.InvariantCulture);
                rigidVY = projectile.specRigidbody.Velocity.y.ToString("F5", CultureInfo.InvariantCulture);
                Vector3 render = projectile.sprite != null ? projectile.sprite.transform.position : projectile.transform.position;
                spriteX = render.x.ToString("F5", CultureInfo.InvariantCulture);
                spriteY = render.y.ToString("F5", CultureInfo.InvariantCulture);
                renderEnabled = projectile.sprite != null && projectile.sprite.renderer != null
                    && projectile.sprite.renderer.enabled && projectile.gameObject.activeInHierarchy ? "1" : "0";
            }
            // At most one row per native tick, so the bounded series follows the measured lifetime
            // at any frame rate; the per-tick checks below still see every frame.
            if (tickValue != pressureRowTick[i] && instanceFrameRows.Count >= InstanceMaximumRows)
            {
                pressureRowTick[i] = tickValue;
                instanceDrops++;
            }
            else if (tickValue != pressureRowTick[i])
            {
                pressureRowTick[i] = tickValue;
                instanceRows++;
                instanceFrameRows.Add(role + "\tnative\t" + Time.frameCount + "\t"
                    + seconds.ToString("F4", CultureInfo.InvariantCulture)
                    + "\t" + instancePhase + "\t" + "volley" + pressureVolleyOfBullet[i].ToString(CultureInfo.InvariantCulture)
                    + "\t" + i + "\t" + instanceWorldIds[i].ToString(CultureInfo.InvariantCulture)
                    + "\t" + tickValue + "\t" + bullet.Speed.ToString("F5", CultureInfo.InvariantCulture)
                    + "\t" + bullet.Direction.ToString("F5", CultureInfo.InvariantCulture)
                    + "\t" + axis.ToString("F5", CultureInfo.InvariantCulture) + "\t-"
                    + "\t" + bullet.Position.x.ToString("F5", CultureInfo.InvariantCulture)
                    + "\t" + bullet.Position.y.ToString("F5", CultureInfo.InvariantCulture)
                    + "\t" + bullet.PredictedPosition.x.ToString("F5", CultureInfo.InvariantCulture)
                    + "\t" + bullet.PredictedPosition.y.ToString("F5", CultureInfo.InvariantCulture)
                    + "\t" + rigidX + "\t" + rigidY + "\t" + rigidVX + "\t" + rigidVY
                    + "\t" + spriteX + "\t" + spriteY + "\t" + renderEnabled
                    + "\t" + (bullet.Destroyed ? "1" : "0")
                    + "\t" + instanceWatchTicks.ToString(CultureInfo.InvariantCulture));
            }
            InstanceObserveBulletTick(i, bullet, tickValue, bullet.Position, alive, rigid);
        }
    }

    private void ObserveBashelliskPressureReplicas()
    {
        IDictionary ids = Field<IDictionary>("remoteProjectileIds");
        if (ids == null) return;
        float seconds = Time.realtimeSinceStartup - instanceStarted;
        int live = 0;
        instanceReplicaScratch.Clear();
        instanceReplicaPositions.Clear();
        foreach (DictionaryEntry entry in ids)
        {
            Projectile projectile = entry.Key as Projectile;
            if (projectile == null || projectile.specRigidbody == null) continue;
            uint id = Convert.ToUInt32(entry.Value);
            Vector2 position = projectile.specRigidbody.UnitCenter;
            instanceReplicaScratch.Add(projectile);
            instanceReplicaPositions.Add(position);
            live++;
            instanceReplicaLastPosition[id] = position;
            if (!instanceReplicaFirstFrame.ContainsKey(id))
            {
                instanceReplicaOrder.Add(id);
                instanceReplicaFirstFrame[id] = Time.frameCount;
                instanceReplicaRows[id] = 0;
                instanceReplicaReversals[id] = 0;
                instanceReplicaPreviousAxis[id] = 0f;
                instanceReplicaDirection[id] = 0;
                instanceReplicaMinimumAxis[id] = float.MaxValue;
                instanceReplicaMaximumAxis[id] = float.MinValue;
                if (pressureObservation == BashelliskPressurePlan.ObservationMotion && PressureMotionSamples(id))
                {
                    if (!pressureReplicaSampleClosed && instanceFrameRows.Count >= InstanceMaximumRows / 2)
                    {
                        pressureReplicaSampleClosed = true;
                        Log("PROJECTILE-INSTANCE bashellisk-pressure client-sample-closed rows=" + instanceFrameRows.Count
                            + " sampled=" + pressureReplicaSample.Count + " observed=" + instanceReplicaOrder.Count);
                    }
                    if (!pressureReplicaSampleClosed) pressureReplicaSample.Add(id);
                }
                RecordInstanceReplicaEvent(id, "replica_appear", position);
                if (pressureObservation == BashelliskPressurePlan.ObservationMotion)
                    Log("PROJECTILE-INSTANCE replica id=" + id + " frame=" + Time.frameCount + " position=" + Vec(position));
            }
            instanceReplicaLastFrame[id] = Time.frameCount;
            instanceReplicaRows[id] = instanceReplicaRows[id] + 1;
            float axis = Vector2.Dot(position - instanceFirePoint, instanceAxis);
            if (instanceReplicaRows[id] > 1)
            {
                int direction = axis > instanceReplicaPreviousAxis[id] + 0.0005f ? 1
                    : axis < instanceReplicaPreviousAxis[id] - 0.0005f ? -1 : 0;
                int previous;
                if (direction != 0 && instanceReplicaDirection.TryGetValue(id, out previous) && previous != 0 && direction != previous)
                    instanceReplicaReversals[id] = instanceReplicaReversals[id] + 1;
                if (direction != 0) instanceReplicaDirection[id] = direction;
            }
            instanceReplicaPreviousAxis[id] = axis;
            instanceReplicaMinimumAxis[id] = Mathf.Min(instanceReplicaMinimumAxis[id], axis);
            instanceReplicaMaximumAxis[id] = Mathf.Max(instanceReplicaMaximumAxis[id], axis);
            // The detailed motion measurement writes one row per sampled replica per frame; the
            // performance measurement writes none and keeps the same bookkeeping above.
            if (pressureObservation != BashelliskPressurePlan.ObservationMotion) continue;
            if (!pressureReplicaSample.Contains(id)) continue;
            if (instanceFrameRows.Count >= InstanceMaximumRows) instanceDrops++;
            else
            {
                instanceRows++;
                instanceFrameRows.Add(role + "\treplica\t" + Time.frameCount + "\t"
                    + seconds.ToString("F4", CultureInfo.InvariantCulture) + "\t" + instancePhase + "\t-"
                    + "\t-\t" + id.ToString(CultureInfo.InvariantCulture)
                    + "\t-\t" + projectile.specRigidbody.Velocity.magnitude.ToString("F5", CultureInfo.InvariantCulture)
                    + "\t-\t" + axis.ToString("F5", CultureInfo.InvariantCulture) + "\t-"
                    + "\t" + position.x.ToString("F5", CultureInfo.InvariantCulture)
                    + "\t" + position.y.ToString("F5", CultureInfo.InvariantCulture)
                    + "\t-\t-\t" + position.x.ToString("F5", CultureInfo.InvariantCulture)
                    + "\t" + position.y.ToString("F5", CultureInfo.InvariantCulture)
                    + "\t" + projectile.specRigidbody.Velocity.x.ToString("F5", CultureInfo.InvariantCulture)
                    + "\t" + projectile.specRigidbody.Velocity.y.ToString("F5", CultureInfo.InvariantCulture)
                    + "\t" + (projectile.sprite != null ? projectile.sprite.transform.position.x.ToString("F5", CultureInfo.InvariantCulture) : "-")
                    + "\t" + (projectile.sprite != null ? projectile.sprite.transform.position.y.ToString("F5", CultureInfo.InvariantCulture) : "-")
                    + "\t" + (projectile.sprite != null && projectile.sprite.renderer != null
                        && projectile.sprite.renderer.enabled && projectile.gameObject.activeInHierarchy ? "1" : "0")
                    + "\t-\t" + instanceWatchTicks.ToString(CultureInfo.InvariantCulture));
            }
        }
        for (int i = 0; i < instanceReplicaOrder.Count; i++)
        {
            uint id = instanceReplicaOrder[i];
            if (instanceReplicaRemoved.Contains(id) || instanceReplicaLastFrame[id] == Time.frameCount) continue;
            instanceReplicaRemoved.Add(id);
            Vector2 position;
            if (!instanceReplicaLastPosition.TryGetValue(id, out position)) position = Vector2.zero;
            RecordInstanceReplicaEvent(id, "replica_remove", position);
            if (pressureObservation == BashelliskPressurePlan.ObservationMotion)
                Log("PROJECTILE-INSTANCE replica-remove id=" + id + " frame=" + Time.frameCount);
        }
        if (live > 0 || instanceReplicaOrder.Count > 0) pressureLive = live;
    }

    // Every volley keeps the original configured geometry: the two bullets are the original dry-run
    // relative directions against the same fire rotation, and their tick-zero speeds are the
    // original ones. The real end of each bullet is the script's own Vanish; a collision end is a
    // real arena failure, not an accepted ending.
    private bool PressureVolleyGeometryMatches()
    {
        if (pressureVolleys == null || instanceDryDirections == null || instanceDryInitialSpeeds == null) return false;
        if (instanceDryDirections.Length != BashelliskPressurePlan.VolleySize) return false;
        float baseAngle = Mathf.Atan2(instanceAxis.y, instanceAxis.x) * Mathf.Rad2Deg + 90f;
        for (int v = 0; v < pressureVolleys.Count; v++)
        {
            BashelliskPressureVolley record = pressureVolleys[v];
            if (record.count != BashelliskPressurePlan.VolleySize) return false;
            for (int j = 0; j < record.count; j++)
            {
                int i = record.first + j;
                if (i >= instanceBullets.Count || i >= instanceInitialDirection.Count) return false;
                float expected = baseAngle + instanceDryDirections[j];
                if (Mathf.Abs(Mathf.DeltaAngle(instanceInitialDirection[i], expected)) > 0.001f) return false;
                if (Mathf.Abs(instanceInitialSpeed[i] - instanceDryInitialSpeeds[j]) > 0.0001f) return false;
                if (instanceInitialTick[i] != 0) return false;
            }
        }
        return pressureVolleys.Count > 0;
    }

    private void BashelliskPressureCollectChecks()
    {
        BashelliskPressureStatistics();
        int waves = pressurePlan == null ? 0 : pressurePlan.waves;
        int volleySize = BashelliskPressurePlan.VolleySize;
        int expected = pressurePlan == null ? 0 : pressurePlan.RequestedTotal;
        int volleys = pressureVolleys == null ? 0 : pressureVolleys.Count;
        int ended = 0, vanished = 0, collided = 0, identified = 0;
        for (int i = 0; i < instanceBullets.Count; i++)
        {
            if (i < instanceWorldIds.Count && instanceWorldIds[i] != 0u) identified++;
            if (!instanceEnded[i]) continue;
            ended++;
            if (instanceEnds[i] == "script_vanish") vanished++;
            else if (instanceEnds[i].Contains("HitRigidbody") || instanceEnds[i].Contains("HitTile")) collided++;
        }
        if (role == "A")
        {
            InstanceCheck(pressurePlan != null,
                "the pressure schedule was created from the measured original script lifetime", "NOT_OBSERVED");
            InstanceCheck(volleys == waves && waves > 0,
                "every requested volley was really dispatched volleys=" + volleys + "/" + waves, "NOT_OBSERVED");
            InstanceCheck(instanceBullets.Count == expected && expected > 0,
                "the source really produced " + volleySize + " native bullets per volley total=" + instanceBullets.Count
                + " expected=" + expected, "NOT_OBSERVED");
            bool counts = pressureVolleys != null && pressureVolleys.Count > 0;
            for (int v = 0; counts && v < pressureVolleys.Count; v++)
                if (pressureVolleys[v].count != volleySize) counts = false;
            InstanceCheck(counts, "every volley produced exactly " + volleySize
                + " native bullets through the real bank", "NOT_OBSERVED");
            bool types = instanceBullets.Count > 0;
            for (int i = 0; i < instanceBullets.Count && types; i++)
                types = instanceBullets[i] != null && instanceBullets[i].GetType().DeclaringType != null
                    && instanceBullets[i].GetType().DeclaringType.Name == InstanceScriptType;
            InstanceCheck(types, "every native bullet is an original " + InstanceScriptType + " instance", "NOT_OBSERVED");
            InstanceCheck(identified == expected && expected > 0,
                "every native bullet has a real host world ID identified=" + identified + "/" + expected, "NOT_OBSERVED");
            InstanceCheck(PressureVolleyGeometryMatches(),
                "every volley keeps the original relative directions and tick-zero speeds", "FAIL_SCRIPT_PROFILE");
            InstanceCheck(ended == expected && expected > 0,
                "every native bullet reached a real end event ended=" + ended + "/" + expected, "NOT_OBSERVED");
            InstanceCheck(vanished == expected && expected > 0,
                "every native bullet ended through the real script Vanish vanished=" + vanished
                + " collided=" + collided, "FAIL_ARENA");
            InstanceCheck(pressurePeak >= volleySize * 2,
                "the repeated volleys really overlapped alive-peak=" + pressurePeak
                + " overlap-transitions=" + pressureOverlapTransitions, "NOT_OBSERVED");
            if (pressureObservation == BashelliskPressurePlan.ObservationMotion)
            {
                int sampled = 0, mismatches = 0, teleports = 0, reversals = 0, outside = 0;
                for (int i = 0; i < instanceBullets.Count; i++)
                {
                    if (i >= pressureVolleyOfBullet.Count || i >= instanceWorldIds.Count) break;
                    if (!PressureMotionSamples(instanceWorldIds[i])) continue;
                    sampled++;
                    if (instanceProfileRows[i] <= 1 || instanceProfileMismatch[i] != 0) mismatches++;
                    teleports += instanceTeleports[i];
                    if (instanceReverseSegments[i] != instanceDryReverseSegments) reversals++;
                    float clearance = Vector2.Dot(instanceFlights[i], instanceAxis) > 0f
                        ? instancePositiveClearance : instanceNegativeClearance;
                    if (instanceExcursion[i] + InstanceSafetyMargin > clearance) outside++;
                }
                Log("PROJECTILE-INSTANCE bashellisk-pressure motion-sample key=worldId%stride stride="
                    + (pressurePlan == null ? 0 : pressurePlan.MotionSampleStride)
                    + " volleys=" + (pressurePlan == null ? 0 : pressurePlan.MotionSampledVolleys)
                    + " bullets=" + sampled + " rows=" + instanceRows);
                InstanceCheck(sampled > 0 && mismatches == 0, "every sampled bullet matches the original per-tick profile sampled="
                    + sampled + " mismatches=" + mismatches + " rows=" + instanceRows, "FAIL_SCRIPT_PROFILE");
                InstanceCheck(teleports == 0, "every sampled bullet keeps continuous motion at zero speed and reversals teleports="
                    + teleports, "FAIL_SCRIPT_PROFILE");
                InstanceCheck(reversals == 0, "every sampled bullet shows the original " + instanceDryReverseSegments
                    + " reverse phases reversals=" + reversals, "FAIL_SCRIPT_PROFILE");
                InstanceCheck(outside == 0, "every sampled bullet stayed inside its measured lane excursion outside="
                    + outside, "FAIL_ARENA");
            }
        }
        else
        {
            InstanceCheck(instanceReplicaOrder.Count > 0,
                "client observed real replica world IDs observed=" + instanceReplicaOrder.Count, "NOT_OBSERVED");
            int drained = 0;
            for (int i = 0; i < instanceReplicaOrder.Count; i++)
                if (instanceReplicaRemoved.Contains(instanceReplicaOrder[i])) drained++;
            InstanceCheck(instanceReplicaOrder.Count > 0 && drained == instanceReplicaOrder.Count,
                "client replicas drained after the source ended drained=" + drained
                + "/" + instanceReplicaOrder.Count, "NOT_OBSERVED");
            InstanceCheck(pressurePeak > 0, "client observed a real simultaneous-alive peak peakAlive="
                + pressurePeak, "NOT_OBSERVED");
        }
        InstanceCheck(instanceDrops == 0, "bounded observation rows have no overflow drops=" + instanceDrops, "NOT_OBSERVED");
        InstanceCheck(!pressureScheduleInterrupted, "the volley schedule drained inside its bounded window"
            + (pressureScheduleInterrupted ? ": " + pressureLoadFailure : string.Empty), "NOT_OBSERVED");
        InstanceCheck(pressureTicksCoverLifetime, "the native tick clock really covered the last volley's measured lifetime ticks="
            + pressureScriptTicksAtEnd + "/" + pressureFinalTick, "NOT_OBSERVED");
        InstanceCheck(pressureDrained, "the load really drained after the last volley's lifetime", "NOT_OBSERVED");
        InstanceCheck(pressureCompleteObserved, "both peers' load-complete receipts were read back from the shared directory"
            + (pressureLoadFailure == null ? string.Empty : ": " + pressureLoadFailure), "NOT_OBSERVED");
    }

    // The load-window frame statistics, from the shared low-overhead probe series. The window is
    // delimited by the real frames the dispatch loop recorded, so a slow phase transition is never
    // read as load cost and the idle tail never dilutes the load distribution.
    private void BashelliskPressureStatistics()
    {
        List<float> load = new List<float>();
        if (projectileCaseFrames != null)
        {
            for (int i = 0; i < projectileCaseFrames.Count; i++)
            {
                ProjectileCaseFrame frame = projectileCaseFrames[i];
                if (frame.phase != 2) continue;
                if (frame.frame < pressureLoadFirstFrame || frame.frame > pressureLoadLastFrame) continue;
                load.Add(frame.ms);
                if (frame.ms > 50f) pressureLoadOver50++;
                if (frame.ms > 100f) pressureLoadOver100++;
                if (frame.count > pressureLoadPeakCount) pressureLoadPeakCount = frame.count;
            }
        }
        load.Sort();
        pressureLoadFrames = load.Count;
        pressureLoadP50 = ProjectileCasePercentile(load, .5f);
        pressureLoadP95 = ProjectileCasePercentile(load, .95f);
        pressureLoadP99 = ProjectileCasePercentile(load, .99f);
        pressureLoadMaximum = load.Count == 0 ? 0f : load[load.Count - 1];
    }

    // The per-volley schedule as it really ran: native tick, Unity frame, QPC, how many bullets the
    // volley created and how many of this run's bullets were still alive when it went out and when
    // the next one did. This is the reviewable record behind the receipt's counts.
    private void WriteBashelliskPressureVolleyTiming()
    {
        if (pressureVolleys == null) return;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "bashellisk-pressure-volleys.tsv")))
        {
            writer.WriteLine("wave\tcount\ttick\tframe\tqpc\tseconds\taliveAtDispatch\taliveAtNextDispatch\toverlappedWithPrevious");
            for (int i = 0; i < pressureVolleys.Count; i++)
            {
                BashelliskPressureVolley record = pressureVolleys[i];
                writer.WriteLine(record.wave + "\t" + record.count + "\t" + record.tick + "\t" + record.frame
                    + "\t" + record.qpc + "\t" + record.seconds.ToString("F4", CultureInfo.InvariantCulture)
                    + "\t" + record.aliveAtDispatch + "\t" + record.aliveAtNextDispatch
                    + "\t" + (record.overlappedWithPrevious ? "1" : "0"));
            }
        }
    }

    // The shared low-cost frame series, published for this entry in both observation modes: one row
    // per probe interval, with the interval's real load-window membership. The series itself is
    // collected by the same ObserveProjectileCaseFrame the case driver uses; nothing here writes a
    // per-bullet trajectory row.
    private void WriteBashelliskPressureFrameTiming()
    {
        if (projectileCaseFrames == null) return;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "bashellisk-pressure-frames.tsv")))
        {
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick"
                + "\tinLoadWindow\tstartPhase\tendPhase\tstartGc0");
            for (int i = 0; i < projectileCaseFrames.Count; i++)
            {
                ProjectileCaseFrame frame = projectileCaseFrames[i];
                bool inLoad = frame.phase == 2 && frame.frame >= pressureLoadFirstFrame
                    && frame.frame <= pressureLoadLastFrame;
                writer.WriteLine(frame.seconds.ToString("F4", CultureInfo.InvariantCulture) + "\t" + frame.phase
                    + "\t" + frame.ms.ToString("F4", CultureInfo.InvariantCulture) + "\t" + frame.count + "\t" + frame.gc0
                    + "\t" + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick
                    + "\t" + (inLoad ? "1" : "0")
                    + "\t" + frame.startPhase + "\t" + frame.endPhase + "\t" + frame.startGc0);
            }
        }
    }
}

// One dispatched volley of the pressure schedule: the native tick and Unity frame it went out on,
// how many bullets it really created through the bank, where those bullets sit in the capture
// order, and how many of this run's own bullets were still alive when it was dispatched and when
// the next one was. The alive numbers come from real end events, not from the schedule.
public sealed class BashelliskPressureVolley
{
    public int wave, count, first, tick, frame;
    public long qpc;
    public float seconds;
    public int aliveAtDispatch, aliveAtNextDispatch;
    public bool overlappedWithPrevious;
}

// The pressure schedule. It is plain managed code with no Unity or game type in it, so the same
// class can be compiled and run by the option test as real code: `waves` volleys of the original
// two-bullet script go out on a native BulletScript tick clock, `spacingTicks` apart, and each
// volley's bullets live the lifetime the entry's dry run measured. The spacing is deliberately
// below the lifetime, so consecutive volleys really overlap instead of being a slow sequence.
public sealed class BashelliskPressurePlan
{
    public const string ObservationMotion = "motion";
    public const string ObservationPerformance = "performance";
    public const int DefaultWaves = 256;
    public const int MaximumWaves = 4096;
    // The original script fires exactly two bullets (BashelliskSideWave1.Top: Fire at -90 and +90).
    // A different count means the configured selector is not this class, and the dry run refuses it.
    public const int VolleySize = 2;
    // The volley spacing in native ticks. 8 ticks is 0.133s at the engine's 60 ticks/s and it is
    // far below the measured lifetime, so the load is a real overlap of ~26 volleys while every
    // volley still goes out as its own original script execution.
    public const int SpacingTicks = 8;
    // The detailed motion observation's per-bullet trajectory rows are the expensive part of the
    // Motion measurement, so the sample is bounded by this row budget and the stride is derived
    // from the measured lifetime instead of being hand-picked.
    public const int MotionRowBudget = 52000;

    public readonly int waves, spacingTicks, lifetimeTicks, volleySize;
    // Overlap only: a floor on how long the observation window stays open. It never truncates the
    // schedule; the schedule's own last lifetime tick and the drain decide when the volleys end.
    public readonly float minimumSeconds;

    private BashelliskPressurePlan(int waves, int spacingTicks, int lifetimeTicks, int volleySize, float minimumSeconds)
    {
        this.waves = waves;
        this.spacingTicks = spacingTicks;
        this.lifetimeTicks = lifetimeTicks;
        this.volleySize = volleySize;
        this.minimumSeconds = minimumSeconds;
    }

    // An unset value is the admitted default wave count; an unknown or out-of-range value is
    // refused instead of being silently clamped, so a typo cannot quietly run a different load.
    public static int ParseWaveCount(string requested)
    {
        if (String.IsNullOrEmpty(requested)) return DefaultWaves;
        int parsed;
        if (!int.TryParse(requested, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
            throw new ArgumentException("Bashellisk pressure wave count is not an integer: " + requested);
        if (parsed < 1 || parsed > MaximumWaves)
            throw new ArgumentOutOfRangeException("requested",
                "Bashellisk pressure wave count is out of range: " + requested);
        return parsed;
    }

    // The observation mode selects whether per-bullet trajectory rows and per-bullet resource
    // identity are written. An unset value is the low-overhead performance measurement; an unknown
    // value is refused instead of being treated as either mode.
    public static string ParseObservation(string requested)
    {
        if (String.IsNullOrEmpty(requested)) return ObservationPerformance;
        if (requested == ObservationMotion) return ObservationMotion;
        if (requested == ObservationPerformance) return ObservationPerformance;
        throw new ArgumentException("Unknown bashellisk pressure observation '" + requested
            + "'; use '" + ObservationMotion + "' or '" + ObservationPerformance + "'.");
    }

    public static BashelliskPressurePlan Create(int waves, int lifetimeTicks, float seconds)
    {
        if (waves < 1 || waves > MaximumWaves) throw new ArgumentOutOfRangeException("waves");
        if (lifetimeTicks < 1)
            throw new ArgumentOutOfRangeException("lifetimeTicks",
                "The measured original lifetime must be at least one native tick.");
        if (SpacingTicks >= lifetimeTicks)
            throw new InvalidOperationException("The pressure schedule cannot overlap: " + SpacingTicks
                + " tick spacing is not below the measured " + lifetimeTicks + "-tick lifetime.");
        return new BashelliskPressurePlan(waves, SpacingTicks, lifetimeTicks, VolleySize, seconds);
    }

    // The target of the run: the original double volley fired `waves` times.
    public int RequestedTotal { get { return volleySize * waves; } }

    // True while volley index `nextWave` (zero based) is due at the given native script tick.
    public bool WaveDue(int nextWave, int tick)
    {
        if (nextWave >= waves) return false;
        return tick >= nextWave * spacingTicks;
    }

    // The tick the whole schedule is over at: the last volley's dispatch tick plus the measured
    // lifetime, so the final volley has really lived out its bullets rather than only been fired.
    public int FinalLifecycleTick { get { return (waves - 1) * spacingTicks + lifetimeTicks; } }

    public float ExpectedSeconds { get { return FinalLifecycleTick / 60f; } }

    // One in `stride` of the load is sampled by the detailed motion observation. Derived from the
    // real measured lifetime and the fixed row budget (one row per native tick per sampled bullet),
    // so the host sample can never overflow the bounded row series and a larger wave count only
    // widens the stride.
    public int MotionSampleStride
    {
        get
        {
            int lifetime = lifetimeTicks < 1 ? 1 : lifetimeTicks;
            int perVolley = volleySize < 1 ? 1 : volleySize;
            int sampledBulletBudget = MotionRowBudget / lifetime;
            int sampledVolleys = sampledBulletBudget / perVolley;
            if (sampledVolleys < 1) return waves;
            return Math.Max(1, (int)Math.Ceiling(waves / (double)sampledVolleys));
        }
    }

    public bool MotionSamplesVolley(int wave)
    {
        int stride = MotionSampleStride;
        if (stride <= 1) return true;
        return wave % stride == 0;
    }

    // The sample key both peers share: the product's real world ID of the bullet. It keeps the same
    // 1/stride fraction of the load as the volley stride, so the row budget above still holds, and
    // the host's sampled trajectories and the client's sampled replicas are the same bullets.
    public bool MotionSamplesWorldId(uint worldId)
    {
        if (worldId == 0u) return false;
        int stride = MotionSampleStride;
        return stride <= 1 || worldId % (uint)stride == 0u;
    }

    public int MotionSampledVolleys
    {
        get
        {
            int stride = MotionSampleStride;
            if (stride <= 1) return waves;
            return (waves + stride - 1) / stride;
        }
    }

    public string Describe()
    {
        return "script-overlap " + waves.ToString(CultureInfo.InvariantCulture) + " volleys of "
            + volleySize.ToString(CultureInfo.InvariantCulture) + " original bullets (target "
            + RequestedTotal.ToString(CultureInfo.InvariantCulture) + "), "
            + spacingTicks.ToString(CultureInfo.InvariantCulture) + "-tick spacing, "
            + lifetimeTicks.ToString(CultureInfo.InvariantCulture) + "-tick measured lifetime, final tick "
            + FinalLifecycleTick.ToString(CultureInfo.InvariantCulture) + ", minimum "
            + minimumSeconds.ToString("F2", CultureInfo.InvariantCulture) + "s observation";
    }
}
