// #48 (parent #23 / #14): the original vanilla `ProjectileTrailDamageZone` — a zone that a
// projectile trail spawns along its own flight and that damages what it overlaps *after* a delay.
//
// What the original components really do (Assembly-CSharp.dll):
//   * `ProjectileSpawnedTrailModifier.Update`  accumulates `BraveTime.DeltaTime` into `m_elapsed`
//     and, once `m_elapsed > SpawnPeriod`, subtracts `SpawnPeriod` and calls
//     `SpawnManager.SpawnVFX(TrailPrefab, srb.UnitCenter.ToVector3ZisY() + WorldSpaceSpawnOffset,
//     Quaternion.identity)` — i.e. the trail zone is a *pooled VFX prefab* dropped at a fixed
//     world-space offset under the owning projectile, once per its own period.
//   * `SpawnManager.SpawnVFX` -> `PoolManager.Spawn` -> `SpawnPool.BroadcastMessage("OnSpawned")`,
//     which is what reaches `ProjectileTrailDamageZone.OnSpawned()` and starts its coroutine.
//   * `ProjectileTrailDamageZone.HandleSpawnBehavior` waits `delayTime` (accumulated frame by
//     frame from `BraveTime.DeltaTime`), then calls
//     `PhysicsEngine.Instance.GetOverlappingRigidbodies(GetComponent<SpeculativeRigidbody>())`
//     exactly once, applies `damageToDeal` as `CoreDamageTypes.Fire` to each overlapping AIActor
//     that has a health haver, optionally calls `ApplyEffect(FireEffect)`, then waits
//     `additionalDestroyTime` real seconds and retires itself with `SpawnManager.Despawn`.
// So the spawn period, the spawn position, the delay, the one-shot overlap damage, the optional
// fire effect and the retirement are all the engine's own code. This entry drives the original
// producer and observes them; it never re-implements the trail, the delay or the damage.
//
// Boundaries (what this file does *not* claim)
//   * No offline prefab/GUID/name binding: the gun, its module, the (module, variant) slot, the
//     charge variant, the projectile prefab, the modifier's trail prefab and the trail zone
//     component are all read from the *running* `PickupObjectDatabase.Instance.Objects` by walking
//     every Gun's normal and charged module projectiles and keeping the ones whose own prefab
//     really carries `ProjectileSpawnedTrailModifier` whose `TrailPrefab` really carries
//     `ProjectileTrailDamageZone`. The published ids/names are the ones the database lookup
//     returned; nothing is restated from the record, from a decompiled default or from a guess.
//   * The number of overlaps the engine's own query returns and whether any damage/fire effect
//     really landed are *published*, not asserted. The shipped trail prefab's single collider is
//     an EnemyBlocker trigger and `PhysicsEngine.GetOverlappingRigidbodies` defaults to
//     `includeTriggers: false`, which its own first check applies to the *source* collider; the run
//     therefore measures this instead of assuming it either way. A run where the query returns
//     overlaps records the damage and the effect verbatim.
//   * Two peers compare the same authority moments by the source projectiles' real world IDs and by
//     the zones each end really produced from them. The client never drives input and never spawns
//     a zone itself: it only observes the zones its own replicated projectiles produce.
//   * Two fixed hittable targets are placed on the zone line so the target position before the
//     delay and at trigger time is a real measurement. They keep their normal damage and collision;
//     only the fixture's own health floor is raised and their AI is held still so the latency can
//     be measured against a fixed target.
//   * Performance never writes per-zone rows; it keeps the real counts, the real resource identity
//     and the lifecycle, and reuses the shared low-overhead frame series.
//
// The measurement modes and the request parameters are the existing ones
// (`-etgm-projectile-observation Motion|Performance`) and the load is the existing
// `-etgm-projectile-count` schedule. Both are consumed by the plan below.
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
    private const string TrailZoneInstanceId = "trail-zone-delayed-hit";
    // The offset this entry's own payload is dropped at is read from the discovered modifier
    // (`WorldSpaceSpawnOffset`), never assumed; the const below only bounds how far along the lane
    // the fixture needs the projectile to travel before a target can sit on the zone line.
    private const float TrailZoneSafetyMargin = 1.5f;
    private const float TrailZoneMinimumLane = 6f;
    // The fixture never invents a pass threshold: the required lane is the measured traversal the
    // real object needs before the first zone can land near a target, plus this margin.

    private bool TrailZoneMode { get { return projectileInstanceId == TrailZoneInstanceId; } }

    // The real runtime discovery result: the identity of the original trail-zone producer.
    private sealed class TrailZoneConfig
    {
        public Gun gun;
        public int gunId;
        public string gunName;
        public int moduleIndex, variantIndex;
        public int shootStyle;
        public bool chargedModule;
        // The discovered module's own charge data, read from the live module rather than from any
        // decompiled default. Which charge entry carries the modifier, and what the *next* entry's
        // charge time is, is what bounds the hold: the release selects the modifier-bearing entry
        // only while the charge stays below the next entry's own ChargeTime.
        public int chargeProjectileCount;
        public float selectedChargeTime, nextChargeTime, moduleMaxChargeTime, longestChargeTime;
        public string chargeProjectileTimes, chargeProjectileTypes;
        public int chargeModifierIndex;
        public Projectile prefab;
        public string prefabName, componentList;
        public float prefabSpeed, prefabDamage, prefabRange, prefabForce;
        public bool collidesWithPlayer, collidesWithEnemies;
        public ProjectileSpawnedTrailModifier modifier;
        public string modifierType;
        public string trailPrefabName;
        public float spawnPeriod;
        public Vector3 worldSpaceSpawnOffset;
        public bool inFlightSpawnTransform;
        public string spawnAudioEvent;
        public int trailPrefabComponents;
        public string trailComponentList;
        public string zonePrefabName;
        public float zoneDelay, zoneAdditional, zoneDamage;
        public bool zoneAppliesFire;
        public string zoneFireIdentifier;
        public bool zoneFireAffectsEnemies, zoneFireAffectsPlayers, zoneFireIgnitesGoops;
        public float zoneFireDuration, zoneFireDps;
        public int zoneFireFlames;
        public int zoneColliderCount, zoneTriggerColliders, zoneEnabledColliders, zoneLayer;
        public string zoneColliderSummary;
        public string discoverySource;
        public int gunsWithModifier, gunsWithZone;
        public string equipPath;
    }

    // One real zone instance: the pooled GameObject the modifier really spawned, the projectile
    // whose own modifier spawned it, and the real timeline of its own coroutine.
    private sealed class TrailZone
    {
        public GameObject instance;
        public ProjectileTrailDamageZone zone;
        public SpeculativeRigidbody rigidbody;
        public int epoch, ordinal;
        public Projectile source;
        public uint worldId;
        // Which product channel supplied `worldId`, published with the row so the identity can be
        // audited instead of being a bare number.
        public string identityChannel;
        public string sourcePrefab;
        public int spawnFrame;
        public long spawnTick;
        public float spawnAt;
        public Vector2 spawnPosition;
        public int queryFrame = -1;
        public long queryTick;
        public float queryAt;
        public int overlaps;
        public string overlapSummary;
        public int nearestTarget = -1;
        public float nearestTargetDistance = -1f;
        public Vector2 nearestTargetPosition;
        public int despawnFrame = -1;
        public long despawnTick;
        public float despawnAt;
        // The values read from this very instance at spawn time, so a per-instance difference from
        // the prefab is visible instead of being flattened into the discovery value.
        public float delayTime, additionalDestroyTime, damageToDeal;
        public bool appliesFire;
        public int damageEvents;
        public float damageTotal;
        public int damageTypes;
        public bool fireApplied;
        public bool complete;
    }

    private TrailZoneConfig trailZoneConfig;
    private readonly List<TrailZone> trailZones = new List<TrailZone>();
    private readonly Dictionary<SpeculativeRigidbody, TrailZone> trailZoneByRigidbody =
        new Dictionary<SpeculativeRigidbody, TrailZone>();
    private readonly Dictionary<GameObject, TrailZone> trailZoneByObject =
        new Dictionary<GameObject, TrailZone>();
    private readonly Dictionary<GameObject, int> trailZoneEpoch = new Dictionary<GameObject, int>();
    private readonly List<GameObject> trailZoneSources = new List<GameObject>();
    private readonly List<AIActor> trailZoneTargets = new List<AIActor>();
    private readonly Dictionary<AIActor, Vector2> trailZoneTargetSpawnPosition = new Dictionary<AIActor, Vector2>();
    private readonly List<Dictionary<string, object>> trailZoneChecks = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> trailZoneLoads = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> trailZoneSightings = new List<Dictionary<string, object>>();
    private readonly HashSet<uint> trailZoneSeenIds = new HashSet<uint>();
    private readonly Dictionary<uint, long> trailZoneFirstSeen = new Dictionary<uint, long>();
    private readonly Dictionary<Projectile, uint> trailZoneWorldIds = new Dictionary<Projectile, uint>();
    // The modifier whose own Update is on the stack right now. The zone spawn is synchronous inside
    // it, so a single slot is exact and there is no window for a different projectile to be blamed.
    private ProjectileSpawnedTrailModifier trailZoneSpawnContext;
    private PlayerController trailZonePlayer;
    private Gun trailZoneEquipped, trailZonePreviousGun;
    private AIActor trailZoneTargetPrefab;
    private string trailZoneTargetGuid, trailZoneTargetName;
    private Vector2 trailZoneFirePoint, trailZoneAxis;
    private float trailZonePositiveClearance, trailZoneNegativeClearance;
    private float trailZoneRequiredClearance;
    private float trailZoneZoneOffsetY;
    private string trailZoneEquipPath;
    private int trailZoneLaneCandidate, trailZoneLaneCandidates, trailZoneLaneScans;
    private bool trailZoneRunning, trailZoneMotion, trailZoneValidated, trailZonePassed;
    private bool trailZoneLoadCompleteObserved;
    private string trailZoneLoadFailure;
    private int trailZoneCreated, trailZoneCreatedDiscoveredPrefab, trailZoneCreatedOtherVariant;
    private int trailZoneUnbound, trailZonePeakAlive, trailZoneSourcePeak;
    private int trailZoneSpawned, trailZoneDespawned, trailZoneQueryObserved, trailZoneMaxEpoch;
    private int trailZoneOverlapsTotal, trailZoneDamageEvents, trailZoneFireEffects;
    private float trailZoneDamageTotal;
    private int trailZoneRowsDropped, trailZoneRowCap;
    private int trailZoneDispatched;
    private int trailZonePulseStage, trailZonePulseFrames, trailZonePulsePressFrame, trailZonePulseReleaseFrame;
    private int trailZonePulseHeldFrames, trailZoneChargeHoldFrames;
    private bool trailZonePulseCharging, trailZonePulseReleased;
    private int trailZoneChargeArtifacts;
    private Vector2 trailZonePulseAim;
    private float trailZoneStartedAt, trailZoneObservedSeconds, trailZoneLoadSeconds, trailZoneLastFire, trailZoneFireAt;
    private long trailZoneFirstZoneTick;
    private float trailZoneFirstZoneAt = -1f, trailZoneFirstQueryAt = -1f, trailZoneFirstDespawnAt = -1f;
    private float trailZoneMinimumTargetDistance = -1f;
    // #48 C5 evidence-only scene scan. The original zone component is a pooled SpawnManager VFX, so
    // a client-side absence must also cover inactive scene instances and exclude the prefab asset.
    // Unity 2017.4 has no FindObjectsOfType(includeInactive) overload, hence
    // Resources.FindObjectsOfTypeAll + GameObject.scene.IsValid(). None of these fields changes an
    // existing check, its text or its pass condition.
    private int zoneLive, zonePooled, zoneAssets, zoneRendererCount, zoneMaxLive;
    private int zoneFirstSeenFrame = -1, zoneLastSeenFrame = -1;
    private int sceneZoneScanCount, sceneZoneLoadScans;
    private bool sceneZoneScanAvailable, aControlScanned;
    private string sceneZoneScanFailure;
    private float sceneZoneScanAt = -1f;

    // ---- real runtime discovery ------------------------------------------------
    // Walks the live PickupObjectDatabase and keeps the Guns whose *own* module projectile prefabs
    // carry the original ProjectileSpawnedTrailModifier whose TrailPrefab really carries the original
    // ProjectileTrailDamageZone. Nothing about the answer is restated offline: the ids, the slots,
    // the charge times, the prefab names, the modifier fields, the zone fields and the collider
    // shape are read from the running objects and published verbatim.
    private static bool DiscoverTrailZoneConfig(out TrailZoneConfig config, out string failure)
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
        TrailZoneConfig found = null;
        int withModifier = 0;
        int withZone = 0;
        for (int i = 0; i < objects.Count; i++)
        {
            Gun gun = objects[i] as Gun;
            if (gun == null || gun.PickupObjectId <= 0) continue;
            List<ProjectileModule> modules = TrailZoneModules(gun);
            for (int m = 0; m < modules.Count; m++)
            {
                ProjectileModule module = modules[m];
                if (module == null) continue;
                if (module.projectiles != null)
                    for (int v = 0; v < module.projectiles.Count; v++)
                    {
                        Projectile candidate = module.projectiles[v];
                        ProjectileSpawnedTrailModifier modifier = candidate == null ? null
                            : candidate.GetComponent<ProjectileSpawnedTrailModifier>();
                        if (modifier == null) continue;
                        withModifier++;
                        TrailZoneConfig described = DescribeTrailZoneConfig(gun, modules, m, v, candidate,
                            modifier, false, -1);
                        if (described == null) continue;
                        withZone++;
                        if (found == null) found = described;
                    }
                if (module.chargeProjectiles != null)
                    for (int v = 0; v < module.chargeProjectiles.Count; v++)
                    {
                        ProjectileModule.ChargeProjectile entry = module.chargeProjectiles[v];
                        Projectile candidate = entry == null ? null : entry.Projectile;
                        ProjectileSpawnedTrailModifier modifier = candidate == null ? null
                            : candidate.GetComponent<ProjectileSpawnedTrailModifier>();
                        if (modifier == null) continue;
                        withModifier++;
                        TrailZoneConfig described = DescribeTrailZoneConfig(gun, modules, m, v, candidate,
                            modifier, true, v);
                        if (described == null) continue;
                        withZone++;
                        if (found == null) found = described;
                    }
            }
        }
        if (found == null)
        {
            failure = "no running Gun carries a module projectile whose own prefab has a "
                + "ProjectileSpawnedTrailModifier whose TrailPrefab carries ProjectileTrailDamageZone";
            return false;
        }
        found.gunsWithModifier = withModifier;
        found.gunsWithZone = withZone;
        found.discoverySource = "PickupObjectDatabase.Instance.Objects; " + withModifier
            + " module projectile(s) carry ProjectileSpawnedTrailModifier, " + withZone
            + " of them reach a TrailPrefab that carries ProjectileTrailDamageZone";
        config = found;
        return true;
    }

    // The gun's own module list, in the order the gun itself fires them: the raw volley first (the
    // runtime Volley is what Attack() walks), then the single/default module when it is not already
    // part of that volley.
    private static List<ProjectileModule> TrailZoneModules(Gun gun)
    {
        List<ProjectileModule> modules = new List<ProjectileModule>();
        if (gun.Volley != null && gun.Volley.projectiles != null)
            foreach (ProjectileModule module in gun.Volley.projectiles)
                if (module != null && !modules.Contains(module)) modules.Add(module);
        if (gun.DefaultModule != null && !modules.Contains(gun.DefaultModule)) modules.Add(gun.DefaultModule);
        return modules;
    }

    private static TrailZoneConfig DescribeTrailZoneConfig(Gun gun, List<ProjectileModule> modules,
        int moduleIndex, int variantIndex, Projectile prefab, ProjectileSpawnedTrailModifier modifier,
        bool charged, int chargeIndex)
    {
        if (modifier.TrailPrefab == null) return null;
        ProjectileTrailDamageZone zone = modifier.TrailPrefab.GetComponent<ProjectileTrailDamageZone>();
        if (zone == null) return null;
        ProjectileModule module = moduleIndex < modules.Count ? modules[moduleIndex] : null;
        TrailZoneConfig config = new TrailZoneConfig();
        config.gun = gun;
        config.gunId = gun.PickupObjectId;
        config.gunName = gunNameOf(gun);
        config.moduleIndex = moduleIndex;
        config.variantIndex = variantIndex;
        config.chargedModule = charged;
        config.shootStyle = module == null ? -1 : (int)module.shootStyle;
        config.prefab = prefab;
        config.prefabName = prefab.name;
        config.prefabSpeed = prefab.baseData.speed;
        config.prefabDamage = prefab.baseData.damage;
        config.prefabRange = prefab.baseData.range;
        config.prefabForce = prefab.baseData.force;
        config.collidesWithPlayer = prefab.collidesWithPlayer;
        config.collidesWithEnemies = prefab.collidesWithEnemies;
        config.chargeProjectileCount = module == null || module.chargeProjectiles == null
            ? 0 : module.chargeProjectiles.Count;
        config.longestChargeTime = module == null ? 0f : module.LongestChargeTime;
        config.moduleMaxChargeTime = module == null ? 0f : module.maxChargeTime;
        config.chargeModifierIndex = chargeIndex;
        // The bound on the hold, taken from the module's own charge data: the smallest ChargeTime
        // strictly greater than the modifier-bearing entry's own ChargeTime. The release selects the
        // modifier-bearing entry only while the charge stays below it, and there is no next entry
        // when the modifier-bearing one is the last.
        config.nextChargeTime = -1f;
        if (module != null && module.chargeProjectiles != null)
        {
            StringBuilder times = new StringBuilder();
            StringBuilder types = new StringBuilder();
            float own = chargeIndex >= 0 && chargeIndex < module.chargeProjectiles.Count
                && module.chargeProjectiles[chargeIndex] != null
                ? module.chargeProjectiles[chargeIndex].ChargeTime : 0f;
            config.selectedChargeTime = own;
            for (int c = 0; c < module.chargeProjectiles.Count; c++)
            {
                ProjectileModule.ChargeProjectile entry = module.chargeProjectiles[c];
                if (c > 0) { times.Append(','); types.Append(','); }
                times.Append(entry == null ? "null"
                    : entry.ChargeTime.ToString("R", CultureInfo.InvariantCulture));
                types.Append(entry == null || entry.Projectile == null ? "null" : entry.Projectile.name);
                if (entry == null || c == chargeIndex) continue;
                if (entry.ChargeTime <= own) continue;
                if (config.nextChargeTime < 0f || entry.ChargeTime < config.nextChargeTime)
                    config.nextChargeTime = entry.ChargeTime;
            }
            config.chargeProjectileTimes = times.ToString();
            config.chargeProjectileTypes = types.ToString();
        }
        config.modifier = modifier;
        config.modifierType = modifier.GetType().FullName;
        config.trailPrefabName = modifier.TrailPrefab.name;
        config.spawnPeriod = modifier.SpawnPeriod;
        config.worldSpaceSpawnOffset = modifier.WorldSpaceSpawnOffset;
        config.inFlightSpawnTransform = modifier.InFlightSpawnTransform != null;
        config.spawnAudioEvent = modifier.spawnAudioEvent;
        List<string> trailComponents = new List<string>();
        foreach (Component component in modifier.TrailPrefab.GetComponents<Component>())
            if (component != null) trailComponents.Add(component.GetType().Name);
        config.trailPrefabComponents = trailComponents.Count;
        config.trailComponentList = String.Join(";", trailComponents.ToArray());
        config.zonePrefabName = zone.name;
        config.zoneDelay = zone.delayTime;
        config.zoneAdditional = zone.additionalDestroyTime;
        config.zoneDamage = zone.damageToDeal;
        config.zoneAppliesFire = zone.AppliesFire;
        if (zone.FireEffect != null)
        {
            config.zoneFireIdentifier = zone.FireEffect.effectIdentifier;
            config.zoneFireAffectsEnemies = zone.FireEffect.AffectsEnemies;
            config.zoneFireAffectsPlayers = zone.FireEffect.AffectsPlayers;
            config.zoneFireIgnitesGoops = zone.FireEffect.ignitesGoops;
            config.zoneFireDuration = zone.FireEffect.duration;
            config.zoneFireDps = zone.FireEffect.DamagePerSecondToEnemies;
            config.zoneFireFlames = zone.FireEffect.FlameVfx == null ? 0 : zone.FireEffect.FlameVfx.Count;
        }
        // The zone prefab's own collider shape: the trigger/layer facts the run has to measure
        // rather than assume are read here from the live prefab.
        SpeculativeRigidbody zoneBody = zone.GetComponent<SpeculativeRigidbody>();
        config.zoneColliderCount = zoneBody == null || zoneBody.PixelColliders == null
            ? 0 : zoneBody.PixelColliders.Count;
        config.zoneTriggerColliders = 0;
        config.zoneEnabledColliders = 0;
        config.zoneLayer = -1;
        StringBuilder colliders = new StringBuilder();
        if (zoneBody != null && zoneBody.PixelColliders != null)
            for (int c = 0; c < zoneBody.PixelColliders.Count; c++)
            {
                PixelCollider collider = zoneBody.PixelColliders[c];
                if (collider == null) continue;
                if (collider.IsTrigger) config.zoneTriggerColliders++;
                if (collider.Enabled) config.zoneEnabledColliders++;
                if (config.zoneLayer < 0) config.zoneLayer = (int)collider.CollisionLayer;
                if (c > 0) colliders.Append(';');
                colliders.Append("layer=").Append((int)collider.CollisionLayer)
                    .Append(",trigger=").Append(collider.IsTrigger ? 1 : 0)
                    .Append(",enabled=").Append(collider.Enabled ? 1 : 0)
                    .Append(",w=").Append(collider.Width).Append(",h=").Append(collider.Height);
            }
        config.zoneColliderSummary = colliders.ToString();
        List<string> components = new List<string>();
        foreach (Component component in prefab.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        config.componentList = String.Join(";", components.ToArray());
        return config;
    }

    // `DisplayName` can throw on a prefab whose EncounterTrackable is not ready, so the raw field is
    // preferred and the display name is only a fallback.
    private static string gunNameOf(Gun gun)
    {
        if (gun == null) return null;
        try { if (!String.IsNullOrEmpty(gun.gunName)) return gun.gunName; }
        catch (Exception) { }
        try { return gun.DisplayName; }
        catch (Exception) { return gun.name; }
    }

    // The hittable target comes from the running EnemyDatabase, never an offline GUID. An ordinary,
    // non-companion enemy that carries a real health haver and a real rigidbody (so the zone's own
    // overlap query has a real body with a real EnemyCollider to find) is the only kind accepted; a
    // boss is refused because the original query is about ordinary room actors. The chosen GUID and
    // name are published verbatim.
    private static bool FindTrailZoneTarget(out AIActor prefab, out string guid, out string name, out string failure)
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
            HealthHaver health = candidate.healthHaver;
            if (health != null && health.IsBoss) continue;
            prefab = candidate;
            guid = entry.myGuid;
            name = entry.name;
            return true;
        }
        failure = "no ordinary EnemyDatabase entry has a health haver and a rigidbody";
        return false;
    }

    // ---- wiring ----------------------------------------------------------------
    // Every hook below is read-only and only observes behaviour that the engine itself performs.
    private void InstallTrailZoneDiagnostics(Harmony observation)
    {
        if (!TrailZoneMode) return;
        trailZoneMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        // The real projectiles are created by the engine's own fire path, so the capture hook is the
        // real Projectile pool's own creation entry point.
        observation.Patch(AccessTools.Method(typeof(Projectile), "Start"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "TrailZoneAfterProjectileStart"));
        // The real producer: the modifier's own Update is what decides a spawn. The context slot is
        // set for exactly the duration of that call, so the spawn below cannot be attributed to a
        // different projectile even when several trails are flying at once.
        MethodInfo trailUpdate = AccessTools.Method(typeof(ProjectileSpawnedTrailModifier), "Update");
        if (trailUpdate != null)
        {
            observation.Patch(trailUpdate,
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "TrailZoneBeforeModifierUpdate"));
            observation.Patch(trailUpdate,
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "TrailZoneAfterModifierUpdate"));
        }
        // The real spawn of the real zone prefab through the real pool, which is also what reaches
        // ProjectileTrailDamageZone.OnSpawned through BroadcastMessage.
        observation.Patch(AccessTools.Method(typeof(SpawnManager), "SpawnVFX",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion) }),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "TrailZoneAfterSpawnVfx"));
        // The zone's own single overlap query, and the real damage / real fire effect it can apply.
        observation.Patch(AccessTools.Method(typeof(PhysicsEngine), "GetOverlappingRigidbodies",
                new Type[] { typeof(SpeculativeRigidbody), typeof(int?), typeof(bool) }),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "TrailZoneAfterOverlapQuery"));
        observation.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "TrailZoneAfterApplyDamage"));
        observation.Patch(AccessTools.Method(typeof(GameActor), "ApplyEffect"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "TrailZoneAfterApplyEffect"));
        // The zone's own retirement through the engine's own despawn path.
        observation.Patch(AccessTools.Method(typeof(SpawnManager), "Despawn", new Type[] { typeof(GameObject) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "TrailZoneBeforeDespawn"));
    }

    public static void TrailZoneBeforeModifierUpdate(ProjectileSpawnedTrailModifier __instance)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.trailZoneRunning || __instance == null) return;
        probe.trailZoneSpawnContext = __instance;
    }

    public static void TrailZoneAfterModifierUpdate(ProjectileSpawnedTrailModifier __instance)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.trailZoneRunning || __instance == null) return;
        if (ReferenceEquals(probe.trailZoneSpawnContext, __instance)) probe.trailZoneSpawnContext = null;
    }

    public static void TrailZoneAfterProjectileStart(Projectile __instance)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.trailZoneRunning || __instance == null) return;
        probe.OnTrailZoneProjectile(__instance);
    }

    private void OnTrailZoneProjectile(Projectile projectile)
    {
        ProjectileSpawnedTrailModifier modifier = projectile.GetComponent<ProjectileSpawnedTrailModifier>();
        if (modifier == null) return;
        // A projectile the entry's own fixture created (the target actors) can never carry this.
        foreach (AIActor target in trailZoneTargets)
            if (target != null && projectile.transform.IsChildOf(target.transform)) return;
        trailZoneCreated++;
        if (trailZoneConfig != null && TrailZonePrefabMatches(projectile, trailZoneConfig.prefabName))
            trailZoneCreatedDiscoveredPrefab++;
        else trailZoneCreatedOtherVariant++;
        trailZoneSources.Add(projectile.gameObject);
        if (trailZoneFirstZoneTick == 0L) trailZoneFirstZoneTick = Stopwatch.GetTimestamp();
        Log("TRAILZONE-PROJECTILE created prefab=" + projectile.name + " frame=" + Time.frameCount
            + " particles=" + (modifier.TrailPrefab == null ? "none" : modifier.TrailPrefab.name)
            + " period=" + modifier.SpawnPeriod.ToString("R", CultureInfo.InvariantCulture));
    }

    // Unity names a live instantiation "<prefab>(Clone)" and the projectile pool can append a
    // numeric index; comparing the raw names would report every real clone as "another variant".
    // The shape accepted here is the engine's own matcher's (EtgMultiplayerProjectiles.cs:591-612:
    // exact, "(Clone)", or "(Clone)" plus a numeric suffix with at least one nonzero digit). It does
    // not accept a different prefab: Mega_Buster_Projectile_Super still fails against Mega_Heat.
    private static bool TrailZonePrefabMatches(Projectile projectile, string prefabName)
    {
        if (projectile == null || String.IsNullOrEmpty(prefabName)) return false;
        string live = projectile.name;
        if (String.Equals(live, prefabName, StringComparison.Ordinal)) return true;
        string clone = prefabName + "(Clone)";
        if (String.Equals(live, clone, StringComparison.Ordinal)) return true;
        if (live == null || live.Length < clone.Length + 3 || !live.StartsWith(clone, StringComparison.Ordinal))
            return false;
        bool digits = true, positive = false;
        for (int i = clone.Length; i < live.Length; i++)
        {
            char digit = live[i];
            if (digit < '0' || digit > '9') { digits = false; break; }
            if (digit != '0') positive = true;
        }
        return digits && positive;
    }

    // The real spawn: it happens synchronously inside the modifier's own Update, so the context slot
    // still names the projectile whose trail this is.
    public static void TrailZoneAfterSpawnVfx(GameObject __result)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.trailZoneRunning || __result == null) return;
        probe.OnTrailZoneSpawned(__result);
    }

    private void OnTrailZoneSpawned(GameObject spawned)
    {
        ProjectileTrailDamageZone zone = spawned.GetComponent<ProjectileTrailDamageZone>();
        if (zone == null) return;
        ProjectileSpawnedTrailModifier modifier = trailZoneSpawnContext;
        Projectile source = modifier == null ? null : modifier.GetComponent<Projectile>();
        // A trail modifier other than the discovered one spawned this zone. That is a real
        // observation and is counted as an artifact rather than being folded into the entry's own
        // load, and it is only counted when this fixture really created the projectile whose trail
        // produced it; an ambient projectile in the room is not this run's artifact.
        if (trailZoneConfig != null && modifier != null && !ReferenceEquals(modifier, trailZoneConfig.modifier)
            && source != null && trailZoneSources.Contains(source.gameObject))
            trailZoneChargeArtifacts++;
        int epoch;
        if (!trailZoneEpoch.TryGetValue(spawned, out epoch)) epoch = 0;
        epoch++;
        trailZoneEpoch[spawned] = epoch;
        if (epoch > trailZoneMaxEpoch) trailZoneMaxEpoch = epoch;
        TrailZone record = new TrailZone();
        record.instance = spawned;
        record.zone = zone;
        record.rigidbody = zone.GetComponent<SpeculativeRigidbody>();
        record.epoch = epoch;
        record.ordinal = trailZones.Count;
        record.source = source;
        record.sourcePrefab = source == null ? null : source.name;
        record.spawnFrame = Time.frameCount;
        record.spawnTick = Stopwatch.GetTimestamp();
        record.spawnAt = Time.realtimeSinceStartup;
        record.spawnPosition = spawned.transform.position.XY();
        record.delayTime = zone.delayTime;
        record.additionalDestroyTime = zone.additionalDestroyTime;
        record.damageToDeal = zone.damageToDeal;
        record.appliesFire = zone.AppliesFire;
        trailZones.Add(record);
        trailZoneSpawned++;
        if (record.rigidbody != null) trailZoneByRigidbody[record.rigidbody] = record;
        trailZoneByObject[spawned] = record;
        if (trailZoneFirstZoneAt < 0f)
        {
            trailZoneFirstZoneAt = record.spawnAt;
            trailZoneFirstZoneTick = record.spawnTick;
        }
        RefreshTrailZoneId(record);
        int live = 0;
        foreach (TrailZone item in trailZones)
            if (!item.complete && item.instance != null && item.instance.activeInHierarchy) live++;
        if (live > trailZonePeakAlive) trailZonePeakAlive = live;
        Log("TRAILZONE-ZONE spawn ordinal=" + record.ordinal + " epoch=" + epoch
            + " object=" + spawned.name + " frame=" + record.spawnFrame
            + " position=" + Vec(record.spawnPosition)
            + " source=" + (record.sourcePrefab ?? "unbound") + " worldId=" + record.worldId
            + " delay=" + record.delayTime.ToString("R", CultureInfo.InvariantCulture)
            + " additional=" + record.additionalDestroyTime.ToString("R", CultureInfo.InvariantCulture)
            + " damage=" + record.damageToDeal.ToString("R", CultureInfo.InvariantCulture)
            + " fire=" + record.appliesFire);
    }

    // The zone's own single `GetOverlappingRigidbodies` call. The engine really ran it for this
    // rigidbody; the real result is recorded verbatim and never re-derived.
    public static void TrailZoneAfterOverlapQuery(SpeculativeRigidbody __0, List<SpeculativeRigidbody> __result)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.trailZoneRunning || __0 == null) return;
        probe.OnTrailZoneOverlapQuery(__0, __result);
    }

    private void OnTrailZoneOverlapQuery(SpeculativeRigidbody queried, List<SpeculativeRigidbody> result)
    {
        TrailZone record;
        if (!trailZoneByRigidbody.TryGetValue(queried, out record)) return;
        if (record.complete) return;
        record.queryFrame = Time.frameCount;
        record.queryTick = Stopwatch.GetTimestamp();
        record.queryAt = Time.realtimeSinceStartup;
        record.overlaps = result == null ? 0 : result.Count;
        trailZoneQueryObserved++;
        trailZoneOverlapsTotal += record.overlaps;
        if (trailZoneFirstQueryAt < 0f) trailZoneFirstQueryAt = record.queryAt;
        StringBuilder summary = new StringBuilder();
        if (result != null)
            for (int i = 0; i < result.Count; i++)
            {
                SpeculativeRigidbody body = result[i];
                if (body == null) continue;
                AIActor actor = body.GetComponent<AIActor>();
                if (i > 0) summary.Append(';');
                summary.Append(actor == null ? body.name : "AIActor:" + actor.name);
            }
        record.overlapSummary = summary.ToString();
        // The fixed target's real position at trigger time, and how far it really was from the
        // zone's own collider. This is a measurement, not a threshold: the run reports it.
        for (int i = 0; i < trailZoneTargets.Count; i++)
        {
            AIActor target = trailZoneTargets[i];
            if (target == null || target.specRigidbody == null) continue;
            Vector2 here = target.specRigidbody.UnitCenter;
            float distance = Vector2.Distance(here, queried.UnitCenter);
            if (record.nearestTarget < 0 || distance < record.nearestTargetDistance)
            {
                record.nearestTarget = i;
                record.nearestTargetDistance = distance;
                record.nearestTargetPosition = here;
            }
        }
        if (record.nearestTargetDistance >= 0f
            && (trailZoneMinimumTargetDistance < 0f || record.nearestTargetDistance < trailZoneMinimumTargetDistance))
            trailZoneMinimumTargetDistance = record.nearestTargetDistance;
        Log("TRAILZONE-QUERY ordinal=" + record.ordinal + " frame=" + record.queryFrame
            + " elapsed=" + (record.queryAt - record.spawnAt).ToString("R", CultureInfo.InvariantCulture)
            + " delay=" + record.delayTime.ToString("R", CultureInfo.InvariantCulture)
            + " overlaps=" + record.overlaps + " bodies=" + (record.overlapSummary ?? "none")
            + " nearestTarget=" + record.nearestTarget
            + " nearestDistance=" + record.nearestTargetDistance.ToString("R", CultureInfo.InvariantCulture));
    }

    public static void TrailZoneAfterApplyDamage(HealthHaver __instance, float __0, CoreDamageTypes __3)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.trailZoneRunning || __instance == null) return;
        probe.OnTrailZoneDamage(__instance, __0, (int)__3);
    }

    private void OnTrailZoneDamage(HealthHaver health, float damage, int damageTypes)
    {
        if (health == null) return;
        AIActor actor = health.GetComponent<AIActor>();
        if (actor == null) return;
        bool tracked = false;
        for (int i = 0; i < trailZoneTargets.Count; i++)
            if (ReferenceEquals(trailZoneTargets[i], actor)) { tracked = true; break; }
        if (!tracked) return;
        trailZoneDamageEvents++;
        trailZoneDamageTotal += damage;
        // The zone whose own query is the most recent one is the zone whose coroutine is running
        // right now: the query, the damage loop and the effect are all in that same coroutine, so
        // the causal link is the engine's own, not a heuristic.
        TrailZone active = MostRecentTrailZoneQuery();
        if (active != null)
        {
            active.damageEvents++;
            active.damageTotal += damage;
            active.damageTypes |= 1 << damageTypes;
        }
        Log("TRAILZONE-DAMAGE actor=" + actor.name + " damage="
            + damage.ToString("R", CultureInfo.InvariantCulture) + " types=" + damageTypes);
    }

    private TrailZone MostRecentTrailZoneQuery()
    {
        TrailZone newest = null;
        foreach (TrailZone record in trailZones)
        {
            if (record.queryFrame < 0 || record.complete) continue;
            if (newest == null || record.queryTick > newest.queryTick) newest = record;
        }
        return newest;
    }

    public static void TrailZoneAfterApplyEffect(GameActor __instance, GameActorEffect __0)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.trailZoneRunning || __instance == null || __0 == null) return;
        probe.OnTrailZoneEffect(__instance, __0);
    }

    private void OnTrailZoneEffect(GameActor actor, GameActorEffect effect)
    {
        AIActor aiActor = actor as AIActor;
        if (aiActor == null) return;
        bool tracked = false;
        for (int i = 0; i < trailZoneTargets.Count; i++)
            if (ReferenceEquals(trailZoneTargets[i], aiActor)) { tracked = true; break; }
        if (!tracked) return;
        trailZoneFireEffects++;
        TrailZone active = MostRecentTrailZoneQuery();
        if (active != null) active.fireApplied = true;
        Log("TRAILZONE-EFFECT actor=" + aiActor.name + " identifier=" + effect.effectIdentifier
            + " duration=" + effect.duration.ToString("R", CultureInfo.InvariantCulture));
    }

    public static void TrailZoneBeforeDespawn(GameObject __0)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.trailZoneRunning || __0 == null) return;
        probe.OnTrailZoneDespawn(__0);
    }

    private void OnTrailZoneDespawn(GameObject retiring)
    {
        TrailZone record;
        if (!trailZoneByObject.TryGetValue(retiring, out record)) return;
        int epoch;
        if (trailZoneEpoch.TryGetValue(retiring, out epoch) && epoch != record.epoch) return;
        if (record.despawnFrame >= 0) return;
        record.despawnFrame = Time.frameCount;
        record.despawnTick = Stopwatch.GetTimestamp();
        record.despawnAt = Time.realtimeSinceStartup;
        record.complete = true;
        trailZoneDespawned++;
        if (trailZoneFirstDespawnAt < 0f) trailZoneFirstDespawnAt = record.despawnAt;
        Log("TRAILZONE-DESPAWN ordinal=" + record.ordinal + " frame=" + record.despawnFrame
            + " afterQuery=" + (record.queryAt <= 0f ? "never"
                : (record.despawnAt - record.queryAt).ToString("R", CultureInfo.InvariantCulture))
            + " additional=" + record.additionalDestroyTime.ToString("R", CultureInfo.InvariantCulture));
    }

    // The zone's source is the player's own bullet, and a player's bullet only ever lives on the
    // product's player-shot channel: the authority keeps it in `localPlayerShots` (the map behind
    // 0x77) and the client receives the same id in `teammateShots`. The enemy/world map can never
    // carry it -- CaptureEnemyProjectile refuses every projectile `localPlayerShots` already claimed
    // (EtgMultiplayerProjectiles.cs:555) and requires an AIActor owner (:556-558) -- so the previous
    // hostProjectileIds/remoteProjectileIds read always left worldId at 0.
    private uint TrailZonePlayerShotId(Projectile source)
    {
        if (source == null) return 0u;
        IDictionary shots = Field<IDictionary>("localPlayerShots");
        if (shots == null) return 0u;
        foreach (DictionaryEntry entry in shots)
        {
            if (!ReferenceEquals(entry.Key, source)) continue;
            object local = entry.Value;
            if (local == null) return 0u;
            object frame;
            try { frame = Member<object>(local, "frame"); }
            catch (Exception) { return 0u; }
            if (frame == null) return 0u;
            try { return Convert.ToUInt32(Member<object>(frame, "id"), CultureInfo.InvariantCulture); }
            catch (Exception) { return 0u; }
        }
        return 0u;
    }

    private void RefreshTrailZoneId(TrailZone record)
    {
        if (record.worldId != 0 || record.source == null) return;
        uint id = TrailZonePlayerShotId(record.source);
        if (id == 0) return;
        record.worldId = id;
        record.identityChannel = "localPlayerShots";
    }

    // ---- observation -----------------------------------------------------------
    private void ObserveTrailZoneFrame()
    {
        if (!trailZoneRunning) return;
        // The zones this run's own source projectiles really produced, counted by live object rather
        // than by records, so the peak describes the world and not the bookkeeping.
        int liveZones = 0;
        foreach (TrailZone item in trailZones)
            if (!item.complete && item.instance != null && item.instance.activeInHierarchy) liveZones++;
        if (liveZones > trailZonePeakAlive) trailZonePeakAlive = liveZones;
        // The load count is the product's own real player-shot channel, the only place a player's
        // bullet lives: `localPlayerShots` (this machine's own bullets) on the authority and
        // `teammateShots` (the peer's replicated ones) on the client. The enemy/world maps are the
        // enemy projectile channels and are not read for this load at all.
        IDictionary sourceShots = Field<IDictionary>(role == "A" ? "localPlayerShots" : "teammateShots");
        if (sourceShots != null && sourceShots.Count > trailZoneSourcePeak)
            trailZoneSourcePeak = sourceShots.Count;
        if (role == "A")
        {
            int unbound = 0;
            foreach (TrailZone record in trailZones)
            {
                RefreshTrailZoneId(record);
                if (record.source != null && !record.complete && record.source.gameObject.activeInHierarchy
                    && record.worldId == 0) unbound++;
                // The authority publishes the same quantity the client does: the real shared id of a
                // source projectile that really produced a zone. It is the id this peer bound from
                // `localPlayerShots`, so it is available in Performance too, where no per-zone row
                // is written.
                if (record.worldId != 0) trailZoneSeenIds.Add(record.worldId);
            }
            trailZoneUnbound = unbound;
            if (!aControlScanned && trailZoneSpawned > 0)
            {
                aControlScanned = true;
                ScanTrailZoneSceneOnce();
            }
        }
        else
        {
            // The client's copy of a teammate shot is the product's own `teammateShots` record: the
            // key carries the shared id in its low word (PlayerShotKey, EtgMultiplayerPlayerShots.cs:
            // 187-190) and `visual` is the sprite the client really renders. A sighting is latched
            // only once that sprite exists, so `visible` describes a resource that was really there.
            if (sourceShots != null)
            {
                foreach (DictionaryEntry entry in sourceShots)
                {
                    uint id;
                    if (!TrailZoneTeammateShotId(entry.Key, out id) || id == 0) continue;
                    object shot = entry.Value;
                    if (shot == null) continue;
                    tk2dBaseSprite sprite;
                    try { sprite = Member<tk2dBaseSprite>(shot, "visual"); }
                    catch (Exception) { continue; }
                    if (sprite == null) continue;
                    RecordTrailZoneSighting(id, null, sprite);
                }
            }
            int unbound = 0;
            foreach (TrailZone record in trailZones) if (record.worldId == 0) unbound++;
            trailZoneUnbound = unbound;
        }
        if (role != "A" && trailZoneMotion && trailZoneRunning
            && sceneZoneLoadScans < 20
            && (sceneZoneScanAt < 0f || Time.realtimeSinceStartup - sceneZoneScanAt >= 1f))
        {
            sceneZoneLoadScans++;
            ScanTrailZoneSceneOnce();
        }
    }

    // The product's own (slot,id) key: PlayerShotKey packs the shooter's slot into the high word and
    // the shot id into the low word (EtgMultiplayerPlayerShots.cs:187-190).
    private static bool TrailZoneTeammateShotId(object key, out uint id)
    {
        id = 0;
        if (key == null) return false;
        try
        {
            ulong value = Convert.ToUInt64(key, CultureInfo.InvariantCulture);
            id = (uint)(value & 0xFFFFFFFFUL);
            return true;
        }
        catch (Exception) { return false; }
    }

    private void RecordTrailZoneSighting(uint id, Projectile projectile, tk2dBaseSprite sprite)
    {
        if (id == 0) return;
        trailZoneSeenIds.Add(id);
        if (trailZoneFirstSeen.ContainsKey(id)) return;
        long now = Stopwatch.GetTimestamp();
        trailZoneFirstSeen.Add(id, now);
        TrailZoneSightingAdd(id, projectile, sprite, "source");
    }

    private void TrailZoneSightingAdd(uint id, Projectile projectile, tk2dBaseSprite sprite, string kind)
    {
        // Both ends describe the same resource: the authority's own bullet object, or the sprite the
        // client really renders for the replicated shot. "Visible" is this peer's live renderer
        // state, never an assumption that the other end drew something.
        tk2dBaseSprite shown = sprite != null ? sprite : projectile == null ? null : projectile.sprite;
        bool visible = projectile != null
            ? projectile.gameObject.activeInHierarchy && shown != null && shown.renderer != null
                && shown.renderer.enabled
            : shown != null && shown.renderer != null && shown.renderer.enabled
                && shown.gameObject.activeInHierarchy;
        trailZoneSightings.Add(TrailZoneObject("kind", kind, "worldId", id, "firstSeenAt",
            trailZoneFirstSeen.ContainsKey(id) ? trailZoneFirstSeen[id] : 0L,
            "firstSeenFrame", Time.frameCount,
            "prefab", projectile == null ? null : projectile.name,
            "sprite", shown == null ? null : shown.name,
            "hasTrailModifier", projectile != null
                && projectile.GetComponent<ProjectileSpawnedTrailModifier>() != null,
            "visible", visible,
            "position", shown == null ? null : shown.transform.position.XY().ToString()));
    }

    // The native lane selector: reuse the shared instance clearance scan so the lane is a real
    // measured clearance. No obstacle is moved and no collision is changed.
    private bool SelectTrailZoneLane(RoomHandler room)
    {
        float required = Mathf.Max(TrailZoneMinimumLane, trailZoneRequiredClearance);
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
                        int candidate = trailZoneLaneCandidates++;
                        float radians = diagonal + angle * 5f * Mathf.Deg2Rad;
                        Vector2 axis = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
                        if (InstanceBoundsClearance(room, origin, axis) < required
                            || InstanceBoundsClearance(room, origin, -axis) < required
                            || InstanceCellBlocked(origin)) continue;
                        trailZoneLaneScans++;
                        float positive = InstanceClearance(room, origin, axis, false);
                        float negative = InstanceClearance(room, origin, -axis, false);
                        float minimum = Mathf.Min(positive, negative);
                        if (minimum > best)
                        {
                            best = minimum;
                            trailZoneFirePoint = origin;
                            trailZoneAxis = axis;
                            trailZonePositiveClearance = positive;
                            trailZoneNegativeClearance = negative;
                            trailZoneLaneCandidate = candidate;
                        }
                        if (positive >= required && negative >= required) return true;
                    }
                }
            }
        }
        return best >= required;
    }

    private void TrailZoneCheck(bool passed, string name)
    {
        trailZoneChecks.Add(TrailZoneObject("name", name, "passed", passed));
        Log("TRAILZONE-CHECK " + passed + " " + name);
    }

    // ---- driver ----------------------------------------------------------------
    private IEnumerator TrailZoneDelayedHitChecks()
    {
        trailZonePlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        InstanceFatal(trailZonePlayer != null && trailZonePlayer.healthHaver != null
            && trailZonePlayer.CurrentRoom != null, "NOT_OBSERVED",
            "trail zone delayed hit has a native current room");
        RoomHandler room = trailZonePlayer.CurrentRoom;
        float oldMaximum = trailZonePlayer.healthHaver.GetMaxHealth();
        float oldHealth = trailZonePlayer.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        try
        {
            projectileInstanceIssue = 48;
            int requested = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            string arenaProblem = null;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out arenaProblem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            InstanceFatal(instanceArenaIdentityOk, "FAIL_ARENA",
                "trail zone delayed hit runs in the generated fixture arena: " + (arenaProblem ?? "identity verified"));
            instanceArenaProblem = arenaProblem;
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            instanceArenaValidated = instanceArenaIdentityOk;
            InstanceFatal(!trailZonePlayer.healthHaver.PreventAllDamage, "NOT_OBSERVED",
                "trail zone delayed hit keeps normal damage authority");
            // The real runtime discovery: never an offline GUID binding and never a name guess.
            string discoveryFailure;
            bool discovered = false;
            try { discovered = DiscoverTrailZoneConfig(out trailZoneConfig, out discoveryFailure); }
            catch (Exception discoveryError) { discoveryFailure = discoveryError.ToString(); }
            InstanceFatal(discovered, "NOT_OBSERVED",
                "the running database yields the original ProjectileTrailDamageZone producer: "
                + (discoveryFailure ?? "missing"));
            if (discovered)
                Log("TRAILZONE-CONFIG gunId=" + trailZoneConfig.gunId + " gun=" + trailZoneConfig.gunName
                    + " module=" + trailZoneConfig.moduleIndex + " variant=" + trailZoneConfig.variantIndex
                    + " charged=" + trailZoneConfig.chargedModule + " shootStyle=" + trailZoneConfig.shootStyle
                    + " prefab=" + trailZoneConfig.prefabName
                    + " speed=" + trailZoneConfig.prefabSpeed.ToString("R", CultureInfo.InvariantCulture)
                    + " damage=" + trailZoneConfig.prefabDamage.ToString("R", CultureInfo.InvariantCulture)
                    + " range=" + trailZoneConfig.prefabRange.ToString("R", CultureInfo.InvariantCulture)
                    + " force=" + trailZoneConfig.prefabForce.ToString("R", CultureInfo.InvariantCulture)
                    + " player=" + trailZoneConfig.collidesWithPlayer + " enemies=" + trailZoneConfig.collidesWithEnemies
                    + " components=" + trailZoneConfig.componentList
                    + " chargeProjectiles=" + trailZoneConfig.chargeProjectileCount
                    + " selectedChargeTime=" + trailZoneConfig.selectedChargeTime.ToString("R", CultureInfo.InvariantCulture)
                    + " nextChargeTime=" + trailZoneConfig.nextChargeTime.ToString("R", CultureInfo.InvariantCulture)
                    + " longestChargeTime=" + trailZoneConfig.longestChargeTime.ToString("R", CultureInfo.InvariantCulture)
                    + " maxChargeTime=" + trailZoneConfig.moduleMaxChargeTime.ToString("R", CultureInfo.InvariantCulture)
                    + " chargeTimes=" + trailZoneConfig.chargeProjectileTimes
                    + " chargeTypes=" + trailZoneConfig.chargeProjectileTypes
                    + " modifier=" + trailZoneConfig.modifierType
                    + " trailPrefab=" + trailZoneConfig.trailPrefabName
                    + " spawnPeriod=" + trailZoneConfig.spawnPeriod.ToString("R", CultureInfo.InvariantCulture)
                    + " spawnOffset=" + Vec(new Vector2(trailZoneConfig.worldSpaceSpawnOffset.x,
                        trailZoneConfig.worldSpaceSpawnOffset.y))
                    + " inFlight=" + trailZoneConfig.inFlightSpawnTransform
                    + " audio=" + trailZoneConfig.spawnAudioEvent
                    + " trailComponents=" + trailZoneConfig.trailComponentList
                    + " zonePrefab=" + trailZoneConfig.zonePrefabName
                    + " zoneDelay=" + trailZoneConfig.zoneDelay.ToString("R", CultureInfo.InvariantCulture)
                    + " zoneAdditional=" + trailZoneConfig.zoneAdditional.ToString("R", CultureInfo.InvariantCulture)
                    + " zoneDamage=" + trailZoneConfig.zoneDamage.ToString("R", CultureInfo.InvariantCulture)
                    + " zoneFire=" + trailZoneConfig.zoneAppliesFire
                    + " zoneFireId=" + trailZoneConfig.zoneFireIdentifier
                    + " zoneFireEnemies=" + trailZoneConfig.zoneFireAffectsEnemies
                    + " zoneFirePlayers=" + trailZoneConfig.zoneFireAffectsPlayers
                    + " zoneFireDuration=" + trailZoneConfig.zoneFireDuration.ToString("R", CultureInfo.InvariantCulture)
                    + " zoneFireDps=" + trailZoneConfig.zoneFireDps.ToString("R", CultureInfo.InvariantCulture)
                    + " zoneFireFlames=" + trailZoneConfig.zoneFireFlames
                    + " zoneColliders=" + trailZoneConfig.zoneColliderSummary
                    + " source=" + trailZoneConfig.discoverySource);
            // The real enemy prefab for the two fixed targets: chosen from the running
            // EnemyDatabase, never an offline GUID.
            string targetFailure;
            bool targets = FindTrailZoneTarget(out trailZoneTargetPrefab, out trailZoneTargetGuid,
                out trailZoneTargetName, out targetFailure);
            InstanceFatal(targets, "NOT_OBSERVED",
                "the running database yields a hittable target enemy: " + (targetFailure ?? "missing"));
            InstanceFatal(trailZoneConfig != null && trailZoneConfig.spawnPeriod > 0f, "NOT_OBSERVED",
                "the discovered trail modifier has a real positive SpawnPeriod");
            // The zone line is the projectile's own UnitCenter plus the modifier's own offset; the
            // fixture places its targets on that line so the delay is measured against a fixed
            // target that is geometrically inside the zone's own collider band.
            trailZoneZoneOffsetY = trailZoneConfig == null ? 0f : trailZoneConfig.worldSpaceSpawnOffset.y;
            trailZoneRequiredClearance = Mathf.Max(TrailZoneMinimumLane, 6f) + TrailZoneSafetyMargin;
            bool lane = SelectTrailZoneLane(room);
            InstanceFatal(lane && trailZonePositiveClearance >= TrailZoneMinimumLane, "FAIL_ARENA",
                "trail zone delayed hit lane search has sufficient flight clearance positive="
                + trailZonePositiveClearance.ToString("F3", CultureInfo.InvariantCulture) + " required="
                + trailZoneRequiredClearance.ToString("F3", CultureInfo.InvariantCulture));
            // The row cap is derived from the load this request really is, so the "no dropped rows"
            // check below is arithmetically satisfiable and is not a decoration.
            float flightSeconds = trailZoneConfig.prefabSpeed <= 0f ? 0f
                : trailZonePositiveClearance / trailZoneConfig.prefabSpeed;
            int zonesPerShot = trailZoneConfig.spawnPeriod <= 0f ? 1
                : Mathf.CeilToInt(flightSeconds / trailZoneConfig.spawnPeriod) + 2;
            trailZoneRowCap = Mathf.Max(256, (requested + 1) * (zonesPerShot + 2) * 2);
            Log("TRAILZONE arena room=" + room.GetRoomName()
                + " origin=" + Vec(trailZoneFirePoint) + " lane=" + trailZoneLaneCandidate
                + " candidates=" + trailZoneLaneCandidates + " scans=" + trailZoneLaneScans
                + " axis=" + Vec(trailZoneAxis)
                + " positive=" + trailZonePositiveClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " negative=" + trailZoneNegativeClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " required=" + trailZoneRequiredClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " zoneOffsetY=" + trailZoneZoneOffsetY.ToString("R", CultureInfo.InvariantCulture)
                + " zonesPerShot=" + zonesPerShot + " rowCap=" + trailZoneRowCap
                + " gun=" + trailZoneConfig.gunId + " target=" + trailZoneTargetGuid);
            if (role == "A")
            {
                // Two real targets with normal damage/collision, placed on the zone line and held
                // still; only their health is raised so a run is not cut short.
                Vector2 perpendicular = new Vector2(-trailZoneAxis.y, trailZoneAxis.x);
                for (int i = 0; i < 2; i++)
                {
                    float along = trailZonePositiveClearance * (i == 0 ? 0.45f : 0.7f);
                    Vector2 where = trailZoneFirePoint + trailZoneAxis * along
                        + new Vector2(0f, trailZoneZoneOffsetY);
                    AIActor target = AIActor.Spawn(trailZoneTargetPrefab, where, room, false,
                        AIActor.AwakenAnimationType.Default, false);
                    if (target == null)
                    {
                        InstanceFatal(false, "NOT_OBSERVED", "trail zone target " + i + " spawned");
                        continue;
                    }
                    if (target.behaviorSpeculator != null) target.behaviorSpeculator.enabled = false;
                    if (target.aiShooter != null) target.aiShooter.enabled = false;
                    target.State = AIActor.ActorState.Normal;
                    target.IsGone = false;
                    if (target.healthHaver != null)
                    {
                        target.healthHaver.SetHealthMaximum(100000f);
                        target.healthHaver.ForceSetCurrentHealth(100000f);
                    }
                    trailZoneTargets.Add(target);
                    trailZoneTargetSpawnPosition[target] = target.specRigidbody == null ? where
                        : target.specRigidbody.UnitCenter;
                    Log("TRAILZONE target " + i + " actor=" + target.name + " guid=" + target.EnemyGuid
                        + " health=" + (target.healthHaver == null ? 0f : target.healthHaver.GetCurrentHealth())
                        + " position=" + Vec(where) + " perpendicular=" + Vec(perpendicular));
                }
                InstanceFatal(trailZoneTargets.Count == 2, "NOT_OBSERVED",
                    "two real hittable targets are present targets=" + trailZoneTargets.Count);
                trailZonePreviousGun = trailZonePlayer.CurrentGun;
                trailZoneEquipped = trailZonePlayer.inventory.AddGunToInventory(trailZoneConfig.gun, true);
                InstanceFatal(trailZoneEquipped != null, "NOT_OBSERVED",
                    "the discovered original gun entered the inventory");
                if (trailZoneEquipped != null)
                {
                    trailZoneEquipped.CurrentAmmo = trailZoneEquipped.AdjustedMaxAmmo;
                    if (trailZonePlayer.CurrentGun != trailZoneEquipped)
                    {
                        int slot = trailZonePlayer.inventory.AllGuns.IndexOf(trailZoneEquipped);
                        if (slot >= 0) trailZonePlayer.ChangeToGunSlot(slot);
                        trailZoneEquipPath = "inventory.AddGunToInventory(discovered, makeActive:true) + ChangeToGunSlot(" + slot + ")";
                    }
                    else trailZoneEquipPath = "inventory.AddGunToInventory(discovered, makeActive:true)";
                    TrailZoneConfig described = trailZoneConfig;
                    if (described != null) described.equipPath = trailZoneEquipPath;
                    Log("TRAILZONE equip gun=" + trailZoneEquipped.PickupObjectId + " ammo="
                        + trailZoneEquipped.CurrentAmmo + " path=" + trailZoneEquipPath);
                }
                InstanceFatal(trailZonePlayer.CurrentGun == trailZoneEquipped, "NOT_OBSERVED",
                    "the discovered original gun really became the current gun");
                adjusted = true;
                RequestFixtureHealth();
            }
            yield return Barrier("trail-zone-ready");
            BeginProjectileCasePhase(1);
            yield return new WaitForSeconds(2f);
            yield return Barrier("trail-zone-idle");
            BeginProjectileCasePhase(2);
            trailZoneChargeHoldFrames = TrailZoneHoldFrames();
            trailZoneRunning = true;
            ScanTrailZoneSceneOnce();
            trailZoneStartedAt = Time.realtimeSinceStartup;
            Log("TRAILZONE begin requested=" + requested + " seconds=" + seconds + " measurement="
                + (trailZoneMotion ? "Motion" : "Performance") + " holdFrames=" + trailZoneChargeHoldFrames
                + " rowCap=" + trailZoneRowCap);
            if (role == "A")
                trailZonePlayer.WarpToPoint(trailZoneFirePoint - trailZoneAxis * 2f, false, true);
            yield return Barrier("trail-zone-observers-ready");
            float fired = 0f;
            float interval = requested <= 0 ? 1f : Mathf.Max(0.35f, (float)seconds / (requested + 1f));
            while (Time.realtimeSinceStartup - trailZoneStartedAt < seconds)
            {
                if (role == "A" && trailZoneDispatched < requested && Time.realtimeSinceStartup >= trailZoneFireAt)
                {
                    // One pulse at a time: the release of the previous pulse must have been consumed
                    // before the next press begins, so no two charge stages ever overlap.
                    if (trailZonePulseStage == 0)
                    {
                        DispatchTrailZoneShot(room, fired);
                        fired += 1f;
                        trailZoneFireAt = Time.realtimeSinceStartup + interval;
                        trailZoneDispatched++;
                    }
                }
                AdvanceTrailZonePulse();
                trailZoneObservedSeconds = Time.realtimeSinceStartup - trailZoneStartedAt;
                yield return null;
            }
            // The zones must really retire: wait a bounded grace for the world to retire this
            // entry's own objects, and report an honest non-drain instead of a silent pass.
            float drainUntil = Time.realtimeSinceStartup + Mathf.Max(10f,
                (trailZoneConfig == null ? 0.5f : trailZoneConfig.zoneDelay + trailZoneConfig.zoneAdditional) * 4f);
            while (Time.realtimeSinceStartup < drainUntil && TrailZoneSourceAlive()) yield return null;
            trailZoneLoadCompleteObserved = !TrailZoneSourceAlive();
            if (!trailZoneLoadCompleteObserved)
                trailZoneLoadFailure = "the bounded drain grace expired with this entry's own zones still alive";
            trailZoneLoadSeconds = Time.realtimeSinceStartup - trailZoneStartedAt;
            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(3f);
            ObserveTrailZoneFrame();
            ValidateTrailZone();
            WriteTrailZoneEvidence();
            yield return Barrier("trail-zone-evidence");
            Check(trailZonePassed, "original ProjectileTrailDamageZone delayed overlap observations recorded");
            yield return Barrier("trail-zone-complete");
        }
        finally
        {
            trailZoneRunning = false;
            EndTrailZonePulse();
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (trailZonePlayer != null)
            {
                trailZonePlayer.forceFire = trailZonePlayer.forceFireDown = trailZonePlayer.forceFireUp = false;
                trailZonePlayer.forceAimPoint = null;
                trailZonePlayer.usingForcedInput = false;
                trailZonePlayer.forcedInput = Vector2.zero;
            }
            if (trailZoneEquipped != null && trailZonePlayer != null)
            {
                if (trailZonePreviousGun != null && trailZonePlayer.inventory.AllGuns.Contains(trailZonePreviousGun))
                    trailZonePlayer.ChangeToGunSlot(trailZonePlayer.inventory.AllGuns.IndexOf(trailZonePreviousGun), false);
                trailZonePlayer.inventory.RemoveGunFromInventory(trailZoneEquipped);
                UnityEngine.Object.Destroy(trailZoneEquipped.gameObject);
                Log("TRAILZONE unequip gun=" + trailZoneEquipped.PickupObjectId);
            }
            foreach (GameObject obj in trailZoneSources) if (obj != null) UnityEngine.Object.Destroy(obj);
            foreach (AIActor target in trailZoneTargets) if (target != null) UnityEngine.Object.Destroy(target.gameObject);
            if (adjusted && trailZonePlayer != null && trailZonePlayer.healthHaver != null
                && trailZonePlayer.healthHaver.IsAlive)
            {
                trailZonePlayer.healthHaver.SetHealthMaximum(oldMaximum);
                trailZonePlayer.healthHaver.ForceSetCurrentHealth(Mathf.Min(oldHealth,
                    trailZonePlayer.healthHaver.GetCurrentHealth()));
            }
        }
    }

    // How many of this run's own trail zones are really still alive in the world right now.
    private int TrailZoneLiveZones()
    {
        int live = 0;
        foreach (TrailZone item in trailZones)
            if (!item.complete && item.instance != null && item.instance.activeInHierarchy) live++;
        return live;
    }

    // The shared world ID of the most recently created source projectile, read from the product's
    // own player-shot channel: the bullet was created by the engine's own fire path inside this very
    // frame, so `localPlayerShots` names it exactly. Published with the load row only.
    private uint TrailZoneSourceWorldId()
    {
        if (trailZoneSources.Count == 0) return 0u;
        GameObject newest = trailZoneSources[trailZoneSources.Count - 1];
        if (newest == null) return 0u;
        return TrailZonePlayerShotId(newest.GetComponent<Projectile>());
    }

    // The real fire drive: the player's own native input path (`forceAimPoint` + `forceFire*`), aimed
    // down the fixed lane so the discovered gun's own module really creates the original projectile
    // through the engine's own code. Nothing about the projectile, the trail or the zone is authored.
    //
    // It is a stage machine spread across frames, not a single-frame pulse, for two reasons a real
    // run showed directly on the sibling entry:
    //   * PlayerController reads forceFire / forceFireDown / forceFireUp exactly once per Update
    //     (decompiled/PlayerController.cs:8434/8456/8481/8491). A pulse set and cleared inside one
    //     synchronous call is never seen at all.
    //   * A charged module creates nothing on the press: `HandleSpecificInitialGunShoot` zeroes
    //     chargeTime (decompiled/Gun.cs:3962-3976) and returns; the charge accumulates while the
    //     trigger is held (`HandleSpecificContinueGunShoot`, Gun.cs:4120-4183); and the projectile is
    //     created only by the release (`HandleSpecificEndGunShoot`, Gun.cs:4281-4360) through
    //     GetChargeProjectile(chargeTime), which returns null until chargeTime reaches a charge
    //     entry's own ChargeTime.
    //
    // The hold length is not a guessed constant: it is bounded by the discovered module's own charge
    // data so the release still selects the charge variant whose prefab carries the trail modifier.
    private void DispatchTrailZoneShot(RoomHandler room, float ordinal)
    {
        if (trailZonePlayer == null || trailZoneEquipped == null) return;
        Vector2 origin = trailZonePlayer.CenterPosition;
        Vector2 aim = origin + trailZoneAxis * 10f + new Vector2(0f, trailZoneZoneOffsetY);
        trailZonePulseAim = aim;
        trailZonePulseStage = 1;
        trailZonePulseFrames = 0;
        trailZonePulsePressFrame = Time.frameCount;
        trailZonePulseReleaseFrame = 0;
        trailZonePulseHeldFrames = 0;
        trailZonePulseCharging = false;
        trailZonePulseReleased = false;
        ApplyTrailZoneInputStage();
        trailZoneLastFire = Time.realtimeSinceStartup;
        trailZoneLoads.Add(TrailZoneObject("ordinal", (int)ordinal, "at", trailZoneLastFire,
            "aimX", aim.x, "aimY", aim.y,
            "aliveZones", TrailZoneLiveZones(), "worldId", TrailZoneSourceWorldId(),
            "pressFrame", trailZonePulsePressFrame, "holdFrames", trailZoneChargeHoldFrames));
        Log("TRAILZONE fire ordinal=" + (int)ordinal + " aim=" + Vec(aim)
            + " holdFrames=" + trailZoneChargeHoldFrames + " lane=" + trailZoneLaneCandidate);
    }

    // One frame of the drive. Called once per loop iteration, so each stage occupies at least one
    // whole frame: the coroutine resumes after that frame's Update, so the value written here is the
    // one the next frame's Update reads.
    private void AdvanceTrailZonePulse()
    {
        if (trailZonePulseStage == 0 || trailZonePlayer == null) return;
        trailZonePulseFrames++;
        if (trailZonePulseStage == 1 && trailZonePulseFrames >= 2)
            trailZonePulseStage = 2;   // the press was consumed; start the real charge hold
        if (trailZonePulseStage == 2)
        {
            // The engine's own Gun.IsCharging is the authority on whether the weapon is really
            // charging: it is true only while the gun is firing and its module is a charged one.
            if (TrailZoneGunCharging()) trailZonePulseCharging = true;
            trailZonePulseHeldFrames = trailZonePulseFrames - 1;
            int holdFrames = trailZoneChargeHoldFrames;
            if (trailZoneConfig != null && !trailZoneConfig.chargedModule) holdFrames = 2;
            if (trailZonePulseFrames >= holdFrames
                || (trailZoneConfig != null && trailZoneConfig.chargedModule
                    && trailZonePulseFrames >= 3 && !TrailZoneGunCharging()))
                trailZonePulseStage = 3;
        }
        if (trailZonePulseStage == 3)
        {
            // The release frame is the first frame the release flag is really visible to the
            // engine, and it is held for the whole of the next frame too, because the engine only
            // reads forceFireUp once per Update and only clears its own firing latch from a later
            // frame than the release (decompiled/PlayerController.cs:8481). Ending the pulse here,
            // after two real frames of release, is what lets the next press reach a gun that is no
            // longer firing. The stage-3 transition and the release frame are therefore the same
            // frame, which is exactly what the published press/release pair has to say.
            if (!trailZonePulseReleased)
            {
                trailZonePulseReleased = true;
                trailZonePulseReleaseFrame = Time.frameCount;
                trailZonePulseHeldFrames = trailZonePulseFrames;
            }
            else if (trailZonePulseFrames >= 2)
            {
                EndTrailZonePulse();
                return;
            }
        }
        ApplyTrailZoneInputStage();
    }

    // The aim, the press, the hold and the release, each expressed only as the player's own forced
    // input fields. Nothing here calls the weapon's fire methods and nothing spawns a projectile.
    private void ApplyTrailZoneInputStage()
    {
        if (trailZonePlayer == null) return;
        trailZonePlayer.forceAimPoint = trailZonePulseAim;
        trailZonePlayer.forceFire = trailZonePulseStage == 2;
        trailZonePlayer.forceFireDown = trailZonePulseStage == 1;
        trailZonePlayer.forceFireUp = trailZonePulseStage == 3;
    }

    private void EndTrailZonePulse()
    {
        trailZonePulseStage = 0;
        trailZonePulseFrames = 0;
        if (trailZonePlayer != null)
        {
            trailZonePlayer.forceFire = false;
            trailZonePlayer.forceFireDown = false;
            trailZonePlayer.forceFireUp = false;
        }
    }

    // Whether the engine itself considers the equipped weapon to be charging right now. Read from
    // the live gun, never from the shoot style, so a run where the press never reached the weapon
    // reports "never charging" instead of assuming it did.
    private bool TrailZoneGunCharging()
    {
        try { return trailZoneEquipped != null && trailZoneEquipped.IsCharging; }
        catch (Exception) { return false; }
    }

    // The hold length, derived from the module's own charge data and nothing else:
    //   * a non-charged module needs only a real press frame and a real release frame;
    //   * a charged module needs the press consumed, then a hold long enough for the release to
    //     actually create a projectile, but strictly *below* the next charge entry's own ChargeTime
    //     so `GetChargeProjectile` still selects the entry whose prefab carries the trail modifier
    //     (decompiled/ProjectileModule.cs:434 selects the largest ChargeTime <= chargeTime).
    private int TrailZoneHoldFrames()
    {
        int margin = 6;
        if (trailZoneConfig == null) return margin;
        if (!trailZoneConfig.chargedModule) return 2;
        int lower = 3;
        int upper = 120;
        if (trailZoneConfig.nextChargeTime > 0f)
        {
            float step = Mathf.Max(Time.fixedDeltaTime, 1f / 240f);
            int bound = Mathf.CeilToInt(trailZoneConfig.nextChargeTime / step) - 1;
            upper = Mathf.Clamp(bound, lower + 1, upper);
        }
        else if (trailZoneConfig.longestChargeTime > 0f)
        {
            // The modifier-bearing entry is the last one, so only a bounded hold is needed for the
            // charge to pass its own time; the same fixed bound keeps a data-less module safe.
            float step = Mathf.Max(Time.fixedDeltaTime, 1f / 240f);
            upper = Mathf.Clamp(Mathf.CeilToInt(trailZoneConfig.longestChargeTime / step) + margin,
                lower + 1, upper);
        }
        return Mathf.Clamp(lower + margin, lower, upper);
    }

    // A zone is "alive" while its own pooled object is still present and its coroutine has not
    // reached its retirement; the grace above waits for that to really happen.
    private bool TrailZoneSourceAlive()
    {
        foreach (TrailZone record in trailZones)
            if (!record.complete && record.instance != null && record.instance.activeInHierarchy) return true;
        return false;
    }

    private int TrailZoneTargetMoved()
    {
        int moved = 0;
        foreach (AIActor target in trailZoneTargets)
        {
            if (target == null || target.specRigidbody == null) continue;
            Vector2 at;
            if (!trailZoneTargetSpawnPosition.TryGetValue(target, out at)) continue;
            if (Vector2.Distance(at, target.specRigidbody.UnitCenter) > 0.01f) moved++;
        }
        return moved;
    }

    // #48 C5: one bounded, read-only scan of the original zone component as it exists in this
    // peer's loaded scene. Resources.FindObjectsOfTypeAll is the only Unity 2017.4 way to see pooled
    // (inactive) instances as well as live ones; scene.IsValid() keeps prefab assets out of the
    // counts. Nothing here is asserted and no existing check is touched.
    private void ScanTrailZoneSceneOnce()
    {
        int live = 0, pooled = 0, assets = 0, renderers = 0;
        try
        {
            foreach (ProjectileTrailDamageZone zone in Resources.FindObjectsOfTypeAll<ProjectileTrailDamageZone>())
            {
                if (zone == null) continue;
                GameObject go = zone.gameObject;
                if (go == null) continue;
                if (!go.scene.IsValid()) { assets++; continue; }
                Renderer[] found = go.GetComponentsInChildren<Renderer>(true);
                if (found != null)
                    for (int i = 0; i < found.Length; i++)
                        if (found[i] != null) renderers++;
                if (go.activeInHierarchy) live++; else pooled++;
            }
            zoneLive = live; zonePooled = pooled; zoneAssets = assets; zoneRendererCount = renderers;
            sceneZoneScanCount++;
            if (live > zoneMaxLive) zoneMaxLive = live;
            if (live > 0 && zoneFirstSeenFrame < 0) zoneFirstSeenFrame = Time.frameCount;
            if (live > 0) zoneLastSeenFrame = Time.frameCount;
            sceneZoneScanAvailable = true;
            sceneZoneScanFailure = null;
        }
        catch (Exception error)
        {
            sceneZoneScanAvailable = false;
            if (sceneZoneScanFailure == null)
                Log("TRAILZONE-SCAN failed " + error.GetType().Name + ": " + error.Message);
            string message = error.GetType().Name + ": " + error.Message;
            sceneZoneScanFailure = message.Length > 200 ? message.Substring(0, 200) : message;
        }
        finally { sceneZoneScanAt = Time.realtimeSinceStartup; }
    }

    private void ValidateTrailZone()
    {
        ScanTrailZoneSceneOnce();
        TrailZoneCheck(trailZoneConfig != null,
            "a running Gun carries a module projectile whose TrailPrefab really carries the original ProjectileTrailDamageZone");
        TrailZoneCheck(trailZoneConfig != null && trailZoneConfig.zoneColliderCount > 0,
            "the discovered trail zone really has a physics collider count="
            + (trailZoneConfig == null ? 0 : trailZoneConfig.zoneColliderCount));
        TrailZoneCheck(trailZoneConfig != null && trailZoneConfig.spawnPeriod > 0f,
            "the discovered trail modifier really has a positive SpawnPeriod");
        TrailZoneCheck(trailZoneTargets.Count == 2 || role != "A",
            "two real hittable targets were present on the authority role targets=" + trailZoneTargets.Count);
        TrailZoneCheck(trailZoneRowsDropped == 0 && projectileCaseFrameDrops == 0,
            "bounded evidence has no dropped rows or frames rowsDropped=" + trailZoneRowsDropped
            + " frameDrops=" + projectileCaseFrameDrops);
        if (role == "A")
        {
            TrailZoneCheck(trailZoneCreated > 0, "the engine really created projectile(s) carrying the original "
                + "ProjectileSpawnedTrailModifier created=" + trailZoneCreated);
            TrailZoneCheck(trailZoneCreatedDiscoveredPrefab > 0,
                "the created projectile is the discovered charge variant prefab="
                + (trailZoneConfig == null ? "<none>" : trailZoneConfig.prefabName)
                + " matching=" + trailZoneCreatedDiscoveredPrefab + " other=" + trailZoneCreatedOtherVariant);
            TrailZoneCheck(trailZoneSpawned > 0,
                "the original modifier really spawned trail zone instance(s) through SpawnManager.SpawnVFX spawned="
                + trailZoneSpawned);
            TrailZoneCheck(trailZoneQueryObserved == trailZoneSpawned && trailZoneSpawned > 0,
                "every spawned zone really ran its own single overlap query observed=" + trailZoneQueryObserved
                + " of " + trailZoneSpawned);
            int delayed = 0, retired = 0, held = 0;
            foreach (TrailZone record in trailZones)
            {
                if (record.queryAt > 0f && record.queryAt - record.spawnAt >= record.delayTime) delayed++;
                if (record.complete && record.despawnAt - record.queryAt >= record.additionalDestroyTime) retired++;
                if (record.complete) held++;
            }
            TrailZoneCheck(delayed == trailZoneSpawned && trailZoneSpawned > 0,
                "every zone really waited its own delayTime before the overlap query delayed=" + delayed
                + " of " + trailZoneSpawned);
            TrailZoneCheck(retired == trailZoneSpawned && trailZoneSpawned > 0,
                "every zone really waited its own additionalDestroyTime before its own despawn retired="
                + retired + " of " + trailZoneSpawned);
            TrailZoneCheck(held == trailZoneSpawned && trailZoneSpawned > 0,
                "every zone really retired through the engine's own despawn path despawned=" + trailZoneDespawned
                + " of " + trailZoneSpawned);
            // Every zone really ran on the same original prefab profile.  A run where the engine hands
            // back a zone whose own values differ from the discovered prefab fails here instead of
            // quietly publishing a mixed profile, so this is the check that would go red if the
            // binding were wrong.
            int profileMatched = 0;
            foreach (TrailZone record in trailZones)
                if (record.delayTime == (trailZoneConfig == null ? -1f : trailZoneConfig.zoneDelay)
                    && record.additionalDestroyTime == (trailZoneConfig == null ? -1f : trailZoneConfig.zoneAdditional)
                    && record.damageToDeal == (trailZoneConfig == null ? -1f : trailZoneConfig.zoneDamage)
                    && record.appliesFire == (trailZoneConfig != null && trailZoneConfig.zoneAppliesFire))
                    profileMatched++;
            TrailZoneCheck(profileMatched == trailZoneSpawned && trailZoneSpawned > 0,
                "every spawned zone really ran on the discovered prefab profile matched=" + profileMatched
                + " of " + trailZoneSpawned);
            TrailZoneCheck(TrailZoneTargetMoved() == 0,
                "the fixed target did not move between the delay's start and the query moved="
                + TrailZoneTargetMoved());
            TrailZoneCheck(trailZoneLoadCompleteObserved,
                "the run's own zones all retired inside the drain grace: " + (trailZoneLoadFailure ?? "complete"));
            // Both modes are judged against the rows this entry really publishes (BuildTrailZoneRows
            // is the same function the evidence writer serializes), not against a mode flag copied
            // onto each record at spawn time.
            int rows = BuildTrailZoneRows().Count;
            if (trailZoneMotion)
                TrailZoneCheck(rows == trailZoneSpawned && trailZoneSpawned > 0,
                    "Motion published the real per-zone timeline for every spawned zone rows="
                    + rows + " of " + trailZoneSpawned);
            else
                TrailZoneCheck(rows == 0, "Performance published no per-zone trajectory rows rows=" + rows);
        }
        else
        {
            TrailZoneCheck(trailZoneSeenIds.Count > 0,
                "the client really observed the replicated source projectile IDs count=" + trailZoneSeenIds.Count);
            TrailZoneCheck(trailZoneSpawned > 0,
                "the client's own replicated projectiles really produced trail zones spawned=" + trailZoneSpawned);
            TrailZoneCheck(DirectTrailZoneDriveAbsent(),
                "the client does not drive the original producer itself");
        }
        trailZoneValidated = true;
        trailZonePassed = true;
        foreach (Dictionary<string, object> item in trailZoneChecks)
            if (!(bool)item["passed"]) trailZonePassed = false;
    }

    // The client never touches the player's input path; the real producer on that end is the
    // replicated projectile's own modifier, which is the engine's code, not this entry's.
    private bool DirectTrailZoneDriveAbsent()
    {
        return trailZonePulseStage == 0 && trailZonePulsePressFrame == 0;
    }

    private static Dictionary<string, object> TrailZoneObject(params object[] fields)
    {
        Dictionary<string, object> value = new Dictionary<string, object>();
        for (int i = 0; i < fields.Length; i += 2) value.Add((string)fields[i], fields[i + 1]);
        return value;
    }

    private static fsData TrailZonePlainJson(fsData data)
    {
        if (data.IsDictionary)
        {
            Dictionary<string, fsData> fields = data.AsDictionary;
            if (fields.ContainsKey("$content") && fields.ContainsKey("$type")) return TrailZonePlainJson(fields["$content"]);
            foreach (string key in new List<string>(fields.Keys)) fields[key] = TrailZonePlainJson(fields[key]);
        }
        else if (data.IsList)
        {
            List<fsData> values = data.AsList;
            for (int i = 0; i < values.Count; i++) values[i] = TrailZonePlainJson(values[i]);
        }
        return data;
    }

    private void WriteTrailZoneEvidence()
    {
        List<Dictionary<string, object>> zones = BuildTrailZoneRows();
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "trail-zone-frames.tsv")))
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
        TrailZoneConfig config = trailZoneConfig;
        Dictionary<string, object> configRow = config == null ? null : TrailZoneObject(
            "gunId", config.gunId, "gun", config.gunName,
            "module", config.moduleIndex, "variant", config.variantIndex,
            "charged", config.chargedModule, "shootStyle", config.shootStyle,
            "prefab", config.prefabName, "components", config.componentList,
            "speed", config.prefabSpeed, "damage", config.prefabDamage,
            "range", config.prefabRange, "force", config.prefabForce,
            "collidesWithPlayer", config.collidesWithPlayer,
            "collidesWithEnemies", config.collidesWithEnemies,
            "chargeProjectileCount", config.chargeProjectileCount,
            "chargeModifierIndex", config.chargeModifierIndex,
            "selectedChargeTime", config.selectedChargeTime,
            "nextChargeTime", config.nextChargeTime,
            "longestChargeTime", config.longestChargeTime,
            "moduleMaxChargeTime", config.moduleMaxChargeTime,
            "chargeProjectileTimes", config.chargeProjectileTimes,
            "chargeProjectileTypes", config.chargeProjectileTypes,
            "modifier", config.modifierType,
            "trailPrefab", config.trailPrefabName,
            "trailPrefabComponents", config.trailComponentList,
            "spawnPeriod", config.spawnPeriod,
            "worldSpaceSpawnOffsetX", config.worldSpaceSpawnOffset.x,
            "worldSpaceSpawnOffsetY", config.worldSpaceSpawnOffset.y,
            "inFlightSpawnTransform", config.inFlightSpawnTransform,
            "spawnAudioEvent", config.spawnAudioEvent,
            "zonePrefab", config.zonePrefabName,
            "zoneDelay", config.zoneDelay, "zoneAdditional", config.zoneAdditional,
            "zoneDamage", config.zoneDamage, "zoneAppliesFire", config.zoneAppliesFire,
            "zoneFireIdentifier", config.zoneFireIdentifier,
            "zoneFireAffectsEnemies", config.zoneFireAffectsEnemies,
            "zoneFireAffectsPlayers", config.zoneFireAffectsPlayers,
            "zoneFireIgnitesGoops", config.zoneFireIgnitesGoops,
            "zoneFireDuration", config.zoneFireDuration,
            "zoneFireDps", config.zoneFireDps, "zoneFireFlames", config.zoneFireFlames,
            "zoneColliderCount", config.zoneColliderCount,
            "zoneTriggerColliders", config.zoneTriggerColliders,
            "zoneEnabledColliders", config.zoneEnabledColliders,
            "zoneLayer", config.zoneLayer, "zoneColliders", config.zoneColliderSummary,
            "discoverySource", config.discoverySource, "equipPath", config.equipPath,
            "gunsWithModifier", config.gunsWithModifier, "gunsWithZone", config.gunsWithZone);
        Dictionary<string, object> evidence = TrailZoneObject("schema", 1, "issue", 48,
            "instanceId", TrailZoneInstanceId, "projectileId", "AREA-SPECIAL-TRAIL-DELAY",
            "testId", "trail-zone-delayed-hit",
            "role", role, "validated", trailZoneValidated, "passed", trailZonePassed,
            "status", trailZonePassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "measurement", trailZoneMotion ? "Motion" : "Performance", "config", configRow,
            "requestedCount", trailZoneDispatched, "dispatched", trailZoneDispatched,
            "created", trailZoneCreated, "createdDiscoveredPrefab", trailZoneCreatedDiscoveredPrefab,
            "createdOtherVariant", trailZoneCreatedOtherVariant,
            "unbound", trailZoneUnbound,
            "zonesSpawned", trailZoneSpawned, "zonesDespawned", trailZoneDespawned,
            "queryObserved", trailZoneQueryObserved, "overlapsTotal", trailZoneOverlapsTotal,
            "damageEvents", trailZoneDamageEvents, "damageTotal", trailZoneDamageTotal,
            "fireEffects", trailZoneFireEffects,
            "minimumTargetDistance", trailZoneMinimumTargetDistance,
            "targetsMoved", TrailZoneTargetMoved(),
            "peakAliveZones", trailZonePeakAlive, "sourcePeak", trailZoneSourcePeak,
            "maxEpoch", trailZoneMaxEpoch,
            "zones", zones, "worldIds", new List<uint>(trailZoneSeenIds), "sightings", trailZoneSightings,
            "loads", trailZoneLoads, "checks", trailZoneChecks,
            "pulseStage", trailZonePulseStage, "pulseCharging", trailZonePulseCharging,
            "pulseHeldFrames", trailZonePulseHeldFrames, "pulsePressFrame", trailZonePulsePressFrame,
            "pulseReleaseFrame", trailZonePulseReleaseFrame,
            "chargeHoldFrames", trailZoneChargeHoldFrames, "chargeArtifacts", trailZoneChargeArtifacts,
            "firstZoneFrame", trailZoneFirstZoneTick == 0 ? 0L : trailZoneFirstZoneTick,
            "firstZoneAt", trailZoneFirstZoneAt, "firstQueryAt", trailZoneFirstQueryAt,
            "firstDespawnAt", trailZoneFirstDespawnAt,
            "rows", zones.Count, "rowDrops", trailZoneRowsDropped, "rowCap", trailZoneRowCap,
            "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", trailZoneObservedSeconds, "loadSeconds", trailZoneLoadSeconds,
            "frames", times.Count, "p50Ms", ProjectileCasePercentile(times, .5f),
            "p95Ms", ProjectileCasePercentile(times, .95f), "p99Ms", ProjectileCasePercentile(times, .99f),
            "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100,
            "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "loadFailure", trailZoneLoadFailure, "loadCompleteObserved", trailZoneLoadCompleteObserved,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaProblem", instanceArenaProblem, "arenaLayoutHash", instanceArenaLayoutHash,
            "arenaRoomIndex", instanceArenaRoomIndex, "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "laneCandidate", trailZoneLaneCandidate, "laneCandidates", trailZoneLaneCandidates,
            "laneScans", trailZoneLaneScans, "positiveClearance", trailZonePositiveClearance,
            "negativeClearance", trailZoneNegativeClearance,
            "requiredClearance", trailZoneRequiredClearance, "zoneOffsetY", trailZoneZoneOffsetY,
            "fixtureHealth", InstanceFixtureHealth, "targetCount", trailZoneTargets.Count,
            "targetGuid", trailZoneTargetGuid, "targetName", trailZoneTargetName,
            "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "boundary", "Original vanilla ProjectileTrailDamageZone: the running PickupObjectDatabase is walked for a Gun whose own "
                + "module projectile prefab really carries ProjectileSpawnedTrailModifier whose TrailPrefab really carries "
                + "ProjectileTrailDamageZone, and that gun is equipped through the player's own inventory and fired through the "
                + "player's own native input path. The trail spawn period, the spawn position, the pooled SpawnManager.SpawnVFX path, "
                + "the OnSpawned coroutine, its delayTime wait, its single GetOverlappingRigidbodies query, the damageToDeal / "
                + "CoreDamageTypes.Fire application and the optional FireEffect are all the engine's own code; this fixture only "
                + "observes them and never re-implements the trail, the delay, the damage or the retirement. The number of overlaps "
                + "the engine's query returns and whether any damage or fire effect really landed are published verbatim and are NOT "
                + "asserted: the shipped trail prefab's collider shape and trigger state are read from the live prefab and published so "
                + "a run can see which of those two possibilities really happened. Two real hittable targets are held still on the "
                + "zone line so the delay is measured against a fixed target. No offline GUID is bound and no name is guessed. Motion "
                + "records the real per-zone timeline; Performance writes no per-zone rows and reuses the shared frame series. This "
                + "observation is not a performance qualification and does not close the issue by itself. The C5 scene scan is "
                + "Motion-only evidence taken at start, at B load 1 Hz (at most 20 times), at one A control moment and at evidence time; "
                + "it is read-only, counts pooled inactive instances, lists prefab assets separately (the discovered zone prefab root "
                + "carries no Renderer, so zoneRendererCount=0 is a prefab fact, not hiding) and never adds or changes a B check.");
        evidence["zoneLive"] = zoneLive;
        evidence["zonePooled"] = zonePooled;
        evidence["zoneAssets"] = zoneAssets;
        evidence["zoneRendererCount"] = zoneRendererCount;
        evidence["zoneMaxLive"] = zoneMaxLive;
        evidence["zoneFirstSeenFrame"] = zoneFirstSeenFrame;
        evidence["zoneLastSeenFrame"] = zoneLastSeenFrame;
        evidence["sceneZoneScanCount"] = sceneZoneScanCount;
        evidence["sceneZoneLoadScans"] = sceneZoneLoadScans;
        evidence["sceneZoneScanAvailable"] = sceneZoneScanAvailable;
        evidence["sceneZoneScanFailure"] = sceneZoneScanFailure;
        evidence["sceneZoneScanAt"] = sceneZoneScanAt;
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("Trail zone evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
            fsJsonPrinter.PrettyJson(TrailZonePlainJson(data)));
    }

    // The per-zone rows this entry really publishes: Motion publishes one per spawned zone, and
    // Performance publishes none by design (the shared low-overhead frame series carries that load).
    // Validation and the evidence writer read this same builder, so "Performance published no
    // per-zone rows" describes the produced evidence instead of a mode flag copied onto each record.
    private List<Dictionary<string, object>> BuildTrailZoneRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        if (!trailZoneMotion) return rows;
        foreach (TrailZone record in trailZones)
        {
            Dictionary<string, object> row = TrailZoneObject(
                "ordinal", record.ordinal, "epoch", record.epoch,
                "worldId", record.worldId, "identityChannel", record.identityChannel,
                "source", record.sourcePrefab,
                "spawnFrame", record.spawnFrame, "spawnAt", record.spawnAt,
                "spawnX", record.spawnPosition.x, "spawnY", record.spawnPosition.y,
                "queryFrame", record.queryFrame, "queryAt", record.queryAt,
                "delayTime", record.delayTime,
                "delayObserved", record.queryAt <= 0f ? -1f : record.queryAt - record.spawnAt,
                "additionalDestroyTime", record.additionalDestroyTime,
                "overlaps", record.overlaps, "overlapBodies", record.overlapSummary,
                "nearestTarget", record.nearestTarget,
                "nearestTargetDistance", record.nearestTargetDistance,
                "nearestTargetX", record.nearestTargetPosition.x,
                "nearestTargetY", record.nearestTargetPosition.y,
                "damageEvents", record.damageEvents, "damageTotal", record.damageTotal,
                "damageTypes", record.damageTypes, "fireApplied", record.fireApplied,
                "despawnFrame", record.despawnFrame, "despawnAt", record.despawnAt,
                "retireObserved", record.despawnAt <= 0f ? -1f : record.despawnAt - record.queryAt,
                "appliesFire", record.appliesFire, "damageToDeal", record.damageToDeal,
                "complete", record.complete);
            rows.Add(row);
        }
        return rows;
    }

    // Counts a per-zone row this entry really could not publish, so the "no dropped rows" check
    // states a fact about this entry's own bounded row budget instead of being a decoration.
    private void TrailZoneRowsDroppedCount()
    {
        trailZoneRowsDropped++;
    }
}
