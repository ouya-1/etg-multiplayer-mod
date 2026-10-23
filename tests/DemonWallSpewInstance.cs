// #69 (pattern ticket): the original DemonWallSpew1 concurrent wall rows and multi-muzzle waves.
//   entry id  PATTERN-BOSS-DEMONWALL-SPEW
//   test id   demonwall-spew-pattern  (published as testId)
//   instance  demonwall-spew-wall     (this driver's admitted instance id)
// The instance id is the record file's stem because run_real_play_probe.ps1 resolves
// `tests/projectile-instances/<ProjectileInstance>.json` from it; the ticket's own test id is
// published in the evidence as testId so the two names are never read one for the other.
//
// Contract: docs/current/w1-tickets-20261017/issue-69.md and
// docs/current/purple-wizard-driver-contract-20261017.md, whose sections 2-8 apply with the source
// script (DemonWallSpew1), the per-ticket acceptance points and the two bank keys (spew / wave)
// substituted. Nothing here re-implements a trajectory: the real DemonWallSpew1 is instantiated as
// a real BulletScriptSource on the real AIBulletBank that carries the source's own bank keys and its
// own named muzzle transforms, and every number below is read off the objects the original created.
//
// Binding, read from the decompiled runtime rather than assumed:
//   * DemonWallSpew1.Top starts FireWall(sign) and FireWaves(index) with StartTask, then Waits 110.
//     Both sub-tasks are appended to the root bullet's own task list while DoTick is iterating it
//     (Bullet.DoTick: `for (i = 0; i < m_tasks.Count; i++)`), so BOTH fire their first row/group on
//     the same root tick the round starts on, and neither one waits for the other. That shared tick
//     is asserted below, not assumed.
//   * Task.Tick stores Wait(d) as `m_wait = d - 1` and only re-enters the enumerator on the tick it
//     finds m_wait == 0, so a Wait(d) after a fire on tick t fires again on tick t + d (d >= 0).
//   * Bullet.Fire is synchronous: it calls BulletManager.BulletSpawnedHandler, which raises
//     AIBulletBank.OnBulletSpawned, from inside the script's own Fire call. The spawn order a run
//     records is therefore exactly the script's Fire order, which is how the 5-bullet fan is told
//     apart from the optional 6th aimed bullet inside one group (the script fires the fan first and
//     the conditional bullet after it, at the same root tick, from the same muzzle).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Brave.BulletScript;
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    // The admitted instance id: the record file's stem (the runner resolves
    // projectile-instances/<id>.json), and the ticket's own test id, both published.
    private const string DemonWallSpewInstanceId = "demonwall-spew-wall";
    private const string DemonWallSpewTestId = "demonwall-spew-pattern";
    private const string DemonWallSpewProjectilePatternId = "PATTERN-BOSS-DEMONWALL-SPEW";
    // The two real bank keys the original root dereferences through Bullet(bankName).
    private const string DemonWallSpewWallBankKey = "spew";
    private const string DemonWallSpewWaveBankKey = "wave";

    // DemonWallSpew1 root constants (decompiled/DemonWallSpew1.cs, Top/FireWall/FireWaves).
    private const int DemonWallSpewRounds = 4;
    private const int DemonWallSpewRoundTicks = 110;
    private const int DemonWallSpewWallRowsPerRound = 4;
    private const int DemonWallSpewWallRowTicks = 12;
    private const int DemonWallSpewWallWideRow = 12;
    private const int DemonWallSpewWallNarrowRow = 11;
    private const int DemonWallSpewWallPerRound =
        DemonWallSpewWallWideRow + DemonWallSpewWallNarrowRow + DemonWallSpewWallWideRow + DemonWallSpewWallNarrowRow;
    private const int DemonWallSpewWallPerRun = DemonWallSpewWallPerRound * DemonWallSpewRounds;
    private const int DemonWallSpewWaveGroupsPerRound = 3;
    private const int DemonWallSpewWaveGroupTicks = 40;
    private const int DemonWallSpewFanBullets = 5;
    private const int DemonWallSpewWaveGroupsPerRun = DemonWallSpewWaveGroupsPerRound * DemonWallSpewRounds;
    private const int DemonWallSpewWaveFixedPerRun = DemonWallSpewFanBullets * DemonWallSpewWaveGroupsPerRun;
    private const int DemonWallSpewConditionalPerRun = DemonWallSpewWaveGroupsPerRun;
    private const int DemonWallSpewFixedPerRun = DemonWallSpewWallPerRun + DemonWallSpewWaveFixedPerRun;

    // FireWall: Offset(sign * SubdivideArc(2, 9.5, 12, j, offset), 0, 0, ""), Direction(-90), Speed(7).
    private const float DemonWallSpewWallArcStart = 2f;
    private const float DemonWallSpewWallArcSweep = 9.5f;
    private const float DemonWallSpewWallDirection = -90f;
    // FireWaves: Offset(muzzle), Direction(SubdivideArc(-115, 50, 5, j)), Speed(7).
    private const float DemonWallSpewWaveArcStart = -115f;
    private const float DemonWallSpewWaveArcSweep = 50f;
    private const float DemonWallSpewSpeed = 7f;
    // The conditional extra bullet: Random.value < 0.333f && AbsAngleBetween(-90, aimDirection) < 45f.
    private const float DemonWallSpewConditionalChance = .333f;
    private const float DemonWallSpewAimWindow = 45f;

    // The run's own task schedule ends after the fourth Wait(110); the bullets it fired fly on past
    // that tick, which is exactly why the root's tick is never used as a bullet lifetime below.
    private const float DemonWallSpewRoundSeconds = 16f;
    private const float DemonWallSpewMotionTolerance = .02f;
    // A child bullet inherits the script's local time, which is one native tick per 1/60 s at the
    // probe's fixed 60 frames per second, so a node's whole flight is bounded by the arena it flies in.
    private const int DemonWallSpewMotionRowsPerNode = 600;
    private const int DemonWallSpewMaxSeeds = 32;
    private const int DemonWallSpewInFireCaptureLimit = 3;
    private const float DemonWallSpewInFireCaptureSpacing = 4f;

    // Bounded collections. Every bound below is derived from the real worst case of this ticket and
    // every overflow is counted and published; none of them is a silent skip.
    //
    // Node table: one invocation fires 46 wall bullets per round * 4 rounds + 5 bullets per group *
    // 3 groups per round * 4 rounds + at most one conditional bullet per group * 12 groups
    // = 184 + 60 + 12 = 256 children. The wrapper admits at most 64 groups
    // (ValidateRange(1,64) on -Groups), so the worst admitted run is 256 * 64 = 16384 nodes. The cap
    // is 32768 = 2 * 16384, i.e. that worst case with a full doubling of margin (which also covers a
    // second driver family reusing this table). See DemonWallSpewNodeDroppedIds.
    private const int DemonWallSpewRemoteMaximumIds = 32768;
    private const int DemonWallSpewRemoteMaximumSamples = 2400;
    private const int DemonWallSpewMaximumNodes = 32768;

    private bool DemonWallSpewMode
    {
        get { return string.Equals(projectileInstanceId, DemonWallSpewInstanceId, StringComparison.Ordinal); }
    }

    // The argument reader used by this driver. Every argument it reads is optional at the source
    // level so a missing runner wiring shows up as a published fallback instead of an exception far
    // from its cause; the resolved values are published in the evidence and the wrapper refuses a
    // measurement it did not ask for.
    private string DemonWallSpewArg(string name, string fallback)
    {
        string value = Arg(name);
        return string.IsNullOrEmpty(value) ? fallback : value;
    }

    private sealed class DemonWallSpewSample
    {
        public int tick;
        public float x, y, direction, speed;
    }

    private sealed class DemonWallSpewNode
    {
        public Bullet bullet;
        public Projectile projectile;
        public DemonWallSpewRun run;
        public DemonWallSpewWallRow row;
        public DemonWallSpewWaveGroup group;
        public string family, bankKey, muzzle, prefab, sprite, material, components, termination, nativeTermination;
        public int ordinal, runIndex, fireTick, spriteId, endTick = -1, sampledTicks, samples;
        public uint worldId;
        public float direction, speed, damage, width, height;
        public float offsetX, offsetY, offsetRotation;
        public float transformX, transformY, transformRotation;
        public float aimDirection;
        public bool aimWithinWindow;
        public bool suppressVfx;
        public int groupIndex = -1;
        public bool conditional;
        public bool hitsPlayer, hitsTiles, rendererEnabled;
        public Vector2 origin;
        public int firstMovedTick = -1, staticSamples;
        public int anchorTick = -1, anchorNextTick = -1;
        public float anchorResidual, anchorNextResidual;
        public bool spawnMatchesOffset, spawnMatchesMuzzle;
        public int onScreenSamples, screenSamples, firstOnScreenTick = -1, lastOnScreenTick = -1;
        public bool cameraSampled, cameraAvailable;
        public float cameraOrthographicSize, cameraAspect;
        public Vector3 cameraPosition;
        public int motionSamplesDropped;
        public readonly List<DemonWallSpewSample> motion = new List<DemonWallSpewSample>();
    }

    private sealed class DemonWallSpewWallRow
    {
        public int ordinal, round, fireTick;
        public float sign, offsetOriginX, offsetOriginY;
        public bool offset;
        public int expectedCount;
        public readonly List<DemonWallSpewNode> nodes = new List<DemonWallSpewNode>();
    }

    private sealed class DemonWallSpewWaveGroup
    {
        public int ordinal, round, fireTick;
        public string muzzle;
        public float muzzleX, muzzleY, muzzleRotation;
        public float aimDirection, aimExpected;
        public bool aimWithinWindow;
        public readonly List<DemonWallSpewNode> nodes = new List<DemonWallSpewNode>();
    }

    private sealed class DemonWallSpewRun
    {
        public int round, seed;
        public float originX, originY;
        public int rootEndTick = -1;
        public bool rootEnded;
        public bool targetPresent;
        public int wallNodes, waveFixedNodes, waveConditionalNodes;
        public int unbound;
        public readonly List<DemonWallSpewNode> nodes = new List<DemonWallSpewNode>();
        public readonly List<DemonWallSpewWallRow> wallRows = new List<DemonWallSpewWallRow>();
        public readonly List<DemonWallSpewWaveGroup> waveGroups = new List<DemonWallSpewWaveGroup>();
    }

    private readonly Dictionary<Bullet, DemonWallSpewNode> demonWallSpewNodes = new Dictionary<Bullet, DemonWallSpewNode>();
    private readonly Dictionary<Transform, DemonWallSpewRun> demonWallSpewSources = new Dictionary<Transform, DemonWallSpewRun>();
    private readonly List<DemonWallSpewRun> demonWallSpewRuns = new List<DemonWallSpewRun>();
    private readonly List<DemonWallSpewNode> demonWallSpewNodeList = new List<DemonWallSpewNode>();
    private readonly List<DemonWallSpewNode> demonWallSpewNodeDroppedIds = new List<DemonWallSpewNode>();
    private readonly List<GameObject> demonWallSpewSourceObjects = new List<GameObject>();
    private readonly List<Dictionary<string, object>> demonWallSpewChecks = new List<Dictionary<string, object>>();
    private readonly List<string> demonWallSpewBankScan = new List<string>();
    private List<DemonWallSpewNode> demonWallSpewPending = new List<DemonWallSpewNode>();
    private BulletScriptSource demonWallSpewInitializing;
    private DemonWallSpewRun demonWallSpewPendingRun;
    private int demonWallSpewFiringTick = -1;
    private float demonWallSpewFiringOriginX, demonWallSpewFiringOriginY;
    private string demonWallSpewFiringMuzzle, demonWallSpewFiringBankKey;
    private bool demonWallSpewFiringSuppressVfx;
    private float demonWallSpewFiringOffsetX, demonWallSpewFiringOffsetY, demonWallSpewFiringOffsetRotation;
    private float demonWallSpewFiringTransformX, demonWallSpewFiringTransformY, demonWallSpewFiringTransformRotation;
    private float demonWallSpewFiringAim = float.NaN;
    private AIActor demonWallSpewActor;
    private AIActor demonWallSpewPrefabToSpawn;
    private AIBulletBank demonWallSpewBank;
    private string demonWallSpewMatchedEntry, demonWallSpewHarnessReason;
    private int demonWallSpewBankMatches, demonWallSpewBankScanned, demonWallSpewBankNoHealth, demonWallSpewBankMissingTransforms;
    private bool demonWallSpewRunning, demonWallSpewMotion, demonWallSpewValidated, demonWallSpewPassed, demonWallSpewHarnessFailed;
    private bool demonWallSpewUncovered;
    private readonly List<string> demonWallSpewUncoveredItems = new List<string>();
    private int demonWallSpewNodeDrops, demonWallSpewDuplicates, demonWallSpewSeedsTried;
    // A native spawn that could not be bound: either no recorded invocation owned its root transform,
    // or its bank key was neither of the original's two. Counted at the spawn hook and asserted == 0
    // for the host in ValidateDemonWallSpew, never silently dropped.
    private int demonWallSpewUnbound;
    private float demonWallSpewStarted, demonWallSpewObservedSeconds;
    private bool demonWallSpewConditionalObserved;
    private bool demonWallSpewControllerPresent;
    private bool demonWallSpewAimArgPresent, demonWallSpewCountArgPresent;
    private int demonWallSpewCameraManualFrames;
    private readonly List<Dictionary<string, object>> demonWallSpewHealthRows = new List<Dictionary<string, object>>();
    private readonly Dictionary<string, List<Dictionary<string, object>>> demonWallSpewGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<string> demonWallSpewUnobserved = new List<string>();
    private readonly List<string> demonWallSpewGroupOrder =
        new List<string>(new string[] { "objectExists", "screenVisible", "peersSync", "performance" });
    private readonly List<Dictionary<string, object>> demonWallSpewRemoteRows = new List<Dictionary<string, object>>();
    private readonly List<uint> demonWallSpewHostIds = new List<uint>();
    private int demonWallSpewRemoteReceived, demonWallSpewRemoteMissingProjectile, demonWallSpewRemoteMissingSprite;
    private int demonWallSpewRemoteRendererDisabled, demonWallSpewRemoteOnScreen, demonWallSpewRemoteSampled;
    private int demonWallSpewRemoteRowsDropped, demonWallSpewRemoteSeriesDropped;
    // Distinct from demonWallSpewRemoteRowsDropped: that counter also counts the per-replica
    // position-series bound, which a healthy run hits constantly, so it cannot answer "was the
    // client's id list complete". Only ids refused by the id cap are listed here.
    private readonly List<uint> demonWallSpewRemoteIdCapDroppedIds = new List<uint>();
    private int demonWallSpewNonFiniteMeasurements;
    private int demonWallSpewWindowFrames, demonWallSpewWindowBulletFrames, demonWallSpewWindowPeakBullets;
    private bool demonWallSpewRunCoveredWindow;
    private readonly List<Dictionary<string, object>> demonWallSpewInFireCaptures = new List<Dictionary<string, object>>();
    private float demonWallSpewNextCaptureAt;
    private bool demonWallSpewSawRoomCameraCertificate;
    private int demonWallSpewCameraFixtureFrames, demonWallSpewCameraNativeFrames;
    private bool demonWallSpewCaptureRequested;
    private int demonWallSpewCaptureFailed;
    private int demonWallSpewMotionDropped;

    private void InstallDemonWallSpewDiagnostics(Harmony observation)
    {
        if (!DemonWallSpewMode) return;
        // BulletScriptSource.Initialize assigns RootTransform before it calls Bullet.Initialize, so
        // this prefix can bind the run to the source transform before the script's first tick.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Initialize"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "DemonWallSpewBeforeInitialize"));
        // The Fire prefix reads the fire instant itself: the root's own tick, the offset the script
        // passed, the muzzle transform's world position/rotation and -- for wave fires -- the exact
        // aim direction the original's own GetAimDirection call returns, which is what its
        // `AbsAngleBetween(-90, aimDirection) < 45` test is made of.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Fire",
                new Type[] { typeof(Offset), typeof(Direction), typeof(Speed), typeof(Bullet) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "DemonWallSpewBeforeFire"));
        observation.Patch(AccessTools.Method(typeof(AIBulletBank), "DestroyBullet", new Type[] { typeof(Bullet), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "DemonWallSpewBeforeVanish"));
        observation.Patch(AccessTools.Method(typeof(BulletScriptBehavior), "HandleBulletDestruction",
                new Type[] { typeof(Bullet.DestroyType), typeof(SpeculativeRigidbody), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "DemonWallSpewBeforeTermination"));
        observation.Patch(AccessTools.Method(typeof(Bullet), "DoTick"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "DemonWallSpewAfterTick"));
    }

    public static void DemonWallSpewBeforeInitialize(Bullet __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.demonWallSpewRunning || p.demonWallSpewInitializing == null
            || p.demonWallSpewPendingRun == null) return;
        if (__instance.GetType() != typeof(DemonWallSpew1)) return;
        p.demonWallSpewSources[p.demonWallSpewInitializing.transform] = p.demonWallSpewPendingRun;
        p.demonWallSpewPendingRun.originX = __instance.Position.x;
        p.demonWallSpewPendingRun.originY = __instance.Position.y;
        // The root's own tick counter starts at 1 on its first DoTick; the round schedule below is
        // anchored on that counter, so the very first observed tick is published as the anchor.
        p.Log("DEMONWALL-SPEW-INIT rounded origin=" + __instance.Position.x.ToString("R", CultureInfo.InvariantCulture)
            + "," + __instance.Position.y.ToString("R", CultureInfo.InvariantCulture)
            + " rootTransform=" + (__instance.RootTransform == null ? "null" : __instance.RootTransform.name));
    }

    public static void DemonWallSpewBeforeFire(Bullet __instance, Offset offset, Direction direction, Speed speed, Bullet bullet)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.demonWallSpewRunning) return;
        if (__instance == null || __instance.GetType() != typeof(DemonWallSpew1)) return;
        DemonWallSpewRun run = null;
        if (__instance.RootTransform != null) p.demonWallSpewSources.TryGetValue(__instance.RootTransform, out run);
        if (run == null) return;
        p.demonWallSpewFiringTick = __instance.Tick;
        p.demonWallSpewFiringOriginX = __instance.Position.x;
        p.demonWallSpewFiringOriginY = __instance.Position.y;
        p.demonWallSpewFiringBankKey = bullet == null ? null : bullet.BankName;
        p.demonWallSpewFiringSuppressVfx = bullet != null && bullet.SuppressVfx;
        p.demonWallSpewFiringMuzzle = offset == null ? null : offset.transform;
        p.demonWallSpewFiringOffsetX = offset == null ? 0f : offset.x;
        p.demonWallSpewFiringOffsetY = offset == null ? 0f : offset.y;
        p.demonWallSpewFiringOffsetRotation = offset == null ? 0f : offset.rotation;
        p.demonWallSpewFiringTransformX = float.NaN;
        p.demonWallSpewFiringTransformY = float.NaN;
        p.demonWallSpewFiringTransformRotation = float.NaN;
        p.demonWallSpewFiringAim = float.NaN;
        if (!string.IsNullOrEmpty(p.demonWallSpewFiringMuzzle) && p.demonWallSpewBank != null)
        {
            // Read at the fire instant through the original's own bank accessors, so the recorded
            // muzzle geometry is the geometry the script itself used for this Fire call.
            Vector2 point = p.demonWallSpewBank.TransformOffset(__instance.Position, p.demonWallSpewFiringMuzzle);
            p.demonWallSpewFiringTransformX = point.x;
            p.demonWallSpewFiringTransformY = point.y;
            p.demonWallSpewFiringTransformRotation = p.demonWallSpewBank.GetTransformRotation(p.demonWallSpewFiringMuzzle);
            // Bullet.GetAimDirection(string) is the original's own public method: calling it here
            // reproduces the value the script itself computes one line above its Fire call.
            p.demonWallSpewFiringAim = __instance.GetAimDirection(p.demonWallSpewFiringMuzzle);
        }
        // The pending list is a stack of the Fires whose spawn callbacks have not run yet. Fire is
        // synchronous, so by the time the next Fire call happens this one has already spawned.
        p.demonWallSpewPending = new List<DemonWallSpewNode>();
        p.demonWallSpewPending.Add(null);
        p.demonWallSpewPending.Clear();
        p.demonWallSpewPendingRun = run;
    }

    public static void DemonWallSpewBeforeVanish(Bullet deadBullet)
    {
        if (instance != null) instance.RecordDemonWallSpewTermination(deadBullet, "script_vanish");
    }

    public static void DemonWallSpewBeforeTermination(BulletScriptBehavior __instance, Bullet.DestroyType destroyType)
    {
        if (instance != null && __instance != null)
            instance.RecordDemonWallSpewTermination(__instance.bullet, "native_termination:" + destroyType);
    }

    private void RecordDemonWallSpewTermination(Bullet bullet, string reason)
    {
        DemonWallSpewNode node;
        if (!demonWallSpewRunning || bullet == null || !demonWallSpewNodes.TryGetValue(bullet, out node)) return;
        RefreshDemonWallSpewId(node);
        if (reason != null && reason.StartsWith("native_termination:", StringComparison.Ordinal))
        {
            node.nativeTermination = reason.Substring("native_termination:".Length);
            node.termination = reason;
        }
        if (node.endTick < 0)
        {
            node.endTick = bullet.Tick;
            if (node.termination == null) node.termination = reason;
        }
    }

    private void OnDemonWallSpewSpawned(Bullet bullet, Projectile projectile)
    {
        if (!demonWallSpewRunning || bullet == null || projectile == null) return;
        if (demonWallSpewNodes.ContainsKey(bullet)) { demonWallSpewDuplicates++; return; }
        DemonWallSpewRun run = demonWallSpewPendingRun;
        demonWallSpewPendingRun = null;
        if (run == null && bullet.RootTransform != null) demonWallSpewSources.TryGetValue(bullet.RootTransform, out run);
        if (run == null) { demonWallSpewUnbound++; return; }
        string bankKey = bullet.BankName;
        bool wall = string.Equals(bankKey, DemonWallSpewWallBankKey, StringComparison.Ordinal);
        bool wave = string.Equals(bankKey, DemonWallSpewWaveBankKey, StringComparison.Ordinal);
        if (!wall && !wave) { demonWallSpewUnbound++; return; }
        if (demonWallSpewNodeList.Count >= DemonWallSpewMaximumNodes)
        {
            // A cap hit here would hide a real child from the pattern count, so it is counted and
            // routed into the objectExists unobserved list by ValidateDemonWallSpew.
            demonWallSpewNodeDrops++;
            return;
        }
        AIBulletBank.Entry bankEntry = demonWallSpewBank == null ? null : demonWallSpewBank.GetBullet(bankKey);
        List<string> components = new List<string>();
        foreach (Component component in projectile.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        DemonWallSpewNode node = new DemonWallSpewNode
        {
            bullet = bullet,
            projectile = projectile,
            run = run,
            family = wall ? "wall" : "wave",
            ordinal = demonWallSpewNodeList.Count,
            runIndex = run.nodes.Count,
            bankKey = bankKey,
            origin = bullet.Position,
            direction = bullet.Direction,
            speed = bullet.Speed,
            damage = projectile.baseData == null ? 0f : projectile.baseData.damage,
            fireTick = demonWallSpewFiringTick,
            muzzle = demonWallSpewFiringMuzzle,
            offsetX = demonWallSpewFiringOffsetX,
            offsetY = demonWallSpewFiringOffsetY,
            offsetRotation = demonWallSpewFiringOffsetRotation,
            transformX = demonWallSpewFiringTransformX,
            transformY = demonWallSpewFiringTransformY,
            transformRotation = demonWallSpewFiringTransformRotation,
            aimDirection = demonWallSpewFiringAim,
            suppressVfx = bullet.SuppressVfx,
            prefab = bankEntry == null || bankEntry.BulletObject == null ? null : bankEntry.BulletObject.name,
            sprite = projectile.sprite == null ? null : projectile.sprite.name,
            spriteId = projectile.sprite == null ? 0 : projectile.sprite.spriteId,
            material = projectile.sprite == null || projectile.sprite.renderer == null
                || projectile.sprite.renderer.sharedMaterial == null ? null : projectile.sprite.renderer.sharedMaterial.name,
            width = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.x,
            height = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.y,
            components = String.Join(";", components.ToArray()),
            hitsPlayer = projectile.collidesWithPlayer,
            hitsTiles = projectile.specRigidbody != null && projectile.specRigidbody.CollideWithTileMap,
            rendererEnabled = projectile.sprite != null && projectile.sprite.renderer != null && projectile.sprite.renderer.enabled
        };
        node.aimWithinWindow = !float.IsNaN(node.aimDirection)
            && BraveMathCollege.AbsAngleBetween(DemonWallSpewWallDirection, node.aimDirection) < DemonWallSpewAimWindow;
        // The spawn position the original's own Offset produced, recomputed from the values read at
        // the fire instant: firewall offsets are (sign*arc, 0) from the root, wave offsets are the
        // muzzle transform's world position (Offset(transform) has no translation of its own).
        if (wall)
        {
            node.spawnMatchesOffset = Mathf.Abs(node.origin.x - (demonWallSpewFiringOriginX + node.offsetX)) <= DemonWallSpewMotionTolerance
                && Mathf.Abs(node.origin.y - demonWallSpewFiringOriginY) <= DemonWallSpewMotionTolerance
                && Mathf.Abs(node.offsetY) <= 1e-6f && Mathf.Abs(node.offsetRotation) <= 1e-6f;
            DemonWallSpewWallRow row = run.wallRows.Count == 0 ? null : run.wallRows[run.wallRows.Count - 1];
            if (row == null || row.fireTick != node.fireTick)
            {
                row = new DemonWallSpewWallRow {
                    ordinal = run.wallRows.Count, round = run.wallRows.Count / DemonWallSpewWallRowsPerRound,
                    fireTick = node.fireTick, offset = (run.wallRows.Count % DemonWallSpewWallRowsPerRound) % 2 == 1,
                    sign = (run.wallRows.Count / DemonWallSpewWallRowsPerRound) % 2 != 0 ? 1f : -1f,
                    offsetOriginX = demonWallSpewFiringOriginX, offsetOriginY = demonWallSpewFiringOriginY,
                    expectedCount = (run.wallRows.Count % DemonWallSpewWallRowsPerRound) % 2 == 1
                        ? DemonWallSpewWallNarrowRow : DemonWallSpewWallWideRow
                };
                run.wallRows.Add(row);
            }
            row.nodes.Add(node);
            node.row = row;
            node.groupIndex = row.nodes.Count - 1;
            run.wallNodes++;
        }
        else
        {
            node.spawnMatchesMuzzle = !float.IsNaN(node.transformX)
                && Mathf.Abs(node.origin.x - node.transformX) <= DemonWallSpewMotionTolerance
                && Mathf.Abs(node.origin.y - node.transformY) <= DemonWallSpewMotionTolerance;
            DemonWallSpewWaveGroup group = run.waveGroups.Count == 0 ? null : run.waveGroups[run.waveGroups.Count - 1];
            if (group == null || group.fireTick != node.fireTick
                || !string.Equals(group.muzzle, node.muzzle, StringComparison.Ordinal))
            {
                group = new DemonWallSpewWaveGroup {
                    ordinal = run.waveGroups.Count, round = run.waveGroups.Count / DemonWallSpewWaveGroupsPerRound,
                    fireTick = node.fireTick, muzzle = node.muzzle, muzzleX = node.transformX, muzzleY = node.transformY,
                    muzzleRotation = node.transformRotation, aimDirection = node.aimDirection
                };
                run.waveGroups.Add(group);
            }
            // The script fires the 5 fan bullets first and the conditional one after them, at the same
            // root tick from the same muzzle, and Fire is synchronous, so the index inside the group
            // is the script's own Fire order.
            node.groupIndex = group.nodes.Count;
            node.conditional = group.nodes.Count >= DemonWallSpewFanBullets;
            group.nodes.Add(node);
            node.group = group;
            if (node.conditional)
            {
                run.waveConditionalNodes++;
                demonWallSpewConditionalObserved = true;
            }
            else run.waveFixedNodes++;
        }
        run.nodes.Add(node);
        demonWallSpewNodeList.Add(node);
        demonWallSpewNodes.Add(bullet, node);
        Projectile owned = projectile;
        projectile.OnDestruction += delegate(Projectile ending) {
            if (demonWallSpewRunning && node.endTick < 0 && owned != null) node.endTick = bullet.Tick;
        };
        Log("DEMONWALL-SPEW spawn " + node.family + " run=" + run.round + " index=" + node.runIndex
            + " fireTick=" + node.fireTick + " bank=" + node.bankKey + " muzzle=" + (node.muzzle ?? "-")
            + " pos=" + node.origin.x.ToString("R", CultureInfo.InvariantCulture) + ","
            + node.origin.y.ToString("R", CultureInfo.InvariantCulture)
            + " dir=" + node.direction.ToString("F4", CultureInfo.InvariantCulture)
            + " speed=" + node.speed.ToString("F4", CultureInfo.InvariantCulture)
            + " damage=" + node.damage.ToString("F3", CultureInfo.InvariantCulture)
            + " suppressVfx=" + node.suppressVfx + (node.conditional ? " CONDITIONAL" : "")
            + " aim=" + (float.IsNaN(node.aimDirection) ? "-" : node.aimDirection.ToString("F4", CultureInfo.InvariantCulture))
            + " aimWindow=" + node.aimWithinWindow
            + " prefab=" + node.prefab + " size=" + node.width + "x" + node.height);
    }

    // The original's own subdividing helper, re-implemented read-only (Bullet.SubdivideArc):
    //   start + Mathf.Lerp(0, sweep, (i + (offset ? 0.5 : 0)) / (numBullets - 1))
    // It is used only to score the observed geometry; it never drives a bullet.
    private static float DemonWallSpewSubdivideArc(float startAngle, float sweepAngle, int numBullets, int i, bool offset)
    {
        return startAngle + Mathf.Lerp(0f, sweepAngle, ((float)i + (offset ? 0.5f : 0f)) / (float)(numBullets - 1));
    }

    private static float DemonWallSpewExpectedWallOffset(int rowOrdinal, int index, out bool offsetOut, out int countOut)
    {
        int inRound = rowOrdinal % DemonWallSpewWallRowsPerRound;
        bool offset = inRound % 2 == 1;
        int count = offset ? DemonWallSpewWallNarrowRow : DemonWallSpewWallWideRow;
        offsetOut = offset;
        countOut = count;
        return DemonWallSpewSubdivideArc(DemonWallSpewWallArcStart, DemonWallSpewWallArcSweep, DemonWallSpewWallWideRow, index, offset);
    }

    private static float DemonWallSpewExpectedFanDirection(int index)
    {
        return DemonWallSpewSubdivideArc(DemonWallSpewWaveArcStart, DemonWallSpewWaveArcSweep, DemonWallSpewFanBullets, index, false);
    }

    // Which muzzle set this round's FireWaves(index) may draw from. Read from the original's own
    // static table, never from a copy: DemonWallSpew1.shootPoints[index].
    private static string[] DemonWallSpewMuzzleSet(int round)
    {
        if (DemonWallSpew1.shootPoints == null) return new string[0];
        int index = (round + 1) % 2;
        if (index < 0 || index >= DemonWallSpew1.shootPoints.Length) return new string[0];
        string[] set = DemonWallSpew1.shootPoints[index];
        return set == null ? new string[0] : set;
    }

    public static void DemonWallSpewAfterTick(Bullet __instance)
    {
        RealPlayProbe p = instance;
        DemonWallSpewNode node;
        if (p == null || !p.demonWallSpewRunning
            || !p.demonWallSpewNodes.TryGetValue(__instance, out node) || __instance.Destroyed) return;
        p.RefreshDemonWallSpewId(node);
        int tick = __instance.Tick;
        if (tick < 1 || tick <= node.sampledTicks) return;
        node.sampledTicks = tick;
        Vector2 position = __instance.Position;
        Vector2 heading = BraveMathCollege.DegreesToVector(node.direction);
        Vector2 expected = node.origin + heading * (node.speed / 60f * (float)tick);
        if (node.firstMovedTick < 0)
        {
            if ((position - node.origin).sqrMagnitude > 1e-8f) node.firstMovedTick = tick;
            else node.staticSamples++;
        }
        // The anchoring pair (1 -> 2) straddles the first two iterations of the straight-line motion
        // the original's own UpdateVelocity/UpdatePosition produce. Both samples are measured on the
        // real object; the expectation is the closed form of one step per tick.
        if (tick == 1 && node.anchorTick < 0)
        {
            node.anchorTick = tick;
            node.anchorResidual = (position - (node.origin + heading * (node.speed / 60f))).magnitude;
        }
        else if (tick == 2 && node.anchorTick >= 0 && node.anchorNextTick < 0)
        {
            node.anchorNextTick = tick;
            node.anchorNextResidual = (position - (node.origin + heading * (node.speed / 60f * 2f))).magnitude;
        }
        if (expected.x != expected.x) { /* non-finite expectation: counted by the motion validator */ }
        if (!p.demonWallSpewMotion) return;
        if (node.motion.Count >= DemonWallSpewMotionRowsPerNode)
        {
            // The bound is derived, not guessed: a 7 u/s bullet crossing the 40x30 fixture arena from
            // its own edge-to-edge diagonal travels at most 50 units, i.e. 50 / (7/60) = 429 ticks of
            // flight, so 600 covers every flight this arena can produce with margin. A drop is both
            // counted per node and routed into the objectExists unobserved list, never silent.
            node.motionSamplesDropped++;
            p.demonWallSpewMotionDropped++;
            if (node.motionSamplesDropped == 1)
                p.DemonWallSpewUnobserved("objectExists", "a wall/wave node's whole per-tick flight",
                    "the node's flight exceeded the " + DemonWallSpewMotionRowsPerNode
                    + "-sample bound derived from the fixture arena's 50-unit diagonal at 7 u/s "
                    + "(429 ticks), so its series is truncated");
            return;
        }
        node.motion.Add(new DemonWallSpewSample {
            tick = tick, x = position.x, y = position.y,
            direction = __instance.Direction, speed = __instance.Speed
        });
        node.samples++;
    }

    private uint DemonWallSpewProjectileId(Projectile projectile)
    {
        if (projectile == null) return 0;
        IDictionary<Projectile, uint> ids =
            Field<IDictionary<Projectile, uint>>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        uint id;
        return ids != null && ids.TryGetValue(projectile, out id) ? id : 0;
    }

    private void RefreshDemonWallSpewId(DemonWallSpewNode node)
    {
        if (node == null || node.worldId != 0 || node.projectile == null) return;
        node.worldId = DemonWallSpewProjectileId(node.projectile);
    }

    private string demonWallSpewGroup = "objectExists";

    private void DemonWallSpewCheck(bool passed, string name)
    {
        demonWallSpewChecks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        List<Dictionary<string, object>> group;
        if (!demonWallSpewGroups.TryGetValue(demonWallSpewGroup, out group))
        {
            group = new List<Dictionary<string, object>>();
            demonWallSpewGroups.Add(demonWallSpewGroup, group);
        }
        group.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        Log("DEMONWALL-SPEW-CHECK " + passed + " " + name);
    }

    private void DemonWallSpewHarnessFailure(string reason)
    {
        demonWallSpewHarnessFailed = true;
        if (demonWallSpewHarnessReason == null) demonWallSpewHarnessReason = reason;
        Log("DEMONWALL-SPEW-HARNESS-FAILURE " + reason);
    }

    // An uncovered boundary is neither a pass nor a failure: the scenario the ticket describes never
    // came up in this arena, so the assertion is recorded by name and left out of the checks list.
    private void DemonWallSpewUncovered(string name, string why)
    {
        demonWallSpewUncovered = true;
        demonWallSpewUncoveredItems.Add(name + " -- " + why);
        Log("DEMONWALL-SPEW-UNCOVERED " + name + " (" + why + ")");
    }

    // An unobserved item is stronger: an observation this harness was REQUIRED to take was not taken.
    // It is named with the group that needed it, published, and makes the verdict false.
    private void DemonWallSpewUnobserved(string group, string name, string why)
    {
        demonWallSpewUnobserved.Add(group + ": " + name + " -- " + why);
        Log("DEMONWALL-SPEW-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    private void DemonWallSpewGroupCheck(string group, bool passed, string name)
    {
        List<Dictionary<string, object>> checks;
        if (!demonWallSpewGroups.TryGetValue(group, out checks))
        {
            checks = new List<Dictionary<string, object>>();
            demonWallSpewGroups.Add(group, checks);
        }
        checks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        demonWallSpewChecks.Add(new Dictionary<string, object> {
            { "name", group + ": " + name }, { "passed", passed } });
        Log("DEMONWALL-SPEW-GROUP-" + group + " " + passed + " " + name);
    }

    private bool DemonWallSpewFinite(float value)
    {
        if (!float.IsNaN(value) && !float.IsInfinity(value)) return true;
        demonWallSpewNonFiniteMeasurements++;
        return false;
    }

    private Camera DemonWallSpewCamera()
    {
        if (!GameManager.HasInstance) return null;
        CameraController controller = GameManager.Instance.MainCameraController;
        return controller == null ? null : controller.Camera;
    }

    private static bool DemonWallSpewOnScreen(Camera camera, Vector3 world)
    {
        if (camera == null) return false;
        Vector3 viewport = camera.WorldToViewportPoint(world);
        return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f
            && viewport.y >= 0f && viewport.y <= 1f;
    }

    private void ObserveDemonWallSpewFrame()
    {
        if (!demonWallSpewRunning) return;
        // The idle baseline (phase 1) and the post-volley tail (phase 3) are deliberately not part of
        // the measured window; only the live-volley phase is.
        if (projectileCasePhase == 2)
        {
            int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
            demonWallSpewWindowFrames++;
            demonWallSpewWindowPeakBullets = Math.Max(demonWallSpewWindowPeakBullets, alive);
            if (alive > 0) demonWallSpewWindowBulletFrames++;
        }
        DemonWallSpewFixtureHealth();
        if (roomCameraEnabled)
        {
            demonWallSpewSawRoomCameraCertificate = true;
            if (roomCameraApplied != null && GameManager.HasInstance
                && GameManager.Instance.MainCameraController == roomCameraApplied) demonWallSpewCameraFixtureFrames++;
            else
            {
                demonWallSpewCameraNativeFrames++;
                // The real Demon Wall prefab carries DemonWallController, whose Update seizes manual
                // camera control (decompiled/DemonWallController.cs:51-53). That is measured here, not
                // bypassed: the fixture's own gate (RealPlayRoomCamera.cs:76) denies the camera while
                // ManualControl is set, and DemonWallSpewGroupScreen reports the consequence.
                if (GameManager.HasInstance && GameManager.Instance.MainCameraController != null
                    && GameManager.Instance.MainCameraController.ManualControl) demonWallSpewCameraManualFrames++;
            }
        }
        Camera camera = DemonWallSpewCamera();
        foreach (DemonWallSpewNode node in demonWallSpewNodeList)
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
            if (DemonWallSpewOnScreen(camera, node.projectile.transform.position))
            {
                node.onScreenSamples++;
                int tick = node.bullet == null ? 0 : node.bullet.Tick;
                if (node.firstOnScreenTick < 0) node.firstOnScreenTick = tick;
                node.lastOnScreenTick = tick;
            }
        }
        if (role == "B") ObserveDemonWallSpewReplicas(camera);
    }

    // The fixture keeps every real player alive for the whole volley. Trunk's shared instance helper
    // raises only the primary player, and this ticket fires 244+ enemy bullets into one room, so the
    // other PlayerControllers are raised here, per frame, by a driver-local fixture. Only the health
    // maximum is touched; damage, collision and permission logic are untouched, and the original
    // maxima are restored in the finally block.
    private void DemonWallSpewFixtureHealth()
    {
        if (!demonWallSpewRunning || !GameManager.HasInstance) return;
        PlayerController[] players = GameManager.Instance.AllPlayers;
        if (players == null) return;
        foreach (PlayerController player in players)
        {
            if (player == null || player.healthHaver == null || player.IsGhost) continue;
            if (!player.healthHaver.IsAlive) continue;
            if (player.healthHaver.GetMaxHealth() != InstanceFixtureHealth)
            {
                player.healthHaver.SetHealthMaximum(InstanceFixtureHealth);
                player.healthHaver.ForceSetCurrentHealth(InstanceFixtureHealth);
            }
        }
    }

    private void ObserveDemonWallSpewReplicas(Camera camera)
    {
        try
        {
            IDictionary worlds = Field<IDictionary>("remoteProjectiles");
            if (worlds == null) return;
            foreach (DictionaryEntry entry in worlds)
            {
                uint id = Convert.ToUInt32(entry.Key, CultureInfo.InvariantCulture);
                Dictionary<string, object> row = null;
                foreach (Dictionary<string, object> candidate in demonWallSpewRemoteRows)
                    if ((uint)candidate["id"] == id) { row = candidate; break; }
                if (row == null)
                {
                    // A dropped id is an observation this peer was required to take and did not: it is
                    // counted on its own so DemonWallSpewGroupSync can name it. The wrapper joins the
                    // authority's ids against exactly this table, so a cap hit here would masquerade
                    // as a sync gap.
                    if (demonWallSpewRemoteRows.Count >= DemonWallSpewRemoteMaximumIds)
                    {
                        demonWallSpewRemoteIdsCapDropped++;
                        if (!demonWallSpewRemoteIdCapDroppedIds.Contains(id)) demonWallSpewRemoteIdCapDroppedIds.Add(id);
                        demonWallSpewRemoteRowsDropped++;
                        continue;
                    }
                    row = ChancebulonObject("id", id, "spriteId", -1, "spriteName", null, "collection", null,
                        "rendererEnabled", false, "samples", 0, "onScreenSamples", 0,
                        "missingProjectileSamples", 0, "missingSpriteSamples", 0,
                        "firstX", 0f, "firstY", 0f, "lastX", 0f, "lastY", 0f,
                        "firstFrame", Time.frameCount, "lastFrame", Time.frameCount,
                        "stepDirection", float.NaN, "stepSpeed", float.NaN,
                        "positionsBounded", false,
                        "positions", new List<Dictionary<string, object>>());
                    demonWallSpewRemoteRows.Add(row);
                    demonWallSpewRemoteReceived++;
                }
                object state = entry.Value;
                Projectile projectile = state == null ? null : Member<Projectile>(state, "projectile");
                row["lastFrame"] = Time.frameCount;
                List<Dictionary<string, object>> positions = (List<Dictionary<string, object>>)row["positions"];
                if (projectile == null)
                {
                    row["missingProjectileSamples"] = (int)row["missingProjectileSamples"] + 1;
                    demonWallSpewRemoteMissingProjectile++;
                    continue;
                }
                tk2dBaseSprite sprite = projectile.sprite;
                if (sprite == null)
                {
                    row["missingSpriteSamples"] = (int)row["missingSpriteSamples"] + 1;
                    demonWallSpewRemoteMissingSprite++;
                    continue;
                }
                row["spriteId"] = sprite.spriteId;
                row["spriteName"] = sprite.name;
                row["collection"] = sprite.Collection == null ? null : sprite.Collection.name;
                bool enabled = sprite.renderer != null && sprite.renderer.enabled;
                row["rendererEnabled"] = (bool)row["rendererEnabled"] || enabled;
                if (!enabled) demonWallSpewRemoteRendererDisabled++;
                row["samples"] = (int)row["samples"] + 1;
                demonWallSpewRemoteSampled++;
                Vector3 world = projectile.transform.position;
                if ((int)row["samples"] == 1)
                {
                    row["firstX"] = world.x; row["firstY"] = world.y;
                    row["firstFrame"] = Time.frameCount;
                }
                else if ((int)row["samples"] == 2)
                {
                    // The per-id geometry the wrapper joins against the authority's own node rows: the
                    // direction of the replica's own first observed step, derived from two real samples
                    // of the live replica, never from a packet field.
                    float dx = world.x - (float)row["firstX"], dy = world.y - (float)row["firstY"];
                    if (Mathf.Abs(dx) > 1e-6f || Mathf.Abs(dy) > 1e-6f)
                    {
                        float angle = new Vector2(dx, dy).ToAngle();
                        row["stepDirection"] = angle;
                        float frames = Mathf.Max(1f, Time.frameCount - (int)row["firstFrame"]);
                        row["stepSpeed"] = new Vector2(dx, dy).magnitude * 60f / frames;
                    }
                }
                row["lastX"] = world.x; row["lastY"] = world.y;
                // The per-id trajectory is bounded and the bound is published. The bound is derived
                // from this ticket's own measurement window: -Seconds 90 (the wrapper's maximum) at 60
                // frames per second is 5400 real frames, and the same replica is not necessarily
                // resampled every frame (the product creates a replica once and the observer sees it
                // every frame it lives), so 2400 covers the longest flight this arena allows (a 7 u/s
                // bullet crossing 50 units = 429 ticks) with a wide margin. A truncated series is
                // counted here and routed into the uncovered list, never silently dropped.
                if (positions.Count < DemonWallSpewRemoteMaximumSamples)
                    positions.Add(ChancebulonObject("frame", Time.frameCount,
                        "x", world.x, "y", world.y,
                        "onScreen", DemonWallSpewOnScreen(camera, world)));
                else
                {
                    demonWallSpewRemoteRowsDropped++;
                    if (demonWallSpewRemoteSeriesDropped == 0)
                        DemonWallSpewUncovered("a replica's whole per-frame trajectory series",
                            "the series exceeded the " + DemonWallSpewRemoteMaximumSamples
                            + "-sample bound derived from a 429-tick worst-case flight in the fixture arena;"
                            + " first/last/samples/onScreenSamples still describe the whole flight");
                    demonWallSpewRemoteSeriesDropped++;
                    row["positionsBounded"] = true;
                }
                if (DemonWallSpewOnScreen(camera, world))
                {
                    row["onScreenSamples"] = (int)row["onScreenSamples"] + 1;
                    demonWallSpewRemoteOnScreen++;
                }
            }
        }
        catch (Exception error) { Log("DEMONWALL-SPEW replica observation error=" + error); }
    }

    private int demonWallSpewRemoteIdsCapDropped;

    private bool DemonWallSpewCaptureDue()
    {
        if (!demonWallSpewRunning || demonWallSpewInFireCaptures.Count >= DemonWallSpewInFireCaptureLimit) return false;
        if (Time.realtimeSinceStartup < demonWallSpewNextCaptureAt) return false;
        return (projectileCaseMap == null ? 0 : projectileCaseMap.Count) > 0;
    }

    private IEnumerator CaptureDemonWallSpewInFire(string volleyTag)
    {
        if (!demonWallSpewRunning) yield break;
        int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
        if (alive <= 0) yield break;
        List<uint> ids = DemonWallSpewAliveIds();
        string name = "demonwall-spew-fire-" + role + "-" + volleyTag + "-"
            + (demonWallSpewInFireCaptures.Count + 1).ToString("D2", CultureInfo.InvariantCulture) + ".png";
        demonWallSpewNextCaptureAt = Time.realtimeSinceStartup + DemonWallSpewInFireCaptureSpacing;
        string path = Path.Combine(output, name);
        if (File.Exists(path)) { demonWallSpewCaptureFailed++; yield break; }
        Dictionary<string, object> row = ChancebulonObject("file", name, "role", role, "volley", volleyTag,
            "requestFrame", Time.frameCount, "requestUnscaledTime", Time.unscaledTime,
            "liveProjectiles", alive, "worldIds", ids, "bytes", -1L, "sha256", null, "landed", false,
            "note", "request-time metadata; the asynchronous PNG may land on a later frame");
        demonWallSpewInFireCaptures.Add(row);
        demonWallSpewCaptureRequested = true;
        try { CaptureProbeScreenshot(path); }
        catch (Exception error) { Log("DEMONWALL-SPEW capture error=" + error); demonWallSpewCaptureFailed++; yield break; }
        Log("DEMONWALL-SPEW-CAPTURE request role=" + role + " file=" + name + " live=" + alive);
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
            try { row["sha256"] = DemonWallSpewFileHash(path); }
            catch (Exception) { }
        }
        else demonWallSpewCaptureFailed++;
        Log("DEMONWALL-SPEW-CAPTURE landed=" + (landed > 0) + " file=" + name + " bytes=" + landed);
    }

    private static string DemonWallSpewFileHash(string path)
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

    private List<uint> DemonWallSpewAliveIds()
    {
        List<uint> ids = new List<uint>();
        if (role == "A")
        {
            foreach (DemonWallSpewNode node in demonWallSpewNodeList)
                if (node.worldId != 0 && node.endTick < 0 && !ids.Contains(node.worldId)) ids.Add(node.worldId);
            return ids;
        }
        foreach (Dictionary<string, object> row in demonWallSpewRemoteRows) ids.Add((uint)row["id"]);
        return ids;
    }

    // DemonWallSpew1 has zero referencers in decompiled/, so the actor that carries it is found by
    // asking the live database for a prefab whose real bank exposes BOTH bank keys with a non-null
    // BulletObject AND every named muzzle transform the original's own shootPoints table draws from.
    // Both keys are required because the root fires both families in one invocation; the muzzle
    // transforms are required because Offset(transform) silently falls back to the source position
    // when a transform is missing (AIBulletBank.TransformOffset), which would replace the original's
    // multi-muzzle geometry with a single point. Multiple matches use the lexicographically smallest
    // entry name and only register the rest. Zero matches is FAIL_HARNESS (the ticket stays open) and
    // is never recorded as a product failure. No GUID is guessed.
    private bool DiscoverDemonWallSpewBank(out string problem)
    {
        problem = null;
        demonWallSpewBankScan.Clear();
        demonWallSpewPrefabToSpawn = null;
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
            if (prefab == null || prefab.bulletBank == null) continue;
            if (prefab.healthHaver == null) { demonWallSpewBankNoHealth++; continue; }
            if (!DemonWallSpewHasBankKey(prefab.bulletBank, DemonWallSpewWallBankKey)
                || !DemonWallSpewHasBankKey(prefab.bulletBank, DemonWallSpewWaveBankKey)) continue;
            if (!DemonWallSpewHasMuzzles(prefab.bulletBank))
            {
                demonWallSpewBankMissingTransforms++;
                demonWallSpewBankScan.Add(entry.name + " (skipped: a shootPoints muzzle transform is missing)");
                continue;
            }
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
        }
        demonWallSpewBankScanned = scanned;
        demonWallSpewBankMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase prefab exposes the bank keys " + DemonWallSpewWallBankKey + "/"
                + DemonWallSpewWaveBankKey + " with all shootPoints muzzle transforms and a health haver.";
            return false;
        }
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        for (int i = 0; i < candidates.Count; i++)
            demonWallSpewBankScan.Add(candidates[i].Key + (i == 0 ? " (used)" : " (registered, not used)"));
        demonWallSpewMatchedEntry = candidates[0].Key;
        demonWallSpewPrefabToSpawn = candidates[0].Value;
        return true;
    }

    private static bool DemonWallSpewHasBankKey(AIBulletBank bank, string key)
    {
        if (bank == null || bank.Bullets == null) return false;
        foreach (AIBulletBank.Entry entry in bank.Bullets)
            if (entry != null && entry.Name == key && entry.BulletObject != null) return true;
        return false;
    }

    private static bool DemonWallSpewHasMuzzles(AIBulletBank bank)
    {
        if (bank == null || bank.transforms == null || DemonWallSpew1.shootPoints == null) return false;
        foreach (string[] set in DemonWallSpew1.shootPoints)
        {
            if (set == null) continue;
            foreach (string name in set)
                if (!string.IsNullOrEmpty(name) && bank.GetTransform(name) == null) return false;
        }
        return true;
    }

    // One complete original DemonWallSpew1 invocation: 4 rounds of 110 ticks, each starting a wall
    // task and a wave task on the same root tick. The round ends when the root's own task list has
    // finished; the bullets it fired are still flying at that moment and keep being sampled, which is
    // why the root's tick is never used as a bullet lifetime.
    private IEnumerator DemonWallSpewRound(int round, int seed)
    {
        DemonWallSpewRun run = new DemonWallSpewRun { round = round, seed = seed };
        demonWallSpewRuns.Add(run);
        GameObject obj = new GameObject("etgm-demonwallspew-source-" + round);
        demonWallSpewSourceObjects.Add(obj);
        obj.transform.position = demonWallSpewActor.transform.position;
        BulletScriptSource source = obj.AddComponent<BulletScriptSource>();
        source.BulletManager = demonWallSpewBank;
        source.BulletScript = new BulletScriptSelector {
            scriptTypeName = typeof(DemonWallSpew1).AssemblyQualifiedName
        };
        demonWallSpewInitializing = source;
        demonWallSpewPendingRun = run;
        demonWallSpewFiringTick = -1;
        UnityEngine.Random.InitState(seed);
        try { source.Initialize(); }
        finally { demonWallSpewInitializing = null; }
        float until = Time.realtimeSinceStartup + DemonWallSpewRoundSeconds;
        while (Time.realtimeSinceStartup < until)
        {
            bool ended = run.rootEnded;
            if (!ended)
            {
                run.rootEnded = source.RootBullet == null || source.RootBullet.IsEnded;
                if (run.rootEnded)
                    run.rootEndTick = source.RootBullet == null ? -1 : source.RootBullet.Tick;
            }
            if (ended) break;
            // The in-fire capture burst is taken from inside the round, while the volley's own bullets
            // are really alive: a burst taken after the round would land on an empty arena.
            if (DemonWallSpewCaptureDue())
            {
                yield return StartCoroutine(CaptureDemonWallSpewInFire("run"
                    + round.ToString("D2", CultureInfo.InvariantCulture)));
                continue;
            }
            yield return null;
        }
        if (!run.rootEnded)
        {
            run.rootEnded = source.RootBullet == null || source.RootBullet.IsEnded;
            if (run.rootEnded) run.rootEndTick = source.RootBullet == null ? -1 : source.RootBullet.Tick;
        }
        run.targetPresent = DemonWallSpewRunTargetPresent(run);
        demonWallSpewSeedsTried = round + 1;
        Log("DEMONWALL-SPEW run=" + round + " seed=" + seed + " wall=" + run.wallNodes
            + " waveFixed=" + run.waveFixedNodes + " conditional=" + run.waveConditionalNodes
            + " rows=" + run.wallRows.Count + " groups=" + run.waveGroups.Count
            + " rootEndTick=" + run.rootEndTick + " complete=" + run.targetPresent);
    }

    // Per-invocation completeness. The wall and wave families are fully deterministic in this source
    // (no random draw selects a bullet, only the muzzle name and the optional 6th bullet), so a
    // complete invocation is exactly the original's own fixed 244 children.
    private bool DemonWallSpewRunTargetPresent(DemonWallSpewRun run)
    {
        if (run == null) return false;
        return run.wallNodes == DemonWallSpewWallPerRun
            && run.waveFixedNodes == DemonWallSpewWaveFixedPerRun
            && run.wallRows.Count == DemonWallSpewWallRowsPerRound * DemonWallSpewRounds
            && run.waveGroups.Count == DemonWallSpewWaveGroupsPerRun;
    }

    private IEnumerator DemonWallSpewChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the demon wall spew entry");
            yield break;
        }
        List<PlayerController> restored = new List<PlayerController>();
        List<float> restoredMax = new List<float>();
        List<float> restoredHealth = new List<float>();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        try
        {
            projectileInstanceIssue = DemonWallSpewIssue();
            demonWallSpewMotion = String.Equals(DemonWallSpewArg("-etgm-projectile-observation", "Performance"),
                "Motion", StringComparison.OrdinalIgnoreCase);
            demonWallSpewAimArgPresent = Arg("-etgm-projectile-observation") != null;
            demonWallSpewCountArgPresent = Arg("-etgm-projectile-count") != null;
            int requestedGroups = int.Parse(DemonWallSpewArg("-etgm-projectile-count", "1"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(DemonWallSpewArg("-etgm-projectile-seconds", "20"), CultureInfo.InvariantCulture);
            Application.targetFrameRate = int.Parse(DemonWallSpewArg("-etgm-projectile-fps", "60"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            string problem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "demon wall spew fixture arena is not established");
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
            PlayerController[] players = GameManager.Instance.AllPlayers;
            if (players != null)
            {
                foreach (PlayerController other in players)
                {
                    if (other == null || other.healthHaver == null || other == player || other.IsGhost) continue;
                    restored.Add(other);
                    restoredMax.Add(other.healthHaver.GetMaxHealth());
                    restoredHealth.Add(other.healthHaver.GetCurrentHealth());
                    other.healthHaver.SetHealthMaximum(InstanceFixtureHealth);
                    other.healthHaver.ForceSetCurrentHealth(InstanceFixtureHealth);
                    demonWallSpewHealthRows.Add(ChancebulonObject("role", other.name,
                        "oldMaximum", restoredMax[restoredMax.Count - 1],
                        "newMaximum", other.healthHaver.GetMaxHealth()));
                }
            }
            player.healthHaver.SetHealthMaximum(InstanceFixtureHealth);
            player.healthHaver.ForceSetCurrentHealth(InstanceFixtureHealth);
            if (player.healthHaver.GetCurrentHealth() > player.healthHaver.GetMaxHealth() + .0001f)
            {
                InstanceFatal(false, "FAIL_HARNESS", "the player is above its health maximum, so the damage "
                    + "path is not in a usable state");
                yield break;
            }
            adjusted = true;
            Vector2 center = room.area.UnitCenter;
            // Staging only: the actor keeps the room's own centre column so the two wall signs sweep the
            // same distance either side of it, and the players stand below it so the original's own
            // GetAimDirection lands inside the 45-degree window its conditional bullet needs. The
            // actor's prefab, attack, script, bank, collision, damage and VFX are untouched, and the
            // arena's identity and geometry are untouched.
            Vector2 actorPoint = center + new Vector2(0f, 6f);
            Vector2 playerPoint = center + new Vector2(role == "A" ? 5f : 4f, -8f);
            player.WarpToPoint(playerPoint, false, true);
            if (!DiscoverDemonWallSpewBank(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem + " scanned=" + demonWallSpewBankScanned);
                WriteDemonWallSpewEvidence();
                yield break;
            }
            yield return Barrier("demonwallspew-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1); yield return new WaitForSeconds(2f);
            yield return Barrier("demonwallspew-idle");
            BeginProjectileCasePhase(2);
            demonWallSpewStarted = Time.realtimeSinceStartup;
            float until = Time.realtimeSinceStartup + seconds;
            if (role == "A")
            {
                demonWallSpewActor = AIActor.Spawn(demonWallSpewPrefabToSpawn, actorPoint, room,
                    false, AIActor.AwakenAnimationType.Default, false);
                if (demonWallSpewActor == null || demonWallSpewActor.bulletBank == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "matched demon wall actor/bank could not be spawned");
                    WriteDemonWallSpewEvidence();
                    yield break;
                }
                // The real prefab's own components are recorded before anything else: DemonWallController
                // seizes the main camera and installs player movement restrictors, and disabling it would
                // remove its real collision damage and motion restriction, so it is left exactly as the
                // prefab ships and its camera effect is measured instead.
                demonWallSpewControllerPresent = demonWallSpewActor.GetComponent<DemonWallController>() != null;
                if (demonWallSpewActor.behaviorSpeculator != null) demonWallSpewActor.behaviorSpeculator.enabled = false;
                if (demonWallSpewActor.aiShooter != null) demonWallSpewActor.aiShooter.enabled = false;
                demonWallSpewActor.State = AIActor.ActorState.Normal;
                demonWallSpewActor.IsGone = false;
                // The original's conditional bullet asks the bank for the player's position, and
                // AIBulletBank only answers with a real player when the actor really has a target.
                demonWallSpewActor.PlayerTarget = player;
                if (demonWallSpewActor.TargetRigidbody == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the spawned demon wall actor did not accept the live player as its target");
                    WriteDemonWallSpewEvidence();
                    yield break;
                }
                if (demonWallSpewActor.transform.position.x != actorPoint.x
                    || demonWallSpewActor.transform.position.y != actorPoint.y)
                    Log("DEMONWALL-SPEW actor placed at " + demonWallSpewActor.transform.position.x
                        + "," + demonWallSpewActor.transform.position.y);
                demonWallSpewBank = demonWallSpewActor.bulletBank;
                demonWallSpewBank.OnBulletSpawned += OnDemonWallSpewSpawned;
                yield return Wait("Demon wall spew native source registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == demonWallSpewActor) return true;
                    return false;
                }, 10f);
            }
            yield return Barrier("demonwallspew-observers-ready");
            demonWallSpewRunning = true;
            int runsKept = 0, seedRound = 0;
            if (role == "A")
            {
                // Motion keeps the first invocation that really satisfies the ticket, retrying seeds up
                // to the contract's 32-round cap; Performance runs as many complete invocations as the
                // measured window allows and records how many it validated. A run is never cropped,
                // re-weighted or reduced to the family the run happened to favour.
                bool wantOne = demonWallSpewMotion;
                while ((!wantOne || runsKept < 1) && seedRound < DemonWallSpewMaxSeeds)
                {
                    if (!wantOne && Time.realtimeSinceStartup >= until && runsKept >= 1) break;
                    yield return StartCoroutine(DemonWallSpewRound(seedRound, 1000039 + seedRound * 7919));
                    DemonWallSpewRun run = demonWallSpewRuns[demonWallSpewRuns.Count - 1];
                    if (run.targetPresent) runsKept++;
                    else Log("DEMONWALL-SPEW run=" + seedRound + " did not produce the complete 4-round wall+wave"
                        + " pattern; the complete invocation was recorded and discarded, next seed");
                    seedRound++;
                    if (wantOne) break;
                }
                if (runsKept < 1)
                    DemonWallSpewHarnessFailure("all " + seedRound + " recorded seeds fired without a complete"
                        + " DemonWallSpew1 invocation; the seeds and per-run counts are in the evidence");
                if (!demonWallSpewConditionalObserved)
                    DemonWallSpewUncovered("the optional extra aimed wave bullet (Random.value < 0.333)",
                        "no invocation's own random draw produced the conditional bullet; the geometric half of"
                        + " its condition is measured per group (aimWithinWindow) and published, but the"
                        + " random half is the original's own decision and is never forced");
                // Runs are seeded deterministically and the muzzle choice happens before the conditional
                // draw in every group, so the wrapper can replay these seeds if a reviewer wants the same
                // random sequence.
                Log("DEMONWALL-SPEW runs=" + runsKept + " seeds=" + seedRound + " requestedGroups=" + requestedGroups
                    + " conditional=" + demonWallSpewConditionalObserved
                    + " window-remaining=" + (until - Time.realtimeSinceStartup).ToString("F3", CultureInfo.InvariantCulture));
            }
            // The rest of the window is spent with bullets in the world, so the sampled frames really
            // describe bullets and not an empty arena.
            while (Time.realtimeSinceStartup < until)
            {
                if (DemonWallSpewCaptureDue())
                {
                    yield return StartCoroutine(CaptureDemonWallSpewInFire("tail"));
                    continue;
                }
                yield return null;
            }
            demonWallSpewObservedSeconds = Time.realtimeSinceStartup - demonWallSpewStarted;
            demonWallSpewRunCoveredWindow = demonWallSpewWindowBulletFrames > 0;
            BeginProjectileCasePhase(3); yield return new WaitForSeconds(3f);
            ValidateDemonWallSpew();
            WriteDemonWallSpewEvidence();
            yield return Barrier("demonwallspew-evidence");
            if (demonWallSpewHarnessFailed)
                InstanceFatal(false, "FAIL_HARNESS", demonWallSpewHarnessReason ?? "demon wall spew harness did not produce a usable volley");
            else
                Check(demonWallSpewPassed, "original DemonWallSpew1 wall+wave pattern observations recorded");
            yield return Barrier("demonwallspew-complete");
        }
        finally
        {
            demonWallSpewRunning = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (demonWallSpewBank != null) demonWallSpewBank.OnBulletSpawned -= OnDemonWallSpewSpawned;
            foreach (DemonWallSpewNode node in demonWallSpewNodeList)
                if (node.projectile != null) node.projectile.DieInAir();
            foreach (GameObject obj in demonWallSpewSourceObjects)
                if (obj != null) UnityEngine.Object.Destroy(obj);
            if (demonWallSpewActor != null) UnityEngine.Object.Destroy(demonWallSpewActor.gameObject);
            if (adjusted && player != null && player.healthHaver != null && player.healthHaver.IsAlive)
            {
                player.healthHaver.SetHealthMaximum(Mathf.Min(1000f, player.healthHaver.GetCurrentHealth()));
                for (int i = 0; i < restored.Count; i++)
                    if (restored[i] != null && restored[i].healthHaver != null)
                    {
                        restored[i].healthHaver.SetHealthMaximum(restoredMax[i]);
                        restored[i].healthHaver.ForceSetCurrentHealth(Mathf.Min(restoredHealth[i],
                            restored[i].healthHaver.GetCurrentHealth()));
                    }
            }
            WriteDemonWallSpewEvidence();
        }
    }

    private int DemonWallSpewIssue()
    {
        return 69;
    }

    private void ValidateDemonWallSpew()
    {
        List<DemonWallSpewRun> kept = KeptDemonWallSpewRuns();
        demonWallSpewHostIds.Clear();
        foreach (DemonWallSpewNode node in demonWallSpewNodeList)
            if (node.worldId != 0 && !demonWallSpewHostIds.Contains(node.worldId)) demonWallSpewHostIds.Add(node.worldId);
        demonWallSpewGroup = "objectExists";
        DemonWallSpewCheck(role != "A" || kept.Count > 0,
            "at least one complete original DemonWallSpew1 invocation satisfied the pattern ticket");
        DemonWallSpewCheck(projectileCaseFrameDrops == 0, "bounded frame series has no dropped rows");
        DemonWallSpewCheck(role != "A" || demonWallSpewUnbound == 0,
            "every native spawn carried one of the two real bank keys and belonged to a recorded invocation: unbound="
            + demonWallSpewUnbound);
        DemonWallSpewCheck(demonWallSpewDuplicates == 0, "no bullet was recorded twice");
        DemonWallSpewCheck(demonWallSpewUnbound == 0 || role != "A",
            "no native spawn was outside the two recorded families");
        if (demonWallSpewNodeDrops > 0)
            DemonWallSpewUnobserved("objectExists", "every child of the recorded invocations",
                demonWallSpewNodeDrops + " child bullet(s) were refused after the node table reached its "
                + DemonWallSpewMaximumNodes + "-entry bound, so the pattern count is truncated");
        if (role == "B")
        {
            // The client must not execute its own copy of the original root.
            DemonWallSpewCheck(demonWallSpewSources.Count == 0 && demonWallSpewNodeList.Count == 0,
                "client does not execute another original DemonWallSpew1 root");
            DemonWallSpewPublishGroups();
            demonWallSpewValidated = true;
            demonWallSpewPassed = DemonWallSpewAllChecks();
            return;
        }
        if (kept.Count == 0)
        {
            demonWallSpewValidated = true;
            return;
        }
        // A ticket is a property of ONE complete original invocation: the 4 rounds of 110 ticks, the
        // 4-row-per-round wall schedule and the 3-group-per-round wave schedule only exist inside one
        // invocation. Pooling two invocations would read 8 rounds and 368 wall bullets, so each kept
        // invocation is validated on its own set and publishes its own verdict, and Performance still
        // demands that every one of its invocations satisfies the ticket by itself.
        foreach (DemonWallSpewRun keptRun in kept)
        {
            List<DemonWallSpewRun> oneInvocation = new List<DemonWallSpewRun>();
            oneInvocation.Add(keptRun);
            DemonWallSpewValidateInvocation(oneInvocation);
        }
        DemonWallSpewPublishGroups();
        demonWallSpewValidated = true;
        demonWallSpewPassed = DemonWallSpewAllChecks();
    }

    private List<DemonWallSpewRun> KeptDemonWallSpewRuns()
    {
        List<DemonWallSpewRun> kept = new List<DemonWallSpewRun>();
        foreach (DemonWallSpewRun run in demonWallSpewRuns) if (run.targetPresent) kept.Add(run);
        return kept;
    }

    private bool DemonWallSpewAllChecks()
    {
        if (demonWallSpewHarnessFailed) return false;
        // An unobserved required observation is not a pass. It is named in the evidence and it makes
        // the verdict false, exactly like a failed check.
        if (demonWallSpewUnobserved.Count > 0) return false;
        foreach (Dictionary<string, object> item in demonWallSpewChecks) if (!(bool)item["passed"]) return false;
        foreach (string group in demonWallSpewGroupOrder)
        {
            List<Dictionary<string, object>> checks;
            if (!demonWallSpewGroups.TryGetValue(group, out checks)) return false;
            foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) return false;
        }
        return true;
    }

    private Dictionary<string, object> DemonWallSpewGroupRow(string group)
    {
        List<Dictionary<string, object>> checks;
        if (!demonWallSpewGroups.TryGetValue(group, out checks)) checks = new List<Dictionary<string, object>>();
        bool passed = checks.Count > 0;
        foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) passed = false;
        foreach (string item in demonWallSpewUnobserved)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        return ChancebulonObject("passed", passed, "checks", checks);
    }

    private void DemonWallSpewPublishGroups()
    {
        foreach (string group in demonWallSpewGroupOrder)
            if (!demonWallSpewGroups.ContainsKey(group)) demonWallSpewGroups.Add(group, new List<Dictionary<string, object>>());
        DemonWallSpewGroupWindow();
        DemonWallSpewGroupSync();
        DemonWallSpewGroupScreen();
    }

    // The window really had bullets in it, or the harness says it did not cover the volley. This is a
    // harness shortfall, not a product verdict, and it is never silently a pass.
    private void DemonWallSpewGroupWindow()
    {
        string group = "performance";
        demonWallSpewGroup = group;
        DemonWallSpewGroupCheck(group, demonWallSpewWindowBulletFrames > 0,
            "measured window contained frames with live projectiles: " + demonWallSpewWindowBulletFrames
            + " of " + demonWallSpewWindowFrames + " frames, peak " + demonWallSpewWindowPeakBullets);
        if (demonWallSpewWindowBulletFrames == 0)
        {
            DemonWallSpewUnobserved(group, "a frame with live bullets inside the measured window",
                "the window sampled " + demonWallSpewWindowFrames
                + " frames and none of them had a projectile in the world, so sampleSeconds measured silence");
            DemonWallSpewHarnessFailure("the measured window contained no frame with live bullets ("
                + demonWallSpewWindowFrames + " frames sampled)");
        }
        DemonWallSpewGroupCheck(group, demonWallSpewNonFiniteMeasurements == 0,
            "every published measurement is finite: nonFinite=" + demonWallSpewNonFiniteMeasurements);
        if (demonWallSpewNonFiniteMeasurements > 0)
            DemonWallSpewUnobserved(group, "finite frame measurements",
                demonWallSpewNonFiniteMeasurements + " measurement(s) were NaN or infinite and are published"
                + " rather than silently coerced");
    }

    // What the client really received, by id. Nothing here is answered by the authority's own numbers:
    // every value comes from the replica table on this peer.
    private void DemonWallSpewGroupSync()
    {
        demonWallSpewGroup = "peersSync";
        if (role == "A")
        {
            DemonWallSpewGroupCheck("peersSync", demonWallSpewHostIds.Count > 0,
                "authority published its wall/wave world ids: " + demonWallSpewHostIds.Count);
            if (demonWallSpewHostIds.Count == 0)
                DemonWallSpewUnobserved("peersSync", "the wall and wave world ids on the authority",
                    "no recorded wall or wave node carried a non-zero world id");
            return;
        }
        DemonWallSpewGroupCheck("peersSync", demonWallSpewRemoteReceived > 0,
            "client received replicated projectiles in remoteProjectiles: " + demonWallSpewRemoteReceived);
        DemonWallSpewGroupCheck("peersSync", demonWallSpewRemoteSampled > 0,
            "at least one replica resolved a live Projectile and was sampled: " + demonWallSpewRemoteSampled);
        DemonWallSpewGroupCheck("peersSync", demonWallSpewRemoteReceived > 0 && demonWallSpewRemoteMissingSprite == 0,
            "every sampled replica resolved a real sprite: missingSpriteSamples=" + demonWallSpewRemoteMissingSprite);
        DemonWallSpewGroupCheck("peersSync", demonWallSpewRemoteRendererDisabled == 0,
            "no sampled replica had a disabled renderer: disabledSamples=" + demonWallSpewRemoteRendererDisabled);
        bool series = false;
        foreach (Dictionary<string, object> row in demonWallSpewRemoteRows)
            if (((List<Dictionary<string, object>>)row["positions"]).Count > 1) series = true;
        DemonWallSpewGroupCheck("peersSync", series, "at least one replica has a non-empty per-frame trajectory series");
        DemonWallSpewGroupCheck("peersSync", demonWallSpewRemoteOnScreen > 0,
            "at least one replica was inside the camera viewport: onScreenSamples=" + demonWallSpewRemoteOnScreen);
        int directed = 0;
        foreach (Dictionary<string, object> row in demonWallSpewRemoteRows)
            if (!float.IsNaN((float)row["stepDirection"])) directed++;
        DemonWallSpewGroupCheck("peersSync", directed > 0,
            "at least one replica's own first observed step produced a direction for the per-id geometry join: "
            + directed);
        if (demonWallSpewRemoteReceived == 0)
            DemonWallSpewUnobserved("peersSync", "a replicated projectile received on the client",
                "remoteProjectiles was empty for the whole window, so no received bullet was ever validated");
        if (demonWallSpewRemoteSampled == 0)
            DemonWallSpewUnobserved("peersSync", "a replica whose Projectile really existed",
                "every received replica had a null or destroyed Projectile, which is a not-observed state");
        if (demonWallSpewRemoteOnScreen == 0)
            DemonWallSpewUnobserved("peersSync", "a received replica seen inside the viewport",
                "no replica projected inside the camera rectangle at any sampled frame");
        if (directed == 0)
            DemonWallSpewUnobserved("peersSync", "a replica whose first step was observable",
                "no received replica was sampled twice, so no per-id direction could be derived");
        // A truncated replica table cannot answer "which ids arrived": the wrapper joins the
        // authority's ids against exactly this table, so a cap hit here would masquerade as a sync gap.
        if (demonWallSpewRemoteIdCapDroppedIds.Count > 0)
            DemonWallSpewUnobserved("peersSync", "every replicated projectile id in the replica table",
                demonWallSpewRemoteIdCapDroppedIds.Count + " replica id(s) were discarded after the table"
                + " reached its " + DemonWallSpewRemoteMaximumIds + "-entry bound, so the received id set is"
                + " truncated and cannot be compared with the authority's published ids");
    }

    // The real screen evidence and the real picture, per peer, both named and neither standing in for
    // the other.
    private void DemonWallSpewGroupScreen()
    {
        string group = "screenVisible";
        demonWallSpewGroup = group;
        bool nodeOnScreen = false, cameraRead = false;
        foreach (DemonWallSpewNode node in demonWallSpewNodeList)
        {
            if (node.cameraSampled) cameraRead = true;
            if (node.screenSamples > 0 && node.onScreenSamples > 0) nodeOnScreen = true;
        }
        if (role == "A")
        {
            DemonWallSpewGroupCheck(group, nodeOnScreen,
                "a recorded wall or wave bullet projected inside the camera rectangle on at least one sampled frame");
            if (!nodeOnScreen)
                DemonWallSpewUnobserved(group, "a wall or wave bullet inside the camera viewport",
                    "no sampled frame put a bullet's centre inside the viewport rectangle, so the run cannot"
                    + " claim any bullet was ever on screen");
            DemonWallSpewGroupCheck(group, cameraRead, "the main camera was readable while sampling");
            if (!cameraRead)
                DemonWallSpewUnobserved(group, "a readable main camera",
                    "GameManager.MainCameraController.Camera was unavailable for the whole window");
        }
        bool landed = false;
        foreach (Dictionary<string, object> row in demonWallSpewInFireCaptures)
            if ((bool)row["landed"]) landed = true;
        DemonWallSpewGroupCheck(group, landed, "an in-fire screenshot landed on disk on this peer");
        if (!landed)
            DemonWallSpewUnobserved(group, "an in-fire screenshot on peer " + role,
                demonWallSpewCaptureRequested
                    ? "a capture was requested while bullets were alive but no non-empty PNG appeared within the timeout"
                    : "no capture was ever requested: no frame in the window had a live projectile to photograph");
        if (demonWallSpewCaptureFailed > 0)
            DemonWallSpewUnobserved(group, "every requested capture landed",
                demonWallSpewCaptureFailed + " capture request(s) never produced a non-empty file");
        // The whole-room camera fixture is what makes a 40x30 arena's bullet lanes fit one frame. If it
        // never owned the camera, the picture is a native-zoom one that cannot show them, and that is
        // said out loud instead of being read as a product result.
        if (demonWallSpewSawRoomCameraCertificate)
            DemonWallSpewGroupCheck(group, demonWallSpewCameraFixtureFrames > 0,
                "the room camera fixture owned the camera while the volley ran: fixtureFrames="
                + demonWallSpewCameraFixtureFrames + " nativeFrames=" + demonWallSpewCameraNativeFrames
                + " manualControlFrames=" + demonWallSpewCameraManualFrames);
        if (demonWallSpewSawRoomCameraCertificate && demonWallSpewCameraFixtureFrames == 0)
            DemonWallSpewUnobserved(group, "the whole-room camera fixture posed the camera",
                "the fixture was enabled but never owned the camera during the window ("
                + demonWallSpewCameraNativeFrames + " frames stayed native, of which "
                + demonWallSpewCameraManualFrames + " had MainCameraController.ManualControl set by the spawned"
                + " actor's own DemonWallController, decompiled/DemonWallController.cs:51-53), so the picture is a"
                + " native-zoom view that cannot contain the wall lanes");
    }

    // ---------------------------------------------------------------- the single-invocation pattern
    private void DemonWallSpewValidateInvocation(List<DemonWallSpewRun> kept)
    {
        DemonWallSpewRun run = kept[0];
        string roundTag = " (invocation " + run.round + ", seed " + run.seed + ")";
        int wall = 0, waveFixed = 0, conditional = 0;
        foreach (DemonWallSpewNode node in run.nodes)
        {
            if (node.family == "wall") wall++;
            else if (node.conditional) conditional++;
            else waveFixed++;
        }
        DemonWallSpewCheck(wall == DemonWallSpewWallPerRun,
            "the original fired 46 wall bullets in each of four rounds (" + wall + " recorded)" + roundTag);
        DemonWallSpewCheck(waveFixed == DemonWallSpewWaveFixedPerRun,
            "the original fired three 5-bullet wave groups in each of four rounds (" + waveFixed + " recorded)" + roundTag);
        DemonWallSpewCheck(wall + waveFixed == DemonWallSpewFixedPerRun,
            "the invocation's fixed total is the ticket's own 244 children: " + (wall + waveFixed) + roundTag);
        DemonWallSpewCheck(conditional <= DemonWallSpewConditionalPerRun,
            "the conditional extra bullet never exceeded one per wave group: " + conditional + " of at most "
            + DemonWallSpewConditionalPerRun + roundTag);
        DemonWallSpewCheck(run.rootEnded && run.rootEndTick > 0,
            "the root script's own task list ended and its tick was read: rootEndTick=" + run.rootEndTick + roundTag);

        // ---- the four rounds and the two schedules
        DemonWallSpewCheck(run.wallRows.Count == DemonWallSpewWallRowsPerRound * DemonWallSpewRounds,
            "the wall task fired exactly 16 rows in four rounds (" + run.wallRows.Count + " recorded)" + roundTag);
        DemonWallSpewCheck(run.waveGroups.Count == DemonWallSpewWaveGroupsPerRun,
            "the wave tasks fired exactly 12 groups in four rounds (" + run.waveGroups.Count + " recorded)" + roundTag);
        List<int> roundStartsFromRows = new List<int>(), roundStartsFromGroups = new List<int>();
        bool rowCountsOk = true, rowSpacingOk = true, rowSignOk = true, rowOffsetOk = true;
        List<int> rowTicks = new List<int>();
        for (int i = 0; i < run.wallRows.Count; i++)
        {
            DemonWallSpewWallRow row = run.wallRows[i];
            rowTicks.Add(row.fireTick);
            int inRound = i % DemonWallSpewWallRowsPerRound;
            bool offset;
            int expected;
            DemonWallSpewExpectedWallOffset(i, 0, out offset, out expected);
            if (row.nodes.Count != expected) rowCountsOk = false;
            if (inRound == 0)
            {
                roundStartsFromRows.Add(row.fireTick);
                // Unit 110: the four rounds are exactly the original's own Wait(110) apart.
                if (i > 0 && row.fireTick != run.wallRows[i - DemonWallSpewWallRowsPerRound].fireTick + DemonWallSpewRoundTicks)
                    rowSpacingOk = false;
            }
            else if (row.fireTick != run.wallRows[i - 1].fireTick + DemonWallSpewWallRowTicks) rowSpacingOk = false;
            float expectedSign = (i / DemonWallSpewWallRowsPerRound) % 2 != 0 ? 1f : -1f;
            if (Mathf.Abs(row.sign - expectedSign) > 1e-6f) rowSignOk = false;
            if (row.offset != offset) rowOffsetOk = false;
            // Every row of the wall task fires from the round's own origin, so the sign alternation the
            // root passed to FireWall is visible in the observed offsets themselves.
            bool rowSignObserved = true;
            for (int j = 0; j < row.nodes.Count; j++)
            {
                bool offsetOfRow;
                int countOfRow;
                float arc = DemonWallSpewExpectedWallOffset(i, j, out offsetOfRow, out countOfRow);
                float want = expectedSign * arc;
                if (Mathf.Abs(row.nodes[j].offsetX - want) > 1e-5f) rowSignObserved = false;
            }
            if (!rowSignObserved) rowSignOk = false;
        }
        DemonWallSpewCheck(rowCountsOk,
            "each wall row carried the original's own 12/11/12/11 bullets" + roundTag);
        DemonWallSpewCheck(rowSpacingOk,
            "the wall rows were fired 12 root ticks apart inside a round and 110 apart between rounds: "
            + DemonWallSpewTickList(rowTicks) + roundTag);
        DemonWallSpewCheck(roundStartsFromRows.Count == DemonWallSpewRounds
            && roundStartsFromRows.Count > 0
            && roundStartsFromRows[0] == 1,
            "the four rounds began on the root ticks the source's own Wait(110) schedule produces: "
            + DemonWallSpewTickList(roundStartsFromRows) + roundTag);
        DemonWallSpewCheck(rowSignOk,
            "the wall sign alternated the way Top() passes it: sign = (round % 2 != 0) ? +1 : -1" + roundTag);
        DemonWallSpewCheck(rowOffsetOk,
            "the odd rows used the original's offset stagger (i % 2 == 1)" + roundTag);
        List<int> groupTicks = new List<int>();
        bool groupSpacingOk = true;
        for (int i = 0; i < run.waveGroups.Count; i++)
        {
            DemonWallSpewWaveGroup group = run.waveGroups[i];
            groupTicks.Add(group.fireTick);
            int inRound = i % DemonWallSpewWaveGroupsPerRound;
            if (inRound == 0)
            {
                roundStartsFromGroups.Add(group.fireTick);
                if (i > 0 && group.fireTick != run.waveGroups[i - DemonWallSpewWaveGroupsPerRound].fireTick + DemonWallSpewRoundTicks)
                    groupSpacingOk = false;
            }
            else if (group.fireTick != run.waveGroups[i - 1].fireTick + DemonWallSpewWaveGroupTicks) groupSpacingOk = false;
        }
        DemonWallSpewCheck(groupSpacingOk,
            "the wave groups were fired 40 root ticks apart inside a round and 110 apart between rounds: "
            + DemonWallSpewTickList(groupTicks) + roundTag);
        // The two tasks are concurrent, not sequential: each round starts both on the SAME root tick,
        // and the wave task's second group lands after the wall task's last row of that round.
        bool concurrentOk = roundStartsFromRows.Count == roundStartsFromGroups.Count
            && roundStartsFromRows.Count == DemonWallSpewRounds;
        for (int i = 0; i < roundStartsFromRows.Count && concurrentOk; i++)
            if (roundStartsFromRows[i] != roundStartsFromGroups[i]) concurrentOk = false;
        for (int i = 0; i < DemonWallSpewRounds && concurrentOk; i++)
        {
            int start = roundStartsFromRows[i];
            int lastRow = start + (DemonWallSpewWallRowsPerRound - 1) * DemonWallSpewWallRowTicks;
            int secondGroup = start + DemonWallSpewWaveGroupTicks;
            if (secondGroup <= lastRow) concurrentOk = false;
            int thirdGroup = start + 2 * DemonWallSpewWaveGroupTicks;
            if (thirdGroup >= start + DemonWallSpewRoundTicks) concurrentOk = false;
        }
        DemonWallSpewCheck(concurrentOk,
            "FireWall and FireWaves ran as two concurrent tasks on one root: each round started both on the same"
            + " tick, and the wave groups straddled the wall rows inside the round" + roundTag);
        // The ticket's caution about the root tick is measured, not assumed. In this source the wave
        // task is fully inside its own round (its last group fires 80 of the 110 ticks after the round
        // start), so the straddle the ticket describes cannot occur here; that is recorded as an
        // uncovered boundary with the measured margin instead of being asserted or quietly dropped.
        int margin = DemonWallSpewRoundTicks - 2 * DemonWallSpewWaveGroupTicks;
        if (margin > 0)
            DemonWallSpewUncovered("a wave task straddling into the next round",
                "the third wave group fires 80 of the round's own 110 ticks after the round starts (margin "
                + margin + " ticks), so the original's own schedule never carries a wave task into the next"
                + " round; the two schedules' different timings are asserted instead, and no bullet's lifetime"
                + " is taken from the root's tick");
        // ---- the wave fan, the muzzle choice and the conditional bullet
        bool fanOk = true, fanCountOk = true, muzzleOk = true, muzzleMemberOk = true, suppressOk = true;
        bool conditionalOk = true, conditionalAimOk = true, muzzleSharedOk = true;
        int conditionalChecked = 0;
        for (int i = 0; i < run.waveGroups.Count; i++)
        {
            DemonWallSpewWaveGroup group = run.waveGroups[i];
            int round = i / DemonWallSpewWaveGroupsPerRound;
            int expectedIndex = (round + 1) % 2;
            string[] set = DemonWallSpewMuzzleSet(round);
            if (group.nodes.Count < DemonWallSpewFanBullets) fanCountOk = false;
            if (string.IsNullOrEmpty(group.muzzle)) muzzleOk = false;
            bool member = false;
            foreach (string name in set) if (string.Equals(name, group.muzzle, StringComparison.Ordinal)) member = true;
            if (!member) muzzleMemberOk = false;
            for (int j = 0; j < group.nodes.Count; j++)
            {
                DemonWallSpewNode node = group.nodes[j];
                if (j < DemonWallSpewFanBullets)
                {
                    float want = DemonWallSpewExpectedFanDirection(j);
                    if (Mathf.Abs(Mathf.DeltaAngle(node.direction, want)) > .01f) fanOk = false;
                    // FireWaves passes `j != 2` as suppressVfx, so the middle bullet of each fan is the
                    // one that carries the VFX and the other four suppress it.
                    if (node.suppressVfx != (j != 2)) suppressOk = false;
                    if (!string.Equals(node.muzzle, group.muzzle, StringComparison.Ordinal)) muzzleSharedOk = false;
                }
                else
                {
                    conditionalChecked++;
                    if (!node.suppressVfx) conditionalOk = false;
                    if (float.IsNaN(node.aimDirection)
                        || Mathf.Abs(Mathf.DeltaAngle(node.direction, node.aimDirection)) > .01f) conditionalOk = false;
                    if (float.IsNaN(node.aimDirection)
                        || BraveMathCollege.AbsAngleBetween(DemonWallSpewWallDirection, node.aimDirection) >= DemonWallSpewAimWindow)
                        conditionalAimOk = false;
                    if (!string.Equals(node.muzzle, group.muzzle, StringComparison.Ordinal)) muzzleSharedOk = false;
                }
            }
            // The measured geometric half of the conditional bullet's own condition, per group and
            // independent of whether the random draw produced it.
            if (float.IsNaN(group.aimDirection))
                conditionalAimOk = false;
        }
        DemonWallSpewCheck(fanCountOk && fanCountOk == (run.waveGroups.Count > 0),
            "every wave group carried the original's five fan bullets" + roundTag);
        DemonWallSpewCheck(fanOk,
            "the five fan directions are the original's SubdivideArc(-115, 50, 5, j) in fire order" + roundTag);
        DemonWallSpewCheck(suppressOk,
            "the fan's middle bullet (j == 2) is the one FireWaves does not suppress, and the other four are"
            + " suppressed, exactly as `j != 2` says" + roundTag);
        DemonWallSpewCheck(muzzleOk && muzzleMemberOk,
            "every wave group drew its muzzle from DemonWallSpew1.shootPoints[(round + 1) % 2], the set the"
            + " original's own table gives that round" + roundTag);
        DemonWallSpewCheck(muzzleSharedOk,
            "all five fan bullets of a group, and its conditional bullet when present, shared one muzzle" + roundTag);
        if (conditionalChecked > 0)
        {
            DemonWallSpewCheck(conditionalOk && conditionalAimOk,
                "every conditional bullet that really appeared carried the original's own aim direction and"
                + " suppressed VFX, and its aim was inside the 45-degree window the source requires ("
                + conditionalChecked + " checked)" + roundTag);
        }
        else
            DemonWallSpewUncovered("a conditional bullet in this invocation",
                "this invocation's own Random.value draw produced no conditional bullet; the geometric half of"
                + " its condition is published per group and the random half is never forced");
        // ---- the nodes themselves
        int endsObserved = 0, lifetimeViolations = 0, spawnOffsetBad = 0, spawnMuzzleBad = 0;
        int resourcesOk = 0, damageOk = 0, idsOk = 0;
        foreach (DemonWallSpewNode node in run.nodes)
        {
            string tag = " " + node.family + " index " + node.runIndex + tag2(node);
            if (node.prefab != null && node.sprite != null && node.width > 0f && node.height > 0f && node.rendererEnabled)
                resourcesOk++;
            if (node.damage > 0f && node.hitsPlayer) damageOk++;
            if (node.worldId != 0) idsOk++;
            DemonWallSpewCheck(node.endTick >= 0, "native termination observed" + tag);
            if (node.endTick >= 0) endsObserved++;
            // The per-node lifetime begins at the node's own fire, never at the root's tick: a node can
            // only ever end at or after the tick its own script fired it on.
            if (node.endTick >= 0 && node.endTick < node.fireTick) lifetimeViolations++;
            if (node.fireTick < 1 || node.fireTick > run.rootEndTick + 1) lifetimeViolations++;
            if (node.family == "wall" && !node.spawnMatchesOffset) spawnOffsetBad++;
            if (node.family == "wave" && !node.spawnMatchesMuzzle) spawnMuzzleBad++;
            DemonWallSpewCheck(node.family != "wall" || node.spawnMatchesOffset,
                "the wall bullet spawned at the original's own FireWall offset" + tag);
            DemonWallSpewCheck(node.family != "wave" || node.spawnMatchesMuzzle,
                "the wave bullet spawned at the muzzle transform's own world position" + tag);
        }
        DemonWallSpewCheck(endsObserved == run.nodes.Count,
            "every recorded child reached a native termination: " + endsObserved + " of " + run.nodes.Count + roundTag);
        DemonWallSpewCheck(lifetimeViolations == 0,
            "every child's own lifetime began at its own fire tick and ended inside its own invocation: "
            + lifetimeViolations + " violation(s)" + roundTag);
        DemonWallSpewCheck(spawnOffsetBad == 0 && spawnMuzzleBad == 0,
            "no child's spawn position disagreed with the offset the original's own Fire call passed (badOffset="
            + spawnOffsetBad + ", badMuzzle=" + spawnMuzzleBad + ")" + roundTag);
        DemonWallSpewCheck(resourcesOk == run.nodes.Count,
            "every child owned a real resource with dimensions and an enabled renderer: " + resourcesOk
            + " of " + run.nodes.Count + roundTag);
        DemonWallSpewCheck(damageOk == run.nodes.Count,
            "every child carried normal damage and player collision: " + damageOk + " of " + run.nodes.Count + roundTag);
        DemonWallSpewCheck(idsOk == run.nodes.Count,
            "every child was assigned a native world id: " + idsOk + " of " + run.nodes.Count + roundTag);
        // The whole family's direction and speed, read off the real children.
        int directionBad = 0, speedBad = 0;
        float wallXMin = float.MaxValue, wallXMax = float.MinValue;
        foreach (DemonWallSpewNode node in run.nodes)
        {
            if (Mathf.Abs(node.speed - DemonWallSpewSpeed) > .001f) speedBad++;
            if (node.family == "wall")
            {
                if (Mathf.Abs(Mathf.DeltaAngle(node.direction, DemonWallSpewWallDirection)) > .01f) directionBad++;
                wallXMin = Mathf.Min(wallXMin, node.origin.x);
                wallXMax = Mathf.Max(wallXMax, node.origin.x);
            }
        }
        DemonWallSpewCheck(speedBad == 0, "every child travelled at the original's speed 7: " + speedBad + " violation(s)" + roundTag);
        DemonWallSpewCheck(directionBad == 0, "every wall bullet flew at the original's -90 degrees every round: "
            + directionBad + " violation(s)" + roundTag);
        DemonWallSpewCheck(run.nodes.Count > 0 && wallXMax - wallXMin > DemonWallSpewWallArcSweep * .5f,
            "the two wall signs really swept the lanes either side of the actor: x span "
            + (wallXMax - wallXMin).ToString("F3", CultureInfo.InvariantCulture) + roundTag);
        if (demonWallSpewMotion) DemonWallSpewValidateMotion(run);
        else
        {
            int anchored = 0, anchorBad = 0, anchorNextBad = 0;
            foreach (DemonWallSpewNode node in run.nodes)
            {
                if (node.anchorTick < 0) continue;
                anchored++;
                if (!DemonWallSpewFinite(node.anchorResidual) || node.anchorResidual > DemonWallSpewMotionTolerance) anchorBad++;
                if (node.anchorNextTick >= 0 && (!DemonWallSpewFinite(node.anchorNextResidual)
                    || node.anchorNextResidual > DemonWallSpewMotionTolerance)) anchorNextBad++;
            }
            DemonWallSpewCheck(anchored > 0 && anchorBad == 0,
                "the anchoring sample at tick 1 sits exactly one straight step from the spawn position: anchored "
                + anchored + ", out of tolerance " + anchorBad + roundTag);
            DemonWallSpewCheck(anchored > 0 && anchorNextBad == 0,
                "the sample at tick 2 sits exactly two straight steps from the spawn position: out of tolerance "
                + anchorNextBad + roundTag);
        }
        // The muzzle randomization the ticket names: recorded as evidence, so a run that happened to
        // draw one muzzle from a set of four is visible instead of inferred.
        Log("DEMONWALL-SPEW muzzle sets run=" + run.round + " groups=" + run.waveGroups.Count);
    }

    private static string tag2(DemonWallSpewNode node)
    {
        return node.run == null ? "" : (" invocation " + node.run.round);
    }

    // Motion-only: the closed-form scoring of the original's own straight-line motion against the
    // observed per-tick series. The expectation is the source's formula, read-only; the measurement is
    // the real bullet's position.
    private void DemonWallSpewValidateMotion(DemonWallSpewRun run)
    {
        int scored = 0, lateralBad = 0, alongBad = 0, directionDrift = 0, speedDrift = 0, firstSampleBad = 0;
        foreach (DemonWallSpewNode node in run.nodes)
        {
            Vector2 heading = BraveMathCollege.DegreesToVector(node.direction);
            Vector2 perpendicular = BraveMathCollege.DegreesToVector(node.direction + 90f);
            bool first = true;
            foreach (DemonWallSpewSample sample in node.motion)
            {
                scored++;
                Vector2 point = new Vector2(sample.x, sample.y) - node.origin;
                float along = Vector2.Dot(point, heading);
                float lateral = Vector2.Dot(point, perpendicular);
                float expectedAlong = node.speed / 60f * (float)sample.tick;
                if (!DemonWallSpewFinite(along) || !DemonWallSpewFinite(expectedAlong)
                    || Mathf.Abs(along - expectedAlong) > DemonWallSpewMotionTolerance) alongBad++;
                if (!DemonWallSpewFinite(lateral) || Mathf.Abs(lateral) > DemonWallSpewMotionTolerance) lateralBad++;
                if (Mathf.Abs(Mathf.DeltaAngle(sample.direction, node.direction)) > .01f) directionDrift++;
                if (Mathf.Abs(sample.speed - node.speed) > .001f) speedDrift++;
                if (first && sample.tick != 1) firstSampleBad++;
                first = false;
            }
            if (node.motion.Count > 0 && node.motion[0].tick != 1) firstSampleBad++;
        }
        if (scored == 0)
        {
            DemonWallSpewUnobserved("objectExists", "a sampled wall/wave flight to score",
                "no per-tick sample was recorded for any child, so the straight-line motion was never measured");
            return;
        }
        DemonWallSpewCheck(alongBad == 0,
            "every sampled child position equals its own spawn position plus the original's straight-line travel ("
            + scored + " samples, " + alongBad + " out of tolerance)");
        DemonWallSpewCheck(lateralBad == 0,
            "no child drifted off its own fire direction: " + lateralBad + " out of tolerance");
        DemonWallSpewCheck(directionDrift == 0 && speedDrift == 0,
            "every child kept the direction and speed its own Fire call gave it (directionDrift="
            + directionDrift + ", speedDrift=" + speedDrift + ")");
        DemonWallSpewCheck(firstSampleBad == 0,
            "every child's first sampled tick is tick 1, i.e. its own flight starts one tick after spawn: "
            + firstSampleBad + " violation(s)");
        if (demonWallSpewMotionDropped > 0)
            Log("DEMONWALL-SPEW motion series truncation counted=" + demonWallSpewMotionDropped);
    }

    private static string DemonWallSpewTickList(List<int> ticks)
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        for (int i = 0; i < ticks.Count; i++)
        {
            if (i > 0) text.Append(",");
            text.Append(ticks[i].ToString(CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    private List<Dictionary<string, object>> DemonWallSpewNodeRows(string family)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (DemonWallSpewNode node in demonWallSpewNodeList)
        {
            if (family != null && node.family != family) continue;
            List<Dictionary<string, object>> motion = new List<Dictionary<string, object>>();
            for (int i = 0; i < node.motion.Count && i < DemonWallSpewMotionRowsPerNode; i++)
            {
                DemonWallSpewSample sample = node.motion[i];
                motion.Add(ChancebulonObject("tick", sample.tick, "x", sample.x, "y", sample.y,
                    "direction", sample.direction, "speed", sample.speed));
            }
            rows.Add(ChancebulonObject("ordinal", node.ordinal, "family", node.family,
                "run", node.run == null ? -1 : node.run.round, "runIndex", node.runIndex,
                "row", node.row == null ? -1 : node.row.ordinal, "group", node.group == null ? -1 : node.group.ordinal,
                "groupIndex", node.groupIndex, "conditional", node.conditional, "suppressVfx", node.suppressVfx,
                "bankKey", node.bankKey, "muzzle", node.muzzle, "worldId", node.worldId, "fireTick", node.fireTick,
                "direction", node.direction, "speed", node.speed,
                "offsetX", node.offsetX, "offsetY", node.offsetY, "offsetRotation", node.offsetRotation,
                "transformX", node.transformX, "transformY", node.transformY, "transformRotation", node.transformRotation,
                "aimDirection", node.aimDirection, "aimWithinWindow", node.aimWithinWindow,
                "spawnMatchesOffset", node.spawnMatchesOffset, "spawnMatchesMuzzle", node.spawnMatchesMuzzle,
                "prefab", node.prefab, "sprite", node.sprite, "spriteId", node.spriteId, "material", node.material,
                "components", node.components, "width", node.width, "height", node.height,
                "rendererEnabled", node.rendererEnabled, "damage", node.damage,
                "originX", node.origin.x, "originY", node.origin.y,
                "collidesWithPlayer", node.hitsPlayer, "collidesWithTileMap", node.hitsTiles,
                "firstMovedTick", node.firstMovedTick, "staticSamples", node.staticSamples,
                "anchorTick", node.anchorTick, "anchorResidual", node.anchorResidual,
                "anchorNextTick", node.anchorNextTick, "anchorNextResidual", node.anchorNextResidual,
                "onScreenSamples", node.onScreenSamples, "screenSamples", node.screenSamples,
                "firstOnScreenTick", node.firstOnScreenTick, "lastOnScreenTick", node.lastOnScreenTick,
                "cameraSampled", node.cameraSampled, "cameraAvailable", node.cameraAvailable,
                "endTick", node.endTick, "termination", node.termination, "nativeTermination", node.nativeTermination,
                "samples", node.samples, "motionSamplesDropped", node.motionSamplesDropped,
                "motion", motion));
        }
        return rows;
    }

    private void WriteDemonWallSpewEvidence()
    {
        List<Dictionary<string, object>> runs = new List<Dictionary<string, object>>();
        foreach (DemonWallSpewRun run in demonWallSpewRuns)
        {
            List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
            foreach (DemonWallSpewWallRow row in run.wallRows)
            {
                List<Dictionary<string, object>> nodes = new List<Dictionary<string, object>>();
                foreach (DemonWallSpewNode node in row.nodes)
                    nodes.Add(ChancebulonObject("index", node.groupIndex, "worldId", node.worldId,
                        "offsetX", node.offsetX, "originX", node.origin.x, "originY", node.origin.y,
                        "direction", node.direction, "speed", node.speed));
                rows.Add(ChancebulonObject("ordinal", row.ordinal, "round", row.round, "fireTick", row.fireTick,
                    "offset", row.offset, "sign", row.sign, "expectedCount", row.expectedCount,
                    "nodes", nodes));
            }
            List<Dictionary<string, object>> groups = new List<Dictionary<string, object>>();
            foreach (DemonWallSpewWaveGroup group in run.waveGroups)
            {
                List<Dictionary<string, object>> nodes = new List<Dictionary<string, object>>();
                foreach (DemonWallSpewNode node in group.nodes)
                    nodes.Add(ChancebulonObject("index", node.groupIndex, "conditional", node.conditional,
                        "worldId", node.worldId, "direction", node.direction, "suppressVfx", node.suppressVfx,
                        "aimDirection", node.aimDirection, "aimWithinWindow", node.aimWithinWindow,
                        "originX", node.origin.x, "originY", node.origin.y,
                        "expectedDirection", node.conditional ? node.direction
                            : DemonWallSpewExpectedFanDirection(node.groupIndex)));
                groups.Add(ChancebulonObject("ordinal", group.ordinal, "round", group.round, "fireTick", group.fireTick,
                    "muzzle", group.muzzle, "muzzleX", group.muzzleX, "muzzleY", group.muzzleY,
                    "muzzleRotation", group.muzzleRotation, "aimDirection", group.aimDirection,
                    "aimWithinWindow", !float.IsNaN(group.aimDirection) && BraveMathCollege.AbsAngleBetween(
                        DemonWallSpewWallDirection, group.aimDirection) < DemonWallSpewAimWindow,
                    "muzzleSetIndex", (group.round + 1) % 2,
                    "conditionalPresent", group.nodes.Count > DemonWallSpewFanBullets, "nodes", nodes));
            }
            runs.Add(ChancebulonObject("round", run.round, "seed", run.seed,
                "originX", run.originX, "originY", run.originY,
                "rootEndTick", run.rootEndTick, "rootEnded", run.rootEnded,
                "wallNodes", run.wallNodes, "waveFixedNodes", run.waveFixedNodes,
                "waveConditionalNodes", run.waveConditionalNodes,
                "fixedNodes", run.wallNodes + run.waveFixedNodes,
                "wallRows", rows, "waveGroups", groups, "targetPresent", run.targetPresent));
        }
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "demonwall-spew-frames.tsv")))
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
        List<Dictionary<string, object>> hostIds = new List<Dictionary<string, object>>();
        foreach (uint id in demonWallSpewHostIds) hostIds.Add(ChancebulonObject("worldId", id));
        Dictionary<string, object> groupsOut = new Dictionary<string, object>();
        foreach (string group in demonWallSpewGroupOrder) groupsOut.Add(group, DemonWallSpewGroupRow(group));
        List<DemonWallSpewRun> kept = KeptDemonWallSpewRuns();
        int wallNodes = 0, waveNodes = 0, conditionalNodes = 0;
        foreach (DemonWallSpewNode node in demonWallSpewNodeList)
        {
            if (node.family == "wall") wallNodes++;
            else if (node.conditional) conditionalNodes++;
            else waveNodes++;
        }
        Dictionary<string, object> evidence = ChancebulonObject("schema", 1, "issue", DemonWallSpewIssue(),
            "instanceId", projectileInstanceId, "testId", DemonWallSpewTestId, "projectileId", DemonWallSpewProjectilePatternId,
            "role", role, "validated", demonWallSpewValidated, "passed", demonWallSpewPassed,
            "harnessFailed", demonWallSpewHarnessFailed, "harnessReason", demonWallSpewHarnessReason,
            "status", demonWallSpewHarnessFailed ? "FAIL_HARNESS"
                : demonWallSpewPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "selector", typeof(DemonWallSpew1).FullName, "runtimeType", typeof(DemonWallSpew1).FullName,
            "bankKey", DemonWallSpewWallBankKey, "waveBankKey", DemonWallSpewWaveBankKey,
            "measurement", demonWallSpewMotion ? "Motion" : "Performance",
            "observationArgPresent", demonWallSpewAimArgPresent, "countArgPresent", demonWallSpewCountArgPresent,
            "actorEntry", demonWallSpewMatchedEntry, "bankMatches", demonWallSpewBankMatches,
            "bankScanned", demonWallSpewBankScanned, "bankSkippedNoHealthHaver", demonWallSpewBankNoHealth,
            "bankSkippedMissingTransforms", demonWallSpewBankMissingTransforms, "bankScan", demonWallSpewBankScan,
            "muzzleSets", DemonWallSpewMuzzleSets(),
            "seedsTried", demonWallSpewSeedsTried, "runs", runs,
            "keptRuns", kept.Count, "validatedInvocations", kept.Count,
            "wallNodes", wallNodes, "waveNodes", waveNodes, "conditionalNodes", conditionalNodes,
            "fixedPerRun", DemonWallSpewFixedPerRun, "wallPerRun", DemonWallSpewWallPerRun,
            "waveFixedPerRun", DemonWallSpewWaveFixedPerRun, "conditionalMaxPerRun", DemonWallSpewConditionalPerRun,
            "conditionalObserved", demonWallSpewConditionalObserved,
            "allWallNodes", DemonWallSpewNodeRows("wall"),
            "allWaveNodes", DemonWallSpewNodeRows("wave"),
            "conclusions", groupsOut,
            "unobserved", demonWallSpewUnobserved.Count > 0, "unobservedCount", demonWallSpewUnobserved.Count,
            "unobservedItems", demonWallSpewUnobserved,
            "hostIds", hostIds,
            "remoteProjectiles", demonWallSpewRemoteRows,
            "remoteReceived", demonWallSpewRemoteReceived,
            "remoteSampled", demonWallSpewRemoteSampled,
            "remoteOnScreenSamples", demonWallSpewRemoteOnScreen,
            "remoteMissingProjectileSamples", demonWallSpewRemoteMissingProjectile,
            "remoteMissingSpriteSamples", demonWallSpewRemoteMissingSprite,
            "remoteRendererDisabledSamples", demonWallSpewRemoteRendererDisabled,
            "remoteRowsDropped", demonWallSpewRemoteRowsDropped,
            "remoteSeriesDropped", demonWallSpewRemoteSeriesDropped,
            "remoteIdsDropped", demonWallSpewRemoteIdCapDroppedIds.Count,
            "remoteIdLimit", DemonWallSpewRemoteMaximumIds,
            "remoteSampleLimit", DemonWallSpewRemoteMaximumSamples,
            "nodeDrops", demonWallSpewNodeDrops, "nodeLimit", DemonWallSpewMaximumNodes,
            "motionSamplesDropped", demonWallSpewMotionDropped, "motionSampleLimit", DemonWallSpewMotionRowsPerNode,
            "windowFrames", demonWallSpewWindowFrames,
            "windowBulletFrames", demonWallSpewWindowBulletFrames,
            "windowPeakBullets", demonWallSpewWindowPeakBullets,
            "windowCoveredVolley", demonWallSpewRunCoveredWindow,
            "roomCameraCertificateRead", demonWallSpewSawRoomCameraCertificate,
            "cameraFixtureFrames", demonWallSpewCameraFixtureFrames,
            "cameraNativeFrames", demonWallSpewCameraNativeFrames,
            "cameraManualControlFrames", demonWallSpewCameraManualFrames,
            "demonWallControllerPresent", demonWallSpewControllerPresent,
            "nonFiniteMeasurements", demonWallSpewNonFiniteMeasurements,
            "inFireCaptures", demonWallSpewInFireCaptures,
            "inFireCaptureLandings", DemonWallSpewCaptureLandings(),
            "unbound", demonWallSpewUnbound, "duplicates", demonWallSpewDuplicates,
            "checks", demonWallSpewChecks,
            "uncovered", demonWallSpewUncovered, "uncoveredCount", demonWallSpewUncoveredItems.Count,
            "uncoveredItems", demonWallSpewUncoveredItems,
            "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", demonWallSpewObservedSeconds, "frames", times.Count,
            "p50Ms", ProjectileCasePercentile(times, .5f), "p95Ms", ProjectileCasePercentile(times, .95f),
            "p99Ms", ProjectileCasePercentile(times, .99f), "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100, "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "fixtureHealth", InstanceFixtureHealth, "fixtureHealthPlayers", demonWallSpewHealthRows,
            "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "boundary", "One complete original DemonWallSpew1 invocation per recorded seed: the 4 rounds of 110"
                + " ticks, the 16 wall rows and the 12 wave groups are all fired by the original and all"
                + " recorded; nothing is cropped, re-weighted or reduced, and the wrap that limits the"
                + " conditional bullet to three per invocation is left to the original's own Random draw. The"
                + " wall and wave bullets are scored against read-only re-implementations of the source's own"
                + " two offsets (Offset(sign * SubdivideArc(2, 9.5, 12, j, offset)) for the wall and"
                + " SubdivideArc(-115, 50, 5, j) for the wave) and its straight-line motion; none of them ever"
                + " drives a bullet. rendererEnabled is Unity's Renderer.enabled component flag and is never"
                + " presented as evidence that a bullet reached the screen; onScreenSamples is the separate,"
                + " real viewport evidence, computed with camera.WorldToViewportPoint against the live main"
                + " camera. The in-fire PNGs are the human-checkable artifact: their rows carry the request"
                + " frame and say so. The anchoring pair is (1 -> 2), the first two ticks of each bullet's own"
                + " flight, and it is asserted per node. Every child's lifetime is its own, read from its own"
                + " clamp; the root's tick is never used as a bullet's lifetime.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("Demon wall spew evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }

    private List<Dictionary<string, object>> DemonWallSpewMuzzleSets()
    {
        List<Dictionary<string, object>> sets = new List<Dictionary<string, object>>();
        if (DemonWallSpew1.shootPoints == null) return sets;
        for (int i = 0; i < DemonWallSpew1.shootPoints.Length; i++)
        {
            List<string> names = new List<string>();
            if (DemonWallSpew1.shootPoints[i] != null)
                foreach (string name in DemonWallSpew1.shootPoints[i]) names.Add(name);
            sets.Add(ChancebulonObject("index", i, "rounds", i == 0 ? "round 1 and round 3" : "round 0 and round 2",
                "muzzles", names));
        }
        return sets;
    }

    private int DemonWallSpewCaptureLandings()
    {
        int landed = 0;
        foreach (Dictionary<string, object> row in demonWallSpewInFireCaptures)
            if ((bool)row["landed"]) landed++;
        return landed;
    }
}
