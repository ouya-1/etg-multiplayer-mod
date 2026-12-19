// #52: the original BulletShotgunManBlueBasicAttack1 -- the 5+4 staggered waves and the conditional
// re-aim between them.
// Contract: docs/current/projectile-family-batches-20261017.md (W3), shape copied from
// etg-test-lab/offline/Gameplay/RealPlayShotgrubManAttackInstance.cs (#50/#51) and etg-test-lab/offline/Gameplay/RealPlayRedShotgunInstance.cs (#36).
//
// Measured original (decompiled/BulletShotgunManBlueBasicAttack1.cs, sha256
// 72614C106606FCF8528B3112DED54E641774E0E17C3C8AFA2C66B368DD23B005):
//   float aimDirection = base.AimDirection;
//   for (int i = -2; i <= 2; i++) Fire(new Direction(i * 20 + aimDirection), new Speed(5f));
//   yield return Wait(40);
//   if (!base.BulletBank || !base.BulletBank.behaviorSpeculator.IsStunned) {
//       if (BraveMathCollege.AbsAngleBetween(base.AimDirection, aimDirection) > 30f)
//           aimDirection = base.AimDirection;
//       for (float num = -1.5f; num <= 1.5f; num += 1f)
//           Fire(new Direction(num * 20f + aimDirection), new Speed(5f));
//   }
// so: wave 1 is five bullets at -40/-20/0/+20/+40 around the aim captured when the script started;
// exactly 40 ticks later wave 2 is four bullets at -30/-10/+10/+30 around either that SAME captured
// aim (a small change) or the CURRENT aim (a change wider than 30 degrees); and a stunned actor gets
// no second wave at all.
//
// What this driver is allowed to do, and what it is not:
//   * the bullets are produced by the real BulletShotgunManBlueBasicAttack1 script running on a real
//     AIBulletBank; the probe never constructs a Bullet and never calls Fire itself.
//   * the actor is discovered from the live EnemyDatabase by the ORIGINAL selector that the prefab's
//     own configured attack behaviours carry -- a real resolved script class, never a guessed GUID.
//     `BulletShotgunManBlueBasicAttack1` has no referencers in decompiled/. Zero matches is
//     FAIL_HARNESS and is never recorded as a product failure. Several matches take the
//     lexicographically smallest entry name and register the rest.
//   * the original passes NO bullet type and NO bank key, so Bullet.BankName is null and the game
//     resolves its own "default" entry. That fallback is not a distinguishing key (every bank has
//     it) and is therefore never used for discovery -- it is only recorded.
//   * the aim is read with the original's OWN expression, `(Bank.PlayerPosition() - root.Position)
//     .ToAngle()`, evaluated on the live objects at the same instant the original evaluates it. The
//     mirror never drives the bullet and is never fitted to the observed directions.
//   * three independently selectable, independently judged samples run in one Motion run:
//     `small`  -- the player moves by a non-zero change of at most 30 degrees, so wave 2 keeps the
//                 ORIGINAL centre;
//     `large`  -- the player moves by more than 30 degrees, so wave 2 takes the NEW aim;
//     `stunned`-- the game's own BehaviorSpeculator.Stun() was really called and no second wave fires.
//     A sample whose geometry the arena cannot produce is reported as uncovered, never fabricated.
//   * the movement itself is a MEASURED input, not a request. Both staged points are laid out as the
//     HITBOX CENTRE the original's own `PlayerPosition()` reads (the transform the driver warps is
//     derived from it with the live offset), the destination is chosen from radii the live room really
//     accepts, the player is read back after the warp, and the two live readings at the two fire
//     instants are published with their angle and distance. "The player really moved before the
//     decision" is a PRECONDITION that FAILS the sample; without it a stale aim would be compared
//     with itself and both branches would appear to pass.
//   * the aim source is staged too: the actor's own target is the local player (`PlayerTarget`), and a
//     multiplayer redirect of that enemy at a remote player proxy (`AIActor.OverrideTarget`) is cleared
//     immediately before the original's own `PlayerPosition()` read. Every redirect is counted and the
//     proxy's position published, so a different aim source is visible in the evidence rather than
//     being mistaken for "the player did not move".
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
    private const string BlueShotgunInstanceId = "blue-shotgun-staggered-waves";
    private const string BlueShotgunAimArgument = "-etgm-blue-shotgun-aim";
    private const string BlueShotgunSmall = "small";
    private const string BlueShotgunLarge = "large";
    private const string BlueShotgunStunned = "stunned";
    private const string BlueShotgunAll = "all";
    // The original's own constants.
    private const int BlueShotgunFirstWaveLength = 5;
    private const int BlueShotgunSecondWaveLength = 4;
    private const float BlueShotgunSpeed = 5f;
    private const int BlueShotgunWaitTicks = 40;
    private const float BlueShotgunReaimDegrees = 30f;
    // What each sample asks of the player's movement. The MEASURED delta is published and asserted
    // against the original's own 30-degree threshold; these two are only the staging targets.
    private const float BlueShotgunSmallTarget = 15f;
    private const float BlueShotgunLargeTarget = 90f;
    // The stunned sample drives the game's own API. The duration only has to outlive the 40-tick
    // window; whether it really took is read back from the live IsStunned timer and published.
    private const float BlueShotgunStunSeconds = 8f;
    // One sample's budget in real seconds: wave 1 fires at tick 0, wave 2 at tick 40, and the script
    // then ends. The budget is generous enough for the stunned sample, whose script ends only after
    // the decision tick, without ever cropping a wave.
    private const float BlueShotgunCaseSeconds = 10f;
    private const int BlueShotgunCaseBudgetTicks = 90;
    // The player is moved once the root script's own tick clock has passed this point, i.e. well
    // inside the 40-tick window and never after the decision. The tick the move was really applied
    // at is published, so "before the decision" is a measured fact rather than an assumption.
    private const int BlueShotgunWarpTick = 12;
    // The decision tick: wave 1 fires during the root's first DoTick (Bullet.DoTick runs the script
    // task first and increments Tick afterwards), and Wait(40) resumes on the 41st, so the second
    // wave fires at Tick == 40. The gap is asserted as exactly 40 and this anchor is published.
    private const int BlueShotgunDecisionTick = 40;
    // How far from the root the player is staged. The angle the original reads is the angle from the
    // root to the player, so orbiting at a fixed radius changes that angle by exactly the orbit.
    // The original reads `(PlayerPosition() - root.Position).ToAngle()`, and `PlayerPosition()` is the
    // player's HITBOX centre, never the transform `WarpToPoint` moves. Both staged points below are
    // therefore laid out as hitbox centres, and the LIVE offset between the hitbox centre and the
    // transform is subtracted right before the warp, so the angle the original reads really is the
    // angle the sample asked for instead of that angle plus the rig's own offset.
    private const float BlueShotgunOrbitRadius = 8f;
    private const float BlueShotgunBaseAngle = 90f;
    // How close the LIVE hitbox centre must be to the point the driver laid out before the movement
    // counts as having happened at all. This is a staging tolerance and never a judging threshold:
    // the original's own 30-degree decision is still judged above it, unchanged.
    private const float BlueShotgunMoveTolerance = .5f;
    // If the room cannot hold the 8-unit orbit point, a closer radius is laid out instead; the radius
    // really used is published with the floor cell that accepted it. No point is ever invented.
    private static readonly float[] BlueShotgunMoveRadii = new float[] { BlueShotgunOrbitRadius, 6f, 4f };
    private const int BlueShotgunSeed = 520052;

    private bool BlueShotgunMode
    {
        get { return projectileInstanceId == BlueShotgunInstanceId; }
    }

    // The requested sample. `all` (the default, and the only value the wrapper passes) runs all
    // three samples in one Motion run; each sample keeps its own named checks and its own verdict,
    // so a pass on one can never stand in for another.
    private string BlueShotgunAim
    {
        get
        {
            string value = Arg(BlueShotgunAimArgument);
            if (value == BlueShotgunSmall || value == BlueShotgunLarge || value == BlueShotgunStunned)
                return value;
            return BlueShotgunAll;
        }
    }

    private bool BlueShotgunSampleSelected(string name)
    {
        string wanted = BlueShotgunAim;
        return wanted == BlueShotgunAll || wanted == name;
    }

    // The case names in run order. A single-sample selection runs only that one, so triaging one
    // sample never costs the other two's evidence and never silently reports their checks.
    private string[] BlueShotgunSelectedCases()
    {
        List<string> names = new List<string>();
        foreach (string name in new string[] { BlueShotgunSmall, BlueShotgunLarge, BlueShotgunStunned })
            if (BlueShotgunSampleSelected(name)) names.Add(name);
        return names.ToArray();
    }

    private sealed class BlueShotgunSample
    {
        public int tick;
        public float x, y, direction, speed;
        public float aimMirror;
        public bool stunned;
    }

    private sealed class BlueShotgunWave
    {
        public int index;
        // The root script's own Tick at the instant this wave's bullets were fired. It is the clock
        // the original's Wait(40) runs on, so the gap between the two waves is asserted in ticks.
        public int rootTick = -1;
        public int firstFrame = -1;
        // The read-only mirror of the original's own `base.AimDirection` at the fire instant, with
        // the objects it was computed from, so the number can be recomputed by the reader.
        public float aimAtFire = float.NaN;
        public float rootX, rootY, playerX, playerY;
        public bool aimCovered;
        // WHICH rigidbody the original's own `PlayerPosition()` resolved at this instant: the local
        // player the driver stages, or a redirected network proxy. `playerX/Y` is that rig's hitbox
        // centre either way, so `targetWasLocal == false` means the staged move was invisible to the
        // original and the sample cannot judge the re-aim at all.
        public bool targetWasLocal;
        public bool targetWasOverride;
        public float overrideX, overrideY;
    }

    private sealed class BlueShotgunBullet
    {
        public Bullet bullet;
        public Projectile projectile;
        public string caseName;
        public int caseIndex = -1;
        public int wave = -1;
        public int ordinal = -1;
        public uint worldId;
        public Vector2 origin;
        public float direction, speed, damage, width, height;
        public int spawnTick = -1, endTick = -1, samples, sampledTicks;
        public string bankName, resolvedBankKey, prefab, sprite, material, components;
        public int spriteId;
        public bool rendererEnabled, hitsPlayer, hitsTiles;
        public string termination, nativeTermination;
        // Real viewport evidence, sampled once per Unity frame from the live main camera. It is never
        // the same claim as rendererEnabled, which is exactly Unity's Renderer.enabled flag.
        public int onScreenSamples, screenSamples, firstOnScreenTick = -1, lastOnScreenTick = -1;
        public bool cameraSampled, cameraAvailable;
        public float cameraOrthographicSize, cameraAspect;
        public Vector3 cameraPosition;
        public List<BlueShotgunSample> motion = new List<BlueShotgunSample>();
    }

    private sealed class BlueShotgunCase
    {
        public string name;
        public int index;
        public bool selected, ran, completed;
        public int seed;
        public Vector2 playerFrom, playerTo;
        public int warpTick = -1, warpFrame = -1;
        public bool warpApplied;
        // What the driver asked of the player and what the LIVE readings show it really did.
        // `requestedMoveAngle` is published and never judged; `measuredMoveAngle` and
        // `measuredMoveDistance` are read from the same expression the original uses, at the two fire
        // instants; `moveInsideWindow` is the measured fact that the move landed inside the 40-tick
        // window rather than after the decision.
        public float requestedMoveAngle;
        public float moveRadius;
        public float movePointX, movePointY;      // the laid-out HITBOX-centre destination
        public float moveWarpX, moveWarpY;        // the transform target handed to WarpToPoint
        public float moveOffsetX, moveOffsetY;    // the live hitbox offset used to derive it
        public bool movePointValid;
        public string movePointReason;
        public bool moveInsideWindow;
        public float moveFromAngle = float.NaN, moveToAngle = float.NaN;
        public float measuredMoveAngle = float.NaN, measuredMoveDistance = float.NaN;
        public float moveSettledDistance = float.NaN;
        public bool moveSettled;
        public bool sourceWasLocalBothWaves;
        public float startPointX, startPointY, startWarpX, startWarpY;
        public float warpReadX, warpReadY = float.NaN;
        public bool warpReadCovered;
        public float warpReadDistance = float.NaN;
        public int warpReapplied;
        public int overrideTargetSeen;
        // The stunned sample deliberately keeps the player at the staging point, because its claim is
        // about the IsStunned branch and not about the aim change. This is a recorded decision, not a
        // missing observation, and the two are never the same field.
        public bool warpDeferred;
        // The stunned sample's own evidence: that the game's Stun API was really called, what the
        // live timer read immediately before and after, how the speculator was configured, and what
        // the live IsStunned value was at the decision tick.
        public bool stunRequested, stunCallCompleted, stunnedBeforeCall, stunnedAfterCall;
        public float stunDuration;
        public bool speculatorPresent, speculatorDisabledByDriver;
        public bool isStunnedAtDecision, isStunnedEverTrue;
        public int isStunnedTrueFrames, isStunnedFalseFrames, isStunnedNullFrames;
        public int isStunnedDecisionTick = -1;
        public int rootTicksObserved, lastRootTick = -1;
        public bool secondWaveFired;
        public readonly List<BlueShotgunWave> waves = new List<BlueShotgunWave>();
        public readonly List<BlueShotgunBullet> bullets = new List<BlueShotgunBullet>();
        // The measured centres and the measured aim change. Nothing here is assumed from the staging.
        public bool firstCentreCovered, secondCentreCovered;
        public float firstWaveCentre = float.NaN, secondWaveCentre = float.NaN;
        public float aimBefore = float.NaN, aimAfter = float.NaN, aimDelta = float.NaN;
        public bool aimDeltaCovered;
        public int spawnsUnbound, duplicates;
    }

    private readonly Dictionary<Bullet, BlueShotgunBullet> blueShotgunBullets =
        new Dictionary<Bullet, BlueShotgunBullet>();
    private readonly List<BlueShotgunCase> blueShotgunCases = new List<BlueShotgunCase>();
    private readonly List<GameObject> blueShotgunSourceObjects = new List<GameObject>();
    private readonly List<string> blueShotgunBankScan = new List<string>();
    private readonly List<Dictionary<string, object>> blueShotgunChecks = new List<Dictionary<string, object>>();
    private readonly List<string> blueShotgunUnobserved = new List<string>();
    private readonly List<string> blueShotgunUncoveredGroups = new List<string>();
    private readonly List<string> blueShotgunUncoveredItems = new List<string>();
    private readonly List<Dictionary<string, object>> blueShotgunRemoteRows = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> blueShotgunInFireCaptures = new List<Dictionary<string, object>>();
    private readonly List<int> blueShotgunHostIds = new List<int>();
    private BulletScriptSource blueShotgunInitializing;
    private BlueShotgunCase blueShotgunPendingCase;
    private Bullet blueShotgunRoot;
    private BlueShotgunCase blueShotgunCurrentCase;
    private AIActor blueShotgunActor;
    private AIActor blueShotgunPrefabToSpawn;
    private AIBulletBank blueShotgunBank;
    private string blueShotgunMatchedEntry, blueShotgunHarnessReason;
    private int blueShotgunBankMatches, blueShotgunBankScanned, blueShotgunBankNoHealth;
    private int blueShotgunUnbound, blueShotgunDuplicates, blueShotgunCasesRun;
    // How often the multiplayer layer redirected the staged actor's aim at a remote player proxy
    // (`AIActor.OverrideTarget`) and where that proxy really was. The redirect is cleared before the
    // original reads its own aim, because a proxy would make the staged movement invisible; both the
    // count and the proxy's position are published so a silently different aim source is visible.
    private int blueShotgunOverrideTargetSeen;
    private float blueShotgunOverrideTargetX, blueShotgunOverrideTargetY;
    // How often the actor's own target had to be re-pointed at the LIVE primary player, because the
    // game had created a player after the actor was spawned and PlayerTarget still named the old one.
    private int blueShotgunPlayerRetargeted;
    private bool blueShotgunRunning, blueShotgunMotion, blueShotgunValidated, blueShotgunPassed, blueShotgunHarnessFailed;
    private bool blueShotgunUncovered;
    private float blueShotgunStarted, blueShotgunObservedSeconds;
    private int blueShotgunWindowFrames, blueShotgunWindowBulletFrames, blueShotgunWindowPeakBullets;
    private bool blueShotgunWindowCovered;
    private bool blueShotgunSawRoomCameraCertificate;
    private int blueShotgunCameraFixtureFrames, blueShotgunCameraNativeFrames;
    private int blueShotgunRemoteReceived, blueShotgunRemoteMissingProjectile, blueShotgunRemoteMissingSprite;
    private int blueShotgunRemoteRendererDisabled, blueShotgunRemoteOnScreen, blueShotgunRemoteSampled;
    private int blueShotgunRemoteRowsDropped, blueShotgunNonFiniteMeasurements;
    private float blueShotgunNextCaptureAt;
    private bool blueShotgunCaptureRequested;
    private int blueShotgunCaptureFailed;
    private int blueShotgunClusterGapTicks;
    private const int BlueShotgunInFireCaptureLimit = 3;
    private const float BlueShotgunInFireCaptureSpacing = 12f;
    // A driver budget, never a property of the product. Refused ids are listed and counted so a
    // truncated replica list can never be read as "the client received everything".
    private const int BlueShotgunRemoteMaximumIds = 4096;
    private const int BlueShotgunRemoteMaximumSamples = 2400;
    private readonly List<uint> blueShotgunRemoteIdCapDroppedIds = new List<uint>();
    private const int BlueShotgunMotionRowsPerBullet = 400;
    private readonly Dictionary<string, List<Dictionary<string, object>>> blueShotgunGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<string> blueShotgunGroupOrder = new List<string>(new string[] {
        "objectExists", BlueShotgunSmall, BlueShotgunLarge, BlueShotgunStunned,
        "screenVisible", "peersSync", "performance" });
    private string blueShotgunGroup = "objectExists";

    private void InstallBlueShotgunDiagnostics(Harmony observation)
    {
        if (!BlueShotgunMode) return;
        blueShotgunMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion",
            StringComparison.OrdinalIgnoreCase);
        // The source's own root Script instance. BulletScriptSource.Initialize assigns RootTransform
        // before it calls Bullet.Initialize, so this read-only prefix sees the live root the moment
        // it exists; the root's own Tick is the clock the original's Wait(40) runs on.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Initialize"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BlueShotgunBeforeInitialize"));
        // Bullet.Fire is where the original's own Direction/Speed arguments turn into bullets. The
        // driver does not need to latch the firing object: a wave's bullets arrive inside one call to
        // the script task and each wave is opened by its first bullet, so the wave a bullet belongs to
        // is read from the root script's own tick at spawn time rather than guessed from its angle.
        observation.Patch(AccessTools.Method(typeof(AIBulletBank), "DestroyBullet",
                new Type[] { typeof(Bullet), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BlueShotgunBeforeVanish"));
        observation.Patch(AccessTools.Method(typeof(BulletScriptBehavior), "HandleBulletDestruction",
                new Type[] { typeof(Bullet.DestroyType), typeof(SpeculativeRigidbody), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BlueShotgunBeforeTermination"));
        // The multiplayer layer re-targets network enemies at a remote player proxy through
        // `AIActor.OverrideTarget`. The probe stages the actor's own target (`PlayerTarget = player` at
        // spawn), so a redirect is cleared right before the original's own `PlayerPosition()` call:
        // without that the original would read a rig the driver never moves and the two-wave
        // comparison would only compare a stale aim with itself. Every redirect is counted and the
        // proxy's position published, so a different aim source is visible rather than inferred.
        observation.Patch(AccessTools.Method(typeof(AIBulletBank), "PlayerPosition"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BlueShotgunBeforePlayerPosition"));
        observation.Patch(AccessTools.Method(typeof(Bullet), "DoTick"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BlueShotgunAfterTick"));
    }

    public static void BlueShotgunBeforeInitialize(Bullet __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || __instance == null) return;
        if (__instance.GetType() != typeof(BulletShotgunManBlueBasicAttack1)) return;
        if (!p.blueShotgunRunning) return;
        if (p.blueShotgunInitializing == null || p.blueShotgunPendingCase == null) return;
        p.blueShotgunRoot = __instance;
        p.blueShotgunCurrentCase = p.blueShotgunPendingCase;
        p.blueShotgunPendingCase = null;
    }

    public static void BlueShotgunBeforeVanish(Bullet deadBullet)
    {
        if (instance != null) instance.RecordBlueShotgunTermination(deadBullet, "script_vanish");
    }

    public static void BlueShotgunBeforeTermination(BulletScriptBehavior __instance, Bullet.DestroyType destroyType)
    {
        if (instance != null && __instance != null)
            instance.RecordBlueShotgunTermination(__instance.bullet, "native_termination:" + destroyType);
    }

    private void RecordBlueShotgunTermination(Bullet bullet, string reason)
    {
        BlueShotgunBullet record;
        if (!blueShotgunRunning || bullet == null
            || !blueShotgunBullets.TryGetValue(bullet, out record)) return;
        RefreshBlueShotgunId(record);
        if (reason != null && reason.StartsWith("native_termination:", StringComparison.Ordinal))
        {
            record.nativeTermination = reason.Substring("native_termination:".Length);
            record.termination = reason;
        }
        if (record.endTick < 0)
        {
            record.endTick = bullet.Tick;
            if (record.termination == null) record.termination = reason;
        }
    }

    // Runs immediately before the ORIGINAL's own `PlayerPosition()` body, i.e. before the expression
    // `(PlayerPosition() - Position).ToAngle()` that the script under test evaluates. It only removes a
    // redirect of THIS probe's staged actor; every removal is counted and the proxy's live position is
    // published.
    public static void BlueShotgunBeforePlayerPosition(AIBulletBank __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.blueShotgunRunning || __instance == null) return;
        if (!p.BlueShotgunIsStagedBank(__instance)) return;
        p.BlueShotgunPinTarget();
    }

    private bool BlueShotgunIsStagedBank(AIBulletBank bank)
    {
        return bank != null && blueShotgunBank != null && ReferenceEquals(bank, blueShotgunBank);
    }

    public static void BlueShotgunAfterTick(Bullet __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.blueShotgunRunning || __instance == null) return;
        // The actor's own target is the local player the driver stages; a network redirect that
        // appears between frames is cleared here as well, on the root's own tick clock.
        if (ReferenceEquals(__instance, p.blueShotgunRoot)) p.BlueShotgunPinTarget();
        // The root script's own Tick is read in both measurements: it is the clock the original's
        // Wait(40) uses, and a Performance run that never saw it could not say the 40-tick gap held.
        if (ReferenceEquals(__instance, p.blueShotgunRoot) && p.blueShotgunCurrentCase != null)
        {
            p.blueShotgunCurrentCase.lastRootTick = __instance.Tick;
            if (__instance.Tick > p.blueShotgunCurrentCase.rootTicksObserved)
                p.blueShotgunCurrentCase.rootTicksObserved = __instance.Tick;
        }
        BlueShotgunBullet record;
        if (!p.blueShotgunBullets.TryGetValue(__instance, out record) || __instance.Destroyed) return;
        p.RefreshBlueShotgunId(record);
        if (!p.blueShotgunMotion) return;
        int tick = __instance.Tick;
        if (tick < 1 || tick <= record.sampledTicks) return;
        BlueShotgunSample sample = new BlueShotgunSample
        {
            tick = tick,
            x = __instance.Position.x,
            y = __instance.Position.y,
            direction = __instance.Direction,
            speed = __instance.Speed,
            aimMirror = p.BlueShotgunAimMirror(__instance),
            stunned = p.BlueShotgunIsStunned()
        };
        record.motion.Add(sample);
        record.samples++;
        record.sampledTicks = tick;
    }

    // The original's own expression, `base.AimDirection`, evaluated on the live objects. Bullet's own
    // property is exactly `(BulletManager.PlayerPosition() - Position).ToAngle()`, so this is a
    // read-only mirror of the value the script itself reads, not a fit to the observed directions.
    private float BlueShotgunAimMirror(Bullet bullet)
    {
        if (bullet == null || bullet.BulletManager == null) return float.NaN;
        return (bullet.BulletManager.PlayerPosition() - bullet.Position).ToAngle();
    }

    // The live IsStunned the original's own condition reads. `null` here means the bank had no
    // speculator at all -- a state the original treats as "not stunned" and which is published
    // rather than folded into a false.
    private bool BlueShotgunIsStunned()
    {
        if (blueShotgunBank == null || blueShotgunBank.behaviorSpeculator == null) return false;
        return blueShotgunBank.behaviorSpeculator.IsStunned;
    }

    private bool BlueShotgunSpeculatorPresent()
    {
        return blueShotgunBank != null && blueShotgunBank.behaviorSpeculator != null;
    }

    // The probe stages the actor's own target (`PlayerTarget = player` at spawn). The multiplayer layer
    // also points network enemies at a remote player proxy through `AIActor.OverrideTarget`; while
    // that is set, `AIActor.TargetRigidbody` -- and therefore the original's own `PlayerPosition()` --
    // reads the proxy instead of the player the driver moves. Clearing it restores exactly the
    // staged target, and every clear is counted with the proxy's live position.
    private void BlueShotgunPinTarget()
    {
        if (blueShotgunActor == null) return;
        // The actor's own target is re-asserted against the LIVE primary player, because the game can
        // create a player after setup (the fixture log records that case) and a stale PlayerTarget
        // would leave the original aiming at a rig the driver no longer moves.
        PlayerController live = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (live != null && !ReferenceEquals(blueShotgunActor.PlayerTarget, live))
        {
            blueShotgunActor.PlayerTarget = live;
            blueShotgunPlayerRetargeted++;
        }
        SpeculativeRigidbody over = blueShotgunActor.OverrideTarget;
        if (over == null) return;
        Vector2 point = over.GetUnitCenter(ColliderType.HitBox);
        blueShotgunActor.OverrideTarget = null;
        blueShotgunOverrideTargetSeen++;
        if (blueShotgunOverrideTargetSeen == 1)
        {
            blueShotgunOverrideTargetX = point.x;
            blueShotgunOverrideTargetY = point.y;
        }
        if (blueShotgunCurrentCase != null) blueShotgunCurrentCase.overrideTargetSeen++;
        if (blueShotgunOverrideTargetSeen <= 3 || blueShotgunOverrideTargetSeen % 120 == 0)
            Log("BLUE-SHOTGUN aim-target redirect cleared #" + blueShotgunOverrideTargetSeen
                + " proxy=" + point.x + "," + point.y
                + " -- the original's own aim expression must read the staged local player");
    }

    // Whether the original's own `PlayerPosition()` currently resolves the local player the driver
    // stages. This is read from the live actor and the live player, never inferred from staging.
    private bool BlueShotgunTargetIsLocalPlayer()
    {
        if (blueShotgunActor == null) return false;
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.specRigidbody == null) return false;
        SpeculativeRigidbody target = blueShotgunActor.TargetRigidbody;
        return target != null && ReferenceEquals(target, player.specRigidbody);
    }

    private static float BlueShotgunAngleTo(Vector2 origin, Vector2 point)
    {
        Vector2 delta = point - origin;
        return Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
    }

    // The live hitbox centre of the local player. It is the same quantity the original reads through
    // `AIBulletBank.PlayerPosition()` when the staged target is in force, so comparing the two says
    // whether the aim source was the player the driver moved.
    private Vector2 BlueShotgunLocalHitbox(out bool covered)
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.specRigidbody == null)
        {
            covered = false;
            return Vector2.zero;
        }
        covered = true;
        return player.specRigidbody.GetUnitCenter(ColliderType.HitBox);
    }

    // Whether the fixture room can really hold the player's body at this HITBOX-CENTRE point: the
    // cell is an in-bounds FLOOR cell of the live dungeon and the game's own
    // `IsValidPlayerPosition` accepts the body there. The chosen radius and every rejected one are
    // published, so "reachable" is a measured fact and never an assumption.
    private bool BlueShotgunPointUsable(Vector2 point, out string reason)
    {
        reason = null;
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.specRigidbody == null)
        {
            reason = "no local player";
            return false;
        }
        Dungeon dungeon = GameManager.Instance == null ? null : GameManager.Instance.Dungeon;
        DungeonData data = dungeon == null ? null : dungeon.data;
        if (data == null)
        {
            reason = "no live dungeon data";
            return false;
        }
        IntVector2 cell = point.ToIntVector2(VectorConversions.Floor);
        if (!data.CheckInBoundsAndValid(cell))
        {
            reason = "cell " + cell.x + "," + cell.y + " is out of bounds";
            return false;
        }
        CellData at = data[cell.x, cell.y];
        if (at == null || at.type != CellType.FLOOR)
        {
            reason = "cell " + cell.x + "," + cell.y + " is not floor";
            return false;
        }
        // The game's check takes a transform position, so the same live hitbox offset the warp will
        // subtract is subtracted here too; checking a different point would not be the same claim.
        bool covered;
        Vector2 hitbox = BlueShotgunLocalHitbox(out covered);
        Vector2 bodyPosition = (Vector2)player.transform.position;
        Vector2 transformPoint = covered ? point - (hitbox - bodyPosition) : point;
        if (!player.IsValidPlayerPosition(transformPoint))
        {
            reason = "IsValidPlayerPosition rejected " + transformPoint.x + "," + transformPoint.y;
            return false;
        }
        reason = "floor cell " + cell.x + "," + cell.y + " and IsValidPlayerPosition accepted at "
            + transformPoint.x + "," + transformPoint.y;
        return true;
    }

    // Warps the player so that its HITBOX CENTRE -- the only thing the original's own expression
    // reads -- lands on the laid-out point. The live offset is re-read on every call, because the
    // offset is exactly what the old code silently left in the measured angle.
    private void BlueShotgunWarpOnto(Vector2 hitboxPoint, out Vector2 warpTarget, out Vector2 offset)
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        bool covered;
        Vector2 hitbox = BlueShotgunLocalHitbox(out covered);
        offset = covered && player != null
            ? hitbox - (Vector2)player.transform.position : Vector2.zero;
        warpTarget = new Vector2(hitboxPoint.x - offset.x, hitboxPoint.y - offset.y);
        if (player != null) player.WarpToPoint(warpTarget, false, true);
    }

    // The measured movement: the two live angles the original itself read at the two fire instants,
    // their difference, the distance between the two live player positions, whether the player really
    // stood on the laid-out point at the second wave, and whether the move landed inside the 40-tick
    // window before that wave. Nothing here is taken from the staging request.
    private void BlueShotgunMeasureMove(BlueShotgunCase run)
    {
        if (run.waves.Count > 0)
        {
            run.moveFromAngle = run.waves[0].aimAtFire;
            run.sourceWasLocalBothWaves = run.waves[0].targetWasLocal;
        }
        if (run.waves.Count < 2) return;
        BlueShotgunWave second = run.waves[1];
        run.moveToAngle = second.aimAtFire;
        run.sourceWasLocalBothWaves = run.sourceWasLocalBothWaves && second.targetWasLocal;
        bool fromFinite = !float.IsNaN(run.moveFromAngle) && !float.IsInfinity(run.moveFromAngle);
        bool toFinite = !float.IsNaN(run.moveToAngle) && !float.IsInfinity(run.moveToAngle);
        if (fromFinite && toFinite)
            run.measuredMoveAngle = Mathf.Abs(Mathf.DeltaAngle(run.moveFromAngle, run.moveToAngle));
        run.measuredMoveDistance = Vector2.Distance(
            new Vector2(run.waves[0].playerX, run.waves[0].playerY),
            new Vector2(second.playerX, second.playerY));
        run.moveSettledDistance = Vector2.Distance(
            new Vector2(second.playerX, second.playerY),
            new Vector2(run.movePointX, run.movePointY));
        run.moveSettled = run.movePointValid && !float.IsNaN(run.moveSettledDistance)
            && run.moveSettledDistance <= BlueShotgunMoveTolerance;
        run.moveInsideWindow = run.warpApplied && run.warpFrame >= 0 && run.warpTick >= 0
            && run.warpTick < BlueShotgunDecisionTick && run.warpFrame <= second.firstFrame;
    }

    private void OnBlueShotgunSpawned(Bullet bullet, Projectile projectile)
    {
        if (!blueShotgunRunning || bullet == null || projectile == null) return;
        BlueShotgunCase run = blueShotgunCurrentCase;
        // A spawn that belongs to no running sample cannot be attributed and is counted, never guessed.
        if (run == null) { blueShotgunUnbound++; return; }
        if (blueShotgunBullets.ContainsKey(bullet)) { blueShotgunDuplicates++; run.duplicates++; return; }
        BlueShotgunWave wave = run.waves.Count == 0 ? null : run.waves[run.waves.Count - 1];
        int waveIndex = wave == null ? 0 : wave.index;
        int waveLength = waveIndex == 0 ? BlueShotgunFirstWaveLength : BlueShotgunSecondWaveLength;
        // A wave is opened when the previous one is full, and its firing tick is stamped from the LIVE
        // root at that instant. The wave is identified by the root script's own tick -- wave 1 at tick
        // 0 and wave 2 at the original's own Wait(40) -- never by angle, so a wrong angle can never
        // hide behind a matching label. The original's source can only ever produce two waves.
        if (wave == null || blueShotgunWaveCount(run, waveIndex) >= waveLength)
        {
            int rootTick = blueShotgunRoot == null ? -1 : blueShotgunRoot.Tick;
            if (rootTick < 0 || run.waves.Count >= 2)
            {
                blueShotgunUnbound++;
                run.spawnsUnbound++;
                return;
            }
            wave = new BlueShotgunWave { index = run.waves.Count, rootTick = rootTick };
            run.waves.Add(wave);
            waveIndex = wave.index;
            waveLength = waveIndex == 0 ? BlueShotgunFirstWaveLength : BlueShotgunSecondWaveLength;
        }
        int ordinal = blueShotgunWaveCount(run, waveIndex);
        AIBulletBank.Entry entry = BlueShotgunResolveEntry(bullet);
        List<string> components = new List<string>();
        foreach (Component component in projectile.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        BlueShotgunBullet record = new BlueShotgunBullet
        {
            bullet = bullet,
            projectile = projectile,
            caseName = run.name,
            caseIndex = run.index,
            wave = waveIndex,
            ordinal = ordinal,
            origin = bullet.Position,
            direction = bullet.Direction,
            speed = bullet.Speed,
            damage = projectile.baseData == null ? 0f : projectile.baseData.damage,
            spawnTick = bullet.Tick,
            // The original passes no bullet type and no bank key, so `Bullet.BankName` is null here and
            // the game resolves its own "default" entry. Both facts are published; the fallback key is
            // never used to identify the actor, because every bank has it.
            bankName = bullet.BankName,
            resolvedBankKey = entry == null ? null : entry.Name,
            prefab = entry == null || entry.BulletObject == null ? null : entry.BulletObject.name,
            sprite = projectile.sprite == null ? null : projectile.sprite.name,
            spriteId = projectile.sprite == null ? 0 : projectile.sprite.spriteId,
            material = projectile.sprite == null || projectile.sprite.renderer == null
                || projectile.sprite.renderer.sharedMaterial == null
                ? null : projectile.sprite.renderer.sharedMaterial.name,
            width = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.x,
            height = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.y,
            components = String.Join(";", components.ToArray()),
            hitsPlayer = projectile.collidesWithPlayer,
            hitsTiles = projectile.specRigidbody != null && projectile.specRigidbody.CollideWithTileMap,
            rendererEnabled = projectile.sprite != null && projectile.sprite.renderer != null
                && projectile.sprite.renderer.enabled
        };
        run.bullets.Add(record);
        blueShotgunBullets.Add(bullet, record);
        projectile.OnDestruction += delegate(Projectile ending) {
            if (blueShotgunRunning && record.endTick < 0) record.endTick = bullet.Tick;
        };
        if (ordinal == 0)
        {
            wave.firstFrame = Time.frameCount;
            // Which rig the original's own `PlayerPosition()` resolves is read here, at the fire
            // instant, after the staged target has been re-asserted. A redirected proxy is recorded
            // with its position instead of being mistaken for the player the driver moved.
            BlueShotgunPinTarget();
            wave.targetWasLocal = BlueShotgunTargetIsLocalPlayer();
            SpeculativeRigidbody over = blueShotgunActor == null ? null : blueShotgunActor.OverrideTarget;
            wave.targetWasOverride = over != null;
            if (over != null)
            {
                Vector2 proxy = over.GetUnitCenter(ColliderType.HitBox);
                wave.overrideX = proxy.x;
                wave.overrideY = proxy.y;
            }
            wave.aimAtFire = BlueShotgunAimMirror(bullet);
            float rootX, rootY;
            BlueShotgunRootPosition(out rootX, out rootY);
            wave.rootX = rootX;
            wave.rootY = rootY;
            Vector2 player = BlueShotgunPlayerPosition();
            wave.playerX = player.x;
            wave.playerY = player.y;
            wave.aimCovered = !float.IsNaN(wave.aimAtFire);
            Log("BLUE-SHOTGUN aim-source case=" + run.name + " wave=" + waveIndex
                + " local=" + wave.targetWasLocal + " redirected=" + wave.targetWasOverride
                + " aim=" + wave.aimAtFire + " player=" + wave.playerX + "," + wave.playerY);
        }
        Log("BLUE-SHOTGUN spawn case=" + run.name + " wave=" + waveIndex + " ordinal=" + ordinal
            + " rootTick=" + wave.rootTick + " direction=" + record.direction + " speed=" + record.speed
            + " bankName=" + (record.bankName ?? "null") + " resolvedKey=" + (record.resolvedBankKey ?? "null")
            + " prefab=" + record.prefab + " damage=" + record.damage
            + " player=" + record.hitsPlayer + " tiles=" + record.hitsTiles);
    }

    private static int blueShotgunWaveCount(BlueShotgunCase run, int waveIndex)
    {
        int count = 0;
        foreach (BlueShotgunBullet record in run.bullets) if (record.wave == waveIndex) count++;
        return count;
    }

    private AIBulletBank.Entry BlueShotgunResolveEntry(Bullet bullet)
    {
        if (blueShotgunBank == null || bullet == null) return null;
        try { return blueShotgunBank.GetBullet(bullet.BankName); }
        catch (Exception) { return null; }
    }

    private void BlueShotgunRootPosition(out float x, out float y)
    {
        if (blueShotgunRoot == null) { x = float.NaN; y = float.NaN; return; }
        x = blueShotgunRoot.Position.x;
        y = blueShotgunRoot.Position.y;
    }

    private Vector2 BlueShotgunPlayerPosition()
    {
        if (blueShotgunBank == null) return Vector2.zero;
        return blueShotgunBank.PlayerPosition();
    }

    private void RefreshBlueShotgunId(BlueShotgunBullet record)
    {
        if (record.worldId != 0 || record.projectile == null) return;
        record.worldId = BlueShotgunProjectileId(record.projectile);
    }

    // The two peers keep the same projectile under different maps, so the correct one is selected by
    // role rather than assuming the authority's.
    private uint BlueShotgunProjectileId(Projectile projectile)
    {
        if (projectile == null) return 0;
        IDictionary<Projectile, uint> ids =
            Field<IDictionary<Projectile, uint>>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        uint id;
        return ids != null && ids.TryGetValue(projectile, out id) ? id : 0;
    }

    private void BlueShotgunCheck(string group, bool passed, string name)
    {
        blueShotgunChecks.Add(new Dictionary<string, object> {
            { "name", group + ": " + name }, { "passed", passed }, { "group", group } });
        List<Dictionary<string, object>> checks;
        if (!blueShotgunGroups.TryGetValue(group, out checks))
        {
            checks = new List<Dictionary<string, object>>();
            blueShotgunGroups.Add(group, checks);
        }
        checks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        Log("BLUE-SHOTGUN-CHECK " + group + " " + passed + " " + name);
    }

    private void BlueShotgunCheck(bool passed, string name)
    {
        BlueShotgunCheck(blueShotgunGroup, passed, name);
    }

    private void BlueShotgunHarnessFailure(string reason)
    {
        blueShotgunHarnessFailed = true;
        if (blueShotgunHarnessReason == null) blueShotgunHarnessReason = reason;
        Log("BLUE-SHOTGUN-HARNESS-FAILURE " + reason);
    }

    // A required observation this harness was obliged to take and did not. It is named with the group
    // that needed it and it makes the verdict false; a missing observation never reads as a pass.
    private void BlueShotgunUnobserved(string group, string name, string why)
    {
        blueShotgunUnobserved.Add(group + ": " + name + " -- " + why);
        Log("BLUE-SHOTGUN-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    // The arena did not produce a condition the ticket requires. Distinct from an unobserved item and
    // from a harness failure, and never silently a pass.
    private void BlueShotgunUncovered(string name, string why)
    {
        blueShotgunUncovered = true;
        blueShotgunUncoveredItems.Add(blueShotgunGroup + ": " + name + " -- " + why);
        blueShotgunUncoveredGroups.Add(blueShotgunGroup + ": " + name);
        Log("BLUE-SHOTGUN-UNCOVERED " + blueShotgunGroup + " " + name + " (" + why + ")");
    }

    private bool BlueShotgunFinite(float value)
    {
        if (!float.IsNaN(value) && !float.IsInfinity(value)) return true;
        blueShotgunNonFiniteMeasurements++;
        return false;
    }

    // --- bank discovery -------------------------------------------------------------------------
    // The selector one configured attack behaviour carries. ShootBehavior and ShootGunBehavior are
    // the two shapes the shipped prefabs use; both declare the same BulletScript field and no other
    // type is consulted, so no selector is ever synthesized.
    private static BulletScriptSelector BlueShotgunConfiguredSelector(AttackBehaviorBase behavior)
    {
        ShootBehavior shoot = behavior as ShootBehavior;
        if (shoot != null) return shoot.BulletScript;
        ShootGunBehavior shootGun = behavior as ShootGunBehavior;
        return shootGun == null ? null : shootGun.BulletScript;
    }

    // The resolved script class the selector really creates, compared against the original type
    // itself. A guessed name in the source text would not survive this, and neither would a
    // different script that happens to be configured on the same prefab.
    private static bool IsBlueShotgunScript(BulletScriptSelector selector)
    {
        if (selector == null || selector.IsNull) return false;
        Script resolved;
        try { resolved = selector.CreateInstance() as Script; }
        catch (Exception) { return false; }
        return resolved != null && resolved.GetType() == typeof(BulletShotgunManBlueBasicAttack1);
    }

    private static bool BlueShotgunHasSelector(AIActor actor)
    {
        if (actor == null || actor.behaviorSpeculator == null
            || actor.behaviorSpeculator.AttackBehaviors == null) return false;
        List<AttackBehaviorBase> list = actor.behaviorSpeculator.AttackBehaviors;
        for (int i = 0; i < list.Count; i++)
        {
            AttackBehaviorBase behavior = list[i];
            if (IsBlueShotgunScript(BlueShotgunConfiguredSelector(behavior))) return true;
            AttackBehaviorGroup group = behavior as AttackBehaviorGroup;
            if (group == null || group.AttackBehaviors == null) continue;
            for (int j = 0; j < group.AttackBehaviors.Count; j++)
            {
                AttackBehaviorGroup.AttackGroupItem item = group.AttackBehaviors[j];
                if (item != null && IsBlueShotgunScript(BlueShotgunConfiguredSelector(item.Behavior)))
                    return true;
            }
        }
        return false;
    }

    // The one place the actor and its bank are chosen, and it never guesses: `"default"` is the bank
    // key every bank carries, so keying discovery on it would pick an arbitrary enemy. The scan
    // instead requires the prefab's OWN configured attack behaviours to resolve the ORIGINAL script
    // class. Zero matches is FAIL_HARNESS and is never recorded as a product failure.
    private bool DiscoverBlueShotgunActor(out string problem)
    {
        problem = null;
        blueShotgunBankScan.Clear();
        blueShotgunPrefabToSpawn = null;
        if (EnemyDatabase.Instance == null)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        int scanned = 0;
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            scanned++;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (prefab == null || prefab.bulletBank == null) continue;
            // The original dereferences the bank and its behaviorSpeculator before it fires anything,
            // so a prefab without a health haver or a speculator could only produce a late NRE.
            if (prefab.healthHaver == null || prefab.behaviorSpeculator == null)
            {
                blueShotgunBankNoHealth++;
                continue;
            }
            if (!BlueShotgunHasSelector(prefab)) continue;
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
        }
        blueShotgunBankScanned = scanned;
        blueShotgunBankMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase prefab configures an attack behaviour that resolves the original "
                + "BulletShotgunManBlueBasicAttack1 script (scanned " + scanned + " entries).";
            return false;
        }
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        for (int i = 0; i < candidates.Count; i++)
            blueShotgunBankScan.Add(candidates[i].Key + (i == 0 ? " (used)" : " (registered, not used)"));
        blueShotgunMatchedEntry = candidates[0].Key;
        blueShotgunPrefabToSpawn = candidates[0].Value;
        return true;
    }

    // --- the run --------------------------------------------------------------------------------
    private IEnumerator BlueShotgunChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the blue shotgun entry");
            yield break;
        }
        float maximum = player.healthHaver.GetMaxHealth(), health = player.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        int requestedGroups = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
        int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
        try
        {
            projectileInstanceIssue = 52;
            blueShotgunMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion",
                StringComparison.OrdinalIgnoreCase);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            string problem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room,
                out problem, out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "blue shotgun fixture arena is not established");
                yield break;
            }
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash"))
                .ToString("X8", CultureInfo.InvariantCulture);
            instanceArenaOpenCells = 0;
            instanceArenaTotalCells = 0;
            if (player.healthHaver.PreventAllDamage)
            {
                InstanceFatal(false, "NOT_OBSERVED", "normal damage must remain enabled");
                yield break;
            }
            // The sample staging puts the shooter and the player a fixed radius apart and moves the
            // player around that radius, so the fixture only needs the player alive; the damage and
            // collision paths stay exactly as shipped.
            RequestFixtureHealth();
            adjusted = true;
            Vector2 center = room.area.UnitCenter;
            Vector2 shooterPoint = center;
            Vector2 playerPoint = shooterPoint
                + BraveMathCollege.DegreesToVector(BlueShotgunBaseAngle, BlueShotgunOrbitRadius);
            player.WarpToPoint(playerPoint, false, true);
            if (!DiscoverBlueShotgunActor(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem);
                WriteBlueShotgunEvidence();
                yield break;
            }
            if (role == "A")
            {
                blueShotgunActor = AIActor.Spawn(blueShotgunPrefabToSpawn, shooterPoint, room,
                    false, AIActor.AwakenAnimationType.Default, false);
                if (blueShotgunActor == null || blueShotgunActor.bulletBank == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "matched blue shotgun actor/bank could not be spawned");
                    WriteBlueShotgunEvidence();
                    yield break;
                }
                // The actor's own unrelated behaviours are stopped so only the script under test
                // drives the bank. Nothing about the bank, the bullets, damage or collision changes.
                if (blueShotgunActor.behaviorSpeculator != null)
                    blueShotgunActor.behaviorSpeculator.enabled = false;
                if (blueShotgunActor.aiShooter != null) blueShotgunActor.aiShooter.enabled = false;
                blueShotgunActor.State = AIActor.ActorState.Normal;
                blueShotgunActor.IsGone = false;
                blueShotgunActor.PlayerTarget = player;
                if (blueShotgunActor.TargetRigidbody == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS",
                        "the spawned actor did not accept the live player as its target");
                    WriteBlueShotgunEvidence();
                    yield break;
                }
                blueShotgunBank = blueShotgunActor.bulletBank;
                blueShotgunBank.OnBulletSpawned += OnBlueShotgunSpawned;
                yield return Wait("BlueShotgun native source registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == blueShotgunActor) return true;
                    return false;
                }, 10f);
            }
            yield return Barrier("blue-shotgun-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1); yield return new WaitForSeconds(2f);
            yield return Barrier("blue-shotgun-idle");
            BeginProjectileCasePhase(2);
            blueShotgunRunning = true;
            blueShotgunStarted = Time.realtimeSinceStartup;
            float until = Time.realtimeSinceStartup + seconds;
            yield return Barrier("blue-shotgun-observers-ready");
            string[] wanted = BlueShotgunSelectedCases();
            if (role == "A")
            {
                int requestedSets = 0, deliveredSets = 0;
                foreach (string name in wanted)
                {
                    // A sample is one complete original script run. Motion runs the selected samples
                    // once each; Performance repeats the whole selected set so the frame cost of the
                    // real waves is measured, and no sample is ever cropped or thinned.
                    int repeats = blueShotgunMotion ? 1 : Math.Max(1, requestedGroups);
                    for (int repeat = 0; repeat < repeats; repeat++)
                    {
                        if (Time.realtimeSinceStartup >= until && !blueShotgunMotion) break;
                        requestedSets++;
                        int before = blueShotgunCasesRun;
                        yield return StartCoroutine(BlueShotgunRunCase(name, repeat));
                        if (blueShotgunCasesRun > before) deliveredSets++;
                    }
                }
                // Fewer complete sample sets than requested is a harness shortfall, not a weaker
                // product result: forcing the count later would let a run that asked for N pass on 1.
                if (deliveredSets < requestedSets)
                    BlueShotgunHarnessFailure("only " + deliveredSets + " of " + requestedSets
                        + " requested original sample runs fitted inside the " + seconds
                        + "-second window; the per-sample budget is in the evidence");
                if (!blueShotgunMotion)
                    Log("BLUE-SHOTGUN performance cases=" + blueShotgunCasesRun
                        + " requestedGroups=" + requestedGroups
                        + " deliveredSets=" + deliveredSets + " requestedSets=" + requestedSets);
                // The measured window must have had bullets in it: a window spent on an empty arena
                // is a harness shortfall and is never a pass.
                if (blueShotgunWindowBulletFrames == 0)
                    BlueShotgunHarnessFailure("the measured window contained no frame with live bullets ("
                        + blueShotgunWindowFrames + " frames sampled)");
            }
            while (Time.realtimeSinceStartup < until)
            {
                if (BlueShotgunCaptureDue())
                {
                    yield return StartCoroutine(CaptureBlueShotgunInFire("tail"));
                    continue;
                }
                yield return null;
            }
            blueShotgunObservedSeconds = Time.realtimeSinceStartup - blueShotgunStarted;
            blueShotgunWindowCovered = blueShotgunWindowBulletFrames > 0;
            BeginProjectileCasePhase(3); yield return new WaitForSeconds(3f);
            ValidateBlueShotgun();
            WriteBlueShotgunEvidence();
            yield return Barrier("blue-shotgun-evidence");
            if (blueShotgunHarnessFailed)
                InstanceFatal(false, "FAIL_HARNESS",
                    blueShotgunHarnessReason ?? "blue shotgun harness did not produce a usable run");
            else
                Check(blueShotgunPassed, "original BulletShotgunManBlueBasicAttack1 samples recorded");
            yield return Barrier("blue-shotgun-complete");
        }
        finally
        {
            blueShotgunRunning = false;
            blueShotgunCurrentCase = null;
            blueShotgunRoot = null;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (blueShotgunBank != null) blueShotgunBank.OnBulletSpawned -= OnBlueShotgunSpawned;
            foreach (BlueShotgunBullet record in blueShotgunBullets.Values)
                if (record.projectile != null) record.projectile.DieInAir();
            foreach (GameObject obj in blueShotgunSourceObjects)
                if (obj != null) UnityEngine.Object.Destroy(obj);
            if (blueShotgunActor != null) UnityEngine.Object.Destroy(blueShotgunActor.gameObject);
            if (adjusted && player != null && player.healthHaver != null && player.healthHaver.IsAlive)
            {
                player.healthHaver.SetHealthMaximum(maximum);
                player.healthHaver.ForceSetCurrentHealth(
                    Mathf.Min(health, player.healthHaver.GetCurrentHealth()));
            }
            WriteBlueShotgunEvidence();
        }
    }

    // One sample = one fresh source running the real script once. The player is staged at the orbit
    // start, then moved once the root's own tick clock has passed BlueShotgunWarpTick, i.e. inside
    // the 40-tick window. The tick the move really landed at is published, so "before the decision"
    // is measured rather than assumed.
    private IEnumerator BlueShotgunRunCase(string name, int repeat)
    {
        BlueShotgunCase run = new BlueShotgunCase
        {
            name = name,
            index = blueShotgunCasesRun,
            seed = BlueShotgunSeed + blueShotgunCasesRun,
            selected = true
        };
        blueShotgunCases.Add(run);
        blueShotgunCasesRun = run.index + 1;
        float delta = name == BlueShotgunSmall ? BlueShotgunSmallTarget
            : name == BlueShotgunLarge ? BlueShotgunLargeTarget : 0f;
        Vector2 shooter = blueShotgunActor == null ? Vector2.zero
            : (Vector2)blueShotgunActor.transform.position;
        run.requestedMoveAngle = delta;
        // Both points are laid out as HITBOX CENTRES, because that is the only thing the original's
        // own `PlayerPosition()` reads; the live offset is subtracted before the warp below. The
        // destination is chosen from radii the fixture room really accepts, and every rejected radius
        // is published, so the 90-degree staging is a reachable construction rather than a request.
        Vector2 fromPoint = shooter
            + BraveMathCollege.DegreesToVector(BlueShotgunBaseAngle, BlueShotgunOrbitRadius);
        string fromReason;
        if (!BlueShotgunPointUsable(fromPoint, out fromReason))
            Log("BLUE-SHOTGUN staging point rejected by the live room: " + fromReason);
        Vector2 toPoint = fromPoint;
        run.moveRadius = BlueShotgunOrbitRadius;
        run.movePointX = fromPoint.x;
        run.movePointY = fromPoint.y;
        if (delta != 0f)
        {
            List<string> rejected = new List<string>();
            bool chosen = false;
            foreach (float radius in BlueShotgunMoveRadii)
            {
                Vector2 candidate = shooter
                    + BraveMathCollege.DegreesToVector(BlueShotgunBaseAngle + delta, radius);
                string reason;
                if (!BlueShotgunPointUsable(candidate, out reason))
                {
                    rejected.Add("radius " + radius + ": " + reason);
                    continue;
                }
                // The construction must also be able to produce the change this sample needs, measured
                // on the same hitbox-centre geometry the original reads: the "small" sample has to stay
                // at or below the original's own 30-degree threshold, the "large" one has to exceed it.
                float predicted = Mathf.Abs(Mathf.DeltaAngle(
                    BlueShotgunAngleTo(shooter, fromPoint), BlueShotgunAngleTo(shooter, candidate)));
                bool wide = delta > BlueShotgunReaimDegrees;
                if (wide ? predicted <= BlueShotgunReaimDegrees : predicted > BlueShotgunReaimDegrees || predicted <= .5f)
                {
                    rejected.Add("radius " + radius + ": predicted change " + predicted
                        + " degrees does not match the " + delta + "-degree request beside the "
                        + BlueShotgunReaimDegrees + "-degree threshold");
                    continue;
                }
                toPoint = candidate;
                run.moveRadius = radius;
                run.movePointValid = true;
                run.movePointReason = "radius " + radius + " accepted (" + reason + ", predicted change "
                    + predicted + " degrees)";
                chosen = true;
                break;
            }
            if (!chosen)
            {
                run.movePointValid = false;
                run.movePointReason = "no usable construction: " + String.Join("; ", rejected.ToArray());
            }
        }
        else
        {
            // The stunned sample never asks the player to move; its claim is the IsStunned branch.
            run.movePointValid = true;
            run.movePointReason = "this sample requests no move";
        }
        run.movePointX = toPoint.x;
        run.movePointY = toPoint.y;
        run.speculatorPresent = BlueShotgunSpeculatorPresent();
        run.speculatorDisabledByDriver = blueShotgunActor != null
            && blueShotgunActor.behaviorSpeculator != null
            && !blueShotgunActor.behaviorSpeculator.enabled;
        GameObject obj = new GameObject("etgm-blue-shotgun-source-" + run.index);
        blueShotgunSourceObjects.Add(obj);
        obj.transform.position = shooter;
        BulletScriptSource source = obj.AddComponent<BulletScriptSource>();
        source.BulletManager = blueShotgunBank;
        source.BulletScript = new BulletScriptSelector {
            scriptTypeName = typeof(BulletShotgunManBlueBasicAttack1).AssemblyQualifiedName
        };
        Vector2 startWarp, startOffset;
        BlueShotgunWarpOnto(fromPoint, out startWarp, out startOffset);
        run.startPointX = fromPoint.x;
        run.startPointY = fromPoint.y;
        run.startWarpX = startWarp.x;
        run.startWarpY = startWarp.y;
        run.playerFrom = startWarp;
        run.moveOffsetX = startOffset.x;
        run.moveOffsetY = startOffset.y;
        run.playerTo = new Vector2(toPoint.x - startOffset.x, toPoint.y - startOffset.y);
        Log("BLUE-SHOTGUN stage case=" + run.name + " requested=" + delta
            + " fromPoint=" + fromPoint.x + "," + fromPoint.y + " warpFrom=" + startWarp.x + "," + startWarp.y
            + " liveOffset=" + startOffset.x + "," + startOffset.y
            + " toPoint=" + toPoint.x + "," + toPoint.y + " warpTo="
            + run.playerTo.x + "," + run.playerTo.y + " pointValid=" + run.movePointValid
            + " reason=" + run.movePointReason);
        // The stunned sample drives the game's own API on the actor the bank belongs to. Whether it
        // really took is read back from the live IsStunned timer rather than assumed from the call.
        if (name == BlueShotgunStunned)
        {
            run.stunDuration = BlueShotgunStunSeconds;
            run.stunnedBeforeCall = BlueShotgunIsStunned();
            run.stunRequested = blueShotgunActor != null && blueShotgunActor.behaviorSpeculator != null;
            if (run.stunRequested)
            {
                try
                {
                    blueShotgunActor.behaviorSpeculator.Stun(BlueShotgunStunSeconds, false);
                    run.stunCallCompleted = true;
                }
                catch (Exception error)
                {
                    Log("BLUE-SHOTGUN stun call error=" + error);
                }
            }
            run.stunnedAfterCall = BlueShotgunIsStunned();
            Log("BLUE-SHOTGUN stun case=" + name + " requested=" + run.stunRequested
                + " completed=" + run.stunCallCompleted + " before=" + run.stunnedBeforeCall
                + " after=" + run.stunnedAfterCall + " duration=" + run.stunDuration);
        }
        blueShotgunInitializing = source;
        blueShotgunPendingCase = run;
        blueShotgunRoot = null;
        blueShotgunCurrentCase = null;
        UnityEngine.Random.InitState(run.seed);
        try { source.Initialize(); }
        finally { blueShotgunInitializing = null; blueShotgunPendingCase = null; }
        run.ran = true;
        float stop = Time.realtimeSinceStartup + BlueShotgunCaseSeconds;
        while (Time.realtimeSinceStartup < stop)
        {
            // The original must aim at the player this driver moves, on every frame of the sample.
            BlueShotgunPinTarget();
            // The live stunned state is sampled every frame while the sample runs, so the value at
            // the decision tick is a real observation and not a reading taken after the window.
            if (run.speculatorPresent)
            {
                if (blueShotgunBank != null && blueShotgunBank.behaviorSpeculator == null)
                {
                    run.isStunnedNullFrames++;
                }
                else
                {
                    bool now = BlueShotgunIsStunned();
                    if (now) { run.isStunnedTrueFrames++; run.isStunnedEverTrue = true; }
                    else run.isStunnedFalseFrames++;
                    if (run.isStunnedDecisionTick < 0 && run.lastRootTick >= BlueShotgunDecisionTick)
                    {
                        run.isStunnedDecisionTick = run.lastRootTick;
                        run.isStunnedAtDecision = now;
                    }
                }
            }
            if (!run.warpApplied && !run.warpDeferred && run.lastRootTick >= BlueShotgunWarpTick)
            {
                if (name == BlueShotgunStunned)
                {
                    // The stunned sample is not about the aim change, so the player deliberately stays
                    // at the staging point; that is recorded as a decision, not as a missing move.
                    run.warpDeferred = true;
                }
                else
                {
                    Vector2 warpTarget, offset;
                    BlueShotgunWarpOnto(new Vector2(run.movePointX, run.movePointY),
                        out warpTarget, out offset);
                    run.moveWarpX = warpTarget.x;
                    run.moveWarpY = warpTarget.y;
                    run.moveOffsetX = offset.x;
                    run.moveOffsetY = offset.y;
                    run.warpApplied = true;
                    run.warpFrame = Time.frameCount;
                    // What the warp really did, read back in the same frame from the live hitbox the
                    // original uses. A warp that did nothing is visible here instead of being
                    // recorded as "applied".
                    bool readCovered;
                    Vector2 after = BlueShotgunLocalHitbox(out readCovered);
                    run.warpReadCovered = readCovered;
                    run.warpReadX = after.x;
                    run.warpReadY = after.y;
                    run.warpReadDistance = readCovered
                        ? Vector2.Distance(after, new Vector2(run.movePointX, run.movePointY))
                        : float.NaN;
                    Log("BLUE-SHOTGUN move case=" + run.name + " tick=" + run.lastRootTick
                        + " warpTo=" + run.moveWarpX + "," + run.moveWarpY
                        + " readBack=" + run.warpReadX + "," + run.warpReadY
                        + " distance=" + run.warpReadDistance);
                }
                run.warpTick = run.lastRootTick;
            }
            else if (run.warpApplied && name != BlueShotgunStunned && run.movePointValid
                && run.warpFrame >= 0 && run.warpFrame != Time.frameCount
                && run.lastRootTick >= 0 && run.lastRootTick <= BlueShotgunDecisionTick)
            {
                // The decision must be made from a player that is really standing on the laid-out
                // point. If the engine has moved it away again, the same warp is re-applied before
                // the second wave fires, and the number of re-applications is published. This only
                // stages the input; it never touches the aim expression or its threshold.
                bool covered;
                Vector2 now = BlueShotgunLocalHitbox(out covered);
                float distance = covered
                    ? Vector2.Distance(now, new Vector2(run.movePointX, run.movePointY)) : float.NaN;
                if (covered && distance > BlueShotgunMoveTolerance)
                {
                    Vector2 retryWarp, retryOffset;
                    BlueShotgunWarpOnto(new Vector2(run.movePointX, run.movePointY),
                        out retryWarp, out retryOffset);
                    run.moveWarpX = retryWarp.x;
                    run.moveWarpY = retryWarp.y;
                    run.moveOffsetX = retryOffset.x;
                    run.moveOffsetY = retryOffset.y;
                    run.warpReapplied++;
                }
            }
            // A wave is closed when the root's own tick reaches that wave's known firing tick: the
            // original's Wait(40) releases the script's task on the root's tick 40, so a wave that
            // has not spawned by then simply did not happen. Nothing is invented for it.
            if (run.waves.Count == 1 && run.waves[0].rootTick >= 0
                && run.lastRootTick >= BlueShotgunDecisionTick + 2)
            {
                run.secondWaveFired = blueShotgunWaveCount(run, 1) > 0;
            }
            if (run.lastRootTick >= BlueShotgunCaseBudgetTicks) break;
            if (name != BlueShotgunStunned && blueShotgunWaveCount(run, 1) >= BlueShotgunSecondWaveLength)
                break;
            if (BlueShotgunCaptureDue())
            {
                yield return StartCoroutine(CaptureBlueShotgunInFire(name + "-" + run.index));
                continue;
            }
            yield return null;
        }
        run.secondWaveFired = blueShotgunWaveCount(run, 1) > 0;
        run.completed = run.rootTicksObserved >= BlueShotgunDecisionTick;
        BlueShotgunMeasureMove(run);
        Log("BLUE-SHOTGUN case=" + run.name + " index=" + run.index + " seed=" + run.seed
            + " waves=" + run.waves.Count + " firstWave=" + blueShotgunWaveCount(run, 0)
            + " secondWave=" + blueShotgunWaveCount(run, 1)
            + " warpTick=" + run.warpTick + " rootTicks=" + run.rootTicksObserved
            + " secondWaveFired=" + run.secondWaveFired);
        Log("BLUE-SHOTGUN move case=" + run.name
            + " requestedAngle=" + run.requestedMoveAngle
            + " measuredAngle=" + run.measuredMoveAngle
            + " measuredDistance=" + run.measuredMoveDistance
            + " fromAngle=" + run.moveFromAngle + " toAngle=" + run.moveToAngle
            + " insideWindow=" + run.moveInsideWindow
            + " settled=" + run.moveSettled + " settledDistance=" + run.moveSettledDistance
            + " laidOut=" + run.movePointX + "," + run.movePointY
            + " radius=" + run.moveRadius + " pointValid=" + run.movePointValid
            + " warpRead=" + run.warpReadX + "," + run.warpReadY
            + " warpReadDistance=" + run.warpReadDistance
            + " reApplied=" + run.warpReapplied
            + " sourceLocalBothWaves=" + run.sourceWasLocalBothWaves
            + " overridesCleared=" + run.overrideTargetSeen);
        blueShotgunCurrentCase = null;
        blueShotgunRoot = null;
    }

    // Bank and bullet bookkeeping is not a filter: the two peers each publish their own, and the
    // client never re-drives a sample.
    private Camera BlueShotgunCamera()
    {
        if (!GameManager.HasInstance) return null;
        CameraController controller = GameManager.Instance.MainCameraController;
        return controller == null ? null : controller.Camera;
    }

    private static bool BlueShotgunOnScreen(Camera camera, Vector3 world)
    {
        if (camera == null) return false;
        Vector3 viewport = camera.WorldToViewportPoint(world);
        return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f
            && viewport.y >= 0f && viewport.y <= 1f;
    }

    private void ObserveBlueShotgunFrame()
    {
        if (!blueShotgunRunning) return;
        BlueShotgunPinTarget();
        if (projectileCasePhase == 2)
        {
            int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
            blueShotgunWindowFrames++;
            blueShotgunWindowPeakBullets = Math.Max(blueShotgunWindowPeakBullets, alive);
            if (alive > 0) blueShotgunWindowBulletFrames++;
        }
        if (roomCameraEnabled)
        {
            blueShotgunSawRoomCameraCertificate = true;
            if (roomCameraApplied != null && GameManager.HasInstance
                && GameManager.Instance.MainCameraController == roomCameraApplied)
                blueShotgunCameraFixtureFrames++;
            else blueShotgunCameraNativeFrames++;
        }
        Camera camera = BlueShotgunCamera();
        float size = camera == null ? 0f : camera.orthographicSize;
        float aspect = camera == null ? 0f : camera.aspect;
        Vector3 position = camera == null ? Vector3.zero : camera.transform.position;
        foreach (BlueShotgunBullet record in blueShotgunBullets.Values)
        {
            if (record.projectile == null || record.endTick >= 0) continue;
            record.screenSamples++;
            if (!record.cameraSampled)
            {
                record.cameraSampled = true;
                record.cameraAvailable = camera != null;
                record.cameraOrthographicSize = size;
                record.cameraAspect = aspect;
                record.cameraPosition = position;
            }
            if (BlueShotgunOnScreen(camera, record.projectile.transform.position))
            {
                record.onScreenSamples++;
                if (record.firstOnScreenTick < 0)
                    record.firstOnScreenTick = record.bullet == null ? 0 : record.bullet.Tick;
                record.lastOnScreenTick = record.bullet == null ? 0 : record.bullet.Tick;
            }
        }
        if (role == "B") ObserveBlueShotgunReplicas(camera);
    }

    // Role B's real, by-id validation of the replicas it actually received. B never re-drives the
    // script; it only records what the replicated world gave it, keyed by the replicated world id.
    private void ObserveBlueShotgunReplicas(Camera camera)
    {
        try
        {
            IDictionary worlds = Field<IDictionary>("remoteProjectiles");
            if (worlds == null) return;
            foreach (DictionaryEntry entry in worlds)
            {
                uint id = Convert.ToUInt32(entry.Key, CultureInfo.InvariantCulture);
                Dictionary<string, object> row = null;
                foreach (Dictionary<string, object> candidate in blueShotgunRemoteRows)
                    if ((uint)candidate["id"] == id) { row = candidate; break; }
                if (row == null)
                {
                    if (blueShotgunRemoteRows.Count >= BlueShotgunRemoteMaximumIds)
                    {
                        blueShotgunRemoteRowsDropped++;
                        if (!blueShotgunRemoteIdCapDroppedIds.Contains(id))
                            blueShotgunRemoteIdCapDroppedIds.Add(id);
                        continue;
                    }
                    row = ChancebulonObject("id", id, "spriteId", -1, "spriteName", null, "collection", null,
                        "rendererEnabled", false, "samples", 0, "onScreenSamples", 0,
                        "missingProjectileSamples", 0, "missingSpriteSamples", 0,
                        "firstX", 0f, "firstY", 0f, "lastX", 0f, "lastY", 0f,
                        "firstDirection", 0f, "firstSpeed", 0f,
                        "firstFrame", Time.frameCount, "lastFrame", Time.frameCount,
                        "positions", new List<Dictionary<string, object>>());
                    blueShotgunRemoteRows.Add(row);
                    blueShotgunRemoteReceived++;
                }
                object state = entry.Value;
                Projectile projectile = state == null ? null : Member<Projectile>(state, "projectile");
                row["lastFrame"] = Time.frameCount;
                List<Dictionary<string, object>> positions =
                    (List<Dictionary<string, object>>)row["positions"];
                if (projectile == null)
                {
                    row["missingProjectileSamples"] = (int)row["missingProjectileSamples"] + 1;
                    blueShotgunRemoteMissingProjectile++;
                    continue;
                }
                tk2dBaseSprite sprite = projectile.sprite;
                if (sprite == null)
                {
                    row["missingSpriteSamples"] = (int)row["missingSpriteSamples"] + 1;
                    blueShotgunRemoteMissingSprite++;
                    continue;
                }
                row["spriteId"] = sprite.spriteId;
                row["spriteName"] = sprite.name;
                row["collection"] = sprite.Collection == null ? null : sprite.Collection.name;
                bool enabled = sprite.renderer != null && sprite.renderer.enabled;
                row["rendererEnabled"] = (bool)row["rendererEnabled"] || enabled;
                if (!enabled) blueShotgunRemoteRendererDisabled++;
                row["samples"] = (int)row["samples"] + 1;
                blueShotgunRemoteSampled++;
                Vector3 world = projectile.transform.position;
                if ((int)row["samples"] == 1)
                {
                    row["firstX"] = world.x; row["firstY"] = world.y;
                    row["firstFrame"] = Time.frameCount;
                    row["firstDirection"] = projectile.Direction;
                    row["firstSpeed"] = projectile.Speed;
                }
                row["lastX"] = world.x; row["lastY"] = world.y;
                row["direction"] = projectile.Direction;
                row["speed"] = projectile.Speed;
                if (positions.Count < BlueShotgunRemoteMaximumSamples)
                    positions.Add(ChancebulonObject("frame", Time.frameCount,
                        "x", world.x, "y", world.y,
                        "onScreen", BlueShotgunOnScreen(camera, world)));
                else blueShotgunRemoteRowsDropped++;
                if (BlueShotgunOnScreen(camera, world))
                {
                    row["onScreenSamples"] = (int)row["onScreenSamples"] + 1;
                    blueShotgunRemoteOnScreen++;
                }
            }
        }
        catch (Exception error) { Log("BLUE-SHOTGUN replica observation error=" + error); }
    }

    private bool BlueShotgunCaptureDue()
    {
        if (!blueShotgunRunning || blueShotgunInFireCaptures.Count >= BlueShotgunInFireCaptureLimit) return false;
        if (Time.realtimeSinceStartup < blueShotgunNextCaptureAt) return false;
        return (projectileCaseMap == null ? 0 : projectileCaseMap.Count) > 0;
    }

    private IEnumerator CaptureBlueShotgunInFire(string tag)
    {
        if (!blueShotgunRunning) yield break;
        int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
        if (alive <= 0) yield break;
        List<uint> ids = BlueShotgunAliveIds();
        string name = "blue-shotgun-fire-" + role + "-" + tag + "-"
            + (blueShotgunInFireCaptures.Count + 1).ToString("D2", CultureInfo.InvariantCulture) + ".png";
        blueShotgunNextCaptureAt = Time.realtimeSinceStartup + BlueShotgunInFireCaptureSpacing;
        string path = Path.Combine(output, name);
        if (File.Exists(path)) { blueShotgunCaptureFailed++; yield break; }
        Dictionary<string, object> row = ChancebulonObject("file", name, "role", role, "tag", tag,
            "requestFrame", Time.frameCount, "requestUnscaledTime", Time.unscaledTime,
            "liveProjectiles", alive, "worldIds", ids, "bytes", -1L, "sha256", null, "landed", false,
            "note", "request-time metadata; the asynchronous PNG may land on a later frame");
        blueShotgunInFireCaptures.Add(row);
        blueShotgunCaptureRequested = true;
        try { CaptureProbeScreenshot(path); }
        catch (Exception error) { Log("BLUE-SHOTGUN capture error=" + error); blueShotgunCaptureFailed++; yield break; }
        Log("BLUE-SHOTGUN-CAPTURE request role=" + role + " file=" + name + " live=" + alive);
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
            try { row["sha256"] = BlueShotgunFileHash(path); }
            catch (Exception) { }
        }
        else blueShotgunCaptureFailed++;
        Log("BLUE-SHOTGUN-CAPTURE landed=" + (landed > 0) + " file=" + name + " bytes=" + landed);
    }

    private static string BlueShotgunFileHash(string path)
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

    private List<uint> BlueShotgunAliveIds()
    {
        List<uint> ids = new List<uint>();
        if (role == "A")
        {
            foreach (BlueShotgunBullet record in blueShotgunBullets.Values)
                if (record.worldId != 0 && record.endTick < 0 && !ids.Contains(record.worldId))
                    ids.Add(record.worldId);
            return ids;
        }
        foreach (Dictionary<string, object> row in blueShotgunRemoteRows) ids.Add((uint)row["id"]);
        return ids;
    }

    // --- validation -----------------------------------------------------------------------------
    private void ValidateBlueShotgun()
    {
        blueShotgunGroup = "objectExists";
        blueShotgunHostIds.Clear();
        if (role == "B")
        {
            // The client must not execute its own copy of the script: every sample is re-driven only
            // by the authority. Its own claims are about the replicas it really received, and they are
            // answered by the same three finalisers the authority runs.
            BlueShotgunCheck(blueShotgunCases.Count == 0 && blueShotgunBullets.Count == 0,
                "client does not execute its own copy of the original script");
            BlueShotgunPublishGroups();
            BlueShotgunGroupWindow();
            BlueShotgunGroupSync();
            BlueShotgunGroupScreen();
            blueShotgunValidated = true;
            blueShotgunPassed = BlueShotgunAllChecks();
            return;
        }
        BlueShotgunCheck(blueShotgunCasesRun > 0, "at least one sample of the original script ran");
        BlueShotgunCheck(projectileCaseFrameDrops == 0, "bounded frame series has no dropped rows");
        BlueShotgunCheck(blueShotgunUnbound == 0, "every native spawn belonged to a recorded sample and wave");
        BlueShotgunCheck(blueShotgunDuplicates == 0, "no bullet was recorded twice");
        foreach (BlueShotgunBullet record in blueShotgunBullets.Values)
        {
            if (record.worldId != 0 && !blueShotgunHostIds.Contains((int)record.worldId))
                blueShotgunHostIds.Add((int)record.worldId);
        }
        foreach (BlueShotgunCase run in blueShotgunCases) BlueShotgunValidateCase(run);
        BlueShotgunGroupGaps();
        BlueShotgunPublishGroups();
        BlueShotgunGroupWindow();
        BlueShotgunGroupSync();
        BlueShotgunGroupScreen();
        blueShotgunValidated = true;
        blueShotgunPassed = BlueShotgunAllChecks();
    }

    // The measured window really had bullets in it, or the harness says it did not. A harness
    // shortfall, never a product verdict and never silently a pass.
    private void BlueShotgunGroupWindow()
    {
        blueShotgunGroup = "performance";
        BlueShotgunCheck("performance", blueShotgunWindowBulletFrames > 0,
            "measured window contained frames with live projectiles: " + blueShotgunWindowBulletFrames
            + " of " + blueShotgunWindowFrames + " frames, peak " + blueShotgunWindowPeakBullets);
        if (blueShotgunWindowBulletFrames == 0)
            BlueShotgunUnobserved("performance", "a frame with live bullets inside the measured window",
                "the window sampled " + blueShotgunWindowFrames
                + " frames and none had a projectile in the world, so the frame cost measured silence");
    }

    // What the client really received, by id. Nothing here is answered by the authority's numbers.
    private void BlueShotgunGroupSync()
    {
        blueShotgunGroup = "peersSync";
        if (role == "A")
        {
            BlueShotgunCheck("peersSync", blueShotgunHostIds.Count > 0,
                "authority published its blue shotgun world ids: " + blueShotgunHostIds.Count);
            if (blueShotgunHostIds.Count == 0)
                BlueShotgunUnobserved("peersSync", "a blue shotgun world id on the authority",
                    "no recorded blue shotgun bullet carried a non-zero world id");
            return;
        }
        BlueShotgunCheck("peersSync", blueShotgunRemoteReceived > 0,
            "client received replicated projectiles in remoteProjectiles: " + blueShotgunRemoteReceived);
        BlueShotgunCheck("peersSync", blueShotgunRemoteSampled > 0,
            "at least one replica resolved a live Projectile and was sampled: " + blueShotgunRemoteSampled);
        BlueShotgunCheck("peersSync", blueShotgunRemoteReceived > 0 && blueShotgunRemoteMissingSprite == 0,
            "every sampled replica resolved a real sprite: missingSpriteSamples="
            + blueShotgunRemoteMissingSprite);
        BlueShotgunCheck("peersSync", blueShotgunRemoteRendererDisabled == 0,
            "no sampled replica had a disabled renderer: disabledSamples=" + blueShotgunRemoteRendererDisabled);
        bool series = false;
        foreach (Dictionary<string, object> row in blueShotgunRemoteRows)
            if (((List<Dictionary<string, object>>)row["positions"]).Count > 1) series = true;
        BlueShotgunCheck("peersSync", series, "at least one replica has a non-empty per-tick trajectory series");
        BlueShotgunCheck("peersSync", blueShotgunRemoteOnScreen > 0,
            "at least one replica was inside the camera viewport: onScreenSamples=" + blueShotgunRemoteOnScreen);
        if (blueShotgunRemoteReceived == 0)
            BlueShotgunUnobserved("peersSync", "a replicated projectile received on the client",
                "remoteProjectiles was empty for the whole window, so no received bullet was validated");
        if (blueShotgunRemoteSampled == 0)
            BlueShotgunUnobserved("peersSync", "a replica whose Projectile really existed",
                "every received replica had a null or destroyed Projectile, which is a not-observed state");
        if (blueShotgunRemoteOnScreen == 0)
            BlueShotgunUnobserved("peersSync", "a received replica seen inside the viewport",
                "no replica projected inside the camera rectangle at any sampled frame");
        // The driver's own id cap is a budget: a run that hit it did not observe every replica the
        // authority published, and a truncated list read as complete is how a fabricated gap is made.
        if (blueShotgunRemoteIdCapDroppedIds.Count > 0)
            BlueShotgunUnobserved("peersSync", "every published replica id observed within the driver's id cap",
                blueShotgunRemoteIdCapDroppedIds.Count + " distinct distributed projectile id(s) were refused "
                + "by BlueShotgunRemoteMaximumIds (" + BlueShotgunRemoteMaximumIds + "), so remoteProjectiles "
                + "is a truncated list and cannot answer whether the client received every host id");
    }

    // The real screen evidence and the real picture, per peer, both named and neither standing in for
    // the other.
    private void BlueShotgunGroupScreen()
    {
        blueShotgunGroup = "screenVisible";
        bool targetOnScreen = false, cameraRead = false;
        foreach (BlueShotgunBullet record in blueShotgunBullets.Values)
        {
            if (record.cameraSampled) cameraRead = true;
            if (record.onScreenSamples > 0) targetOnScreen = true;
        }
        if (role == "A")
        {
            BlueShotgunCheck("screenVisible", targetOnScreen,
                "an original blue shotgun bullet projected inside the camera rectangle on at least one "
                + "sampled frame");
            if (!targetOnScreen)
                BlueShotgunUnobserved("screenVisible", "an original bullet inside the camera viewport",
                    "no sampled frame put a bullet's centre inside the viewport rectangle, so the run "
                    + "cannot claim the bullets were ever on screen");
            BlueShotgunCheck("screenVisible", cameraRead, "the shader camera was readable while sampling");
            if (!cameraRead)
                BlueShotgunUnobserved("screenVisible", "a readable main camera",
                    "GameManager.MainCameraController.Camera was unavailable for the whole window");
        }
        bool landed = false;
        foreach (Dictionary<string, object> row in blueShotgunInFireCaptures)
            if ((bool)row["landed"]) landed = true;
        BlueShotgunCheck("screenVisible", landed, "an in-fire screenshot landed on disk on this peer");
        if (!landed)
            BlueShotgunUnobserved("screenVisible", "an in-fire screenshot on peer " + role,
                blueShotgunCaptureRequested
                    ? "a capture was requested while bullets were alive but no non-empty PNG appeared "
                        + "within the timeout"
                    : "no capture was ever requested: no frame in the window had a live projectile");
        if (blueShotgunCaptureFailed > 0)
            BlueShotgunUnobserved("screenVisible", "every requested capture landed",
                blueShotgunCaptureFailed + " capture request(s) never produced a non-empty file");
        if (blueShotgunSawRoomCameraCertificate)
            BlueShotgunCheck("screenVisible", blueShotgunCameraFixtureFrames > 0,
                "the room camera fixture owned the camera while the samples ran: fixtureFrames="
                + blueShotgunCameraFixtureFrames + " nativeFrames=" + blueShotgunCameraNativeFrames);
        if (blueShotgunSawRoomCameraCertificate && blueShotgunCameraFixtureFrames == 0)
            BlueShotgunUnobserved("screenVisible", "the whole-room camera fixture posed the camera",
                "the fixture was enabled but never owned the camera during the window ("
                + blueShotgunCameraNativeFrames + " frames stayed native), so the picture is a "
                + "native-zoom view that cannot contain the whole lane");
    }

    private void BlueShotgunValidateCase(BlueShotgunCase run)
    {
        blueShotgunGroup = run.name;
        List<BlueShotgunBullet> first = BlueShotgunWaveBullets(run, 0);
        List<BlueShotgunBullet> second = BlueShotgunWaveBullets(run, 1);
        bool firstCentreOk, secondCentreOk;
        BlueShotgunCheck(first.Count == BlueShotgunFirstWaveLength,
            "the first wave is the original's own five bullets (observed " + first.Count + ")");
        BlueShotgunCheck(run.waves.Count > 0 && run.waves[0].rootTick == 0,
            "the first wave fired on the root script's own first tick (observed "
            + (run.waves.Count > 0 ? run.waves[0].rootTick : -1) + ")");
        BlueShotgunValidateWaveBullets(first, "first wave",
            new float[] { -40f, -20f, 0f, 20f, 40f }, run, out firstCentreOk);
        run.firstCentreCovered = firstCentreOk;
        // The measured wave-1 centre: the original's own `aimDirection` for that wave, taken from the
        // live mirror of `base.AimDirection` recorded at the instant the wave fired. Reading it from
        // the wave's own middle bullet would compare the wave with itself, so a wave that is uniformly
        // off by any angle would still pass.
        if (first.Count == BlueShotgunFirstWaveLength)
        {
            run.aimBefore = run.waves.Count > 0 ? run.waves[0].aimAtFire : float.NaN;
            run.firstWaveCentre = run.aimBefore;
        }
        if (run.name == BlueShotgunStunned)
        {
            // The ticket's stunned branch: the original's own condition reads the live IsStunned and
            // skips the entire second block, so no second wave at all may appear.
            BlueShotgunCheck(run.stunRequested && run.stunCallCompleted,
                "the game's own BehaviorSpeculator.Stun() was really called on the actor whose bank the "
                + "script fires through");
            BlueShotgunCheck(run.speculatorPresent,
                "the bank exposed a real behaviorSpeculator, which is what the original's own condition reads");
            if (!run.isStunnedEverTrue)
                BlueShotgunUncovered("a live IsStunned timer while the script ran",
                    "BehaviorSpeculator.Stun() was called with " + run.stunDuration
                    + "s but the live IsStunned never read true on any sampled frame (present="
                    + run.speculatorPresent + ", before=" + run.stunnedBeforeCall
                    + ", after=" + run.stunnedAfterCall + "), so the original's stunned branch was "
                    + "never reached and this sample cannot be judged");
            else
                BlueShotgunCheck(run.isStunnedAtDecision,
                    "the live IsStunned read true at the decision tick (tick "
                    + run.isStunnedDecisionTick + ")");
            BlueShotgunCheck(run.completed,
                "the script ran past the decision window (root ticks observed " + run.rootTicksObserved + ")");
            BlueShotgunCheck(second.Count == 0,
                "the stunned sample fired NO second wave (observed " + second.Count + ")");
            BlueShotgunCheck(!run.secondWaveFired,
                "the recorded wave count matches the absence of a second wave");
            BlueShotgunValidatePlayerMove(run);
            // The second wave's offsets, 40-tick gap and centre comparison are conditions of the two
            // aim samples; a stunned run that fired no second wave cannot satisfy them and must not
            // pretend it did, so they are not raised here at all.
            return;
        }
        BlueShotgunCheck(second.Count == BlueShotgunSecondWaveLength,
            "the second wave is the original's own four bullets (observed " + second.Count + ")");
        // The exact 40-tick gap between the two waves, measured on the root script's own tick clock.
        if (run.waves.Count < 2 || run.waves[0].rootTick < 0 || run.waves[1].rootTick < 0)
        {
            BlueShotgunUncovered("the second wave fires exactly 40 ticks after the first",
                "the two waves' firing ticks on the root script's own clock were not both recorded");
        }
        else
        {
            BlueShotgunCheck(run.waves[1].rootTick - run.waves[0].rootTick == BlueShotgunWaitTicks,
                "the second wave fired exactly the original's 40 ticks after the first (observed "
                + (run.waves[1].rootTick - run.waves[0].rootTick) + ")");
        }
        BlueShotgunValidateWaveBullets(second, "second wave",
            new float[] { -30f, -10f, 10f, 30f }, run, out secondCentreOk);
        run.secondCentreCovered = secondCentreOk;
        if (second.Count == BlueShotgunSecondWaveLength)
        {
            run.secondWaveCentre = BlueShotgunMeanDirection(second);
            run.aimAfter = run.waves.Count > 1 ? run.waves[1].aimAtFire : float.NaN;
        }
        run.aimDeltaCovered = BlueShotgunFinite(run.aimBefore) && BlueShotgunFinite(run.aimAfter);
        if (run.aimDeltaCovered)
            run.aimDelta = Mathf.Abs(Mathf.DeltaAngle(run.aimBefore, run.aimAfter));
        // The measured movement, read from the same live rigs the original itself read at the two
        // fire instants. This is the PRECONDITION of both centre comparisons: with a stale aim the
        // "keeps the original centre" and "takes the live aim" checks would both pass by comparing
        // the stale value with itself, so they are only judged once the move really happened.
        BlueShotgunMeasureMove(run);
        bool movePrecondition = run.movePointValid && run.sourceWasLocalBothWaves
            && run.moveInsideWindow && run.moveSettled;
        // The re-aim decision the original makes depends only on the measured change of its own aim
        // expression across the 40-tick window, so that change is asserted first, with its own teeth
        // requirement, and the wave centre is then compared against the branch it selects.
        if (!run.aimDeltaCovered)
            BlueShotgunUncovered("a measurable aim change across the 40-tick window",
                "the original's own aim expression was not finite on both waves, so neither branch "
                + "could be judged");
        else if (run.name == BlueShotgunSmall)
        {
            // Teeth: a "small" sample whose measured change was zero would let the second wave's
            // centre pass without exercising anything, so a non-zero change is required here.
            BlueShotgunCheck(run.aimDelta > .5f,
                "the small sample really changed the aim (measured delta " + run.aimDelta + " degrees)");
            BlueShotgunCheck(run.aimDelta <= BlueShotgunReaimDegrees + .0001f,
                "the small sample's measured change stayed inside the original's own 30-degree threshold "
                + "(measured " + run.aimDelta + ")");
            if (!movePrecondition)
                BlueShotgunCheck(false, "the second wave's centre was NOT compared with the original "
                    + "centre: the staged 15-degree move did not really happen (requested "
                    + run.requestedMoveAngle + " degrees, measured " + run.measuredMoveAngle
                    + " degrees over " + run.measuredMoveDistance + " units; aim source local at both "
                    + "waves=" + run.sourceWasLocalBothWaves + "; landed inside the 40-tick window="
                    + run.moveInsideWindow + "; player on the laid-out point=" + run.moveSettled
                    + ", distance " + run.moveSettledDistance + ", re-applied " + run.warpReapplied
                    + " time(s)). Comparing the centres now would only compare the stale aim with itself");
            else if (!run.secondCentreCovered)
                BlueShotgunUncovered("the second wave keeps the ORIGINAL centre after a change of at most 30 degrees",
                    "the second wave's own centre could not be measured from its four directions");
            else
                BlueShotgunCheck(Mathf.Abs(Mathf.DeltaAngle(run.secondWaveCentre, run.firstWaveCentre)) < .01f,
                    "the second wave's centre is still the ORIGINAL aim, because the change stayed inside "
                    + "the original's 30-degree threshold (first " + run.firstWaveCentre + ", second "
                    + run.secondWaveCentre + ", measured delta " + run.aimDelta + ")");
        }
        else
        {
            BlueShotgunCheck(run.aimDelta > BlueShotgunReaimDegrees,
                "the large sample changed the aim by more than the original's own 30-degree threshold "
                + "(measured " + run.aimDelta + ")");
            if (!movePrecondition)
                BlueShotgunCheck(false, "the second wave's centre was NOT judged against the live aim: "
                    + "the staged move wider than 30 degrees did not really happen (requested "
                    + run.requestedMoveAngle + " degrees, measured " + run.measuredMoveAngle
                    + " degrees over " + run.measuredMoveDistance + " units; aim source local at both "
                    + "waves=" + run.sourceWasLocalBothWaves + "; landed inside the 40-tick window="
                    + run.moveInsideWindow + "; player on the laid-out point=" + run.moveSettled
                    + ", distance " + run.moveSettledDistance + ", radius " + run.moveRadius
                    + ", re-applied " + run.warpReapplied + " time(s)). The live aim after the wait is "
                    + run.aimAfter + ", so a centre comparison would only compare that same stale aim "
                    + "with itself");
            else if (!run.secondCentreCovered)
                BlueShotgunUncovered("the second wave takes the NEW aim after a change wider than 30 degrees",
                    "the second wave's own centre could not be measured from its four directions");
            else
            {
                BlueShotgunCheck(Mathf.Abs(Mathf.DeltaAngle(run.secondWaveCentre, run.aimAfter)) < .01f,
                    "the second wave's centre IS the live aim taken after the wait (measured aim after "
                    + run.aimAfter + ", centre " + run.secondWaveCentre + ")");
                BlueShotgunCheck(Mathf.Abs(Mathf.DeltaAngle(run.secondWaveCentre, run.firstWaveCentre))
                    > BlueShotgunReaimDegrees,
                    "the second wave's centre is measurably away from the first wave's centre (first "
                    + run.firstWaveCentre + ", second " + run.secondWaveCentre + ")");
            }
        }
        BlueShotgunValidatePlayerMove(run);
    }

    // Whether the player was really moved inside the 40-tick window (the two aim samples) or the
    // move was deliberately deferred (the stunned sample, whose claim is about the IsStunned branch
    // and not about the aim change). The two are separate fields so a missing observation can never
    // be published as a decision.
    private void BlueShotgunValidatePlayerMove(BlueShotgunCase run)
    {
        BlueShotgunCheck((run.warpApplied ^ run.warpDeferred)
            && run.warpTick >= 0 && run.warpTick < BlueShotgunDecisionTick,
            "the sample either really moved the player inside the 40-tick window, before the decision, "
            + "or recorded that the move was deliberately deferred (applied=" + run.warpApplied
            + ", deferred=" + run.warpDeferred + ", tick " + run.warpTick + ")");
        if (run.warpDeferred) return;
        // The staging request is only a request. These four checks turn "the player really moved" into
        // a precondition of the branch comparison, and each one FAILS the sample outright when the
        // movement did not happen. Without them a warp that was recorded as applied while the player
        // never moved would leave the original reading a stale aim, and the second wave's centre
        // would then be compared with that same stale aim and pass for the wrong reason.
        BlueShotgunCheck(run.movePointValid,
            "the sample's laid-out destination is a real point of the fixture room "
            + "(" + (run.movePointReason ?? "no reason recorded") + ")");
        BlueShotgunCheck(run.sourceWasLocalBothWaves,
            "the original's own aim expression resolved the staged LOCAL player at both waves "
            + "(wave 1 local=" + (run.waves.Count > 0 ? run.waves[0].targetWasLocal : false)
            + " redirected=" + (run.waves.Count > 0 ? run.waves[0].targetWasOverride : false)
            + ", wave 2 local=" + (run.waves.Count > 1 ? run.waves[1].targetWasLocal : false)
            + " redirected=" + (run.waves.Count > 1 ? run.waves[1].targetWasOverride : false)
            + ", aim-target redirects cleared this sample=" + run.overrideTargetSeen
            + "); a proxy would make the staged move invisible to the original");
        BlueShotgunCheck(run.moveInsideWindow,
            "the move really landed inside the 40-tick window, before the second wave (warp tick "
            + run.warpTick + " / frame " + run.warpFrame + ", second wave frame "
            + (run.waves.Count > 1 ? run.waves[1].firstFrame : -1)
            + ", decision tick " + BlueShotgunDecisionTick + ")");
        BlueShotgunCheck(run.moveSettled,
            "the player the aim expression reads was really standing on the laid-out point at the "
            + "second wave (laid out " + run.movePointX + "," + run.movePointY + " at radius "
            + run.moveRadius + "; live read at the fire "
            + (run.waves.Count > 1 ? run.waves[1].playerX + "," + run.waves[1].playerY : "none")
            + "; distance " + run.moveSettledDistance + "; first read-back after the warp "
            + run.warpReadX + "," + run.warpReadY + " at distance " + run.warpReadDistance
            + "; warp re-applied " + run.warpReapplied + " time(s)); requested angle "
            + run.requestedMoveAngle + " degrees, measured " + run.measuredMoveAngle
            + " degrees over " + run.measuredMoveDistance + " units");
    }

    private static List<BlueShotgunBullet> BlueShotgunWaveBullets(BlueShotgunCase run, int wave)
    {
        List<BlueShotgunBullet> found = new List<BlueShotgunBullet>();
        foreach (BlueShotgunBullet record in run.bullets) if (record.wave == wave) found.Add(record);
        found.Sort(delegate(BlueShotgunBullet a, BlueShotgunBullet b) { return a.ordinal - b.ordinal; });
        return found;
    }

    // The per-bullet facts every wave of this ticket shares: a real resource, normal damage, an
    // enabled renderer, its own replicated id, the original's own speed 5, and the exact relative
    // offsets the original's source decides. The offsets are measured against the wave's own observed
    // centre, so a wrong centre cannot be hidden by a right spacing.
    private void BlueShotgunValidateWaveBullets(List<BlueShotgunBullet> bullets, string wave, float[] expected,
        BlueShotgunCase run, out bool centreCovered)
    {
        centreCovered = false;
        float centre = float.NaN;
        if (bullets.Count == expected.Length)
        {
            // The five-bullet wave's centre is the original's own captured `aimDirection` for that wave,
            // never one of the bullets it is then used to judge -- otherwise the wave would be measured
            // against itself. The four-bullet wave keeps the unit-circle mean of its symmetric offsets.
            // A centre that is not a finite number stays uncovered below instead of passing silently.
            if (expected.Length == BlueShotgunFirstWaveLength)
                centre = run.waves.Count > 0 ? run.waves[0].aimAtFire : float.NaN;
            else centre = BlueShotgunMeanDirection(bullets);
            centreCovered = BlueShotgunFinite(centre);
        }
        foreach (BlueShotgunBullet record in bullets)
        {
            string tag = " case " + run.name + " " + wave + " ordinal " + record.ordinal;
            blueShotgunGroup = run.name;
            BlueShotgunCheck(record.prefab != null && record.sprite != null && record.width > 0f
                && record.height > 0f && record.rendererEnabled,
                "original resource with dimensions and an enabled renderer" + tag);
            BlueShotgunCheck(record.damage > 0f && record.hitsPlayer,
                "normal damage and player collision" + tag);
            BlueShotgunCheck(record.worldId != 0, "native world id assigned" + tag);
            BlueShotgunCheck(record.endTick >= 0, "native termination observed" + tag);
            // The original passes no bullet type and no bank key, so the live bullet's own BankName is
            // null and the game resolves its own "default" entry. Both are separate published facts;
            // the fallback is never read as a distinguishing key.
            BlueShotgunCheck(record.bankName == null,
                "the original passed no bank key, so the live bullet's own BankName is null" + tag);
            BlueShotgunCheck(record.resolvedBankKey != null && record.prefab != null,
                "the game resolved its own default bank entry for that key" + tag);
            BlueShotgunCheck(Math.Abs(record.speed - BlueShotgunSpeed) < .01f,
                "fired at the original's own speed 5 (observed " + record.speed + ")" + tag);
            if (!centreCovered)
            {
                BlueShotgunUncovered("the original's own relative offset for " + wave + " ordinal "
                    + record.ordinal,
                    "the wave did not carry exactly " + expected.Length + " bullets, or its centre was not "
                    + "a finite number (" + centre + "), so its centre could not be measured and the offset "
                    + "was not judged");
                continue;
            }
            float offset = Mathf.DeltaAngle(centre, record.direction);
            float want = expected[Math.Min(record.ordinal, expected.Length - 1)];
            BlueShotgunCheck(Math.Abs(Mathf.DeltaAngle(offset, want)) < .01f,
                "relative offset is the original's own " + want + " (observed " + offset + ")" + tag);
        }
    }

    // The mean direction of a wave's bullets, taken on the unit circle so opposite headings do not
    // cancel through the branch cut. Only used on a WAVE whose centre is the original's own
    // `aimDirection`; the wave's own offsets are then measured against this number, so a wrong centre
    // cannot be hidden by a right spacing.
    private static float BlueShotgunMeanDirection(List<BlueShotgunBullet> bullets)
    {
        float x = 0f, y = 0f;
        foreach (BlueShotgunBullet record in bullets)
        {
            Vector2 unit = BraveMathCollege.DegreesToVector(record.direction, 1f);
            x += unit.x;
            y += unit.y;
        }
        if (Mathf.Abs(x) < .000001f && Mathf.Abs(y) < .000001f) return float.NaN;
        return Mathf.Atan2(y, x) * Mathf.Rad2Deg;
    }

    private void BlueShotgunPublishGroups()
    {
        foreach (string group in blueShotgunGroupOrder)
            if (!blueShotgunGroups.ContainsKey(group))
                blueShotgunGroups.Add(group, new List<Dictionary<string, object>>());
    }

    // A selected sample that produced no check at all did not run; it is an unobserved required
    // observation, not a silent omission.
    private void BlueShotgunGroupGaps()
    {
        foreach (string name in BlueShotgunSelectedCases())
        {
            List<Dictionary<string, object>> checks;
            if (!blueShotgunGroups.TryGetValue(name, out checks)) checks = null;
            bool ran = false;
            foreach (BlueShotgunCase run in blueShotgunCases) if (run.name == name) ran = true;
            if (role == "A" && (!ran || checks == null || checks.Count == 0))
                BlueShotgunUnobserved(name, "the requested '" + name + "' sample of the original script",
                    ran ? "the sample ran but produced no check at all"
                        : "the sample never ran, so none of its conditions were observed");
        }
    }

    private bool BlueShotgunAllChecks()
    {
        if (blueShotgunHarnessFailed) return false;
        if (blueShotgunUnobserved.Count > 0) return false;
        if (blueShotgunUncovered) return false;
        if (!blueShotgunValidated) return false;
        foreach (Dictionary<string, object> item in blueShotgunChecks)
            if (!(bool)item["passed"]) return false;
        foreach (string group in blueShotgunGroupOrder)
        {
            List<Dictionary<string, object>> checks;
            if (!blueShotgunGroups.TryGetValue(group, out checks)) return false;
            // An empty group is only admissible when it belongs to a sample this launch did not
            // select; a selected sample with no checks is already an unobserved item above.
            if (checks.Count == 0 && !BlueShotgunGroupAdmissibleEmpty(group)) return false;
            foreach (Dictionary<string, object> item in checks)
                if (!(bool)item["passed"]) return false;
        }
        return true;
    }

    // The per-sample conclusion groups are answered only by the peer that drives the samples. The
    // client never re-drives the script, so on that peer they are published as not applicable and
    // empty by construction rather than filled with a weaker substitute; its replica evidence is
    // answered by the peersSync group instead.
    private bool BlueShotgunPeerAnswersSamples
    {
        get { return role == "A"; }
    }

    private bool BlueShotgunGroupAdmissibleEmpty(string group)
    {
        if (group == BlueShotgunSmall || group == BlueShotgunLarge || group == BlueShotgunStunned)
            return !BlueShotgunPeerAnswersSamples || !BlueShotgunSampleSelected(group);
        if (group == "performance") return role != "A";
        return false;
    }

    private Dictionary<string, object> BlueShotgunGroupRow(string group)
    {
        List<Dictionary<string, object>> checks;
        if (!blueShotgunGroups.TryGetValue(group, out checks)) checks = new List<Dictionary<string, object>>();
        bool passed = true;
        if (checks.Count == 0) passed = BlueShotgunGroupAdmissibleEmpty(group);
        foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) passed = false;
        foreach (string item in blueShotgunUnobserved)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        foreach (string item in blueShotgunUncoveredGroups)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        bool selected = group == BlueShotgunSmall || group == BlueShotgunLarge || group == BlueShotgunStunned
            ? BlueShotgunSampleSelected(group) : true;
        bool applicable = group == BlueShotgunSmall || group == BlueShotgunLarge || group == BlueShotgunStunned
            ? BlueShotgunPeerAnswersSamples : role == "A";
        return ChancebulonObject("passed", passed, "selected", selected, "applicable", applicable,
            "checks", checks);
    }

    // The per-tick rows are built into the caller's list rather than returned in a second one: the
    // chair claim of "Motion axis only" is made by the call site, which is not static.
    private void BlueShotgunAppendMotionRows(List<Dictionary<string, object>> rows, BlueShotgunBullet record)
    {
        // The per-tick series belongs to the Motion axis only. On the Performance axis no row is
        // emitted at all and the omission is stated on every bullet, rather than being quietly
        // truncated to nothing or filled with a thinner substitute.
        if (!blueShotgunMotion) return;
        for (int i = 0; i < record.motion.Count && i < BlueShotgunMotionRowsPerBullet; i++)
        {
            BlueShotgunSample sample = record.motion[i];
            rows.Add(ChancebulonObject("tick", sample.tick, "x", sample.x, "y", sample.y,
                "direction", sample.direction, "speed", sample.speed,
                "aimMirror", sample.aimMirror, "stunned", sample.stunned));
        }
    }

    private static List<Dictionary<string, object>> BlueShotgunWaveRows(BlueShotgunCase run)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (BlueShotgunWave wave in run.waves)
            rows.Add(ChancebulonObject("index", wave.index, "rootTick", wave.rootTick,
                "firstFrame", wave.firstFrame, "aimCovered", wave.aimCovered,
                "aimAtFire", wave.aimAtFire, "rootX", wave.rootX, "rootY", wave.rootY,
                "playerX", wave.playerX, "playerY", wave.playerY,
                // Which live rig the original's own PlayerPosition() resolved at this fire instant.
                "targetWasLocal", wave.targetWasLocal, "targetWasOverride", wave.targetWasOverride,
                "overrideX", wave.overrideX, "overrideY", wave.overrideY,
                "bullets", blueShotgunWaveCount(run, wave.index)));
        return rows;
    }

    private List<Dictionary<string, object>> BlueShotgunCaseBulletRows(BlueShotgunCase run)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (BlueShotgunBullet record in run.bullets)
        {
            List<Dictionary<string, object>> motion = new List<Dictionary<string, object>>();
            BlueShotgunAppendMotionRows(motion, record);
            rows.Add(ChancebulonObject("case", record.caseName, "wave", record.wave, "ordinal", record.ordinal,
                "worldId", record.worldId, "direction", record.direction, "speed", record.speed,
                "bankName", record.bankName, "resolvedBankKey", record.resolvedBankKey,
                "prefab", record.prefab, "sprite", record.sprite, "spriteId", record.spriteId,
                "material", record.material, "components", record.components,
                "width", record.width, "height", record.height, "damage", record.damage,
                "originX", record.origin.x, "originY", record.origin.y,
                "rendererEnabled", record.rendererEnabled,
                "collidesWithPlayer", record.hitsPlayer, "collidesWithTileMap", record.hitsTiles,
                "onScreenSamples", record.onScreenSamples, "screenSamples", record.screenSamples,
                "firstOnScreenTick", record.firstOnScreenTick, "lastOnScreenTick", record.lastOnScreenTick,
                "cameraSampled", record.cameraSampled, "cameraAvailable", record.cameraAvailable,
                "spawnTick", record.spawnTick, "endTick", record.endTick,
                "termination", record.termination, "nativeTermination", record.nativeTermination,
                "samples", record.samples, "motionRowLimit", BlueShotgunMotionRowsPerBullet,
                "motionRowsOmittedByAxis", !blueShotgunMotion,
                "motionRowsTotal", record.motion.Count,
                "motionRows", motion));
        }
        return rows;
    }

    private List<Dictionary<string, object>> BlueShotgunCaseRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (BlueShotgunCase run in blueShotgunCases)
            rows.Add(ChancebulonObject("name", run.name, "index", run.index, "seed", run.seed,
                "selected", run.selected, "ran", run.ran, "completed", run.completed,
                "playerFromX", run.playerFrom.x, "playerFromY", run.playerFrom.y,
                "playerToX", run.playerTo.x, "playerToY", run.playerTo.y,
                "warpApplied", run.warpApplied, "warpTick", run.warpTick, "warpFrame", run.warpFrame,
                "warpDeferred", run.warpDeferred,
                // The requested staging and the LIVE movement the original really saw.
                "requestedMoveAngle", run.requestedMoveAngle,
                "moveRadius", run.moveRadius, "movePointValid", run.movePointValid,
                "movePointReason", run.movePointReason ?? "",
                "movePointX", run.movePointX, "movePointY", run.movePointY,
                "moveWarpX", run.moveWarpX, "moveWarpY", run.moveWarpY,
                "moveOffsetX", run.moveOffsetX, "moveOffsetY", run.moveOffsetY,
                "startPointX", run.startPointX, "startPointY", run.startPointY,
                "startWarpX", run.startWarpX, "startWarpY", run.startWarpY,
                "warpReadX", run.warpReadX, "warpReadY", run.warpReadY,
                "warpReadCovered", run.warpReadCovered, "warpReadDistance", run.warpReadDistance,
                "warpReapplied", run.warpReapplied, "overrideTargetsCleared", run.overrideTargetSeen,
                "moveFromAngle", run.moveFromAngle, "moveToAngle", run.moveToAngle,
                "measuredMoveAngle", run.measuredMoveAngle,
                "measuredMoveDistance", run.measuredMoveDistance,
                "moveSettled", run.moveSettled, "moveSettledDistance", run.moveSettledDistance,
                "moveInsideWindow", run.moveInsideWindow,
                "sourceWasLocalBothWaves", run.sourceWasLocalBothWaves,
                "stunRequested", run.stunRequested, "stunCallCompleted", run.stunCallCompleted,
                "stunDuration", run.stunDuration,
                "stunnedBeforeCall", run.stunnedBeforeCall, "stunnedAfterCall", run.stunnedAfterCall,
                "speculatorPresent", run.speculatorPresent,
                "speculatorDisabledByDriver", run.speculatorDisabledByDriver,
                "isStunnedEverTrue", run.isStunnedEverTrue, "isStunnedAtDecision", run.isStunnedAtDecision,
                "isStunnedDecisionTick", run.isStunnedDecisionTick,
                "isStunnedTrueFrames", run.isStunnedTrueFrames,
                "isStunnedFalseFrames", run.isStunnedFalseFrames,
                "isStunnedNullFrames", run.isStunnedNullFrames,
                "rootTicksObserved", run.rootTicksObserved, "lastRootTick", run.lastRootTick,
                "secondWaveFired", run.secondWaveFired,
                "firstWaveCount", blueShotgunWaveCount(run, 0),
                "secondWaveCount", blueShotgunWaveCount(run, 1),
                "spawnsUnbound", run.spawnsUnbound, "duplicates", run.duplicates,
                "aimBefore", run.aimBefore, "aimAfter", run.aimAfter,
                "aimDeltaCovered", run.aimDeltaCovered, "aimDelta", run.aimDelta,
                "firstCentreCovered", run.firstCentreCovered, "secondCentreCovered", run.secondCentreCovered,
                "firstWaveCentre", run.firstWaveCentre, "secondWaveCentre", run.secondWaveCentre,
                "waves", BlueShotgunWaveRows(run),
                "bullets", BlueShotgunCaseBulletRows(run)));
        return rows;
    }

    // The client's own ARRIVAL batches, derived from what it really received: the distinct replica ids
    // are grouped by the frame each was first seen. Nothing here is copied from the authority.
    //
    // A batch is NOT a fire batch of the original, and its size is not a wave size. Both runs of this
    // ticket measured why (build issue52-motion-20261018T1535, issue52-perf-20261018T1535):
    //   * the next sample's first wave fires on the same host frame as the previous sample's second
    //     wave, or one frame later (A waves: 4827 then 4828 in Motion; 5050/5051 and 5132/5132 in
    //     Performance), so at a sample boundary there is no gap for any threshold to cut;
    //   * the client's frame counter does not advance at the host's tick rate: the host's 40-tick gap
    //     between its frames 5051 and 5091 reached the client 14 frames apart (3007 -> 3021), which is
    //     below any threshold that can still cut the 37-39 frame intra-sample gap.
    // Both effects merge neighbouring samples' fire batches into one arrival batch (the measured
    // batches were 5 / 9 / 9 in Motion, with an 18 in Performance). That is a legal arrival, never a
    // product defect, so the wave geometry is judged in the wrapper on the authority's own fire
    // batches (etg-test-lab/offline/Gameplay/BlueShotgunWaveGeometry.ps1) and these batches are published as transport
    // evidence only, with their per-sample composition in the wrapper receipt.
    private List<Dictionary<string, object>> BlueShotgunRemoteClusters()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        // Split threshold for arrival batches only: half the original's Wait(40), so the ~40-frame gap
        // inside one sample stays split while a sample's own replicas (a frame or two apart) stay
        // together. It cannot separate two neighbouring samples, which is why it is not a wave rule.
        // The number is published with the batches it produced.
        blueShotgunClusterGapTicks = Math.Max(1, BlueShotgunWaitTicks / 2);
        if (blueShotgunRemoteRows.Count == 0) return rows;
        List<uint> ordered = new List<uint>();
        Dictionary<uint, int> firstFrames = new Dictionary<uint, int>();
        foreach (Dictionary<string, object> row in blueShotgunRemoteRows)
        {
            uint id = (uint)row["id"];
            ordered.Add(id);
            firstFrames[id] = (int)row["firstFrame"];
        }
        ordered.Sort(delegate(uint a, uint b) { return firstFrames[a] - firstFrames[b]; });
        List<uint> cluster = new List<uint>();
        int lastFrame = int.MinValue;
        foreach (uint id in ordered)
        {
            int frame = firstFrames[id];
            if (cluster.Count > 0 && frame - lastFrame > blueShotgunClusterGapTicks)
            {
                rows.Add(ChancebulonObject("size", cluster.Count,
                    "firstFrame", firstFrames[cluster[0]], "lastFrame", lastFrame,
                    "ids", new List<uint>(cluster)));
                cluster.Clear();
            }
            cluster.Add(id);
            lastFrame = frame;
        }
        if (cluster.Count > 0)
            rows.Add(ChancebulonObject("size", cluster.Count,
                "firstFrame", firstFrames[cluster[0]], "lastFrame", lastFrame,
                "ids", new List<uint>(cluster)));
        return rows;
    }

    private static List<Dictionary<string, object>> BlueShotgunIdRows(List<int> ids)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (int id in ids) rows.Add(ChancebulonObject("worldId", id));
        return rows;
    }

    private int BlueShotgunCaptureLandings()
    {
        int landed = 0;
        foreach (Dictionary<string, object> row in blueShotgunInFireCaptures)
            if ((bool)row["landed"]) landed++;
        return landed;
    }

    private void WriteBlueShotgunEvidence()
    {
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "blue-shotgun-frames.tsv")))
        {
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick");
            foreach (ProjectileCaseFrame frame in projectileCaseFrames ?? new List<ProjectileCaseFrame>())
            {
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
        times.Sort();
        // Computed before the dictionary is built, because the clustering decides the gap it is
        // published beside; reading the field first would publish the initial zero on the first write.
        List<Dictionary<string, object>> remoteClusters = BlueShotgunRemoteClusters();
        Dictionary<string, object> groups = new Dictionary<string, object>();
        foreach (string group in blueShotgunGroupOrder) groups.Add(group, BlueShotgunGroupRow(group));
        Dictionary<string, object> evidence = ChancebulonObject("schema", 1, "issue", 52,
            "instanceId", projectileInstanceId,
            "projectileId", "PATTERN-ENEMY-BLUE-SHOTGUN",
            "role", role, "validated", blueShotgunValidated, "passed", blueShotgunPassed,
            "harnessFailed", blueShotgunHarnessFailed, "harnessReason", blueShotgunHarnessReason,
            "status", blueShotgunHarnessFailed ? "FAIL_HARNESS"
                : blueShotgunPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "selector", typeof(BulletShotgunManBlueBasicAttack1).FullName,
            "measurement", blueShotgunMotion ? "Motion" : "Performance",
            "sampleSelector", BlueShotgunAim, "selectedSamples", BlueShotgunSelectedCases(),
            "actorEntry", blueShotgunMatchedEntry, "bankMatches", blueShotgunBankMatches,
            "bankScanned", blueShotgunBankScanned, "bankSkippedNoHealthHaver", blueShotgunBankNoHealth,
            "bankScan", blueShotgunBankScan,
            "casesRun", blueShotgunCasesRun, "cases", BlueShotgunCaseRows(),
            "hostIds", BlueShotgunIdRows(blueShotgunHostIds),
            "remoteProjectiles", blueShotgunRemoteRows,
            "remoteReceived", blueShotgunRemoteReceived,
            "remoteSampled", blueShotgunRemoteSampled,
            "remoteOnScreenSamples", blueShotgunRemoteOnScreen,
            "remoteMissingProjectileSamples", blueShotgunRemoteMissingProjectile,
            "remoteMissingSpriteSamples", blueShotgunRemoteMissingSprite,
            "remoteRendererDisabledSamples", blueShotgunRemoteRendererDisabled,
            "remoteRowsDropped", blueShotgunRemoteRowsDropped,
            "remoteIdCapDropped", blueShotgunRemoteIdCapDroppedIds.Count,
            "remoteIdLimit", BlueShotgunRemoteMaximumIds,
            "remoteSampleLimit", BlueShotgunRemoteMaximumSamples,
            "remoteClusterGapTicks", blueShotgunClusterGapTicks,
            "remoteClusters", remoteClusters,
            "windowFrames", blueShotgunWindowFrames,
            "windowBulletFrames", blueShotgunWindowBulletFrames,
            "windowPeakBullets", blueShotgunWindowPeakBullets,
            "windowCovered", blueShotgunWindowCovered,
            "roomCameraCertificateRead", blueShotgunSawRoomCameraCertificate,
            "cameraFixtureFrames", blueShotgunCameraFixtureFrames,
            "cameraNativeFrames", blueShotgunCameraNativeFrames,
            "nonFiniteMeasurements", blueShotgunNonFiniteMeasurements,
            "inFireCaptures", blueShotgunInFireCaptures,
            "inFireCaptureLandings", BlueShotgunCaptureLandings(),
            "unbound", blueShotgunUnbound, "duplicates", blueShotgunDuplicates,
            "checks", blueShotgunChecks,
            "conclusions", groups,
            "unobserved", blueShotgunUnobserved.Count > 0, "unobservedCount", blueShotgunUnobserved.Count,
            "unobservedItems", blueShotgunUnobserved,
            "uncovered", blueShotgunUncovered, "uncoveredCount", blueShotgunUncoveredItems.Count,
            "uncoveredItems", blueShotgunUncoveredItems,
            "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", blueShotgunObservedSeconds, "frames", times.Count,
            "p50Ms", ProjectileCasePercentile(times, .5f), "p95Ms", ProjectileCasePercentile(times, .95f),
            "p99Ms", ProjectileCasePercentile(times, .99f),
            "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100, "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "aimTargetOverridesCleared", blueShotgunOverrideTargetSeen,
            "aimTargetOverrideFirstX", blueShotgunOverrideTargetX,
            "aimTargetOverrideFirstY", blueShotgunOverrideTargetY,
            "aimTargetPlayerRetargets", blueShotgunPlayerRetargeted,
            "fixtureHealth", InstanceFixtureHealth, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "boundary", "Three independently judged samples of the ORIGINAL BulletShotgunManBlueBasicAttack1 "
                + "script, each one complete script run on the real actor's own AIBulletBank: the probe never "
                + "constructs a Bullet and never calls Fire itself. The actor is discovered from the live "
                + "EnemyDatabase by the ORIGINAL script class its own configured attack behaviours resolve "
                + "(-- not by the bank key \"default\", which every bank carries and which the original's "
                + "missing bank key falls back to). Wave membership is read from the root script's own tick "
                + "clock, so the exact 40-tick Wait is asserted rather than assumed. The aim is a read-only "
                + "mirror of the original's own expression, (Bank.PlayerPosition() - root.Position).ToAngle(), "
                + "evaluated on the live objects at the instant the original evaluates it, and the measured "
                + "aim change across the window is published beside the branch it selects: at most 30 degrees "
                + "keeps the original centre, wider than 30 takes the new aim, and a stunned actor fires no "
                + "second wave at all. The staged movement is itself measured: both points are laid out as "
                + "the hitbox centre the original's own PlayerPosition() reads, the live readings at the two "
                + "fire instants are published with their angle and distance, the warp is read back, and the "
                + "second wave's centre is only compared once the player really stood on the laid-out point "
                + "inside the 40-tick window with the staged local player as the aim source. A movement that "
                + "did not happen FAILS the sample instead of leaving a stale aim compared with itself. The "
                + "small sample additionally requires its measured change to be "
                + "non-zero, so the assertion has teeth. rendererEnabled is Unity's Renderer.enabled flag and "
                + "is never presented as evidence a bullet reached the screen; onScreenSamples is the "
                + "separate viewport evidence. Per-tick rows exist on the Motion axis only and their bound is "
                + "published. The in-fire PNGs are the human-checkable artifact and their rows carry the "
                + "request frame. NOT claimed here: that the run is smooth or that #52 is passed.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed)
            throw new InvalidDataException("Blue shotgun evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
            fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }
}
