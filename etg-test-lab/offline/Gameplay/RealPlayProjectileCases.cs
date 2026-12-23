using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Brave.BulletScript;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private string projectileCaseName;
    private bool ProjectileCaseMode { get { return !String.IsNullOrEmpty(projectileCaseName); } }
    private struct ProjectileCaseFrame
    {
        // ms is the Stopwatch interval between two consecutive LateUpdate probe samples
        // (startTick to endTick), not the labelled Update's own duration.  startTick is
        // always a tick a probe sample really reported: a series that has no baseline yet
        // publishes no interval at all instead of inventing a zero start.  startPhase is
        // the phase that was current when the interval opened and endPhase (always equal
        // to the published phase column) the one current when it closed, so an interval
        // that contains a phase switch names both of its real phases.  startGc0 is the
        // GC baseline the interval opened with and gc0 the value it closed with.
        public float seconds, ms;
        public int count, gc0, phase, frame, startPhase, endPhase, startGc0;
        public long startTick, endTick;
    }
    [Serializable]
    private sealed class ProjectileCaseEvidence
    {
        public string caseId, role, status, boundary;
        public int issue, requestedCount, sourceCreated, peakCount, targetFps, frames, gc0, framesOver50, framesOver100;
        // frameObservationDrops: bounded frame-buffer overflow. heapObservationDrops:
        // heap intervals not recorded (capacity, phase ended, or observer failure).
        public int uniqueWorldIds, lifecycleObservationDrops, heapObservationDrops, frameObservationDrops;
        public float seconds, p50Ms, p95Ms, p99Ms, maximumMs, idleP95Ms, fixtureHealth;
        public bool motionTrace, allocationTrace, nativeBulletScript, collisionAndDamageUnmodified;
        // g166 wave schedule identity and the overlap this run really produced.  waveMode is
        // the mode that actually ran (not the requested one); waveCount says how many waves
        // went out; waveSpacingTicks/waveLifetimeTicks are the schedule's own native tick
        // units; overlapTransitions counts the consecutive dispatches that really overlapped
        // by live bullet identity; peakConcurrentWaves is the most waves whose bullets were
        // still alive in the world at one dispatch.  peakConcurrentBullets is the most of
        // this run's own bullet identities ever alive at once.
        public string waveMode, waveSchedule;
        public int waveCount, waveSpacingTicks, waveLifetimeTicks, requestedTotal;
        public int orderCount, drained, overlapTransitions, peakConcurrentWaves, peakConcurrentBullets;
        // g166: the schedule clock is a real native Brave.BulletScript.Script spawned through
        // the bank's own creation entry and advanced by the engine, and its ticks are read from
        // Bullet.Tick rather than counted per coroutine frame.  scheduleClock is the script type
        // that really ran; finalTick is the native tick the last wave's lifetime completed at;
        // scriptTicksAtEnd is what the clock had run when the schedule closed, and
        // scriptTicksCoverLifetime says the clock really reached the last wave's full 180-tick
        // lifetime instead of the loop ending early.
        public string scheduleClock;
        public int finalTick, scriptTicksAtEnd, elapsedScriptTicks;
        public bool scriptTicksCoverLifetime;
        // g166: two distinguishable windows.  The phase-2 window is the whole time the case
        // spent observing (phase switches in and out included); the load window is only the
        // part where the case's own bullets could exist (schedule open .. last lifetime
        // elapsed).  Their frame identities and percentiles are published separately so a
        // slow phase-2 transition cannot be read as load cost, and vice versa.
        public int phase2FirstFrame, phase2LastFrame, loadFirstFrame, loadLastFrame;
        public float phase2Seconds, loadSeconds, loadP50Ms, loadP95Ms, loadP99Ms, loadMaximumMs;
        public int loadFrames, loadFramesOver50, loadFramesOver100, loadPeakCount;
        // g166: the load-complete exchange.  Peer B may only leave phase 2 after peer A has
        // really confirmed the schedule ran and the last wave drained; loadCompleteObserved is
        // what this peer's own receipt established, and loadCompleteShared is the receipt the
        // peer sent, so a timeout or interruption is visible instead of a fabricated exit.
        public bool loadCompleteObserved, loadCompleteShared, loadDrained, scheduleInterrupted;
        public string loadCompletePending, loadCompleteFailure;
        // g190: which venue this run really measured in, per peer. arenaRequested is the launch's own
        // request (the argument the fixture arena was installed from); arenaValidated and the
        // identity/index fields come from the fixture arena's real identity check at the case room;
        // roomName is the room the case actually used either way. Requested and really used are
        // separate fields, so an arena request that was not established on this peer cannot be read
        // as a natural-room pass, and a natural-room run cannot borrow an arena identity.
        public bool arenaRequested, arenaValidated;
        public string arenaIdentity, arenaProblem, roomName;
        public int arenaRoomIndex, arenaPrototypeIndex;
    }
    private List<ProjectileCaseFrame> projectileCaseFrames;
    private IDictionary projectileCaseMap;
    private long projectileCasePreviousTick;
    private bool projectileCaseHasBaseline;
    private int projectileCasePreviousGc0, projectileCaseIntervalPhase;
    private int projectileCasePhase, projectileCaseCreated, projectileCaseFrameDrops;
    private float projectileCaseStarted;
    // g166: the selected wave mode, the independent phase-2 handshake peer A waits on, the
    // load-complete exchange both peers settle before phase 2 closes, the recorded dispatch of
    // every wave and the overlap the run really produced from live bullet identity.
    // g166: how long the overlap schedule may keep waiting for the world to finish emptying
    // after the last wave's lifetime has elapsed.  A bullet that never retires must end the run
    // as an honest interruption instead of hanging the case, so this is a bounded grace period,
    // not a second lifetime.
    private const float DrainGraceSeconds = 20f;
    // g170: how long the observing peer waits for the schedule authority's real receipt file
    // before it declares an honest interruption.  It is a bounded wait, not a second lifetime, so a
    // missing counterpart ends the case instead of hanging it.
    private const float LoadCompleteReceiptSeconds = 60f;
    private string waveMode;
    private ProjectileCaseHandshake waveHandshake;
    private ProjectileCaseLoadComplete waveLoadComplete;
    private List<ProjectileCaseWaveRecord> waveRecords;
    private int overlapObserved;
    // The plan the driver really ran, kept so the evidence record describes the schedule that
    // produced these numbers instead of re-deriving it from the request.
    private ProjectileCaseWavePlan activePlan;
    private int projectileCasePeakConcurrentWaves, projectileCasePeakConcurrentBullets;
    // g166: the native script-tick clock and the two window identities.  The clock is a real
    // BulletScriptSource/Script; the windows keep the phase-2 observation span and the load
    // span separately so their frame distributions cannot be mixed.
    private ProjectileCaseScriptClock waveClock;
    private string waveClockType;
    private int waveFinalTick, waveScriptTicksAtEnd;
    private bool waveTicksCoverLifetime, waveScheduleInterrupted, waveLoadDrained;
    private bool waveLoadCompleteObserved, waveLoadCompleteShared;
    private string waveLoadCompletePending, waveLoadCompleteFailure;
    private int wavePhase2FirstFrame, wavePhase2LastFrame, waveLoadFirstFrame, waveLoadLastFrame;
    private float wavePhase2Seconds, waveLoadSeconds;
    // g166: the bullets this run itself created, so the live count and the drain describe this
    // case's load rather than every projectile that happens to be in the session.
    private HashSet<Projectile> waveOwnBullets;
    // g190: the venue this case really measured in. caseArenaRequested is the launch's own arena
    // request (the fixture arena was installed before Awake returned, or the probe exited instead);
    // the remaining fields are the fixture's real identity check at the case room, kept so the
    // requested venue and the really used venue are both published and never the same field.
    private bool caseArenaRequested, caseArenaValidated;
    private string caseArenaIdentity, caseArenaProblem, caseArenaRoomName;
    private int caseArenaRoomIndex = -1, caseArenaPrototypeIndex = -1;

    // The one place a case phase begins, shared by the live case driver and the offline
    // observation fixture.  A switch between the phases 1/2/3 keeps the observation series
    // open: the interval that contains the switch keeps its real start tick, its real start
    // phase and its real GC baseline, so the frame that carries the switch (the case's
    // first wave) is published once instead of being dropped.  Phase 0 is the closed state
    // the driver's finally leaves behind, and a series never spans it: the next series arms
    // a new baseline at its first sample, because there is no earlier real tick to close an
    // interval with and a fabricated one would be published as an interval that never
    // happened.
    private void BeginProjectileCasePhase(int phase)
    {
        bool freshSeries = phase == 0 || projectileCasePhase == 0;
        // The bounded series is allocated here, at the one place a case phase begins, instead of
        // being left to each entry: an entry that opens a phase through this method is exactly
        // the entry that will sample through ObserveProjectileCaseFrame, so opening a phase always
        // leaves a real buffer behind and the sampler can never dereference the field before an
        // entry has assigned it.  The case driver and the other entries that preallocate their own
        // 20000-capacity buffer keep it, because the buffer is only created while it is still
        // absent; this is what lets the red-shotgun and boomerang instance entries, which open a
        // phase without assigning the field, still publish their frame series instead of throwing
        // once per LateUpdate and freezing the heartbeat.
        if (projectileCaseFrames == null) projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
        projectileCasePhase = phase;
        if (!freshSeries) return;
        projectileCasePreviousTick = 0;
        projectileCasePreviousGc0 = 0;
        projectileCaseHasBaseline = false;
        projectileCaseIntervalPhase = phase;
    }

    private void ObserveProjectileCaseFrame(long tick, int gc0)
    {
        if (projectileCasePhase == 0) return;
        if (projectileCaseHasBaseline)
        {
            // Spans the previous and the current probe sample, so frameMs covers everything
            // between them, including an interval that contains a phase switch. Overflow is
            // counted, never a silent drop, and the baseline still advances below, so the
            // next kept interval is never stretched over a dropped one.
            if (projectileCaseFrames.Count < projectileCaseFrames.Capacity)
                projectileCaseFrames.Add(new ProjectileCaseFrame {
                    seconds = Time.realtimeSinceStartup - projectileCaseStarted,
                    ms = (float)((tick - projectileCasePreviousTick) * 1000.0 / System.Diagnostics.Stopwatch.Frequency),
                    count = projectileCaseMap == null ? 0 : projectileCaseMap.Count, gc0 = gc0, phase = projectileCasePhase,
                    startPhase = projectileCaseIntervalPhase, endPhase = projectileCasePhase, startGc0 = projectileCasePreviousGc0,
                    frame = Time.frameCount, startTick = projectileCasePreviousTick, endTick = tick
                });
            else projectileCaseFrameDrops++;
        }
        projectileCasePreviousTick = tick;
        projectileCasePreviousGc0 = gc0;
        projectileCaseHasBaseline = true;
        // The next interval opens here, in the phase that is current at this sample; a
        // switch that happens before the next sample therefore does not overwrite it.
        projectileCaseIntervalPhase = projectileCasePhase;
    }

    private static float ProjectileCasePercentile(List<float> values, float percentile)
    {
        if (values.Count == 0) return 0;
        return values[Math.Min(values.Count - 1, (int)Math.Ceiling(values.Count * percentile) - 1)];
    }

    // One real wave of native bullets, dispatched through the same native creation entry the
    // product observes.  Both schedules call exactly this, so neither mode can drift into a
    // private emission path the evidence would not cover.
    private void DispatchProjectileCaseWave(string name, Vector2 center, AIActor source, int count, int wave)
    {
        for (int i = 0; i < count; i++)
        {
            ProjectileCaseBullet bullet = new ProjectileCaseBullet(name, center, i, count);
            bullet.BulletManager = source.bulletBank;
            source.bulletBank.BulletSpawnedHandler(bullet);
            if (bullet.Projectile == null || !bullet.Projectile.IsBulletScript)
                throw new InvalidOperationException("Native case bullet missing at index " + i);
            // Tracked as this run's own bullet, so the live count below measures the load this
            // case created and cannot be diluted by any other projectile in the session.
            if (waveOwnBullets != null) waveOwnBullets.Add(bullet.Projectile);
            RecordCaseCreated(bullet.Projectile, wave, i);
            projectileCaseCreated++;
        }
    }

    // g166: how many of this run's own bullets are still alive in the world right now.  Overlap
    // must be read from live identity, not extrapolated from the plan: the plan can say a wave
    // "should" still be alive while collisions have already ended every bullet.  A bullet counts
    // only while the product still tracks it (its own map is the world channel this case is
    // about) and while its object is really present, so a destroyed Projectile is not counted
    // even if a state row lingers.  This is read from the real world and is never a plan number.
    private int ProjectileCaseLiveBulletCount()
    {
        if (waveOwnBullets == null) return 0;
        IDictionary ids = Field<IDictionary>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        if (ids == null) return 0;
        int live = 0;
        foreach (Projectile projectile in waveOwnBullets)
        {
            if (projectile == null) continue;
            if (!ids.Contains(projectile)) continue;
            if (projectile.gameObject == null || !projectile.gameObject.activeInHierarchy) continue;
            live++;
        }
        return live;
    }

    // The real dispatch loop for both schedules.  Legacy is the original wall-clock loop
    // (realtime + 3.25s, cut off by the requested seconds) and is kept as the compatible
    // entry point.  script-overlap is driven by the native script-tick clock: a real
    // BulletScriptSource/Script is created, the engine advances it, and the driver reads
    // Bullet.Tick instead of counting its own coroutine frames, so a slow frame, a fast frame
    // or a changed time scale moves the schedule exactly as the engine moves it.  Neither
    // schedule uses the first (or any) bullet as its clock, because an ordinary collision can
    // destroy a bullet long before the schedule is over -- the clock is its own script.
    //
    // g170: the two peers no longer run the same loop.  Only role A owns the native bank and the
    // schedule, so only A creates the tick clock and dispatches waves.  Role B has no source (the
    // actor exists only on the host) and therefore no bank: it must neither read `source.bulletBank`
    // nor count its own waves, because its wave count never grows and it would wait forever for a
    // fifth wave it never fires.  B stays in phase 2 observing the replicas and leaves only when it
    // has really read role A's completion receipt over the shared directory -- the same exchange the
    // load-complete barrier carries in the live case.  Both peers still end on their own bounded
    // terms, so a peer whose counterpart never finishes reports an honest interruption instead of
    // hanging.
    private IEnumerator RunProjectileCaseWaves(ProjectileCaseWavePlan plan, string name, Vector2 center,
        AIActor source, int count, float minimumSeconds)
    {
        float started = Time.realtimeSinceStartup;
        float nextLegacyWave = started;
        int waves = 0, peakAlive = 0, peakBullets = 0;
        waveRecords = new List<ProjectileCaseWaveRecord>();
        waveOwnBullets = new HashSet<Projectile>();
        waveLoadFirstFrame = Time.frameCount;
        waveLoadLastFrame = Time.frameCount;
        waveScheduleInterrupted = false;
        waveLoadDrained = false;
        Log("PROJECTILE-CASE schedule-start mode=" + plan.mode + " role=" + role + " frame=" + Time.frameCount);
        if (role != "A")
        {
            // Role B: no bank, no dispatch.  The loop below is skipped entirely; the observer peer
            // waits for the schedule authority's real receipt instead (see the receipt phase in
            // ProjectileCaseChecks).  The schedule identity it publishes is the authority's, read
            // back from the receipt, never a locally invented completion.
            waveClock = null;
            waveClockType = null;
            waveLoadLastFrame = Time.frameCount;
            waveLoadSeconds = Time.realtimeSinceStartup - started;
            Log("PROJECTILE-CASE schedule-observer role=" + role + " mode=" + plan.mode
                + " dispatches=0 source=null");
            yield break;
        }
        if (plan.Overlaps)
        {
            // The native clock the schedule counts with.  A failure here is not swallowed: the
            // case fails loudly rather than silently falling back to a frame counter, because a
            // frame counter is exactly the g164 defect.
            waveClock = ProjectileCaseScriptClock.Create(source.bulletBank, center);
            if (!waveClock.Ready)
                throw new InvalidOperationException("Native script clock unavailable: " + waveClock.Error);
            waveClockType = waveClock.ScriptTypeName;
            Log("PROJECTILE-CASE schedule-clock script=" + waveClockType);
        }
        int lastDispatchTick = plan.Overlaps ? plan.FinalLifecycleTick : -1;
        // The schedule closes on its own terms: for overlap the last wave's full 180-tick
        // lifetime has to have elapsed (never a coroutine-frame count and never a wall-clock
        // cut), the run's bullets have to have really left the world, and the observation floor
        // keeps the window open for slow machines.  The floor is a lower bound only -- it never
        // truncates a wave.  The drain wait is bounded: a bullet that never retires (a stuck
        // object, a stopped engine clock) must end the case as an observation, not hang it, so
        // an exceeded drain budget is recorded as an interruption instead of being hidden.
        float drainDeadline = started + minimumSeconds + DrainGraceSeconds;
        while (true)
        {
            float elapsed = Time.realtimeSinceStartup - started;
            int tick = plan.Overlaps ? waveClock.Ticks : -1;
            waveLoadLastFrame = Time.frameCount;
            bool lifetimeDone = waves >= plan.waves && tick >= lastDispatchTick && elapsed >= minimumSeconds;
            bool drainDone = !plan.Overlaps || ProjectileCaseLiveBulletCount() == 0;
            bool scheduleDone = plan.Overlaps ? lifetimeDone && drainDone : elapsed >= plan.legacySeconds;
            if (!scheduleDone && plan.Overlaps && lifetimeDone && !drainDone
                && Time.realtimeSinceStartup >= drainDeadline)
            {
                // The schedule itself is over; only the world has not finished emptying.  Record
                // that honestly and stop, so the receipt says the drain was not observed instead
                // of claiming a completion the run never reached.
                waveScheduleInterrupted = true;
                waveLoadCompleteFailure = "drain not observed within " + DrainGraceSeconds
                    + "s after the last wave's lifetime; still alive=" + ProjectileCaseLiveBulletCount();
                Log("PROJECTILE-CASE drain-timeout alive=" + ProjectileCaseLiveBulletCount()
                    + " tick=" + tick);
                break;
            }
            if (scheduleDone) break;
            if (role == "A")
            {
                // The phase-2-ready handshake is already satisfied before this loop runs, so
                // this is the gate that stops A firing while B is still in phase 1.
                bool due = plan.Overlaps
                    ? plan.WaveDue(waves, tick)
                    : Time.realtimeSinceStartup >= nextLegacyWave;
                if (due)
                {
                    int dispatchTick = plan.Overlaps ? tick : -1;
                    // Live identity BEFORE the dispatch: the bullets still in the world are
                    // exactly the ones this new wave will really overlap.  It closes out the
                    // previous record's own overlap answer, so the overlap claim is sealed by
                    // the world state at the next dispatch instead of by the plan.
                    int aliveBefore = plan.Overlaps ? ProjectileCaseLiveBulletCount() : 0;
                    if (plan.Overlaps && waveRecords.Count > 0)
                    {
                        ProjectileCaseWaveRecord previous = waveRecords[waveRecords.Count - 1];
                        previous.aliveAtNextDispatch = aliveBefore;
                        previous.overlappedWithPrevious = aliveBefore > 0;
                    }
                    DispatchProjectileCaseWave(name, center, source, count, waves);
                    long qpc = System.Diagnostics.Stopwatch.GetTimestamp();
                    // How many earlier waves are still inside their own lifetime at this tick.
                    // This is a wave count from the schedule, and it is published alongside the
                    // world-measured bullet count below; the overlap verdict itself is taken
                    // from live identity, never from this number alone.
                    int aliveWaves = 0;
                    for (int earlier = 0; earlier < waveRecords.Count; earlier++)
                        if (waveRecords[earlier].tick + plan.lifetimeTicks > dispatchTick) aliveWaves++;
                    waveRecords.Add(new ProjectileCaseWaveRecord {
                        wave = waves, count = count, tick = dispatchTick, frame = Time.frameCount, qpc = qpc,
                        seconds = Time.realtimeSinceStartup - projectileCaseStarted,
                        aliveAtDispatch = aliveBefore, aliveAtNextDispatch = -1 });
                    waves++;
                    if (plan.Overlaps)
                    {
                        peakAlive = Math.Max(peakAlive, aliveWaves + 1);
                        peakBullets = Math.Max(peakBullets, ProjectileCaseLiveBulletCount());
                    }
                    Log("PROJECTILE-CASE wave=" + waves + " native-created=" + count
                        + " script-tick=" + (dispatchTick < 0 ? "na" : dispatchTick.ToString(CultureInfo.InvariantCulture))
                        + " qpc=" + qpc + " frame=" + Time.frameCount
                        + " live-bullets-at-dispatch=" + (plan.Overlaps ? aliveBefore.ToString(CultureInfo.InvariantCulture) : "na")
                        + " live-waves-at-dispatch=" + (plan.Overlaps ? (aliveWaves + 1).ToString(CultureInfo.InvariantCulture) : "na")
                        + " cumulative=" + (waves * count).ToString(CultureInfo.InvariantCulture));
                    nextLegacyWave = Time.realtimeSinceStartup + 3.25f;
                }
            }
            // The schedule loop yields one Unity frame; the clock -- not this loop -- decides
            // how many native ticks passed.
            yield return null;
        }
        float observed = Time.realtimeSinceStartup - started;
        // The last wave's lifetime really elapsed on the native clock, and the world really
        // drained: this is what makes the loop's own exit conditions true rather than assumed.
        waveScriptTicksAtEnd = plan.Overlaps ? waveClock.Ticks : 0;
        waveFinalTick = plan.Overlaps ? lastDispatchTick : 0;
        waveTicksCoverLifetime = !plan.Overlaps || waveScriptTicksAtEnd >= lastDispatchTick;
        waveLoadDrained = !plan.Overlaps || ProjectileCaseLiveBulletCount() == 0;
        // The overlap this run really produced, read back from the recorded dispatches and the
        // live identity at each one, not restated from the request: wave N still had bullets
        // alive in the world when wave N+1 went out.
        overlapObserved = 0;
        for (int i = 1; i < waveRecords.Count; i++)
            if (waveRecords[i - 1].aliveAtNextDispatch > 0) overlapObserved++;
        Log("PROJECTILE-CASE schedule-end mode=" + plan.mode + " waves=" + waves
            + " observed-seconds=" + observed.ToString("F3", CultureInfo.InvariantCulture)
            + " script-ticks=" + (plan.Overlaps ? waveScriptTicksAtEnd.ToString(CultureInfo.InvariantCulture) : "na")
            + " final-tick=" + (plan.Overlaps ? waveFinalTick.ToString(CultureInfo.InvariantCulture) : "na")
            + " ticks-cover-lifetime=" + waveTicksCoverLifetime
            + " overlap-transitions=" + overlapObserved + " peak-concurrent-waves=" + peakAlive
            + " peak-concurrent-bullets=" + peakBullets
            + " drained=" + waveLoadDrained + " recorded-waves=" + waveRecords.Count);
        projectileCasePeakConcurrentWaves = peakAlive;
        projectileCasePeakConcurrentBullets = peakBullets;
        waveLoadSeconds = observed;
        // The clock's work is done once the schedule's own tick budget and drain are settled, so
        // it is retired here -- before the case's later drain checks -- rather than left in the
        // world: it is a counter, and a counter must not appear in the projectile maps this case
        // inspects.  Its final reading is already recorded above.
        if (waveClock != null) { waveClock.Stop(); waveClock = null; }
    }

    // g193 (#23): the venue facts are optional parameters whose defaults mean "no fixture arena", so the
    // offline observation suite keeps driving this same writer for its stand-in runs and still gets
    // the record it always got, without inventing a venue it never measured in.  The boundary text is
    // the same kind of optional fact: a case entry that measures something else (the player-gun case)
    // passes its own, and every existing caller keeps exactly the text it had.
    private void WriteProjectileCaseEvidence(string status, string name, int count, int issue,
        bool arenaRequested = false, bool arenaValidated = false, string arenaIdentity = null,
        string arenaProblem = null, string roomName = null, int arenaRoomIndex = -1, int arenaPrototypeIndex = -1,
        string caseBoundary = null)
    {
        WriteProjectileCaseDiagnostics();
        // Two distinguishable observation windows, kept apart so a slow phase-2 transition is
        // never read as load cost and a heavy load window is never diluted by the idle tail:
        //   phase2  every interval that closed in phase 2 (the whole observation span);
        //   load    only the intervals that lie inside the schedule's real load window, from
        //           the frame the schedule opened through the last frame where the last wave
        //           could still have bullets alive.  The load window is bounded by the frame
        //           numbers the driver recorded for that schedule.
        List<float> active = new List<float>(), idle = new List<float>(), load = new List<float>();
        int peak = 0, over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        int loadOver50 = 0, loadOver100 = 0, loadPeak = 0;
        int phase2FirstFrame = 0, phase2LastFrame = 0;
        bool hasLoadWindow = activePlan != null && activePlan.Overlaps;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "projectile-case-frames.tsv")))
        {
            // frameMs is the Stopwatch interval between consecutive probe samples (startTick
            // to endTick); frame is the closing sample's real Time.frameCount. The published
            // columns keep their meaning and the audit columns name the phase the interval
            // opened in, the phase it closed in and the GC baseline it opened with, so an
            // interval that contains a phase switch is visible instead of being dropped.
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick"
                + "\tstartPhase\tendPhase\tstartGc0");
            foreach (ProjectileCaseFrame frame in projectileCaseFrames)
            {
                writer.WriteLine(frame.seconds.ToString("F4", CultureInfo.InvariantCulture) + "\t" + frame.phase
                    + "\t" + frame.ms.ToString("F4", CultureInfo.InvariantCulture) + "\t" + frame.count + "\t" + frame.gc0
                    + "\t" + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick
                    + "\t" + frame.startPhase + "\t" + frame.endPhase + "\t" + frame.startGc0);
                if (frame.phase == 1) idle.Add(frame.ms);
                if (frame.phase != 2) continue;
                active.Add(frame.ms);
                peak = Math.Max(peak, frame.count);
                if (frame.ms > 50) over50++;
                if (frame.ms > 100) over100++;
                if (phase2FirstFrame == 0) phase2FirstFrame = frame.frame;
                phase2LastFrame = frame.frame;
                // The load window is the part of phase 2 where the case's own bullets could
                // exist.  It is delimited by the frame numbers the wave driver recorded, so it
                // is a real measured span and not a percentile filter.
                if (hasLoadWindow && frame.frame >= waveLoadFirstFrame && frame.frame <= waveLoadLastFrame)
                {
                    load.Add(frame.ms);
                    loadPeak = Math.Max(loadPeak, frame.count);
                    if (frame.ms > 50) loadOver50++;
                    if (frame.ms > 100) loadOver100++;
                }
                // The active GC window opens at the sample that precedes the switch into
                // phase 2 (the baseline of the first interval that closes in phase 2), so
                // the interval that carries the case's first frame is inside the window
                // instead of being skipped with the switch.
                if (firstGc < 0) firstGc = frame.startGc0;
                lastGc = frame.gc0;
            }
        }
        active.Sort(); idle.Sort(); load.Sort();
        wavePhase2FirstFrame = phase2FirstFrame;
        wavePhase2LastFrame = phase2LastFrame;
        wavePhase2Seconds = active.Count == 0 ? 0f
            : (projectileCaseFrames.Count == 0 ? 0f : projectileCaseFrames[projectileCaseFrames.Count - 1].seconds);
        ProjectileCaseEvidence evidence = new ProjectileCaseEvidence {
            caseId = name, role = role, issue = issue, status = status,
            requestedCount = count, sourceCreated = projectileCaseCreated, peakCount = peak,
            targetFps = Application.targetFrameRate, frames = active.Count,
            seconds = Time.realtimeSinceStartup - projectileCaseStarted, gc0 = Math.Max(0, lastGc - firstGc),
            p50Ms = ProjectileCasePercentile(active, .5f), p95Ms = ProjectileCasePercentile(active, .95f),
            p99Ms = ProjectileCasePercentile(active, .99f), maximumMs = active.Count == 0 ? 0 : active[active.Count - 1],
            idleP95Ms = ProjectileCasePercentile(idle, .95f), framesOver50 = over50, framesOver100 = over100,
            // The raise now lives in the shared fixture-health path (InstanceFixtureHealth), which is what
            // every driver registers with; the published number is that constant, not a copy of it.
            fixtureHealth = InstanceFixtureHealth, motionTrace = Arg("-etgm-projectile-motion") == "true",
            allocationTrace = caseHeapEnabled, uniqueWorldIds = caseEventMask == null ? 0 : caseEventMask.Count,
            lifecycleObservationDrops = caseEventDrops, heapObservationDrops = caseHeapDrops,
            frameObservationDrops = projectileCaseFrameDrops,
            nativeBulletScript = true, collisionAndDamageUnmodified = true,
            waveMode = waveMode,
            waveSchedule = activePlan == null ? null : activePlan.Describe(),
            waveCount = waveRecords == null ? 0 : waveRecords.Count,
            waveSpacingTicks = activePlan == null ? 0 : activePlan.spacingTicks,
            waveLifetimeTicks = activePlan == null ? 0 : activePlan.lifetimeTicks,
            requestedTotal = activePlan == null ? 0 : activePlan.RequestedTotal,
            orderCount = projectileCaseCreated,
            drained = projectileCaseMap == null ? 0 : projectileCaseMap.Count,
            overlapTransitions = overlapObserved,
            peakConcurrentWaves = projectileCasePeakConcurrentWaves,
            peakConcurrentBullets = projectileCasePeakConcurrentBullets,
            scheduleClock = waveClockType,
            finalTick = waveFinalTick,
            scriptTicksAtEnd = waveScriptTicksAtEnd,
            elapsedScriptTicks = waveScriptTicksAtEnd,
            scriptTicksCoverLifetime = waveTicksCoverLifetime,
            phase2FirstFrame = wavePhase2FirstFrame, phase2LastFrame = wavePhase2LastFrame,
            loadFirstFrame = waveLoadFirstFrame, loadLastFrame = waveLoadLastFrame,
            phase2Seconds = wavePhase2Seconds, loadSeconds = waveLoadSeconds,
            loadFrames = load.Count,
            loadP50Ms = ProjectileCasePercentile(load, .5f), loadP95Ms = ProjectileCasePercentile(load, .95f),
            loadP99Ms = ProjectileCasePercentile(load, .99f),
            loadMaximumMs = load.Count == 0 ? 0 : load[load.Count - 1],
            loadFramesOver50 = loadOver50, loadFramesOver100 = loadOver100, loadPeakCount = loadPeak,
            loadCompleteObserved = waveLoadCompleteObserved, loadCompleteShared = waveLoadCompleteShared,
            loadDrained = waveLoadDrained, scheduleInterrupted = waveScheduleInterrupted,
            loadCompletePending = waveLoadCompletePending, loadCompleteFailure = waveLoadCompleteFailure,
            arenaRequested = arenaRequested, arenaValidated = arenaValidated, arenaIdentity = arenaIdentity,
            arenaProblem = arenaProblem, roomName = roomName, arenaRoomIndex = arenaRoomIndex,
            arenaPrototypeIndex = arenaPrototypeIndex,
            boundary = caseBoundary ?? "Native AIBulletBank/BulletScriptBehavior/physics/rendering; deterministic test-authored trajectory, not an authored boss attack. Motion/allocation observation is not a performance qualification. frameMs/startTick/endTick are LateUpdate-to-LateUpdate probe sample intervals, not the labelled Update duration, and frameObservationDrops counts samples the bounded buffer could not keep. Each frame row names the phase its interval opened in and the phase it closed in, plus the GC baseline it opened with: a switch between the case phases keeps the open interval, so the frame that carries the switch is published instead of dropped. The phase2* fields and percentiles describe the whole phase-2 observation span, and the load* fields and percentiles describe only the schedule's load window; the two are published separately and must not be compared across windows. scriptTicks* are native BulletScript ticks read from the scheduler script's Bullet.Tick, not a coroutine-frame or wall-clock count, and overlapTransitions/peakConcurrent* come from live bullet identity at each dispatch, not from the plan. Heap deltas are inclusive process-wide live bytes; GC-crossing intervals are not allocation counts. Every heap row is settled by that invocation's finalizer, so elapsedMs covers the call, its nested calls and every other patch's postfix work rather than the labelled method's own cost, and heapObservationDrops counts heap intervals that were not recorded. arenaRequested is the launch's own arena request, while arenaValidated/arenaIdentity/arenaRoomIndex/arenaPrototypeIndex/roomName are the fixture arena's real identity check at the case room: the requested venue and the really used venue are separate facts, and neither is a claim that the ring trajectory, the frame distribution or the arena itself passed."
        };
        File.WriteAllText(Path.Combine(output, "projectile-case.json"), JsonUtility.ToJson(evidence, true));
    }

    // g190/g193: every case evidence write (including the finally's FAIL_OR_INTERRUPTED record) goes
    // through here with the same venue facts and the same boundary this run recorded, so both the
    // requested and the really used venue are published in each record and no entry can publish a
    // boundary that belongs to another one.
    private void WriteProjectileCaseEvidenceForCase(string status, string name, int count, int issue,
        string caseBoundary = null)
    {
        WriteProjectileCaseEvidence(status, name, count, issue, caseArenaRequested, caseArenaValidated,
            caseArenaIdentity, caseArenaProblem, caseArenaRoomName, caseArenaRoomIndex, caseArenaPrototypeIndex,
            caseBoundary);
    }

    private IEnumerator ProjectileCaseChecks()
    {
        string name = projectileCaseName;
        int count = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
        int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
        int issue = int.Parse(Arg("-etgm-projectile-issue"), CultureInfo.InvariantCulture);
        // Read and validate the wave mode before anything is created: an unknown mode must
        // fail the case instead of quietly running the legacy load.
        waveMode = ProjectileCaseWavePlan.ParseMode(Arg("-etgm-projectile-wave-mode"));
        ProjectileCaseWavePlan requestedPlan = ProjectileCaseWavePlan.Create(waveMode, count, seconds);
        requestedPlan.RequireOverlapPossible();
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        RoomHandler room = player.CurrentRoom;
        caseArenaRoomName = room.GetRoomName();
        // g190: when this launch requested the deterministic fixture arena, the case must measure in
        // exactly that arena -- the arena's own real identity check at the case room answers it, and a
        // mismatch fails the case here instead of silently measuring in a natural room. Without the
        // request the case's original bounded-room rule stands unchanged.
        caseArenaRequested = ProjectileInstanceArena.Enabled;
        if (caseArenaRequested)
        {
            string arenaProblem;
            caseArenaValidated = ProjectileInstanceArena.Validate(room, out arenaProblem,
                out caseArenaRoomIndex, out caseArenaPrototypeIndex);
            caseArenaProblem = arenaProblem;
            caseArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            Log("PROJECTILE-CASE-ARENA room=" + caseArenaRoomName + " " + caseArenaIdentity
                + " roomIndex=" + caseArenaRoomIndex.ToString(CultureInfo.InvariantCulture)
                + " prototypeIndex=" + caseArenaPrototypeIndex.ToString(CultureInfo.InvariantCulture)
                + " identity=" + (caseArenaValidated ? 1 : 0)
                + (caseArenaValidated ? "" : " problem=" + caseArenaProblem));
        }
        Vector2 center = room.area.UnitCenter;
        string roomFailure;
        bool roomAccepted = ProjectileInstanceArenaPlan.CaseRoomAccepted(caseArenaRequested,
            caseArenaValidated, room.area.dimensions.x, room.area.dimensions.y, out roomFailure);
        Check(roomAccepted, "projectile case room " + room.area.dimensions.x.ToString(CultureInfo.InvariantCulture)
            + "x" + room.area.dimensions.y.ToString(CultureInfo.InvariantCulture)
            + (caseArenaRequested ? " is the requested fixture arena" : " has a clear bounded arena")
            + (roomFailure == null ? "" : ": " + roomFailure));
        Check(!player.healthHaver.PreventAllDamage, "projectile case keeps normal damage authority");
        float oldMaximum = player.healthHaver.GetMaxHealth(), oldHealth = player.healthHaver.GetCurrentHealth();
        AIActor source = null;
        projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
        projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
        PrepareProjectileCaseDiagnostics(count, seconds);
        try
        {
            RequestFixtureHealth();
            player.WarpToPoint(center + new Vector2(role == "A" ? -1.2f : 1.2f, -3.5f), false, true);
            if (role == "A")
            {
                source = AIActor.Spawn(EnemyDatabase.GetOrLoadByGuid("01972dee89fc4404a5c408d50007dad5"),
                    center + new Vector2(0, 3.5f), room, false, AIActor.AwakenAnimationType.Default, false);
                Check(source != null && source.bulletBank != null, "native bullet bank source created");
                if (source.behaviorSpeculator != null) source.behaviorSpeculator.enabled = false;
                if (source.aiShooter != null) source.aiShooter.enabled = false;
                source.State = AIActor.ActorState.Normal;
                source.IsGone = false;
                yield return Wait("projectile case source registered by product", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == source) return true;
                    return false;
                }, 10f);
            }
            yield return Barrier("projectile-case-ready");
            projectileCaseFrames.Clear();
            projectileCaseFrameDrops = 0;
            projectileCaseStarted = Time.realtimeSinceStartup;
            // The series and every later switch go through the one real phase entry point,
            // so the interval that contains the switch into phase 2 (the case's first wave)
            // keeps its real start tick and is published with both of its phases.
            BeginProjectileCasePhase(1);
            yield return new WaitForSeconds(2f);
            yield return Barrier("projectile-case-idle");
            // Phase 2 is entered first and only then announced.  The old driver let each peer
            // begin phase 2 on its own right after the idle barrier, so peer A could start
            // firing while peer B was still in phase 1 -- and phase 1 is exactly where the
            // event gate stops recording, which is how the receiver missed its first creation
            // call.  The handshake below is a separate release: a peer only publishes it after
            // it has really entered phase 2, so the receiver is already observing before the
            // first bullet can arrive.  Firing is gated on the handshake, never on the phase
            // number alone, and the event gate itself is not weakened.
            BeginProjectileCasePhase(2);
            ProjectileCaseWavePlan plan = ProjectileCaseWavePlan.Create(waveMode, count, seconds);
            plan.RequireOverlapPossible();
            activePlan = plan;
            // Both peers take part in the load-complete exchange, so neither may leave phase 2
            // on its own schedule: A sends a receipt only after the schedule ran, the last
            // wave's lifetime really elapsed and the world really drained, and B waits for that
            // receipt before it stops observing.  A timeout or an interrupted schedule leaves
            // the exchange unreleased and the waiting peer fails loudly instead of finishing on
            // an unfinished run.
            waveLoadComplete = new ProjectileCaseLoadComplete(roles);
            if (role == "A")
            {
                // Peer A owns the source and therefore carries the schedule; it still has to
                // wait for the handshake before its first wave.
                waveHandshake = new ProjectileCaseHandshake(roles, 30f);
            }
            yield return Barrier(ProjectileCaseHandshake.StagePhase2Ready);
            float minimumSeconds = plan.Overlaps ? plan.minimumSeconds : seconds;
            Log("PROJECTILE-CASE begin id=" + name + " issue=" + issue + " count=" + count + " seconds=" + seconds
                + " wave-mode=" + plan.mode + " waves=" + plan.waves + " spacing-ticks=" + plan.spacingTicks
                + " lifetime-ticks=" + plan.lifetimeTicks + " requested-total=" + plan.RequestedTotal
                + " schedule=" + plan.Describe()
                + " health=100 normal-damage=true native-script=true");
            yield return RunProjectileCaseWaves(plan, name, center, source, count, minimumSeconds);
            // A publishes the real load-complete receipt; B reads it and only then leaves phase
            // 2.  The receipt carries what was actually observed, and it is only written when
            // the schedule really finished -- an interrupt or a timeout leaves it absent.
            // g170: the receipt is no longer an in-process value.  Role A (the schedule authority)
            // writes the receipt it really produced into the shared run directory.  Role B has no
            // source and no waves of its own, so it waits -- bounded -- for A's real file, reads it
            // back through the same exchange entry, confirms its own replica world drained, and
            // writes its own observer receipt.  Only then does the load-complete barrier run, and
            // after it both peers read every peer's real file into their local exchange.  Nothing
            // is written into another peer's in-process state directly.
            if (role == "A")
            {
                ProjectileCaseLoadComplete.Receipt receipt = new ProjectileCaseLoadComplete.Receipt {
                    role = role,
                    waves = waveRecords == null ? 0 : waveRecords.Count,
                    expectedWaves = plan.Overlaps ? plan.waves : 0,
                    dispatched = projectileCaseCreated,
                    peakAlive = projectileCasePeakConcurrentWaves,
                    staticAlive = ProjectileCaseLiveBulletCount(),
                    wavesDispatched = !plan.Overlaps || (waveRecords != null && waveRecords.Count >= plan.waves),
                    lifetimeElapsed = waveTicksCoverLifetime,
                    drained = waveLoadDrained,
                    qpc = System.Diagnostics.Stopwatch.GetTimestamp()
                };
                waveLoadComplete.Receives(role, receipt);
                waveLoadCompleteShared = receipt.wavesDispatched && receipt.lifetimeElapsed && receipt.drained;
                ProjectileCaseReceiptExchange.Write(root, receipt, true);
                Log("PROJECTILE-CASE load-complete-sent waves=" + receipt.waves + "/" + receipt.expectedWaves
                    + " lifetime=" + receipt.lifetimeElapsed + " drained=" + receipt.drained
                    + " static-alive=" + receipt.staticAlive + " qpc=" + receipt.qpc);
            }
            else
            {
                // B's own observer receipt.  It is only exchanged for the overlap schedule: the
                // legacy schedule has no fixed wave count and no load-complete gate, so B must not
                // wait for a receipt the legacy run never publishes.
                if (plan.Overlaps)
                {
                    ProjectileCaseLoadComplete.Receipt authority;
                    string readFailure;
                    float readDeadline = Time.realtimeSinceStartup + LoadCompleteReceiptSeconds;
                    while (!ProjectileCaseReceiptExchange.TryRead(root, "A", out authority, out readFailure))
                    {
                        // The observing peer's load window is exactly this wait: it stays open while
                        // the authority is still running the schedule, so B's frame distribution
                        // describes the same load span instead of an empty window.
                        waveLoadLastFrame = Time.frameCount;
                        if (!(readFailure == null || readFailure.StartsWith("no receipt file", StringComparison.Ordinal)))
                        {
                            waveLoadCompleteFailure = "authority receipt unreadable: " + readFailure;
                            Log("PROJECTILE-CASE load-complete-read-failed " + readFailure);
                            break;
                        }
                        if (Time.realtimeSinceStartup >= readDeadline)
                        {
                            waveLoadCompleteFailure = "authority receipt not received within "
                                + LoadCompleteReceiptSeconds + "s";
                            Log("PROJECTILE-CASE load-complete-timeout waiting for A receipt");
                            break;
                        }
                        yield return null;
                    }
                    if (waveLoadCompleteFailure != null)
                    {
                        // The receipt never arrived: leave B's local exchange empty so the completion
                        // check below fails loudly instead of treating a timeout as completion.
                        waveLoadCompletePending = "A:no-receipt(" + waveLoadCompleteFailure + ")";
                    }
                    else
                    {
                        bool replicaDrained = waveLoadDrained || ProjectileCaseLiveBulletCount() == 0;
                        waveTicksCoverLifetime = authority.lifetimeElapsed;
                        waveLoadDrained = authority.drained && replicaDrained;
                        ProjectileCaseLoadComplete.Receipt observer = new ProjectileCaseLoadComplete.Receipt {
                            role = role,
                            waves = authority.waves,
                            expectedWaves = authority.expectedWaves,
                            dispatched = authority.dispatched,
                            peakAlive = authority.peakAlive,
                            staticAlive = ProjectileCaseLiveBulletCount(),
                            wavesDispatched = authority.wavesDispatched,
                            lifetimeElapsed = authority.lifetimeElapsed,
                            drained = waveLoadDrained,
                            qpc = System.Diagnostics.Stopwatch.GetTimestamp()
                        };
                        waveLoadComplete.Receives(role, observer);
                        ProjectileCaseReceiptExchange.Write(root, observer, false);
                        Log("PROJECTILE-CASE load-complete-observed waves=" + observer.waves + "/" + observer.expectedWaves
                            + " lifetime=" + observer.lifetimeElapsed + " replica-drained=" + replicaDrained
                            + " qpc=" + observer.qpc);
                    }
                }
            }
            yield return Barrier("projectile-case-load-complete");
            // After both peers have written their real files, each peer reads every peer's file back
            // through the same exchange entry.  The in-process exchange is only settled by that
            // real read-back, so neither side's local idea of "the window ended" can complete it.
            if (plan.Overlaps)
                ProjectileCaseReceiptExchange.TryReadAll(root, waveLoadComplete, roles, out waveLoadCompleteFailure);
            // Every peer has now read the exchange back, so the run is settled on real receipts
            // rather than on either side's own idea of when it was over.
            waveLoadCompleteObserved = !plan.Overlaps || waveLoadComplete.Complete;
            waveLoadCompletePending = waveLoadComplete.DescribePending();
            if (plan.Overlaps && !waveLoadCompleteObserved)
            {
                if (waveLoadCompleteFailure == null)
                    waveLoadCompleteFailure = "load-complete not established: " + waveLoadCompletePending;
                Log("PROJECTILE-CASE load-complete-failed pending=" + waveLoadCompletePending
                    + (waveLoadCompleteFailure == null ? "" : " failure=" + waveLoadCompleteFailure));
                Check(false, "peer load-complete receipt was established: " + waveLoadCompletePending);
            }
            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(3.5f);
            int peak = 0;
            foreach (ProjectileCaseFrame frame in projectileCaseFrames)
                if (frame.phase == 2) peak = Math.Max(peak, frame.count);
            WriteProjectileCaseEvidenceForCase(peak < count || projectileCaseMap.Count != 0
                ? "FAIL_COUNTS" : "OBSERVED_PENDING_CHECKS", name, count, issue);
            yield return Barrier("projectile-case-evidence");
            Check(caseEventDrops == 0 && caseHeapDrops == 0 && projectileCaseFrameDrops == 0,
                "bounded case observations have no overflow");
            Check(peak >= count, "every requested projectile reached the native world channel peak=" + peak);
            Check(projectileCaseMap.Count == 0, "native projectile endings drained without stale replicas");
            Check(waveLoadCompleteObserved || !plan.Overlaps,
                "the load-complete exchange closed on both peers: " + waveLoadCompletePending);
            WriteProjectileCaseEvidenceForCase("OBSERVED_REVIEW_REQUIRED", name, count, issue);
            yield return Barrier("projectile-case-complete");
        }
        finally
        {
            // Phase 0 closes the series: the next series arms its own baseline instead of
            // spanning the gap that follows this case.
            BeginProjectileCasePhase(0);
            if (waveClock != null) { waveClock.Stop(); waveClock = null; }
            if (!File.Exists(Path.Combine(output, "projectile-case.json")))
                WriteProjectileCaseEvidenceForCase("FAIL_OR_INTERRUPTED", name, count, issue);
            if (source != null) UnityEngine.Object.Destroy(source.gameObject);
            if (player != null && player.healthHaver != null && player.healthHaver.IsAlive)
            {
                player.healthHaver.SetHealthMaximum(oldMaximum);
                player.healthHaver.ForceSetCurrentHealth(Math.Min(oldHealth, player.healthHaver.GetCurrentHealth()));
            }
        }
    }
}

