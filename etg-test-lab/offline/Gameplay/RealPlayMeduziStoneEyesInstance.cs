// #71 (ticket): the original Meduzi "Stone Eyes" boss behaviour -- the expanding distortion wave and its
// facing test (decompiled/MeduziStoneEyesBehavior.cs). The behaviour itself is a BasicAttackBehavior on
// the live Gorgun prefab: its own Update() starts its own animation clip through the actor's real
// AIAnimator, the engine's own tk2dSpriteAnimator plays that clip, and the clip's own "fire" event frame
// runs the original private AnimationEventTriggered handler, which calls the real
// Exploder.DoDistortionWave and then expands the ring while it writes the real
// PlayerController.CurrentStoneGunTimer for every eligible player inside the wave band whose facing is
// outside the original 45-degree skip window. Nothing here re-implements that: the behaviour object on
// the spawned prefab is wired with the exact Init/Start calls BehaviorSpeculator.StartBehaviors makes,
// its own Update/Upkeep/ContinuousUpdate are pumped in the engine's own order, and every number in the
// evidence below is read off the objects the original created.
//
// Contract: docs/current ticket #71 (Gitea) and metis-71 rev5 plan (task-100 description, task-107 A
// review). The ticket's own test id is meduzi-stone-eyes-wave and its attack entry id is
// ATK-BOSS-MEDUZI-STONE-EYES; both are published below and the wrapper refuses a record that names a
// different one. The instance id is the record file's stem because run_real_play_probe.ps1 resolves
// tests/projectile-instances/<ProjectileInstance>.json from it.
//
// What this fixture deliberately does NOT do:
//   * it never calls AnimationEventTriggered, never fakes a clip, never sets m_state/m_timer/m_distortionCenter;
//   * it never calls Exploder.DoDistortionWave itself, never writes CurrentStoneGunTimer and never invents
//     a ring: the wave, the ring radius and the stone timer are all produced by the original code paths;
//   * it never spawns a second PlayerController: the product represents a teammate as a ghost plus a
//     proxy rigidbody (src/EtgMultiplayerActiveEffects.cs:2047 and src/EtgMultiplayerTargets.cs:11-17
//     show that GameManager.AllPlayers on one authority holds only that process's real players), so the
//     two invocations of the facing matrix use the same real player at a fixed distance with two real
//     facing directions. "Two real players inside one wave" is recorded as uncovered, not faked.
//   * it never removes, hides or retimes a wave, a background bullet or a native VFX.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using System.Reflection;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string MeduziStoneEyesInstanceId = "meduzi-stone-eyes-wave";
    private const string MeduziStoneEyesTestId = "meduzi-stone-eyes-wave";
    private const string MeduziStoneEyesAttackId = "ATK-BOSS-MEDUZI-STONE-EYES";
    private const int MeduziStoneEyesIssueId = 71;

    // Bounds. Every one of them is derived from this ticket's own worst case and every overflow is
    // counted and published; none of them is a silent skip.
    private const int MeduziStoneEyesMaxInvocations = 8;          // wrapper -Waves range is 2..8
    private const int MeduziStoneEyesMaxSamplesPerInvocation = 900;
    private const int MeduziStoneEyesMaxWaveCalls = 64;
    private const int MeduziStoneEyesMaxWriteRows = 256;
    private const int MeduziStoneEyesMaxAnimationRows = 2400;
    private const int MeduziStoneEyesMaxReplicaRows = 8;
    private const int MeduziStoneEyesMaxReplicaSamples = 1800;
    private const int MeduziStoneEyesMaxGhostSamples = 2400;
    private const int MeduziStoneEyesMaxPlayerTimerSamples = 2400;
    private const int MeduziStoneEyesMaxBackgroundRows = 128;
    private const int MeduziStoneEyesMaxBankAuditRows = 256;
    private const int MeduziStoneEyesMaxEnemyDbAuditRows = 1024;
    private const int MeduziStoneEyesInFireCaptureLimit = 4;
    private const float MeduziStoneEyesInFireCaptureSpacing = 2f;
    private const float MeduziStoneEyesFireTimeoutSeconds = 12f;
    private const float MeduziStoneEyesEndTimeoutSeconds = 20f;
    private const float MeduziStoneEyesRingTolerance = .02f;
    private const float MeduziStoneEyesPlayerDistanceFraction = .5f;
    private const float MeduziStoneEyesAngleThreshold = 45f;
    private const float MeduziStoneEyesBandHalfWidth = .25f;
    private const float MeduziStoneEyesStoneTolerance = .01f;
    private const float MeduziStoneEyesRadiusTolerance = .5f;
    // Same-frame semantics: the original reads shootPoint.transform.position inside the fire frame and
    // passes exactly that value to Exploder.DoDistortionWave (decompiled/MeduziStoneEyesBehavior.cs:122-123),
    // so the hook's own same-frame read is the baseline and only float noise separates the two.
    private const float MeduziStoneEyesCenterTolerance = .001f;
    private const float MeduziStoneEyesValueTolerance = 1e-4f;
    private const int MeduziStoneEyesBackgroundTotal = 64;        // record.load_tiers.P
    private const int MeduziStoneEyesBackgroundInitial = 16;
    private const int MeduziStoneEyesBackgroundPerWave = 8;
    private const float MeduziStoneEyesPlayerGapDegrees = 30f;

    private bool MeduziStoneEyesMode
    {
        get { return string.Equals(projectileInstanceId, MeduziStoneEyesInstanceId, StringComparison.Ordinal); }
    }

    private string MeduziStoneEyesArg(string name, string fallback)
    {
        string value = Arg(name);
        return string.IsNullOrEmpty(value) ? fallback : value;
    }

    private sealed class MeduziStoneEyesFrameSample
    {
        public int frame;
        public float seconds;
        public string state;
        public float timer, smooth, previousWave, distance, angleDegrees;
        public bool animationPlaying, firing, playerDead, playerInvulnerable, playerVulnerable, eligible, inBand;
        public float playerTimerBefore, playerTimerAfter;
        public int writeCount;
    }

    private sealed class MeduziStoneEyesWrite
    {
        public int frame;
        public float seconds, distance, angleDegrees, previousTimer, timer;
        public string source;
    }

    private sealed class MeduziStoneEyesWaveCall
    {
        public int frame;
        public float seconds;
        public string stateAtCall;
        public float centerX, centerY, intensity, thickness, maxRadius, duration;
        public int invocation;
        // Same-frame baseline: the original's AnimationEventTriggered reads shootPoint.transform.position
        // right before it calls DoDistortionWave; the hook records that read before the original body runs
        // and once more after it returns, so the expectation is the same frame instead of a wiring snapshot.
        public float shootPointBeforeX, shootPointBeforeY, shootPointAfterX, shootPointAfterY;
        public bool shootPointBeforeOk, shootPointAfterOk, shootPointSameFrame;
    }

    private sealed class MeduziStoneEyesInvocation
    {
        public int index;
        public string facingLabel;
        public bool expectWrite;
        public float facingAngle, measuredAngleDegrees;
        public int startFrame;
        public float startSeconds;
        public string startingState;
        public int updateCalls;
        public string updateResult;
        public bool startedContinuous;
        public int fireFrame = -1;
        public float fireSeconds = -1f;
        public int firstRingFrame = -1;
        public float firstRingRadius;
        public int lastSampleFrame = -1;
        public int endFrame = -1;
        public bool finished, endCalled, endReturnedIdle;
        public int ringSamples, ringFormulaBad, ringMonotonicBad, ringBandFrames;
        public float finalRadius, maximumRadiusObserved;
        public bool animationObserved, animationClipFireFramePresent;
        public string animationClip;
        public int animationFirstFrame = -1, animationFireFrame = -1, animationLastFrame = -1;
        public int animationSamples, animationChanges;
        public int eligibleFrames;
        public int writeCount;
        public int firstWriteFrame = -1;
        public float firstWriteTimer, firstWriteSeconds, peakTimer;
        public int zeroFrame = -1;
        public float zeroSeconds = -1f;
        public bool writeDuringRingBand;
        public int bandEligibleFrames;
        public float durationSeconds;
        public int distortionCalls;
        public bool distortionParamsMatched;
        public float centerResidual = -1f;
        public float expectedCenterX = -1f, expectedCenterY = -1f;
        public bool sameFrameShootPointObserved;
        public string failure;
        public readonly List<MeduziStoneEyesFrameSample> samples = new List<MeduziStoneEyesFrameSample>();
        public readonly List<MeduziStoneEyesWrite> writes = new List<MeduziStoneEyesWrite>();
        public readonly List<MeduziStoneEyesWaveCall> waveCalls = new List<MeduziStoneEyesWaveCall>();
    }

    private sealed class MeduziStoneEyesReplica
    {
        public int netId;
        public int samples, missingActorSamples, onScreenSamples;
        public int firstFrame, lastFrame;
        public float firstX, firstY, lastX, lastY;
        public int clipSamples, clipChanges;
        public string firstClip, lastClip;
        public int firstClipIndex = -1, lastClipIndex = -1;
        public int firstClipFrame = -1, lastClipFrame = -1;
        public bool rendererEnabled;
        public string matchMethod;
        public readonly List<Dictionary<string, object>> positions = new List<Dictionary<string, object>>();
        public readonly List<Dictionary<string, object>> clips = new List<Dictionary<string, object>>();
    }

    private sealed class MeduziStoneEyesBackgroundBullet
    {
        public int ordinal, spawnFrame;
        public float x, y, direction, speed;
        public Projectile projectile;
        public string entry, prefab, guid, sourceKind, enemyEntry;
        public bool destroyed;
        public int destroyFrame = -1;
    }

    // Discovery + binding.
    private AIActor meduziStoneEyesPrefabToSpawn;
    private AIActor meduziStoneEyesActor;
    private MeduziStoneEyesBehavior meduziStoneEyesBehavior;
    private string meduziStoneEyesMatchedEntry, meduziStoneEyesPrefabName, meduziStoneEyesPrefabGuid;
    private int meduziStoneEyesBankScanned, meduziStoneEyesBankMatches, meduziStoneEyesBankNoBehavior;
    private readonly List<string> meduziStoneEyesBankScan = new List<string>();
    private string meduziStoneEyesClipName, meduziStoneEyesAnim, meduziStoneEyesShootPointName;
    private int meduziStoneEyesClipFireFrame = -1, meduziStoneEyesClipFrameCount;
    private float meduziStoneEyesMaxRadius, meduziStoneEyesDuration, meduziStoneEyesStoneDuration;
    private float meduziStoneEyesIntensity, meduziStoneEyesThickness;
    private float meduziStoneEyesCooldown, meduziStoneEyesInitialCooldown, meduziStoneEyesMinRange, meduziStoneEyesRange;
    private string meduziStoneEyesGroupName;
    private int meduziStoneEyesBehaviorCount;
    private bool meduziStoneEyesWired, meduziStoneEyesPrefabValuesRead;
    private string meduziStoneEyesWiredError;
    private string meduziStoneEyesActorName, meduziStoneEyesBankName;
    private float meduziStoneEyesWaveCenterX, meduziStoneEyesWaveCenterY;
    private float meduziStoneEyesPlayerDistance;
    private string meduziStoneEyesHarnessReason;

    // Run state.
    private bool meduziStoneEyesRunning, meduziStoneEyesMotion, meduziStoneEyesValidated;
    private bool meduziStoneEyesPassed, meduziStoneEyesHarnessFailed, meduziStoneEyesUncovered;
    private bool meduziStoneEyesArmed, meduziStoneEyesContinuous, meduziStoneEyesInvocationFinished;
    private bool meduziStoneEyesObservationArgPresent, meduziStoneEyesCountArgPresent;
    private int meduziStoneEyesRequestedInvocations, meduziStoneEyesRequestedSeconds;
    private int meduziStoneEyesKeptInvocations, meduziStoneEyesSeedsTried;
    private MeduziStoneEyesInvocation meduziStoneEyesCurrent;
    private MeduziStoneEyesInvocation meduziStoneEyesLastWriteInvocation;
    private float meduziStoneEyesLastFireSeconds = -99f;
    private readonly List<MeduziStoneEyesInvocation> meduziStoneEyesInvocations = new List<MeduziStoneEyesInvocation>();
    private readonly List<MeduziStoneEyesWaveCall> meduziStoneEyesWaveCalls = new List<MeduziStoneEyesWaveCall>();
    private readonly List<MeduziStoneEyesWrite> meduziStoneEyesWrites = new List<MeduziStoneEyesWrite>();
    private readonly List<Dictionary<string, object>> meduziStoneEyesAnimationRows = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> meduziStoneEyesChecks = new List<Dictionary<string, object>>();
    private readonly List<string> meduziStoneEyesUnobserved = new List<string>();
    private readonly List<string> meduziStoneEyesUncoveredItems = new List<string>();
    private int meduziStoneEyesFailures;
    private float meduziStoneEyesStarted, meduziStoneEyesObservedSeconds;
    private int meduziStoneEyesStartFrame = -1;

    // Performance window + background load.
    private int meduziStoneEyesWindowFrames, meduziStoneEyesWindowLiveFrames, meduziStoneEyesWindowPeakLive;
    private int meduziStoneEyesBackgroundRequested, meduziStoneEyesBackgroundGenerated, meduziStoneEyesBackgroundAttempted;
    // Tier-P applicability: the record's performance_acceptance only allows the background barrage when the
    // spawned actor's own AIBulletBank really carries a spawnable plain real projectile; a complete per-entry
    // audit is published either way, and a proven absence is recorded as not-applicable (resource does not
    // exist) instead of failing the fixture.
    private bool meduziStoneEyesTierPApplicable;
    private string meduziStoneEyesTierPStatus = "none";
    private string meduziStoneEyesTierPReason;
    private string meduziStoneEyesPerformanceLoad;
    private readonly List<Dictionary<string, object>> meduziStoneEyesBankAudit = new List<Dictionary<string, object>>();
    private int meduziStoneEyesBankAuditTotal, meduziStoneEyesBankAuditAccepted, meduziStoneEyesBankAuditRejected, meduziStoneEyesBankAuditDropped;
    // rev6 D6: own-bank first, then the live EnemyDatabase fallback (same #47 plain-projectile filter).
    private string meduziStoneEyesBackgroundSourceKind;
    private string meduziStoneEyesBackgroundGuid, meduziStoneEyesBackgroundEnemyEntry;
    private string meduziStoneEyesBackgroundCadence, meduziStoneEyesBackgroundFailure;
    private GameObject meduziStoneEyesBackgroundBulletPrefab;
    private readonly List<Dictionary<string, object>> meduziStoneEyesEnemyDbAudit = new List<Dictionary<string, object>>();
    private int meduziStoneEyesEnemyDbScanned, meduziStoneEyesEnemyDbTotal, meduziStoneEyesEnemyDbDropped;
    private int meduziStoneEyesEnemyDbUnreadablePrefabs;
    private bool meduziStoneEyesBackgroundScanComplete;
    private string meduziStoneEyesBackgroundEntry, meduziStoneEyesBackgroundPrefab, meduziStoneEyesBackgroundSource;
    private float meduziStoneEyesBackgroundSpeed;
    private int meduziStoneEyesBackgroundAlive, meduziStoneEyesBackgroundAlivePeak;
    private readonly List<MeduziStoneEyesBackgroundBullet> meduziStoneEyesBackgroundBullets = new List<MeduziStoneEyesBackgroundBullet>();
    private readonly List<string> meduziStoneEyesLoadSeries = new List<string>();

    // Replica / peer observations.
    private readonly List<MeduziStoneEyesReplica> meduziStoneEyesReplicas = new List<MeduziStoneEyesReplica>();
    private int meduziStoneEyesReplicaFoundFrames, meduziStoneEyesReplicaMissingFrames;
    private readonly List<Dictionary<string, object>> meduziStoneEyesGhostRows = new List<Dictionary<string, object>>();
    private int meduziStoneEyesGhostFoundSamples, meduziStoneEyesGhostStoneSamples, meduziStoneEyesGhostMissingMaterial;
    private string meduziStoneEyesGhostSlotLabel;
    private readonly List<Dictionary<string, object>> meduziStoneEyesPlayerTimerRows = new List<Dictionary<string, object>>();
    private int meduziStoneEyesPlayerTimerSamples;
    private long meduziStoneEyesMeterFrames, meduziStoneEyesMeterBit3Frames;
    private byte meduziStoneEyesMeterLastBits;
    private bool meduziStoneEyesMeterReadable = true;

    // Screenshots.
    private readonly List<Dictionary<string, object>> meduziStoneEyesInFireCaptures = new List<Dictionary<string, object>>();
    private float meduziStoneEyesNextCaptureAt;
    private bool meduziStoneEyesCaptureRequested;
    private int meduziStoneEyesCaptureFailed;

    private void InstallMeduziStoneEyesDiagnostics(Harmony observation)
    {
        if (!MeduziStoneEyesMode) return;
        // The ONLY write the original does with the wave's numbers: Exploder.DoDistortionWave(center,
        // distortionIntensity, distortionThickness, distortionMaxRadius, distortionDuration). The prefix
        // records the call the original made and who was driving it; it never changes an argument.
        MethodInfo distortion = AccessTools.Method(typeof(Exploder), "DoDistortionWave",
            new Type[] { typeof(Vector2), typeof(float), typeof(float), typeof(float), typeof(float) });
        if (distortion == null)
        {
            Log("MEDUZI-STONE-EYES install error: Exploder.DoDistortionWave overload not found");
            return;
        }
        observation.Patch(distortion,
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "MeduziBeforeDistortionWave"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "MeduziAfterDistortionWave"));
        Log("MEDUZI-STONE-EYES diagnostics installed: Exploder.DoDistortionWave hook");
    }

    public static void MeduziBeforeDistortionWave(Vector2 center, float distortionIntensity, float distortionRadius,
        float maxRadius, float duration)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.meduziStoneEyesRunning || p.meduziStoneEyesBehavior == null) return;
        MeduziStoneEyesWaveCall call = new MeduziStoneEyesWaveCall();
        call.frame = Time.frameCount;
        call.seconds = Time.realtimeSinceStartup - p.meduziStoneEyesStarted;
        call.stateAtCall = p.MeduziStoneEyesReadState();
        call.centerX = center.x; call.centerY = center.y;
        // The original body (decompiled :122) reads shootPoint.transform.position after this prefix and
        // passes that exact value on, so the same-frame read here is the correct expectation baseline.
        try
        {
            Vector3 before = p.meduziStoneEyesBehavior.shootPoint.transform.position;
            call.shootPointBeforeX = before.x;
            call.shootPointBeforeY = before.y;
            call.shootPointBeforeOk = true;
        }
        catch (Exception beforeError)
        {
            p.Log("MEDUZI-STONE-EYES-WAVE shootPoint before read error=" + beforeError);
        }
        call.intensity = distortionIntensity;
        call.thickness = distortionRadius;
        call.maxRadius = maxRadius;
        call.duration = duration;
        call.invocation = p.meduziStoneEyesCurrent == null ? -1 : p.meduziStoneEyesCurrent.index;
        if (p.meduziStoneEyesWaveCalls.Count < MeduziStoneEyesMaxWaveCalls) p.meduziStoneEyesWaveCalls.Add(call);
        if (p.meduziStoneEyesCurrent != null && p.meduziStoneEyesCurrent.waveCalls.Count < MeduziStoneEyesMaxWaveCalls)
            p.meduziStoneEyesCurrent.waveCalls.Add(call);
        if (p.meduziStoneEyesCurrent != null) p.meduziStoneEyesCurrent.distortionCalls++;
        p.Log("MEDUZI-STONE-EYES-WAVE center=" + center.x.ToString("R", CultureInfo.InvariantCulture) + ","
            + center.y.ToString("R", CultureInfo.InvariantCulture)
            + " intensity=" + distortionIntensity.ToString("R", CultureInfo.InvariantCulture)
            + " thickness=" + distortionRadius.ToString("R", CultureInfo.InvariantCulture)
            + " maxRadius=" + maxRadius.ToString("R", CultureInfo.InvariantCulture)
            + " duration=" + duration.ToString("R", CultureInfo.InvariantCulture)
            + " state=" + call.stateAtCall + " frame=" + call.frame);
    }

    // Same-frame after-read: the original body read the same transform and passed it to DoDistortionWave,
    // so a read immediately after the call must still see the identical world position. The call object is
    // shared with the invocation's own list (same reference), so filling it here is visible to the validation
    // and the evidence. If the transform moved between the two reads the call is published as not-same-frame
    // and the assertion fails instead of silently accepting the drift.
    public static void MeduziAfterDistortionWave(Vector2 center, float distortionIntensity, float distortionRadius,
        float maxRadius, float duration)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.meduziStoneEyesRunning || p.meduziStoneEyesBehavior == null) return;
        try
        {
            Vector3 after = p.meduziStoneEyesBehavior.shootPoint.transform.position;
            for (int i = p.meduziStoneEyesWaveCalls.Count - 1; i >= 0; i--)
            {
                MeduziStoneEyesWaveCall call = p.meduziStoneEyesWaveCalls[i];
                if (call.frame != Time.frameCount || call.shootPointAfterOk) continue;
                call.shootPointAfterX = after.x;
                call.shootPointAfterY = after.y;
                call.shootPointAfterOk = true;
                call.shootPointSameFrame = call.shootPointBeforeOk
                    && Mathf.Abs(after.x - call.shootPointBeforeX) <= MeduziStoneEyesCenterTolerance
                    && Mathf.Abs(after.y - call.shootPointBeforeY) <= MeduziStoneEyesCenterTolerance;
                p.Log("MEDUZI-STONE-EYES-WAVE shootPoint same-frame before="
                    + call.shootPointBeforeX.ToString("R", CultureInfo.InvariantCulture) + ","
                    + call.shootPointBeforeY.ToString("R", CultureInfo.InvariantCulture) + " after="
                    + after.x.ToString("R", CultureInfo.InvariantCulture) + ","
                    + after.y.ToString("R", CultureInfo.InvariantCulture)
                    + " sameFrame=" + call.shootPointSameFrame);
                break;
            }
        }
        catch (Exception afterError)
        {
            p.Log("MEDUZI-STONE-EYES-WAVE shootPoint after read error=" + afterError);
        }
    }

    private string MeduziStoneEyesReadState()
    {
        if (meduziStoneEyesBehavior == null) return "missing";
        try { return Convert.ToString(Member<object>(meduziStoneEyesBehavior, "m_state")); }
        catch (Exception) { return "unreadable"; }
    }

    private float MeduziStoneEyesReadTimer()
    {
        if (meduziStoneEyesBehavior == null) return 0f;
        try { return Member<float>(meduziStoneEyesBehavior, "m_timer"); }
        catch (Exception) { return 0f; }
    }

    private float MeduziStoneEyesReadPreviousWave()
    {
        if (meduziStoneEyesBehavior == null) return 0f;
        try { return Member<float>(meduziStoneEyesBehavior, "m_prevWaveDist"); }
        catch (Exception) { return 0f; }
    }

    private Vector2 MeduziStoneEyesReadCenter()
    {
        if (meduziStoneEyesBehavior == null) return Vector2.zero;
        try { return Member<Vector2>(meduziStoneEyesBehavior, "m_distortionCenter"); }
        catch (Exception) { return Vector2.zero; }
    }

    private bool MeduziStoneEyesReadUpdateEveryFrame()
    {
        if (meduziStoneEyesBehavior == null) return false;
        try { return Member<bool>(meduziStoneEyesBehavior, "m_updateEveryFrame"); }
        catch (Exception) { return false; }
    }

    // ------------------------------------------------------------------ discovery (read-only on both peers)
    private static void MeduziStoneEyesCollectBehaviors(IList behaviors, List<MeduziStoneEyesBehavior> found)
    {
        if (behaviors == null) return;
        for (int i = 0; i < behaviors.Count; i++)
        {
            object item = behaviors[i];
            if (item == null) continue;
            MeduziStoneEyesBehavior direct = item as MeduziStoneEyesBehavior;
            if (direct != null) { found.Add(direct); continue; }
            AttackBehaviorGroup group = item as AttackBehaviorGroup;
            if (group == null || group.AttackBehaviors == null) continue;
            List<AttackBehaviorBase> inner = new List<AttackBehaviorBase>();
            for (int j = 0; j < group.AttackBehaviors.Count; j++)
                if (group.AttackBehaviors[j] != null && group.AttackBehaviors[j].Behavior != null)
                    inner.Add(group.AttackBehaviors[j].Behavior);
            MeduziStoneEyesCollectBehaviors(inner, found);
        }
    }

    private static int MeduziStoneEyesClipFireFrame(tk2dSpriteAnimationClip clip)
    {
        if (clip == null || clip.frames == null) return -1;
        for (int i = 0; i < clip.frames.Length; i++)
        {
            tk2dSpriteAnimationFrame frame = clip.GetFrame(i);
            if (frame != null && frame.eventInfo == "fire") return i;
        }
        return -1;
    }

    // The behaviour names its animation by string (anim) and the AIAnimator resolves a directional
    // clip name from it. The discovered prefab's own library is asked which clips that name can really
    // play; a clip with the original "fire" event frame is required, because the whole ticket hangs on
    // the real fire event running the original handler. Source defaults are never substituted for a
    // prefab value here: every field below is read off the live component.
    private bool MeduziStoneEyesFindClip(tk2dSpriteAnimator animator, string animName, out string clipName,
        out int fireFrame, out int frameCount, out int matchingClips, out string problem)
    {
        clipName = null; fireFrame = -1; frameCount = 0; matchingClips = 0; problem = null;
        if (animator == null) { problem = "the prefab exposes no tk2dSpriteAnimator"; return false; }
        if (animator.Library == null || animator.Library.clips == null)
        { problem = "the prefab's sprite animator exposes no animation library"; return false; }
        tk2dSpriteAnimationClip[] clips = animator.Library.clips;
        for (int i = 0; i < clips.Length; i++)
        {
            tk2dSpriteAnimationClip clip = clips[i];
            if (clip == null || string.IsNullOrEmpty(clip.name)) continue;
            bool match = clip.name == animName
                || clip.name.StartsWith(animName + "_", StringComparison.Ordinal)
                || clip.name.StartsWith(animName + "-", StringComparison.Ordinal);
            if (!match) continue;
            matchingClips++;
            int fire = MeduziStoneEyesClipFireFrame(clip);
            if (fire < 0) continue;
            if (clipName == null || fireFrame < 0 || fire < fireFrame)
            { clipName = clip.name; fireFrame = fire; frameCount = clip.frames.Length; }
        }
        if (clipName == null)
        {
            problem = "no prefab clip named '" + animName + "' (or '" + animName + "_*') carries an"
                + " eventInfo == \"fire\" frame; the original fire handler could never run (matching clips="
                + matchingClips + ")";
            return false;
        }
        return true;
    }

    private bool DiscoverMeduziStoneEyes(out string problem)
    {
        problem = null;
        meduziStoneEyesBankScan.Clear();
        meduziStoneEyesPrefabToSpawn = null;
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        if (!EnemyDatabase.HasInstance)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        int scanned = 0;
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            scanned++;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (prefab == null || prefab.healthHaver == null || prefab.behaviorSpeculator == null)
            { meduziStoneEyesBankNoBehavior++; continue; }
            List<MeduziStoneEyesBehavior> behaviors = new List<MeduziStoneEyesBehavior>();
            MeduziStoneEyesCollectBehaviors(prefab.behaviorSpeculator.AttackBehaviors, behaviors);
            if (behaviors.Count == 0) { meduziStoneEyesBankNoBehavior++; continue; }
            MeduziStoneEyesBehavior usable = null;
            string clipName = null, animName = null;
            int fireFrame = -1, frameCount = 0, matching = 0;
            for (int i = 0; i < behaviors.Count; i++)
            {
                MeduziStoneEyesBehavior behavior = behaviors[i];
                if (behavior == null) continue;
                if (behavior.shootPoint == null)
                {
                    meduziStoneEyesBankScan.Add(entry.name + " (skipped: behaviour " + i + " exposes no shootPoint)");
                    continue;
                }
                if (string.IsNullOrEmpty(behavior.anim))
                {
                    meduziStoneEyesBankScan.Add(entry.name + " (skipped: behaviour " + i + " exposes no anim)");
                    continue;
                }
                string candidateClip; int candidateFire; int candidateFrames; int candidateMatching; string candidateProblem;
                tk2dSpriteAnimator animator = prefab.aiAnimator == null ? null : prefab.aiAnimator.spriteAnimator;
                if (!MeduziStoneEyesFindClip(animator, behavior.anim, out candidateClip, out candidateFire,
                        out candidateFrames, out candidateMatching, out candidateProblem))
                {
                    meduziStoneEyesBankScan.Add(entry.name + " (skipped: behaviour " + i + ": " + candidateProblem + ")");
                    continue;
                }
                usable = behavior;
                animName = behavior.anim;
                clipName = candidateClip;
                fireFrame = candidateFire;
                frameCount = candidateFrames;
                matching = candidateMatching;
                break;
            }
            if (usable == null) continue;
            MeduziStoneEyesBehavior prefabFirst = behaviors.Count > 0 ? behaviors[0] : null;
            if (prefabFirst != usable)
                meduziStoneEyesBankScan.Add(entry.name + " (behaviour 0 unusable; using a later behaviour)");
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
            if (prefab == null || clipName == null || animName == null) continue;
            meduziStoneEyesBankMatches = candidates.Count;
        }
        meduziStoneEyesBankScanned = scanned;
        meduziStoneEyesBankMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase prefab carries a MeduziStoneEyesBehavior with a shootPoint and an"
                + " animation clip whose own frames carry the original eventInfo == \"fire\" event, together"
                + " with a health haver (scanned=" + scanned + ", without behaviour=" + meduziStoneEyesBankNoBehavior + ")";
            return false;
        }
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        for (int i = 0; i < candidates.Count; i++)
            meduziStoneEyesBankScan.Add(candidates[i].Key + (i == 0 ? " (used)" : " (registered, not used)"));
        meduziStoneEyesMatchedEntry = candidates[0].Key;
        meduziStoneEyesPrefabToSpawn = candidates[0].Value;
        meduziStoneEyesPrefabName = candidates[0].Value.name;
        meduziStoneEyesPrefabGuid = candidates[0].Value.EnemyGuid;
        List<MeduziStoneEyesBehavior> chosenBehaviors = new List<MeduziStoneEyesBehavior>();
        MeduziStoneEyesCollectBehaviors(candidates[0].Value.behaviorSpeculator.AttackBehaviors, chosenBehaviors);
        MeduziStoneEyesBehavior chosenBehavior = null;
        string chosenClip = null, chosenAnim = null;
        int chosenFire = -1, chosenFrames = 0, chosenMatching = 0;
        for (int i = 0; i < chosenBehaviors.Count; i++)
        {
            MeduziStoneEyesBehavior candidate = chosenBehaviors[i];
            if (candidate == null || candidate.shootPoint == null || string.IsNullOrEmpty(candidate.anim)) continue;
            tk2dSpriteAnimator candidateAnimator = candidates[0].Value.aiAnimator == null
                ? null : candidates[0].Value.aiAnimator.spriteAnimator;
            string currentClip; int currentFire; int currentFrames; int currentMatching; string currentProblem;
            if (!MeduziStoneEyesFindClip(candidateAnimator, candidate.anim, out currentClip, out currentFire,
                    out currentFrames, out currentMatching, out currentProblem)) continue;
            chosenBehavior = candidate;
            chosenAnim = candidate.anim;
            chosenClip = currentClip;
            chosenFire = currentFire;
            chosenFrames = currentFrames;
            chosenMatching = currentMatching;
            break;
        }
        if (chosenBehavior == null)
        {
            problem = "the chosen prefab stopped exposing a usable MeduziStoneEyesBehavior while the scan ran";
            meduziStoneEyesPrefabToSpawn = null;
            return false;
        }
        meduziStoneEyesBehaviorCount = chosenBehaviors.Count;
        meduziStoneEyesAnim = chosenAnim;
        meduziStoneEyesClipName = chosenClip;
        meduziStoneEyesClipFireFrame = chosenFire;
        meduziStoneEyesClipFrameCount = chosenFrames;
        Log("MEDUZI-STONE-EYES discovery chosen=" + meduziStoneEyesMatchedEntry + " clips=" + chosenMatching);
        return true;
    }

    // Reads every prefab value this ticket must bind at runtime. Runs on both peers against the live
    // discovered prefab, so the client's half of the evidence is bound to the same real values the
    // authority uses instead of to a source default.
    private bool MeduziStoneEyesReadPrefabValues(out string problem)
    {
        problem = null;
        meduziStoneEyesPrefabValuesRead = false;
        if (meduziStoneEyesPrefabToSpawn == null) { problem = "the discovered prefab is gone"; return false; }
        List<MeduziStoneEyesBehavior> behaviors = new List<MeduziStoneEyesBehavior>();
        if (meduziStoneEyesPrefabToSpawn.behaviorSpeculator != null)
            MeduziStoneEyesCollectBehaviors(meduziStoneEyesPrefabToSpawn.behaviorSpeculator.AttackBehaviors, behaviors);
        if (behaviors.Count == 0) { problem = "the discovered prefab exposes no MeduziStoneEyesBehavior"; return false; }
        MeduziStoneEyesBehavior behavior = null;
        for (int i = 0; i < behaviors.Count; i++)
        {
            MeduziStoneEyesBehavior candidate = behaviors[i];
            if (candidate == null || candidate.shootPoint == null || string.IsNullOrEmpty(candidate.anim)) continue;
            tk2dSpriteAnimator candidateAnimator = meduziStoneEyesPrefabToSpawn.aiAnimator == null
                ? null : meduziStoneEyesPrefabToSpawn.aiAnimator.spriteAnimator;
            string probeClip; int probeFire; int probeFrames; int probeMatching; string probeProblem;
            if (!MeduziStoneEyesFindClip(candidateAnimator, candidate.anim, out probeClip, out probeFire,
                    out probeFrames, out probeMatching, out probeProblem)) continue;
            behavior = candidate;
            break;
        }
        if (behavior == null)
        {
            problem = "no discovered behaviour exposes a usable shootPoint and animation clip with the original fire event";
            return false;
        }
        meduziStoneEyesBehaviorCount = behaviors.Count;
        meduziStoneEyesBehavior = behavior;
        if (behavior.shootPoint == null) { problem = "the discovered behaviour exposes no shootPoint"; return false; }
        if (string.IsNullOrEmpty(behavior.anim)) { problem = "the discovered behaviour exposes no anim"; return false; }
        tk2dSpriteAnimator animator = meduziStoneEyesPrefabToSpawn.aiAnimator == null
            ? null : meduziStoneEyesPrefabToSpawn.aiAnimator.spriteAnimator;
        string clipName; int fireFrame; int frameCount; int matching; string clipProblem;
        if (!MeduziStoneEyesFindClip(animator, behavior.anim, out clipName, out fireFrame, out frameCount,
                out matching, out clipProblem))
        { problem = clipProblem; return false; }
        meduziStoneEyesAnim = behavior.anim;
        meduziStoneEyesClipName = clipName;
        meduziStoneEyesClipFireFrame = fireFrame;
        meduziStoneEyesClipFrameCount = frameCount;
        meduziStoneEyesShootPointName = behavior.shootPoint.name;
        meduziStoneEyesMaxRadius = behavior.distortionMaxRadius;
        meduziStoneEyesDuration = behavior.distortionDuration;
        meduziStoneEyesStoneDuration = behavior.stoneDuration;
        meduziStoneEyesIntensity = behavior.distortionIntensity;
        meduziStoneEyesThickness = behavior.distortionThickness;
        meduziStoneEyesCooldown = behavior.Cooldown;
        meduziStoneEyesInitialCooldown = behavior.InitialCooldown;
        meduziStoneEyesMinRange = behavior.MinRange;
        meduziStoneEyesRange = behavior.Range;
        meduziStoneEyesGroupName = behavior.GroupName;
        if (meduziStoneEyesMaxRadius <= 0f || meduziStoneEyesDuration <= 0f || meduziStoneEyesStoneDuration <= 0f)
        {
            problem = "the discovered prefab's own radii/durations are unusable: maxRadius="
                + meduziStoneEyesMaxRadius.ToString("R", CultureInfo.InvariantCulture) + " duration="
                + meduziStoneEyesDuration.ToString("R", CultureInfo.InvariantCulture) + " stone="
                + meduziStoneEyesStoneDuration.ToString("R", CultureInfo.InvariantCulture);
            return false;
        }
        meduziStoneEyesPrefabValuesRead = true;
        Log("MEDUZI-STONE-EYES prefab entry=" + meduziStoneEyesMatchedEntry + " prefab=" + meduziStoneEyesPrefabName
            + " guid=" + meduziStoneEyesPrefabGuid + " behaviours=" + behaviors.Count
            + " anim=" + behavior.anim + " clip=" + clipName + " fireFrame=" + fireFrame
            + " frames=" + frameCount
            + " maxRadius=" + meduziStoneEyesMaxRadius.ToString("R", CultureInfo.InvariantCulture)
            + " duration=" + meduziStoneEyesDuration.ToString("R", CultureInfo.InvariantCulture)
            + " stone=" + meduziStoneEyesStoneDuration.ToString("R", CultureInfo.InvariantCulture)
            + " intensity=" + meduziStoneEyesIntensity.ToString("R", CultureInfo.InvariantCulture)
            + " thickness=" + meduziStoneEyesThickness.ToString("R", CultureInfo.InvariantCulture)
            + " cooldown=" + meduziStoneEyesCooldown.ToString("R", CultureInfo.InvariantCulture)
            + " initialCooldown=" + meduziStoneEyesInitialCooldown.ToString("R", CultureInfo.InvariantCulture)
            + " range=" + meduziStoneEyesRange.ToString("R", CultureInfo.InvariantCulture)
            + " minRange=" + meduziStoneEyesMinRange.ToString("R", CultureInfo.InvariantCulture)
            + " group=" + (meduziStoneEyesGroupName == null ? "none" : meduziStoneEyesGroupName)
            + " matchingClips=" + matching);
        return true;
    }

    // The spawned actor carries the same serialized behaviour list as the prefab. This finds the one
    // behaviour object that belongs to this actor, never a prototype.
    private bool MeduziStoneEyesFindSpawnedBehavior(out MeduziStoneEyesBehavior found, out string problem)
    {
        found = null;
        problem = null;
        if (meduziStoneEyesActor == null || meduziStoneEyesActor.behaviorSpeculator == null)
        { problem = "the spawned actor exposes no behavior speculator"; return false; }
        List<MeduziStoneEyesBehavior> behaviors = new List<MeduziStoneEyesBehavior>();
        MeduziStoneEyesCollectBehaviors(meduziStoneEyesActor.behaviorSpeculator.AttackBehaviors, behaviors);
        for (int i = 0; i < behaviors.Count; i++)
        {
            MeduziStoneEyesBehavior behavior = behaviors[i];
            if (behavior == null || behavior.shootPoint == null || string.IsNullOrEmpty(behavior.anim)) continue;
            if (found != null)
            { problem = "the spawned actor carries more than one MeduziStoneEyesBehavior"; return false; }
            found = behavior;
        }
        if (found == null) { problem = "the spawned actor carries no MeduziStoneEyesBehavior"; return false; }
        return true;
    }

    // The engine's own wiring: BehaviorSpeculator.StartBehaviors is the only caller of BehaviorBase.Init
    // and BehaviorBase.Start (decompiled/BehaviorSpeculator.cs:582-588), and those are exactly what
    // install m_gameObject/m_aiActor/m_aiShooter/m_aiAnimator and the sprite animator's
    // AnimationEventTriggered subscription the original fire handler lives on. The speculator itself is
    // left disabled so its own Update cannot race this driver's pump; the two calls below are the same
    // two it would have made, in its order, on this same behaviour object.
    private bool MeduziStoneEyesWireBehavior(out string problem)
    {
        problem = null;
        if (meduziStoneEyesBehavior == null || meduziStoneEyesActor == null)
        { problem = "the matched behaviour or its actor is gone before it could be wired"; return false; }
        try
        {
            meduziStoneEyesBehavior.Init(meduziStoneEyesActor.gameObject, meduziStoneEyesActor,
                meduziStoneEyesActor.aiShooter);
            meduziStoneEyesBehavior.Start();
        }
        catch (Exception error)
        {
            problem = "the original behaviour's own Init/Start threw: " + error;
            meduziStoneEyesWiredError = problem;
            return false;
        }
        meduziStoneEyesWired = true;
        Log("MEDUZI-STONE-EYES behaviour wired actor=" + meduziStoneEyesActor.name
            + " speculatorEnabled=" + (meduziStoneEyesActor.behaviorSpeculator != null
                && meduziStoneEyesActor.behaviorSpeculator.enabled)
            + " updateEveryFrame=" + MeduziStoneEyesReadUpdateEveryFrame());
        return true;
    }

    // ------------------------------------------------------------------ the engine's own pump
    // BehaviorSpeculator.Update's own order: SetDeltaTime, Upkeep, then Update/ContinuousUpdate
    // (decompiled/BehaviorSpeculator.cs:591-635 and its UpdateBehaviors caller). Only the caller
    // changes; the behaviour's code does not.
    private void MeduziStoneEyesPump()
    {
        if (meduziStoneEyesBehavior == null || !meduziStoneEyesRunning) return;
        try
        {
            meduziStoneEyesBehavior.SetDeltaTime(Time.deltaTime);
            meduziStoneEyesBehavior.Upkeep();
            if (meduziStoneEyesContinuous)
            {
                ContinuousBehaviorResult result = meduziStoneEyesBehavior.ContinuousUpdate();
                if (result == ContinuousBehaviorResult.Finished && meduziStoneEyesCurrent != null
                    && !meduziStoneEyesCurrent.finished)
                {
                    meduziStoneEyesInvocationFinished = true;
                    meduziStoneEyesContinuous = false;
                    meduziStoneEyesCurrent.finished = true;
                    meduziStoneEyesCurrent.endFrame = Time.frameCount;
                    meduziStoneEyesCurrent.durationSeconds = Time.realtimeSinceStartup
                        - meduziStoneEyesCurrent.startSeconds;
                    try
                    {
                        meduziStoneEyesBehavior.EndContinuousUpdate();
                        meduziStoneEyesCurrent.endCalled = true;
                        meduziStoneEyesCurrent.endReturnedIdle = MeduziStoneEyesReadState() == "Idle"
                            && !MeduziStoneEyesReadUpdateEveryFrame();
                    }
                    catch (Exception error)
                    {
                        meduziStoneEyesCurrent.failure = "the original EndContinuousUpdate threw: " + error;
                        MeduziStoneEyesHarnessFailure(meduziStoneEyesCurrent.failure);
                    }
                    Log("MEDUZI-STONE-EYES invocation=" + meduziStoneEyesCurrent.index + " finished duration="
                        + meduziStoneEyesCurrent.durationSeconds.ToString("F3", CultureInfo.InvariantCulture)
                        + " endFrame=" + meduziStoneEyesCurrent.endFrame
                        + " state=" + MeduziStoneEyesReadState()
                        + " endCalled=" + meduziStoneEyesCurrent.endCalled);
                }
            }
            else if (meduziStoneEyesArmed && meduziStoneEyesCurrent != null
                && !meduziStoneEyesCurrent.finished)
            {
                if (meduziStoneEyesBehavior.IsReady())
                {
                    BehaviorResult result = meduziStoneEyesBehavior.Update();
                    meduziStoneEyesCurrent.updateCalls++;
                    meduziStoneEyesCurrent.updateResult = result.ToString();
                    if (result == BehaviorResult.RunContinuous)
                    {
                        meduziStoneEyesContinuous = true;
                        meduziStoneEyesCurrent.startedContinuous = true;
                        meduziStoneEyesCurrent.fireFrame = -1;
                        Log("MEDUZI-STONE-EYES invocation=" + meduziStoneEyesCurrent.index
                            + " Update()=RunContinuous state=" + MeduziStoneEyesReadState());
                    }
                    else
                    {
                        meduziStoneEyesCurrent.failure = "the original Update() returned " + result
                            + ", which the continuous stone-eyes behaviour never does";
                        MeduziStoneEyesHarnessFailure(meduziStoneEyesCurrent.failure);
                    }
                }
            }
        }
        catch (Exception error)
        {
            MeduziStoneEyesHarnessFailure("the original behaviour's own pump threw: " + error);
        }
    }

    // ------------------------------------------------------------------ per-frame observation
    private PlayerController MeduziStoneEyesPlayer()
    {
        if (!GameManager.HasInstance || GameManager.Instance.AllPlayers == null) return null;
        PlayerController[] players = GameManager.Instance.AllPlayers;
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i] == null || players[i].healthHaver == null) continue;
            if (!players[i].IsGhost) return players[i];
        }
        return GameManager.Instance.PrimaryPlayer;
    }

    // Staging only: the player's aim point is what the real GameActor.FacingDirection getter derives
    // FacingDirection from for a PlayerController (decompiled/GameActor.cs:190-200), so writing it is
    // how the fixture poses the two facing directions the ticket's facing test needs. The behaviour,
    // the player's collider, damage and controls are untouched.
    private void MeduziStoneEyesPosePlayer(PlayerController player)
    {
        if (player == null || meduziStoneEyesCurrent == null) return;
        try
        {
            Vector2 self = player.specRigidbody == null
                ? player.transform.position.XY() : player.specRigidbody.GetUnitCenter(ColliderType.HitBox);
            float radians = meduziStoneEyesCurrent.facingAngle * Mathf.Deg2Rad;
            player.unadjustedAimPoint = new Vector3(self.x + Mathf.Cos(radians) * 5f,
                self.y + Mathf.Sin(radians) * 5f, 0f);
        }
        catch (Exception) { }
    }

    private void ObserveMeduziStoneEyesFrame()
    {
        if (!meduziStoneEyesRunning) return;
        PlayerController player = MeduziStoneEyesPlayer();
        MeduziStoneEyesPosePlayer(player);
        MeduziStoneEyesPump();
        MeduziStoneEyesSampleWindow();
        MeduziStoneEyesSamplePlayer(player);
        MeduziStoneEyesSampleAnimation();
        MeduziStoneEyesSampleReplica();
        MeduziStoneEyesSampleGhost();
        MeduziStoneEyesSampleMeter();
        MeduziStoneEyesBackgroundTick();
    }

    private void MeduziStoneEyesSampleWindow()
    {
        if (projectileCasePhase != 2) return;
        meduziStoneEyesWindowFrames++;
        int live = MeduziStoneEyesLiveObjects();
        if (live > 0) meduziStoneEyesWindowLiveFrames++;
        if (live > meduziStoneEyesWindowPeakLive) meduziStoneEyesWindowPeakLive = live;
        if (meduziStoneEyesWindowFrames % 60 == 0 && meduziStoneEyesLoadSeries.Count < 200)
            meduziStoneEyesLoadSeries.Add(meduziStoneEyesWindowFrames + "s:background="
                + meduziStoneEyesBackgroundAlive + ",live=" + live);
    }

    private int MeduziStoneEyesLiveObjects()
    {
        int live = 0;
        if (role == "A")
        {
            if (meduziStoneEyesActor != null && meduziStoneEyesActor.healthHaver != null
                && !meduziStoneEyesActor.healthHaver.IsDead) live++;
            live += meduziStoneEyesBackgroundAlive;
        }
        else
        {
            if (meduziStoneEyesReplicaFoundFrames > 0) live++;
            try
            {
                IDictionary remote = Field<IDictionary>("remoteProjectiles");
                if (remote != null) live += remote.Count;
            }
            catch (Exception) { }
        }
        return live;
    }

    private void MeduziStoneEyesSamplePlayer(PlayerController player)
    {
        if (player == null || player.healthHaver == null) return;
        float timer = player.CurrentStoneGunTimer;
        if (meduziStoneEyesLastWriteInvocation != null
            && meduziStoneEyesLastWriteInvocation.writeCount > 0
            && meduziStoneEyesLastWriteInvocation.zeroFrame < 0
            && timer <= 0f
            && Time.frameCount > meduziStoneEyesLastWriteInvocation.firstWriteFrame + 1)
        {
            meduziStoneEyesLastWriteInvocation.zeroFrame = Time.frameCount;
            meduziStoneEyesLastWriteInvocation.zeroSeconds = Time.realtimeSinceStartup - meduziStoneEyesStarted;
        }
        if (projectileCasePhase == 2 && meduziStoneEyesPlayerTimerSamples < MeduziStoneEyesMaxPlayerTimerSamples)
        {
            meduziStoneEyesPlayerTimerSamples++;
            if (meduziStoneEyesPlayerTimerSamples % 2 == 1)
                meduziStoneEyesPlayerTimerRows.Add(ChancebulonObject(
                    "frame", Time.frameCount,
                    "seconds", Time.realtimeSinceStartup - meduziStoneEyesStarted,
                    "role", role,
                    "timer", timer,
                    "stone", timer > 0f));
        }
        MeduziStoneEyesInvocation invocation = meduziStoneEyesCurrent;
        if (invocation == null || !meduziStoneEyesRunning) return;
        if (projectileCasePhase != 2) return;
        MeduziStoneEyesFrameSample sample = new MeduziStoneEyesFrameSample();
        sample.frame = Time.frameCount;
        sample.seconds = Time.realtimeSinceStartup - meduziStoneEyesStarted;
        sample.state = MeduziStoneEyesReadState();
        sample.timer = MeduziStoneEyesReadTimer();
        sample.previousWave = MeduziStoneEyesReadPreviousWave();
        sample.firing = sample.state == "Firing";
        if (sample.firing)
            sample.smooth = BraveMathCollege.LinearToSmoothStepInterpolate(0f, meduziStoneEyesMaxRadius,
                1f - sample.timer / meduziStoneEyesDuration);
        Vector2 playerCenter = player.specRigidbody == null
            ? player.transform.position.XY() : player.specRigidbody.GetUnitCenter(ColliderType.HitBox);
        Vector2 waveCenter = new Vector2(meduziStoneEyesWaveCenterX, meduziStoneEyesWaveCenterY);
        sample.distance = Vector2.Distance(playerCenter, waveCenter);
        sample.angleDegrees = BraveMathCollege.AbsAngleBetween(player.FacingDirection,
            (playerCenter - waveCenter).ToAngle());
        sample.playerDead = player.healthHaver.IsDead;
        try { sample.playerInvulnerable = player.spriteAnimator != null && player.spriteAnimator.QueryInvulnerabilityFrame(); }
        catch (Exception) { sample.playerInvulnerable = false; }
        sample.playerVulnerable = player.healthHaver.IsVulnerable;
        sample.eligible = !sample.playerDead && !sample.playerInvulnerable && sample.playerVulnerable;
        if (sample.firing)
            sample.inBand = !(sample.distance < sample.previousWave - MeduziStoneEyesBandHalfWidth)
                && !(sample.distance > sample.smooth + MeduziStoneEyesBandHalfWidth);
        bool animationPlaying = false;
        try
        {
            animationPlaying = meduziStoneEyesActor != null && meduziStoneEyesActor.aiAnimator != null
                && meduziStoneEyesActor.aiAnimator.IsPlaying(meduziStoneEyesAnim);
        }
        catch (Exception) { }
        sample.animationPlaying = animationPlaying;
        sample.playerTimerBefore = meduziStoneEyesLastPlayerTimer;
        sample.playerTimerAfter = timer;
        if (timer > meduziStoneEyesLastPlayerTimer + .5f)
        {
            // A real write by the original path: CurrentStoneGunTimer jumps back up to stoneDuration.
            invocation.writeCount++;
            if (invocation.firstWriteFrame < 0)
            {
                invocation.firstWriteFrame = sample.frame;
                invocation.firstWriteTimer = timer;
                invocation.firstWriteSeconds = sample.seconds;
            }
            if (timer > invocation.peakTimer) invocation.peakTimer = timer;
            if (invocation.writes.Count < MeduziStoneEyesMaxWriteRows)
            {
                MeduziStoneEyesWrite write = new MeduziStoneEyesWrite();
                write.frame = sample.frame;
                write.seconds = sample.seconds;
                write.distance = sample.distance;
                write.angleDegrees = sample.angleDegrees;
                write.previousTimer = meduziStoneEyesLastPlayerTimer;
                write.timer = timer;
                write.source = "CurrentStoneGunTimer jump";
                invocation.writes.Add(write);
                if (meduziStoneEyesWrites.Count < MeduziStoneEyesMaxWriteRows) meduziStoneEyesWrites.Add(write);
                meduziStoneEyesLastWriteInvocation = invocation;
            }
            if (invocation.firstRingFrame < 0) invocation.firstRingFrame = sample.frame;
        }
        if (invocation.writeCount > 0 && timer <= 0f && invocation.zeroFrame < 0
            && sample.frame > invocation.firstWriteFrame + 1)
        {
            invocation.zeroFrame = sample.frame;
            invocation.zeroSeconds = sample.seconds;
        }
        meduziStoneEyesLastPlayerTimer = timer;
        if (sample.inBand)
        {
            invocation.ringBandFrames++;
            if (invocation.firstRingFrame < 0) invocation.firstRingFrame = sample.frame;
        }
        if (sample.eligible) invocation.eligibleFrames++;
        if (sample.inBand && sample.eligible) invocation.bandEligibleFrames++;
        if (sample.firing && invocation.fireFrame < 0)
        {
            invocation.fireFrame = sample.frame;
            invocation.fireSeconds = sample.seconds;
            invocation.measuredAngleDegrees = sample.angleDegrees;
            meduziStoneEyesLastFireSeconds = sample.seconds;
            Log("MEDUZI-STONE-EYES invocation=" + invocation.index + " fire state observed frame="
                + sample.frame + " center=" + meduziStoneEyesWaveCenterX.ToString("R", CultureInfo.InvariantCulture)
                + "," + meduziStoneEyesWaveCenterY.ToString("R", CultureInfo.InvariantCulture));
        }
        if (sample.firing && invocation.fireFrame >= 0)
        {
            invocation.ringSamples++;
            if (Mathf.Abs(sample.smooth - sample.previousWave) > MeduziStoneEyesRingTolerance)
                invocation.ringFormulaBad++;
            if (sample.previousWave + .001f < invocation.maximumRadiusObserved)
                invocation.ringMonotonicBad++;
            invocation.maximumRadiusObserved = Mathf.Max(invocation.maximumRadiusObserved, sample.previousWave);
            invocation.finalRadius = sample.previousWave;
        }
        invocation.lastSampleFrame = sample.frame;
        if (invocation.samples.Count < MeduziStoneEyesMaxSamplesPerInvocation)
            invocation.samples.Add(sample);
        else if (invocation.samples.Count == MeduziStoneEyesMaxSamplesPerInvocation)
        {
            invocation.samples.Add(sample);
            MeduziStoneEyesUncovered("every per-frame sample of an invocation",
                "the invocation exceeded the " + MeduziStoneEyesMaxSamplesPerInvocation
                + "-sample bound; first/last/counts still describe the whole invocation");
        }
    }

    private void MeduziStoneEyesSampleAnimation()
    {
        if (meduziStoneEyesActor == null || meduziStoneEyesActor.aiAnimator == null) return;
        tk2dSpriteAnimator animator = meduziStoneEyesActor.aiAnimator.spriteAnimator;
        if (animator == null || animator.CurrentClip == null) return;
        int clipFrame = animator.CurrentFrame;
        string clipName = animator.CurrentClip.name;
        MeduziStoneEyesInvocation invocation = meduziStoneEyesCurrent;
        if (invocation != null)
        {
            if (!invocation.animationObserved)
            {
                invocation.animationObserved = true;
                invocation.animationClip = clipName;
                invocation.animationFirstFrame = clipFrame;
            }
            if (invocation.animationClip == clipName && invocation.animationLastFrame != clipFrame)
                invocation.animationChanges++;
            if (clipName == invocation.animationClip) invocation.animationLastFrame = clipFrame;
            invocation.animationSamples++;
            if (clipFrame == meduziStoneEyesClipFireFrame && invocation.animationFireFrame < 0)
                invocation.animationFireFrame = clipFrame;
            int fire = MeduziStoneEyesClipFireFrame(animator.CurrentClip);
            if (fire >= 0) invocation.animationClipFireFramePresent = true;
        }
        if (meduziStoneEyesAnimationRows.Count < MeduziStoneEyesMaxAnimationRows && projectileCasePhase == 2)
            meduziStoneEyesAnimationRows.Add(ChancebulonObject(
                "frame", Time.frameCount,
                "seconds", Time.realtimeSinceStartup - meduziStoneEyesStarted,
                "role", role,
                "invocation", invocation == null ? -1 : invocation.index,
                "clip", clipName,
                "clipFrame", clipFrame,
                "playing", animator.Playing));
    }

    // B side: the replica the product made for the authority's spawned actor, read through the
    // product's own enemyStates table. The clip/frame values are the product's own replicated pose
    // (EnemyState.clipIndex/frameIndex, src/EtgMultiplayerMod.cs:713-715), so a mismatch here is a real
    // sync observation and never an assumption.
    private void MeduziStoneEyesSampleReplica()
    {
        if (role == "A" || !meduziStoneEyesRunning || projectileCasePhase != 2) return;
        try
        {
            IDictionary states = Field<IDictionary>("enemyStates");
            if (states == null) return;
            bool found = false;
            foreach (DictionaryEntry entry in states)
            {
                object state = entry.Value;
                if (state == null) continue;
                AIActor actor = Member<AIActor>(state, "actor");
                if (actor == null) continue;
                bool guidMatch = !string.IsNullOrEmpty(meduziStoneEyesPrefabGuid) && actor.EnemyGuid == meduziStoneEyesPrefabGuid;
                bool nameMatch = !guidMatch && !string.IsNullOrEmpty(meduziStoneEyesPrefabName)
                    && actor.name != null && actor.name.IndexOf(meduziStoneEyesPrefabName, StringComparison.Ordinal) >= 0;
                if (!guidMatch && !nameMatch) continue;
                found = true;
                int netId = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
                MeduziStoneEyesReplica replica = null;
                for (int i = 0; i < meduziStoneEyesReplicas.Count; i++)
                    if (meduziStoneEyesReplicas[i].netId == netId) { replica = meduziStoneEyesReplicas[i]; break; }
                if (replica == null)
                {
                    if (meduziStoneEyesReplicas.Count >= MeduziStoneEyesMaxReplicaRows) continue;
                    replica = new MeduziStoneEyesReplica();
                    replica.netId = netId;
                    replica.firstFrame = Time.frameCount;
                    replica.matchMethod = guidMatch ? "enemyGuid" : "prefabName";
                    meduziStoneEyesReplicas.Add(replica);
                }
                replica.samples++;
                replica.lastFrame = Time.frameCount;
                Vector3 world = actor.transform.position;
                if (replica.samples == 1) { replica.firstX = world.x; replica.firstY = world.y; }
                replica.lastX = world.x; replica.lastY = world.y;
                byte clipIndex = 0, frameIndex = 0;
                try { clipIndex = Convert.ToByte(Member<object>(state, "clipIndex"), CultureInfo.InvariantCulture); }
                catch (Exception) { }
                try { frameIndex = Convert.ToByte(Member<object>(state, "frameIndex"), CultureInfo.InvariantCulture); }
                catch (Exception) { }
                string clipName = null;
                tk2dSpriteAnimator animator = actor.aiAnimator == null ? null : actor.aiAnimator.spriteAnimator;
                try
                {
                    if (animator != null && animator.Library != null && animator.Library.clips != null
                        && clipIndex < animator.Library.clips.Length && animator.Library.clips[clipIndex] != null)
                        clipName = animator.Library.clips[clipIndex].name;
                }
                catch (Exception) { }
                replica.clipSamples++;
                if (replica.firstClipIndex < 0) { replica.firstClipIndex = clipIndex; replica.firstClip = clipName; }
                if (replica.lastClipIndex != clipIndex) replica.clipChanges++;
                replica.lastClipIndex = clipIndex;
                replica.lastClip = clipName;
                replica.firstClipFrame = replica.firstClipFrame < 0 ? frameIndex : replica.firstClipFrame;
                replica.lastClipFrame = frameIndex;
                if (replica.positions.Count < MeduziStoneEyesMaxReplicaSamples)
                    replica.positions.Add(ChancebulonObject("frame", Time.frameCount,
                        "seconds", Time.realtimeSinceStartup - meduziStoneEyesStarted,
                        "x", world.x, "y", world.y));
                if (replica.clips.Count < 600)
                    replica.clips.Add(ChancebulonObject("frame", Time.frameCount,
                        "seconds", Time.realtimeSinceStartup - meduziStoneEyesStarted,
                        "clipIndex", clipIndex, "clip", clipName, "clipFrame", frameIndex));
                if (animator != null && actor.renderer != null && actor.renderer.enabled)
                    replica.onScreenSamples++;
                if (actor.renderer != null) replica.rendererEnabled = actor.renderer.enabled;
            }
            if (found) meduziStoneEyesReplicaFoundFrames++;
            else
            {
                meduziStoneEyesReplicaMissingFrames++;
                if (meduziStoneEyesReplicaMissingFrames % 300 == 1)
                {
                    StringBuilder diagnostic = new StringBuilder("MEDUZI-STONE-EYES replica scan: no enemyStates entry matches guid=");
                    diagnostic.Append(meduziStoneEyesPrefabGuid).Append(" name=").Append(meduziStoneEyesPrefabName).Append("; table=")
                        .Append(states.Count);
                    int shown = 0;
                    foreach (DictionaryEntry entry in states)
                    {
                        if (shown >= 6) break;
                        object state = entry.Value;
                        AIActor candidate = state == null ? null : Member<AIActor>(state, "actor");
                        if (candidate == null) continue;
                        diagnostic.Append(" | id=").Append(entry.Key).Append(" actor=").Append(candidate.name)
                            .Append(" guid=").Append(candidate.EnemyGuid);
                        shown++;
                    }
                    Log(diagnostic.ToString());
                }
            }
        }
        catch (Exception error) { Log("MEDUZI-STONE-EYES replica observation error=" + error); }
    }

    // B side: the authority player's own stone flat colour, mirrored by the product's protocol 46 into
    // the teammate ghost's body material (src/EtgMultiplayerMod.cs:4593-4605). The native stone colour
    // is new Color(0.4f, 0.4f, 0.33f, clamp01(timer/0.25f)) (decompiled/PlayerController.cs:2207-2211),
    // so the ghost shows it while the authority player is petrified. This is read-only.
    private void MeduziStoneEyesSampleGhost()
    {
        if (role != "B" || !meduziStoneEyesRunning || projectileCasePhase != 2) return;
        if (Time.frameCount % 2 != 0) return;
        try
        {
            IDictionary bodies = Field<IDictionary>("ghostBodies");
            if (bodies == null) return;
            object chosen = null;
            int chosenKey = -1;
            foreach (DictionaryEntry entry in bodies)
            {
                int key = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
                if (entry.Value == null) continue;
                if (key == 0) { chosen = entry.Value; chosenKey = 0; break; }
                if (chosen == null) { chosen = entry.Value; chosenKey = key; }
            }
            Dictionary<string, object> row = ChancebulonObject("frame", Time.frameCount,
                "seconds", Time.realtimeSinceStartup - meduziStoneEyesStarted, "slot", chosenKey);
            if (chosen == null)
            {
                row["found"] = false;
                if (meduziStoneEyesGhostRows.Count < MeduziStoneEyesMaxGhostSamples) meduziStoneEyesGhostRows.Add(row);
                return;
            }
            meduziStoneEyesGhostSlotLabel = "slot" + chosenKey.ToString(CultureInfo.InvariantCulture);
            tk2dBaseSprite sprite = Member<tk2dBaseSprite>(chosen, "sprite");
            row["found"] = sprite != null;
            row["stone"] = false;
            if (sprite != null)
            {
                meduziStoneEyesGhostFoundSamples++;
                Renderer renderer = sprite.renderer;
                Material material = renderer == null ? null : renderer.material;
                if (material == null || !material.HasProperty("_FlatColor"))
                {
                    meduziStoneEyesGhostMissingMaterial++;
                    row["material"] = false;
                }
                else
                {
                    Color flat = material.GetColor("_FlatColor");
                    bool stone = Mathf.Abs(flat.r - .4f) < .05f && Mathf.Abs(flat.g - .4f) < .05f
                        && Mathf.Abs(flat.b - .33f) < .05f && flat.a > .5f;
                    row["material"] = true;
                    row["r"] = flat.r; row["g"] = flat.g; row["b"] = flat.b; row["a"] = flat.a;
                    row["stone"] = stone;
                    if (stone) meduziStoneEyesGhostStoneSamples++;
                }
            }
            if (meduziStoneEyesGhostRows.Count < MeduziStoneEyesMaxGhostSamples)
                meduziStoneEyesGhostRows.Add(row);
        }
        catch (Exception error) { Log("MEDUZI-STONE-EYES ghost observation error=" + error); }
    }

    private void MeduziStoneEyesSampleMeter()
    {
        if (Time.frameCount % 10 != 0) return;
        if (!meduziStoneEyesMeterReadable) return;
        try
        {
            byte bits = Field<byte>("meterLastBits");
            meduziStoneEyesMeterLastBits = bits;
            meduziStoneEyesMeterFrames++;
            if ((bits & 8) != 0) meduziStoneEyesMeterBit3Frames++;
        }
        catch (Exception) { meduziStoneEyesMeterReadable = false; }
    }

    // ------------------------------------------------------------------ background load (Performance tier P)
    // The tier-P load has two real sources, tried in this order:
    //   1. the spawned actor's own AIBulletBank (the controlled path the fixture always used); every entry
    //      is published with name/type/script/ramp/speed/real-Projectile/specRigidbody and its own reason;
    //   2. the live EnemyDatabase: the first prefab whose bank carries a spawnable plain real projectile
    //      under the same #47 filter (etg-test-lab/offline/Gameplay/RealPlayBlackHoleInstance.cs:588-610), spawned through
    //      SpawnManager.SpawnProjectile with SetOwnerSafe + SendInDirection (same shape as #47 :744-760).
    // Both scans are published entry by entry. If neither finds a resource the tier is not-applicable and
    // the fixture raises FAIL_HARNESS (a harness classification, not a product failure): the ticket stays
    // open, the coverage is recorded as uncovered, and no synthetic bullet is created or hand-fired.
    private static string MeduziStoneEyesDescribeBankEntry(AIBulletBank.Entry entry, Dictionary<string, object> row)
    {
        string name = entry == null ? null : entry.Name;
        GameObject bulletObject = entry == null ? null : entry.BulletObject;
        Projectile projectile = bulletObject == null ? null : bulletObject.GetComponent<Projectile>();
        BulletScriptBehavior script = bulletObject == null ? null : bulletObject.GetComponent<BulletScriptBehavior>();
        bool ramp = entry != null && entry.rampBullets;
        bool overrideProjectile = entry != null && entry.OverrideProjectile;
        bool dataPresent = entry != null && entry.ProjectileData != null;
        float speed = -1f;
        string speedSource = null;
        if (projectile != null)
        {
            speed = projectile.baseData.speed;
            speedSource = "projectile.baseData";
        }
        if (overrideProjectile && dataPresent)
        {
            speed = entry.ProjectileData.speed;
            speedSource = "projectileData";
        }
        string reason = null;
        if (entry == null) reason = "null entry";
        else if (bulletObject == null) reason = "null BulletObject (would fall back to the disabled aiShooter gun)";
        else if (String.IsNullOrEmpty(name)) reason = "empty entry name (CreateProjectileFromBank cannot address it)";
        else if (ramp) reason = "rampBullets entry";
        else if (projectile == null) reason = "BulletObject carries no real Projectile";
        else if (projectile.specRigidbody == null) reason = "real Projectile carries no specRigidbody";
        else if (script != null) reason = "BulletObject carries BulletScriptBehavior (script-driven bullet, not a plain bank projectile)";
        else if (overrideProjectile && !dataPresent) reason = "OverrideProjectile without ProjectileData";
        else if (speed <= 0f) reason = "non-positive speed";
        row["name"] = name;
        row["objectName"] = bulletObject == null ? null : bulletObject.name;
        row["objectPresent"] = bulletObject != null;
        row["projectileType"] = projectile == null ? null : projectile.GetType().Name;
        row["hasRealProjectile"] = projectile != null;
        row["hasSpecRigidbody"] = projectile != null && projectile.specRigidbody != null;
        row["hasBulletScriptBehavior"] = script != null;
        row["bulletScriptBehaviorType"] = script == null ? null : script.GetType().Name;
        row["rampBullets"] = ramp;
        row["overrideProjectile"] = overrideProjectile;
        row["projectileDataPresent"] = dataPresent;
        row["speed"] = speed;
        row["speedSource"] = speedSource;
        return reason;
    }

    private AIBulletBank.Entry MeduziStoneEyesAuditBank(AIBulletBank bank)
    {
        meduziStoneEyesBankAudit.Clear();
        meduziStoneEyesBankAuditTotal = 0;
        meduziStoneEyesBankAuditAccepted = 0;
        meduziStoneEyesBankAuditRejected = 0;
        meduziStoneEyesBankAuditDropped = 0;
        if (bank == null || bank.Bullets == null) return null;
        List<AIBulletBank.Entry> entries = bank.Bullets;
        meduziStoneEyesBankAuditTotal = entries.Count;
        AIBulletBank.Entry accepted = null;
        for (int i = 0; i < entries.Count; i++)
        {
            if (meduziStoneEyesBankAudit.Count >= MeduziStoneEyesMaxBankAuditRows)
            {
                meduziStoneEyesBankAuditDropped = entries.Count - i;
                break;
            }
            AIBulletBank.Entry entry = entries[i];
            Dictionary<string, object> row = ChancebulonObject("index", i);
            string reason = MeduziStoneEyesDescribeBankEntry(entry, row);
            bool acceptedRow = reason == null && accepted == null;
            if (acceptedRow) { accepted = entry; meduziStoneEyesBankAuditAccepted++; }
            else
            {
                if (reason == null) reason = "an earlier entry was already accepted";
                meduziStoneEyesBankAuditRejected++;
            }
            row["accepted"] = acceptedRow;
            row["rejectedReason"] = acceptedRow ? "" : reason;
            meduziStoneEyesBankAudit.Add(row);
        }
        return accepted;
    }

    private bool MeduziStoneEyesBankAuditReasonsPublished()
    {
        if (meduziStoneEyesBankAuditTotal != meduziStoneEyesBankAudit.Count + meduziStoneEyesBankAuditDropped) return false;
        for (int i = 0; i < meduziStoneEyesBankAudit.Count; i++)
        {
            Dictionary<string, object> row = meduziStoneEyesBankAudit[i];
            if (row == null) return false;
            if ((bool)row["accepted"]) return false;
            object reason = row["rejectedReason"];
            if (reason == null || String.IsNullOrEmpty(Convert.ToString(reason))) return false;
        }
        return meduziStoneEyesBankAuditAccepted == 0;
    }

    // rev6 D6 fallback: deterministic walk of the live EnemyDatabase with the #47 filter. The first hit
    // wins (entry order x bank order); every considered bank entry is published with its own reason and
    // the scan is bounded, with the dropped rows counted rather than hidden.
    private void MeduziStoneEyesAddEnemyDbAuditRow(Dictionary<string, object> row)
    {
        if (meduziStoneEyesEnemyDbAudit.Count < MeduziStoneEyesMaxEnemyDbAuditRows)
            meduziStoneEyesEnemyDbAudit.Add(row);
        else
            meduziStoneEyesEnemyDbDropped++;
    }

    private bool MeduziStoneEyesFindEnemyDatabaseFallback(out AIBulletBank.Entry bankEntry, out AIActor prefabOut,
        out string guid, out string dbName)
    {
        bankEntry = null;
        prefabOut = null;
        guid = null;
        dbName = null;
        meduziStoneEyesEnemyDbAudit.Clear();
        meduziStoneEyesEnemyDbScanned = 0;
        meduziStoneEyesEnemyDbTotal = 0;
        meduziStoneEyesEnemyDbDropped = 0;
        meduziStoneEyesEnemyDbUnreadablePrefabs = 0;
        if (!EnemyDatabase.HasInstance) return false;
        List<EnemyDatabaseEntry> entries = EnemyDatabase.Instance.Entries;
        if (entries == null) return false;
        meduziStoneEyesEnemyDbTotal = entries.Count;
        for (int e = 0; e < entries.Count; e++)
        {
            EnemyDatabaseEntry dbEntry = entries[e];
            if (dbEntry == null) continue;
            meduziStoneEyesEnemyDbScanned++;
            AIActor prefab = null;
            string prefabReason = null;
            try { prefab = dbEntry.GetPrefab<AIActor>(); }
            catch (Exception prefabError) { prefabReason = "GetPrefab<AIActor>() threw: " + prefabError.GetType().Name; }
            if (prefabReason == null && prefab == null) prefabReason = "GetPrefab<AIActor>() returned null";
            if (prefabReason == null && (prefab.bulletBank == null || prefab.bulletBank.Bullets == null))
                prefabReason = "prefab exposes no AIBulletBank bullets";
            if (prefabReason != null)
            {
                meduziStoneEyesEnemyDbUnreadablePrefabs++;
                Dictionary<string, object> prefabRow = ChancebulonObject("enemyEntry", dbEntry.name,
                    "guid", dbEntry.myGuid, "prefabName", prefab == null ? null : prefab.name, "bankIndex", -1);
                prefabRow["accepted"] = false;
                prefabRow["rejectedReason"] = prefabReason;
                MeduziStoneEyesAddEnemyDbAuditRow(prefabRow);
                continue;
            }
            for (int b = 0; b < prefab.bulletBank.Bullets.Count; b++)
            {
                AIBulletBank.Entry entry = prefab.bulletBank.Bullets[b];
                Dictionary<string, object> row = ChancebulonObject("enemyEntry", dbEntry.name,
                    "guid", dbEntry.myGuid, "prefabName", prefab.name, "bankIndex", b);
                string reason = MeduziStoneEyesDescribeBankEntry(entry, row);
                bool acceptedRow = reason == null && bankEntry == null;
                if (acceptedRow)
                {
                    bankEntry = entry;
                    prefabOut = prefab;
                    guid = dbEntry.myGuid;
                    dbName = dbEntry.name;
                }
                row["accepted"] = acceptedRow;
                row["rejectedReason"] = acceptedRow ? "" : reason;
                MeduziStoneEyesAddEnemyDbAuditRow(row);
                if (bankEntry != null) return true;
            }
        }
        return bankEntry != null;
    }

    private bool MeduziStoneEyesBindBackground(out string problem)
    {
        problem = null;
        meduziStoneEyesTierPApplicable = false;
        meduziStoneEyesTierPStatus = meduziStoneEyesMotion ? "none" : "not-applicable";
        meduziStoneEyesTierPReason = null;
        meduziStoneEyesBackgroundSourceKind = "none";
        meduziStoneEyesBackgroundGuid = null;
        meduziStoneEyesBackgroundEnemyEntry = null;
        meduziStoneEyesBackgroundFailure = null;
        meduziStoneEyesBackgroundCadence = "initial " + MeduziStoneEyesBackgroundInitial
            + " at window start, then " + MeduziStoneEyesBackgroundPerWave + " at each invocation start, total capped at "
            + MeduziStoneEyesBackgroundTotal + "; fixed ring radius 1.6 around the wave centre, fixed ordinal angles with a "
            + MeduziStoneEyesPlayerGapDegrees.ToString("R", CultureInfo.InvariantCulture)
            + " degree safe sector toward the measured player";
        if (meduziStoneEyesMotion) { meduziStoneEyesBackgroundRequested = 0; return true; }
        // The record's requested tier-P load is published before any binding attempt, so a failed bind
        // still reports requested=64/generated=0 instead of hiding the request.
        meduziStoneEyesBackgroundRequested = MeduziStoneEyesBackgroundTotal;
        AIBulletBank.Entry ownEntry = null;
        if (meduziStoneEyesActor != null && meduziStoneEyesActor.bulletBank != null)
            ownEntry = MeduziStoneEyesAuditBank(meduziStoneEyesActor.bulletBank);
        else
        {
            meduziStoneEyesBankAudit.Clear();
            meduziStoneEyesBankAuditTotal = 0;
            meduziStoneEyesBankAuditAccepted = 0;
            meduziStoneEyesBankAuditRejected = 0;
            meduziStoneEyesBankAuditDropped = 0;
        }
        if (ownEntry != null)
        {
            Projectile ownPrototype = ownEntry.BulletObject.GetComponent<Projectile>();
            meduziStoneEyesTierPApplicable = true;
            meduziStoneEyesTierPStatus = "P";
            meduziStoneEyesBackgroundSourceKind = "own-bank";
            meduziStoneEyesBackgroundEntry = ownEntry.Name;
            meduziStoneEyesBackgroundPrefab = ownEntry.BulletObject.name;
            meduziStoneEyesBackgroundGuid = meduziStoneEyesActor.EnemyGuid;
            meduziStoneEyesBackgroundEnemyEntry = meduziStoneEyesMatchedEntry;
            meduziStoneEyesBackgroundSpeed = ownEntry.OverrideProjectile
                ? ownEntry.ProjectileData.speed : ownPrototype.baseData.speed;
            meduziStoneEyesTierPReason = "the spawned actor's own AIBulletBank entry '" + ownEntry.Name
                + "' is a spawnable plain real projectile";
            meduziStoneEyesBackgroundSource = "spawned actor AIBulletBank(" + meduziStoneEyesActor.name
                + ") entry " + ownEntry.Name + " prefab " + ownEntry.BulletObject.name;
            Log("MEDUZI-STONE-EYES background-source own-bank " + meduziStoneEyesBackgroundSource
                + " speed=" + meduziStoneEyesBackgroundSpeed.ToString("R", CultureInfo.InvariantCulture));
            return true;
        }
        AIBulletBank.Entry fallbackEntry = null;
        AIActor fallbackPrefab = null;
        string fallbackGuid = null;
        string fallbackName = null;
        if (MeduziStoneEyesFindEnemyDatabaseFallback(out fallbackEntry, out fallbackPrefab, out fallbackGuid, out fallbackName))
        {
            Projectile fallbackPrototype = fallbackEntry.BulletObject.GetComponent<Projectile>();
            meduziStoneEyesTierPApplicable = true;
            meduziStoneEyesTierPStatus = "P";
            meduziStoneEyesBackgroundSourceKind = "enemy-database-fallback";
            meduziStoneEyesBackgroundEntry = fallbackEntry.Name;
            meduziStoneEyesBackgroundPrefab = fallbackEntry.BulletObject.name;
            meduziStoneEyesBackgroundGuid = fallbackGuid;
            meduziStoneEyesBackgroundEnemyEntry = fallbackName;
            meduziStoneEyesBackgroundBulletPrefab = fallbackEntry.BulletObject;
            // #47 :735-737 uses the real projectile prefab's own baseData.speed for this fallback path;
            // the bank entry's OverrideProjectile value is not the fallback load and is never published as it.
            meduziStoneEyesBackgroundSpeed = fallbackPrototype.baseData.speed;
            meduziStoneEyesTierPReason = "the live EnemyDatabase fallback prefab '" + fallbackPrefab.name
                + "' bank entry '" + fallbackEntry.Name + "' is a spawnable plain real projectile";
            meduziStoneEyesBackgroundSource = "live EnemyDatabase entry " + fallbackName + " guid " + fallbackGuid
                + " bank entry " + fallbackEntry.Name + " prefab " + fallbackEntry.BulletObject.name;
            Log("MEDUZI-STONE-EYES background-source enemy-database-fallback " + meduziStoneEyesBackgroundSource
                + " speed=" + meduziStoneEyesBackgroundSpeed.ToString("R", CultureInfo.InvariantCulture));
            return true;
        }
        bool ownScanComplete = meduziStoneEyesBankAuditDropped == 0;
        bool fallbackScanComplete = meduziStoneEyesEnemyDbDropped == 0
            && meduziStoneEyesEnemyDbUnreadablePrefabs == 0;
        meduziStoneEyesBackgroundScanComplete = ownScanComplete && fallbackScanComplete;
        string ownSummary = meduziStoneEyesActor == null || meduziStoneEyesActor.bulletBank == null
            ? "is absent"
            : "(audited=" + meduziStoneEyesBankAuditTotal + " rejected=" + meduziStoneEyesBankAuditRejected
                + " dropped=" + meduziStoneEyesBankAuditDropped + ")";
        string fallbackSummary = "(scanned=" + meduziStoneEyesEnemyDbScanned + "/" + meduziStoneEyesEnemyDbTotal
            + ", hits=0, dropped=" + meduziStoneEyesEnemyDbDropped + ", unreadablePrefabs="
            + meduziStoneEyesEnemyDbUnreadablePrefabs + ")";
        if (meduziStoneEyesBackgroundScanComplete)
        {
            meduziStoneEyesTierPStatus = "not-applicable";
            meduziStoneEyesBackgroundFailure = "no tier-P background resource: the spawned actor's own AIBulletBank "
                + ownSummary + " and the live EnemyDatabase under the same #47 plain-projectile filter "
                + fallbackSummary + " expose no spawnable plain real projectile (both scans complete)";
            MeduziStoneEyesUncovered("Performance tier-P background resource", meduziStoneEyesBackgroundFailure
                + "; tier P is recorded as not-applicable (resource does not exist), the ticket stays open and no"
                + " synthetic bullet is created or hand-fired");
        }
        else
        {
            meduziStoneEyesTierPStatus = "scan-incomplete";
            meduziStoneEyesBackgroundFailure = "tier-P background scan incomplete: own-bank " + ownSummary
                + " and live EnemyDatabase " + fallbackSummary + "; the absence of a usable resource is not proven,"
                + " so the zero-hit result is classified FAIL_HARNESS (scan incomplete) instead of not-applicable";
            MeduziStoneEyesUncovered("Performance tier-P background scan", meduziStoneEyesBackgroundFailure
                + "; zero hits are only reported as not-applicable when both scans are complete, and the ticket"
                + " stays open either way");
        }
        meduziStoneEyesTierPReason = meduziStoneEyesBackgroundFailure;
        problem = meduziStoneEyesBackgroundFailure;
        MeduziStoneEyesHarnessFailure(problem);
        Log("MEDUZI-STONE-EYES background FAIL_HARNESS: " + problem);
        return false;
    }

    private int MeduziStoneEyesSpawnBackgroundBurst(int count)
    {
        if (role != "A" || meduziStoneEyesActor == null || meduziStoneEyesActor.bulletBank == null) return 0;
        if (string.IsNullOrEmpty(meduziStoneEyesBackgroundEntry)) return 0;
        PlayerController player = MeduziStoneEyesPlayer();
        float centerX = meduziStoneEyesWaveCenterX, centerY = meduziStoneEyesWaveCenterY;
        float playerDirection = 0f;
        if (player != null && player.specRigidbody != null)
        {
            Vector2 self = player.specRigidbody.GetUnitCenter(ColliderType.HitBox);
            playerDirection = (self - new Vector2(centerX, centerY)).ToAngle();
        }
        int spawned = 0;
        for (int i = 0; i < count; i++)
        {
            if (meduziStoneEyesBackgroundAttempted >= MeduziStoneEyesBackgroundTotal) break;
            int ordinal = meduziStoneEyesBackgroundAttempted;
            meduziStoneEyesBackgroundAttempted++;
            float angle = (360f / MeduziStoneEyesBackgroundTotal) * ordinal;
            float gap = BraveMathCollege.AbsAngleBetween(playerDirection, angle);
            if (gap < MeduziStoneEyesPlayerGapDegrees)
            {
                // Keep a fixed safe sector toward the player so the background load cannot turn the
                // measured player's real hit/invulnerability state into a fixture accident.
                angle += gap < 1f ? MeduziStoneEyesPlayerGapDegrees : -MeduziStoneEyesPlayerGapDegrees;
            }
            float radians = angle * Mathf.Deg2Rad;
            Vector2 position = new Vector2(centerX + Mathf.Cos(radians) * 1.6f, centerY + Mathf.Sin(radians) * 1.6f);
            GameObject bullet = null;
            try
            {
                if (meduziStoneEyesBackgroundSourceKind == "enemy-database-fallback")
                {
                    // rev6 fallback shape (same as #47 etg-test-lab/offline/Gameplay/RealPlayBlackHoleInstance.cs:744-760): the real
                    // projectile prefab spawned through the engine's own SpawnManager, owned by the spawned
                    // boss and sent in the original fixed direction.
                    bullet = SpawnManager.SpawnProjectile(meduziStoneEyesBackgroundBulletPrefab,
                        new Vector3(position.x, position.y, 0f), Quaternion.Euler(0f, 0f, angle));
                    if (bullet != null)
                    {
                        Projectile fallbackProjectile = bullet.GetComponent<Projectile>();
                        if (fallbackProjectile != null)
                        {
                            fallbackProjectile.SetOwnerSafe(meduziStoneEyesActor, meduziStoneEyesActor.name);
                            fallbackProjectile.SendInDirection(BraveMathCollege.DegreesToVector(angle), false);
                        }
                    }
                }
                else
                {
                    bullet = meduziStoneEyesActor.bulletBank.CreateProjectileFromBank(position, angle,
                        meduziStoneEyesBackgroundEntry);
                }
            }
            catch (Exception error) { Log("MEDUZI-STONE-EYES background spawn error=" + error); }
            if (bullet == null) continue;
            meduziStoneEyesBackgroundGenerated++;
            Projectile projectile = bullet.GetComponent<Projectile>();
            // Per-row speed is read from the projectile the real spawn path produced (own-bank override is
            // already applied by CreateProjectileFromBank; the fallback uses the prefab's own baseData.speed).
            float spawnedSpeed = projectile == null ? meduziStoneEyesBackgroundSpeed : projectile.baseData.speed;
            MeduziStoneEyesBackgroundBullet row = new MeduziStoneEyesBackgroundBullet();
            row.ordinal = ordinal;
            row.spawnFrame = Time.frameCount;
            row.x = position.x; row.y = position.y; row.direction = angle;
            row.speed = spawnedSpeed;
            row.entry = meduziStoneEyesBackgroundEntry;
            row.prefab = meduziStoneEyesBackgroundPrefab;
            row.guid = meduziStoneEyesBackgroundGuid;
            row.sourceKind = meduziStoneEyesBackgroundSourceKind;
            row.enemyEntry = meduziStoneEyesBackgroundEnemyEntry;
            row.projectile = projectile;
            meduziStoneEyesBackgroundBullets.Add(row);
            spawned++;
        }
        meduziStoneEyesBackgroundAlive += spawned;
        if (meduziStoneEyesBackgroundAlive > meduziStoneEyesBackgroundAlivePeak)
            meduziStoneEyesBackgroundAlivePeak = meduziStoneEyesBackgroundAlive;
        Log("MEDUZI-STONE-EYES background burst spawned=" + spawned
            + " total=" + meduziStoneEyesBackgroundGenerated + "/" + MeduziStoneEyesBackgroundTotal);
        return spawned;
    }

    private float MeduziStoneEyesBackgroundSecondsAt(int frame)
    {
        if (meduziStoneEyesStartFrame < 0) return 0f;
        return Mathf.Max(0f, (frame - meduziStoneEyesStartFrame) / 60f);
    }

    private void MeduziStoneEyesBackgroundTick()
    {
        if (role != "A" || meduziStoneEyesBackgroundBullets.Count == 0) return;
        int alive = 0;
        for (int i = 0; i < meduziStoneEyesBackgroundBullets.Count; i++)
        {
            MeduziStoneEyesBackgroundBullet row = meduziStoneEyesBackgroundBullets[i];
            if (row.destroyed) continue;
            bool gone = row.projectile == null || row.projectile.gameObject == null
                || !row.projectile.gameObject.activeInHierarchy;
            if (gone) { row.destroyed = true; row.destroyFrame = Time.frameCount; continue; }
            alive++;
        }
        meduziStoneEyesBackgroundAlive = alive;
        if (alive > meduziStoneEyesBackgroundAlivePeak) meduziStoneEyesBackgroundAlivePeak = alive;
    }

    // ------------------------------------------------------------------ harness helpers
    private void MeduziStoneEyesHarnessFailure(string reason)
    {
        if (!meduziStoneEyesHarnessFailed) meduziStoneEyesHarnessReason = reason;
        meduziStoneEyesHarnessFailed = true;
        Log("MEDUZI-STONE-EYES HARNESS " + reason);
    }

    private void MeduziStoneEyesUncovered(string what, string why)
    {
        meduziStoneEyesUncovered = true;
        for (int i = 0; i < meduziStoneEyesUncoveredItems.Count; i++)
            if (meduziStoneEyesUncoveredItems[i] == what) return;
        meduziStoneEyesUncoveredItems.Add(what + ": " + why);
        Log("MEDUZI-STONE-EYES uncovered " + what + " (" + why + ")");
    }

    private void MeduziStoneEyesUnobserved(string what, string why)
    {
        meduziStoneEyesUnobserved.Add(what + ": " + why);
        Log("MEDUZI-STONE-EYES unobserved " + what + " (" + why + ")");
    }

    private void MeduziStoneEyesCheckRow(bool passed, string name)
    {
        meduziStoneEyesChecks.Add(ChancebulonObject("name", name, "passed", passed));
        if (passed) return;
        meduziStoneEyesFailures++;
        meduziStoneEyesPassed = false;
        Log("MEDUZI-STONE-EYES-CHECK false " + name);
    }

    private bool MeduziStoneEyesAllChecks()
    {
        if (meduziStoneEyesHarnessFailed) return false;
        if (meduziStoneEyesUnobserved.Count > 0) return false;
        if (meduziStoneEyesChecks.Count == 0) return false;
        for (int i = 0; i < meduziStoneEyesChecks.Count; i++)
            if (!(bool)meduziStoneEyesChecks[i]["passed"]) return false;
        return true;
    }

    private float meduziStoneEyesLastPlayerTimer;

    // ------------------------------------------------------------------ screenshots
    private bool MeduziStoneEyesCaptureDue()
    {
        if (!meduziStoneEyesRunning || projectileCasePhase != 2) return false;
        if (meduziStoneEyesInFireCaptures.Count >= MeduziStoneEyesInFireCaptureLimit) return false;
        if (Time.realtimeSinceStartup < meduziStoneEyesNextCaptureAt) return false;
        if (role == "A" && Time.realtimeSinceStartup - meduziStoneEyesStarted - meduziStoneEyesLastFireSeconds > 5f)
            return false;
        return MeduziStoneEyesLiveObjects() > 0;
    }

    private IEnumerator CaptureMeduziStoneEyesInFire(string tag)
    {
        if (!meduziStoneEyesRunning) yield break;
        int live = MeduziStoneEyesLiveObjects();
        if (live <= 0) yield break;
        string name = "meduzi-stone-eyes-fire-" + role + "-" + tag + "-"
            + (meduziStoneEyesInFireCaptures.Count + 1).ToString("D2", CultureInfo.InvariantCulture) + ".png";
        meduziStoneEyesNextCaptureAt = Time.realtimeSinceStartup + MeduziStoneEyesInFireCaptureSpacing;
        string path = Path.Combine(output, name);
        if (File.Exists(path)) { meduziStoneEyesCaptureFailed++; yield break; }
        Dictionary<string, object> row = ChancebulonObject("file", name, "role", role, "tag", tag,
            "requestFrame", Time.frameCount,
            "requestSeconds", Time.realtimeSinceStartup - meduziStoneEyesStarted,
            "liveObjects", live,
            "backgroundAlive", meduziStoneEyesBackgroundAlive,
            "waveCalls", meduziStoneEyesWaveCalls.Count,
            "invocation", meduziStoneEyesCurrent == null ? -1 : meduziStoneEyesCurrent.index,
            "bytes", -1L, "sha256", null, "landed", false,
            "note", "request-time metadata; the asynchronous PNG may land on a later frame");
        meduziStoneEyesInFireCaptures.Add(row);
        meduziStoneEyesCaptureRequested = true;
        try { CaptureProbeScreenshot(path); }
        catch (Exception error) { Log("MEDUZI-STONE-EYES capture error=" + error); meduziStoneEyesCaptureFailed++; yield break; }
        Log("MEDUZI-STONE-EYES-CAPTURE request role=" + role + " file=" + name + " live=" + live);
        float until = Time.realtimeSinceStartup + 10f;
        long last = -1;
        while (Time.realtimeSinceStartup < until)
        {
            long bytes = -1;
            try { if (File.Exists(path)) bytes = new FileInfo(path).Length; }
            catch (Exception) { }
            if (bytes > 0 && bytes == last) break;
            last = bytes;
            yield return null;
        }
        long landed = -1;
        try { if (File.Exists(path)) landed = new FileInfo(path).Length; }
        catch (Exception) { }
        row["bytes"] = landed;
        row["landed"] = landed > 0;
        if (landed > 0)
        {
            try { row["sha256"] = MeduziStoneEyesFileHash(path); }
            catch (Exception) { }
        }
        else meduziStoneEyesCaptureFailed++;
        Log("MEDUZI-STONE-EYES-CAPTURE landed=" + (landed > 0) + " file=" + name + " bytes=" + landed);
    }

    private static string MeduziStoneEyesFileHash(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
        {
            byte[] digest = sha.ComputeHash(stream);
            StringBuilder text = new StringBuilder(digest.Length * 2);
            foreach (byte value in digest) text.Append(value.ToString("x2", CultureInfo.InvariantCulture));
            return text.ToString();
        }
    }

    // ------------------------------------------------------------------ one invocation
    private void MeduziStoneEyesBeginInvocation(int index, PlayerController player)
    {
        MeduziStoneEyesInvocation invocation = new MeduziStoneEyesInvocation();
        invocation.index = index;
        invocation.startFrame = Time.frameCount;
        invocation.startSeconds = Time.realtimeSinceStartup - meduziStoneEyesStarted;
        Vector2 waveCenter = new Vector2(meduziStoneEyesWaveCenterX, meduziStoneEyesWaveCenterY);
        Vector2 playerPoint = new Vector2(meduziStoneEyesWaveCenterX + meduziStoneEyesPlayerDistance,
            meduziStoneEyesWaveCenterY);
        try { player.WarpToPoint(playerPoint, false, true); }
        catch (Exception error) { Log("MEDUZI-STONE-EYES warp error=" + error); }
        Vector2 self = player.specRigidbody == null
            ? player.transform.position.XY() : player.specRigidbody.GetUnitCenter(ColliderType.HitBox);
        float outwardAngle = (self - waveCenter).ToAngle();
        if (index % 2 == 0)
        {
            // Plan D4 invocation 1 ("facingAway"): AbsAngleBetween(FacingDirection, waveCenter->player)
            // is >= 45, which is outside the original's skip window, so the original writes the stone
            // timer. Set the facing to the opposite of the outward ray, i.e. toward the wave centre.
            invocation.facingLabel = "facingAway";
            invocation.expectWrite = true;
            invocation.facingAngle = outwardAngle + 180f;
        }
        else
        {
            // Plan D4 invocation 2 ("facingToward"): the measured angle is < 45, inside the original's
            // skip window, so the original writes nothing even though the ring band covers the player.
            invocation.facingLabel = "facingToward";
            invocation.expectWrite = false;
            invocation.facingAngle = outwardAngle;
        }
        meduziStoneEyesCurrent = invocation;
        meduziStoneEyesArmed = true;
        meduziStoneEyesContinuous = false;
        meduziStoneEyesInvocationFinished = false;
        meduziStoneEyesLastPlayerTimer = player.CurrentStoneGunTimer;
        meduziStoneEyesInvocations.Add(invocation);
        Log("MEDUZI-STONE-EYES invocation=" + index + " begin facing=" + invocation.facingLabel
            + " facingAngle=" + invocation.facingAngle.ToString("R", CultureInfo.InvariantCulture)
            + " expectWrite=" + invocation.expectWrite
            + " playerTimerAtStart=" + meduziStoneEyesLastPlayerTimer.ToString("R", CultureInfo.InvariantCulture)
            + " state=" + MeduziStoneEyesReadState());
    }

    private bool MeduziStoneEyesInvocationUsable(MeduziStoneEyesInvocation invocation)
    {
        if (invocation == null || invocation.failure != null) return false;
        if (!invocation.finished || !invocation.endCalled || !invocation.endReturnedIdle) return false;
        if (invocation.fireFrame < 0 || invocation.distortionCalls < 1) return false;
        if (invocation.ringSamples < 2) return false;
        if (invocation.eligibleFrames < 1) return false;
        if (invocation.bandEligibleFrames < 1) return false;
        if (invocation.expectWrite) return invocation.writeCount > 0;
        return invocation.writeCount == 0;
    }

    // ------------------------------------------------------------------ the measured run
    private IEnumerator MeduziStoneEyesChecks()
    {
        PlayerController player = MeduziStoneEyesPlayer();
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no local player is available for the meduzi stone eyes entry");
            yield break;
        }
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        try
        {
            projectileInstanceIssue = MeduziStoneEyesIssueId;
            meduziStoneEyesMotion = String.Equals(MeduziStoneEyesArg("-etgm-projectile-observation", "Performance"),
                "Motion", StringComparison.OrdinalIgnoreCase);
            meduziStoneEyesObservationArgPresent = Arg("-etgm-projectile-observation") != null;
            meduziStoneEyesCountArgPresent = Arg("-etgm-projectile-count") != null;
            meduziStoneEyesRequestedInvocations = int.Parse(
                MeduziStoneEyesArg("-etgm-projectile-count", "2"), CultureInfo.InvariantCulture);
            meduziStoneEyesRequestedSeconds = int.Parse(
                MeduziStoneEyesArg("-etgm-projectile-seconds", "40"), CultureInfo.InvariantCulture);
            Application.targetFrameRate = int.Parse(
                MeduziStoneEyesArg("-etgm-projectile-fps", "60"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            string problem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room,
                out problem, out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "meduzi stone eyes fixture arena is not established");
                yield break;
            }
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            if (player.healthHaver.PreventAllDamage)
            {
                InstanceFatal(false, "NOT_OBSERVED", "normal damage must remain enabled");
                yield break;
            }
            RequestFixtureHealth();
            if (!DiscoverMeduziStoneEyes(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem + " scanned=" + meduziStoneEyesBankScanned);
                WriteMeduziStoneEyesEvidence();
                yield break;
            }
            if (!MeduziStoneEyesReadPrefabValues(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem);
                WriteMeduziStoneEyesEvidence();
                yield break;
            }
            Vector2 center = room.area.UnitCenter;
            Vector2 actorPoint = center + new Vector2(0f, 3f);
            meduziStoneEyesWaveCenterX = actorPoint.x;
            meduziStoneEyesWaveCenterY = actorPoint.y;
            if (role == "A")
            {
                try
                {
                    meduziStoneEyesActor = AIActor.Spawn(meduziStoneEyesPrefabToSpawn, actorPoint, room, false,
                        AIActor.AwakenAnimationType.Default, false);
                }
                catch (Exception spawnError) { Log("MEDUZI-STONE-EYES spawn error=" + spawnError); }
                if (meduziStoneEyesActor == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the matched Meduzi actor could not be spawned");
                    WriteMeduziStoneEyesEvidence();
                    yield break;
                }
                meduziStoneEyesActorName = meduziStoneEyesActor.name;
                if (meduziStoneEyesActor.bulletBank != null) meduziStoneEyesBankName = meduziStoneEyesActor.bulletBank.name;
                if (meduziStoneEyesActor.behaviorSpeculator != null) meduziStoneEyesActor.behaviorSpeculator.enabled = false;
                if (meduziStoneEyesActor.aiShooter != null) meduziStoneEyesActor.aiShooter.enabled = false;
                try
                {
                    GenericIntroDoer generic = meduziStoneEyesActor.GetComponent<GenericIntroDoer>();
                    if (generic != null) generic.enabled = false;
                    MeduziIntroDoer intro = meduziStoneEyesActor.GetComponent<MeduziIntroDoer>();
                    if (intro != null) intro.enabled = false;
                }
                catch (Exception introError) { Log("MEDUZI-STONE-EYES intro disable error=" + introError); }
                meduziStoneEyesActor.State = AIActor.ActorState.Normal;
                meduziStoneEyesActor.IsGone = false;
                meduziStoneEyesActor.PlayerTarget = player;
                if (meduziStoneEyesActor.TargetRigidbody == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the spawned actor did not accept the live player as its target");
                    WriteMeduziStoneEyesEvidence();
                    yield break;
                }
                if (!MeduziStoneEyesFindSpawnedBehavior(out meduziStoneEyesBehavior, out problem))
                {
                    InstanceFatal(false, "FAIL_HARNESS", problem);
                    WriteMeduziStoneEyesEvidence();
                    yield break;
                }
                meduziStoneEyesShootPointName = meduziStoneEyesBehavior.shootPoint.name;
                // Placement basis only: the measured player is warped at a fixed fraction of this position
                // before the first wave. The wave-centre assertion no longer compares against this wiring-time
                // snapshot; the original reads shootPoint at the fire frame and the DoDistortionWave hook records
                // that same-frame read as its own baseline.
                Vector3 placementPoint = meduziStoneEyesBehavior.shootPoint.transform.position;
                meduziStoneEyesWaveCenterX = placementPoint.x;
                meduziStoneEyesWaveCenterY = placementPoint.y;
                if (!MeduziStoneEyesWireBehavior(out problem))
                {
                    InstanceFatal(false, "FAIL_HARNESS", problem);
                    WriteMeduziStoneEyesEvidence();
                    yield break;
                }
                if (!MeduziStoneEyesBindBackground(out problem))
                {
                    InstanceFatal(false, "FAIL_HARNESS", problem);
                    WriteMeduziStoneEyesEvidence();
                    yield break;
                }
                yield return Wait("meduzi stone eyes native actor registered", delegate {
                    IDictionary states = Field<IDictionary>("enemyStates");
                    if (states == null) return false;
                    foreach (DictionaryEntry entry in states)
                        if (Member<AIActor>(entry.Value, "actor") == meduziStoneEyesActor) return true;
                    return false;
                }, 10f);
                Log("MEDUZI-STONE-EYES spawn actor=" + meduziStoneEyesActorName + " bank=" + meduziStoneEyesBankName
                    + " waveCenter=" + meduziStoneEyesWaveCenterX.ToString("R", CultureInfo.InvariantCulture)
                    + "," + meduziStoneEyesWaveCenterY.ToString("R", CultureInfo.InvariantCulture)
                    + " shootPoint=" + meduziStoneEyesShootPointName);
            }
            else
            {
                meduziStoneEyesWaveCenterX = actorPoint.x;
                meduziStoneEyesWaveCenterY = actorPoint.y;
            }
            float fraction = Mathf.Clamp(meduziStoneEyesMaxRadius * MeduziStoneEyesPlayerDistanceFraction, 2.5f,
                Mathf.Max(2.5f, meduziStoneEyesMaxRadius - 1f));
            meduziStoneEyesPlayerDistance = fraction;
            Vector2 playerPoint = new Vector2(meduziStoneEyesWaveCenterX + meduziStoneEyesPlayerDistance,
                meduziStoneEyesWaveCenterY);
            player.WarpToPoint(playerPoint, false, true);
            WriteMeduziStoneEyesEvidence(null);
            yield return Barrier("meduzi-stone-eyes-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1);
            yield return new WaitForSeconds(2f);
            yield return Barrier("meduzi-stone-eyes-idle");
            BeginProjectileCasePhase(2);
            meduziStoneEyesRunning = true;
            meduziStoneEyesStarted = Time.realtimeSinceStartup;
            meduziStoneEyesStartFrame = Time.frameCount;
            float until = meduziStoneEyesStarted + meduziStoneEyesRequestedSeconds;
            yield return Barrier("meduzi-stone-eyes-observers-ready");
            int wanted = meduziStoneEyesMotion ? 2 : Math.Max(2, meduziStoneEyesRequestedInvocations);
            if (role == "A")
            {
                if (!meduziStoneEyesMotion && meduziStoneEyesTierPApplicable)
                    MeduziStoneEyesSpawnBackgroundBurst(MeduziStoneEyesBackgroundInitial);
                int completed = 0;
                while (completed < wanted && Time.realtimeSinceStartup < until)
                {
                    // Wait for the original's own cooldown and for the previous stone timer to run out,
                    // so every invocation starts from the same real state the game gives it.
                    float readyUntil = Time.realtimeSinceStartup + Mathf.Max(8f,
                        meduziStoneEyesCooldown + meduziStoneEyesInitialCooldown + 3f);
                    while (Time.realtimeSinceStartup < readyUntil
                        && (meduziStoneEyesBehavior == null || !meduziStoneEyesBehavior.IsReady()
                            || player.CurrentStoneGunTimer > 0f))
                    {
                        if (MeduziStoneEyesCaptureDue())
                        {
                            yield return StartCoroutine(CaptureMeduziStoneEyesInFire("gap"));
                            continue;
                        }
                        yield return null;
                    }
                    if (meduziStoneEyesBehavior == null || !meduziStoneEyesBehavior.IsReady())
                    {
                        MeduziStoneEyesHarnessFailure("the original behaviour never became ready for invocation "
                            + completed + " within the cooldown bound");
                        break;
                    }
                    if (!meduziStoneEyesMotion && meduziStoneEyesTierPApplicable && meduziStoneEyesBackgroundAttempted < MeduziStoneEyesBackgroundTotal)
                        MeduziStoneEyesSpawnBackgroundBurst(MeduziStoneEyesBackgroundPerWave);
                    MeduziStoneEyesBeginInvocation(completed, player);
                    float deadline = Time.realtimeSinceStartup + MeduziStoneEyesEndTimeoutSeconds;
                    while (meduziStoneEyesCurrent != null && !meduziStoneEyesCurrent.finished
                        && Time.realtimeSinceStartup < deadline)
                    {
                        if (MeduziStoneEyesCaptureDue())
                        {
                            yield return StartCoroutine(CaptureMeduziStoneEyesInFire(
                                "inv" + completed.ToString("D2", CultureInfo.InvariantCulture)));
                            continue;
                        }
                        yield return null;
                    }
                    if (meduziStoneEyesCurrent != null && !meduziStoneEyesCurrent.finished)
                        MeduziStoneEyesHarnessFailure("invocation " + completed + " did not finish within "
                            + MeduziStoneEyesEndTimeoutSeconds + "s");
                    MeduziStoneEyesInvocation invocation = meduziStoneEyesCurrent;
                    bool usable = MeduziStoneEyesInvocationUsable(invocation);
                    if (usable) meduziStoneEyesKeptInvocations++;
                    else
                    {
                        Log("MEDUZI-STONE-EYES invocation=" + completed + " unusable: fireFrame="
                            + (invocation == null ? -1 : invocation.fireFrame) + " writes="
                            + (invocation == null ? -1 : invocation.writeCount) + " ringSamples="
                            + (invocation == null ? -1 : invocation.ringSamples) + " failure="
                            + (invocation == null || invocation.failure == null ? "none" : invocation.failure));
                        if (invocation != null && invocation.failure != null)
                            MeduziStoneEyesHarnessFailure(invocation.failure);
                    }
                    if (meduziStoneEyesCurrent != null) meduziStoneEyesCurrent = null;
                    meduziStoneEyesArmed = false;
                    meduziStoneEyesContinuous = false;
                    meduziStoneEyesSeedsTried = completed + 1;
                    completed++;
                }
                if (meduziStoneEyesKeptInvocations < wanted)
                    MeduziStoneEyesHarnessFailure("only " + meduziStoneEyesKeptInvocations + " of " + wanted
                        + " requested invocations satisfied the stone-eyes ticket within "
                        + meduziStoneEyesRequestedSeconds + "s; per-invocation numbers are in the evidence");
            }
            while (Time.realtimeSinceStartup < until)
            {
                if (MeduziStoneEyesCaptureDue())
                {
                    yield return StartCoroutine(CaptureMeduziStoneEyesInFire("tail"));
                    continue;
                }
                yield return null;
            }
            meduziStoneEyesObservedSeconds = Time.realtimeSinceStartup - meduziStoneEyesStarted;
            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(3f);
            MeduziStoneEyesValidate();
            WriteMeduziStoneEyesEvidence(null);
            yield return Barrier("meduzi-stone-eyes-evidence");
            if (meduziStoneEyesHarnessFailed)
                InstanceFatal(false, "FAIL_HARNESS", meduziStoneEyesHarnessReason == null
                    ? "meduzi stone eyes harness did not produce a usable wave" : meduziStoneEyesHarnessReason);
            else
                Check(meduziStoneEyesPassed, "original Meduzi stone eyes wave and facing observations recorded");
            yield return Barrier("meduzi-stone-eyes-complete");
        }
        finally
        {
            meduziStoneEyesRunning = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            for (int i = 0; i < meduziStoneEyesBackgroundBullets.Count; i++)
            {
                Projectile projectile = meduziStoneEyesBackgroundBullets[i].projectile;
                try { if (projectile != null) projectile.DieInAir(); }
                catch (Exception) { }
            }
            if (meduziStoneEyesActor != null)
            {
                try { UnityEngine.Object.Destroy(meduziStoneEyesActor.gameObject); }
                catch (Exception) { }
            }
            WriteMeduziStoneEyesEvidence();
        }
    }

    private List<MeduziStoneEyesInvocation> MeduziStoneEyesKeptInvocations()
    {
        List<MeduziStoneEyesInvocation> kept = new List<MeduziStoneEyesInvocation>();
        for (int i = 0; i < meduziStoneEyesInvocations.Count; i++)
            if (MeduziStoneEyesInvocationUsable(meduziStoneEyesInvocations[i])) kept.Add(meduziStoneEyesInvocations[i]);
        return kept;
    }

    private void MeduziStoneEyesValidate()
    {
        List<MeduziStoneEyesInvocation> kept = MeduziStoneEyesKeptInvocations();
        if (role == "A")
        {
            MeduziStoneEyesCheckRow(kept.Count > 0, "at least one complete original Meduzi stone eyes invocation");
            for (int i = 0; i < kept.Count; i++) MeduziStoneEyesValidateInvocation(kept[i]);
            int wanted = meduziStoneEyesMotion ? 2 : Math.Max(2, meduziStoneEyesRequestedInvocations);
            MeduziStoneEyesCheckRow(kept.Count >= wanted, "kept " + kept.Count + " complete invocation(s) of the "
                + wanted + " requested");
            if (meduziStoneEyesMotion)
            {
                MeduziStoneEyesCheckRow(meduziStoneEyesBackgroundRequested == 0 && meduziStoneEyesBackgroundGenerated == 0,
                    "Motion tier requests and spawns no background load: requested="
                    + meduziStoneEyesBackgroundRequested + " generated=" + meduziStoneEyesBackgroundGenerated);
            }
            else
            {
                int auditBadReasons = 0;
                for (int i = 0; i < meduziStoneEyesBankAudit.Count; i++)
                {
                    Dictionary<string, object> auditRow = meduziStoneEyesBankAudit[i];
                    if (!(bool)auditRow["accepted"]
                        && String.IsNullOrEmpty(Convert.ToString(auditRow["rejectedReason"]))) auditBadReasons++;
                }
                MeduziStoneEyesCheckRow(meduziStoneEyesBackgroundRequested == MeduziStoneEyesBackgroundTotal,
                    "the tier-P request was published before the binding attempt: requested="
                    + meduziStoneEyesBackgroundRequested + " of " + MeduziStoneEyesBackgroundTotal);
                if (meduziStoneEyesTierPApplicable)
                {
                    MeduziStoneEyesCheckRow(meduziStoneEyesBackgroundGenerated == MeduziStoneEyesBackgroundTotal,
                        "Performance tier P generated the requested real background bullets: requested="
                        + meduziStoneEyesBackgroundRequested + " generated=" + meduziStoneEyesBackgroundGenerated
                        + " sourceKind=" + meduziStoneEyesBackgroundSourceKind);
                    MeduziStoneEyesCheckRow(!string.IsNullOrEmpty(meduziStoneEyesBackgroundEntry)
                        && !string.IsNullOrEmpty(meduziStoneEyesBackgroundPrefab)
                        && !string.IsNullOrEmpty(meduziStoneEyesBackgroundGuid),
                        "the background load came from a real bank entry of the live game: sourceKind="
                        + meduziStoneEyesBackgroundSourceKind + " entry="
                        + (meduziStoneEyesBackgroundEntry == null ? "<none>" : meduziStoneEyesBackgroundEntry)
                        + " prefab=" + (meduziStoneEyesBackgroundPrefab == null ? "<none>" : meduziStoneEyesBackgroundPrefab)
                        + " guid=" + (meduziStoneEyesBackgroundGuid == null ? "<none>" : meduziStoneEyesBackgroundGuid));
                    MeduziStoneEyesCheckRow(meduziStoneEyesBackgroundAlivePeak > 0,
                        "real background bullets were alive during the window: peak=" + meduziStoneEyesBackgroundAlivePeak);
                    MeduziStoneEyesCheckRow(meduziStoneEyesBankAuditTotal
                        == meduziStoneEyesBankAudit.Count + meduziStoneEyesBankAuditDropped
                        && meduziStoneEyesBankAuditAccepted + meduziStoneEyesBankAuditRejected
                            == meduziStoneEyesBankAudit.Count
                        && auditBadReasons == 0,
                        "the own-bank scan published every entry with its own reason: total="
                        + meduziStoneEyesBankAuditTotal + " rows=" + meduziStoneEyesBankAudit.Count
                        + " accepted=" + meduziStoneEyesBankAuditAccepted + " rejected="
                        + meduziStoneEyesBankAuditRejected + " dropped=" + meduziStoneEyesBankAuditDropped);
                    if (meduziStoneEyesBackgroundSourceKind == "enemy-database-fallback")
                    {
                        int fallbackBadReasons = 0;
                        for (int i = 0; i < meduziStoneEyesEnemyDbAudit.Count; i++)
                        {
                            Dictionary<string, object> fallbackRow = meduziStoneEyesEnemyDbAudit[i];
                            if (!(bool)fallbackRow["accepted"]
                                && String.IsNullOrEmpty(Convert.ToString(fallbackRow["rejectedReason"])))
                                fallbackBadReasons++;
                        }
                        MeduziStoneEyesCheckRow(meduziStoneEyesEnemyDbAudit.Count > 0
                            && fallbackBadReasons == 0 && meduziStoneEyesEnemyDbScanned > 0,
                            "the live EnemyDatabase fallback scan published every considered bank entry with its own"
                            + " reason: rows=" + meduziStoneEyesEnemyDbAudit.Count + " scanned="
                            + meduziStoneEyesEnemyDbScanned + "/" + meduziStoneEyesEnemyDbTotal
                            + " dropped=" + meduziStoneEyesEnemyDbDropped);
                    }
                    if (meduziStoneEyesBackgroundGenerated < MeduziStoneEyesBackgroundTotal)
                        MeduziStoneEyesHarnessFailure("the tier-P background load generated "
                            + meduziStoneEyesBackgroundGenerated + " of " + MeduziStoneEyesBackgroundTotal
                            + " real bullets (sourceKind=" + meduziStoneEyesBackgroundSourceKind + ")");
                }
                else
                {
                    MeduziStoneEyesCheckRow(false, "Performance tier P background binding failed before the measured"
                        + " window: " + (meduziStoneEyesBackgroundFailure == null
                            ? "<none>" : meduziStoneEyesBackgroundFailure));
                }
            }
            if (meduziStoneEyesWindowFrames == 0)
                MeduziStoneEyesUnobserved("the measured window", "no phase-2 frame was sampled at all");
            MeduziStoneEyesCheckRow(meduziStoneEyesWindowFrames > 0, "the measured window sampled frames: "
                + meduziStoneEyesWindowFrames);
            MeduziStoneEyesCheckRow(meduziStoneEyesWindowLiveFrames > 0,
                "the measured window contained frames with live native objects: " + meduziStoneEyesWindowLiveFrames
                + " of " + meduziStoneEyesWindowFrames + " frames, peak " + meduziStoneEyesWindowPeakLive);
            if (meduziStoneEyesWindowLiveFrames == 0)
                MeduziStoneEyesUnobserved("a frame with a live native object inside the measured window",
                    "the window sampled " + meduziStoneEyesWindowFrames
                    + " frames and none of them had a live actor or background bullet");
        }
        else
        {
            MeduziStoneEyesCheckRow(meduziStoneEyesReplicaFoundFrames > 0,
                "the client really received the authority's boss replica in enemyStates: found frames="
                + meduziStoneEyesReplicaFoundFrames + " missing frames=" + meduziStoneEyesReplicaMissingFrames);
            int replicaSamples = 0, clipSamples = 0, positionSamples = 0;
            for (int i = 0; i < meduziStoneEyesReplicas.Count; i++)
            {
                replicaSamples += meduziStoneEyesReplicas[i].samples;
                clipSamples += meduziStoneEyesReplicas[i].clipSamples;
                positionSamples += meduziStoneEyesReplicas[i].positions.Count;
            }
            MeduziStoneEyesCheckRow(replicaSamples > 0, "the client sampled the replica: samples=" + replicaSamples);
            MeduziStoneEyesCheckRow(positionSamples > 1,
                "the replica published a per-frame position series: samples=" + positionSamples);
            MeduziStoneEyesCheckRow(clipSamples > 0,
                "the replica published the product's own replicated clip/frame pose: samples=" + clipSamples);
            MeduziStoneEyesCheckRow(meduziStoneEyesPlayerTimerSamples > 0,
                "the client sampled its own player's CurrentStoneGunTimer: samples="
                + meduziStoneEyesPlayerTimerSamples);
            if (meduziStoneEyesGhostFoundSamples == 0)
                MeduziStoneEyesUncovered("the authority player's protocol-46 stone flat colour on the client ghost",
                    "no ghost body was readable for the whole window (ghostBodies empty or sprite missing)");
            else
                MeduziStoneEyesUncovered("the authority player's protocol-46 stone flat colour on the client ghost",
                    "ghost body readable in " + meduziStoneEyesGhostFoundSamples + " sample(s), stone-colour samples="
                    + meduziStoneEyesGhostStoneSamples + ", missing material=" + meduziStoneEyesGhostMissingMaterial);
        }
        int landed = 0;
        for (int i = 0; i < meduziStoneEyesInFireCaptures.Count; i++)
            if ((bool)meduziStoneEyesInFireCaptures[i]["landed"]) landed++;
        MeduziStoneEyesCheckRow(landed > 0, "an in-fire screenshot landed on disk on peer " + role
            + " (landed=" + landed + " of " + meduziStoneEyesInFireCaptures.Count + ")");
        if (landed == 0)
            MeduziStoneEyesUnobserved("an in-fire screenshot on peer " + role,
                meduziStoneEyesCaptureRequested
                    ? "a capture was requested while objects were alive but no non-empty PNG appeared within the timeout"
                    : "no capture was requested: no sampled frame had a live object to photograph");
        meduziStoneEyesValidated = true;
        meduziStoneEyesPassed = MeduziStoneEyesAllChecks();
        Log("MEDUZI-STONE-EYES validate role=" + role + " validated=" + meduziStoneEyesValidated
            + " passed=" + meduziStoneEyesPassed + " harness=" + meduziStoneEyesHarnessFailed
            + " checks=" + meduziStoneEyesChecks.Count + " unobserved=" + meduziStoneEyesUnobserved.Count
            + " kept=" + kept.Count);
    }

    private void MeduziStoneEyesValidateInvocation(MeduziStoneEyesInvocation invocation)
    {
        int index = invocation.index;
        MeduziStoneEyesCheckRow(invocation.finished && invocation.endCalled && invocation.endReturnedIdle,
            "invocation " + index + " ended through the original EndContinuousUpdate and returned to Idle"
            + " (finished=" + invocation.finished + " endCalled=" + invocation.endCalled
            + " idle=" + invocation.endReturnedIdle + ")");
        MeduziStoneEyesCheckRow(invocation.fireFrame >= 0,
            "invocation " + index + " reached the original Firing state through its own fire event");
        MeduziStoneEyesCheckRow(invocation.distortionCalls == 1,
            "invocation " + index + " made exactly one real Exploder.DoDistortionWave call: calls="
            + invocation.distortionCalls);
        float centerResidual = -1f;
        bool parametersOk = invocation.waveCalls.Count == 1;
        bool sameFrameCenter = invocation.waveCalls.Count == 1;
        for (int i = 0; i < invocation.waveCalls.Count; i++)
        {
            MeduziStoneEyesWaveCall call = invocation.waveCalls[i];
            Vector2 callCenter = new Vector2(call.centerX, call.centerY);
            // Same-frame baseline: the original reads shootPoint.transform.position inside the fire frame and
            // passes exactly that value to DoDistortionWave (decompiled/MeduziStoneEyesBehavior.cs:122). The
            // hook recorded that read before the original body ran and again after it returned; the wiring-time
            // shot point is placement geometry only and is never the assertion baseline.
            if (call.shootPointBeforeOk)
            {
                invocation.expectedCenterX = call.shootPointBeforeX;
                invocation.expectedCenterY = call.shootPointBeforeY;
                float residual = Vector2.Distance(callCenter,
                    new Vector2(call.shootPointBeforeX, call.shootPointBeforeY));
                if (centerResidual < 0f || residual > centerResidual) centerResidual = residual;
            }
            if (!call.shootPointBeforeOk || !call.shootPointAfterOk || !call.shootPointSameFrame) sameFrameCenter = false;
            if (!call.shootPointBeforeOk
                || centerResidual > MeduziStoneEyesCenterTolerance
                || Mathf.Abs(call.intensity - meduziStoneEyesIntensity) > MeduziStoneEyesValueTolerance
                || Mathf.Abs(call.thickness - meduziStoneEyesThickness) > MeduziStoneEyesValueTolerance
                || Mathf.Abs(call.maxRadius - meduziStoneEyesMaxRadius) > MeduziStoneEyesValueTolerance
                || Mathf.Abs(call.duration - meduziStoneEyesDuration) > MeduziStoneEyesValueTolerance
                || call.stateAtCall != "WaitingToFire")
                parametersOk = false;
        }
        invocation.centerResidual = centerResidual;
        invocation.sameFrameShootPointObserved = sameFrameCenter;
        invocation.distortionParamsMatched = parametersOk;
        MeduziStoneEyesCheckRow(sameFrameCenter,
            "invocation " + index + " read the behaviour's real shootPoint in the fire frame before and after the"
            + " original call and both reads agree (beforeOk="
            + (invocation.waveCalls.Count == 1 && invocation.waveCalls[0].shootPointBeforeOk)
            + " afterOk=" + (invocation.waveCalls.Count == 1 && invocation.waveCalls[0].shootPointAfterOk)
            + " sameFrame=" + (invocation.waveCalls.Count == 1 && invocation.waveCalls[0].shootPointSameFrame) + ")");
        MeduziStoneEyesCheckRow(parametersOk,
            "invocation " + index + " called DoDistortionWave with the prefab's own centre/intensity/thickness/maxRadius/"
            + "duration from the original WaitingToFire state (centerResidual="
            + centerResidual.ToString("R", CultureInfo.InvariantCulture) + ", expectedCenter="
            + invocation.expectedCenterX.ToString("R", CultureInfo.InvariantCulture) + ","
            + invocation.expectedCenterY.ToString("R", CultureInfo.InvariantCulture) + ")");
        MeduziStoneEyesCheckRow(invocation.ringSamples > 0 && invocation.ringFormulaBad == 0,
            "invocation " + index + " every sampled ring radius equals the original LinearToSmoothStepInterpolate"
            + " formula: samples=" + invocation.ringSamples + " bad=" + invocation.ringFormulaBad);
        if (invocation.ringSamples == 0)
            MeduziStoneEyesUnobserved("ring radius samples for invocation " + index,
                "the Firing state was never sampled, so the ring formula cannot be checked");
        MeduziStoneEyesCheckRow(invocation.ringMonotonicBad == 0
            && invocation.finalRadius >= meduziStoneEyesMaxRadius - MeduziStoneEyesRadiusTolerance,
            "invocation " + index + " ring radius was monotonic and ended at the prefab's own maxRadius: final="
            + invocation.finalRadius.ToString("R", CultureInfo.InvariantCulture) + " max="
            + meduziStoneEyesMaxRadius.ToString("R", CultureInfo.InvariantCulture));
        MeduziStoneEyesCheckRow(invocation.animationObserved && invocation.animationClipFireFramePresent
            && invocation.animationClip != null
            && invocation.animationClip.StartsWith(meduziStoneEyesAnim, StringComparison.Ordinal),
            "invocation " + index + " played the behaviour's own animation clip and reached its fire frame: clip="
            + (invocation.animationClip == null ? "<none>" : invocation.animationClip)
            + " fireFrame=" + invocation.animationFireFrame + " expectedClip=" + meduziStoneEyesClipName);
        if (invocation.expectWrite)
        {
            MeduziStoneEyesCheckRow(invocation.writeCount > 0,
                "invocation " + index + " (" + invocation.facingLabel + ", measured angle "
                + invocation.measuredAngleDegrees.ToString("R", CultureInfo.InvariantCulture)
                + " >= 45) wrote the real CurrentStoneGunTimer: writes=" + invocation.writeCount);
            MeduziStoneEyesCheckRow(invocation.measuredAngleDegrees >= MeduziStoneEyesAngleThreshold,
                "invocation " + index + " measured facing angle was outside the original skip window: "
                + invocation.measuredAngleDegrees.ToString("R", CultureInfo.InvariantCulture));
            MeduziStoneEyesCheckRow(invocation.peakTimer >= meduziStoneEyesStoneDuration - MeduziStoneEyesStoneTolerance,
                "invocation " + index + " wrote the prefab's own stoneDuration: peak="
                + invocation.peakTimer.ToString("R", CultureInfo.InvariantCulture) + " expected="
                + meduziStoneEyesStoneDuration.ToString("R", CultureInfo.InvariantCulture));
            MeduziStoneEyesCheckRow(invocation.firstWriteTimer >= meduziStoneEyesStoneDuration - MeduziStoneEyesStoneTolerance,
                "invocation " + index + " first write carried the full stoneDuration: timer="
                + invocation.firstWriteTimer.ToString("R", CultureInfo.InvariantCulture));
            MeduziStoneEyesCheckRow(invocation.zeroFrame > invocation.firstWriteFrame,
                "invocation " + index + " written stone timer ran back down to zero (firstWriteFrame="
                + invocation.firstWriteFrame + " zeroFrame=" + invocation.zeroFrame + ")");
            MeduziStoneEyesCheckRow(invocation.bandEligibleFrames > 0,
                "invocation " + index + " the ring band really covered an eligible player before the write: bandFrames="
                + invocation.bandEligibleFrames);
            if (invocation.bandEligibleFrames == 0)
                MeduziStoneEyesUnobserved("the ring band covering an eligible player for invocation " + index,
                    "the player never satisfied the original's dead/invulnerable/vulnerable filter while the band"
                    + " covered it, so no facing verdict can be read from this invocation");
        }
        else
        {
            MeduziStoneEyesCheckRow(invocation.writeCount == 0,
                "invocation " + index + " (" + invocation.facingLabel + ", measured angle "
                + invocation.measuredAngleDegrees.ToString("R", CultureInfo.InvariantCulture)
                + " < 45) wrote no stone timer because the original's 45-degree skip window applied: writes="
                + invocation.writeCount);
            MeduziStoneEyesCheckRow(invocation.measuredAngleDegrees < MeduziStoneEyesAngleThreshold,
                "invocation " + index + " measured facing angle was inside the original skip window: "
                + invocation.measuredAngleDegrees.ToString("R", CultureInfo.InvariantCulture));
            MeduziStoneEyesCheckRow(invocation.bandEligibleFrames > 0,
                "invocation " + index + " the ring band really covered an eligible player while no write happened:"
                + " bandFrames=" + invocation.bandEligibleFrames);
            if (invocation.bandEligibleFrames == 0)
                MeduziStoneEyesUnobserved("the ring band covering an eligible player for invocation " + index,
                    "the player never satisfied the original's dead/invulnerable/vulnerable filter while the band"
                    + " covered it, so the skip cannot be attributed to the facing test");
        }
    }

    // ------------------------------------------------------------------ evidence
    private void WriteMeduziStoneEyesEvidence(string status = null)
    {
        if (string.IsNullOrEmpty(output)) return;
        try
        {
            string effective = status;
            if (string.IsNullOrEmpty(effective))
                effective = meduziStoneEyesHarnessFailed ? "FAIL_HARNESS"
                    : meduziStoneEyesPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED"
                    : (meduziStoneEyesValidated ? "FAIL_NATIVE" : "FAIL_OR_INTERRUPTED");
            List<float> times = new List<float>();
            int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
            try
            {
                using (StreamWriter writer = new StreamWriter(Path.Combine(output, "meduzi-stone-eyes-frames.tsv")))
                {
                    writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick");
                    List<ProjectileCaseFrame> frames = projectileCaseFrames;
                    if (frames != null)
                    {
                        for (int i = 0; i < frames.Count; i++)
                        {
                            ProjectileCaseFrame frame = frames[i];
                            writer.WriteLine(frame.seconds.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.phase
                                + "\t" + frame.ms.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.count
                                + "\t" + frame.gc0 + "\t" + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick);
                            if (frame.phase != 2) continue;
                            times.Add(frame.ms);
                            if (frame.ms > 50f) over50++;
                            if (frame.ms > 100f) over100++;
                            if (firstGc < 0) firstGc = frame.gc0;
                            lastGc = frame.gc0;
                        }
                    }
                }
            }
            catch (Exception frameError) { Log("MEDUZI-STONE-EYES frame series write error=" + frameError); }
            times.Sort();
            List<Dictionary<string, object>> invocationRows = new List<Dictionary<string, object>>();
            List<Dictionary<string, object>> stoneWindows = new List<Dictionary<string, object>>();
            List<Dictionary<string, object>> writeRowsOut = new List<Dictionary<string, object>>();
            List<Dictionary<string, object>> waveCallRows = new List<Dictionary<string, object>>();
            List<MeduziStoneEyesInvocation> kept = MeduziStoneEyesKeptInvocations();
            for (int i = 0; i < meduziStoneEyesInvocations.Count; i++)
            {
                MeduziStoneEyesInvocation invocation = meduziStoneEyesInvocations[i];
                bool keptThis = kept.Contains(invocation);
                List<Dictionary<string, object>> sampleRows = new List<Dictionary<string, object>>();
                if (keptThis)
                {
                    for (int j = 0; j < invocation.samples.Count && j < 600; j++)
                    {
                        MeduziStoneEyesFrameSample sample = invocation.samples[j];
                        sampleRows.Add(ChancebulonObject(
                            "frame", sample.frame, "seconds", sample.seconds, "state", sample.state,
                            "timer", sample.timer, "smooth", sample.smooth, "previousWave", sample.previousWave,
                            "distance", sample.distance, "angleDegrees", sample.angleDegrees,
                            "firing", sample.firing, "inBand", sample.inBand,
                            "dead", sample.playerDead, "invulnerable", sample.playerInvulnerable,
                            "vulnerable", sample.playerVulnerable, "eligible", sample.eligible,
                            "playerTimerBefore", sample.playerTimerBefore, "playerTimerAfter", sample.playerTimerAfter,
                            "writeCount", sample.writeCount, "animationPlaying", sample.animationPlaying));
                    }
                }
                List<Dictionary<string, object>> writeRows = new List<Dictionary<string, object>>();
                for (int j = 0; j < invocation.writes.Count && j < 20; j++)
                {
                    MeduziStoneEyesWrite write = invocation.writes[j];
                    writeRows.Add(ChancebulonObject("frame", write.frame, "seconds", write.seconds,
                        "distance", write.distance, "angleDegrees", write.angleDegrees,
                        "previousTimer", write.previousTimer, "timer", write.timer, "source", write.source));
                    if (writeRowsOut.Count < MeduziStoneEyesMaxWriteRows)
                        writeRowsOut.Add(ChancebulonObject("invocation", invocation.index, "frame", write.frame,
                            "seconds", write.seconds, "distance", write.distance, "angleDegrees", write.angleDegrees,
                            "timer", write.timer));
                }
                List<Dictionary<string, object>> callRows = new List<Dictionary<string, object>>();
                for (int j = 0; j < invocation.waveCalls.Count; j++)
                {
                    MeduziStoneEyesWaveCall call = invocation.waveCalls[j];
                    callRows.Add(ChancebulonObject("frame", call.frame, "seconds", call.seconds,
                        "stateAtCall", call.stateAtCall, "centerX", call.centerX, "centerY", call.centerY,
                        "intensity", call.intensity, "thickness", call.thickness,
                        "maxRadius", call.maxRadius, "duration", call.duration,
                        "shootPointBeforeX", call.shootPointBeforeX, "shootPointBeforeY", call.shootPointBeforeY,
                        "shootPointAfterX", call.shootPointAfterX, "shootPointAfterY", call.shootPointAfterY,
                        "shootPointBeforeOk", call.shootPointBeforeOk, "shootPointAfterOk", call.shootPointAfterOk,
                        "shootPointSameFrame", call.shootPointSameFrame));
                    waveCallRows.Add(ChancebulonObject("invocation", invocation.index, "frame", call.frame,
                        "seconds", call.seconds, "stateAtCall", call.stateAtCall,
                        "centerX", call.centerX, "centerY", call.centerY, "intensity", call.intensity,
                        "thickness", call.thickness, "maxRadius", call.maxRadius, "duration", call.duration,
                        "shootPointBeforeX", call.shootPointBeforeX, "shootPointBeforeY", call.shootPointBeforeY,
                        "shootPointAfterX", call.shootPointAfterX, "shootPointAfterY", call.shootPointAfterY,
                        "shootPointBeforeOk", call.shootPointBeforeOk, "shootPointAfterOk", call.shootPointAfterOk,
                        "shootPointSameFrame", call.shootPointSameFrame));
                }
                invocationRows.Add(ChancebulonObject(
                    "index", invocation.index, "facingLabel", invocation.facingLabel,
                    "expectWrite", invocation.expectWrite, "facingAngle", invocation.facingAngle,
                    "measuredAngleDegrees", invocation.measuredAngleDegrees,
                    "startFrame", invocation.startFrame, "startSeconds", invocation.startSeconds,
                    "updateCalls", invocation.updateCalls, "updateResult", invocation.updateResult,
                    "startedContinuous", invocation.startedContinuous,
                    "fireFrame", invocation.fireFrame, "fireSeconds", invocation.fireSeconds,
                    "firstRingFrame", invocation.firstRingFrame, "endFrame", invocation.endFrame,
                    "finished", invocation.finished, "endCalled", invocation.endCalled,
                    "endReturnedIdle", invocation.endReturnedIdle,
                    "ringSamples", invocation.ringSamples, "ringFormulaBad", invocation.ringFormulaBad,
                    "ringMonotonicBad", invocation.ringMonotonicBad, "ringBandFrames", invocation.ringBandFrames,
                    "bandEligibleFrames", invocation.bandEligibleFrames, "eligibleFrames", invocation.eligibleFrames,
                    "finalRadius", invocation.finalRadius, "maximumRadiusObserved", invocation.maximumRadiusObserved,
                    "animationObserved", invocation.animationObserved, "animationClip", invocation.animationClip,
                    "animationFirstFrame", invocation.animationFirstFrame,
                    "animationFireFrame", invocation.animationFireFrame,
                    "animationLastFrame", invocation.animationLastFrame,
                    "animationChanges", invocation.animationChanges, "animationSamples", invocation.animationSamples,
                    "animationClipFireFramePresent", invocation.animationClipFireFramePresent,
                    "distortionCalls", invocation.distortionCalls,
                    "distortionParamsMatched", invocation.distortionParamsMatched,
                    "centerResidual", invocation.centerResidual,
                    "expectedCenterX", invocation.expectedCenterX, "expectedCenterY", invocation.expectedCenterY,
                    "sameFrameShootPointObserved", invocation.sameFrameShootPointObserved,
                    "writeCount", invocation.writeCount, "firstWriteFrame", invocation.firstWriteFrame,
                    "firstWriteTimer", invocation.firstWriteTimer, "peakTimer", invocation.peakTimer,
                    "zeroFrame", invocation.zeroFrame, "zeroSeconds", invocation.zeroSeconds,
                    "durationSeconds", invocation.durationSeconds, "failure", invocation.failure,
                    "kept", keptThis, "waveCalls", callRows, "writes", writeRows, "samples", sampleRows));
                if (keptThis && invocation.writeCount > 0)
                    stoneWindows.Add(ChancebulonObject("invocation", invocation.index,
                        "facingLabel", invocation.facingLabel,
                        "firstWriteFrame", invocation.firstWriteFrame,
                        "firstWriteSeconds", invocation.firstWriteSeconds,
                        "zeroFrame", invocation.zeroFrame, "zeroSeconds", invocation.zeroSeconds,
                        "peakTimer", invocation.peakTimer));
            }
            List<Dictionary<string, object>> backgroundRows = new List<Dictionary<string, object>>();
            for (int i = 0; i < meduziStoneEyesBackgroundBullets.Count; i++)
            {
                MeduziStoneEyesBackgroundBullet row = meduziStoneEyesBackgroundBullets[i];
                backgroundRows.Add(ChancebulonObject("ordinal", row.ordinal, "spawnFrame", row.spawnFrame,
                    "seconds", MeduziStoneEyesBackgroundSecondsAt(row.spawnFrame),
                    "x", row.x, "y", row.y, "direction", row.direction, "speed", row.speed,
                    "entry", row.entry, "prefab", row.prefab, "guid", row.guid, "sourceKind", row.sourceKind,
                    "enemyEntry", row.enemyEntry, "destroyed", row.destroyed,
                    "destroyFrame", row.destroyFrame));
            }
            List<Dictionary<string, object>> replicaRows = new List<Dictionary<string, object>>();
            for (int i = 0; i < meduziStoneEyesReplicas.Count; i++)
            {
                MeduziStoneEyesReplica replica = meduziStoneEyesReplicas[i];
                replicaRows.Add(ChancebulonObject("netId", replica.netId, "samples", replica.samples,
                    "missingActorSamples", replica.missingActorSamples,
                    "firstFrame", replica.firstFrame, "lastFrame", replica.lastFrame,
                    "firstX", replica.firstX, "firstY", replica.firstY,
                    "lastX", replica.lastX, "lastY", replica.lastY,
                    "clipSamples", replica.clipSamples, "clipChanges", replica.clipChanges,
                    "matchMethod", replica.matchMethod,
                    "firstClip", replica.firstClip, "lastClip", replica.lastClip,
                    "firstClipIndex", replica.firstClipIndex, "lastClipIndex", replica.lastClipIndex,
                    "firstClipFrame", replica.firstClipFrame, "lastClipFrame", replica.lastClipFrame,
                    "rendererEnabled", replica.rendererEnabled, "onScreenSamples", replica.onScreenSamples,
                    "positions", replica.positions, "clips", replica.clips));
            }
            List<Dictionary<string, object>> ghostStoneWindows = new List<Dictionary<string, object>>();
            float ghostStoneFirst = -1f, ghostStoneLast = -1f;
            int ghostStoneSamples = 0;
            for (int i = 0; i < meduziStoneEyesGhostRows.Count; i++)
            {
                Dictionary<string, object> row = meduziStoneEyesGhostRows[i];
                if (!(bool)row["stone"]) continue;
                ghostStoneSamples++;
                float seconds = (float)row["seconds"];
                if (ghostStoneFirst < 0f) ghostStoneFirst = seconds;
                ghostStoneLast = seconds;
            }
            if (ghostStoneSamples > 0)
                ghostStoneWindows.Add(ChancebulonObject("startSeconds", ghostStoneFirst,
                    "endSeconds", ghostStoneLast, "samples", ghostStoneSamples));
            Dictionary<string, object> evidence = ChancebulonObject(
                "schema", 1,
                "issue", MeduziStoneEyesIssueId,
                "instanceId", projectileInstanceId,
                "testId", MeduziStoneEyesTestId,
                "projectileId", MeduziStoneEyesAttackId,
                "role", role,
                "validated", meduziStoneEyesValidated,
                "passed", meduziStoneEyesPassed,
                "harnessFailed", meduziStoneEyesHarnessFailed,
                "harnessReason", meduziStoneEyesHarnessReason,
                "failure", meduziStoneEyesHarnessFailed
                    ? (meduziStoneEyesHarnessReason == null ? meduziStoneEyesBackgroundFailure : meduziStoneEyesHarnessReason)
                    : null,
                "status", effective,
                "measurement", meduziStoneEyesMotion ? "Motion" : "Performance",
                "observationArgPresent", meduziStoneEyesObservationArgPresent,
                "countArgPresent", meduziStoneEyesCountArgPresent,
                "requestedInvocations", meduziStoneEyesRequestedInvocations,
                "requestedSeconds", meduziStoneEyesRequestedSeconds,
                "keptInvocations", kept.Count,
                "attemptedInvocations", meduziStoneEyesInvocations.Count,
                "actorEntry", meduziStoneEyesMatchedEntry,
                "prefabName", meduziStoneEyesPrefabName,
                "prefabGuid", meduziStoneEyesPrefabGuid,
                "runtimeType", "MeduziStoneEyesBehavior",
                "behaviorCount", meduziStoneEyesBehaviorCount,
                "behaviourWired", meduziStoneEyesWired,
                "wiredError", meduziStoneEyesWiredError,
                "anim", meduziStoneEyesAnim,
                "clipName", meduziStoneEyesClipName,
                "clipFireFrame", meduziStoneEyesClipFireFrame,
                "clipFrameCount", meduziStoneEyesClipFrameCount,
                "shootPointName", meduziStoneEyesShootPointName,
                "prefabValuesRead", meduziStoneEyesPrefabValuesRead,
                "prefabValues", ChancebulonObject(
                    "distortionMaxRadius", meduziStoneEyesMaxRadius,
                    "distortionDuration", meduziStoneEyesDuration,
                    "stoneDuration", meduziStoneEyesStoneDuration,
                    "distortionIntensity", meduziStoneEyesIntensity,
                    "distortionThickness", meduziStoneEyesThickness,
                    "cooldown", meduziStoneEyesCooldown,
                    "initialCooldown", meduziStoneEyesInitialCooldown,
                    "minRange", meduziStoneEyesMinRange,
                    "range", meduziStoneEyesRange,
                    "groupName", meduziStoneEyesGroupName),
                "angleDefinition", "angleDegrees = AbsAngleBetween(FacingDirection, (playerCenter - waveCenter).angle)."
                    + " The original writes CurrentStoneGunTimer only when that angle is NOT < 45 degrees, and"
                    + " skips when it is < 45 (decompiled/MeduziStoneEyesBehavior.cs:88-92). Plan D4 invocation 1"
                    + " (facingAway) uses angle >= 45 and expects a write; invocation 2 (facingToward) uses"
                    + " angle < 45 and expects none.",
                "actorName", meduziStoneEyesActorName,
                "bankName", meduziStoneEyesBankName,
                "bankScanned", meduziStoneEyesBankScanned,
                "bankMatches", meduziStoneEyesBankMatches,
                "bankScan", meduziStoneEyesBankScan,
                "waveCenterX", meduziStoneEyesWaveCenterX,
                "waveCenterY", meduziStoneEyesWaveCenterY,
                "centerBasis", "DoDistortionWave center is compared with the same-frame shootPoint world position"
                    + " read inside the hook before and after the original call; the wiring-time shot point is"
                    + " placement geometry for the measured player only (decompiled/MeduziStoneEyesBehavior.cs:122).",
                "playerDistance", meduziStoneEyesPlayerDistance,
                "started", meduziStoneEyesStarted,
                "observedSeconds", meduziStoneEyesObservedSeconds,
                "windowFrames", meduziStoneEyesWindowFrames,
                "windowLiveFrames", meduziStoneEyesWindowLiveFrames,
                "windowPeakLive", meduziStoneEyesWindowPeakLive,
                "loadSeries", meduziStoneEyesLoadSeries,
                "backgroundTier", meduziStoneEyesMotion ? "none" : meduziStoneEyesTierPStatus,
                "backgroundTierApplicable", meduziStoneEyesTierPApplicable,
                "backgroundTierReason", meduziStoneEyesTierPReason,
                "backgroundSourceKind", meduziStoneEyesBackgroundSourceKind,
                "backgroundGuid", meduziStoneEyesBackgroundGuid,
                "backgroundEnemyEntry", meduziStoneEyesBackgroundEnemyEntry,
                "backgroundCadence", meduziStoneEyesBackgroundCadence,
                "backgroundFailure", meduziStoneEyesBackgroundFailure,
                "backgroundLoadDefinition", "tier P first tries the spawned actor's own AIBulletBank (a plain real projectile:"
                    + " real Projectile + specRigidbody, no BulletScriptBehavior, not rampBullets, speed>0); when that bank"
                    + " exposes none, the driver walks the live EnemyDatabase with the same #47 filter"
                    + " (etg-test-lab/offline/Gameplay/RealPlayBlackHoleInstance.cs:588-610), spawns the first hit with SpawnManager.SpawnProjectile +"
                    + " SetOwnerSafe + SendInDirection (same shape as #47 :744-760) at the same fixed positions/directions/"
                    + " cadence, and publishes both entry-by-entry scans. If both scans find nothing the tier is recorded as"
                    + " not-applicable and the fixture raises FAIL_HARNESS (harness classification, ticket stays open, no"
                    + " synthetic bullet is created or hand-fired); wrapper/runner are not changed.",
                "performanceLoad", meduziStoneEyesMotion
                    ? "Motion tier: no background load is requested or spawned"
                    : (meduziStoneEyesTierPApplicable
                        ? "Performance tier P: " + MeduziStoneEyesBackgroundTotal + " real background projectiles from "
                            + meduziStoneEyesBackgroundSourceKind + " plus the real stone-eye timeline"
                        : "Performance tier: no tier-P background resource; see backgroundFailure"),
                "backgroundBankAuditTotal", meduziStoneEyesBankAuditTotal,
                "backgroundBankAuditAccepted", meduziStoneEyesBankAuditAccepted,
                "backgroundBankAuditRejected", meduziStoneEyesBankAuditRejected,
                "backgroundBankAuditDropped", meduziStoneEyesBankAuditDropped,
                "backgroundBankAudit", meduziStoneEyesBankAudit,
                "backgroundEnemyDbScanned", meduziStoneEyesEnemyDbScanned,
                "backgroundEnemyDbTotal", meduziStoneEyesEnemyDbTotal,
                "backgroundEnemyDbDropped", meduziStoneEyesEnemyDbDropped,
                "backgroundEnemyDbUnreadablePrefabs", meduziStoneEyesEnemyDbUnreadablePrefabs,
                "backgroundScanComplete", meduziStoneEyesBackgroundScanComplete,
                "backgroundEnemyDbAudit", meduziStoneEyesEnemyDbAudit,
                "backgroundBulletsRequested", meduziStoneEyesBackgroundRequested,
                "backgroundGenerated", meduziStoneEyesBackgroundGenerated,
                "backgroundAttempted", meduziStoneEyesBackgroundAttempted,
                "backgroundEntry", meduziStoneEyesBackgroundEntry,
                "backgroundPrefab", meduziStoneEyesBackgroundPrefab,
                "backgroundSource", meduziStoneEyesBackgroundSource,
                "backgroundSpeed", meduziStoneEyesBackgroundSpeed,
                "backgroundAlivePeak", meduziStoneEyesBackgroundAlivePeak,
                "backgroundRows", backgroundRows,
                "invocations", invocationRows,
                "hostIds", new List<uint>(),
                "stoneWindows", stoneWindows,
                "waveCalls", waveCallRows,
                "writeRows", writeRowsOut,
                "hostAnimationRows", meduziStoneEyesAnimationRows,
                "replicas", replicaRows,
                "replicaFoundFrames", meduziStoneEyesReplicaFoundFrames,
                "replicaMissingFrames", meduziStoneEyesReplicaMissingFrames,
                "ghostRows", meduziStoneEyesGhostRows,
                "ghostFoundSamples", meduziStoneEyesGhostFoundSamples,
                "ghostStoneSamples", meduziStoneEyesGhostStoneSamples,
                "ghostMissingMaterial", meduziStoneEyesGhostMissingMaterial,
                "ghostSlotLabel", meduziStoneEyesGhostSlotLabel,
                "ghostStoneWindows", ghostStoneWindows,
                "playerTimerRows", meduziStoneEyesPlayerTimerRows,
                "playerTimerSamples", meduziStoneEyesPlayerTimerSamples,
                "meterReadable", meduziStoneEyesMeterReadable,
                "meterLastBits", meduziStoneEyesMeterLastBits,
                "meterFrames", meduziStoneEyesMeterFrames,
                "meterBit3Frames", meduziStoneEyesMeterBit3Frames,
                "inFireCaptures", meduziStoneEyesInFireCaptures,
                "inFireCaptureLandings", MeduziStoneEyesCaptureLandings(),
                "captureFailed", meduziStoneEyesCaptureFailed,
                "checks", meduziStoneEyesChecks,
                "unobserved", meduziStoneEyesUnobserved.Count > 0,
                "unobservedCount", meduziStoneEyesUnobserved.Count,
                "unobservedItems", meduziStoneEyesUnobserved,
                "uncovered", meduziStoneEyesUncovered,
                "uncoveredItems", meduziStoneEyesUncoveredItems,
                "frameDrops", projectileCaseFrameDrops,
                "frames", times.Count,
                "p50Ms", ProjectileCasePercentile(times, .5f),
                "p95Ms", ProjectileCasePercentile(times, .95f),
                "p99Ms", ProjectileCasePercentile(times, .99f),
                "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
                "framesOver50", over50, "framesOver100", over100,
                "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
                "arenaRequested", instanceArenaRequested,
                "arenaIdentityOk", instanceArenaIdentityOk,
                "arenaEntrance", instanceArenaEntrance,
                "arenaIdentity", instanceArenaIdentity,
                "arenaLayoutHash", instanceArenaLayoutHash,
                "arenaRoomIndex", instanceArenaRoomIndex,
                "arenaPrototypeIndex", instanceArenaPrototypeIndex,
                "fixtureHealth", InstanceFixtureHealth,
                "collisionAndDamageUnmodified", true,
                "nativeEffectsUnmodified", true,
                "boundary", "One complete original Meduzi stone-eyes invocation = one real Update()=RunContinuous,"
                    + " the behaviour's own PlayUntilFinished clip played by the engine's tk2dSpriteAnimator, the"
                    + " clip's own fire event frame running the original private handler, one real"
                    + " Exploder.DoDistortionWave, and the original ContinuousUpdate expanding the ring and writing"
                    + " PlayerController.CurrentStoneGunTimer for eligible players outside the 45-degree skip"
                    + " window. No wave is cropped, retimed, re-aimed or hidden; the two facing invocations use the"
                    + " same real player at a fixed distance because one authority process only holds its own real"
                    + " players (a teammate is a ghost plus proxy rigidbody), which is recorded as uncovered, not"
                    + " faked. The client evidence is the product's own replica pose/frames and the protocol-46"
                    + " flat colour; the client's own stone timer is published as observed (expected zero because"
                    + " the product has no receiver-side write path), never as a pass.");
            fsData data;
            fsResult result = new fsSerializer().TrySerialize(evidence, out data);
            if (result.Failed)
                throw new InvalidDataException("Meduzi stone eyes evidence serialization failed: " + result.FormattedMessages);
            File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
                fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
        }
        catch (Exception error) { Log("MEDUZI-STONE-EYES evidence write error=" + error); }
    }

    private int MeduziStoneEyesCaptureLandings()
    {
        int landed = 0;
        for (int i = 0; i < meduziStoneEyesInFireCaptures.Count; i++)
            if ((bool)meduziStoneEyesInFireCaptures[i]["landed"]) landed++;
        return landed;
    }
}
