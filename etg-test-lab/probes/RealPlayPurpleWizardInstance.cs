// #53/#54/#55/#56: the original WizardPurpleHomingShots1 four-role volley.
// Contract: docs/current/purple-wizard-driver-contract-20261017.md
//
// What this driver is allowed to do, and what it is not:
//   * the bullets are produced by the real WizardPurpleHomingShots1 script running on a real
//     AIBulletBank; the probe never constructs a KnightBullet/MageBullet/BardBullet/RogueBullet and
//     never calls Fire itself.
//   * the root script randomizes its role order and only fires three of the four roles per
//     invocation. Each ticket has to select its own role, so the probe retries with a fresh
//     UnityEngine.Random seed until the requested role appears in a complete, unmodified three-shot
//     volley. It never removes, reorders or re-weights the other roles.
//   * a role that never appears within 32 seeds is FAIL_HARNESS, never a product result.
//   * the bank is discovered from the live EnemyDatabase by bank key (knight/mage/bard/rogue),
//     never by a guessed GUID: WizardPurpleHomingShots1 has no referencers in decompiled/.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Brave.BulletScript;
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string PurpleWizardBranchArgument = "-etgm-purple-branch";
    private const string PurpleWizardKnightInstanceId = "purple-wizard-knight";
    private const string PurpleWizardMageInstanceId = "purple-wizard-mage-emitter";
    private const string PurpleWizardBardInstanceId = "purple-wizard-bard-bounce";
    private const string PurpleWizardRogueInstanceId = "purple-wizard-rogue-teleport";
    private const int PurpleWizardMaxSeeds = 32;
    private const int PurpleWizardVolleyLength = 3;
    // The clip the original's MageBullet plays 12 ticks before each mage_fireball (decompiled
    // WizardPurpleHomingShots1.cs MageBullet.Top: at cooldown == 12).
    private const string PurpleWizardFireClip = "enemy_projectile_mage_fire";
    // One round budget in real seconds: the root fires its three roles at script ticks 43/116/189
    // and each bullet then lives up to 360 more ticks, so a whole volley fits well inside this.
    private const float PurpleWizardRoundSeconds = 14f;
    // The stress axis starts a fresh complete volley every half second instead of waiting for the
    // previous one to end. Several rogues are therefore alive at once, and their own 60-tick enable
    // and teleport moments are staggered by this offset: that is the ticket's 错峰重叠, not a
    // sequence of one volley after another.
    private const float PurpleWizardStaggerSeconds = .5f;
    // A launch is only started this long before the window closes, so the whole original flight
    // (three fires at script ticks 43/116/189 plus the longest bullet life of 60+300 ticks) stays
    // inside the advertised window at the fixture's 60-frame target. The bounded settle wait after
    // the window only collects native endings; it never extends the measured span.
    private const float PurpleWizardVolleySpanSeconds = 12f;
    // #56, read off the original's own RogueBullet.Top (decompiled/WizardPurpleHomingShots1.cs):
    // `int lifetime = 300;` at :212, the loop starting on the tick the 60-tick Wait releases (:208,
    // i.e. bullet tick 61), and `lifetime = i + 80` when the clamp re-arms after a teleport
    // (:220-227). They are mirrors of the original's constants, published in the evidence and used
    // only to judge the measured remaining lifetime; they never drive the bullet.
    private const int PurpleWizardRogueBudget = 300;
    private const int PurpleWizardRogueClampTicks = 80;
    private const int PurpleWizardRogueLoopStartTick = 61;

    private bool PurpleWizardMode
    {
        get
        {
            return projectileInstanceId == PurpleWizardKnightInstanceId
                || projectileInstanceId == PurpleWizardMageInstanceId
                || projectileInstanceId == PurpleWizardBardInstanceId
                || projectileInstanceId == PurpleWizardRogueInstanceId;
        }
    }

    // The requested role, spelled exactly as the bank key the original script uses.
    private string PurpleWizardBranch
    {
        get
        {
            string value = Arg(PurpleWizardBranchArgument);
            if (value == "knight" || value == "mage" || value == "bard" || value == "rogue") return value;
            if (projectileInstanceId == PurpleWizardKnightInstanceId) return "knight";
            if (projectileInstanceId == PurpleWizardMageInstanceId) return "mage";
            if (projectileInstanceId == PurpleWizardBardInstanceId) return "bard";
            if (projectileInstanceId == PurpleWizardRogueInstanceId) return "rogue";
            return null;
        }
    }

    // The role name as it should appear in this run's own published evidence. Two conclusion strings
    // used to hardcode "knight" while firing on every role's run, so a mage or bard run published a
    // different role's name in its own peersSync/screenVisible text. The verdict logic was already
    // branch-parameterised, so this only ever mislabelled evidence -- but a per-instance ticket
    // cannot be settled by evidence labelled with another instance.
    private string PurpleWizardRoleName
    {
        get { return PurpleWizardBranch ?? "requested-role"; }
    }

    // Whether THIS ticket makes "the volley really landed on a player" one of its acceptance points.
    // Only #54 does. The per-ticket requirement is stated once, here, instead of being applied to every
    // branch: the original rogue bullet routinely expires in the air without hitting anyone (native #56
    // run: one teleport, ended DieInAir, zero hits on both peers), so a shared "must hit" rule would
    // fail a perfectly correct rogue flight. Tickets that do not ask for a hit are not weakened -- they
    // simply never asked, and everything they do ask for is still asserted unconditionally.
    private bool PurpleWizardHitIsTicketRequirement
    {
        get { return PurpleWizardBranch == "mage"; }
    }

    private sealed class PurpleWizardShot
    {
        public Bullet bullet;
        public Projectile projectile;
        public string branch;
        public int ordinal, spawnTick = -1, endTick = -1, sampledTicks, samples;
        public uint worldId;
        public string bankKey, prefab, sprite, material, components, termination;
        // The live tk2d sprite id: the identity the product replicates for a projectile
        // (src/EtgMultiplayerProjectiles.cs pushes state.spriteId onto the replica's sprite).
        public int spriteId;
        public float direction, speed, damage, width, height;
        // rendererEnabled is exactly Unity's Renderer.enabled: it says the renderer component is
        // switched on. It is evidence about a component flag, never evidence that the bullet
        // appeared on screen, and nothing in this driver treats it as visibility any more.
        public bool rendererEnabled, hitsPlayer, hitsTiles;
        // Real on-screen evidence, sampled once per Unity frame from the live main camera while
        // this shot was alive: WorldToViewportPoint puts the bullet's own position inside the
        // viewport rectangle. cameraSampled says the geometry below is a real reading, so a shot
        // can never be judged against a view that was never observed.
        public int onScreenSamples, screenSamples, firstOnScreenTick = -1, lastOnScreenTick = -1;
        public bool cameraSampled, cameraAvailable;
        public float cameraOrthographicSize, cameraAspect;
        public Vector3 cameraPosition;
        public Vector2 origin;
        public List<PurpleWizardSample> motion = new List<PurpleWizardSample>();
        // mage: the original's own mage_fireball children, each with its pixel offset.
        public readonly List<PurpleWizardChild> children = new List<PurpleWizardChild>();
        public int bounces, firstBounceTick = -1, lastBounceTick = -1;
        public bool hasBounceModifier;
        public int teleports, lastTeleportTick = -1;
        // Every real OnTeleport, stamped on the wall clock. The bullet's own tick is identical for
        // identical flights, so only the wall clock can show that the overlapping rogues really
        // teleported at staggered moments instead of together.
        public readonly List<float> teleportTimes = new List<float>();
        public bool teleportEnabledAtSpawn = true;
        // Vanish() reaches BulletManager.DestroyBullet -> Projectile.DieInAir ->
        // HandleBulletDestruction, so a script Vanish and a plain air expiry both report DieInAir and
        // the script_vanish marker cannot tell them apart. The native DestroyType is recorded separately
        // and is the only thing that separates an air death from a collision.
        public string nativeTermination;
        // mage: the original calls Play("enemy_projectile_mage_fire") on the tick its own cooldown
        // counter reads 12, which is 12 ticks before it fires each child. The clip name and the tick
        // are read from the live tk2dSpriteAnimator on the real projectile, so this is the animation
        // that really played, never a name copied out of the decompiled source.
        public int fireAnimationTick = -1, fireAnimationCount;
        public string fireAnimationClip;
        // Every fire-clip Play the original made, in order, so each child can be paired with the
        // animation that preceded it by exactly ShotCooldown - 12 ticks.
        public readonly List<int> fireAnimationTicks = new List<int>();
        // #56: the live TeleportProjModifier and the values its own prefab serialized. The fixture
        // sets none of them: they are read off the component the original prefab really
        // instantiated, so the hidden window below is compared against the constraint the game
        // carries instead of against a number this driver invented
        // (decompiled/TeleportProjModifier.cs:20-41).
        public TeleportProjModifier teleport;
        // #56 F1 (FI-003 shape): the prefab values below are captured from the live component at
        // spawn, while the projectile (and the component with it) is still alive. The validators run
        // long after the rogue bullet has ended, and Unity's destroyed-object fake-null turns any
        // later read of shot.teleport into a "not read" false negative. teleportConfigCaptured
        // therefore records the spawn-time capture itself; validation must never gate on the live
        // component reference.
        public bool teleportConfigCaptured;
        public float teleportPauseConfigured = -1f;
        public int teleportBudgetConfigured;
        public float teleportCooldownConfigured, teleportMinAngleConfigured, teleportDistanceConfigured;
        public string teleportTriggerConfigured, teleportTypeConfigured, teleportVfxPool;
        public bool teleportVfxHasEffects;
        // #56: every real OnTeleport, by bullet tick and by Unity frame. OnTeleport is raised at the
        // end of DoTeleport (decompiled/TeleportProjModifier.cs:207-210), i.e. on the frame the pause
        // resumed, so the frame is what binds a measured window to the teleport it belongs to.
        public readonly List<int> teleportTicks = new List<int>();
        public readonly List<int> teleportFrames = new List<int>();
        // #56: the invisible/no-collision window(s) really measured on this bullet, plus the per-frame
        // state machine that produces them. The flags are the components TeleportProjModifier itself
        // switches (decompiled/TeleportProjModifier.cs:159-182); a frame only belongs to the window
        // when all four of them read off at the same sampled frame.
        public readonly List<PurpleWizardHiddenWindow> hiddenWindows = new List<PurpleWizardHiddenWindow>();
        public bool hiddenSampled, hiddenInside, hiddenRendererNull, hiddenOpenAtEnd;
        public int hiddenStartFrame = -1, hiddenStartTick = -1, hiddenFramesSeen, hiddenPartialFrames;
        public float hiddenStartTime, hiddenStartDelta;
        public bool hiddenStartRendererOff, hiddenStartSpriteOff, hiddenStartProjectileOff,
            hiddenStartRigidbodyOff, hiddenStartScriptOff;
        // #56: every VFXPool.SpawnAtPosition the original made with this projectile as its parent and
        // this bullet's own teleportVfx pool as its pool, in call order.
        public readonly List<PurpleWizardVfxSpawn> vfxSpawns = new List<PurpleWizardVfxSpawn>();
        public int vfxSpawnOverflow;
        // #56: the remaining-lifetime witness either side of the last teleport, filled by the
        // validator from the real termination and the original's own loop budget.
        public int lifetimeTickBefore = -1, lifetimeTickAfter = -1;
        public int lifetimeBudgetBefore = -1, lifetimeBudgetAfter = -1;
        public int lifetimeRemainingBefore = -1, lifetimeRemainingAfter = -1;
    }

    // One real hit: the product's own damage landing on a player, not the collision *config* flag
    // (shot.damage/hitsPlayer only say the projectile was set up to be able to hit). The evidence is
    // Projectile.HandleDamage entered with a non-null PlayerController, which is where the original
    // forwards to player.OnHitByProjectile. It is keyed by the projectile's replicated world id
    // rather than by a shot record, because role B keeps no shot records at all: it only ever sees
    // replicas, so an id is the one thing both peers can honestly attribute a hit to.
    private sealed class PurpleWizardHit
    {
        public uint worldId;
        // branch is the projectile's story branch (knight/mage/bard/rogue), never the peer's A/B label.
        public string branch;
        // peer is the A/B role of the machine that observed it, kept beside branch so the two are
        // never confused again.
        public string peer;
        // damage is what the game ACTUALLY applied to the player's health; configuredDamage is what
        // the projectile carried, published so an invulnerability frame or a damage cap is visible
        // rather than silently counted as a hit.
        public float damage, requestedDamage, configuredDamage;
        public int tick;
        public int round;
        public int count;
    }

    // A projectile that reached Projectile.HandleDamage with a real player, waiting to see whether the
    // original actually got as far as applying damage. An entry that never resolves stays pending.
    private sealed class PurpleWizardPendingHit
    {
        public Projectile projectile;
        public HealthHaver healthHaver;
        // The player's health right before the original ran, so the hit is the real decrement.
        public float healthBefore;
        public PlayerController player;
    }

    private sealed class PurpleWizardSample
    {
        public int tick;
        public float x, y, direction, speed;
        // signed angle between the observed direction and the original's own offset aim direction
        public float offsetError, aimError, playerDistance;
        // Distance to the exact target the original's own OffsetAimDirection/AIBulletBank.PlayerPosition
        // resolves, i.e. the same point the offsetError is built against. The near/far classification
        // below uses this one, so the threshold and the measurement can never disagree by construction.
        // PurbleWizardPlayerDistance (the fixture's own player rigidbody) is kept only as a published
        // cross-check and never classifies a sample.
        public float targetDistance;
        // bard: the per-tick turn cap the original script would have used at this tick
        public int turnSpeedObserved, noTurnTimerRemaining;
        public bool teleportEnabled;
        public bool lostTarget;
    }

    private sealed class PurpleWizardChild
    {
        public int tick, ordinal;
        public float pixelOffsetX, pixelOffsetY, worldOffsetX, worldOffsetY, direction, speed, damage;
        public string prefab, sprite;
        public int spriteId;
        public uint worldId;
        // rendererEnabled is the component flag only; onScreenSamples is the real viewport evidence.
        public bool rendererEnabled, hitsPlayer;
        public Projectile projectile;
        public int onScreenSamples, screenSamples, firstOnScreenTick = -1, lastOnScreenTick = -1;
    }

    // #56: one measured hidden window. Every field is a reading taken on a sampled Unity frame: the
    // frame the bullet was first seen with its renderer, its Projectile, its SpeculativeRigidbody and
    // its BulletScriptBehavior all switched off, and the frame on which they were all back on. The
    // length is published both in frames and in the game-clock seconds WaitForSeconds really waited,
    // because teleportPauseTime is expressed in the latter.
    private sealed class PurpleWizardHiddenWindow
    {
        public int startFrame, endFrame, frames, startTick, endTick;
        public float startTime, endTime, seconds, frameDelta;
        public bool rendererOff, spriteOff, projectileOff, rigidbodyOff, bulletScriptOff;
        public bool restored;
    }

    // #56: one real VFXPool.SpawnAtPosition call the original made at a teleport, with the effect
    // objects it really created during that call. The pool is matched by reference against the live
    // modifier's own teleportVfx, so no other pool's effect can ever be counted here.
    private sealed class PurpleWizardVfxSpawn
    {
        public int frame, tick, created, nullObjects;
        public float x, y;
        // #56 F2 (FI-003 shape): the bullet's own body position at this very call, plus the script
        // position and tick that call happened to carry, so the two can never be confused again.
        // Bullet.FrameUpdate runs one DoTick per elapsed 1/60 s in a single frame while the visible
        // rigidbody/transform arrives later (decompiled/Brave.BulletScript/Bullet.cs:243-251,
        // decompiled/BulletScriptBehavior.cs:43-50), so on a long Performance frame the per-tick
        // motion sample at the same tick number is a different moment than the VFX call.
        public float bodyX, bodyY, scriptX, scriptY;
        public string pool;
        public readonly List<string> objects = new List<string>();
    }

    private sealed class PurpleWizardRun
    {
        public int seed, round;
        public string firedBranches;
        public bool targetPresent;
        // A non-blocking stress round is finalised exactly once, when its complete three-role
        // volley has really fired, so the scheduler can count it without counting it twice.
        public bool finalized;
        // Counted once as a kept requested-role round, even if a late third role only settles after
        // the measured window has closed.
        public bool accepted;
        public List<PurpleWizardShot> shots = new List<PurpleWizardShot>();
    }

    private readonly Dictionary<Bullet, PurpleWizardShot> purpleWizardShots = new Dictionary<Bullet, PurpleWizardShot>();
    private readonly Dictionary<Transform, PurpleWizardRun> purpleWizardSources = new Dictionary<Transform, PurpleWizardRun>();
    private readonly List<PurpleWizardRun> purpleWizardRuns = new List<PurpleWizardRun>();
    private readonly List<GameObject> purpleWizardSourceObjects = new List<GameObject>();
    private readonly List<Dictionary<string, object>> purpleWizardChecks = new List<Dictionary<string, object>>();
    private readonly List<string> purpleWizardBankScan = new List<string>();
    private BulletScriptSource purpleWizardInitializing;
    private PurpleWizardRun purpleWizardPendingRun;
    private Bullet purpleWizardFiringParent;
    private AIActor purpleWizardActor;
    private AIActor purpleWizardPrefabToSpawn;
    private AIBulletBank purpleWizardBank;
    private string purpleWizardMatchedEntry, purpleWizardHarnessReason;
    private int purpleWizardBankMatches, purpleWizardBankScanned, purpleWizardBankNoHealth;
    private bool purpleWizardRunning, purpleWizardMotion, purpleWizardValidated, purpleWizardPassed, purpleWizardHarnessFailed;
    // An uncovered boundary is not a failure and not a pass: the scenario that would have exercised the
    // assertion never happened in this arena, so the assertion is reported as unobserved instead of
    // being silently skipped or answered by a weaker substitute.
    private bool purpleWizardUncovered;
    private readonly List<string> purpleWizardUncoveredItems = new List<string>();
    // The group each uncovered condition belongs to, so the group row that demanded it cannot read
    // as true while the flat verdict says the run reached no answer.
    private readonly List<string> purpleWizardUncoveredGroups = new List<string>();
    private int purpleWizardUnbound, purpleWizardDuplicates, purpleWizardSeedsTried;
    private float purpleWizardStarted, purpleWizardObservedSeconds;
    // The overlapping stress axis. The peak is measured per frame from this peer's own shot
    // records; the teleport events and their spread are measured from the real OnTeleport stamps.
    private int purpleWizardRequestedGroups, purpleWizardStressLaunched, purpleWizardStressKept;
    private int purpleWizardStressPeakLiveRogue;
    private int purpleWizardStressTeleportEvents;
    private float purpleWizardStressTeleportSpreadSeconds;
    private List<float> purpleWizardStressTeleportTimes = new List<float>();

    // C5: the honest, separately-answered conclusion groups. Each group carries its own named checks
    // and its own verdict, so a claim about the object's existence is never answered by the picture,
    // and a claim about the picture is never answered by the object's existence. A required
    // observation that was simply not obtained is published in unobservedItems with the group it
    // belongs to, and makes the top-level verdict false instead of quietly passing.
    private readonly Dictionary<string, List<Dictionary<string, object>>> purpleWizardGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<string> purpleWizardUnobserved = new List<string>();
    private readonly List<string> purpleWizardGroupOrder =
        new List<string>(new string[] { "objectExists", "screenVisible", "peersSync", "performance" });
    // C3: the client's per-id trajectory of the replicas it really received, plus the authority's own
    // published id list so the wrapper's join needs no interpretation.
    private readonly List<Dictionary<string, object>> purpleWizardRemoteRows = new List<Dictionary<string, object>>();
    private readonly List<uint> purpleWizardHostIds = new List<uint>();
    private int purpleWizardRemoteReceived, purpleWizardRemoteMissingProjectile, purpleWizardRemoteMissingSprite;
    private int purpleWizardRemoteRendererDisabled, purpleWizardRemoteOnScreen, purpleWizardRemoteSampled;
    private int purpleWizardRemoteRowsDropped;
    private int purpleWizardRemoteIdCapDropped;
    private int purpleWizardRemoteSampleRowsDropped;
    private readonly List<uint> purpleWizardRemoteIdCapDroppedIds = new List<uint>();
    // #56 P4 (HelicopterLightning precedent, #70): the received-id set is bounded, but the bound has
    // to sit above this case's true worst case or a busy overlap window truncates the client's id list
    // and manufactures a "never received host id" gap. 64 was below the real P4 peak (a 20 s eight-way
    // overlap run reaches world id 118), so the P4 rerun lost ids 112/118 and the wrapper read the
    // truncation as a product defect. 256 covers the observed peak with margin; anything refused
    // beyond it is remembered BY ID and published as an uncovered truncation, never silently dropped.
    private const int PurpleWizardRemoteMaximumIds = 256;
    private const int PurpleWizardRemoteMaximumIdDrops = 512;
    private const int PurpleWizardRemoteMaximumSamples = 2400;
    // C6: a non-finite measurement is unusable, so it is counted and published instead of being
    // silently coerced into a failed product comparison.
    private int purpleWizardNonFiniteMeasurements;
    // C4: how much of the measured window really had bullets in the world.
    private int purpleWizardWindowFrames, purpleWizardWindowBulletFrames, purpleWizardWindowPeakBullets;
    private bool purpleWizardVolleyCoveredWindow;
    // C8: the in-fire screenshots. The PNG is the human-checkable artifact; the numeric viewport
    // evidence above is the machine-checkable one, and this list never claims to be the other.
    private readonly List<Dictionary<string, object>> purpleWizardInFireCaptures = new List<Dictionary<string, object>>();
    private float purpleWizardNextCaptureAt;
    private const int PurpleWizardInFireCaptureLimit = 3;
    private const float PurpleWizardInFireCaptureSpacing = 12f;
    // C2: whether the whole-room camera fixture really owned the camera while the volley ran, read
    // from the fixture's own ownership state rather than assumed from the launch argument.
    private bool purpleWizardSawRoomCameraCertificate;
    private int purpleWizardCameraFixtureFrames, purpleWizardCameraNativeFrames;
    private bool purpleWizardCaptureRequested;
    private int purpleWizardCaptureFailed;
    // A real player hit that matches no recorded shot of this volley. Counted and published rather
    // than dropped, so an unattributed hit can never be mistaken for a verified one.
    private int purpleWizardHitUnbound;
    private readonly List<PurpleWizardHit> purpleWizardHits = new List<PurpleWizardHit>();
    // Projectiles that entered HandleDamage with a real player and have not yet been matched to an
    // actual ApplyDamage on that player's health.
    private readonly List<PurpleWizardPendingHit> purpleWizardPendingHits = new List<PurpleWizardPendingHit>();
    // Pending entries that were latched but never resolved into an applied damage.
    private int purpleWizardHitNotApplied;
    // A reentrant ApplyDamage (the original runs callbacks inside its own subtraction) is not this
    // projectile's application, and an ApplyDamage with no latch at all is not ours either.
    private int purpleWizardApplyDepth;
    private int purpleWizardHitReentrantCalls;
    private int purpleWizardHitUnlatched;
    // The live animator of each mage bullet, so the script's own Play call can be attributed to the
    // shot that owns it. Emptied with the shots, and checked before every use in the prefix.
    private readonly Dictionary<tk2dSpriteAnimator, PurpleWizardShot> purpleWizardMageAnimators =
        new Dictionary<tk2dSpriteAnimator, PurpleWizardShot>();

    // #56: the rogue projectile transforms, so a VFXPool.SpawnAtPosition made *by* the bullet can be
    // attributed to the shot that owns it (the original passes base.transform as the parent).
    private readonly Dictionary<Transform, PurpleWizardShot> purpleWizardVfxParents =
        new Dictionary<Transform, PurpleWizardShot>();
    // The spawn call currently inside VFXPool.SpawnAtPosition. It is only ever non-null for the
    // duration of one synchronous call, so SpawnManager.SpawnVFX early-outs for every other effect
    // the game spawns while the probe is running.
    private static PurpleWizardVfxSpawn purpleWizardVfxCapture;
    private static PurpleWizardShot purpleWizardVfxCaptureShot;

    private static readonly FieldInfo PurpleWizardHorizontalOffset =
        AccessTools.Field(typeof(WizardPurpleHomingShots1.StoryBullet), "horizontalOffset");
    private static readonly FieldInfo PurpleWizardNoTurnTimer =
        AccessTools.Field(typeof(WizardPurpleHomingShots1.BardBullet), "m_noTurnTimer");

    private void InstallPurpleWizardDiagnostics(Harmony observation)
    {
        if (!PurpleWizardMode) return;
        purpleWizardMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        // Bind each BulletScriptSource to the round it belongs to. BulletScriptSource.Initialize
        // assigns RootTransform before it calls Bullet.Initialize, so this read-only prefix sees the
        // source transform; the script's own Top() then runs on its first tick.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Initialize"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "PurpleWizardBeforeInitialize"));
        // The mage's mage_fireball is fired from MageBullet (a Bullet, not a Script), so Fire does not
        // copy RootTransform onto it. This pair records the firing bullet so the child can be attached
        // to its real parent instead of being guessed by proximity or bank name alone.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Fire",
                new Type[] { typeof(Offset), typeof(Direction), typeof(Speed), typeof(Bullet) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "PurpleWizardBeforeFire"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "PurpleWizardAfterFire"));
        observation.Patch(AccessTools.Method(typeof(AIBulletBank), "DestroyBullet", new Type[] { typeof(Bullet), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "PurpleWizardBeforeVanish"));
        observation.Patch(AccessTools.Method(typeof(BulletScriptBehavior), "HandleBulletDestruction",
            new Type[] { typeof(Bullet.DestroyType), typeof(SpeculativeRigidbody), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "PurpleWizardBeforeTermination"));
        // Installed in both measurements: the product removes a destroyed projectile from its id map,
        // so a Performance run that only read the id at termination could find nothing and publish 0.
        // Resolving it every tick keeps the authority's read-back alive while the shot still exists.
        observation.Patch(AccessTools.Method(typeof(Bullet), "DoTick"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "PurpleWizardAfterTick"));
        // #54's 实际命中: the collision flags above only say a projectile was configured to be able
        // to hit a player. This is where the game's own damage really lands on one --
        // Projectile.HandleDamage receives the player it hit and the original forwards it to
        // player.OnHitByProjectile. A client replica reaches the same method: the product sets
        // collidesWithPlayer and baseData.damage on the replica and installs no damage interception,
        // so the native path runs on both peers and one hook covers both.
        // The latch MUST be a prefix: HandleDamage calls rigidbody.healthHaver.ApplyDamage at
        // decompiled/Projectile.cs:2429 and only returns afterwards, so a postfix would create the
        // latch after the very application it is meant to catch and no genuine hit could ever match.
        observation.Patch(AccessTools.Method(typeof(Projectile), "HandleDamage"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "PurpleWizardBeforeHandleDamage"));
        // The damage boundary itself. HandleDamage can return before applying anything (reflection,
        // a corpse, the player-delay flag, an invulnerability frame), so a hit is only counted once
        // the player's own HealthHaver takes the call the original makes at Projectile.cs:2429.
        observation.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "PurpleWizardAfterApplyDamage"));
        // #54's fire动画: the original calls spriteAnimator.Play("enemy_projectile_mage_fire") itself.
        // Observing that very call is exact evidence of the animation the script started -- unlike
        // watching CurrentClip for a change, which would MISS the second and third animations whenever
        // the clip were still playing when the script re-issued it, and so could fail a correct run.
        observation.Patch(AccessTools.Method(typeof(tk2dSpriteAnimator), "Play", new Type[] { typeof(string) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "PurpleWizardBeforeAnimatorPlay"));
        // #56's teleport VFX. DoTeleport spawns teleportVfx.SpawnAtPosition once before the hidden
        // window and once at the destination (decompiled/TeleportProjModifier.cs:155-158 and
        // :186-189). The call is attributed by the live modifier's own teleportVfx *object* and by
        // the projectile transform the original passes as the parent, never by a pool name, and the
        // objects the pool really created are taken from SpawnManager.SpawnVFX, which is the default
        // spawn method VFXComplex.InternalSpawnAtLocation uses (decompiled/VFXComplex.cs:194-216).
        // That call site invokes the FOUR-argument overload through the VFXComplex.SpawnMethod
        // delegate (decompiled/VFXComplex.cs:8,194-216), and the four-argument overload does not route
        // through the three-argument one (decompiled/SpawnManager.cs:247-271); patching the
        // three-argument overload -- the shape the Blobulord driver uses for a different call site --
        // would therefore never see a teleport effect.
        observation.Patch(AccessTools.Method(typeof(VFXPool), "SpawnAtPosition",
                new Type[] { typeof(Vector3), typeof(float), typeof(Transform), typeof(Vector2?),
                    typeof(Vector2?), typeof(float?), typeof(bool), typeof(VFXComplex.SpawnMethod),
                    typeof(tk2dBaseSprite), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "PurpleWizardBeforeTeleportVfx"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "PurpleWizardAfterTeleportVfx"));
        observation.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) }),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "PurpleWizardAfterVfxObject"));
    }

    // The bullet's own teleport VFX, attributed by pool reference and parent transform. The call is
    // recorded in the prefix, so its frame and tick are the ones the original made it on, and the
    // created objects are collected by PurpleWizardAfterVfxObject while this call is in flight.
    public static void PurpleWizardBeforeTeleportVfx(VFXPool __instance, Vector3 position, Transform parent)
    {
        RealPlayProbe p = instance;
        purpleWizardVfxCapture = null;
        purpleWizardVfxCaptureShot = null;
        if (p == null || !p.purpleWizardRunning || __instance == null || parent == null) return;
        PurpleWizardShot shot;
        if (!p.purpleWizardVfxParents.TryGetValue(parent, out shot)) return;
        // Reference identity, not a name: only this bullet's own teleportVfx pool is the one DoTeleport
        // spawns, so an attached hit-effect pool on the same projectile can never be counted here.
        if (shot.teleport == null || !object.ReferenceEquals(__instance, shot.teleport.teleportVfx)) return;
        if (shot.projectile == null || shot.endTick >= 0) return;
        PurpleWizardVfxSpawn spawn = new PurpleWizardVfxSpawn {
            frame = Time.frameCount,
            tick = shot.bullet == null ? -1 : shot.bullet.Tick,
            x = position.x,
            y = position.y,
            // Same authoritative moment as position: the parent transform the original passes is
            // this projectile's own transform, so its body position is what the bullet really was
            // at when the pool was told to spawn.
            bodyX = parent.position.x,
            bodyY = parent.position.y,
            scriptX = shot.bullet == null ? float.NaN : shot.bullet.Position.x,
            scriptY = shot.bullet == null ? float.NaN : shot.bullet.Position.y,
            pool = shot.teleportVfxPool
        };
        if (shot.vfxSpawns.Count < 32) shot.vfxSpawns.Add(spawn); else shot.vfxSpawnOverflow++;
        purpleWizardVfxCapture = spawn;
        purpleWizardVfxCaptureShot = shot;
    }

    public static void PurpleWizardAfterTeleportVfx()
    {
        purpleWizardVfxCapture = null;
        purpleWizardVfxCaptureShot = null;
    }

    // Every effect object the pool's own spawn method really created during the teleport call. A null
    // result is counted instead of dropped: a spawn that produced nothing is exactly the failure the
    // ticket asks to see, and it must not be invisible to the check.
    public static void PurpleWizardAfterVfxObject(GameObject __result)
    {
        PurpleWizardVfxSpawn spawn = purpleWizardVfxCapture;
        if (spawn == null) return;
        if (__result == null) { spawn.nullObjects++; return; }
        spawn.created++;
        if (spawn.objects.Count < 8) spawn.objects.Add(__result.name);
    }

    // #56: the per-frame reading of the bullet's own visibility and collision switches. It has to be
    // per FRAME and not per bullet tick: DoTeleport switches braveBulletScript off
    // (decompiled/TeleportProjModifier.cs:165-168), BulletScriptBehavior.Update is the only caller of
    // Bullet.FrameUpdate (decompiled/BulletScriptBehavior.cs:24-30), so Bullet.DoTick -- and with it
    // this driver's per-tick sampler -- simply stops for the length of the pause and can never see the
    // window. The window is therefore measured where it really is: on the probe's own per-frame
    // LateUpdate dispatch, against the live components of this bullet.
    private static void PurpleWizardObserveHiddenFrame(PurpleWizardShot shot)
    {
        Projectile projectile = shot == null ? null : shot.projectile;
        if (projectile == null || projectile.sprite == null || projectile.sprite.renderer == null)
        {
            if (shot != null) shot.hiddenRendererNull = true;
            return;
        }
        tk2dBaseSprite sprite = projectile.sprite;
        SpeculativeRigidbody rigidbody = projectile.specRigidbody;
        BulletScriptBehavior script = projectile.braveBulletScript;
        bool rendererOn = sprite.renderer.enabled;
        bool spriteOn = sprite.enabled;
        bool projectileOn = projectile.enabled;
        bool rigidbodyOn = rigidbody == null || rigidbody.enabled;
        bool scriptOn = script == null || script.enabled;
        bool anyOff = !rendererOn || !spriteOn || !projectileOn || !rigidbodyOn || !scriptOn;
        // The window the original creates: renderer, Projectile, SpeculativeRigidbody and
        // BulletScriptBehavior all off at the same sampled frame. The tk2dSprite component itself is
        // not one of the four the modifier switches; its state is published, never assumed.
        bool hidden = !rendererOn && !projectileOn && !rigidbodyOn && !scriptOn;
        shot.hiddenSampled = true;
        if (anyOff) shot.hiddenFramesSeen++;
        if (hidden)
        {
            if (!shot.hiddenInside)
            {
                shot.hiddenInside = true;
                shot.hiddenStartFrame = Time.frameCount;
                shot.hiddenStartTick = shot.bullet == null ? -1 : shot.bullet.Tick;
                shot.hiddenStartTime = Time.time;
                shot.hiddenStartDelta = Time.deltaTime;
                shot.hiddenStartRendererOff = !rendererOn;
                shot.hiddenStartSpriteOff = !spriteOn;
                shot.hiddenStartProjectileOff = !projectileOn;
                shot.hiddenStartRigidbodyOff = rigidbody != null && !rigidbodyOn;
                shot.hiddenStartScriptOff = script != null && !scriptOn;
            }
            return;
        }
        if (anyOff) shot.hiddenPartialFrames++;
        if (!shot.hiddenInside) return;
        shot.hiddenInside = false;
        if (shot.hiddenWindows.Count >= 16) return;
        shot.hiddenWindows.Add(new PurpleWizardHiddenWindow {
            startFrame = shot.hiddenStartFrame,
            endFrame = Time.frameCount,
            frames = Time.frameCount - shot.hiddenStartFrame,
            startTick = shot.hiddenStartTick,
            endTick = shot.bullet == null ? -1 : shot.bullet.Tick,
            startTime = shot.hiddenStartTime,
            endTime = Time.time,
            seconds = Time.time - shot.hiddenStartTime,
            frameDelta = Time.deltaTime,
            rendererOff = shot.hiddenStartRendererOff,
            spriteOff = shot.hiddenStartSpriteOff,
            projectileOff = shot.hiddenStartProjectileOff,
            rigidbodyOff = shot.hiddenStartRigidbodyOff,
            bulletScriptOff = shot.hiddenStartScriptOff,
            restored = rendererOn && spriteOn && projectileOn && rigidbodyOn && scriptOn
        });
    }

    // The pool's own serialized identity: its type and the prefab names of every effect it can spawn.
    // hasEffects answers whether the pool could produce any object at all -- a None pool, or one whose
    // effects are all null, produces nothing even though SpawnAtPosition is still called.
    private static string PurpleWizardDescribeVfxPool(VFXPool pool, out bool hasEffects)
    {
        hasEffects = false;
        if (pool == null) return null;
        StringBuilder text = new StringBuilder(pool.type.ToString());
        if (pool.type != VFXPoolType.None && pool.effects != null)
            for (int i = 0; i < pool.effects.Length; i++)
            {
                VFXComplex complex = pool.effects[i];
                if (complex == null || complex.effects == null) continue;
                for (int e = 0; e < complex.effects.Length; e++)
                {
                    VFXObject vfx = complex.effects[e];
                    if (vfx == null || vfx.effect == null) continue;
                    text.Append('|').Append(vfx.effect.name);
                    hasEffects = true;
                }
            }
        return text.ToString();
    }

    // Cheap first: the running flag is a static-field read, and the animator table is empty except
    // while a mage shot is alive, so this prefix costs nothing for the rest of the game.
    public static void PurpleWizardBeforeAnimatorPlay(tk2dSpriteAnimator __instance, string name)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.purpleWizardRunning || p.purpleWizardMageAnimators.Count == 0) return;
        if (name != PurpleWizardFireClip) return;
        PurpleWizardShot shot;
        if (__instance == null || !p.purpleWizardMageAnimators.TryGetValue(__instance, out shot)) return;
        shot.fireAnimationCount++;
        shot.fireAnimationClip = name;
        shot.fireAnimationTicks.Add(shot.bullet == null ? -1 : shot.bullet.Tick);
        if (shot.fireAnimationTick < 0)
            shot.fireAnimationTick = shot.bullet == null ? -1 : shot.bullet.Tick;
    }

    // The player parameter is non-null exactly when this projectile hit a player, so the hit is
    // attributed by the projectile the game itself passed in -- never by proximity or by a nearby
    // health drop. A hit that belongs to no recorded shot of this volley is counted separately and
    // never folded into a shot's evidence.
    //
    // Entering HandleDamage is NOT the damage boundary: the original returns early for a reflective
    // rigidbody, a corpse, the shared player-delay flag and - the case that matters here - an
    // invulnerability frame (decompiled/Projectile.cs:2385-2387), and only reaches
    // rigidbody.healthHaver.ApplyDamage at :2429. So the projectile is latched here and the hit is
    // only confirmed when the healthHaver of a real player really takes the call.
    public static void PurpleWizardBeforeHandleDamage(Projectile __instance, SpeculativeRigidbody rigidbody, PlayerController player)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.purpleWizardRunning || __instance == null || player == null || rigidbody == null) return;
        p.purpleWizardPendingHits.Add(new PurpleWizardPendingHit {
            projectile = __instance,
            healthHaver = rigidbody.healthHaver,
            healthBefore = rigidbody.healthHaver == null ? float.NaN : rigidbody.healthHaver.GetCurrentHealth(),
            player = player
        });
    }

    // The applied-damage boundary: a latch counts only if the player's health really FELL across this
    // HandleDamage. That removes three traps that a method-entry or an argument read cannot avoid:
    //   - HandleDamage returns early without applying anything (an invulnerability frame at
    //     Projectile.cs:2385-2387, a corpse, the shared player-delay flag), so a rejected collision
    //     never becomes a hit;
    //   - ApplyDamageDirectional can return for PreventAllDamage/IsGhost/isFirstFrame/!IsVulnerable or
    //     turn the damage into armour, so its argument is not the damage that landed;
    //   - there is no time window at all: the comparison is taken when this very call returns, so a
    //     later damage source can neither drain the latch nor be credited to this projectile.
    // An explicit rejection is counted separately and is NOT a harness failure - it is the original
    // behaving correctly (several of the volley's own bullets can arrive while the player is briefly
    // invulnerable), which is exactly why only a real health loss may be published as a hit.
    //
    // The match is CALL-SCOPED, not "newest latch on this HealthHaver". ApplyDamageDirectional runs
    // OnLostArmor/OnDamaged/OnHealthChanged/death callbacks in the middle of its own subtraction, and
    // any of them can re-enter ApplyDamage on the same HealthHaver; matching by identity alone would
    // let that inner call consume the outer projectile's latch. A depth counter marks exactly one
    // pending entry as "the call in flight", and only that one may be answered.
    public static void PurpleWizardAfterApplyDamage(HealthHaver __instance, float damage)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.purpleWizardRunning || __instance == null) return;
        if (p.purpleWizardApplyDepth > 0) { p.purpleWizardHitReentrantCalls++; return; }
        p.purpleWizardApplyDepth++;
        int match = -1;
        for (int i = p.purpleWizardPendingHits.Count - 1; i >= 0; i--)
            if (ReferenceEquals(p.purpleWizardPendingHits[i].healthHaver, __instance)) { match = i; break; }
        if (match < 0)
        {
            p.purpleWizardApplyDepth--;
            p.purpleWizardHitUnlatched++;
            return;
        }
        PurpleWizardPendingHit pending = p.purpleWizardPendingHits[match];
        p.purpleWizardPendingHits.RemoveAt(match);
        float after = __instance.GetCurrentHealth();
        p.purpleWizardApplyDepth--;
        // The whole drop across this one call, checked against what the original was asked to apply.
        // ApplyDamageDirectional can only lower health by at most the requested amount (it may lower
        // it less through armour, caps or a floor), so a larger drop is not this projectile's damage.
        float landed = pending.healthBefore - after;
        bool finite = !float.IsNaN(landed) && !float.IsInfinity(landed);
        if (finite && landed > 0f && landed <= damage + .0001f)
            p.RecordPurpleWizardHit(pending.projectile, landed, damage);
        else
            p.purpleWizardHitNotApplied++;
    }

    // The hit is attributed by the projectile the game itself applied it through. The projectile's
    // own role on THIS peer is recorded, not the peer's A/B label: the client only ever holds
    // replicas, so "which branch did this hit belong to" would otherwise be unanswerable and a
    // knight or bard hit could be read as a mage hit.
    private void RecordPurpleWizardHit(Projectile projectile, float appliedDamage, float requestedDamage)
    {
        uint id = PurpleWizardProjectileId(projectile);
        if (id == 0) { purpleWizardHitUnbound++; return; }
        string branch = PurpleWizardBranchOfProjectile(projectile);
        // The round that is actually driving right now. The client keeps no shot records, so the id
        // alone cannot say which round a hit belonged to; the current round is the only honest anchor
        // and it is published on the row rather than assumed.
        int round = purpleWizardRuns.Count == 0 ? -1 : purpleWizardRuns[purpleWizardRuns.Count - 1].round;
        PurpleWizardHit hit = null;
        foreach (PurpleWizardHit candidate in purpleWizardHits)
            if (candidate.worldId == id) { hit = candidate; break; }
        if (hit == null)
        {
            hit = new PurpleWizardHit {
                worldId = id,
                branch = branch,
                peer = role,
                damage = appliedDamage,
                requestedDamage = requestedDamage,
                configuredDamage = HitProjectileDamage(projectile),
                round = round
            };
            purpleWizardHits.Add(hit);
        }
        hit.count++;
        hit.damage = appliedDamage;
        // The authority knows the bullet's own script tick; the client has no Bullet for a replica at
        // all, so it records the frame it observed the hit on and says so by publishing the peer role
        // beside the value. Neither is presented as the other's quantity.
        if (hit.tick <= 0) hit.tick = role == "A" && projectile.braveBulletScript != null
            && projectile.braveBulletScript.bullet != null ? projectile.braveBulletScript.bullet.Tick
            : Time.frameCount;
    }

    // Which story branch a projectile belongs to, answered from this peer's own records where it has
    // them and from the replicated world id where it does not. A projectile that is neither a
    // recorded shot nor a recorded child is reported as unattributed rather than guessed at.
    private string PurpleWizardBranchOfProjectile(Projectile projectile)
    {
        if (projectile != null && projectile.braveBulletScript != null && projectile.braveBulletScript.bullet != null)
        {
            PurpleWizardShot shot;
            if (purpleWizardShots.TryGetValue(projectile.braveBulletScript.bullet, out shot) && shot != null)
                return shot.branch;
        }
        uint id = PurpleWizardProjectileId(projectile);
        if (id != 0)
        {
            foreach (PurpleWizardRun run in purpleWizardRuns)
                foreach (PurpleWizardShot record in run.shots)
                {
                    if (record.worldId == id) return record.branch;
                    foreach (PurpleWizardChild child in record.children)
                        if (child.worldId == id) return record.branch;
                }
        }
        // The client keeps no shot records and the authority's three-role volley puts knight, mage and
        // rogue replicas in the SAME client map, so this peer genuinely cannot name a replica's branch.
        // Returning the requested branch here would fabricate one -- the native #54 Motion run proved
        // it: client ids 15 and 26 were knight bullets but were published as branch "mage". An
        // unattributable hit is reported as unattributed, and the wrapper binds it to the authority's
        // mage ids by the replicated world id instead.
        return "unattributed";
    }

    // The damage the projectile itself carried. Read from the projectile, not from the health change,
    // so a shield, an invulnerability frame or a damage cap cannot make a real hit look like no hit.
    private static float HitProjectileDamage(Projectile projectile)
    {
        if (projectile == null || projectile.baseData == null) return 0f;
        return projectile.baseData.damage;
    }

    public static void PurpleWizardBeforeInitialize(Bullet __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.purpleWizardRunning || p.purpleWizardInitializing == null
            || p.purpleWizardPendingRun == null) return;
        if (__instance.GetType() != typeof(WizardPurpleHomingShots1)) return;
        p.purpleWizardSources[p.purpleWizardInitializing.transform] = p.purpleWizardPendingRun;
        p.purpleWizardPendingRun = null;
    }

    public static void PurpleWizardBeforeFire(Bullet __instance)
    {
        if (instance != null) instance.purpleWizardFiringParent = __instance;
    }

    public static void PurpleWizardAfterFire()
    {
        if (instance != null) instance.purpleWizardFiringParent = null;
    }

    public static void PurpleWizardBeforeVanish(Bullet deadBullet)
    {
        if (instance != null) instance.RecordPurpleWizardTermination(deadBullet, "script_vanish");
    }

    public static void PurpleWizardBeforeTermination(BulletScriptBehavior __instance, Bullet.DestroyType destroyType)
    {
        if (instance != null && __instance != null)
            instance.RecordPurpleWizardTermination(__instance.bullet, "native_termination:" + destroyType);
    }

    private void RecordPurpleWizardTermination(Bullet bullet, string reason)
    {
        PurpleWizardShot shot;
        if (!purpleWizardRunning || bullet == null || !purpleWizardShots.TryGetValue(bullet, out shot)) return;
        RefreshPurpleWizardId(shot);
        // Vanish() is DestroyBullet -> DieInAir -> HandleBulletDestruction, so the script_vanish marker
        // and a genuine range expiry both arrive here as DieInAir. Only the native DestroyType can tell
        // a collapse in the air apart from a collision, so it is recorded on its own and always wins.
        if (reason != null && reason.StartsWith("native_termination:", StringComparison.Ordinal))
        {
            shot.nativeTermination = reason.Substring("native_termination:".Length);
            shot.termination = reason;
        }
        if (shot.endTick < 0)
        {
            shot.endTick = bullet.Tick;
            if (shot.termination == null) shot.termination = reason;
        }
    }

    private void OnPurpleWizardSpawned(Bullet bullet, Projectile projectile)
    {
        if (!purpleWizardRunning || bullet == null || projectile == null) return;
        if (purpleWizardShots.ContainsKey(bullet)) { purpleWizardDuplicates++; return; }
        string branch = PurpleWizardBranchOf(bullet);
        if (branch == "mage_fireball")
        {
            RecordPurpleWizardChild(bullet, projectile);
            return;
        }
        if (branch == null) { purpleWizardUnbound++; return; }
        PurpleWizardRun run = null;
        if (bullet.RootTransform != null) purpleWizardSources.TryGetValue(bullet.RootTransform, out run);
        if (run == null) { purpleWizardUnbound++; return; }
        AIBulletBank.Entry bankEntry = purpleWizardBank == null ? null : purpleWizardBank.GetBullet(bullet.BankName);
        List<string> components = new List<string>();
        foreach (Component component in projectile.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        BounceProjModifier bounce = projectile.GetComponent<BounceProjModifier>();
        TeleportProjModifier teleport = projectile.GetComponent<TeleportProjModifier>();
        PurpleWizardShot shot = new PurpleWizardShot
        {
            bullet = bullet,
            projectile = projectile,
            branch = branch,
            ordinal = run.shots.Count,
            bankKey = bullet.BankName,
            origin = bullet.Position,
            direction = bullet.Direction,
            speed = bullet.Speed,
            damage = projectile.baseData.damage,
            spawnTick = bullet.Tick,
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
            rendererEnabled = projectile.sprite != null && projectile.sprite.renderer != null && projectile.sprite.renderer.enabled,
            hasBounceModifier = bounce != null,
            teleportEnabledAtSpawn = teleport != null && teleport.enabled
        };
        if (bounce != null)
            bounce.OnBounce += delegate {
                if (shot.firstBounceTick < 0) shot.firstBounceTick = bullet.Tick;
                shot.lastBounceTick = bullet.Tick;
                shot.bounces++;
            };
        if (teleport != null)
        {
            // #56: the prefab's own teleport configuration, read off the live component. It is
            // published so the hidden window is compared with the pause the original really carries.
            // A prefab whose pause is 0 is not a product defect: the fact that no window appears is
            // asserted, and the ticket's non-zero window is reported as uncovered (verdict false,
            // wrapper refuses) because this run cannot answer it.
            shot.teleport = teleport;
            shot.teleportPauseConfigured = teleport.teleportPauseTime;
            shot.teleportBudgetConfigured = teleport.numTeleports;
            shot.teleportCooldownConfigured = teleport.teleportCooldown;
            shot.teleportMinAngleConfigured = teleport.minAngleToTeleport;
            shot.teleportDistanceConfigured = teleport.distToTeleport;
            shot.teleportTriggerConfigured = teleport.trigger.ToString();
            shot.teleportTypeConfigured = teleport.type.ToString();
            bool vfxHasEffects;
            shot.teleportVfxPool = PurpleWizardDescribeVfxPool(teleport.teleportVfx, out vfxHasEffects);
            shot.teleportVfxHasEffects = vfxHasEffects;
            shot.teleportConfigCaptured = true;
            if (branch == "rogue" && projectile.transform != null)
                purpleWizardVfxParents[projectile.transform] = shot;
            teleport.OnTeleport += delegate {
                shot.teleports++;
                shot.lastTeleportTick = bullet.Tick;
                shot.teleportTimes.Add(Time.realtimeSinceStartup);
                // #56: the tick and frame the jump completed on. OnTeleport is raised inside
                // DoTeleport after the pause resumed and the transform moved (:183-210), so this
                // frame is where the measured hidden window must end.
                shot.teleportTicks.Add(bullet.Tick);
                shot.teleportFrames.Add(Time.frameCount);
            };
        }
        run.shots.Add(shot);
        purpleWizardShots.Add(bullet, shot);
        projectile.OnDestruction += delegate(Projectile ending) {
            if (purpleWizardRunning && shot.endTick < 0) shot.endTick = bullet.Tick;
        };
        Log("PURPLE-WIZARD spawn run=" + run.round + " ordinal=" + shot.ordinal + " branch=" + shot.branch
            + " bank=" + shot.bankKey + " type=" + bullet.GetType().FullName + " prefab=" + shot.prefab
            + " size=" + shot.width + "x" + shot.height + " damage=" + shot.damage
            + " player=" + shot.hitsPlayer + " tiles=" + shot.hitsTiles
            + " bounceMod=" + shot.hasBounceModifier + " teleportMod=" + (teleport != null));
    }

    // The mage's child inherits no RootTransform, so it is attached to the bullet that fired it,
    // recorded by the Fire prefix. Its world offset is the child's spawn position minus the parent's
    // script position at that exact Fire call, which is the Offset the original passed in.
    private void RecordPurpleWizardChild(Bullet bullet, Projectile projectile)
    {
        PurpleWizardShot parent;
        if (purpleWizardFiringParent == null || !purpleWizardShots.TryGetValue(purpleWizardFiringParent, out parent))
        { purpleWizardUnbound++; return; }
        Vector2 offset = bullet.Position - parent.bullet.Position;
        AIBulletBank.Entry bankEntry = purpleWizardBank == null ? null : purpleWizardBank.GetBullet(bullet.BankName);
        PurpleWizardChild child = new PurpleWizardChild
        {
            ordinal = parent.children.Count,
            tick = parent.bullet.Tick,
            pixelOffsetX = offset.x * 16f,
            pixelOffsetY = offset.y * 16f,
            worldOffsetX = offset.x,
            worldOffsetY = offset.y,
            direction = bullet.Direction,
            speed = bullet.Speed,
            damage = projectile.baseData.damage,
            prefab = bankEntry == null || bankEntry.BulletObject == null ? null : bankEntry.BulletObject.name,
            sprite = projectile.sprite == null ? null : projectile.sprite.name,
            spriteId = projectile.sprite == null ? 0 : projectile.sprite.spriteId,
            rendererEnabled = projectile.sprite != null && projectile.sprite.renderer != null && projectile.sprite.renderer.enabled,
            projectile = projectile,
            hitsPlayer = projectile.collidesWithPlayer
        };
        parent.children.Add(child);
        Projectile owned = projectile;
        RefreshPurpleWizardChildId(child, owned);
        Log("PURPLE-WIZARD child parent=" + parent.ordinal + " ordinal=" + child.ordinal + " tick=" + child.tick
            + " pixel=" + child.pixelOffsetX + "," + child.pixelOffsetY + " speed=" + child.speed
            + " prefab=" + child.prefab);
    }

    private void RefreshPurpleWizardChildId(PurpleWizardChild child, Projectile projectile)
    {
        if (child.worldId != 0 || projectile == null) return;
        child.worldId = PurpleWizardProjectileId(projectile);
    }

    // The root's roles and the mage's child share WizardPurpleHomingShots1 as their declaring type,
    // so the branch is identified by the bank key the original constructors pass to base().
    private static string PurpleWizardBranchOf(Bullet bullet)
    {
        if (bullet == null) return null;
        string key = bullet.BankName;
        if (key == "knight" || key == "mage" || key == "bard" || key == "rogue") return key;
        if (key == "mage_fireball") return "mage_fireball";
        return null;
    }

    public static void PurpleWizardAfterTick(Bullet __instance)
    {
        RealPlayProbe p = instance;
        PurpleWizardShot shot;
        if (p == null || !p.purpleWizardRunning
            || !p.purpleWizardShots.TryGetValue(__instance, out shot) || __instance.Destroyed) return;
        p.RefreshPurpleWizardId(shot);
        // Registering the mage's live animator happens in BOTH measurements, before the branch
        // guard: the fire animation is part of the ticket's native condition and must be observable
        // in a Performance run too.
        if (shot.branch == "mage")
        {
            tk2dSpriteAnimator mageAnimator = shot.projectile == null ? null : shot.projectile.spriteAnimator;
            if (mageAnimator == null && shot.projectile != null && shot.projectile.sprite != null)
                mageAnimator = shot.projectile.sprite.spriteAnimator;
            // Rebind, never keep a stale owner: the product pools projectiles (CreateRemoteProjectile
            // borrows through SpawnManager with ignoresPools=false), so an animator seen on an earlier
            // shot can reappear on a later one. Refreshing the map every tick means the prefix below
            // attributes a Play to the shot that currently owns the animator, not to the first one.
            if (mageAnimator != null) p.purpleWizardMageAnimators[mageAnimator] = shot;
        }
        // The rogue's own teleport assertions are part of this ticket's native condition, not a
        // Motion-only trajectory score: its per-tick row is taken in BOTH measurements so the same
        // checks (tick 61 state, jump geometry, heading reset, 80-tick clamp) run in a Performance
        // run instead of being skipped by an early return. Around it only the measurements that a
        // Performance run does not judge are omitted, keeping the stress frame cost honest.
        if (!p.purpleWizardMotion && shot.branch != "rogue") return;
        int tick = __instance.Tick;
        if (tick < 1 || tick <= shot.sampledTicks) return;
        PurpleWizardSample sample = new PurpleWizardSample
        {
            tick = tick,
            x = __instance.Position.x,
            y = __instance.Position.y,
            direction = __instance.Direction,
            speed = __instance.Speed,
            // NaN is "not measured in this run", never a zero that could be read as a reading.
            offsetError = float.NaN,
            aimError = float.NaN,
            playerDistance = float.NaN,
            targetDistance = float.NaN,
            lostTarget = PurpleWizardHasLostTarget(__instance)
        };
        // The rogue's heading reset is scored against the same aim point the product uses; the
        // offset/target-distance measurements are only published and scored by the Motion branches.
        sample.aimError = p.PurpleWizardAimError(__instance);
        if (p.purpleWizardMotion)
        {
            float offset = PurpleWizardHorizontalOffset == null || shot.bullet == null ? 0f
                : (float)PurpleWizardHorizontalOffset.GetValue(shot.bullet);
            sample.offsetError = p.PurpleWizardOffsetError(__instance, offset);
            sample.playerDistance = p.PurpleWizardPlayerDistance(__instance.Position);
            sample.targetDistance = p.PurpleWizardTargetDistance(__instance);
        }
        if (shot.branch == "bard")
        {
            // Read only for the evidence row. The assertion derives the cap from elapsed ticks, so a
            // one-tick lag between the script's read and this post-tick read cannot cause a verdict.
            sample.noTurnTimerRemaining = PurpleWizardNoTurnTimer == null || shot.bullet == null ? 0
                : (int)PurpleWizardNoTurnTimer.GetValue(shot.bullet);
            sample.turnSpeedObserved = -1;
        }
        if (shot.branch == "rogue")
        {
            TeleportProjModifier teleport = shot.projectile == null ? null : shot.projectile.GetComponent<TeleportProjModifier>();
            sample.teleportEnabled = teleport != null && teleport.enabled;
        }
        shot.motion.Add(sample);
        shot.samples++;
        shot.sampledTicks = tick;
        p.RefreshPurpleWizardId(shot);
    }

    // Read-only reimplementation of StoryBullet.OffsetAimDirection, used only to score the observed
    // direction; it never drives the bullet.
    private float PurpleWizardOffsetError(Bullet bullet, float horizontalOffset)
    {
        if (bullet == null || bullet.BulletManager == null) return float.NaN;
        Vector2 target = bullet.BulletManager.PlayerPosition();
        Vector2 position = bullet.Position;
        Vector2 toTarget = target - position;
        Vector2 sideways = toTarget.magnitude < Mathf.Abs(horizontalOffset) * 2f
            ? Vector2.zero : toTarget.Rotate(90f).normalized * horizontalOffset;
        float want = (target + sideways - position).ToAngle();
        return Mathf.DeltaAngle(bullet.Direction, want);
    }

    private float PurpleWizardAimError(Bullet bullet)
    {
        if (bullet == null || bullet.BulletManager == null) return float.NaN;
        float want = (bullet.BulletManager.PlayerPosition() - bullet.Position).ToAngle();
        return Mathf.DeltaAngle(bullet.Direction, want);
    }

    // The distance to the exact point the bullet's own BulletManager resolves as the player, i.e. the
    // same target PurpleWizardOffsetError subtracts. The original's lateral term is zeroed when this
    // distance falls below |horizontalOffset| * 2, so classifying samples by THIS distance makes the
    // near/far split and the offsetError they are compared through agree by construction.
    private float PurpleWizardTargetDistance(Bullet bullet)
    {
        if (bullet == null || bullet.BulletManager == null) return float.NaN;
        return Vector2.Distance(bullet.BulletManager.PlayerPosition(), bullet.Position);
    }

    // Same read-only reimplementation of the script's static HasLostTarget; it labels a sample where
    // the original would have vanished, and never terminates the bullet ourselves.
    private static bool PurpleWizardHasLostTarget(Bullet bullet)
    {
        AIActor aiActor = bullet == null || bullet.BulletBank == null ? null : bullet.BulletBank.aiActor;
        return (bool)aiActor && !aiActor.TargetRigidbody && aiActor.CanTargetEnemies && !aiActor.CanTargetPlayers;
    }

    private float PurpleWizardPlayerDistance(Vector2 position)
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null) return float.NaN;
        return Vector2.Distance(player.specRigidbody == null ? (Vector2)player.transform.position
            : player.specRigidbody.UnitCenter, position);
    }

    private void RefreshPurpleWizardId(PurpleWizardShot shot)
    {
        if (shot.worldId != 0 || shot.projectile == null) return;
        shot.worldId = PurpleWizardProjectileId(shot.projectile);
    }

    // The two peers keep the same projectile under different maps: the authority owns
    // hostProjectileIds and the client owns remoteProjectileIds. Reading the authority map on the
    // client resolves nothing, so the correct map is selected by role (the shape the sibling drivers
    // already use) instead of hardcoding the authority's.
    private uint PurpleWizardProjectileId(Projectile projectile)
    {
        if (projectile == null) return 0;
        IDictionary<Projectile, uint> ids =
            Field<IDictionary<Projectile, uint>>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        uint id;
        return ids != null && ids.TryGetValue(projectile, out id) ? id : 0;
    }

    // The group every check recorded from here on belongs to, so the flat checks list and the
    // separated conclusion groups are the SAME assertions reported two ways: the groups can never
    // disagree with the flat list, and a claim made in one group is the same claim as in the flat list.
    private string purpleWizardGroup = "objectExists";

    private void PurpleWizardCheck(bool passed, string name)
    {
        purpleWizardChecks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        List<Dictionary<string, object>> group;
        if (!purpleWizardGroups.TryGetValue(purpleWizardGroup, out group))
        {
            group = new List<Dictionary<string, object>>();
            purpleWizardGroups.Add(purpleWizardGroup, group);
        }
        group.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        Log("PURPLE-WIZARD-CHECK " + passed + " " + name);
    }

    // A harness failure is not a product verdict: it is recorded, written into the evidence, and
    // never folded into the pass/fail checks.
    private void PurpleWizardHarnessFailure(string reason)
    {
        purpleWizardHarnessFailed = true;
        if (purpleWizardHarnessReason == null) purpleWizardHarnessReason = reason;
        Log("PURPLE-WIZARD-HARNESS-FAILURE " + reason);
    }

    // An uncovered boundary is recorded by name and tied to the group whose required condition it
    // was: the ticket demands the behaviour, the arena did not produce it, so that group's verdict is
    // false and the run cannot read as a pass. It is still not a HARNESS failure -- nothing about the
    // fixture went wrong -- which is why it is kept apart from purpleWizardUnobserved.
    private void PurpleWizardUncovered(string name, string why)
    {
        purpleWizardUncovered = true;
        purpleWizardUncoveredItems.Add(name + " -- " + why);
        purpleWizardUncoveredGroups.Add(purpleWizardGroup + ": " + name);
        Log("PURPLE-WIZARD-UNCOVERED " + name + " (" + why + ")");
    }

    // C5: an unobserved item is stronger than an uncovered one. "Uncovered" says the scenario the
    // ticket describes never came up; "unobserved" says an observation this harness was REQUIRED to
    // take was not taken -- no in-fire picture landed, no replica arrived, the window held no bullets,
    // the camera could not be read. It is named with the group that needed it, it is published, and it
    // makes the verdict false: a missing observation must never read as a pass.
    private void PurpleWizardUnobserved(string group, string name, string why)
    {
        purpleWizardUnobserved.Add(group + ": " + name + " -- " + why);
        Log("PURPLE-WIZARD-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    // One group, its own checks and its own verdict. The group is materialised the first time it is
    // named, so a group that was never reached still appears (with no checks) instead of vanishing.
    private void PurpleWizardGroup(string group, bool passed, string name)
    {
        List<Dictionary<string, object>> checks;
        if (!purpleWizardGroups.TryGetValue(group, out checks))
        {
            checks = new List<Dictionary<string, object>>();
            purpleWizardGroups.Add(group, checks);
        }
        checks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        purpleWizardChecks.Add(new Dictionary<string, object> {
            { "name", group + ": " + name }, { "passed", passed } });
        Log("PURPLE-WIZARD-GROUP-" + group + " " + passed + " " + name);
    }

    // C6: a measurement that is not finite cannot answer a comparison one way or the other. It is
    // counted and named rather than being coerced into a failed product check by float arithmetic.
    private bool PurpleWizardFinite(float value)
    {
        if (!float.IsNaN(value) && !float.IsInfinity(value)) return true;
        purpleWizardNonFiniteMeasurements++;
        return false;
    }

    // The camera the fixture's own on-screen evidence is judged against: the live main game camera,
    // obtained exactly the way the repo's existing enemy-visual sampler obtains it. A missing camera
    // is recorded as an unavailable view, never silently treated as "not on screen".
    private Camera PurpleWizardCamera()
    {
        if (!GameManager.HasInstance) return null;
        CameraController controller = GameManager.Instance.MainCameraController;
        return controller == null ? null : controller.Camera;
    }

    private static bool PurpleWizardOnScreen(Camera camera, Vector3 world)
    {
        if (camera == null) return false;
        Vector3 viewport = camera.WorldToViewportPoint(world);
        return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f
            && viewport.y >= 0f && viewport.y <= 1f;
    }

    private static void PurpleWizardCameraGeometry(Camera camera, out float size, out float aspect, out Vector3 position)
    {
        size = camera == null ? 0f : camera.orthographicSize;
        aspect = camera == null ? 0f : camera.aspect;
        position = camera == null ? Vector3.zero : camera.transform.position;
    }

    // C1/C3/C4: the per-frame sampler, called from the probe's own LateUpdate dispatch while this
    // driver is running. It takes the real on-screen evidence for every live local shot and every
    // replica the client really received, and it counts how much of the measured window had bullets.
    private void ObservePurpleWizardFrame()
    {
        if (!purpleWizardRunning) return;
        // The idle baseline (phase 1) and the post-volley tail (phase 3) are deliberately not part of
        // the measured window; only the live-volley phase is.
        if (projectileCasePhase == 2)
        {
            int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
            purpleWizardWindowFrames++;
            purpleWizardWindowPeakBullets = Math.Max(purpleWizardWindowPeakBullets, alive);
            if (alive > 0) purpleWizardWindowBulletFrames++;
            // The stress axis is only real if more than one of the ticket's own rogue bullets is
            // alive at the same moment. The peak comes from this peer's own shot records, never
            // from the launch schedule that was requested.
            int liveRogue = 0;
            foreach (PurpleWizardShot live in purpleWizardShots.Values)
                if (live.branch == "rogue" && live.endTick < 0) liveRogue++;
            if (liveRogue > purpleWizardStressPeakLiveRogue) purpleWizardStressPeakLiveRogue = liveRogue;
        }
        // The whole-room camera fixture's own ownership state, read from the fixture rather than
        // assumed from the launch argument: roomCameraApplied == the main controller means the
        // fixture really posed this frame's camera, and that is the view the evidence is judged against.
        if (roomCameraEnabled)
        {
            purpleWizardSawRoomCameraCertificate = true;
            if (roomCameraApplied != null && GameManager.HasInstance
                && GameManager.Instance.MainCameraController == roomCameraApplied) purpleWizardCameraFixtureFrames++;
            else purpleWizardCameraNativeFrames++;
        }
        Camera camera = PurpleWizardCamera();
        float size, aspect;
        Vector3 position;
        PurpleWizardCameraGeometry(camera, out size, out aspect, out position);
        foreach (PurpleWizardShot shot in purpleWizardShots.Values)
        {
            if (shot.projectile == null || shot.endTick >= 0) continue;
            shot.screenSamples++;
            if (!shot.cameraSampled)
            {
                shot.cameraSampled = true;
                shot.cameraAvailable = camera != null;
                shot.cameraOrthographicSize = size;
                shot.cameraAspect = aspect;
                shot.cameraPosition = position;
            }
            bool onScreen = PurpleWizardOnScreen(camera, shot.projectile.transform.position);
            if (onScreen)
            {
                shot.onScreenSamples++;
                if (shot.firstOnScreenTick < 0) shot.firstOnScreenTick = shot.bullet == null ? 0 : shot.bullet.Tick;
                shot.lastOnScreenTick = shot.bullet == null ? 0 : shot.bullet.Tick;
            }
            foreach (PurpleWizardChild child in shot.children)
            {
                if (child.projectile == null) continue;
                child.screenSamples++;
                if (PurpleWizardOnScreen(camera, child.projectile.transform.position))
                {
                    child.onScreenSamples++;
                    if (child.firstOnScreenTick < 0) child.firstOnScreenTick = child.tick;
                    child.lastOnScreenTick = child.tick;
                }
            }
            // #56: the teleport's own invisible/no-collision window can only be seen from here -- the
            // per-tick sampler stops while the original has the BulletScriptBehavior switched off.
            if (shot.branch == "rogue") PurpleWizardObserveHiddenFrame(shot);
        }
        if (role == "B") ObservePurpleWizardReplicas(camera);
    }

    // C3: role B's real, by-id validation of the replicas it actually received. The client's table is
    // remoteProjectiles, keyed by the world id the authority published; each value's own Projectile
    // carries the replica's real sprite. A replica whose Projectile is not created yet (or is already
    // destroyed) is a genuine "not observed" state and is recorded as such, never counted as a pass.
    private void ObservePurpleWizardReplicas(Camera camera)
    {
        // The id set is bounded: the per-id guard below refuses to record a new id once the bound is
        // reached, counts the refusal and remembers the refused id, so a busy world cannot grow the
        // evidence without limit and a truncated list is never mistaken for a complete one.
        try
        {
            IDictionary worlds = Field<IDictionary>("remoteProjectiles");
            if (worlds == null) return;
            foreach (DictionaryEntry entry in worlds)
            {
                uint id = Convert.ToUInt32(entry.Key, CultureInfo.InvariantCulture);
                Dictionary<string, object> row = null;
                foreach (Dictionary<string, object> candidate in purpleWizardRemoteRows)
                    if ((uint)candidate["id"] == id) { row = candidate; break; }
                if (row == null)
                {
                    if (purpleWizardRemoteRows.Count >= PurpleWizardRemoteMaximumIds)
                    {
                        // A refused id is remembered by id, not just counted: the wrapper must be able
                        // to tell "the list was truncated before this host id arrived" from "this host
                        // id was really never received" (the distinction HelicopterLightning draws).
                        purpleWizardRemoteRowsDropped++;
                        if (purpleWizardRemoteIdCapDroppedIds.Count < PurpleWizardRemoteMaximumIdDrops
                            && !purpleWizardRemoteIdCapDroppedIds.Contains(id))
                        {
                            purpleWizardRemoteIdCapDroppedIds.Add(id);
                            purpleWizardRemoteIdCapDropped++;
                        }
                        continue;
                    }
                    row = ChancebulonObject("id", id, "spriteId", -1, "spriteName", null, "collection", null,
                        "rendererEnabled", false, "samples", 0, "onScreenSamples", 0,
                        "missingProjectileSamples", 0, "missingSpriteSamples", 0,
                        "firstX", 0f, "firstY", 0f, "lastX", 0f, "lastY", 0f,
                        "firstFrame", Time.frameCount, "lastFrame", Time.frameCount,
                        "positions", new List<Dictionary<string, object>>());
                    purpleWizardRemoteRows.Add(row);
                    purpleWizardRemoteReceived++;
                }
                object state = entry.Value;
                Projectile projectile = state == null ? null : Member<Projectile>(state, "projectile");
                row["lastFrame"] = Time.frameCount;
                List<Dictionary<string, object>> positions = (List<Dictionary<string, object>>)row["positions"];
                if (projectile == null)
                {
                    row["missingProjectileSamples"] = (int)row["missingProjectileSamples"] + 1;
                    purpleWizardRemoteMissingProjectile++;
                    continue;
                }
                tk2dBaseSprite sprite = projectile.sprite;
                if (sprite == null)
                {
                    row["missingSpriteSamples"] = (int)row["missingSpriteSamples"] + 1;
                    purpleWizardRemoteMissingSprite++;
                    continue;
                }
                row["spriteId"] = sprite.spriteId;
                row["spriteName"] = sprite.name;
                row["collection"] = sprite.Collection == null ? null : sprite.Collection.name;
                bool enabled = sprite.renderer != null && sprite.renderer.enabled;
                row["rendererEnabled"] = (bool)row["rendererEnabled"] || enabled;
                if (!enabled) purpleWizardRemoteRendererDisabled++;
                row["samples"] = (int)row["samples"] + 1;
                purpleWizardRemoteSampled++;
                Vector3 world = projectile.transform.position;
                if ((int)row["samples"] == 1)
                {
                    row["firstX"] = world.x; row["firstY"] = world.y;
                    row["firstFrame"] = Time.frameCount;
                }
                row["lastX"] = world.x; row["lastY"] = world.y;
                // The per-tick trajectory is bounded and the bound is published, so a truncated series
                // is visible instead of pretending the sampling window was the whole flight.
                if (positions.Count < PurpleWizardRemoteMaximumSamples)
                    positions.Add(ChancebulonObject("frame", Time.frameCount,
                        "x", world.x, "y", world.y,
                        "onScreen", PurpleWizardOnScreen(camera, world)));
                else { purpleWizardRemoteRowsDropped++; purpleWizardRemoteSampleRowsDropped++; }
                if (PurpleWizardOnScreen(camera, world))
                {
                    row["onScreenSamples"] = (int)row["onScreenSamples"] + 1;
                    purpleWizardRemoteOnScreen++;
                }
            }
        }
        catch (Exception error) { Log("PURPLE-WIZARD replica observation error=" + error); }
    }

    // C8: the in-fire capture is gated on the world really holding a projectile at the request frame,
    // so a burst can never photograph an empty arena. Three captures per run, spaced out.
    private bool PurpleWizardCaptureDue()
    {
        if (!purpleWizardRunning || purpleWizardInFireCaptures.Count >= PurpleWizardInFireCaptureLimit) return false;
        if (Time.realtimeSinceStartup < purpleWizardNextCaptureAt) return false;
        return (projectileCaseMap == null ? 0 : projectileCaseMap.Count) > 0;
    }

    // C8: the in-fire screenshot. The PNG is requested only while bullets are really alive, and the
    // driver waits -- bounded -- for the asynchronous write to land, so "a picture was taken during
    // fire" is a fact about a file that exists, not about a request that was issued.
    private IEnumerator CapturePurpleWizardInFire(string volleyTag)
    {
        if (!purpleWizardRunning) yield break;
        int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
        if (alive <= 0) yield break;
        List<uint> ids = PurpleWizardAliveIds();
        string name = "purple-wizard-fire-" + role + "-" + volleyTag + "-" + (purpleWizardInFireCaptures.Count + 1)
            .ToString("D2", CultureInfo.InvariantCulture) + ".png";
        // The spacing is re-armed at the request, so a slow capture cannot tighten the burst.
        purpleWizardNextCaptureAt = Time.realtimeSinceStartup + PurpleWizardInFireCaptureSpacing;
        string path = Path.Combine(output, name);
        if (File.Exists(path)) { purpleWizardCaptureFailed++; yield break; }
        Dictionary<string, object> row = ChancebulonObject("file", name, "role", role, "volley", volleyTag,
            "requestFrame", Time.frameCount, "requestUnscaledTime", Time.unscaledTime,
            "liveProjectiles", alive, "worldIds", ids, "bytes", -1L, "sha256", null, "landed", false,
            // The sidecar metadata belongs to the request, not to the asynchronous PNG: the picture may
            // be taken on a later frame, and this row never claims otherwise.
            "note", "request-time metadata; the asynchronous PNG may land on a later frame");
        purpleWizardInFireCaptures.Add(row);
        purpleWizardCaptureRequested = true;
        try { CaptureProbeScreenshot(path); }
        catch (Exception error) { Log("PURPLE-WIZARD capture error=" + error); purpleWizardCaptureFailed++; yield break; }
        Log("PURPLE-WIZARD-CAPTURE request role=" + role + " file=" + name + " live=" + alive);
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
            try { row["sha256"] = PurpleWizardFileHash(path); }
            catch (Exception) { }
        }
        else purpleWizardCaptureFailed++;
        Log("PURPLE-WIZARD-CAPTURE landed=" + (landed > 0) + " file=" + name + " bytes=" + landed);
    }

    private static string PurpleWizardFileHash(string path)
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

    private List<uint> PurpleWizardAliveIds()
    {
        List<uint> ids = new List<uint>();
        if (role == "A")
        {
            foreach (PurpleWizardShot shot in purpleWizardShots.Values)
                if (shot.worldId != 0 && shot.endTick < 0 && !ids.Contains(shot.worldId)) ids.Add(shot.worldId);
            return ids;
        }
        foreach (Dictionary<string, object> row in purpleWizardRemoteRows) ids.Add((uint)row["id"]);
        return ids;
    }

    // Bank discovery: WizardPurpleHomingShots1 has zero referencers in decompiled/, so the only
    // honest way to find the actor that carries it is to ask the live database for a prefab whose
    // real bank exposes all four role keys with a non-null BulletObject. No GUID is guessed.
    private bool DiscoverPurpleWizardBank(out string problem)
    {
        problem = null;
        purpleWizardBankScan.Clear();
        purpleWizardPrefabToSpawn = null;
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
            scanned++;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (prefab == null || prefab.bulletBank == null) continue;
            // The original Top() dereferences `BulletBank.healthHaver` without a null check before it
            // fires anything, so a prefab without a health haver would only produce an NRE far from
            // its cause. Such a candidate is skipped and counted, never dereferenced.
            if (prefab.healthHaver == null) { purpleWizardBankNoHealth++; continue; }
            if (!PurpleWizardHasBankKey(prefab.bulletBank, "knight")
                || !PurpleWizardHasBankKey(prefab.bulletBank, "mage")
                || !PurpleWizardHasBankKey(prefab.bulletBank, "bard")
                || !PurpleWizardHasBankKey(prefab.bulletBank, "rogue")) continue;
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
        }
        purpleWizardBankScanned = scanned;
        purpleWizardBankMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase prefab exposes all four bank keys knight/mage/bard/rogue with a health haver.";
            return false;
        }
        // Multiple matches: the lexicographically smallest entry name is used and the rest are only
        // registered. This is the contract's rule, not a preference for a nicer actor.
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        for (int i = 0; i < candidates.Count; i++)
            purpleWizardBankScan.Add(candidates[i].Key + (i == 0 ? " (used)" : " (registered, not used)"));
        purpleWizardMatchedEntry = candidates[0].Key;
        purpleWizardPrefabToSpawn = candidates[0].Value;
        return true;
    }

    private static bool PurpleWizardHasBankKey(AIBulletBank bank, string key)
    {
        if (bank == null || bank.Bullets == null) return false;
        foreach (AIBulletBank.Entry entry in bank.Bullets)
            if (entry != null && entry.Name == key && entry.BulletObject != null) return true;
        return false;
    }

    // Launches one real source for one complete original volley and returns immediately. The seed is
    // fixed before BulletScriptSource.Initialize so the script's own BraveUtility.RandomizeArray
    // consumes a known stream; the volley itself is never cropped, reordered or re-weighted. Nothing
    // here waits, so the stress scheduler can have several volleys in flight at once.
    private PurpleWizardRun PurpleWizardLaunchRound(int round, int seed)
    {
        PurpleWizardRun run = new PurpleWizardRun { round = round, seed = seed };
        purpleWizardRuns.Add(run);
        GameObject obj = new GameObject("etgm-purple-wizard-source-" + round);
        purpleWizardSourceObjects.Add(obj);
        obj.transform.position = purpleWizardActor.transform.position;
        BulletScriptSource source = obj.AddComponent<BulletScriptSource>();
        source.BulletManager = purpleWizardBank;
        source.BulletScript = new BulletScriptSelector {
            scriptTypeName = typeof(WizardPurpleHomingShots1).AssemblyQualifiedName
        };
        purpleWizardInitializing = source;
        purpleWizardPendingRun = run;
        UnityEngine.Random.InitState(seed);
        try { source.Initialize(); }
        finally { purpleWizardInitializing = null; purpleWizardPendingRun = null; }
        purpleWizardSeedsTried = round + 1;
        Log("PURPLE-WIZARD launch round=" + round + " seed=" + seed);
        return run;
    }

    // Closes a round exactly once and publishes the roles it really fired. An incomplete round is
    // still named by its fired roles: it is never counted as containing the requested role, and it is
    // never silently dropped from the evidence.
    private void PurpleWizardCloseRound(PurpleWizardRun run)
    {
        if (run == null || run.finalized) return;
        run.finalized = true;
        run.firedBranches = PurpleWizardBranchList(run);
        run.targetPresent = PurpleWizardHasBranch(run, PurpleWizardBranch);
        Log("PURPLE-WIZARD round=" + run.round + " seed=" + run.seed + " fired=" + run.firedBranches
            + " target=" + PurpleWizardBranch + " present=" + run.targetPresent
            + " shots=" + run.shots.Count);
    }

    // Finalises a non-blocking round only when its complete original three-role volley has really
    // fired. Returns true exactly once, so the scheduler's accepted-round count cannot double-count.
    private bool PurpleWizardFinalizeRound(PurpleWizardRun run)
    {
        if (run == null || run.finalized || run.shots.Count < PurpleWizardVolleyLength) return false;
        PurpleWizardCloseRound(run);
        return true;
    }

    // Counts a finalised round once when the requested role is really in it. Kept separate from the
    // publication fields so a round may be finalised before the window closes and still be accepted
    // after a late spawn settles.
    private static bool PurpleWizardAcceptRound(PurpleWizardRun run)
    {
        if (run == null || run.accepted || !run.targetPresent) return false;
        run.accepted = true;
        return true;
    }

    // The Motion round stays sequential: one complete volley, then wait for its own bullets to reach
    // their native ending before the next seed is tried. The overlap the ticket asks for belongs to
    // the stress axis, not to the per-tick trajectory scoring.
    private IEnumerator PurpleWizardRound(int round, int seed)
    {
        PurpleWizardRun run = PurpleWizardLaunchRound(round, seed);
        float until = Time.realtimeSinceStartup + PurpleWizardRoundSeconds;
        while (Time.realtimeSinceStartup < until)
        {
            bool complete = run.shots.Count >= PurpleWizardVolleyLength;
            bool ended = true;
            foreach (PurpleWizardShot shot in run.shots) if (shot.endTick < 0) ended = false;
            if (complete && ended) break;
            // The in-fire capture burst is taken from inside the round, while the volley's own bullets
            // are really alive: a burst taken after the round would land on an empty arena, which is
            // exactly the picture this change exists to replace.
            if (PurpleWizardCaptureDue())
            {
                yield return StartCoroutine(CapturePurpleWizardInFire("round"
                    + round.ToString("D2", CultureInfo.InvariantCulture)));
                continue;
            }
            yield return null;
        }
        // Latches still open at the end of a round entered HandleDamage but never reached ApplyDamage
        // at all (an early return before the call). Counted with the other rejections rather than
        // silently dropped, so "nothing landed" can never be mistaken for "nothing was observed".
        purpleWizardHitNotApplied += purpleWizardPendingHits.Count;
        purpleWizardPendingHits.Clear();
        PurpleWizardCloseRound(run);
    }

    private static string PurpleWizardBranchList(PurpleWizardRun run)
    {
        List<string> names = new List<string>();
        foreach (PurpleWizardShot shot in run.shots) names.Add(shot.branch);
        return String.Join(",", names.ToArray());
    }

    private static bool PurpleWizardHasBranch(PurpleWizardRun run, string branch)
    {
        if (branch == null) return false;
        foreach (PurpleWizardShot shot in run.shots) if (shot.branch == branch) return true;
        return false;
    }

    private IEnumerator PurpleWizardChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the purple wizard entry");
            yield break;
        }
        float maximum = player.healthHaver.GetMaxHealth(), health = player.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        int requestedGroups = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
        int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
        try
        {
            projectileInstanceIssue = PurpleWizardIssue();
            purpleWizardMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            string problem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "purple wizard fixture arena is not established");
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
            // The hit observation measures a real health DECREMENT, so the player must actually sit
            // at its maximum: ApplyDamageDirectional repairs an over-maximum health before any
            // rejection guard, and that repair would otherwise be read as a landed hit. A player
            // left above its cap is an invalid measurement state, not a product result.
            if (player.healthHaver.GetCurrentHealth() > player.healthHaver.GetMaxHealth() + .0001f)
            {
                InstanceFatal(false, "FAIL_HARNESS", "the player is above its health maximum, so a health "
                    + "repair could be mistaken for damage; the hit observation is not usable");
                yield break;
            }
            adjusted = true;
            Vector2 center = room.area.UnitCenter;
            // C2: the fixture staging is chosen so that the wizard, the player and the whole flight
            // path between them lie inside the arena -- and therefore inside the whole-room camera
            // fixture's view, which is what makes the bullets observable on screen at all. The old
            // staging put the wizard 25 units from the player and hard against the room's west and
            // south walls, so under the native camera the bullet simply spawned outside the view.
            // Only placement changes here: the actor's attack, script, prefab, collision, damage and
            // VFX are untouched, and the arena's own identity and geometry are untouched.
            Vector2 wizardPoint = center + new Vector2(4f, 6f);
            Vector2 playerPoint = center + new Vector2(role == "A" ? -6f : -5f, -6f);
            player.WarpToPoint(playerPoint, false, true);
            if (!DiscoverPurpleWizardBank(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem + " scanned=" + purpleWizardBankScanned);
                WritePurpleWizardEvidence();
                yield break;
            }
            if (role == "A")
            {
                purpleWizardActor = AIActor.Spawn(purpleWizardPrefabToSpawn, wizardPoint, room,
                    false, AIActor.AwakenAnimationType.Default, false);
                if (purpleWizardActor == null || purpleWizardActor.bulletBank == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "matched purple wizard actor/bank could not be spawned");
                    WritePurpleWizardEvidence();
                    yield break;
                }
                if (purpleWizardActor.behaviorSpeculator != null) purpleWizardActor.behaviorSpeculator.enabled = false;
                if (purpleWizardActor.aiShooter != null) purpleWizardActor.aiShooter.enabled = false;
                purpleWizardActor.State = AIActor.ActorState.Normal;
                purpleWizardActor.IsGone = false;
                // The original script asks the bank for the player position, and AIBulletBank only
                // answers with a real player when the actor actually has a target: with a null
                // TargetRigidbody it falls back to a cached point or the screen centre, which would
                // make every homing measurement meaningless. The target is the live player, set the
                // same way the game's own target behaviour sets it -- no behaviour, damage or
                // collision value is changed.
                purpleWizardActor.PlayerTarget = player;
                if (purpleWizardActor.TargetRigidbody == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the spawned actor did not accept the live player as its target");
                    WritePurpleWizardEvidence();
                    yield break;
                }
                purpleWizardBank = purpleWizardActor.bulletBank;
                purpleWizardBank.OnBulletSpawned += OnPurpleWizardSpawned;
                yield return Wait("Purple wizard native source registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == purpleWizardActor) return true;
                    return false;
                }, 10f);
            }
            yield return Barrier("purple-wizard-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1); yield return new WaitForSeconds(2f);
            yield return Barrier("purple-wizard-idle");
            BeginProjectileCasePhase(2);
            purpleWizardRunning = true;
            purpleWizardStarted = Time.realtimeSinceStartup;
            // The measured window opens BEFORE the first round fires and stays open while rounds keep
            // coming: the old order ran the whole volley loop to completion and only then opened the
            // window, so the "observation" was spent on an empty arena and sampleSeconds measured
            // silence. The window is what must contain the bullets, not the other way round.
            float until = Time.realtimeSinceStartup + seconds;
            yield return Barrier("purple-wizard-observers-ready");
            int roundsKept = 0, seedRound = 0;
            int wanted = purpleWizardMotion ? 1 : Math.Max(1, requestedGroups);
            purpleWizardRequestedGroups = wanted;
            if (role == "A")
            {
                if (purpleWizardMotion)
                {
                    // Motion keeps the first volley that really contains the requested role, retrying
                    // seeds up to the contract's 32-round cap. It stays sequential because the
                    // per-tick trajectory scoring needs one uninterrupted flight at a time.
                    while (roundsKept < wanted && seedRound < PurpleWizardMaxSeeds)
                    {
                        yield return StartCoroutine(PurpleWizardRound(seedRound, 1000003 + seedRound * 7919));
                        PurpleWizardRun run = purpleWizardRuns[purpleWizardRuns.Count - 1];
                        if (PurpleWizardAcceptRound(run)) roundsKept++;
                        else Log("PURPLE-WIZARD round=" + seedRound + " did not contain " + PurpleWizardBranch
                            + "; the complete volley was recorded and discarded, next seed");
                        seedRound++;
                        // A round that did not contain the requested role is always recorded and retried,
                        // never cropped, so the retry loop is not cut short by the window either.
                        if (Time.realtimeSinceStartup < until && (roundsKept < wanted || purpleWizardMotion))
                            yield return new WaitForSeconds(1f);
                    }
                    Log("PURPLE-WIZARD motion rounds=" + roundsKept + " seeds=" + seedRound
                        + " window-remaining=" + (until - Time.realtimeSinceStartup).ToString("F3", CultureInfo.InvariantCulture));
                }
                else
                {
                    // The stress axis is the ticket's 多个 rogue 错峰瞬移: a fresh complete volley is
                    // launched every PurpleWizardStaggerSeconds and the scheduler never waits for the
                    // previous one to end. Each launch re-seeds the original randomization and keeps
                    // all three roles; a seed without the requested role is still recorded in full and
                    // only earns no acceptance. Launches stop early enough for the whole flight to
                    // stay inside the same window peer B observes.
                    float nextLaunch = Time.realtimeSinceStartup;
                    while (Time.realtimeSinceStartup < until)
                    {
                        // The capture is started without yielding: waiting for the PNG here would
                        // stall the launch cadence for up to the capture timeout and turn the
                        // stagger back into one volley at a time. Its own row is appended at request
                        // time and the file lands while this loop and the settle wait keep running.
                        if (PurpleWizardCaptureDue()) StartCoroutine(CapturePurpleWizardInFire("overlap"));
                        // Count complete requested-role volleys exactly once, as soon as their third
                        // role has really fired; this is also what stops the launch loop.
                        foreach (PurpleWizardRun running in purpleWizardRuns)
                            if (PurpleWizardFinalizeRound(running) && PurpleWizardAcceptRound(running)) roundsKept++;
                        if (roundsKept < wanted && seedRound < PurpleWizardMaxSeeds
                            && Time.realtimeSinceStartup >= nextLaunch
                            && Time.realtimeSinceStartup + PurpleWizardVolleySpanSeconds < until)
                        {
                            PurpleWizardLaunchRound(seedRound, 1000003 + seedRound * 7919);
                            seedRound++;
                            nextLaunch = Time.realtimeSinceStartup + PurpleWizardStaggerSeconds;
                        }
                        yield return null;
                    }
                    // A round that finished in the last frame is still counted; the rest are closed
                    // by their real fired roles so the evidence names them instead of dropping them.
                    foreach (PurpleWizardRun finished in purpleWizardRuns)
                        if (PurpleWizardFinalizeRound(finished) && PurpleWizardAcceptRound(finished)) roundsKept++;
                    foreach (PurpleWizardRun launchedRun in purpleWizardRuns) PurpleWizardCloseRound(launchedRun);
                    purpleWizardStressLaunched = seedRound;
                    purpleWizardStressKept = roundsKept;
                    Log("PURPLE-WIZARD stress wanted=" + wanted + " launched=" + seedRound
                        + " kept=" + roundsKept + " stagger=" + PurpleWizardStaggerSeconds
                        + " span=" + PurpleWizardVolleySpanSeconds);
                }
            }
            // The rest of the window is spent with bullets in the world, so the sampled frames really
            // describe bullets and not an empty arena. In Motion mode the window is kept full by
            // re-firing rather than by waiting on nothing. The in-fire capture burst is taken from
            // inside this loop, gated on the world really holding a projectile at the request frame:
            // a burst taken after the loop would land on the dead tail of a finished volley, which is
            // exactly the empty-arena picture this change exists to replace.
            while (Time.realtimeSinceStartup < until)
            {
                if (PurpleWizardCaptureDue())
                {
                    // CapturePurpleWizardInFire re-arms the spacing itself, at the request.
                    yield return StartCoroutine(CapturePurpleWizardInFire("tail"));
                    continue;
                }
                // A round is a blocking coroutine: it waits up to PurpleWizardRoundSeconds for the
                // three shots and every endTick. Starting one near the deadline would push the
                // volley past the window both peers measure, which is how an earlier run fired a
                // volley after B had already stopped observing. So a re-fire only starts when a
                // whole round still fits before `until`, which makes the observed span a subset of
                // the advertised one by construction.
                if (role == "A" && purpleWizardMotion
                    && (projectileCaseMap == null ? 0 : projectileCaseMap.Count) == 0
                    && seedRound < PurpleWizardMaxSeeds
                    && Time.realtimeSinceStartup + PurpleWizardRoundSeconds < until)
                {
                    yield return StartCoroutine(PurpleWizardRound(seedRound, 1000003 + seedRound * 7919));
                    PurpleWizardRun more = purpleWizardRuns[purpleWizardRuns.Count - 1];
                    if (PurpleWizardAcceptRound(more)) roundsKept++;
                    else Log("PURPLE-WIZARD round=" + seedRound + " did not contain " + PurpleWizardBranch
                        + "; the complete volley was recorded and discarded, next seed");
                    seedRound++;
                }
                yield return null;
            }
            purpleWizardObservedSeconds = Time.realtimeSinceStartup - purpleWizardStarted;
            purpleWizardVolleyCoveredWindow = purpleWizardWindowBulletFrames > 0;
            BeginProjectileCasePhase(3);
            // The measured window is closed above and the phase change stops it being extended. Every
            // launched volley must still reach its native ending before it is judged; this bounded
            // settle wait only collects that ending and is never counted as observation. Without it a
            // stress launch near the deadline could be judged while its own bullets were still alive.
            float settleUntil = Time.realtimeSinceStartup + PurpleWizardRoundSeconds;
            while (Time.realtimeSinceStartup < settleUntil)
            {
                bool settled = true;
                foreach (PurpleWizardRun settledRun in purpleWizardRuns)
                {
                    if (settledRun.shots.Count < PurpleWizardVolleyLength) settled = false;
                    foreach (PurpleWizardShot settledShot in settledRun.shots)
                        if (settledShot.endTick < 0) settled = false;
                }
                if (settled) break;
                yield return null;
            }
            // HandleDamage can return before ApplyDamage (reflection, a corpse, the player-delay flag,
            // an invulnerability frame). Every latch still open once the window has settled never
            // became a hit and is counted with the other rejections instead of being silently dropped.
            purpleWizardHitNotApplied += purpleWizardPendingHits.Count;
            purpleWizardPendingHits.Clear();
            // Every launched round has now fired its roles and reached its native ending. Re-read the
            // final shot lists (a round may have been closed before its last role arrived), accept any
            // late requested-role volley once, and take the harness verdict on this final count. A
            // launch that never produced its third role is a harness shortfall and is never turned
            // into a weaker "at least one volley" pass.
            if (role == "A")
            {
                foreach (PurpleWizardRun settledRun in purpleWizardRuns)
                {
                    settledRun.firedBranches = PurpleWizardBranchList(settledRun);
                    settledRun.targetPresent = PurpleWizardHasBranch(settledRun, PurpleWizardBranch);
                    if (settledRun.shots.Count >= PurpleWizardVolleyLength
                        && PurpleWizardAcceptRound(settledRun)) roundsKept++;
                }
                if (!purpleWizardMotion)
                {
                    purpleWizardStressKept = roundsKept;
                    Log("PURPLE-WIZARD stress settled wanted=" + wanted + " kept=" + roundsKept
                        + " launched=" + seedRound);
                }
                if (roundsKept < wanted)
                    PurpleWizardHarnessFailure("only " + roundsKept + " of " + wanted
                        + " requested complete volleys contained " + PurpleWizardBranch
                        + " within " + seedRound + " seeds; the seeds and fired branches are in the evidence");
            }
            yield return new WaitForSeconds(3f);
            ValidatePurpleWizard();
            WritePurpleWizardEvidence();
            yield return Barrier("purple-wizard-evidence");
            if (purpleWizardHarnessFailed)
                InstanceFatal(false, "FAIL_HARNESS", purpleWizardHarnessReason ?? "purple wizard harness did not produce a usable volley");
            else
                Check(purpleWizardPassed, "original WizardPurpleHomingShots1 " + PurpleWizardBranch + " observations recorded");
            yield return Barrier("purple-wizard-complete");
        }
        finally
        {
            purpleWizardRunning = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (purpleWizardBank != null) purpleWizardBank.OnBulletSpawned -= OnPurpleWizardSpawned;
            foreach (PurpleWizardShot shot in purpleWizardShots.Values)
                if (shot.projectile != null) shot.projectile.DieInAir();
            foreach (GameObject obj in purpleWizardSourceObjects)
                if (obj != null) UnityEngine.Object.Destroy(obj);
            if (purpleWizardActor != null) UnityEngine.Object.Destroy(purpleWizardActor.gameObject);
            if (adjusted && player != null && player.healthHaver != null && player.healthHaver.IsAlive)
            {
                player.healthHaver.SetHealthMaximum(maximum);
                player.healthHaver.ForceSetCurrentHealth(Mathf.Min(health, player.healthHaver.GetCurrentHealth()));
            }
            WritePurpleWizardEvidence();
        }
    }

    private int PurpleWizardIssue()
    {
        if (projectileInstanceId == PurpleWizardKnightInstanceId) return 53;
        if (projectileInstanceId == PurpleWizardMageInstanceId) return 54;
        if (projectileInstanceId == PurpleWizardBardInstanceId) return 55;
        return 56;
    }

    // Each required observation is answered in its own named group, and each group carries its own
    // verdict. A missing observation lands in purpleWizardUnobserved with the group that needed it and
    // makes the top-level verdict false: "we did not look" and "we looked and it held" are different
    // answers and are never published as the same one.
    private void PurpleWizardPublishGroups()
    {
        // The three groups that describe what was seen. `performance` is the flat checks list's own
        // frame-cost content, and it is answered from the same recorded frame series.
        foreach (string group in purpleWizardGroupOrder)
            if (!purpleWizardGroups.ContainsKey(group)) purpleWizardGroups.Add(group, new List<Dictionary<string, object>>());
        PurpleWizardGroupWindow();
        PurpleWizardGroupSync();
        PurpleWizardGroupScreen();
    }

    // C4: the window really had bullets in it, or the harness says it did not cover the volley. This
    // is a harness shortfall, not a product verdict, and it is never silently a pass.
    private void PurpleWizardGroupWindow()
    {
        string group = "performance";
        purpleWizardGroup = group;
        PurpleWizardGroup(group, purpleWizardWindowBulletFrames > 0,
            "measured window contained frames with live projectiles: " + purpleWizardWindowBulletFrames
            + " of " + purpleWizardWindowFrames + " frames, peak " + purpleWizardWindowPeakBullets);
        if (purpleWizardWindowBulletFrames == 0)
        {
            PurpleWizardUnobserved(group, "a frame with live bullets inside the measured window",
                "the window sampled " + purpleWizardWindowFrames
                + " frames and none of them had a projectile in the world, so sampleSeconds measured silence");
            PurpleWizardHarnessFailure("the measured window contained no frame with live bullets ("
                + purpleWizardWindowFrames + " frames sampled)");
        }
    }

    // C3: what the client really received, by id. Nothing here is answered by the authority's own
    // numbers: every value comes from the replica table on this peer.
    private void PurpleWizardGroupSync()
    {
        purpleWizardGroup = "peersSync";
        if (role == "A")
        {
            // The authority publishes the ids it created so the wrapper's join is unambiguous. The
            // role is named from the run itself: a mage run that printed "knight" here would be
            // mislabelling its own evidence, and the ticket requires a per-instance result.
            PurpleWizardGroup("peersSync", purpleWizardHostIds.Count > 0,
                "authority published its " + PurpleWizardRoleName + " world ids: " + purpleWizardHostIds.Count);
            if (purpleWizardHostIds.Count == 0)
                PurpleWizardUnobserved("peersSync", "the " + PurpleWizardRoleName + " world id on the authority",
                    "no recorded " + PurpleWizardRoleName + " shot carried a non-zero world id");
            return;
        }
        PurpleWizardGroup("peersSync", purpleWizardRemoteReceived > 0,
            "client received replicated projectiles in remoteProjectiles: " + purpleWizardRemoteReceived);
        PurpleWizardGroup("peersSync", purpleWizardRemoteSampled > 0,
            "at least one replica resolved a live Projectile and was sampled: " + purpleWizardRemoteSampled);
        PurpleWizardGroup("peersSync", purpleWizardRemoteReceived > 0 && purpleWizardRemoteMissingSprite == 0,
            "every sampled replica resolved a real sprite: missingSpriteSamples=" + purpleWizardRemoteMissingSprite);
        PurpleWizardGroup("peersSync", purpleWizardRemoteRendererDisabled == 0,
            "no sampled replica had a disabled renderer: disabledSamples=" + purpleWizardRemoteRendererDisabled);
        bool series = false;
        foreach (Dictionary<string, object> row in purpleWizardRemoteRows)
            if (((List<Dictionary<string, object>>)row["positions"]).Count > 1) series = true;
        PurpleWizardGroup("peersSync", series, "at least one replica has a non-empty per-tick trajectory series");
        PurpleWizardGroup("peersSync", purpleWizardRemoteOnScreen > 0,
            "at least one replica was inside the camera viewport: onScreenSamples=" + purpleWizardRemoteOnScreen);
        if (purpleWizardRemoteReceived == 0)
            PurpleWizardUnobserved("peersSync", "a replicated projectile received on the client",
                "remoteProjectiles was empty for the whole window, so no received bullet was ever validated");
        if (purpleWizardRemoteSampled == 0)
            PurpleWizardUnobserved("peersSync", "a replica whose Projectile really existed",
                "every received replica had a null or destroyed Projectile, which is a not-observed state");
        // #56 P4: an id list that refused replicas is a truncated list, and a truncated list cannot
        // answer whether the client received every host id. It is published as an uncovered item (no
        // verdict) instead of being read as "everything was received"; the bound now sits above the
        // observed peak, so this only fires if a future run really outgrows it.
        if (purpleWizardRemoteIdCapDroppedIds.Count > 0)
            PurpleWizardUncovered("the client's complete received-id set",
                purpleWizardRemoteIdCapDroppedIds.Count + " distinct replicated id(s) were refused by "
                + "PurpleWizardRemoteMaximumIds (" + PurpleWizardRemoteMaximumIds
                + "), so remoteProjectiles is a truncated list and cannot answer whether the client"
                + " received every host id");
        if (purpleWizardRemoteOnScreen == 0)
            PurpleWizardUnobserved("peersSync", "a received replica seen inside the viewport",
                "no replica projected inside the camera rectangle at any sampled frame");
    }

    // C1/C8: the real screen evidence and the real picture, per peer, both of them named and neither
    // one standing in for the other.
    private void PurpleWizardGroupScreen()
    {
        purpleWizardGroup = "screenVisible";
        bool shotOnScreen = false, cameraRead = false;
        int childrenOnScreen = 0, childrenSeen = 0;
        foreach (PurpleWizardShot shot in purpleWizardShots.Values)
        {
            if (shot.cameraSampled) cameraRead = true;
            if (shot.onScreenSamples > 0) shotOnScreen = true;
            foreach (PurpleWizardChild child in shot.children)
                if (child.screenSamples > 0) { childrenSeen++; if (child.onScreenSamples > 0) childrenOnScreen++; }
        }
        if (role == "A")
        {
            PurpleWizardGroup("screenVisible", shotOnScreen,
                "the requested-role bullet projected inside the camera rectangle on at least one sampled frame");
            if (!shotOnScreen)
                PurpleWizardUnobserved("screenVisible", "a " + PurpleWizardRoleName + " bullet inside the camera viewport",
                    "no sampled frame put the bullet's centre inside the viewport rectangle, so the run "
                    + "cannot claim the bullet was ever on screen");
            PurpleWizardGroup("screenVisible", cameraRead, "the shader camera was readable while sampling");
            if (!cameraRead)
                PurpleWizardUnobserved("screenVisible", "a readable main camera",
                    "GameManager.MainCameraController.Camera was unavailable for the whole window");
            // The mage's own children get the same treatment as the body bullet, but only when this
            // branch actually has children, so the other three tickets are not judged on them.
            if (childrenSeen > 0)
                PurpleWizardGroup("screenVisible", childrenOnScreen > 0,
                    "an original mage_fireball child projected inside the camera rectangle: "
                    + childrenOnScreen + " of " + childrenSeen + " sampled children");
        }
        bool landed = false;
        foreach (Dictionary<string, object> row in purpleWizardInFireCaptures)
            if ((bool)row["landed"]) landed = true;
        PurpleWizardGroup("screenVisible", landed, "an in-fire screenshot landed on disk on this peer");
        if (!landed)
            PurpleWizardUnobserved("screenVisible", "an in-fire screenshot on peer " + role,
                purpleWizardCaptureRequested
                    ? "a capture was requested while bullets were alive but no non-empty PNG appeared within the timeout"
                    : "no capture was ever requested: no frame in the window had a live projectile to photograph");
        if (purpleWizardCaptureFailed > 0)
            PurpleWizardUnobserved("screenVisible", "every requested capture landed",
                purpleWizardCaptureFailed + " capture request(s) never produced a non-empty file");
        // The whole-room camera fixture is what makes the bullet fit the frame at all. If it never
        // owned the camera, the picture is a native-zoom one that cannot show the lane, and that is
        // said out loud instead of being read as a product result.
        if (purpleWizardSawRoomCameraCertificate)
            PurpleWizardGroup("screenVisible", purpleWizardCameraFixtureFrames > 0,
                "the room camera fixture owned the camera while the volley ran: fixtureFrames="
                + purpleWizardCameraFixtureFrames + " nativeFrames=" + purpleWizardCameraNativeFrames);
        if (purpleWizardSawRoomCameraCertificate && purpleWizardCameraFixtureFrames == 0)
            PurpleWizardUnobserved("screenVisible", "the whole-room camera fixture posed the camera",
                "the fixture was enabled but never owned the camera during the window ("
                + purpleWizardCameraNativeFrames + " frames stayed native), so the picture is a native-zoom "
                + "view that cannot contain the whole lane");
    }

    private void ValidatePurpleWizard()
    {
        string branch = PurpleWizardBranch;
        if (branch == null)
        {
            PurpleWizardHarnessFailure("requested branch is not one of knight/mage/bard/rogue");
            purpleWizardValidated = true;
            return;
        }
        List<PurpleWizardRun> kept = new List<PurpleWizardRun>();
        foreach (PurpleWizardRun run in purpleWizardRuns) if (run.targetPresent) kept.Add(run);
        // The ticket's stress condition is multiple rogues teleporting at staggered times. The event
        // stamps are read from the real OnTeleport calls of the complete rounds this peer recorded;
        // the spread is measured here and judged below, never inferred from the launch schedule.
        List<float> teleportTimes = new List<float>();
        foreach (PurpleWizardRun measured in kept)
            foreach (PurpleWizardShot measuredShot in measured.shots)
                if (measuredShot.branch == branch)
                    foreach (float at in measuredShot.teleportTimes) teleportTimes.Add(at);
        teleportTimes.Sort();
        purpleWizardStressTeleportTimes = teleportTimes;
        purpleWizardStressTeleportEvents = teleportTimes.Count;
        purpleWizardStressTeleportSpreadSeconds = teleportTimes.Count < 2 ? 0f
            : teleportTimes[teleportTimes.Count - 1] - teleportTimes[0];
        // C3: the authority's own knight world ids, published top-level so the wrapper can join without
        // having to reconstruct which runs counted.
        purpleWizardHostIds.Clear();
        foreach (PurpleWizardRun run in purpleWizardRuns)
            foreach (PurpleWizardShot shot in run.shots)
                if (shot.branch == branch && shot.worldId != 0 && !purpleWizardHostIds.Contains(shot.worldId))
                    purpleWizardHostIds.Add(shot.worldId);
        purpleWizardGroup = "objectExists";
        // purpleWizardRuns is filled only by PurpleWizardRound, which only the authority runs, so a
        // client has no local volley by construction. Demanding one on the client would fail it here
        // and it would never reach its own branch below.
        PurpleWizardCheck(role != "A" || kept.Count > 0, "at least one complete original volley contained " + branch);
        PurpleWizardCheck(projectileCaseFrameDrops == 0, "bounded frame series has no dropped rows");
        PurpleWizardCheck(role != "A" || purpleWizardUnbound == 0, "every native spawn belonged to a recorded round");
        PurpleWizardCheck(purpleWizardDuplicates == 0, "no bullet was recorded twice");
        if (role == "B")
        {
            // The client must not execute its own randomized copy of the root script.
            PurpleWizardCheck(purpleWizardSources.Count == 0 && purpleWizardShots.Count == 0,
                "client does not execute another random original root");
            // The client owes a real landing ONLY where the ticket asks for one. #54 is about the mage
            // bullet actually hitting a player, and a client that never sees it land has not observed
            // that; it is checked through the replica it actually holds (PurpleWizardValidateMageHits,
            // role B branch), with the role binding of the id done by the wrapper's cross-peer join.
            // The other three tickets do not make a hit their acceptance point -- the original rogue
            // bullet, for one, legitimately expires in the air without touching the player (native #56
            // run: teleported once, ended DieInAir, zero hits on BOTH peers). Demanding a hit here for
            // every branch would fail a correct rogue flight for a mage-only requirement.
            if (PurpleWizardHitIsTicketRequirement) PurpleWizardValidateMageHits(" end of run on peer B");
            PurpleWizardPublishGroups();
            purpleWizardValidated = true;
            purpleWizardPassed = PurpleWizardAllChecks();
            return;
        }
        if (kept.Count == 0)
        {
            PurpleWizardHarnessFailure("all " + purpleWizardSeedsTried + " recorded seeds fired without " + branch
                + "; the seeds and fired branches are in the evidence");
            purpleWizardValidated = true;
            return;
        }
        foreach (PurpleWizardRun run in kept)
        {
            PurpleWizardCheck(run.shots.Count == PurpleWizardVolleyLength,
                "complete original volley of three roles, round " + run.round);
            foreach (PurpleWizardShot shot in run.shots)
                if (shot.branch == branch) PurpleWizardValidateTarget(shot, run);
        }
        // The stress axis must really be the ticket's overlapping condition, not N sequential volleys
        // wearing the same label: more than one rogue alive at the same instant, and the real teleport
        // events staggered in time rather than one per closed window. Only the authority keeps shot
        // records, so this is judged where those records exist.
        if (!purpleWizardMotion && branch == "rogue")
        {
            PurpleWizardCheck(purpleWizardStressKept >= 2,
                "at least two complete original volleys containing the rogue role overlapped the window: "
                + purpleWizardStressKept + " kept of " + purpleWizardStressLaunched + " launched");
            PurpleWizardCheck(purpleWizardStressPeakLiveRogue >= 2,
                "at least two rogue bullets were alive at the same instant: peak "
                + purpleWizardStressPeakLiveRogue);
            PurpleWizardCheck(purpleWizardStressTeleportEvents >= 2
                && purpleWizardStressTeleportSpreadSeconds >= .25f,
                "the overlapping rogues really teleported at staggered times: "
                + purpleWizardStressTeleportEvents + " teleports spanning "
                + purpleWizardStressTeleportSpreadSeconds + " seconds");
        }
        PurpleWizardPublishGroups();
        purpleWizardValidated = true;
        purpleWizardPassed = PurpleWizardAllChecks();
    }

    private bool PurpleWizardAllChecks()
    {
        if (purpleWizardHarnessFailed) return false;
        // An unobserved required observation is not a pass. It is named in the evidence and it makes
        // the verdict false, exactly like a failed check, so a run that never looked can never pass.
        if (purpleWizardUnobserved.Count > 0) return false;
        // An uncovered boundary is not a pass either. The ticket names the behaviour, the arena did
        // not produce it, so the verdict is false and the run is reported as incomplete instead of
        // quietly dropping the assertion. It remains distinct from a failed check and from a harness
        // failure, so the report can still say which one happened.
        if (purpleWizardUncovered) return false;
        foreach (Dictionary<string, object> item in purpleWizardChecks) if (!(bool)item["passed"]) return false;
        foreach (string group in purpleWizardGroupOrder)
        {
            List<Dictionary<string, object>> checks;
            if (!purpleWizardGroups.TryGetValue(group, out checks)) return false;
            foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) return false;
        }
        return true;
    }

    private Dictionary<string, object> PurpleWizardGroupRow(string group)
    {
        List<Dictionary<string, object>> checks;
        if (!purpleWizardGroups.TryGetValue(group, out checks)) checks = new List<Dictionary<string, object>>();
        bool passed = checks.Count > 0;
        foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) passed = false;
        // A group whose every required observation was merely absent is not true either. An
        // unobserved item names its group directly; an uncovered item records the group it was
        // raised inside, because the ticket demanded that behaviour and this run did not produce it.
        foreach (string item in purpleWizardUnobserved)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        foreach (string item in purpleWizardUncoveredGroups)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        return ChancebulonObject("passed", passed, "checks", checks);
    }

    // Per-ticket acceptance. The four tickets share this file's scaffolding, not their verdicts.
    private void PurpleWizardValidateTarget(PurpleWizardShot shot, PurpleWizardRun run)
    {
        string tag = " round " + run.round + " ordinal " + shot.ordinal;
        PurpleWizardCheck(shot.prefab != null && shot.sprite != null && shot.width > 0f && shot.height > 0f
            && shot.rendererEnabled, "original resource with dimensions and an enabled renderer" + tag);
        PurpleWizardCheck(shot.damage > 0f && shot.hitsPlayer, "normal damage and player collision" + tag);
        PurpleWizardCheck(shot.bankKey == PurpleWizardBranch, "bank key is the requested role" + tag);
        PurpleWizardCheck(shot.endTick >= 0, "native termination observed" + tag);
        // Both roles need a non-zero world id: the authority publishes it, but it is the client that
        // reads the id back out of the replicated map, so a client seeing zero is the louder defect.
        PurpleWizardCheck(shot.worldId != 0, "native world id assigned" + tag);
        float offset = PurpleWizardHorizontalOffset == null || shot.bullet == null ? float.NaN
            : (float)PurpleWizardHorizontalOffset.GetValue(shot.bullet);
        if (shot.branch == "knight")
        {
            PurpleWizardCheck(Math.Abs(offset - 1.5f) < .001f, "KnightBullet horizontalOffset 1.5" + tag);
            if (purpleWizardMotion) PurpleWizardValidateKnight(shot, tag);
        }
        else if (shot.branch == "mage")
        {
            PurpleWizardCheck(Math.Abs(offset - .5f) < .001f, "MageBullet horizontalOffset 0.5" + tag);
            // The child emission is a script event, not a sampling window, so it is held to the same
            // standard under the stress load as under the motion run. Only the speed ramp and the
            // fire-animation-to-child pairing depend on the per-tick samples.
            PurpleWizardValidateMageChildren(shot, tag);
            if (purpleWizardMotion) PurpleWizardValidateMage(shot, tag);
        }
        else if (shot.branch == "bard")
        {
            PurpleWizardCheck(Math.Abs(offset + 1f) < .001f, "BardBullet horizontalOffset -1" + tag);
            PurpleWizardCheck(shot.hasBounceModifier, "BounceProjModifier mounted on the real projectile" + tag);
            // The modifier was mounted and never drove: that is a fact of the real flight, not a
            // sampled measurement, so it is asserted under load as well.
            PurpleWizardCheck(shot.teleports == 0, "no teleport modifier drive on the bard bullet" + tag);
            if (purpleWizardMotion) PurpleWizardValidateBard(shot, tag);
        }
        else if (shot.branch == "rogue")
        {
            PurpleWizardCheck(Math.Abs(offset + 2f) < .001f, "RogueBullet horizontalOffset -2" + tag);
            PurpleWizardCheck(!shot.teleportEnabledAtSpawn, "TeleportProjModifier disabled at spawn" + tag);
            // The teleport is this ticket's native behaviour, so it is judged in every measurement
            // mode. A Performance run samples the rogue's own per-tick rows (PurpleWizardAfterTick),
            // which is what lets the same criteria run there instead of being skipped.
            PurpleWizardValidateRogue(shot, tag);
        }
    }

    // Sample ticks: Bullet.DoTick runs the script task FIRST and increments Tick afterwards, and
    // PurpleWizardAfterTick is a postfix on DoTick, so a sample at tick N already reflects the script
    // state after the N-th DoTick. Wait(60) returns 60 and Task.Tick then stores m_wait = 60 - 1, so
    // the script is idle for samples 1..60 and resumes on sample 61. Every "after the wait" assertion
    // therefore samples 61 and every "before the wait" assertion samples 60.
    private void PurpleWizardValidateKnight(PurpleWizardShot shot, string tag)
    {
        PurpleWizardSample before = PurpleWizardAt(shot, 60), after = PurpleWizardAt(shot, 61);
        PurpleWizardCheck(before != null && Math.Abs(before.speed - 1f) < .01f, "speed 1 before the 60-tick wait" + tag);
        PurpleWizardCheck(after != null && Math.Abs(after.speed - 7f) < .01f, "speed 7 after the 60-tick wait" + tag);
        // KnightBullet turns with a 3-degree-per-tick cap, so the observed turn can be smaller but must
        // never exceed it. Only the comparison count makes the assertion meaningful: with no pair to
        // compare, the initialized worstTurn of 0 would pass the check without observing anything.
        float worstTurn = 0f;
        int turnPairs = 0;
        for (int i = 1; i < shot.motion.Count; i++)
        {
            PurpleWizardSample a = shot.motion[i - 1], b = shot.motion[i];
            if (b.tick < 62) continue;
            worstTurn = Mathf.Max(worstTurn, Mathf.Abs(Mathf.DeltaAngle(a.direction, b.direction)));
            turnPairs++;
        }
        if (turnPairs == 0)
            PurpleWizardUncovered("at most 3 degrees of turn per tick" + tag,
                "no consecutive sample pair both after the 60-tick wait was recorded");
        else
            PurpleWizardCheck(worstTurn <= 3f + .01f, "at most 3 degrees of turn per tick" + tag);
        // A 3-degree-per-tick cap means the heading error against the offset aim line shrinks by at
        // most 3 degrees per tick, so within one turn period it has converged to the cap.
        float tracking = PurpleWizardMinOffsetError(shot, 62, 120);
        PurpleWizardCheck(tracking >= 0f && tracking <= 3f + .01f,
            "observed heading converged to the horizontalOffset 1.5 aim heading within one turn period" + tag);
        // The original zeroes the lateral term of OffsetAimDirection once the player is closer than
        // |horizontalOffset| * 2 (3 units for the knight); the offsetError is built from that same
        // lateral term, so below the threshold the two aims coincide and the error must fall to no
        // worse than the best it reached while the term was still active. The original does NOT promise
        // that the plain heading error itself collapses to 3 degrees there: KnightBullet turns at most
        // 3 degrees per tick, so a moving player leaves a larger residual. The assertion is the
        // contract's existential one, so the best close sample is compared, not an arbitrary one.
        // The classification uses the SAME target point the offsetError is built from (the bullet's own
        // BulletManager.PlayerPosition, exactly what PurpleWizardOffsetError subtracts), not the
        // fixture's unrelated player rigidbody: with two different measures a sample could be "close" by
        // one and outside the 3-unit threshold by the other, and the comparison would be meaningless by
        // construction. A non-finite measurement is not a false product comparison: it is counted as an
        // unusable measurement and named as unobserved.
        float closeBest = float.NaN;
        float farBest = float.NaN;
        bool sawClose = false, sawFar = false, sawUnusable = false;
        foreach (PurpleWizardSample sample in shot.motion)
        {
            float distance = sample.targetDistance;
            if (!PurpleWizardFinite(distance) || !PurpleWizardFinite(sample.offsetError))
            {
                sawUnusable = true;
                continue;
            }
            if (distance < 3f)
            {
                sawClose = true;
                if (float.IsNaN(closeBest) || Math.Abs(sample.offsetError) < Math.Abs(closeBest))
                    closeBest = sample.offsetError;
                continue;
            }
            sawFar = true;
            if (float.IsNaN(farBest) || Math.Abs(sample.offsetError) < Math.Abs(farBest)) farBest = sample.offsetError;
        }
        if (sawUnusable)
            PurpleWizardUnobserved("objectExists", "a finite player distance and offset error" + tag,
                "at least one sample carried a non-finite measurement, so it could not classify that sample; "
                + "nonFiniteMeasurements=" + purpleWizardNonFiniteMeasurements);
        if (!sawClose || !sawFar || float.IsNaN(closeBest) || float.IsNaN(farBest))
            PurpleWizardUncovered("lateral offset cancels close to the player" + tag,
                "no sample below |horizontalOffset|*2 (3) distance to the bullet manager's own player target "
                + "was observed, or none above it");
        else
            PurpleWizardCheck(Math.Abs(closeBest) <= Math.Abs(farBest) + .01f,
                "lateral offset cancels close to the player" + tag);
    }

    // The child emission itself: three real children, their resources, their muzzle offsets and the
    // exact ShotCooldown spacing. Everything here is read off the real Fire call, so it is asserted
    // in every measurement mode and never weakened by the sampling load.
    private void PurpleWizardValidateMageChildren(PurpleWizardShot shot, string tag)
    {
        List<PurpleWizardChild> balls = shot.children;
        PurpleWizardCheck(balls.Count == 3, "exactly three original mage_fireball children" + tag);
        for (int i = 0; i < balls.Count; i++)
        {
            PurpleWizardCheck(balls[i].prefab != null && balls[i].sprite != null && balls[i].rendererEnabled,
                "child " + i + " real resource with an enabled renderer" + tag);
            PurpleWizardCheck(balls[i].damage > 0f && balls[i].hitsPlayer, "child " + i + " normal damage/collision" + tag);
            // The original passes Offset(PixelToUnit(num2 * 5, 12)): five pixels to either side and
            // twelve pixels up. PixelToUnit divides by 16.
            PurpleWizardCheck(Math.Abs(Math.Abs(balls[i].pixelOffsetX) - 5f) < .01f,
                "child " + i + " pixel offset x is +/-5" + tag);
            PurpleWizardCheck(Math.Abs(balls[i].pixelOffsetY - 12f) < .01f,
                "child " + i + " pixel offset y is 12" + tag);
            PurpleWizardCheck(balls[i].worldId != 0, "child " + i + " carries its own replicated world id" + tag);
        }
        // The ticket's 核父子ID: each child must be its own replicated entity, so the three children
        // are pairwise distinct and none of them reuses the parent's own id.
        bool childIdsDistinct = balls.Count > 0;
        for (int i = 0; i < balls.Count; i++)
        {
            if (balls[i].worldId == 0 || balls[i].worldId == shot.worldId) childIdsDistinct = false;
            for (int j = i + 1; j < balls.Count; j++)
                if (balls[i].worldId == balls[j].worldId) childIdsDistinct = false;
        }
        PurpleWizardCheck(childIdsDistinct,
            "child world ids are distinct from each other and from the parent" + tag);
        // The child tick is read straight from parent.bullet.Tick inside the Fire prefix, not taken
        // from a motion sample, so there is no sampling error to absorb: MageBullet decrements the same
        // cooldown once per script tick, which makes the gap exactly ShotCooldown = 60.
        for (int i = 1; i < balls.Count; i++)
            PurpleWizardCheck(balls[i].tick - balls[i - 1].tick == 60,
                "child " + i + " fired exactly one ShotCooldown after the previous" + tag);
    }

    // The parts that need the per-tick samples: the pre-fire animation pairing and the speed ramp.
    private void PurpleWizardValidateMage(PurpleWizardShot shot, string tag)
    {
        List<PurpleWizardChild> balls = shot.children;
        PurpleWizardSample slow = PurpleWizardAt(shot, 61);
        PurpleWizardCheck(slow != null && Math.Abs(slow.speed - 2f) < .01f, "speed 2 after the 60-tick wait" + tag);
        // Speed 7 is set only after the third child and one more full 60-tick cooldown has elapsed
        // (shotsFired == 3 && cooldown > 0, then cooldown counts 60 down to 0). Anchoring the sample to
        // the third child's own tick keeps a sample taken during an earlier, unrelated phase from
        // satisfying "after the third child" without the extra cooldown ever having run.
        PurpleWizardChild third = balls.Count == 0 ? null : balls[balls.Count - 1];
        PurpleWizardSample fast = null;
        if (third != null)
            foreach (PurpleWizardSample sample in shot.motion)
                if (Math.Abs(sample.speed - 7f) < .01f) { fast = sample; break; }
        PurpleWizardCheck(fast != null && third != null
            && fast.tick >= third.tick + 60 && fast.tick <= third.tick + 62,
            "speed 7 exactly one ShotCooldown after the third child" + tag);
        // #54's fire动画: the original plays the fire clip once per child, 12 ticks before firing it.
        // The tick is read from the script's own Play call, so the assertion compares two
        // independently recorded quantities; it is never answered by the clip name appearing in the
        // source. Only the authority is judged: the product disables every MonoBehaviour on a replica
        // except Projectile/SpeculativeRigidbody/tk2dBaseSprite (src/EtgMultiplayerProjectiles.cs
        // CreateRemoteProjectile), which includes tk2dSpriteAnimator, so the client's bullets have no
        // running animator and cannot play the clip at all. That is a property of the replica path,
        // stated here rather than silently skipped.
        if (role != "A") { }
        else if (shot.fireAnimationCount == 0)
            PurpleWizardUncovered("the original fire animation plays before each child" + tag,
                "the script never called Play('" + PurpleWizardFireClip + "'), so no pre-fire animation was observed");
        else
        {
            PurpleWizardCheck(shot.fireAnimationCount == PurpleWizardVolleyLength,
                "the fire animation started once per child: " + shot.fireAnimationCount + tag);
            PurpleWizardCheck(shot.fireAnimationClip == PurpleWizardFireClip,
                "the observed clip is the original's own fire clip: " + shot.fireAnimationClip + tag);
            for (int i = 0; i < balls.Count && i < shot.fireAnimationTicks.Count; i++)
                PurpleWizardCheck(balls[i].tick - shot.fireAnimationTicks[i] == 12,
                    "child " + i + " was fired exactly 12 ticks after its fire animation" + tag);
        }
        PurpleWizardValidateMageHits(tag);
    }

    // The authority keys a hit by the round that fired it, so an earlier round's mage bullet cannot
    // answer for this volley. A hit whose bullet is not in any recorded round is not a pass.
    // Mage CHILDREN count: they are the bullets that actually fly and hit, and PurpleWizardChild
    // records their real world ids beside the parent's, so a child hit must resolve to its own round.
    private bool PurpleWizardHitBelongsToCurrentRound(PurpleWizardHit hit)
    {
        if (hit == null) return false;
        foreach (PurpleWizardRun run in purpleWizardRuns)
        {
            if (run.round != hit.round) continue;
            foreach (PurpleWizardShot shot in run.shots)
            {
                if (shot.worldId == hit.worldId) return true;
                foreach (PurpleWizardChild child in shot.children)
                    if (child.worldId == hit.worldId) return true;
            }
        }
        return false;
    }

    // #54's 实际命中: a real hit is the game's own damage landing on a player, not the collision
    // configuration checked on the resource above.
    //
    // On the authority the hit is keyed by the projectile's own story branch AND by the round that
    // fired it, so neither another role's bullet nor an earlier round's bullet can answer for this
    // volley. On the client the branch is not knowable locally (its map holds knight, mage and rogue
    // replicas alike); what the client owes is that a real replica it received actually landed, with
    // the world id published per hit so the wrapper can bind that id to the authority's mage ids. It
    // never claims a branch of its own, which is exactly what the first native #54 run proved matters
    // (client ids 15 and 26 were knight bullets and had been published as branch "mage").
    private void PurpleWizardValidateMageHits(string tag)
    {
        bool hit = false;
        if (role == "A")
        {
            foreach (PurpleWizardHit observed in purpleWizardHits)
            {
                if (observed.count <= 0 || observed.peer != role) continue;
                if (!PurpleWizardHitBelongsToCurrentRound(observed)) continue;
                if (observed.branch != "mage") continue;
                hit = true;
            }
        }
        else
        {
            foreach (PurpleWizardHit observed in purpleWizardHits)
            {
                if (observed.count <= 0 || observed.peer != role) continue;
                if (!PurpleWizardHitIsMagicReplica(observed)) continue;
                hit = true;
            }
        }
        if (!hit)
            PurpleWizardUncovered("a real hit by this volley on a player" + tag,
                "no " + PurpleWizardRoleName + " projectile of this volley applied damage to the player on peer " + role);
    }

    // Whether a client hit is a hit by a projectile this peer really received, bound by IDENTITY
    // rather than by a branch label:
    //   - the client keeps no shot records, so the only identity it has is the replica the product
    //     actually created for that world id (CreateRemoteProjectile pushes state.spriteId onto
    //     projectile.sprite.spriteId, and the driver records the live spriteId in the replica row);
    //   - the certificate is that the game really materialised the replicated resource: a replica
    //     whose sprite never resolved, or whose renderer was never on, is not a projectile this peer
    //     can stand behind.
    // It stops there on purpose. The peer's map holds knight, mage and rogue replicas alike, so this
    // predicate cannot and does not claim the branch; the branch binding is the wrapper's cross-peer
    // join of the published world ids against the authority's mage ids.
    private bool PurpleWizardHitIsMagicReplica(PurpleWizardHit hit)
    {
        if (hit == null || hit.worldId == 0) return false;

        // Authority: it owns the shot records, so the mage bullets' own sprite ids are the reference
        // set and the comparison is a genuine identity match.
        if (role == "A")
        {
            int spriteId = -1;
            List<int> magicIds = new List<int>();
            foreach (PurpleWizardRun run in purpleWizardRuns)
                foreach (PurpleWizardShot shot in run.shots)
                {
                    if (shot.branch != "mage") continue;
                    if (shot.worldId == hit.worldId) spriteId = shot.spriteId;
                    if (shot.spriteId > 0) magicIds.Add(shot.spriteId);
                    foreach (PurpleWizardChild child in shot.children)
                    {
                        if (child.worldId == hit.worldId && child.spriteId > 0) spriteId = child.spriteId;
                        if (child.spriteId > 0) magicIds.Add(child.spriteId);
                    }
                }
            return spriteId >= 0 && magicIds.Contains(spriteId);
        }

        // Client: it keeps no shot records, so the only identity it has is the replica the product
        // actually created for that id. The certificate is that the game really materialised the
        // replicated resource: a replica whose sprite was never resolved, or whose renderer was never
        // on, is not a mage projectile this peer can stand behind. The client's own map contains only
        // the branch this harness fired (the driver asserts it never runs a local root script of its
        // own), so this is a real identity binding rather than the requested-branch label.
        // A hit on this peer may only be offered as evidence when the peer really holds the replicated
        // projectile under that world id and the game really materialised its resource. Which of the
        // authority's three roles that id belongs to is NOT knowable here - the client's map contains
        // knight, mage and rogue replicas alike - so this predicate deliberately stops at "the replica
        // exists and is real". The role binding is the wrapper's cross-peer join of the published
        // world ids against the authority's mage ids; every hit's worldId is published per row so that
        // join has something to bind. Reporting the peer's own row as proof of branch would be exactly
        // the fabrication the native #54 run exposed (ids 15 and 26 were knight bullets).
        foreach (Dictionary<string, object> row in purpleWizardRemoteRows)
            if ((uint)row["id"] == hit.worldId)
            {
                object value;
                int spriteId = row.TryGetValue("spriteId", out value) && value != null
                    ? Convert.ToInt32(value, CultureInfo.InvariantCulture) : -1;
                bool enabled = row.TryGetValue("rendererEnabled", out value) && value is bool && (bool)value;
                int missingSprite = row.TryGetValue("missingSpriteSamples", out value) && value != null
                    ? Convert.ToInt32(value, CultureInfo.InvariantCulture) : 1;
                return spriteId >= 0 && enabled && missingSprite == 0;
            }
        return false;
    }

    private void PurpleWizardValidateBard(PurpleWizardShot shot, string tag)
    {
        PurpleWizardSample after = PurpleWizardAt(shot, 61);
        PurpleWizardCheck(after != null && Math.Abs(after.speed - 7f) < .01f, "speed 7 after the 60-tick wait" + tag);
        // "the bard bullet never drove the teleport modifier" is asserted once, unconditionally, in
        // PurpleWizardValidateTarget: it is a fact of the real flight rather than a sampled
        // measurement, so it must hold under the stress load too and is not repeated here.
        if (shot.bounces == 0)
        {
            // The modifier is mounted but the original never bounced on this flight; the ramp is
            // reported as uncovered, never answered by a synthetic bounce or a weaker substitute.
            PurpleWizardUncovered("turn within the post-bounce ramp" + tag,
                "the bard bullet never bounced inside this arena, so no tick after a bounce was observed");
            return;
        }
        int first = shot.firstBounceTick;
        // The original ramps its per-tick turn cap from 0 back to 3 over 60 ticks after a bounce. The
        // cap is derived from the observable elapsed ticks, not from the private timer: the script
        // reads the timer and then decrements it in the same tick, so a post-tick read would be one
        // tick late and could turn a correct ramp into a false failure. With timer set to 60 at the
        // bounce and decremented once per tick, the cap on the k-th tick after the bounce is
        // (int)Lerp(0,3,1 - timer/60) with timer = 60-(k-1), i.e. 0 for k=1..20, 1 for k=21..40,
        // 2 for k=41..60 and 3 from k=61 on. ChangeDirection's maxFrameDelta is a symmetric clamp
        // (Direction.GetDirection clamps to [-delta, +delta]), so this is a per-tick bound on how far
        // the bullet MAY turn, never a turn it must make: an already-aligned bullet legitimately
        // turns 0 degrees for the whole window, and only the bound is asserted.
        // The window starts at k=1, not k=2: the bounce fires from inside the script's own Wait(1),
        // so the tick the bounce is recorded on belongs to the k=0 turn (already made under the
        // unramped cap of 3) and every tick from k=1 on is capped. Skipping k=1 would leave the
        // tightest cap in the whole ramp unenforced. It runs to the end of the flight, so the tick
        // where the cap returns to 3 (k=61) is covered too rather than silently abandoned.
        // Only the FIRST bounce window is asserted; each later bounce repeats the same ramp and only
        // the first is guaranteed to have room inside the flight.
        int turnPairs = 0;
        for (int i = 1; i < shot.motion.Count; i++)
        {
            PurpleWizardSample a = shot.motion[i - 1], b = shot.motion[i];
            int k = b.tick - first;
            if (k < 1) continue;
            float cap = PurpleWizardTurnCap(shot, b.tick);
            float turn = Mathf.Abs(Mathf.DeltaAngle(a.direction, b.direction));
            PurpleWizardCheck(turn <= cap + .01f,
                "turn within the post-bounce ramp (cap " + cap + ", observed " + turn + ") at tick "
                + k + " after the bounce" + tag);
            turnPairs++;
        }
        // An empty loop is not a satisfied bound: with no pair to compare the bullet can have turned
        // arbitrarily on every tick and the check above would never run.
        if (turnPairs == 0)
            PurpleWizardUncovered("turn within the post-bounce ramp" + tag,
                "no consecutive sample pair after the bounce at tick " + first
                + " was recorded, so no post-bounce turn was ever compared against its cap");
    }

    private void PurpleWizardValidateRogue(PurpleWizardShot shot, string tag)
    {
        PurpleWizardSample after = PurpleWizardAt(shot, 61);
        PurpleWizardCheck(after != null && after.teleportEnabled, "TeleportProjModifier enabled after the 60-tick wait" + tag);
        PurpleWizardCheck(after != null && Math.Abs(after.speed - 7f) < .01f, "speed 7 after the 60-tick wait" + tag);
        PurpleWizardCheck(after == null || PurpleWizardFirstEnabledTick(shot) >= 61,
            "TeleportProjModifier stayed disabled through the first 60 ticks" + tag);
        if (shot.teleports == 0)
        {
            // Whether a teleport happens at all is decided by the real prefab's own TeleportProjModifier
            // values (numTeleports, trigger, minAngleToTeleport/distToTeleport), which this fixture
            // does not set and must not fabricate. Zero teleports is therefore an unobserved original
            // behaviour, never a pass by omission.
            PurpleWizardUncovered("the original lifetime ends within 80 ticks of the teleport" + tag,
                "the rogue bullet never teleported inside this arena, so the lifetime clamp was never reset");
            PurpleWizardUncovered("the teleport jump geometry" + tag,
                "the rogue bullet never teleported inside this arena, so no jump was observed");
            return;
        }
        // The jump itself is the observable consequence of the modifier: DoTeleport moves the transform
        // to GetTeleportPosition() (m_startingPos for BackToSpawn, a point behind the target for
        // BehindTarget) and then SendInDirection re-aims the projectile at the target. Comparing a jump
        // against a synthetic destination would fabricate a trajectory, so what is asserted is the
        // product's own definition of a jump: the tick-over-tick step at the teleport tick must be
        // strictly larger than any ordinary step on that flight, and the heading must have been reset
        // toward the target (the offset aim heading) rather than merely drifting under the 3-degree cap.
        //
        // The step is the one that STARTS at the teleport tick. TeleportProjModifier fires OnTeleport
        // from DoTeleport, which runs before the transform is advanced for that tick, so sampling at
        // tick N still sees the pre-jump position and the displacement only shows up in the pair
        // (N -> N+1). Reading the pair that ENDS at N measures the ordinary step just before the jump
        // and would fail on a real teleport; the native #56 run proved exactly that (0.117 vs 8.406).
        int jumpIndex = -1;
        for (int i = 1; i < shot.motion.Count; i++)
            if (shot.motion[i - 1].tick == shot.lastTeleportTick) { jumpIndex = i; break; }
        if (jumpIndex < 1)
        {
            PurpleWizardUncovered("the teleport jump geometry" + tag,
                "the modifier reported a teleport at tick " + shot.lastTeleportTick
                + " but no motion pair starting at that tick was recorded");
        }
        else
        {
            PurpleWizardSample jump = shot.motion[jumpIndex];
            float jumpStep = Vector2.Distance(
                new Vector2(shot.motion[jumpIndex - 1].x, shot.motion[jumpIndex - 1].y),
                new Vector2(jump.x, jump.y));
            float ordinary = 0f;
            int ordinaryPairs = 0;
            for (int i = 1; i < shot.motion.Count; i++)
            {
                if (i == jumpIndex) continue;
                float step = Vector2.Distance(
                    new Vector2(shot.motion[i - 1].x, shot.motion[i - 1].y),
                    new Vector2(shot.motion[i].x, shot.motion[i].y));
                if (step > ordinary) ordinary = step;
                ordinaryPairs++;
            }
            if (ordinaryPairs == 0)
                PurpleWizardUncovered("the teleport jump geometry" + tag,
                    "the jump was observed but there was no ordinary tick step to compare it against");
            else
                PurpleWizardCheck(jumpStep > ordinary,
                    "the teleport really moved the projectile further in one tick (" + jumpStep
                    + ") than any ordinary tick step on this flight (" + ordinary + ")" + tag);
            // Guard the tick anchoring itself. The comparison above is only meaningful if the pair
            // really straddles the jump; if the displacement had been measured on the wrong pair the
            // step would be ordinary-sized and the assertion would fail for the wrong reason. Stating
            // it explicitly keeps a future off-by-one from being mistaken for a product defect, and
            // keeps a pass from being earned by a pair that merely happened to be large.
            PurpleWizardCheck(shot.motion[jumpIndex - 1].tick == shot.lastTeleportTick && jump.tick == shot.lastTeleportTick + 1,
                "the jump step was measured on the pair starting at the teleport tick ("
                + shot.motion[jumpIndex - 1].tick + " -> " + jump.tick + ")" + tag);
            // SendInDirection aims the projectile at the target after the jump, so the frame following
            // the teleport must already be pointing at the player. Two original behaviours shape that
            // frame and both are legitimate, so the bound is derived from them rather than guessed:
            //   - TeleportProjModifier sets the bullet's Direction to (targetCenter - newPosition) at
            //     :203, which is the exact aim, and then the script's own Top() loop runs once more on
            //     the following tick and applies ONE ChangeDirection under the ordinary 3-degree cap;
            //   - so the residual is at most one 3-degree turn plus float slop. Anything larger could
            //     not have been produced by a re-aim at all.
            // What makes this a real assertion is the comparison, not the constant: the heading must
            // have been RESET, so the post-jump error has to be strictly smaller than the error on the
            // tick just before the jump (the native run measured 22.06 -> 3.03 degrees). A bullet that
            // merely kept drifting would fail both that comparison and the bound.
            float jumpAim = Mathf.Abs(jump.aimError);
            float beforeAim = Mathf.Abs(shot.motion[jumpIndex - 1].aimError);
            if (!PurpleWizardFinite(jumpAim) || !PurpleWizardFinite(beforeAim))
                PurpleWizardUncovered("the teleport heading reset" + tag,
                    "the aim error around the teleport tick was not a finite measurement");
            else
            {
                PurpleWizardCheck(jumpAim <= 3f + .5f,
                    "the teleport re-aimed the projectile at the target within one tick (aim error "
                    + jumpAim + " degrees, at most one 3-degree tracking turn)" + tag);
                PurpleWizardCheck(jumpAim < beforeAim,
                    "the teleport reset the heading toward the target (" + beforeAim + " -> " + jumpAim
                    + " degrees instead of merely drifting)" + tag);
            }
        }
        // #56, the three observations the ticket names beside the positions: the hidden window the
        // original really produced, the VFX it really spawned and the remaining lifetime either side
        // of the jump. All three are unconditional checks on a real teleport -- none of them is
        // answered by the uncovered channel when the teleport did happen.
        PurpleWizardValidateTeleportWindow(shot, tag);
        PurpleWizardValidateTeleportVfx(shot, tag);
        PurpleWizardValidateTeleportLifetime(shot, tag);
        // The original clamps its own loop counter, not the projectile lifetime field, so the only
        // observable consequence is that the loop ends no later than 80 ticks after the teleport. Each
        // teleport re-arms the clamp, so the last teleport is the right anchor. The end must also be a
        // collapse in the air: the script's own Vanish() reaches DestroyBullet -> DieInAir ->
        // HandleBulletDestruction and is therefore indistinguishable from a plain air expiry, so a
        // collision end (HitRigidbody/HitTile) would otherwise let an unrelated death look like the
        // clamp having fired.
        if (shot.nativeTermination != "DieInAir")
        {
            PurpleWizardUncovered("the original lifetime ends within 80 ticks of the teleport" + tag,
                "the bullet ended by " + (shot.nativeTermination ?? "an unrecorded native termination")
                + " (" + (shot.termination ?? "no hook fired") + ") instead of collapsing in the air, so this"
                + " end cannot be attributed to the script's own Vanish");
            return;
        }
        PurpleWizardCheck(shot.endTick <= shot.lastTeleportTick + 80 + 2,
            "the original lifetime ends within 80 ticks of the teleport" + tag);
    }

    // #56 隐藏窗口. DoTeleport only enters the hidden branch when the prefab's own teleportPauseTime is
    // positive, and while it lasts it switches the renderer, the Projectile, the SpeculativeRigidbody
    // and the BulletScriptBehavior off (decompiled/TeleportProjModifier.cs:159-182). The window is
    // therefore judged against the pause the live component carries: a non-zero window per teleport,
    // its length equal to that pause, the four flags really off in the same sampled frame, the flags
    // restored afterwards, and the window closing on the very frame the teleport itself was raised.
    private void PurpleWizardValidateTeleportWindow(PurpleWizardShot shot, string tag)
    {
        shot.hiddenOpenAtEnd = shot.hiddenInside;
        // #56 F1 (FI-003 shape): the value was captured at spawn; by validation time the component
        // reference is a destroyed-object fake-null, so the live reference must not gate the check.
        // pauseRead still fails when no modifier/pause was recorded at spawn (the capture flag) or
        // the captured value is not finite.
        bool pauseRead = shot.teleportConfigCaptured && !float.IsNaN(shot.teleportPauseConfigured);
        PurpleWizardCheck(pauseRead,
            "TeleportProjModifier.teleportPauseTime was read from the live prefab ("
            + (pauseRead ? shot.teleportPauseConfigured.ToString("R", CultureInfo.InvariantCulture) : "not read")
            + " s)" + tag);
        if (!pauseRead)
        {
            PurpleWizardUncovered("the measured teleport hidden window" + tag,
                "teleportPauseTime was not readable on the live TeleportProjModifier, so the window could "
                + "not be compared with the pause the original carries");
            return;
        }
        if (!shot.hiddenSampled)
        {
            PurpleWizardUncovered("the measured teleport hidden window" + tag,
                "not one frame of this bullet's own renderer/rigidbody/script state was sampled, so the "
                + "hidden window was never observed");
            return;
        }
        float pause = shot.teleportPauseConfigured;
        int teleports = shot.teleports;
        PurpleWizardCheck(!shot.hiddenOpenAtEnd,
            "no hidden window was still open when the flight was validated" + tag);
        if (pause <= 0f)
        {
            // teleportPauseTime <= 0 skips the whole hidden branch (:159), so this prefab never hides
            // during a teleport. The fact itself is still asserted (a window here would mean something
            // else switched the bullet off), but the ticket's non-zero hidden window was NOT produced
            // by this run, so it is recorded as uncovered -- the verdict is false and the wrapper
            // refuses the run -- rather than being read as a pass.
            PurpleWizardCheck(shot.hiddenWindows.Count == 0,
                "the prefab's teleportPauseTime is " + pause.ToString("R", CultureInfo.InvariantCulture)
                + " s, so the original hides nothing and no window was measured ("
                + shot.hiddenWindows.Count + " measured)" + tag);
            PurpleWizardUncovered("a non-zero teleport hidden window" + tag,
                "the live prefab's teleportPauseTime is " + pause.ToString("R", CultureInfo.InvariantCulture)
                + " s, so the original never enters its hidden branch and this run cannot answer the "
                + "ticket's hidden-window item");
            return;
        }
        PurpleWizardCheck(shot.hiddenWindows.Count == teleports,
            "each of the " + teleports + " teleports produced exactly one measured hidden window ("
            + shot.hiddenWindows.Count + " measured)" + tag);
        for (int i = 0; i < shot.hiddenWindows.Count && i < teleports; i++)
        {
            PurpleWizardHiddenWindow window = shot.hiddenWindows[i];
            string at = " (window " + i + ", frames " + window.startFrame + ".." + window.endFrame + ")" + tag;
            // One frame of sampling slack per side: WaitForSeconds resumes on the first frame at or
            // after the pause, and the start frame is the first frame this sampler read the flags off
            // on. The slack is published, not hidden: it is three times the frame time observed at
            // the close of the window, with a floor of three fixture frames.
            float slack = Mathf.Max(3f / 60f, 3f * window.frameDelta);
            PurpleWizardCheck(window.frames >= 1 && window.seconds > 0f,
                "the teleport produced a non-zero hidden window (" + window.frames + " frames, "
                + window.seconds.ToString("R", CultureInfo.InvariantCulture) + " s)" + at);
            PurpleWizardCheck(window.seconds >= pause - slack && window.seconds <= pause + slack,
                "the hidden window lasted the prefab's own teleportPauseTime ("
                + window.seconds.ToString("R", CultureInfo.InvariantCulture) + " s measured against "
                + pause.ToString("R", CultureInfo.InvariantCulture) + " s configured, slack "
                + slack.ToString("R", CultureInfo.InvariantCulture) + " s)" + at);
            PurpleWizardCheck(window.rendererOff && window.projectileOff && window.rigidbodyOff
                && window.bulletScriptOff,
                "the hidden window really switched the renderer, the Projectile, the SpeculativeRigidbody "
                + "and the BulletScriptBehavior off in the same frame (rendererOff=" + window.rendererOff
                + " projectileOff=" + window.projectileOff + " rigidbodyOff=" + window.rigidbodyOff
                + " bulletScriptOff=" + window.bulletScriptOff + ")" + at);
            PurpleWizardCheck(window.restored,
                "every switch the original turned off was back on when the window closed" + at);
            int teleportFrame = i < shot.teleportFrames.Count ? shot.teleportFrames[i] : -1;
            PurpleWizardCheck(teleportFrame >= window.endFrame - 1 && teleportFrame <= window.endFrame + 1,
                "the window closes on the frame the teleport itself was raised (teleport frame "
                + teleportFrame + ", window end frame " + window.endFrame + ")" + at);
            // The bullet's own tick is frozen for the length of the window, because the same flag the
            // modifier clears is what drives Bullet.FrameUpdate (decompiled/BulletScriptBehavior.cs:24-30
            // -> decompiled/Brave.BulletScript/Bullet.cs:243-272). This is what makes the per-frame
            // measurement, and not a per-tick one, the only place this window can appear. The bound is
            // the resume frame's own cost -- FrameUpdate ticks once per 1/60 s of the frame it is
            // re-enabled on -- and never the window's length, so a script that really kept running
            // through the pause (one tick per frame) fails it by an order of magnitude.
            int tickSpan = window.startTick < 0 || window.endTick < 0 ? -1 : window.endTick - window.startTick;
            int tickLimit = 1 + (int)(window.frameDelta * 60f + 1f);
            PurpleWizardCheck(tickSpan >= 0 && tickSpan <= tickLimit,
                "the bullet's own tick stayed frozen while its BulletScriptBehavior was off ("
                + tickSpan + " ticks across " + window.frames + " frames, bound " + tickLimit + ")" + at);
        }
    }

    // #56 VFX. DoTeleport spawns teleportVfx.SpawnAtPosition once before the hidden window, at the
    // position the bullet is about to leave, and once after the move, at the position it arrives at
    // (decompiled/TeleportProjModifier.cs:155-158 and :186-189). Both calls are observed on the live
    // pool object the modifier carries, and the effect objects each call really created are counted.
    // "One before and one after" is asserted as structure (two calls per teleport), as position (each
    // call's argument lands on that side of the jump) and as real output (a call that creates no
    // object is a failed check, never a pass).
    //
    // #56 F2 (FI-003 shape, 2026-10-20): the position comparison must use ONE authoritative moment.
    // The spawn argument is specRigidbody.UnitCenter read inside DoTeleport, i.e. the body/collider
    // the player can see at that frame; the per-tick motion sample at the same tick number was written
    // by a DoTick. Bullet.FrameUpdate advances several ticks per long frame (Bullet.cs:243-251), so
    // in the P4 stress run the visible body lagged the script by a whole catch-up frame and the old
    // cross-tick distance read 0.5831 on a teleport that was visually exact. The body position is now
    // captured in the same prefix as the spawn argument and the check compares those two; the script
    // position/tick are published beside it as drift evidence only. The 0.5 bound is unchanged.
    private void PurpleWizardValidateTeleportVfx(PurpleWizardShot shot, string tag)
    {
        int teleports = shot.teleports;
        // #56 F1 (FI-003 shape): the pool identity is the spawn-time snapshot, not a live reference
        // on a component that no longer exists.
        bool poolKnown = shot.teleportConfigCaptured && shot.teleportVfxPool != null;
        PurpleWizardCheck(poolKnown, "the live TeleportProjModifier carries its own teleportVfx pool" + tag);
        int expected = teleports * 2;
        PurpleWizardCheck(shot.vfxSpawnOverflow == 0,
            "every teleport VFX call was recorded (overflow=" + shot.vfxSpawnOverflow + ")" + tag);
        PurpleWizardCheck(shot.vfxSpawns.Count == expected,
            "the original made one teleportVfx spawn before and one after each teleport ("
            + shot.vfxSpawns.Count + " observed, " + expected + " expected)" + tag);
        for (int i = 0; i < teleports; i++)
        {
            int before = i * 2, after = before + 1;
            if (after >= shot.vfxSpawns.Count) break;
            PurpleWizardVfxSpawn pre = shot.vfxSpawns[before], post = shot.vfxSpawns[after];
            int tick = i < shot.teleportTicks.Count ? shot.teleportTicks[i] : -1;
            int teleportFrame = i < shot.teleportFrames.Count ? shot.teleportFrames[i] : -1;
            string at = " (teleport " + i + " at tick " + tick + ")" + tag;
            // Same authoritative moment as each spawn argument: the body position captured in the
            // spawn prefix, never a per-tick sample from a different moment (see the note above).
            if (!PurpleWizardFinite(pre.bodyX) || !PurpleWizardFinite(pre.bodyY)
                || !PurpleWizardFinite(post.bodyX) || !PurpleWizardFinite(post.bodyY))
            {
                PurpleWizardUncovered("the teleport VFX positions" + at,
                    "the bullet's own body position was not captured at a teleportVfx call, so the spawn"
                    + " argument cannot be judged against a same-moment reference");
                continue;
            }
            float preDistance = Vector2.Distance(new Vector2(pre.x, pre.y), new Vector2(pre.bodyX, pre.bodyY));
            float postDistance = Vector2.Distance(new Vector2(post.x, post.y), new Vector2(post.bodyX, post.bodyY));
            PurpleWizardCheck(preDistance <= .5f,
                "the first teleport VFX was spawned where the bullet was about to leave (distance "
                + preDistance.ToString("R", CultureInfo.InvariantCulture) + ")" + at);
            PurpleWizardCheck(postDistance <= .5f,
                "the second teleport VFX was spawned where the bullet arrived (distance "
                + postDistance.ToString("R", CultureInfo.InvariantCulture) + ")" + at);
            if (i < shot.hiddenWindows.Count && shot.hiddenWindows.Count == teleports)
                PurpleWizardCheck(Mathf.Abs(pre.frame - shot.hiddenWindows[i].startFrame) <= 1,
                    "the first teleport VFX was created on the frame the hidden window opened ("
                    + pre.frame + " vs " + shot.hiddenWindows[i].startFrame + ")" + at);
            if (teleportFrame >= 0)
                PurpleWizardCheck(Mathf.Abs(post.frame - teleportFrame) <= 1,
                    "the second teleport VFX was created on the frame the teleport was raised ("
                    + post.frame + " vs " + teleportFrame + ")" + at);
            if (!shot.teleportVfxHasEffects)
            {
                // The pool itself can produce nothing (a None pool or all-null effects). That is a
                // fact of the prefab, not of the product, so it is recorded instead of being failed
                // or passed -- the two calls above still had to happen.
                PurpleWizardUncovered("the teleport VFX objects" + at,
                    "the prefab's own teleportVfx pool (" + (shot.teleportVfxPool ?? "null")
                    + ") can produce no effect object at all, so the original genuinely spawns nothing here");
            }
            else
                PurpleWizardCheck(pre.created >= 1 && post.created >= 1,
                    "both teleport VFX calls created a real effect object (before=" + pre.created
                    + ", after=" + post.created + ")" + at);
        }
    }

    // #56 剩余寿命. RogueBullet.Top runs at most 300 loop iterations from tick 61
    // (decompiled/WizardPurpleHomingShots1.cs:212-213) and, after a teleport, lowers that counter to
    // i+80 (:220-227) instead of restarting it. The remaining lifetime is recorded on both sides of
    // the jump, measured against the real native termination, and judged with the original's own two
    // numbers: a teleport that RESET the lifetime would end ~300 ticks after the jump (failing the
    // clamp bound) and would push the flight past the budget left before the jump (failing the budget
    // bound). Both checks are therefore able to go red on a real reset, and neither is a restatement
    // of the per-tick trajectory.
    private void PurpleWizardValidateTeleportLifetime(PurpleWizardShot shot, string tag)
    {
        int tick = shot.lastTeleportTick;
        PurpleWizardSample left = tick < 0 ? null : PurpleWizardAt(shot, tick);
        PurpleWizardSample arrived = tick < 0 ? null : PurpleWizardAt(shot, tick + 1);
        if (left == null || arrived == null || shot.endTick < 0)
        {
            PurpleWizardUncovered("the remaining lifetime either side of the teleport" + tag,
                "the teleport at tick " + tick + " was not bracketed by two samples and a real native end ("
                + (shot.endTick < 0 ? "no end recorded" : "end " + shot.endTick + ")"));
            return;
        }
        int budgetBefore = PurpleWizardRogueBudget - (left.tick - PurpleWizardRogueLoopStartTick);
        int budgetAfter = PurpleWizardRogueBudget - (arrived.tick - PurpleWizardRogueLoopStartTick);
        shot.lifetimeTickBefore = left.tick;
        shot.lifetimeTickAfter = arrived.tick;
        shot.lifetimeBudgetBefore = budgetBefore;
        shot.lifetimeBudgetAfter = budgetAfter;
        shot.lifetimeRemainingBefore = shot.endTick - left.tick;
        shot.lifetimeRemainingAfter = shot.endTick - arrived.tick;
        PurpleWizardCheck(budgetBefore > 0 && budgetAfter > 0,
            "the teleport happened inside the original's own " + PurpleWizardRogueBudget
            + "-tick budget (remaining loop ticks " + budgetBefore + " -> " + budgetAfter + ")" + tag);
        PurpleWizardCheck(shot.lifetimeRemainingBefore <= budgetBefore + 2,
            "the flight still ends inside the budget it had before the teleport ("
            + shot.lifetimeRemainingBefore + " ticks left before the jump, budget " + budgetBefore + ")" + tag);
        PurpleWizardCheck(shot.lifetimeRemainingAfter <= PurpleWizardRogueClampTicks + 2,
            "the teleport did not reset the remaining lifetime (" + shot.lifetimeRemainingAfter
            + " ticks left after the jump, clamp bound " + PurpleWizardRogueClampTicks + ")" + tag);
    }

    // First tick at which the teleport modifier was observed enabled, or int.MaxValue when it never
    // was; the original enables it once, right after the 60-tick wait.
    private static int PurpleWizardFirstEnabledTick(PurpleWizardShot shot)
    {
        foreach (PurpleWizardSample sample in shot.motion)
            if (sample.teleportEnabled) return sample.tick;
        return int.MaxValue;
    }

    private static PurpleWizardSample PurpleWizardAt(PurpleWizardShot shot, int tick)
    {
        foreach (PurpleWizardSample sample in shot.motion) if (sample.tick == tick) return sample;
        return null;
    }

    // The bard bullet's per-tick turn cap at an absolute bullet tick, for the FIRST bounce window.
    // Mirrors BardBullet.Top exactly: after OnBounce sets m_noTurnTimer=60 the loop computes
    // turnSpeed=(int)Mathf.Lerp(0,3,1 - m_noTurnTimer/60) and decrements the timer, so on the k-th
    // tick after the bounce the timer reads 60-(k-1) and the branch is skipped once it reaches 0.
    // Shared by the assertion and the published evidence row so the two cannot disagree.
    private static float PurpleWizardTurnCap(PurpleWizardShot shot, int tick)
    {
        if (shot == null || shot.firstBounceTick < 0) return float.NaN;
        int k = tick - shot.firstBounceTick;
        if (k < 1) return 3f;
        int timer = 60 - (k - 1);
        if (timer <= 0) return 3f;
        return (int)Mathf.Lerp(0f, 3f, 1f - timer / 60f);
    }

    private static float PurpleWizardMinOffsetError(PurpleWizardShot shot, int fromTick, int ticks)
    {
        float best = float.NaN;
        foreach (PurpleWizardSample sample in shot.motion)
        {
            if (sample.tick < fromTick || sample.tick > fromTick + ticks) continue;
            if (float.IsNaN(best) || Mathf.Abs(sample.offsetError) < Mathf.Abs(best)) best = sample.offsetError;
        }
        return float.IsNaN(best) ? -1f : Mathf.Abs(best);
    }

    // C7: the per-tick motion rows are published, not dropped. The series is bounded (a shot can run for
    // hundreds of ticks and there are three shots per round), and the bound and the sampling interval
    // are stated in the evidence rather than silently truncating the record.
    private const int PurpleWizardMotionRowsPerShot = 400;

    private List<Dictionary<string, object>> PurpleWizardMotionRows(PurpleWizardShot shot)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < shot.motion.Count && i < PurpleWizardMotionRowsPerShot; i++)
        {
            PurpleWizardSample sample = shot.motion[i];
            rows.Add(ChancebulonObject("tick", sample.tick, "x", sample.x, "y", sample.y,
                "direction", sample.direction, "speed", sample.speed,
                "offsetError", sample.offsetError, "aimError", sample.aimError,
                "playerDistance", sample.playerDistance, "targetDistance", sample.targetDistance,
                "turnSpeedObserved", sample.turnSpeedObserved,
                "noTurnTimerRemaining", sample.noTurnTimerRemaining,
                "turnCap", PurpleWizardTurnCap(shot, sample.tick),
                "teleportEnabled", sample.teleportEnabled, "lostTarget", sample.lostTarget));
        }
        return rows;
    }

    private void WritePurpleWizardEvidence()
    {
        List<Dictionary<string, object>> runs = new List<Dictionary<string, object>>();
        foreach (PurpleWizardRun run in purpleWizardRuns)
        {
            List<Dictionary<string, object>> shots = new List<Dictionary<string, object>>();
            foreach (PurpleWizardShot shot in run.shots)
                shots.Add(ChancebulonObject("ordinal", shot.ordinal, "branch", shot.branch, "bankKey", shot.bankKey,
                    "worldId", shot.worldId, "direction", shot.direction, "speed", shot.speed,
                    "prefab", shot.prefab, "sprite", shot.sprite, "spriteId", shot.spriteId,
                    "material", shot.material,
                    "components", shot.components, "width", shot.width, "height", shot.height,
                    // rendererEnabled is the component flag, onScreenSamples is the real viewport
                    // evidence, and they are published as two different facts.
                    "rendererEnabled", shot.rendererEnabled, "damage", shot.damage,
                    "onScreenSamples", shot.onScreenSamples, "screenSamples", shot.screenSamples,
                    "firstOnScreenTick", shot.firstOnScreenTick, "lastOnScreenTick", shot.lastOnScreenTick,
                    "cameraSampled", shot.cameraSampled, "cameraAvailable", shot.cameraAvailable,
                    "cameraOrthographicSize", shot.cameraOrthographicSize, "cameraAspect", shot.cameraAspect,
                    "cameraPositionX", shot.cameraPosition.x, "cameraPositionY", shot.cameraPosition.y,
                    "cameraPositionZ", shot.cameraPosition.z,
                    "originX", shot.origin.x, "originY", shot.origin.y,
                    "collidesWithPlayer", shot.hitsPlayer,
                    "collidesWithTileMap", shot.hitsTiles, "spawnTick", shot.spawnTick, "endTick", shot.endTick,
                    "termination", shot.termination, "nativeTermination", shot.nativeTermination,
                    "samples", shot.samples, "motionRows", PurpleWizardMotionRows(shot),
                    "motionRowsBounded", shot.motion.Count > PurpleWizardMotionRowsPerShot,
                    "motionRowsTotal", shot.motion.Count,
                    "motionRowLimit", PurpleWizardMotionRowsPerShot,
                    "hasBounceModifier", shot.hasBounceModifier, "bounces", shot.bounces,
                    "lastBounceTick", shot.lastBounceTick, "teleportEnabledAtSpawn", shot.teleportEnabledAtSpawn,
                    "teleports", shot.teleports, "lastTeleportTick", shot.lastTeleportTick,
                    "teleportTimes", PurpleWizardTeleportRows(shot.teleportTimes),
                    "children", PurpleWizardChildRows(shot),
                    // #54: the fire animation really observed on the live animator. The real player
                    // hits are published separately, keyed by world id, because role B keeps no shot
                    // records at all -- attaching a hit to a shot here would be impossible on B.
                    "fireAnimationCount", shot.fireAnimationCount,
                    "fireAnimationClip", shot.fireAnimationClip,
                    "fireAnimationTick", shot.fireAnimationTick,
                    "fireAnimationTicks", PurpleWizardTickRows(shot.fireAnimationTicks),
                    // #56: the teleport's own prefab configuration, the measured hidden window, the
                    // VFX calls the original made and the remaining lifetime either side of the jump.
                    "teleportConfigCaptured", shot.teleportConfigCaptured,
                    "teleportPauseTime", shot.teleportPauseConfigured,
                    "teleportBudget", shot.teleportBudgetConfigured,
                    "teleportCooldown", shot.teleportCooldownConfigured,
                    "teleportMinAngle", shot.teleportMinAngleConfigured,
                    "teleportDistance", shot.teleportDistanceConfigured,
                    "teleportTrigger", shot.teleportTriggerConfigured,
                    "teleportType", shot.teleportTypeConfigured,
                    "teleportVfxPool", shot.teleportVfxPool,
                    "teleportVfxHasEffects", shot.teleportVfxHasEffects,
                    "teleportTicks", PurpleWizardTickRows(shot.teleportTicks),
                    "teleportFrames", PurpleWizardFrameRows(shot.teleportFrames),
                    "hiddenSampled", shot.hiddenSampled,
                    "hiddenRendererNull", shot.hiddenRendererNull,
                    "hiddenFramesSeen", shot.hiddenFramesSeen,
                    "hiddenPartialFrames", shot.hiddenPartialFrames,
                    "hiddenWindowOpenAtEnd", shot.hiddenOpenAtEnd,
                    "hiddenWindowFrames", PurpleWizardHiddenWindowFrames(shot),
                    "hiddenWindows", PurpleWizardHiddenWindowRows(shot),
                    "vfxSpawnOverflow", shot.vfxSpawnOverflow,
                    "vfxSpawns", PurpleWizardVfxRows(shot),
                    "lifetime", PurpleWizardLifetimeRow(shot)));
            runs.Add(ChancebulonObject("round", run.round, "seed", run.seed, "firedBranches", run.firedBranches,
                "targetPresent", run.targetPresent, "finalized", run.finalized, "shots", shots));
        }
        List<float> times = new List<float>(); int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "purple-wizard-frames.tsv")))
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
        string branch = PurpleWizardBranch ?? "?";
        List<Dictionary<string, object>> hostIds = new List<Dictionary<string, object>>();
        foreach (uint id in purpleWizardHostIds) hostIds.Add(ChancebulonObject("worldId", id));
        // The mage_fireball children are separate replicated entities with their own ids, and the
        // ticket's 实际命中 covers them too, so their ids are published beside the parents instead
        // of being left out of the cross-peer join.
        List<uint> childIds = new List<uint>();
        foreach (PurpleWizardRun published in purpleWizardRuns)
            foreach (PurpleWizardShot record in published.shots)
            {
                if (record.branch != "mage") continue;
                foreach (PurpleWizardChild child in record.children)
                    if (child.worldId != 0 && !childIds.Contains(child.worldId)) childIds.Add(child.worldId);
            }
        Dictionary<string, object> groups = new Dictionary<string, object>();
        foreach (string group in purpleWizardGroupOrder) groups.Add(group, PurpleWizardGroupRow(group));
        Dictionary<string, object> evidence = ChancebulonObject("schema", 1, "issue", PurpleWizardIssue(),
            "instanceId", projectileInstanceId,
            "projectileId", "PRJ-ENEMY-WIZARDPURPLE-" + PurpleWizardBranchSuffix(branch),
            "role", role, "validated", purpleWizardValidated, "passed", purpleWizardPassed,
            "harnessFailed", purpleWizardHarnessFailed, "harnessReason", purpleWizardHarnessReason,
            "status", purpleWizardHarnessFailed ? "FAIL_HARNESS" : purpleWizardPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "selector", typeof(WizardPurpleHomingShots1).FullName, "branch", branch,
            "measurement", purpleWizardMotion ? "Motion" : "Performance",
            "actorEntry", purpleWizardMatchedEntry, "bankMatches", purpleWizardBankMatches,
            "bankScanned", purpleWizardBankScanned, "bankSkippedNoHealthHaver", purpleWizardBankNoHealth,
            "bankScan", purpleWizardBankScan,
            "seedsTried", purpleWizardSeedsTried, "runs", runs,
            // C5: the four separately-answered conclusion groups and the observations that were missing.
            "conclusions", groups,
            "unobserved", purpleWizardUnobserved.Count > 0, "unobservedCount", purpleWizardUnobserved.Count,
            "unobservedItems", purpleWizardUnobserved,
            // The overlapping stress axis is published as it was measured, so the wrapper can refuse a
            // Performance run that only ran volleys one after another.
            "requestedGroups", purpleWizardRequestedGroups,
            "stressStaggerSeconds", PurpleWizardStaggerSeconds,
            "stressVolleySpanSeconds", PurpleWizardVolleySpanSeconds,
            "stressRoundsLaunched", purpleWizardStressLaunched,
            "stressRoundsKept", purpleWizardStressKept,
            "stressPeakLiveRogueShots", purpleWizardStressPeakLiveRogue,
            "stressTeleportEvents", purpleWizardStressTeleportEvents,
            "stressTeleportSpreadSeconds", purpleWizardStressTeleportSpreadSeconds,
            "stressTeleportTimes", PurpleWizardTeleportRows(purpleWizardStressTeleportTimes),
            // C3: the ids the authority really published, and the client's per-id replica trajectory.
            "hostIds", hostIds, "hostChildIds", childIds,
            "remoteProjectiles", purpleWizardRemoteRows,
            "remoteReceived", purpleWizardRemoteReceived,
            "remoteSampled", purpleWizardRemoteSampled,
            "remoteOnScreenSamples", purpleWizardRemoteOnScreen,
            "remoteMissingProjectileSamples", purpleWizardRemoteMissingProjectile,
            "remoteMissingSpriteSamples", purpleWizardRemoteMissingSprite,
            "remoteRendererDisabledSamples", purpleWizardRemoteRendererDisabled,
            "remoteRowsDropped", purpleWizardRemoteRowsDropped,
            "remoteIdLimit", PurpleWizardRemoteMaximumIds,
            "remoteIdCapDropped", purpleWizardRemoteIdCapDropped,
            "remoteIdCapDroppedIds", new List<uint>(purpleWizardRemoteIdCapDroppedIds),
            "remoteSampleRowsDropped", purpleWizardRemoteSampleRowsDropped,
            "remoteTruncated", purpleWizardRemoteIdCapDropped > 0,
            "remoteSampleLimit", PurpleWizardRemoteMaximumSamples,
            // C1/C4: what view the on-screen judgement used, and how much of the window had bullets.
            "windowFrames", purpleWizardWindowFrames,
            "windowBulletFrames", purpleWizardWindowBulletFrames,
            "windowPeakBullets", purpleWizardWindowPeakBullets,
            "windowCoveredVolley", purpleWizardVolleyCoveredWindow,
            "roomCameraCertificateRead", purpleWizardSawRoomCameraCertificate,
            "cameraFixtureFrames", purpleWizardCameraFixtureFrames,
            "cameraNativeFrames", purpleWizardCameraNativeFrames,
            "nonFiniteMeasurements", purpleWizardNonFiniteMeasurements,
            // C8: the in-fire pictures, with the request-time metadata they were taken under.
            "inFireCaptures", purpleWizardInFireCaptures,
            "inFireCaptureLandings", PurpleWizardCaptureLandings(),
            "unbound", purpleWizardUnbound, "duplicates", purpleWizardDuplicates,
            "hitUnbound", purpleWizardHitUnbound, "hits", PurpleWizardHitRows(),
            "hitLatched", purpleWizardPendingHits.Count, "hitNotApplied", purpleWizardHitNotApplied,
            "hitReentrantCalls", purpleWizardHitReentrantCalls, "hitUnlatched", purpleWizardHitUnlatched,
            "checks", purpleWizardChecks,
            "uncovered", purpleWizardUncovered, "uncoveredCount", purpleWizardUncoveredItems.Count,
            "uncoveredItems", purpleWizardUncoveredItems,
            "uncoveredGroups", purpleWizardUncoveredGroups,
            "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", purpleWizardObservedSeconds, "frames", times.Count,
            "p50Ms", ProjectileCasePercentile(times, .5f), "p95Ms", ProjectileCasePercentile(times, .95f),
            "p99Ms", ProjectileCasePercentile(times, .99f), "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100, "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "fixtureHealth", InstanceFixtureHealth, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "boundary", "One complete original three-role volley per recorded seed; the requested role is selected by reseeding, never by cropping the other roles. Motion keeps one sequential volley at a time; Performance launches complete volleys on a " + PurpleWizardStaggerSeconds + "-second stagger until the requested number containing the role has overlapped, so several rogues are alive at once, and only the rogue's own per-tick row is sampled in Performance because the teleport assertions are this ticket's native condition. A branch whose post-bounce or post-teleport behaviour does not occur inside the arena is recorded as uncovered and the verdict is false, not replaced. Motion re-implements only the original OffsetAimDirection/HasLostTarget for scoring, and that reimplementation only ever scores: it never drives the bullet. rendererEnabled is Unity's Renderer.enabled component flag and is never presented as evidence that a bullet reached the screen; onScreenSamples is the separate, real viewport evidence, computed with camera.WorldToViewportPoint against the live main camera, and it is request-frame evidence about where the bullet projected, not a claim about what a PNG shows. The in-fire PNGs are the human-checkable artifact: their rows carry the request frame and say so. boundary candidate: this is the " + branch + " ticket only.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("Purple wizard evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }

    private int PurpleWizardCaptureLandings()
    {
        int landed = 0;
        foreach (Dictionary<string, object> row in purpleWizardInFireCaptures)
            if ((bool)row["landed"]) landed++;
        return landed;
    }

    private static string PurpleWizardBranchSuffix(string branch)
    {
        if (branch == "knight") return "KNIGHT";
        if (branch == "mage") return "MAGE";
        if (branch == "bard") return "BARD";
        return "ROGUE";
    }

    private List<Dictionary<string, object>> PurpleWizardHitRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (PurpleWizardHit hit in purpleWizardHits)
            rows.Add(ChancebulonObject("worldId", hit.worldId,
                "branch", hit.branch, "peer", hit.peer, "round", hit.round,
                "damage", hit.damage, "requestedDamage", hit.requestedDamage, "configuredDamage", hit.configuredDamage,
                "tick", hit.tick, "count", hit.count));
        return rows;
    }

    private static List<Dictionary<string, object>> PurpleWizardTickRows(List<int> ticks)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (int tick in ticks) rows.Add(ChancebulonObject("tick", tick));
        return rows;
    }

    private static List<Dictionary<string, object>> PurpleWizardFrameRows(List<int> frames)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (int frame in frames) rows.Add(ChancebulonObject("frame", frame));
        return rows;
    }

    // #56: the measured hidden windows, one row per window, with the flag snapshot taken on the frame
    // the window opened and the game-clock length WaitForSeconds really waited.
    private static List<Dictionary<string, object>> PurpleWizardHiddenWindowRows(PurpleWizardShot shot)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        if (shot == null) return rows;
        foreach (PurpleWizardHiddenWindow window in shot.hiddenWindows)
            rows.Add(ChancebulonObject("startFrame", window.startFrame, "endFrame", window.endFrame,
                "frames", window.frames, "startTick", window.startTick, "endTick", window.endTick,
                "startTime", window.startTime, "endTime", window.endTime, "seconds", window.seconds,
                "frameDelta", window.frameDelta, "rendererOff", window.rendererOff,
                "spriteOff", window.spriteOff, "projectileOff", window.projectileOff,
                "rigidbodyOff", window.rigidbodyOff, "bulletScriptOff", window.bulletScriptOff,
                "restored", window.restored));
        return rows;
    }

    private static int PurpleWizardHiddenWindowFrames(PurpleWizardShot shot)
    {
        if (shot == null) return 0;
        int frames = 0;
        foreach (PurpleWizardHiddenWindow window in shot.hiddenWindows) frames += window.frames;
        return frames;
    }

    // #56: every teleportVfx spawn the original made, in call order, with the objects it created.
    private static List<Dictionary<string, object>> PurpleWizardVfxRows(PurpleWizardShot shot)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        if (shot == null) return rows;
        foreach (PurpleWizardVfxSpawn spawn in shot.vfxSpawns)
        {
            // Drift evidence only, never asserted: how far the per-tick script sample at the spawn's
            // own tick number is from the spawn argument, which is what the old cross-tick check read.
            PurpleWizardSample sample = spawn.tick < 0 ? null : PurpleWizardAt(shot, spawn.tick);
            float sampleDistance = sample == null ? float.NaN
                : Vector2.Distance(new Vector2(spawn.x, spawn.y), new Vector2(sample.x, sample.y));
            rows.Add(ChancebulonObject("frame", spawn.frame, "tick", spawn.tick, "x", spawn.x, "y", spawn.y,
                "bodyX", spawn.bodyX, "bodyY", spawn.bodyY,
                "scriptX", spawn.scriptX, "scriptY", spawn.scriptY,
                "tickSampleDistance", sampleDistance,
                "pool", spawn.pool, "created", spawn.created, "nullObjects", spawn.nullObjects,
                "objects", new List<string>(spawn.objects)));
        }
        return rows;
    }

    // #56: the remaining lifetime either side of the last teleport, against the real native end and
    // the original's own loop budget.
    private static Dictionary<string, object> PurpleWizardLifetimeRow(PurpleWizardShot shot)
    {
        if (shot == null) return ChancebulonObject("tickBefore", -1, "tickAfter", -1);
        return ChancebulonObject("tickBefore", shot.lifetimeTickBefore, "tickAfter", shot.lifetimeTickAfter,
            "budgetBefore", shot.lifetimeBudgetBefore, "budgetAfter", shot.lifetimeBudgetAfter,
            "remainingBefore", shot.lifetimeRemainingBefore, "remainingAfter", shot.lifetimeRemainingAfter,
            "endTick", shot.endTick, "clampTicks", PurpleWizardRogueClampTicks,
            "loopBudget", PurpleWizardRogueBudget, "loopStartTick", PurpleWizardRogueLoopStartTick);
    }

    // Wall-clock stamps of the real OnTeleport calls, one row per event.
    private static List<Dictionary<string, object>> PurpleWizardTeleportRows(List<float> times)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (float seconds in times) rows.Add(ChancebulonObject("seconds", seconds));
        return rows;
    }

    private static List<Dictionary<string, object>> PurpleWizardChildRows(PurpleWizardShot shot)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (PurpleWizardChild child in shot.children)
            rows.Add(ChancebulonObject("ordinal", child.ordinal, "tick", child.tick,
                "pixelOffsetX", child.pixelOffsetX, "pixelOffsetY", child.pixelOffsetY,
                "worldOffsetX", child.worldOffsetX, "worldOffsetY", child.worldOffsetY,
                "direction", child.direction, "speed", child.speed, "damage", child.damage,
                "prefab", child.prefab, "sprite", child.sprite, "spriteId", child.spriteId,
                    "rendererEnabled", child.rendererEnabled,
                "onScreenSamples", child.onScreenSamples, "screenSamples", child.screenSamples,
                "firstOnScreenTick", child.firstOnScreenTick, "lastOnScreenTick", child.lastOnScreenTick,
                "collidesWithPlayer", child.hitsPlayer, "worldId", child.worldId));
        return rows;
    }
}