// The native engine owns timing, instantaneous correction velocity, collisions
// and retirement. Only the trajectory input is authored by this small fixture.
public sealed class ProjectileCaseBullet : Bullet
{
    private readonly string pattern;
    private readonly Vector2 center, offset;
    private readonly float initialAngle;
    public ProjectileCaseBullet(string pattern, Vector2 center, int ordinal, int count)
        : base("default", false, ordinal == 0, pattern == "enemy-black")
    {
        this.pattern = pattern;
        this.center = center;
        initialAngle = ordinal * 2f * Mathf.PI / count;
        offset = new Vector2(-1.5f + (ordinal % 8) * .25f, -.8f + (ordinal / 8 % 8) * .2f);
        Position = Point(0);
        ManualControl = true;
    }
    private Vector2 Point(float t)
    {
        if (pattern == "enemy-ring")
            return center + new Vector2(Mathf.Cos(initialAngle + t * .5f), Mathf.Sin(initialAngle + t * .5f)) * 2.8f;
        if (pattern == "enemy-stop-go")
            return center + offset + new Vector2(.8f * (t < 1 ? t : t < 2 ? 1 : t - 1), 0);
        if (pattern == "enemy-accelerating") return center + offset + new Vector2(.25f * t * t, 0);
        if (pattern == "enemy-turning")
            return center + offset + new Vector2(t < 1 ? t * 2 : t < 2 ? 2 : 2 - (t - 2) * 2,
                t < 1 ? 0 : t < 2 ? (t - 1) * 1.5f : 1.5f);
        if (pattern == "enemy-black") return center + offset + new Vector2(t * .8f, 0);
        // #248：出生组用例沿普通弹道飞行（组语义由产品捕获/封口驱动，不靠轨迹制造差异）。
        if (pattern == "birth-group-wave") return center + offset + new Vector2(t * .6f, Mathf.Sin(t * 1.2f) * .9f);
        return center + offset + new Vector2(Mathf.Sin(t * 1.2f) * 1.2f, t * .4f);
    }
    protected override IEnumerator Top()
    {
        for (int frame = 0; frame < 180; frame++)
        {
            Vector2 next = Point(frame / 60f);
            Vector2 movement = next - Position;
            if (movement.sqrMagnitude > .000001f) Direction = Mathf.Atan2(movement.y, movement.x) * Mathf.Rad2Deg;
            Position = next;
            Velocity = Vector2.zero;
            yield return Wait(1);
        }
        RealPlayProbe.CaseScriptVanish(Projectile);
        Vanish();
    }
}
