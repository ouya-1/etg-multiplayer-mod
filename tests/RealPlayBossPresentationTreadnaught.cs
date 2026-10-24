// #88: the original Treadnaught boss presentation across both peers -- the four mini turrets' aim
// and rotation, the driver (guy) sprite animation, the PopHatch hatch (hatch_open + flying hatch +
// pop VFX), the independent exhaust particles (not turret child sprites), and the staged death show
// (serial explosions, big explosions/smoke and debris as separate groups). One bounded receipt per
// peer; the ticket's own closing conditions are docs/current/boss-presentation-discovery-20261016.md
// :88-95 (independent acceptance) and :771-798 (this boss's cell matrix); its test id is
// boss-presentation/treadnaught-normal (:783) and is planned_not_implemented on HEAD.
//
// No wrapper: the driver itself reads -etgm-boss-presentation-cases / -etgm-boss-presentation-repeats
// (falling back to -etgm-projectile-count) and -etgm-projectile-seconds, so one native window can run
// the selected cases/repeats serially in the same two peers.
//
// What is driven and what is only read:
//   * The actor is bound at runtime from the live EnemyDatabase by the component family the originals
//     dereference (GenericIntroDoer + TankTreaderIntroDoer + TankTreaderController +
//     TankTreaderDeathController + >=4 TankTreaderMiniTurretController + >=1 ParticleSystem + a boss
//     HealthHaver). No GUID is guessed; rejections are counted, and the discovered GUID is compared
//     against the product's own mirror-eligible identity (fa76c8cfdf1c4a88b55173666b4bc7fb, observed
//     live in build/native60-motion-20261019-202411Z/native/B/.../etgm_pid19204.log:341).
//   * The entrance is the original's own public GenericIntroDoer.TriggerSequence (the arena is an
//     ENTRANCE room without a native boss trigger zone, so the trigger is published as explicit,
//     exactly like the #81/#84 precedent).
//   * The fight is the original prefab's own BehaviorSpeculator: PlayerTarget is set and the actor is
//     put into ActorState.Normal, so TankTreaderController.Update / BodyPartController.Update aim the
//     real mini turrets and the original shoot behaviour plays the guy animation that latches
//     PopHatchCR (decompiled/TankTreaderController.cs:98-122). If no main-gun shot happens inside the
//     window, the driver pumps that actor's own ShootBehavior through its own SetDeltaTime/Upkeep/Update
//     (the same precedent as #84's behavior pump) and publishes drive=pumped:<type>; it never plays a
//     clip, writes a timer or toggles a sprite itself.
//   * The death is the real HealthHaver.ApplyDamage -> OnPreDeath ->
//     TankTreaderDeathController.OnBossDeath chain (decompiled/TankTreaderDeathController.cs:37-58,
//     :60-131). Explosion / big-explosion / debris spawns are counted by Harmony postfixes on
//     SpawnManager.SpawnVFX (3-arg and 4-arg) and SpawnManager.SpawnDebris, classified only by the
//     death controller's own prefab lists, never by a name guess.
//   * Role B never runs the native intro/fight: its numbers come only from the product's own replica
//     tables (enemyStates, bossChildren parts, bossChildrenFrames, bossDeathShows) and from the
//     replica's own ParticleSystem components.
//
// Boundaries kept: no src change, no prefab/asset mutation, no collision/damage/VFX removal, no
// synthetic bullet or child object. Observations the arena cannot reach (client-side exhaust,
// client-side flying hatch/pop VFX, the full client intro show) are named in uncovered/unobserved
// instead of being inferred from a similar boss. The resident huge-bullet attacks (#60) are out of
// scope and are not judged here.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using EtgMultiplayer;
using System.IO;
using System.Reflection;
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string BossPresentationTreadnaughtInstanceId = "boss-presentation-treadnaught";
    private const string BossPresentationTreadnaughtCaseId = "boss-presentation/treadnaught-normal";
    private const int BossPresentationTreadnaughtIssue = 88;
    // The product's own mirror-eligible identity, observed live (see the file header).
    private const string BossPresentationTreadnaughtGuid = "fa76c8cfdf1c4a88b55173666b4bc7fb";

    private const int BossPresentationTreadnaughtIntroTimeoutSeconds = 30;
    private const int BossPresentationTreadnaughtFightTimeoutSeconds = 45;
    private const int BossPresentationTreadnaughtDeathTimeoutSeconds = 25;
    private const int BossPresentationTreadnaughtReplicaDeathTimeoutSeconds = 20;
    private const float BossPresentationTreadnaughtPostFightTailSeconds = 2f;
    private const float BossPresentationTreadnaughtStandoff = 7f;

    // Bounded observation caps. Every overflow is counted and published as unobserved -- none is a
    // silent skip.
    private const int BossPresentationTreadnaughtTurretRowsCap = 192;
    private const int BossPresentationTreadnaughtExhaustRowsCap = 384;
    private const int BossPresentationTreadnaughtClipRowsCap = 128;
    private const int BossPresentationTreadnaughtSpawnRowsCap = 192;
    private const int BossPresentationTreadnaughtReplicaRowsCap = 256;
    private const int BossPresentationTreadnaughtFrameDeltaCap = 20000;
    private const int BossPresentationTreadnaughtDeathRowsCap = 192;
    private const int BossPresentationTreadnaughtScanRowsCap = 320;

    private sealed class BossPresentationTreadnaughtTurret
    {
        public int index;
        public TankTreaderMiniTurretController controller;
        public tk2dBaseSprite sprite;
        public int awayFrames, atPlayerFrames, overrideFrames, rowsDropped;
        public int facingChanges, spriteIdChanges, angleChanges;
        public float lastFacing = float.NaN, lastAngle = float.NaN, travel;
        public int lastSpriteId = -1;
        public bool angleSeen, overrideSeen;
        public readonly List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
    }

    private sealed class BossPresentationTreadnaughtExhaust
    {
        public int index;
        public ParticleSystem system;
        public string name = "-", path = "-", parentName = "-";
        public bool independentOfTurretParts = true, hasSprite = false;
        public int onFrames, offFrames, transitionsDropped, mismatch;
        public float maxParticles;
        public bool lastEmission = false, hasLastEmission = false;
        public readonly List<string> prefabNames = new List<string>();
        public readonly List<Dictionary<string, object>> transitions = new List<Dictionary<string, object>>();
    }

    private sealed class BossPresentationTreadnaughtCycleState
    {
        public int cycle;
        public string stage = "setup";
        public int startedFrame = -1;
        public float startedSeconds;
        public AIActor actor;
        public GenericIntroDoer generic;
        public TankTreaderIntroDoer intro;
        public TankTreaderController controller;
        public TankTreaderDeathController death;
        public tk2dSpriteAnimator guy, hatch;
        public readonly List<TankTreaderMiniTurretController> turrets = new List<TankTreaderMiniTurretController>();
        public readonly List<BossPresentationTreadnaughtTurret> turretStates = new List<BossPresentationTreadnaughtTurret>();
        public readonly List<BossPresentationTreadnaughtExhaust> exhausts = new List<BossPresentationTreadnaughtExhaust>();
        public string exhaustSource = "-";
        public bool actorSpawned;

        public bool triggerExplicit;
        public int triggerFrame = -1, introBeginFrame = -1, introEndFrame = -1;
        public float triggerSeconds = -1f;
        public bool introCompleted, isBossIntroSeen, mainGunDisabledInIntro, mainGunEnabledAfter;
        public int unknownPhases;
        public readonly List<int> phasesSeen = new List<int>();
        public readonly List<Dictionary<string, object>> phases = new List<Dictionary<string, object>>();
        public readonly List<Dictionary<string, object>> hatchClips = new List<Dictionary<string, object>>();
        public readonly List<Dictionary<string, object>> guyClips = new List<Dictionary<string, object>>();
        public string lastHatchClip = "-", lastGuyClip = "-";
        public int guyVisibleFrames, hatchRowsDropped, guyRowsDropped;
        public bool hatchIntroSeen, hatchClosedSeen, hatchOpenSeen, guyIntroSeen, guyInGunSeen, guyFireSeen;
        public bool exhaustIntroRendererOff, exhaustCleanupRendererOn;

        public int fightBeginFrame = -1;
        public float fightBeginSeconds;
        public bool popObserved, popLatchRead;
        public int popFrame = -1;
        public int popVfxSpawns, flyerScanFrames;
        public bool flyerSeen;
        public readonly List<Dictionary<string, object>> flyerRows = new List<Dictionary<string, object>>();
        public readonly List<Dictionary<string, object>> popVfxRows = new List<Dictionary<string, object>>();
        public string drive = "speculator";
        public int pumpedUpdates;
        public readonly List<string> attackBehaviors = new List<string>();
        public string pumpedType = "-";

        public bool deathViaHealthHaver;
        public int deathFrame = -1;
        public float deathSeconds = -1f;
        public int configuredExplosions = -1, configuredBigExplosions = -1, configuredDebris = -1;
        public int explosionSpawns, bigExplosionSpawns, debrisSpawns, launcherCalls, launcherDebrisSpawns, otherSpawns;
        public bool launcherPresent;
        public int actorDestroyedFrame = -1;
        public float deathShowSeconds = -1f;
        public int deathRowsDropped;
        public readonly List<Dictionary<string, object>> deathRows = new List<Dictionary<string, object>>();

        public bool replicaSeen, replicaPartsResolved, replicaRetired, replicaPartsValid;
        public int replicaFirstFrame = -1, replicaLastFrame = -1, replicaOnScreen, replicaSamples;
        public int replicaPartCount;
        public long deathShowStartsAtBegin;
        public int replicaDeathShowStarts;
        public int replicaAngleChanges, replicaSpriteIdChanges, replicaPoseRowsDropped;
        public int replicaGuyChanges, replicaHatchChanges, replicaTurretChanges, replicaOtherChanges;
        public int replicaHatchFirstSpriteId = -1, replicaHatchLastSpriteId = -1;
        public int replicaGuyFirstSpriteId = -1, replicaGuyLastSpriteId = -1;
        public float replicaTurretTravel;
        public bool replicaHatchOpenSeen, replicaGuyFireSeen;
        public int replicaDeathFrame = -1;
        public int deathShowLogLines;
        public string deathShowLogLast = "-";
        public readonly List<string> replicaPartPaths = new List<string>();
        public readonly List<Dictionary<string, object>> replicaPoseRows = new List<Dictionary<string, object>>();
        public readonly List<Dictionary<string, object>> replicaExhaustRows = new List<Dictionary<string, object>>();
        public int replicaExhaustOnFrames, replicaExhaustOffFrames;

        public readonly Dictionary<string, string> partKinds = new Dictionary<string, string>();
        public readonly Dictionary<string, float> partLastAngles = new Dictionary<string, float>();
        public readonly Dictionary<string, int> partLastSpriteIds = new Dictionary<string, int>();

        public readonly List<Dictionary<string, object>> checks = new List<Dictionary<string, object>>();
        public int checkRowsDropped;
        public readonly List<string> unobserved = new List<string>();
        public bool productFailed;
    }

    private BossPresentationTreadnaughtCycleState bossPresentationTreadnaughtC;
    private bool bossPresentationTreadnaughtRunning, bossPresentationTreadnaughtWriting;
    private bool bossPresentationTreadnaughtHarnessFailed;
    private string bossPresentationTreadnaughtStatus = "INCOMPLETE";
    private string bossPresentationTreadnaughtProblem;
    private int bossPresentationTreadnaughtCaseIndex = -1;
    private string bossPresentationTreadnaughtCaseName = BossPresentationTreadnaughtCaseId;
    private string bossPresentationTreadnaughtWindowSeconds = "-";
    private int bossPresentationTreadnaughtRepeats;
    private readonly List<Dictionary<string, object>> bossPresentationTreadnaughtCycles =
        new List<Dictionary<string, object>>();

    private AIActor bossPresentationTreadnaughtPrefab;
    private AIActor bossPresentationTreadnaughtReplica;
    private object bossPresentationTreadnaughtReplicaState;
    private TankTreaderController bossPresentationTreadnaughtReplicaController;
    private TankTreaderDeathController bossPresentationTreadnaughtReplicaDeath;
    private string bossPresentationTreadnaughtEnemyGuid = "-", bossPresentationTreadnaughtEntry = "-";
    private string bossPresentationTreadnaughtPrefabName = "-";
    private int bossPresentationTreadnaughtScanned, bossPresentationTreadnaughtMatches;
    private int bossPresentationTreadnaughtRejectNoIntro, bossPresentationTreadnaughtRejectNoSpecific;
    private int bossPresentationTreadnaughtRejectNoController, bossPresentationTreadnaughtRejectNoDeath;
    private int bossPresentationTreadnaughtRejectNoTurrets, bossPresentationTreadnaughtRejectNoExhaust;
    private int bossPresentationTreadnaughtRejectNoHealth, bossPresentationTreadnaughtRejectNotBoss;
    private int bossPresentationTreadnaughtRejectNoPrefab;
    private int bossPresentationTreadnaughtRejectDuplicate;
    // #88 discovery diagnostics: an empty candidate list must be locatable after the fact, so every
    // scanned entry publishes its own rejection reason, and the environment the scan ran in (database
    // size, floor, GUID lookup, loaded-actor fallback) is recorded next to it.
    private string bossPresentationTreadnaughtDiscoverySource = "-";
    private int bossPresentationTreadnaughtDatabaseCount, bossPresentationTreadnaughtResourcesScanned;
    private int bossPresentationTreadnaughtResourcesMatches;
    private int bossPresentationTreadnaughtFloorIndex;
    private string bossPresentationTreadnaughtFloorTileset = "-";
    private bool bossPresentationTreadnaughtGuidInDatabase;
    private int bossPresentationTreadnaughtCandidatesWithoutTurrets;
    private int bossPresentationTreadnaughtCandidatesWithoutExhaust;
    private int bossPresentationTreadnaughtCandidatesWithoutGuyOrHatch;
    private int bossPresentationTreadnaughtRejectRowsDropped;
    private readonly List<string> bossPresentationTreadnaughtScan = new List<string>();
    // #88: the product's own witness line. EtgMultiplayerBossDeath.cs:115 increments the private
    // bossDeathShows counter and then logs "boss death show started via ..."; on both peers that log line
    // is the direct proof the show started (the counter itself read back as 0 even on the host).
    private static BossPresentationTreadnaughtCycleState bossPresentationTreadnaughtActiveState;
    private static bool bossPresentationTreadnaughtWitnessArmed;
    private static int bossPresentationTreadnaughtDeathShowLogTotal;
    private static string bossPresentationTreadnaughtDeathShowLogLastLine = "-";
    private static readonly List<string> bossPresentationTreadnaughtDeathShowLogLines = new List<string>();
    private RoomHandler bossPresentationTreadnaughtRoom;
    private PlayerController bossPresentationTreadnaughtPlayer;
    private Vector2 bossPresentationTreadnaughtBossPoint;

    private readonly List<GameObject> bossPresentationTreadnaughtExplosionPrefabs = new List<GameObject>();
    private readonly List<GameObject> bossPresentationTreadnaughtBigExplosionPrefabs = new List<GameObject>();
    private readonly List<GameObject> bossPresentationTreadnaughtDebrisPrefabs = new List<GameObject>();
    private readonly List<GameObject> bossPresentationTreadnaughtPopPrefabs = new List<GameObject>();
    private readonly List<GameObject> bossPresentationTreadnaughtLauncherDebrisPrefabs = new List<GameObject>();
    private ExplosionDebrisLauncher bossPresentationTreadnaughtLauncher;

    private readonly List<float> bossPresentationTreadnaughtFrameDeltas = new List<float>();
    private int bossPresentationTreadnaughtFrameDeltasDropped;
    private readonly List<string> bossPresentationTreadnaughtUncovered = new List<string>();
    private readonly List<string> bossPresentationTreadnaughtUnobservedGlobal = new List<string>();
    private readonly List<string> bossPresentationTreadnaughtGroupsOrder =
        new List<string> { "objectExists", "screenVisible", "peersSync", "performance" };

    private bool BossPresentationTreadnaughtMode
    {
        get { return string.Equals(projectileInstanceId, BossPresentationTreadnaughtInstanceId, StringComparison.Ordinal); }
    }

    // ---------------------------------------------------------------- argv helpers
    private static int BossPresentationTreadnaughtInt(string value, int fallback)
    {
        int parsed;
        if (!string.IsNullOrEmpty(value) && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
            return parsed;
        return fallback;
    }

    private int BossPresentationTreadnaughtRepeatCount()
    {
        int repeats = 1;
        string repeatArg = Arg("-etgm-boss-presentation-repeats");
        if (!string.IsNullOrEmpty(repeatArg)) repeats = BossPresentationTreadnaughtInt(repeatArg, 1);
        else repeats = BossPresentationTreadnaughtInt(Arg("-etgm-projectile-count"), 1);
        if (repeats < 1) repeats = 1;
        if (repeats > 3) repeats = 3;
        return repeats;
    }

    private List<string> BossPresentationTreadnaughtCaseList()
    {
        List<string> cases = new List<string>();
        string arg = Arg("-etgm-boss-presentation-cases");
        if (string.IsNullOrEmpty(arg) || string.Equals(arg, "all", StringComparison.Ordinal))
        {
            cases.Add("treadnaught-normal");
            return cases;
        }
        string[] parts = arg.Split(',');
        for (int i = 0; i < parts.Length; i++)
        {
            string name = parts[i].Trim();
            if (string.Equals(name, "all", StringComparison.Ordinal)
                || string.Equals(name, "treadnaught-normal", StringComparison.Ordinal))
                if (!cases.Contains("treadnaught-normal")) cases.Add("treadnaught-normal");
        }
        if (cases.Count == 0) cases.Add("treadnaught-normal");
        return cases;
    }

    private static string BossPresentationTreadnaughtCaseSlug(string caseName)
    {
        return string.Equals(caseName, BossPresentationTreadnaughtCaseId, StringComparison.Ordinal)
            ? "treadnaught-normal" : caseName;
    }

    private static string BossPresentationTreadnaughtClip(tk2dSpriteAnimator animator)
    {
        if (animator == null) return "-";
        try
        {
            tk2dSpriteAnimationClip clip = animator.CurrentClip;
            return clip == null ? "-" : clip.name;
        }
        catch (Exception) { return "?"; }
    }

    private static string BossPresentationTreadnaughtPath(Transform node, Transform root)
    {
        string path = "";
        while (node != null && node != root)
        {
            int ordinal = 0;
            if (node.parent != null)
                for (int i = 0; i < node.GetSiblingIndex(); i++)
                    if (node.parent.GetChild(i).name == node.name) ordinal++;
            path = node.name + "[" + ordinal + "]/" + path;
            node = node.parent;
        }
        return path;
    }

    // ---------------------------------------------------------------- harmony hooks
    private void InstallBossPresentationTreadnaughtDiagnostics(Harmony observation)
    {
        if (!BossPresentationTreadnaughtMode) return;
        try
        {
            MethodInfo spawnVfx3 = AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) });
            MethodInfo spawnVfx4 = AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) });
            MethodInfo spawnDebris3 = AccessTools.Method(typeof(SpawnManager), "SpawnDebris",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) });
            MethodInfo launcher = AccessTools.Method(typeof(ExplosionDebrisLauncher), "Launch", new Type[0]);
            if (spawnVfx3 == null || spawnVfx4 == null || spawnDebris3 == null || launcher == null)
            {
                bossPresentationTreadnaughtHarnessFailed = true;
                bossPresentationTreadnaughtStatus = "FAIL_HARNESS";
                bossPresentationTreadnaughtProblem = "a spawn/debris hook target is missing";
                Log("TREADNAUGHT-PRESENTATION hook missing: " + bossPresentationTreadnaughtProblem);
                return;
            }
            observation.Patch(spawnVfx3, postfix: new HarmonyMethod(typeof(RealPlayProbe), "BossPresentationTreadnaughtSpawnVfx3Postfix"));
            observation.Patch(spawnVfx4, postfix: new HarmonyMethod(typeof(RealPlayProbe), "BossPresentationTreadnaughtSpawnVfx4Postfix"));
            observation.Patch(spawnDebris3, postfix: new HarmonyMethod(typeof(RealPlayProbe), "BossPresentationTreadnaughtSpawnDebrisPostfix"));
            observation.Patch(launcher, prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossPresentationTreadnaughtLauncherPrefix"));
            MethodInfo logBoth = AccessTools.Method(typeof(EtgMultiplayerPlugin), "LogBoth");
            if (logBoth != null)
                observation.Patch(logBoth, prefix: new HarmonyMethod(typeof(RealPlayProbe), "BossPresentationTreadnaughtLogBothPrefix"));
            Log("TREADNAUGHT-PRESENTATION spawn hooks installed logBoth=" + (logBoth != null));
        }
        catch (Exception error)
        {
            bossPresentationTreadnaughtHarnessFailed = true;
            bossPresentationTreadnaughtStatus = "FAIL_HARNESS";
            bossPresentationTreadnaughtProblem = "spawn hook installation threw: " + error;
            Log("TREADNAUGHT-PRESENTATION hook failed: " + error);
        }
    }

    // The product logs its own witness line right after bossDeathShows++ (src/EtgMultiplayerBossDeath.cs:115-117).
    // Reading the private counter back is not reliable on either peer, so the log line is the evidence and the
    // counter is kept only as a secondary reading.
    public static void BossPresentationTreadnaughtLogBothPrefix(string msg)
    {
        if (!bossPresentationTreadnaughtWitnessArmed || string.IsNullOrEmpty(msg)) return;
        if (msg.IndexOf("boss death show started via ", StringComparison.Ordinal) < 0) return;
        bossPresentationTreadnaughtDeathShowLogTotal++;
        bossPresentationTreadnaughtDeathShowLogLastLine = msg;
        if (bossPresentationTreadnaughtDeathShowLogLines.Count < 16)
            bossPresentationTreadnaughtDeathShowLogLines.Add(msg);
        BossPresentationTreadnaughtCycleState state = bossPresentationTreadnaughtActiveState;
        if (state != null)
        {
            state.deathShowLogLines++;
            state.deathShowLogLast = msg;
        }
    }

    private static void BossPresentationTreadnaughtSpawnVfx3Postfix(GameObject prefab, Vector3 position,
        Quaternion rotation, GameObject __result)
    {
        RealPlayProbe probe = instance;
        if (probe != null) probe.BossPresentationTreadnaughtRecordSpawn(prefab, position);
    }

    private static void BossPresentationTreadnaughtSpawnVfx4Postfix(GameObject prefab, Vector3 position,
        Quaternion rotation, bool ignoresPools, GameObject __result)
    {
        RealPlayProbe probe = instance;
        if (probe != null) probe.BossPresentationTreadnaughtRecordSpawn(prefab, position);
    }

    private static void BossPresentationTreadnaughtSpawnDebrisPostfix(GameObject prefab, Vector3 position,
        Quaternion rotation, GameObject __result)
    {
        RealPlayProbe probe = instance;
        if (probe != null) probe.BossPresentationTreadnaughtRecordSpawn(prefab, position);
    }

    private static void BossPresentationTreadnaughtLauncherPrefix(ExplosionDebrisLauncher __instance)
    {
        RealPlayProbe probe = instance;
        if (probe == null) return;
        BossPresentationTreadnaughtCycleState state = probe.bossPresentationTreadnaughtC;
        if (state == null || !probe.bossPresentationTreadnaughtRunning) return;
        if (!string.Equals(state.stage, "death", StringComparison.Ordinal)) return;
        // Only this boss's own launcher counts: the field is the controller's own reference
        // (decompiled/TankTreaderDeathController.cs:33/:126-128), never a name guess.
        if (state.death != null && state.death.debrisLauncher != null
            && !ReferenceEquals(__instance, state.death.debrisLauncher)) return;
        state.launcherCalls++;
    }

    private void BossPresentationTreadnaughtRecordSpawn(GameObject prefab, Vector3 position)
    {
        BossPresentationTreadnaughtCycleState state = bossPresentationTreadnaughtC;
        if (state == null || !bossPresentationTreadnaughtRunning || prefab == null) return;
        string stage = state.stage;
        // Membership is counted independently: a prefab shared by two of the controller's own lists is
        // one spawn but is evidence for both lists, never a name guess (decompiled/TankTreaderDeathController.cs:7-33).
        bool explosion = BossPresentationTreadnaughtContains(bossPresentationTreadnaughtExplosionPrefabs, prefab);
        bool bigExplosion = BossPresentationTreadnaughtContains(bossPresentationTreadnaughtBigExplosionPrefabs, prefab);
        bool debris = BossPresentationTreadnaughtContains(bossPresentationTreadnaughtDebrisPrefabs, prefab);
        bool launcherDebris = BossPresentationTreadnaughtContains(bossPresentationTreadnaughtLauncherDebrisPrefabs, prefab);
        bool popVfx = BossPresentationTreadnaughtContains(bossPresentationTreadnaughtPopPrefabs, prefab);
        if (popVfx)
        {
            state.popVfxSpawns++;
            if (state.popVfxRows.Count < BossPresentationTreadnaughtSpawnRowsCap)
                state.popVfxRows.Add(ChancebulonObject("frame", Time.frameCount,
                    "seconds", Time.realtimeSinceStartup - state.startedSeconds,
                    "prefab", prefab.name, "x", position.x, "y", position.y, "stage", stage));
        }
        if (!explosion && !bigExplosion && !debris && !launcherDebris)
        {
            if (!popVfx) state.otherSpawns++;
            return;
        }
        if (!string.Equals(stage, "death", StringComparison.Ordinal)) return;
        if (explosion) state.explosionSpawns++;
        if (bigExplosion) state.bigExplosionSpawns++;
        if (debris) state.debrisSpawns++;
        if (launcherDebris) state.launcherDebrisSpawns++;
        if (state.deathRows.Count >= BossPresentationTreadnaughtDeathRowsCap) { state.deathRowsDropped++; return; }
        state.deathRows.Add(ChancebulonObject("frame", Time.frameCount,
            "seconds", Time.realtimeSinceStartup - state.startedSeconds,
            "kind", explosion ? "explosion" : bigExplosion ? "big-explosion" : launcherDebris ? "launcher-debris" : "debris",
            "prefab", prefab.name, "x", position.x, "y", position.y));
    }

    private static bool BossPresentationTreadnaughtContains(List<GameObject> list, GameObject value)
    {
        for (int i = 0; i < list.Count; i++) if (ReferenceEquals(list[i], value)) return true;
        return false;
    }

    // ---------------------------------------------------------------- discovery
    private void BossPresentationTreadnaughtRecordScan(string row)
    {
        if (bossPresentationTreadnaughtScan.Count < BossPresentationTreadnaughtScanRowsCap)
            bossPresentationTreadnaughtScan.Add(row);
        else bossPresentationTreadnaughtRejectRowsDropped++;
    }

    private static string BossPresentationTreadnaughtTileset()
    {
        try
        {
            if (GameManager.Instance != null && GameManager.Instance.Dungeon != null && GameManager.Instance.Dungeon.tileIndices != null)
                return Convert.ToString(GameManager.Instance.Dungeon.tileIndices.tilesetId, CultureInfo.InvariantCulture);
        }
        catch (Exception) { }
        return "-";
    }

    private static bool BossPresentationTreadnaughtIsFamily(AIActor prefab)
    {
        if (prefab == null) return false;
        if (prefab.GetComponent<GenericIntroDoer>() == null) return false;
        if (prefab.GetComponent<TankTreaderIntroDoer>() == null) return false;
        if (prefab.GetComponent<TankTreaderController>() == null) return false;
        if (prefab.GetComponent<TankTreaderDeathController>() == null) return false;
        HealthHaver health = prefab.healthHaver;
        return health != null && health.IsBoss;
    }

    private bool DiscoverBossPresentationTreadnaught(out string problem)
    {
        problem = null;
        bossPresentationTreadnaughtScanned = 0;
        bossPresentationTreadnaughtMatches = 0;
        bossPresentationTreadnaughtRejectNoIntro = 0;
        bossPresentationTreadnaughtRejectNoSpecific = 0;
        bossPresentationTreadnaughtRejectNoController = 0;
        bossPresentationTreadnaughtRejectNoDeath = 0;
        bossPresentationTreadnaughtRejectNoHealth = 0;
        bossPresentationTreadnaughtRejectNotBoss = 0;
        bossPresentationTreadnaughtRejectNoTurrets = 0;
        bossPresentationTreadnaughtRejectNoExhaust = 0;
        bossPresentationTreadnaughtRejectNoPrefab = 0;
        bossPresentationTreadnaughtRejectDuplicate = 0;
        bossPresentationTreadnaughtCandidatesWithoutTurrets = 0;
        bossPresentationTreadnaughtCandidatesWithoutExhaust = 0;
        bossPresentationTreadnaughtCandidatesWithoutGuyOrHatch = 0;
        bossPresentationTreadnaughtRejectRowsDropped = 0;
        bossPresentationTreadnaughtScan.Clear();
        bossPresentationTreadnaughtDiscoverySource = "-";
        bossPresentationTreadnaughtDatabaseCount = 0;
        bossPresentationTreadnaughtResourcesScanned = 0;
        bossPresentationTreadnaughtResourcesMatches = 0;
        bossPresentationTreadnaughtGuidInDatabase = false;
        bossPresentationTreadnaughtFloorIndex = -1;
        try { if (GameManager.Instance != null) bossPresentationTreadnaughtFloorIndex = GameManager.Instance.CurrentFloor; }
        catch (Exception) { bossPresentationTreadnaughtFloorIndex = -1; }
        bossPresentationTreadnaughtFloorTileset = BossPresentationTreadnaughtTileset();
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        // Identity is the component family only. The turret count, the exhaust systems and the guy/hatch
        // references are product facts measured at runtime, never discovery gates: the prefab's exhaust
        // ParticleSystems are created/populated by the controller at runtime, so a prefab-side
        // GetComponentsInChildren<ParticleSystem> count of 0 is normal and must not hide the candidate.
        if (EnemyDatabase.HasInstance)
        {
            List<EnemyDatabaseEntry> entries = null;
            try { entries = EnemyDatabase.Instance.Entries; }
            catch (Exception) { }
            bossPresentationTreadnaughtDatabaseCount = entries == null ? 0 : entries.Count;
            try { bossPresentationTreadnaughtGuidInDatabase = EnemyDatabase.Instance.InternalGetByGuid(BossPresentationTreadnaughtGuid) != null; }
            catch (Exception) { }
            BossPresentationTreadnaughtRecordScan("database entries=" + bossPresentationTreadnaughtDatabaseCount
                + " guidInDatabase=" + bossPresentationTreadnaughtGuidInDatabase
                + " floor=" + bossPresentationTreadnaughtFloorIndex + "/" + bossPresentationTreadnaughtFloorTileset);
            if (entries != null)
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    EnemyDatabaseEntry entry = entries[i];
                    if (entry == null) continue;
                    bossPresentationTreadnaughtScanned++;
                    AIActor prefab = null;
                    try { prefab = entry.GetPrefab<AIActor>(); }
                    catch (Exception) { prefab = null; }
                    if (prefab == null)
                    {
                        bossPresentationTreadnaughtRejectNoPrefab++;
                        BossPresentationTreadnaughtRecordScan("reject entry=" + entry.name + " reason=no-prefab");
                        continue;
                    }
                    if (prefab.GetComponent<GenericIntroDoer>() == null)
                    {
                        bossPresentationTreadnaughtRejectNoIntro++;
                        BossPresentationTreadnaughtRecordScan("reject entry=" + entry.name + " prefab=" + prefab.name
                            + " guid=" + prefab.EnemyGuid + " reason=no-generic-intro");
                        continue;
                    }
                    if (prefab.GetComponent<TankTreaderIntroDoer>() == null)
                    {
                        bossPresentationTreadnaughtRejectNoSpecific++;
                        BossPresentationTreadnaughtRecordScan("reject entry=" + entry.name + " prefab=" + prefab.name
                            + " guid=" + prefab.EnemyGuid + " reason=no-tanktreader-intro");
                        continue;
                    }
                    if (prefab.GetComponent<TankTreaderController>() == null)
                    {
                        bossPresentationTreadnaughtRejectNoController++;
                        BossPresentationTreadnaughtRecordScan("reject entry=" + entry.name + " prefab=" + prefab.name
                            + " guid=" + prefab.EnemyGuid + " reason=no-tanktreader-controller");
                        continue;
                    }
                    if (prefab.GetComponent<TankTreaderDeathController>() == null)
                    {
                        bossPresentationTreadnaughtRejectNoDeath++;
                        BossPresentationTreadnaughtRecordScan("reject entry=" + entry.name + " prefab=" + prefab.name
                            + " guid=" + prefab.EnemyGuid + " reason=no-tanktreader-death");
                        continue;
                    }
                    HealthHaver health = prefab.healthHaver;
                    if (health == null)
                    {
                        bossPresentationTreadnaughtRejectNoHealth++;
                        BossPresentationTreadnaughtRecordScan("reject entry=" + entry.name + " prefab=" + prefab.name
                            + " guid=" + prefab.EnemyGuid + " reason=no-health-haver");
                        continue;
                    }
                    if (!health.IsBoss)
                    {
                        bossPresentationTreadnaughtRejectNotBoss++;
                        BossPresentationTreadnaughtRecordScan("reject entry=" + entry.name + " prefab=" + prefab.name
                            + " guid=" + prefab.EnemyGuid + " reason=not-boss");
                        continue;
                    }
                    TankTreaderController controller = prefab.GetComponent<TankTreaderController>();
                    TankTreaderMiniTurretController[] turrets = prefab.GetComponentsInChildren<TankTreaderMiniTurretController>(true);
                    ParticleSystem[] systems = prefab.GetComponentsInChildren<ParticleSystem>(true);
                    int turretCount = turrets == null ? 0 : turrets.Length;
                    int particleCount = systems == null ? 0 : systems.Length;
                    if (turretCount < 4) bossPresentationTreadnaughtCandidatesWithoutTurrets++;
                    if (particleCount < 1) bossPresentationTreadnaughtCandidatesWithoutExhaust++;
                    if (controller.guy == null || controller.hatch == null) bossPresentationTreadnaughtCandidatesWithoutGuyOrHatch++;
                    candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
                    BossPresentationTreadnaughtRecordScan("accept entry=" + entry.name + " prefab=" + prefab.name
                        + " guid=" + prefab.EnemyGuid + " turrets=" + turretCount + " particles=" + particleCount
                        + " guy=" + (controller.guy == null ? "-" : controller.guy.name)
                        + " hatch=" + (controller.hatch == null ? "-" : controller.hatch.name));
                }
            }
        }
        else
        {
            BossPresentationTreadnaughtRecordScan("database unavailable floor=" + bossPresentationTreadnaughtFloorIndex
                + "/" + bossPresentationTreadnaughtFloorTileset);
        }
        // Fallback/diagnostic: a prefab that the current floor bundle already instantiated is visible to
        // Resources even when EnemyDatabase does not list it. Only the same component family is accepted.
        try
        {
            AIActor[] loaded = Resources.FindObjectsOfTypeAll<AIActor>();
            bossPresentationTreadnaughtResourcesScanned = loaded == null ? 0 : loaded.Length;
            if (loaded != null)
            {
                for (int i = 0; i < loaded.Length; i++)
                {
                    AIActor prefab = loaded[i];
                    if (!BossPresentationTreadnaughtIsFamily(prefab)) continue;
                    bossPresentationTreadnaughtResourcesMatches++;
                    bool duplicate = false;
                    for (int c = 0; c < candidates.Count; c++)
                        if (ReferenceEquals(candidates[c].Value, prefab)) duplicate = true;
                    if (!duplicate) candidates.Add(new KeyValuePair<string, AIActor>("resources:" + prefab.name, prefab));
                    BossPresentationTreadnaughtRecordScan("accept source=resources prefab=" + prefab.name
                        + " guid=" + prefab.EnemyGuid);
                }
            }
            BossPresentationTreadnaughtRecordScan("resources scanned=" + bossPresentationTreadnaughtResourcesScanned
                + " familyMatches=" + bossPresentationTreadnaughtResourcesMatches);
        }
        catch (Exception) { }
        bossPresentationTreadnaughtMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "No AIActor prefab carries the Treadnaught component family (source=EnemyDatabase scanned="
                + bossPresentationTreadnaughtScanned + " database=" + bossPresentationTreadnaughtDatabaseCount
                + " guidInDatabase=" + bossPresentationTreadnaughtGuidInDatabase
                + " floor=" + bossPresentationTreadnaughtFloorIndex + "/" + bossPresentationTreadnaughtFloorTileset
                + " resourcesScanned=" + bossPresentationTreadnaughtResourcesScanned + ").";
            return false;
        }
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        for (int i = 1; i < candidates.Count; i++) bossPresentationTreadnaughtRejectDuplicate++;
        bossPresentationTreadnaughtPrefab = candidates[0].Value;
        bossPresentationTreadnaughtEntry = candidates[0].Key;
        bossPresentationTreadnaughtPrefabName = bossPresentationTreadnaughtPrefab.name;
        bossPresentationTreadnaughtEnemyGuid = bossPresentationTreadnaughtPrefab.EnemyGuid;
        bool fromResources = bossPresentationTreadnaughtEntry.StartsWith("resources:", StringComparison.Ordinal);
        bossPresentationTreadnaughtDiscoverySource = fromResources ? "Resources" : "EnemyDatabase";
        if (!string.Equals(bossPresentationTreadnaughtEnemyGuid, BossPresentationTreadnaughtGuid, StringComparison.Ordinal))
        {
            // Product identity is judged, not assumed into a harness failure: the actor is still the
            // discovered component family, and the objectExists/guid check publishes the mismatch.
            Log("TREADNAUGHT-DISCOVERY guid mismatch discovered=" + bossPresentationTreadnaughtEnemyGuid
                + " expected=" + BossPresentationTreadnaughtGuid);
        }
        Log("TREADNAUGHT-DISCOVERY source=" + bossPresentationTreadnaughtDiscoverySource
            + " entry=" + bossPresentationTreadnaughtEntry + " prefab=" + bossPresentationTreadnaughtPrefabName
            + " scanned=" + bossPresentationTreadnaughtScanned + " matches=" + bossPresentationTreadnaughtMatches
            + " database=" + bossPresentationTreadnaughtDatabaseCount + " guidInDatabase=" + bossPresentationTreadnaughtGuidInDatabase
            + " floor=" + bossPresentationTreadnaughtFloorIndex + "/" + bossPresentationTreadnaughtFloorTileset
            + " resourcesScanned=" + bossPresentationTreadnaughtResourcesScanned);
        return true;
    }

    // ---------------------------------------------------------------- spawn prefab tables
    private static void BossPresentationTreadnaughtAddPrefabs(List<GameObject> target, List<GameObject> source)
    {
        if (source == null) return;
        for (int i = 0; i < source.Count; i++)
            if (source[i] != null) target.Add(source[i]);
    }

    private static void BossPresentationTreadnaughtAddVfxPoolPrefabs(List<GameObject> target, VFXPool pool)
    {
        if (pool == null || pool.effects == null) return;
        for (int i = 0; i < pool.effects.Length; i++)
        {
            VFXComplex complex = pool.effects[i];
            if (complex == null || complex.effects == null) continue;
            for (int n = 0; n < complex.effects.Length; n++)
            {
                VFXObject effect = complex.effects[n];
                if (effect != null && effect.effect != null) target.Add(effect.effect);
            }
        }
    }

    private void BossPresentationTreadnaughtRebuildSpawnTables(TankTreaderDeathController deathController,
        TankTreaderController tankController)
    {
        bossPresentationTreadnaughtExplosionPrefabs.Clear();
        bossPresentationTreadnaughtBigExplosionPrefabs.Clear();
        bossPresentationTreadnaughtDebrisPrefabs.Clear();
        bossPresentationTreadnaughtPopPrefabs.Clear();
        bossPresentationTreadnaughtLauncherDebrisPrefabs.Clear();
        bossPresentationTreadnaughtLauncher = null;
        if (deathController != null)
        {
            BossPresentationTreadnaughtAddPrefabs(bossPresentationTreadnaughtExplosionPrefabs, deathController.explosionVfx);
            BossPresentationTreadnaughtAddPrefabs(bossPresentationTreadnaughtBigExplosionPrefabs, deathController.bigExplosionVfx);
            BossPresentationTreadnaughtAddPrefabs(bossPresentationTreadnaughtDebrisPrefabs, deathController.debrisObjects);
            bossPresentationTreadnaughtLauncher = deathController.debrisLauncher;
            if (bossPresentationTreadnaughtLauncher != null && bossPresentationTreadnaughtLauncher.debrisSources != null)
                for (int i = 0; i < bossPresentationTreadnaughtLauncher.debrisSources.Length; i++)
                {
                    DebrisObject source = bossPresentationTreadnaughtLauncher.debrisSources[i];
                    if (source != null && source.gameObject != null)
                        bossPresentationTreadnaughtLauncherDebrisPrefabs.Add(source.gameObject);
                }
        }
        if (tankController != null)
            BossPresentationTreadnaughtAddVfxPoolPrefabs(bossPresentationTreadnaughtPopPrefabs, tankController.hatchPopVfx);
    }

    // ---------------------------------------------------------------- cycle plumbing
    private IEnumerator BossPresentationTreadnaughtWaitUntil(string label, Func<bool> predicate, float seconds)
    {
        float deadline = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            bool done = false;
            try { done = predicate(); }
            catch (Exception error) { Log("TREADNAUGHT-WAIT " + label + " threw: " + error.Message); }
            if (done) yield break;
            yield return null;
        }
        Log("TREADNAUGHT-WAIT timeout label=" + label);
    }

    private void BossPresentationTreadnaughtEnterStage(string stage)
    {
        if (bossPresentationTreadnaughtC != null) bossPresentationTreadnaughtC.stage = stage;
        Log("TREADNAUGHT-STAGE role=" + role + " cycle=" + (bossPresentationTreadnaughtC == null ? -1 : bossPresentationTreadnaughtC.cycle)
            + " stage=" + stage + " frame=" + Time.frameCount);
    }

    private int BossPresentationTreadnaughtReadGenericPhase()
    {
        if (bossPresentationTreadnaughtC == null || bossPresentationTreadnaughtC.generic == null) return -1;
        try
        {
            return Convert.ToInt32(Member<object>(bossPresentationTreadnaughtC.generic, "m_currentPhase"),
                CultureInfo.InvariantCulture);
        }
        catch (Exception) { return -1; }
    }

    private bool BossPresentationTreadnaughtReadIsBossIntro()
    {
        try { return GameManager.IsBossIntro; }
        catch (Exception) { return false; }
    }

    private static int BossPresentationTreadnaughtStageIndex(string stage)
    {
        if (stage == "setup") return 0;
        if (stage == "intro") return 1;
        if (stage == "fight") return 2;
        if (stage == "death") return 3;
        return 4;
    }

    private void BossPresentationTreadnaughtResetCycleState(int cycle)
    {
        BossPresentationTreadnaughtCycleState state = new BossPresentationTreadnaughtCycleState();
        state.cycle = cycle;
        state.startedFrame = Time.frameCount;
        state.startedSeconds = Time.realtimeSinceStartup;
        state.triggerFrame = -1;
        state.introBeginFrame = -1;
        state.introEndFrame = -1;
        state.fightBeginFrame = -1;
        state.deathFrame = -1;
        state.actorDestroyedFrame = -1;
        state.replicaFirstFrame = -1;
        state.replicaLastFrame = -1;
        state.deathShowStartsAtBegin = Field<long>("bossDeathShows");
        state.deathShowLogLines = 0;
        state.deathShowLogLast = "-";
        state.replicaDeathFrame = -1;
        bossPresentationTreadnaughtActiveState = state;
        bossPresentationTreadnaughtWitnessArmed = true;
        bossPresentationTreadnaughtReplica = null;
        bossPresentationTreadnaughtReplicaState = null;
        bossPresentationTreadnaughtReplicaController = null;
        bossPresentationTreadnaughtReplicaDeath = null;
        BossPresentationTreadnaughtRebuildSpawnTables(null, null);
        bossPresentationTreadnaughtC = state;
        BossPresentationTreadnaughtEnterStage("setup");
    }

    private IEnumerator BossPresentationTreadnaughtCycle(int cycle)
    {
        BossPresentationTreadnaughtResetCycleState(cycle);
        BossPresentationTreadnaughtCycleState state = bossPresentationTreadnaughtC;
        string label = "treadnaught-" + BossPresentationTreadnaughtCaseSlug(bossPresentationTreadnaughtCaseName) + "-" + cycle;
        if (role == "A")
        {
            state.actor = AIActor.Spawn(bossPresentationTreadnaughtPrefab, bossPresentationTreadnaughtBossPoint,
                bossPresentationTreadnaughtRoom, false, AIActor.AwakenAnimationType.Default, false);
            if (state.actor == null)
            {
                InstanceFatal(false, "FAIL_HARNESS", "the matched original Treadnaught actor could not be spawned");
                bossPresentationTreadnaughtHarnessFailed = true;
                yield break;
            }
            state.actorSpawned = true;
            state.actor.State = AIActor.ActorState.Normal;
            state.actor.PlayerTarget = bossPresentationTreadnaughtPlayer;
            // The arena is an entrance room with no combat engagement, so the spawn is put in Normal
            // state and its own speculator is left enabled; nothing about the behaviours is replaced.
            if (state.actor.behaviorSpeculator != null) state.actor.behaviorSpeculator.enabled = true;
            state.generic = state.actor.GetComponent<GenericIntroDoer>();
            state.intro = state.actor.GetComponent<TankTreaderIntroDoer>();
            state.controller = state.actor.GetComponent<TankTreaderController>();
            state.death = state.actor.GetComponent<TankTreaderDeathController>();
            state.guy = state.controller == null ? null : state.controller.guy;
            state.hatch = state.controller == null ? null : state.controller.hatch;
            state.turrets.Clear();
            TankTreaderMiniTurretController[] turrets =
                state.actor.GetComponentsInChildren<TankTreaderMiniTurretController>(true);
            for (int i = 0; i < turrets.Length; i++) state.turrets.Add(turrets[i]);
            state.turretStates.Clear();
            for (int i = 0; i < state.turrets.Count; i++)
            {
                BossPresentationTreadnaughtTurret turret = new BossPresentationTreadnaughtTurret();
                turret.index = i;
                turret.controller = state.turrets[i];
                turret.sprite = turret.controller == null ? null : turret.controller.sprite;
                state.turretStates.Add(turret);
            }
            BossPresentationTreadnaughtBuildExhausts(state);
            state.configuredExplosions = state.death == null ? -1 : state.death.explosionCount;
            state.configuredBigExplosions = state.death == null ? -1 : state.death.bigExplosionCount;
            state.configuredDebris = state.death == null ? -1 : state.death.debrisCount;
            state.launcherPresent = state.death != null && state.death.debrisLauncher != null;
            BossPresentationTreadnaughtRebuildSpawnTables(state.death, state.controller);
            // Publish the prefab's own attack behaviour types; the fight window uses the speculator
            // first and only falls back to the actor's own ShootBehavior pump when nothing fired.
            if (state.actor.behaviorSpeculator != null && state.actor.behaviorSpeculator.AttackBehaviors != null)
                for (int i = 0; i < state.actor.behaviorSpeculator.AttackBehaviors.Count; i++)
                {
                    AttackBehaviorBase behavior = state.actor.behaviorSpeculator.AttackBehaviors[i];
                    if (behavior == null) continue;
                    state.attackBehaviors.Add(behavior.GetType().Name);
                }
            yield return BossPresentationTreadnaughtWaitUntil("actor-registered", delegate {
                try
                {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == state.actor) return true;
                }
                catch (Exception) { }
                return false;
            }, 10f);
        }
        yield return Barrier(label + "-ready");
        BossPresentationTreadnaughtEnterStage("intro");
        if (role == "A")
        {
            if (state.generic == null)
            {
                InstanceFatal(false, "FAIL_HARNESS", "the spawned actor lost its GenericIntroDoer before the trigger");
                bossPresentationTreadnaughtHarnessFailed = true;
                yield break;
            }
            state.triggerExplicit = true;
            state.triggerFrame = Time.frameCount;
            state.triggerSeconds = Time.realtimeSinceStartup - state.startedSeconds;
            state.introBeginFrame = Time.frameCount;
            state.generic.TriggerSequence(bossPresentationTreadnaughtPlayer);
            Log("TREADNAUGHT-INTRO explicit TriggerSequence frame=" + state.triggerFrame);
            yield return BossPresentationTreadnaughtWaitUntil("intro-complete", delegate {
                return BossPresentationTreadnaughtReadGenericPhase() >= 5 && !BossPresentationTreadnaughtReadIsBossIntro();
            }, BossPresentationTreadnaughtIntroTimeoutSeconds);
            state.introEndFrame = Time.frameCount;
            state.introCompleted = BossPresentationTreadnaughtReadGenericPhase() >= 5;
        }
        yield return Barrier(label + "-intro-done");
        BossPresentationTreadnaughtEnterStage("fight");
        if (role == "A")
        {
            state.fightBeginFrame = Time.frameCount;
            state.fightBeginSeconds = Time.realtimeSinceStartup;
            float deadline = Time.realtimeSinceStartup + BossPresentationTreadnaughtFightTimeoutSeconds;
            while (!state.popObserved && Time.realtimeSinceStartup < deadline)
            {
                if (string.Equals(state.drive, "pumped", StringComparison.Ordinal))
                    BossPresentationTreadnaughtPumpShootBehavior(state);
                yield return null;
            }
            if (!state.popObserved)
            {
                Log("TREADNAUGHT-FIGHT no main-gun shot inside the speculator window; switching to the actor's own pump");
                state.drive = "pumped";
                if (state.actor != null && state.actor.behaviorSpeculator != null)
                {
                    state.actor.behaviorSpeculator.enabled = false;
                    Log("TREADNAUGHT-FIGHT speculator disabled before the pump");
                }
                state.pumpedType = BossPresentationTreadnaughtPickShootBehavior(state);
                float pumpDeadline = Time.realtimeSinceStartup + 15f;
                while (!state.popObserved && Time.realtimeSinceStartup < pumpDeadline)
                {
                    BossPresentationTreadnaughtPumpShootBehavior(state);
                    yield return null;
                }
            }
            float tail = Time.realtimeSinceStartup + BossPresentationTreadnaughtPostFightTailSeconds;
            while (Time.realtimeSinceStartup < tail) yield return null;
        }
        yield return Barrier(label + "-fight-done");
        BossPresentationTreadnaughtEnterStage("death");
        if (role == "A")
        {
            HealthHaver health = state.actor == null ? null : state.actor.healthHaver;
            if (health == null)
            {
                InstanceFatal(false, "FAIL_HARNESS", "the spawned actor lost its health haver before the death");
                bossPresentationTreadnaughtHarnessFailed = true;
                yield break;
            }
            state.deathViaHealthHaver = true;
            state.deathFrame = Time.frameCount;
            float deathStarted = Time.realtimeSinceStartup;
            health.ApplyDamage(health.GetCurrentHealth() + health.Armor + 100000f, Vector2.right,
                "etgm-treadnaught-presentation", CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
            yield return BossPresentationTreadnaughtWaitUntil("actor-destroyed", delegate {
                return state.actor == null;
            }, BossPresentationTreadnaughtDeathTimeoutSeconds);
            state.deathShowSeconds = Time.realtimeSinceStartup - deathStarted;
            if (state.actor == null && state.actorDestroyedFrame < 0) state.actorDestroyedFrame = Time.frameCount;
        }
        else
        {
            float deadline = Time.realtimeSinceStartup + BossPresentationTreadnaughtReplicaDeathTimeoutSeconds;
            while (Time.realtimeSinceStartup < deadline && !state.replicaRetired) yield return null;
        }
        yield return Barrier(label + "-death-done");
        if (role == "B")
        {
            float tail = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < tail) yield return null;
        }
        BossPresentationTreadnaughtEnterStage("done");
        BossPresentationTreadnaughtEvaluateCycle(state);
        bossPresentationTreadnaughtCycles.Add(BossPresentationTreadnaughtCycleEvidence(state));
    }

    private BossPresentationTreadnaughtExhaust BossPresentationTreadnaughtDescribeExhaust(
        BossPresentationTreadnaughtCycleState state, ParticleSystem system, int index)
    {
        BossPresentationTreadnaughtExhaust exhaust = new BossPresentationTreadnaughtExhaust();
        exhaust.index = index;
        exhaust.system = system;
        if (system == null) return exhaust;
        exhaust.name = system.gameObject.name;
        if (state.actor != null)
            exhaust.path = BossPresentationTreadnaughtPath(system.transform, state.actor.transform);
        if (system.transform.parent != null) exhaust.parentName = system.transform.parent.name;
        Transform node = system.transform;
        while (node != null && state.actor != null && node != state.actor.transform)
        {
            if (node.GetComponent<TankTreaderMiniTurretController>() != null) exhaust.independentOfTurretParts = false;
            node = node.parent;
        }
        exhaust.hasSprite = system.GetComponent<tk2dBaseSprite>() != null;
        ParticleSystem[] children = system.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < children.Length && exhaust.prefabNames.Count < 8; i++)
            if (children[i] != null) exhaust.prefabNames.Add(children[i].gameObject.name);
        return exhaust;
    }

    // The product's own exhaust array (TankTreaderController.cs:25/:34) is the authoritative list: the
    // driver only falls back to a child scan when that field is not populated yet. Either way the
    // independence of each system from the turret child sprites is measured, not assumed.
    private void BossPresentationTreadnaughtBuildExhausts(BossPresentationTreadnaughtCycleState state)
    {
        state.exhausts.Clear();
        ParticleSystem[] systems = null;
        if (state.controller != null)
        {
            try { systems = Member<ParticleSystem[]>(state.controller, "m_exhaustParticleSystems"); }
            catch (Exception) { systems = null; }
            if (systems != null && systems.Length > 0) state.exhaustSource = "controller";
        }
        if (systems == null || systems.Length == 0)
        {
            state.exhaustSource = "scan";
            if (state.actor != null) systems = state.actor.GetComponentsInChildren<ParticleSystem>(true);
        }
        if (systems == null) return;
        for (int i = 0; i < systems.Length; i++)
            if (systems[i] != null) state.exhausts.Add(BossPresentationTreadnaughtDescribeExhaust(state, systems[i], state.exhausts.Count));
    }

    private static bool BossPresentationTreadnaughtIsTankShoot(ShootBehavior shoot)
    {
        if (shoot == null || shoot.BulletScript == null || shoot.BulletScript.IsNull) return false;
        string name = shoot.BulletScript.scriptTypeName;
        return name != null && name.IndexOf("TankTreader", StringComparison.Ordinal) >= 0;
    }

    private void BossPresentationTreadnaughtPumpShootBehavior(BossPresentationTreadnaughtCycleState state)
    {
        if (state == null || state.actor == null || state.actor.behaviorSpeculator == null) return;
        if (state.actor.behaviorSpeculator.AttackBehaviors == null) return;
        // Prefer the prefab's own TankTreader shoot script when it has one; otherwise pump every
        // original shoot behaviour. Neither path writes a clip, a timer or a bullet by hand.
        bool anyTankShoot = false;
        for (int i = 0; i < state.actor.behaviorSpeculator.AttackBehaviors.Count; i++)
            if (BossPresentationTreadnaughtIsTankShoot(state.actor.behaviorSpeculator.AttackBehaviors[i] as ShootBehavior)) { anyTankShoot = true; break; }
        for (int i = 0; i < state.actor.behaviorSpeculator.AttackBehaviors.Count; i++)
        {
            ShootBehavior shoot = state.actor.behaviorSpeculator.AttackBehaviors[i] as ShootBehavior;
            if (shoot == null) continue;
            if (anyTankShoot && !BossPresentationTreadnaughtIsTankShoot(shoot)) continue;
            try
            {
                shoot.SetDeltaTime(Time.deltaTime);
                shoot.Upkeep();
                shoot.Update();
                state.pumpedUpdates++;
            }
            catch (Exception error)
            {
                if (bossPresentationTreadnaughtProblem == null)
                    bossPresentationTreadnaughtProblem = "shoot behavior pump threw: " + error;
            }
        }
    }

    private string BossPresentationTreadnaughtPickShootBehavior(BossPresentationTreadnaughtCycleState state)
    {
        if (state == null || state.actor == null || state.actor.behaviorSpeculator == null
            || state.actor.behaviorSpeculator.AttackBehaviors == null) return "-";
        for (int i = 0; i < state.actor.behaviorSpeculator.AttackBehaviors.Count; i++)
        {
            ShootBehavior shoot = state.actor.behaviorSpeculator.AttackBehaviors[i] as ShootBehavior;
            if (shoot == null) continue;
            if (shoot.BulletScript != null && !shoot.BulletScript.IsNull
                && shoot.BulletScript.scriptTypeName != null
                && shoot.BulletScript.scriptTypeName.IndexOf("TankTreader", StringComparison.Ordinal) >= 0)
                return shoot.GetType().Name;
        }
        // The prefab carries one animator for the driver; any original shoot behaviour plays it, so a
        // named TankTreader script is preferred but not required.
        return "-";
    }
}

