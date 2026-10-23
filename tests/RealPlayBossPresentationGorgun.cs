// #84: the original Gorgun / Meduzi boss presentation across both peers -- the underwater crawl
// sub-state, the Stone Eyes attack's petrification and the petrified-death shatter -- observed from
// the native fixture arena (tests/RealPlayProjectileInstanceArena.cs) and published as one bounded
// receipt per peer. The ticket's own closing conditions are docs/current/boss-presentation-discovery-
// 20261016.md:88-95 (independent acceptance) and :528-556 (this boss's cell matrix); its test id is
// boss-presentation/gorgun-normal and is planned_not_implemented on HEAD.
//
// What is driven and what is only read:
//   * The actor is bound at runtime from the live EnemyDatabase by the component family the originals
//     dereference (GenericIntroDoer holding a MeduziIntroDoer, a boss HealthHaver, a
//     MeduziDeathController, a MeduziUnderwaterBehavior with its authored crawl animator and a
//     MeduziStoneEyesBehavior with its shoot point). No GUID is guessed; rejections are counted.
//   * The entrance is the original's own public GenericIntroDoer.TriggerSequence (the arena is an
//     ENTRANCE room without a native boss trigger zone, so the trigger is explicitly recorded as
//     explicit, exactly like the #81 Blobulord precedent).
//   * The underwater and stone-eyes behaviours are wired through the engine's own Init/Start pair and
//     pumped through their own SetDeltaTime/Upkeep/Update/ContinuousUpdate/EndContinuousUpdate calls,
//     the same order BehaviorSpeculator.Update uses (decompiled/BehaviorSpeculator.cs:591-635). This
//     driver never plays a clip, never writes a timer, never calls Exploder and never toggles a sprite.
//   * The death is the real HealthHaver.ApplyDamage -> Die -> OnPreDeath ->
//     MeduziDeathController.OnBossDeath chain (decompiled/MeduziDeathController.cs:7-34). The shatter
//     is the original's own OnRigidbodyCollision -> Shatter (decompiled/MeduziDeathController.cs:20-27,
//     :77-84) reached by a real player weapon projectile fired through the native input path
//     (forceAimPoint + forceFire*, decompiled/PlayerController.cs:8434-8491) -- nothing is hand-fired.
//   * Role B never runs the native intro/sequence: its numbers come only from the product's own
//     replica tables (enemyStates, bossChildren, ghostBodies, bossIntroSprites/PhaseSeen, meterLastBits).
//
// Boundaries kept: no src change, no prefab/asset mutation, no collision/damage/VFX removal, no
// synthetic bullet or child object. Observations the arena cannot reach are named in uncovered/
// unobserved instead of being inferred from a similar boss.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string BossPresentationGorgunInstanceId = "boss-presentation-gorgun-normal";
    private const string BossPresentationGorgunCaseId = "boss-presentation/gorgun-normal";
    private const int BossPresentationGorgunIssue = 84;
    // The product's own Meduzi identity (src/EtgMultiplayerBossChildren.cs:213 / MeduziCrawl.cs:15).
    private const string BossPresentationGorgunGuid = "c367f00240a64d5d9f3c26484dc35833";
    private const string BossPresentationGorgunCrawlPath = "$etgm-meduzi/crawl/";

    // Native numbers this ticket's matrix cites (decompiled/MeduziUnderwaterBehavior.cs:107-117,
    // :312-415; MeduziStoneEyesBehavior.cs:52-140; MeduziDeathController.cs:7-84;
    // MeduziIntroDoer.cs:17-52). They are the expected values, never written by this driver.
    private const float BossPresentationGorgunCrawlQuantize = 11.25f;
    private const float BossPresentationGorgunStoneDuration = 3f;
    private const float BossPresentationGorgunStoneFacingThreshold = 45f;
    private const float BossPresentationGorgunShadowOutStart = 2f;
    private const float BossPresentationGorgunShadowOutEnd = 2.75f;
    private const float BossPresentationGorgunShadowInStart = 3.33f;
    private const float BossPresentationGorgunShadowInEnd = 3.75f;
    private const float BossPresentationGorgunIntroSeconds = 4f;
    private const float BossPresentationGorgunAlphaTolerance = 0.08f;

    // Bounded observation caps. Every one is derived from the ticket's own worst case and every
    // overflow is counted and published as unobserved -- none is a silent skip.
    private const int BossPresentationGorgunShadowRowsCap = 512;
    private const int BossPresentationGorgunCrawlRowsCap = 512;
    private const int BossPresentationGorgunStoneRowsCap = 512;
    private const int BossPresentationGorgunWaveRowsCap = 64;
    private const int BossPresentationGorgunDeathRowsCap = 256;
    private const int BossPresentationGorgunReplicaRowsCap = 256;
    private const int BossPresentationGorgunChildRowsCap = 256;
    private const int BossPresentationGorgunGhostRowsCap = 256;
    private const int BossPresentationGorgunCheckRowsCap = 256;
    private const int BossPresentationGorgunFrameDeltaCap = 20000;
    private const int BossPresentationGorgunArenaTimeoutSeconds = 20;
    private const int BossPresentationGorgunIntroTimeoutSeconds = 30;
    private const int BossPresentationGorgunCrawlTimeoutSeconds = 30;
    private const int BossPresentationGorgunStoneTimeoutSeconds = 25;
    private const int BossPresentationGorgunDeathTimeoutSeconds = 25;
    private const int BossPresentationGorgunShatterTimeoutSeconds = 30;
    private const int BossPresentationGorgunReplicaDeadlineSeconds = 20;
    private const int BossPresentationGorgunCorpseDeadlineSeconds = 12;
    private const float BossPresentationGorgunPlayerStandoff = 9f;

    private bool BossPresentationGorgunMode
    {
        get { return string.Equals(projectileInstanceId, BossPresentationGorgunInstanceId, StringComparison.Ordinal); }
    }

    // ---------------------------------------------------------------- state
    private bool bossPresentationGorgunRunning, bossPresentationGorgunWriting;
    private bool bossPresentationGorgunHarnessFailed, bossPresentationGorgunProductFailed;
    private string bossPresentationGorgunStatus = "INCOMPLETE";
    private string bossPresentationGorgunProblem;

    private AIActor bossPresentationGorgunActor;
    private AIActor bossPresentationGorgunPrefab;
    private GenericIntroDoer bossPresentationGorgunGeneric;
    private MeduziIntroDoer bossPresentationGorgunSpecific;
    private MeduziDeathController bossPresentationGorgunDeath;
    private MeduziUnderwaterBehavior bossPresentationGorgunUnderwater;
    private MeduziStoneEyesBehavior bossPresentationGorgunStoneEyes;
    private RoomHandler bossPresentationGorgunRoom;
    private PlayerController bossPresentationGorgunPlayer;
    private tk2dBaseSprite bossPresentationGorgunShadow;
    private tk2dBaseSprite bossPresentationGorgunCrawlSprite;
    private tk2dSpriteAnimator bossPresentationGorgunCrawlAnimator;
    private GameObject bossPresentationGorgunCrawlObject;

    private string bossPresentationGorgunEnemyGuid, bossPresentationGorgunEnemyName, bossPresentationGorgunPrefabName;
    private string bossPresentationGorgunCardName = "-";
    private int bossPresentationGorgunBankScanned, bossPresentationGorgunBankMatches;
    private int bossPresentationGorgunRejectNoIntro, bossPresentationGorgunRejectNoSpecificDoer;
    private int bossPresentationGorgunRejectNoDeathController, bossPresentationGorgunRejectNoHealthHaver;
    private int bossPresentationGorgunRejectNoCrawl, bossPresentationGorgunRejectNoStoneEyes;
    private int bossPresentationGorgunRejectNotBoss, bossPresentationGorgunRejectDuplicate;
    private readonly List<string> bossPresentationGorgunScan = new List<string>();
    private float bossPresentationGorgunTriggerSeconds = -1f;
    private int bossPresentationGorgunTriggerFrame = -1;
    private bool bossPresentationGorgunTriggerExplicit;
    private int bossPresentationGorgunIntroBeginFrame = -1, bossPresentationGorgunIntroEndFrame = -1;
    private int bossPresentationGorgunSpawningFrame = -1;
    private float bossPresentationGorgunSpawningSeconds;
    private bool bossPresentationGorgunIntroCompleted, bossPresentationGorgunIsBossIntroSeen;
    private int bossPresentationGorgunIntroPhaseRowsDropped, bossPresentationGorgunIntroUnknownPhases;
    private int bossPresentationGorgunShadowRowsDropped;
    private bool bossPresentationGorgunShadowAlphaZeroed, bossPresentationGorgunShadowRampDownMonotonic;
    private bool bossPresentationGorgunShadowRampUpMonotonic, bossPresentationGorgunShadowAlphaRestored;
    private float bossPresentationGorgunShadowAlphaFirst = float.NaN, bossPresentationGorgunShadowAlphaLast = float.NaN;
    private float bossPresentationGorgunShadowAlphaMinimum = float.NaN, bossPresentationGorgunShadowAlphaMaximum = float.NaN;
    private readonly List<Dictionary<string, object>> bossPresentationGorgunPhases = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationGorgunShadowRows = new List<Dictionary<string, object>>();
    private readonly HashSet<int> bossPresentationGorgunSeenPhases = new HashSet<int>();
    private readonly Dictionary<int, int> bossPresentationGorgunPhaseFrames = new Dictionary<int, int>();
    private int bossPresentationGorgunLastPhase = -1;

    private bool bossPresentationGorgunCrawlStarted, bossPresentationGorgunCrawlContinuous;
    private bool bossPresentationGorgunCrawlFinished, bossPresentationGorgunCrawlEndCalled, bossPresentationGorgunCrawlEndRestored;
    private int bossPresentationGorgunCrawlStartFrame = -1, bossPresentationGorgunCrawlEndFrame = -1, bossPresentationGorgunCrawlRowsDropped;
    private int bossPresentationGorgunCrawlUpdates, bossPresentationGorgunCrawlContinuousFrames;
    private readonly HashSet<string> bossPresentationGorgunCrawlStatesSeen = new HashSet<string>();
    private readonly List<Dictionary<string, object>> bossPresentationGorgunCrawlTransitions = new List<Dictionary<string, object>>();
    private string bossPresentationGorgunCrawlLastState = "-";
    private string bossPresentationGorgunCrawlWiredError;
    private bool bossPresentationGorgunCrawlActiveSeen, bossPresentationGorgunCrawlBodyHiddenSeen;
    private bool bossPresentationGorgunCrawlTransparencySeen, bossPresentationGorgunCrawlVelSeen, bossPresentationGorgunCrawlQuantizeSeen;
    private int bossPresentationGorgunCrawlActiveFrames, bossPresentationGorgunCrawlQuantizeBad, bossPresentationGorgunCrawlVelocityBad;
    private int bossPresentationGorgunCrawlMaterialBad;
    private float bossPresentationGorgunCrawlMaterialYOffset = float.NaN;

    private bool bossPresentationGorgunStoneStarted, bossPresentationGorgunStoneContinuous, bossPresentationGorgunStoneFinished;
    private int bossPresentationGorgunStoneStartFrame = -1, bossPresentationGorgunStoneFireFrame = -1, bossPresentationGorgunStoneEndFrame = -1;
    private int bossPresentationGorgunStoneUpdates, bossPresentationGorgunStoneFiringFrames, bossPresentationGorgunStoneRowsDropped;
    private int bossPresentationGorgunStoneWaveCalls, bossPresentationGorgunStoneWaveRowsDropped;
    private int bossPresentationGorgunStonePlayerTimerFrames, bossPresentationGorgunStonePlayerTimerWrites;
    private float bossPresentationGorgunStonePlayerTimerPeak = -1f;
    private bool bossPresentationGorgunStoneAnimSeen, bossPresentationGorgunStoneWiredErrorSeen;
    private string bossPresentationGorgunStoneAnimClip = "-", bossPresentationGorgunStoneWiredError;
    private readonly List<Dictionary<string, object>> bossPresentationGorgunStoneRows = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationGorgunWaveRows = new List<Dictionary<string, object>>();
    private float bossPresentationGorgunWaveCenterX = float.NaN, bossPresentationGorgunWaveCenterY = float.NaN;
    private float bossPresentationGorgunWaveIntensity = float.NaN, bossPresentationGorgunWaveThickness = float.NaN;
    private float bossPresentationGorgunWaveMaxRadius = float.NaN, bossPresentationGorgunWaveDuration = float.NaN;
    private bool bossPresentationGorgunWaveParamsOk;
    private float bossPresentationGorgunPlayerFacingAway = float.NaN;

    private bool bossPresentationGorgunDeathStarted, bossPresentationGorgunDeathClipSeen, bossPresentationGorgunDeathViaHealthHaver;
    private int bossPresentationGorgunDeathFrame = -1, bossPresentationGorgunDeathRowsDropped, bossPresentationGorgunDeathRows;
    private int bossPresentationGorgunControllerDeathCalls, bossPresentationGorgunActorDestroyedFrame = -1;
    private int bossPresentationGorgunCorpseFrames, bossPresentationGorgunShatterFrame = -1, bossPresentationGorgunShatterRowsDropped;
    private bool bossPresentationGorgunStealthDeath, bossPresentationGorgunPersistsOnDeath, bossPresentationGorgunDeathAnimComplete;
    private bool bossPresentationGorgunShatterObserved, bossPresentationGorgunShatterRigidbodyDisabled, bossPresentationGorgunShatterBurstPlayed;
    private int bossPresentationGorgunShatterProjectilesFired;
    private readonly List<Dictionary<string, object>> bossPresentationGorgunDeathRowsList = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> bossPresentationGorgunShatterRows = new List<Dictionary<string, object>>();
    private string bossPresentationGorgunDeathClip = "-";
    private int bossPresentationGorgunDeathClipRows;

    private bool bossPresentationGorgunReplicaSeen, bossPresentationGorgunReplicaRemoved;
    private int bossPresentationGorgunReplicaFirstFrame = -1, bossPresentationGorgunReplicaLastFrame = -1;
    private int bossPresentationGorgunReplicaRowsDropped, bossPresentationGorgunReplicaSamples, bossPresentationGorgunReplicaOnScreen;
    private readonly HashSet<string> bossPresentationGorgunReplicaClips = new HashSet<string>();
    private readonly HashSet<int> bossPresentationGorgunReplicaClipIndices = new HashSet<int>();
    private bool bossPresentationGorgunReplicaDeathClipSeen, bossPresentationGorgunReplicaIntroRowsSeen;
    private readonly List<Dictionary<string, object>> bossPresentationGorgunReplicaRows = new List<Dictionary<string, object>>();

    private bool bossPresentationGorgunChildSeen;
    private int bossPresentationGorgunChildRowsDropped, bossPresentationGorgunChildSamples, bossPresentationGorgunChildPathRows;
    private int bossPresentationGorgunChildWindowStartFrame = -1, bossPresentationGorgunChildLastFrame = -1;
    private readonly HashSet<int> bossPresentationGorgunChildActors = new HashSet<int>();
    private readonly List<Dictionary<string, object>> bossPresentationGorgunChildRows = new List<Dictionary<string, object>>();

    private int bossPresentationGorgunGhostRowsDropped, bossPresentationGorgunGhostFoundSamples, bossPresentationGorgunGhostStoneFrames;
    private bool bossPresentationGorgunGhostMaterialSeen;
    private readonly List<Dictionary<string, object>> bossPresentationGorgunGhostRows = new List<Dictionary<string, object>>();
    private int bossPresentationGorgunMeterReads, bossPresentationGorgunMeterBit3Frames;
    private bool bossPresentationGorgunMeterReadable = true;

    private readonly List<Dictionary<string, object>> bossPresentationGorgunChecks = new List<Dictionary<string, object>>();
    private readonly List<string> bossPresentationGorgunUnobserved = new List<string>();
    private readonly List<string> bossPresentationGorgunUncovered = new List<string>();
    private readonly List<string> bossPresentationGorgunGroupsOrder = new List<string>();
    private readonly Dictionary<string, List<string>> bossPresentationGorgunGroups = new Dictionary<string, List<string>>();
    private int bossPresentationGorgunCheckRowsDropped;

    private readonly List<float> bossPresentationGorgunFrameDeltas = new List<float>();
    private int bossPresentationGorgunFrameDeltasDropped;

    private bool bossPresentationGorgunArenaRequested, bossPresentationGorgunArenaIdentityOk, bossPresentationGorgunArenaEntrance;
    private string bossPresentationGorgunArenaIdentity = "-", bossPresentationGorgunArenaProblem = "-";
    private int bossPresentationGorgunArenaRoomIndex = -1, bossPresentationGorgunArenaPrototypeIndex = -1;
    private string bossPresentationGorgunArenaLayoutHash = "-";

    // ---------------------------------------------------------------- harmony: the original wave call
    private void InstallBossPresentationGorgunDiagnostics(Harmony observation)
    {
        if (!BossPresentationGorgunMode) return;
        try
        {
            MethodInfo wave = AccessTools.Method(typeof(Exploder), "DoDistortionWave",
                new Type[] { typeof(Vector2), typeof(float), typeof(float), typeof(float), typeof(float) });
            if (wave == null)
            {
                bossPresentationGorgunStatus = "FAIL_HARNESS";
                bossPresentationGorgunProblem = "Exploder.DoDistortionWave(Vector2,float,float,float,float) is missing";
                Log("GORGUN presentation hook missing: " + bossPresentationGorgunProblem);
                return;
            }
            observation.Patch(wave, postfix: new HarmonyMethod(typeof(RealPlayProbe), "BossPresentationGorgunWavePostfix"));
            Log("GORGUN presentation wave hook installed");
        }
        catch (Exception error)
        {
            bossPresentationGorgunStatus = "FAIL_HARNESS";
            bossPresentationGorgunProblem = "wave hook installation threw: " + error;
            Log("GORGUN presentation hook failed: " + error);
        }
    }

    private static void BossPresentationGorgunWavePostfix(Vector2 center, float intensity, float thickness,
        float maxRadius, float duration)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.BossPresentationGorgunMode || !probe.bossPresentationGorgunRunning) return;
        probe.bossPresentationGorgunStoneWaveCalls++;
        probe.bossPresentationGorgunWaveCenterX = center.x;
        probe.bossPresentationGorgunWaveCenterY = center.y;
        probe.bossPresentationGorgunWaveIntensity = intensity;
        probe.bossPresentationGorgunWaveThickness = thickness;
        probe.bossPresentationGorgunWaveMaxRadius = maxRadius;
        probe.bossPresentationGorgunWaveDuration = duration;
        if (probe.bossPresentationGorgunWaveRows.Count < BossPresentationGorgunWaveRowsCap)
        {
            probe.bossPresentationGorgunWaveRows.Add(ChancebulonObject(
                "frame", Time.frameCount,
                "seconds", Time.realtimeSinceStartup - probe.bossPresentationGorgunSpawningSeconds,
                "centerX", center.x, "centerY", center.y,
                "intensity", intensity, "thickness", thickness,
                "maxRadius", maxRadius, "duration", duration,
                "shootPointX", probe.bossPresentationGorgunStoneEyes == null ? 0f : probe.BossPresentationGorgunShootPoint().x,
                "shootPointY", probe.bossPresentationGorgunStoneEyes == null ? 0f : probe.BossPresentationGorgunShootPoint().y));
        }
        else probe.bossPresentationGorgunStoneWaveRowsDropped++;
        probe.Log("GORGUN-PRESENTATION wave frame=" + Time.frameCount
            + " center=" + center.x.ToString("F2", CultureInfo.InvariantCulture) + ","
            + center.y.ToString("F2", CultureInfo.InvariantCulture)
            + " radius=" + maxRadius.ToString("F2", CultureInfo.InvariantCulture)
            + " duration=" + duration.ToString("F2", CultureInfo.InvariantCulture));
    }

    private Vector2 BossPresentationGorgunShootPoint()
    {
        if (bossPresentationGorgunStoneEyes == null || bossPresentationGorgunStoneEyes.shootPoint == null) return Vector2.zero;
        return bossPresentationGorgunStoneEyes.shootPoint.transform.position.XY();
    }

    // ---------------------------------------------------------------- discovery
    private bool DiscoverBossPresentationGorgun(out string problem)
    {
        problem = null;
        bossPresentationGorgunBankScanned = 0;
        bossPresentationGorgunBankMatches = 0;
        if (!EnemyDatabase.HasInstance)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        AIActor best = null;
        string bestName = null;
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            bossPresentationGorgunBankScanned++;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (prefab == null) continue;
            GenericIntroDoer generic = prefab.GetComponent<GenericIntroDoer>();
            MeduziIntroDoer specific = prefab.GetComponent<MeduziIntroDoer>();
            if (generic == null) { bossPresentationGorgunRejectNoIntro++; continue; }
            if (specific == null) { bossPresentationGorgunRejectNoSpecificDoer++; continue; }
            HealthHaver health = prefab.healthHaver;
            if (health == null) { bossPresentationGorgunRejectNoHealthHaver++; continue; }
            if (!health.IsBoss) { bossPresentationGorgunRejectNotBoss++; continue; }
            MeduziDeathController death = prefab.GetComponent<MeduziDeathController>();
            if (death == null) { bossPresentationGorgunRejectNoDeathController++; continue; }
            if (FindBossPresentationGorgunUnderwater(prefab) == null) { bossPresentationGorgunRejectNoCrawl++; continue; }
            if (FindBossPresentationGorgunStoneEyes(prefab) == null) { bossPresentationGorgunRejectNoStoneEyes++; continue; }
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
            if (bossPresentationGorgunScan.Count < 32)
                bossPresentationGorgunScan.Add("entry=" + entry.name + " prefab=" + prefab.name
                    + " guid=" + prefab.EnemyGuid + " generic=" + generic.GetType().Name
                    + " specific=" + specific.GetType().Name + " death=" + death.GetType().Name);
        }
        bossPresentationGorgunBankMatches = candidates.Count;
        if (candidates.Count > 0)
        {
            candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
                return String.CompareOrdinal(a.Key, b.Key);
            });
            for (int i = 1; i < candidates.Count; i++) bossPresentationGorgunRejectDuplicate++;
            best = candidates[0].Value;
            bestName = candidates[0].Key;
        }
        if (best == null)
        {
            problem = "No EnemyDatabase prefab carries the Meduzi component family (scanned="
                + bossPresentationGorgunBankScanned + ").";
            return false;
        }
        bossPresentationGorgunPrefab = best;
        bossPresentationGorgunEnemyName = best.name;
        bossPresentationGorgunPrefabName = best.name;
        bossPresentationGorgunEnemyGuid = best.EnemyGuid;
        if (!string.Equals(best.EnemyGuid, BossPresentationGorgunGuid, StringComparison.Ordinal))
        {
            problem = "The discovered Meduzi prefab GUID '" + best.EnemyGuid
                + "' differs from the product's own Meduzi GUID " + BossPresentationGorgunGuid + ".";
            return false;
        }
        return true;
    }

    private static MeduziUnderwaterBehavior FindBossPresentationGorgunUnderwater(AIActor actor)
    {
        if (actor == null || actor.behaviorSpeculator == null || actor.behaviorSpeculator.AttackBehaviors == null) return null;
        return FindBossPresentationGorgunBehavior<MeduziUnderwaterBehavior>(actor.behaviorSpeculator.AttackBehaviors);
    }

    private static MeduziStoneEyesBehavior FindBossPresentationGorgunStoneEyes(AIActor actor)
    {
        if (actor == null || actor.behaviorSpeculator == null || actor.behaviorSpeculator.AttackBehaviors == null) return null;
        return FindBossPresentationGorgunBehavior<MeduziStoneEyesBehavior>(actor.behaviorSpeculator.AttackBehaviors);
    }

    private static T FindBossPresentationGorgunBehavior<T>(List<AttackBehaviorBase> roots) where T : AttackBehaviorBase
    {
        T result = null;
        Stack<AttackBehaviorBase> pending = new Stack<AttackBehaviorBase>(roots);
        HashSet<AttackBehaviorBase> visited = new HashSet<AttackBehaviorBase>();
        while (pending.Count != 0)
        {
            AttackBehaviorBase behavior = pending.Pop();
            if (behavior == null || !visited.Add(behavior)) continue;
            if (visited.Count > 256) return null;
            T match = behavior as T;
            if (match != null)
            {
                if (result != null) return null; // ambiguous authoring: do not guess
                result = match;
            }
            IAttackBehaviorGroup group = behavior as IAttackBehaviorGroup;
            if (group != null)
            {
                if (group.Count < 0 || group.Count > 256) return null;
                for (int i = 0; i < group.Count; i++) pending.Push(group.GetAttackBehavior(i));
            }
        }
        return result;
    }

    // ---------------------------------------------------------------- staging helpers
    private string bossPresentationGorgunStage = "setup";
    private int bossPresentationGorgunStartedFrame = -1;
    private float bossPresentationGorgunStartedSeconds;
    private int bossPresentationGorgunShotPulses, bossPresentationGorgunAimFrames;
    private tk2dSpriteAnimator bossPresentationGorgunRootAnimator;
    private GameObject bossPresentationGorgunRoot;
    private SpeculativeRigidbody bossPresentationGorgunCorpseRigidbody;
    private tk2dBaseSprite bossPresentationGorgunCorpseSprite;
    private float bossPresentationGorgunCorpseX, bossPresentationGorgunCorpseY;
    private bool bossPresentationGorgunCorpsePosRead;

    private IEnumerator BossPresentationGorgunWaitUntil(string label, Func<bool> predicate, float seconds)
    {
        float deadline = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            bool done = false;
            try { done = predicate(); }
            catch (Exception error) { Log("GORGUN-WAIT " + label + " threw: " + error.Message); }
            if (done) yield break;
            yield return null;
        }
        Log("GORGUN-WAIT timeout label=" + label);
    }

    private void BossPresentationGorgunEnterStage(string stage)
    {
        bossPresentationGorgunStage = stage;
        Log("GORGUN-STAGE role=" + role + " stage=" + stage + " frame=" + Time.frameCount);
    }

    private bool BossPresentationGorgunReadIsBossIntro()
    {
        try { return GameManager.IsBossIntro; }
        catch (Exception) { return false; }
    }

    private int BossPresentationGorgunReadGenericPhase()
    {
        if (bossPresentationGorgunGeneric == null) return -1;
        try { return Convert.ToInt32(Member<object>(bossPresentationGorgunGeneric, "m_currentPhase"), CultureInfo.InvariantCulture); }
        catch (Exception) { return -1; }
    }

    private static string BossPresentationGorgunReadState(object behavior)
    {
        if (behavior == null) return "-";
        try
        {
            object state = Member<object>(behavior, "m_state");
            return state == null ? "-" : Convert.ToString(state, CultureInfo.InvariantCulture);
        }
        catch (Exception) { return "?"; }
    }

    private static string BossPresentationGorgunClip(tk2dSpriteAnimator animator)
    {
        if (animator == null) return "-";
        try
        {
            tk2dSpriteAnimationClip clip = animator.CurrentClip;
            return clip == null ? "-" : clip.name;
        }
        catch (Exception) { return "?"; }
    }

    private tk2dBaseSprite BossPresentationGorgunShadowSprite()
    {
        if (bossPresentationGorgunActor == null) return null;
        try
        {
            GameObject shadow = bossPresentationGorgunActor.ShadowObject;
            return shadow == null ? null : shadow.GetComponent<tk2dBaseSprite>();
        }
        catch (Exception) { return null; }
    }

    // ---------------------------------------------------------------- per-frame observer
    private void ObserveBossPresentationGorgunFrame()
    {
        if (!bossPresentationGorgunRunning) return;
        if (bossPresentationGorgunFrameDeltas.Count < BossPresentationGorgunFrameDeltaCap)
            bossPresentationGorgunFrameDeltas.Add(Time.unscaledDeltaTime);
        else bossPresentationGorgunFrameDeltasDropped++;
        try
        {
            if (role == "A") BossPresentationGorgunObserveAuthority();
            else BossPresentationGorgunObserveReplica();
        }
        catch (Exception error)
        {
            if (bossPresentationGorgunProblem == null) bossPresentationGorgunProblem = "frame observation threw: " + error;
        }
    }

    private void BossPresentationGorgunObserveAuthority()
    {
        if (bossPresentationGorgunStage == "intro") BossPresentationGorgunSampleIntro();
        else if (bossPresentationGorgunStage == "crawl") BossPresentationGorgunSampleCrawl();
        else if (bossPresentationGorgunStage == "stone") BossPresentationGorgunSampleStone();
        else if (bossPresentationGorgunStage == "death" || bossPresentationGorgunStage == "shatter") BossPresentationGorgunSampleDeath();
    }

    private void BossPresentationGorgunSampleIntro()
    {
        if (bossPresentationGorgunActor == null) return;
        if (bossPresentationGorgunShadow == null) bossPresentationGorgunShadow = BossPresentationGorgunShadowSprite();
        bool intro = BossPresentationGorgunReadIsBossIntro();
        if (intro) bossPresentationGorgunIsBossIntroSeen = true;
        int phase = BossPresentationGorgunReadGenericPhase();
        if (phase >= 0)
        {
            if (phase > 5) bossPresentationGorgunIntroUnknownPhases++;
            if (phase != bossPresentationGorgunLastPhase)
            {
                bossPresentationGorgunSeenPhases.Add(phase);
                if (bossPresentationGorgunPhases.Count < 32)
                    bossPresentationGorgunPhases.Add(ChancebulonObject("phase", phase, "frame", Time.frameCount,
                        "seconds", Time.realtimeSinceStartup - bossPresentationGorgunStartedSeconds));
                bossPresentationGorgunLastPhase = phase;
            }
            int frames;
            bossPresentationGorgunPhaseFrames.TryGetValue(phase, out frames);
            bossPresentationGorgunPhaseFrames[phase] = frames + 1;
        }
        if (bossPresentationGorgunShadow == null) return;
        if (bossPresentationGorgunShadowRows.Count >= BossPresentationGorgunShadowRowsCap) { bossPresentationGorgunShadowRowsDropped++; return; }
        float alpha = bossPresentationGorgunShadow.color.a;
        if (float.IsNaN(bossPresentationGorgunShadowAlphaFirst)) bossPresentationGorgunShadowAlphaFirst = alpha;
        bossPresentationGorgunShadowAlphaLast = alpha;
        if (float.IsNaN(bossPresentationGorgunShadowAlphaMinimum) || alpha < bossPresentationGorgunShadowAlphaMinimum) bossPresentationGorgunShadowAlphaMinimum = alpha;
        if (float.IsNaN(bossPresentationGorgunShadowAlphaMaximum) || alpha > bossPresentationGorgunShadowAlphaMaximum) bossPresentationGorgunShadowAlphaMaximum = alpha;
        bossPresentationGorgunShadowRows.Add(ChancebulonObject("frame", Time.frameCount,
            "seconds", Time.realtimeSinceStartup - bossPresentationGorgunStartedSeconds,
            "alpha", alpha, "phase", phase, "intro", intro));
    }

    private void BossPresentationGorgunSampleCrawl()
    {
        if (bossPresentationGorgunUnderwater == null || bossPresentationGorgunActor == null) return;
        string state = BossPresentationGorgunReadState(bossPresentationGorgunUnderwater);
        if (state != bossPresentationGorgunCrawlLastState)
        {
            bossPresentationGorgunCrawlStatesSeen.Add(state);
            if (bossPresentationGorgunCrawlTransitions.Count < BossPresentationGorgunCrawlRowsCap)
                bossPresentationGorgunCrawlTransitions.Add(ChancebulonObject("state", state, "frame", Time.frameCount,
                    "seconds", Time.realtimeSinceStartup - bossPresentationGorgunStartedSeconds,
                    "crawlActive", bossPresentationGorgunCrawlObject != null && bossPresentationGorgunCrawlObject.activeSelf,
                    "bodyHidden", !bossPresentationGorgunActor.sprite.renderer.enabled,
                    "isGone", bossPresentationGorgunActor.IsGone,
                    "collide", bossPresentationGorgunActor.specRigidbody != null && bossPresentationGorgunActor.specRigidbody.CollideWithOthers,
                    "overrideMaterial", bossPresentationGorgunActor.sprite.usesOverrideMaterial));
            else bossPresentationGorgunCrawlRowsDropped++;
            bossPresentationGorgunCrawlLastState = state;
        }
        if (bossPresentationGorgunCrawlObject == null) return;
        if (bossPresentationGorgunCrawlObject.activeSelf)
        {
            bossPresentationGorgunCrawlActiveFrames++;
            bossPresentationGorgunCrawlActiveSeen = true;
            if (!bossPresentationGorgunActor.sprite.renderer.enabled) bossPresentationGorgunCrawlBodyHiddenSeen = true;
            if (bossPresentationGorgunActor.sprite.usesOverrideMaterial) bossPresentationGorgunCrawlTransparencySeen = true;
            try
            {
                float rotation = bossPresentationGorgunCrawlObject.transform.eulerAngles.z;
                float quantized = Mathf.Repeat(Mathf.Round(rotation / BossPresentationGorgunCrawlQuantize) * BossPresentationGorgunCrawlQuantize, 360f);
                if (Mathf.Abs(Mathf.DeltaAngle(rotation, quantized)) > .05f) bossPresentationGorgunCrawlQuantizeBad++;
                else bossPresentationGorgunCrawlQuantizeSeen = true;
            }
            catch (Exception) { }
            try
            {
                Renderer renderer = bossPresentationGorgunCrawlAnimator == null ? null : bossPresentationGorgunCrawlAnimator.renderer;
                Material material = renderer == null ? null : renderer.sharedMaterial;
                if (material != null && material.HasProperty("_ReflectionYOffset"))
                {
                    float offset = material.GetFloat("_ReflectionYOffset");
                    bossPresentationGorgunCrawlMaterialYOffset = offset;
                    if (Mathf.Abs(offset - 1000f) > .5f) bossPresentationGorgunCrawlMaterialBad++;
                }
            }
            catch (Exception) { }
            try
            {
                float speed = bossPresentationGorgunActor.BehaviorVelocity.magnitude;
                if (Mathf.Abs(speed - bossPresentationGorgunUnderwater.crawlSpeed) > .75f) bossPresentationGorgunCrawlVelocityBad++;
                else if (speed > 0f) bossPresentationGorgunCrawlVelSeen = true;
            }
            catch (Exception) { }
        }
    }

    private void BossPresentationGorgunSampleStone()
    {
        if (bossPresentationGorgunStoneEyes == null) return;
        string state = BossPresentationGorgunReadState(bossPresentationGorgunStoneEyes);
        if (state == "Firing") bossPresentationGorgunStoneFiringFrames++;
        if (state != "-" && state != "?" && state != "Idle")
        {
            if (bossPresentationGorgunStoneRows.Count < BossPresentationGorgunStoneRowsCap)
            {
                string clip = BossPresentationGorgunClip(bossPresentationGorgunActor == null || bossPresentationGorgunActor.aiAnimator == null ? null : bossPresentationGorgunActor.aiAnimator.spriteAnimator);
                if (clip != "-" && clip != "?") { bossPresentationGorgunStoneAnimSeen = true; bossPresentationGorgunStoneAnimClip = clip; }
                bossPresentationGorgunStoneRows.Add(ChancebulonObject("state", state, "frame", Time.frameCount, "clip", clip));
            }
            else bossPresentationGorgunStoneRowsDropped++;
        }
        if (bossPresentationGorgunPlayer == null) return;
        try
        {
            float timer = bossPresentationGorgunPlayer.CurrentStoneGunTimer;
            if (timer > 0f)
            {
                bossPresentationGorgunStonePlayerTimerFrames++;
                bossPresentationGorgunStonePlayerTimerWrites++;
                if (timer > bossPresentationGorgunStonePlayerTimerPeak) bossPresentationGorgunStonePlayerTimerPeak = timer;
            }
        }
        catch (Exception) { }
    }

    private void BossPresentationGorgunSampleDeath()
    {
        if (bossPresentationGorgunHealth != null)
        {
            try
            {
                if (bossPresentationGorgunActor != null) bossPresentationGorgunStealthDeath = bossPresentationGorgunActor.StealthDeath;
                bossPresentationGorgunPersistsOnDeath = bossPresentationGorgunHealth.persistsOnDeath;
                bossPresentationGorgunDeathAnimComplete = bossPresentationGorgunHealth.IsDead;
            }
            catch (Exception) { }
        }
        if (bossPresentationGorgunActor == null && bossPresentationGorgunActorDestroyedFrame < 0)
            bossPresentationGorgunActorDestroyedFrame = Time.frameCount;
        if (bossPresentationGorgunDeathRows < BossPresentationGorgunDeathRowsCap)
        {
            bossPresentationGorgunDeathRows++;
            string clip = BossPresentationGorgunClip(bossPresentationGorgunRootAnimator);
            if (clip == "death") bossPresentationGorgunDeathClipSeen = true;
            if (clip == "burst") bossPresentationGorgunShatterBurstPlayed = true;
            if (bossPresentationGorgunDeathRowsList.Count < BossPresentationGorgunDeathRowsCap)
                bossPresentationGorgunDeathRowsList.Add(ChancebulonObject("frame", Time.frameCount, "clip", clip,
                    "actorNull", bossPresentationGorgunActor == null, "rootNull", bossPresentationGorgunRoot == null,
                    "corpseFrames", bossPresentationGorgunCorpseFrames));
            else bossPresentationGorgunDeathRowsDropped++;
        }
        if (bossPresentationGorgunRoot != null && bossPresentationGorgunActor == null) bossPresentationGorgunCorpseFrames++;
        if (bossPresentationGorgunCorpseRigidbody != null && !bossPresentationGorgunCorpseRigidbody.enabled)
            bossPresentationGorgunShatterRigidbodyDisabled = true;
    }

    private void BossPresentationGorgunObserveReplica()
    {
        if (Time.frameCount % 2 != 0) return;
        BossPresentationGorgunSampleReplica();
        BossPresentationGorgunSampleChildren();
        BossPresentationGorgunSampleGhost();
        BossPresentationGorgunSampleMeter();
    }

    private void BossPresentationGorgunSampleReplica()
    {
        IDictionary states;
        try { states = Field<IDictionary>("enemyStates"); }
        catch (Exception) { return; }
        if (states == null) return;
        object foundState = null;
        AIActor found = null;
        foreach (DictionaryEntry entry in states)
        {
            if (entry.Value == null) continue;
            AIActor actor;
            try { actor = Member<AIActor>(entry.Value, "actor"); }
            catch (Exception) { continue; }
            if (actor == null) continue;
            bool guid = !string.IsNullOrEmpty(bossPresentationGorgunEnemyGuid) && actor.EnemyGuid == bossPresentationGorgunEnemyGuid;
            bool name = !guid && !string.IsNullOrEmpty(bossPresentationGorgunEnemyName) && actor.name != null
                && actor.name.IndexOf(bossPresentationGorgunEnemyName, StringComparison.Ordinal) >= 0;
            if (!guid && !name) continue;
            found = actor;
            foundState = entry.Value;
            break;
        }
        bossPresentationGorgunReplicaSamples++;
        if (found == null)
        {
            if (bossPresentationGorgunReplicaSeen && BossPresentationGorgunStageIndex(bossPresentationGorgunStage) >= BossPresentationGorgunStageIndex("death"))
                bossPresentationGorgunReplicaRemoved = true;
            return;
        }
        bossPresentationGorgunReplicaSeen = true;
        if (bossPresentationGorgunReplicaFirstFrame < 0) bossPresentationGorgunReplicaFirstFrame = Time.frameCount;
        bossPresentationGorgunReplicaLastFrame = Time.frameCount;
        byte clipIndex = 0, frameIndex = 0;
        bool gone = false;
        try { clipIndex = Convert.ToByte(Member<object>(foundState, "clipIndex"), CultureInfo.InvariantCulture); } catch (Exception) { }
        try { frameIndex = Convert.ToByte(Member<object>(foundState, "frameIndex"), CultureInfo.InvariantCulture); } catch (Exception) { }
        try { gone = Member<bool>(foundState, "gone"); } catch (Exception) { }
        string clipName = "-";
        try
        {
            tk2dSpriteAnimator animator = found.aiAnimator == null ? null : found.aiAnimator.spriteAnimator;
            if (animator != null && animator.Library != null && animator.Library.clips != null
                && clipIndex < animator.Library.clips.Length && animator.Library.clips[clipIndex] != null)
                clipName = animator.Library.clips[clipIndex].name;
        }
        catch (Exception) { }
        if (clipName != "-")
        {
            bossPresentationGorgunReplicaClips.Add(clipName);
            bossPresentationGorgunReplicaClipIndices.Add(clipIndex);
            if (clipName == "death") bossPresentationGorgunReplicaDeathClipSeen = true;
        }
        if (found.sprite != null && found.sprite.renderer != null && found.sprite.renderer.enabled) bossPresentationGorgunReplicaOnScreen++;
        if (bossPresentationGorgunReplicaRows.Count < BossPresentationGorgunReplicaRowsCap)
            bossPresentationGorgunReplicaRows.Add(ChancebulonObject("frame", Time.frameCount, "clipIndex", clipIndex,
                "frameIndex", frameIndex, "clip", clipName, "gone", gone,
                "renderer", found.sprite != null && found.sprite.renderer != null && found.sprite.renderer.enabled,
                "x", found.transform.position.x, "y", found.transform.position.y));
        else bossPresentationGorgunReplicaRowsDropped++;
    }

    private static int BossPresentationGorgunStageIndex(string stage)
    {
        if (stage == "setup") return 0;
        if (stage == "intro") return 1;
        if (stage == "crawl") return 2;
        if (stage == "stone") return 3;
        if (stage == "death") return 4;
        if (stage == "shatter") return 5;
        return 6;
    }

    private void BossPresentationGorgunSampleChildren()
    {
        IDictionary children;
        try { children = Field<IDictionary>("bossChildren"); }
        catch (Exception) { return; }
        if (children == null) return;
        foreach (DictionaryEntry entry in children)
        {
            object value = entry.Value;
            if (value == null) continue;
            AIActor actor;
            try { actor = Member<AIActor>(value, "actor"); }
            catch (Exception) { continue; }
            if (actor == null) continue;
            if (!string.IsNullOrEmpty(bossPresentationGorgunEnemyGuid) && actor.EnemyGuid != bossPresentationGorgunEnemyGuid) continue;
            IDictionary parts;
            try { parts = Member<object>(value, "parts") as IDictionary; }
            catch (Exception) { parts = null; }
            if (parts == null) continue;
            foreach (DictionaryEntry partEntry in parts)
            {
                object view = partEntry.Value;
                if (view == null) continue;
                string path;
                try { path = Member<string>(view, "path"); }
                catch (Exception) { continue; }
                if (string.IsNullOrEmpty(path)) continue;
                bossPresentationGorgunChildSamples++;
                if (!string.Equals(path, BossPresentationGorgunCrawlPath, StringComparison.Ordinal)) continue;
                bossPresentationGorgunChildSeen = true;
                bossPresentationGorgunChildPathRows++;
                bossPresentationGorgunChildLastFrame = Time.frameCount;
                if (bossPresentationGorgunChildRows.Count >= BossPresentationGorgunChildRowsCap) { bossPresentationGorgunChildRowsDropped++; continue; }
                tk2dBaseSprite sprite = null;
                try { sprite = Member<tk2dBaseSprite>(view, "sprite"); } catch (Exception) { }
                bossPresentationGorgunChildRows.Add(ChancebulonObject("frame", Time.frameCount, "path", path,
                    "sprite", sprite == null ? "-" : sprite.name,
                    "visible", sprite != null && sprite.renderer != null && sprite.renderer.enabled
                        && sprite.gameObject != null && sprite.gameObject.activeInHierarchy,
                    "x", sprite == null ? 0f : sprite.transform.position.x,
                    "y", sprite == null ? 0f : sprite.transform.position.y));
            }
        }
    }

    private void BossPresentationGorgunSampleGhost()
    {
        IDictionary bodies;
        try { bodies = Field<IDictionary>("ghostBodies"); }
        catch (Exception) { return; }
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
        if (chosen == null) return;
        tk2dBaseSprite sprite;
        try { sprite = Member<tk2dBaseSprite>(chosen, "sprite"); }
        catch (Exception) { return; }
        if (sprite == null) return;
        Material material = sprite.renderer == null ? null : sprite.renderer.material;
        if (material == null || !material.HasProperty("_FlatColor")) { bossPresentationGorgunGhostMaterialSeen = false; return; }
        bossPresentationGorgunGhostMaterialSeen = true;
        Color flat = material.GetColor("_FlatColor");
        bool stone = Mathf.Abs(flat.r - .4f) < .05f && Mathf.Abs(flat.g - .4f) < .05f
            && Mathf.Abs(flat.b - .33f) < .05f && flat.a > .5f;
        bossPresentationGorgunGhostFoundSamples++;
        if (stone) bossPresentationGorgunGhostStoneFrames++;
        if (bossPresentationGorgunGhostRows.Count < BossPresentationGorgunGhostRowsCap)
            bossPresentationGorgunGhostRows.Add(ChancebulonObject("frame", Time.frameCount, "slot", chosenKey,
                "stone", stone, "r", flat.r, "g", flat.g, "b", flat.b, "a", flat.a));
        else bossPresentationGorgunGhostRowsDropped++;
    }

    private void BossPresentationGorgunSampleMeter()
    {
        if (!bossPresentationGorgunMeterReadable) return;
        if (Time.frameCount % 10 != 0) return;
        try
        {
            byte bits = Field<byte>("meterLastBits");
            bossPresentationGorgunMeterReads++;
            if ((bits & 8) != 0) bossPresentationGorgunMeterBit3Frames++;
            if (role == "B" && bossPresentationGorgunPlayer != null && bossPresentationGorgunPlayer.CurrentStoneGunTimer > 0f)
            {
                bossPresentationGorgunClientOwnStoneFrames++;
                bossPresentationGorgunClientOwnPlayerStone = true;
            }
        }
        catch (Exception) { bossPresentationGorgunMeterReadable = false; }
    }

    // ---------------------------------------------------------------- the engine's own pump
    private void BossPresentationGorgunPumpUnderwater()
    {
        if (bossPresentationGorgunUnderwater == null) return;
        try
        {
            bossPresentationGorgunUnderwater.SetDeltaTime(Time.deltaTime);
            bossPresentationGorgunUnderwater.Upkeep();
            if (bossPresentationGorgunCrawlContinuous)
            {
                ContinuousBehaviorResult result = bossPresentationGorgunUnderwater.ContinuousUpdate();
                bossPresentationGorgunCrawlContinuousFrames++;
                if (result == ContinuousBehaviorResult.Finished && !bossPresentationGorgunCrawlFinished)
                {
                    bossPresentationGorgunCrawlFinished = true;
                    bossPresentationGorgunCrawlContinuous = false;
                    bossPresentationGorgunCrawlEndFrame = Time.frameCount;
                    try
                    {
                        bossPresentationGorgunUnderwater.EndContinuousUpdate();
                        bossPresentationGorgunCrawlEndCalled = true;
                        bossPresentationGorgunCrawlEndRestored = bossPresentationGorgunActor != null
                            && bossPresentationGorgunActor.specRigidbody != null
                            && bossPresentationGorgunActor.specRigidbody.CollideWithOthers
                            && !bossPresentationGorgunActor.IsGone
                            && bossPresentationGorgunCrawlObject != null && !bossPresentationGorgunCrawlObject.activeSelf;
                    }
                    catch (Exception error) { bossPresentationGorgunProblem = "underwater EndContinuousUpdate threw: " + error; }
                    Log("GORGUN-CRAWL finished frame=" + bossPresentationGorgunCrawlEndFrame + " restored=" + bossPresentationGorgunCrawlEndRestored);
                }
            }
            else if (!bossPresentationGorgunCrawlFinished && bossPresentationGorgunUnderwater.IsReady())
            {
                BehaviorResult result = bossPresentationGorgunUnderwater.Update();
                bossPresentationGorgunCrawlUpdates++;
                if (result == BehaviorResult.RunContinuous)
                {
                    bossPresentationGorgunCrawlContinuous = true;
                    bossPresentationGorgunCrawlStarted = true;
                    bossPresentationGorgunCrawlStartFrame = Time.frameCount;
                    Log("GORGUN-CRAWL Update()=RunContinuous frame=" + Time.frameCount);
                }
                else bossPresentationGorgunProblem = "underwater Update() returned " + result;
            }
        }
        catch (Exception error) { bossPresentationGorgunProblem = "underwater pump threw: " + error; }
    }

    private void BossPresentationGorgunPumpStoneEyes()
    {
        if (bossPresentationGorgunStoneEyes == null) return;
        try
        {
            bossPresentationGorgunStoneEyes.SetDeltaTime(Time.deltaTime);
            bossPresentationGorgunStoneEyes.Upkeep();
            if (bossPresentationGorgunStoneContinuous)
            {
                ContinuousBehaviorResult result = bossPresentationGorgunStoneEyes.ContinuousUpdate();
                if (result == ContinuousBehaviorResult.Finished && !bossPresentationGorgunStoneFinished)
                {
                    bossPresentationGorgunStoneFinished = true;
                    bossPresentationGorgunStoneContinuous = false;
                    bossPresentationGorgunStoneEndFrame = Time.frameCount;
                    try { bossPresentationGorgunStoneEyes.EndContinuousUpdate(); }
                    catch (Exception error) { bossPresentationGorgunProblem = "stone-eyes EndContinuousUpdate threw: " + error; }
                    Log("GORGUN-STONE finished frame=" + bossPresentationGorgunStoneEndFrame + " waves=" + bossPresentationGorgunStoneWaveCalls);
                }
            }
            else if (!bossPresentationGorgunStoneFinished && bossPresentationGorgunStoneEyes.IsReady())
            {
                BehaviorResult result = bossPresentationGorgunStoneEyes.Update();
                bossPresentationGorgunStoneUpdates++;
                if (result == BehaviorResult.RunContinuous)
                {
                    bossPresentationGorgunStoneContinuous = true;
                    bossPresentationGorgunStoneStarted = true;
                    bossPresentationGorgunStoneStartFrame = Time.frameCount;
                    Log("GORGUN-STONE Update()=RunContinuous frame=" + Time.frameCount);
                }
                else bossPresentationGorgunProblem = "stone-eyes Update() returned " + result;
            }
            if (bossPresentationGorgunStoneContinuous && bossPresentationGorgunStoneFireFrame < 0
                && bossPresentationGorgunStoneWaveCalls > 0) bossPresentationGorgunStoneFireFrame = Time.frameCount;
        }
        catch (Exception error) { bossPresentationGorgunProblem = "stone-eyes pump threw: " + error; }
    }

    // ---------------------------------------------------------------- the real fire drive (shatter)
    private void BossPresentationGorgunAimCorpse()
    {
        if (bossPresentationGorgunPlayer == null) return;
        try
        {
            if (!bossPresentationGorgunCorpsePosRead && bossPresentationGorgunCorpseSprite != null)
            {
                bossPresentationGorgunCorpseX = bossPresentationGorgunCorpseSprite.transform.position.x;
                bossPresentationGorgunCorpseY = bossPresentationGorgunCorpseSprite.transform.position.y;
                bossPresentationGorgunCorpsePosRead = true;
            }
            bossPresentationGorgunPlayer.forceAimPoint = new Vector2(bossPresentationGorgunCorpseX, bossPresentationGorgunCorpseY);
            bossPresentationGorgunAimFrames++;
        }
        catch (Exception) { }
    }

    private void BossPresentationGorgunFirePulse(bool down, bool held, bool up)
    {
        if (bossPresentationGorgunPlayer == null) return;
        try
        {
            bossPresentationGorgunPlayer.forceFire = held;
            bossPresentationGorgunPlayer.forceFireDown = down;
            bossPresentationGorgunPlayer.forceFireUp = up;
            if (down) bossPresentationGorgunShotPulses++;
        }
        catch (Exception) { }
    }

    private void BossPresentationGorgunStopFire()
    {
        if (bossPresentationGorgunPlayer == null) return;
        try
        {
            bossPresentationGorgunPlayer.forceFire = false;
            bossPresentationGorgunPlayer.forceFireDown = false;
            bossPresentationGorgunPlayer.forceFireUp = false;
            bossPresentationGorgunPlayer.forceAimPoint = null;
        }
        catch (Exception) { }
    }

    // ---------------------------------------------------------------- setup facts and checks
    private bool bossPresentationGorgunHasGeneric, bossPresentationGorgunHasSpecific, bossPresentationGorgunHasDeath;
    private bool bossPresentationGorgunHasUnderwater, bossPresentationGorgunHasStone, bossPresentationGorgunHasCrawlObject;
    private bool bossPresentationGorgunActorSpawned;
    private HealthHaver bossPresentationGorgunHealth;
    private int bossPresentationGorgunClientOwnStoneFrames;
    private bool bossPresentationGorgunClientOwnPlayerStone;

    private void BossPresentationGorgunCheck(string group, bool passed, string name, string observed)
    {
        if (bossPresentationGorgunChecks.Count >= BossPresentationGorgunCheckRowsCap)
        {
            bossPresentationGorgunCheckRowsDropped++;
            return;
        }
        bossPresentationGorgunChecks.Add(ChancebulonObject("group", group, "name", name, "passed", passed, "observed", observed));
        List<string> list;
        if (!bossPresentationGorgunGroups.TryGetValue(group, out list))
        {
            list = new List<string>();
            bossPresentationGorgunGroups[group] = list;
            bossPresentationGorgunGroupsOrder.Add(group);
        }
        list.Add(name);
        if (!passed)
        {
            bossPresentationGorgunProductFailed = true;
            if (bossPresentationGorgunStatus == "INCOMPLETE") bossPresentationGorgunStatus = "FAIL_PRODUCT";
        }
        Log("GORGUN-CHECK role=" + role + " group=" + group + " passed=" + passed + " name=" + name);
    }

    private void BossPresentationGorgunUnobserved(string group, string name, string why)
    {
        bossPresentationGorgunUnobserved.Add(group + ": " + name + " -- " + why);
        Log("GORGUN-UNOBSERVED role=" + role + " " + name + " (" + why + ")");
    }

    private void BossPresentationGorgunUncoveredItem(string name, string why)
    {
        bossPresentationGorgunUncovered.Add(name + " -- " + why);
        Log("GORGUN-UNCOVERED " + name + " (" + why + ")");
    }

    private bool BossPresentationGorgunWireBehaviors(out string problem)
    {
        problem = null;
        try
        {
            if (bossPresentationGorgunUnderwater != null)
            {
                bossPresentationGorgunUnderwater.Init(bossPresentationGorgunActor.gameObject, bossPresentationGorgunActor,
                    bossPresentationGorgunActor.aiShooter);
                bossPresentationGorgunUnderwater.Start();
            }
            if (bossPresentationGorgunStoneEyes != null)
            {
                bossPresentationGorgunStoneEyes.Init(bossPresentationGorgunActor.gameObject, bossPresentationGorgunActor,
                    bossPresentationGorgunActor.aiShooter);
                bossPresentationGorgunStoneEyes.Start();
            }
        }
        catch (Exception error)
        {
            problem = "the original behaviours' own Init/Start threw: " + error;
            return false;
        }
        Log("GORGUN-WIRE role=" + role + " underwater=" + (bossPresentationGorgunUnderwater != null)
            + " stoneEyes=" + (bossPresentationGorgunStoneEyes != null));
        return true;
    }

    private IEnumerator BossPresentationGorgunChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the Gorgun presentation entry");
            yield break;
        }
        string problem = null;
        try
        {
            projectileInstanceIssue = BossPresentationGorgunIssue;
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "Gorgun fixture arena is not established: " + problem);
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
            bossPresentationGorgunPlayer = player;
            bossPresentationGorgunRoom = room;
            bossPresentationGorgunRunning = true;
            bossPresentationGorgunStartedFrame = Time.frameCount;
            bossPresentationGorgunStartedSeconds = Time.realtimeSinceStartup;
            Vector2 center = room.area.UnitCenter;
            Vector2 bossPoint = center + new Vector2(0f, 2f);
            Vector2 playerPoint = center + new Vector2(role == "A" ? 7f : -7f, -6f);
            player.WarpToPoint(playerPoint, false, true);
            if (!DiscoverBossPresentationGorgun(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem + " scanned=" + bossPresentationGorgunBankScanned);
                bossPresentationGorgunHarnessFailed = true;
                WriteBossPresentationGorgunEvidence();
                yield break;
            }
            bossPresentationGorgunHasGeneric = true;
            if (role == "A")
            {
                bossPresentationGorgunActor = AIActor.Spawn(bossPresentationGorgunPrefab, bossPoint, room,
                    false, AIActor.AwakenAnimationType.Default, false);
                if (bossPresentationGorgunActor == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the matched original Meduzi actor could not be spawned");
                    bossPresentationGorgunHarnessFailed = true;
                    WriteBossPresentationGorgunEvidence();
                    yield break;
                }
                bossPresentationGorgunActorSpawned = true;
                bossPresentationGorgunSpawningFrame = Time.frameCount;
                bossPresentationGorgunSpawningSeconds = Time.realtimeSinceStartup;
                if (bossPresentationGorgunActor.behaviorSpeculator != null) bossPresentationGorgunActor.behaviorSpeculator.enabled = false;
                bossPresentationGorgunActor.PlayerTarget = player;
                bossPresentationGorgunGeneric = bossPresentationGorgunActor.GetComponent<GenericIntroDoer>();
                bossPresentationGorgunSpecific = bossPresentationGorgunActor.GetComponent<MeduziIntroDoer>();
                bossPresentationGorgunDeath = bossPresentationGorgunActor.GetComponent<MeduziDeathController>();
                bossPresentationGorgunHasSpecific = bossPresentationGorgunSpecific != null;
                bossPresentationGorgunHasDeath = bossPresentationGorgunDeath != null;
                bossPresentationGorgunUnderwater = FindBossPresentationGorgunUnderwater(bossPresentationGorgunActor);
                bossPresentationGorgunStoneEyes = FindBossPresentationGorgunStoneEyes(bossPresentationGorgunActor);
                bossPresentationGorgunHasUnderwater = bossPresentationGorgunUnderwater != null;
                bossPresentationGorgunHasStone = bossPresentationGorgunStoneEyes != null;
                if (bossPresentationGorgunUnderwater != null)
                {
                    bossPresentationGorgunCrawlObject = bossPresentationGorgunUnderwater.crawlSprite;
                    bossPresentationGorgunCrawlAnimator = bossPresentationGorgunUnderwater.crawlAnimator;
                }
                bossPresentationGorgunHasCrawlObject = bossPresentationGorgunCrawlObject != null;
                bossPresentationGorgunHealth = bossPresentationGorgunActor.healthHaver;
                bossPresentationGorgunRoot = bossPresentationGorgunActor.gameObject;
                bossPresentationGorgunRootAnimator = bossPresentationGorgunActor.spriteAnimator;
                bossPresentationGorgunCorpseRigidbody = bossPresentationGorgunActor.specRigidbody;
                bossPresentationGorgunCorpseSprite = bossPresentationGorgunActor.sprite;
                if (!BossPresentationGorgunWireBehaviors(out problem))
                {
                    InstanceFatal(false, "FAIL_HARNESS", problem);
                    bossPresentationGorgunHarnessFailed = true;
                    WriteBossPresentationGorgunEvidence();
                    yield break;
                }
                yield return BossPresentationGorgunWaitUntil("authority-actor-registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == bossPresentationGorgunActor) return true;
                    return false;
                }, 10f);
            }
            else
            {
                bossPresentationGorgunHasSpecific = true;
                bossPresentationGorgunHasDeath = true;
                bossPresentationGorgunHasUnderwater = true;
                bossPresentationGorgunHasStone = true;
                bossPresentationGorgunHasCrawlObject = true;
            }
            yield return Barrier("gorgun-ready");
            BossPresentationGorgunEnterStage("intro");
            if (role == "A")
            {
                if (bossPresentationGorgunGeneric == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the spawned actor lost its GenericIntroDoer before the trigger");
                    bossPresentationGorgunHarnessFailed = true;
                    WriteBossPresentationGorgunEvidence();
                    yield break;
                }
                bossPresentationGorgunTriggerExplicit = true;
                bossPresentationGorgunTriggerFrame = Time.frameCount;
                bossPresentationGorgunTriggerSeconds = Time.realtimeSinceStartup - bossPresentationGorgunSpawningSeconds;
                bossPresentationGorgunIntroBeginFrame = Time.frameCount;
                bossPresentationGorgunGeneric.TriggerSequence(player);
                Log("GORGUN-INTRO explicit TriggerSequence frame=" + bossPresentationGorgunTriggerFrame);
                yield return BossPresentationGorgunWaitUntil("intro-complete", delegate {
                    return BossPresentationGorgunReadGenericPhase() >= 5 && !BossPresentationGorgunReadIsBossIntro();
                }, BossPresentationGorgunIntroTimeoutSeconds);
                bossPresentationGorgunIntroEndFrame = Time.frameCount;
                bossPresentationGorgunIntroCompleted = BossPresentationGorgunReadGenericPhase() >= 5;
            }
            yield return Barrier("gorgun-intro-done");
            BossPresentationGorgunEnterStage("crawl");
            if (role == "A")
            {
                float deadline = Time.realtimeSinceStartup + BossPresentationGorgunCrawlTimeoutSeconds;
                while (!bossPresentationGorgunCrawlFinished && Time.realtimeSinceStartup < deadline)
                {
                    BossPresentationGorgunPumpUnderwater();
                    yield return null;
                }
                if (!bossPresentationGorgunCrawlFinished && bossPresentationGorgunProblem == null)
                    bossPresentationGorgunProblem = "the original underwater behaviour never returned Finished";
            }
            yield return Barrier("gorgun-crawl-done");
            BossPresentationGorgunEnterStage("stone");
            if (role == "A")
            {
                if (bossPresentationGorgunStoneEyes != null && bossPresentationGorgunPlayer != null)
                {
                    Vector2 self = bossPresentationGorgunPlayer.specRigidbody == null
                        ? bossPoint : bossPresentationGorgunPlayer.specRigidbody.UnitCenter;
                    Vector2 away = self - bossPoint;
                    if (away.sqrMagnitude < .01f) away = Vector2.up;
                    away = away.normalized;
                    bossPresentationGorgunPlayerFacingAway = away.ToAngle();
                    bossPresentationGorgunPlayer.forceAimPoint = self + away * 4f;
                }
                float deadline = Time.realtimeSinceStartup + BossPresentationGorgunStoneTimeoutSeconds;
                while (!bossPresentationGorgunStoneFinished && Time.realtimeSinceStartup < deadline)
                {
                    if (bossPresentationGorgunPlayer != null)
                        bossPresentationGorgunPlayer.forceAimPoint = bossPresentationGorgunFacingAwayVector();
                    BossPresentationGorgunPumpStoneEyes();
                    yield return null;
                }
                if (bossPresentationGorgunPlayer != null) bossPresentationGorgunPlayer.forceAimPoint = null;
            }
            yield return Barrier("gorgun-stone-done");
            BossPresentationGorgunEnterStage("death");
            if (role == "A")
            {
                HealthHaver health = bossPresentationGorgunActor == null ? null : bossPresentationGorgunActor.healthHaver;
                if (health == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the spawned actor lost its health haver before the death");
                    bossPresentationGorgunHarnessFailed = true;
                    WriteBossPresentationGorgunEvidence();
                    yield break;
                }
                bossPresentationGorgunDeathViaHealthHaver = true;
                bossPresentationGorgunDeathFrame = Time.frameCount;
                health.ApplyDamage(health.GetCurrentHealth() + health.Armor + 100000f, Vector2.right,
                    "etgm-gorgun-presentation", CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
                yield return BossPresentationGorgunWaitUntil("death-clip", delegate {
                    return bossPresentationGorgunDeathClipSeen || bossPresentationGorgunActor == null;
                }, BossPresentationGorgunDeathTimeoutSeconds);
                yield return BossPresentationGorgunWaitUntil("actor-destroyed", delegate {
                    return bossPresentationGorgunActor == null;
                }, BossPresentationGorgunDeathTimeoutSeconds);
                yield return new WaitForSeconds(.5f);
                BossPresentationGorgunEnterStage("shatter");
                float deadline = Time.realtimeSinceStartup + BossPresentationGorgunShatterTimeoutSeconds;
                int pulse = 0;
                while (Time.realtimeSinceStartup < deadline && bossPresentationGorgunRoot != null
                    && !bossPresentationGorgunShatterRigidbodyDisabled)
                {
                    BossPresentationGorgunAimCorpse();
                    int slot = pulse % 8;
                    BossPresentationGorgunFirePulse(slot == 0, slot >= 1 && slot <= 4, slot == 5);
                    pulse++;
                    yield return null;
                }
                BossPresentationGorgunStopFire();
                bossPresentationGorgunShatterObserved = bossPresentationGorgunShatterBurstPlayed
                    || bossPresentationGorgunShatterRigidbodyDisabled || bossPresentationGorgunRoot == null;
                Log("GORGUN-SHATTER observed=" + bossPresentationGorgunShatterObserved
                    + " pulses=" + bossPresentationGorgunShotPulses
                    + " burst=" + bossPresentationGorgunShatterBurstPlayed
                    + " rigidbodyDisabled=" + bossPresentationGorgunShatterRigidbodyDisabled);
            }
            yield return Barrier("gorgun-death-done");
            BossPresentationGorgunEnterStage("done");
            BossPresentationGorgunEvaluate();
        }
        finally
        {
            BossPresentationGorgunStopFire();
            bossPresentationGorgunRunning = false;
            if (bossPresentationGorgunStatus == "INCOMPLETE" && !bossPresentationGorgunHarnessFailed)
                bossPresentationGorgunStatus = bossPresentationGorgunProductFailed ? "FAIL_PRODUCT" : "PASS";
            WriteBossPresentationGorgunEvidence();
        }
    }

    private Vector2 bossPresentationGorgunFacingAwayVector()
    {
        if (bossPresentationGorgunPlayer == null || bossPresentationGorgunPlayer.specRigidbody == null) return Vector2.zero;
        Vector2 self = bossPresentationGorgunPlayer.specRigidbody.UnitCenter;
        Vector2 away = self - bossPresentationGorgunRoom.area.UnitCenter;
        if (away.sqrMagnitude < .01f) away = Vector2.up;
        return self + away.normalized * 4f;
    }

    private void BossPresentationGorgunEvaluate()
    {
        float p50 = ProjectileCasePercentile(bossPresentationGorgunFrameDeltas, .5f) * 1000f;
        float p95 = ProjectileCasePercentile(bossPresentationGorgunFrameDeltas, .95f) * 1000f;
        float p99 = ProjectileCasePercentile(bossPresentationGorgunFrameDeltas, .99f) * 1000f;
        float maximum = 0f;
        int over50 = 0, over100 = 0;
        for (int i = 0; i < bossPresentationGorgunFrameDeltas.Count; i++)
        {
            float ms = bossPresentationGorgunFrameDeltas[i] * 1000f;
            if (ms > maximum) maximum = ms;
            if (ms > 50f) over50++;
            if (ms > 100f) over100++;
        }
        bool samplesOk = bossPresentationGorgunFrameDeltas.Count >= 100 && !float.IsNaN(p95) && maximum < 5000f;
        if (role == "A")
        {
            BossPresentationGorgunCheck("objectExists", bossPresentationGorgunActorSpawned && bossPresentationGorgunHasGeneric
                && bossPresentationGorgunHasSpecific && bossPresentationGorgunHasDeath
                && bossPresentationGorgunHasUnderwater && bossPresentationGorgunHasStone && bossPresentationGorgunHasCrawlObject,
                "original Meduzi component family bound and spawned",
                "generic=" + bossPresentationGorgunHasGeneric + " specific=" + bossPresentationGorgunHasSpecific
                + " death=" + bossPresentationGorgunHasDeath + " underwater=" + bossPresentationGorgunHasUnderwater
                + " stone=" + bossPresentationGorgunHasStone + " crawl=" + bossPresentationGorgunHasCrawlObject);
            BossPresentationGorgunCheck("objectExists", instanceArenaIdentityOk && instanceArenaEntrance,
                "fixture arena is the generated entrance room", instanceArenaIdentity + " hash=" + instanceArenaLayoutHash);
            BossPresentationGorgunCheck("objectExists", string.Equals(bossPresentationGorgunEnemyGuid, BossPresentationGorgunGuid, StringComparison.Ordinal),
                "discovered GUID is the product's Meduzi GUID", bossPresentationGorgunEnemyGuid);
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunSeenPhases.Contains(0)
                && bossPresentationGorgunSeenPhases.Contains(1) && bossPresentationGorgunSeenPhases.Contains(2)
                && bossPresentationGorgunSeenPhases.Contains(3) && bossPresentationGorgunSeenPhases.Contains(4)
                && bossPresentationGorgunSeenPhases.Contains(5), "original GenericIntroDoer walked phases 0..5",
                "phases=" + bossPresentationGorgunSeenPhases.Count + " unknown=" + bossPresentationGorgunIntroUnknownPhases);
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunIntroCompleted && bossPresentationGorgunIsBossIntroSeen,
                "native intro began and completed", "begin=" + bossPresentationGorgunIntroBeginFrame + " end=" + bossPresentationGorgunIntroEndFrame);
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunShadowRows.Count > 0
                && bossPresentationGorgunShadowAlphaMinimum < .12f && bossPresentationGorgunShadowAlphaMaximum > .9f
                && bossPresentationGorgunShadowAlphaLast > .92f,
                "MeduziIntroDoer shadow alpha forced to 0, ramped and restored",
                "first=" + bossPresentationGorgunShadowAlphaFirst + " min=" + bossPresentationGorgunShadowAlphaMinimum
                + " max=" + bossPresentationGorgunShadowAlphaMaximum + " last=" + bossPresentationGorgunShadowAlphaLast);
            bool crawlStates = bossPresentationGorgunCrawlStatesSeen.Contains("Disappear")
                && bossPresentationGorgunCrawlStatesSeen.Contains("Gone")
                && bossPresentationGorgunCrawlStatesSeen.Contains("Reappear");
            BossPresentationGorgunCheck("screenVisible", crawlStates && bossPresentationGorgunCrawlActiveSeen
                && bossPresentationGorgunCrawlBodyHiddenSeen && bossPresentationGorgunCrawlTransparencySeen,
                "underwater states and crawl sprite",
                "states=" + string.Join(",", new List<string>(bossPresentationGorgunCrawlStatesSeen).ToArray())
                + " activeFrames=" + bossPresentationGorgunCrawlActiveFrames);
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunCrawlQuantizeSeen && bossPresentationGorgunCrawlQuantizeBad == 0
                && bossPresentationGorgunCrawlVelSeen && bossPresentationGorgunCrawlVelocityBad == 0,
                "crawl heading is on the original 11.25 degree grid and speed is crawlSpeed",
                "quantizeBad=" + bossPresentationGorgunCrawlQuantizeBad + " velocityBad=" + bossPresentationGorgunCrawlVelocityBad);
            BossPresentationGorgunCheck("screenVisible", !float.IsNaN(bossPresentationGorgunCrawlMaterialYOffset)
                && Mathf.Abs(bossPresentationGorgunCrawlMaterialYOffset - 1000f) <= .5f && bossPresentationGorgunCrawlMaterialBad == 0,
                "authored crawl material keeps _ReflectionYOffset=1000", "offset=" + bossPresentationGorgunCrawlMaterialYOffset);
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunCrawlEndCalled && bossPresentationGorgunCrawlEndRestored,
                "EndContinuousUpdate restored the original actor state", "endCalled=" + bossPresentationGorgunCrawlEndCalled
                + " restored=" + bossPresentationGorgunCrawlEndRestored);
            bool stoneOk = bossPresentationGorgunStoneStarted && bossPresentationGorgunStoneFiringFrames > 0
                && bossPresentationGorgunStoneAnimSeen && bossPresentationGorgunStoneWaveCalls > 0;
            BossPresentationGorgunCheck("screenVisible", stoneOk, "original stone-eyes invocation reached Firing and called Exploder.DoDistortionWave",
                "firingFrames=" + bossPresentationGorgunStoneFiringFrames + " waves=" + bossPresentationGorgunStoneWaveCalls
                + " clip=" + bossPresentationGorgunStoneAnimClip);
            if (bossPresentationGorgunStonePlayerTimerFrames > 0)
                BossPresentationGorgunCheck("screenVisible", true, "authority player was petrified by the original wave",
                    "frames=" + bossPresentationGorgunStonePlayerTimerFrames + " peak=" + bossPresentationGorgunStonePlayerTimerPeak);
            else
                BossPresentationGorgunUnobserved("screenVisible", "authority player petrification",
                    "CurrentStoneGunTimer stayed 0 during the wave window; the facing/band preconditions the original checks were not met, so this is not turned into a pass or a product failure");
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunDeathViaHealthHaver && bossPresentationGorgunDeathClipSeen
                && bossPresentationGorgunStealthDeath && bossPresentationGorgunPersistsOnDeath,
                "real HealthHaver death entered MeduziDeathController and played the death clip",
                "clipSeen=" + bossPresentationGorgunDeathClipSeen + " stealth=" + bossPresentationGorgunStealthDeath
                + " persists=" + bossPresentationGorgunPersistsOnDeath);
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunShatterObserved,
                "corpse shatter played after a real player projectile hit",
                "burst=" + bossPresentationGorgunShatterBurstPlayed + " rigidbodyDisabled=" + bossPresentationGorgunShatterRigidbodyDisabled
                + " pulses=" + bossPresentationGorgunShotPulses);
            BossPresentationGorgunCheck("peersSync", bossPresentationGorgunCrawlTransitions.Count > 0
                && bossPresentationGorgunIntroCompleted && bossPresentationGorgunDeathClipSeen,
                "authority published one full intro/crawl/death sequence", "transitions=" + bossPresentationGorgunCrawlTransitions.Count);
        }
        else
        {
            BossPresentationGorgunCheck("objectExists", bossPresentationGorgunReplicaSeen && bossPresentationGorgunReplicaOnScreen > 0,
                "product replica of the spawned boss exists and was on screen",
                "samples=" + bossPresentationGorgunReplicaSamples + " onScreen=" + bossPresentationGorgunReplicaOnScreen);
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunReplicaClips.Count > 0,
                "replica carried the product's own replicated clip indices", "clips=" + bossPresentationGorgunReplicaClips.Count);
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunChildSeen && bossPresentationGorgunChildPathRows > 0,
                "0xAD child channel carried the authored crawl path",
                "pathRows=" + bossPresentationGorgunChildPathRows + " samples=" + bossPresentationGorgunChildSamples);
            BossPresentationGorgunCheck("screenVisible", bossPresentationGorgunGhostMaterialSeen,
                "remote player ghost exposes the product's flat colour channel",
                "found=" + bossPresentationGorgunGhostFoundSamples + " stoneFrames=" + bossPresentationGorgunGhostStoneFrames);
            BossPresentationGorgunCheck("peersSync", bossPresentationGorgunReplicaDeathClipSeen,
                "replica played the product's death clip", "clips=" + bossPresentationGorgunReplicaClips.Count);
            BossPresentationGorgunCheck("peersSync", bossPresentationGorgunReplicaRemoved,
                "replica retired after the death show", "lastFrame=" + bossPresentationGorgunReplicaLastFrame);
            // The ghost stone window and this peer's own stone timer are published as product-gap candidates, not
            // as pass cells: the cross-peer requirement is recomputed by tests/analyze_gorgun.py from both receipts.
        }
        BossPresentationGorgunCheck("performance", samplesOk, "frame samples collected and finite",
            "frames=" + bossPresentationGorgunFrameDeltas.Count + " p95=" + p95.ToString("F2", CultureInfo.InvariantCulture)
            + " max=" + maximum.ToString("F2", CultureInfo.InvariantCulture));
        BossPresentationGorgunUncoveredItem("the room water/reflection helper channel",
            "the fixture arena is an ENTRANCE room; MeduziWaterHelper.Start needs AIActor.ParentRoom.hierarchyParent"
            + " (decompiled/MeduziWaterHelper.cs:16-24) and the product re-asserts water only for real boss rooms"
            + " (src/EtgMultiplayerRoomPresentation.cs:463), so the arena cannot carry that channel");
        BossPresentationGorgunUncoveredItem("the room Entered -> TriggerSequence route",
            "the arena has no native boss trigger zone; the entrance is the original's own explicit"
            + " TriggerSequence and its explicit frame is published (same precedent as #81)");
        BossPresentationGorgunUncoveredItem("the client corpse shatter replay",
            "candidate product-gap:meduzi-shatter-client: the generic replay only invokes OnBossDeath"
            + " (src/EtgMultiplayerBossDeath.cs:110-140) and the shatter is collision driven"
            + " (decompiled/MeduziDeathController.cs:20-27); whether the client corpse is hittable inside the"
            + " 6 s watchdog (src/EtgMultiplayerBossDeath.cs:58/:141-155) is not measured by this fixture");
    }

    // ---------------------------------------------------------------- evidence
    private void WriteBossPresentationGorgunEvidence()
    {
        if (bossPresentationGorgunWriting) return;
        bossPresentationGorgunWriting = true;
        try
        {
            float p50 = ProjectileCasePercentile(bossPresentationGorgunFrameDeltas, .5f) * 1000f;
            float p95 = ProjectileCasePercentile(bossPresentationGorgunFrameDeltas, .95f) * 1000f;
            float p99 = ProjectileCasePercentile(bossPresentationGorgunFrameDeltas, .99f) * 1000f;
            float maximum = 0f;
            int over50 = 0, over100 = 0;
            for (int i = 0; i < bossPresentationGorgunFrameDeltas.Count; i++)
            {
                float ms = bossPresentationGorgunFrameDeltas[i] * 1000f;
                if (ms > maximum) maximum = ms;
                if (ms > 50f) over50++;
                if (ms > 100f) over100++;
            }
            List<Dictionary<string, object>> groups = new List<Dictionary<string, object>>();
            bool allPassed = true;
            for (int g = 0; g < bossPresentationGorgunGroupsOrder.Count; g++)
            {
                string group = bossPresentationGorgunGroupsOrder[g];
                List<string> names = bossPresentationGorgunGroups[group];
                List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
                bool passed = true;
                for (int i = 0; i < bossPresentationGorgunChecks.Count; i++)
                {
                    Dictionary<string, object> row = bossPresentationGorgunChecks[i];
                    if (!string.Equals(Convert.ToString(row["group"]), group, StringComparison.Ordinal)) continue;
                    rows.Add(row);
                    if (!Convert.ToBoolean(row["passed"])) passed = false;
                }
                bool blocked = false;
                for (int i = 0; i < bossPresentationGorgunUnobserved.Count; i++)
                    if (bossPresentationGorgunUnobserved[i].StartsWith(group + ":", StringComparison.Ordinal)) blocked = true;
                if (rows.Count == 0) passed = false;
                if (blocked) passed = false;
                if (!passed) allPassed = false;
                groups.Add(ChancebulonObject("group", group, "passed", passed, "checks", rows, "unobserved", blocked));
            }
            bool harness = bossPresentationGorgunHarnessFailed || bossPresentationGorgunStatus == "FAIL_HARNESS";
            bool passedOverall = allPassed && !harness && bossPresentationGorgunUnobserved.Count == 0;
            Dictionary<string, object> binding = ChancebulonObject("enemyGuid", bossPresentationGorgunEnemyGuid,
                "entry", bossPresentationGorgunEnemyName, "prefab", bossPresentationGorgunPrefabName,
                "discovery", "EnemyDatabase", "guidMatchesProduct", string.Equals(bossPresentationGorgunEnemyGuid, BossPresentationGorgunGuid, StringComparison.Ordinal),
                "scanned", bossPresentationGorgunBankScanned, "matches", bossPresentationGorgunBankMatches,
                "rejectNoIntro", bossPresentationGorgunRejectNoIntro, "rejectNoSpecificDoer", bossPresentationGorgunRejectNoSpecificDoer,
                "rejectNoDeathController", bossPresentationGorgunRejectNoDeathController,
                "rejectNoHealthHaver", bossPresentationGorgunRejectNoHealthHaver,
                "rejectNoCrawl", bossPresentationGorgunRejectNoCrawl, "rejectNoStoneEyes", bossPresentationGorgunRejectNoStoneEyes,
                "rejectNotBoss", bossPresentationGorgunRejectNotBoss, "rejectDuplicate", bossPresentationGorgunRejectDuplicate,
                "scan", bossPresentationGorgunScan);
            Dictionary<string, object> intro = ChancebulonObject("trigger", "explicit-TriggerSequence",
                "triggerExplicit", bossPresentationGorgunTriggerExplicit, "triggerFrame", bossPresentationGorgunTriggerFrame,
                "triggerSeconds", bossPresentationGorgunTriggerSeconds,
                "introBeginFrame", bossPresentationGorgunIntroBeginFrame, "introEndFrame", bossPresentationGorgunIntroEndFrame,
                "introCompleted", bossPresentationGorgunIntroCompleted, "isBossIntroSeen", bossPresentationGorgunIsBossIntroSeen,
                "phases", bossPresentationGorgunPhases, "phasesSeen", bossPresentationGorgunSeenPhases.Count,
                "unknownPhases", bossPresentationGorgunIntroUnknownPhases,
                "shadowRows", bossPresentationGorgunShadowRows, "shadowRowsDropped", bossPresentationGorgunShadowRowsDropped,
                "shadowAlphaFirst", bossPresentationGorgunShadowAlphaFirst, "shadowAlphaMinimum", bossPresentationGorgunShadowAlphaMinimum,
                "shadowAlphaMaximum", bossPresentationGorgunShadowAlphaMaximum, "shadowAlphaLast", bossPresentationGorgunShadowAlphaLast);
            Dictionary<string, object> crawl = ChancebulonObject("startedFrames", bossPresentationGorgunCrawlStartFrame,
                "endFrame", bossPresentationGorgunCrawlEndFrame, "updates", bossPresentationGorgunCrawlUpdates,
                "continuousFrames", bossPresentationGorgunCrawlContinuousFrames, "finished", bossPresentationGorgunCrawlFinished,
                "endCalled", bossPresentationGorgunCrawlEndCalled, "endRestored", bossPresentationGorgunCrawlEndRestored,
                "statesSeen", new List<string>(bossPresentationGorgunCrawlStatesSeen),
                "transitions", bossPresentationGorgunCrawlTransitions, "transitionsDropped", bossPresentationGorgunCrawlRowsDropped,
                "activeFrames", bossPresentationGorgunCrawlActiveFrames, "activeSeen", bossPresentationGorgunCrawlActiveSeen,
                "bodyHiddenSeen", bossPresentationGorgunCrawlBodyHiddenSeen, "transparencySeen", bossPresentationGorgunCrawlTransparencySeen,
                "quantizeBad", bossPresentationGorgunCrawlQuantizeBad, "velocityBad", bossPresentationGorgunCrawlVelocityBad,
                "materialYOffset", bossPresentationGorgunCrawlMaterialYOffset, "materialBad", bossPresentationGorgunCrawlMaterialBad,
                "wiredError", bossPresentationGorgunCrawlWiredError);
            Dictionary<string, object> stone = ChancebulonObject("startFrame", bossPresentationGorgunStoneStartFrame,
                "fireFrame", bossPresentationGorgunStoneFireFrame, "endFrame", bossPresentationGorgunStoneEndFrame,
                "updates", bossPresentationGorgunStoneUpdates, "firingFrames", bossPresentationGorgunStoneFiringFrames,
                "finished", bossPresentationGorgunStoneFinished, "animClip", bossPresentationGorgunStoneAnimClip,
                "animSeen", bossPresentationGorgunStoneAnimSeen, "waveCalls", bossPresentationGorgunStoneWaveCalls,
                "waveRows", bossPresentationGorgunWaveRows, "waveRowsDropped", bossPresentationGorgunStoneWaveRowsDropped,
                "waveCenterX", bossPresentationGorgunWaveCenterX, "waveCenterY", bossPresentationGorgunWaveCenterY,
                "waveIntensity", bossPresentationGorgunWaveIntensity, "waveThickness", bossPresentationGorgunWaveThickness,
                "waveMaxRadius", bossPresentationGorgunWaveMaxRadius, "waveDuration", bossPresentationGorgunWaveDuration,
                "playerTimerFrames", bossPresentationGorgunStonePlayerTimerFrames,
                "playerTimerPeak", bossPresentationGorgunStonePlayerTimerPeak,
                "playerTimerWrites", bossPresentationGorgunStonePlayerTimerWrites,
                "playerFacingAway", bossPresentationGorgunPlayerFacingAway);
            Dictionary<string, object> death = ChancebulonObject("viaHealthHaver", bossPresentationGorgunDeathViaHealthHaver,
                "deathFrame", bossPresentationGorgunDeathFrame, "clipSeen", bossPresentationGorgunDeathClipSeen,
                "stealthDeath", bossPresentationGorgunStealthDeath, "persistsOnDeath", bossPresentationGorgunPersistsOnDeath,
                "deathAnimComplete", bossPresentationGorgunDeathAnimComplete,
                "actorDestroyedFrame", bossPresentationGorgunActorDestroyedFrame,
                "corpseFrames", bossPresentationGorgunCorpseFrames, "shatterObserved", bossPresentationGorgunShatterObserved,
                "shatterBurstPlayed", bossPresentationGorgunShatterBurstPlayed,
                "shatterRigidbodyDisabled", bossPresentationGorgunShatterRigidbodyDisabled,
                "shatterPulses", bossPresentationGorgunShotPulses, "shatterAimFrames", bossPresentationGorgunAimFrames,
                "rows", bossPresentationGorgunDeathRowsList, "rowsDropped", bossPresentationGorgunDeathRowsDropped);
            Dictionary<string, object> replica = ChancebulonObject("seen", bossPresentationGorgunReplicaSeen,
                "firstFrame", bossPresentationGorgunReplicaFirstFrame, "lastFrame", bossPresentationGorgunReplicaLastFrame,
                "samples", bossPresentationGorgunReplicaSamples, "onScreen", bossPresentationGorgunReplicaOnScreen,
                "clipIndices", new List<int>(bossPresentationGorgunReplicaClipIndices),
                "clips", new List<string>(bossPresentationGorgunReplicaClips),
                "deathClipSeen", bossPresentationGorgunReplicaDeathClipSeen, "removed", bossPresentationGorgunReplicaRemoved,
                "rows", bossPresentationGorgunReplicaRows, "rowsDropped", bossPresentationGorgunReplicaRowsDropped);
            Dictionary<string, object> children = ChancebulonObject("seen", bossPresentationGorgunChildSeen,
                "crawlPath", BossPresentationGorgunCrawlPath, "pathRows", bossPresentationGorgunChildPathRows,
                "samples", bossPresentationGorgunChildSamples, "rows", bossPresentationGorgunChildRows,
                "rowsDropped", bossPresentationGorgunChildRowsDropped);
            Dictionary<string, object> ghost = ChancebulonObject("materialSeen", bossPresentationGorgunGhostMaterialSeen,
                "foundSamples", bossPresentationGorgunGhostFoundSamples, "stoneFrames", bossPresentationGorgunGhostStoneFrames,
                "clientOwnStoneFrames", bossPresentationGorgunClientOwnStoneFrames,
                "clientOwnPlayerStone", bossPresentationGorgunClientOwnPlayerStone,
                "meterReads", bossPresentationGorgunMeterReads, "meterBit3Frames", bossPresentationGorgunMeterBit3Frames,
                "meterReadable", bossPresentationGorgunMeterReadable,
                "rows", bossPresentationGorgunGhostRows, "rowsDropped", bossPresentationGorgunGhostRowsDropped);
            Dictionary<string, object> performance = ChancebulonObject("p50Ms", p50, "p95Ms", p95, "p99Ms", p99,
                "maximumMs", maximum, "framesOver50", over50, "framesOver100", over100,
                "frames", bossPresentationGorgunFrameDeltas.Count, "framesDropped", bossPresentationGorgunFrameDeltasDropped);
            Dictionary<string, object> evidence = ChancebulonObject(
                "schema", 1, "issue", BossPresentationGorgunIssue, "case", BossPresentationGorgunCaseId,
                "instanceId", BossPresentationGorgunInstanceId, "role", role,
                "measurement", Arg("-etgm-projectile-observation") ?? "Motion",
                "validated", true, "passed", passedOverall, "harnessFailed", harness,
                "status", harness ? "FAIL_HARNESS" : (passedOverall ? "PASS" : (bossPresentationGorgunProductFailed ? "FAIL_PRODUCT" : "INCOMPLETE")),
                "problem", bossPresentationGorgunProblem ?? "-",
                "binding", binding, "entry", intro, "crawl", crawl, "stone", stone, "death", death,
                "replica", replica, "children", children, "ghost", ghost,
                "checks", bossPresentationGorgunChecks, "checkRowsDropped", bossPresentationGorgunCheckRowsDropped,
                "conclusions", groups, "performance", performance,
                "unobserved", bossPresentationGorgunUnobserved.Count > 0, "unobservedCount", bossPresentationGorgunUnobserved.Count,
                "unobservedItems", bossPresentationGorgunUnobserved,
                "uncovered", bossPresentationGorgunUncovered.Count > 0, "uncoveredCount", bossPresentationGorgunUncovered.Count,
                "uncoveredItems", bossPresentationGorgunUncovered,
                "productGapCandidates", new List<string> {
                    "product-gap:meduzi-shatter-client", "product-gap:meduzi-stone-eyes-client-player" },
                "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
                "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
                "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
                "arenaPrototypeIndex", instanceArenaPrototypeIndex,
                "fixtureHealth", InstanceFixtureHealth, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
                "productAcceptance", false, "issueClosureEligible", false,
                "boundary", "One original Meduzi entrance (explicit GenericIntroDoer.TriggerSequence), one"
                    + " original underwater crawl invocation, one original stone-eyes invocation and one original"
                    + " MeduziDeathController death/shatter per cycle. The authority drives the behaviours through"
                    + " their own Init/Start and their own Update/ContinuousUpdate order; the death is the real"
                    + " HealthHaver.ApplyDamage chain and the shatter is reached by real player-weapon projectiles"
                    + " fired through forceAimPoint/forceFire. Nothing in the prefab, behaviours, damage, collision,"
                    + " VFX rotation or timing is mutated; the client publishes only its own product tables."); 
            fsData data;
            fsResult result = new fsSerializer().TrySerialize(evidence, out data);
            if (result.Failed) throw new InvalidDataException("Gorgun presentation evidence serialization failed: " + result.FormattedMessages);
            File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
            Log("GORGUN-PRESENTATION evidence role=" + role + " status=" + Convert.ToString(evidence["status"])
                + " passed=" + passedOverall + " checks=" + bossPresentationGorgunChecks.Count
                + " unobserved=" + bossPresentationGorgunUnobserved.Count);
        }
        catch (Exception error)
        {
            Log("GORGUN-PRESENTATION evidence write failed: " + error);
        }
        finally
        {
            bossPresentationGorgunWriting = false;
        }
    }
}
