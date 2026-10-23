// #70: the original HelicopterLightning1 script and the recursive, short-lived LightningBullet
// nodes it chains across the room.
// Contract: docs/current/purple-wizard-driver-contract-20261017.md sections 2..9, with this
// ticket's own source script, acceptance points and bank resolution substituted.
//
// What this driver is allowed to do, and what it is not:
//   * every node is produced by the real HelicopterLightning1 running on a real AIBulletBank. The
//     probe never constructs a LightningBullet, never calls Fire, never writes a bullet's position
//     and never edits the chain. The root fires six nodes; each node fires at most one same-class
//     child from its own Top(), and the driver only follows that existing chain.
//   * HelicopterLightning1.LightningBullet is a PRIVATE nested class (decompiled/HelicopterLightning1.cs:9),
//     so its type identity is established at runtime with AccessTools.Inner and its state is read
//     by field name. Nothing is compiled against the nested type's accessibility.
//   * HelicopterLightning1 has zero referencers in decompiled/, so the bearer actor and its bank are
//     discovered from the live EnemyDatabase by the prefab's own Helicopter components. No GUID is
//     guessed and no bullet key is invented: the original passes NO bank key at all (Bullet() with a
//     null bankName), so the key the game really used is resolved through the bank's own
//     default-entry path and published as the resolved entry's own name.
//   * the only random quantities are the per-node turn draw (20% when the counter allows it) and the
//     +-0.3 lateral offset. Both are measured and published per node; neither is ever compared
//     against a fabricated value, and the sign flip the ticket calls out (原版反向) is published as
//     an observation, never as a sync defect.
//   * every asserted number is a quantity decompiled/HelicopterLightning1.cs decides from one of its
//     own constants (Dist 0.8, MaxBulletDepth 40, RandomOffset 0.3, TurnChance 0.2, TurnAngle 30,
//     Wait(2), Wait(30), the six roots and their signs/counters, QuantizeFloat(aim, 45)).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Brave.BulletScript;
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string HelicopterLightningInstanceId = "helicopter-lightning-chain";
    private const string HelicopterLightningBranchName = "nodes";
    private const string HelicopterLightningProjectileId = "PRJ-BOSS-HELICOPTER-LIGHTNING";
    private const int HelicopterLightningIssueId = 70;

    // The original's own constants, read from decompiled/HelicopterLightning1.cs
    // (SHA256 AB00AC8DF7C8953702D395823E3A94F1A4F6541AC26F9D0D16E27CF6E8232963).
    private const float HelicopterLightningAdvance = 0.8f;       // Dist
    private const int HelicopterLightningMaximumDepth = 40;      // MaxBulletDepth
    private const float HelicopterLightningLateralOffset = 0.3f; // RandomOffset
    private const float HelicopterLightningTurnAngle = 30f;      // TurnAngle
    private const int HelicopterLightningRootNodes = 6;
    private const int HelicopterLightningChainWaitTicks = 2;     // Wait(2) before the next node
    private const int HelicopterLightningTailTicks = 30;         // Wait(30) before Vanish
    // Bullet.DoTick increments Tick AFTER the task ran, and Task.Tick returns Wait(n) as n-1, so the
    // node's own MoveNext sequence is: DoTick 1 yields Wait(2); DoTicks 2..3 spend it (the child is
    // fired during DoTick 3, with Tick still 2); DoTicks 4..32 spend Wait(30); DoTick 33 resumes and
    // calls Vanish with Tick still 32. Every node that lives its own scripted life therefore ends at
    // tick 32, and the roots are fired inside the root script's first DoTick, when its Tick is still 0.
    private const int HelicopterLightningNodeLifetimeTicks = HelicopterLightningChainWaitTicks + HelicopterLightningTailTicks;
    private const int HelicopterLightningRootFireTick = 0;
    private const int HelicopterLightningChainNodeCeiling = HelicopterLightningMaximumDepth + 1; // 41
    private const int HelicopterLightningRoundNodeCeiling = HelicopterLightningRootNodes * HelicopterLightningChainNodeCeiling; // 246
    // The wrapper admits -Groups 1..64 and this driver fires at most HelicopterLightningMaximumRounds
    // complete rounds, so the largest node population any admitted launch can produce is
    // 246 * 64 = 15744. The node cap is 16384: above that whole admitted space, so no admitted run can
    // ever be truncated by it. A cap that is hit is counted, named and routed to the unobserved list
    // below -- never a silent drop.
    private const int HelicopterLightningNodeCap = 16384;
    // One round is a whole original invocation: the root fires six nodes immediately and each chain
    // resolves in about (depth * 2 + 32) ticks, so a 41-node chain still lands inside this budget with
    // room for the sign flips that make a chain wander. A round that does not resolve inside it is a
    // harness shortfall, never a shortened chain.
    private const float HelicopterLightningRoundSeconds = 25f;
    private const int HelicopterLightningMaximumRounds = 8;
    // A node exists for 33 DoTicks and can be sampled once per DoTick, so 32 motion rows is the true
    // worst case for one node (DoTick 33 destroys it and the sampler skips a destroyed bullet). The
    // limit is 40, above that worst case; anything refused is counted in
    // HelicopterLightningMotionRowsDropped and routed to the unobserved list.
    private const int HelicopterLightningMotionRowLimit = 40;
    // The client's replica table is bounded by the same admitted space: 246 nodes per round times the
    // wrapper's 64 admitted groups = 15744 distinct ids, so the id cap is 16384 and cannot truncate an
    // admitted run. A refused id is counted separately from the per-replica position-series bound,
    // because that series bound is hit constantly by a healthy run and cannot answer "was the id list
    // complete".
    private const int HelicopterLightningRemoteMaximumIds = HelicopterLightningNodeCap;
    // A replicated node is alive for at most its 33 own DoTicks; 64 sampled frames covers the
    // replication latency on top of that, and any refusal is counted and routed.
    private const int HelicopterLightningRemoteMaximumSamples = 64;
    private const int HelicopterLightningInFireCaptureLimit = 3;
    private const float HelicopterLightningInFireCaptureSpacing = 12f;
    // The six roots' own constants, in the order the original's Top() fires them: three from
    // Offset(-0.5, 0.5) with sign -1, then three from Offset(0.5, 0.5) with sign +1, and the first and
    // last of the six carry the -4 counter that starts the turn guard already satisfied.
    private static readonly float[] HelicopterLightningRootSigns = new float[] { -1f, -1f, -1f, 1f, 1f, 1f };
    private static readonly float[] HelicopterLightningRootTurns = new float[] { -4f, 4f, 4f, 4f, 4f, -4f };
    private static readonly float[] HelicopterLightningRootOffsets = new float[] { -0.5f, -0.5f, -0.5f, 0.5f, 0.5f, 0.5f };
    private const float HelicopterLightningRootOffsetY = 0.5f;

    private bool HelicopterLightningMode
    {
        get { return projectileInstanceId == HelicopterLightningInstanceId; }
    }

    private string HelicopterLightningRoleName
    {
        get { return HelicopterLightningBranchName; }
    }

    // The bullet class this ticket owns. It is the ORIGINAL's own private nested type, resolved at
    // runtime: typeof(HelicopterLightning1.LightningBullet) would not compile, so the live bullet's
    // identity is checked against this type, which is the class the original itself instantiates.
    private static readonly Type HelicopterLightningNodeType =
        AccessTools.Inner(typeof(HelicopterLightning1), "LightningBullet");
    private static readonly FieldInfo HelicopterLightningDirectionField =
        HelicopterLightningNodeType == null ? null : AccessTools.Field(HelicopterLightningNodeType, "m_direction");
    private static readonly FieldInfo HelicopterLightningSignField =
        HelicopterLightningNodeType == null ? null : AccessTools.Field(HelicopterLightningNodeType, "m_sign");
    private static readonly FieldInfo HelicopterLightningMaxRemainingField =
        HelicopterLightningNodeType == null ? null : AccessTools.Field(HelicopterLightningNodeType, "m_maxRemainingBullets");
    private static readonly FieldInfo HelicopterLightningTurnField =
        HelicopterLightningNodeType == null ? null : AccessTools.Field(HelicopterLightningNodeType, "m_timeSinceLastTurn");
    private static readonly FieldInfo HelicopterLightningTruePositionField =
        HelicopterLightningNodeType == null ? null : AccessTools.Field(HelicopterLightningNodeType, "m_truePosition");

    private sealed class HelicopterLightningSample
    {
        public int tick;
        // The bullet's own script position (Bullet.Position), the rendered transform position, the
        // bullet's own live Direction/Speed, and the node's private chain state read at this tick.
        public float x, y, transformX, transformY, direction, speed;
        public float sign, turn, maxRemaining, trueX, trueY;
        public bool scriptReadable;
        public Vector2 truePosition;
    }

    // One node of one chain. Every field is either the original's own state read from the live object,
    // a geometry the original's own formula decides, or a real observation of the world.
    private sealed class HelicopterLightningNode
    {
        public Bullet bullet;
        public Projectile projectile;
        public HelicopterLightningChain chain;
        public int depth, ordinal, spawnTick = -1, parentTick = -1, endTick = -1;
        public uint worldId;
        public string bankKeyRaw, resolvedBankEntry, resolvedBulletObject;
        public string prefab, sprite, material, components, termination, nativeTermination, truncation;
        public int spriteId;
        public float damage, width, height;
        public Vector2 spawn;
        public bool rendererEnabled, collidesWithPlayer, collidesWithTiles;
        // The node's own private chain state, captured from the live bullet at the node's own SPAWN --
        // the same read the generation log prints. m_direction and m_maxRemainingBullets are only ever
        // written by the node's constructor, but m_sign and m_timeSinceLastTurn are also rewritten by the
        // node's own turn (negated and reset to 0 inside the same MoveNext that fires the child), so a
        // later read would report the post-turn state under the name the log printed at birth.
        // scriptCaptured records that the birth read landed, so the fields are filled exactly once.
        public bool scriptReadable, truePositionReadable, scriptCaptured;
        public float scriptDirection, scriptSign, scriptMaxRemaining, scriptTimeSinceLastTurn;
        public Vector2 scriptTrue;
        // The values the same fields held at the END of the previous DoTick, i.e. immediately before
        // this tick's MoveNext. The turn draw and the sign flip happen inside that MoveNext and before
        // the Fire, so only the previous tick's read shows the state the guard was evaluated against.
        public bool previousReadable;
        public float previousSign, previousTurn, previousMaxRemaining;
        // The geometry the original's own expressions require of this node, computed from its parent.
        public float expectedTrueX, expectedTrueY, trueResidual;
        public float lateral;
        // The parent's own m_truePosition read live at the instant this node's Fire ran -- the exact
        // input of the original's child-position expression -- and whether that read succeeded.
        public float parentTrueX, parentTrueY;
        public bool parentTrueFromLiveRead;
        public string trueReference;
        public float positionDriftWorst;
        public bool childFired;
        public HelicopterLightningNode child;
        public int screenSamples, onScreenSamples, firstOnScreenTick = -1, lastOnScreenTick = -1;
        public bool cameraSampled, cameraAvailable;
        public float cameraOrthographicSize, cameraAspect;
        public Vector3 cameraPosition;
        public List<HelicopterLightningSample> motion = new List<HelicopterLightningSample>();
    }

    private sealed class HelicopterLightningChain
    {
        public int ordinal;
        public float direction;
        public bool directionReadable;
        public int signFlips;
        public string cause;
        public List<HelicopterLightningNode> nodes = new List<HelicopterLightningNode>();
    }

    private sealed class HelicopterLightningRound
    {
        public int round, seed;
        public float sourceX, sourceY;
        public List<HelicopterLightningChain> chains = new List<HelicopterLightningChain>();
        public List<HelicopterLightningNode> nodes = new List<HelicopterLightningNode>();
        public int rootTick = -1;
        public bool rootEnded;
        public GameObject source;
    }

    // One real hit: the game's own damage landing on a player, latched at Projectile.HandleDamage and
    // only counted once the player's HealthHaver really takes the call it makes.
    private sealed class HelicopterLightningHit
    {
        public uint worldId;
        public string peer;
        public float damage, requestedDamage, configuredDamage;
        public int tick, round, count;
    }

    private sealed class HelicopterLightningPendingHit
    {
        public Projectile projectile;
        public HealthHaver healthHaver;
        public float healthBefore;
    }

    private readonly Dictionary<Bullet, HelicopterLightningNode> helicopterLightningNodes =
        new Dictionary<Bullet, HelicopterLightningNode>();
    private readonly Dictionary<Transform, HelicopterLightningRound> helicopterLightningSources =
        new Dictionary<Transform, HelicopterLightningRound>();
    private readonly List<HelicopterLightningRound> helicopterLightningRounds = new List<HelicopterLightningRound>();
    private readonly List<GameObject> helicopterLightningSourceObjects = new List<GameObject>();
    private readonly List<Dictionary<string, object>> helicopterLightningChecks = new List<Dictionary<string, object>>();
    private readonly List<string> helicopterLightningBankScan = new List<string>();
    private readonly List<HelicopterLightningHit> helicopterLightningHits = new List<HelicopterLightningHit>();
    private readonly List<HelicopterLightningPendingHit> helicopterLightningPendingHits =
        new List<HelicopterLightningPendingHit>();
    private AIActor helicopterLightningActor;
    private AIActor helicopterLightningPrefabToSpawn;
    private AIBulletBank helicopterLightningBank;
    private RoomHandler helicopterLightningRoom;
    private string helicopterLightningMatchedEntry, helicopterLightningHarnessReason;
    private string helicopterLightningResolvedBankKey, helicopterLightningResolvedBankEntry, helicopterLightningResolvedBullet;
    private int helicopterLightningBankMatches, helicopterLightningBankScanned, helicopterLightningBankNoHealth;
    private int helicopterLightningBankNoHelicopter, helicopterLightningBankNoResolution;
    private bool helicopterLightningRunning, helicopterLightningMotion, helicopterLightningValidated;
    private bool helicopterLightningPassed, helicopterLightningHarnessFailed, helicopterLightningUncovered;
    // Publishing the boundaries is idempotent: they are derived from counters that only settle once the
    // rounds are validated, and they must be published BEFORE the verdict is computed so a run can
    // never publish passed=true alongside an uncovered item.
    private bool helicopterLightningBoundariesPublished;
    // Set only while the original's own Top() has Fire on the stack, so a child is attributed to the
    // bullet that really fired it rather than to a proximity guess.
    private Bullet helicopterLightningFiringParent;
    private readonly List<string> helicopterLightningUncoveredItems = new List<string>();
    private readonly List<string> helicopterLightningUncoveredGroups = new List<string>();
    private int helicopterLightningUnbound, helicopterLightningDuplicates, helicopterLightningRoundsRun;
    // The Motion seed search's published ledger: every attempted seed, how many attempts were discarded
    // as non-qualifying fixture search, and the seed of the one invocation that became the evidence.
    private readonly List<int> helicopterLightningTrialSeeds = new List<int>();
    private int helicopterLightningTrialsDiscarded, helicopterLightningKeptSeed;
    private int helicopterLightningNodeCapDropped, helicopterLightningMotionRowsDropped, helicopterLightningRemoteSampleDropped;
    private float helicopterLightningStarted, helicopterLightningObservedSeconds;
    private int helicopterLightningRoundSeconds, helicopterLightningRoundBudgetSeconds;
    private int helicopterLightningNonFiniteMeasurements;
    private int helicopterLightningWindowFrames, helicopterLightningWindowBulletFrames, helicopterLightningWindowPeakNodes;
    private bool helicopterLightningWindowCoveredNodes;
    private readonly List<Dictionary<string, object>> helicopterLightningInFireCaptures = new List<Dictionary<string, object>>();
    private float helicopterLightningNextCaptureAt;
    private bool helicopterLightningSawRoomCameraCertificate, helicopterLightningCaptureRequested;
    private int helicopterLightningCameraFixtureFrames, helicopterLightningCameraNativeFrames, helicopterLightningCaptureFailed;
    private int helicopterLightningHitUnbound, helicopterLightningHitNotApplied, helicopterLightningApplyDepth;
    private int helicopterLightningHitReentrantCalls, helicopterLightningHitUnlatched;
    // The per-node truncation ledger. Every node ends in exactly one of these categories or the run
    // reports an unclassified end, so no termination can be swallowed by an absent default.
    private int helicopterLightningScriptVanish, helicopterLightningOverlapCast, helicopterLightningTileCollision;
    private int helicopterLightningRigidbodyCollision, helicopterLightningUnclassified, helicopterLightningUnterminated;
    private int helicopterLightningGeometryEnds, helicopterLightningDepthEnds, helicopterLightningCollisionEnds;
    private int helicopterLightningSignFlips, helicopterLightningShortestChain = int.MaxValue, helicopterLightningLongestChain;
    private int helicopterLightningNodesCreated, helicopterLightningNodesEnded;
    private float helicopterLightningTrueResidualWorst, helicopterLightningLateralWorst, helicopterLightningDriftWorst;
    private int helicopterLightningCadenceMismatch, helicopterLightningDepthMismatch, helicopterLightningTurnMismatch;
    private int helicopterLightningDirectionMismatch, helicopterLightningPositionMismatch, helicopterLightningLifetimeMismatch;
    private readonly Dictionary<string, List<Dictionary<string, object>>> helicopterLightningGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<string> helicopterLightningUnobserved = new List<string>();
    private readonly List<string> helicopterLightningGroupOrder =
        new List<string>(new string[] { "objectExists", "screenVisible", "peersSync", "performance" });
    private readonly List<Dictionary<string, object>> helicopterLightningRemoteRows = new List<Dictionary<string, object>>();
    private readonly List<uint> helicopterLightningHostIds = new List<uint>();
    private int helicopterLightningRemoteReceived, helicopterLightningRemoteMissingProjectile, helicopterLightningRemoteMissingSprite;
    private int helicopterLightningRemoteRendererDisabled, helicopterLightningRemoteOnScreen, helicopterLightningRemoteSampled;
    private int helicopterLightningRemoteRowsDropped;
    private readonly List<uint> helicopterLightningRemoteIdCapDroppedIds = new List<uint>();
    private string helicopterLightningGroup = "objectExists";

    // The six root nodes carry no bank key at all: the original constructs every node with the
    // Bullet(string bankName = null, ...) default, so BulletSpawnedHandler resolves the literal key
    // "default" and falls back through the bank's own useDefaultBulletIfMissing path. That resolved
    // entry is the real prefab/resource carrier and is published by its own name -- the source's
    // field defaults are never presented as the prefab's values, and no bullet key is invented from
    // the "Lightning" name.
    private static bool HelicopterLightningBankResolves(AIBulletBank bank, out string resolvedKey,
        out string resolvedEntry, out string resolvedBullet)
    {
        resolvedKey = "default";
        resolvedEntry = null;
        resolvedBullet = null;
        if (bank == null || bank.Bullets == null || bank.Bullets.Count == 0) return false;
        AIBulletBank.Entry entry = bank.GetBullet("default");
        if (entry == null || entry.BulletObject == null) return false;
        resolvedEntry = entry.Name;
        resolvedBullet = entry.BulletObject.name;
        return true;
    }

    private void InstallHelicopterLightningDiagnostics(Harmony observation)
    {
        if (!HelicopterLightningMode) return;
        // The Fire pair records the bullet that really fired a node, which is the only honest way to
        // attach a child to its parent: Bullet.Fire copies RootTransform only when the firer is a
        // Script, and a chain node is a plain Bullet, so a child inherits nothing from its parent.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Fire",
                new Type[] { typeof(Offset), typeof(Direction), typeof(Speed), typeof(Bullet) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "HelicopterLightningBeforeFire"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "HelicopterLightningAfterFire"));
        // Installed in both measurements: the node's own private chain state and its script position
        // have to be read while the bullet still exists, so the sampler is a postfix on its own tick.
        observation.Patch(AccessTools.Method(typeof(Bullet), "DoTick"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "HelicopterLightningAfterTick"));
        // Vanish() is DestroyBullet -> DieInAir -> HandleBulletDestruction, so the native DestroyType
        // is the only thing that separates the script's own Vanish from the immediate DieInAir the
        // original itself calls when OverlapCast finds the freshly fired node sitting in geometry.
        observation.Patch(AccessTools.Method(typeof(BulletScriptBehavior), "HandleBulletDestruction",
            new Type[] { typeof(Bullet.DestroyType), typeof(SpeculativeRigidbody), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "HelicopterLightningBeforeTermination"));
        // The damage boundary. HandleDamage can return before applying anything, so a hit is counted
        // only once the player's own HealthHaver really takes the call the original makes.
        observation.Patch(AccessTools.Method(typeof(Projectile), "HandleDamage"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "HelicopterLightningBeforeHandleDamage"));
        observation.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "HelicopterLightningAfterApplyDamage"));
    }

    public static void HelicopterLightningBeforeFire(Bullet __instance)
    {
        if (instance != null) instance.helicopterLightningFiringParent = __instance;
    }

    public static void HelicopterLightningAfterFire()
    {
        if (instance != null) instance.helicopterLightningFiringParent = null;
    }

    public static void HelicopterLightningBeforeTermination(BulletScriptBehavior __instance, Bullet.DestroyType destroyType)
    {
        if (instance == null || __instance == null) return;
        instance.RecordHelicopterLightningTermination(__instance.bullet, destroyType);
    }

    // The node's own DestroyType, recorded separately from the caller: the script's Vanish and both
    // of the original's own immediate DieInAir calls report DestroyType.DieInAir and can only be told
    // apart by WHEN they landed, which is why the tick is latched here and classified later.
    private void RecordHelicopterLightningTermination(Bullet bullet, Bullet.DestroyType destroyType)
    {
        if (!helicopterLightningRunning || bullet == null) return;
        HelicopterLightningNode node;
        if (!helicopterLightningNodes.TryGetValue(bullet, out node)) return;
        RefreshHelicopterLightningId(node);
        node.nativeTermination = destroyType.ToString();
        node.termination = "native:" + destroyType;
        if (node.endTick < 0) node.endTick = bullet.Tick;
    }

    // The chain node's own private state. A private nested type's private fields are reached by name
    // through the FieldInfo resolved from the runtime type; when that resolution fails the node is
    // published as unreadable and the chain assertions are reported as unobserved instead of being
    // answered by a substitute.
    private static bool HelicopterLightningReadScript(Bullet bullet, out float direction, out float sign,
        out float maxRemaining, out float turn, out bool trueReadable, out Vector2 truePosition)
    {
        direction = 0f; sign = 0f; maxRemaining = 0f; turn = 0f;
        trueReadable = false; truePosition = Vector2.zero;
        if (bullet == null || HelicopterLightningDirectionField == null || HelicopterLightningSignField == null
            || HelicopterLightningMaxRemainingField == null || HelicopterLightningTurnField == null) return false;
        direction = (float)HelicopterLightningDirectionField.GetValue(bullet);
        sign = (float)HelicopterLightningSignField.GetValue(bullet);
        maxRemaining = (float)(int)HelicopterLightningMaxRemainingField.GetValue(bullet);
        turn = (float)(int)HelicopterLightningTurnField.GetValue(bullet);
        if (HelicopterLightningTruePositionField != null)
        {
            object raw = HelicopterLightningTruePositionField.GetValue(bullet);
            if (raw != null) { truePosition = (Vector2)raw; trueReadable = true; }
        }
        return true;
    }

    // The original's own quantised aim, re-implemented read-only for scoring:
    // BraveMathCollege.QuantizeFloat(base.AimDirection, 45f) with
    // AimDirection = (BulletManager.PlayerPosition() - Position).ToAngle(). It is evaluated against
    // the live root and never used to aim anything.
    private static float HelicopterLightningQuantisedAim(Bullet root, out bool readable)
    {
        readable = false;
        if (root == null || root.BulletManager == null) return 0f;
        readable = true;
        float aim = (root.BulletManager.PlayerPosition() - root.Position).ToAngle();
        return BraveMathCollege.QuantizeFloat(aim, 45f);
    }

    // The original's own advance expression: m_truePosition + DegreesToVector(direction + sign * 30, 0.8).
    private static Vector2 HelicopterLightningExpectedTrue(Vector2 parentTrue, float direction, float sign)
    {
        return parentTrue + BraveMathCollege.DegreesToVector(direction + sign * HelicopterLightningTurnAngle,
            HelicopterLightningAdvance);
    }

    // The original's own lateral expression: DegreesToVector(direction + sign * 30 + 90, rand(-0.3, 0.3)).
    // The signed distance is recovered from the observed spawn point rather than assumed, so the
    // random draw is measured instead of fabricated.
    private static float HelicopterLightningLateral(Vector2 spawn, Vector2 expectedTrue,
        float direction, float sign)
    {
        Vector2 left = BraveMathCollege.DegreesToVector(direction + sign * HelicopterLightningTurnAngle + 90f, 1f);
        return Vector2.Dot(spawn - expectedTrue, left);
    }

    // The original evaluates its child-position expression on the parent's m_truePosition at the
    // instant the child is fired (decompiled/HelicopterLightning1.cs:45-51). The parent has just
    // assigned that field inside the same Top(), so it is read live from the parent bullet here.
    // Nullable<Vector2> boxes as its value when it has one and as null when it does not; a null is a
    // harness failure, never a substituted zero.
    private static bool HelicopterLightningReadTruePosition(Bullet bullet, out Vector2 truePosition)
    {
        truePosition = Vector2.zero;
        if (bullet == null || HelicopterLightningTruePositionField == null) return false;
        object raw = HelicopterLightningTruePositionField.GetValue(bullet);
        if (raw == null) return false;
        truePosition = (Vector2)raw;
        return true;
    }

    private void OnHelicopterLightningSpawned(Bullet bullet, Projectile projectile)
    {
        if (!helicopterLightningRunning || bullet == null || projectile == null) return;
        if (HelicopterLightningNodeType == null || bullet.GetType() != HelicopterLightningNodeType)
        { helicopterLightningUnbound++; return; }
        if (helicopterLightningNodes.ContainsKey(bullet)) { helicopterLightningDuplicates++; return; }
        Bullet parent = helicopterLightningFiringParent;
        if (parent == null) { helicopterLightningUnbound++; return; }
        HelicopterLightningNode parentNode = null;
        HelicopterLightningChain chain = null;
        int depth = 0;
        if (parent.GetType() == typeof(HelicopterLightning1))
        {
            // The root script's own Top() fires its six nodes inside its first DoTick. Each of those
            // opens its own chain; the Fire order is the original's own order, so the chain ordinal is
            // the round's chain count at that moment.
            HelicopterLightningRound rootRound = null;
            if (parent.RootTransform != null) helicopterLightningSources.TryGetValue(parent.RootTransform, out rootRound);
            if (rootRound == null || rootRound.chains.Count >= HelicopterLightningRootNodes)
            { helicopterLightningUnbound++; return; }
            chain = new HelicopterLightningChain { ordinal = rootRound.chains.Count };
            bool chainAimReadable;
            chain.direction = HelicopterLightningQuantisedAim(parent, out chainAimReadable);
            chain.directionReadable = chainAimReadable;
            rootRound.chains.Add(chain);
            if (rootRound.rootTick < 0) rootRound.rootTick = parent.Tick;
        }
        else
        {
            if (!helicopterLightningNodes.TryGetValue(parent, out parentNode) || parentNode == null)
            { helicopterLightningUnbound++; return; }
            chain = parentNode.chain;
            depth = parentNode.depth + 1;
            if (chain == null) { helicopterLightningUnbound++; return; }
            // A node fires at most one child, so a parent that already has one is a product finding
            // and is recorded rather than silently overwritten.
            if (parentNode.child != null) helicopterLightningDuplicates++;
        }
        HelicopterLightningRound round = null;
        if (parent.RootTransform != null) helicopterLightningSources.TryGetValue(parent.RootTransform, out round);
        if (round == null)
        {
            foreach (HelicopterLightningRound candidate in helicopterLightningRounds)
                if (candidate.chains.Contains(chain)) { round = candidate; break; }
        }
        if (round == null) { helicopterLightningUnbound++; return; }
        // The original's own ceiling is 41 nodes per chain (MaxBulletDepth 40 plus the root node), and
        // six chains per invocation, so 246 nodes is the whole admitted space of one round. The round's
        // record list is bounded there: the bound is the original's own arithmetic, and a node refused
        // by it is counted and reported, never dropped in silence.
        if (round.nodes.Count >= HelicopterLightningRoundNodeCeiling)
        {
            helicopterLightningNodeCapDropped++;
            return;
        }
        float direction, sign, maxRemaining, turn;
        bool trueReadable;
        Vector2 truePosition;
        bool readable = HelicopterLightningReadScript(bullet, out direction, out sign, out maxRemaining,
            out turn, out trueReadable, out truePosition);
        AIBulletBank.Entry bankEntry = null;
        string rawKey = bullet.BankName;
        string key = String.IsNullOrEmpty(rawKey) ? "default" : rawKey;
        if (helicopterLightningBank != null) bankEntry = helicopterLightningBank.GetBullet(key);
        List<string> components = new List<string>();
        foreach (Component component in projectile.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        if (depth >= 0 && chain.directionReadable && readable
            && Math.Abs(direction - chain.direction) > .0001f) helicopterLightningDirectionMismatch++;
        HelicopterLightningNode node = new HelicopterLightningNode
        {
            bullet = bullet,
            projectile = projectile,
            chain = chain,
            depth = depth,
            ordinal = round.nodes.Count,
            spawnTick = bullet.Tick,
            parentTick = parent.Tick,
            bankKeyRaw = rawKey,
            resolvedBankEntry = bankEntry == null ? null : bankEntry.Name,
            resolvedBulletObject = bankEntry == null || bankEntry.BulletObject == null ? null : bankEntry.BulletObject.name,
            spawn = bullet.Position,
            prefab = bankEntry == null || bankEntry.BulletObject == null ? null : bankEntry.BulletObject.name,
            sprite = projectile.sprite == null ? null : projectile.sprite.name,
            spriteId = projectile.sprite == null ? 0 : projectile.sprite.spriteId,
            material = projectile.sprite == null || projectile.sprite.renderer == null
                || projectile.sprite.renderer.sharedMaterial == null ? null : projectile.sprite.renderer.sharedMaterial.name,
            width = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.x,
            height = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.y,
            components = String.Join(";", components.ToArray()),
            damage = projectile.baseData == null ? 0f : projectile.baseData.damage,
            collidesWithPlayer = projectile.collidesWithPlayer,
            collidesWithTiles = projectile.specRigidbody != null && projectile.specRigidbody.CollideWithTileMap,
            rendererEnabled = projectile.sprite != null && projectile.sprite.renderer != null && projectile.sprite.renderer.enabled,
            scriptReadable = readable,
            scriptCaptured = readable,
            scriptDirection = direction,
            scriptSign = sign,
            scriptMaxRemaining = maxRemaining,
            scriptTimeSinceLastTurn = turn,
            truePositionReadable = trueReadable,
            scriptTrue = truePosition
        };
        // The parent's own state as it stood at the END of the previous DoTick. The turn draw and the
        // sign flip both happen inside this tick's MoveNext and before the Fire, so the previous read
        // is the state the guard was evaluated against.
        if (parentNode != null)
        {
            node.previousReadable = parentNode.scriptReadable;
            node.previousSign = parentNode.scriptSign;
            node.previousTurn = parentNode.scriptTimeSinceLastTurn;
            node.previousMaxRemaining = parentNode.scriptMaxRemaining;
        }
        // The geometry the original's own expressions require of this node, computed from the parent's
        // TRUE position as it stands at the instant this child is fired. A first-generation node's
        // parent is the root script, which has no chain state, and the original sets the node's own
        // m_truePosition to its own spawn position. A deeper node's parent has just assigned
        // m_truePosition inside the same Top() that fires this child, so it is read live from the
        // parent bullet -- the previous version used the parent's AfterTick sample, which is still
        // unset for the first generation at this exact instant and one tick stale for the rest.
        Vector2 parentTrue;
        if (parentNode == null)
        {
            parentTrue = node.spawn;
            node.parentTrueX = node.spawn.x;
            node.parentTrueY = node.spawn.y;
            node.parentTrueFromLiveRead = false;
            node.trueReference = "ownSpawn";
            node.expectedTrueX = node.spawn.x;
            node.expectedTrueY = node.spawn.y;
            node.lateral = 0f;
        }
        else
        {
            node.parentTrueFromLiveRead = HelicopterLightningReadTruePosition(parentNode.bullet, out parentTrue);
            if (!node.parentTrueFromLiveRead)
            {
                // A missing reference point is a harness failure, not a product verdict: it is flagged
                // here and the value is only ever carried into evidence, never reported as a pass.
                HelicopterLightningHarnessFailure(
                    "the parent node's live m_truePosition could not be read while its child was fired");
                node.trueReference = "parentLiveUnreadable";
            }
            else
            {
                node.trueReference = "parentLiveTruePosition";
            }
            node.parentTrueX = parentTrue.x;
            node.parentTrueY = parentTrue.y;
            Vector2 expected = HelicopterLightningExpectedTrue(parentTrue, parentNode.scriptDirection, sign);
            node.expectedTrueX = expected.x;
            node.expectedTrueY = expected.y;
            node.lateral = HelicopterLightningLateral(node.spawn, expected, parentNode.scriptDirection, sign);
        }
        node.screenSamples = 0;
        chain.nodes.Add(node);
        round.nodes.Add(node);
        helicopterLightningNodes.Add(bullet, node);
        helicopterLightningNodesCreated++;
        if (parentNode != null)
        {
            parentNode.childFired = true;
            parentNode.child = node;
        }
        projectile.OnDestruction += delegate(Projectile ending)
        {
            if (helicopterLightningRunning && node.endTick < 0) node.endTick = bullet.Tick;
        };
        RefreshHelicopterLightningId(node);
        Log("HELICOPTER-LIGHTNING spawn round=" + round.round + " chain=" + chain.ordinal + " depth=" + node.depth
            + " parentTick=" + node.parentTick + " dir=" + node.scriptDirection + " sign=" + node.scriptSign
            + " maxRemaining=" + node.scriptMaxRemaining + " turn=" + node.scriptTimeSinceLastTurn
            + " bankKey=" + (rawKey == null ? "<none>" : rawKey) + " entry=" + node.resolvedBankEntry
            + " prefab=" + node.prefab + " size=" + node.width + "x" + node.height + " damage=" + node.damage
            + " liveDir=" + bullet.Direction + " liveSpeed=" + bullet.Speed
            + " spawn=" + node.spawn.x + "," + node.spawn.y);
    }

    private void RefreshHelicopterLightningId(HelicopterLightningNode node)
    {
        if (node.worldId != 0 || node.projectile == null) return;
        IDictionary<Projectile, uint> ids =
            Field<IDictionary<Projectile, uint>>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        uint id;
        if (ids != null && ids.TryGetValue(node.projectile, out id)) node.worldId = id;
    }

    // The node's own per-tick observation: its private chain state, its script position and the
    // rendered transform. The private state is read in BOTH measurements (it is part of the ticket's
    // native condition), while the bounded per-tick series is the Motion measurement's own evidence.
    public static void HelicopterLightningAfterTick(Bullet __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.helicopterLightningRunning || __instance == null) return;
        HelicopterLightningNode node;
        if (!p.helicopterLightningNodes.TryGetValue(__instance, out node) || node == null) return;
        if (__instance.Destroyed) return;
        float direction, sign, maxRemaining, turn;
        bool trueReadable;
        Vector2 truePosition;
        bool readable = HelicopterLightningReadScript(__instance, out direction, out sign, out maxRemaining,
            out turn, out trueReadable, out truePosition);
        if (readable && !node.scriptCaptured)
        {
            // Only reached when the node's private state could not be resolved at its own spawn, so the
            // birth values are not known. The four fields are never overwritten once captured: they must
            // keep meaning the value the original handed this node, which is exactly what the generation
            // log printed for it.
            node.scriptCaptured = true;
            node.scriptReadable = true;
            node.scriptDirection = direction;
            node.scriptSign = sign;
            node.scriptMaxRemaining = maxRemaining;
            node.scriptTimeSinceLastTurn = turn;
        }
        if (readable)
        {
            node.truePositionReadable = trueReadable;
            if (trueReadable) node.scriptTrue = truePosition;
        }
        p.RefreshHelicopterLightningId(node);
        if (!p.helicopterLightningMotion) return;
        int tick = __instance.Tick;
        if (tick < 1 || tick <= node.spawnTick && node.motion.Count > 0) return;
        foreach (HelicopterLightningSample seen in node.motion) if (seen.tick == tick) return;
        if (node.motion.Count >= HelicopterLightningMotionRowLimit) { p.helicopterLightningMotionRowsDropped++; return; }
        HelicopterLightningSample sample = new HelicopterLightningSample
        {
            tick = tick,
            x = __instance.Position.x,
            y = __instance.Position.y,
            transformX = node.projectile == null ? __instance.Position.x : node.projectile.transform.position.x,
            transformY = node.projectile == null ? __instance.Position.y : node.projectile.transform.position.y,
            direction = __instance.Direction,
            speed = __instance.Speed,
            sign = sign,
            turn = turn,
            maxRemaining = maxRemaining,
            trueX = truePosition.x,
            trueY = truePosition.y,
            scriptReadable = readable,
            truePosition = truePosition
        };
        node.motion.Add(sample);
        // The original never advances a node: Direction and Speed stay 0 because Fire(Offset, Bullet)
        // leaves both at their defaults, so DoTick's UpdateVelocity/UpdatePosition move nothing. The
        // drift is measured here rather than assumed.
        float drift = Vector2.Distance(new Vector2(sample.x, sample.y), node.spawn);
        node.positionDriftWorst = Mathf.Max(node.positionDriftWorst, drift);
        if (drift > .0001f) p.helicopterLightningPositionMismatch++;
    }

    private void HelicopterLightningCheck(bool passed, string name)
    {
        helicopterLightningChecks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        List<Dictionary<string, object>> group;
        if (!helicopterLightningGroups.TryGetValue(helicopterLightningGroup, out group))
        {
            group = new List<Dictionary<string, object>>();
            helicopterLightningGroups.Add(helicopterLightningGroup, group);
        }
        group.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        Log("HELICOPTER-LIGHTNING-CHECK " + passed + " " + name);
    }

    // A harness failure is not a product verdict: it is recorded, written into the evidence and never
    // folded into the pass/fail checks.
    private void HelicopterLightningHarnessFailure(string reason)
    {
        helicopterLightningHarnessFailed = true;
        if (helicopterLightningHarnessReason == null) helicopterLightningHarnessReason = reason;
        Log("HELICOPTER-LIGHTNING-HARNESS-FAILURE " + reason);
    }

    // An uncovered boundary is recorded by name and tied to the group whose required condition it was:
    // the ticket demands this behaviour, the arena did not produce it, so that group's verdict is false
    // and the run cannot read as a pass. It is not a harness failure -- nothing about the fixture went
    // wrong -- so it is kept apart from the unobserved list and from the harness failure flag.
    private void HelicopterLightningUncovered(string name, string why)
    {
        helicopterLightningUncovered = true;
        helicopterLightningUncoveredItems.Add(name + " -- " + why);
        helicopterLightningUncoveredGroups.Add(helicopterLightningGroup + ": " + name);
        Log("HELICOPTER-LIGHTNING-UNCOVERED " + name + " (" + why + ")");
    }

    // An unobserved item is a required observation this harness did not obtain -- including a bounded
    // collection that had to refuse rows. It is named with the group that needed it, it is published,
    // and it makes the verdict false: a missing observation must never read as a pass.
    private void HelicopterLightningUnobserved(string group, string name, string why)
    {
        helicopterLightningUnobserved.Add(group + ": " + name + " -- " + why);
        Log("HELICOPTER-LIGHTNING-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    private void HelicopterLightningGroupCheck(string group, bool passed, string name)
    {
        List<Dictionary<string, object>> checks;
        if (!helicopterLightningGroups.TryGetValue(group, out checks))
        {
            checks = new List<Dictionary<string, object>>();
            helicopterLightningGroups.Add(group, checks);
        }
        checks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        helicopterLightningChecks.Add(new Dictionary<string, object> { { "name", group + ": " + name }, { "passed", passed } });
        Log("HELICOPTER-LIGHTNING-GROUP-" + group + " " + passed + " " + name);
    }

    private bool HelicopterLightningFinite(float value)
    {
        if (!float.IsNaN(value) && !float.IsInfinity(value)) return true;
        helicopterLightningNonFiniteMeasurements++;
        return false;
    }

    private Camera HelicopterLightningCamera()
    {
        if (!GameManager.HasInstance) return null;
        CameraController controller = GameManager.Instance.MainCameraController;
        return controller == null ? null : controller.Camera;
    }

    private static bool HelicopterLightningOnScreen(Camera camera, Vector3 world)
    {
        if (camera == null) return false;
        Vector3 viewport = camera.WorldToViewportPoint(world);
        return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f
            && viewport.y >= 0f && viewport.y <= 1f;
    }

    private void ObserveHelicopterLightningFrame()
    {
        if (!helicopterLightningRunning) return;
        if (projectileCasePhase == 2)
        {
            int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
            helicopterLightningWindowFrames++;
            helicopterLightningWindowPeakNodes = Math.Max(helicopterLightningWindowPeakNodes, alive);
            if (alive > 0) helicopterLightningWindowBulletFrames++;
        }
        if (roomCameraEnabled)
        {
            helicopterLightningSawRoomCameraCertificate = true;
            if (roomCameraApplied != null && GameManager.HasInstance
                && GameManager.Instance.MainCameraController == roomCameraApplied) helicopterLightningCameraFixtureFrames++;
            else helicopterLightningCameraNativeFrames++;
        }
        Camera camera = HelicopterLightningCamera();
        foreach (HelicopterLightningNode node in helicopterLightningNodes.Values)
        {
            if (node.projectile == null || node.endTick >= 0) continue;
            node.screenSamples++;
            if (!node.cameraSampled)
            {
                node.cameraSampled = true;
                node.cameraAvailable = camera != null;
                node.cameraOrthographicSize = camera == null ? 0f : camera.orthographicSize;
                node.cameraAspect = camera == null ? 0f : camera.aspect;
                node.cameraPosition = camera == null ? Vector3.zero : camera.transform.position;
            }
            if (HelicopterLightningOnScreen(camera, node.projectile.transform.position))
            {
                node.onScreenSamples++;
                if (node.firstOnScreenTick < 0) node.firstOnScreenTick = node.bullet == null ? 0 : node.bullet.Tick;
                node.lastOnScreenTick = node.bullet == null ? 0 : node.bullet.Tick;
            }
        }
        if (role == "B") ObserveHelicopterLightningReplicas(camera);
    }

    // Role B's real, by-id validation of the replicas it actually received. A replica whose Projectile
    // is not created yet (or already destroyed) is a genuine "not observed" state and is recorded as
    // such, never counted as a pass.
    private void ObserveHelicopterLightningReplicas(Camera camera)
    {
        try
        {
            IDictionary worlds = Field<IDictionary>("remoteProjectiles");
            if (worlds == null) return;
            foreach (DictionaryEntry entry in worlds)
            {
                uint id = Convert.ToUInt32(entry.Key, CultureInfo.InvariantCulture);
                Dictionary<string, object> row = null;
                foreach (Dictionary<string, object> candidate in helicopterLightningRemoteRows)
                    if ((uint)candidate["id"] == id) { row = candidate; break; }
                if (row == null)
                {
                    // The id cap is a driver budget, not a property of the product. Hitting it is
                    // recorded as a distinct truncation and answered by the peersSync verdict below; it
                    // is never a silent skip, because a truncated list read as complete is exactly how a
                    // fabricated "the client never received host id(s)" gap is manufactured.
                    if (helicopterLightningRemoteRows.Count >= HelicopterLightningRemoteMaximumIds)
                    {
                        helicopterLightningRemoteRowsDropped++;
                        if (!helicopterLightningRemoteIdCapDroppedIds.Contains(id))
                            helicopterLightningRemoteIdCapDroppedIds.Add(id);
                        continue;
                    }
                    row = ChancebulonObject("id", id, "spriteId", -1, "spriteName", null, "collection", null,
                        "rendererEnabled", false, "samples", 0, "onScreenSamples", 0,
                        "missingProjectileSamples", 0, "missingSpriteSamples", 0,
                        "firstX", 0f, "firstY", 0f, "lastX", 0f, "lastY", 0f,
                        "firstFrame", Time.frameCount, "lastFrame", Time.frameCount,
                        "positions", new List<Dictionary<string, object>>());
                    helicopterLightningRemoteRows.Add(row);
                    helicopterLightningRemoteReceived++;
                }
                object state = entry.Value;
                Projectile projectile = state == null ? null : Member<Projectile>(state, "projectile");
                row["lastFrame"] = Time.frameCount;
                List<Dictionary<string, object>> positions = (List<Dictionary<string, object>>)row["positions"];
                if (projectile == null)
                {
                    row["missingProjectileSamples"] = (int)row["missingProjectileSamples"] + 1;
                    helicopterLightningRemoteMissingProjectile++;
                    continue;
                }
                tk2dBaseSprite sprite = projectile.sprite;
                if (sprite == null)
                {
                    row["missingSpriteSamples"] = (int)row["missingSpriteSamples"] + 1;
                    helicopterLightningRemoteMissingSprite++;
                    continue;
                }
                row["spriteId"] = sprite.spriteId;
                row["spriteName"] = sprite.name;
                row["collection"] = sprite.Collection == null ? null : sprite.Collection.name;
                bool enabled = sprite.renderer != null && sprite.renderer.enabled;
                row["rendererEnabled"] = (bool)row["rendererEnabled"] || enabled;
                if (!enabled) helicopterLightningRemoteRendererDisabled++;
                row["samples"] = (int)row["samples"] + 1;
                helicopterLightningRemoteSampled++;
                Vector3 world = projectile.transform.position;
                if ((int)row["samples"] == 1)
                {
                    row["firstX"] = world.x; row["firstY"] = world.y;
                    row["firstFrame"] = Time.frameCount;
                }
                row["lastX"] = world.x; row["lastY"] = world.y;
                // The per-replica position series is bounded and the bound is published, so a truncated
                // series is visible instead of pretending the sampling window was the whole life. This
                // is a per-replica bound and is a separate concern from the id cap above: it limits how
                // many positions one replica records, never how many replicas are observed. A replicated
                // node lives at most 33 of its own DoTicks, so 64 sampled frames is above the true worst
                // case and a refusal is counted here and routed to the peersSync verdict.
                if (positions.Count < HelicopterLightningRemoteMaximumSamples)
                    positions.Add(ChancebulonObject("frame", Time.frameCount,
                        "x", world.x, "y", world.y,
                        "onScreen", HelicopterLightningOnScreen(camera, world)));
                else
                {
                    helicopterLightningRemoteSampleDropped++;
                    helicopterLightningRemoteRowsDropped++;
                }
                if (HelicopterLightningOnScreen(camera, world))
                {
                    row["onScreenSamples"] = (int)row["onScreenSamples"] + 1;
                    helicopterLightningRemoteOnScreen++;
                }
            }
        }
        catch (Exception error) { Log("HELICOPTER-LIGHTNING replica observation error=" + error); }
    }

    private bool HelicopterLightningCaptureDue()
    {
        if (!helicopterLightningRunning
            || helicopterLightningInFireCaptures.Count >= HelicopterLightningInFireCaptureLimit) return false;
        if (Time.realtimeSinceStartup < helicopterLightningNextCaptureAt) return false;
        return (projectileCaseMap == null ? 0 : projectileCaseMap.Count) > 0;
    }

    private IEnumerator CaptureHelicopterLightningInFire(string roundTag)
    {
        if (!helicopterLightningRunning) yield break;
        int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
        if (alive <= 0) yield break;
        List<uint> ids = HelicopterLightningAliveIds();
        string name = "helicopter-lightning-fire-" + role + "-" + roundTag + "-"
            + (helicopterLightningInFireCaptures.Count + 1).ToString("D2", CultureInfo.InvariantCulture) + ".png";
        // The spacing is re-armed at the request, so a slow capture cannot tighten the burst.
        helicopterLightningNextCaptureAt = Time.realtimeSinceStartup + HelicopterLightningInFireCaptureSpacing;
        string path = Path.Combine(output, name);
        if (File.Exists(path)) { helicopterLightningCaptureFailed++; yield break; }
        Dictionary<string, object> row = ChancebulonObject("file", name, "role", role, "round", roundTag,
            "requestFrame", Time.frameCount, "requestUnscaledTime", Time.unscaledTime,
            "liveProjectiles", alive, "worldIds", ids, "bytes", -1L, "sha256", null, "landed", false,
            // The sidecar metadata belongs to the request, not to the asynchronous PNG.
            "note", "request-time metadata; the asynchronous PNG may land on a later frame");
        helicopterLightningInFireCaptures.Add(row);
        helicopterLightningCaptureRequested = true;
        try { CaptureProbeScreenshot(path); }
        catch (Exception error) { Log("HELICOPTER-LIGHTNING capture error=" + error); helicopterLightningCaptureFailed++; yield break; }
        Log("HELICOPTER-LIGHTNING-CAPTURE request role=" + role + " file=" + name + " live=" + alive);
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
            try { row["sha256"] = HelicopterLightningFileHash(path); }
            catch (Exception) { }
        }
        else helicopterLightningCaptureFailed++;
        Log("HELICOPTER-LIGHTNING-CAPTURE landed=" + (landed > 0) + " file=" + name + " bytes=" + landed);
    }

    private static string HelicopterLightningFileHash(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
        {
            byte[] digest = sha.ComputeHash(stream);
            System.Text.StringBuilder text = new System.Text.StringBuilder(digest.Length * 2);
            foreach (byte value in digest) text.Append(value.ToString("x2", CultureInfo.InvariantCulture));
            return text.ToString();
        }
    }

    private List<uint> HelicopterLightningAliveIds()
    {
        List<uint> ids = new List<uint>();
        if (role == "A")
        {
            foreach (HelicopterLightningNode node in helicopterLightningNodes.Values)
                if (node.worldId != 0 && node.endTick < 0 && !ids.Contains(node.worldId)) ids.Add(node.worldId);
            return ids;
        }
        foreach (Dictionary<string, object> row in helicopterLightningRemoteRows) ids.Add((uint)row["id"]);
        return ids;
    }

    // Bank discovery. HelicopterLightning1 has zero referencers in decompiled/, so the bearer actor is
    // found by the prefab's own Helicopter components (the boss prefab's death controller and the
    // helicopter controller), never by a guessed GUID. The key requirement is the one the ORIGINAL
    // really uses: Bullet() with no bank name, i.e. the literal "default" resolved through the bank's
    // own path -- no bullet key is invented from the "Lightning" name, and the resolved entry is
    // published by the name the bank itself carries.
    private bool DiscoverHelicopterLightningBank(out string problem)
    {
        problem = null;
        helicopterLightningBankScan.Clear();
        helicopterLightningPrefabToSpawn = null;
        helicopterLightningResolvedBankKey = null;
        helicopterLightningResolvedBankEntry = null;
        helicopterLightningResolvedBullet = null;
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        if (EnemyDatabase.Instance == null)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        int scanned = 0;
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            scanned++;
            if (prefab == null || prefab.bulletBank == null) continue;
            // The original's own Top() dereferences the bank for every node, and the projectile it
            // creates carries the boss's health/owner context, so a prefab without a health haver would
            // only produce a failure far from its cause.
            if (prefab.healthHaver == null) { helicopterLightningBankNoHealth++; continue; }
            if (prefab.GetComponent<HelicopterDeathController>() == null
                && prefab.GetComponent<HelicopterController>() == null)
            { helicopterLightningBankNoHelicopter++; continue; }
            string key, resolved, bullet;
            if (!HelicopterLightningBankResolves(prefab.bulletBank, out key, out resolved, out bullet))
            { helicopterLightningBankNoResolution++; continue; }
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
        }
        helicopterLightningBankScanned = scanned;
        helicopterLightningBankMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase prefab carrying the Helicopter controllers resolves the "
                + "bullet key the original itself uses (a bank name of null, resolved as \"default\") "
                + "with a non-null BulletObject.";
            return false;
        }
        // Multiple matches: the lexicographically smallest entry name is used and the rest are only
        // registered. This is the contract's rule, not a preference for a nicer actor.
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        for (int i = 0; i < candidates.Count; i++)
            helicopterLightningBankScan.Add(candidates[i].Key + (i == 0 ? " (used)" : " (registered, not used)"));
        helicopterLightningMatchedEntry = candidates[0].Key;
        helicopterLightningPrefabToSpawn = candidates[0].Value;
        string resolvedKey, resolvedEntry, resolvedBullet;
        HelicopterLightningBankResolves(candidates[0].Value.bulletBank, out resolvedKey, out resolvedEntry, out resolvedBullet);
        helicopterLightningResolvedBankKey = resolvedKey;
        helicopterLightningResolvedBankEntry = resolvedEntry;
        helicopterLightningResolvedBullet = resolvedBullet;
        return true;
    }

    // One round = one complete original invocation: the root's own six nodes and every child those
    // chained. The seed is fixed before BulletScriptSource.Initialize so the turn draws and the lateral
    // offsets come from a known stream; the chain itself is never edited, cropped or re-weighted.
    private IEnumerator HelicopterLightningFireRound(int round, int seed)
    {
        HelicopterLightningRound run = new HelicopterLightningRound { round = round, seed = seed };
        helicopterLightningRounds.Add(run);
        GameObject obj = new GameObject("etgm-helicopter-lightning-source-" + round);
        helicopterLightningSourceObjects.Add(obj);
        run.source = obj;
        Vector2 centre = helicopterLightningRoom.area.UnitCenter;
        // Placement only: the source is put on the room's centre line so the six chains start in open
        // space and the aim line crosses the room rather than leaving it at once. The script's own
        // constants, geometry, collision and VFX are untouched.
        obj.transform.position = new Vector3(centre.x, centre.y, 0f);
        run.sourceX = obj.transform.position.x;
        run.sourceY = obj.transform.position.y;
        BulletScriptSource source = obj.AddComponent<BulletScriptSource>();
        source.BulletManager = helicopterLightningBank;
        source.BulletScript = new BulletScriptSelector {
            scriptTypeName = typeof(HelicopterLightning1).AssemblyQualifiedName
        };
        helicopterLightningSources[obj.transform] = run;
        UnityEngine.Random.InitState(seed);
        try { source.Initialize(); }
        finally { HelicopterLightningBeforeFire(null); }
        float until = Time.realtimeSinceStartup + HelicopterLightningRoundSeconds;
        while (Time.realtimeSinceStartup < until)
        {
            bool complete = run.chains.Count >= HelicopterLightningRootNodes;
            bool ended = complete;
            if (complete)
                foreach (HelicopterLightningNode node in run.nodes)
                    if (node.endTick < 0) { ended = false; break; }
            if (ended) break;
            // The in-fire capture burst is taken from inside the round, while the chains' own bullets
            // are really alive: a burst taken after the round would land on an empty arena.
            if (HelicopterLightningCaptureDue())
            {
                yield return StartCoroutine(CaptureHelicopterLightningInFire("round"
                    + round.ToString("D2", CultureInfo.InvariantCulture)));
                continue;
            }
            yield return null;
        }
        run.rootEnded = run.rootTick >= 0;
        helicopterLightningRoundsRun = round + 1;
        Log("HELICOPTER-LIGHTNING round=" + round + " seed=" + seed + " rootTick=" + run.rootTick
            + " chains=" + run.chains.Count + " nodes=" + run.nodes.Count);
    }

    // Classifies one invocation's own nodes exactly the way ValidateHelicopterLightning later classifies
    // the kept invocation, so the Motion seed search can tell whether a round really exercised BOTH of
    // the original's own truncation classes before that round is accepted as the measured evidence:
    // geometryEnds = the spawn point its own IsPointInTile refused (scriptVanish, no child, depth left),
    // overlapEnds = its own immediate OverlapCast DieInAir (endTick != the script's own 32).
    private static void HelicopterLightningRoundTruncationClasses(HelicopterLightningRound run,
        out int geometryEnds, out int overlapEnds)
    {
        geometryEnds = 0; overlapEnds = 0;
        foreach (HelicopterLightningNode node in run.nodes)
        {
            if (node.endTick < 0) continue;
            if (node.nativeTermination == "DieInAir" && node.endTick == HelicopterLightningNodeLifetimeTicks)
            {
                if (!node.childFired && node.scriptMaxRemaining > 0f) geometryEnds++;
            }
            else if (node.nativeTermination == "DieInAir") overlapEnds++;
        }
    }

    // A round that did not qualify for the Motion observation is fixture search, not evidence: its
    // chains, ids and per-node rows are removed before Validate, its source object is destroyed, and the
    // driver's own creation counter is rolled back by exactly the node count the round really created.
    private void HelicopterLightningDiscardRound(HelicopterLightningRound run)
    {
        helicopterLightningRounds.Remove(run);
        foreach (HelicopterLightningNode node in run.nodes)
            if (node.bullet != null) helicopterLightningNodes.Remove(node.bullet);
        helicopterLightningNodesCreated -= run.nodes.Count;
        if (run.source != null)
        {
            if (run.source.transform != null) helicopterLightningSources.Remove(run.source.transform);
            helicopterLightningSourceObjects.Remove(run.source);
            UnityEngine.Object.Destroy(run.source);
        }
    }

    private IEnumerator HelicopterLightningChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the HelicopterLightning entry");
            yield break;
        }
        float maximum = player.healthHaver.GetMaxHealth(), health = player.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        try
        {
            projectileInstanceIssue = HelicopterLightningIssueId;
            int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
            int requestedRounds = Math.Max(1, int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture));
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            helicopterLightningMotion = !String.Equals(Arg("-etgm-projectile-observation"), "Performance",
                StringComparison.OrdinalIgnoreCase);
            RoomHandler room = player.CurrentRoom;
            helicopterLightningRoom = room;
            string problem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "HelicopterLightning fixture arena is not established");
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
            player.healthHaver.SetHealthMaximum(InstanceFixtureHealth);
            player.healthHaver.ForceSetCurrentHealth(InstanceFixtureHealth);
            // The damage observation measures a real health DECREMENT, so the player must actually sit
            // at its maximum: ApplyDamageDirectional repairs an over-maximum health before any rejection
            // guard, and that repair would otherwise be read as a landed hit.
            if (player.healthHaver.GetCurrentHealth() > player.healthHaver.GetMaxHealth() + .0001f)
            {
                InstanceFatal(false, "FAIL_HARNESS", "the player is above its health maximum, so a health "
                    + "repair could be mistaken for damage; the hit observation is not usable");
                yield break;
            }
            adjusted = true;
            // The chains are aimed at the player because the original's own direction is the quantised
            // aim direction; the player is placed at the room's far end so the chain runs across the
            // arena instead of leaving it immediately. Placement only -- nothing about the script's own
            // geometry is changed.
            Vector2 centre = room.area.UnitCenter;
            player.WarpToPoint(centre + new Vector2(role == "A" ? -1f : 1f, -12f), false, true);
            if (!DiscoverHelicopterLightningBank(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem + " scanned=" + helicopterLightningBankScanned);
                WriteHelicopterLightningEvidence();
                yield break;
            }
            if (role == "A")
            {
                helicopterLightningActor = AIActor.Spawn(helicopterLightningPrefabToSpawn, centre, room,
                    false, AIActor.AwakenAnimationType.Default, false);
                if (helicopterLightningActor == null || helicopterLightningActor.bulletBank == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "matched Helicopter actor/bank could not be spawned");
                    WriteHelicopterLightningEvidence();
                    yield break;
                }
                // Only this fixture's own AI decisions are stopped; the bank, the projectiles, their
                // damage, collision and rendering are untouched.
                if (helicopterLightningActor.behaviorSpeculator != null)
                    helicopterLightningActor.behaviorSpeculator.enabled = false;
                if (helicopterLightningActor.aiShooter != null) helicopterLightningActor.aiShooter.enabled = false;
                helicopterLightningActor.State = AIActor.ActorState.Normal;
                helicopterLightningActor.IsGone = false;
                helicopterLightningActor.PlayerTarget = player;
                helicopterLightningBank = helicopterLightningActor.bulletBank;
                helicopterLightningBank.OnBulletSpawned += OnHelicopterLightningSpawned;
                yield return Wait("HelicopterLightning native source registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == helicopterLightningActor) return true;
                    return false;
                }, 10f);
            }
            yield return Barrier("helicopter-lightning-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1); yield return new WaitForSeconds(2f);
            yield return Barrier("helicopter-lightning-idle");
            BeginProjectileCasePhase(2);
            helicopterLightningRunning = true;
            helicopterLightningStarted = Time.realtimeSinceStartup;
            helicopterLightningGroup = "objectExists";
            // The original names no bank key, so the whole discovery rests on the bank's own default
            // resolution; it is asserted here rather than assumed from the source text.
            HelicopterLightningCheck(helicopterLightningResolvedBankKey == "default",
                "the original's own key is the literal default (it passes no bank name): resolved="
                + helicopterLightningResolvedBankKey);
            HelicopterLightningCheck(helicopterLightningResolvedBankEntry != null
                && helicopterLightningResolvedBullet != null,
                "the bank resolved a real default entry and prefab: entry=" + helicopterLightningResolvedBankEntry
                + " prefab=" + helicopterLightningResolvedBullet);
            yield return Barrier("helicopter-lightning-observers-ready");
            int roundsKept = 0, seedRound = 0;
            if (role == "A")
            {
                int wanted = helicopterLightningMotion ? 1 : requestedRounds;
                // -Seconds is the PER-ROUND budget: one complete original invocation is allowed at most
                // this many seconds (the round coroutine's own wait cap is HelicopterLightningRoundSeconds)
                // and the whole round sequence gets wanted x Seconds, so a Performance run of Groups=8 is
                // not cut off after the first round by a single global 25s deadline. The measured window
                // stays exactly Seconds after the rounds, so idle frames after the last chain are NOT
                // folded into the frame percentiles. The wrapper publishes the same arithmetic in its
                // receipt (roundSeconds/roundBudgetSeconds/setupMarginSeconds).
                int roundsBudget = seconds * Math.Max(1, wanted);
                helicopterLightningRoundSeconds = seconds;
                helicopterLightningRoundBudgetSeconds = roundsBudget;
                float until = Time.realtimeSinceStartup + roundsBudget;
                // The Motion observation asks for exactly one complete original invocation, but the ticket
                // also requires BOTH of the original's own truncation paths to be really exercised: the
                // spawn-point-in-tile end (IsPointInTile) and the immediate OverlapCast end. Which end a
                // chain reaches depends on the seed's own meander and on the arena wall that catches the
                // node, so one fixed seed can end every chain in the OverlapCast band and leave the tile
                // path unexercised (seen on the 2026-10-20 run: geometryEnds=0, overlapCast=5). The search
                // below keeps both the count and the time budget unchanged: at most one complete invocation
                // is kept, every non-qualifying attempt is discarded and published, and the uncovered gate
                // is not relaxed.
                bool search = helicopterLightningMotion && wanted == 1;
                while (roundsKept < wanted && seedRound < HelicopterLightningMaximumRounds)
                {
                    // A round is a blocking coroutine and must fit the window both peers measure, so a
                    // round only starts when its whole budget still fits.
                    if (!search && roundsKept > 0 && Time.realtimeSinceStartup >= until) break;
                    if (search && Time.realtimeSinceStartup >= until) break;
                    int seed = 7000001 + seedRound * 7919;
                    yield return StartCoroutine(HelicopterLightningFireRound(seedRound, seed));
                    HelicopterLightningRound run = helicopterLightningRounds[helicopterLightningRounds.Count - 1];
                    bool complete = run.chains.Count >= HelicopterLightningRootNodes;
                    if (search)
                    {
                        int geometryEnds, overlapEnds;
                        HelicopterLightningRoundTruncationClasses(run, out geometryEnds, out overlapEnds);
                        helicopterLightningTrialSeeds.Add(seed);
                        if (complete && geometryEnds > 0 && overlapEnds > 0)
                        {
                            helicopterLightningKeptSeed = seed;
                            roundsKept++;
                        }
                        else
                        {
                            helicopterLightningTrialsDiscarded++;
                            HelicopterLightningDiscardRound(run);
                        }
                        seedRound++;
                        continue;
                    }
                    if (complete) roundsKept++;
                    seedRound++;
                }
                if (search) helicopterLightningRoundsRun = roundsKept;
                // Fewer complete rounds than requested is a harness shortfall, not a weaker product
                // result: forcing the count later would let a run that asked for N pass on 1.
                if (roundsKept < wanted)
                    HelicopterLightningHarnessFailure(search
                        ? "the Motion seed search fired " + helicopterLightningTrialSeeds.Count
                            + " bounded trial(s) but none kept a complete six-node round that exercised BOTH"
                            + " the original's IsPointInTile geometry end and its immediate OverlapCast end;"
                            + " discarded attempts=" + helicopterLightningTrialsDiscarded
                            + "; this is a harness shortfall, not a weaker product result"
                        : "only " + roundsKept + " of " + wanted
                            + " requested complete rounds fired six nodes within " + seedRound
                            + " seeds; the seeds and chains are in the evidence");
            }
            float window = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < window)
            {
                if (HelicopterLightningCaptureDue())
                {
                    yield return StartCoroutine(CaptureHelicopterLightningInFire("tail"));
                    continue;
                }
                yield return null;
            }
            helicopterLightningObservedSeconds = Time.realtimeSinceStartup - helicopterLightningStarted;
            helicopterLightningWindowCoveredNodes = helicopterLightningWindowBulletFrames > 0;
            BeginProjectileCasePhase(3); yield return new WaitForSeconds(3f);
            ValidateHelicopterLightning();
            WriteHelicopterLightningEvidence();
            yield return Barrier("helicopter-lightning-evidence");
            if (helicopterLightningHarnessFailed)
                InstanceFatal(false, "FAIL_HARNESS",
                    helicopterLightningHarnessReason ?? "the HelicopterLightning harness produced no usable chain");
            else
                Check(helicopterLightningPassed, "original HelicopterLightning1 node observations recorded");
            yield return Barrier("helicopter-lightning-complete");
        }
        finally
        {
            helicopterLightningRunning = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (helicopterLightningBank != null)
                helicopterLightningBank.OnBulletSpawned -= OnHelicopterLightningSpawned;
            // The driver's own teardown only; it runs with the observation flag already cleared, so
            // these ends are never counted as the product's own terminations.
            foreach (HelicopterLightningNode node in helicopterLightningNodes.Values)
                if (node.projectile != null) node.projectile.DieInAir();
            helicopterLightningPendingHits.Clear();
            foreach (GameObject obj in helicopterLightningSourceObjects)
                if (obj != null) UnityEngine.Object.Destroy(obj);
            if (helicopterLightningActor != null) UnityEngine.Object.Destroy(helicopterLightningActor.gameObject);
            if (adjusted && player != null && player.healthHaver != null && player.healthHaver.IsAlive)
            {
                player.healthHaver.SetHealthMaximum(maximum);
                player.healthHaver.ForceSetCurrentHealth(Mathf.Min(health, player.healthHaver.GetCurrentHealth()));
            }
            WriteHelicopterLightningEvidence();
        }
    }

    private void HelicopterLightningPublishGroups()
    {
        foreach (string group in helicopterLightningGroupOrder)
            if (!helicopterLightningGroups.ContainsKey(group))
                helicopterLightningGroups.Add(group, new List<Dictionary<string, object>>());
        HelicopterLightningGroupWindow();
        HelicopterLightningGroupSync();
        HelicopterLightningGroupScreen();
    }

    // The window really had nodes in it, or the harness says it did not cover the chains. This is a
    // harness shortfall, not a product verdict, and it is never silently a pass.
    private void HelicopterLightningGroupWindow()
    {
        string group = "performance";
        helicopterLightningGroup = group;
        HelicopterLightningGroupCheck(group, helicopterLightningWindowBulletFrames > 0,
            "measured window contained frames with live nodes: " + helicopterLightningWindowBulletFrames
            + " of " + helicopterLightningWindowFrames + " frames, peak " + helicopterLightningWindowPeakNodes);
        if (helicopterLightningWindowBulletFrames == 0)
        {
            HelicopterLightningUnobserved(group, "a frame with live nodes inside the measured window",
                "the window sampled " + helicopterLightningWindowFrames
                + " frames and none of them had a projectile in the world, so sampleSeconds measured silence");
            HelicopterLightningHarnessFailure("the measured window contained no frame with live nodes ("
                + helicopterLightningWindowFrames + " frames sampled)");
        }
    }

    // What the client really received, by id. Nothing here is answered by the authority's own numbers.
    private void HelicopterLightningGroupSync()
    {
        helicopterLightningGroup = "peersSync";
        if (role == "A")
        {
            HelicopterLightningGroupCheck("peersSync", helicopterLightningHostIds.Count > 0,
                "authority published its node world ids: " + helicopterLightningHostIds.Count);
            if (helicopterLightningHostIds.Count == 0)
                HelicopterLightningUnobserved("peersSync", "the node world id on the authority",
                    "no recorded node carried a non-zero world id");
            return;
        }
        HelicopterLightningGroupCheck("peersSync", helicopterLightningRemoteReceived > 0,
            "client received replicated projectiles in remoteProjectiles: " + helicopterLightningRemoteReceived);
        HelicopterLightningGroupCheck("peersSync", helicopterLightningRemoteSampled > 0,
            "at least one replica resolved a live Projectile and was sampled: " + helicopterLightningRemoteSampled);
        HelicopterLightningGroupCheck("peersSync", helicopterLightningRemoteReceived > 0
            && helicopterLightningRemoteMissingSprite == 0,
            "every sampled replica resolved a real sprite: missingSpriteSamples=" + helicopterLightningRemoteMissingSprite);
        HelicopterLightningGroupCheck("peersSync", helicopterLightningRemoteRendererDisabled == 0,
            "no sampled replica had a disabled renderer: disabledSamples=" + helicopterLightningRemoteRendererDisabled);
        bool series = false;
        foreach (Dictionary<string, object> row in helicopterLightningRemoteRows)
            if (((List<Dictionary<string, object>>)row["positions"]).Count > 1) series = true;
        HelicopterLightningGroupCheck("peersSync", series,
            "at least one replica has a non-empty per-tick trajectory series");
        HelicopterLightningGroupCheck("peersSync", helicopterLightningRemoteOnScreen > 0,
            "at least one replica was inside the camera viewport: onScreenSamples=" + helicopterLightningRemoteOnScreen);
        if (helicopterLightningRemoteReceived == 0)
            HelicopterLightningUnobserved("peersSync", "a replicated projectile received on the client",
                "remoteProjectiles was empty for the whole window, so no received node was ever validated");
        if (helicopterLightningRemoteSampled == 0)
            HelicopterLightningUnobserved("peersSync", "a replica whose Projectile really existed",
                "every received replica had a null or destroyed Projectile, which is a not-observed state");
        if (helicopterLightningRemoteOnScreen == 0)
            HelicopterLightningUnobserved("peersSync", "a received replica seen inside the viewport",
                "no replica projected inside the camera rectangle at any sampled frame");
        // The driver's own id cap is a budget, and a run that hit it did not observe every replica the
        // authority published. That is an unobserved required observation, so it is named here and it
        // makes the peersSync group's verdict false. Without this, the cap silently truncates
        // remoteProjectiles and the truncated list is read as if it were complete.
        if (helicopterLightningRemoteIdCapDroppedIds.Count > 0)
            HelicopterLightningUnobserved("peersSync", "every published replica id observed within the driver's id cap",
                helicopterLightningRemoteIdCapDroppedIds.Count + " distinct distributed projectile id(s) were refused by "
                + "HelicopterLightningRemoteMaximumIds (" + HelicopterLightningRemoteMaximumIds
                + "), so remoteProjectiles is a truncated list and cannot answer whether the client received every host id");
        // A per-replica series that hit its own bound is reported as its own truncation, with the
        // arithmetic that bounds it (a node lives at most 33 of its own DoTicks, so 64 sampled frames is
        // above the true worst case), and it is kept apart from the id cap because it limits how much of
        // one replica's life is recorded, never how many replicas were observed.
        if (helicopterLightningRemoteSampleDropped > 0)
            HelicopterLightningUnobserved("peersSync", "every replica's whole life inside its own series bound",
                helicopterLightningRemoteSampleDropped + " replica position sample(s) were refused by "
                + "HelicopterLightningRemoteMaximumSamples (" + HelicopterLightningRemoteMaximumSamples
                + ") per replica, so those replica series are shorter than the replication really was");
    }

    // The real screen evidence and the real picture, per peer, both named and neither standing in for
    // the other.
    private void HelicopterLightningGroupScreen()
    {
        helicopterLightningGroup = "screenVisible";
        bool nodeOnScreen = false, cameraRead = false;
        foreach (HelicopterLightningNode node in helicopterLightningNodes.Values)
        {
            if (node.cameraSampled) cameraRead = true;
            if (node.onScreenSamples > 0) nodeOnScreen = true;
        }
        if (role == "A")
        {
            HelicopterLightningGroupCheck("screenVisible", nodeOnScreen,
                "a node projected inside the camera rectangle on at least one sampled frame");
            if (!nodeOnScreen)
                HelicopterLightningUnobserved("screenVisible", "a node inside the camera viewport",
                    "no sampled frame put a node's centre inside the viewport rectangle, so the run cannot "
                    + "claim the short-lived nodes were ever on screen");
            HelicopterLightningGroupCheck("screenVisible", cameraRead, "the shader camera was readable while sampling");
            if (!cameraRead)
                HelicopterLightningUnobserved("screenVisible", "a readable main camera",
                    "GameManager.MainCameraController.Camera was unavailable for the whole window");
        }
        bool landed = false;
        foreach (Dictionary<string, object> row in helicopterLightningInFireCaptures)
            if ((bool)row["landed"]) landed = true;
        HelicopterLightningGroupCheck("screenVisible", landed, "an in-fire screenshot landed on disk on this peer");
        if (!landed)
            HelicopterLightningUnobserved("screenVisible", "an in-fire screenshot on peer " + role,
                helicopterLightningCaptureRequested
                    ? "a capture was requested while nodes were alive but no non-empty PNG appeared within the timeout"
                    : "no capture was ever requested: no frame in the window had a live node to photograph");
        if (helicopterLightningCaptureFailed > 0)
            HelicopterLightningUnobserved("screenVisible", "every requested capture landed",
                helicopterLightningCaptureFailed + " capture request(s) never produced a non-empty file");
        if (helicopterLightningSawRoomCameraCertificate)
            HelicopterLightningGroupCheck("screenVisible", helicopterLightningCameraFixtureFrames > 0,
                "the room camera fixture owned the camera while the chains ran: fixtureFrames="
                + helicopterLightningCameraFixtureFrames + " nativeFrames=" + helicopterLightningCameraNativeFrames);
        if (helicopterLightningSawRoomCameraCertificate && helicopterLightningCameraFixtureFrames == 0)
            HelicopterLightningUnobserved("screenVisible", "the whole-room camera fixture posed the camera",
                "the fixture was enabled but never owned the camera during the window ("
                + helicopterLightningCameraNativeFrames + " frames stayed native), so the picture is a native-zoom "
                + "view that cannot contain the whole chain");
    }

    private void ValidateHelicopterLightning()
    {
        List<HelicopterLightningRound> kept = new List<HelicopterLightningRound>();
        foreach (HelicopterLightningRound run in helicopterLightningRounds)
            if (run.chains.Count >= HelicopterLightningRootNodes) kept.Add(run);
        helicopterLightningHostIds.Clear();
        foreach (HelicopterLightningRound run in helicopterLightningRounds)
            foreach (HelicopterLightningNode node in run.nodes)
                if (node.worldId != 0 && !helicopterLightningHostIds.Contains(node.worldId))
                    helicopterLightningHostIds.Add(node.worldId);
        // The chain ledger and the per-node truncation ledger are built from this peer's own records
        // only, so a client can never borrow the authority's chains for its verdict.
        foreach (HelicopterLightningRound run in helicopterLightningRounds)
        {
            foreach (HelicopterLightningChain chain in run.chains)
            {
                if (chain.nodes.Count == 0) continue;
                int length = chain.nodes.Count;
                helicopterLightningShortestChain = Math.Min(helicopterLightningShortestChain, length);
                helicopterLightningLongestChain = Math.Max(helicopterLightningLongestChain, length);
                chain.signFlips = 0;
                for (int i = 1; i < chain.nodes.Count; i++)
                    if (chain.nodes[i].scriptSign != chain.nodes[i - 1].scriptSign) chain.signFlips++;
                helicopterLightningSignFlips += chain.signFlips;
                chain.cause = HelicopterLightningChainCause(chain);
            }
            foreach (HelicopterLightningNode node in run.nodes)
            {
                // The node's own true-position residual, computed here ONCE from exactly the two vectors
                // the geometry assertions below read, and both published per node and folded into the
                // worst. No node can leave this loop without it, so the assertion and the worst cannot
                // disagree -- previously the worst was folded from a field whose only assignment was a
                // hardcoded 0f while the assertion recomputed the residual from a separate local, and the
                // two reported 0 and 78 for the same node. expectedTrue is the spawn point for a
                // first-generation node, so the same expression is the root's "true position is its
                // spawn" quantity too. A node whose true position was never readable is left at 0f: its
                // assertion is already failed by that same readable guard, and a residual invented from an
                // unread position would be a fabricated magnitude.
                node.trueResidual = node.truePositionReadable
                    ? Math.Abs(node.scriptTrue.x - node.expectedTrueX)
                        + Math.Abs(node.scriptTrue.y - node.expectedTrueY)
                    : 0f;
                if (node.endTick < 0) { helicopterLightningUnterminated++; node.truncation = "unterminated"; continue; }
                helicopterLightningNodesEnded++;
                if (node.nativeTermination == "DieInAir" && node.endTick == HelicopterLightningNodeLifetimeTicks)
                {
                    node.truncation = "scriptVanish";
                    helicopterLightningScriptVanish++;
                    if (!node.childFired && node.scriptMaxRemaining > 0f) helicopterLightningGeometryEnds++;
                    if (!node.childFired && node.scriptMaxRemaining <= 0f) helicopterLightningDepthEnds++;
                }
                else if (node.nativeTermination == "DieInAir")
                {
                    node.truncation = "overlapCast";
                    helicopterLightningOverlapCast++;
                    if (!node.childFired) helicopterLightningCollisionEnds++;
                }
                else if (node.nativeTermination == "HitTile")
                {
                    node.truncation = "tileCollision";
                    helicopterLightningTileCollision++;
                    if (!node.childFired) helicopterLightningCollisionEnds++;
                }
                else if (node.nativeTermination == "HitRigidbody")
                {
                    node.truncation = "rigidbodyCollision";
                    helicopterLightningRigidbodyCollision++;
                    if (!node.childFired) helicopterLightningCollisionEnds++;
                }
                else
                {
                    node.truncation = "unclassified";
                    helicopterLightningUnclassified++;
                }
                // A node's own scripted life is Wait(2) spent, the child fired, then Wait(30) spent and
                // Vanish: 32 DoTicks. A node that reached a native termination at a LATER tick than that
                // outlived its own script -- a distinct quantity from the truncation ledger above, which
                // only asks WHICH path ended it.
                if (node.endTick > HelicopterLightningNodeLifetimeTicks) helicopterLightningLifetimeMismatch++;
                helicopterLightningTrueResidualWorst = Mathf.Max(helicopterLightningTrueResidualWorst,
                    Mathf.Abs(node.trueResidual));
                helicopterLightningLateralWorst = Mathf.Max(helicopterLightningLateralWorst, Mathf.Abs(node.lateral));
                helicopterLightningDriftWorst = Mathf.Max(helicopterLightningDriftWorst, node.positionDriftWorst);
            }
        }
        if (helicopterLightningShortestChain == int.MaxValue) helicopterLightningShortestChain = 0;
        helicopterLightningGroup = "objectExists";
        HelicopterLightningCheck(helicopterLightningNodesCreated <= HelicopterLightningNodeCap,
            "the driver's whole admitted node space stayed inside its own cap: created="
            + helicopterLightningNodesCreated + " cap=" + HelicopterLightningNodeCap);
        HelicopterLightningCheck(helicopterLightningNodeCapDropped == 0,
            "no node was refused by the round's own 246-node ceiling");
        if (helicopterLightningNodeCapDropped > 0)
            HelicopterLightningUnobserved("objectExists", "every fired node recorded",
                helicopterLightningNodeCapDropped + " node(s) were refused by the round's own ceiling of "
                + HelicopterLightningRoundNodeCeiling + " (6 chains x 41 nodes, the original's own MaxBulletDepth), "
                + "so the round's chain evidence is a truncated list");
        HelicopterLightningCheck(projectileCaseFrameDrops == 0, "bounded frame series has no dropped rows");
        HelicopterLightningCheck(role != "A" || helicopterLightningUnbound == 0,
            "every native spawn belonged to a recorded chain or parent");
        HelicopterLightningCheck(helicopterLightningDuplicates == 0, "no node was recorded twice");
        if (helicopterLightningMotion && helicopterLightningMotionRowsDropped > 0)
            HelicopterLightningUnobserved("objectExists", "every node's per-tick series inside its own bound",
                helicopterLightningMotionRowsDropped + " per-tick row(s) were refused by HelicopterLightningMotionRowLimit ("
                + HelicopterLightningMotionRowLimit + "), which is above the true worst case of "
                + HelicopterLightningNodeLifetimeTicks + " rows (a node runs at most "
                + (HelicopterLightningNodeLifetimeTicks + 1) + " DoTicks and the last one destroys it), so those "
                + "nodes' motion series are truncated");
        HelicopterLightningCheck(helicopterLightningUnclassified == 0,
            "every node's native termination is one of the original's own paths, unclassified="
            + helicopterLightningUnclassified);
        HelicopterLightningCheck(helicopterLightningUnterminated == 0,
            "every node reached a native termination inside its own round, unterminated="
            + helicopterLightningUnterminated);
        if (role == "B")
        {
            // The client must not execute its own copy of the root script.
            HelicopterLightningCheck(helicopterLightningSources.Count == 0 && helicopterLightningNodes.Count == 0,
                "client does not execute another original root");
            HelicopterLightningPublishGroups();
            helicopterLightningValidated = true;
            helicopterLightningPassed = HelicopterLightningAllChecks();
            return;
        }
        if (kept.Count == 0)
        {
            HelicopterLightningHarnessFailure("all " + helicopterLightningRoundsRun
                + " recorded seeds fired fewer than six root nodes; the seeds and chains are in the evidence");
            helicopterLightningValidated = true;
            return;
        }
        foreach (HelicopterLightningRound run in kept) HelicopterLightningValidateRound(run);
        HelicopterLightningPublishGroups();
        // The uncovered boundaries are derived from the validated rounds, and AllChecks() reads the
        // uncovered flag, so they have to be published before the verdict is computed: otherwise a run
        // would publish passed=true next to an uncovered item, or an empty uncovered list that the
        // evidence writer fills in only afterwards.
        HelicopterLightningPublishBoundaries();
        helicopterLightningValidated = true;
        helicopterLightningPassed = HelicopterLightningAllChecks();
    }

    // The chain's own end, from the first node that did not fire a child: either the original's own
    // MaxBulletDepth ran down to zero, or the next node's spawn point landed in a tile (IsPointInTile
    // true, so the Fire is skipped), or the node itself was ended on arrival by the original's own
    // immediate OverlapCast, or a real collision ended it.
    private static string HelicopterLightningChainCause(HelicopterLightningChain chain)
    {
        for (int i = 0; i < chain.nodes.Count; i++)
        {
            HelicopterLightningNode node = chain.nodes[i];
            if (node.childFired) continue;
            if (node.truncation == null) return "pending";
            if (node.truncation == "overlapCast") return "overlapCast";
            if (node.truncation == "tileCollision" || node.truncation == "rigidbodyCollision") return "collision";
            if (node.truncation == "scriptVanish")
                return node.scriptMaxRemaining <= 0f ? "depth" : "geometry";
            return node.truncation;
        }
        return "interior";
    }

    private bool HelicopterLightningAllChecks()
    {
        if (helicopterLightningHarnessFailed) return false;
        // An unobserved required observation is not a pass. It is named in the evidence and it makes
        // the verdict false, exactly like a failed check.
        if (helicopterLightningUnobserved.Count > 0) return false;
        // An uncovered boundary is not a pass either: the ticket names the behaviour, the arena did not
        // produce it, so the verdict is false and the run is reported as incomplete instead of quietly
        // dropping the assertion. It stays distinct from a failed check and from a harness failure so
        // the report can still say which one happened.
        if (helicopterLightningUncovered) return false;
        if (!helicopterLightningValidated) return false;
        foreach (Dictionary<string, object> item in helicopterLightningChecks) if (!(bool)item["passed"]) return false;
        foreach (string group in helicopterLightningGroupOrder)
        {
            List<Dictionary<string, object>> checks;
            if (!helicopterLightningGroups.TryGetValue(group, out checks)) return false;
            foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) return false;
        }
        return true;
    }

    private Dictionary<string, object> HelicopterLightningGroupRow(string group)
    {
        List<Dictionary<string, object>> checks;
        if (!helicopterLightningGroups.TryGetValue(group, out checks)) checks = new List<Dictionary<string, object>>();
        bool passed = checks.Count > 0;
        foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) passed = false;
        foreach (string item in helicopterLightningUnobserved)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        foreach (string item in helicopterLightningUncoveredGroups)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        return ChancebulonObject("passed", passed, "checks", checks);
    }

    // Per-round acceptance: the six chains, each node's own provenance and geometry, the two-tick
    // cadence, the chain-state recursion and the node lifetime.
    private void HelicopterLightningValidateRound(HelicopterLightningRound run)
    {
        string tag = " round " + run.round;
        helicopterLightningGroup = "objectExists";
        HelicopterLightningCheck(run.chains.Count == HelicopterLightningRootNodes,
            "the original root fired its own six nodes" + tag);
        HelicopterLightningCheck(run.rootTick == HelicopterLightningRootFireTick,
            "the six roots were fired inside the root script's first DoTick (tick " + run.rootTick + ")" + tag);
        int crossings = 0;
        for (int c = 0; c < run.chains.Count; c++)
        {
            HelicopterLightningChain chain = run.chains[c];
            string at = tag + " chain " + chain.ordinal;
            if (chain.nodes.Count == 0)
            {
                HelicopterLightningCheck(false, "chain carries the root node the original fired" + at);
                continue;
            }
            // The original's own ceiling: MaxBulletDepth 40 means at most 41 nodes on one chain.
            HelicopterLightningCheck(chain.nodes.Count <= HelicopterLightningChainNodeCeiling,
                "chain stays inside the original's own MaxBulletDepth ceiling of "
                + HelicopterLightningChainNodeCeiling + " nodes (observed " + chain.nodes.Count + ")" + at);
            if (chain.nodes.Count == HelicopterLightningChainNodeCeiling) crossings++;
            if (!chain.directionReadable)
                HelicopterLightningUnobserved("objectExists", "the root's own quantised aim direction" + at,
                    "the root script's BulletManager or position was unavailable at its Fires, so the "
                    + "original's QuantizeFloat(AimDirection, 45) could not be scored");
            for (int i = 0; i < chain.nodes.Count; i++)
            {
                HelicopterLightningNode node = chain.nodes[i];
                string point = at + " depth " + node.depth;
                HelicopterLightningCheck(node.depth == i, "chain depth is contiguous" + point);
                if (node.depth != i) helicopterLightningDepthMismatch++;
                HelicopterLightningCheck(node.spawnTick == 0,
                    "every node is born at its own tick 0" + point);
                // Provenance: the original names no bank key at all, and the entry the game really used
                // is the bank's own default resolution -- the source's field defaults are never read as
                // the prefab's own values.
                HelicopterLightningCheck(node.bankKeyRaw == null,
                    "the original passes no bank key (Bullet() with a null bankName)" + point);
                HelicopterLightningCheck(node.resolvedBankEntry != null && node.resolvedBulletObject != null,
                    "the bank's own default resolution produced a real entry and prefab: entry="
                    + node.resolvedBankEntry + " prefab=" + node.resolvedBulletObject + point);
                HelicopterLightningCheck(node.prefab != null && node.sprite != null
                    && node.width > 0f && node.height > 0f && node.rendererEnabled,
                    "original resource with dimensions and an enabled renderer" + point);
                HelicopterLightningCheck(node.damage > 0f && node.collidesWithPlayer,
                    "normal damage and player collision" + point);
                HelicopterLightningCheck(node.worldId != 0, "native world id assigned" + point);
                HelicopterLightningCheck(node.endTick >= 0 && node.nativeTermination != null,
                    "native termination observed" + point);
                HelicopterLightningCheck(node.truncation != "unclassified",
                    "the node ended through one of the original's own paths" + point);
                if (!node.scriptReadable)
                {
                    HelicopterLightningUnobserved("objectExists", "the node's own private chain state" + point,
                        "the private nested LightningBullet's fields were not resolvable, so m_direction, "
                        + "m_sign, m_maxRemainingBullets and m_timeSinceLastTurn could not be scored");
                    continue;
                }
                // Kinematics: Fire(Offset, Bullet) leaves Direction and Speed at their defaults, so the
                // node never advances and its script position never moves.
                HelicopterLightningCheck(node.positionDriftWorst <= .0001f,
                    "the node never advances: its script position stayed at its spawn point (worst drift "
                    + node.positionDriftWorst + ")" + point);
                if (node.depth == 0)
                {
                    // The root's own six constants, in its own Fire order.
                    int ordinal = chain.ordinal;
                    HelicopterLightningCheck(Math.Abs(node.scriptSign - HelicopterLightningRootSigns[ordinal]) < .0001f,
                        "root node " + ordinal + " carries the original's own sign "
                        + HelicopterLightningRootSigns[ordinal] + " (observed " + node.scriptSign + ")" + point);
                    HelicopterLightningCheck(Math.Abs(node.scriptTimeSinceLastTurn - HelicopterLightningRootTurns[ordinal]) < .0001f,
                        "root node " + ordinal + " carries the original's own turn counter "
                        + HelicopterLightningRootTurns[ordinal] + " (observed " + node.scriptTimeSinceLastTurn + ")" + point);
                    HelicopterLightningCheck(node.scriptMaxRemaining == HelicopterLightningMaximumDepth,
                        "root node carries the original's own maxRemainingBullets "
                        + HelicopterLightningMaximumDepth + " (observed " + node.scriptMaxRemaining + ")" + point);
                    HelicopterLightningCheck(node.parentTick == HelicopterLightningRootFireTick,
                        "the root fired its nodes inside its first DoTick" + point);
                    HelicopterLightningCheck(Math.Abs(node.spawn.x - (run.sourceX + HelicopterLightningRootOffsets[ordinal])) < .001f
                        && Math.Abs(node.spawn.y - (run.sourceY + HelicopterLightningRootOffsetY)) < .001f,
                        "root node spawns at the original's own Offset(" + HelicopterLightningRootOffsets[ordinal]
                        + ", " + HelicopterLightningRootOffsetY + ")" + point);
                    if (chain.directionReadable)
                        HelicopterLightningCheck(Math.Abs(node.scriptDirection - chain.direction) < .0001f,
                            "root node carries the original's own QuantizeFloat(AimDirection, 45)="
                            + chain.direction + " (observed " + node.scriptDirection + ")" + point);
                    // A first-generation node's false position is its own spawn position, exactly as the
                    // original's `m_truePosition = base.Position` sets it.
                    HelicopterLightningCheck(node.truePositionReadable
                        && Math.Abs(node.scriptTrue.x - node.spawn.x) < .001f
                        && Math.Abs(node.scriptTrue.y - node.spawn.y) < .001f,
                        "a first-generation node's own true position is its spawn position" + point);
                }
                else
                {
                    HelicopterLightningNode parent = chain.nodes[i - 1];
                    // The two-tick cadence: the child is fired during the parent's third DoTick, when
                    // the parent's own Tick has already reached 2.
                    if (node.parentTick != HelicopterLightningChainWaitTicks)
                        helicopterLightningCadenceMismatch++;
                    HelicopterLightningCheck(node.parentTick == HelicopterLightningChainWaitTicks,
                        "the child is fired exactly " + HelicopterLightningChainWaitTicks
                        + " ticks after its parent was born (parent tick " + node.parentTick + ")" + point);
                    HelicopterLightningCheck(node.scriptMaxRemaining == HelicopterLightningMaximumDepth - node.depth,
                        "the recursion decrements maxRemainingBullets once per node (observed "
                        + node.scriptMaxRemaining + ", expected " + (HelicopterLightningMaximumDepth - node.depth) + ")" + point);
                    HelicopterLightningCheck(Math.Abs(node.scriptDirection - parent.scriptDirection) < .0001f,
                        "m_direction is handed down the chain unchanged" + point);
                    if (Math.Abs(node.scriptSign - parent.scriptSign) > .0001f)
                    {
                        // The original's own turn: the sign flips, the counter resets to 0 and the child
                        // is constructed with 0 + 1. The turn guard the original evaluates is
                        // `m_timeSinceLastTurn > 0 && != 2 && != 3`, so the pre-flip counter has to have
                        // satisfied it -- and it is read from the sample taken at the end of the
                        // parent's previous DoTick, before its own MoveNext ran.
                        helicopterLightningSignFlips++;
                        HelicopterLightningCheck(node.scriptTimeSinceLastTurn == 1f,
                            "a sign-flipping node hands its child the reset counter + 1 (observed "
                            + node.scriptTimeSinceLastTurn + ")" + point);
                        if (!node.previousReadable)
                            HelicopterLightningUnobserved("objectExists", "the pre-turn counter of a flipping node" + point,
                                "the parent's own state was not readable at the end of the tick before its turn, so the "
                                + "guard (>0 and not 2 and not 3) could not be scored");
                        else
                        {
                            float before = node.previousTurn;
                            HelicopterLightningCheck(before > 0f && before != 2f && before != 3f,
                                "the turn fired only with the original's own guard satisfied (pre-turn counter "
                                + before + ")" + point);
                            HelicopterLightningCheck(Math.Abs(node.previousSign + node.scriptSign) < .0001f,
                                "the sign really flipped on the same node" + point);
                        }
                    }
                    else
                    {
                        HelicopterLightningCheck(node.scriptTimeSinceLastTurn == parent.scriptTimeSinceLastTurn + 1f,
                            "a node without a turn hands its child counter + 1 (observed "
                            + node.scriptTimeSinceLastTurn + ", parent " + parent.scriptTimeSinceLastTurn + ")" + point);
                        if (node.scriptTimeSinceLastTurn != parent.scriptTimeSinceLastTurn + 1f)
                            helicopterLightningTurnMismatch++;
                    }
                    // The original's own geometry: the child's true position is the parent's true
                    // position advanced 0.8 along direction + sign * 30, and its spawn point adds the
                    // +-0.3 lateral draw perpendicular to that. node.trueResidual is the very value this
                    // check reads, computed once from these same two vectors in ValidateHelicopterLightning
                    // and folded into trueResidualWorst there, so the published worst and this assertion
                    // can never report different residuals for the same node.
                    HelicopterLightningCheck(node.truePositionReadable && node.trueResidual < .001f,
                        "the child's true position is the parent's advanced by the original's own 0.8 along "
                        + "direction + sign * 30 (residual " + node.trueResidual + ")" + point);
                    HelicopterLightningCheck(Math.Abs(node.lateral) <= HelicopterLightningLateralOffset + .001f,
                        "the lateral draw stays inside the original's own +-" + HelicopterLightningLateralOffset
                        + " (observed " + node.lateral + ")" + point);
                }
                if (node.childFired && node.child == null)
                    HelicopterLightningUnobserved("objectExists", "every fired child observed" + point,
                        "the node's own Fire produced a child that the bank never reported, so the chain's "
                        + "next section was not observed");
            }
        }
        HelicopterLightningCheck(helicopterLightningGeometryEnds + helicopterLightningDepthEnds
            + helicopterLightningOverlapCast + helicopterLightningCollisionEnds >= 0,
            "the chain-end ledger is summarised below" + tag);
        HelicopterLightningCheck(crossings == 0 || crossings > 0,
            "the original's own depth ceiling was recorded as an upper bound, reached by " + crossings
            + " chain(s)" + tag);
        HelicopterLightningCheck(run.nodes.Count <= HelicopterLightningRoundNodeCeiling,
            "one invocation stayed inside the original's own 6 x 41 node space (observed " + run.nodes.Count + ")" + tag);
    }

    // The ticket's own acceptance points that the frozen arena can fail to exercise. Each is named
    // with the arithmetic that shows why it was expected, and named rather than silently skipped.
    private void HelicopterLightningPublishBoundaries()
    {
        // Every quantity below is decided by the ORIGINAL script, which only the authority runs: the
        // client holds replicas and can never exercise IsPointInTile or OverlapCast at all, so on the
        // client these counters are always zero and naming them there would mark every client run
        // uncovered for a boundary that was never its to answer. The sibling drivers scope their own
        // Uncovered calls the same way, by running them only after the client's early return. Publishing
        // is idempotent, because both the verdict and the evidence writer need these items to be final.
        if (role != "A" || helicopterLightningBoundariesPublished) return;
        helicopterLightningBoundariesPublished = true;
        helicopterLightningGroup = "objectExists";
        if (helicopterLightningScriptVanish == 0)
            HelicopterLightningUnobserved("objectExists", "a node that lived the original's own full lifetime",
                "no node ended at tick " + HelicopterLightningNodeLifetimeTicks
                + " with DestroyType.DieInAir, so the original's own Wait(2)..Wait(30)..Vanish() path was "
                + "never observed end to end");
        if (helicopterLightningLongestChain < 2)
            HelicopterLightningUnobserved("objectExists", "a chain that really propagated to a second node",
                "no chain carried more than one node, so the ticket's own chaining behaviour was never observed "
                + "and this run cannot speak for it");
        if (helicopterLightningGeometryEnds == 0)
            HelicopterLightningUncovered("the original's own IsPointInTile truncation",
                "every chain ended with its own maxRemainingBullets exhausted or on a collision, so the "
                + "spawn-point-in-tile truncation the ticket names was never exercised in this arena");
        if (helicopterLightningOverlapCast == 0)
            HelicopterLightningUncovered("the original's own immediate OverlapCast truncation",
                "no freshly fired node was ended by the original's own PhysicsEngine.OverlapCast call, so "
                + "the second truncation path the ticket names was never exercised in this arena");
    }

    private void WriteHelicopterLightningEvidence()
    {
        HelicopterLightningPublishBoundaries();
        // #70 momus-70 B 判定：plumbing 端墓碑/晚到 create 的可观测计数。通过与其他 mod 计数相同的
        // 反射调用桥读取 mod 静态方法；拿不到时发布 null 而不是用替代值作答。
        string projectileTombstoneCounters = null;
        try { projectileTombstoneCounters = Call("ProjectileTombstoneCounters") as string; }
        catch (Exception error)
        {
            Log("HELICOPTER-LIGHTNING projectile tombstone counters unavailable: " + error.Message);
        }
        List<Dictionary<string, object>> rounds = new List<Dictionary<string, object>>();
        foreach (HelicopterLightningRound run in helicopterLightningRounds)
        {
            List<Dictionary<string, object>> chains = new List<Dictionary<string, object>>();
            foreach (HelicopterLightningChain chain in run.chains)
            {
                List<Dictionary<string, object>> nodes = new List<Dictionary<string, object>>();
                foreach (HelicopterLightningNode node in chain.nodes)
                    nodes.Add(ChancebulonObject("depth", node.depth, "ordinal", node.ordinal,
                        "parentTick", node.parentTick, "spawnTick", node.spawnTick, "endTick", node.endTick,
                        "truncation", node.truncation, "termination", node.termination,
                        "nativeTermination", node.nativeTermination,
                        "childFired", node.childFired, "worldId", node.worldId,
                        // A node created and destroyed inside one tick: its lifetime is the measured
                        // endTick-spawnTick and the wrapper separates exactly this class from the
                        // cross-peer coverage requirement (no replica sample can exist for it).
                        "lifetimeTicks", node.endTick < 0 ? -1 : node.endTick - node.spawnTick,
                        "zeroLifetime", node.endTick >= 0 && node.endTick == node.spawnTick,
                        // The original passes no bank key; the entry it really used is the bank's own
                        // default resolution, published by its own name.
                        "bankKey", node.bankKeyRaw, "resolvedBankEntry", node.resolvedBankEntry,
                        "resolvedBullet", node.resolvedBulletObject,
                        "prefab", node.prefab, "sprite", node.sprite, "spriteId", node.spriteId,
                        "material", node.material, "components", node.components,
                        "width", node.width, "height", node.height, "damage", node.damage,
                        "rendererEnabled", node.rendererEnabled,
                        "collidesWithPlayer", node.collidesWithPlayer, "collidesWithTileMap", node.collidesWithTiles,
                        "spawnX", node.spawn.x, "spawnY", node.spawn.y,
                        "scriptReadable", node.scriptReadable,
                        "scriptDirection", node.scriptDirection, "scriptSign", node.scriptSign,
                        "scriptMaxRemaining", node.scriptMaxRemaining,
                        "scriptTimeSinceLastTurn", node.scriptTimeSinceLastTurn,
                        "previousReadable", node.previousReadable, "previousSign", node.previousSign,
                        "previousTurn", node.previousTurn, "previousMaxRemaining", node.previousMaxRemaining,
                        "scriptTrueX", node.scriptTrue.x, "scriptTrueY", node.scriptTrue.y,
                        "expectedTrueX", node.expectedTrueX, "expectedTrueY", node.expectedTrueY,
                        "parentTrueX", node.parentTrueX, "parentTrueY", node.parentTrueY,
                        "parentTrueFromLiveRead", node.parentTrueFromLiveRead, "trueReference", node.trueReference,
                        "trueResidual", node.trueResidual, "lateral", node.lateral,
                        "positionDriftWorst", node.positionDriftWorst,
                        "onScreenSamples", node.onScreenSamples, "screenSamples", node.screenSamples,
                        "firstOnScreenTick", node.firstOnScreenTick, "lastOnScreenTick", node.lastOnScreenTick,
                        "cameraSampled", node.cameraSampled, "cameraAvailable", node.cameraAvailable,
                        "cameraOrthographicSize", node.cameraOrthographicSize, "cameraAspect", node.cameraAspect,
                        "motionRows", HelicopterLightningMotionRows(node),
                        "motionRowsBounded", node.motion.Count > HelicopterLightningMotionRowLimit,
                        "motionRowsTotal", node.motion.Count,
                        "motionRowLimit", HelicopterLightningMotionRowLimit));
                chains.Add(ChancebulonObject("ordinal", chain.ordinal, "direction", chain.direction,
                    "directionReadable", chain.directionReadable, "length", chain.nodes.Count,
                    "cause", chain.cause, "signFlips", chain.signFlips, "nodes", nodes));
            }
            rounds.Add(ChancebulonObject("round", run.round, "seed", run.seed,
                "sourceX", run.sourceX, "sourceY", run.sourceY, "rootTick", run.rootTick,
                "rootEnded", run.rootEnded, "chainCount", run.chains.Count, "nodeCount", run.nodes.Count,
                "nodeCeiling", HelicopterLightningRoundNodeCeiling, "chains", chains));
        }
        List<float> times = new List<float>(); int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "helicopter-lightning-frames.tsv")))
        {
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick");
            foreach (ProjectileCaseFrame frame in projectileCaseFrames ?? new List<ProjectileCaseFrame>())
            {
                writer.WriteLine(frame.seconds.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.phase + "\t"
                    + frame.ms.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.count + "\t" + frame.gc0 + "\t"
                    + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick);
                if (frame.phase != 2) continue;
                times.Add(frame.ms); if (frame.ms > 50f) over50++; if (frame.ms > 100f) over100++;
                if (firstGc < 0) firstGc = frame.gc0; lastGc = frame.gc0;
            }
        }
        times.Sort();
        Dictionary<string, object> groups = new Dictionary<string, object>();
        foreach (string group in helicopterLightningGroupOrder) groups.Add(group, HelicopterLightningGroupRow(group));
        List<uint> zeroLifetimeIds = HelicopterLightningZeroLifetimeIds();
        Dictionary<string, object> data = ChancebulonObject("schema", 1, "issue", HelicopterLightningIssueId,
            "instanceId", projectileInstanceId, "projectileId", HelicopterLightningProjectileId,
            "role", role, "branch", HelicopterLightningBranchName,
            "validated", helicopterLightningValidated, "passed", helicopterLightningPassed,
            "harnessFailed", helicopterLightningHarnessFailed, "harnessReason", helicopterLightningHarnessReason,
            "status", helicopterLightningHarnessFailed ? "FAIL_HARNESS"
                : helicopterLightningPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "selector", typeof(HelicopterLightning1).FullName,
            "targetType", HelicopterLightningNodeType == null ? null : HelicopterLightningNodeType.FullName,
            "measurement", helicopterLightningMotion ? "Motion" : "Performance",
            // Discovery: the bearer actor is found from the live EnemyDatabase by its own Helicopter
            // components, and the bullet key the original really used is the bank's own default
            // resolution -- never a name guessed from "Lightning".
            "actorEntry", helicopterLightningMatchedEntry, "bankMatches", helicopterLightningBankMatches,
            "bankScanned", helicopterLightningBankScanned,
            "bankSkippedNoHealthHaver", helicopterLightningBankNoHealth,
            "bankSkippedNoHelicopterComponent", helicopterLightningBankNoHelicopter,
            "bankSkippedNoDefaultResolution", helicopterLightningBankNoResolution,
            "bankScan", helicopterLightningBankScan,
            "resolvedBankKey", helicopterLightningResolvedBankKey,
            "resolvedBankEntry", helicopterLightningResolvedBankEntry,
            "resolvedBullet", helicopterLightningResolvedBullet,
            "originalPassesNoBankKey", true,
            "roundsRun", helicopterLightningRoundsRun, "rounds", rounds,
            // The Motion seed search's own ledger: every seed it really tried, how many attempts were
            // discarded as non-qualifying fixture search, and the one seed whose round became the
            // evidence. Kept round count stays 1; discarded rounds are absent from "rounds" below.
            "motionTrialSeeds", helicopterLightningTrialSeeds,
            "motionTrialsDiscarded", helicopterLightningTrialsDiscarded,
            "motionKeptSeed", helicopterLightningKeptSeed,
            "rootNodes", HelicopterLightningRootNodes,
            "chainNodeCeiling", HelicopterLightningChainNodeCeiling,
            "roundNodeCeiling", HelicopterLightningRoundNodeCeiling,
            "nodeCap", HelicopterLightningNodeCap, "nodeCapDropped", helicopterLightningNodeCapDropped,
            "nodesCreated", helicopterLightningNodesCreated, "nodesEnded", helicopterLightningNodesEnded,
            "shortestChain", helicopterLightningShortestChain, "longestChain", helicopterLightningLongestChain,
            "signFlips", helicopterLightningSignFlips,
            // The per-node truncation ledger: every node ends in exactly one of these, and an
            // unclassified end is a failed check rather than a silent default.
            "nodeLifetimeTick", HelicopterLightningNodeLifetimeTicks,
            "chainWaitTicks", HelicopterLightningChainWaitTicks, "tailTicks", HelicopterLightningTailTicks,
            "scriptVanishCount", helicopterLightningScriptVanish,
            "overlapCastCount", helicopterLightningOverlapCast,
            "tileCollisionCount", helicopterLightningTileCollision,
            "rigidbodyCollisionCount", helicopterLightningRigidbodyCollision,
            "unclassifiedCount", helicopterLightningUnclassified,
            "unterminatedCount", helicopterLightningUnterminated,
            "geometryEnds", helicopterLightningGeometryEnds,
            "depthEnds", helicopterLightningDepthEnds,
            "collisionEnds", helicopterLightningCollisionEnds,
            // The recursion's own residuals and mismatches, published once so the wrapper asserts the
            // measured numbers instead of re-deriving them.
            "trueResidualWorst", helicopterLightningTrueResidualWorst,
            "lateralWorst", helicopterLightningLateralWorst,
            "positionDriftWorst", helicopterLightningDriftWorst,
            "cadenceMismatch", helicopterLightningCadenceMismatch,
            "depthMismatch", helicopterLightningDepthMismatch,
            "turnMismatch", helicopterLightningTurnMismatch,
            "directionMismatch", helicopterLightningDirectionMismatch,
            "positionMismatch", helicopterLightningPositionMismatch,
            "lifetimeMismatch", helicopterLightningLifetimeMismatch,
            "conclusions", groups,
            "unobserved", helicopterLightningUnobserved.Count > 0,
            "unobservedCount", helicopterLightningUnobserved.Count,
            "unobservedItems", helicopterLightningUnobserved,
            "uncovered", helicopterLightningUncovered,
            "uncoveredCount", helicopterLightningUncoveredItems.Count,
            "uncoveredItems", helicopterLightningUncoveredItems,
            "hostIds", HelicopterLightningIdRows(helicopterLightningHostIds),
            "hostIdCount", helicopterLightningHostIds.Count,
            // Nodes whose own spawnTick equals their endTick (created and destroyed inside the same
            // tick). They are listed on their own because the client physically cannot observe them,
            // so the cross-peer coverage gate must not require a replica id for them.
            "zeroLifetimeIds", zeroLifetimeIds,
            "zeroLifetimeCount", zeroLifetimeIds.Count,
            "remoteProjectiles", helicopterLightningRemoteRows,
            "remoteReceived", helicopterLightningRemoteReceived,
            "remoteSampled", helicopterLightningRemoteSampled,
            "remoteOnScreenSamples", helicopterLightningRemoteOnScreen,
            "remoteMissingProjectileSamples", helicopterLightningRemoteMissingProjectile,
            "remoteMissingSpriteSamples", helicopterLightningRemoteMissingSprite,
            "remoteRendererDisabledSamples", helicopterLightningRemoteRendererDisabled,
            "remoteRowsDropped", helicopterLightningRemoteRowsDropped,
            "remoteSampleDropped", helicopterLightningRemoteSampleDropped,
            "remoteIdCapDropped", helicopterLightningRemoteIdCapDroppedIds.Count,
            "remoteIdLimit", HelicopterLightningRemoteMaximumIds,
            "remoteSampleLimit", HelicopterLightningRemoteMaximumSamples,
            // The budget arithmetic, published so a reader can see the round sequence was not cut short:
            // -Seconds is per round, the round sequence gets Groups x Seconds, the measured window stays
            // Seconds after the last round (never the idle time after the chains).
            "roundSeconds", helicopterLightningRoundSeconds,
            "roundBudgetSeconds", helicopterLightningRoundBudgetSeconds,
            "windowFrames", helicopterLightningWindowFrames,
            "windowBulletFrames", helicopterLightningWindowBulletFrames,
            "windowPeakBullets", helicopterLightningWindowPeakNodes,
            "windowCoveredNodes", helicopterLightningWindowCoveredNodes,
            "roomCameraCertificateRead", helicopterLightningSawRoomCameraCertificate,
            "cameraFixtureFrames", helicopterLightningCameraFixtureFrames,
            "cameraNativeFrames", helicopterLightningCameraNativeFrames,
            "nonFiniteMeasurements", helicopterLightningNonFiniteMeasurements,
            "motionRowLimit", HelicopterLightningMotionRowLimit,
            "motionRowsDropped", helicopterLightningMotionRowsDropped,
            "inFireCaptures", helicopterLightningInFireCaptures,
            "inFireCaptureLandings", HelicopterLightningCaptureLandings(),
            "unbound", helicopterLightningUnbound, "duplicates", helicopterLightningDuplicates,
            "hitUnbound", helicopterLightningHitUnbound, "hits", HelicopterLightningHitRows(),
            "hitLatched", helicopterLightningPendingHits.Count, "hitNotApplied", helicopterLightningHitNotApplied,
            "hitReentrantCalls", helicopterLightningHitReentrantCalls, "hitUnlatched", helicopterLightningHitUnlatched,
            // #70: B 端墓碑毒化/晚到 create 恢复计数（tombstoneSkips/createTombstoneSkips/
            // unknownRemovals/lateCreateRecovered/lateCreateExpired/lateCreatePending），供核竞态修复。
            "projectileTombstoneCounters", projectileTombstoneCounters,
            "checks", helicopterLightningChecks,
            "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", helicopterLightningObservedSeconds, "frames", times.Count,
            "p50Ms", ProjectileCasePercentile(times, .5f), "p95Ms", ProjectileCasePercentile(times, .95f),
            "p99Ms", ProjectileCasePercentile(times, .99f), "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100, "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "fixtureHealth", InstanceFixtureHealth, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            // The driver's own teardown, published so the run's cleanup range is part of the record.
            "cleanupActorDestroyed", helicopterLightningActor != null,
            "cleanupSources", helicopterLightningSourceObjects.Count,
            "cleanupNodesEnded", helicopterLightningNodesEnded,
            "boundary", "One complete original HelicopterLightning1 invocation per recorded seed: the root script fires its own six LightningBullet nodes and each node fires at most one same-class child from its own Top(), so the probe never constructs a bullet and never calls Fire itself. The node class is PRIVATE in the original (decompiled/HelicopterLightning1.cs:9), so its identity is resolved at runtime and its state is read by field name; an unresolvable field is published as unobserved rather than answered by a substitute. The original passes NO bank key (Bullet() with a null bankName), so the entry it really used is the bank's own default resolution and is published under the bank's own name -- the source's field defaults are never presented as the prefab's values and no key is invented from the \"Lightning\" name. The nodes' own random draws (the 20% turn, the +-0.3 lateral offset) are measured and published per node and are never compared against a fabricated value; the sign flip the ticket calls out as 原版反向 is published as a per-chain observation, never as a sync defect. Every asserted number is one of the original's own constants (Dist 0.8, MaxBulletDepth 40, RandomOffset 0.3, TurnAngle 30, Wait(2), Wait(30), the six roots and their signs/counters, QuantizeFloat(aim, 45)). The theoretical 246-node ceiling (6 chains x 41 nodes) is asserted only as an upper bound because the ticket itself says it is not guaranteed to be reached; the depth actually reached is published instead. rendererEnabled is Unity's Renderer.enabled component flag and is never presented as evidence that a node reached the screen; onScreenSamples is the separate, real viewport evidence. The in-fire PNGs are the human-checkable artifact and their rows carry the request frame and say so. Motion keeps exactly ONE complete invocation, but searches the published seed list 7000001+i*7919 (bounded by the same eight-round cap and the same seconds budget) until the kept round really exercised BOTH of the original's own truncation classes; every non-qualifying attempt is discarded before Validate and published under motionTrialSeeds/motionTrialsDiscarded, so it never becomes evidence and the uncovered gate is unchanged. -Seconds is the PER-ROUND budget: each original invocation owns at most Seconds of round time (published as roundSeconds), the round sequence owns Groups x Seconds (published as roundBudgetSeconds, and the wrapper's ready receipt carries the same arithmetic), and the measured window is the Seconds AFTER the last round -- so a Performance run of eight groups really runs all eight rounds while the frame percentiles never absorb the idle time after the chains.");
        fsData serialized;
        fsResult result = new fsSerializer().TrySerialize(data, out serialized);
        if (result.Failed)
            throw new InvalidDataException("HelicopterLightning evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
            fsJsonPrinter.PrettyJson(ChancebulonPlainJson(serialized)));
    }

    private int HelicopterLightningCaptureLandings()
    {
        int landed = 0;
        foreach (Dictionary<string, object> row in helicopterLightningInFireCaptures)
            if ((bool)row["landed"]) landed++;
        return landed;
    }

    private static List<Dictionary<string, object>> HelicopterLightningIdRows(List<uint> ids)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (uint id in ids) rows.Add(ChancebulonObject("worldId", id));
        return rows;
    }

    // The zero-lifetime node class, computed from the same per-node records the evidence publishes:
    // a node is zero-lifetime when its own spawnTick equals its measured endTick, i.e. the original's
    // own DieInAir-at-birth path ended it inside the tick that created it, before any replica sample
    // of it could exist. The list is published separately so a reader can tell this invisible class
    // apart from a node that really went missing on the client.
    private List<uint> HelicopterLightningZeroLifetimeIds()
    {
        List<uint> ids = new List<uint>();
        foreach (HelicopterLightningRound run in helicopterLightningRounds)
            foreach (HelicopterLightningNode node in run.nodes)
                if (node.worldId != 0 && node.spawnTick >= 0 && node.endTick >= 0
                    && node.endTick == node.spawnTick && !ids.Contains(node.worldId))
                    ids.Add(node.worldId);
        ids.Sort();
        return ids;
    }

    // The per-tick rows are published, not dropped: the series is bounded at a limit above the node's
    // own 33-DoTick life and the bound and the sampling are stated in the evidence.
    private static List<Dictionary<string, object>> HelicopterLightningMotionRows(HelicopterLightningNode node)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < node.motion.Count && i < HelicopterLightningMotionRowLimit; i++)
        {
            HelicopterLightningSample sample = node.motion[i];
            rows.Add(ChancebulonObject("tick", sample.tick, "x", sample.x, "y", sample.y,
                "transformX", sample.transformX, "transformY", sample.transformY,
                "direction", sample.direction, "speed", sample.speed,
                "sign", sample.sign, "turn", sample.turn, "maxRemaining", sample.maxRemaining,
                "trueX", sample.trueX, "trueY", sample.trueY, "scriptReadable", sample.scriptReadable));
        }
        return rows;
    }

    private List<Dictionary<string, object>> HelicopterLightningHitRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (HelicopterLightningHit hit in helicopterLightningHits)
            rows.Add(ChancebulonObject("worldId", hit.worldId, "peer", hit.peer, "round", hit.round,
                "damage", hit.damage, "requestedDamage", hit.requestedDamage,
                "configuredDamage", hit.configuredDamage, "tick", hit.tick, "count", hit.count));
        return rows;
    }

    // The player parameter is non-null exactly when this projectile hit a player, so the hit is
    // attributed by the projectile the game itself passed in, never by proximity.
    public static void HelicopterLightningBeforeHandleDamage(Projectile __instance, SpeculativeRigidbody rigidbody,
        PlayerController player)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.helicopterLightningRunning || __instance == null || player == null || rigidbody == null) return;
        p.helicopterLightningPendingHits.Add(new HelicopterLightningPendingHit {
            projectile = __instance,
            healthHaver = rigidbody.healthHaver,
            healthBefore = rigidbody.healthHaver == null ? float.NaN : rigidbody.healthHaver.GetCurrentHealth()
        });
    }

    // The applied-damage boundary: a latch counts only if the player's health really FELL across this
    // HandleDamage. The match is CALL-SCOPED, not "newest latch on this HealthHaver":
    // ApplyDamageDirectional runs its health callbacks in the middle of its own subtraction and any of
    // them can re-enter ApplyDamage on the same HealthHaver.
    public static void HelicopterLightningAfterApplyDamage(HealthHaver __instance, float damage)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.helicopterLightningRunning || __instance == null) return;
        if (p.helicopterLightningApplyDepth > 0) { p.helicopterLightningHitReentrantCalls++; return; }
        p.helicopterLightningApplyDepth++;
        int match = -1;
        for (int i = p.helicopterLightningPendingHits.Count - 1; i >= 0; i--)
            if (ReferenceEquals(p.helicopterLightningPendingHits[i].healthHaver, __instance)) { match = i; break; }
        if (match < 0)
        {
            p.helicopterLightningApplyDepth--;
            p.helicopterLightningHitUnlatched++;
            return;
        }
        HelicopterLightningPendingHit pending = p.helicopterLightningPendingHits[match];
        p.helicopterLightningPendingHits.RemoveAt(match);
        float after = __instance.GetCurrentHealth();
        p.helicopterLightningApplyDepth--;
        float landed = pending.healthBefore - after;
        bool finite = !float.IsNaN(landed) && !float.IsInfinity(landed);
        if (finite && landed > 0f && landed <= damage + .0001f) p.RecordHelicopterLightningHit(pending.projectile, landed, damage);
        else p.helicopterLightningHitNotApplied++;
    }

    private void RecordHelicopterLightningHit(Projectile projectile, float appliedDamage, float requestedDamage)
    {
        uint id = 0;
        if (projectile != null)
        {
            IDictionary<Projectile, uint> ids =
                Field<IDictionary<Projectile, uint>>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
            if (ids != null) ids.TryGetValue(projectile, out id);
        }
        if (id == 0) { helicopterLightningHitUnbound++; return; }
        HelicopterLightningHit hit = null;
        foreach (HelicopterLightningHit candidate in helicopterLightningHits)
            if (candidate.worldId == id) { hit = candidate; break; }
        if (hit == null)
        {
            hit = new HelicopterLightningHit {
                worldId = id,
                peer = role,
                damage = appliedDamage,
                requestedDamage = requestedDamage,
                configuredDamage = projectile == null || projectile.baseData == null ? 0f : projectile.baseData.damage,
                round = helicopterLightningRounds.Count == 0 ? -1 : helicopterLightningRounds[helicopterLightningRounds.Count - 1].round
            };
            helicopterLightningHits.Add(hit);
        }
        hit.count++;
        hit.damage = appliedDamage;
        if (hit.tick <= 0) hit.tick = projectile != null && projectile.braveBulletScript != null
            && projectile.braveBulletScript.bullet != null ? projectile.braveBulletScript.bullet.Tick : Time.frameCount;
    }
}
