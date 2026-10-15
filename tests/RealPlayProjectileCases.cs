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
    }
    private List<ProjectileCaseFrame> projectileCaseFrames;
    private IDictionary projectileCaseMap;
    private long projectileCasePreviousTick;
    private bool projectileCaseHasBaseline;
    private int projectileCasePreviousGc0, projectileCaseIntervalPhase;
    private int projectileCasePhase, projectileCaseCreated, projectileCaseFrameDrops;
    private float projectileCaseStarted;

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

    private void WriteProjectileCaseEvidence(string status, string name, int count, int issue)
    {
        WriteProjectileCaseDiagnostics();
        List<float> active = new List<float>(), idle = new List<float>();
        int peak = 0, over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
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
                // The active GC window opens at the sample that precedes the switch into
                // phase 2 (the baseline of the first interval that closes in phase 2), so
                // the interval that carries the case's first frame is inside the window
                // instead of being skipped with the switch.
                if (firstGc < 0) firstGc = frame.startGc0;
                lastGc = frame.gc0;
            }
        }
        active.Sort(); idle.Sort();
        ProjectileCaseEvidence evidence = new ProjectileCaseEvidence {
            caseId = name, role = role, issue = issue, status = status,
            requestedCount = count, sourceCreated = projectileCaseCreated, peakCount = peak,
            targetFps = Application.targetFrameRate, frames = active.Count,
            seconds = Time.realtimeSinceStartup - projectileCaseStarted, gc0 = Math.Max(0, lastGc - firstGc),
            p50Ms = ProjectileCasePercentile(active, .5f), p95Ms = ProjectileCasePercentile(active, .95f),
            p99Ms = ProjectileCasePercentile(active, .99f), maximumMs = active.Count == 0 ? 0 : active[active.Count - 1],
            idleP95Ms = ProjectileCasePercentile(idle, .95f), framesOver50 = over50, framesOver100 = over100,
            fixtureHealth = 100, motionTrace = Arg("-etgm-projectile-motion") == "true",
            allocationTrace = caseHeapEnabled, uniqueWorldIds = caseEventMask == null ? 0 : caseEventMask.Count,
            lifecycleObservationDrops = caseEventDrops, heapObservationDrops = caseHeapDrops,
            frameObservationDrops = projectileCaseFrameDrops,
            nativeBulletScript = true, collisionAndDamageUnmodified = true,
            boundary = "Native AIBulletBank/BulletScriptBehavior/physics/rendering; deterministic test-authored trajectory, not an authored boss attack. Motion/allocation observation is not a performance qualification. frameMs/startTick/endTick are LateUpdate-to-LateUpdate probe sample intervals, not the labelled Update duration, and frameObservationDrops counts samples the bounded buffer could not keep. Each frame row names the phase its interval opened in and the phase it closed in, plus the GC baseline it opened with: a switch between the case phases keeps the open interval, so the frame that carries the switch is published instead of dropped, and the active distribution and the GC window both start at the interval that closes first in phase 2. Heap deltas are inclusive process-wide live bytes; GC-crossing intervals are not allocation counts. Every heap row is settled by that invocation's finalizer, so elapsedMs covers the call, its nested calls and every other patch's postfix work rather than the labelled method's own cost, and heapObservationDrops counts heap intervals that were not recorded."
        };
        File.WriteAllText(Path.Combine(output, "projectile-case.json"), JsonUtility.ToJson(evidence, true));
    }

    private IEnumerator ProjectileCaseChecks()
    {
        string name = projectileCaseName;
        int count = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
        int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
        int issue = int.Parse(Arg("-etgm-projectile-issue"), CultureInfo.InvariantCulture);
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        RoomHandler room = player.CurrentRoom;
        Vector2 center = room.area.UnitCenter;
        Check(room.area.dimensions.x >= 9 && room.area.dimensions.y >= 9, "projectile case room has a clear bounded arena");
        Check(!player.healthHaver.PreventAllDamage, "projectile case keeps normal damage authority");
        float oldMaximum = player.healthHaver.GetMaxHealth(), oldHealth = player.healthHaver.GetCurrentHealth();
        AIActor source = null;
        projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
        projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
        PrepareProjectileCaseDiagnostics(count, seconds);
        try
        {
            player.healthHaver.SetHealthMaximum(100f);
            player.healthHaver.ForceSetCurrentHealth(100f);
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
            BeginProjectileCasePhase(2);
            float started = Time.realtimeSinceStartup, nextWave = started;
            int waves = 0;
            Log("PROJECTILE-CASE begin id=" + name + " issue=" + issue + " count=" + count + " seconds=" + seconds
                + " health=100 normal-damage=true native-script=true");
            while (Time.realtimeSinceStartup - started < seconds)
            {
                if (role == "A" && Time.realtimeSinceStartup >= nextWave)
                {
                    for (int i = 0; i < count; i++)
                    {
                        ProjectileCaseBullet bullet = new ProjectileCaseBullet(name, center, i, count);
                        bullet.BulletManager = source.bulletBank;
                        source.bulletBank.BulletSpawnedHandler(bullet);
                        if (bullet.Projectile == null || !bullet.Projectile.IsBulletScript)
                            throw new InvalidOperationException("Native case bullet missing at index " + i);
                        RecordCaseCreated(bullet.Projectile, waves, i);
                        projectileCaseCreated++;
                    }
                    waves++;
                    Log("PROJECTILE-CASE wave=" + waves + " native-created=" + count);
                    nextWave = Time.realtimeSinceStartup + 3.25f;
                }
                yield return null;
            }
            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(3.5f);
            int peak = 0;
            foreach (ProjectileCaseFrame frame in projectileCaseFrames)
                if (frame.phase == 2) peak = Math.Max(peak, frame.count);
            WriteProjectileCaseEvidence(peak < count || projectileCaseMap.Count != 0
                ? "FAIL_COUNTS" : "OBSERVED_PENDING_CHECKS", name, count, issue);
            yield return Barrier("projectile-case-evidence");
            Check(caseEventDrops == 0 && caseHeapDrops == 0 && projectileCaseFrameDrops == 0,
                "bounded case observations have no overflow");
            Check(peak >= count, "every requested projectile reached the native world channel peak=" + peak);
            Check(projectileCaseMap.Count == 0, "native projectile endings drained without stale replicas");
            WriteProjectileCaseEvidence("OBSERVED_REVIEW_REQUIRED", name, count, issue);
            yield return Barrier("projectile-case-complete");
        }
        finally
        {
            // Phase 0 closes the series: the next series arms its own baseline instead of
            // spanning the gap that follows this case.
            BeginProjectileCasePhase(0);
            if (!File.Exists(Path.Combine(output, "projectile-case.json")))
                WriteProjectileCaseEvidence("FAIL_OR_INTERRUPTED", name, count, issue);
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
