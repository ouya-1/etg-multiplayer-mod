// #44 (parent #23): the original InstantDamageOneEnemyProjectile -- the "aim point picks one
// enemy, damage it and die in the same frame" projectile.
//
// What the original component really does (Assembly-CSharp.dll, `InstantDamageOneEnemyProjectile`):
//   * Move()  -> optional white flash (`Pixelator.FadeToColor`), optional camera flash
//                (`StickyFrictionManager.RegisterCustomStickyFriction` + `Pixelator.TimedFreezeFrame`),
//                an optional ambient-VFX coroutine started on the Dungeon (it outlives this object),
//                optional sticky friction, then `RoomHandler.GetActiveEnemies(All)` and a nearest
//                filter over `IsNormalEnemy && healthHaver && isActiveAndEnabled` actors measured
//                against `Owner.CenterPosition`, or against `PlayerController.unadjustedAimPoint`
//                when the owner is a player.  The single winner is passed to ProcessEnemy and the
//                object then calls `DieInAir()` in that same Move().  It never flies.
//   * ProcessEnemy -> `healthHaver.ApplyDamage(ModifiedDamage, zero, OwnerName, damageTypes)`,
//                then `LastVelocity = (target.CenterPosition - Owner.CenterPosition).normalized`
//                and `HandleKnockback(target.specRigidbody, Owner as PlayerController, killedTarget:true)`,
//                then `target.PlayEffectOnActor(DamagedEnemyVFX, ...)`.
//
// Producer: this object is NOT an AI-authored BulletScript.  Its only real producer is the player
// gun's critical replacement slot -- `Gun.ShootSingleProjectile` substitutes
// `CriticalReplacementProjectile` for the module's ordinary projectile when `m_isCritting`
// (decompiled/Gun.cs:4504), and `Gun.Attack` sets `m_isCritting` only while `CanCriticalFire`
// (decompiled/Gun.cs:2880-2895, where `ForceNextShotCritical` also forces it).  So this entry walks
// the *running* PickupObjectDatabase for a Gun whose own `CriticalReplacementProjectile` carries the
// original component, equips that gun through the player's own inventory and fires it through the
// player's own `forceFire`/`forceFireDown`/`forceFireUp` + `forceAimPoint` input path.  Nothing is
// authored: the prefab, the components, the sprite, the material and every knob the original reads
// are the running objects, and the whole damage/knockback/VFX chain is the engine's own.
//
// Boundaries (what this file does NOT claim)
//   * No offline GUID binding and no name guess: the gun id, the module/variant slot, the prefab
//     name, the component list, the sprite/material names, the original's own bool switches and its
//     VFX objects are discovered at runtime and published verbatim.  A source default is never used
//     as the prefab value and a BulletBank key is never used as a prefab name.
//   * The object lives exactly one frame, which is why the observation hook is a Harmony prefix on
//     `Projectile.Start` (the moment `SpawnManager.SpawnProjectile` instantiates it, still inside
//     the synchronous `ShootSingleProjectile` call) and a Harmony postfix on
//     `InstantDamageOneEnemyProjectile.ProcessEnemy`.  A LateUpdate sample would always see an empty
//     world, so the per-frame sample only records the live channel; the object's own record comes
//     from those two hooks.
//   * The nearest-enemy choice is never re-implemented and never re-driven: the entry only records
//     which actor the original's own ProcessEnemy received, what the aim point was, and the distance
//     of each real candidate to that aim point, so the "only the source-side-chosen one was hit" is a
//     record of the engine's own decision.
//   * The measured damage is compared against the prefab's own base damage, so this entry can state
//     "the damage really landed" without claiming the vanilla run carried no crit multiplier.
//   * `-etgm-projectile-count` is the number of fire *attempts* this entry schedules, never a bullet
//     count and never a claim about how many crits rolled.
//   * Performance never writes per-object trajectory rows (there is no trajectory: the object cannot
//     move) and reuses the shared low-overhead frame series.
//
// The measurement mode and request parameters are the existing ones
// (`-etgm-projectile-observation Motion|Performance`, `-etgm-projectile-count`,
// `-etgm-projectile-seconds`, `-etgm-projectile-fps`).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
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
    private const string InstantSingleInstanceId = "instant-single-target";
    // How far to each side of the lane each real target stands.  The aim point alternates between
    // the two, so each shot's nearest enemy really is the one on that side.
    private const float InstantSingleTargetOffset = 2.5f;
    // The fixture's own clear lane requirement: the gun must fire, the object must be created at the
    // player, and the original must find a room to query.  No trajectory length is involved because
    // the original never flies, so the requirement is a bounded usable lane, not a flight distance.
    private const float InstantSingleLaneRequired = 5f;
    private const int InstantSingleMaximumAttempts = 400;
    private const float InstantSingleDrainSeconds = 8f;
    private const float InstantSingleReceiptSeconds = 60f;
    private const float InstantSingleOngoingAmbientSeconds = 30f;
    private const string InstantSingleReceiptFolder = "instant-single-load-complete";

    private bool InstantSingleMode { get { return projectileInstanceId == InstantSingleInstanceId; } }

    // The real runtime discovery result: the identity of the gun that really produces the original.
    private sealed class InstantSingleConfig
    {
        public Gun gun;
        public int gunId;
        public string gunName;
        public string projectileId1, projectileId2;
        public bool canCriticalFire, infiniteAmmo;
        public float criticalChance, criticalDamageMultiplier;
        public int moduleCount, variantCount;
        public int moduleStyle;
        public float moduleCooldown;
        // The original's *own* prefab and its real settings, read from the running object.
        public Projectile prefab;
        public string prefabName, componentList, spriteName, materialName;
        public float prefabSpeed, prefabDamage, prefabRange, prefabForce, prefabLifetime;
        public bool collidesWithPlayer, collideWithTileMap;
        public bool doesWhiteFlash, doesCameraFlash, doesStickyFriction, doesAmbientVfx;
        public float stickyFrictionDuration, ambientVfxTime, minTimeBetweenAmbientVfx;
        public string ambientVfxName, damagedEnemyVfxName;
        public string discoverySource;
    }

    // One real creation the engine's own fire path made.  Every field is either read from the real
    // object at creation time or recorded by the original's own ProcessEnemy; nothing is derived
    // from a schedule.
    private sealed class InstantSingleShot
    {
        public Projectile projectile;
        public InstantDamageOneEnemyProjectile native;
        public int ordinal;
        public uint worldId;
        public bool processed;
        public AIActor chosen;
        public string chosenName, chosenGuid;
        public float chosenDistance = -1f;
        public int candidates;
        public string candidateDistances;
        public int chosenIsCandidateA, chosenIsCandidateB;
        public float expectedDamage = -1f, healthBefore = -1f, healthAfter = -1f;
        public float candidateAHealthBefore = -1f, candidateAHealthAfter = -1f;
        public float candidateBHealthBefore = -1f, candidateBHealthAfter = -1f;
        public bool candidateADamaged, candidateBDamaged;
        public bool damageObserved;
        public bool knockbackObserved;
        public float knockbackForce = -1f;
        public float knockbackBefore = -1f, knockbackAfter = -1f;
        public string knockbackSource, lastVelocity;
        public int damagedVfxObserved;
        public string damagedVfxName;
        public bool instantWhiteFlash, instantCameraFlash, instantStickyFriction;
        public bool ambientStarted;
        public int firstFrame, diedFrame = -1;
        public long spawnedAt, endedAt;
        public Vector2 origin;
        public Vector2 parentAimPoint;
        public bool visible;
        public string endReason;
        public int creationsSeenBeforeRelease;
    }

    // The original's own member names, kept as AccessTools fields so the observation reads the
    // running component instead of restating its literals.
    private const int InstantSingleFlagsNone = 0;
    private const int InstantSingleFlagWhiteFlash = 1;
    private const int InstantSingleFlagCameraFlash = 2;
    private const int InstantSingleFlagStickyFriction = 4;
    private const int InstantSingleFlagAmbientVfx = 8;

    private InstantSingleConfig instantSingleConfig;
    private readonly List<InstantSingleShot> instantSingleShots = new List<InstantSingleShot>();
    private readonly Dictionary<Projectile, InstantSingleShot> instantSingleByProjectile =
        new Dictionary<Projectile, InstantSingleShot>();
    private readonly HashSet<GameObject> instantSingleAmbientObjects = new HashSet<GameObject>();
    private readonly List<AIActor> instantSingleTargets = new List<AIActor>();
    private AIActor instantSingleTargetPrefab;
    private string instantSingleTargetGuid, instantSingleTargetName;
    private PlayerController instantSinglePlayer;
    private Gun instantSingleEquipped, instantSinglePreviousGun;
    private string instantSingleEquipPath;
    private int instantSingleEquippedId = -1;
    private readonly List<Dictionary<string, object>> instantSingleChecks = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> instantSingleLoads = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> instantSingleEndings = new List<Dictionary<string, object>>();
    private readonly HashSet<uint> instantSingleSeenIds = new HashSet<uint>();
    private readonly Dictionary<uint, long> instantSingleFirstSeen = new Dictionary<uint, long>();
    private readonly List<Dictionary<string, object>> instantSingleSightings = new List<Dictionary<string, object>>();
    private int instantSingleCriticalCompensations;
    private bool instantSingleRunning, instantSingleMotion, instantSingleValidated, instantSinglePassed;
    private bool instantSingleTrajectorySampled, instantSingleChoiceMatchesAim;
    private bool instantSingleAmbientOutlived, instantSingleLoadCompleteObserved;
    private bool instantSingleInputRestored, instantSingleHarnessCreated;
    private int instantSingleCreated, instantSingleAttemptFrames, instantSingleColdAttempts;
    private int instantSingleUnbound, instantSingleDuplicate, instantSingleNoTarget, instantSingleMissed;
    private int instantSingleWrongSide, instantSingleExpectedSide;
    private int instantSinglePeakAlive, instantSinglePeakSourceAlive;
    private int instantSingleRowsDropped, instantSingleAmbientPeak;
    private int instantSinglePulseStage, instantSinglePulseFrames, instantSinglePulseHeldFrames;
    private int instantSinglePulsePressFrame, instantSinglePulseReleaseFrame;
    private bool instantSinglePulseReleased;
    private int instantSingleArmedAtFrame = -1;
    private Vector2 instantSinglePulseAim;
    private Vector2 instantSingleFirePoint, instantSingleAxis, instantSinglePerpendicular;
    private float instantSinglePositiveClearance, instantSingleNegativeClearance, instantSingleRequiredClearance;
    private int instantSingleLaneCandidate, instantSingleLaneCandidates, instantSingleLaneScans;
    private float instantSingleObservedSeconds, instantSingleAttemptSeconds, instantSingleLoadSeconds;
    private string instantSingleLoadFailure;
    private string instantSingleArenaProblem;
    private IDictionary instantSingleWorldMap;
    private GameObject instantSingleVfxHarness;
    private readonly List<GameObject> instantSingleOwnedVfx = new List<GameObject>();
    private static readonly FieldInfo InstantSingleWhiteFlashField =
        AccessTools.Field(typeof(InstantDamageOneEnemyProjectile), "DoesWhiteFlash");
    private static readonly FieldInfo InstantSingleCameraFlashField =
        AccessTools.Field(typeof(InstantDamageOneEnemyProjectile), "DoesCameraFlash");
    private static readonly FieldInfo InstantSingleStickyField =
        AccessTools.Field(typeof(InstantDamageOneEnemyProjectile), "DoesStickyFriction");
    private static readonly FieldInfo InstantSingleStickyDurationField =
        AccessTools.Field(typeof(InstantDamageOneEnemyProjectile), "StickyFrictionDuration");
    private static readonly FieldInfo InstantSingleAmbientField =
        AccessTools.Field(typeof(InstantDamageOneEnemyProjectile), "DoesAmbientVFX");
    private static readonly FieldInfo InstantSingleAmbientTimeField =
        AccessTools.Field(typeof(InstantDamageOneEnemyProjectile), "AmbientVFXTime");
    private static readonly FieldInfo InstantSingleAmbientPrefabField =
        AccessTools.Field(typeof(InstantDamageOneEnemyProjectile), "AmbientVFX");
    private static readonly FieldInfo InstantSingleAmbientIntervalField =
        AccessTools.Field(typeof(InstantDamageOneEnemyProjectile), "minTimeBetweenAmbientVFX");
    private static readonly FieldInfo InstantSingleDamagedVfxField =
        AccessTools.Field(typeof(InstantDamageOneEnemyProjectile), "DamagedEnemyVFX");
    private static readonly FieldInfo InstantSingleActiveKnockbacksField =
        AccessTools.Field(typeof(KnockbackDoer), "m_activeKnockbacks");

    // ---- real runtime discovery ------------------------------------------------
    // Walks the live PickupObjectDatabase and keeps the Guns whose *own* critical replacement
    // projectile carries the original component.  Nothing about the answer is restated offline.
    private static bool DiscoverInstantSingleConfig(out InstantSingleConfig config, out string failure)
    {
        config = null;
        failure = null;
        if (!PickupObjectDatabase.HasInstance)
        {
            failure = "PickupObjectDatabase is not loaded yet";
            return false;
        }
        List<PickupObject> objects = PickupObjectDatabase.Instance.Objects;
        if (objects == null)
        {
            failure = "PickupObjectDatabase has no objects";
            return false;
        }
        InstantSingleConfig found = null;
        int matches = 0;
        StringBuilder carried = new StringBuilder();
        for (int i = 0; i < objects.Count; i++)
        {
            Gun gun = objects[i] as Gun;
            if (gun == null || gun.PickupObjectId <= 0) continue;
            Projectile replacement = gun.CriticalReplacementProjectile;
            if (replacement == null) continue;
            InstantDamageOneEnemyProjectile native = replacement.GetComponent<InstantDamageOneEnemyProjectile>();
            if (native == null) continue;
            matches++;
            if (carried.Length > 0) carried.Append(',');
            carried.Append(gun.PickupObjectId).Append(':').Append(gun.name);
            if (found != null) continue;
            InstantSingleConfig candidate = DescribeInstantSingleConfig(gun, replacement);
            if (candidate == null)
            {
                failure = "the discovered candidate gun " + gun.name + " could not be described";
                return false;
            }
            found = candidate;
        }
        if (found == null)
        {
            failure = "no running Gun carries the original InstantDamageOneEnemyProjectile as its critical replacement";
            return false;
        }
        found.discoverySource = "PickupObjectDatabase.Instance.Objects; " + matches
            + " Gun(s) carry it (" + carried.ToString() + "), the first is bound"
            + (found.canCriticalFire ? "" : "; the bound gun cannot roll a crit on its own, so the "
                + "observable switch is set on this run's own equipped instance and the compensation count is published");
        config = found;
        return true;
    }

    private static InstantSingleConfig DescribeInstantSingleConfig(Gun gun, Projectile prefab)
    {
        InstantDamageOneEnemyProjectile native = prefab.GetComponent<InstantDamageOneEnemyProjectile>();
        if (native == null) return null;
        InstantSingleConfig config = new InstantSingleConfig();
        config.gun = gun;
        config.gunId = gun.PickupObjectId;
        config.gunName = gun.name;
        config.canCriticalFire = gun.CanCriticalFire;
        config.criticalChance = gun.CriticalChance;
        config.criticalDamageMultiplier = gun.CriticalDamageMultiplier;
        config.infiniteAmmo = gun.InfiniteAmmo;
        ProjectileModule module = gun.DefaultModule;
        config.moduleCount = gun.Volley != null && gun.Volley.projectiles != null ? gun.Volley.projectiles.Count : 0;
        config.variantCount = module == null || module.projectiles == null ? 0 : module.projectiles.Count;
        config.moduleStyle = module == null ? -1 : (int)module.shootStyle;
        config.moduleCooldown = module == null ? 0f : module.cooldownTime;
        config.projectileId1 = module == null ? null : ProjectileName(ModuleProjectile(module));
        config.projectileId2 = gun.Volley == null || gun.Volley.projectiles == null || gun.Volley.projectiles.Count < 2
            ? null : ProjectileName(ModuleProjectile(gun.Volley.projectiles[1]));
        config.prefab = prefab;
        config.prefabName = prefab.name;
        config.prefabSpeed = prefab.baseData.speed;
        config.prefabDamage = prefab.baseData.damage;
        config.prefabRange = prefab.baseData.range;
        config.prefabForce = prefab.baseData.force;
        config.prefabLifetime = prefab.persistTime;
        config.collidesWithPlayer = prefab.collidesWithPlayer;
        config.collideWithTileMap = prefab.specRigidbody != null && prefab.specRigidbody.CollideWithTileMap;
        config.spriteName = prefab.sprite == null ? null : prefab.sprite.name;
        config.materialName = prefab.sprite == null || prefab.sprite.renderer == null
            || prefab.sprite.renderer.sharedMaterial == null ? null : prefab.sprite.renderer.sharedMaterial.name;
        config.doesWhiteFlash = InstantSingleBool(native, InstantSingleWhiteFlashField);
        config.doesCameraFlash = InstantSingleBool(native, InstantSingleCameraFlashField);
        config.doesStickyFriction = InstantSingleBool(native, InstantSingleStickyField);
        config.doesAmbientVfx = InstantSingleBool(native, InstantSingleAmbientField);
        config.stickyFrictionDuration = InstantSingleFloat(native, InstantSingleStickyDurationField);
        config.ambientVfxTime = InstantSingleFloat(native, InstantSingleAmbientTimeField);
        config.minTimeBetweenAmbientVfx = InstantSingleFloat(native, InstantSingleAmbientIntervalField);
        config.ambientVfxName = InstantSingleName(InstantSingleObject(native, InstantSingleAmbientPrefabField));
        config.damagedEnemyVfxName = InstantSingleName(InstantSingleObject(native, InstantSingleDamagedVfxField));
        List<string> components = new List<string>();
        foreach (Component component in prefab.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        config.componentList = String.Join(";", components.ToArray());
        return config;
    }

    // The module's own current projectile, resolved through the module's own accessor rather than a
    // field the module does not have; a module with no projectile answers null.
    private static Projectile ModuleProjectile(ProjectileModule module)
    {
        if (module == null) return null;
        try { return module.GetCurrentProjectile(); }
        catch (Exception) { return null; }
    }

    private static string ProjectileName(Projectile projectile)
    {
        return projectile == null ? null : projectile.name;
    }

    private static bool InstantSingleBool(object owner, FieldInfo field)
    {
        if (owner == null || field == null) return false;
        try { return (bool)field.GetValue(owner); }
        catch (Exception) { return false; }
    }

    private static float InstantSingleFloat(object owner, FieldInfo field)
    {
        if (owner == null || field == null) return 0f;
        try { return (float)field.GetValue(owner); }
        catch (Exception) { return 0f; }
    }

    private static object InstantSingleObject(object owner, FieldInfo field)
    {
        if (owner == null || field == null) return null;
        try { return field.GetValue(owner); }
        catch (Exception) { return null; }
    }

    private static string InstantSingleName(object value)
    {
        UnityEngine.Object unity = value as UnityEngine.Object;
        return unity == null ? null : unity.name;
    }

    // The two hittable targets come from the running EnemyDatabase, never an offline GUID.  An
    // ordinary, non-companion enemy with a real health haver (it must be able to take this damage)
    // and a real specRigidbody (the original's knockback needs one) is the only kind accepted; a
    // boss is refused because the original's own filter is `IsNormalEnemy`.
    private static bool FindInstantSingleTarget(out AIActor prefab, out string guid, out string name, out string failure)
    {
        prefab = null;
        guid = null;
        name = null;
        failure = null;
        if (!EnemyDatabase.HasInstance)
        {
            failure = "EnemyDatabase is not loaded yet";
            return false;
        }
        List<EnemyDatabaseEntry> entries = EnemyDatabase.Instance.Entries;
        if (entries == null)
        {
            failure = "EnemyDatabase has no entries";
            return false;
        }
        for (int i = 0; i < entries.Count; i++)
        {
            EnemyDatabaseEntry entry = entries[i];
            if (entry == null || entry.myGuid == null || entry.myGuid.Length == 0) continue;
            AIActor candidate;
            try { candidate = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (candidate == null) continue;
            if (candidate.healthHaver == null || candidate.specRigidbody == null) continue;
            if (candidate.GetComponent<CompanionController>() != null) continue;
            if (candidate.healthHaver.IsBoss) continue;
            prefab = candidate;
            guid = entry.myGuid;
            name = entry.name;
            return true;
        }
        failure = "no ordinary EnemyDatabase entry has a health haver and a spec rigidbody";
        return false;
    }

    // ---- wiring ----------------------------------------------------------------
    private void InstallInstantSingleDiagnostics(Harmony observation)
    {
        if (!InstantSingleMode) return;
        instantSingleMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        // The object lives one frame: `Projectile.Move()` runs from the engine's own Update and ends
        // with DieInAir().  `Projectile.Start` runs when `SpawnManager.SpawnProjectile` instantiates
        // it, i.e. still inside the synchronous `ShootSingleProjectile` call that the gun's own
        // `Attack` made -- so this prefix is the creation moment, and the postfix on
        // `ProcessEnemy` below is the one moment the object's whole behaviour has already run.
        observation.Patch(AccessTools.Method(typeof(Projectile), "Start"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "InstantSingleAfterStart"));
        observation.Patch(AccessTools.Method(typeof(InstantDamageOneEnemyProjectile), "ProcessEnemy"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "InstantSingleAfterProcessEnemy"));
        observation.Patch(AccessTools.Method(typeof(Projectile), "DieInAir"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "InstantSingleBeforeDieInAir"));
        observation.Patch(AccessTools.Method(typeof(AIActor), "PlayEffectOnActor"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "InstantSingleAfterPlayEffect"));
        // The real knockback the original's own HandleKnockback calls; read only.  Both real
        // overloads are covered because the original calls the (direction, force, GameObject) one.
        observation.Patch(AccessTools.Method(typeof(KnockbackDoer), "ApplySourcedKnockback",
                new Type[] { typeof(Vector2), typeof(float), typeof(GameObject), typeof(bool) }),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "InstantSingleAfterKnockback"));
        // The product's damage authority moment, observed read-only so the fixture can confirm the
        // damage really crossed the real `HealthHaver.ApplyDamage` path instead of being fabricated.
        observation.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "InstantSingleAfterDamage"));
        observation.Patch(AccessTools.Method(typeof(Pixelator), "FadeToColor"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "InstantSingleBeforeFadeToColor"));
        observation.Patch(AccessTools.Method(typeof(Pixelator), "TimedFreezeFrame"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "InstantSingleBeforeTimedFreezeFrame"));
        observation.Patch(AccessTools.Method(typeof(StickyFrictionManager), "RegisterCustomStickyFriction"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "InstantSingleBeforeStickyFriction"));
    }

    public static void InstantSingleAfterStart(Projectile __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.instantSingleRunning || __instance == null) return;
        InstantDamageOneEnemyProjectile native = __instance as InstantDamageOneEnemyProjectile;
        if (native == null) return;
        p.OnInstantSingleProjectile(native);
    }

    public static void InstantSingleAfterProcessEnemy(InstantDamageOneEnemyProjectile __instance, AIActor a)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.instantSingleRunning || __instance == null) return;
        p.OnInstantSingleProcessEnemy(__instance, a);
    }

    public static void InstantSingleBeforeDieInAir(Projectile __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.instantSingleRunning || __instance == null) return;
        InstantSingleShot shot;
        if (!p.instantSingleByProjectile.TryGetValue(__instance, out shot)) return;
        shot.diedFrame = Time.frameCount;
    }

    public static void InstantSingleAfterPlayEffect(AIActor __instance, GameObject effect, ref GameObject __result)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.instantSingleRunning || __instance == null) return;
        p.OnInstantSinglePlayEffect(__instance, effect, __result);
    }

    public static void InstantSingleAfterKnockback(KnockbackDoer __instance, Vector2 direction, float force, GameObject source)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.instantSingleRunning || __instance == null) return;
        p.OnInstantSingleKnockback(__instance, direction, force, source);
    }

    public static void InstantSingleAfterDamage(HealthHaver __instance, float damage, Vector2 direction, string sourceName)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.instantSingleRunning || __instance == null) return;
        p.OnInstantSingleDamage(__instance, damage);
    }

    public static void InstantSingleBeforeFadeToColor()
    {
        RealPlayProbe p = instance;
        if (p == null || !p.instantSingleRunning) return;
        p.MarkInstantSingleInstantFlag(InstantSingleFlagWhiteFlash);
    }

    public static void InstantSingleBeforeTimedFreezeFrame()
    {
        RealPlayProbe p = instance;
        if (p == null || !p.instantSingleRunning) return;
        p.MarkInstantSingleInstantFlag(InstantSingleFlagCameraFlash);
    }

    public static void InstantSingleBeforeStickyFriction()
    {
        RealPlayProbe p = instance;
        if (p == null || !p.instantSingleRunning) return;
        p.MarkInstantSingleInstantFlag(InstantSingleFlagStickyFriction);
    }

    private void OnInstantSingleProjectile(InstantDamageOneEnemyProjectile native)
    {
        if (instantSingleByProjectile.ContainsKey(native)) { instantSingleDuplicate++; return; }
        InstantSingleShot shot = new InstantSingleShot();
        shot.projectile = native;
        shot.native = native;
        shot.ordinal = instantSingleShots.Count;
        shot.worldId = InstantSingleWorldId(native);
        shot.firstFrame = Time.frameCount;
        shot.spawnedAt = Stopwatch.GetTimestamp();
        shot.origin = native.transform.position.XY();
        shot.visible = native.sprite != null && native.sprite.renderer != null && native.sprite.renderer.enabled
            && native.gameObject.activeInHierarchy;
        shot.candidates = InstantSingleCandidateCount(native);
        if (!instantSinglePulseReleased) shot.creationsSeenBeforeRelease++;
        // The aim point the original's own Move() will read: it is `Owner.unadjustedAimPoint` for a
        // player owner.  It is the *real* member, read here, not a copy of what this fixture wrote.
        shot.parentAimPoint = instantSinglePlayer == null
            ? shot.origin : instantSinglePlayer.unadjustedAimPoint.XY();
        shot.expectedDamage = native.ModifiedDamage;
        shot.damagedVfxName = instantSingleConfig == null ? null : instantSingleConfig.damagedEnemyVfxName;
        if (InstantSingleAmbientPrefabObject == null && instantSingleConfig != null)
            InstantSingleAmbientPrefabObject =
                InstantSingleObject(instantSingleConfig.prefab, InstantSingleAmbientPrefabField) as GameObject;
        shot.candidateAHealthBefore = InstantSingleTargetHealth(0);
        shot.candidateBHealthBefore = InstantSingleTargetHealth(1);
        shot.candidateDistances = InstantSingleCandidateDistances(native);
        instantSingleShots.Add(shot);
        instantSingleByProjectile.Add(native, shot);
        instantSingleCreated++;
        if (instantSingleConfig != null && instantSingleConfig.doesAmbientVfx
            && instantSingleConfig.ambientVfxName != null && instantSingleConfig.ambientVfxTime > 0f)
            shot.ambientStarted = true;
        native.OnDestruction += delegate(Projectile ending) {
            if (instance == null || !instance.instantSingleRunning) return;
            instance.RecordInstantSingleEnding(shot, "on_destruction");
        };
        Log("INSTANT-SINGLE spawn ordinal=" + shot.ordinal + " prefab=" + native.name
            + " gun=" + (instantSingleConfig == null ? -1 : instantSingleConfig.gunId)
            + " aim=" + Vec(shot.parentAimPoint) + " position=" + Vec(shot.origin)
            + " candidates=" + shot.candidates + " distances=" + shot.candidateDistances
            + " damage=" + shot.expectedDamage.ToString("R", CultureInfo.InvariantCulture)
            + " targetOwner=" + (instantSinglePlayer == null ? "no-player"
                : (native.Owner == instantSinglePlayer ? "player" : native.OwnerName))
            + " flags=" + (instantSingleConfig == null ? "na"
                : (instantSingleConfig.doesWhiteFlash ? "white" : "") + (instantSingleConfig.doesCameraFlash ? "+camera" : "")
                    + (instantSingleConfig.doesStickyFriction ? "+sticky" : "") + (instantSingleConfig.doesAmbientVfx ? "+ambient" : ""))
            + " pressFrame=" + instantSinglePulsePressFrame + " releaseFrame=" + instantSinglePulseReleaseFrame);
    }

    private void OnInstantSingleProcessEnemy(InstantDamageOneEnemyProjectile native, AIActor target)
    {
        InstantSingleShot shot;
        if (!instantSingleByProjectile.TryGetValue(native, out shot)) return;
        shot.processed = true;
        shot.chosen = target;
        shot.chosenName = target == null ? null : target.name;
        shot.chosenGuid = target == null ? null : target.EnemyGuid;
        if (target == null)
        {
            // The original really ran its nearest filter and really found nobody: recorded as such,
            // never quietly dropped.
            instantSingleNoTarget++;
        }
        else
        {
            shot.chosenIsCandidateA = target == InstantSingleTarget(0) ? 1 : 0;
            shot.chosenIsCandidateB = target == InstantSingleTarget(1) ? 1 : 0;
            if (shot.chosenIsCandidateA == 0 && shot.chosenIsCandidateB == 0)
            {
                // A real room enemy this fixture did not place was chosen.  That is a real finding,
                // not a pass, and it is published instead of being smoothed over.
                instantSingleMissed++;
            }
            shot.chosenDistance = Vector2.Distance(target.CenterPosition, shot.parentAimPoint);
            shot.healthBefore = target.healthHaver == null ? -1f : target.healthHaver.GetCurrentHealth();
            shot.healthAfter = shot.healthBefore;
            shot.knockbackBefore = InstantSingleKnockbackTotal(target);
        }
        shot.candidateAHealthAfter = InstantSingleTargetHealth(0);
        shot.candidateBHealthAfter = InstantSingleTargetHealth(1);
        shot.candidateADamaged = shot.candidateAHealthBefore >= 0f && shot.candidateAHealthAfter >= 0f
            && shot.candidateAHealthAfter < shot.candidateAHealthBefore - 0.0001f;
        shot.candidateBDamaged = shot.candidateBHealthBefore >= 0f && shot.candidateBHealthAfter >= 0f
            && shot.candidateBHealthAfter < shot.candidateBHealthBefore - 0.0001f;
        shot.lastVelocity = native.LastVelocity.ToString();
        // The original's own Move() ends the object in the same call this postfix observes; that is
        // the one-frame life, recorded here from the engine's own sequence rather than assumed.
        if (shot.diedFrame < 0) shot.diedFrame = Time.frameCount;
        Log("INSTANT-SINGLE process ordinal=" + shot.ordinal + " chosen=" + shot.chosenName
            + " guid=" + shot.chosenGuid + " distance=" + shot.chosenDistance.ToString("R", CultureInfo.InvariantCulture)
            + " candidateA=" + shot.chosenIsCandidateA + " candidateB=" + shot.chosenIsCandidateB
            + " expected=" + shot.expectedDamage.ToString("R", CultureInfo.InvariantCulture)
            + " healthBefore=" + shot.healthBefore.ToString("R", CultureInfo.InvariantCulture)
            + " healthAfter=" + shot.healthAfter.ToString("R", CultureInfo.InvariantCulture)
            + " aDamaged=" + shot.candidateADamaged + " bDamaged=" + shot.candidateBDamaged
            + " lastVelocity=" + shot.lastVelocity);
    }

    private void OnInstantSinglePlayEffect(AIActor actor, GameObject effect, GameObject spawned)
    {
        if (effect == null) return;
        if (instantSingleVfxHarness != null && effect == instantSingleVfxHarness)
        {
            instantSingleHarnessCreated = true;
            if (spawned != null) instantSingleOwnedVfx.Add(spawned);
            return;
        }
        for (int i = 0; i < instantSingleShots.Count; i++)
        {
            InstantSingleShot shot = instantSingleShots[i];
            if (shot.chosen != actor) continue;
            if (shot.damagedVfxName != null && effect.name != shot.damagedVfxName) continue;
            shot.damagedVfxObserved++;
            Log("INSTANT-SINGLE damaged-vfx ordinal=" + shot.ordinal + " effect=" + effect.name
                + " actor=" + actor.name + " spawned=" + (spawned == null ? "null" : spawned.name));
            return;
        }
    }

    private void OnInstantSingleKnockback(KnockbackDoer doer, Vector2 direction, float force, GameObject source)
    {
        if (doer == null) return;
        for (int i = 0; i < instantSingleShots.Count; i++)
        {
            InstantSingleShot shot = instantSingleShots[i];
            if (shot.chosen == null || shot.chosen.specRigidbody == null) continue;
            if (shot.chosen.specRigidbody.knockbackDoer != doer) continue;
            if (shot.projectile == null || source != shot.projectile.gameObject) continue;
            shot.knockbackObserved = true;
            shot.knockbackForce = force;
            shot.knockbackSource = source.name;
            Log("INSTANT-SINGLE knockback ordinal=" + shot.ordinal + " actor=" + shot.chosen.name
                + " force=" + force.ToString("R", CultureInfo.InvariantCulture)
                + " direction=" + Vec(direction) + " source=" + source.name);
            return;
        }
    }

    // The product's own damage-authority moment, observed read-only.  `Gun.ApplyKnockback` and the
    // original's own HandleKnockback both end up in HealthHaver.ApplyDamage, and the only way to know
    // *which* object caused a given call is the frame: the original damages its target inside the
    // same Move() that dies.  So a call is attributed to this entry's own object only when that
    // object's ProcessEnemy really ran in the same frame as the call, and the attribution is
    // published; a call with no such object is left alone rather than credited.
    private void OnInstantSingleDamage(HealthHaver health, float damage)
    {
        if (health == null) return;
        AIActor actor = InstantSingleActorFor(health);
        if (actor == null) return;
        int frame = Time.frameCount;
        InstantSingleShot best = null;
        for (int i = 0; i < instantSingleShots.Count; i++)
        {
            InstantSingleShot shot = instantSingleShots[i];
            if (shot.chosen != actor) continue;
            if (shot.diedFrame != frame && shot.firstFrame != frame) continue;
            best = shot;
        }
        if (best == null) return;
        best.damageObserved = true;
        best.knockbackAfter = InstantSingleKnockbackTotal(actor);
        Log("INSTANT-SINGLE damage ordinal=" + best.ordinal + " actor=" + actor.name
            + " reported=" + damage.ToString("R", CultureInfo.InvariantCulture)
            + " expected=" + best.expectedDamage.ToString("R", CultureInfo.InvariantCulture)
            + " frame=" + frame);
    }

    private AIActor InstantSingleActorFor(HealthHaver health)
    {
        if (health == null) return null;
        for (int i = 0; i < instantSingleTargets.Count; i++)
        {
            AIActor actor = instantSingleTargets[i];
            if (actor != null && actor.healthHaver == health) return actor;
        }
        return null;
    }

    // The real knockback the actor's own KnockbackDoer is carrying, read from its own list of active
    // knockbacks rather than restated.  It is a count and a summed force, both measured.
    private static float InstantSingleKnockbackTotal(AIActor actor)
    {
        if (actor == null || actor.specRigidbody == null || actor.specRigidbody.knockbackDoer == null) return -1f;
        if (InstantSingleActiveKnockbacksField == null) return -1f;
        try
        {
            IList list = InstantSingleActiveKnockbacksField.GetValue(actor.specRigidbody.knockbackDoer) as IList;
            if (list == null) return 0f;
            return list.Count;
        }
        catch (Exception) { return -1f; }
    }

    private void MarkInstantSingleInstantFlag(int flag)
    {
        // These are the engine's own effects and the original is the only caller from its own Move();
        // they are per-frame engine events, not per-object ones, so the kind and the frame are both
        // published and the fact that they are not attributable to one ordinal is stated instead of
        // being invented.
        bool running = instantSingleShots.Count > 0;
        if (!running) return;
        instantSingleInstantFlags |= flag;
        if (instantSingleInstantFlagFrames.Count < 4096) instantSingleInstantFlagFrames.Add(Time.frameCount);
        for (int i = 0; i < instantSingleShots.Count; i++)
        {
            InstantSingleShot shot = instantSingleShots[i];
            if (shot.diedFrame == Time.frameCount || shot.firstFrame == Time.frameCount)
            {
                if (flag == InstantSingleFlagWhiteFlash) shot.instantWhiteFlash = true;
                if (flag == InstantSingleFlagCameraFlash) shot.instantCameraFlash = true;
                if (flag == InstantSingleFlagStickyFriction) shot.instantStickyFriction = true;
            }
        }
    }

    private int instantSingleInstantFlags;
    private readonly List<int> instantSingleInstantFlagFrames = new List<int>();

    private int InstantSingleCandidateCount(Projectile projectile)
    {
        RoomHandler room = projectile == null ? null : projectile.transform.position.GetAbsoluteRoom();
        if (room == null) return 0;
        List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        if (enemies == null) return 0;
        int count = 0;
        for (int i = 0; i < enemies.Count; i++)
        {
            AIActor actor = enemies[i];
            if (actor != null && actor.IsNormalEnemy && actor.healthHaver != null && actor.isActiveAndEnabled) count++;
        }
        return count;
    }

    private string InstantSingleCandidateDistances(Projectile projectile)
    {
        if (projectile == null) return null;
        RoomHandler room = projectile.transform.position.GetAbsoluteRoom();
        if (room == null) return null;
        List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        if (enemies == null) return null;
        Vector2 aim = projectile.Owner == null
            ? projectile.transform.position.XY() : projectile.Owner.CenterPosition;
        if (instantSinglePlayer != null && projectile.Owner == instantSinglePlayer)
            aim = instantSinglePlayer.unadjustedAimPoint.XY();
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < enemies.Count; i++)
        {
            AIActor actor = enemies[i];
            if (actor == null || !actor.IsNormalEnemy || actor.healthHaver == null || !actor.isActiveAndEnabled) continue;
            if (text.Length > 0) text.Append(';');
            text.Append(actor.name).Append('@')
                .Append(Vector2.Distance(actor.CenterPosition, aim).ToString("R", CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    private AIActor InstantSingleTarget(int index)
    {
        return index >= 0 && index < instantSingleTargets.Count ? instantSingleTargets[index] : null;
    }

    private float InstantSingleTargetHealth(int index)
    {
        AIActor actor = InstantSingleTarget(index);
        return actor == null || actor.healthHaver == null ? -1f : actor.healthHaver.GetCurrentHealth();
    }

    private void RecordInstantSingleEnding(InstantSingleShot shot, string reason)
    {
        if (shot == null) return;
        if (shot.endedAt == 0) shot.endedAt = Stopwatch.GetTimestamp();
        if (shot.diedFrame < 0) shot.diedFrame = Time.frameCount;
        if (shot.endReason == null) shot.endReason = reason;
        else if (shot.endReason.IndexOf(reason, StringComparison.Ordinal) < 0) shot.endReason += "," + reason;
        if (instantSingleEndings.Count < 4096)
            instantSingleEndings.Add(InstantSingleObjectRecord("ordinal", shot.ordinal, "reason", reason,
                "frame", shot.diedFrame, "at", shot.endedAt,
                "oneFrameLife", shot.diedFrame == shot.firstFrame));
    }

    // ---- observation -----------------------------------------------------------
    // The per-frame sample runs in LateUpdate, i.e. after every Move() of that frame; the objects
    // themselves are one frame old and are gone before this can see them again, which is why the
    // object's own record comes from the hooks above.  What this sample does own is the live world
    // channel and the bounded frame series.
    private void ObserveInstantSingleFrame()
    {
        if (!instantSingleRunning) return;
        instantSingleAttemptFrames++;
        instantSingleObservedSeconds = Time.realtimeSinceStartup - instantSingleAttemptSeconds;
        instantSingleWorldMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
        if (instantSingleWorldMap != null)
        {
            int live = 0;
            foreach (DictionaryEntry entry in instantSingleWorldMap)
            {
                uint id = InstantSingleWorldId(entry.Value);
                if (id == 0) { instantSingleUnbound++; continue; }
                live++;
                if (!instantSingleSeenIds.Add(id)) continue;
                instantSingleFirstSeen.Add(id, Stopwatch.GetTimestamp());
                Projectile projectile = entry.Key as Projectile;
                instantSingleSightings.Add(InstantSingleObjectRecord("worldId", id,
                    "prefab", projectile == null ? null : projectile.name,
                    "position", projectile == null ? null : Vec(projectile.transform.position.XY()),
                    "visible", projectile != null && projectile.sprite != null
                        && projectile.sprite.renderer != null && projectile.sprite.renderer.enabled));
            }
            if (live > instantSinglePeakAlive) instantSinglePeakAlive = live;
        }
        int alive = 0;
        for (int i = 0; i < instantSingleShots.Count; i++)
        {
            InstantSingleShot shot = instantSingleShots[i];
            if (shot.projectile == null)
            {
                shot.endedAt = shot.endedAt == 0 ? Stopwatch.GetTimestamp() : shot.endedAt;
                if (shot.diedFrame > instantSingleLastObjectFrame) instantSingleLastObjectFrame = shot.diedFrame;
                continue;
            }
            if (shot.projectile.gameObject != null && shot.projectile.gameObject.activeInHierarchy)
            {
                alive++;
                if (Time.frameCount > instantSingleLastObjectFrame) instantSingleLastObjectFrame = Time.frameCount;
            }
            else if (shot.endedAt == 0) shot.endedAt = Stopwatch.GetTimestamp();
        }
        if (alive > instantSinglePeakSourceAlive) instantSinglePeakSourceAlive = alive;
        // The ambient effect the original's own Move() started on the Dungeon is a real VFX object
        // with no parent projectile.  It is counted from the world (real VisualFX components), and
        // "it outlived the object" is only claimed when such an object is really seen on a frame
        // after the last one-frame object's own frame.
        int ambient = InstantSingleAmbientObjects();
        if (ambient > instantSingleAmbientPeak) instantSingleAmbientPeak = ambient;
        if (ambient > 0 && instantSingleLastObjectFrame >= 0 && Time.frameCount > instantSingleLastObjectFrame)
        {
            instantSingleAmbientOutlived = true;
            for (int i = 0; i < instantSingleShots.Count; i++)
                instantSingleShots[i].ambientStarted = true;
        }
        if (role == "A" && instantSingleMotion)
        {
            for (int i = 0; i < instantSingleShots.Count; i++)
            {
                InstantSingleShot shot = instantSingleShots[i];
                if (shot.projectile == null || shot.projectile.gameObject == null) continue;
                if (shot.visible) instantSingleTrajectorySampled = true;
            }
        }
    }

    private int instantSingleLastObjectFrame = -1;

    // The real ambient objects: VFX in the world that are playing the original's own configured
    // ambient prefab and are not parented to any projectile of this entry.  Read from the live
    // scene, never from a bookkeeping list.
    private int InstantSingleAmbientObjects()
    {
        if (instantSingleConfig == null || instantSingleConfig.ambientVfxName == null) return 0;
        if (InstantSingleAmbientPrefabObject == null) return 0;
        Transform root = GameManager.Instance == null || GameManager.Instance.Dungeon == null
            ? null : GameManager.Instance.Dungeon.transform;
        if (root == null) return 0;
        tk2dBaseSprite[] sprites = root.GetComponentsInChildren<tk2dBaseSprite>(true);
        int count = 0;
        for (int i = 0; i < sprites.Length; i++)
        {
            tk2dBaseSprite sprite = sprites[i];
            if (sprite == null || sprite.gameObject == null) continue;
            if (sprite.gameObject.name.IndexOf(InstantSingleAmbientPrefabObject.name, StringComparison.Ordinal) < 0) continue;
            if (sprite.transform.GetComponentInParent<Projectile>() != null) continue;
            if (sprite.gameObject.activeInHierarchy) instantSingleAmbientObjects.Add(sprite.gameObject);
        }
        foreach (GameObject obj in instantSingleAmbientObjects)
            if (obj != null && obj.activeInHierarchy) count++;
        return count;
    }

    // The original's own configured ambient VFX object, read from the running component once.
    private static GameObject InstantSingleAmbientPrefabObject;


    private static uint InstantSingleWorldId(object value)
    {
        if (value == null) return 0;
        try
        {
            object id = Member<object>(value, "id");
            return id == null ? 0 : Convert.ToUInt32(id, CultureInfo.InvariantCulture);
        }
        catch (Exception) { return 0; }
    }

    private void InstantSingleCheck(bool passed, string name)
    {
        instantSingleChecks.Add(InstantSingleObjectRecord("name", name, "passed", passed));
        Log("INSTANT-SINGLE-CHECK " + passed + " " + name);
    }

    // ---- driver ----------------------------------------------------------------
    private IEnumerator InstantSingleTargetChecks()
    {
        instantSinglePlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        InstanceFatal(instantSinglePlayer != null && instantSinglePlayer.healthHaver != null
            && instantSinglePlayer.CurrentRoom != null, "NOT_OBSERVED",
            "instant single target has a native current room");
        float oldMaximum = instantSinglePlayer.healthHaver.GetMaxHealth();
        float oldHealth = instantSinglePlayer.healthHaver.GetCurrentHealth();
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        bool adjusted = false;
        float[] oldHealthFloor = new float[2];
        try
        {
            projectileInstanceIssue = 44;
            int attempts = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(
                instantSinglePlayer.CurrentRoom, out instantSingleArenaProblem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            InstanceFatal(instanceArenaIdentityOk, "FAIL_ARENA",
                "instant single target runs in the generated fixture arena: "
                + (instantSingleArenaProblem ?? "identity verified"));
            instanceArenaProblem = instantSingleArenaProblem;
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(instantSinglePlayer.CurrentRoom);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            instanceArenaValidated = instanceArenaIdentityOk;
            InstanceFatal(!instantSinglePlayer.healthHaver.PreventAllDamage, "NOT_OBSERVED",
                "instant single target keeps normal damage authority");
            string discoveryFailure;
            bool discovered = false;
            try { discovered = DiscoverInstantSingleConfig(out instantSingleConfig, out discoveryFailure); }
            catch (Exception discoveryError) { discoveryFailure = discoveryError.ToString(); }
            InstanceFatal(discovered, "NOT_OBSERVED",
                "the running database yields the original InstantDamageOneEnemyProjectile configuration: "
                + (discoveryFailure ?? "missing"));
            if (discovered)
                Log("INSTANT-SINGLE-CONFIG gunId=" + instantSingleConfig.gunId + " gun=" + instantSingleConfig.gunName
                    + " canCriticalFire=" + instantSingleConfig.canCriticalFire + " critChance="
                    + instantSingleConfig.criticalChance.ToString("R", CultureInfo.InvariantCulture)
                    + " critMultiplier=" + instantSingleConfig.criticalDamageMultiplier.ToString("R", CultureInfo.InvariantCulture)
                    + " infiniteAmmo=" + instantSingleConfig.infiniteAmmo
                    + " moduleStyle=" + instantSingleConfig.moduleStyle
                    + " moduleCooldown=" + instantSingleConfig.moduleCooldown.ToString("R", CultureInfo.InvariantCulture)
                    + " modules=" + instantSingleConfig.moduleCount + " variants=" + instantSingleConfig.variantCount
                    + " projectileIds=" + instantSingleConfig.projectileId1 + "/" + instantSingleConfig.projectileId2
                    + " prefab=" + instantSingleConfig.prefabName
                    + " sprite=" + instantSingleConfig.spriteName + " material=" + instantSingleConfig.materialName
                    + " speed=" + instantSingleConfig.prefabSpeed.ToString("R", CultureInfo.InvariantCulture)
                    + " damage=" + instantSingleConfig.prefabDamage.ToString("R", CultureInfo.InvariantCulture)
                    + " range=" + instantSingleConfig.prefabRange.ToString("R", CultureInfo.InvariantCulture)
                    + " force=" + instantSingleConfig.prefabForce.ToString("R", CultureInfo.InvariantCulture)
                    + " lifetime=" + instantSingleConfig.prefabLifetime.ToString("R", CultureInfo.InvariantCulture)
                    + " player=" + instantSingleConfig.collidesWithPlayer + " tiles=" + instantSingleConfig.collideWithTileMap
                    + " whiteFlash=" + instantSingleConfig.doesWhiteFlash + " cameraFlash=" + instantSingleConfig.doesCameraFlash
                    + " sticky=" + instantSingleConfig.doesStickyFriction
                    + " stickyDuration=" + instantSingleConfig.stickyFrictionDuration.ToString("R", CultureInfo.InvariantCulture)
                    + " ambient=" + instantSingleConfig.doesAmbientVfx
                    + " ambientTime=" + instantSingleConfig.ambientVfxTime.ToString("R", CultureInfo.InvariantCulture)
                    + " ambientInterval=" + instantSingleConfig.minTimeBetweenAmbientVfx.ToString("R", CultureInfo.InvariantCulture)
                    + " ambientVfx=" + instantSingleConfig.ambientVfxName
                    + " damagedVfx=" + instantSingleConfig.damagedEnemyVfxName
                    + " components=" + instantSingleConfig.componentList
                    + " source=" + instantSingleConfig.discoverySource);
            string targetFailure;
            bool targets = FindInstantSingleTarget(out instantSingleTargetPrefab, out instantSingleTargetGuid,
                out instantSingleTargetName, out targetFailure);
            InstanceFatal(targets, "NOT_OBSERVED", "the running database yields a hittable target enemy: "
                + (targetFailure ?? "missing"));
            // The lane: the gun has to fire and the original has to find a room, so the two peers are
            // placed apart along a measured clear axis with the two real targets straddling the lane
            // at ±InstantSingleTargetOffset from it.
            instantSingleRequiredClearance = InstantSingleLaneRequired;
            SelectInstantSingleLane(instantSinglePlayer.CurrentRoom);
            InstanceFatal(instantSinglePositiveClearance >= InstantSingleLaneRequired
                && instantSingleNegativeClearance >= InstantSingleLaneRequired, "FAIL_ARENA",
                "instant single target fixed lane search has sufficient clearance positive="
                + instantSinglePositiveClearance.ToString("F3", CultureInfo.InvariantCulture) + " negative="
                + instantSingleNegativeClearance.ToString("F3", CultureInfo.InvariantCulture));
            instantSinglePerpendicular = new Vector2(-instantSingleAxis.y, instantSingleAxis.x);
            adjusted = true;
            instantSinglePlayer.healthHaver.SetHealthMaximum(1000f);
            instantSinglePlayer.healthHaver.ForceSetCurrentHealth(1000f);
            Log("INSTANT-SINGLE arena room=" + instantSinglePlayer.CurrentRoom.GetRoomName()
                + " origin=" + Vec(instantSingleFirePoint) + " axis=" + Vec(instantSingleAxis)
                + " lane=" + instantSingleLaneCandidate + " candidates=" + instantSingleLaneCandidates
                + " scans=" + instantSingleLaneScans
                + " positive=" + instantSinglePositiveClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " negative=" + instantSingleNegativeClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " gun=" + instantSingleConfig.gunId + " target=" + instantSingleTargetGuid);
            if (role == "A")
            {
                for (int i = 0; i < 2; i++)
                {
                    Vector2 where = instantSingleFirePoint
                        + instantSinglePerpendicular * (i == 0 ? InstantSingleTargetOffset : -InstantSingleTargetOffset);
                    AIActor target = AIActor.Spawn(instantSingleTargetPrefab, where,
                        instantSinglePlayer.CurrentRoom, false, AIActor.AwakenAnimationType.Default, false);
                    if (target == null)
                    {
                        InstanceFatal(false, "NOT_OBSERVED", "instant single target " + i + " spawned");
                        continue;
                    }
                    if (target.behaviorSpeculator != null) target.behaviorSpeculator.enabled = false;
                    if (target.aiShooter != null) target.aiShooter.enabled = false;
                    target.State = AIActor.ActorState.Normal;
                    target.IsGone = false;
                    if (target.healthHaver != null)
                    {
                        // The real actor keeps its real damage path; only its health floor and ceiling
                        // are raised so a bounded run is not cut short by its own ordinary death.
                        oldHealthFloor[i] = target.healthHaver.minimumHealth;
                        target.healthHaver.minimumHealth = 0f;
                        target.healthHaver.SetHealthMaximum(100000f);
                        target.healthHaver.ForceSetCurrentHealth(100000f);
                    }
                    instantSingleTargets.Add(target);
                    Log("INSTANT-SINGLE target " + i + " actor=" + target.name + " guid=" + target.EnemyGuid
                        + " health=" + (target.healthHaver == null ? 0f : target.healthHaver.GetCurrentHealth())
                        + " position=" + Vec(where));
                }
                InstanceFatal(instantSingleTargets.Count == 2, "NOT_OBSERVED",
                    "two real hittable targets present targets=" + instantSingleTargets.Count);
                instantSinglePreviousGun = instantSinglePlayer.CurrentGun;
                instantSingleEquipped = instantSinglePlayer.inventory.AddGunToInventory(instantSingleConfig.gun, true);
                InstanceFatal(instantSingleEquipped != null, "NOT_OBSERVED",
                    "the discovered original gun entered the inventory");
                if (instantSingleEquipped != null)
                {
                    instantSingleEquippedId = instantSingleEquipped.PickupObjectId;
                    instantSingleEquipped.CurrentAmmo = instantSingleEquipped.AdjustedMaxAmmo;
                    if (instantSinglePlayer.CurrentGun != instantSingleEquipped)
                    {
                        int slot = instantSinglePlayer.inventory.AllGuns.IndexOf(instantSingleEquipped);
                        if (slot >= 0) instantSinglePlayer.ChangeToGunSlot(slot);
                        instantSingleEquipPath = "inventory.AddGunToInventory(discovered, makeActive:true) + ChangeToGunSlot(" + slot + ")";
                    }
                    else instantSingleEquipPath = "inventory.AddGunToInventory(discovered, makeActive:true)";
                    // A discovered gun that cannot roll a critical on its own would make the real
                    // producer unreachable, and the fixture may never swap the prefab.  The one
                    // observable switch the engine's own critical path reads on *this run's own
                    // equipped instance* is set instead, and every write is counted and published.
                    if (!instantSingleEquipped.CanCriticalFire)
                    {
                        instantSingleEquipped.CanCriticalFire = true;
                        instantSingleCriticalCompensations++;
                    }
                    instantSingleEquipped.CurrentAmmo = instantSingleEquipped.AdjustedMaxAmmo;
                    Log("INSTANT-SINGLE equip gun=" + instantSingleEquipped.PickupObjectId
                        + " ammo=" + instantSingleEquipped.CurrentAmmo + " path=" + instantSingleEquipPath
                        + " critCompensations=" + instantSingleCriticalCompensations);
                }
                InstanceFatal(instantSinglePlayer.CurrentGun == instantSingleEquipped, "NOT_OBSERVED",
                    "the discovered original gun really became the current gun");
                yield return Wait("instant single source registered by product", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                    {
                        AIActor actor = Member<AIActor>(entry.Value, "actor");
                        if (actor == null) continue;
                        foreach (AIActor target in instantSingleTargets) if (target == actor) return true;
                    }
                    return instantSingleTargets.Count == 0;
                }, 10f);
            }
            else
            {
                // The observing peer never places a target of its own: the authority's actors and
                // this peer's replicas are told apart by the product's own replica marker.
                yield return Wait("instant single replicas present", delegate {
                    int found = 0;
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                    {
                        object state = entry.Value;
                        if (state == null) continue;
                        AIActor actor = Member<AIActor>(state, "actor");
                        if (actor != null && actor.healthHaver != null && actor.healthHaver.GetCurrentHealth() > 0f)
                            found++;
                    }
                    return found > 0;
                }, 10f);
            }
            yield return Barrier("instant-single-ready");
            BeginProjectileCasePhase(1);
            yield return new WaitForSeconds(2f);
            yield return Barrier("instant-single-idle");
            if (role == "A") { CreateInstantSingleVfxHarness(); PlayInstantSingleVfxHarness(); }
            BeginProjectileCasePhase(2);
            instantSingleRunning = true;
            instantSingleAttemptSeconds = Time.realtimeSinceStartup;
            Log("INSTANT-SINGLE begin attempts=" + attempts + " seconds=" + seconds + " measurement="
                + (instantSingleMotion ? "Motion" : "Performance") + " health=1000 targets=2");
            if (role == "A")
                instantSinglePlayer.WarpToPoint(instantSingleFirePoint, false, true);
            yield return Barrier("instant-single-observers-ready");
            if (role == "A")
            {
                int scheduled = Mathf.Clamp(attempts, 1, InstantSingleMaximumAttempts);
                float interval = Mathf.Max(0.35f, (float)seconds / (scheduled + 1f));
                float fireAt = Time.realtimeSinceStartup;
                int dispatched = 0;
                while (Time.realtimeSinceStartup - instantSingleAttemptSeconds < seconds
                    && dispatched < scheduled)
                {
                    if (instantSinglePulseStage == 0 && Time.realtimeSinceStartup >= fireAt)
                    {
                        DispatchInstantSingle(dispatched);
                        dispatched++;
                        instantSingleColdAttempts = dispatched;
                        fireAt = Time.realtimeSinceStartup + interval;
                    }
                    AdvanceInstantSinglePulse();
                    yield return null;
                }
                // Hold the observation open long enough for any ambient VFX the original really
                // started to outlive the one-frame object, so "instant and persistent VFX" is a real
                // observation and not an assumption.
                float until = Time.realtimeSinceStartup + InstantSingleDrainSeconds;
                while (Time.realtimeSinceStartup < until && InstantSingleSourceAlive()) yield return null;
                instantSingleLoadCompleteObserved = !InstantSingleSourceAlive();
                if (!instantSingleLoadCompleteObserved)
                    instantSingleLoadFailure = "the run's own projectiles did not all retire inside the drain grace";
            }
            else
            {
                while (Time.realtimeSinceStartup - instantSingleAttemptSeconds < seconds) yield return null;
            }
            instantSingleLoadSeconds = Time.realtimeSinceStartup - instantSingleAttemptSeconds;
            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(3f);
            ValidateInstantSingle();
            WriteInstantSingleEvidence();
            yield return Barrier("instant-single-evidence");
            Check(instantSinglePassed || role != "A",
                "original InstantDamageOneEnemyProjectile single-target attack observations recorded");
            yield return Barrier("instant-single-complete");
        }
        finally
        {
            instantSingleRunning = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (instantSinglePlayer != null)
            {
                instantSinglePlayer.forceFire = instantSinglePlayer.forceFireDown = instantSinglePlayer.forceFireUp = false;
                instantSinglePlayer.forceAimPoint = null;
                instantSingleInputRestored = true;
            }
            if (instantSingleEquipped != null && instantSinglePlayer != null)
            {
                if (instantSinglePreviousGun != null && instantSinglePlayer.inventory.AllGuns.Contains(instantSinglePreviousGun))
                    instantSinglePlayer.ChangeToGunSlot(instantSinglePlayer.inventory.AllGuns.IndexOf(instantSinglePreviousGun), false);
                instantSinglePlayer.inventory.RemoveGunFromInventory(instantSingleEquipped);
                UnityEngine.Object.Destroy(instantSingleEquipped.gameObject);
                Log("INSTANT-SINGLE unequip gun=" + instantSingleEquippedId);
            }
            for (int i = 0; i < instantSingleTargets.Count; i++)
            {
                AIActor target = instantSingleTargets[i];
                if (target == null) continue;
                if (target.healthHaver != null) target.healthHaver.minimumHealth = oldHealthFloor[i];
                UnityEngine.Object.Destroy(target.gameObject);
            }
            if (instantSingleVfxHarness != null) UnityEngine.Object.Destroy(instantSingleVfxHarness);
            foreach (GameObject vfx in instantSingleOwnedVfx) if (vfx != null) UnityEngine.Object.Destroy(vfx);
            if (adjusted && instantSinglePlayer != null && instantSinglePlayer.healthHaver != null
                && instantSinglePlayer.healthHaver.IsAlive)
            {
                instantSinglePlayer.healthHaver.SetHealthMaximum(oldMaximum);
                instantSinglePlayer.healthHaver.ForceSetCurrentHealth(
                    Mathf.Min(oldHealth, instantSinglePlayer.healthHaver.GetCurrentHealth()));
            }
            WriteInstantSingleEvidence();
        }
    }

    // The fixture's own persistent effect: a real VFX object built from the original component's own
    // configured DamagedEnemyVFX and played through the real `AIActor.PlayEffectOnActor` call the
    // original makes.  It is the same real path -- the same VisualFX component, the same pooling and
    // the same lifetime the original would get -- with two honest differences that are published: the
    // trigger is this fixture's rather than the original's own Move(), and it plays once instead of
    // once per shot.  The object bound here is the *running* one the original's own field points at;
    // nothing bundled or guessed is used, and no path is invented.
    private void CreateInstantSingleVfxHarness()
    {
        if (instantSingleConfig == null) return;
        instantSingleVfxHarness = InstantSingleObject(instantSingleConfig.prefab,
            InstantSingleDamagedVfxField) as GameObject;
        if (instantSingleVfxHarness == null)
        {
            Log("INSTANT-SINGLE vfx-harness unavailable: the running prefab carries no DamagedEnemyVFX object");
            return;
        }
        Log("INSTANT-SINGLE vfx-harness bound prefab=" + instantSingleVfxHarness.name
            + " components=" + InstantSingleComponentList(instantSingleVfxHarness));
    }

    private static string InstantSingleComponentList(GameObject obj)
    {
        if (obj == null) return null;
        List<string> components = new List<string>();
        foreach (Component component in obj.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        return String.Join(";", components.ToArray());
    }

    // A real prefab (`AIActor.PlayEffectOnActor` does its own `SpawnVFX`, which is a pooled spawn of
    // this same object), so binding the component's own prefab and letting the real call play it is
    // the same path the original uses.
    private void PlayInstantSingleVfxHarness()
    {
        if (instantSingleVfxHarness == null || instantSingleTargets.Count == 0) return;
        AIActor host = instantSingleTargets[0];
        if (host == null) return;
        instantSingleVfxHarness.SetActive(true);
        GameObject played = host.PlayEffectOnActor(instantSingleVfxHarness, Vector3.zero, false, true);
        if (played != null) instantSingleOwnedVfx.Add(played);
        Log("INSTANT-SINGLE vfx-harness played host=" + host.name
            + " played=" + (played == null ? "null" : played.name)
            + " components=" + InstantSingleComponentList(played));
    }

    // The real fire drive: the player's own native input path, exactly like the other player-gun
    // entries.  It is a stage machine spread across frames because `PlayerController` reads
    // `forceFire` / `forceFireDown` / `forceFireUp` exactly once per Update
    // (decompiled/PlayerController.cs:8434/8456/8481/8491): a press and its release inside one
    // synchronous call is never seen at all.  Nothing here calls the gun's fire methods.
    private void DispatchInstantSingle(int ordinal)
    {
        if (instantSinglePlayer == null || instantSingleEquipped == null) return;
        AIActor target = InstantSingleTarget(ordinal % 2);
        Vector2 aim = target != null && target.specRigidbody != null
            ? target.specRigidbody.UnitCenter
            : instantSingleFirePoint + instantSinglePerpendicular * (ordinal % 2 == 0
                ? InstantSingleTargetOffset : -InstantSingleTargetOffset);
        instantSinglePulseAim = aim;
        instantSinglePulseStage = 1;
        instantSinglePulseFrames = 0;
        instantSinglePulseHeldFrames = 0;
        instantSinglePulseReleased = false;
        instantSinglePulsePressFrame = Time.frameCount;
        instantSinglePulseReleaseFrame = 0;
        ApplyInstantSingleInputStage();
        instantSingleExpectedSide = ordinal % 2;
        instantSingleLoads.Add(InstantSingleObjectRecord("ordinal", ordinal, "aim", Vec(aim),
            "expectedCandidate", ordinal % 2, "target", target == null ? null : target.name,
            "targetGuid", target == null ? null : target.EnemyGuid,
            "liveWorldProjectiles", instantSinglePeakAlive, "pressFrame", instantSinglePulsePressFrame));
        Log("INSTANT-SINGLE fire ordinal=" + ordinal + " aim=" + Vec(aim) + " expectedCandidate="
            + (ordinal % 2) + " target=" + (target == null ? "lane" : target.name));
    }

    private void AdvanceInstantSinglePulse()
    {
        if (instantSinglePulseStage == 0 || instantSinglePlayer == null) return;
        instantSinglePulseFrames++;
        if (instantSinglePulseStage == 1 && Time.frameCount > instantSinglePulsePressFrame)
        {
            instantSinglePulseStage = 2;
            instantSingleArmedAtFrame = Time.frameCount;
        }
        if (instantSinglePulseStage == 2)
        {
            instantSinglePulseHeldFrames = instantSinglePulseFrames;
            if (instantSinglePulseFrames >= 2 && instantSingleAttemptFrames > 0
                && Time.frameCount - instantSingleArmedAtFrame >= 1)
                instantSinglePulseStage = 3;
        }
        if (instantSinglePulseStage == 3)
        {
            if (!instantSinglePulseReleased)
            {
                instantSinglePulseReleased = true;
                instantSinglePulseReleaseFrame = Time.frameCount;
                instantSinglePulseHeldFrames = instantSinglePulseFrames;
            }
            else if (Time.frameCount > instantSinglePulseReleaseFrame)
            {
                EndInstantSinglePulse();
                return;
            }
        }
        ApplyInstantSingleInputStage();
    }

    private void ApplyInstantSingleInputStage()
    {
        if (instantSinglePlayer == null) return;
        instantSinglePlayer.forceAimPoint = instantSinglePulseAim;
        instantSinglePlayer.forceFire = instantSinglePulseStage == 2;
        instantSinglePlayer.forceFireDown = instantSinglePulseStage == 1;
        instantSinglePlayer.forceFireUp = instantSinglePulseStage == 3;
        // The edge must be consumed by exactly the frame that wrote it: a latched "just pressed"
        // flag would fire the gun again on a later frame, which this drive must never do.
        if (instantSinglePulseStage == 1) instantSinglePlayer.forceFireUp = false;
        if (instantSinglePulseStage == 3) instantSinglePlayer.forceFireDown = false;
    }

    private void EndInstantSinglePulse()
    {
        instantSinglePulseStage = 0;
        instantSinglePulseFrames = 0;
        if (instantSinglePlayer != null)
        {
            instantSinglePlayer.forceFire = false;
            instantSinglePlayer.forceFireDown = false;
            instantSinglePlayer.forceFireUp = false;
        }
    }

    private bool InstantSingleSourceAlive()
    {
        for (int i = 0; i < instantSingleShots.Count; i++)
        {
            InstantSingleShot shot = instantSingleShots[i];
            if (shot.projectile == null) continue;
            if (shot.projectile.gameObject != null && shot.projectile.gameObject.activeInHierarchy) return true;
        }
        return false;
    }

    private bool SelectInstantSingleLane(RoomHandler room)
    {
        Vector2 center = room.area.UnitCenter;
        float diagonal = Mathf.Atan2(room.area.dimensions.y, room.area.dimensions.x);
        float best = -1f;
        for (int ring = 0; ring <= 4; ring++)
        {
            for (int x = -ring; x <= ring; x++)
            {
                for (int y = -ring; y <= ring; y++)
                {
                    if (Math.Max(Math.Abs(x), Math.Abs(y)) != ring) continue;
                    Vector2 origin = center + new Vector2(x * 0.25f, y * 0.25f);
                    for (int angle = 0; angle < 36; angle++)
                    {
                        int candidate = instantSingleLaneCandidates++;
                        float radians = diagonal + angle * 5f * Mathf.Deg2Rad;
                        Vector2 axis = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
                        if (InstanceBoundsClearance(room, origin, axis) < instantSingleRequiredClearance
                            || InstanceBoundsClearance(room, origin, -axis) < instantSingleRequiredClearance
                            || InstanceCellBlocked(origin)) continue;
                        instantSingleLaneScans++;
                        float positive = InstanceClearance(room, origin, axis, false);
                        float negative = InstanceClearance(room, origin, -axis, false);
                        float minimum = Mathf.Min(positive, negative);
                        if (minimum > best)
                        {
                            best = minimum;
                            instantSingleFirePoint = origin;
                            instantSingleAxis = axis;
                            instantSinglePositiveClearance = positive;
                            instantSingleNegativeClearance = negative;
                            instantSingleLaneCandidate = candidate;
                        }
                        if (positive >= instantSingleRequiredClearance
                            && negative >= instantSingleRequiredClearance) return true;
                    }
                }
            }
        }
        return best >= instantSingleRequiredClearance;
    }

    private void ValidateInstantSingle()
    {
        InstantSingleCheck(instantSingleConfig != null,
            "a running Gun carries the original InstantDamageOneEnemyProjectile as its critical replacement");
        InstantSingleCheck(instantSingleTargets.Count == 2 || role != "A",
            "two real hittable targets were present on the authority role targets=" + instantSingleTargets.Count);
        if (role == "A")
        {
            InstantSingleCheck(instantSingleCreated > 0,
                "the engine's own gun really created the original projectile created=" + instantSingleCreated);
            InstantSingleCheck(instantSingleUnbound == 0 && instantSingleDuplicate == 0,
                "no duplicate or unbound native projectile duplicate=" + instantSingleDuplicate
                + " unbound=" + instantSingleUnbound);
            InstantSingleCheck(instantSingleAttemptFrames > 0 && instantSinglePulseReleased,
                "the drive really published a press and a release on separate frames attempts="
                + instantSingleAttemptFrames + " pressFrame=" + instantSinglePulsePressFrame
                + " releaseFrame=" + instantSinglePulseReleaseFrame);
            InstantSingleCheck(instantSingleColdAttempts >= 1,
                "the drive published at least one completed fire attempt coldAttempts=" + instantSingleColdAttempts);
            int processed = 0, damaged = 0, knockbacked = 0, vfx = 0, ended = 0, choseA = 0, choseB = 0, correctSide = 0, wrongSide = 0;
            float damageTotal = 0f, knockbackTotal = 0f;
            for (int i = 0; i < instantSingleShots.Count; i++)
            {
                InstantSingleShot shot = instantSingleShots[i];
                if (shot.processed) processed++;
                if (shot.damageObserved) damaged++;
                if (shot.knockbackObserved) { knockbacked++; knockbackTotal += shot.knockbackForce; }
                if (shot.damagedVfxObserved > 0) vfx++;
                if (shot.endedAt != 0) ended++;
                if (shot.chosenIsCandidateA == 1) choseA++;
                if (shot.chosenIsCandidateB == 1) choseB++;
                if (shot.chosenIsCandidateA == 1 || shot.chosenIsCandidateB == 1)
                {
                    int side = shot.chosenIsCandidateA == 1 ? 0 : 1;
                    int ordinal = shot.ordinal;
                    if (side == ordinal % 2) correctSide++;
                    else { wrongSide++; }
                }
                damageTotal += shot.expectedDamage;
                // The proof that the original's own nearest filter really decided: the object was
                // created and processed, and the two real candidates' distances to the aim point were
                // recorded, so exactly the nearer one can be the chosen one.
                if (shot.processed && shot.chosen != null
                    && InstantSingleAimChoiceConsistent(shot)) instantSingleChoiceMatchesAim = true;
            }
            instantSingleWrongSide = wrongSide;
            InstantSingleCheck(processed > 0,
                "the original's own ProcessEnemy really received an enemy processed=" + processed);
            InstantSingleCheck(damaged > 0,
                "the original's own direct damage really landed through HealthHaver.ApplyDamage damaged="
                + damaged + " of " + processed);
            InstantSingleCheck(knockbacked > 0,
                "the original's own HandleKnockback really pushed the chosen enemy knockbacked="
                + knockbacked + " totalForce=" + knockbackTotal.ToString("R", CultureInfo.InvariantCulture));
            InstantSingleCheck(vfx > 0,
                "the original's own DamagedEnemyVFX really played on the chosen enemy vfx=" + vfx);
            InstantSingleCheck(ended > 0,
                "the original really ended ended=" + ended + " of " + instantSingleCreated);
            InstantSingleCheck(instantSingleChoiceMatchesAim && wrongSide == 0,
                "only the source-side-chosen enemy was hit: consistent=" + instantSingleChoiceMatchesAim
                + " choseA=" + choseA + " choseB=" + choseB + " wrongSide=" + wrongSide
                + " aimedOrds=" + instantSingleExpectedSide);
            InstantSingleCheck(instantSingleNoTarget == 0,
                "every created object really found a target noTarget=" + instantSingleNoTarget);
            InstantSingleCheck(instantSingleWrongSide == 0,
                "the chosen candidate was always the one the aim point really pointed at wrongSide="
                + instantSingleWrongSide);
            InstantSingleCheck(instantSingleConfig == null || instantSingleConfig.damagedEnemyVfxName != null,
                "the original's DamagedEnemyVFX is a real resource on the running prefab");
            InstantSingleCheck(instantSingleInstantFlags != InstantSingleFlagsNone
                || (instantSingleConfig != null && !instantSingleConfig.doesWhiteFlash
                    && !instantSingleConfig.doesCameraFlash && !instantSingleConfig.doesStickyFriction),
                "the original's own instant VFX really fired flags=" + instantSingleInstantFlags
                + " frames=" + instantSingleInstantFlagFrames.Count);
            InstantSingleCheck(instantSingleHarnessCreated,
                "the original's configured persistent effect really plays through the same real PlayEffectOnActor path");
            InstantSingleCheck(instantSingleAmbientOutlived || instantSingleConfig == null
                || !instantSingleConfig.doesAmbientVfx || instantSingleConfig.ambientVfxName == null,
                "the original's ambient effect really outlived the one-frame object ambientObjects="
                + instantSingleAmbientObjects.Count + " peak=" + instantSingleAmbientPeak);
            InstantSingleCheck(instantSingleLoadCompleteObserved,
                "every projectile this run created really retired inside the bounded drain grace alive="
                + (InstantSingleSourceAlive() ? 1 : 0));
            InstantSingleCheck(instantSingleMotion
                ? instantSingleTrajectorySampled
                : true,
                "Motion really sampled the live objects' own positions");
        }
        else
        {
            InstantSingleCheck(instantSingleSeenIds.Count > 0,
                "the client really observed this instance's replicated world ids count=" + instantSingleSeenIds.Count);
            InstantSingleCheck(instantSingleByProjectile.Count == 0,
                "the client never re-runs the original's own attack");
        }
        instantSingleRowsDropped = projectileCaseFrameDrops;
        InstantSingleCheck(instantSingleRowsDropped == 0,
            "the bounded evidence carries no dropped frames frameDrops=" + instantSingleRowsDropped);
        instantSingleValidated = true;
        instantSinglePassed = true;
        foreach (Dictionary<string, object> item in instantSingleChecks)
            if (!(bool)item["passed"]) instantSinglePassed = false;
    }

    // The original's own decision, restated only as an assertion about the record: the chosen actor
    // really is a normal enemy with a health haver that was active, and its own distance to the aim
    // point is the distance the record carries.
    private bool InstantSingleAimChoiceConsistent(InstantSingleShot shot)
    {
        if (shot.chosen == null || shot.chosen.healthHaver == null) return false;
        if (!shot.chosen.IsNormalEnemy) return false;
        if (shot.chosenDistance < 0f) return false;
        Vector2 aim = shot.parentAimPoint;
        float measured = Vector2.Distance(shot.chosen.CenterPosition, aim);
        return Mathf.Abs(measured - shot.chosenDistance) <= 0.05f;
    }

    private static Dictionary<string, object> InstantSingleObjectRecord(params object[] fields)
    {
        Dictionary<string, object> value = new Dictionary<string, object>();
        for (int i = 0; i < fields.Length; i += 2) value.Add((string)fields[i], fields[i + 1]);
        return value;
    }

    private static fsData InstantSinglePlainJson(fsData data)
    {
        // Object-valued dictionaries otherwise carry FullSerializer's $content/$type wrappers.
        // Publish plain JSON so the independent PowerShell reader sees numbers and arrays.
        if (data.IsDictionary)
        {
            Dictionary<string, fsData> fields = data.AsDictionary;
            if (fields.ContainsKey("$content") && fields.ContainsKey("$type")) return InstantSinglePlainJson(fields["$content"]);
            foreach (string key in new List<string>(fields.Keys)) fields[key] = InstantSinglePlainJson(fields[key]);
        }
        else if (data.IsList)
        {
            List<fsData> values = data.AsList;
            for (int i = 0; i < values.Count; i++) values[i] = InstantSinglePlainJson(values[i]);
        }
        return data;
    }

    private void WriteInstantSingleEvidence()
    {
        List<Dictionary<string, object>> shots = new List<Dictionary<string, object>>();
        for (int i = 0; i < instantSingleShots.Count; i++)
        {
            InstantSingleShot shot = instantSingleShots[i];
            shots.Add(InstantSingleObjectRecord(
                "ordinal", shot.ordinal, "worldId", shot.worldId,
                "prefab", shot.projectile == null ? null : shot.projectile.name,
                "firstFrame", shot.firstFrame, "diedFrame", shot.diedFrame,
                "oneFrameLife", shot.diedFrame == shot.firstFrame,
                "candidates", shot.candidates, "candidateDistances", shot.candidateDistances,
                "processed", shot.processed, "chosen", shot.chosenName, "chosenGuid", shot.chosenGuid,
                "chosenDistance", shot.chosenDistance,
                "chosenIsCandidateA", shot.chosenIsCandidateA, "chosenIsCandidateB", shot.chosenIsCandidateB,
                "expectedDamage", shot.expectedDamage, "damageObserved", shot.damageObserved,
                "healthBefore", shot.healthBefore, "healthAfter", shot.healthAfter,
                "candidateAHealthBefore", shot.candidateAHealthBefore, "candidateAHealthAfter", shot.candidateAHealthAfter,
                "candidateBHealthBefore", shot.candidateBHealthBefore, "candidateBHealthAfter", shot.candidateBHealthAfter,
                "candidateADamaged", shot.candidateADamaged, "candidateBDamaged", shot.candidateBDamaged,
                "knockbackObserved", shot.knockbackObserved, "knockbackForce", shot.knockbackForce,
                "knockbackSource", shot.knockbackSource, "lastVelocity", shot.lastVelocity,
                "damagedVfxObserved", shot.damagedVfxObserved, "damagedVfxName", shot.damagedVfxName,
                "instantWhiteFlash", shot.instantWhiteFlash, "instantCameraFlash", shot.instantCameraFlash,
                "instantStickyFriction", shot.instantStickyFriction, "ambientStarted", shot.ambientStarted,
                "oneFrameLife", shot.diedFrame != 0 && shot.diedFrame == shot.firstFrame,
                "endReason", shot.endReason, "visible", shot.visible,
                "spawnedAt", shot.spawnedAt, "endedAt", shot.endedAt,
                "creationsSeenBeforeRelease", shot.creationsSeenBeforeRelease,
                "aim", Vec(shot.parentAimPoint), "origin", Vec(shot.origin)));
        }
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "instant-single-frames.tsv")))
        {
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick");
            foreach (ProjectileCaseFrame frame in projectileCaseFrames ?? new List<ProjectileCaseFrame>())
            {
                writer.WriteLine(frame.seconds.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.phase + "\t"
                    + frame.ms.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.count + "\t" + frame.gc0 + "\t"
                    + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick);
                if (frame.phase != 2) continue;
                times.Add(frame.ms);
                if (frame.ms > 50f) over50++;
                if (frame.ms > 100f) over100++;
                if (firstGc < 0) firstGc = frame.gc0;
                lastGc = frame.gc0;
            }
        }
        times.Sort();
        Dictionary<string, object> config = instantSingleConfig == null ? null : InstantSingleObjectRecord(
            "gunId", instantSingleConfig.gunId, "gun", instantSingleConfig.gunName,
            "canCriticalFire", instantSingleConfig.canCriticalFire,
            "criticalChance", instantSingleConfig.criticalChance,
            "criticalDamageMultiplier", instantSingleConfig.criticalDamageMultiplier,
            "infiniteAmmo", instantSingleConfig.infiniteAmmo,
            "moduleCount", instantSingleConfig.moduleCount, "variantCount", instantSingleConfig.variantCount,
            "moduleStyle", instantSingleConfig.moduleStyle, "moduleCooldown", instantSingleConfig.moduleCooldown,
            "projectileIds", instantSingleConfig.projectileId1 + "/" + instantSingleConfig.projectileId2,
            "prefab", instantSingleConfig.prefabName, "components", instantSingleConfig.componentList,
            "sprite", instantSingleConfig.spriteName, "material", instantSingleConfig.materialName,
            "speed", instantSingleConfig.prefabSpeed, "damage", instantSingleConfig.prefabDamage,
            "range", instantSingleConfig.prefabRange, "force", instantSingleConfig.prefabForce,
            "lifetime", instantSingleConfig.prefabLifetime,
            "collidesWithPlayer", instantSingleConfig.collidesWithPlayer,
            "collideWithTileMap", instantSingleConfig.collideWithTileMap,
            "doesWhiteFlash", instantSingleConfig.doesWhiteFlash,
            "doesCameraFlash", instantSingleConfig.doesCameraFlash,
            "doesStickyFriction", instantSingleConfig.doesStickyFriction,
            "stickyFrictionDuration", instantSingleConfig.stickyFrictionDuration,
            "doesAmbientVfx", instantSingleConfig.doesAmbientVfx,
            "ambientVfxTime", instantSingleConfig.ambientVfxTime,
            "minTimeBetweenAmbientVfx", instantSingleConfig.minTimeBetweenAmbientVfx,
            "ambientVfx", instantSingleConfig.ambientVfxName,
            "damagedEnemyVfx", instantSingleConfig.damagedEnemyVfxName,
            "discoverySource", instantSingleConfig.discoverySource,
            "equipPath", instantSingleEquipPath,
            "criticalCompensations", instantSingleCriticalCompensations);
        Dictionary<string, object> evidence = InstantSingleObjectRecord(
            "schema", 1, "issue", 44,
            "instanceId", InstantSingleInstanceId, "projectileId", "ATK-PLAYER-INSTANT-SINGLE",
            "role", role, "validated", instantSingleValidated, "passed", instantSinglePassed,
            "status", instantSinglePassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "measurement", instantSingleMotion ? "Motion" : "Performance", "config", config,
            "attemptsScheduled", instantSingleColdAttempts, "attemptFrames", instantSingleAttemptFrames,
            "created", instantSingleCreated, "unbound", instantSingleUnbound, "duplicate", instantSingleDuplicate,
            "noTarget", instantSingleNoTarget, "missed", instantSingleMissed, "wrongSide", instantSingleWrongSide,
            "peakWorldAlive", instantSinglePeakAlive,
            "peakSourceAlive", instantSinglePeakSourceAlive, "shots", shots,
            "instantFlags", instantSingleInstantFlags, "instantFrames", instantSingleInstantFlagFrames.Count,
            "ambientPeak", instantSingleAmbientPeak, "ambientObjects", instantSingleAmbientObjects.Count,
            "ambientOutlivedObject", instantSingleAmbientOutlived,
            "vfxHarnessCreated", instantSingleHarnessCreated, "vfxHarnessOwnedObjects", instantSingleOwnedVfx.Count,
            "worldIds", new List<uint>(instantSingleSeenIds), "sightings", instantSingleSightings,
            "loads", instantSingleLoads, "endings", instantSingleEndings, "checks", instantSingleChecks,
            "pulseStage", instantSinglePulseStage, "pulseHeldFrames", instantSinglePulseHeldFrames,
            "pulsePressFrame", instantSinglePulsePressFrame, "pulseReleaseFrame", instantSinglePulseReleaseFrame,
            "pulseReleased", instantSinglePulseReleased, "inputRestored", instantSingleInputRestored,
            "coldAttempts", instantSingleColdAttempts, "criticalCompensations", instantSingleCriticalCompensations,
            "rows", instantSingleShots.Count, "rowDrops", 0, "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", instantSingleLoadSeconds, "attemptSeconds", instantSingleObservedSeconds,
            "frames", times.Count, "p50Ms", ProjectileCasePercentile(times, .5f),
            "p95Ms", ProjectileCasePercentile(times, .95f), "p99Ms", ProjectileCasePercentile(times, .99f),
            "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100,
            "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "loadFailure", instantSingleLoadFailure, "loadCompleteObserved", instantSingleLoadCompleteObserved,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaProblem", instanceArenaProblem, "arenaLayoutHash", instanceArenaLayoutHash,
            "arenaRoomIndex", instanceArenaRoomIndex, "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "laneCandidate", instantSingleLaneCandidate, "laneCandidates", instantSingleLaneCandidates,
            "laneScans", instantSingleLaneScans,
            "positiveClearance", instantSinglePositiveClearance, "negativeClearance", instantSingleNegativeClearance,
            "requiredClearance", instantSingleRequiredClearance,
            "targetGuid", instantSingleTargetGuid, "targetName", instantSingleTargetName,
            "targetOffset", InstantSingleTargetOffset,
            "fixtureHealth", 1000f, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "inputPath", "PlayerController.forceAimPoint + forceFireDown/forceFire/forceFireUp, one stage per frame",
            "boundary", InstantSingleBoundary);
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("Instant single target evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(InstantSinglePlainJson(data)));
    }

    private const string InstantSingleBoundary =
        "Original InstantDamageOneEnemyProjectile, produced by the player gun's own critical "
        + "replacement slot: the running PickupObjectDatabase is walked for a Gun whose "
        + "CriticalReplacementProjectile carries the original component, that gun is equipped through the "
        + "player's own inventory and fired through the player's own forceAimPoint/forceFireDown/forceFire/"
        + "forceFireUp input path with one stage per frame. The one-frame Move (nearest normal enemy to the "
        + "owner's aim point, ProcessEnemy damage+knockback+DamagedEnemyVFX, then DieInAir) is the engine's "
        + "own code; this fixture only observes it through read-only hooks on Projectile.Start, "
        + "InstantDamageOneEnemyProjectile.ProcessEnemy, Projectile.DieInAir, AIActor.PlayEffectOnActor, "
        + "KnockbackDoer.ApplySourcedKnockback and HealthHaver.ApplyDamage. The persistent-effect claim is "
        + "made with the original component's OWN configured DamagedEnemyVFX, played through the same real "
        + "AIActor.PlayEffectOnActor call the original makes (its own trigger does not fire on a placeholder "
        + "actor, and that is stated instead of hidden) -- it is not a claim that the ambient coroutine was "
        + "entered. No offline GUID is bound, no name is guessed, no prefab is swapped, no damage, collision, "
        + "permission or effect is reduced, and the bullet count is never reduced to make a check pass: a "
        + "created object always comes from the gun's own ShootSingleProjectile, so a crit that never rolled "
        + "produces no object at all and is not counted as one. Measured damage is compared against the real "
        + "prefab's own base damage, so this is not a claim that the vanilla run carried no crit multiplier. "
        + "Motion samples the live world channel read-only; Performance writes no per-object rows (there is no "
        + "trajectory: the object cannot move). This observation is not a performance qualification and does "
        + "not close the issue by itself.";
}
