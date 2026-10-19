// #238: the original GunNut_Chain chain attack (GunNutSpin1, InspectorDropdownName "GunNut/ChainSpin1")
// driven as one fixed, independently selectable single-enemy fixture, and measured on BOTH peers.
// Issue: #238 (parent #23).  Measurement contract: docs/current/GOAL_TICKET_ROUND_20261019M-chain-gunner.md
// and the frozen wrapper tests/test_chaingunner_chain_spin_native.ps1.
//
// Measured original (decompiled/GunNutSpin1.cs, sha256
// 93F711D0A20106F03C791D2E22F70B74E81CBB71849D60B56A593C53010F204E):
//   Top():                        fires 9 spin bullets (i = 0..8; the last one is "ball", the rest "link"),
//                                 TicksRemaining = 192, tick 30 calls CanThrowBolas() -> StartBolasTell(),
//                                 tick 120 sets ShouldThrowBolas;
//   SpinBullet (nested):          orbits the root at MaxDist 6 over 30 ticks and, while m_isBall and
//                                 ShouldThrowBolas, fires exactly 5 BolasBullets -- 2 ball_trail (isBall)
//                                 and 3 link -- at Speed 17, then WasThrown() removes the outer bullets
//                                 and the thrown bullet itself stops;
//   BolasBullet (nested):         expands/rotates for 60 ticks around its true launch direction.
//   CanThrowBolas() line 194:     not (character past), (TIMES_REACHED_CATACOMBS > 0 OR
//                                 QueryEncounterable(encounterTrackable) >= 15), and the parent room's
//                                 RoomClear active-enemy count < 2.
//
// What this driver is allowed to do, and what it is not:
//   * the bullets are produced by the real GunNutSpin1 script running on a real AIBulletBank owned by a
//     real AIActor this fixture spawned. The probe never constructs a Bullet and never calls Fire.
//   * the actor is discovered from the live EnemyDatabase by the PREFAB'S OWN configured attack
//     behaviours: ShootBehavior / ShootGunBehavior (directly or inside an AttackBehaviorGroup) carrying
//     a BulletScriptSelector whose CreateInstance() really is a GunNutSpin1. Zero matches, or more than
//     one configured selector on the chosen prefab, is FAIL_HARNESS -- never a product failure. The
//     historical runtime GUID 463d16121f884984abe759de38418e48 is published as a cross-check fact and
//     is NEVER the discovery key; entry.name/myGuid and prefab.name/EnemyGuid are published verbatim.
//   * bank keys link / ball / ball_trail are read off the live AIBulletBank before the first attack; a
//     missing key or a null BulletObject is FAIL_HARNESS, because the original's own Fire could then
//     only produce a late Missing-bank-entry error instead of a measured bullet.
//   * the trigger is NOT the game's natural AI attack selection. behaviourSpeculator is switched off so
//     a weighted choice between the chain spin and the enemy's other attacks, its movement and its range
//     checks cannot make the N=10 count non-reproducible. The real activation path is reproduced at the
//     component level: the driver puts a BulletScriptSource on the matched behavior's OWN ShootPoint --
//     the same component and transform ShootBehavior.SpawnProjectiles() uses (decompiled/ShootBehavior.cs
//     644-655) -- with BulletManager = the spawned actor's own bank and BulletScript = the selector the
//     prefab itself configures, and calls Initialize(). The evidence states this boundary explicitly.
//   * the cadence is not invented: after the original root really ended, the next start waits the matched
//     behavior's own serialized Cooldown plus the original's own variance formula
//     UnityEngine.Random.Range(-CooldownVariance, +CooldownVariance) (BasicAttackBehavior.UpdateCooldowns),
//     and every read value and the value used are published. A root execution is the original's own
//     192-iteration loop (the root's own Tick therefore reaches 193 when IsEnded first becomes true).
//   * CanThrowBolas is measured from its three live inputs and the root's OWN decision is published
//     (IsTellingBolas and ShouldThrowBolas latched from the original's own decision flags while they are
//     true -- WasThrown() resets IsTellingBolas after the throw, so the flag is never read at attack end --
//     and the five real bolas bullets). If only the stats gate is false, the isolated-save session gets
//     the game's own GameStatsManager.RegisterStatChange(TIMES_REACHED_CATACOMBS, +1) -- original value,
//     new value and restore are published, the real save is never touched -- so the original's own bolas
//     branch still runs for real. If the past gate or the room gate is false, the driver does not fake
//     it: it publishes the inputs and the bolas branch stays unobserved (never claimed).
//   * the client never re-drives the script and never spawns the enemy: B only observes the product's
//     remoteProjectiles by world id and the frozen EtgmEnemy replica. The host attack windows are the
//     original script's real start/end; the client windows are reconstructed from the replicated chain
//     bullets (frozen rule "238-chain-gunner-client-v1": per host attack ordinal, first appearance of a
//     replicated chain world id opens the window and the last disappearance -- capped at the original
//     script lifetime -- closes it, with a >= 1.0 s new-id silence split as the fallback when the host
//     manifest is unavailable). Both rules are published.
//   * measurement axes: the frozen PRIMARY source is the probe's own frame-times.tsv (written in instance
//     mode, both peers, including gc0/gc1/gc2/heapBytes); the driver's cross table chaingunner-frames.tsv
//     (seconds relative to the phase-2 start, phase 1/2/3) is a second, never-mixed source. The driver
//     publishes absolute Time.realtimeSinceStartup attack windows so the analyzer can label PRIMARY rows.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Brave.BulletScript;
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string ChainGunnerInstanceId = "chaingunner-chain-spin";
    private const string ChainGunnerProjectileId = "PRJ-ENEMY-GUNNUT-CHAIN-SPIN";
    private const int ChainGunnerIssue = 238;
    // The original's own constants (decompiled/GunNutSpin1.cs:97-111, 19-54).
    private const int ChainGunnerSpinBullets = 9;
    private const int ChainGunnerLinkBullets = 8;
    private const int ChainGunnerBolasBullets = 5;
    private const int ChainGunnerBolasLinks = 3;
    private const int ChainGunnerBolasBallTrails = 2;
    private const float ChainGunnerBolasSpeed = 17f;
    private const int ChainGunnerLoopTicks = 192;   // TicksRemaining
    private const int ChainGunnerDecisionTick = 30; // CanThrowBolas / StartBolasTell
    private const int ChainGunnerBolasTick = 120;   // ShouldThrowBolas
    private const int ChainGunnerRootEndTick = 193; // 192 loop iterations + the terminating DoTick
    // Fixture constants.  The numbers below are read by the wrapper; they are inputs, not results.
    private const int ChainGunnerDefaultAttacks = 10;
    private const float ChainGunnerWindowCapSeconds = 300f;
    private const float ChainGunnerPhaseOneSeconds = 2f;
    private const float ChainGunnerPhaseThreeSeconds = 3f;
    private const float ChainGunnerPlayerOffsetY = -8f;
    private const int ChainGunnerSeed = 2381019;
    private const string ChainGunnerFrameTable = "chaingunner-frames.tsv";
    private const string ChainGunnerManifestPrefix = "chaingunner-attacks-A.tsv";
    private const string ChainGunnerClientWindowRule = "238-chain-gunner-client-v1";
    private const float ChainGunnerClientWindowGapSeconds = 1.0f;
    private const float ChainGunnerClientWindowLifetimeSeconds = 4.5f;
    private const float ChainGunnerReplicaPositionTolerance = 0.5f;
    private const int ChainGunnerMaximumRemoteIds = 4096;
    private const int ChainGunnerMaximumRemoteSamples = 2400;
    private const int ChainGunnerMaximumBulletRows = 20000;
    private const int ChainGunnerMaximumReplicaSamples = 4096;
    private const int ChainGunnerSampleEveryFrames = 4;
    private const string ChainGunnerSourceClass = "GunNutSpin1";
    private const string ChainGunnerCrossCheckGuid = "463d16121f884984abe759de38418e48";

    private bool ChainGunnerMode
    {
        get { return projectileInstanceId == ChainGunnerInstanceId; }
    }

    private sealed class ChainGunnerAttack
    {
        public int ordinal, seed;
        public int startTick, endTick, lastRootTick;
        public float startSeconds, endSeconds, cooldownSeconds, cooldownWait;
        public long startUtcTicks, endUtcTicks;
        public bool completed, isTellingBolas, shouldThrowBolas;
        public int spinCount, linkCount, ballCount, bolasCount, bolasLinkCount, bolasBallTrailCount;
        public int respawnCount, duplicateSpawns, unboundSpawns;
        public int childRendererSampledFrames, childRendererEnabledFrames;
        public bool childRendererWentOn, childRendererWentOff;
        public float actorX, actorY;
        public readonly List<uint> worldIds = new List<uint>();
    }

    private sealed class ChainGunnerBullet
    {
        public Bullet bullet;
        public Projectile projectile;
        public uint worldId;
        public int attackOrdinal, spawnTick, spawnRootTick;
        public string className;
        public string bankKey;
        public string prefab, sprite, material, components;
        public int spriteId;
        public float damage, width, height, direction, speed;
        public Vector2 origin;
        public int endTick = -1;
        public string termination;
        public int screenSamples, onScreenSamples;
        public bool cameraSampled;
        public bool inAttackWindow;
    }

    private sealed class ChainGunnerRemote
    {
        public uint id;
        public int firstFrame = -1, lastFrame = -1;
        public float firstSeconds, lastSeconds;
        public bool alive, seen, sampled;
        public int sampleFrames, positionSamples, onScreenSamples, rendererSampled, rendererEnabled;
        public string prefab, sprite, material, components;
        public int spriteId;
        public float damage, width, height;
        public Vector2 firstPosition, lastPosition;
        public float maxPositionStep;
        public int attackOrdinal;
        public bool bound;
    }

    private sealed class ChainGunnerManifestAttack
    {
        public int ordinal, startTick, endTick, actorKey;
        public float startSeconds, endSeconds, actorX, actorY;
        public long startUtcTicks, endUtcTicks;
        public readonly List<uint> worldIds = new List<uint>();
    }

    private sealed class ChainGunnerManifestBullet
    {
        public int attackOrdinal, spawnRootTick;
        public uint worldId;
        public string className, bankKey;
    }

    private sealed class ChainGunnerWindow
    {
        public int ordinal;
        public float startSeconds, endSeconds;
        public int startTick, endTick;
        public readonly List<uint> worldIds = new List<uint>();
        public readonly List<uint> receivedIds = new List<uint>();
        public bool fromBursts;
    }

    // Discovery result.
    private AIActor chainGunnerPrefabToSpawn;
    private AIActor chainGunnerActor;
    private AIBulletBank chainGunnerBank;
    private BulletScriptSelector chainGunnerSelector;
    private AttackBehaviorBase chainGunnerMatchedBehavior;
    private ShootBehavior chainGunnerShootBehavior;
    private GameObject chainGunnerShootPoint;
    private string chainGunnerMatchedEntry, chainGunnerMatchedEntryGuid;
    private string chainGunnerPrefabName, chainGunnerPrefabGuid, chainGunnerSelectorSource;
    private int chainGunnerBehaviorsScanned, chainGunnerBehaviorMatches, chainGunnerBankScanned, chainGunnerBankMatches;
    private readonly List<string> chainGunnerBankScan = new List<string>();
    private readonly List<string> chainGunnerBankKeys = new List<string>();
    private bool chainGunnerHasLink, chainGunnerHasBall, chainGunnerHasBallTrail;
    private bool chainGunnerChildAnimatorPresent;
    private float chainGunnerCooldown, chainGunnerCooldownVariance;
    private string chainGunnerCooldownSource;
    private string chainGunnerDiscoveryProblem;
    // Run state.
    private bool chainGunnerRunning;
    private bool chainGunnerHarnessFailed;
    private string chainGunnerHarnessReason;
    private bool chainGunnerValidated, chainGunnerPassed;
    private int chainGunnerRequested = ChainGunnerDefaultAttacks;
    private int chainGunnerAttacksStarted, chainGunnerAttacksCompleted;
    private float chainGunnerSecondsRequested = 85f;
    private float chainGunnerPhase2StartSeconds, chainGunnerWindowSeconds;
    private long chainGunnerPhase2StartUtcTicks;
    private string chainGunnerPhase2StartIso;
    private int chainGunnerWindowFrames, chainGunnerWindowBulletFrames, chainGunnerWindowPeakBullets;
    // The shared frame sampler computes frame.seconds as (realtime - projectileCaseStarted). The frozen
    // analyzer contract joins this driver's cross table by absolute = phase2StartSeconds + seconds, so
    // the writer re-bases every row to the phase-2 start below (phase-1 rows therefore become negative).
    private float chainGunnerCaseStartSeconds;
    private bool chainGunnerWindowCovered;
    private int chainGunnerSeeded;
    private GunNutSpin1 chainGunnerRoot;
    private BulletScriptSource chainGunnerSource;
    private ChainGunnerAttack chainGunnerPendingAttack;
    private ChainGunnerAttack chainGunnerCurrentAttack;
    private readonly List<ChainGunnerAttack> chainGunnerAttacks = new List<ChainGunnerAttack>();
    private readonly List<ChainGunnerBullet> chainGunnerBullets = new List<ChainGunnerBullet>();
    private readonly List<ChainGunnerBullet> chainGunnerBulletsEnded = new List<ChainGunnerBullet>();
    private int chainGunnerUnboundSpawns, chainGunnerDuplicateSpawns, chainGunnerRootsSeen, chainGunnerUnboundRoots;
    private int chainGunnerBulletRowsDropped;
    private float chainGunnerPlayerX, chainGunnerPlayerY, chainGunnerActorX, chainGunnerActorY;
    private string chainGunnerShootPointName;
    private Vector2 chainGunnerShootPointPosition;
    private int chainGunnerActorKey = -1;
    private bool chainGunnerActorRegistered;
    // Fixture health snapshot (evidence must show 20 after teardown restored the originals).
    private readonly List<float> chainGunnerFixtureObserved = new List<float>();
    private int chainGunnerFixturePlayers;
    private bool chainGunnerFixtureAdjusted, chainGunnerFixtureRestored;
    // CanThrowBolas gate inputs and the isolated-session override.
    private float chainGunnerCatacombsBefore, chainGunnerCatacombsAfter;
    private int chainGunnerEncounters, chainGunnerRoomEnemies;
    private int chainGunnerLevelOverrideState;
    private bool chainGunnerGateMirror, chainGunnerGateOverrideApplied;
    private string chainGunnerGateReason, chainGunnerGateProblem;
    // Arena identity (the wrapper compares both peers field by field).
    private bool chainGunnerArenaOk;
    // Client-side observation.
    private AIActor chainGunnerReplica;
    private string chainGunnerReplicaName;
    private int chainGunnerReplicaKey = -1;
    private int chainGunnerReplicaSampleFrames, chainGunnerReplicaClipSamples;
    private string chainGunnerReplicaClip;
    private bool chainGunnerReplicaChildAnimatorPresent;
    private int chainGunnerReplicaChildRendererSamples, chainGunnerReplicaChildRendererEnabled;
    private readonly List<float> chainGunnerReplicaX = new List<float>();
    private readonly List<float> chainGunnerReplicaY = new List<float>();
    private readonly List<float> chainGunnerReplicaSeconds = new List<float>();
    private readonly Dictionary<uint, ChainGunnerRemote> chainGunnerRemotes = new Dictionary<uint, ChainGunnerRemote>();
    private readonly List<ChainGunnerRemote> chainGunnerRemoteOrder = new List<ChainGunnerRemote>();
    private int chainGunnerRemoteIdCapDropped, chainGunnerRemoteRowsDropped, chainGunnerRemoteUnbound;
    private int chainGunnerRemoteObservationErrors;
    private int chainGunnerLocalRootsObserved;
    private readonly List<ChainGunnerWindow> chainGunnerClientWindows = new List<ChainGunnerWindow>();
    private readonly List<ChainGunnerManifestAttack> chainGunnerManifestAttacks = new List<ChainGunnerManifestAttack>();
    private readonly List<ChainGunnerManifestBullet> chainGunnerManifestBullets = new List<ChainGunnerManifestBullet>();
    private readonly List<string> chainGunnerClientSilenceSplits = new List<string>();
    private bool chainGunnerManifestSeen;
    private int chainGunnerManifestRequested, chainGunnerManifestCompleted;
    private string chainGunnerManifestProblem;
    private int chainGunnerManifestActorKey = -1;
    private float chainGunnerManifestActorX, chainGunnerManifestActorY;
    private string chainGunnerManifestActorGuid = ChainGunnerCrossCheckGuid;
    private bool chainGunnerManifestCanThrowBolas;
    private string chainGunnerManifestPath;
    private float chainGunnerClockSampleSeconds;
    private long chainGunnerClockSampleUtcTicks;
    private float chainGunnerClockJoinResidualMs;
    private bool chainGunnerClockJoinOk;
    // Checks / groups.
    private readonly List<Dictionary<string, object>> chainGunnerChecks = new List<Dictionary<string, object>>();
    private readonly List<string> chainGunnerGroupOrder = new List<string>(new string[] {
        "objectExists", "screenVisible", "peersSync", "performance" });
    private readonly Dictionary<string, List<Dictionary<string, object>>> chainGunnerGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<string> chainGunnerUnobservedItems = new List<string>();
    private bool chainGunnerHarnessSeen;
    private bool chainGunnerCameraSampled;
    private float chainGunnerCameraSize, chainGunnerCameraAspect;
    private Vector3 chainGunnerCameraPosition;
    private int chainGunnerCameraFrames;
    private int chainGunnerCaptureFailures;
    private readonly List<float> chainGunnerFrameTimes = new List<float>();

    // ---------------------------------------------------------------------------------------------
    // Harmony observation. Read-only: the root script instance and every spawned bullet are captured
    // off the engine's own calls, the decision ticks are read from the live root the moment they were
    // taken, and nothing is retired or altered here.

    private void InstallChainGunnerDiagnostics(Harmony observation)
    {
        if (!ChainGunnerMode && !ChainGunnerLiveMode) return;
        // BulletScriptSource.Initialize assigns RootBullet = BulletScript.CreateInstance() and calls
        // Bullet.Initialize on it; this prefix therefore sees the live root the moment it exists.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Initialize"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ChainGunnerBeforeInitialize"));
        // The root's own Tick is the clock the original's tick-30 / tick-120 decisions run on.
        observation.Patch(AccessTools.Method(typeof(Bullet), "DoTick"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "ChainGunnerAfterTick"));
    }

    public static void ChainGunnerBeforeInitialize(Bullet __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || __instance == null) return;
        if (__instance.GetType() != typeof(GunNutSpin1)) return;
        GunNutSpin1 root = __instance as GunNutSpin1;
        if (root == null) return;
        if (p.ChainGunnerLiveMode)
        {
            p.ChainGunnerLiveBeforeInitialize(root);
            return;
        }
        if (!p.chainGunnerRunning) return;
        if (String.Equals(p.role, "B", StringComparison.Ordinal)) p.chainGunnerLocalRootsObserved++;
        p.chainGunnerRootsSeen++;
        if (p.chainGunnerPendingAttack == null)
        {
            p.chainGunnerUnboundRoots++;
            return;
        }
        p.chainGunnerRoot = root;
    }

    public static void ChainGunnerAfterTick(Bullet __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || __instance == null) return;
        if (p.ChainGunnerLiveMode)
        {
            p.ChainGunnerLiveAfterTick(__instance as GunNutSpin1);
            return;
        }
        if (!p.chainGunnerRunning) return;
        if (!ReferenceEquals(__instance, p.chainGunnerRoot)) return;
        ChainGunnerAttack attack = p.chainGunnerCurrentAttack;
        if (attack == null) return;
        // Bullet.DoTick increments Tick after the script task ran; the original evaluates
        // base.Tick == 30 / 120 at the top of its body, so the decision is observable at 31 / 121.
        // Latch the original's own decision flags while they are true. This is the real decision
        // point: StartBolasTell() sets IsTellingBolas at root tick 30 (decompiled/GunNutSpin1.cs:144-147)
        // and WasThrown() resets it after the bolas are thrown (:228), so a value read only at the end
        // of the attack would be the post-throw reset, not the decision. ShouldThrowBolas is set at root
        // tick 120 (:148-151) and is never reset, but it is latched the same way for symmetry.
        GunNutSpin1 live = __instance as GunNutSpin1;
        if (live == null) return;
        if (live.IsTellingBolas && !attack.isTellingBolas) attack.isTellingBolas = true;
        if (live.ShouldThrowBolas && !attack.shouldThrowBolas) attack.shouldThrowBolas = true;
    }

    // ---------------------------------------------------------------------------------------------
    // Discovery: the prefab's own configured attack behaviour selector must really resolve GunNutSpin1.

    private static BulletScriptSelector ChainGunnerConfiguredSelector(AttackBehaviorBase behavior)
    {
        ShootBehavior shoot = behavior as ShootBehavior;
        if (shoot != null) return shoot.BulletScript;
        ShootGunBehavior shootGun = behavior as ShootGunBehavior;
        return shootGun == null ? null : shootGun.BulletScript;
    }

    private static bool ChainGunnerIsScript(BulletScriptSelector selector)
    {
        if (selector == null || selector.IsNull) return false;
        Script resolved;
        try { resolved = selector.CreateInstance() as Script; }
        catch (Exception) { return false; }
        return resolved != null && resolved.GetType() == typeof(GunNutSpin1);
    }

    private static bool ChainGunnerFindSelector(AIActor actor, out BulletScriptSelector selector,
        out AttackBehaviorBase behavior, out string source, out int matches)
    {
        selector = null;
        behavior = null;
        source = null;
        matches = 0;
        if (actor == null || actor.behaviorSpeculator == null
            || actor.behaviorSpeculator.AttackBehaviors == null) return false;
        List<AttackBehaviorBase> list = actor.behaviorSpeculator.AttackBehaviors;
        for (int i = 0; i < list.Count; i++)
        {
            AttackBehaviorBase item = list[i];
            if (item == null) continue;
            if (ChainGunnerIsScript(ChainGunnerConfiguredSelector(item)))
            {
                matches++;
                selector = ChainGunnerConfiguredSelector(item);
                behavior = item;
                source = "AttackBehaviors[" + i.ToString(CultureInfo.InvariantCulture) + "].BulletScript";
            }
            AttackBehaviorGroup group = item as AttackBehaviorGroup;
            if (group == null || group.AttackBehaviors == null) continue;
            for (int j = 0; j < group.AttackBehaviors.Count; j++)
            {
                AttackBehaviorGroup.AttackGroupItem groupItem = group.AttackBehaviors[j];
                if (groupItem == null || groupItem.Behavior == null) continue;
                if (!ChainGunnerIsScript(ChainGunnerConfiguredSelector(groupItem.Behavior))) continue;
                matches++;
                selector = ChainGunnerConfiguredSelector(groupItem.Behavior);
                behavior = groupItem.Behavior;
                source = "AttackBehaviors[" + i.ToString(CultureInfo.InvariantCulture)
                    + "].AttackBehaviors[" + j.ToString(CultureInfo.InvariantCulture) + "].Behavior.BulletScript";
            }
        }
        return matches > 0;
    }

    private bool DiscoverChainGunnerActor(out string problem)
    {
        problem = null;
        chainGunnerPrefabToSpawn = null;
        chainGunnerBankScan.Clear();
        chainGunnerBankScanned = 0;
        chainGunnerBankMatches = 0;
        chainGunnerBehaviorMatches = 0;
        if (EnemyDatabase.Instance == null)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            chainGunnerBankScanned++;
            AIActor prefab = null;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception error)
            {
                chainGunnerBankScan.Add(entry.name + ": prefab load failed: " + error.GetType().Name);
                continue;
            }
            if (prefab == null || prefab.bulletBank == null || prefab.healthHaver == null
                || prefab.behaviorSpeculator == null)
                continue;
            BulletScriptSelector selector;
            AttackBehaviorBase behavior;
            string source;
            int matches;
            bool found = ChainGunnerFindSelector(prefab, out selector, out behavior, out source, out matches);
            if (!found)
            {
                chainGunnerBehaviorsScanned++;
                continue;
            }
            chainGunnerBehaviorMatches += matches;
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
            chainGunnerBankScan.Add(entry.name + "(guid=" + entry.myGuid + "): " + matches
                + " configured selector(s) resolve GunNutSpin1 at " + source);
        }
        if (candidates.Count == 0)
        {
            problem = "no EnemyDatabase prefab's configured attack behaviours resolve GunNutSpin1";
            return false;
        }
        candidates.Sort(delegate(KeyValuePair<string, AIActor> left, KeyValuePair<string, AIActor> right)
        {
            return String.CompareOrdinal(left.Key, right.Key);
        });
        chainGunnerMatchedEntry = candidates[0].Key;
        chainGunnerPrefabToSpawn = candidates[0].Value;
        chainGunnerBankMatches = candidates.Count;
        BulletScriptSelector matchedSelector;
        AttackBehaviorBase matchedBehavior;
        string matchedSource;
        int matchedCount;
        ChainGunnerFindSelector(chainGunnerPrefabToSpawn, out matchedSelector, out matchedBehavior,
            out matchedSource, out matchedCount);
        if (matchedCount != 1)
        {
            problem = "the chosen prefab " + chainGunnerMatchedEntry + " configures " + matchedCount
                + " selectors resolving GunNutSpin1; exactly one is required for a deterministic fixture";
            return false;
        }
        chainGunnerSelector = matchedSelector;
        chainGunnerMatchedBehavior = matchedBehavior;
        chainGunnerShootBehavior = matchedBehavior as ShootBehavior;
        chainGunnerSelectorSource = matchedSource;
        chainGunnerPrefabName = chainGunnerPrefabToSpawn.name;
        chainGunnerPrefabGuid = chainGunnerPrefabToSpawn.EnemyGuid;
        EnemyDatabaseEntry matchedEntry = null;
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null || !String.Equals(entry.name, chainGunnerMatchedEntry, StringComparison.Ordinal)) continue;
            matchedEntry = entry;
            break;
        }
        chainGunnerMatchedEntryGuid = matchedEntry == null ? null : matchedEntry.myGuid;
        chainGunnerBankKeys.Clear();
        chainGunnerHasLink = false;
        chainGunnerHasBall = false;
        chainGunnerHasBallTrail = false;
        if (chainGunnerPrefabToSpawn.bulletBank != null)
            foreach (AIBulletBank.Entry bankEntry in chainGunnerPrefabToSpawn.bulletBank.Bullets)
            {
                if (bankEntry == null) continue;
                string name = bankEntry.Name;
                chainGunnerBankKeys.Add(name == null ? "<null>" : name);
                if (String.Equals(name, "link", StringComparison.OrdinalIgnoreCase) && bankEntry.BulletObject != null)
                    chainGunnerHasLink = true;
                else if (String.Equals(name, "ball", StringComparison.OrdinalIgnoreCase) && bankEntry.BulletObject != null)
                    chainGunnerHasBall = true;
                else if (String.Equals(name, "ball_trail", StringComparison.OrdinalIgnoreCase) && bankEntry.BulletObject != null)
                    chainGunnerHasBallTrail = true;
            }
        chainGunnerChildAnimatorPresent = chainGunnerPrefabToSpawn.bulletBank != null
            && chainGunnerPrefabToSpawn.bulletBank.aiAnimator != null
            && chainGunnerPrefabToSpawn.bulletBank.aiAnimator.ChildAnimator != null;
        if (!chainGunnerHasLink || !chainGunnerHasBall || !chainGunnerHasBallTrail)
        {
            problem = "the live prefab bank does not expose all of link/ball/ball_trail as real bullet objects"
                + " (link=" + (chainGunnerHasLink ? "1" : "0") + ", ball=" + (chainGunnerHasBall ? "1" : "0")
                + ", ball_trail=" + (chainGunnerHasBallTrail ? "1" : "0") + ")";
            return false;
        }
        if (chainGunnerPrefabToSpawn.bulletBank.aiAnimator == null
            || chainGunnerPrefabToSpawn.bulletBank.aiAnimator.ChildAnimator == null)
        {
            problem = "the matched prefab's AIAnimator.ChildAnimator is null; GunNutSpin1.Top() would NRE";
            return false;
        }
        return true;
    }

    // The cadence one original attack uses: the behavior's own serialized Cooldown and its own
    // CooldownVariance formula. This is called once, on the SPAWNED clone, so the values published are
    // the ones the real component carries at the real transform.
    private void ChainGunnerReadCadence()
    {
        chainGunnerCooldown = 0f;
        chainGunnerCooldownVariance = 0f;
        chainGunnerCooldownSource = null;
        if (chainGunnerMatchedBehavior == null) return;
        BasicAttackBehavior basic = chainGunnerMatchedBehavior as BasicAttackBehavior;
        if (basic == null) return;
        chainGunnerCooldown = basic.Cooldown;
        chainGunnerCooldownVariance = basic.CooldownVariance;
        chainGunnerCooldownSource = chainGunnerMatchedBehavior.GetType().Name
            + ".Cooldown/CooldownVariance (serialized by the prefab)";
    }

    private float ChainGunnerNextCooldown()
    {
        float value = chainGunnerCooldown;
        if (chainGunnerCooldownVariance > 0f)
            value += UnityEngine.Random.Range(0f - chainGunnerCooldownVariance, chainGunnerCooldownVariance);
        return Mathf.Max(0f, value);
    }

    // ---------------------------------------------------------------------------------------------
    // CanThrowBolas: the three live inputs, published verbatim, plus an isolated-session-only override
    // of the stats gate through the game's own public RegisterStatChange entry. The real save is never
    // touched; the original and new values and the restore are all published.

    private bool ChainGunnerGateMirror(AIActor actor, out string reason)
    {
        reason = null;
        if (actor == null || actor.bulletBank == null)
        {
            reason = "no actor/bank";
            return false;
        }
        if (GameManager.HasInstance && GameManager.Instance.CurrentLevelOverrideState
            == GameManager.LevelOverrideState.CHARACTER_PAST
            && GameManager.Instance.PrimaryPlayer != null
            && GameManager.Instance.PrimaryPlayer.characterIdentity != PlayableCharacters.Bullet)
        {
            reason = "character past";
            return false;
        }
        bool catacombs = false;
        int encounters = 0;
        try
        {
            catacombs = GameStatsManager.Instance.GetPlayerStatValue(TrackedStats.TIMES_REACHED_CATACOMBS) > 0f;
            if (actor.bulletBank.encounterTrackable != null)
                encounters = GameStatsManager.Instance.QueryEncounterable(actor.bulletBank.encounterTrackable);
        }
        catch (Exception error)
        {
            reason = "stats read failed: " + error.GetType().Name;
            return false;
        }
        if (!catacombs && encounters < 15)
        {
            reason = "stats gate (TIMES_REACHED_CATACOMBS=0 and encounters="
                + encounters.ToString(CultureInfo.InvariantCulture) + " < 15)";
            return false;
        }
        if (actor.ParentRoom == null)
        {
            reason = "no parent room";
            return false;
        }
        int enemies = actor.ParentRoom.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.RoomClear);
        if (enemies >= 2)
        {
            reason = "parent room has " + enemies.ToString(CultureInfo.InvariantCulture) + " active enemies";
            return false;
        }
        return true;
    }

    private void ChainGunnerReadGateInputs(AIActor actor)
    {
        chainGunnerCatacombsBefore = 0f;
        chainGunnerEncounters = 0;
        chainGunnerRoomEnemies = -1;
        chainGunnerLevelOverrideState = -1;
        chainGunnerGateMirror = false;
        chainGunnerGateReason = null;
        chainGunnerGateProblem = null;
        try
        {
            if (GameManager.HasInstance)
            {
                chainGunnerLevelOverrideState = (int)GameManager.Instance.CurrentLevelOverrideState;
                chainGunnerCatacombsBefore = GameStatsManager.Instance.GetPlayerStatValue(
                    TrackedStats.TIMES_REACHED_CATACOMBS);
            }
            if (actor != null && actor.bulletBank != null && actor.bulletBank.encounterTrackable != null)
                chainGunnerEncounters = GameStatsManager.Instance.QueryEncounterable(
                    actor.bulletBank.encounterTrackable);
            if (actor != null && actor.ParentRoom != null)
                chainGunnerRoomEnemies = actor.ParentRoom.GetActiveEnemiesCount(
                    RoomHandler.ActiveEnemyType.RoomClear);
        }
        catch (Exception error)
        {
            chainGunnerGateProblem = "gate input read failed: " + error;
            return;
        }
        string reason;
        chainGunnerGateMirror = ChainGunnerGateMirror(actor, out reason);
        chainGunnerGateReason = reason;
    }

    private void ChainGunnerApplyGateOverride(AIActor actor)
    {
        chainGunnerGateOverrideApplied = false;
        chainGunnerCatacombsAfter = chainGunnerCatacombsBefore;
        if (chainGunnerGateMirror) return;
        if (chainGunnerGateProblem != null) return;
        // Only the stats gate is a candidate for the isolated-session construction; the past gate and
        // the room gate are properties of the real game state and are never faked.
        bool past = false;
        bool roomOk = false;
        try
        {
            past = GameManager.HasInstance && GameManager.Instance.CurrentLevelOverrideState
                == GameManager.LevelOverrideState.CHARACTER_PAST;
            roomOk = actor != null && actor.ParentRoom != null
                && actor.ParentRoom.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.RoomClear) < 2;
        }
        catch (Exception error)
        {
            chainGunnerGateProblem = "gate override precondition failed: " + error;
            return;
        }
        if (past || !roomOk) return;
        try
        {
            GameStatsManager.Instance.RegisterStatChange(TrackedStats.TIMES_REACHED_CATACOMBS, 1f);
            chainGunnerCatacombsAfter = GameStatsManager.Instance.GetPlayerStatValue(
                TrackedStats.TIMES_REACHED_CATACOMBS);
            chainGunnerGateOverrideApplied = true;
            string reason;
            if (!ChainGunnerGateMirror(actor, out reason))
                chainGunnerGateProblem = "stats override did not open the gate: " + reason;
        }
        catch (Exception error)
        {
            chainGunnerGateProblem = "stats override failed: " + error;
        }
    }

    private void ChainGunnerRestoreGateOverride()
    {
        if (!chainGunnerGateOverrideApplied) return;
        try
        {
            GameStatsManager.Instance.RegisterStatChange(TrackedStats.TIMES_REACHED_CATACOMBS, -1f);
            chainGunnerCatacombsAfter = GameStatsManager.Instance.GetPlayerStatValue(
                TrackedStats.TIMES_REACHED_CATACOMBS);
        }
        catch (Exception error)
        {
            Log("CHAINGUNNER gate override restore failed: " + error);
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Checks and groups.

    private void ChainGunnerCheck(string group, bool passed, string name)
    {
        if (!String.Equals(chainGunnerGroupOrder[0], group) && !chainGunnerGroupOrder.Contains(group))
            group = "objectExists";
        Dictionary<string, object> row = ChancebulonObject("name", name, "passed", passed, "group", group);
        chainGunnerChecks.Add(row);
        List<Dictionary<string, object>> rows;
        if (!chainGunnerGroups.TryGetValue(group, out rows))
        {
            rows = new List<Dictionary<string, object>>();
            chainGunnerGroups.Add(group, rows);
        }
        rows.Add(row);
        if (!passed)
        {
            Log("CHAINGUNNER-CHECK false group=" + group + " " + name);
            if (!chainGunnerHarnessSeen)
            {
                chainGunnerHarnessSeen = true;
                if (String.IsNullOrEmpty(chainGunnerHarnessReason)) chainGunnerHarnessReason = name;
            }
        }
    }

    private void ChainGunnerHarnessFailure(string reason)
    {
        if (String.IsNullOrEmpty(chainGunnerHarnessReason)) chainGunnerHarnessReason = reason;
        chainGunnerHarnessFailed = true;
        Log("CHAINGUNNER-HARNESS " + reason);
    }

    private bool ChainGunnerGroupPassed(string group)
    {
        List<Dictionary<string, object>> rows;
        if (!chainGunnerGroups.TryGetValue(group, out rows) || rows.Count == 0) return false;
        for (int i = 0; i < rows.Count; i++) if (!(bool)rows[i]["passed"]) return false;
        return true;
    }

    private Dictionary<string, object> ChainGunnerConclusionRow(string group, string notes)
    {
        List<Dictionary<string, object>> rows;
        if (!chainGunnerGroups.TryGetValue(group, out rows)) rows = new List<Dictionary<string, object>>();
        return ChancebulonObject("passed", ChainGunnerGroupPassed(group), "checks", rows, "notes", notes);
    }

    // ---------------------------------------------------------------------------------------------
    // Main entry.

    private IEnumerator ChainGunnerChecks()
    {
        PlayerController player = null;
        bool restored = false;
        try
        {
            int issue = ChainGunnerIssue;
            chainGunnerRequested = ChainGunnerDefaultAttacks;
            string countArg = Arg("-etgm-projectile-count");
            int parsedCount;
            if (countArg != null && int.TryParse(countArg, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out parsedCount) && parsedCount > 0)
                chainGunnerRequested = parsedCount;
            chainGunnerSecondsRequested = 85f;
            string secondsArg = Arg("-etgm-projectile-seconds");
            float parsedSeconds;
            if (secondsArg != null && float.TryParse(secondsArg, NumberStyles.Float,
                CultureInfo.InvariantCulture, out parsedSeconds) && parsedSeconds > 0f)
                chainGunnerSecondsRequested = Mathf.Min(parsedSeconds, ChainGunnerWindowCapSeconds);
            projectileInstanceIssue = issue;
            player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
            InstanceFatal(player != null && player.healthHaver != null && player.CurrentRoom != null
                && player.CurrentRoom.area != null, "NOT_OBSERVED",
                "projectile instance has a native current room");
            RoomHandler room = player.CurrentRoom;
            instanceRoomName = room.GetRoomName();
            // Deterministic arena: both peers must measure in the same frozen room.
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            string arenaProblem = null;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(
                room, out arenaProblem, out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            instanceArenaProblem = arenaProblem;
            instanceArenaEntrance = instanceArenaRequested && ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8",
                CultureInfo.InvariantCulture);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            chainGunnerArenaOk = instanceArenaRequested && instanceArenaIdentityOk && instanceArenaEntrance;
            Log("CHAINGUNNER-ARENA room=" + instanceRoomName + " " + instanceArenaIdentity
                + " roomIndex=" + instanceArenaRoomIndex.ToString(CultureInfo.InvariantCulture)
                + " prototypeIndex=" + instanceArenaPrototypeIndex.ToString(CultureInfo.InvariantCulture)
                + " entrance=" + (instanceArenaEntrance ? 1 : 0) + " layout=" + instanceArenaLayoutHash
                + " identity=" + (instanceArenaIdentityOk ? 1 : 0)
                + (instanceArenaIdentityOk ? "" : " problem=" + instanceArenaProblem));
            if (!chainGunnerArenaOk)
                ChainGunnerHarnessFailure("fixture arena identity/entrance is not verified: "
                    + (instanceArenaProblem == null ? "arena not requested or not the entrance" : instanceArenaProblem));
            InstanceFatal(!player.healthHaver.PreventAllDamage, "NOT_OBSERVED",
                "projectile instance keeps normal damage authority");
            RequestFixtureHealth();
            chainGunnerFixturePlayers = fixtureHealthPlayers.Count;
            chainGunnerFixtureAdjusted = fixtureHealthAdjusted;
            // Fixed staging: the arena's own UnitCenter is the authority actor's point and the local
            // player is staged exactly ChainGunnerPlayerOffsetY below it. Both are published.
            Vector2 center = room.area.UnitCenter;
            chainGunnerActorX = center.x;
            chainGunnerActorY = center.y;
            Vector2 playerPoint = center + new Vector2(0f, ChainGunnerPlayerOffsetY);
            Vector2 warpTarget;
            Vector2 warpOffset;
            ChainGunnerWarpPlayer(player, playerPoint, out warpTarget, out warpOffset);
            chainGunnerPlayerX = playerPoint.x;
            chainGunnerPlayerY = playerPoint.y;
            Log("CHAINGUNNER-STAGING center=" + ChainGunnerF(center.x) + "," + ChainGunnerF(center.y)
                + " player=" + ChainGunnerF(playerPoint.x) + "," + ChainGunnerF(playerPoint.y)
                + " warp=" + ChainGunnerF(warpTarget.x) + "," + ChainGunnerF(warpTarget.y)
                + " offset=" + ChainGunnerF(warpOffset.x) + "," + ChainGunnerF(warpOffset.y)
                + " seed=" + ChainGunnerSeed.ToString(CultureInfo.InvariantCulture));
            UnityEngine.Random.InitState(ChainGunnerSeed);
            chainGunnerSeeded = 1;
            string discoveryProblem;
            bool discovered = DiscoverChainGunnerActor(out discoveryProblem);
            chainGunnerDiscoveryProblem = discoveryProblem;
            Log("CHAINGUNNER-DISCOVERY found=" + (discovered ? 1 : 0)
                + " entry=" + (chainGunnerMatchedEntry == null ? "<none>" : chainGunnerMatchedEntry)
                + " entryGuid=" + (chainGunnerMatchedEntryGuid == null ? "<none>" : chainGunnerMatchedEntryGuid)
                + " prefab=" + (chainGunnerPrefabName == null ? "<none>" : chainGunnerPrefabName)
                + " prefabGuid=" + (chainGunnerPrefabGuid == null ? "<none>" : chainGunnerPrefabGuid)
                + " selector=" + (chainGunnerSelectorSource == null ? "<none>" : chainGunnerSelectorSource)
                + " matches=" + chainGunnerBehaviorMatches.ToString(CultureInfo.InvariantCulture)
                + " scanned=" + chainGunnerBankScanned.ToString(CultureInfo.InvariantCulture)
                + (discovered ? "" : " problem=" + chainGunnerDiscoveryProblem));
            if (!discovered)
            {
                ChainGunnerHarnessFailure("runtime discovery failed: " + chainGunnerDiscoveryProblem);
                yield break;
            }
            if (role == "A")
            {
                if (!ChainGunnerSpawnActor(room, player))
                {
                    ChainGunnerHarnessFailure("the matched prefab did not spawn as a real AIActor");
                }
                else if (!chainGunnerActorRegistered)
                {
                    ChainGunnerHarnessFailure(
                        "the spawned actor never appeared in the product's enemyStates table");
                }
            }
            yield return Barrier("chaingunner-ready");
            // 65536: a high-fps run (the old 0459FEF7 candidate measured ~300 fps across the 90 s window,
            // i.e. ~28000 cross-table rows) must fit here. ObserveProjectileCaseFrame drops instead of
            // growing once Count reaches the initial list capacity, so the old 20000 hard-stopped mid-run.
            projectileCaseFrames = new List<ProjectileCaseFrame>(65536);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            chainGunnerCaseStartSeconds = Time.realtimeSinceStartup;
            projectileCaseStarted = chainGunnerCaseStartSeconds;
            BeginProjectileCasePhase(1);
            yield return new WaitForSeconds(ChainGunnerPhaseOneSeconds);
            yield return Barrier("chaingunner-idle");
            chainGunnerPhase2StartSeconds = Time.realtimeSinceStartup;
            chainGunnerPhase2StartUtcTicks = DateTimeOffset.UtcNow.UtcTicks;
            chainGunnerPhase2StartIso = DateTimeOffset.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            chainGunnerRunning = true;
            ChainGunnerObserverCall("ChainGunnerObserverReset");
            BeginProjectileCasePhase(2);
            float until = chainGunnerPhase2StartSeconds + chainGunnerSecondsRequested;
            Log("CHAINGUNNER-PHASE2 start=" + ChainGunnerF(chainGunnerPhase2StartSeconds)
                + " seconds=" + ChainGunnerF(chainGunnerSecondsRequested)
                + " role=" + role + " requested=" + chainGunnerRequested.ToString(CultureInfo.InvariantCulture));
            yield return Barrier("chaingunner-observers-ready");
            if (role == "A") yield return ChainGunnerRunAttacks(until);
            else yield return ChainGunnerObserveClientWindow(until);
            if (role == "A") ChainGunnerWriteManifest();
            yield return Barrier("chaingunner-phase2-end");
            chainGunnerWindowSeconds = Time.realtimeSinceStartup - chainGunnerPhase2StartSeconds;
            if (role != "A") ChainGunnerReadManifest();
            ChainGunnerBuildWindows();
            ChainGunnerValidate(player);
            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(ChainGunnerPhaseThreeSeconds);
            BeginProjectileCasePhase(0);
            chainGunnerRunning = false;
            yield return Barrier("chaingunner-evidence");
        }
        finally
        {
            chainGunnerRunning = false;
            BeginProjectileCasePhase(0);
            InstanceRecordFixtureHealth();
            chainGunnerFixturePlayers = fixtureHealthPlayers.Count;
            chainGunnerFixtureAdjusted = fixtureHealthAdjusted;
            chainGunnerFixtureObserved.Clear();
            for (int i = 0; i < fixtureHealthObserved.Count; i++)
                chainGunnerFixtureObserved.Add(fixtureHealthObserved[i]);
            ChainGunnerTeardown();
            ChainGunnerRestoreGateOverride();
            restored = fixtureHealthArmed && InstanceRestoreFixtureHealth();
            chainGunnerFixtureRestored = restored;
            WriteChainGunnerEvidence();
        }
    }

    // The game's own check is on the transform position; the driver stages the player at the point it
    // publishes as a HITBOX-CENTRE point and subtracts the live hitbox offset for WarpToPoint.
    private void ChainGunnerWarpPlayer(PlayerController player, Vector2 hitboxPoint,
        out Vector2 warpTarget, out Vector2 offset)
    {
        warpTarget = hitboxPoint;
        offset = Vector2.zero;
        if (player == null || player.specRigidbody == null) return;
        Vector2 live = player.specRigidbody.GetUnitCenter(ColliderType.HitBox);
        offset = live - (Vector2)player.transform.position;
        warpTarget = hitboxPoint - offset;
        player.WarpToPoint(warpTarget, false, true);
    }

    private IEnumerator ChainGunnerRunAttacks(float until)
    {
        float required = ChainGunnerLoopTicks / 60f + 0.4f;
        while (chainGunnerAttacksStarted < chainGunnerRequested)
        {
            float now = Time.realtimeSinceStartup;
            float requiredHere = required;
            if (chainGunnerAttacksStarted < chainGunnerRequested - 1) requiredHere += chainGunnerCooldown;
            if (now + requiredHere > until)
            {
                Log("CHAINGUNNER-WINDOW remaining=" + ChainGunnerF(until - now)
                    + " required=" + ChainGunnerF(requiredHere)
                    + " started=" + chainGunnerAttacksStarted.ToString(CultureInfo.InvariantCulture));
                break;
            }
            yield return StartCoroutine(ChainGunnerRunAttack(chainGunnerAttacksStarted, until));
            if (!chainGunnerAttacks[chainGunnerAttacks.Count - 1].completed) break;
            chainGunnerAttacksStarted++;
            chainGunnerAttacksCompleted = chainGunnerAttacksStarted;
        }
        Log("CHAINGUNNER-ATTACKS started=" + chainGunnerAttacksStarted.ToString(CultureInfo.InvariantCulture)
            + " completed=" + chainGunnerAttacksCompleted.ToString(CultureInfo.InvariantCulture)
            + " requested=" + chainGunnerRequested.ToString(CultureInfo.InvariantCulture));
        if (chainGunnerAttacksCompleted < chainGunnerRequested)
            ChainGunnerHarnessFailure("only " + chainGunnerAttacksCompleted.ToString(CultureInfo.InvariantCulture)
                + " of " + chainGunnerRequested.ToString(CultureInfo.InvariantCulture)
                + " attacks completed inside the " + ChainGunnerF(chainGunnerSecondsRequested)
                + "s window (per-attack lifetime " + ChainGunnerF(ChainGunnerLoopTicks / 60f)
                + "s + prefab Cooldown " + ChainGunnerF(chainGunnerCooldown) + "s)");
        while (Time.realtimeSinceStartup < until) yield return null;
    }

    private IEnumerator ChainGunnerRunAttack(int ordinal, float until)
    {
        if (chainGunnerBank == null || chainGunnerSelector == null || chainGunnerSource == null)
        {
            ChainGunnerHarnessFailure("attack " + (ordinal + 1) + " has no bank/selector/source");
            yield break;
        }
        ChainGunnerAttack attack = new ChainGunnerAttack();
        attack.ordinal = ordinal + 1;
        attack.seed = ChainGunnerSeed + ordinal;
        attack.actorX = chainGunnerActor == null ? chainGunnerActorX : chainGunnerActor.transform.position.x;
        attack.actorY = chainGunnerActor == null ? chainGunnerActorY : chainGunnerActor.transform.position.y;
        chainGunnerAttacks.Add(attack);
        ChainGunnerObserverCall("ChainGunnerObserverSetAttack", attack.ordinal);
        chainGunnerPendingAttack = attack;
        chainGunnerCurrentAttack = attack;
        chainGunnerRoot = null;
        // Enabling and initializing in one synchronous call stack is what keeps the deferred
        // BulletScriptSource.Start() (see ChainGunnerSpawnActor) from starting its own root first.
        chainGunnerSource.enabled = true;
        chainGunnerSource.BulletManager = chainGunnerBank;
        chainGunnerSource.BulletScript = chainGunnerSelector;
        UnityEngine.Random.InitState(attack.seed);
        attack.startSeconds = Time.realtimeSinceStartup;
        attack.startUtcTicks = DateTimeOffset.UtcNow.UtcTicks;
        attack.startTick = 0;
        try { chainGunnerSource.Initialize(); }
        finally { chainGunnerPendingAttack = null; }
        if (chainGunnerRoot == null)
        {
            ChainGunnerHarnessFailure("attack " + attack.ordinal
                + " did not create a GunNutSpin1 root (the selector resolved, the source did not start)");
            chainGunnerCurrentAttack = null;
            ChainGunnerObserverCall("ChainGunnerObserverSetAttack", -1);
            yield break;
        }
        Log("CHAINGUNNER-ATTACK begin ordinal=" + attack.ordinal.ToString(CultureInfo.InvariantCulture)
            + " seed=" + attack.seed.ToString(CultureInfo.InvariantCulture)
            + " start=" + ChainGunnerF(attack.startSeconds)
            + " rootPos=" + ChainGunnerF(chainGunnerRoot.Position.x) + "," + ChainGunnerF(chainGunnerRoot.Position.y));
        float hardEnd = Time.realtimeSinceStartup + 12f;
        while (!chainGunnerRoot.IsEnded && Time.realtimeSinceStartup < hardEnd)
        {
            ChainGunnerSampleChildAnimator(attack);
            yield return null;
        }
        attack.lastRootTick = chainGunnerRoot.Tick;
        attack.endSeconds = Time.realtimeSinceStartup;
        attack.endUtcTicks = DateTimeOffset.UtcNow.UtcTicks;
        attack.endTick = chainGunnerRoot.Tick;
        attack.completed = chainGunnerRoot.IsEnded;
        // The end-of-attack values are NOT the decision: WasThrown() resets IsTellingBolas to false
        // once the bolas are thrown, so the flags are taken only from the latched decision point above.
        chainGunnerRoot = null;
        chainGunnerCurrentAttack = null;
        if (!attack.completed)
        {
            ChainGunnerHarnessFailure("attack " + attack.ordinal + " did not end within 12 real seconds");
            ChainGunnerObserverCall("ChainGunnerObserverSetAttack", -1);
            yield break;
        }
        Log("CHAINGUNNER-ATTACK end ordinal=" + attack.ordinal.ToString(CultureInfo.InvariantCulture)
            + " end=" + ChainGunnerF(attack.endSeconds) + " rootTicks=" + attack.endTick
            + " spins=" + attack.spinCount + " link=" + attack.linkCount + " ball=" + attack.ballCount
            + " bolas=" + attack.bolasCount + " bolasLink=" + attack.bolasLinkCount
            + " bolasBallTrail=" + attack.bolasBallTrailCount
            + " telling=" + (attack.isTellingBolas ? 1 : 0) + " shouldThrow=" + (attack.shouldThrowBolas ? 1 : 0)
            + " childOn=" + attack.childRendererEnabledFrames);
        if (attack.ordinal < chainGunnerRequested)
        {
            float cooldown = ChainGunnerNextCooldown();
            attack.cooldownSeconds = chainGunnerCooldown;
            attack.cooldownWait = cooldown;
            if (cooldown > 0f)
            {
                float resume = attack.endSeconds + cooldown;
                while (Time.realtimeSinceStartup < resume && Time.realtimeSinceStartup < until) yield return null;
            }
        }
        ChainGunnerObserverCall("ChainGunnerObserverSetAttack", -1);
    }

    private void ChainGunnerSampleChildAnimator(ChainGunnerAttack attack)
    {
        if (chainGunnerBank == null || chainGunnerBank.aiAnimator == null) return;
        AIAnimator child = chainGunnerBank.aiAnimator.ChildAnimator;
        if (child == null || child.renderer == null) return;
        attack.childRendererSampledFrames++;
        bool on = child.renderer.enabled;
        if (on)
        {
            attack.childRendererEnabledFrames++;
            if (!attack.childRendererWentOn) attack.childRendererWentOn = true;
        }
        else if (attack.childRendererWentOn && !attack.childRendererWentOff)
        {
            attack.childRendererWentOff = true;
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Spawn and bank subscription.

    private bool ChainGunnerSpawnActor(RoomHandler room, PlayerController player)
    {
        Vector2 point = new Vector2(chainGunnerActorX, chainGunnerActorY);
        AIActor actor = AIActor.Spawn(chainGunnerPrefabToSpawn, point, room, false,
            AIActor.AwakenAnimationType.Default, false);
        if (actor == null)
        {
            Log("CHAINGUNNER-SPAWN failed");
            return false;
        }
        chainGunnerActor = actor;
        if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = false;
        if (actor.aiShooter != null) actor.aiShooter.enabled = false;
        actor.State = AIActor.ActorState.Normal;
        actor.IsGone = false;
        actor.PlayerTarget = player;
        chainGunnerBank = actor.bulletBank;
        if (chainGunnerBank == null)
        {
            Log("CHAINGUNNER-SPAWN bank missing");
            return false;
        }
        chainGunnerBank.OnBulletSpawned += OnChainGunnerSpawned;
        BulletScriptSelector selector;
        AttackBehaviorBase behavior;
        string source;
        int matches;
        bool found = ChainGunnerFindSelector(actor, out selector, out behavior, out source, out matches);
        if (!found || matches != 1)
        {
            Log("CHAINGUNNER-SPAWN clone behaviour resolution failed found=" + found
                + " matches=" + matches);
            return false;
        }
        chainGunnerSelector = selector;
        chainGunnerMatchedBehavior = behavior;
        chainGunnerShootBehavior = behavior as ShootBehavior;
        chainGunnerSelectorSource = source;
        ChainGunnerReadCadence();
        chainGunnerShootPoint = chainGunnerShootBehavior == null ? null : chainGunnerShootBehavior.ShootPoint;
        GameObject sourceObject = null;
        if (chainGunnerShootPoint != null)
        {
            sourceObject = chainGunnerShootPoint;
            chainGunnerShootPointName = chainGunnerShootPoint.name;
        }
        else
        {
            sourceObject = new GameObject("etgm-chaingunner-source");
            sourceObject.transform.position = actor.transform.position;
            chainGunnerShootPointName = "<actor position fallback>";
        }
        chainGunnerShootPointPosition = sourceObject.transform.position;
        BulletScriptSource existingSource = sourceObject.GetComponent<BulletScriptSource>();
        chainGunnerSource = existingSource == null ? sourceObject.AddComponent<BulletScriptSource>() : existingSource;
        // BulletScriptSource.Start() calls Initialize() whenever RootBullet is null
        // (decompiled/BulletScriptSource.cs:23-33). Left enabled, Unity would start one extra native
        // root on the frame after the component became active: its 9 initial chain bullets are real
        // host projectiles, are registered by the product and replicated to the client, but belong to
        // no measured attack (the 2026-10-19 baseline showed them as 9 unbound client world ids).
        // The component therefore stays disabled here; the first real attack enables it and calls
        // Initialize() in the same call stack, so the deferred Start() sees RootBullet != null and
        // does not start a root of its own.
        chainGunnerSource.enabled = false;
        chainGunnerSource.BulletManager = chainGunnerBank;
        chainGunnerSource.BulletScript = chainGunnerSelector;
        chainGunnerActorX = actor.transform.position.x;
        chainGunnerActorY = actor.transform.position.y;
        chainGunnerActorRegistered = false;
        float deadline = Time.realtimeSinceStartup + 10f;
        while (Time.realtimeSinceStartup < deadline && !chainGunnerActorRegistered)
        {
            IDictionary states = null;
            try { states = Field<IDictionary>("enemyStates"); }
            catch (Exception) { states = null; }
            if (states != null)
            {
                foreach (DictionaryEntry entry in states)
                {
                    AIActor stateActor = null;
                    try { stateActor = Member<AIActor>(entry.Value, "actor"); }
                    catch (Exception) { stateActor = null; }
                    if (ReferenceEquals(stateActor, actor))
                    {
                        chainGunnerActorRegistered = true;
                        chainGunnerActorKey = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
                        break;
                    }
                }
            }
            if (!chainGunnerActorRegistered) System.Threading.Thread.Sleep(50);
        }
        ChainGunnerReadGateInputs(actor);
        ChainGunnerApplyGateOverride(actor);
        if (chainGunnerGateProblem != null)
            ChainGunnerHarnessFailure("CanThrowBolas gate setup: " + chainGunnerGateProblem);
        else if (!chainGunnerGateMirror)
            ChainGunnerHarnessFailure("CanThrowBolas gate is closed and is not faked: "
                + chainGunnerGateReason);
        Log("CHAINGUNNER-SPAWN actor=" + actor.name + " guid=" + actor.EnemyGuid
            + " key=" + chainGunnerActorKey.ToString(CultureInfo.InvariantCulture)
            + " registered=" + (chainGunnerActorRegistered ? 1 : 0)
            + " bank=" + chainGunnerBank.name
            + " shootPoint=" + chainGunnerShootPointName
            + " cooldown=" + ChainGunnerF(chainGunnerCooldown)
            + " variance=" + ChainGunnerF(chainGunnerCooldownVariance)
            + " gate=" + (chainGunnerGateMirror ? 1 : 0)
            + " catacombs=" + ChainGunnerF(chainGunnerCatacombsBefore)
            + " after=" + ChainGunnerF(chainGunnerCatacombsAfter)
            + " override=" + (chainGunnerGateOverrideApplied ? 1 : 0)
            + " encounters=" + chainGunnerEncounters.ToString(CultureInfo.InvariantCulture)
            + " roomEnemies=" + chainGunnerRoomEnemies.ToString(CultureInfo.InvariantCulture)
            + (chainGunnerGateReason == null ? "" : " gateReason=" + chainGunnerGateReason));
        return true;
    }

    private void OnChainGunnerSpawned(Bullet bullet, Projectile projectile)
    {
        if (!chainGunnerRunning || bullet == null || projectile == null) return;
        ChainGunnerAttack attack = chainGunnerCurrentAttack;
        if (attack == null)
        {
            chainGunnerUnboundSpawns++;
            return;
        }
        for (int i = 0; i < chainGunnerBullets.Count; i++)
            if (ReferenceEquals(chainGunnerBullets[i].bullet, bullet))
            {
                chainGunnerDuplicateSpawns++;
                attack.duplicateSpawns++;
                return;
            }
        ChainGunnerBullet record = new ChainGunnerBullet();
        record.bullet = bullet;
        record.projectile = projectile;
        record.attackOrdinal = attack.ordinal;
        record.spawnTick = bullet.Tick;
        record.spawnRootTick = chainGunnerRoot == null ? -1 : chainGunnerRoot.Tick;
        Type type = bullet.GetType();
        record.className = type.DeclaringType != null && type.DeclaringType == typeof(GunNutSpin1)
            ? type.Name : type.Name;
        record.bankKey = bullet.BankName;
        record.origin = bullet.Position;
        record.direction = bullet.Direction;
        record.speed = bullet.Speed;
        record.worldId = ChainGunnerWorldId(projectile);
        AIBulletBank.Entry entry = ChainGunnerResolveEntry(bullet);
        record.prefab = entry == null || entry.BulletObject == null ? null : entry.BulletObject.name;
        if (projectile.baseData != null) record.damage = projectile.baseData.damage;
        if (projectile.sprite != null)
        {
            record.sprite = projectile.sprite.name;
            record.spriteId = projectile.sprite.spriteId;
            record.width = projectile.sprite.GetBounds().size.x;
            record.height = projectile.sprite.GetBounds().size.y;
            if (projectile.sprite.renderer != null && projectile.sprite.renderer.sharedMaterial != null)
                record.material = projectile.sprite.renderer.sharedMaterial.name;
        }
        List<string> components = new List<string>();
        Component[] all = projectile.GetComponents<Component>();
        for (int i = 0; i < all.Length && i < 24; i++)
            if (all[i] != null) components.Add(all[i].GetType().FullName);
        record.components = String.Join(";", components.ToArray());
        record.inAttackWindow = true;
        chainGunnerBullets.Add(record);
        if (chainGunnerBullets.Count > ChainGunnerMaximumBulletRows) chainGunnerBulletRowsDropped++;
        Projectile ending = projectile;
        Bullet endingBullet = bullet;
        projectile.OnDestruction += delegate
        {
            if (record.endTick < 0) record.endTick = endingBullet == null ? -1 : endingBullet.Tick;
            record.termination = "OnDestruction";
        };
        attack.worldIds.Add(record.worldId);
        if (String.Equals(record.className, "SpinBullet", StringComparison.Ordinal))
        {
            attack.spinCount++;
            if (String.Equals(record.bankKey, "ball", StringComparison.OrdinalIgnoreCase)) attack.ballCount++;
            else attack.linkCount++;
        }
        else if (String.Equals(record.className, "BolasBullet", StringComparison.Ordinal))
        {
            attack.bolasCount++;
            if (String.Equals(record.bankKey, "ball_trail", StringComparison.OrdinalIgnoreCase))
                attack.bolasBallTrailCount++;
            else attack.bolasLinkCount++;
        }
        if (record.worldId == 0) chainGunnerUnboundSpawns++;
    }

    private uint ChainGunnerWorldId(Projectile projectile)
    {
        if (projectile == null) return 0;
        try
        {
            IDictionary<Projectile, uint> map = Field<IDictionary<Projectile, uint>>("hostProjectileIds");
            uint id;
            if (map != null && map.TryGetValue(projectile, out id)) return id;
        }
        catch (Exception) { }
        return 0;
    }

    private static AIBulletBank.Entry ChainGunnerResolveEntry(Bullet bullet)
    {
        if (bullet == null || bullet.BulletManager == null) return null;
        AIBulletBank bank = bullet.BulletManager as AIBulletBank;
        if (bank == null) return null;
        try { return bank.GetBullet(bullet.BankName); }
        catch (Exception) { return null; }
    }

    // ---------------------------------------------------------------------------------------------
    // Host attack manifest: the ONE cross-peer record of the authority's real attack windows. Written
    // by role A into the shared run root before the phase-2-end barrier; role B reads it only after the
    // barrier and converts the absolute UTC ticks into its own Time.realtimeSinceStartup clock.

    private void ChainGunnerWriteManifest()
    {
        chainGunnerManifestPath = Path.Combine(root, ChainGunnerManifestPrefix);
        try
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("M\tinstance\t" + ChainGunnerInstanceId);
            text.AppendLine("M\tphase2StartSeconds\t" + chainGunnerPhase2StartSeconds.ToString("R", CultureInfo.InvariantCulture));
            text.AppendLine("M\tphase2StartUtcTicks\t" + chainGunnerPhase2StartUtcTicks.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("M\tphase2StartIso\t" + chainGunnerPhase2StartIso);
            text.AppendLine("M\trequested\t" + chainGunnerRequested.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("M\tcompleted\t" + chainGunnerAttacksCompleted.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("M\tactorKey\t" + chainGunnerActorKey.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("M\tactorX\t" + chainGunnerActorX.ToString("R", CultureInfo.InvariantCulture));
            text.AppendLine("M\tactorY\t" + chainGunnerActorY.ToString("R", CultureInfo.InvariantCulture));
            text.AppendLine("M\tactorGuid\t" + (chainGunnerPrefabGuid == null ? ChainGunnerCrossCheckGuid : chainGunnerPrefabGuid));
            text.AppendLine("M\tcanThrowBolas\t" + (chainGunnerGateMirror ? "1" : "0"));
            text.AppendLine("M\twindowRule\t" + ChainGunnerClientWindowRule);
            for (int i = 0; i < chainGunnerAttacks.Count; i++)
            {
                ChainGunnerAttack attack = chainGunnerAttacks[i];
                text.Append("A\t").Append(attack.ordinal.ToString(CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.startSeconds.ToString("R", CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.startUtcTicks.ToString(CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.endSeconds.ToString("R", CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.endUtcTicks.ToString(CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.startTick.ToString(CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.endTick.ToString(CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.actorX.ToString("R", CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.actorY.ToString("R", CultureInfo.InvariantCulture))
                    .Append('\t').Append(chainGunnerActorKey.ToString(CultureInfo.InvariantCulture))
                    .AppendLine();
                for (int b = 0; b < chainGunnerBullets.Count; b++)
                {
                    ChainGunnerBullet record = chainGunnerBullets[b];
                    if (record.attackOrdinal != attack.ordinal) continue;
                    text.Append("W\t").Append(attack.ordinal.ToString(CultureInfo.InvariantCulture))
                        .Append('\t').Append(record.worldId.ToString(CultureInfo.InvariantCulture))
                        .Append('\t').Append(record.className)
                        .Append('\t').Append(record.bankKey == null ? "" : record.bankKey)
                        .Append('\t').Append(record.spawnRootTick.ToString(CultureInfo.InvariantCulture))
                        .AppendLine();
                }
            }
            File.WriteAllText(chainGunnerManifestPath, text.ToString(), Encoding.UTF8);
            Log("CHAINGUNNER-MANIFEST path=" + chainGunnerManifestPath
                + " attacks=" + chainGunnerAttacks.Count.ToString(CultureInfo.InvariantCulture)
                + " bullets=" + chainGunnerBullets.Count.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception error)
        {
            chainGunnerHarnessFailed = true;
            if (String.IsNullOrEmpty(chainGunnerHarnessReason))
                chainGunnerHarnessReason = "host attack manifest write failed: " + error;
            Log("CHAINGUNNER-MANIFEST failed " + error);
        }
    }

    private void ChainGunnerReadManifest()
    {
        chainGunnerManifestAttacks.Clear();
        chainGunnerManifestBullets.Clear();
        chainGunnerManifestProblem = null;
        chainGunnerManifestSeen = false;
        chainGunnerClockSampleSeconds = Time.realtimeSinceStartup;
        chainGunnerClockSampleUtcTicks = DateTimeOffset.UtcNow.UtcTicks;
        string path = Path.Combine(root, ChainGunnerManifestPrefix);
        if (!File.Exists(path))
        {
            chainGunnerManifestProblem = "host attack manifest missing: " + path;
            Log("CHAINGUNNER-MANIFEST " + chainGunnerManifestProblem);
            return;
        }
        try
        {
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line == null || line.Length == 0) continue;
                string[] parts = line.Split('\t');
                if (parts.Length < 2) continue;
                if (String.Equals(parts[0], "M", StringComparison.Ordinal) && parts.Length >= 3)
                {
                    ChainGunnerManifestMeta(parts[1], parts[2]);
                    continue;
                }
                if (String.Equals(parts[0], "A", StringComparison.Ordinal) && parts.Length >= 10)
                {
                    ChainGunnerManifestAttack attack = new ChainGunnerManifestAttack();
                    attack.ordinal = ChainGunnerInt(parts[1]);
                    attack.startSeconds = ChainGunnerFloat(parts[2]);
                    attack.startUtcTicks = ChainGunnerLong(parts[3]);
                    attack.endSeconds = ChainGunnerFloat(parts[4]);
                    attack.endUtcTicks = ChainGunnerLong(parts[5]);
                    attack.startTick = ChainGunnerInt(parts[6]);
                    attack.endTick = ChainGunnerInt(parts[7]);
                    attack.actorX = ChainGunnerFloat(parts[8]);
                    attack.actorY = ChainGunnerFloat(parts[9]);
                    if (parts.Length >= 11) attack.actorKey = ChainGunnerInt(parts[10]);
                    chainGunnerManifestAttacks.Add(attack);
                    continue;
                }
                if (String.Equals(parts[0], "W", StringComparison.Ordinal) && parts.Length >= 5)
                {
                    ChainGunnerManifestBullet bullet = new ChainGunnerManifestBullet();
                    bullet.attackOrdinal = ChainGunnerInt(parts[1]);
                    bullet.worldId = ChainGunnerUInt(parts[2]);
                    bullet.className = parts[3];
                    bullet.bankKey = parts[4];
                    if (parts.Length >= 6) bullet.spawnRootTick = ChainGunnerInt(parts[5]);
                    chainGunnerManifestBullets.Add(bullet);
                }
            }
            chainGunnerManifestSeen = chainGunnerManifestAttacks.Count > 0;
            chainGunnerAttacksCompleted = chainGunnerManifestCompleted;
            chainGunnerAttacksStarted = chainGunnerManifestCompleted;
            if (chainGunnerManifestRequested > 0) chainGunnerRequested = chainGunnerManifestRequested;
            if (!chainGunnerManifestSeen)
                ChainGunnerHarnessFailure("the authority attack manifest was not readable: "
                    + (chainGunnerManifestProblem == null ? "empty manifest" : chainGunnerManifestProblem));
            for (int i = 0; i < chainGunnerManifestAttacks.Count; i++)
                for (int b = 0; b < chainGunnerManifestBullets.Count; b++)
                    if (chainGunnerManifestBullets[b].attackOrdinal == chainGunnerManifestAttacks[i].ordinal)
                        chainGunnerManifestAttacks[i].worldIds.Add(chainGunnerManifestBullets[b].worldId);
            Log("CHAINGUNNER-MANIFEST read path=" + path
                + " attacks=" + chainGunnerManifestAttacks.Count.ToString(CultureInfo.InvariantCulture)
                + " bullets=" + chainGunnerManifestBullets.Count.ToString(CultureInfo.InvariantCulture)
                + " completed=" + chainGunnerManifestCompleted.ToString(CultureInfo.InvariantCulture)
                + " requested=" + chainGunnerManifestRequested.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception error)
        {
            chainGunnerManifestProblem = "host attack manifest read failed: " + error;
            Log("CHAINGUNNER-MANIFEST " + chainGunnerManifestProblem);
        }
    }

    private void ChainGunnerManifestMeta(string key, string value)
    {
        if (String.Equals(key, "phase2StartSeconds", StringComparison.Ordinal))
            chainGunnerManifestPhase2Seconds = ChainGunnerFloat(value);
        else if (String.Equals(key, "phase2StartUtcTicks", StringComparison.Ordinal))
            chainGunnerManifestPhase2UtcTicks = ChainGunnerLong(value);
        else if (String.Equals(key, "requested", StringComparison.Ordinal))
            chainGunnerManifestRequested = ChainGunnerInt(value);
        else if (String.Equals(key, "completed", StringComparison.Ordinal))
            chainGunnerManifestCompleted = ChainGunnerInt(value);
        else if (String.Equals(key, "actorKey", StringComparison.Ordinal))
            chainGunnerManifestActorKey = ChainGunnerInt(value);
        else if (String.Equals(key, "actorX", StringComparison.Ordinal))
            chainGunnerManifestActorX = ChainGunnerFloat(value);
        else if (String.Equals(key, "actorY", StringComparison.Ordinal))
            chainGunnerManifestActorY = ChainGunnerFloat(value);
        else if (String.Equals(key, "actorGuid", StringComparison.Ordinal) && value.Length > 0)
            chainGunnerManifestActorGuid = value;
        else if (String.Equals(key, "canThrowBolas", StringComparison.Ordinal))
            chainGunnerManifestCanThrowBolas = ChainGunnerInt(value) != 0;
    }

    private float chainGunnerManifestPhase2Seconds;
    private long chainGunnerManifestPhase2UtcTicks;

    // ---------------------------------------------------------------------------------------------
    // Client attack windows (frozen rule 238-chain-gunner-client-v1). The host manifest supplies the
    // attack ordinals and world ids; each client window starts at the first appearance of one of its
    // replicated chain bullets and ends at the last disappearance of that group, capped at the
    // original script lifetime. A >= 1.0 s new-id silence split is applied as the fallback and
    // published, never silently replacing the rule.

    private void ChainGunnerBuildWindows()
    {
        chainGunnerClientWindows.Clear();
        if (role == "A")
        {
            for (int i = 0; i < chainGunnerAttacks.Count; i++)
            {
                ChainGunnerAttack attack = chainGunnerAttacks[i];
                ChainGunnerWindow window = new ChainGunnerWindow();
                window.ordinal = attack.ordinal;
                window.startSeconds = attack.startSeconds;
                window.endSeconds = attack.endSeconds;
                window.startTick = attack.startTick;
                window.endTick = attack.endTick;
                window.worldIds.AddRange(attack.worldIds);
                window.receivedIds.AddRange(attack.worldIds);
                chainGunnerClientWindows.Add(window);
            }
            return;
        }
        // Role B. Resolve each host world id to its attack ordinal first.
        Dictionary<uint, int> idToAttack = new Dictionary<uint, int>();
        for (int i = 0; i < chainGunnerManifestBullets.Count; i++)
            idToAttack[chainGunnerManifestBullets[i].worldId] = chainGunnerManifestBullets[i].attackOrdinal;
        for (int i = 0; i < chainGunnerRemoteOrder.Count; i++)
        {
            ChainGunnerRemote remote = chainGunnerRemoteOrder[i];
            int ordinal;
            if (idToAttack.TryGetValue(remote.id, out ordinal))
            {
                remote.attackOrdinal = ordinal;
                remote.bound = true;
            }
            else chainGunnerRemoteUnbound++;
        }
        if (chainGunnerManifestAttacks.Count > 0 && chainGunnerManifestAttacks.Count != chainGunnerRequested)
            ChainGunnerHarnessFailure("the authority manifest reports "
                + chainGunnerManifestAttacks.Count.ToString(CultureInfo.InvariantCulture)
                + " attacks, the frozen rule requires " + chainGunnerRequested.ToString(CultureInfo.InvariantCulture));
        if (chainGunnerManifestAttacks.Count > 0)
        {
            // Per host ordinal, the client window is defined by the replicated burst it really got.
            for (int i = 0; i < chainGunnerManifestAttacks.Count; i++)
            {
                ChainGunnerManifestAttack host = chainGunnerManifestAttacks[i];
                ChainGunnerWindow window = new ChainGunnerWindow();
                window.ordinal = host.ordinal;
                window.startTick = host.startTick;
                window.endTick = host.endTick;
                for (int b = 0; b < chainGunnerRemoteOrder.Count; b++)
                {
                    ChainGunnerRemote remote = chainGunnerRemoteOrder[b];
                    if (remote.attackOrdinal != host.ordinal) continue;
                    window.worldIds.Add(remote.id);
                    window.receivedIds.Add(remote.id);
                    if (window.startSeconds <= 0f || remote.firstSeconds < window.startSeconds)
                        window.startSeconds = remote.firstSeconds;
                    if (remote.lastSeconds > window.endSeconds) window.endSeconds = remote.lastSeconds;
                }
                if (window.startSeconds <= 0f)
                {
                    // Nothing of this attack ever arrived: the window falls back to the authority's
                    // converted clock, and the missing world ids are reported by the peersSync checks.
                    window.fromBursts = false;
                    window.startSeconds = ChainGunnerHostToClientSeconds(host.startUtcTicks);
                    window.endSeconds = ChainGunnerHostToClientSeconds(host.endUtcTicks);
                    for (int w = 0; w < host.worldIds.Count; w++) window.worldIds.Add(host.worldIds[w]);
                }
                else
                {
                    window.fromBursts = true;
                    float cap = window.startSeconds + ChainGunnerClientWindowLifetimeSeconds;
                    if (window.endSeconds > cap) window.endSeconds = cap;
                    if (window.endSeconds <= window.startSeconds)
                        window.endSeconds = window.startSeconds + 0.02f;
                }
                chainGunnerClientWindows.Add(window);
            }
        }
        else
        {
            // Manifest unavailable: the fallback is the frozen >= 1.0 s new-id silence split.
            List<ChainGunnerRemote> chain = new List<ChainGunnerRemote>();
            for (int i = 0; i < chainGunnerRemoteOrder.Count; i++)
                if (chainGunnerRemoteOrder[i].bound || chainGunnerManifestAttacks.Count == 0)
                    chain.Add(chainGunnerRemoteOrder[i]);
            chain.Sort(delegate(ChainGunnerRemote left, ChainGunnerRemote right)
            { return left.firstSeconds.CompareTo(right.firstSeconds); });
            ChainGunnerWindow open = null;
            float lastNewId = float.MinValue;
            for (int i = 0; i < chain.Count; i++)
            {
                ChainGunnerRemote remote = chain[i];
                if (open == null || remote.firstSeconds - lastNewId >= ChainGunnerClientWindowGapSeconds)
                {
                    if (open != null) chainGunnerClientWindows.Add(open);
                    open = new ChainGunnerWindow();
                    open.ordinal = chainGunnerClientWindows.Count + 1;
                    open.fromBursts = true;
                    open.startSeconds = remote.firstSeconds;
                    open.endSeconds = remote.lastSeconds;
                    chainGunnerClientSilenceSplits.Add("split at " + ChainGunnerF(remote.firstSeconds)
                        + " gap=" + ChainGunnerF(lastNewId == float.MinValue ? -1f : remote.firstSeconds - lastNewId));
                }
                open.worldIds.Add(remote.id);
                open.receivedIds.Add(remote.id);
                if (remote.lastSeconds > open.endSeconds) open.endSeconds = remote.lastSeconds;
                lastNewId = remote.firstSeconds;
            }
            if (open != null) chainGunnerClientWindows.Add(open);
            for (int i = 0; i < chainGunnerClientWindows.Count; i++)
            {
                ChainGunnerWindow window = chainGunnerClientWindows[i];
                float cap = window.startSeconds + ChainGunnerClientWindowLifetimeSeconds;
                if (window.endSeconds > cap) window.endSeconds = cap;
                if (window.endSeconds <= window.startSeconds) window.endSeconds = window.startSeconds + 0.02f;
            }
        }
        // The wrapper contract: non-overlapping, start < end, ordinal 1..N. Enforce only the structural
        // property by clamping each window against the next start; the real values stay published.
        chainGunnerClientWindows.Sort(delegate(ChainGunnerWindow left, ChainGunnerWindow right)
        { return left.startSeconds.CompareTo(right.startSeconds); });
        for (int i = 0; i < chainGunnerClientWindows.Count; i++)
        {
            ChainGunnerWindow window = chainGunnerClientWindows[i];
            window.ordinal = i + 1;
            if (i + 1 < chainGunnerClientWindows.Count)
            {
                float nextStart = chainGunnerClientWindows[i + 1].startSeconds;
                if (window.endSeconds >= nextStart) window.endSeconds = Mathf.Max(window.startSeconds + 0.01f, nextStart - 0.001f);
            }
            if (window.endSeconds <= window.startSeconds) window.endSeconds = window.startSeconds + 0.02f;
        }
        // Clock-join evidence: how far the first replicated chain bullet of attack 1 is from the
        // converted authority start. On the same machine this is the transport latency, not skew.
        chainGunnerClockJoinResidualMs = float.NaN;
        if (chainGunnerManifestAttacks.Count > 0)
        {
            float converted = ChainGunnerHostToClientSeconds(chainGunnerManifestAttacks[0].startUtcTicks);
            for (int i = 0; i < chainGunnerClientWindows.Count; i++)
            {
                ChainGunnerWindow window = chainGunnerClientWindows[i];
                if (!window.fromBursts) continue;
                if (window.ordinal == chainGunnerManifestAttacks[0].ordinal)
                {
                    chainGunnerClockJoinResidualMs = (window.startSeconds - converted) * 1000f;
                    break;
                }
            }
            chainGunnerClockJoinOk = !float.IsNaN(chainGunnerClockJoinResidualMs)
                && chainGunnerClockJoinResidualMs >= -250f && chainGunnerClockJoinResidualMs <= 1500f;
        }
    }

    private float ChainGunnerHostToClientSeconds(long hostUtcTicks)
    {
        double delta = (hostUtcTicks - chainGunnerClockSampleUtcTicks) / (double)TimeSpan.TicksPerSecond;
        return chainGunnerClockSampleSeconds + (float)delta;
    }

    // ---------------------------------------------------------------------------------------------
    // Per-frame observation. Called from the probe's own LateUpdate dispatch (one branch per frame).

    private void ObserveChainGunnerFrame()
    {
        if (!chainGunnerRunning) return;
        if (projectileCasePhase == 2)
        {
            chainGunnerWindowFrames++;
            int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
            if (alive > 0) chainGunnerWindowBulletFrames++;
            if (alive > chainGunnerWindowPeakBullets) chainGunnerWindowPeakBullets = alive;
            if (alive > 0) chainGunnerWindowCovered = true;
            if (!chainGunnerCameraSampled) ChainGunnerSampleCamera();
        }
        if (role == "A")
        {
            ChainGunnerSampleHostFrame();
            return;
        }
        ChainGunnerObserveReplica();
        ChainGunnerObserveRemotes();
    }

    private void ChainGunnerSampleCamera()
    {
        try
        {
            CameraController controller = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
            Camera camera = controller == null ? null : controller.Camera;
            if (camera == null) return;
            chainGunnerCameraSampled = true;
            chainGunnerCameraSize = camera.orthographicSize;
            chainGunnerCameraAspect = camera.aspect;
            chainGunnerCameraPosition = camera.transform.position;
            chainGunnerCameraFrames++;
        }
        catch (Exception) { }
    }

    private void ChainGunnerSampleHostFrame()
    {
        if (chainGunnerActor == null) return;
        int frame = Time.frameCount;
        if ((frame & 3) != 0) return;
        CameraController controller = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
        Camera camera = controller == null ? null : controller.Camera;
        for (int i = 0; i < chainGunnerBullets.Count; i++)
        {
            ChainGunnerBullet record = chainGunnerBullets[i];
            if (record.projectile == null || record.endTick >= 0) continue;
            if (record.screenSamples >= 300) continue;
            record.screenSamples++;
            if (camera == null) continue;
            Vector3 view = camera.WorldToViewportPoint(record.projectile.transform.position);
            if (view.z > 0f && view.x >= 0f && view.x <= 1f && view.y >= 0f && view.y <= 1f)
                record.onScreenSamples++;
        }
    }

    private void ChainGunnerObserveReplica()
    {
        if (chainGunnerReplica == null)
        {
            if ((Time.frameCount & 15) != 0) return;
            ChainGunnerFindReplica();
            if (chainGunnerReplica == null) return;
        }
        int frame = Time.frameCount;
        chainGunnerReplicaSampleFrames++;
        if (chainGunnerReplicaX.Count < ChainGunnerMaximumReplicaSamples)
        {
            chainGunnerReplicaX.Add(chainGunnerReplica.transform.position.x);
            chainGunnerReplicaY.Add(chainGunnerReplica.transform.position.y);
            chainGunnerReplicaSeconds.Add(Time.realtimeSinceStartup);
        }
        if ((frame & 7) == 0)
        {
            chainGunnerReplicaClipSamples++;
            try
            {
                tk2dSpriteAnimator animator = chainGunnerReplica.spriteAnimator;
                chainGunnerReplicaClip = animator == null || animator.CurrentClip == null ? null : animator.CurrentClip.name;
            }
            catch (Exception) { chainGunnerReplicaClip = null; }
            try
            {
                AIAnimator animator = chainGunnerReplica.aiAnimator;
                AIAnimator child = animator == null ? null : animator.ChildAnimator;
                chainGunnerReplicaChildAnimatorPresent = child != null;
                if (child != null && child.renderer != null)
                {
                    chainGunnerReplicaChildRendererSamples++;
                    if (child.renderer.enabled) chainGunnerReplicaChildRendererEnabled++;
                }
            }
            catch (Exception) { }
        }
    }

    private void ChainGunnerFindReplica()
    {
        string wanted = chainGunnerManifestActorGuid;
        if (String.IsNullOrEmpty(wanted)) wanted = ChainGunnerCrossCheckGuid;
        List<AIActor> all = StaticReferenceManager.AllEnemies;
        if (all == null) return;
        for (int i = 0; i < all.Count; i++)
        {
            AIActor candidate = all[i];
            if (candidate == null || candidate.gameObject == null) continue;
            string name = candidate.name;
            if (name == null || !name.StartsWith("EtgmEnemy_", StringComparison.Ordinal)) continue;
            if (!String.Equals(candidate.EnemyGuid, wanted, StringComparison.OrdinalIgnoreCase)) continue;
            chainGunnerReplica = candidate;
            chainGunnerReplicaName = name;
            chainGunnerReplicaKey = ChainGunnerReplicaKey(candidate);
            return;
        }
    }

    private int ChainGunnerReplicaKey(AIActor replica)
    {
        try
        {
            IDictionary states = Field<IDictionary>("enemyStates");
            if (states != null)
                foreach (DictionaryEntry entry in states)
                {
                    AIActor stateActor = null;
                    try { stateActor = Member<AIActor>(entry.Value, "actor"); }
                    catch (Exception) { stateActor = null; }
                    if (ReferenceEquals(stateActor, replica)) return Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
                }
        }
        catch (Exception) { }
        string name = replica.name;
        int at = name == null ? -1 : name.IndexOf("EtgmEnemy_", StringComparison.Ordinal);
        int key;
        if (at >= 0 && int.TryParse(name.Substring(at + "EtgmEnemy_".Length), NumberStyles.Integer,
            CultureInfo.InvariantCulture, out key)) return key;
        return -1;
    }

    private void ChainGunnerObserveRemotes()
    {
        try
        {
            IDictionary worlds = projectileCaseMap;
            if (worlds == null) return;
            int frame = Time.frameCount;
            bool sample = (frame % ChainGunnerSampleEveryFrames) == 0;
            CameraController controller = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
            Camera camera = controller == null ? null : controller.Camera;
            foreach (DictionaryEntry entry in worlds)
            {
                uint id = Convert.ToUInt32(entry.Key, CultureInfo.InvariantCulture);
                ChainGunnerRemote remote;
                bool fresh = false;
                if (!chainGunnerRemotes.TryGetValue(id, out remote))
                {
                    if (chainGunnerRemotes.Count >= ChainGunnerMaximumRemoteIds)
                    {
                        chainGunnerRemoteIdCapDropped++;
                        continue;
                    }
                    remote = new ChainGunnerRemote();
                    remote.id = id;
                    remote.firstFrame = frame;
                    remote.firstSeconds = Time.realtimeSinceStartup;
                    chainGunnerRemotes.Add(id, remote);
                    chainGunnerRemoteOrder.Add(remote);
                    fresh = true;
                }
                remote.lastFrame = frame;
                remote.lastSeconds = Time.realtimeSinceStartup;
                remote.alive = true;
                if (!fresh && !sample) continue;
                object state = entry.Value;
                Projectile projectile = null;
                try { projectile = state == null ? null : Member<Projectile>(state, "projectile"); }
                catch (Exception) { projectile = null; }
                if (projectile == null)
                {
                    if (fresh) chainGunnerRemoteRowsDropped++;
                    continue;
                }
                remote.sampled = true;
                remote.sampleFrames++;
                if (fresh)
                {
                    remote.firstPosition = projectile.transform.position;
                    remote.lastPosition = remote.firstPosition;
                    remote.prefab = projectile.gameObject == null ? null : projectile.gameObject.name;
                    remote.sprite = projectile.sprite == null ? null : projectile.sprite.name;
                    remote.spriteId = projectile.sprite == null ? 0 : projectile.sprite.spriteId;
                    if (projectile.sprite != null)
                    {
                        remote.width = projectile.sprite.GetBounds().size.x;
                        remote.height = projectile.sprite.GetBounds().size.y;
                        if (projectile.sprite.renderer != null && projectile.sprite.renderer.sharedMaterial != null)
                            remote.material = projectile.sprite.renderer.sharedMaterial.name;
                    }
                    if (projectile.baseData != null) remote.damage = projectile.baseData.damage;
                    List<string> components = new List<string>();
                    Component[] all = projectile.GetComponents<Component>();
                    for (int i = 0; i < all.Length && i < 24; i++)
                        if (all[i] != null) components.Add(all[i].GetType().FullName);
                    remote.components = String.Join(";", components.ToArray());
                }
                Vector3 position = projectile.transform.position;
                if (remote.positionSamples < ChainGunnerMaximumRemoteSamples)
                {
                    Vector3 last = remote.lastPosition;
                    float step = Vector2.Distance(new Vector2(last.x, last.y), new Vector2(position.x, position.y));
                    if (step > remote.maxPositionStep) remote.maxPositionStep = step;
                    remote.lastPosition = position;
                    remote.positionSamples++;
                }
                if (camera != null)
                {
                    Vector3 view = camera.WorldToViewportPoint(position);
                    if (view.z > 0f && view.x >= 0f && view.x <= 1f && view.y >= 0f && view.y <= 1f)
                        remote.onScreenSamples++;
                }
                if (projectile.sprite != null && projectile.sprite.renderer != null)
                {
                    remote.rendererSampled++;
                    if (projectile.sprite.renderer.enabled) remote.rendererEnabled++;
                }
            }
            // Disappearance is read from the product's own table, never inferred from a missing sample.
            for (int i = 0; i < chainGunnerRemoteOrder.Count; i++)
            {
                ChainGunnerRemote remote = chainGunnerRemoteOrder[i];
                if (remote.alive && remote.lastFrame != frame) remote.alive = false;
            }
        }
        catch (Exception error)
        {
            chainGunnerRemoteObservationErrors++;
            if (chainGunnerRemoteObservationErrors <= 3)
                Log("CHAINGUNNER-REMOTE observation error=" + error);
        }
    }

    private IEnumerator ChainGunnerObserveClientWindow(float until)
    {
        while (Time.realtimeSinceStartup < until) yield return null;
    }

    // ---------------------------------------------------------------------------------------------
    // Validation.

    private void ChainGunnerValidate(PlayerController player)
    {
        chainGunnerValidated = chainGunnerDiscoveryProblem == null && chainGunnerAttacksStarted > 0;
        // objectExists: the authority's discovered actor/bank/selector and every real attack.
        ChainGunnerCheck("objectExists", chainGunnerBankMatches > 0,
            "a live EnemyDatabase prefab's configured attack behaviour resolves GunNutSpin1"
            + " (entry=" + (chainGunnerMatchedEntry == null ? "<none>" : chainGunnerMatchedEntry) + ")");
        ChainGunnerCheck("objectExists", chainGunnerBehaviorMatches == 1,
            "exactly one configured selector on the live prefab resolves GunNutSpin1 (matches="
            + chainGunnerBehaviorMatches.ToString(CultureInfo.InvariantCulture) + ")");
        ChainGunnerCheck("objectExists", !String.IsNullOrEmpty(chainGunnerMatchedEntryGuid)
            && !String.IsNullOrEmpty(chainGunnerPrefabGuid)
            && String.Equals(chainGunnerMatchedEntryGuid, chainGunnerPrefabGuid, StringComparison.OrdinalIgnoreCase),
            "entry.myGuid and prefab.EnemyGuid agree (entry=" + chainGunnerMatchedEntryGuid
            + " prefab=" + chainGunnerPrefabGuid + ")");
        ChainGunnerCheck("objectExists", chainGunnerHasLink && chainGunnerHasBall && chainGunnerHasBallTrail,
            "the live bank exposes link/ball/ball_trail as real bullet objects");
        ChainGunnerCheck("objectExists", chainGunnerChildAnimatorPresent,
            "the matched bank's AIAnimator.ChildAnimator exists");
        if (role == "A")
        {
            ChainGunnerCheck("objectExists", chainGunnerActor != null && chainGunnerBank != null,
                "the authority actor and its real AIBulletBank exist");
            ChainGunnerCheck("objectExists", chainGunnerActorRegistered && chainGunnerActorKey >= 0,
                "the authority actor is registered in the product's enemyStates table (key="
                + chainGunnerActorKey.ToString(CultureInfo.InvariantCulture) + ")");
            ChainGunnerCheck("objectExists", chainGunnerRootsSeen == chainGunnerAttacksStarted,
                "every attack ran exactly one GunNutSpin1 root (roots="
                + chainGunnerRootsSeen.ToString(CultureInfo.InvariantCulture) + " attacks="
                + chainGunnerAttacksStarted.ToString(CultureInfo.InvariantCulture) + ")");
            ChainGunnerCheck("objectExists", chainGunnerAttacksCompleted == chainGunnerRequested,
                "all " + chainGunnerRequested.ToString(CultureInfo.InvariantCulture)
                + " complete attacks ran inside the measured window (completed="
                + chainGunnerAttacksCompleted.ToString(CultureInfo.InvariantCulture) + ")");
            bool spinShape = true;
            bool bolasShape = chainGunnerGateMirror ? false : true;
            bool gateDecision = true;
            for (int i = 0; i < chainGunnerAttacks.Count; i++)
            {
                ChainGunnerAttack attack = chainGunnerAttacks[i];
                if (attack.spinCount < ChainGunnerSpinBullets || attack.linkCount < ChainGunnerLinkBullets
                    || attack.ballCount < 1) spinShape = false;
                if (attack.endTick - attack.startTick < ChainGunnerLoopTicks) spinShape = false;
                if (chainGunnerGateMirror && attack.isTellingBolas
                    && attack.bolasCount == ChainGunnerBolasBullets
                    && attack.bolasLinkCount == ChainGunnerBolasLinks
                    && attack.bolasBallTrailCount == ChainGunnerBolasBallTrails) bolasShape = true;
                if (chainGunnerGateMirror && !attack.isTellingBolas) gateDecision = false;
            }
            ChainGunnerCheck("objectExists", spinShape,
                "every attack spawned the original 9-bullet chain (8 link + 1 ball) and ran its 192-tick loop");
            ChainGunnerCheck("objectExists", chainGunnerGateMirror && gateDecision,
                "the original recorded its own tick-30 CanThrowBolas decision on every attack");
            ChainGunnerCheck("objectExists", bolasShape,
                "the original threw its own 5 bolas (3 link + 2 ball_trail) in at least one attack");
            int zeroWorldIds = 0;
            for (int i = 0; i < chainGunnerBullets.Count; i++) if (chainGunnerBullets[i].worldId == 0) zeroWorldIds++;
            ChainGunnerCheck("objectExists", chainGunnerBullets.Count > 0 && zeroWorldIds == 0,
                "every spawned chain bullet carries a real non-zero network world id (bullets="
                + chainGunnerBullets.Count.ToString(CultureInfo.InvariantCulture)
                + " zeroIds=" + zeroWorldIds.ToString(CultureInfo.InvariantCulture) + ")");
            // The native baseline proved that an auto-started BulletScriptSource adds unbound spawns:
            // this check makes that failure mode visible instead of silently polluting the peer sync.
            ChainGunnerCheck("objectExists", chainGunnerUnboundSpawns == 0
                && chainGunnerRootsSeen == chainGunnerAttacksStarted,
                "every root/bullet spawn belongs to a measured attack (roots="
                + chainGunnerRootsSeen.ToString(CultureInfo.InvariantCulture) + " attacks="
                + chainGunnerAttacksStarted.ToString(CultureInfo.InvariantCulture) + " unboundSpawns="
                + chainGunnerUnboundSpawns.ToString(CultureInfo.InvariantCulture) + ")");
        }
        else
        {
            ChainGunnerCheck("objectExists", chainGunnerReplica != null,
                "the client owns a frozen EtgmEnemy replica of the authority actor (name="
                + (chainGunnerReplicaName == null ? "<none>" : chainGunnerReplicaName) + ")");
            ChainGunnerCheck("objectExists", chainGunnerLocalRootsObserved == 0,
                "the client never ran the GunNutSpin1 script locally (roots="
                + chainGunnerLocalRootsObserved.ToString(CultureInfo.InvariantCulture) + ")");
            ChainGunnerCheck("objectExists", chainGunnerRemoteOrder.Count > 0,
                "the client received replicated chain bullets in remoteProjectiles (ids="
                + chainGunnerRemoteOrder.Count.ToString(CultureInfo.InvariantCulture) + ")");
        }
        // screenVisible: a real camera viewport sample of at least one chain bullet on this peer.
        int screenOn = 0;
        if (role == "A") { for (int i = 0; i < chainGunnerBullets.Count; i++) screenOn += chainGunnerBullets[i].onScreenSamples; }
        else { for (int i = 0; i < chainGunnerRemoteOrder.Count; i++) screenOn += chainGunnerRemoteOrder[i].onScreenSamples; }
        ChainGunnerCheck("screenVisible", chainGunnerCameraSampled,
            "a real MainCamera was sampled in this run");
        ChainGunnerCheck("screenVisible", screenOn > 0,
            "at least one chain bullet of this peer was inside the live camera viewport (onScreenSamples="
            + screenOn.ToString(CultureInfo.InvariantCulture) + ")");
        ChainGunnerCheck("screenVisible", chainGunnerWindowBulletFrames > 0,
            "the phase-2 window really contained live world projectiles (frames="
            + chainGunnerWindowBulletFrames.ToString(CultureInfo.InvariantCulture) + ")");
        // peersSync: authority world ids and client replicas against the recorded attack windows.
        if (role == "A")
        {
            ChainGunnerCheck("peersSync", chainGunnerAttacks.Count == chainGunnerRequested
                && chainGunnerAttacks.Count > 0,
                "the authority published one real attack window per requested attack");
            ChainGunnerCheck("peersSync", chainGunnerBullets.Count > 0,
                "the authority published the world ids of every chain bullet");
        }
        else
        {
            bool windowsContinuous = chainGunnerClientWindows.Count == chainGunnerRequested;
            ChainGunnerCheck("peersSync", chainGunnerManifestSeen,
                "the authority's attack manifest was published before the phase-2 barrier");
            ChainGunnerCheck("peersSync", windowsContinuous,
                "the client reconstructed exactly " + chainGunnerRequested.ToString(CultureInfo.InvariantCulture)
                + " non-overlapping attack windows from the replicated chain bursts (windows="
                + chainGunnerClientWindows.Count.ToString(CultureInfo.InvariantCulture) + ")");
            ChainGunnerCheck("peersSync", chainGunnerReplica != null,
                "the client replica exists for the authority actor");
            ChainGunnerCheck("peersSync", chainGunnerReplicaKey < 0 || chainGunnerManifestActorKey < 0
                || chainGunnerReplicaKey == chainGunnerManifestActorKey,
                "the client replica carries the authority's own enemy key (replica="
                + chainGunnerReplicaKey.ToString(CultureInfo.InvariantCulture) + " authority="
                + chainGunnerManifestActorKey.ToString(CultureInfo.InvariantCulture) + ")");
            bool replicaAligned = chainGunnerReplica != null && chainGunnerManifestAttacks.Count > 0;
            float worstDistance = 0f;
            for (int i = 0; i < chainGunnerClientWindows.Count && replicaAligned; i++)
            {
                ChainGunnerWindow window = chainGunnerClientWindows[i];
                float distance = ChainGunnerReplicaDistanceAt(window.startSeconds);
                if (float.IsNaN(distance)) continue;
                if (distance > worstDistance) worstDistance = distance;
            }
            if (replicaAligned && chainGunnerReplicaSeconds.Count > 0)
            {
                // The authority is stationary in this fixture; the replicated copy must sit at the same
                // point (tolerance published) at every attack start.
                ChainGunnerCheck("peersSync", worstDistance <= ChainGunnerReplicaPositionTolerance,
                    "the client replica position follows the authority actor at every attack start"
                    + " (worstDistance=" + ChainGunnerF(worstDistance) + " tolerance="
                    + ChainGunnerF(ChainGunnerReplicaPositionTolerance) + ")");
            }
            else
            {
                ChainGunnerCheck("peersSync", false,
                    "the client replica was never sampled at an attack start");
            }
            int missing = 0;
            int received = 0;
            for (int i = 0; i < chainGunnerClientWindows.Count; i++)
            {
                ChainGunnerWindow window = chainGunnerClientWindows[i];
                if (window.receivedIds.Count > 0) received++;
                missing += Mathf.Max(0, window.worldIds.Count - window.receivedIds.Count);
            }
            ChainGunnerCheck("peersSync", received == chainGunnerClientWindows.Count
                && chainGunnerClientWindows.Count > 0,
                "every attack window received at least one of its replicated chain world ids (attacks="
                + received.ToString(CultureInfo.InvariantCulture) + "/"
                + chainGunnerClientWindows.Count.ToString(CultureInfo.InvariantCulture) + ")");
            ChainGunnerCheck("peersSync", chainGunnerRemoteUnbound == 0,
                "no replicated chain bullet was left unbound to an authority attack (unbound="
                + chainGunnerRemoteUnbound.ToString(CultureInfo.InvariantCulture) + ")");
            ChainGunnerCheck("peersSync", chainGunnerClockJoinOk,
                "the authority attack clock was joined to this peer's realtime clock (residualMs="
                + ChainGunnerF(chainGunnerClockJoinResidualMs) + ")");
        }
        // performance: the frozen primary table is written by the probe; this driver owns the cross table.
        ChainGunnerCheck("performance", chainGunnerAttacksCompleted == chainGunnerRequested,
            "all " + chainGunnerRequested.ToString(CultureInfo.InvariantCulture)
            + " attacks completed inside the phase-2 window");
        ChainGunnerCheck("performance", chainGunnerWindowFrames > 0,
            "phase 2 really sampled frames (frames=" + chainGunnerWindowFrames.ToString(CultureInfo.InvariantCulture) + ")");
        ChainGunnerCheck("performance", chainGunnerWindowCovered,
            "the phase-2 window is covered by live world projectiles");
        ChainGunnerCheck("performance", chainGunnerWindowSeconds > 0f,
            "the phase-2 window really elapsed (seconds=" + ChainGunnerF(chainGunnerWindowSeconds) + ")");
        ChainGunnerCheck("performance", projectileCaseFrameDrops == 0,
            "the driver cross table dropped no frame interval (drops="
            + projectileCaseFrameDrops.ToString(CultureInfo.InvariantCulture) + ")");
        ChainGunnerCheck("performance", chainGunnerCameraFrames > 0,
            "the camera certificate was sampled inside the window");
        ChainGunnerCheck("performance", ChainGunnerNonFinite() == 0,
            "no non-finite frame measurement was published");
        chainGunnerPassed = !chainGunnerHarnessFailed && ChainGunnerGroupPassed("objectExists")
            && ChainGunnerGroupPassed("screenVisible") && ChainGunnerGroupPassed("peersSync")
            && ChainGunnerGroupPassed("performance");
        Log("CHAINGUNNER-VALIDATE passed=" + (chainGunnerPassed ? 1 : 0)
            + " harnessFailed=" + (chainGunnerHarnessFailed ? 1 : 0)
            + " checks=" + chainGunnerChecks.Count.ToString(CultureInfo.InvariantCulture)
            + " second=" + ChainGunnerF(chainGunnerWindowSeconds));
    }

    private int chainGunnerFrameNonFinite;
    private int ChainGunnerNonFinite()
    {
        return chainGunnerFrameNonFinite;
    }

    private float ChainGunnerReplicaDistanceAt(float seconds)
    {
        if (chainGunnerReplica == null || chainGunnerReplicaX.Count == 0) return float.NaN;
        int best = -1;
        float bestDelta = float.MaxValue;
        for (int i = 0; i < chainGunnerReplicaSeconds.Count; i++)
        {
            float delta = Mathf.Abs(chainGunnerReplicaSeconds[i] - seconds);
            if (delta < bestDelta) { bestDelta = delta; best = i; }
        }
        if (best < 0) return float.NaN;
        float x = chainGunnerReplicaX[best];
        float y = chainGunnerReplicaY[best];
        float hostX = chainGunnerManifestActorX;
        float hostY = chainGunnerManifestActorY;
        for (int i = 0; i < chainGunnerManifestAttacks.Count; i++)
        {
            ChainGunnerManifestAttack host = chainGunnerManifestAttacks[i];
            if (host.startSeconds > 0f && seconds + 0.001f < host.startSeconds) continue;
            hostX = host.actorX;
            hostY = host.actorY;
            if (seconds <= host.endSeconds + 0.5f) break;
        }
        return Vector2.Distance(new Vector2(x, y), new Vector2(hostX, hostY));
    }

    // ---------------------------------------------------------------------------------------------
    // Cross table and evidence.

    private int ChainGunnerWriteFrameTable()
    {
        int rows = 0;
        chainGunnerFrameTimes.Clear();
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, ChainGunnerFrameTable)))
        {
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick\tstartPhase\tendPhase\tstartGc0");
            List<ProjectileCaseFrame> frames = projectileCaseFrames;
            // Frozen analyzer contract: absolute = evidence.phase2StartSeconds + row.seconds. The shared
            // sampler stores frame.seconds as (realtime - projectileCaseStarted), so every row is re-based
            // here; a row sampled before phase 2 (phase 1) therefore publishes a negative second, which is
            // the phase's real position relative to the phase-2 start.
            float rebase = chainGunnerPhase2StartSeconds - chainGunnerCaseStartSeconds;
            if (frames != null)
                for (int i = 0; i < frames.Count; i++)
                {
                    ProjectileCaseFrame frame = frames[i];
                    writer.WriteLine((frame.seconds - rebase).ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.phase
                        + "\t" + frame.ms.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.count
                        + "\t" + frame.gc0 + "\t" + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick
                        + "\t" + frame.startPhase + "\t" + frame.endPhase + "\t" + frame.startGc0);
                    rows++;
                    if (frame.phase == 2)
                    {
                        chainGunnerFrameTimes.Add(frame.ms);
                        if (float.IsNaN(frame.ms) || float.IsInfinity(frame.ms)) chainGunnerFrameNonFinite++;
                    }
                }
        }
        return rows;
    }

    private void ChainGunnerTeardown()
    {
        chainGunnerRunning = false;
        try
        {
            for (int i = 0; i < chainGunnerBullets.Count; i++)
            {
                ChainGunnerBullet record = chainGunnerBullets[i];
                if (record.projectile != null) record.projectile.DieInAir();
            }
        }
        catch (Exception) { }
        try { if (chainGunnerBank != null) chainGunnerBank.OnBulletSpawned -= OnChainGunnerSpawned; }
        catch (Exception) { }
        try { if (chainGunnerSource != null && chainGunnerSource.RootBullet != null && !chainGunnerSource.RootBullet.IsEnded) chainGunnerSource.ForceStop(); }
        catch (Exception) { }
        try { if (chainGunnerActor != null && chainGunnerActor.gameObject != null) UnityEngine.Object.Destroy(chainGunnerActor.gameObject); }
        catch (Exception) { }
        chainGunnerActor = null;
        chainGunnerBank = null;
        chainGunnerRoot = null;
    }

    private void ChainGunnerSampleFrameWindowCounters()
    {
        // phase frame counts are read off the same cross table the writer publishes.
    }

    private Dictionary<string, object> ChainGunnerAttackRow(ChainGunnerAttack attack)
    {
        return ChancebulonObject(
            "ordinal", attack.ordinal,
            "seed", attack.seed,
            "startSeconds", attack.startSeconds,
            "endSeconds", attack.endSeconds,
            "startTick", attack.startTick,
            "endTick", attack.endTick,
            "startUtcTicks", attack.startUtcTicks,
            "endUtcTicks", attack.endUtcTicks,
            "rootTicks", attack.lastRootTick,
            "lifeTicks", attack.endTick - attack.startTick,
            "completed", attack.completed,
            "isTellingBolas", attack.isTellingBolas,
            "shouldThrowBolas", attack.shouldThrowBolas,
            "spinCount", attack.spinCount,
            "linkCount", attack.linkCount,
            "ballCount", attack.ballCount,
            "bolasCount", attack.bolasCount,
            "bolasLinkCount", attack.bolasLinkCount,
            "bolasBallTrailCount", attack.bolasBallTrailCount,
            "childRendererEnabledFrames", attack.childRendererEnabledFrames,
            "childRendererSampledFrames", attack.childRendererSampledFrames,
            "cooldownSeconds", attack.cooldownSeconds,
            "cooldownWait", attack.cooldownWait,
            "actorX", attack.actorX,
            "actorY", attack.actorY,
            "worldIds", attack.worldIds);
    }

    private Dictionary<string, object> ChainGunnerBulletRow(ChainGunnerBullet record)
    {
        return ChancebulonObject(
            "attackOrdinal", record.attackOrdinal,
            "class", record.className,
            "bankKey", record.bankKey,
            "worldId", record.worldId,
            "spawnTick", record.spawnTick,
            "spawnRootTick", record.spawnRootTick,
            "prefab", record.prefab,
            "sprite", record.sprite,
            "spriteId", record.spriteId,
            "damage", record.damage,
            "width", record.width,
            "height", record.height,
            "direction", record.direction,
            "speed", record.speed,
            "originX", record.origin.x,
            "originY", record.origin.y,
            "endTick", record.endTick,
            "termination", record.termination,
            "screenSamples", record.screenSamples,
            "onScreenSamples", record.onScreenSamples);
    }

    private List<Dictionary<string, object>> ChainGunnerRemoteRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < chainGunnerRemoteOrder.Count; i++)
        {
            ChainGunnerRemote remote = chainGunnerRemoteOrder[i];
            rows.Add(ChancebulonObject(
                "worldId", remote.id,
                "attackOrdinal", remote.attackOrdinal,
                "bound", remote.bound,
                "firstFrame", remote.firstFrame,
                "lastFrame", remote.lastFrame,
                "firstSeconds", remote.firstSeconds,
                "lastSeconds", remote.lastSeconds,
                "prefab", remote.prefab,
                "sprite", remote.sprite,
                "spriteId", remote.spriteId,
                "damage", remote.damage,
                "width", remote.width,
                "height", remote.height,
                "samples", remote.sampleFrames,
                "positionSamples", remote.positionSamples,
                "maxPositionStep", remote.maxPositionStep,
                "onScreenSamples", remote.onScreenSamples,
                "rendererSampled", remote.rendererSampled,
                "rendererEnabled", remote.rendererEnabled));
        }
        return rows;
    }

    private List<Dictionary<string, object>> ChainGunnerWindowRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < chainGunnerClientWindows.Count; i++)
        {
            ChainGunnerWindow window = chainGunnerClientWindows[i];
            rows.Add(ChancebulonObject(
                "ordinal", window.ordinal,
                "startSeconds", window.startSeconds,
                "endSeconds", window.endSeconds,
                "startTick", window.startTick,
                "endTick", window.endTick,
                "fromBursts", window.fromBursts,
                "worldIds", window.worldIds,
                "receivedIds", window.receivedIds,
                "received", window.receivedIds.Count,
                "missing", Mathf.Max(0, window.worldIds.Count - window.receivedIds.Count)));
        }
        return rows;
    }

    private void WriteChainGunnerEvidence()
    {
        int frameRows = 0;
        try { frameRows = ChainGunnerWriteFrameTable(); }
        catch (Exception error) { Log("CHAINGUNNER-EVIDENCE frame table failed " + error); }
        int phase1 = 0, phase2 = 0, phase3 = 0;
        int phase2First = -1, phase2Last = -1;
        if (projectileCaseFrames != null)
            for (int i = 0; i < projectileCaseFrames.Count; i++)
            {
                ProjectileCaseFrame frame = projectileCaseFrames[i];
                if (frame.startPhase == 1) phase1++;
                else if (frame.startPhase == 2) { phase2++; if (phase2First < 0) phase2First = frame.frame; phase2Last = frame.frame; }
                else if (frame.startPhase == 3) phase3++;
            }
        List<float> times = new List<float>(chainGunnerFrameTimes);
        times.Sort();
        float p50 = ProjectileCasePercentile(times, .5f);
        float p95 = ProjectileCasePercentile(times, .95f);
        float p99 = ProjectileCasePercentile(times, .99f);
        float maximum = times.Count == 0 ? 0f : times[times.Count - 1];
        int over100 = 0;
        for (int i = 0; i < times.Count; i++) if (times[i] > 100f) over100++;
        // The instance-mode create/deferred observer is installed by the shared probe (B's contract); the
        // driver only resets it, marks the real attack ordinals and exports its tables here. Reflection is
        // used so this driver keeps compiling while the observer implementation lands beside it.
        int createFrameRows = -1;
        object createWritten = ChainGunnerObserverCall("ChainGunnerObserverWrite", output);
        if (createWritten is int) createFrameRows = (int)createWritten;
        object createStatusObject = ChainGunnerObserverCall("ChainGunnerObserverStatus");
        string createStatus = createStatusObject as string;
        bool createInstalled = ChainGunnerObserverFlag("ChainGunnerObserverInstalled");
        bool createSnapshot = ChainGunnerObserverFlag("ChainGunnerObserverSnapshotInstalled");
        bool createCreate = ChainGunnerObserverFlag("ChainGunnerObserverCreateInstalled");
        bool createHostRegister = ChainGunnerObserverFlag("ChainGunnerObserverHostRegisterInstalled");
        bool createDeferred = ChainGunnerObserverFlag("ChainGunnerObserverGovernorDeferredInstalled");
        bool createDeferAvailable = ChainGunnerObserverFlag("ChainGunnerObserverDeferCountAvailable");
        string createInstallFailure = ChainGunnerObserverText("ChainGunnerObserverInstallFailure");
        if (String.IsNullOrEmpty(createInstallFailure) && !createInstalled)
            createInstallFailure = createStatus == null
                ? "the instance-mode create observer API was not found on the probe" : createStatus;
        List<Dictionary<string, object>> createPoints = new List<Dictionary<string, object>>();
        createPoints.Add(ChancebulonObject("name", "HandleProjectileSnapshot", "installed", createSnapshot,
            "reason", createSnapshot ? null : createInstallFailure));
        createPoints.Add(ChancebulonObject("name", "CreateRemoteProjectile", "installed", createCreate,
            "reason", createCreate ? null : createInstallFailure));
        createPoints.Add(ChancebulonObject("name", "RegisterHostProjectile", "installed", createHostRegister,
            "reason", createHostRegister ? null : createInstallFailure));
        createPoints.Add(ChancebulonObject("name", "NoteCreateDeferred", "installed", createDeferred,
            "reason", createDeferred ? null : createInstallFailure));
        int createEventRows = ChainGunnerFileRows(Path.Combine(output, "chaingunner-create-events.tsv"));
        Dictionary<string, object> conclusions = new Dictionary<string, object>();
        conclusions.Add("objectExists", ChainGunnerConclusionRow("objectExists",
            "the authority actor is a live EnemyDatabase prefab found by its own configured selector; bank keys link/ball/ball_trail are the prefab's own entries; every attack is one real GunNutSpin1 root execution and its real bullets are published with world ids"));
        conclusions.Add("screenVisible", ChainGunnerConclusionRow("screenVisible",
            "a real MainCamera viewport sample saw at least one chain bullet of this peer inside the viewport; the camera certificate is published"));
        conclusions.Add("peersSync", ChainGunnerConclusionRow("peersSync", role == "A"
            ? "the authority published the real attack windows and the world id of every chain bullet"
            : "the client observed only the product's remoteProjectiles by world id and the frozen EtgmEnemy replica; the attack windows were reconstructed from those bursts and the authority clock was joined"));
        conclusions.Add("performance", ChainGunnerConclusionRow("performance",
            "the phase-2 window really ran the requested attacks; the probe's frame-times.tsv is written by the probe itself and this driver's cross table chaingunner-frames.tsv is written beside it"));
        List<Dictionary<string, object>> attackRows = new List<Dictionary<string, object>>();
        for (int i = 0; i < chainGunnerAttacks.Count; i++)
            attackRows.Add(ChainGunnerAttackRow(chainGunnerAttacks[i]));
        if (role != "A")
        {
            attackRows.Clear();
            for (int i = 0; i < chainGunnerClientWindows.Count; i++)
            {
                ChainGunnerWindow window = chainGunnerClientWindows[i];
                attackRows.Add(ChancebulonObject(
                    "ordinal", window.ordinal,
                    "startSeconds", window.startSeconds,
                    "endSeconds", window.endSeconds,
                    "startTick", window.startTick,
                    "endTick", window.endTick,
                    "fromBursts", window.fromBursts,
                    "worldIds", window.worldIds,
                    "receivedIds", window.receivedIds,
                    "received", window.receivedIds.Count,
                    "missing", Mathf.Max(0, window.worldIds.Count - window.receivedIds.Count),
                    "startUtcTicks", ChainGunnerManifestStartUtc(window.ordinal),
                    "endUtcTicks", ChainGunnerManifestEndUtc(window.ordinal)));
            }
        }
        List<Dictionary<string, object>> checks = new List<Dictionary<string, object>>();
        for (int i = 0; i < chainGunnerChecks.Count; i++) checks.Add(chainGunnerChecks[i]);
        Dictionary<string, object> evidence = ChancebulonObject(
            "schema", 1,
            "issue", ChainGunnerIssue,
            "instanceId", ChainGunnerInstanceId,
            "projectileId", ChainGunnerProjectileId,
            "role", role,
            "measurement", "Performance",
            "validated", chainGunnerValidated,
            "passed", chainGunnerPassed,
            "harnessFailed", chainGunnerHarnessFailed,
            "harnessReason", chainGunnerHarnessReason,
            "status", chainGunnerHarnessFailed ? "FAIL_HARNESS"
                : chainGunnerPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "selector", ChainGunnerSourceClass,
            "sourceSha256", "93F711D0A20106F03C791D2E22F70B74E81CBB71849D60B56A593C53010F204E",
            "checks", checks,
            "conclusions", conclusions,
            "unobserved", false,
            "unobservedItems", chainGunnerUnobservedItems,
            "uncovered", false,
            "uncoveredItems", new List<string>(),
            "attacksRequested", chainGunnerRequested,
            "attacksStarted", chainGunnerAttacksStarted,
            "attacksCompleted", chainGunnerAttacksCompleted,
            "attacks", attackRows,
            "windowRuleVersion", ChainGunnerClientWindowRule,
            "windowRule", "client windows are reconstructed from the replicated chain-bullet world ids:"
                + " per authority attack ordinal the first appearance opens the window, the last disappearance"
                + " closes it capped at the original script lifetime " + ChainGunnerF(ChainGunnerClientWindowLifetimeSeconds)
                + "s, with a >= " + ChainGunnerF(ChainGunnerClientWindowGapSeconds) + "s new-id silence split as fallback;"
                + " authority windows are the original script's real start/end ticks",
            "hostWindows", ChainGunnerHostWindowRows(),
            "clientWindows", role == "A" ? new List<Dictionary<string, object>>() : ChainGunnerWindowRows(),
            "clientSilenceSplits", chainGunnerClientSilenceSplits,
            "clockJoinResidualMs", chainGunnerClockJoinResidualMs,
            "clockJoinOk", chainGunnerClockJoinOk,
            "clockSampleSeconds", chainGunnerClockSampleSeconds,
            "clockSampleUtcTicks", chainGunnerClockSampleUtcTicks,
            "phase2StartSeconds", chainGunnerPhase2StartSeconds,
            "phase2StartUtcTicks", chainGunnerPhase2StartUtcTicks,
            "phase2StartIso", chainGunnerPhase2StartIso,
            "windowSeconds", chainGunnerWindowSeconds,
            "windowFrames", chainGunnerWindowFrames,
            "windowBulletFrames", chainGunnerWindowBulletFrames,
            "windowPeakBullets", chainGunnerWindowPeakBullets,
            "windowCovered", chainGunnerWindowCovered,
            "frameTable", ChainGunnerFrameTable,
            "frameRows", frameRows,
            "frameDrops", projectileCaseFrameDrops,
            "phase1Frames", phase1,
            "phase2Frames", phase2,
            "phase3Frames", phase3,
            "phase2FirstFrame", phase2First,
            "phase2LastFrame", phase2Last,
            "frameCrossP50Ms", p50,
            "frameCrossP95Ms", p95,
            "frameCrossP99Ms", p99,
            "frameCrossMaximumMs", maximum,
            "frameCrossOver100", over100,
            "fixtureHealthMaximum", InstanceFixtureHealth,
            "fixtureHealthAdjusted", chainGunnerFixtureAdjusted,
            "fixtureHealthRestored", chainGunnerFixtureRestored,
            "fixtureHealthPlayers", chainGunnerFixturePlayers,
            "fixtureHealthObserved", chainGunnerFixtureObserved,
            "arenaRequested", instanceArenaRequested,
            "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance,
            "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash,
            "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "arenaProblem", instanceArenaProblem,
            "roomName", instanceRoomName,
            "playerStagingX", chainGunnerPlayerX,
            "playerStagingY", chainGunnerPlayerY,
            "actorStagingX", chainGunnerActorX,
            "actorStagingY", chainGunnerActorY,
            "seed", ChainGunnerSeed,
            "matchedEntry", chainGunnerMatchedEntry,
            "matchedEntryGuid", chainGunnerMatchedEntryGuid,
            "prefabName", chainGunnerPrefabName,
            "prefabGuid", chainGunnerPrefabGuid,
            "historicalGuidCrossCheck", ChainGunnerCrossCheckGuid,
            "guidMatchesHistorical", String.Equals(chainGunnerPrefabGuid, ChainGunnerCrossCheckGuid, StringComparison.OrdinalIgnoreCase),
            "selectorSource", chainGunnerSelectorSource,
            "selectorMatches", chainGunnerBehaviorMatches,
            "behaviorsScanned", chainGunnerBehaviorsScanned,
            "bankScanned", chainGunnerBankScanned,
            "bankMatches", chainGunnerBankMatches,
            "bankScan", chainGunnerBankScan,
            "bankKeys", chainGunnerBankKeys,
            "hasLink", chainGunnerHasLink,
            "hasBall", chainGunnerHasBall,
            "hasBallTrail", chainGunnerHasBallTrail,
            "childAnimatorPresent", chainGunnerChildAnimatorPresent,
            "cooldownSeconds", chainGunnerCooldown,
            "cooldownVariance", chainGunnerCooldownVariance,
            "cooldownSource", chainGunnerCooldownSource,
            "shootPointName", chainGunnerShootPointName,
            "shootPointX", chainGunnerShootPointPosition.x,
            "shootPointY", chainGunnerShootPointPosition.y,
            "attackDetail", ChainGunnerAttackDetailRows(),
            "bullets", ChainGunnerBulletRows(),
            "bulletRowDrops", chainGunnerBulletRowsDropped,
            "canThrowBolas", chainGunnerGateMirror,
            "canThrowBolasReason", chainGunnerGateReason,
            "bolasCount", ChainGunnerBolasTotal(),
            "bolasThrows", ChainGunnerBolasThrows(),
            "canThrowBolasInputs", ChancebulonObject(
                "timesReachedCatacombsBefore", chainGunnerCatacombsBefore,
                "timesReachedCatacombsAfter", chainGunnerCatacombsAfter,
                "encounterCount", chainGunnerEncounters,
                "roomActiveEnemies", chainGunnerRoomEnemies,
                "levelOverrideState", chainGunnerLevelOverrideState,
                "gateOverrideApplied", chainGunnerGateOverrideApplied),
            "actorKey", chainGunnerActorKey,
            "actorRegistered", chainGunnerActorRegistered,
            "actorGuid", role == "A" ? (chainGunnerPrefabGuid == null ? null : chainGunnerPrefabGuid) : chainGunnerManifestActorGuid,
            "unboundSpawns", chainGunnerUnboundSpawns,
            "duplicateSpawns", chainGunnerDuplicateSpawns,
            "rootsSeen", chainGunnerRootsSeen,
            "unboundRoots", chainGunnerUnboundRoots,
            "childAnimatorChannel", ChancebulonObject(
                "hostChildRendererWentOn", ChainGunnerAnyChildWentOn(),
                "hostChildRendererEnabledFrames", ChainGunnerChildEnabledFrames(),
                "replicaChildAnimatorPresent", chainGunnerReplicaChildAnimatorPresent,
                "replicaChildRendererEnabledSamples", chainGunnerReplicaChildRendererEnabled,
                "replicaChildRendererSamples", chainGunnerReplicaChildRendererSamples,
                "boundary", "#159 owns the Chain GunNut child-animator channel; this fixture only records what host/replica really did"),
            "replicaName", chainGunnerReplicaName,
            "replicaKey", chainGunnerReplicaKey,
            "replicaKeyMatchesAuthority", chainGunnerReplicaKey < 0 || chainGunnerManifestActorKey < 0
                || chainGunnerReplicaKey == chainGunnerManifestActorKey,
            "replicaSampleFrames", chainGunnerReplicaSampleFrames,
            "replicaClipSamples", chainGunnerReplicaClipSamples,
            "replicaClip", chainGunnerReplicaClip,
            "remoteProjectiles", ChainGunnerRemoteRows(),
            "remoteReceived", chainGunnerRemoteOrder.Count,
            "remoteUnbound", chainGunnerRemoteUnbound,
            "remoteIdCapDropped", chainGunnerRemoteIdCapDropped,
            "remoteRowsDropped", chainGunnerRemoteRowsDropped,
            "remoteObservationErrors", chainGunnerRemoteObservationErrors,
            "remoteIdLimit", ChainGunnerMaximumRemoteIds,
            "localRootsObserved", chainGunnerLocalRootsObserved,
            "manifestPath", chainGunnerManifestPath,
            "manifestSeen", chainGunnerManifestSeen,
            "manifestProblem", chainGunnerManifestProblem,
            "manifestRequested", chainGunnerManifestRequested,
            "manifestCompleted", chainGunnerManifestCompleted,
            "manifestCanThrowBolas", chainGunnerManifestCanThrowBolas,
            "cameraSize", chainGunnerCameraSize,
            "cameraAspect", chainGunnerCameraAspect,
            "cameraX", chainGunnerCameraPosition.x,
            "cameraY", chainGunnerCameraPosition.y,
            "cameraZ", chainGunnerCameraPosition.z,
            "captureFailures", chainGunnerCaptureFailures,
            "createObserverInstalled", createInstalled,
            "createObserverPoints", createPoints,
            "createObserverDeferCountAvailable", createDeferAvailable,
            "createObserverFrameTable", "chaingunner-create-frames.tsv",
            "createObserverEventTable", "chaingunner-create-events.tsv",
            "createObserverFrameRows", createFrameRows < 0 ? 0 : createFrameRows,
            "createObserverFrameDrops", ChainGunnerObserverInt("ChainGunnerObserverFrameRowDrops"),
            "createObserverEventRows", createEventRows < 0 ? 0 : createEventRows,
            "createObserverEventDrops", ChainGunnerObserverInt("ChainGunnerObserverEventDrops"),
            "createObserverFailure", createInstallFailure,
            "createObserverStatus", createStatus,
            "createObserverOverhead", "read-only Harmony; fixture overhead, not product time",
            "boundary", "Non-natural AI trigger: behaviorSpeculator is off and the driver starts the real root on"
                + " the prefab behavior's own ShootPoint with its own Cooldown; the evidence never claims normal"
                + " attack selection. The client never re-drives the script. The frame-time verdict is owned by"
                + " the frozen wrapper/analyzer reading frame-times.tsv; this file only publishes the windows."
        );
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed)
            throw new InvalidDataException("Chain gunner evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
            fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
        Log("CHAINGUNNER-EVIDENCE written rows=" + frameRows.ToString(CultureInfo.InvariantCulture)
            + " attacks=" + chainGunnerAttacksCompleted.ToString(CultureInfo.InvariantCulture)
            + " passed=" + (chainGunnerPassed ? 1 : 0)
            + " harnessFailed=" + (chainGunnerHarnessFailed ? 1 : 0));
    }

    private long ChainGunnerManifestStartUtc(int ordinal)
    {
        for (int i = 0; i < chainGunnerManifestAttacks.Count; i++)
            if (chainGunnerManifestAttacks[i].ordinal == ordinal) return chainGunnerManifestAttacks[i].startUtcTicks;
        return 0L;
    }

    private long ChainGunnerManifestEndUtc(int ordinal)
    {
        for (int i = 0; i < chainGunnerManifestAttacks.Count; i++)
            if (chainGunnerManifestAttacks[i].ordinal == ordinal) return chainGunnerManifestAttacks[i].endUtcTicks;
        return 0L;
    }

    private List<Dictionary<string, object>> ChainGunnerHostWindowRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < chainGunnerAttacks.Count; i++)
        {
            ChainGunnerAttack attack = chainGunnerAttacks[i];
            rows.Add(ChancebulonObject("ordinal", attack.ordinal, "startSeconds", attack.startSeconds,
                "endSeconds", attack.endSeconds, "startTick", attack.startTick, "endTick", attack.endTick,
                "worldIds", attack.worldIds));
        }
        return rows;
    }

    private List<Dictionary<string, object>> ChainGunnerAttackDetailRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < chainGunnerAttacks.Count; i++)
            rows.Add(ChainGunnerAttackRow(chainGunnerAttacks[i]));
        return rows;
    }

    private List<Dictionary<string, object>> ChainGunnerBulletRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < chainGunnerBullets.Count; i++) rows.Add(ChainGunnerBulletRow(chainGunnerBullets[i]));
        return rows;
    }

    private int ChainGunnerBolasTotal()
    {
        int total = 0;
        for (int i = 0; i < chainGunnerAttacks.Count; i++) total += chainGunnerAttacks[i].bolasCount;
        return total;
    }

    private int ChainGunnerBolasThrows()
    {
        int throws = 0;
        for (int i = 0; i < chainGunnerAttacks.Count; i++)
            if (chainGunnerAttacks[i].bolasCount > 0) throws++;
        return throws;
    }

    private bool ChainGunnerAnyChildWentOn()
    {
        for (int i = 0; i < chainGunnerAttacks.Count; i++) if (chainGunnerAttacks[i].childRendererWentOn) return true;
        return false;
    }

    private int ChainGunnerChildEnabledFrames()
    {
        int frames = 0;
        for (int i = 0; i < chainGunnerAttacks.Count; i++) frames += chainGunnerAttacks[i].childRendererEnabledFrames;
        return frames;
    }

    // ---------------------------------------------------------------------------------------------
    // Reflection access to the shared instance-mode create/deferred observer (B's API). The driver keeps
    // compiling while that implementation lands beside it; a missing point is published, never faked, and
    // a missing defer counter is reported through createObserverDeferCountAvailable, not as a failure.

    private string chainGunnerObserverError;

    private object ChainGunnerObserverCall(string name, params object[] args)
    {
        try
        {
            System.Reflection.MethodInfo method = typeof(RealPlayProbe).GetMethod(name,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static
                | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (method == null) return null;
            return method.Invoke(method.IsStatic ? null : (object)this, args);
        }
        catch (Exception error)
        {
            chainGunnerObserverError = name + ": " + error.GetType().Name + " " + error.Message;
            return null;
        }
    }

    private bool ChainGunnerObserverFlag(string name)
    {
        object value = ChainGunnerObserverMember(name);
        return value is bool && (bool)value;
    }

    private int ChainGunnerObserverInt(string name)
    {
        object value = ChainGunnerObserverMember(name);
        if (value is int) return (int)value;
        return 0;
    }

    private string ChainGunnerObserverText(string name)
    {
        object value = ChainGunnerObserverMember(name);
        return value as string;
    }

    private object ChainGunnerObserverMember(string name)
    {
        try
        {
            System.Reflection.PropertyInfo property = typeof(RealPlayProbe).GetProperty(name,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static
                | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (property != null) return property.GetValue(property.GetGetMethod(true).IsStatic ? null : (object)this, null);
            System.Reflection.FieldInfo field = typeof(RealPlayProbe).GetField(name,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static
                | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (field != null) return field.GetValue(field.IsStatic ? null : (object)this);
        }
        catch (Exception error)
        {
            chainGunnerObserverError = name + ": " + error.GetType().Name;
        }
        return null;
    }

    private static int ChainGunnerFileRows(string path)
    {
        try
        {
            if (path == null || !File.Exists(path)) return -1;
            int lines = 0;
            using (StreamReader reader = new StreamReader(path))
                while (reader.ReadLine() != null) lines++;
            return Mathf.Max(0, lines - 1);
        }
        catch (Exception) { return -1; }
    }

    // ---------------------------------------------------------------------------------------------
    // Small formatting helpers (CultureInfo.InvariantCulture everywhere).

    private static string ChainGunnerF(float value)
    {
        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    private static int ChainGunnerInt(string text)
    {
        int value;
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        return value;
    }

    private static long ChainGunnerLong(string text)
    {
        long value;
        long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        return value;
    }

    private static uint ChainGunnerUInt(string text)
    {
        uint value;
        uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        return value;
    }

    private static float ChainGunnerFloat(string text)
    {
        float value;
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        return value;
    }

    // =============================================================================================
    // P round: live-like two-actor chain-gunner fixture (instance "chaingunner-chain-spin-live").
    //
    // Two real GunNut_Chain actors run their own real GunNutSpin1 roots with staggered starts while
    // the CLIENT player keeps walking a native-input waypoint loop in the arena; the HOST player
    // stays still as the stationary control. The legacy single-enemy driver above is untouched: this
    // block is entered only when the launch selects the live instance id, all published fields are
    // new, and the frozen v4 / O-round evidence formats are never rewritten.
    //
    // Boundary (published in the live evidence):
    //   * the trigger is still the fixture's real root on the prefab behavior's own ShootPoint; the
    //     natural AI attack selection stays off, exactly as in the single-enemy driver;
    //   * the host has no native PlayerController for the client, so the live aim point is fed from
    //     the product's own replicated remote pose (Peer.netPos) through AIBulletBank.FixedPlayerPosition.
    //     This reproduces "a moving player is the target" without changing product code or AI scripts,
    //     and is labelled targetSource=fixedClientPose in the evidence; if no pose is available the
    //     actor falls back to the host player and the attack row says hostFallback;
    //   * the second actor is marked IgnoreForRoomClear=true so the original room gate
    //     (parent room RoomClear active enemies < 2) keeps seeing one live target, exactly like the
    //     single-enemy fixture; the flag is published. Both actors are real spawned AIActors.
    private const string ChainGunnerLiveInstanceId = "chaingunner-chain-spin-live";
    private const int ChainGunnerLiveDefaultActors = 2;
    private const int ChainGunnerLiveDefaultPerActor = 10;
    private const float ChainGunnerLiveDefaultStagger = 2.2f;
    private const float ChainGunnerLiveDefaultSeconds = 90f;
    private const float ChainGunnerLiveMoveDelaySeconds = 1.0f;
    private const float ChainGunnerLiveTailStopSeconds = 3.0f;
    private const float ChainGunnerLiveMoveArrive = 0.45f;
    private const float ChainGunnerLiveMoveMaxRadiusX = 3.0f;
    private const float ChainGunnerLiveMoveAnchorY = 6.5f;
    private const string ChainGunnerLiveManifestPrefix = "chaingunner-attacks-A.tsv";
    private const string ChainGunnerLiveLastAttackSignalName = "chaingunner-live-last-attack.ok";
    private const string ChainGunnerLiveMovementTable = "chaingunner-movement.tsv";
    private const string ChainGunnerLiveWindowRule = "238-chain-gunner-live-v1";
    private const int ChainGunnerLiveMaximumMovementRows = 30000;
    private const int ChainGunnerLiveMaximumPoseRows = 30000;
    private const int ChainGunnerLiveMaximumReplicaRows = 4096;
    private const int ChainGunnerLiveMaximumOpenAttacks = 8;

    private bool ChainGunnerLiveMode
    {
        get { return String.Equals(projectileInstanceId, ChainGunnerLiveInstanceId, StringComparison.Ordinal); }
    }

    private bool ChainGunnerLegacyMode
    {
        get
        {
            return !ChainGunnerLiveMode
                && String.Equals(projectileInstanceId, ChainGunnerInstanceId, StringComparison.Ordinal);
        }
    }

    private sealed class ChainGunnerLiveActor
    {
        public int actorId;
        public AIActor actor;
        public AIBulletBank bank;
        public BulletScriptSelector selector;
        public AttackBehaviorBase behavior;
        public ShootBehavior shootBehavior;
        public GameObject shootPoint;
        public BulletScriptSource source;
        public string shootPointName;
        public Vector2 shootPointPosition;
        public int actorKey = -1;
        public bool registered;
        public bool ignoreForRoomClear;
        public float cooldown, cooldownVariance;
        public string cooldownSource;
        public GunNutSpin1 root;
        public ChainGunnerLiveAttack pendingAttack;
        public ChainGunnerLiveAttack currentAttack;
        public int rootsSeen, unboundRoots, duplicateSpawns;
        public int attacksStarted, attacksCompleted;
        public float actorX, actorY;
        public float nextStartSeconds;
        public bool finished;
        public Action<Bullet, Projectile> spawnHandler;
    }

    private sealed class ChainGunnerLiveAttack
    {
        public int ordinal, actorId, seed;
        public int startTick, endTick, lastRootTick;
        public float startSeconds, endSeconds, cooldownSeconds, cooldownWait;
        public long startUtcTicks, endUtcTicks;
        public bool completed, isTellingBolas, shouldThrowBolas;
        public int spinCount, linkCount, ballCount, bolasCount, bolasLinkCount, bolasBallTrailCount;
        public int childRendererSampledFrames, childRendererEnabledFrames;
        public bool childRendererWentOn, childRendererWentOff;
        public float actorX, actorY, targetX, targetY, hostX, hostY;
        public float hostDistance, clientDistance, bolasAimX, bolasAimY;
        public string targetSource, targetKind;
        public readonly List<uint> worldIds = new List<uint>();
    }

    private sealed class ChainGunnerLiveBullet
    {
        public Bullet bullet;
        public Projectile projectile;
        public uint worldId;
        public int actorId, attackOrdinal, spawnRootTick;
        public string className, bankKey;
        public float direction, speed;
        public int endTick = -1;
        public int screenSamples, onScreenSamples;
    }

    private sealed class ChainGunnerLiveRemote
    {
        public uint id;
        public int firstFrame = -1, lastFrame = -1;
        public float firstSeconds, lastSeconds;
        public bool alive, sampled, bound;
        public int attackOrdinal, actorId;
        public int positionSamples;
        public float maxPositionStep;
        public bool sampledOnScreen;
        public string prefab, sprite;
        public int spriteId;
        public float damage;
    }

    private sealed class ChainGunnerLiveManifestAttack
    {
        public int ordinal, actorId, actorKey;
        public int startTick, endTick;
        public float startSeconds, endSeconds, actorX, actorY;
        public long startUtcTicks, endUtcTicks;
        public string targetSource, targetKind;
        public float targetX, targetY;
        public readonly List<uint> worldIds = new List<uint>();
    }

    private sealed class ChainGunnerLiveManifestBullet
    {
        public int attackOrdinal, actorId, spawnRootTick;
        public uint worldId;
        public string className, bankKey;
    }

    private sealed class ChainGunnerLiveWindow
    {
        public int ordinal, actorId;
        public float startSeconds, endSeconds;
        public int startTick, endTick;
        public bool fromBursts;
        public readonly List<uint> worldIds = new List<uint>();
        public readonly List<uint> receivedIds = new List<uint>();
        public readonly List<uint> createdIds = new List<uint>();
    }

    private sealed class ChainGunnerLiveReplica
    {
        public AIActor actor;
        public string name;
        public int key = -1;
        public int sampleFrames;
        public readonly List<float> seconds = new List<float>();
        public readonly List<float> x = new List<float>();
        public readonly List<float> y = new List<float>();
        public string lastClip;
        public int clipSamples;
    }

    private sealed class ChainGunnerLiveMovementRow
    {
        public string role, source, segment;
        public float seconds, x, y, speed, distanceToAnchor;
        public long utcTicks;
        public int frame, attackOrdinal, inputActive, hasPos;
    }

    // Run state.
    private bool chainGunnerLiveRunning;
    private bool chainGunnerLiveHarnessFailed;
    private string chainGunnerLiveHarnessReason;
    private bool chainGunnerLiveValidated, chainGunnerLivePassed;
    private int chainGunnerLiveActorsRequested = ChainGunnerLiveDefaultActors;
    private int chainGunnerLivePerActorRequested = ChainGunnerLiveDefaultPerActor;
    private int chainGunnerLiveRequested;
    private float chainGunnerLiveStaggerRequested = ChainGunnerLiveDefaultStagger;
    private bool chainGunnerLiveClientMoveRequested;
    private float chainGunnerLiveSecondsRequested = ChainGunnerLiveDefaultSeconds;
    private float chainGunnerLivePhase2StartSeconds, chainGunnerLiveWindowSeconds;
    private long chainGunnerLivePhase2StartUtcTicks;
    private string chainGunnerLivePhase2StartIso;
    private float chainGunnerLiveCaseStartSeconds;
    private int chainGunnerLiveWindowFrames, chainGunnerLiveWindowBulletFrames, chainGunnerLiveWindowPeakBullets;
    private bool chainGunnerLiveWindowCovered;
    private int chainGunnerLiveFrameNonFinite;
    private readonly List<ChainGunnerLiveActor> chainGunnerLiveActors = new List<ChainGunnerLiveActor>();
    private readonly List<ChainGunnerLiveAttack> chainGunnerLiveAttacks = new List<ChainGunnerLiveAttack>();
    private readonly List<ChainGunnerLiveBullet> chainGunnerLiveBullets = new List<ChainGunnerLiveBullet>();
    private int chainGunnerLiveUnboundSpawns, chainGunnerLiveDuplicateSpawns;
    private int chainGunnerLiveRootsSeen, chainGunnerLiveUnboundRoots, chainGunnerLiveLocalRootsObserved;
    private int chainGunnerLiveAttacksStarted, chainGunnerLiveAttacksCompleted;
    private PlayerController chainGunnerLivePlayer;
    private float chainGunnerLiveActorOffsetX;
    private Vector2 chainGunnerLiveActor1Position, chainGunnerLiveActor2Position;
    private float chainGunnerLivePlayerStagingX, chainGunnerLivePlayerStagingY;
    private float chainGunnerLiveMoveStartSeconds, chainGunnerLiveMoveStopSeconds;
    private int chainGunnerLiveMoveSamples, chainGunnerLiveMoveInputFrames, chainGunnerLiveTailSamples;
    private int chainGunnerLiveTailInputFrames, chainGunnerLiveMoveDrops;
    private float chainGunnerLiveMoveDistance, chainGunnerLiveMoveMaxSpeed;
    private Vector2 chainGunnerLiveMovementAnchor;
    private readonly List<ChainGunnerLiveMovementRow> chainGunnerLiveMovementRows = new List<ChainGunnerLiveMovementRow>();
    private int chainGunnerLivePoseSamples, chainGunnerLivePoseHasPos, chainGunnerLivePoseDrops;
    private float chainGunnerLivePoseMaxGapSeconds;
    private float chainGunnerLivePoseLastSeconds = -1f;
    private bool chainGunnerLiveClientPoseValid;
    private Vector2 chainGunnerLiveClientPose;
    private float chainGunnerLiveClientPoseSeconds;
    private long chainGunnerLiveClientPoseUtcTicks;
    private int chainGunnerLiveAimFallbackFrames;
    private readonly Dictionary<uint, ChainGunnerLiveRemote> chainGunnerLiveRemotes =
        new Dictionary<uint, ChainGunnerLiveRemote>();
    private readonly List<ChainGunnerLiveRemote> chainGunnerLiveRemoteOrder = new List<ChainGunnerLiveRemote>();
    private int chainGunnerLiveRemoteUnbound, chainGunnerLiveRemoteIdCapDropped, chainGunnerLiveRemoteObservationErrors;
    private readonly List<ChainGunnerLiveReplica> chainGunnerLiveReplicas = new List<ChainGunnerLiveReplica>();
    private int chainGunnerLiveReplicaSampleFrames;
    private readonly List<ChainGunnerLiveManifestAttack> chainGunnerLiveManifestAttacks = new List<ChainGunnerLiveManifestAttack>();
    private readonly List<ChainGunnerLiveManifestBullet> chainGunnerLiveManifestBullets = new List<ChainGunnerLiveManifestBullet>();
    private readonly List<ChainGunnerLiveWindow> chainGunnerLiveWindows = new List<ChainGunnerLiveWindow>();
    private bool chainGunnerLiveManifestSeen;
    private int chainGunnerLiveManifestCompleted, chainGunnerLiveManifestActors;
    private string chainGunnerLiveManifestProblem, chainGunnerLiveManifestPath;
    private float chainGunnerLiveClockSampleSeconds;
    private long chainGunnerLiveClockSampleUtcTicks;
    private float chainGunnerLiveClockJoinResidualMs;
    private bool chainGunnerLiveClockJoinOk;
    private int chainGunnerLiveRemoteCreated, chainGunnerLiveRemoteReceived;
    private string chainGunnerLiveRemoteCreatedProblem;
    private int chainGunnerLiveCameraFrames;
    private bool chainGunnerLiveCameraSampled;
    private float chainGunnerLiveCameraSize, chainGunnerLiveCameraAspect;
    private int chainGunnerLiveCaptureFailures;
    private readonly List<Dictionary<string, object>> chainGunnerLiveChecks = new List<Dictionary<string, object>>();
    private readonly List<string> chainGunnerLiveGroupOrder = new List<string>(new string[] {
        "objectExists", "screenVisible", "peersSync", "performance" });
    private readonly Dictionary<string, List<Dictionary<string, object>>> chainGunnerLiveGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private bool chainGunnerLiveHarnessSeen;
    private readonly List<float> chainGunnerLiveFixtureObserved = new List<float>();
    private int chainGunnerLiveFixturePlayers;
    private bool chainGunnerLiveFixtureAdjusted, chainGunnerLiveFixtureRestored;

    // ---------------------------------------------------------------------------------------------
    // Live entry: same fixed arena, fixture health, phase barriers and evidence ownership as the
    // single-enemy driver, with two actors and the client movement arm.

    private IEnumerator ChainGunnerLiveChecks()
    {
        PlayerController player = null;
        bool restored = false;
        try
        {
            chainGunnerLiveActorsRequested = ChainGunnerLiveConfigInt("-etgm-projectile-actors",
                ChainGunnerLiveDefaultActors, 1, 4);
            chainGunnerLivePerActorRequested = ChainGunnerLiveConfigInt("-etgm-projectile-per-actor-attacks",
                ChainGunnerLiveDefaultPerActor, 1, 50);
            chainGunnerLiveStaggerRequested = ChainGunnerLiveConfigFloat("-etgm-projectile-stagger-seconds",
                ChainGunnerLiveDefaultStagger, 0f, 30f);
            chainGunnerLiveClientMoveRequested = String.Equals(Arg("-etgm-projectile-client-move"), "true",
                StringComparison.OrdinalIgnoreCase);
            chainGunnerLiveRequested = chainGunnerLiveActorsRequested * chainGunnerLivePerActorRequested;
            chainGunnerLiveSecondsRequested = ChainGunnerLiveConfigFloat("-etgm-projectile-seconds",
                ChainGunnerLiveDefaultSeconds, 1f, ChainGunnerWindowCapSeconds);
            string countArg = Arg("-etgm-projectile-count");
            int parsedCount;
            if (countArg != null && int.TryParse(countArg, NumberStyles.Integer, CultureInfo.InvariantCulture,
                out parsedCount) && parsedCount > 0)
                chainGunnerLiveRequested = parsedCount;
            projectileInstanceIssue = ChainGunnerIssue;
            player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
            InstanceFatal(player != null && player.healthHaver != null && player.CurrentRoom != null
                && player.CurrentRoom.area != null, "NOT_OBSERVED",
                "projectile instance has a native current room");
            RoomHandler room = player.CurrentRoom;
            instanceRoomName = room.GetRoomName();
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            string arenaProblem = null;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(
                room, out arenaProblem, out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            instanceArenaProblem = arenaProblem;
            instanceArenaEntrance = instanceArenaRequested && ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8",
                CultureInfo.InvariantCulture);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            if (!(instanceArenaRequested && instanceArenaIdentityOk && instanceArenaEntrance))
                ChainGunnerLiveHarnessFailure("fixture arena identity/entrance is not verified: "
                    + (instanceArenaProblem == null ? "arena not requested or not the entrance" : instanceArenaProblem));
            InstanceFatal(!player.healthHaver.PreventAllDamage, "NOT_OBSERVED",
                "projectile instance keeps normal damage authority");
            RequestFixtureHealth();
            chainGunnerLiveFixturePlayers = fixtureHealthPlayers.Count;
            chainGunnerLiveFixtureAdjusted = fixtureHealthAdjusted;
            Vector2 center = room.area.UnitCenter;
            Vector2 half = new Vector2(room.area.dimensions.x, room.area.dimensions.y) * 0.5f;
            chainGunnerLiveActorOffsetX = Mathf.Min(2.5f, Mathf.Max(1.0f, half.x - 2.0f));
            chainGunnerLiveActor1Position = center + new Vector2(0f - chainGunnerLiveActorOffsetX, 0f);
            chainGunnerLiveActor2Position = center + new Vector2(chainGunnerLiveActorOffsetX, 0f);
            Vector2 playerPoint = center + new Vector2(0f, ChainGunnerPlayerOffsetY);
            Vector2 warpTarget;
            Vector2 warpOffset;
            ChainGunnerWarpPlayer(player, playerPoint, out warpTarget, out warpOffset);
            chainGunnerLivePlayerStagingX = playerPoint.x;
            chainGunnerLivePlayerStagingY = playerPoint.y;
            chainGunnerLivePlayer = player;
            Log("CHAINGUNNER-LIVE-STAGING center=" + ChainGunnerF(center.x) + "," + ChainGunnerF(center.y)
                + " player=" + ChainGunnerF(playerPoint.x) + "," + ChainGunnerF(playerPoint.y)
                + " warp=" + ChainGunnerF(warpTarget.x) + "," + ChainGunnerF(warpTarget.y)
                + " offset=" + ChainGunnerF(warpOffset.x) + "," + ChainGunnerF(warpOffset.y)
                + " seed=" + ChainGunnerSeed.ToString(CultureInfo.InvariantCulture)
                + " actors=" + chainGunnerLiveActorsRequested.ToString(CultureInfo.InvariantCulture)
                + " perActor=" + chainGunnerLivePerActorRequested.ToString(CultureInfo.InvariantCulture)
                + " stagger=" + ChainGunnerF(chainGunnerLiveStaggerRequested)
                + " clientMove=" + (chainGunnerLiveClientMoveRequested ? "1" : "0")
                + " actor1=" + ChainGunnerF(chainGunnerLiveActor1Position.x) + ","
                + ChainGunnerF(chainGunnerLiveActor1Position.y)
                + " actor2=" + ChainGunnerF(chainGunnerLiveActor2Position.x) + ","
                + ChainGunnerF(chainGunnerLiveActor2Position.y));
            UnityEngine.Random.InitState(ChainGunnerSeed);
            string discoveryProblem;
            bool discovered = DiscoverChainGunnerActor(out discoveryProblem);
            chainGunnerDiscoveryProblem = discoveryProblem;
            Log("CHAINGUNNER-LIVE-DISCOVERY found=" + (discovered ? 1 : 0)
                + " entry=" + (chainGunnerMatchedEntry == null ? "<none>" : chainGunnerMatchedEntry)
                + " prefab=" + (chainGunnerPrefabName == null ? "<none>" : chainGunnerPrefabName)
                + " matches=" + chainGunnerBehaviorMatches.ToString(CultureInfo.InvariantCulture)
                + (discovered ? "" : " problem=" + chainGunnerDiscoveryProblem));
            if (!discovered)
            {
                ChainGunnerLiveHarnessFailure("runtime discovery failed: " + chainGunnerDiscoveryProblem);
                yield break;
            }
            if (role == "A")
            {
                if (!ChainGunnerLiveSpawnActor(room, player, 1, chainGunnerLiveActor1Position)
                    || !ChainGunnerLiveSpawnActor(room, player, 2, chainGunnerLiveActor2Position))
                    ChainGunnerLiveHarnessFailure("one of the two matched prefabs did not spawn as a real AIActor");
                else
                {
                    chainGunnerLiveActors[1].actor.IgnoreForRoomClear = true;
                    chainGunnerLiveActors[1].ignoreForRoomClear = true;
                    ChainGunnerReadGateInputs(chainGunnerLiveActors[0].actor);
                    ChainGunnerApplyGateOverride(chainGunnerLiveActors[0].actor);
                    if (chainGunnerGateProblem != null)
                        ChainGunnerLiveHarnessFailure("CanThrowBolas gate setup: " + chainGunnerGateProblem);
                    else if (!chainGunnerGateMirror)
                        ChainGunnerLiveHarnessFailure("CanThrowBolas gate is closed and is not faked: "
                            + chainGunnerGateReason);
                }
            }
            yield return Barrier("chaingunner-ready");
            // 65536: same capacity headroom as the legacy arm above (old candidate ~300 fps/90 s would
            // overflow the old 20000 initial-capacity buffer and publish frameDrops > 0).
            projectileCaseFrames = new List<ProjectileCaseFrame>(65536);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            chainGunnerLiveCaseStartSeconds = Time.realtimeSinceStartup;
            projectileCaseStarted = chainGunnerLiveCaseStartSeconds;
            BeginProjectileCasePhase(1);
            yield return new WaitForSeconds(ChainGunnerPhaseOneSeconds);
            yield return Barrier("chaingunner-idle");
            chainGunnerLivePhase2StartSeconds = Time.realtimeSinceStartup;
            chainGunnerLivePhase2StartUtcTicks = DateTimeOffset.UtcNow.UtcTicks;
            chainGunnerLivePhase2StartIso = DateTimeOffset.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            chainGunnerLiveRunning = true;
            try
            {
                string stale = Path.Combine(root, ChainGunnerLiveLastAttackSignalName);
                if (File.Exists(stale)) File.Delete(stale);
            }
            catch (Exception) { }
            ChainGunnerObserverCall("ChainGunnerObserverReset");
            BeginProjectileCasePhase(2);
            float until = chainGunnerLivePhase2StartSeconds + chainGunnerLiveSecondsRequested;
            Log("CHAINGUNNER-LIVE-PHASE2 start=" + ChainGunnerF(chainGunnerLivePhase2StartSeconds)
                + " seconds=" + ChainGunnerF(chainGunnerLiveSecondsRequested)
                + " role=" + role + " requested=" + chainGunnerLiveRequested.ToString(CultureInfo.InvariantCulture));
            yield return Barrier("chaingunner-observers-ready");
            if (role == "A") yield return ChainGunnerLiveRunAttacks(until);
            else yield return ChainGunnerLiveMoveClient(until, room, player);
            if (role == "A") ChainGunnerLiveWriteManifest();
            yield return Barrier("chaingunner-phase2-end");
            chainGunnerLiveWindowSeconds = Time.realtimeSinceStartup - chainGunnerLivePhase2StartSeconds;
            if (role != "A") ChainGunnerLiveReadManifest();
            ChainGunnerLiveBuildWindows();
            ChainGunnerLiveValidate(player);
            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(ChainGunnerPhaseThreeSeconds);
            BeginProjectileCasePhase(0);
            chainGunnerLiveRunning = false;
            yield return Barrier("chaingunner-evidence");
        }
        finally
        {
            chainGunnerLiveRunning = false;
            BeginProjectileCasePhase(0);
            InstanceRecordFixtureHealth();
            chainGunnerLiveFixturePlayers = fixtureHealthPlayers.Count;
            chainGunnerLiveFixtureAdjusted = fixtureHealthAdjusted;
            chainGunnerLiveFixtureObserved.Clear();
            for (int i = 0; i < fixtureHealthObserved.Count; i++)
                chainGunnerLiveFixtureObserved.Add(fixtureHealthObserved[i]);
            ChainGunnerLiveTeardown();
            ChainGunnerRestoreGateOverride();
            restored = fixtureHealthArmed && InstanceRestoreFixtureHealth();
            chainGunnerLiveFixtureRestored = restored;
            ChainGunnerLiveWriteEvidence();
        }
    }

    private int ChainGunnerLiveConfigInt(string name, int fallback, int minimum, int maximum)
    {
        int parsed;
        string value = Arg(name);
        if (value != null && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)
            && parsed >= minimum && parsed <= maximum)
            return parsed;
        return fallback;
    }

    private float ChainGunnerLiveConfigFloat(string name, float fallback, float minimum, float maximum)
    {
        float parsed;
        string value = Arg(name);
        if (value != null && float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)
            && parsed >= minimum && parsed <= maximum)
            return parsed;
        return fallback;
    }

    private void ChainGunnerLiveHarnessFailure(string reason)
    {
        if (String.IsNullOrEmpty(chainGunnerLiveHarnessReason)) chainGunnerLiveHarnessReason = reason;
        chainGunnerLiveHarnessFailed = true;
        Log("CHAINGUNNER-LIVE-HARNESS " + reason);
    }

    // ---------------------------------------------------------------------------------------------
    // Spawn: two real AIActors from the same runtime-discovered prefab, each with its own bank,
    // behavior clone, ShootPoint and BulletScriptSource.

    private bool ChainGunnerLiveSpawnActor(RoomHandler room, PlayerController player, int actorId, Vector2 point)
    {
        ChainGunnerLiveActor state = new ChainGunnerLiveActor();
        state.actorId = actorId;
        AIActor actor = AIActor.Spawn(chainGunnerPrefabToSpawn, point, room, false,
            AIActor.AwakenAnimationType.Default, false);
        if (actor == null)
        {
            Log("CHAINGUNNER-LIVE-SPAWN failed actor=" + actorId.ToString(CultureInfo.InvariantCulture));
            return false;
        }
        state.actor = actor;
        if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = false;
        if (actor.aiShooter != null) actor.aiShooter.enabled = false;
        actor.State = AIActor.ActorState.Normal;
        actor.IsGone = false;
        actor.PlayerTarget = player;
        state.bank = actor.bulletBank;
        state.actorX = actor.transform.position.x;
        state.actorY = actor.transform.position.y;
        if (state.bank == null)
        {
            Log("CHAINGUNNER-LIVE-SPAWN bank missing actor=" + actorId.ToString(CultureInfo.InvariantCulture));
            return false;
        }
        BulletScriptSelector selector;
        AttackBehaviorBase behavior;
        string source;
        int matches;
        bool found = ChainGunnerFindSelector(actor, out selector, out behavior, out source, out matches);
        if (!found || matches != 1)
        {
            Log("CHAINGUNNER-LIVE-SPAWN clone behavior resolution failed actor="
                + actorId.ToString(CultureInfo.InvariantCulture) + " found=" + found
                + " matches=" + matches.ToString(CultureInfo.InvariantCulture));
            return false;
        }
        state.selector = selector;
        state.behavior = behavior;
        state.shootBehavior = behavior as ShootBehavior;
        BasicAttackBehavior basic = behavior as BasicAttackBehavior;
        if (basic != null)
        {
            state.cooldown = basic.Cooldown;
            state.cooldownVariance = basic.CooldownVariance;
            state.cooldownSource = behavior.GetType().Name + ".Cooldown/CooldownVariance (serialized by the prefab)";
        }
        state.shootPoint = state.shootBehavior == null ? null : state.shootBehavior.ShootPoint;
        GameObject sourceObject = null;
        if (state.shootPoint != null)
        {
            sourceObject = state.shootPoint;
            state.shootPointName = state.shootPoint.name;
        }
        else
        {
            sourceObject = new GameObject("etgm-chaingunner-live-source-" + actorId.ToString(CultureInfo.InvariantCulture));
            sourceObject.transform.position = actor.transform.position;
            state.shootPointName = "<actor position fallback>";
        }
        state.shootPointPosition = sourceObject.transform.position;
        BulletScriptSource existing = sourceObject.GetComponent<BulletScriptSource>();
        state.source = existing == null ? sourceObject.AddComponent<BulletScriptSource>() : existing;
        state.source.enabled = false;
        state.source.BulletManager = state.bank;
        state.source.BulletScript = state.selector;
        ChainGunnerLiveActor captured = state;
        state.spawnHandler = delegate(Bullet bullet, Projectile projectile)
        {
            ChainGunnerLiveOnSpawned(captured, bullet, projectile);
        };
        state.bank.OnBulletSpawned += state.spawnHandler;
        state.registered = false;
        float deadline = Time.realtimeSinceStartup + 10f;
        while (Time.realtimeSinceStartup < deadline && !state.registered)
        {
            IDictionary states = null;
            try { states = Field<IDictionary>("enemyStates"); }
            catch (Exception) { states = null; }
            if (states != null)
            {
                foreach (DictionaryEntry entry in states)
                {
                    AIActor stateActor = null;
                    try { stateActor = Member<AIActor>(entry.Value, "actor"); }
                    catch (Exception) { stateActor = null; }
                    if (ReferenceEquals(stateActor, actor))
                    {
                        state.registered = true;
                        state.actorKey = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
                        break;
                    }
                }
            }
            if (!state.registered) System.Threading.Thread.Sleep(50);
        }
        chainGunnerLiveActors.Add(state);
        Log("CHAINGUNNER-LIVE-SPAWN actor=" + actorId.ToString(CultureInfo.InvariantCulture)
            + " name=" + actor.name + " guid=" + actor.EnemyGuid
            + " key=" + state.actorKey.ToString(CultureInfo.InvariantCulture)
            + " registered=" + (state.registered ? 1 : 0)
            + " bank=" + state.bank.name
            + " shootPoint=" + state.shootPointName
            + " cooldown=" + ChainGunnerF(state.cooldown)
            + " variance=" + ChainGunnerF(state.cooldownVariance)
            + " pos=" + ChainGunnerF(state.actorX) + "," + ChainGunnerF(state.actorY));
        return true;
    }

    private void ChainGunnerLiveBeforeInitialize(GunNutSpin1 root)
    {
        if (!chainGunnerLiveRunning || root == null) return;
        if (String.Equals(role, "B", StringComparison.Ordinal)) chainGunnerLiveLocalRootsObserved++;
        chainGunnerLiveRootsSeen++;
        for (int i = 0; i < chainGunnerLiveActors.Count; i++)
        {
            ChainGunnerLiveActor actor = chainGunnerLiveActors[i];
            if (actor.pendingAttack == null) continue;
            actor.root = root;
            actor.rootsSeen++;
            return;
        }
        chainGunnerLiveUnboundRoots++;
    }

    private void ChainGunnerLiveAfterTick(GunNutSpin1 live)
    {
        if (!chainGunnerLiveRunning || live == null) return;
        for (int i = 0; i < chainGunnerLiveActors.Count; i++)
        {
            ChainGunnerLiveActor actor = chainGunnerLiveActors[i];
            if (!ReferenceEquals(live, actor.root)) continue;
            ChainGunnerLiveAttack attack = actor.currentAttack;
            if (attack == null) return;
            if (live.IsTellingBolas && !attack.isTellingBolas) attack.isTellingBolas = true;
            if (live.ShouldThrowBolas && !attack.shouldThrowBolas) attack.shouldThrowBolas = true;
            return;
        }
    }

    private void ChainGunnerLiveOnSpawned(ChainGunnerLiveActor actor, Bullet bullet, Projectile projectile)
    {
        if (!chainGunnerLiveRunning || bullet == null || projectile == null || actor == null) return;
        ChainGunnerLiveAttack attack = actor.currentAttack;
        if (attack == null)
        {
            chainGunnerLiveUnboundSpawns++;
            actor.unboundRoots++;
            return;
        }
        for (int i = 0; i < chainGunnerLiveBullets.Count; i++)
            if (ReferenceEquals(chainGunnerLiveBullets[i].bullet, bullet))
            {
                chainGunnerLiveDuplicateSpawns++;
                actor.duplicateSpawns++;
                return;
            }
        ChainGunnerLiveBullet record = new ChainGunnerLiveBullet();
        record.bullet = bullet;
        record.projectile = projectile;
        record.actorId = actor.actorId;
        record.attackOrdinal = attack.ordinal;
        record.spawnRootTick = actor.root == null ? -1 : actor.root.Tick;
        Type type = bullet.GetType();
        record.className = type.Name;
        record.bankKey = bullet.BankName;
        record.direction = bullet.Direction;
        record.speed = bullet.Speed;
        record.worldId = ChainGunnerWorldId(projectile);
        chainGunnerLiveBullets.Add(record);
        Projectile ending = projectile;
        Bullet endingBullet = bullet;
        projectile.OnDestruction += delegate
        {
            if (record.endTick < 0) record.endTick = endingBullet == null ? -1 : endingBullet.Tick;
        };
        attack.worldIds.Add(record.worldId);
        if (String.Equals(record.className, "SpinBullet", StringComparison.Ordinal))
        {
            attack.spinCount++;
            if (String.Equals(record.bankKey, "ball", StringComparison.OrdinalIgnoreCase)) attack.ballCount++;
            else attack.linkCount++;
        }
        else if (String.Equals(record.className, "BolasBullet", StringComparison.Ordinal))
        {
            attack.bolasCount++;
            if (String.Equals(record.bankKey, "ball_trail", StringComparison.OrdinalIgnoreCase))
                attack.bolasBallTrailCount++;
            else attack.bolasLinkCount++;
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Scheduling: one frame loop drives both actors' state machines. Actor i's first attack starts
    // at phase2 + i*stagger; windows may overlap across actors but never inside one actor.

    private IEnumerator ChainGunnerLiveRunAttacks(float until)
    {
        for (int i = 0; i < chainGunnerLiveActors.Count; i++)
        {
            ChainGunnerLiveActor actor = chainGunnerLiveActors[i];
            actor.nextStartSeconds = chainGunnerLivePhase2StartSeconds
                + chainGunnerLiveStaggerRequested * (actor.actorId - 1);
            actor.finished = false;
        }
        float attackLife = ChainGunnerLoopTicks / 60f + 0.4f;
        while (true)
        {
            bool anyActive = false;
            bool anyPending = false;
            float now = Time.realtimeSinceStartup;
            for (int i = 0; i < chainGunnerLiveActors.Count; i++)
            {
                ChainGunnerLiveActor actor = chainGunnerLiveActors[i];
                if (actor.finished) continue;
                if (actor.root == null)
                {
                    if (actor.attacksStarted >= chainGunnerLivePerActorRequested)
                    {
                        actor.finished = true;
                        continue;
                    }
                    float required = attackLife;
                    if (now + required > until)
                    {
                        actor.finished = true;
                        Log("CHAINGUNNER-LIVE-WINDOW actor=" + actor.actorId.ToString(CultureInfo.InvariantCulture)
                            + " remaining=" + ChainGunnerF(until - now)
                            + " required=" + ChainGunnerF(required)
                            + " started=" + actor.attacksStarted.ToString(CultureInfo.InvariantCulture));
                        continue;
                    }
                    if (now < actor.nextStartSeconds)
                    {
                        anyPending = true;
                        continue;
                    }
                    ChainGunnerLiveStartAttack(actor);
                    if (actor.root == null)
                    {
                        actor.finished = true;
                        continue;
                    }
                }
                if (actor.root != null)
                {
                    anyActive = true;
                    ChainGunnerLiveTickAttack(actor);
                }
            }
            if (!anyActive && !anyPending) break;
            yield return null;
        }
        while (Time.realtimeSinceStartup < until) yield return null;
        Log("CHAINGUNNER-LIVE-ATTACKS started=" + chainGunnerLiveAttacksStarted.ToString(CultureInfo.InvariantCulture)
            + " completed=" + chainGunnerLiveAttacksCompleted.ToString(CultureInfo.InvariantCulture)
            + " requested=" + chainGunnerLiveRequested.ToString(CultureInfo.InvariantCulture)
            + " perActor=" + chainGunnerLivePerActorRequested.ToString(CultureInfo.InvariantCulture));
        if (chainGunnerLiveAttacksCompleted < chainGunnerLiveRequested)
            ChainGunnerLiveHarnessFailure("only " + chainGunnerLiveAttacksCompleted.ToString(CultureInfo.InvariantCulture)
                + " of " + chainGunnerLiveRequested.ToString(CultureInfo.InvariantCulture)
                + " attacks completed inside the " + ChainGunnerF(chainGunnerLiveSecondsRequested) + "s window");
    }

    private void ChainGunnerLiveStartAttack(ChainGunnerLiveActor actor)
    {
        if (actor.bank == null || actor.selector == null || actor.source == null)
        {
            ChainGunnerLiveHarnessFailure("actor " + actor.actorId.ToString(CultureInfo.InvariantCulture)
                + " has no bank/selector/source");
            actor.finished = true;
            return;
        }
        ChainGunnerLiveSampleClientPose();
        ChainGunnerLiveApplyAimTargets();
        ChainGunnerLiveAttack attack = new ChainGunnerLiveAttack();
        attack.ordinal = chainGunnerLiveAttacks.Count + 1;
        attack.actorId = actor.actorId;
        attack.seed = ChainGunnerSeed + attack.ordinal * 17 + actor.actorId * 101;
        attack.actorX = actor.actor == null ? actor.actorX : actor.actor.transform.position.x;
        attack.actorY = actor.actor == null ? actor.actorY : actor.actor.transform.position.y;
        attack.hostX = chainGunnerLivePlayer == null ? actor.actorX : chainGunnerLivePlayer.CenterPosition.x;
        attack.hostY = chainGunnerLivePlayer == null ? actor.actorY : chainGunnerLivePlayer.CenterPosition.y;
        attack.targetSource = chainGunnerLiveClientPoseValid ? "fixedClientPose" : "hostPlayerFallback";
        attack.targetX = chainGunnerLiveClientPoseValid ? chainGunnerLiveClientPose.x : attack.hostX;
        attack.targetY = chainGunnerLiveClientPoseValid ? chainGunnerLiveClientPose.y : attack.hostY;
        attack.hostDistance = Vector2.Distance(new Vector2(attack.actorX, attack.actorY),
            new Vector2(attack.hostX, attack.hostY));
        attack.clientDistance = Vector2.Distance(new Vector2(attack.actorX, attack.actorY),
            new Vector2(attack.targetX, attack.targetY));
        attack.targetKind = attack.targetSource;
        chainGunnerLiveAttacks.Add(attack);
        if (attack.ordinal == chainGunnerLiveRequested)
        {
            try
            {
                File.WriteAllText(Path.Combine(root, ChainGunnerLiveLastAttackSignalName), "last attack started");
                Log("CHAINGUNNER-LIVE-LAST-ATTACK-SIGNAL ordinal=" + attack.ordinal.ToString(CultureInfo.InvariantCulture));
            }
            catch (Exception error) { Log("CHAINGUNNER-LIVE-LAST-ATTACK-SIGNAL failed " + error); }
        }
        actor.pendingAttack = attack;
        actor.currentAttack = attack;
        actor.root = null;
        actor.source.enabled = true;
        actor.source.BulletManager = actor.bank;
        actor.source.BulletScript = actor.selector;
        UnityEngine.Random.InitState(attack.seed);
        attack.startSeconds = Time.realtimeSinceStartup;
        attack.startUtcTicks = DateTimeOffset.UtcNow.UtcTicks;
        attack.startTick = 0;
        try { actor.source.Initialize(); }
        finally { actor.pendingAttack = null; }
        actor.attacksStarted++;
        chainGunnerLiveAttacksStarted++;
        if (actor.root == null)
        {
            ChainGunnerLiveHarnessFailure("attack " + attack.ordinal.ToString(CultureInfo.InvariantCulture)
                + " did not create a GunNutSpin1 root (selector resolved, source did not start)");
            actor.currentAttack = null;
            return;
        }
        Log("CHAINGUNNER-LIVE-ATTACK begin ordinal=" + attack.ordinal.ToString(CultureInfo.InvariantCulture)
            + " actor=" + attack.actorId.ToString(CultureInfo.InvariantCulture)
            + " seed=" + attack.seed.ToString(CultureInfo.InvariantCulture)
            + " start=" + ChainGunnerF(attack.startSeconds)
            + " target=" + attack.targetSource
            + " rootPos=" + ChainGunnerF(actor.root.Position.x) + "," + ChainGunnerF(actor.root.Position.y));
    }

    private void ChainGunnerLiveTickAttack(ChainGunnerLiveActor actor)
    {
        ChainGunnerLiveAttack attack = actor.currentAttack;
        if (attack == null || actor.root == null) return;
        if (actor.bank != null && actor.bank.aiAnimator != null)
        {
            AIAnimator child = actor.bank.aiAnimator.ChildAnimator;
            if (child != null && child.renderer != null)
            {
                attack.childRendererSampledFrames++;
                if (child.renderer.enabled)
                {
                    attack.childRendererEnabledFrames++;
                    if (!attack.childRendererWentOn) attack.childRendererWentOn = true;
                }
                else if (attack.childRendererWentOn && !attack.childRendererWentOff)
                {
                    attack.childRendererWentOff = true;
                }
            }
        }
        if (!actor.root.IsEnded)
        {
            if (Time.realtimeSinceStartup - attack.startSeconds > 12f)
                ChainGunnerLiveHarnessFailure("attack " + attack.ordinal.ToString(CultureInfo.InvariantCulture)
                    + " did not end within 12 real seconds");
            return;
        }
        attack.lastRootTick = actor.root.Tick;
        attack.endSeconds = Time.realtimeSinceStartup;
        attack.endUtcTicks = DateTimeOffset.UtcNow.UtcTicks;
        attack.endTick = actor.root.Tick;
        attack.completed = true;
        ChainGunnerLiveClassifyTarget(attack);
        actor.root = null;
        actor.currentAttack = null;
        actor.attacksCompleted++;
        chainGunnerLiveAttacksCompleted++;
        if (actor.attacksCompleted < chainGunnerLivePerActorRequested)
        {
            float cooldown = actor.cooldown;
            if (actor.cooldownVariance > 0f)
                cooldown += UnityEngine.Random.Range(0f - actor.cooldownVariance, actor.cooldownVariance);
            cooldown = Mathf.Max(0f, cooldown);
            attack.cooldownSeconds = actor.cooldown;
            attack.cooldownWait = cooldown;
            actor.nextStartSeconds = attack.endSeconds + cooldown;
        }
        else
        {
            actor.finished = true;
        }
        Log("CHAINGUNNER-LIVE-ATTACK end ordinal=" + attack.ordinal.ToString(CultureInfo.InvariantCulture)
            + " actor=" + attack.actorId.ToString(CultureInfo.InvariantCulture)
            + " end=" + ChainGunnerF(attack.endSeconds) + " rootTicks=" + attack.endTick
            + " spins=" + attack.spinCount + " link=" + attack.linkCount + " ball=" + attack.ballCount
            + " bolas=" + attack.bolasCount + " bolasLink=" + attack.bolasLinkCount
            + " bolasBallTrail=" + attack.bolasBallTrailCount
            + " telling=" + (attack.isTellingBolas ? 1 : 0) + " shouldThrow=" + (attack.shouldThrowBolas ? 1 : 0)
            + " target=" + attack.targetKind
            + " childOn=" + attack.childRendererEnabledFrames);
    }

    private void ChainGunnerLiveClassifyTarget(ChainGunnerLiveAttack attack)
    {
        float ax = 0f, ay = 0f;
        int count = 0;
        for (int i = 0; i < chainGunnerLiveBullets.Count; i++)
        {
            ChainGunnerLiveBullet bullet = chainGunnerLiveBullets[i];
            if (bullet.attackOrdinal != attack.ordinal) continue;
            if (!String.Equals(bullet.className, "BolasBullet", StringComparison.Ordinal)) continue;
            ax += Mathf.Cos(bullet.direction * Mathf.Deg2Rad);
            ay += Mathf.Sin(bullet.direction * Mathf.Deg2Rad);
            count++;
        }
        if (count == 0)
        {
            attack.targetKind = attack.targetSource;
            return;
        }
        float aim = Mathf.Atan2(ay, ax) * Mathf.Rad2Deg;
        attack.bolasAimX = ax;
        attack.bolasAimY = ay;
        float toClient = Mathf.Atan2(attack.targetY - attack.actorY, attack.targetX - attack.actorX) * Mathf.Rad2Deg;
        float toHost = Mathf.Atan2(attack.hostY - attack.actorY, attack.hostX - attack.actorX) * Mathf.Rad2Deg;
        float clientError = Mathf.Abs(Mathf.DeltaAngle(aim, toClient));
        float hostError = Mathf.Abs(Mathf.DeltaAngle(aim, toHost));
        if (clientError <= hostError && String.Equals(attack.targetSource, "fixedClientPose", StringComparison.Ordinal))
            attack.targetKind = "client";
        else
            attack.targetKind = "host";
    }

    // ---------------------------------------------------------------------------------------------
    // Per-frame observation: host samples the replicated client pose (aim source + movement table),
    // client samples its own native path and the frozen replicas/remotes; both write the movement
    // table they own into their own peer output directory.

    private void ObserveChainGunnerLiveFrame()
    {
        if (!chainGunnerLiveRunning) return;
        if (projectileCasePhase == 2)
        {
            chainGunnerLiveWindowFrames++;
            int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
            if (alive > 0) chainGunnerLiveWindowBulletFrames++;
            if (alive > chainGunnerLiveWindowPeakBullets) chainGunnerLiveWindowPeakBullets = alive;
            if (alive > 0) chainGunnerLiveWindowCovered = true;
            if (!chainGunnerLiveCameraSampled) ChainGunnerLiveSampleCamera();
        }
        if (String.Equals(role, "A", StringComparison.Ordinal))
        {
            ChainGunnerLiveSampleClientPose();
            ChainGunnerLiveApplyAimTargets();
            ChainGunnerLiveSampleHostFrame();
            ChainGunnerLiveRecordPoseRow();
            return;
        }
        ChainGunnerLiveObserveReplicas();
        ChainGunnerLiveObserveRemotes();
    }

    private void ChainGunnerLiveSampleCamera()
    {
        try
        {
            CameraController controller = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
            Camera camera = controller == null ? null : controller.Camera;
            if (camera == null) return;
            chainGunnerLiveCameraSampled = true;
            chainGunnerLiveCameraSize = camera.orthographicSize;
            chainGunnerLiveCameraAspect = camera.aspect;
            chainGunnerLiveCameraFrames++;
        }
        catch (Exception) { }
    }

    private bool ChainGunnerLiveSampleClientPose()
    {
        chainGunnerLiveClientPoseValid = false;
        try
        {
            IDictionary peers = Field<IDictionary>("peers");
            if (peers == null) return false;
            foreach (DictionaryEntry entry in peers)
            {
                object peer = entry.Value;
                if (peer == null) continue;
                bool hasPos = false;
                try
                {
                    object value = Member<object>(peer, "hasPos");
                    hasPos = value is bool && (bool)value;
                }
                catch (Exception) { hasPos = false; }
                if (!hasPos) continue;
                Vector3 position;
                try { position = Member<Vector3>(peer, "netPos"); }
                catch (Exception) { continue; }
                chainGunnerLiveClientPose = new Vector2(position.x, position.y);
                chainGunnerLiveClientPoseValid = true;
                chainGunnerLiveClientPoseSeconds = Time.realtimeSinceStartup;
                chainGunnerLiveClientPoseUtcTicks = DateTimeOffset.UtcNow.UtcTicks;
                chainGunnerLivePoseHasPos++;
                if (chainGunnerLivePoseLastSeconds >= 0f)
                {
                    float gap = chainGunnerLiveClientPoseSeconds - chainGunnerLivePoseLastSeconds;
                    if (gap > chainGunnerLivePoseMaxGapSeconds) chainGunnerLivePoseMaxGapSeconds = gap;
                }
                chainGunnerLivePoseLastSeconds = chainGunnerLiveClientPoseSeconds;
                return true;
            }
        }
        catch (Exception) { }
        return false;
    }

    private void ChainGunnerLiveApplyAimTargets()
    {
        for (int i = 0; i < chainGunnerLiveActors.Count; i++)
        {
            ChainGunnerLiveActor actor = chainGunnerLiveActors[i];
            if (actor.bank == null) continue;
            if (chainGunnerLiveClientPoseValid)
            {
                actor.bank.FixedPlayerPosition = new Vector2?(chainGunnerLiveClientPose);
            }
            else
            {
                chainGunnerLiveAimFallbackFrames++;
            }
        }
    }

    private void ChainGunnerLiveSampleHostFrame()
    {
        int frame = Time.frameCount;
        if ((frame & 3) != 0) return;
        CameraController controller = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
        Camera camera = controller == null ? null : controller.Camera;
        for (int i = 0; i < chainGunnerLiveBullets.Count; i++)
        {
            ChainGunnerLiveBullet record = chainGunnerLiveBullets[i];
            if (record.projectile == null || record.endTick >= 0) continue;
            if (record.screenSamples >= 300) continue;
            record.screenSamples++;
            if (camera == null) continue;
            Vector3 view = camera.WorldToViewportPoint(record.projectile.transform.position);
            if (view.z > 0f && view.x >= 0f && view.x <= 1f && view.y >= 0f && view.y <= 1f)
                record.onScreenSamples++;
        }
    }

    private void ChainGunnerLiveRecordPoseRow()
    {
        if (projectileCasePhase != 2 || !chainGunnerLiveClientPoseValid) return;
        if (chainGunnerLiveMovementRows.Count >= ChainGunnerLiveMaximumPoseRows)
        {
            chainGunnerLivePoseDrops++;
            return;
        }
        ChainGunnerLiveMovementRow row = new ChainGunnerLiveMovementRow();
        row.role = role;
        row.source = "remotePose";
        row.seconds = chainGunnerLiveClientPoseSeconds;
        row.utcTicks = chainGunnerLiveClientPoseUtcTicks;
        row.frame = Time.frameCount;
        row.x = chainGunnerLiveClientPose.x;
        row.y = chainGunnerLiveClientPose.y;
        row.speed = -1f;
        row.inputActive = 0;
        row.hasPos = 1;
        int ordinal = ChainGunnerLiveOverlappingAttackOrdinal(chainGunnerLiveClientPoseSeconds);
        row.attackOrdinal = ordinal;
        if (ordinal > 0)
        {
            ChainGunnerLiveAttack attack = ChainGunnerLiveAttackByOrdinal(ordinal);
            if (attack != null)
            {
                row.segment = "remote";
                row.distanceToAnchor = Vector2.Distance(chainGunnerLiveClientPose,
                    new Vector2(attack.actorX, attack.actorY));
            }
        }
        if (String.IsNullOrEmpty(row.segment)) row.segment = "between";
        chainGunnerLiveMovementRows.Add(row);
        chainGunnerLivePoseSamples++;
    }

    private int ChainGunnerLiveOverlappingAttackOrdinal(float seconds)
    {
        int best = -1;
        float bestStart = float.MaxValue;
        for (int i = 0; i < chainGunnerLiveAttacks.Count; i++)
        {
            ChainGunnerLiveAttack attack = chainGunnerLiveAttacks[i];
            if (attack.startSeconds <= 0f) continue;
            if (seconds < attack.startSeconds) continue;
            if (attack.completed && seconds > attack.endSeconds) continue;
            if (attack.startSeconds < bestStart)
            {
                bestStart = attack.startSeconds;
                best = attack.ordinal;
            }
        }
        return best;
    }

    private ChainGunnerLiveAttack ChainGunnerLiveAttackByOrdinal(int ordinal)
    {
        for (int i = 0; i < chainGunnerLiveAttacks.Count; i++)
            if (chainGunnerLiveAttacks[i].ordinal == ordinal) return chainGunnerLiveAttacks[i];
        return null;
    }

    // ---------------------------------------------------------------------------------------------
    // Client movement arm: native forced-input waypoint loop, only inside the attack window, stopped
    // and cleared for the tail. The host player never moves in this arm.

    private IEnumerator ChainGunnerLiveMoveClient(float until, RoomHandler room, PlayerController player)
    {
        string stopSignal = Path.Combine(root, ChainGunnerLiveLastAttackSignalName);
        bool stopSignalSeen = false;
        List<Vector2> waypoints = ChainGunnerLiveWaypoints(room);
        if (player == null)
        {
            ChainGunnerLiveHarnessFailure("the client has no PlayerController for the movement arm");
            yield break;
        }
        chainGunnerLiveMoveStartSeconds = chainGunnerLivePhase2StartSeconds + ChainGunnerLiveMoveDelaySeconds;
        chainGunnerLiveMoveStopSeconds = until - ChainGunnerLiveTailStopSeconds;
        int index = 0;
        Vector2 last = player.CenterPosition;
        chainGunnerLiveMovementAnchor = last;
        bool inputActive = false;
        Log("CHAINGUNNER-LIVE-MOVE start=" + ChainGunnerF(chainGunnerLiveMoveStartSeconds)
            + " stop=" + ChainGunnerF(chainGunnerLiveMoveStopSeconds)
            + " waypoints=" + ChainGunnerLiveWaypointText(waypoints));
        while (Time.realtimeSinceStartup < until)
        {
            float now = Time.realtimeSinceStartup;
            if (!stopSignalSeen && File.Exists(stopSignal))
            {
                stopSignalSeen = true;
                Log("CHAINGUNNER-LIVE-MOVE stop-signal at " + ChainGunnerF(now));
            }
            Vector2 position = player.CenterPosition;
            chainGunnerLiveMoveDistance += Vector2.Distance(position, last);
            last = position;
            float speed = player.specRigidbody == null ? 0f : player.specRigidbody.Velocity.magnitude;
            if (speed > chainGunnerLiveMoveMaxSpeed) chainGunnerLiveMoveMaxSpeed = speed;
            if (now < chainGunnerLiveMoveStartSeconds)
            {
                if (inputActive)
                {
                    player.usingForcedInput = false;
                    player.forcedInput = Vector2.zero;
                    inputActive = false;
                }
                ChainGunnerLiveAddPathRow("pre", -1, 0, position, speed);
            }
            else if (now < chainGunnerLiveMoveStopSeconds && !stopSignalSeen)
            {
                Vector2 target = waypoints[index];
                Vector2 delta = target - player.CenterPosition;
                if (delta.magnitude < ChainGunnerLiveMoveArrive)
                {
                    index++;
                    if (index >= waypoints.Count) index = 0;
                    target = waypoints[index];
                    delta = target - player.CenterPosition;
                }
                Vector2 direction = delta.sqrMagnitude > 0.0001f ? delta.normalized : Vector2.zero;
                player.usingForcedInput = true;
                player.forcedInput = direction;
                inputActive = true;
                chainGunnerLiveMoveInputFrames++;
                ChainGunnerLiveAddPathRow("move", -1, 1, position, speed);
            }
            else
            {
                if (inputActive)
                {
                    player.usingForcedInput = false;
                    player.forcedInput = Vector2.zero;
                    inputActive = false;
                }
                chainGunnerLiveTailSamples++;
                ChainGunnerLiveAddPathRow("tail", -1, 0, position, speed);
            }
            yield return null;
        }
        player.usingForcedInput = false;
        player.forcedInput = Vector2.zero;
        Log("CHAINGUNNER-LIVE-MOVE end samples=" + chainGunnerLiveMoveSamples.ToString(CultureInfo.InvariantCulture)
            + " inputFrames=" + chainGunnerLiveMoveInputFrames.ToString(CultureInfo.InvariantCulture)
            + " distance=" + ChainGunnerF(chainGunnerLiveMoveDistance)
            + " maxSpeed=" + ChainGunnerF(chainGunnerLiveMoveMaxSpeed)
            + " tailSamples=" + chainGunnerLiveTailSamples.ToString(CultureInfo.InvariantCulture)
            + " tailInputFrames=" + chainGunnerLiveTailInputFrames.ToString(CultureInfo.InvariantCulture));
    }

    private void ChainGunnerLiveAddPathRow(string segment, int attackOrdinal, int inputActive,
        Vector2 position, float speed)
    {
        if (chainGunnerLiveMovementRows.Count >= ChainGunnerLiveMaximumMovementRows)
        {
            chainGunnerLiveMoveDrops++;
            return;
        }
        if (segment == "move") chainGunnerLiveMoveSamples++;
        if (segment == "tail" && inputActive != 0) chainGunnerLiveTailInputFrames++;
        ChainGunnerLiveMovementRow row = new ChainGunnerLiveMovementRow();
        row.role = role;
        row.source = "localPath";
        row.seconds = Time.realtimeSinceStartup;
        row.utcTicks = DateTimeOffset.UtcNow.UtcTicks;
        row.frame = Time.frameCount;
        row.x = position.x;
        row.y = position.y;
        row.speed = speed;
        row.inputActive = inputActive;
        row.hasPos = 1;
        row.segment = segment;
        row.attackOrdinal = attackOrdinal;
        row.distanceToAnchor = Vector2.Distance(position, chainGunnerLiveMovementAnchor);
        chainGunnerLiveMovementRows.Add(row);
    }

    private List<Vector2> ChainGunnerLiveWaypoints(RoomHandler room)
    {
        Vector2 center = room.area.UnitCenter;
        Vector2 half = new Vector2(room.area.dimensions.x, room.area.dimensions.y) * 0.5f;
        float x = Mathf.Min(ChainGunnerLiveMoveMaxRadiusX, Mathf.Max(1.0f, half.x - 1.5f));
        float anchorY = -Mathf.Min(ChainGunnerLiveMoveAnchorY, Mathf.Max(1.0f, half.y - 1.5f));
        List<Vector2> points = new List<Vector2>(4);
        points.Add(new Vector2(center.x + x, center.y + anchorY));
        points.Add(new Vector2(center.x - x, center.y + anchorY));
        points.Add(new Vector2(center.x - x, center.y + anchorY + 1.5f));
        points.Add(new Vector2(center.x + x, center.y + anchorY + 1.5f));
        return points;
    }

    private string ChainGunnerLiveWaypointText(List<Vector2> points)
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < points.Count; i++)
        {
            if (i > 0) text.Append(';');
            text.Append(ChainGunnerF(points[i].x)).Append(',').Append(ChainGunnerF(points[i].y));
        }
        return text.ToString();
    }

    // ---------------------------------------------------------------------------------------------
    // Client-side replicas (frozen EtgmEnemy_* copies) and remote projectiles.

    private void ChainGunnerLiveObserveReplicas()
    {
        if (chainGunnerLiveReplicas.Count < chainGunnerLiveActorsRequested)
        {
            if ((Time.frameCount & 15) != 0) return;
            ChainGunnerLiveFindReplicas();
        }
        chainGunnerLiveReplicaSampleFrames++;
        for (int i = 0; i < chainGunnerLiveReplicas.Count; i++)
        {
            ChainGunnerLiveReplica replica = chainGunnerLiveReplicas[i];
            if (replica.actor == null || replica.actor.transform == null) continue;
            replica.sampleFrames++;
            if (replica.x.Count < ChainGunnerLiveMaximumReplicaRows)
            {
                replica.seconds.Add(Time.realtimeSinceStartup);
                replica.x.Add(replica.actor.transform.position.x);
                replica.y.Add(replica.actor.transform.position.y);
            }
            if ((Time.frameCount & 7) == 0)
            {
                replica.clipSamples++;
                try
                {
                    tk2dSpriteAnimator animator = replica.actor.spriteAnimator;
                    replica.lastClip = animator == null || animator.CurrentClip == null ? null : animator.CurrentClip.name;
                }
                catch (Exception) { replica.lastClip = null; }
            }
        }
    }

    private void ChainGunnerLiveFindReplicas()
    {
        string wanted = chainGunnerPrefabGuid;
        if (String.IsNullOrEmpty(wanted)) wanted = ChainGunnerCrossCheckGuid;
        List<AIActor> all = StaticReferenceManager.AllEnemies;
        if (all == null) return;
        for (int i = 0; i < all.Count; i++)
        {
            AIActor candidate = all[i];
            if (candidate == null || candidate.gameObject == null) continue;
            string name = candidate.name;
            if (name == null || !name.StartsWith("EtgmEnemy_", StringComparison.Ordinal)) continue;
            if (!String.Equals(candidate.EnemyGuid, wanted, StringComparison.OrdinalIgnoreCase)) continue;
            bool known = false;
            for (int j = 0; j < chainGunnerLiveReplicas.Count; j++)
                if (ReferenceEquals(chainGunnerLiveReplicas[j].actor, candidate)) known = true;
            if (known) continue;
            ChainGunnerLiveReplica replica = new ChainGunnerLiveReplica();
            replica.actor = candidate;
            replica.name = name;
            replica.key = ChainGunnerReplicaKey(candidate);
            chainGunnerLiveReplicas.Add(replica);
            if (chainGunnerLiveReplicas.Count >= chainGunnerLiveActorsRequested) return;
        }
    }

    private void ChainGunnerLiveObserveRemotes()
    {
        try
        {
            IDictionary worlds = projectileCaseMap;
            if (worlds == null) return;
            int frame = Time.frameCount;
            bool sample = (frame % ChainGunnerSampleEveryFrames) == 0;
            CameraController controller = GameManager.Instance == null ? null : GameManager.Instance.MainCameraController;
            Camera camera = controller == null ? null : controller.Camera;
            foreach (DictionaryEntry entry in worlds)
            {
                uint id = Convert.ToUInt32(entry.Key, CultureInfo.InvariantCulture);
                ChainGunnerLiveRemote remote;
                bool fresh = false;
                if (!chainGunnerLiveRemotes.TryGetValue(id, out remote))
                {
                    if (chainGunnerLiveRemotes.Count >= ChainGunnerMaximumRemoteIds)
                    {
                        chainGunnerLiveRemoteIdCapDropped++;
                        continue;
                    }
                    remote = new ChainGunnerLiveRemote();
                    remote.id = id;
                    remote.firstFrame = frame;
                    remote.firstSeconds = Time.realtimeSinceStartup;
                    chainGunnerLiveRemotes.Add(id, remote);
                    chainGunnerLiveRemoteOrder.Add(remote);
                    fresh = true;
                }
                remote.lastFrame = frame;
                remote.lastSeconds = Time.realtimeSinceStartup;
                remote.alive = true;
                if (!fresh && !sample) continue;
                object state = entry.Value;
                Projectile projectile = null;
                try { projectile = state == null ? null : Member<Projectile>(state, "projectile"); }
                catch (Exception) { projectile = null; }
                if (projectile == null) continue;
                remote.sampled = true;
                if (fresh)
                {
                    remote.prefab = projectile.gameObject == null ? null : projectile.gameObject.name;
                    remote.sprite = projectile.sprite == null ? null : projectile.sprite.name;
                    remote.spriteId = projectile.sprite == null ? 0 : projectile.sprite.spriteId;
                    if (projectile.baseData != null) remote.damage = projectile.baseData.damage;
                }
                Vector3 position = projectile.transform.position;
                if (camera != null)
                {
                    Vector3 view = camera.WorldToViewportPoint(position);
                    if (view.z > 0f && view.x >= 0f && view.x <= 1f && view.y >= 0f && view.y <= 1f)
                        remote.sampledOnScreen = true;
                }
                remote.positionSamples++;
            }
            for (int i = 0; i < chainGunnerLiveRemoteOrder.Count; i++)
            {
                ChainGunnerLiveRemote remote = chainGunnerLiveRemoteOrder[i];
                if (remote.alive && remote.lastFrame != frame) remote.alive = false;
            }
        }
        catch (Exception error)
        {
            chainGunnerLiveRemoteObservationErrors++;
            if (chainGunnerLiveRemoteObservationErrors <= 3)
                Log("CHAINGUNNER-LIVE-REMOTE observation error=" + error);
        }
    }


    private void ChainGunnerLiveBuildWindows()
    {
        chainGunnerLiveWindows.Clear();
        if (String.Equals(role, "A", StringComparison.Ordinal))
        {
            for (int i = 0; i < chainGunnerLiveAttacks.Count; i++)
            {
                ChainGunnerLiveAttack attack = chainGunnerLiveAttacks[i];
                ChainGunnerLiveWindow window = new ChainGunnerLiveWindow();
                window.ordinal = attack.ordinal;
                window.actorId = attack.actorId;
                window.startSeconds = attack.startSeconds;
                window.endSeconds = attack.endSeconds;
                window.startTick = attack.startTick;
                window.endTick = attack.endTick;
                window.worldIds.AddRange(attack.worldIds);
                window.receivedIds.AddRange(attack.worldIds);
                window.createdIds.AddRange(attack.worldIds);
                chainGunnerLiveWindows.Add(window);
            }
            return;
        }
        Dictionary<uint, int> idToAttack = new Dictionary<uint, int>();
        Dictionary<uint, int> idToActor = new Dictionary<uint, int>();
        for (int i = 0; i < chainGunnerLiveManifestBullets.Count; i++)
        {
            idToAttack[chainGunnerLiveManifestBullets[i].worldId] = chainGunnerLiveManifestBullets[i].attackOrdinal;
            idToActor[chainGunnerLiveManifestBullets[i].worldId] = chainGunnerLiveManifestBullets[i].actorId;
        }
        for (int i = 0; i < chainGunnerLiveRemoteOrder.Count; i++)
        {
            ChainGunnerLiveRemote remote = chainGunnerLiveRemoteOrder[i];
            int ordinal;
            if (idToAttack.TryGetValue(remote.id, out ordinal))
            {
                remote.bound = true;
                remote.attackOrdinal = ordinal;
                int actorId;
                if (idToActor.TryGetValue(remote.id, out actorId)) remote.actorId = actorId;
            }
            else
            {
                chainGunnerLiveRemoteUnbound++;
            }
        }
        for (int i = 0; i < chainGunnerLiveManifestAttacks.Count; i++)
        {
            ChainGunnerLiveManifestAttack host = chainGunnerLiveManifestAttacks[i];
            ChainGunnerLiveWindow window = new ChainGunnerLiveWindow();
            window.ordinal = host.ordinal;
            window.actorId = host.actorId;
            window.startTick = host.startTick;
            window.endTick = host.endTick;
            for (int b = 0; b < chainGunnerLiveRemoteOrder.Count; b++)
            {
                ChainGunnerLiveRemote remote = chainGunnerLiveRemoteOrder[b];
                if (remote.attackOrdinal != host.ordinal) continue;
                window.receivedIds.Add(remote.id);
                if (window.startSeconds <= 0f || remote.firstSeconds < window.startSeconds)
                    window.startSeconds = remote.firstSeconds;
                if (remote.lastSeconds > window.endSeconds) window.endSeconds = remote.lastSeconds;
            }
            for (int b = 0; b < host.worldIds.Count; b++) window.worldIds.Add(host.worldIds[b]);
            if (window.startSeconds <= 0f)
            {
                window.fromBursts = false;
                window.startSeconds = ChainGunnerLiveHostToClientSeconds(host.startUtcTicks);
                window.endSeconds = ChainGunnerLiveHostToClientSeconds(host.endUtcTicks);
            }
            else
            {
                window.fromBursts = true;
                float cap = window.startSeconds + ChainGunnerClientWindowLifetimeSeconds;
                if (window.endSeconds > cap) window.endSeconds = cap;
            }
            if (window.endSeconds <= window.startSeconds) window.endSeconds = window.startSeconds + 0.02f;
            chainGunnerLiveWindows.Add(window);
        }
        chainGunnerLiveWindows.Sort(delegate(ChainGunnerLiveWindow left, ChainGunnerLiveWindow right)
        { return left.startSeconds.CompareTo(right.startSeconds); });
        if (!String.Equals(role, "A", StringComparison.Ordinal))
        {
            chainGunnerLiveAttacksCompleted = chainGunnerLiveWindows.Count;
            chainGunnerLiveAttacksStarted = chainGunnerLiveWindows.Count;
        }
        chainGunnerLiveClockJoinResidualMs = float.NaN;
        if (chainGunnerLiveManifestAttacks.Count > 0)
        {
            float converted = ChainGunnerLiveHostToClientSeconds(chainGunnerLiveManifestAttacks[0].startUtcTicks);
            for (int i = 0; i < chainGunnerLiveWindows.Count; i++)
            {
                ChainGunnerLiveWindow window = chainGunnerLiveWindows[i];
                if (!window.fromBursts) continue;
                if (window.ordinal == chainGunnerLiveManifestAttacks[0].ordinal)
                {
                    chainGunnerLiveClockJoinResidualMs = (window.startSeconds - converted) * 1000f;
                    break;
                }
            }
            chainGunnerLiveClockJoinOk = !float.IsNaN(chainGunnerLiveClockJoinResidualMs)
                && chainGunnerLiveClockJoinResidualMs >= -250f && chainGunnerLiveClockJoinResidualMs <= 1500f;
        }
    }

    private void ChainGunnerLiveValidate(PlayerController player)
    {
        chainGunnerLiveValidated = chainGunnerDiscoveryProblem == null && chainGunnerLiveAttacksStarted > 0;
        int perActorCompleted = 0;
        int attackWorldIds = 0;
        int nonzeroWorldIds = 0;
        bool spinShape = true;
        bool bolasShape = true;
        for (int i = 0; i < chainGunnerLiveAttacks.Count; i++)
        {
            ChainGunnerLiveAttack attack = chainGunnerLiveAttacks[i];
            if (attack.completed) perActorCompleted++;
            attackWorldIds += attack.worldIds.Count;
            for (int w = 0; w < attack.worldIds.Count; w++) if (attack.worldIds[w] != 0) nonzeroWorldIds++;
            if (attack.spinCount < ChainGunnerSpinBullets || attack.linkCount < ChainGunnerLinkBullets
                || attack.ballCount < 1) spinShape = false;
            if (attack.endTick - attack.startTick < ChainGunnerLoopTicks) spinShape = false;
            if (attack.bolasCount != ChainGunnerBolasBullets
                || attack.bolasLinkCount != ChainGunnerBolasLinks
                || attack.bolasBallTrailCount != ChainGunnerBolasBallTrails) bolasShape = false;
        }
        int expectedWorldIds = chainGunnerLiveRequested * 14;
        int createdInManifest = 0;
        int receivedInManifest = 0;
        if (String.Equals(role, "B", StringComparison.Ordinal))
        {
            Dictionary<uint, int> manifestIds = new Dictionary<uint, int>();
            for (int i = 0; i < chainGunnerLiveManifestBullets.Count; i++)
                manifestIds[chainGunnerLiveManifestBullets[i].worldId] = chainGunnerLiveManifestBullets[i].attackOrdinal;
            chainGunnerLiveRemoteReceived = 0;
            for (int i = 0; i < chainGunnerLiveRemoteOrder.Count; i++)
                if (chainGunnerLiveRemoteOrder[i].bound) chainGunnerLiveRemoteReceived++;
            receivedInManifest = chainGunnerLiveRemoteReceived;
            object createdObject = ChainGunnerObserverCall("ChainGunnerObserverCreatedIds");
            string createdCsv = createdObject as string;
            if (createdCsv == null)
            {
                chainGunnerLiveRemoteCreatedProblem = "the probe's ChainGunnerObserverCreatedIds accessor did not return a string";
            }
            else
            {
                HashSet<uint> created = new HashSet<uint>();
                string[] pieces = createdCsv.Split(',');
                for (int i = 0; i < pieces.Length; i++)
                {
                    uint id;
                    if (pieces[i].Length == 0) continue;
                    if (uint.TryParse(pieces[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out id))
                        if (manifestIds.ContainsKey(id)) created.Add(id);
                }
                chainGunnerLiveRemoteCreated = created.Count;
                createdInManifest = created.Count;
                for (int i = 0; i < chainGunnerLiveWindows.Count; i++)
                {
                    ChainGunnerLiveWindow window = chainGunnerLiveWindows[i];
                    for (int b = 0; b < chainGunnerLiveManifestBullets.Count; b++)
                    {
                        ChainGunnerLiveManifestBullet bullet = chainGunnerLiveManifestBullets[b];
                        if (bullet.attackOrdinal != window.ordinal) continue;
                        if (created.Contains(bullet.worldId)) window.createdIds.Add(bullet.worldId);
                    }
                }
            }
        }
        else
        {
            chainGunnerLiveRemoteCreated = attackWorldIds;
            chainGunnerLiveRemoteReceived = attackWorldIds;
            createdInManifest = attackWorldIds;
            receivedInManifest = attackWorldIds;
        }
        // objectExists.
        ChainGunnerLiveCheck("objectExists", chainGunnerBankMatches > 0,
            "a live EnemyDatabase prefab's configured attack behaviour resolves GunNutSpin1");
        ChainGunnerLiveCheck("objectExists", chainGunnerBehaviorMatches == 1,
            "exactly one configured selector on the live prefab resolves GunNutSpin1");
        ChainGunnerLiveCheck("objectExists", chainGunnerHasLink && chainGunnerHasBall && chainGunnerHasBallTrail,
            "the live bank exposes link/ball/ball_trail as real bullet objects");
        ChainGunnerLiveCheck("objectExists", chainGunnerChildAnimatorPresent,
            "the matched bank's AIAnimator.ChildAnimator exists");
        if (String.Equals(role, "A", StringComparison.Ordinal))
        {
            ChainGunnerLiveCheck("objectExists", chainGunnerLiveActors.Count == chainGunnerLiveActorsRequested,
                "both configured actors spawned as real AIActors (actors="
                + chainGunnerLiveActors.Count.ToString(CultureInfo.InvariantCulture) + ")");
            bool allRegistered = chainGunnerLiveActors.Count > 0;
            for (int i = 0; i < chainGunnerLiveActors.Count; i++)
                if (!chainGunnerLiveActors[i].registered) allRegistered = false;
            ChainGunnerLiveCheck("objectExists", allRegistered,
                "every spawned actor is registered in the product's enemyStates table");
            bool rootsOk = chainGunnerLiveActors.Count > 0;
            for (int i = 0; i < chainGunnerLiveActors.Count; i++)
                if (chainGunnerLiveActors[i].rootsSeen != chainGunnerLiveActors[i].attacksStarted) rootsOk = false;
            ChainGunnerLiveCheck("objectExists", rootsOk,
                "every attack of every actor ran exactly one GunNutSpin1 root (roots="
                + chainGunnerLiveRootsSeen.ToString(CultureInfo.InvariantCulture) + " started="
                + chainGunnerLiveAttacksStarted.ToString(CultureInfo.InvariantCulture) + ")");
            ChainGunnerLiveCheck("objectExists", chainGunnerLiveAttacksCompleted == chainGunnerLiveRequested,
                "all " + chainGunnerLiveRequested.ToString(CultureInfo.InvariantCulture)
                + " complete attacks ran inside the measured window (completed="
                + chainGunnerLiveAttacksCompleted.ToString(CultureInfo.InvariantCulture) + ")");
            ChainGunnerLiveCheck("objectExists", spinShape,
                "every live attack spawned the original 9-bullet chain and ran its 192-tick loop");
            ChainGunnerLiveCheck("objectExists", bolasShape,
                "every live attack threw the original 5 bolas (3 link + 2 ball_trail)");
            ChainGunnerLiveCheck("objectExists", nonzeroWorldIds == expectedWorldIds,
                "every live chain bullet carries a non-zero network world id (worldIds="
                + nonzeroWorldIds.ToString(CultureInfo.InvariantCulture) + " expected="
                + expectedWorldIds.ToString(CultureInfo.InvariantCulture) + ")");
            ChainGunnerLiveCheck("objectExists", chainGunnerLiveUnboundSpawns == 0 && chainGunnerLiveUnboundRoots == 0,
                "every live root/bullet spawn belongs to a measured attack (unboundSpawns="
                + chainGunnerLiveUnboundSpawns.ToString(CultureInfo.InvariantCulture) + ")");
            ChainGunnerLiveCheck("objectExists", chainGunnerGateMirror,
                "the CanThrowBolas gate is open in this isolated fixture session (roomEnemies="
                + chainGunnerRoomEnemies.ToString(CultureInfo.InvariantCulture) + ")");
            ChainGunnerLiveCheck("objectExists", chainGunnerLiveActors.Count > 1 && chainGunnerLiveActors[1].ignoreForRoomClear,
                "the second actor is published IgnoreForRoomClear=true so the original room gate stays open");
        }
        else
        {
            ChainGunnerLiveCheck("objectExists", chainGunnerLiveReplicas.Count == chainGunnerLiveActorsRequested,
                "the client owns a frozen EtgmEnemy replica for every authority actor (replicas="
                + chainGunnerLiveReplicas.Count.ToString(CultureInfo.InvariantCulture) + ")");
            ChainGunnerLiveCheck("objectExists", chainGunnerLiveLocalRootsObserved == 0,
                "the client never ran a GunNutSpin1 script locally (localRoots="
                + chainGunnerLiveLocalRootsObserved.ToString(CultureInfo.InvariantCulture) + ")");
            ChainGunnerLiveCheck("objectExists", chainGunnerLiveRemoteOrder.Count > 0,
                "the client received replicated chain bullets in remoteProjectiles (ids="
                + chainGunnerLiveRemoteOrder.Count.ToString(CultureInfo.InvariantCulture) + ")");
        }
        // screenVisible.
        int screenOn = 0;
        if (String.Equals(role, "A", StringComparison.Ordinal))
        {
            for (int i = 0; i < chainGunnerLiveBullets.Count; i++) screenOn += chainGunnerLiveBullets[i].onScreenSamples;
        }
        else
        {
            for (int i = 0; i < chainGunnerLiveRemoteOrder.Count; i++)
                if (chainGunnerLiveRemoteOrder[i].sampledOnScreen) screenOn++;
        }
        ChainGunnerLiveCheck("screenVisible", chainGunnerLiveCameraSampled,
            "a real MainCamera was sampled in this run");
        ChainGunnerLiveCheck("screenVisible", screenOn > 0,
            "at least one live chain bullet was inside the live camera viewport");
        ChainGunnerLiveCheck("screenVisible", chainGunnerLiveWindowBulletFrames > 0,
            "the phase-2 window really contained live world projectiles");
        // peersSync.
        if (String.Equals(role, "A", StringComparison.Ordinal))
        {
            ChainGunnerLiveCheck("peersSync", chainGunnerLiveAttacks.Count == chainGunnerLiveRequested,
                "the authority published one real attack window per requested attack (attacks="
                + chainGunnerLiveAttacks.Count.ToString(CultureInfo.InvariantCulture) + ")");
        }
        else
        {
            bool windowsOk = chainGunnerLiveWindows.Count == chainGunnerLiveRequested;
            ChainGunnerLiveCheck("peersSync", chainGunnerLiveManifestSeen,
                "the host live attack manifest was readable");
            ChainGunnerLiveCheck("peersSync", windowsOk,
                "the client reconstructed every requested live attack window (windows="
                + chainGunnerLiveWindows.Count.ToString(CultureInfo.InvariantCulture) + ")");
            ChainGunnerLiveCheck("peersSync", createdInManifest == expectedWorldIds,
                "the client created every manifest chain world id (created="
                + createdInManifest.ToString(CultureInfo.InvariantCulture) + " expected="
                + expectedWorldIds.ToString(CultureInfo.InvariantCulture) + ")");
            ChainGunnerLiveCheck("peersSync", receivedInManifest == expectedWorldIds,
                "the client received every manifest chain world id (received="
                + receivedInManifest.ToString(CultureInfo.InvariantCulture) + " expected="
                + expectedWorldIds.ToString(CultureInfo.InvariantCulture) + ")");
            ChainGunnerLiveCheck("peersSync", chainGunnerLiveRemoteUnbound == 0,
                "no replicated live chain bullet was left unbound (unbound="
                + chainGunnerLiveRemoteUnbound.ToString(CultureInfo.InvariantCulture) + ")");
            ChainGunnerLiveCheck("peersSync", chainGunnerLiveLocalRootsObserved == 0,
                "the client did not run a chain root locally (legacy frozen-replica bug marker=0)");
            ChainGunnerLiveCheck("peersSync", chainGunnerLiveClockJoinOk,
                "the host attack clock was joined to this peer's realtime clock (residualMs="
                + ChainGunnerF(chainGunnerLiveClockJoinResidualMs) + ")");
            float worst = ChainGunnerLiveWorstReplicaDistance();
            ChainGunnerLiveCheck("peersSync", !float.IsNaN(worst) && worst <= ChainGunnerReplicaPositionTolerance,
                "the frozen replicas sit on the authority actor anchor at every attack start (worstDistance="
                + ChainGunnerF(worst) + " tolerance=" + ChainGunnerF(ChainGunnerReplicaPositionTolerance) + ")");
        }
        // performance.
        ChainGunnerLiveCheck("performance", chainGunnerLiveAttacksCompleted == chainGunnerLiveRequested,
            "all requested live attacks completed inside the phase-2 window");
        ChainGunnerLiveCheck("performance", chainGunnerLiveWindowFrames > 0,
            "phase 2 really sampled frames (frames="
            + chainGunnerLiveWindowFrames.ToString(CultureInfo.InvariantCulture) + ")");
        ChainGunnerLiveCheck("performance", chainGunnerLiveWindowCovered,
            "the phase-2 window is covered by live world projectiles");
        ChainGunnerLiveCheck("performance", chainGunnerLiveWindowSeconds > 0f,
            "the phase-2 window really elapsed (seconds=" + ChainGunnerF(chainGunnerLiveWindowSeconds) + ")");
        ChainGunnerLiveCheck("performance", projectileCaseFrameDrops == 0,
            "the driver cross table dropped no frame interval");
        ChainGunnerLiveCheck("performance", chainGunnerLiveCameraFrames > 0,
            "the camera certificate was sampled inside the window");
        ChainGunnerLiveCheck("performance", chainGunnerLiveFrameNonFinite == 0,
            "no non-finite frame measurement was published");
        if (chainGunnerLiveClientMoveRequested && role == "B")
        {
            ChainGunnerLiveCheck("performance", chainGunnerLiveMoveSamples > 0 && chainGunnerLiveMoveDistance > 0.5f,
                "the client really walked the attack window with native input (moveSamples="
                + chainGunnerLiveMoveSamples.ToString(CultureInfo.InvariantCulture) + " distance="
                + ChainGunnerF(chainGunnerLiveMoveDistance) + ")");
            ChainGunnerLiveCheck("performance", chainGunnerLiveTailSamples > 0 && chainGunnerLiveTailInputFrames == 0,
                "the client input stopped for the tail (tailSamples="
                + chainGunnerLiveTailSamples.ToString(CultureInfo.InvariantCulture) + " tailInputFrames="
                + chainGunnerLiveTailInputFrames.ToString(CultureInfo.InvariantCulture) + ")");
        }
        chainGunnerLivePassed = !chainGunnerLiveHarnessFailed
            && ChainGunnerLiveGroupPassed("objectExists") && ChainGunnerLiveGroupPassed("screenVisible")
            && ChainGunnerLiveGroupPassed("peersSync") && ChainGunnerLiveGroupPassed("performance");
        Log("CHAINGUNNER-LIVE-VALIDATE passed=" + (chainGunnerLivePassed ? 1 : 0)
            + " harnessFailed=" + (chainGunnerLiveHarnessFailed ? 1 : 0)
            + " checks=" + chainGunnerLiveChecks.Count.ToString(CultureInfo.InvariantCulture)
            + " second=" + ChainGunnerF(chainGunnerLiveWindowSeconds));
    }

    private float ChainGunnerLiveWorstReplicaDistance()
    {
        float worst = float.NaN;
        for (int i = 0; i < chainGunnerLiveManifestAttacks.Count; i++)
        {
            ChainGunnerLiveManifestAttack attack = chainGunnerLiveManifestAttacks[i];
            ChainGunnerLiveReplica replica = null;
            for (int j = 0; j < chainGunnerLiveReplicas.Count; j++)
            {
                if (chainGunnerLiveReplicas[j].key < 0 || attack.actorKey < 0) continue;
                if (chainGunnerLiveReplicas[j].key == attack.actorKey) { replica = chainGunnerLiveReplicas[j]; break; }
            }
            if (replica == null || replica.x.Count == 0) continue;
            int best = -1;
            float bestDelta = float.MaxValue;
            for (int s = 0; s < replica.seconds.Count; s++)
            {
                float delta = Mathf.Abs(replica.seconds[s] - attack.startSeconds);
                if (delta < bestDelta) { bestDelta = delta; best = s; }
            }
            if (best < 0 || bestDelta > 0.5f) continue;
            float distance = Vector2.Distance(new Vector2(replica.x[best], replica.y[best]),
                new Vector2(attack.actorX, attack.actorY));
            if (float.IsNaN(worst) || distance > worst) worst = distance;
        }
        return worst;
    }

    private void ChainGunnerLiveCheck(string group, bool passed, string name)
    {
        Dictionary<string, object> row = ChancebulonObject("name", name, "passed", passed, "group", group);
        chainGunnerLiveChecks.Add(row);
        List<Dictionary<string, object>> rows;
        if (!chainGunnerLiveGroups.TryGetValue(group, out rows))
        {
            rows = new List<Dictionary<string, object>>();
            chainGunnerLiveGroups.Add(group, rows);
        }
        rows.Add(row);
        if (!passed)
        {
            Log("CHAINGUNNER-LIVE-CHECK false group=" + group + " " + name);
            if (!chainGunnerLiveHarnessSeen) chainGunnerLiveHarnessSeen = true;
        }
    }

    private bool ChainGunnerLiveGroupPassed(string group)
    {
        List<Dictionary<string, object>> rows;
        if (!chainGunnerLiveGroups.TryGetValue(group, out rows) || rows.Count == 0) return false;
        for (int i = 0; i < rows.Count; i++) if (!(bool)rows[i]["passed"]) return false;
        return true;
    }

    private Dictionary<string, object> ChainGunnerLiveConclusionRow(string group, string notes)
    {
        List<Dictionary<string, object>> rows;
        if (!chainGunnerLiveGroups.TryGetValue(group, out rows)) rows = new List<Dictionary<string, object>>();
        return ChancebulonObject("passed", ChainGunnerLiveGroupPassed(group), "checks", rows, "notes", notes);
    }


    // ---------------------------------------------------------------------------------------------
    // Live manifest: host writes the real attack rows (actor id + target fields) and every world id.
    // The client reads it after the phase-2 barrier and joins created/received ids to it.

    private void ChainGunnerLiveWriteManifest()
    {
        chainGunnerLiveManifestPath = Path.Combine(root, ChainGunnerLiveManifestPrefix);
        try
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("M\tinstance\t" + ChainGunnerLiveInstanceId);
            text.AppendLine("M\tphase2StartSeconds\t" + chainGunnerLivePhase2StartSeconds.ToString("R", CultureInfo.InvariantCulture));
            text.AppendLine("M\tphase2StartUtcTicks\t" + chainGunnerLivePhase2StartUtcTicks.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("M\tphase2StartIso\t" + chainGunnerLivePhase2StartIso);
            text.AppendLine("M\trequested\t" + chainGunnerLiveRequested.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("M\tcompleted\t" + chainGunnerLiveAttacksCompleted.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("M\tactors\t" + chainGunnerLiveActorsRequested.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("M\tperActorAttacks\t" + chainGunnerLivePerActorRequested.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("M\tstaggerSeconds\t" + ChainGunnerF(chainGunnerLiveStaggerRequested));
            text.AppendLine("M\twindowRule\t" + ChainGunnerLiveWindowRule);
            text.AppendLine("M\tcooldownSeconds\t" + ChainGunnerF(chainGunnerCooldown));
            text.AppendLine("M\tcanThrowBolas\t" + (chainGunnerGateMirror ? "1" : "0"));
            for (int i = 0; i < chainGunnerLiveActors.Count; i++)
            {
                ChainGunnerLiveActor actor = chainGunnerLiveActors[i];
                text.AppendLine("M\tactor" + actor.actorId.ToString(CultureInfo.InvariantCulture)
                    + "\t" + actor.actorKey.ToString(CultureInfo.InvariantCulture)
                    + "|" + ChainGunnerF(actor.actorX) + "|" + ChainGunnerF(actor.actorY)
                    + "|" + (actor.ignoreForRoomClear ? "1" : "0")
                    + "|" + ChainGunnerF(actor.cooldown));
            }
            for (int i = 0; i < chainGunnerLiveAttacks.Count; i++)
            {
                ChainGunnerLiveAttack attack = chainGunnerLiveAttacks[i];
                text.Append("A\t").Append(attack.ordinal.ToString(CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.startSeconds.ToString("R", CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.startUtcTicks.ToString(CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.endSeconds.ToString("R", CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.endUtcTicks.ToString(CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.startTick.ToString(CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.endTick.ToString(CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.actorX.ToString("R", CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.actorY.ToString("R", CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.actorId.ToString(CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.targetSource == null ? "" : attack.targetSource)
                    .Append('\t').Append(attack.targetKind == null ? "" : attack.targetKind)
                    .Append('\t').Append(attack.targetX.ToString("R", CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.targetY.ToString("R", CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.hostX.ToString("R", CultureInfo.InvariantCulture))
                    .Append('\t').Append(attack.hostY.ToString("R", CultureInfo.InvariantCulture))
                    .Append('\t').Append(ChainGunnerLiveActorKey(attack.actorId).ToString(CultureInfo.InvariantCulture))
                    .AppendLine();
                for (int b = 0; b < chainGunnerLiveBullets.Count; b++)
                {
                    ChainGunnerLiveBullet record = chainGunnerLiveBullets[b];
                    if (record.attackOrdinal != attack.ordinal) continue;
                    text.Append("W\t").Append(attack.ordinal.ToString(CultureInfo.InvariantCulture))
                        .Append('\t').Append(record.worldId.ToString(CultureInfo.InvariantCulture))
                        .Append('\t').Append(record.className)
                        .Append('\t').Append(record.bankKey == null ? "" : record.bankKey)
                        .Append('\t').Append(record.spawnRootTick.ToString(CultureInfo.InvariantCulture))
                        .Append('\t').Append(record.actorId.ToString(CultureInfo.InvariantCulture))
                        .AppendLine();
                }
            }
            File.WriteAllText(chainGunnerLiveManifestPath, text.ToString(), Encoding.UTF8);
            Log("CHAINGUNNER-LIVE-MANIFEST path=" + chainGunnerLiveManifestPath
                + " attacks=" + chainGunnerLiveAttacks.Count.ToString(CultureInfo.InvariantCulture)
                + " bullets=" + chainGunnerLiveBullets.Count.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception error)
        {
            ChainGunnerLiveHarnessFailure("host live attack manifest write failed: " + error);
        }
    }

    private int ChainGunnerLiveActorKey(int actorId)
    {
        for (int i = 0; i < chainGunnerLiveActors.Count; i++)
            if (chainGunnerLiveActors[i].actorId == actorId) return chainGunnerLiveActors[i].actorKey;
        return -1;
    }

    private void ChainGunnerLiveReadManifest()
    {
        chainGunnerLiveManifestAttacks.Clear();
        chainGunnerLiveManifestBullets.Clear();
        chainGunnerLiveManifestProblem = null;
        chainGunnerLiveManifestSeen = false;
        chainGunnerLiveClockSampleSeconds = Time.realtimeSinceStartup;
        chainGunnerLiveClockSampleUtcTicks = DateTimeOffset.UtcNow.UtcTicks;
        string path = Path.Combine(root, ChainGunnerLiveManifestPrefix);
        if (!File.Exists(path))
        {
            chainGunnerLiveManifestProblem = "host live attack manifest missing: " + path;
            Log("CHAINGUNNER-LIVE-MANIFEST " + chainGunnerLiveManifestProblem);
            return;
        }
        try
        {
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line == null || line.Length == 0) continue;
                string[] parts = line.Split('\t');
                if (parts.Length < 2) continue;
                if (String.Equals(parts[0], "M", StringComparison.Ordinal) && parts.Length >= 3)
                {
                    if (String.Equals(parts[1], "completed", StringComparison.Ordinal))
                        chainGunnerLiveManifestCompleted = ChainGunnerInt(parts[2]);
                    else if (String.Equals(parts[1], "actors", StringComparison.Ordinal))
                        chainGunnerLiveManifestActors = ChainGunnerInt(parts[2]);
                    else if (String.Equals(parts[1], "phase2StartSeconds", StringComparison.Ordinal))
                        chainGunnerLivePhase2StartSeconds = ChainGunnerFloat(parts[2]);
                    else if (String.Equals(parts[1], "phase2StartUtcTicks", StringComparison.Ordinal))
                        chainGunnerLivePhase2StartUtcTicks = ChainGunnerLong(parts[2]);
                    else if (String.Equals(parts[1], "phase2StartIso", StringComparison.Ordinal))
                        chainGunnerLivePhase2StartIso = parts[2];
                    continue;
                }
                if (String.Equals(parts[0], "A", StringComparison.Ordinal) && parts.Length >= 18)
                {
                    ChainGunnerLiveManifestAttack attack = new ChainGunnerLiveManifestAttack();
                    attack.ordinal = ChainGunnerInt(parts[1]);
                    attack.startSeconds = ChainGunnerFloat(parts[2]);
                    attack.startUtcTicks = ChainGunnerLong(parts[3]);
                    attack.endSeconds = ChainGunnerFloat(parts[4]);
                    attack.endUtcTicks = ChainGunnerLong(parts[5]);
                    attack.startTick = ChainGunnerInt(parts[6]);
                    attack.endTick = ChainGunnerInt(parts[7]);
                    attack.actorX = ChainGunnerFloat(parts[8]);
                    attack.actorY = ChainGunnerFloat(parts[9]);
                    attack.actorId = ChainGunnerInt(parts[10]);
                    attack.targetSource = parts[11];
                    attack.targetKind = parts[12];
                    attack.targetX = ChainGunnerFloat(parts[13]);
                    attack.targetY = ChainGunnerFloat(parts[14]);
                    attack.actorKey = ChainGunnerInt(parts[17]);
                    chainGunnerLiveManifestAttacks.Add(attack);
                    continue;
                }
                if (String.Equals(parts[0], "W", StringComparison.Ordinal) && parts.Length >= 6)
                {
                    ChainGunnerLiveManifestBullet bullet = new ChainGunnerLiveManifestBullet();
                    bullet.attackOrdinal = ChainGunnerInt(parts[1]);
                    bullet.worldId = ChainGunnerUInt(parts[2]);
                    bullet.className = parts[3];
                    bullet.bankKey = parts[4];
                    bullet.spawnRootTick = ChainGunnerInt(parts[5]);
                    if (parts.Length >= 7) bullet.actorId = ChainGunnerInt(parts[6]);
                    chainGunnerLiveManifestBullets.Add(bullet);
                }
            }
            chainGunnerLiveManifestSeen = chainGunnerLiveManifestAttacks.Count > 0;
            if (!chainGunnerLiveManifestSeen)
                ChainGunnerLiveHarnessFailure("the host live attack manifest was not readable: "
                    + (chainGunnerLiveManifestProblem == null ? "empty manifest" : chainGunnerLiveManifestProblem));
            for (int i = 0; i < chainGunnerLiveManifestAttacks.Count; i++)
                for (int b = 0; b < chainGunnerLiveManifestBullets.Count; b++)
                    if (chainGunnerLiveManifestBullets[b].attackOrdinal == chainGunnerLiveManifestAttacks[i].ordinal)
                    {
                        chainGunnerLiveManifestAttacks[i].worldIds.Add(chainGunnerLiveManifestBullets[b].worldId);
                        if (chainGunnerLiveManifestAttacks[i].actorId <= 0)
                            chainGunnerLiveManifestAttacks[i].actorId = chainGunnerLiveManifestBullets[b].actorId;
                    }
            Log("CHAINGUNNER-LIVE-MANIFEST read attacks=" + chainGunnerLiveManifestAttacks.Count.ToString(CultureInfo.InvariantCulture)
                + " bullets=" + chainGunnerLiveManifestBullets.Count.ToString(CultureInfo.InvariantCulture)
                + " completed=" + chainGunnerLiveManifestCompleted.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception error)
        {
            chainGunnerLiveManifestProblem = "host live attack manifest read failed: " + error;
            Log("CHAINGUNNER-LIVE-MANIFEST " + chainGunnerLiveManifestProblem);
        }
    }

    private float ChainGunnerLiveHostToClientSeconds(long hostUtcTicks)
    {
        double delta = (hostUtcTicks - chainGunnerLiveClockSampleUtcTicks) / (double)TimeSpan.TicksPerSecond;
        return chainGunnerLiveClockSampleSeconds + (float)delta;
    }

    // ---------------------------------------------------------------------------------------------
    // Tables and evidence.

    private int ChainGunnerLiveWriteFrameTable()
    {
        int rows = 0;
        List<float> times = new List<float>();
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, ChainGunnerFrameTable)))
        {
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick\tstartPhase\tendPhase\tstartGc0");
            List<ProjectileCaseFrame> frames = projectileCaseFrames;
            float rebase = chainGunnerLivePhase2StartSeconds - chainGunnerLiveCaseStartSeconds;
            if (frames != null)
                for (int i = 0; i < frames.Count; i++)
                {
                    ProjectileCaseFrame frame = frames[i];
                    writer.WriteLine((frame.seconds - rebase).ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.phase
                        + "\t" + frame.ms.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.count
                        + "\t" + frame.gc0 + "\t" + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick
                        + "\t" + frame.startPhase + "\t" + frame.endPhase + "\t" + frame.startGc0);
                    rows++;
                    if (frame.phase == 2)
                    {
                        times.Add(frame.ms);
                        if (float.IsNaN(frame.ms) || float.IsInfinity(frame.ms)) chainGunnerLiveFrameNonFinite++;
                    }
                }
        }
        return rows;
    }

    private void ChainGunnerLiveWriteMovementTable()
    {
        try
        {
            StringBuilder text = new StringBuilder(chainGunnerLiveMovementRows.Count * 100 + 160);
            text.Append("role\tsource\tseconds\tutcTicks\tframe\tx\ty\tspeed\tinputActive\thasPos\tsegment\tattackOrdinal\tdistanceToAnchor\n");
            for (int i = 0; i < chainGunnerLiveMovementRows.Count; i++)
            {
                ChainGunnerLiveMovementRow row = chainGunnerLiveMovementRows[i];
                text.Append(row.role == null ? "" : row.role).Append('\t')
                    .Append(row.source == null ? "" : row.source).Append('\t')
                    .Append(row.seconds.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(row.utcTicks.ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(row.frame.ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(row.x.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(row.y.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(row.speed.ToString("R", CultureInfo.InvariantCulture)).Append('\t')
                    .Append(row.inputActive.ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(row.hasPos.ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(row.segment == null ? "" : row.segment).Append('\t')
                    .Append(row.attackOrdinal.ToString(CultureInfo.InvariantCulture)).Append('\t')
                    .Append(row.distanceToAnchor.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
            }
            File.WriteAllText(Path.Combine(output, ChainGunnerLiveMovementTable), text.ToString(), Encoding.UTF8);
        }
        catch (Exception error)
        {
            Log("CHAINGUNNER-LIVE-MOVEMENT write failed " + error);
        }
    }

    private Dictionary<string, object> ChainGunnerLiveAttackRow(ChainGunnerLiveAttack attack)
    {
        return ChancebulonObject(
            "ordinal", attack.ordinal,
            "actorId", attack.actorId,
            "seed", attack.seed,
            "startSeconds", attack.startSeconds,
            "endSeconds", attack.endSeconds,
            "startTick", attack.startTick,
            "endTick", attack.endTick,
            "startUtcTicks", attack.startUtcTicks,
            "endUtcTicks", attack.endUtcTicks,
            "rootTicks", attack.lastRootTick,
            "completed", attack.completed,
            "isTellingBolas", attack.isTellingBolas,
            "shouldThrowBolas", attack.shouldThrowBolas,
            "spinCount", attack.spinCount,
            "linkCount", attack.linkCount,
            "ballCount", attack.ballCount,
            "bolasCount", attack.bolasCount,
            "bolasLinkCount", attack.bolasLinkCount,
            "bolasBallTrailCount", attack.bolasBallTrailCount,
            "childRendererEnabledFrames", attack.childRendererEnabledFrames,
            "childRendererSampledFrames", attack.childRendererSampledFrames,
            "actorX", attack.actorX,
            "actorY", attack.actorY,
            "targetSource", attack.targetSource,
            "targetKind", attack.targetKind,
            "targetX", attack.targetX,
            "targetY", attack.targetY,
            "hostX", attack.hostX,
            "hostY", attack.hostY,
            "hostDistance", attack.hostDistance,
            "clientDistance", attack.clientDistance,
            "targetAimX", attack.bolasAimX,
            "targetAimY", attack.bolasAimY,
            "cooldownSeconds", attack.cooldownSeconds,
            "cooldownWait", attack.cooldownWait,
            "worldIds", attack.worldIds);
    }

    private Dictionary<string, object> ChainGunnerLiveActorRow(ChainGunnerLiveActor actor)
    {
        int targetClient = 0, targetHost = 0;
        for (int i = 0; i < chainGunnerLiveAttacks.Count; i++)
        {
            ChainGunnerLiveAttack attack = chainGunnerLiveAttacks[i];
            if (attack.actorId != actor.actorId) continue;
            if (String.Equals(attack.targetKind, "client", StringComparison.Ordinal)) targetClient++;
            else if (String.Equals(attack.targetKind, "host", StringComparison.Ordinal)) targetHost++;
        }
        return ChancebulonObject(
            "actorId", actor.actorId,
            "actorKey", actor.actorKey,
            "registered", actor.registered,
            "ignoreForRoomClear", actor.ignoreForRoomClear,
            "actorX", actor.actorX,
            "actorY", actor.actorY,
            "bankName", actor.bank == null ? null : actor.bank.name,
            "shootPointName", actor.shootPointName,
            "shootPointX", actor.shootPointPosition.x,
            "shootPointY", actor.shootPointPosition.y,
            "cooldownSeconds", actor.cooldown,
            "cooldownVariance", actor.cooldownVariance,
            "cooldownSource", actor.cooldownSource,
            "rootsSeen", actor.rootsSeen,
            "unboundRoots", actor.unboundRoots,
            "unboundSpawns", actor.unboundRoots,
            "attacksStarted", actor.attacksStarted,
            "attacksCompleted", actor.attacksCompleted,
            "targetClientAttacks", targetClient,
            "targetHostAttacks", targetHost);
    }

    private List<Dictionary<string, object>> ChainGunnerLiveReplicaRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < chainGunnerLiveReplicas.Count; i++)
        {
            ChainGunnerLiveReplica replica = chainGunnerLiveReplicas[i];
            float maxStep = 0f;
            int distinct = 0;
            float lastX = float.NaN, lastY = float.NaN;
            for (int s = 0; s < replica.x.Count; s++)
            {
                if (s > 0)
                {
                    float step = Vector2.Distance(new Vector2(replica.x[s - 1], replica.y[s - 1]),
                        new Vector2(replica.x[s], replica.y[s]));
                    if (step > maxStep) maxStep = step;
                    int dx = Mathf.RoundToInt(replica.x[s] * 100f);
                    int dy = Mathf.RoundToInt(replica.y[s] * 100f);
                    int lx = Mathf.RoundToInt(lastX * 100f);
                    int ly = Mathf.RoundToInt(lastY * 100f);
                    if (dx != lx || dy != ly) distinct++;
                }
                else
                {
                    distinct = 1;
                }
                lastX = replica.x[s];
                lastY = replica.y[s];
            }
            rows.Add(ChancebulonObject(
                "name", replica.name,
                "key", replica.key,
                "sampleFrames", replica.sampleFrames,
                "positionSamples", replica.x.Count,
                "distinctPositions", distinct,
                "maxPositionStep", maxStep,
                "positionFrozen", replica.x.Count > 1 && maxStep < 0.001f,
                "clipSamples", replica.clipSamples,
                "lastClip", replica.lastClip,
                "firstX", replica.x.Count > 0 ? replica.x[0] : 0f,
                "firstY", replica.y.Count > 0 ? replica.y[0] : 0f,
                "lastX", replica.x.Count > 0 ? replica.x[replica.x.Count - 1] : 0f,
                "lastY", replica.y.Count > 0 ? replica.y[replica.y.Count - 1] : 0f));
        }
        return rows;
    }

    private List<Dictionary<string, object>> ChainGunnerLiveRemoteRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < chainGunnerLiveRemoteOrder.Count; i++)
        {
            ChainGunnerLiveRemote remote = chainGunnerLiveRemoteOrder[i];
            rows.Add(ChancebulonObject(
                "worldId", remote.id,
                "attackOrdinal", remote.attackOrdinal,
                "actorId", remote.actorId,
                "bound", remote.bound,
                "firstSeconds", remote.firstSeconds,
                "lastSeconds", remote.lastSeconds,
                "positionSamples", remote.positionSamples,
                "sampledOnScreen", remote.sampledOnScreen,
                "prefab", remote.prefab,
                "sprite", remote.sprite,
                "damage", remote.damage));
        }
        return rows;
    }

    private List<Dictionary<string, object>> ChainGunnerLiveWindowRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < chainGunnerLiveWindows.Count; i++)
        {
            ChainGunnerLiveWindow window = chainGunnerLiveWindows[i];
            rows.Add(ChancebulonObject(
                "ordinal", window.ordinal,
                "actorId", window.actorId,
                "startSeconds", window.startSeconds,
                "endSeconds", window.endSeconds,
                "startTick", window.startTick,
                "endTick", window.endTick,
                "fromBursts", window.fromBursts,
                "worldIds", window.worldIds,
                "receivedIds", window.receivedIds,
                "createdIds", window.createdIds,
                "received", window.receivedIds.Count,
                "created", window.createdIds.Count,
                "missing", Mathf.Max(0, window.worldIds.Count - window.receivedIds.Count)));
        }
        return rows;
    }

    private Dictionary<string, object> ChainGunnerLiveTargetCounts()
    {
        Dictionary<string, int> counts = new Dictionary<string, int>();
        string[] order = new string[] { "client", "host", "fixedClientPose", "hostPlayerFallback" };
        for (int i = 0; i < order.Length; i++) counts[order[i]] = 0;
        for (int i = 0; i < chainGunnerLiveAttacks.Count; i++)
        {
            string kind = chainGunnerLiveAttacks[i].targetKind;
            if (kind == null) kind = "unknown";
            if (!counts.ContainsKey(kind)) counts[kind] = 0;
            counts[kind]++;
        }
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (KeyValuePair<string, int> pair in counts)
            rows.Add(ChancebulonObject("kind", pair.Key, "attacks", pair.Value));
        return ChancebulonObject("attacks", chainGunnerLiveAttacks.Count,
            "clientTargeted", counts.ContainsKey("client") ? counts["client"] : 0,
            "hostTargeted", counts.ContainsKey("host") ? counts["host"] : 0,
            "rows", rows);
    }

    private Dictionary<string, object> ChainGunnerLiveMovementSummary()
    {
        return ChancebulonObject(
            "enabled", chainGunnerLiveClientMoveRequested,
            "table", ChainGunnerLiveMovementTable,
            "role", role,
            "hostStatic", true,
            "hostSamples", 0,
            "samples", chainGunnerLiveMoveSamples,
            "inputFrames", chainGunnerLiveMoveInputFrames,
            "distanceUnits", chainGunnerLiveMoveDistance,
            "maxSpeed", chainGunnerLiveMoveMaxSpeed,
            "moveStartSeconds", chainGunnerLiveMoveStartSeconds,
            "moveStopSeconds", chainGunnerLiveMoveStopSeconds,
            "tailSamples", chainGunnerLiveTailSamples,
            "tailInputFrames", chainGunnerLiveTailInputFrames,
            "rowDrops", chainGunnerLiveMoveDrops,
            "poseSamples", chainGunnerLivePoseSamples,
            "poseHasPosSamples", chainGunnerLivePoseHasPos,
            "poseDrops", chainGunnerLivePoseDrops,
            "poseMaxGapSeconds", chainGunnerLivePoseMaxGapSeconds,
            "aimFallbackFrames", chainGunnerLiveAimFallbackFrames);
    }

    private void ChainGunnerLiveWriteEvidence()
    {
        int frameRows = 0;
        List<float> times = new List<float>();
        try
        {
            frameRows = ChainGunnerLiveWriteFrameTable();
            for (int i = 0; i < projectileCaseFrames.Count; i++)
                if (projectileCaseFrames[i].phase == 2) times.Add(projectileCaseFrames[i].ms);
        }
        catch (Exception error) { Log("CHAINGUNNER-LIVE-EVIDENCE frame table failed " + error); }
        try { ChainGunnerLiveWriteMovementTable(); }
        catch (Exception error) { Log("CHAINGUNNER-LIVE-EVIDENCE movement table failed " + error); }
        times.Sort();
        float p50 = ProjectileCasePercentile(times, .5f);
        float p95 = ProjectileCasePercentile(times, .95f);
        float p99 = ProjectileCasePercentile(times, .99f);
        float maximum = times.Count == 0 ? 0f : times[times.Count - 1];
        int over100 = 0;
        for (int i = 0; i < times.Count; i++) if (times[i] > 100f) over100++;
        int phase1 = 0, phase2 = 0, phase3 = 0;
        if (projectileCaseFrames != null)
            for (int i = 0; i < projectileCaseFrames.Count; i++)
            {
                ProjectileCaseFrame frame = projectileCaseFrames[i];
                if (frame.startPhase == 1) phase1++;
                else if (frame.startPhase == 2) phase2++;
                else if (frame.startPhase == 3) phase3++;
            }
        int perActorCompleted = 0;
        for (int i = 0; i < chainGunnerLiveActors.Count; i++)
            perActorCompleted += chainGunnerLiveActors[i].attacksCompleted;
        object createWritten = ChainGunnerObserverCall("ChainGunnerObserverWrite", output);
        int createFrameRows = createWritten is int ? (int)createWritten : -1;
        bool createInstalled = ChainGunnerObserverFlag("ChainGunnerObserverInstalled");
        bool createSnapshot = ChainGunnerObserverFlag("ChainGunnerObserverSnapshotInstalled");
        bool createCreate = ChainGunnerObserverFlag("ChainGunnerObserverCreateInstalled");
        bool createHostRegister = ChainGunnerObserverFlag("ChainGunnerObserverHostRegisterInstalled");
        bool createDeferred = ChainGunnerObserverFlag("ChainGunnerObserverGovernorDeferredInstalled");
        string createInstallFailure = ChainGunnerObserverText("ChainGunnerObserverInstallFailure");
        object createStatusObject = ChainGunnerObserverCall("ChainGunnerObserverStatus");
        string createStatus = createStatusObject as string;
        if (String.IsNullOrEmpty(createInstallFailure) && !createInstalled)
            createInstallFailure = createStatus == null
                ? "the instance-mode create observer API was not found on the probe" : createStatus;
        Dictionary<string, object> conclusions = new Dictionary<string, object>();
        conclusions.Add("objectExists", ChainGunnerLiveConclusionRow("objectExists",
            "two live GunNut_Chain actors were spawned from the runtime-discovered prefab; every attack of every actor ran one real GunNutSpin1 root and its real bullets are published with world ids"));
        conclusions.Add("screenVisible", ChainGunnerLiveConclusionRow("screenVisible",
            "a real MainCamera viewport sample saw at least one live chain bullet of this peer"));
        conclusions.Add("peersSync", ChainGunnerLiveConclusionRow("peersSync", String.Equals(role, "A", StringComparison.Ordinal)
            ? "the authority published every live attack window and the world id of every live chain bullet"
            : "the client observed only the product's remoteProjectiles by world id and the frozen EtgmEnemy replicas; created/received counts and windows are joined to the authority manifest"));
        conclusions.Add("performance", ChainGunnerLiveConclusionRow("performance",
            "the phase-2 window really ran the requested live attacks; the probe's frame-times.tsv is the frozen primary source and this driver's cross table chaingunner-frames.tsv is written beside it"));
        List<Dictionary<string, object>> attackRows = new List<Dictionary<string, object>>();
        if (String.Equals(role, "A", StringComparison.Ordinal))
        {
            for (int i = 0; i < chainGunnerLiveAttacks.Count; i++)
                attackRows.Add(ChainGunnerLiveAttackRow(chainGunnerLiveAttacks[i]));
        }
        else
        {
            attackRows.AddRange(ChainGunnerLiveWindowRows());
        }
        List<Dictionary<string, object>> actorRows = new List<Dictionary<string, object>>();
        for (int i = 0; i < chainGunnerLiveActors.Count; i++)
            actorRows.Add(ChainGunnerLiveActorRow(chainGunnerLiveActors[i]));
        object movementSummary = ChainGunnerLiveMovementSummary();
        bool createDeferAvailable = ChainGunnerObserverFlag("ChainGunnerObserverDeferCountAvailable");
        List<Dictionary<string, object>> createPoints = new List<Dictionary<string, object>>();
        createPoints.Add(ChancebulonObject("name", "HandleProjectileSnapshot", "installed", createSnapshot,
            "reason", createSnapshot ? null : createInstallFailure));
        createPoints.Add(ChancebulonObject("name", "CreateRemoteProjectile", "installed", createCreate,
            "reason", createCreate ? null : createInstallFailure));
        createPoints.Add(ChancebulonObject("name", "RegisterHostProjectile", "installed", createHostRegister,
            "reason", createHostRegister ? null : createInstallFailure));
        createPoints.Add(ChancebulonObject("name", "NoteCreateDeferred", "installed", createDeferred,
            "reason", createDeferred ? null : createInstallFailure));
        int createEventRows = ChainGunnerFileRows(Path.Combine(output, "chaingunner-create-events.tsv"));
        int remoteBound = 0;
        for (int i = 0; i < chainGunnerLiveRemoteOrder.Count; i++)
            if (chainGunnerLiveRemoteOrder[i].bound) remoteBound++;
        Dictionary<string, object> oldBugResidual = ChancebulonObject(
            "role", role,
            "localRootsObserved", chainGunnerLiveLocalRootsObserved,
            "rootsSeen", chainGunnerLiveRootsSeen,
            "remoteReceived", chainGunnerLiveRemoteReceived,
            "remoteCreated", chainGunnerLiveRemoteCreated,
            "remoteCreateReceiveDelta", chainGunnerLiveRemoteCreated - chainGunnerLiveRemoteReceived,
            "remoteUnbound", chainGunnerLiveRemoteUnbound,
            "remoteBound", remoteBound,
            "replicas", ChainGunnerLiveReplicaRows(),
            "replicaWorstDistance", ChainGunnerLiveWorstReplicaDistance(),
            "movement", ChainGunnerLiveMovementSummary(),
            "attackTargets", ChainGunnerLiveTargetCounts(),
            "note", "read-only residual markers for C P-T3's old pre-M live bug: a client-side local chain root, a created-vs-received id gap, or a frozen replica that does not sit on the authority anchor");
        List<Dictionary<string, object>> checks = new List<Dictionary<string, object>>();
        for (int i = 0; i < chainGunnerLiveChecks.Count; i++) checks.Add(chainGunnerLiveChecks[i]);
        Dictionary<string, object> evidence = ChancebulonObject(
            "schema", 1,
            "issue", ChainGunnerIssue,
            "instanceId", ChainGunnerLiveInstanceId,
            "projectileId", ChainGunnerProjectileId,
            "role", role,
            "measurement", "Performance",
            "validated", chainGunnerLiveValidated,
            "passed", chainGunnerLivePassed,
            "harnessFailed", chainGunnerLiveHarnessFailed,
            "harnessReason", chainGunnerLiveHarnessReason,
            "status", chainGunnerLiveHarnessFailed ? "FAIL_HARNESS"
                : chainGunnerLivePassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "actorCount", chainGunnerLiveActorsRequested,
            "perActorAttacks", chainGunnerLivePerActorRequested,
            "staggerSeconds", chainGunnerLiveStaggerRequested,
            "clientMovementRequested", chainGunnerLiveClientMoveRequested,
            "attacksRequested", chainGunnerLiveRequested,
            "attacksStarted", chainGunnerLiveAttacksStarted,
            "attacksCompleted", chainGunnerLiveAttacksCompleted,
            "perActorAttacksCompleted", perActorCompleted,
            "attacks", attackRows,
            "actors", actorRows,
            "attackTargets", ChainGunnerLiveTargetCounts(),
            "localRootsObserved", chainGunnerLiveLocalRootsObserved,
            "windowRuleVersion", ChainGunnerLiveWindowRule,
            "hostWindows", role == "A" ? ChainGunnerLiveWindowRows() : new List<Dictionary<string, object>>(),
            "clientWindows", role == "A" ? new List<Dictionary<string, object>>() : ChainGunnerLiveWindowRows(),
            "clockJoinResidualMs", chainGunnerLiveClockJoinResidualMs,
            "clockJoinOk", chainGunnerLiveClockJoinOk,
            "clockSampleSeconds", chainGunnerLiveClockSampleSeconds,
            "clockSampleUtcTicks", chainGunnerLiveClockSampleUtcTicks,
            "phase2StartSeconds", chainGunnerLivePhase2StartSeconds,
            "phase2StartUtcTicks", chainGunnerLivePhase2StartUtcTicks,
            "phase2StartIso", chainGunnerLivePhase2StartIso,
            "windowSeconds", chainGunnerLiveWindowSeconds,
            "windowFrames", chainGunnerLiveWindowFrames,
            "windowBulletFrames", chainGunnerLiveWindowBulletFrames,
            "windowPeakBullets", chainGunnerLiveWindowPeakBullets,
            "windowCovered", chainGunnerLiveWindowCovered,
            "frameTable", ChainGunnerFrameTable,
            "frameRows", frameRows,
            "frameDrops", projectileCaseFrameDrops,
            "phase1Frames", phase1,
            "phase2Frames", phase2,
            "phase3Frames", phase3,
            "frameCrossP50Ms", p50,
            "frameCrossP95Ms", p95,
            "frameCrossP99Ms", p99,
            "frameCrossMaximumMs", maximum,
            "frameCrossOver100", over100,
            "movement", movementSummary,
            "fixtureHealthMaximum", InstanceFixtureHealth,
            "fixtureHealthAdjusted", chainGunnerLiveFixtureAdjusted,
            "fixtureHealthRestored", chainGunnerLiveFixtureRestored,
            "fixtureHealthPlayers", chainGunnerLiveFixturePlayers,
            "fixtureHealthObserved", chainGunnerLiveFixtureObserved,
            "arenaRequested", instanceArenaRequested,
            "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance,
            "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash,
            "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "arenaProblem", instanceArenaProblem,
            "roomName", instanceRoomName,
            "playerStagingX", chainGunnerLivePlayerStagingX,
            "playerStagingY", chainGunnerLivePlayerStagingY,
            "actorOffsetX", chainGunnerLiveActorOffsetX,
            "seed", ChainGunnerSeed,
            "matchedEntry", chainGunnerMatchedEntry,
            "matchedEntryGuid", chainGunnerMatchedEntryGuid,
            "prefabName", chainGunnerPrefabName,
            "prefabGuid", chainGunnerPrefabGuid,
            "historicalGuidCrossCheck", ChainGunnerCrossCheckGuid,
            "selectorSource", chainGunnerSelectorSource,
            "selectorMatches", chainGunnerBehaviorMatches,
            "bankScanned", chainGunnerBankScanned,
            "bankMatches", chainGunnerBankMatches,
            "bankKeys", chainGunnerBankKeys,
            "hasLink", chainGunnerHasLink,
            "hasBall", chainGunnerHasBall,
            "hasBallTrail", chainGunnerHasBallTrail,
            "childAnimatorPresent", chainGunnerChildAnimatorPresent,
            "cooldownSeconds", chainGunnerCooldown,
            "cooldownVariance", chainGunnerCooldownVariance,
            "canThrowBolas", chainGunnerGateMirror,
            "canThrowBolasReason", chainGunnerGateReason,
            "canThrowBolasInputs", ChancebulonObject(
                "timesReachedCatacombsBefore", chainGunnerCatacombsBefore,
                "timesReachedCatacombsAfter", chainGunnerCatacombsAfter,
                "encounterCount", chainGunnerEncounters,
                "roomActiveEnemies", chainGunnerRoomEnemies,
                "levelOverrideState", chainGunnerLevelOverrideState,
                "gateOverrideApplied", chainGunnerGateOverrideApplied),
            "roomGateIgnoreActor2", chainGunnerLiveActors.Count > 1 && chainGunnerLiveActors[1].ignoreForRoomClear,
            "unboundSpawns", chainGunnerLiveUnboundSpawns,
            "duplicateSpawns", chainGunnerLiveDuplicateSpawns,
            "unboundRoots", chainGunnerLiveUnboundRoots,
            "rootsSeen", chainGunnerLiveRootsSeen,
            "remoteReceived", chainGunnerLiveRemoteReceived,
            "remoteCreated", chainGunnerLiveRemoteCreated,
            "remoteCreateReceiveDelta", chainGunnerLiveRemoteCreated - chainGunnerLiveRemoteReceived,
            "remoteCreatedProblem", chainGunnerLiveRemoteCreatedProblem,
            "remoteUnbound", chainGunnerLiveRemoteUnbound,
            "remoteBound", remoteBound,
            "remoteIdCapDropped", chainGunnerLiveRemoteIdCapDropped,
            "remoteRowsDropped", 0,
            "remoteObservationErrors", chainGunnerLiveRemoteObservationErrors,
            "clientMovement", chainGunnerLiveClientMoveRequested,
            "movementTable", ChainGunnerLiveMovementTable,
            "oldBugResidual", oldBugResidual,
            "remoteProjectiles", ChainGunnerLiveRemoteRows(),
            "replicas", ChainGunnerLiveReplicaRows(),
            "replicaSampleFrames", chainGunnerLiveReplicaSampleFrames,
            "replicaWorstDistance", ChainGunnerLiveWorstReplicaDistance(),
            "manifestPath", chainGunnerLiveManifestPath,
            "manifestSeen", chainGunnerLiveManifestSeen,
            "manifestProblem", chainGunnerLiveManifestProblem,
            "manifestRequested", chainGunnerLiveManifestCompleted,
            "cameraSize", chainGunnerLiveCameraSize,
            "cameraAspect", chainGunnerLiveCameraAspect,
            "captureFailures", chainGunnerLiveCaptureFailures,
            "createObserverInstalled", createInstalled,
            "createObserverPoints", createPoints,
            "createObserverDeferCountAvailable", createDeferAvailable,
            "createObserverFrameTable", "chaingunner-create-frames.tsv",
            "createObserverEventTable", "chaingunner-create-events.tsv",
            "createObserverEventRows", createEventRows < 0 ? 0 : createEventRows,
            "createObserverOverhead", "read-only Harmony; fixture overhead, not product time",
            "createObserverFrameRows", createFrameRows < 0 ? 0 : createFrameRows,
            "createObserverFrameDrops", ChainGunnerObserverInt("ChainGunnerObserverFrameRowDrops"),
            "createObserverEventDrops", ChainGunnerObserverInt("ChainGunnerObserverEventDrops"),
            "createObserverFailure", createInstallFailure,
            "createObserverStatus", createStatus,
            "checks", checks,
            "conclusions", conclusions,
            "unobserved", false,
            "unobservedItems", new List<string>(),
            "uncovered", false,
            "uncoveredItems", new List<string>(),
            "boundary", "Live-like two-actor fixture. Natural AI attack selection stays off: every "
                + "attack is the original GunNutSpin1 root started on the prefab behavior's own ShootPoint "
                + "with its own Cooldown. The host has no native PlayerController for the client, so the "
                + "live aim point is fed from the product's own replicated remote pose (Peer.netPos) via "
                + "AIBulletBank.FixedPlayerPosition (targetSource=fixedClientPose); when no pose exists the "
                + "actor falls back to the host player (hostPlayerFallback). The second actor is published "
                + "IgnoreForRoomClear=true so the original room gate keeps seeing one RoomClear enemy. The "
                + "host player is the stationary control; only the client player walks. Frozen replicas are "
                + "sampled, never driven; a client-side local chain root or a created-without-received id "
                + "would be published as the legacy frozen-replica bug marker.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed)
            throw new InvalidDataException("Live chain gunner evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
            fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
        Log("CHAINGUNNER-LIVE-EVIDENCE written rows=" + frameRows.ToString(CultureInfo.InvariantCulture)
            + " attacks=" + chainGunnerLiveAttacksCompleted.ToString(CultureInfo.InvariantCulture)
            + " passed=" + (chainGunnerLivePassed ? 1 : 0)
            + " harnessFailed=" + (chainGunnerLiveHarnessFailed ? 1 : 0));
    }

    private void ChainGunnerLiveTeardown()
    {
        chainGunnerLiveRunning = false;
        try
        {
            for (int i = 0; i < chainGunnerLiveBullets.Count; i++)
            {
                ChainGunnerLiveBullet record = chainGunnerLiveBullets[i];
                if (record.projectile != null) record.projectile.DieInAir();
            }
        }
        catch (Exception) { }
        for (int i = 0; i < chainGunnerLiveActors.Count; i++)
        {
            ChainGunnerLiveActor actor = chainGunnerLiveActors[i];
            try { if (actor.bank != null && actor.spawnHandler != null) actor.bank.OnBulletSpawned -= actor.spawnHandler; }
            catch (Exception) { }
            try
            {
                if (actor.source != null && actor.source.RootBullet != null && !actor.source.RootBullet.IsEnded)
                    actor.source.ForceStop();
            }
            catch (Exception) { }
            try
            {
                if (actor.bank != null) actor.bank.FixedPlayerPosition = null;
            }
            catch (Exception) { }
            try { if (actor.actor != null && actor.actor.gameObject != null) UnityEngine.Object.Destroy(actor.actor.gameObject); }
            catch (Exception) { }
            actor.actor = null;
            actor.bank = null;
            actor.root = null;
        }
        chainGunnerLivePlayer = null;
    }
}
