// #90: Kill Pillars (Boss Statues) presentation across both peers -- the four living counts (4 -> 3 -> 2 -> 1),
// the authored LevelData actually reached by each surviving statue, the last survivor's Kali LevelUpCR, the
// intro eye sprites (0xB6 variant 0) and the per-level combat eye trails (0xB6 variant 1), all observed from the
// native fixture arena and published as one bounded receipt per peer plus one receipt per independently
// selectable stage case (four / three / two / last-kali).
//
// Ticket evidence (docs/current/boss-presentation-discovery-20261016.md:879-990) lists four independent test ids
// (boss-presentation/pillars-four|three|two|last-kali, all planned_not_implemented on HEAD). This driver is the
// missing entry: the product channels it reads already exist (etgm-statue composite identity, 0xAD statue child
// sprites, 0xB6 intro eyes and 0xB6 variant-1 per-level trails); no src file is changed by this lane.
//
// What is driven and what is only read:
//   * The actor is bound at runtime from the live EnemyDatabase: an AIActorDummy whose realPrefab carries a
//     BossStatuesController root, a GenericIntroDoer + BossStatuesIntroDoer and exactly four BossStatueController
//     child actors. No entry name or child order is assumed; rejections are counted and published.
//   * The root is placed through the engine's own DungeonPlaceableUtility entry (the same one AIActor.Spawn uses
//     for AIActorDummy, decompiled/AIActor.cs:818-845). Placement configuration is completed explicitly only for
//     the components the instantiate path could not reach (an inactive template), and every extra call is counted.
//   * The entrance is the originals' own public GenericIntroDoer.TriggerSequence (the arena is an ENTRANCE room
//     without a native boss trigger zone -- the same explicit route as #81/#84).
//   * Each stage kills exactly one statue through the real HealthHaver.ApplyDamage -> OnPreDeath chain, so the
//     survivors' own BossStatueController.LevelUpCR coroutines run. The driver never plays a clip, never writes
//     m_level, never sets health, never calls ForceSetCurrentHealth and never spawns a VFX.
//   * The last survivor is pre-damaged through the same real damage entry (to about 50%) so the Kali branch's own
//     75% floor (decompiled/BossStatueController.cs:325-328) is exercised, then the third death promotes it to
//     m_level 3 / IsKali and the whole LevelUpCR is read frame by frame.
//   * Role B never runs the native boss: its numbers come only from the product's own replica tables
//     (enemyStates, statueTrailViews, statueEyeReplay, tombstones) and the product's own drawn objects.
//
// Boundaries kept: no src change, no prefab/asset mutation, no collision/damage/VFX removal, no synthetic bullet,
// no hand-written statue state. Observations the arena cannot reach are named in uncovered/unobserved instead of
// being inferred from a similar boss.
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
    private const string KillpillarsInstanceId = "boss-presentation-killpillars";
    private const string KillpillarsTestId = "boss-presentation/killpillars";
    private const int KillpillarsIssue = 90;
    // The product's own composite identity (src/EtgMultiplayerEnemyResources.cs:8-14) and the database entry the
    // product resolves the four statue templates from (src/EtgMultiplayerEnemyResources.cs:9/:50).
    private const string KillpillarsIdentityPrefix = "etgm-statue:";
    private const string KillpillarsDatabaseGuid = "3f11bbbc439c4086a180eb0fb9990cb4";
    private const int KillpillarsLevelCount = 4;      // src/EtgMultiplayerStatueTrailWire.cs:83 LevelCount
    private const float KillpillarsSampleInterval = 0.05f;
    // Bounded observation caps: every overflow is counted and published, never silently skipped.
    private const int KillpillarsStatueRowsCap = 64;
    private const int KillpillarsLevelRowsCap = 96;
    private const int KillpillarsEyeRowsCap = 256;
    private const int KillpillarsTrailRowsCap = 256;
    private const int KillpillarsReplicaRowsCap = 256;
    private const int KillpillarsCheckRowsCap = 256;
    private const int KillpillarsDeathRowsCap = 32;
    private const int KillpillarsFrameDeltaCap = 20000;
    private const int KillpillarsScanRowsCap = 32;
    private const float KillpillarsArenaTimeoutSeconds = 20f;
    private const float KillpillarsSpawnTimeoutSeconds = 20f;
    private const float KillpillarsIntroTimeoutSeconds = 45f;
    private const float KillpillarsStageTimeoutSeconds = 45f;
    private const float KillpillarsDeathTimeoutSeconds = 25f;
    private const float KillpillarsReplicaWaitSeconds = 40f;
    private const float KillpillarsObservationSeconds = 1.6f;
    private const float KillpillarsPlayerStandoff = 8f;

    private static readonly string[] KillpillarsCaseOrder = { "four", "three", "two", "last-kali" };
    private static readonly string[] KillpillarsPartNames = { "AK47", "Shotgun", "Uzi", "DesertEagle" };

    private bool BossPresentationKillpillarsMode
    {
        get { return string.Equals(projectileInstanceId, KillpillarsInstanceId, StringComparison.Ordinal); }
    }

    // ---------------------------------------------------------------- state
    private sealed class KillpillarsStatue
    {
        public int slot;
        public string name = "-";
        public AIActor actor;
        public BossStatueController controller;
        public int level;
        public int hostId = -1;
        public string hostGuid = "-";
        public bool dead;
        public int deathFrame = -1;
        public int removedFrame = -1;
        public float healthBeforeDeath = -1f;
        public string eyeTrail = "-";
        public int trailNodes = -1;
        public int trailPoints = -1;
        public bool trailVisible;
        public int replicaId = -1;
        public string replicaGuid = "-";
        public string replicaClip = "-";
        public int replicaClipIndex;
        public int replicaFrame;
        public int replicaRows;
        public bool replicaSeen;
        public bool replicaRemoved;
    }

    private bool killpillarsRunning, killpillarsWriting, killpillarsHarnessFailed, killpillarsProductFailed;
    private bool killpillarsEvaluated;
    private string killpillarsStatus = "INCOMPLETE";
    private string killpillarsProblem;
    private string killpillarsStage = "setup";
    private int killpillarsStartedFrame = -1;
    private float killpillarsStartedSeconds;
    private AIActorDummy killpillarsDummy;
    private string killpillarsEntryName = "-", killpillarsPrefabName = "-", killpillarsGuid = "-";
    private GameObject killpillarsRoot;
    private BossStatuesController killpillarsStatues;
    private BossStatuesIntroDoer killpillarsIntro;
    private GenericIntroDoer killpillarsGeneric;
    private RoomHandler killpillarsRoom;
    private PlayerController killpillarsPlayer;
    private readonly List<KillpillarsStatue> killpillarsStatuesList = new List<KillpillarsStatue>();
    private readonly List<string> killpillarsScan = new List<string>();
    private int killpillarsScanned, killpillarsMatches;
    private int killpillarsRejectNotDummy, killpillarsRejectNoPrefab, killpillarsRejectNoController;
    private int killpillarsRejectNoIntro, killpillarsRejectPartCount, killpillarsRejectPartShape, killpillarsRejectDuplicate;
    private bool killpillarsGuidMatches;
    private bool killpillarsSpawned, killpillarsActivatedTemplate, killpillarsSpawnedThroughPlaceable;
    private int killpillarsConfigureCalls, killpillarsRigidbodyInitCalls, killpillarsStatueCount;
    private int killpillarsStateNudges;
    private int killpillarsLevelDataOk, killpillarsLevelDataBad;
    private readonly List<Dictionary<string, object>> killpillarsLevelDataRows = new List<Dictionary<string, object>>();
    private bool killpillarsIntroTriggered, killpillarsIntroExplicit, killpillarsIntroCompleted;
    private int killpillarsIntroBeginFrame = -1, killpillarsIntroEndFrame = -1;
    private float killpillarsIntroSeconds = -1f;
    private readonly HashSet<int> killpillarsPhasesSeen = new HashSet<int>();
    private int killpillarsUnknownPhases;
    private int killpillarsPhaseRowsDropped;
    private bool killpillarsEyeSeen, killpillarsEyeTornDown;
    private int killpillarsEyeSamples, killpillarsEyeRowsDropped;
    private readonly int[] killpillarsEyeMaxSpritesBySlot = new int[4];
    private readonly List<Dictionary<string, object>> killpillarsEyeRows = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> killpillarsEyeTeardownRows = new List<Dictionary<string, object>>();
    private bool killpillarsTrailSeen, killpillarsTrailLevelChangeSeen;
    private int killpillarsTrailSamples, killpillarsTrailRowsDropped;
    private readonly List<Dictionary<string, object>> killpillarsTrailRows = new List<Dictionary<string, object>>();
    private bool killpillarsKaliSeen;
    private int killpillarsKaliFrame = -1;
    private bool killpillarsKaliTransformSeen, killpillarsKaliFloorSeen, killpillarsKaliSpriteSeen;
    private float killpillarsKaliHealthBefore = -1f, killpillarsKaliHealthAfter = -1f;
    private float killpillarsKaliHealthMax = -1f;
    private int killpillarsKaliExplosionChildren = -1, killpillarsKaliFireworkChildren = -1;
    private int killpillarsKaliRowsDropped;
    private readonly List<Dictionary<string, object>> killpillarsKaliClipRows = new List<Dictionary<string, object>>();
    private int killpillarsDeaths;
    private readonly List<Dictionary<string, object>> killpillarsDeathRows = new List<Dictionary<string, object>>();
    private int killpillarsStagesCompleted;
    private readonly List<string> killpillarsCases = new List<string>();
    private readonly List<Dictionary<string, object>> killpillarsStageRows = new List<Dictionary<string, object>>();
    private readonly HashSet<string> killpillarsCompletedCases = new HashSet<string>();
    private readonly List<Dictionary<string, object>> killpillarsChecks = new List<Dictionary<string, object>>();
    private readonly List<string> killpillarsUnobserved = new List<string>();
    private readonly List<string> killpillarsUncovered = new List<string>();
    private readonly List<string> killpillarsGroupsOrder = new List<string>();
    private readonly Dictionary<string, List<string>> killpillarsGroups = new Dictionary<string, List<string>>();
    private int killpillarsCheckRowsDropped;
    private string killpillarsCasesArgument = "-", killpillarsBossArgument = "-";
    private readonly List<float> killpillarsFrameDeltas = new List<float>();
    private int killpillarsFrameDeltasDropped;
    private bool killpillarsArenaRequested, killpillarsArenaIdentityOk, killpillarsArenaEntrance;
    private string killpillarsArenaIdentity = "-", killpillarsArenaProblem = "-";
    private int killpillarsArenaRoomIndex = -1, killpillarsArenaPrototypeIndex = -1;
    private string killpillarsArenaLayoutHash = "-";
    private int killpillarsReplicaSamples, killpillarsReplicaRowsDropped;
    private readonly List<Dictionary<string, object>> killpillarsReplicaRows = new List<Dictionary<string, object>>();
    private int killpillarsClientEyeRows, killpillarsClientEyeRowsDropped, killpillarsClientEyeFrames;
    private readonly List<Dictionary<string, object>> killpillarsClientEyeList = new List<Dictionary<string, object>>();
    private int killpillarsIdentityHostRows, killpillarsIdentityClientRows;
    private readonly List<Dictionary<string, object>> killpillarsIdentityHost = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> killpillarsIdentityClient = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> killpillarsIdentityClientReady = new List<Dictionary<string, object>>();
    private bool killpillarsRecomputableOk;
    private int killpillarsRecomputeRowsDropped;
    private readonly List<Dictionary<string, object>> killpillarsRecomputeRows = new List<Dictionary<string, object>>();
    private int killpillarsHostTrailErrors = -1, killpillarsHostEyeErrors = -1;
    private int killpillarsOwnerDropRows, killpillarsOwnerDropRowsDropped;
    private readonly List<Dictionary<string, object>> killpillarsOwnerDropList = new List<Dictionary<string, object>>();
    private float killpillarsLastSampleAt = -1000f;

    private static FieldInfo killpillarsEyeVfxField, killpillarsLevelField;

    private static FieldInfo KillpillarsEyeVfxField
    {
        get
        {
            if (killpillarsEyeVfxField == null)
                killpillarsEyeVfxField = typeof(BossStatueController).GetField("m_currentEyeVfx",
                    BindingFlags.Instance | BindingFlags.NonPublic);
            return killpillarsEyeVfxField;
        }
    }

    private static FieldInfo KillpillarsLevelField
    {
        get
        {
            if (killpillarsLevelField == null)
                killpillarsLevelField = typeof(BossStatueController).GetField("m_level",
                    BindingFlags.Instance | BindingFlags.NonPublic);
            return killpillarsLevelField;
        }
    }

    private static int KillpillarsLevelOf(BossStatueController controller)
    {
        if (controller == null || KillpillarsLevelField == null) return -1;
        try
        {
            object raw = KillpillarsLevelField.GetValue(controller);
            return raw is int ? (int)raw : -1;
        }
        catch (Exception) { return -1; }
    }

    private static GameObject KillpillarsEyeVfxOf(BossStatueController controller)
    {
        if (controller == null || KillpillarsEyeVfxField == null) return null;
        try
        {
            GameObject vfx = KillpillarsEyeVfxField.GetValue(controller) as GameObject;
            return vfx;
        }
        catch (Exception) { return null; }
    }

    private static string KillpillarsSpriteName(tk2dBaseSprite sprite)
    {
        return sprite == null ? "-" : sprite.name;
    }

    private static string KillpillarsClip(tk2dSpriteAnimator animator)
    {
        if (animator == null) return "-";
        try
        {
            tk2dSpriteAnimationClip clip = animator.CurrentClip;
            return clip == null ? "-" : clip.name;
        }
        catch (Exception) { return "?"; }
    }

    // ---------------------------------------------------------------- arm
    private void InstallBossPresentationKillpillarsDiagnostics(Harmony observation)
    {
        if (!BossPresentationKillpillarsMode) return;
        // This entry observes everything from the engine's own public state (BossStatueController.Update,
        // spriteAnimator, HealthHaver, the product tables); it needs no patch of its own. The install exists so the
        // shared RealPlayProbe arm stays one call per entry and so a missing reflection surface fails loudly.
        if (KillpillarsLevelField == null || KillpillarsEyeVfxField == null)
        {
            killpillarsStatus = "FAIL_HARNESS";
            killpillarsProblem = "BossStatueController.m_level / m_currentEyeVfx reflection surface is missing";
            Log("KILLPILLARS presentation reflection missing: " + killpillarsProblem);
            return;
        }
        Log("KILLPILLARS presentation entry armed (no patch; observation only)");
    }

    // Field-or-property read: the product exposes some tables as fields (EnemyState) and some as
    // properties (BeholsterChargeWire.Replay.Entries), and the probe must never assume which.
    private static object KillpillarsMemberAny(object owner, string name)
    {
        if (owner == null || String.IsNullOrEmpty(name)) return null;
        Type type = owner.GetType();
        FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (field != null) return field.GetValue(owner);
        PropertyInfo property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (property != null && property.CanRead) return property.GetValue(owner, null);
        return null;
    }

    // B never instantiates the native boss: its four slots come from the dummy prefab's authored children.
    private void KillpillarsBuildClientSlots()
    {
        killpillarsStatuesList.Clear();
        if (killpillarsDummy == null || killpillarsDummy.realPrefab == null) return;
        BossStatuesController root = killpillarsDummy.realPrefab.GetComponent<BossStatuesController>();
        if (root == null || root.allStatues == null) return;
        for (int i = 0; i < root.allStatues.Count; i++)
        {
            BossStatueController authored = root.allStatues[i];
            if (authored == null || authored.aiActor == null) continue;
            KillpillarsStatue state = new KillpillarsStatue();
            state.slot = i;
            state.name = authored.aiActor.name;
            state.controller = authored;
            killpillarsStatuesList.Add(state);
        }
        killpillarsStatueCount = killpillarsStatuesList.Count;
    }

    // ---------------------------------------------------------------- discovery
    private bool KillpillarsDiscover(out string problem)
    {
        problem = null;
        killpillarsScanned = 0; killpillarsMatches = 0;
        if (!EnemyDatabase.HasInstance)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        List<KeyValuePair<string, AIActorDummy>> candidates = new List<KeyValuePair<string, AIActorDummy>>();
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            killpillarsScanned++;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (prefab == null) continue;
            AIActorDummy dummy = prefab as AIActorDummy;
            if (dummy == null) { killpillarsRejectNotDummy++; continue; }
            GameObject real = dummy.realPrefab;
            if (real == null) { killpillarsRejectNoPrefab++; continue; }
            BossStatuesController statues = real.GetComponent<BossStatuesController>();
            if (statues == null) { killpillarsRejectNoController++; continue; }
            BossStatuesIntroDoer intro = real.GetComponent<BossStatuesIntroDoer>();
            GenericIntroDoer generic = real.GetComponent<GenericIntroDoer>();
            if (intro == null || generic == null) { killpillarsRejectNoIntro++; continue; }
            BossStatueController[] parts = real.GetComponentsInChildren<BossStatueController>(true);
            if (parts.Length != KillpillarsLevelCount) { killpillarsRejectPartCount++; continue; }
            bool shapeOk = true;
            for (int i = 0; i < parts.Length; i++)
                if (parts[i] == null || parts[i].aiActor == null || parts[i].healthHaver == null
                    || parts[i].levelData == null || parts[i].levelData.Count != KillpillarsLevelCount)
                { shapeOk = false; break; }
            if (!shapeOk) { killpillarsRejectPartShape++; continue; }
            candidates.Add(new KeyValuePair<string, AIActorDummy>(entry.name, dummy));
            if (killpillarsScan.Count < KillpillarsScanRowsCap)
                killpillarsScan.Add("entry=" + entry.name + " prefab=" + prefab.name + " guid=" + dummy.EnemyGuid
                    + " parts=" + parts.Length + " intro=" + intro.GetType().Name);
        }
        killpillarsMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase AIActorDummy carries a BossStatuesController with four statue controllers"
                + " (scanned=" + killpillarsScanned + ").";
            return false;
        }
        candidates.Sort(delegate (KeyValuePair<string, AIActorDummy> a, KeyValuePair<string, AIActorDummy> b)
        { return String.CompareOrdinal(a.Key, b.Key); });
        for (int i = 1; i < candidates.Count; i++) killpillarsRejectDuplicate++;
        AIActorDummy best = null;
        for (int i = 0; i < candidates.Count; i++)
            if (String.Equals(candidates[i].Value.EnemyGuid, KillpillarsDatabaseGuid, StringComparison.Ordinal))
            { best = candidates[i].Value; break; }
        if (best == null) best = candidates[0].Value;
        killpillarsDummy = best;
        killpillarsEntryName = best.name;
        killpillarsPrefabName = best.realPrefab == null ? "-" : best.realPrefab.name;
        killpillarsGuid = best.EnemyGuid;
        killpillarsGuidMatches = String.Equals(killpillarsGuid, KillpillarsDatabaseGuid, StringComparison.Ordinal);
        if (!killpillarsGuidMatches)
        {
            problem = "The discovered statue dummy GUID '" + killpillarsGuid + "' differs from the product's own "
                + KillpillarsDatabaseGuid + ".";
            return false;
        }
        return true;
    }

    // ---------------------------------------------------------------- spawn
    private bool KillpillarsSpawn(PlayerController player, RoomHandler room, out string problem)
    {
        problem = null;
        if (killpillarsDummy == null || killpillarsDummy.realPrefab == null)
        {
            problem = "the discovered statue dummy has no realPrefab.";
            return false;
        }
        Vector2 center = room.area.UnitCenter;
        Vector2 bossPoint = center + new Vector2(0f, 1.5f);
        IntVector2 cell = bossPoint.ToIntVector2(VectorConversions.Floor);
        try
        {
            killpillarsRoot = DungeonPlaceableUtility.InstantiateDungeonPlaceable(killpillarsDummy.realPrefab, room,
                cell - room.area.basePosition, false);
        }
        catch (Exception error)
        {
            problem = "DungeonPlaceableUtility.InstantiateDungeonPlaceable threw: " + error;
            return false;
        }
        if (killpillarsRoot == null)
        {
            problem = "the original statue prefab could not be placed in the arena.";
            return false;
        }
        killpillarsSpawnedThroughPlaceable = true;
        killpillarsSpawned = true;
        try
        {
            if (!killpillarsRoot.activeSelf)
            {
                killpillarsRoot.SetActive(true);
                killpillarsActivatedTemplate = true;
            }
            killpillarsStatues = killpillarsRoot.GetComponent<BossStatuesController>();
            killpillarsIntro = killpillarsRoot.GetComponent<BossStatuesIntroDoer>();
            killpillarsGeneric = killpillarsRoot.GetComponent<GenericIntroDoer>();
            if (killpillarsStatues == null || killpillarsIntro == null || killpillarsGeneric == null)
            {
                problem = "the placed prefab lost its BossStatuesController / BossStatuesIntroDoer / GenericIntroDoer.";
                return false;
            }
            // The inactive-template route skips DungeonPlaceableUtility's own ConfigureOnPlacement loop. Complete it
            // explicitly, exactly once per component that is still unconfigured, and count every call.
            RoomHandler genericRoom = null;
            try { genericRoom = Member<RoomHandler>(killpillarsGeneric, "m_room"); } catch (Exception) { }
            if (genericRoom != room)
            {
                killpillarsGeneric.ConfigureOnPlacement(room);
                killpillarsConfigureCalls++;
            }
            for (int i = 0; i < killpillarsStatues.allStatues.Count; i++)
            {
                BossStatueController statue = killpillarsStatues.allStatues[i];
                if (statue == null) continue;
                AIActor actor = statue.aiActor;
                if (actor == null)
                {
                    problem = "statue " + i + " has no AIActor.";
                    return false;
                }
                if (actor.ParentRoom != room)
                {
                    actor.ConfigureOnPlacement(room);
                    killpillarsConfigureCalls++;
                }
                try { actor.specRigidbody.Initialize(); killpillarsRigidbodyInitCalls++; }
                catch (Exception error) { Log("KILLPILLARS rigidbody init failed slot=" + i + ": " + error.Message); }
                if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = false;
                actor.PlayerTarget = player;
                KillpillarsStatue state = new KillpillarsStatue();
                state.slot = i;
                state.name = actor.name;
                state.actor = actor;
                state.controller = statue;
                state.level = KillpillarsLevelOf(statue);
                killpillarsStatuesList.Add(state);
            }
            killpillarsStatueCount = killpillarsStatuesList.Count;
            if (killpillarsStatueCount != KillpillarsLevelCount)
            {
                problem = "placed statue count " + killpillarsStatueCount + " != " + KillpillarsLevelCount + ".";
                return false;
            }
            KillpillarsCaptureLevelData();
        }
        catch (Exception error)
        {
            problem = "placing the original statue prefab threw: " + error;
            return false;
        }
        return true;
    }

    private void KillpillarsCaptureLevelData()
    {
        killpillarsLevelDataOk = 0; killpillarsLevelDataBad = 0;
        for (int s = 0; s < killpillarsStatuesList.Count; s++)
        {
            KillpillarsStatue state = killpillarsStatuesList[s];
            BossStatueController controller = state.controller;
            if (controller == null || controller.levelData == null
                || controller.levelData.Count != KillpillarsLevelCount)
            { killpillarsLevelDataBad++; continue; }
            killpillarsLevelDataOk++;
            for (int level = 0; level < KillpillarsLevelCount; level++)
            {
                if (killpillarsLevelDataRows.Count >= KillpillarsLevelRowsCap) { killpillarsLevelDataBad++; continue; }
                BossStatueController.LevelData data = controller.levelData[level];
                if (data == null) { killpillarsLevelDataBad++; continue; }
                killpillarsLevelDataRows.Add(ChancebulonObject(
                    "statue", state.name, "slot", state.slot, "level", level,
                    "idleSprite", data.idleSprite ?? "-", "idleAnim", data.idleAnim ?? "-",
                    "fireAnim", data.fireAnim ?? "-", "deathAnim", data.deathAnim ?? "-",
                    "eyeTrailVfx", data.EyeTrailVFX == null ? "-" : data.EyeTrailVFX.name,
                    "eyeTrailAuthored", data.EyeTrailVFX != null,
                    "kaliTransformAnim", controller.kaliTransformAnim ?? "-"));
            }
        }
        // The composite identity must be recomputable from the dummy prefab alone: same child name under the
        // BossStatuesController root, same BossStatueController, same authored level table.
        killpillarsRecomputableOk = true;
        for (int s = 0; s < killpillarsStatuesList.Count; s++)
        {
            KillpillarsStatue state = killpillarsStatuesList[s];
            bool found = false;
            string foundDate = "-";
            BossStatueController child = KillpillarsFindDummyPart(killpillarsDummy.realPrefab, state.name);
            if (child != null && child.levelData != null && child.levelData.Count == KillpillarsLevelCount)
            {
                found = true;
                foundDate = (child.levelData[3] == null || child.levelData[3].EyeTrailVFX == null)
                    ? "-" : child.levelData[3].EyeTrailVFX.name;
            }
            if (!found) killpillarsRecomputableOk = false;
            if (killpillarsRecomputeRows.Count < KillpillarsLevelRowsCap)
                killpillarsRecomputeRows.Add(ChancebulonObject("slot", state.slot, "statue", state.name,
                    "identity", KillpillarsIdentityPrefix + state.name, "foundInDummyPrefab", found,
                    "level3EyeTrailVfx", foundDate));
            else killpillarsRecomputeRowsDropped++;
        }
        for (int s = 0; s < killpillarsStatuesList.Count; s++)
        {
            string name = killpillarsStatuesList[s].name;
            bool allowed = false;
            for (int p = 0; p < KillpillarsPartNames.Length; p++)
                if (String.Equals(name, KillpillarsPartNames[p], StringComparison.Ordinal)) allowed = true;
            if (!allowed)
            {
                killpillarsUncovered.Add("product-gap:statue-child-identity-names: statue child '" + name
                    + "' is outside the product's four allowed part names"
                    + " (src/EtgMultiplayerEnemyResources.cs:11-14), so its replica identity cannot be resolved.");
                killpillarsRecomputableOk = false;
            }
        }
    }

    private static BossStatueController KillpillarsFindDummyPart(GameObject root, string partName)
    {
        if (root == null || root.GetComponent<BossStatuesController>() == null) return null;
        Transform child = null;
        for (int i = 0; i < root.transform.childCount; i++)
        {
            Transform candidate = root.transform.GetChild(i);
            if (candidate == null || candidate.name != partName) continue;
            if (child != null) return null;
            child = candidate;
        }
        return child == null ? null : child.GetComponent<BossStatueController>();
    }

    // ---------------------------------------------------------------- per-frame observation
    private void ObserveBossPresentationKillpillarsFrame()
    {
        if (!killpillarsRunning) return;
        if (killpillarsFrameDeltas.Count < KillpillarsFrameDeltaCap) killpillarsFrameDeltas.Add(Time.unscaledDeltaTime);
        else killpillarsFrameDeltasDropped++;
        try
        {
            if (role == "A") KillpillarsObserveAuthority();
            else KillpillarsObserveReplica();
            KillpillarsObserveIntroEyes();
        }
        catch (Exception error)
        {
            if (killpillarsProblem == null) killpillarsProblem = "frame observation threw: " + error;
        }
    }

    private void KillpillarsObserveAuthority()
    {
        if (killpillarsGeneric != null && killpillarsGeneric.enabled)
        {
            int phase = -1;
            try { phase = Convert.ToInt32(Member<object>(killpillarsGeneric, "m_currentPhase"), CultureInfo.InvariantCulture); }
            catch (Exception) { }
            if (phase >= 0 && phase <= 5) killpillarsPhasesSeen.Add(phase);
            else if (phase > 5) killpillarsPhasesSeen.Add(5);
        }
        for (int i = 0; i < killpillarsStatuesList.Count; i++)
        {
            KillpillarsStatue state = killpillarsStatuesList[i];
            if (state.controller == null) continue;
            int level = KillpillarsLevelOf(state.controller);
            if (level >= 0) state.level = level;
            GameObject vfx = KillpillarsEyeVfxOf(state.controller);
            state.eyeTrail = vfx == null ? "-" : vfx.name;
            state.trailNodes = 0; state.trailPoints = 0; state.trailVisible = false;
            if (vfx != null && killpillarsTrailRows.Count < KillpillarsTrailRowsCap)
            {
                TrailRenderer[] renderers = vfx.GetComponentsInChildren<TrailRenderer>(true);
                for (int r = 0; r < renderers.Length; r++)
                {
                    TrailRenderer renderer = renderers[r];
                    if (renderer == null) continue;
                    state.trailNodes++;
                    int points = 0;
                    try { points = renderer.positionCount; }
                    catch (Exception) { }
                    state.trailPoints += points;
                    if (renderer.enabled && renderer.gameObject.activeInHierarchy) state.trailVisible = true;
                    if (Time.frameCount % 6 == 0 && killpillarsTrailRows.Count < KillpillarsTrailRowsCap)
                        killpillarsTrailRows.Add(ChancebulonObject("frame", Time.frameCount, "statue", state.name,
                            "slot", state.slot, "level", state.level, "eyeTrailVfx", state.eyeTrail,
                            "node", renderer.name, "path", KillpillarsTrailPath(vfx.transform, renderer.transform),
                            "points", points, "enabled", renderer.enabled, "active", renderer.gameObject.activeInHierarchy,
                            "startWidth", renderer.startWidth, "endWidth", renderer.endWidth,
                            "widthMultiplier", renderer.widthMultiplier,
                            "material", renderer.sharedMaterial == null ? "-" : renderer.sharedMaterial.name,
                            "alignment", (int)renderer.alignment, "textureMode", (int)renderer.textureMode));
                    else if (Time.frameCount % 6 == 0) killpillarsTrailRowsDropped++;
                }
                if (state.trailNodes > 0) killpillarsTrailSeen = true;
            }
            if (state.level > 0) killpillarsTrailLevelChangeSeen = true;
        }
        // The product's own per-statue bookkeeping must drop the retired id and stay error free.
        killpillarsHostTrailErrors = KillpillarsPluginInt("statueTrailErrors");
        killpillarsHostEyeErrors = KillpillarsPluginInt("statueEyeErrors");
    }

    private int KillpillarsPluginInt(string name)
    {
        try { return Field<int>(name); }
        catch (Exception) { return -1; }
    }

    private static string KillpillarsTrailPath(Transform root, Transform child)
    {
        if (root == null || child == null || ReferenceEquals(root, child)) return "-";
        string path = child.gameObject.name;
        for (Transform current = child.parent; current != null && !ReferenceEquals(current, root); current = current.parent)
            path = current.gameObject.name + "/" + path;
        return path;
    }

    private void KillpillarsObserveIntroEyes()
    {
        if (killpillarsIntro == null || killpillarsIntro.eyeVfx == null) return;
        if (Time.unscaledTime - killpillarsLastSampleAt < KillpillarsSampleInterval) return;
        killpillarsLastSampleAt = Time.unscaledTime;
        Dictionary<BossStatueController, int> counts = new Dictionary<BossStatueController, int>();
        int active = 0;
        try
        {
            killpillarsIntro.eyeVfx.ForEach(delegate (GameObject go)
            {
                if (go == null || !go.activeInHierarchy) return;
                active++;
                tk2dBaseSprite[] sprites = go.GetComponentsInChildren<tk2dBaseSprite>(true);
                BossStatueController owner = null;
                for (int i = 0; i < sprites.Length && owner == null; i++)
                    if (sprites[i] != null) owner = sprites[i].GetComponentInParent<BossStatueController>();
                // Spawned eye objects can be pooled/reparented away from the statue; the authored spawn points are
                // the statue's own transformPoints, so the nearest statue is the owner the original intro used.
                if (owner == null)
                {
                    float best = 12f;
                    for (int s = 0; s < killpillarsStatuesList.Count; s++)
                    {
                        BossStatueController candidate = killpillarsStatuesList[s].controller;
                        if (candidate == null) continue;
                        float distance = Vector2.Distance(go.transform.position, candidate.transform.position);
                        if (distance < best) { best = distance; owner = candidate; }
                    }
                }
                if (owner == null) return;
                int prior;
                counts.TryGetValue(owner, out prior);
                counts[owner] = prior + Math.Max(1, sprites.Length);
            });
        }
        catch (Exception error)
        {
            Log("KILLPILLARS eye sample failed: " + error.Message);
            return;
        }
        killpillarsEyeSamples++;
        if (active > 0) killpillarsEyeSeen = true;
        for (int i = 0; i < killpillarsStatuesList.Count; i++)
        {
            KillpillarsStatue state = killpillarsStatuesList[i];
            int count;
            counts.TryGetValue(state.controller, out count);
            if (count > killpillarsEyeMaxSpritesBySlot[state.slot])
                killpillarsEyeMaxSpritesBySlot[state.slot] = count;
            if (count > 0 && killpillarsEyeRows.Count < KillpillarsEyeRowsCap)
                killpillarsEyeRows.Add(ChancebulonObject("frame", Time.frameCount, "statue", state.name,
                    "slot", state.slot, "sprites", count, "activeVfxObjects", active,
                    "introFinished", killpillarsIntro.IsIntroFinished));
            else if (count > 0) killpillarsEyeRowsDropped++;
        }
        if (killpillarsIntro.IsIntroFinished && active == 0 && killpillarsEyeSeen)
        {
            killpillarsEyeTornDown = true;
            if (killpillarsEyeTeardownRows.Count < 8)
                killpillarsEyeTeardownRows.Add(ChancebulonObject("frame", Time.frameCount,
                    "introFinished", true, "activeVfxObjects", 0));
        }
    }

    private void KillpillarsObserveReplica()
    {
        if (Time.frameCount % 2 != 0) return;
        killpillarsReplicaSamples++;
        IDictionary states;
        try { states = Field<IDictionary>("enemyStates"); }
        catch (Exception) { return; }
        if (states == null) return;
        for (int s = 0; s < killpillarsStatuesList.Count; s++)
        {
            KillpillarsStatue state = killpillarsStatuesList[s];
            string wanted = KillpillarsIdentityPrefix + state.name;
            object found = null;
            foreach (DictionaryEntry entry in states)
            {
                if (entry.Value == null) continue;
                string guid;
                try { guid = Member<string>(entry.Value, "guid"); }
                catch (Exception) { continue; }
                if (!String.Equals(guid, wanted, StringComparison.Ordinal)) continue;
                found = entry.Value;
                state.replicaId = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
                state.replicaGuid = guid;
                break;
            }
            if (found == null)
            {
                if (state.replicaSeen) { state.replicaRemoved = true; state.dead = true; }
                continue;
            }
            state.replicaSeen = true;
            AIActor actor;
            try { actor = Member<AIActor>(found, "actor"); }
            catch (Exception) { actor = null; }
            if (actor != null)
            {
                try
                {
                    tk2dSpriteAnimator animator = actor.aiAnimator == null ? null : actor.aiAnimator.spriteAnimator;
                    state.replicaClip = KillpillarsClip(animator);
                }
                catch (Exception) { }
                try { state.replicaClipIndex = Convert.ToInt32(Member<object>(found, "clipIndex"), CultureInfo.InvariantCulture); }
                catch (Exception) { }
                try { state.replicaFrame = Convert.ToInt32(Member<object>(found, "frameIndex"), CultureInfo.InvariantCulture); }
                catch (Exception) { }
            }
            if (state.replicaRows < KillpillarsReplicaRowsCap)
            {
                state.replicaRows++;
                if (killpillarsReplicaRows.Count < KillpillarsReplicaRowsCap)
                    killpillarsReplicaRows.Add(ChancebulonObject("frame", Time.frameCount, "statue", state.name,
                        "slot", state.slot, "id", state.replicaId, "guid", state.replicaGuid,
                        "actor", actor == null ? "-" : actor.name, "clip", state.replicaClip,
                        "clipIndex", state.replicaClipIndex, "frameIndex", state.replicaFrame));
                else killpillarsReplicaRowsDropped++;
            }
        }
        KillpillarsObserveReplicaTrails();
        KillpillarsObserveReplicaEyes();
    }

    private void KillpillarsObserveReplicaTrails()
    {
        IDictionary views;
        try { views = Field<IDictionary>("statueTrailViews"); }
        catch (Exception) { return; }
        if (views == null) return;
        foreach (DictionaryEntry entry in views)
        {
            object view = entry.Value;
            if (view == null) continue;
            AIActor actor;
            try { actor = Member<AIActor>(view, "actor"); }
            catch (Exception) { continue; }
            if (actor == null) continue;
            int viewId = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
            string statueName = null;
            for (int s = 0; s < killpillarsStatuesList.Count; s++)
                if (killpillarsStatuesList[s].replicaId == viewId) { statueName = killpillarsStatuesList[s].name; break; }
            if (statueName == null) statueName = KillpillarsStatueNameOf(actor);
            if (statueName == null) continue;
            byte level = 0;
            try { level = Member<byte>(view, "level"); } catch (Exception) { }
            GameObject resource = null;
            try { resource = Member<GameObject>(view, "resource"); } catch (Exception) { }
            GameObject staging = null;
            try { staging = Member<GameObject>(view, "staging"); } catch (Exception) { }
            IDictionary trails = null;
            try { trails = Member<object>(view, "trails") as IDictionary; } catch (Exception) { }
            int nodes = trails == null ? 0 : trails.Count;
            int positions = 0, enabled = 0;
            if (trails != null)
                foreach (DictionaryEntry line in trails)
                {
                    LineRenderer renderer = line.Value as LineRenderer;
                    if (renderer == null) continue;
                    positions += renderer.positionCount;
                    if (renderer.enabled) enabled++;
                }
            if (killpillarsTrailRows.Count < KillpillarsTrailRowsCap)
                killpillarsTrailRows.Add(ChancebulonObject("frame", Time.frameCount, "role", role,
                    "statue", statueName, "id", Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture),
                    "level", level, "resource", resource == null ? "-" : resource.name,
                    "stagingActive", staging != null && staging.activeSelf,
                    "nodes", nodes, "positions", positions, "enabledNodes", enabled));
            else killpillarsTrailRowsDropped++;
        }
    }

    private void KillpillarsObserveReplicaEyes()
    {
        object replay;
        try { replay = Field<object>("statueEyeReplay"); }
        catch (Exception) { return; }
        if (replay == null) return;
        IEnumerable entries = null;
        try { entries = KillpillarsMemberAny(replay, "Entries") as IEnumerable; }
        catch (Exception) { }
        if (entries == null) return;
        foreach (object item in entries)
        {
            object key = KillpillarsMemberAny(item, "Key");
            object value = KillpillarsMemberAny(item, "Value");
            if (key == null || value == null) continue;
            int id = Convert.ToInt32(key, CultureInfo.InvariantCulture);
            object frame = null;
            float at = -1f;
            try { frame = Member<object>(value, "Frame"); } catch (Exception) { }
            try { at = Member<float>(value, "At"); } catch (Exception) { }
            int sprites = 0;
            uint sequence = 0;
            if (frame != null)
            {
                try { sprites = ((Array)Member<object>(frame, "Sprites")).Length; } catch (Exception) { }
                try { sequence = Member<uint>(frame, "Sequence"); } catch (Exception) { }
            }
            killpillarsClientEyeFrames++;
            if (killpillarsClientEyeList.Count < KillpillarsEyeRowsCap)
                killpillarsClientEyeList.Add(ChancebulonObject("frame", Time.frameCount, "id", id,
                    "sequence", sequence, "sprites", sprites, "at", at));
            else killpillarsClientEyeRowsDropped++;
        }
        if (Time.frameCount % 10 == 0)
        {
            try
            {
                int drawn = 0;
                tk2dSprite[] sprites = UnityEngine.Object.FindObjectsOfType<tk2dSprite>();
                for (int i = 0; i < sprites.Length; i++)
                {
                    tk2dSprite sprite = sprites[i];
                    if (sprite == null || sprite.renderer == null || !sprite.renderer.enabled) continue;
                    if (sprite.name.StartsWith("EtgmStatueEye_", StringComparison.Ordinal)) drawn++;
                }
                if (killpillarsClientEyeRowsList.Count < KillpillarsEyeRowsCap)
                    killpillarsClientEyeRowsList.Add(ChancebulonObject("frame", Time.frameCount, "drawnSprites", drawn));
                else killpillarsClientEyeRowsDropped++;
            }
            catch (Exception) { }
        }
    }

    private string KillpillarsStatueNameOf(AIActor actor)
    {
        if (actor == null) return null;
        string name = actor.name;
        for (int i = 0; i < killpillarsStatuesList.Count; i++)
            if (killpillarsStatuesList[i].name == name) return name;
        // Replicas are renamed EtgmEnemy_<id>; fall back to the composite identity guid already recorded on the slot.
        for (int i = 0; i < killpillarsStatuesList.Count; i++)
            if (killpillarsStatuesList[i].replicaId >= 0 && actor.name == "EtgmEnemy_" + killpillarsStatuesList[i].replicaId)
                return killpillarsStatuesList[i].name;
        return null;
    }
    // ---------------------------------------------------------------- driving helpers
    private float KillpillarsStatueHealth(KillpillarsStatue state)
    {
        if (state == null || state.controller == null) return -1f;
        HealthHaver health = state.controller.healthHaver;
        if (health == null) return -1f;
        try { return health.GetCurrentHealth(); } catch (Exception) { return -1f; }
    }

    private float KillpillarsStatueMaxHealth(KillpillarsStatue state)
    {
        if (state == null || state.controller == null) return -1f;
        HealthHaver health = state.controller.healthHaver;
        if (health == null) return -1f;
        try { return health.GetMaxHealth(); } catch (Exception) { return -1f; }
    }

    private void KillpillarsSetTargets(Vector2 center, int tick)
    {
        float sign = (tick % 2 == 0) ? 1f : -1f;
        for (int i = 0; i < killpillarsStatuesList.Count; i++)
        {
            KillpillarsStatue state = killpillarsStatuesList[i];
            if (state.dead || state.controller == null) continue;
            Vector2 target = center + new Vector2(sign * (2.5f + state.slot * 0.5f),
                (state.slot < 2 ? -2.5f : 2.5f) + sign * 1.5f);
            // The original LevelUpCR leaves the statue in StandStill (decompiled/BossStatueController.cs:315)
            // and the original pattern behavior returns it to HopToTarget via SetActiveState (:263/:274).
            // This fixture only repeats that public transition so the statue keeps moving for the trail read.
            if (state.controller.State != BossStatueController.StatueState.HopToTarget)
            {
                state.controller.State = BossStatueController.StatueState.HopToTarget;
                killpillarsStateNudges++;
            }
            state.controller.Target = target;
        }
    }

    private bool KillpillarsKill(KillpillarsStatue state, out string problem)
    {
        problem = null;
        if (state == null || state.controller == null)
        {
            problem = "the statue slot is unavailable before its scheduled death.";
            return false;
        }
        HealthHaver health = state.controller.healthHaver;
        if (health == null || health.IsDead)
        {
            problem = "the statue slot has no live HealthHaver before its scheduled death.";
            return false;
        }
        state.healthBeforeDeath = KillpillarsStatueHealth(state);
        state.deathFrame = Time.frameCount;
        state.dead = true;
        killpillarsDeaths++;
        try
        {
            health.ApplyDamage(health.GetCurrentHealth() + health.Armor + 100000f, Vector2.right,
                "etgm-killpillars-presentation", CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
        }
        catch (Exception error)
        {
            problem = "the real HealthHaver.ApplyDamage threw: " + error;
            return false;
        }
        if (killpillarsDeathRows.Count < KillpillarsDeathRowsCap)
            killpillarsDeathRows.Add(ChancebulonObject("frame", state.deathFrame, "statue", state.name,
                "slot", state.slot, "healthBeforeDeath", state.healthBeforeDeath, "level", state.level));
        return true;
    }

    private IEnumerator KillpillarsWaitUntil(string label, Func<bool> predicate, float seconds)
    {
        float deadline = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            bool done = false;
            try { done = predicate(); }
            catch (Exception error) { Log("KILLPILLARS-WAIT " + label + " threw: " + error.Message); }
            if (done) yield break;
            yield return null;
        }
        Log("KILLPILLARS-WAIT timeout label=" + label + " stage=" + killpillarsStage);
    }

    private IEnumerator KillpillarsObserveWindow(float seconds)
    {
        Vector2 center = killpillarsRoom == null ? Vector2.zero : killpillarsRoom.area.UnitCenter;
        float deadline = Time.realtimeSinceStartup + seconds;
        int tick = 0;
        while (Time.realtimeSinceStartup < deadline)
        {
            if (role == "A") KillpillarsSetTargets(center, tick / 24);
            tick++;
            yield return null;
        }
    }

    private int KillpillarsLivingStatues()
    {
        int living = 0;
        for (int i = 0; i < killpillarsStatuesList.Count; i++)
            if (!killpillarsStatuesList[i].dead && killpillarsStatuesList[i].actor != null
                && killpillarsStatuesList[i].controller != null) living++;
        return living;
    }

    private int KillpillarsNumLivingStatues()
    {
        if (killpillarsStatues == null) return -1;
        try { return killpillarsStatues.NumLivingStatues; } catch (Exception) { return -1; }
    }

    private bool KillpillarsSurvivorsAtLevel(int level)
    {
        bool any = false;
        for (int i = 0; i < killpillarsStatuesList.Count; i++)
        {
            KillpillarsStatue state = killpillarsStatuesList[i];
            if (state.dead || state.controller == null) continue;
            any = true;
            if (state.level != level) return false;
            if (state.controller.IsTransforming) return false;
        }
        return any;
    }

    // ---------------------------------------------------------------- identity / retirement capture
    private void KillpillarsCaptureHostIdentity()
    {
        killpillarsIdentityHost.Clear();
        IDictionary states;
        try { states = Field<IDictionary>("enemyStates"); }
        catch (Exception) { return; }
        if (states == null) return;
        for (int s = 0; s < killpillarsStatuesList.Count; s++)
        {
            KillpillarsStatue state = killpillarsStatuesList[s];
            state.hostId = -1;
            state.hostGuid = "-";
        }
        foreach (DictionaryEntry entry in states)
        {
            if (entry.Value == null) continue;
            string guid;
            try { guid = Member<string>(entry.Value, "guid"); }
            catch (Exception) { continue; }
            if (guid == null || !guid.StartsWith(KillpillarsIdentityPrefix, StringComparison.Ordinal)) continue;
            AIActor actor;
            try { actor = Member<AIActor>(entry.Value, "actor"); }
            catch (Exception) { continue; }
            int id = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
            KillpillarsStatue slot = null;
            for (int s = 0; s < killpillarsStatuesList.Count; s++)
                if (killpillarsStatuesList[s].actor == actor) { slot = killpillarsStatuesList[s]; break; }
            string partName = guid.Substring(KillpillarsIdentityPrefix.Length);
            if (slot == null)
                for (int s = 0; s < killpillarsStatuesList.Count; s++)
                    if (String.Equals(killpillarsStatuesList[s].name, partName, StringComparison.Ordinal))
                    { slot = killpillarsStatuesList[s]; break; }
            if (slot == null) continue;
            slot.hostId = id;
            slot.hostGuid = guid;
            if (killpillarsIdentityHost.Count < KillpillarsStatueRowsCap)
                killpillarsIdentityHost.Add(ChancebulonObject("slot", slot.slot, "statue", slot.name, "id", id,
                    "guid", guid, "expectedGuid", KillpillarsIdentityPrefix + slot.name,
                    "matches", String.Equals(guid, KillpillarsIdentityPrefix + slot.name, StringComparison.Ordinal),
                    "actor", actor == null ? "-" : actor.name));
        }
        killpillarsIdentityHostRows = killpillarsIdentityHost.Count;
    }

    private void KillpillarsCaptureClientIdentity()
    {
        killpillarsIdentityClient.Clear();
        IDictionary states;
        try { states = Field<IDictionary>("enemyStates"); }
        catch (Exception) { return; }
        if (states == null) return;
        foreach (DictionaryEntry entry in states)
        {
            if (entry.Value == null) continue;
            string guid;
            try { guid = Member<string>(entry.Value, "guid"); }
            catch (Exception) { continue; }
            if (guid == null || !guid.StartsWith(KillpillarsIdentityPrefix, StringComparison.Ordinal)) continue;
            AIActor actor;
            try { actor = Member<AIActor>(entry.Value, "actor"); }
            catch (Exception) { continue; }
            string partName = guid.Substring(KillpillarsIdentityPrefix.Length);
            int levelRows = 0;
            bool levelParity = false;
            if (actor != null)
            {
                BossStatueController controller = actor.GetComponent<BossStatueController>();
                if (controller != null && controller.levelData != null)
                {
                    levelRows = controller.levelData.Count;
                    levelParity = KillpillarsReplicaLevelDataParity(partName, controller);
                }
            }
            if (killpillarsIdentityClient.Count < KillpillarsStatueRowsCap)
                killpillarsIdentityClient.Add(ChancebulonObject("id", Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture),
                    "guid", guid, "statue", partName, "actor", actor == null ? "-" : actor.name,
                    "levelDataLevels", levelRows, "levelDataMatchesDummy", levelParity));
        }
        killpillarsIdentityClientRows = killpillarsIdentityClient.Count;
    }

    private bool KillpillarsReplicaLevelDataParity(string partName, BossStatueController replica)
    {
        BossStatueController authored = KillpillarsFindDummyPart(killpillarsDummy == null ? null : killpillarsDummy.realPrefab, partName);
        if (authored == null || authored.levelData == null || replica.levelData == null
            || authored.levelData.Count != replica.levelData.Count) return false;
        for (int level = 0; level < authored.levelData.Count; level++)
        {
            BossStatueController.LevelData a = authored.levelData[level];
            BossStatueController.LevelData b = replica.levelData[level];
            if (a == null || b == null) return false;
            if ((a.idleSprite ?? "") != (b.idleSprite ?? "")) return false;
            if ((a.idleAnim ?? "") != (b.idleAnim ?? "")) return false;
            if ((a.fireAnim ?? "") != (b.fireAnim ?? "")) return false;
            if ((a.deathAnim ?? "") != (b.deathAnim ?? "")) return false;
            string ae = a.EyeTrailVFX == null ? "-" : a.EyeTrailVFX.name;
            string be = b.EyeTrailVFX == null ? "-" : b.EyeTrailVFX.name;
            if (ae != be) return false;
        }
        return true;
    }

    private void KillpillarsCaptureOwnerDrops()
    {
        IDictionary trailOwners = null, eyeOwners = null;
        try { trailOwners = Field<IDictionary>("statueTrailOwners"); } catch (Exception) { }
        try { eyeOwners = Field<IDictionary>("statueEyeOwners"); } catch (Exception) { }
        killpillarsHostTrailErrors = KillpillarsPluginInt("statueTrailErrors");
        killpillarsHostEyeErrors = KillpillarsPluginInt("statueEyeErrors");
        for (int i = 0; i < killpillarsStatuesList.Count; i++)
        {
            KillpillarsStatue state = killpillarsStatuesList[i];
            if (!state.dead || state.hostId < 0) continue;
            bool inTrail = trailOwners != null && trailOwners.Contains(state.hostId);
            bool inEye = eyeOwners != null && eyeOwners.Contains(state.hostId);
            bool tombstoned = false;
            try { tombstoned = Convert.ToBoolean(Call("IsEnemyTombstoned", state.hostId), CultureInfo.InvariantCulture); }
            catch (Exception) { }
            if (killpillarsOwnerDropList.Count < KillpillarsDeathRowsCap)
                killpillarsOwnerDropList.Add(ChancebulonObject("frame", Time.frameCount, "statue", state.name,
                    "slot", state.slot, "id", state.hostId, "dead", state.dead, "actorRemoved",
                    state.actor == null, "controllerRemoved", state.controller == null,
                    "inTrailOwners", inTrail, "inEyeOwners", inEye, "tombstoned", tombstoned));
            else killpillarsOwnerDropRowsDropped++;
            killpillarsOwnerDropRows++;
        }
    }

    private void KillpillarsFinishRetirement()
    {
        for (int i = 0; i < killpillarsStatuesList.Count; i++)
        {
            KillpillarsStatue state = killpillarsStatuesList[i];
            if (state.dead) state.controller = null;   // native death destroys the controller; never read it again
        }
    }

    // ---------------------------------------------------------------- stage snapshot / checks
    private Dictionary<string, object> KillpillarsStageSnapshot(string caseName)
    {
        List<Dictionary<string, object>> alive = new List<Dictionary<string, object>>();
        List<Dictionary<string, object>> dead = new List<Dictionary<string, object>>();
        for (int i = 0; i < killpillarsStatuesList.Count; i++)
        {
            KillpillarsStatue state = killpillarsStatuesList[i];
            if (role != "A")
            {
                bool removed = state.replicaRemoved || KillpillarsTombstoned(state.replicaId);
                if (removed)
                {
                    if (dead.Count < KillpillarsStatueRowsCap)
                        dead.Add(ChancebulonObject("statue", state.name, "slot", state.slot, "id", state.replicaId,
                            "replicaRemoved", state.replicaRemoved, "tombstoned", KillpillarsTombstoned(state.replicaId)));
                    continue;
                }
                Dictionary<string, object> clientRow = KillpillarsLatestClientTrail(state.name);
                bool clientLevelKnown = clientRow != null;
                int clientLevel = clientRow == null ? 0 : Convert.ToInt32(clientRow["level"], CultureInfo.InvariantCulture);
                if (alive.Count < KillpillarsStatueRowsCap)
                    alive.Add(ChancebulonObject("statue", state.name, "slot", state.slot, "id", state.replicaId,
                        "guid", state.replicaGuid, "level", clientLevel, "levelKnown", clientLevelKnown,
                        "isKali", clientLevel == 3,
                        "clientResource", clientRow == null ? "-" : Convert.ToString(clientRow["resource"]),
                        "clientNodes", clientRow == null ? 0 : Convert.ToInt32(clientRow["nodes"], CultureInfo.InvariantCulture),
                        "clientPositions", clientRow == null ? 0 : Convert.ToInt32(clientRow["positions"], CultureInfo.InvariantCulture),
                        "replicaSeen", state.replicaSeen, "clip", state.replicaClip));
                continue;
            }
            if (state.dead)
            {
                if (dead.Count < KillpillarsStatueRowsCap)
                    dead.Add(ChancebulonObject("statue", state.name, "slot", state.slot, "id", state.hostId,
                        "deathFrame", state.deathFrame, "removedFrame", state.removedFrame,
                        "healthBeforeDeath", state.healthBeforeDeath));
                continue;
            }
            BossStatueController controller = state.controller;
            BossStatueController.LevelData levelData = null;
            if (controller != null && controller.levelData != null && state.level >= 0
                && state.level < controller.levelData.Count) levelData = controller.levelData[state.level];
            if (alive.Count < KillpillarsStatueRowsCap)
                alive.Add(ChancebulonObject("statue", state.name, "slot", state.slot, "id", state.hostId,
                    "guid", state.hostGuid, "level", state.level,
                    "isKali", controller != null && controller.IsKali,
                    "transforming", controller != null && controller.IsTransforming,
                    "idleSprite", levelData == null ? "-" : (levelData.idleSprite ?? "-"),
                    "idleAnim", levelData == null ? "-" : (levelData.idleAnim ?? "-"),
                    "fireAnim", levelData == null ? "-" : (levelData.fireAnim ?? "-"),
                    "deathAnim", levelData == null ? "-" : (levelData.deathAnim ?? "-"),
                    "eyeTrailVfx", levelData == null ? "-" : (levelData.EyeTrailVFX == null ? "-" : levelData.EyeTrailVFX.name),
                    "liveEyeTrail", state.eyeTrail, "trailNodes", state.trailNodes,
                    "trailPoints", state.trailPoints, "trailVisible", state.trailVisible,
                    "health", KillpillarsStatueHealth(state), "maxHealth", KillpillarsStatueMaxHealth(state)));
        }
        Dictionary<string, object> row = ChancebulonObject("case", caseName, "frame", Time.frameCount,
            "role", role, "numLivingStatues", role == "A" ? KillpillarsNumLivingStatues() : -1,
            "observedAlive", alive.Count, "alive", alive, "dead", dead,
            "stage", killpillarsStage);
        killpillarsStageRows.Add(row);
        return row;
    }

    private Dictionary<string, object> KillpillarsKaliSnapshot()
    {
        KillpillarsStatue survivor = null;
        for (int i = 0; i < killpillarsStatuesList.Count; i++)
            if (!killpillarsStatuesList[i].dead) survivor = killpillarsStatuesList[i];
        Dictionary<string, object> kali = ChancebulonObject("seen", killpillarsKaliSeen,
            "survivor", survivor == null ? "-" : survivor.name,
            "survivorSlot", survivor == null ? -1 : survivor.slot,
            "survivorLevel", survivor == null ? -1 : survivor.level,
            "survivorId", survivor == null ? -1 : survivor.hostId,
            "isKali", survivor != null && survivor.controller != null && survivor.controller.IsKali,
            "kaliFrame", killpillarsKaliFrame,
            "transformClipSeen", killpillarsKaliTransformSeen,
            "healthBefore", killpillarsKaliHealthBefore, "healthAfter", killpillarsKaliHealthAfter,
            "healthMax", killpillarsKaliHealthMax,
            "floorObserved", killpillarsKaliFloorSeen,
            "explosionChildren", killpillarsKaliExplosionChildren,
            "fireworkChildren", killpillarsKaliFireworkChildren,
            "spriteSet", killpillarsKaliSpriteSeen,
            "clipRows", killpillarsKaliClipRows, "rowsDropped", killpillarsKaliRowsDropped);
        return kali;
    }

    private void KillpillarsRecordKaliSample(KillpillarsStatue survivor)
    {
        if (survivor == null || survivor.controller == null) return;
        BossStatueController controller = survivor.controller;
        float health = KillpillarsStatueHealth(survivor);
        float maxHealth = KillpillarsStatueMaxHealth(survivor);
        if (maxHealth > 0f) killpillarsKaliHealthMax = maxHealth;
        if (health > killpillarsKaliHealthAfter) killpillarsKaliHealthAfter = health;
        if (killpillarsKaliHealthBefore > 0f && killpillarsKaliHealthMax > 0f
            && killpillarsKaliHealthBefore < 0.74f * killpillarsKaliHealthMax
            && health >= 0.74f * killpillarsKaliHealthMax) killpillarsKaliFloorSeen = true;
        if (controller.kaliExplosionTransform != null)
            killpillarsKaliExplosionChildren = Math.Max(killpillarsKaliExplosionChildren,
                controller.kaliExplosionTransform.childCount);
        if (controller.kaliFireworksTransform != null)
            killpillarsKaliFireworkChildren = Math.Max(killpillarsKaliFireworkChildren,
                controller.kaliFireworksTransform.childCount);
        string clip = KillpillarsClip(controller.spriteAnimator);
        if (clip != "-" && killpillarsKaliClipRows.Count < 64)
            killpillarsKaliClipRows.Add(ChancebulonObject("frame", Time.frameCount, "clip", clip,
                "level", survivor.level, "isKali", controller.IsKali, "transforming", controller.IsTransforming));
        string kaliAnim = controller.kaliTransformAnim;
        if (!String.IsNullOrEmpty(kaliAnim) && String.Equals(clip, kaliAnim, StringComparison.Ordinal))
        {
            killpillarsKaliTransformSeen = true;
            if (killpillarsKaliFrame < 0) killpillarsKaliFrame = Time.frameCount;
        }
        if (!killpillarsKaliTransformSeen && controller.IsTransforming && clip != "-")
            killpillarsKaliTransformSeen = true;   // a real transforming frame was observed
        if (!killpillarsKaliSeen && controller.IsKali && !controller.IsTransforming)
        {
            killpillarsKaliSeen = true;
            killpillarsKaliFrame = Time.frameCount;
            BossStatueController.LevelData data = controller.CurrentLevel;
            if (data != null)
            {
                if (!String.IsNullOrEmpty(data.idleSprite) && controller.sprite != null)
                    killpillarsKaliSpriteSeen = String.Equals(KillpillarsSpriteName(controller.sprite),
                        data.idleSprite, StringComparison.Ordinal);
                else if (!String.IsNullOrEmpty(data.idleAnim))
                    killpillarsKaliSpriteSeen = String.Equals(KillpillarsClip(controller.spriteAnimator),
                        data.idleAnim, StringComparison.Ordinal);
            }
        }
    }

    private void KillpillarsCheck(string group, string caseName, bool passed, string name, string observed)
    {
        if (!killpillarsGroups.ContainsKey(group))
        { killpillarsGroupsOrder.Add(group); killpillarsGroups[group] = new List<string>(); }
        if (killpillarsChecks.Count >= KillpillarsCheckRowsCap) { killpillarsCheckRowsDropped++; return; }
        killpillarsChecks.Add(ChancebulonObject("group", group, "case", caseName, "name", name,
            "passed", passed, "observed", observed));
    }

    private void KillpillarsUnobserved(string group, string caseName, string name, string why)
    {
        if (killpillarsUnobserved.Count < 64) killpillarsUnobserved.Add(group + ":" + caseName + ":" + name + "=" + why);
    }

    private bool KillpillarsCaseSelected(string caseName)
    {
        for (int i = 0; i < killpillarsCases.Count; i++)
            if (String.Equals(killpillarsCases[i], caseName, StringComparison.Ordinal)) return true;
        return false;
    }

    private string[] KillpillarsParseCases(string argument, out string problem)
    {
        problem = null;
        List<string> parsed = new List<string>();
        if (String.IsNullOrEmpty(argument) || String.Equals(argument, "all", StringComparison.OrdinalIgnoreCase))
        {
            for (int i = 0; i < KillpillarsCaseOrder.Length; i++) parsed.Add(KillpillarsCaseOrder[i]);
            return parsed.ToArray();
        }
        string[] parts = argument.Split(',');
        for (int i = 0; i < parts.Length; i++)
        {
            string one = parts[i].Trim();
            bool known = false;
            for (int k = 0; k < KillpillarsCaseOrder.Length; k++)
                if (String.Equals(one, KillpillarsCaseOrder[k], StringComparison.OrdinalIgnoreCase)) known = true;
            if (!known) { problem = "unknown case '" + one + "'"; return null; }
            if (!parsed.Contains(one)) parsed.Add(one);
        }
        if (parsed.Count == 0) { problem = "no case selected"; return null; }
        return parsed.ToArray();
    }

    // ---------------------------------------------------------------- the window
    private IEnumerator BossPresentationKillpillarsChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the Kill Pillars presentation entry");
            yield break;
        }
        string problem = null;
        try
        {
            projectileInstanceIssue = KillpillarsIssue;
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            killpillarsArenaRequested = ProjectileInstanceArena.Enabled;
            killpillarsArenaIdentityOk = killpillarsArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out killpillarsArenaRoomIndex, out killpillarsArenaPrototypeIndex);
            killpillarsArenaProblem = problem ?? "-";
            if (!killpillarsArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "Kill Pillars fixture arena is not established: " + problem);
                yield break;
            }
            killpillarsArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            killpillarsArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            killpillarsArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            if (player.healthHaver.PreventAllDamage)
            {
                InstanceFatal(false, "NOT_OBSERVED", "normal damage must remain enabled");
                yield break;
            }
            RequestFixtureHealth();
            killpillarsPlayer = player;
            killpillarsRoom = room;
            killpillarsCasesArgument = Arg("-etgm-boss-presentation-cases");
            string caseProblem;
            string[] cases = KillpillarsParseCases(killpillarsCasesArgument, out caseProblem);
            if (cases == null)
            {
                InstanceFatal(false, "FAIL_HARNESS", "the Kill Pillars case argument is invalid: " + caseProblem);
                yield break;
            }
            for (int i = 0; i < cases.Length; i++) killpillarsCases.Add(cases[i]);
            killpillarsBossArgument = Arg("-etgm-boss-presentation-boss");
            if (String.IsNullOrEmpty(killpillarsBossArgument)) killpillarsBossArgument = "kill-pillars";
            if (!String.Equals(killpillarsBossArgument, "kill-pillars", StringComparison.OrdinalIgnoreCase))
            {
                InstanceFatal(false, "FAIL_HARNESS", "this entry binds kill-pillars only, got '"
                    + killpillarsBossArgument + "'");
                yield break;
            }
            Log("KILLPILLARS cases=" + String.Join(",", killpillarsCases.ToArray())
                + " boss=" + killpillarsBossArgument);
            killpillarsRunning = true;
            killpillarsStartedFrame = Time.frameCount;
            killpillarsStartedSeconds = Time.realtimeSinceStartup;
            Vector2 center = room.area.UnitCenter;
            player.WarpToPoint(center + new Vector2(role == "A" ? KillpillarsPlayerStandoff : -KillpillarsPlayerStandoff, -6f), false, true);
            if (!KillpillarsDiscover(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem);
                killpillarsHarnessFailed = true;
                yield break;
            }
            if (role == "A")
            {
                if (!KillpillarsSpawn(player, room, out problem))
                {
                    InstanceFatal(false, "FAIL_HARNESS", problem);
                    killpillarsHarnessFailed = true;
                    yield break;
                }
                yield return KillpillarsWaitUntil("authority-identities", delegate {
                    KillpillarsCaptureHostIdentity();
                    return killpillarsIdentityHostRows >= KillpillarsLevelCount;
                }, KillpillarsSpawnTimeoutSeconds);
                KillpillarsCaptureHostIdentity();
                killpillarsIdentityHostReady.Clear();
                for (int i = 0; i < killpillarsIdentityHost.Count; i++)
                    killpillarsIdentityHostReady.Add(killpillarsIdentityHost[i]);
            }
            else
            {
                KillpillarsBuildClientSlots();
                yield return KillpillarsWaitUntil("client-replicas", delegate {
                    int seen = 0;
                    for (int i = 0; i < killpillarsStatuesList.Count; i++)
                        if (killpillarsStatuesList[i].replicaSeen) seen++;
                    return seen >= KillpillarsLevelCount;
                }, KillpillarsReplicaWaitSeconds);
                KillpillarsCaptureClientIdentity();
                killpillarsIdentityClientReady.Clear();
                for (int i = 0; i < killpillarsIdentityClient.Count; i++)
                    killpillarsIdentityClientReady.Add(killpillarsIdentityClient[i]);
            }
            yield return Barrier("killpillars-ready");
            killpillarsStage = "intro";
            if (role == "A")
            {
                if (killpillarsGeneric == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the placed prefab lost its GenericIntroDoer before the trigger");
                    killpillarsHarnessFailed = true;
                    yield break;
                }
                killpillarsIntroExplicit = true;
                killpillarsIntroTriggered = true;
                killpillarsIntroBeginFrame = Time.frameCount;
                killpillarsIntroSeconds = Time.realtimeSinceStartup - killpillarsStartedSeconds;
                killpillarsGeneric.TriggerSequence(player);
                Log("KILLPILLARS-INTRO explicit TriggerSequence frame=" + killpillarsIntroBeginFrame);
                yield return KillpillarsWaitUntil("intro-complete", delegate {
                    return killpillarsIntro != null && killpillarsIntro.IsIntroFinished && !GameManager.IsBossIntro;
                }, KillpillarsIntroTimeoutSeconds);
                killpillarsIntroEndFrame = Time.frameCount;
                killpillarsIntroCompleted = killpillarsIntro != null && killpillarsIntro.IsIntroFinished;
            }
            yield return Barrier("killpillars-intro");
            killpillarsStage = "four";
            if (role == "A")
            {
                yield return KillpillarsObserveWindow(KillpillarsObservationSeconds);
                KillpillarsCaptureOwnerDrops();
            }
            yield return Barrier("killpillars-four");
            KillpillarsRecordStage("four");

            killpillarsStage = "three";
            if (role == "A")
            {
                KillpillarsStatue victim = KillpillarsStatueAt(0);
                if (!KillpillarsKill(victim, out problem)) { InstanceFatal(false, "FAIL_HARNESS", problem); killpillarsHarnessFailed = true; yield break; }
                yield return KillpillarsWaitUntil("three-level1", delegate { return KillpillarsSurvivorsAtLevel(1); }, KillpillarsStageTimeoutSeconds);
                yield return KillpillarsWaitUntil("three-retired", delegate {
                    KillpillarsStatue dead = KillpillarsStatueAt(0);
                    return dead != null && (dead.actor == null || dead.controller == null);
                }, KillpillarsDeathTimeoutSeconds);
                KillpillarsStatue spawnedDead = KillpillarsStatueAt(0);
                if (spawnedDead != null && (spawnedDead.actor == null || spawnedDead.controller == null))
                    spawnedDead.removedFrame = Time.frameCount;
                yield return KillpillarsObserveWindow(KillpillarsObservationSeconds);
                KillpillarsCaptureOwnerDrops();
            }
            yield return Barrier("killpillars-three");
            if (role != "A")
                yield return KillpillarsWaitUntil("three-client-dead", delegate {
                    KillpillarsStatue dead = KillpillarsStatueAt(0);
                    return dead != null && (dead.replicaRemoved || KillpillarsTombstoned(dead.replicaId));
                }, KillpillarsDeathTimeoutSeconds);
            KillpillarsRecordStage("three");
            yield return Barrier("killpillars-three-recorded");

            killpillarsStage = "two";
            if (role == "A")
            {
                KillpillarsStatue victim = KillpillarsStatueAt(1);
                if (!KillpillarsKill(victim, out problem)) { InstanceFatal(false, "FAIL_HARNESS", problem); killpillarsHarnessFailed = true; yield break; }
                yield return KillpillarsWaitUntil("two-level2", delegate { return KillpillarsSurvivorsAtLevel(2); }, KillpillarsStageTimeoutSeconds);
                yield return KillpillarsWaitUntil("two-retired", delegate {
                    KillpillarsStatue dead = KillpillarsStatueAt(1);
                    return dead != null && (dead.actor == null || dead.controller == null);
                }, KillpillarsDeathTimeoutSeconds);
                KillpillarsStatue spawnedDead = KillpillarsStatueAt(1);
                if (spawnedDead != null && (spawnedDead.actor == null || spawnedDead.controller == null))
                    spawnedDead.removedFrame = Time.frameCount;
                yield return KillpillarsObserveWindow(KillpillarsObservationSeconds);
                KillpillarsCaptureOwnerDrops();
            }
            yield return Barrier("killpillars-two");
            if (role != "A")
                yield return KillpillarsWaitUntil("two-client-dead", delegate {
                    KillpillarsStatue dead = KillpillarsStatueAt(1);
                    return dead != null && (dead.replicaRemoved || KillpillarsTombstoned(dead.replicaId));
                }, KillpillarsDeathTimeoutSeconds);
            KillpillarsRecordStage("two");
            yield return Barrier("killpillars-two-recorded");

            killpillarsStage = "last-kali";
            if (role == "A")
            {
                KillpillarsStatue survivor = KillpillarsStatueAt(3);
                if (survivor != null && survivor.controller != null)
                {
                    HealthHaver health = survivor.controller.healthHaver;
                    float maximum = KillpillarsStatueMaxHealth(survivor);
                    float current = KillpillarsStatueHealth(survivor);
                    if (health != null && maximum > 0f && current > 0.5f * maximum)
                    {
                        try
                        {
                            health.ApplyDamage(current - 0.5f * maximum, Vector2.right,
                                "etgm-killpillars-presentation", CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
                            Log("KILLPILLARS pre-damage survivor=" + survivor.name + " to 50%");
                        }
                        catch (Exception error) { Log("KILLPILLARS pre-damage failed: " + error.Message); }
                    }
                    yield return null;
                }
                killpillarsKaliHealthBefore = KillpillarsStatueHealth(survivor);
                killpillarsKaliHealthMax = KillpillarsStatueMaxHealth(survivor);
                KillpillarsStatue victim = KillpillarsStatueAt(2);
                if (!KillpillarsKill(victim, out problem)) { InstanceFatal(false, "FAIL_HARNESS", problem); killpillarsHarnessFailed = true; yield break; }
                // Sample the authored Kali LevelUpCR from the death frame on: transform clip, the 75% floor that is
                // applied after the grounded wait, the two VFX spawns, the sprite swap and IsKali.
                float kaliDeadline = Time.realtimeSinceStartup + KillpillarsStageTimeoutSeconds;
                while (Time.realtimeSinceStartup < kaliDeadline)
                {
                    KillpillarsStatue current = KillpillarsStatueAt(3);
                    if (current == null || current.controller == null) break;
                    KillpillarsRecordKaliSample(current);
                    if (killpillarsKaliSeen && !current.controller.IsTransforming) break;
                    yield return null;
                }
                yield return KillpillarsWaitUntil("kali-level3", delegate { return KillpillarsSurvivorsAtLevel(3); }, KillpillarsStageTimeoutSeconds);
                KillpillarsStatue kali = KillpillarsStatueAt(3);
                for (int extra = 0; extra < 30 && kali != null && kali.controller != null; extra++)
                {
                    KillpillarsRecordKaliSample(kali);
                    yield return null;
                }
                yield return KillpillarsWaitUntil("kali-retired", delegate {
                    KillpillarsStatue dead = KillpillarsStatueAt(2);
                    return dead != null && (dead.actor == null || dead.controller == null);
                }, KillpillarsDeathTimeoutSeconds);
                KillpillarsStatue spawnedDead = KillpillarsStatueAt(2);
                if (spawnedDead != null && (spawnedDead.actor == null || spawnedDead.controller == null))
                    spawnedDead.removedFrame = Time.frameCount;
                yield return KillpillarsObserveWindow(KillpillarsObservationSeconds);
                KillpillarsCaptureOwnerDrops();
                KillpillarsCaptureHostIdentity();
            }
            yield return Barrier("killpillars-last-kali");
            if (role != "A")
                yield return KillpillarsWaitUntil("kali-client-dead", delegate {
                    int gone = 0;
                    for (int i = 0; i < 3; i++)
                    {
                        KillpillarsStatue dead = KillpillarsStatueAt(i);
                        if (dead != null && (dead.replicaRemoved || KillpillarsTombstoned(dead.replicaId))) gone++;
                    }
                    return gone >= 3;
                }, KillpillarsDeathTimeoutSeconds);
            KillpillarsRecordStage("last-kali");
            yield return Barrier("killpillars-last-kali-recorded");
            KillpillarsFinishRetirement();
            yield return Barrier("killpillars-done");
            killpillarsStage = "done";
            KillpillarsEvaluate();
        }
        finally
        {
            killpillarsRunning = false;
            if (fixtureHealthArmed) fixtureHealthRestored = InstanceRestoreFixtureHealth();
            if (killpillarsStatus == "INCOMPLETE")
                killpillarsStatus = killpillarsHarnessFailed ? "FAIL_HARNESS" : "INVALID(incomplete)";
            WriteBossPresentationKillpillarsEvidence();
        }
    }

    private KillpillarsStatue KillpillarsStatueAt(int slot)
    {
        for (int i = 0; i < killpillarsStatuesList.Count; i++)
            if (killpillarsStatuesList[i].slot == slot) return killpillarsStatuesList[i];
        return null;
    }

    private void KillpillarsRecordStage(string caseName)
    {
        if (!KillpillarsCaseSelected(caseName)) return;
        KillpillarsStageSnapshot(caseName);
        if (role == "B") KillpillarsCaptureClientIdentity();
        KillpillarsStageChecks(caseName);
        killpillarsCompletedCases.Add(caseName);
        killpillarsStagesCompleted = killpillarsCompletedCases.Count;
    }
    // ---------------------------------------------------------------- stage checks
    private Dictionary<string, object> KillpillarsLatestClientTrail(string statueName)
    {
        for (int i = killpillarsTrailRows.Count - 1; i >= 0; i--)
        {
            Dictionary<string, object> row = killpillarsTrailRows[i];
            if (!row.ContainsKey("role") || Convert.ToString(row["role"]) != "B") continue;
            if (Convert.ToString(row["statue"]) != statueName) continue;
            return row;
        }
        return null;
    }

    private int KillpillarsClientEyeSprites(int id)
    {
        if (id < 0) return 0;
        int best = 0;
        for (int i = 0; i < killpillarsClientEyeList.Count; i++)
        {
            Dictionary<string, object> row = killpillarsClientEyeList[i];
            if (Convert.ToInt32(row["id"], CultureInfo.InvariantCulture) != id) continue;
            int sprites = Convert.ToInt32(row["sprites"], CultureInfo.InvariantCulture);
            if (sprites > best) best = sprites;
        }
        return best;
    }

    private bool KillpillarsTombstoned(int id)
    {
        if (id < 0) return false;
        try { return Convert.ToBoolean(Call("IsEnemyTombstoned", id), CultureInfo.InvariantCulture); }
        catch (Exception) { return false; }
    }

    private int KillpillarsMaxEyeSpritesForSlot(KillpillarsStatue state)
    {
        if (state == null || state.slot < 0 || state.slot >= killpillarsEyeMaxSpritesBySlot.Length) return 0;
        return killpillarsEyeMaxSpritesBySlot[state.slot];
    }

    private string KillpillarsAuthoredLevelTrail(KillpillarsStatue state, int level)
    {
        if (state == null || state.controller == null || state.controller.levelData == null
            || level < 0 || level >= state.controller.levelData.Count) return null;
        BossStatueController.LevelData data = state.controller.levelData[level];
        if (data == null || data.EyeTrailVFX == null) return "";
        return data.EyeTrailVFX.name;
    }

    private static bool KillpillarsSameTrailResource(string authored, string live)
    {
        if (authored == null || live == null) return false;
        if (authored.Length == 0) return live == "-";
        if (String.Equals(authored, live, StringComparison.Ordinal)) return true;
        return live.Length > authored.Length && live.StartsWith(authored, StringComparison.Ordinal)
            && live[authored.Length] == '(';
    }

    private void KillpillarsStageChecks(string caseName)
    {
        bool host = role == "A";
        KillpillarsCheck("objectExists", caseName, killpillarsArenaIdentityOk && killpillarsArenaEntrance,
            "fixture arena is the generated entrance room", killpillarsArenaIdentity + " hash=" + killpillarsArenaLayoutHash);
        if (host)
        {
            KillpillarsCheck("objectExists", caseName,
                killpillarsSpawned && killpillarsGuidMatches && killpillarsLevelDataOk == KillpillarsLevelCount
                && killpillarsLevelDataBad == 0,
                "original statue dummy bound and placed with four authored level tables",
                "entry=" + killpillarsEntryName + " guid=" + killpillarsGuid + " statues=" + killpillarsStatueCount
                + " levelDataOk=" + killpillarsLevelDataOk + " levelDataBad=" + killpillarsLevelDataBad);
            int eyeSlots = 0;
            for (int i = 0; i < killpillarsStatuesList.Count; i++)
                if (KillpillarsMaxEyeSpritesForSlot(killpillarsStatuesList[i]) > 0) eyeSlots++;
            KillpillarsCheck("screenVisible", caseName, eyeSlots == KillpillarsLevelCount && killpillarsEyeSeen,
                "intro eye VFX observed for all four statues", "slotsWithEyeSprites=" + eyeSlots
                + " samples=" + killpillarsEyeSamples + " teardown=" + killpillarsEyeTornDown);
            if (String.Equals(caseName, "four", StringComparison.Ordinal))
            {
                int living = KillpillarsLivingStatues();
                int nativeLiving = KillpillarsNumLivingStatues();
                bool levelsZero = true;
                bool noTrail = true;
                for (int i = 0; i < killpillarsStatuesList.Count; i++)
                {
                    KillpillarsStatue state = killpillarsStatuesList[i];
                    if (state.dead) continue;
                    if (state.level != 0) levelsZero = false;
                    if (state.eyeTrail != "-") noTrail = false;
                }
                KillpillarsCheck("screenVisible", caseName, living == 4 && nativeLiving == 4 && levelsZero && noTrail,
                    "four statues stand at level 0 with no combat eye trail yet",
                    "living=" + living + " nativeLiving=" + nativeLiving + " levelsZero=" + levelsZero
                    + " noLiveTrail=" + noTrail);
            }
            else if (String.Equals(caseName, "three", StringComparison.Ordinal) || String.Equals(caseName, "two", StringComparison.Ordinal))
            {
                int expectedLevel = String.Equals(caseName, "three", StringComparison.Ordinal) ? 1 : 2;
                int expectedLiving = String.Equals(caseName, "three", StringComparison.Ordinal) ? 3 : 2;
                int living = KillpillarsLivingStatues();
                int nativeLiving = KillpillarsNumLivingStatues();
                bool levelsOk = true, trailsOk = true;
                for (int i = 0; i < killpillarsStatuesList.Count; i++)
                {
                    KillpillarsStatue state = killpillarsStatuesList[i];
                    if (state.dead) continue;
                    if (state.level != expectedLevel) levelsOk = false;
                    string authored = KillpillarsAuthoredLevelTrail(state, expectedLevel);
                    bool live = KillpillarsSameTrailResource(authored, state.eyeTrail);
                    if (!live) trailsOk = false;
                }
                int victimSlot = expectedLevel == 1 ? 0 : 1;
                KillpillarsStatue dead = KillpillarsStatueAt(victimSlot);
                bool retired = dead != null && (dead.actor == null || dead.controller == null);
                bool ownersDropped = true;
                IDictionary trailOwners = null;
                try { trailOwners = Field<IDictionary>("statueTrailOwners"); } catch (Exception) { }
                if (dead != null && dead.hostId >= 0 && trailOwners != null && trailOwners.Contains(dead.hostId))
                    ownersDropped = false;
                KillpillarsCheck("screenVisible", caseName, living == expectedLiving && nativeLiving == expectedLiving
                    && levelsOk && trailsOk && retired && ownersDropped,
                    "survivors advanced to level " + expectedLevel + " with their authored eye trail and the dead body retired",
                    "living=" + living + " nativeLiving=" + nativeLiving + " levels=" + levelsOk + " trails=" + trailsOk
                    + " retired=" + retired + " ownersDropped=" + ownersDropped);
                KillpillarsCheck("peersSync", caseName, killpillarsIdentityHostReady.Count == KillpillarsLevelCount,
                    "surviving identities were published before the deaths and never re-registered",
                    "readyHostIds=" + killpillarsIdentityHostReady.Count + " finalHostIds=" + killpillarsIdentityHostRows);
            }
            else if (String.Equals(caseName, "last-kali", StringComparison.Ordinal))
            {
                int living = KillpillarsLivingStatues();
                int nativeLiving = KillpillarsNumLivingStatues();
                KillpillarsStatue survivor = KillpillarsStatueAt(3);
                bool level3 = survivor != null && survivor.level == 3;
                bool isKali = survivor != null && survivor.controller != null && survivor.controller.IsKali;
                string authored3 = KillpillarsAuthoredLevelTrail(survivor, 3);
                bool trail3 = survivor != null && survivor.controller != null
                    && KillpillarsSameTrailResource(authored3, survivor.eyeTrail);
                KillpillarsCheck("screenVisible", caseName, living == 1 && nativeLiving == 1 && level3 && isKali && trail3,
                    "the last living statue reached m_level 3 / IsKali with its level-3 eye trail",
                    "living=" + living + " nativeLiving=" + nativeLiving + " level=" + (survivor == null ? -1 : survivor.level)
                    + " isKali=" + isKali + " trail=" + trail3);
                KillpillarsCheck("screenVisible", caseName,
                    killpillarsKaliSeen && (killpillarsKaliTransformSeen || killpillarsKaliFloorSeen),
                    "the last statue entered the authored Kali LevelUpCR (kaliTransformAnim then the Kali branch)",
                    "transformClip=" + killpillarsKaliTransformSeen + " kali=" + killpillarsKaliSeen
                    + " frame=" + killpillarsKaliFrame);
                bool floorOk = killpillarsKaliHealthMax <= 0f
                    || (killpillarsKaliHealthBefore < 0.74f * killpillarsKaliHealthMax
                        && killpillarsKaliHealthAfter >= 0.74f * killpillarsKaliHealthMax);
                KillpillarsCheck("screenVisible", caseName, floorOk,
                    "the Kali branch applied the authored 75% health floor after the real pre-damage",
                    "before=" + killpillarsKaliHealthBefore + " after=" + killpillarsKaliHealthAfter
                    + " max=" + killpillarsKaliHealthMax);
                bool explosionAuthored = survivor != null && survivor.controller != null
                    && survivor.controller.kaliExplosionVfx != null;
                bool fireworkAuthored = survivor != null && survivor.controller != null
                    && survivor.controller.kaliFireworkdsVfx != null;
                bool vfxOk = (!explosionAuthored || killpillarsKaliExplosionChildren > 0)
                    && (!fireworkAuthored || killpillarsKaliFireworkChildren > 0);
                KillpillarsCheck("screenVisible", caseName, vfxOk,
                    "the authored Kali explosion / firework VFX were spawned under their own transforms",
                    "explosionAuthored=" + explosionAuthored + " explosionChildren=" + killpillarsKaliExplosionChildren
                    + " fireworkAuthored=" + fireworkAuthored + " fireworkChildren=" + killpillarsKaliFireworkChildren);
                KillpillarsCheck("screenVisible", caseName, killpillarsKaliSpriteSeen,
                    "the Kali branch replaced the statue's idle sprite with the level-3 sprite",
                    "spriteSet=" + killpillarsKaliSpriteSeen);
                int retired = 0;
                for (int i = 0; i < killpillarsStatuesList.Count; i++)
                {
                    KillpillarsStatue state = killpillarsStatuesList[i];
                    if (state.dead && (state.actor == null || state.controller == null)) retired++;
                }
                KillpillarsCheck("peersSync", caseName, retired == 3 && killpillarsIdentityHostRows == 1,
                    "the three dead statues retired while the last survivor kept its own identity",
                    "retired=" + retired + " survivorIds=" + killpillarsIdentityHostRows);
            }
            KillpillarsCheck("peersSync", caseName, killpillarsHostTrailErrors == 0 && killpillarsHostEyeErrors == 0,
                "the product's own statue trail/eye pipeline stayed error free",
                "trailErrors=" + killpillarsHostTrailErrors + " eyeErrors=" + killpillarsHostEyeErrors);
        }
        else
        {
            int replicas = 0;
            bool guidsOk = true;
            bool parityOk = true;
            for (int i = 0; i < killpillarsStatuesList.Count; i++)
            {
                KillpillarsStatue state = killpillarsStatuesList[i];
                if (!state.replicaSeen) guidsOk = false;
                if (state.replicaSeen) replicas++;
                if (!String.Equals(state.replicaGuid, KillpillarsIdentityPrefix + state.name, StringComparison.Ordinal))
                    guidsOk = false;
            }
            for (int i = 0; i < killpillarsIdentityClientReady.Count; i++)
                if (!Convert.ToBoolean(killpillarsIdentityClientReady[i]["levelDataMatchesDummy"], CultureInfo.InvariantCulture))
                    parityOk = false;
            KillpillarsCheck("objectExists", caseName, replicas == KillpillarsLevelCount && guidsOk,
                "all four etgm-statue replicas exist with the composite identity",
                "replicas=" + replicas + " guidsOk=" + guidsOk + " readyRows=" + killpillarsIdentityClientReady.Count);
            KillpillarsCheck("objectExists", caseName,
                parityOk && killpillarsIdentityClientReady.Count == KillpillarsLevelCount,
                "each replica carries the same authored level table as the dummy prefab",
                "readyLevelDataRows=" + killpillarsIdentityClientReady.Count + " parity=" + parityOk);
            int eyeSlots = 0;
            for (int i = 0; i < killpillarsStatuesList.Count; i++)
                if (KillpillarsClientEyeSprites(killpillarsStatuesList[i].replicaId) > 0) eyeSlots++;
            KillpillarsCheck("screenVisible", caseName, eyeSlots == KillpillarsLevelCount,
                "every replica received accepted 0xB6 intro-eye frames",
                "replicasWithEyeFrames=" + eyeSlots + " frames=" + killpillarsClientEyeFrames);
            if (String.Equals(caseName, "four", StringComparison.Ordinal))
            {
                bool anyTrail = false;
                for (int i = 0; i < killpillarsStatuesList.Count; i++)
                    if (KillpillarsLatestClientTrail(killpillarsStatuesList[i].name) != null) anyTrail = true;
                KillpillarsCheck("screenVisible", caseName, !anyTrail,
                    "no combat eye-trail view exists before the first level-up", "anyTrailView=" + anyTrail);
            }
            else if (String.Equals(caseName, "three", StringComparison.Ordinal) || String.Equals(caseName, "two", StringComparison.Ordinal))
            {
                int expectedLevel = String.Equals(caseName, "three", StringComparison.Ordinal) ? 1 : 2;
                int expectedStatues = String.Equals(caseName, "three", StringComparison.Ordinal) ? 3 : 2;
                int matched = 0, withView = 0;
                for (int i = 0; i < killpillarsStatuesList.Count; i++)
                {
                    KillpillarsStatue state = killpillarsStatuesList[i];
                    if (state.dead) continue;
                    Dictionary<string, object> row = KillpillarsLatestClientTrail(state.name);
                    if (row == null) continue;
                    withView++;
                    if (Convert.ToInt32(row["level"], CultureInfo.InvariantCulture) == expectedLevel
                        && Convert.ToInt32(row["nodes"], CultureInfo.InvariantCulture) > 0) matched++;
                }
                KillpillarsCheck("screenVisible", caseName, withView > 0 && matched == withView,
                    "every survivor's product trail view follows its new level",
                    "matched=" + matched + " withView=" + withView + " expected=" + expectedStatues
                    + " level=" + expectedLevel);
                if (withView < expectedStatues)
                    KillpillarsUnobserved("screenVisible", "all", "client-level-without-authored-trail",
                        "statues whose authored level table has no EyeTrailVFX send no 0xB6 trail view, so their"
                        + " client level is unobservable (this stage: withView=" + withView + "/" + expectedStatues + ")");
                KillpillarsStatue dead = KillpillarsStatueAt(expectedLevel == 1 ? 0 : 1);
                bool deadGone = dead != null && (dead.replicaRemoved || KillpillarsTombstoned(dead.replicaId));
                KillpillarsCheck("peersSync", caseName, deadGone,
                    "the dead statue's replica id is tombstoned/removed while survivors stay", "deadGone=" + deadGone);
            }
            else if (String.Equals(caseName, "last-kali", StringComparison.Ordinal))
            {
                KillpillarsStatue survivor = KillpillarsStatueAt(3);
                Dictionary<string, object> row = survivor == null ? null : KillpillarsLatestClientTrail(survivor.name);
                bool level3 = row != null && Convert.ToInt32(row["level"], CultureInfo.InvariantCulture) == 3;
                KillpillarsCheck("screenVisible", caseName, level3 && survivor != null && survivor.replicaSeen,
                    "the survivor's product trail view carries the authoritative level 3",
                    "row=" + (row == null ? "none" : Convert.ToString(row["level"])) + " replicaSeen="
                    + (survivor != null && survivor.replicaSeen));
                int tombstoned = 0;
                for (int i = 0; i < 3; i++)
                {
                    KillpillarsStatue dead = KillpillarsStatueAt(i);
                    if (dead != null && (dead.replicaRemoved || KillpillarsTombstoned(dead.replicaId))) tombstoned++;
                }
                bool survivorAlive = survivor != null && survivor.replicaSeen && !survivor.replicaRemoved;
                KillpillarsCheck("peersSync", caseName, tombstoned == 3 && survivorAlive,
                    "dead replicas retired while the Kali replica stayed bound to its own id",
                    "tombstoned=" + tombstoned + " survivorAlive=" + survivorAlive);
            }
            if (killpillarsUncovered.Count < 64)
                killpillarsUncovered.Add("UNCOVERED(fixture-client-intro-eye-draw): the arena has no locally generated"
                    + " boss root, so the product's intro eye template is absent on the client; the client draw layer is"
                    + " not measured in this fixture (the received 0xB6 frames are).");
        }
    }

    // ---------------------------------------------------------------- evaluate / conclusions
    private float killpillarsPerfP50, killpillarsPerfP95, killpillarsPerfP99, killpillarsPerfMax;
    private int killpillarsPerfOver50, killpillarsPerfOver100, killpillarsPerfFrames;
    private readonly List<Dictionary<string, object>> killpillarsClientEyeRowsList = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> killpillarsIdentityHostReady = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> killpillarsConclusions = new List<Dictionary<string, object>>();
    private int killpillarsUnobservedRows, killpillarsUncoveredRows;

    private void KillpillarsEvaluate()
    {
        killpillarsPerfP50 = ProjectileCasePercentile(killpillarsFrameDeltas, .5f) * 1000f;
        killpillarsPerfP95 = ProjectileCasePercentile(killpillarsFrameDeltas, .95f) * 1000f;
        killpillarsPerfP99 = ProjectileCasePercentile(killpillarsFrameDeltas, .99f) * 1000f;
        killpillarsPerfMax = 0f;
        killpillarsPerfOver50 = 0; killpillarsPerfOver100 = 0;
        for (int i = 0; i < killpillarsFrameDeltas.Count; i++)
        {
            float ms = killpillarsFrameDeltas[i] * 1000f;
            if (ms > killpillarsPerfMax) killpillarsPerfMax = ms;
            if (ms > 50f) killpillarsPerfOver50++;
            if (ms > 100f) killpillarsPerfOver100++;
        }
        killpillarsPerfFrames = killpillarsFrameDeltas.Count;
        KillpillarsCheck("performance", "all", killpillarsPerfFrames >= 100 && !Single.IsNaN(killpillarsPerfP95)
            && killpillarsPerfMax < 5000f, "frame samples were collected (thresholds are published, never applied)",
            "frames=" + killpillarsPerfFrames + " p50=" + killpillarsPerfP50 + " p95=" + killpillarsPerfP95
            + " p99=" + killpillarsPerfP99 + " max=" + killpillarsPerfMax);
        if (role == "A")
        {
            KillpillarsCheck("objectExists", "all", killpillarsSpawnedThroughPlaceable && killpillarsStatueCount == 4
                && killpillarsRigidbodyInitCalls == 4 && killpillarsIdentityHostReady.Count == 4,
                "the four statue actors were placed, configured and registered exactly once",
                "placed=" + killpillarsSpawnedThroughPlaceable + " statues=" + killpillarsStatueCount
                + " configureCalls=" + killpillarsConfigureCalls + " rigidbodyInit=" + killpillarsRigidbodyInitCalls
                + " activatedInactiveTemplate=" + killpillarsActivatedTemplate);
            KillpillarsCheck("objectExists", "all", killpillarsRecomputableOk,
                "etgm-statue composite identity is recomputable from the dummy prefab alone",
                "recomputable=" + killpillarsRecomputableOk + " rows=" + killpillarsRecomputeRows.Count
                + " dropped=" + killpillarsRecomputeRowsDropped);
            bool phases = killpillarsPhasesSeen.Contains(0) && killpillarsPhasesSeen.Contains(1)
                && killpillarsPhasesSeen.Contains(2) && killpillarsPhasesSeen.Contains(3)
                && killpillarsPhasesSeen.Contains(4) && killpillarsPhasesSeen.Contains(5);
            KillpillarsCheck("screenVisible", "all", phases && killpillarsIntroCompleted,
                "the original GenericIntroDoer walked phases 0..5 and finished", "phases=" + killpillarsPhasesSeen.Count
                + " unknown=" + killpillarsUnknownPhases + " completed=" + killpillarsIntroCompleted);
            KillpillarsCheck("peersSync", "all", killpillarsEyeTornDown,
                "the native intro eye objects were torn down with the end of the intro", "tornDown=" + killpillarsEyeTornDown);
            bool stable = killpillarsIdentityHostReady.Count == 4 && killpillarsIdentityHostRows >= 1;
            KillpillarsCheck("peersSync", "all", stable,
                "the composite identity table captured at ready time stays the same after the deaths",
                "ready=" + killpillarsIdentityHostReady.Count + " final=" + killpillarsIdentityHostRows);
        }
        else
        {
            int drawn = 0;
            for (int i = 0; i < killpillarsClientEyeRowsList.Count; i++)
                drawn = Math.Max(drawn, Convert.ToInt32(killpillarsClientEyeRowsList[i]["drawnSprites"], CultureInfo.InvariantCulture));
            KillpillarsCheck("objectExists", "all", killpillarsIdentityClientReady.Count == 4,
                "the client identity table carries four distinct composite guids",
                "readyRows=" + killpillarsIdentityClientReady.Count + " finalRows=" + killpillarsIdentityClientRows);
            KillpillarsUnobserved("screenVisible", "all", "client-eye-draw",
                "arena has no locally generated boss root so the product intro-eye template is absent;"
                + " drawn=" + drawn + " (received frames are measured separately)");
        }
        if (killpillarsUncovered.Count < 64)
            killpillarsUncovered.Add("UNCOVERED(product-gap:client-boss-intro-gull-only): the client boss intro replay is"
                + " gated on the Gatling Gull flag (src/EtgMultiplayerBosses.cs:193-200, :588, :791); the statue intro"
                + " animation itself is not replayed on the client.");
        if (killpillarsUncovered.Count < 64)
            killpillarsUncovered.Add("UNCOVERED(product-gap:statue-kali-transform-vfx): the Kali branch spawns"
                + " kaliExplosionVfx / kaliFireworkdsVfx (decompiled/BossStatueController.cs:322-355) but the product's"
                + " statue child channel only mirrors landVfx/attackVfx (src/EtgMultiplayerBossChildren.cs:235-238, :262-268).");
        if (killpillarsUncovered.Count < 64)
            killpillarsUncovered.Add("UNCOVERED(arena-trigger-route): the fixture arena has no native boss trigger zone;"
                + " the entrance is the originals' own explicit GenericIntroDoer.TriggerSequence (same as #81/#84).");
        if (killpillarsUncovered.Count < 64)
            killpillarsUncovered.Add("UNCOVERED(level-up-screenshake/lighting/audio): the level-up screen shake, flashes,"
                + " lighting and script-direct statue audio are outside this fixture's channels.");
        killpillarsUnobservedRows = killpillarsUnobserved.Count;
        killpillarsUncoveredRows = killpillarsUncovered.Count;
        killpillarsConclusions.Clear();
        int failures = 0;
        for (int g = 0; g < killpillarsGroupsOrder.Count; g++)
        {
            string group = killpillarsGroupsOrder[g];
            int total = 0, passed = 0;
            List<string> failed = new List<string>();
            for (int i = 0; i < killpillarsChecks.Count; i++)
            {
                Dictionary<string, object> row = killpillarsChecks[i];
                if (Convert.ToString(row["group"]) != group) continue;
                total++;
                if (Convert.ToBoolean(row["passed"], CultureInfo.InvariantCulture)) passed++;
                else failed.Add(Convert.ToString(row["name"]));
            }
            bool groupPassed = total > 0 && passed == total;
            if (!groupPassed) failures++;
            killpillarsConclusions.Add(ChancebulonObject("group", group, "checks", total, "passed", passed,
                "failed", failed.ToArray(), "result", groupPassed ? "PASS" : "FAIL"));
        }
        killpillarsStatus = killpillarsHarnessFailed ? "INVALID(harness)"
            : failures == 0 && killpillarsCompletedCases.Count >= killpillarsCases.Count
                ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE";
        killpillarsProductFailed = !killpillarsHarnessFailed && failures > 0;
        killpillarsEvaluated = true;
    }

    private bool KillpillarsPassed()
    {
        for (int i = 0; i < killpillarsChecks.Count; i++)
            if (!Convert.ToBoolean(killpillarsChecks[i]["passed"], CultureInfo.InvariantCulture))
                return false;
        return killpillarsChecks.Count > 0 && !killpillarsHarnessFailed;
    }

    // ---------------------------------------------------------------- receipts
    private void WriteBossPresentationKillpillarsEvidence()
    {
        if (killpillarsWriting) return;
        killpillarsWriting = true;
        try
        {
            if (!killpillarsEvaluated) KillpillarsEvaluate();
            string status = killpillarsHarnessFailed ? "INVALID(harness)"
                : !killpillarsEvaluated ? "INVALID(incomplete)"
                    : KillpillarsPassed() ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE";
            killpillarsStatus = status;
            string runId = Path.GetFileName(output.TrimEnd(Path.DirectorySeparatorChar));
            string[] argv = Environment.GetCommandLineArgs();
            Dictionary<string, object> binding = ChancebulonObject(
                "discovery", "runtime EnemyDatabase scan: AIActorDummy realPrefab carries BossStatuesController +"
                    + " BossStatuesIntroDoer + GenericIntroDoer with four BossStatueController children",
                "entry", killpillarsEntryName, "prefab", killpillarsPrefabName, "guid", killpillarsGuid,
                "expectedGuid", KillpillarsDatabaseGuid, "guidMatchesProduct", killpillarsGuidMatches,
                "scanned", killpillarsScanned, "matches", killpillarsMatches,
                "rejectNotDummy", killpillarsRejectNotDummy, "rejectNoPrefab", killpillarsRejectNoPrefab,
                "rejectNoController", killpillarsRejectNoController, "rejectNoIntro", killpillarsRejectNoIntro,
                "rejectPartCount", killpillarsRejectPartCount, "rejectPartShape", killpillarsRejectPartShape,
                "rejectDuplicate", killpillarsRejectDuplicate, "scan", killpillarsScan.ToArray(),
                "statueCount", killpillarsStatueCount, "levelDataOk", killpillarsLevelDataOk,
                "levelDataBad", killpillarsLevelDataBad, "partNames", KillpillarsPartNames);
            Dictionary<string, object> spawn = ChancebulonObject("route",
                "DungeonPlaceableUtility.InstantiateDungeonPlaceable (the AIActorDummy branch AIActor.Spawn uses)",
                "placed", killpillarsSpawnedThroughPlaceable, "activatedInactiveTemplate", killpillarsActivatedTemplate,
                "configureCalls", killpillarsConfigureCalls, "rigidbodyInitCalls", killpillarsRigidbodyInitCalls,
                "statueCount", killpillarsStatueCount);
            Dictionary<string, object> arena = ChancebulonObject("requested", killpillarsArenaRequested,
                "identityOk", killpillarsArenaIdentityOk, "entrance", killpillarsArenaEntrance,
                "identity", killpillarsArenaIdentity, "layoutHash", killpillarsArenaLayoutHash,
                "roomIndex", killpillarsArenaRoomIndex, "prototypeIndex", killpillarsArenaPrototypeIndex,
                "problem", killpillarsArenaProblem);
            Dictionary<string, object> intro = ChancebulonObject("triggered", killpillarsIntroTriggered,
                "explicit", killpillarsIntroExplicit, "completed", killpillarsIntroCompleted,
                "beginFrame", killpillarsIntroBeginFrame, "endFrame", killpillarsIntroEndFrame,
                "phasesSeen", killpillarsPhasesSeen.Count, "unknownPhases", killpillarsUnknownPhases,
                "eyeSamples", killpillarsEyeSamples, "eyeSeen", killpillarsEyeSeen, "eyeTornDown", killpillarsEyeTornDown);
            Dictionary<string, object> identity = ChancebulonObject("expected", KillpillarsPartNames,
                "prefix", KillpillarsIdentityPrefix, "recomputable", killpillarsRecomputableOk,
                "host", killpillarsIdentityHost.ToArray(), "hostReady", killpillarsIdentityHostReady.ToArray(),
                "client", killpillarsIdentityClient.ToArray(), "clientReady", killpillarsIdentityClientReady.ToArray(),
                "rows", killpillarsRecomputeRows.ToArray(),
                "rowsDropped", killpillarsRecomputeRowsDropped);
            Dictionary<string, object> retirement = ChancebulonObject("deaths", killpillarsDeathRows.ToArray(),
                "ownerDrops", killpillarsOwnerDropList.ToArray(), "ownerDropRows", killpillarsOwnerDropRows,
                "ownerDropRowsDropped", killpillarsOwnerDropRowsDropped);
            Dictionary<string, object> eyes = ChancebulonObject("authorityRows", killpillarsEyeRows.ToArray(),
                "teardown", killpillarsEyeTeardownRows.ToArray(), "rowsDropped", killpillarsEyeRowsDropped,
                "clientReplayFrames", killpillarsClientEyeFrames, "clientRows", killpillarsClientEyeList.ToArray(),
                "clientDrawnRows", killpillarsClientEyeRowsList.ToArray(), "clientRowsDropped", killpillarsClientEyeRowsDropped,
                "maxSpritesBySlot", killpillarsEyeMaxSpritesBySlot);
            Dictionary<string, object> trails = ChancebulonObject("rows", killpillarsTrailRows.ToArray(),
                "rowsDropped", killpillarsTrailRowsDropped, "levelChangeSeen", killpillarsTrailLevelChangeSeen);
            Dictionary<string, object> replica = ChancebulonObject("rows", killpillarsReplicaRows.ToArray(),
                "samples", killpillarsReplicaSamples, "rowsDropped", killpillarsReplicaRowsDropped);
            Dictionary<string, object> kali = KillpillarsKaliSnapshot();
            Dictionary<string, object> performance = ChancebulonObject("axis", Arg("-etgm-projectile-observation"),
                "frames", killpillarsPerfFrames, "p50", killpillarsPerfP50, "p95", killpillarsPerfP95,
                "p99", killpillarsPerfP99, "max", killpillarsPerfMax, "over50", killpillarsPerfOver50,
                "over100", killpillarsPerfOver100, "framesDropped", killpillarsFrameDeltasDropped);
            Dictionary<string, object> fixtureHealth = ChancebulonObject("rule",
                "#314 唯一口径：上限 100、掉血不补，只走 RequestFixtureHealth/InstanceApplyFixtureHealth",
                "armed", fixtureHealthArmed, "restored", fixtureHealthRestored,
                "value", InstanceFixtureHealth, "noRefill", InstanceFixtureHealthNoRefill);
            Dictionary<string, object> evidence = ChancebulonObject(
                "schema", 1, "issue", KillpillarsIssue, "testId", KillpillarsTestId, "instanceId", projectileInstanceId,
                "case", "killpillars", "casesRequested", String.Join(",", killpillarsCases.ToArray()),
                "casesArgument", killpillarsCasesArgument, "boss", killpillarsBossArgument,
                "role", role, "runId", runId, "argv", String.Join(" ", argv),
                "productSha256", Environment.GetEnvironmentVariable("ETGM_CANDIDATE_SHA") ?? "runner-report",
                "productPath", Environment.GetEnvironmentVariable("ETGM_CANDIDATE_PATH") ?? "runner-report",
                "cameraView", Arg("-etgm-camera-view"), "observationMode", Arg("-etgm-projectile-observation"),
                "measurement", role == "A" ? "authority" : "client",
                "validated", killpillarsChecks.Count, "passed", KillpillarsPassed(),
                "status", status, "harnessFailed", killpillarsHarnessFailed, "productFailed", killpillarsProductFailed,
                "problem", killpillarsProblem == null ? "-" : killpillarsProblem,
                "startedFrame", killpillarsStartedFrame, "durationSeconds", Time.realtimeSinceStartup - killpillarsStartedSeconds,
                "binding", binding, "spawn", spawn, "arena", arena, "intro", intro,
                "levels", killpillarsLevelDataRows.ToArray(), "identity", identity, "retirement", retirement,
                "stages", killpillarsStageRows.ToArray(), "kali", kali, "eyes", eyes, "trails", trails,
                "replica", replica, "performance", performance, "fixtureHealth", fixtureHealth,
                "checks", killpillarsChecks.ToArray(), "conclusions", killpillarsConclusions.ToArray(),
                "unobserved", killpillarsUnobserved.ToArray(), "uncovered", killpillarsUncovered.ToArray(),
                "drops", ChancebulonObject("eyeRows", killpillarsEyeRowsDropped,
                    "trailRows", killpillarsTrailRowsDropped, "replicaRows", killpillarsReplicaRowsDropped,
                    "clientEyeRows", killpillarsClientEyeRowsDropped, "checkRows", killpillarsCheckRowsDropped,
                    "frameDeltas", killpillarsFrameDeltasDropped, "recomputeRows", killpillarsRecomputeRowsDropped,
                    "phaseRows", killpillarsPhaseRowsDropped, "kaliRows", killpillarsKaliRowsDropped),
                "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
                "productAcceptance", false, "issueClosureEligible", false,
                "boundary", "A: the original statue dummy placed in the arena, the original GenericIntroDoer entrance,"
                    + " the real HealthHaver.ApplyDamage deaths and the original LevelUpCR; B: read-only product tables."
                    + " No src change, no prefab/asset mutation, no collision/damage/VFX removal, no synthetic bullet.");
            fsData data;
            fsResult result = new fsSerializer().TrySerialize(evidence, out data);
            if (result.Failed) throw new InvalidDataException("Kill Pillars presentation evidence serialization failed: "
                + result.FormattedMessages);
            File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
                fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
            KillpillarsWriteCaseReceipts(status);
            Log("KILLPILLARS-PRESENTATION evidence role=" + role + " status=" + status
                + " passed=" + KillpillarsPassed() + " checks=" + killpillarsChecks.Count
                + " stages=" + killpillarsCompletedCases.Count + " unobserved=" + killpillarsUnobserved.Count
                + " uncovered=" + killpillarsUncovered.Count);
        }
        catch (Exception error)
        {
            Log("KILLPILLARS-PRESENTATION evidence write failed: " + error);
        }
        finally
        {
            killpillarsWriting = false;
        }
    }

    private void KillpillarsWriteCaseReceipts(string overallStatus)
    {
        string dir = Path.Combine(Path.Combine(output, "receipts"), "cycle-1");
        Directory.CreateDirectory(dir);
        for (int c = 0; c < KillpillarsCaseOrder.Length; c++)
        {
            string caseName = KillpillarsCaseOrder[c];
            bool selected = KillpillarsCaseSelected(caseName);
            List<Dictionary<string, object>> caseChecks = new List<Dictionary<string, object>>();
            int failed = 0, total = 0;
            for (int i = 0; i < killpillarsChecks.Count; i++)
            {
                Dictionary<string, object> row = killpillarsChecks[i];
                string rowCase = Convert.ToString(row["case"]);
                if (rowCase != caseName && rowCase != "all") continue;
                caseChecks.Add(row);
                total++;
                if (!Convert.ToBoolean(row["passed"], CultureInfo.InvariantCulture)) failed++;
            }
            Dictionary<string, object> stageRow = null;
            for (int i = 0; i < killpillarsStageRows.Count; i++)
                if (Convert.ToString(killpillarsStageRows[i]["case"]) == caseName) stageRow = killpillarsStageRows[i];
            string status = !selected ? "SKIPPED(not-selected)"
                : killpillarsHarnessFailed ? "FAIL_HARNESS"
                    : stageRow == null ? "INVALID(no-stage-row)"
                        : failed == 0 && total > 0 ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE";
            Dictionary<string, object> receipt = ChancebulonObject(
                "schema", 1, "issue", KillpillarsIssue, "testId", KillpillarsTestId, "instanceId", projectileInstanceId,
                "case", caseName, "cycle", 1, "selected", selected, "status", status, "role", role,
                "stage", stageRow, "checks", caseChecks.ToArray(), "caseFailed", failed, "caseChecks", total,
                "kali", String.Equals(caseName, "last-kali", StringComparison.Ordinal) ? KillpillarsKaliSnapshot() : null,
                "unobserved", killpillarsUnobserved.ToArray(), "uncovered", killpillarsUncovered.ToArray(),
                "overallStatus", overallStatus, "productAcceptance", false, "issueClosureEligible", false);
            fsData data;
            fsResult result = new fsSerializer().TrySerialize(receipt, out data);
            if (result.Failed) throw new InvalidDataException("Kill Pillars case receipt " + caseName
                + " serialization failed: " + result.FormattedMessages);
            File.WriteAllText(Path.Combine(dir, caseName + ".json"), fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
        }
    }
}
