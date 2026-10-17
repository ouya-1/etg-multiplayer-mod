// #35: original ChancebulonBouncingRing1; mouth has its own identity inside the full 21-shot group.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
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
    private const string ChancebulonMouthInstanceId = "chancebulon-mouth";
    private const string ChancebulonRingInstanceId = "chancebulon-ring";
    private const string ChancebulonGuid = "1bc2a07ef87741be90c37096910843ab";
    private bool ChancebulonMouthMode { get { return projectileInstanceId == ChancebulonMouthInstanceId; } }
    private bool ChancebulonRingMode { get { return projectileInstanceId == ChancebulonRingInstanceId; } }
    private bool ChancebulonMode { get { return ChancebulonMouthMode || ChancebulonRingMode; } }
    private sealed class ChancebulonGroup
    {
        public int index;
        public Bullet root;
        public Transform transform;
        public readonly List<ChancebulonShot> children = new List<ChancebulonShot>();
    }
    private sealed class ChancebulonShot
    {
        public Bullet bullet;
        public Projectile projectile;
        public ChancebulonGroup group;
        public int ordinal, endTick = -1, sampledTicks, mismatches;
        public uint worldId;
        public string bankKey, termination, prefab, sprite, material, components;
        public float direction, speed, damage, maxError, lastError, width, height;
        public bool visible, hitsPlayer, hitsTiles, hasBody, bodyEnabled, hitsOthers;
        public Vector2 desired, origin;
        public long spawnedAt, endedAt;
        public List<Vector2> expected;
    }
    private struct ChancebulonRow
    {
        public long tick;
        public int frame, logicalTick, group, ordinal;
        public uint id;
        public float x, y, scriptX, scriptY, error;
    }
    private readonly Dictionary<Bullet, ChancebulonGroup> chancebulonRoots = new Dictionary<Bullet, ChancebulonGroup>();
    private readonly Dictionary<Transform, ChancebulonGroup> chancebulonTransforms = new Dictionary<Transform, ChancebulonGroup>();
    private readonly Dictionary<Bullet, ChancebulonShot> chancebulonShots = new Dictionary<Bullet, ChancebulonShot>();
    private readonly List<GameObject> chancebulonSources = new List<GameObject>();
    private readonly List<ChancebulonRow> chancebulonRows = new List<ChancebulonRow>();
    private readonly HashSet<uint> chancebulonSeen = new HashSet<uint>();
    private readonly List<Dictionary<string, object>> chancebulonChecks = new List<Dictionary<string, object>>();
    private readonly Dictionary<uint, long> chancebulonFirstSeen = new Dictionary<uint, long>();
    private readonly List<Dictionary<string, object>> chancebulonSightings = new List<Dictionary<string, object>>();
    private BulletScriptSource chancebulonInitializing;
    private ChancebulonGroup chancebulonPendingGroup;
    private AIActor chancebulonActor;
    private AIBulletBank chancebulonBank;
    private bool chancebulonRunning, chancebulonMotion, chancebulonValidated, chancebulonPassed;
    private int chancebulonGroups, chancebulonUnbound, chancebulonDuplicates, chancebulonPeak, chancebulonPendingPeak,
        chancebulonSourcePeak, chancebulonRowsDropped;
    private float chancebulonStarted, chancebulonObservedSeconds;
    private static readonly FieldInfo ChancebulonDesiredOffset = AccessTools.Field(typeof(ChancebulonBouncingRing1.BouncingRingBullet), "m_desiredOffset");

    private void InstallChancebulonMouthDiagnostics(Harmony observation)
    {
        if (!ChancebulonMode) return;
        chancebulonMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        // BouncingRing1.Top returns null and fires synchronously inside Initialize, before the
        // source's first Update. This read-only prefix binds that exact root before Top executes.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Initialize"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ChancebulonBeforeInitialize"));
        observation.Patch(AccessTools.Method(typeof(AIBulletBank), "DestroyBullet", new Type[] { typeof(Bullet), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ChancebulonBeforeVanish"));
        observation.Patch(AccessTools.Method(typeof(BulletScriptBehavior), "HandleBulletDestruction",
            new Type[] { typeof(Bullet.DestroyType), typeof(SpeculativeRigidbody), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ChancebulonBeforeTermination"));
        if (chancebulonMotion)
            observation.Patch(AccessTools.Method(typeof(Bullet), "DoTick"),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "ChancebulonAfterTick"));
    }

    public static void ChancebulonBeforeInitialize(Bullet __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.chancebulonRunning || p.chancebulonInitializing == null || p.chancebulonPendingGroup == null
            || __instance.GetType() != typeof(ChancebulonBouncingRing1)) return;
        ChancebulonGroup group = p.chancebulonPendingGroup;
        group.root = __instance; group.transform = p.chancebulonInitializing.transform;
        p.chancebulonRoots.Add(__instance, group); p.chancebulonTransforms.Add(group.transform, group);
        p.chancebulonPendingGroup = null;
    }

    public static void ChancebulonBeforeVanish(Bullet deadBullet)
    {
        if (instance != null) instance.RecordChancebulonTermination(deadBullet, "script_vanish");
    }
    public static void ChancebulonBeforeTermination(BulletScriptBehavior __instance, Bullet.DestroyType destroyType)
    {
        if (instance != null && __instance != null)
            instance.RecordChancebulonTermination(__instance.bullet, "native_termination:" + destroyType);
    }
    private void RecordChancebulonTermination(Bullet bullet, string reason)
    {
        ChancebulonShot shot;
        if (!chancebulonRunning || bullet == null || !chancebulonShots.TryGetValue(bullet, out shot)) return;
        RefreshChancebulonId(shot);
        if (shot.endTick < 0) { shot.endTick = bullet.Tick; shot.termination = reason; shot.endedAt = Stopwatch.GetTimestamp(); }
    }

    private void OnChancebulonSpawned(Bullet bullet, Projectile projectile)
    {
        if (!chancebulonRunning || bullet == null || projectile == null) return;
        if (chancebulonShots.ContainsKey(bullet)) { chancebulonDuplicates++; return; }
        ChancebulonGroup group;
        if (bullet.RootTransform == null || !chancebulonTransforms.TryGetValue(bullet.RootTransform, out group))
        { chancebulonUnbound++; return; }
        Vector2 desired = ChancebulonDesiredOffset == null ? new Vector2(float.NaN, float.NaN)
            : (Vector2)ChancebulonDesiredOffset.GetValue(bullet);
        List<string> components = new List<string>();
        foreach (Component component in projectile.GetComponents<Component>()) if (component != null) components.Add(component.GetType().FullName);
        AIBulletBank.Entry bankEntry = chancebulonBank.GetBullet(bullet.BankName);
        ChancebulonShot shot = new ChancebulonShot { bullet = bullet, projectile = projectile, group = group,
            ordinal = group.children.Count, bankKey = bullet.BankName, desired = desired, origin = bullet.Position,
            direction = bullet.Direction, speed = bullet.Speed, damage = projectile.baseData.damage,
            spawnedAt = Stopwatch.GetTimestamp(), prefab = bankEntry == null || bankEntry.BulletObject == null ? null : bankEntry.BulletObject.name,
            sprite = projectile.sprite == null ? null : projectile.sprite.name,
            material = projectile.sprite == null || projectile.sprite.renderer == null || projectile.sprite.renderer.sharedMaterial == null
                ? null : projectile.sprite.renderer.sharedMaterial.name,
            width = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.x,
            height = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.y,
            components = String.Join(";", components.ToArray()), hitsPlayer = projectile.collidesWithPlayer,
            hitsTiles = projectile.specRigidbody != null && projectile.specRigidbody.CollideWithTileMap,
            hasBody = projectile.specRigidbody != null,
            bodyEnabled = projectile.specRigidbody != null && projectile.specRigidbody.enabled,
            hitsOthers = projectile.specRigidbody != null && projectile.specRigidbody.CollideWithOthers,
            visible = projectile.sprite != null && projectile.sprite.renderer != null && projectile.sprite.renderer.enabled };
        if (chancebulonMotion) shot.expected = ChancebulonExpectedPositions(shot.origin, desired, bullet.Direction, bullet.Speed);
        group.children.Add(shot); chancebulonShots.Add(bullet, shot);
        projectile.OnDestruction += delegate(Projectile ending) {
            if (chancebulonRunning && shot.endedAt == 0) shot.endedAt = Stopwatch.GetTimestamp();
        };
        Log("CHANCEBULON spawn group=" + group.index + " ordinal=" + shot.ordinal + " bank=" + shot.bankKey
            + " type=" + bullet.GetType().FullName + " desired=" + Vec(desired) + " prefab=" + shot.prefab
            + " size=" + shot.width + "x" + shot.height + " damage=" + shot.damage + " player=" + shot.hitsPlayer + " tiles=" + shot.hitsTiles);
    }

    // A read-only reference of the original loop, including all 30 inner waits. It never drives
    // the projectile, changes its velocity or replaces Top. Native collisions remain early endings.
    private static List<Vector2> ChancebulonExpectedPositions(Vector2 center, Vector2 desired, float direction, float speed)
    {
        List<Vector2> positions = new List<Vector2>(330);
        Vector2 lowest = BraveMathCollege.DegreesToVector(-90f, 1.5f), current = Vector2.zero;
        Vector2 velocity = BraveMathCollege.DegreesToVector(direction, speed);
        float squish = 1f; int unsquish = 100;
        for (int i = 0; i < 300; i++)
        {
            if (i < 30) current = Vector2.Lerp(Vector2.zero, desired, i / 30f);
            float vertical = (Mathf.Abs(Mathf.Cos(i / 90f * (float)Math.PI)) - 1f) * 2.5f;
            if (unsquish <= 10) { squish = Mathf.Abs(Mathf.SmoothStep(.6f, 1f, unsquish / 10f)); unsquish++; }
            center += velocity / 60f;
            Vector2 relative = current - lowest;
            Vector2 point = center + lowest + new Vector2(relative.x, relative.y * squish) + new Vector2(0f, vertical);
            if (i % 90 == 45)
            {
                for (int j = 1; j <= 10; j++)
                {
                    squish = Mathf.Abs(Mathf.SmoothStep(1f, .5f, j / 10f));
                    center += .333f * velocity / 60f;
                    point = center + lowest + new Vector2(relative.x, relative.y * squish) + new Vector2(0f, vertical);
                    positions.Add(point);
                }
                unsquish = 1;
            }
            positions.Add(point);
        }
        return positions;
    }

    public static void ChancebulonAfterTick(Bullet __instance)
    {
        RealPlayProbe p = instance; ChancebulonShot shot;
        if (p == null || !p.chancebulonRunning || !p.chancebulonMotion
            || !p.chancebulonShots.TryGetValue(__instance, out shot) || __instance.Destroyed) return;
        int tick = __instance.Tick;
        if (tick < 1 || tick > shot.expected.Count || tick <= shot.sampledTicks) return;
        float error = Vector2.Distance(__instance.Position, shot.expected[tick - 1]);
        shot.lastError = error;
        shot.maxError = Mathf.Max(shot.maxError, error);
        if (tick != shot.sampledTicks + 1 || error > .02f) shot.mismatches++;
        shot.sampledTicks = tick; p.RefreshChancebulonId(shot);
        // Ring peer trajectories use LateUpdate on both ends, not a mixture of script ticks
        // and rendered frames. The original mouth tick evidence keeps its existing meaning.
        if (!p.ChancebulonRingMode) p.AddChancebulonRow(shot, tick, error, Stopwatch.GetTimestamp());
    }
    private void RefreshChancebulonId(ChancebulonShot shot)
    {
        if (shot.worldId != 0 || shot.projectile == null) return;
        IDictionary<Projectile, uint> ids = Field<IDictionary<Projectile, uint>>("hostProjectileIds");
        if (ids != null) ids.TryGetValue(shot.projectile, out shot.worldId);
    }
    private void AddChancebulonRow(ChancebulonShot shot, int logicalTick, float error, long sampleAt)
    {
        if (chancebulonRows.Count >= 200000) { chancebulonRowsDropped++; return; }
        Vector2 rigid = shot.projectile == null || shot.projectile.specRigidbody == null ? Vector2.zero : shot.projectile.specRigidbody.UnitCenter;
        chancebulonRows.Add(new ChancebulonRow { tick = sampleAt, frame = Time.frameCount,
            id = shot.worldId, logicalTick = logicalTick, group = shot.group.index, ordinal = shot.ordinal,
            x = rigid.x, y = rigid.y, scriptX = shot.bullet.Position.x, scriptY = shot.bullet.Position.y, error = error });
    }

    private void ObserveChancebulonMouthFrame()
    {
        if (!chancebulonRunning) return;
        IDictionary<Projectile, uint> ids = Field<IDictionary<Projectile, uint>>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        if (ids == null) return;
        chancebulonPeak = Math.Max(chancebulonPeak, ids.Count);
        long now = Stopwatch.GetTimestamp();
        int live = 0, pending = 0;
        if (role == "A") foreach (ChancebulonShot shot in chancebulonShots.Values)
        {
            RefreshChancebulonId(shot);
            if (shot.endedAt == 0 && shot.projectile != null && shot.projectile.gameObject.activeInHierarchy)
            {
                live++; if (shot.worldId == 0) pending++;
                if (ChancebulonRingMode && chancebulonMotion && shot.worldId != 0 && shot.projectile.specRigidbody != null)
                    AddChancebulonRow(shot, shot.bullet.Tick, shot.lastError, now);
            }
            else if (shot.endedAt == 0) shot.endedAt = Stopwatch.GetTimestamp();
        }
        chancebulonSourcePeak = Math.Max(chancebulonSourcePeak, live);
        chancebulonPendingPeak = Math.Max(chancebulonPendingPeak, pending);
        foreach (KeyValuePair<Projectile, uint> pair in ids)
        {
            if (pair.Value == 0) continue;
            chancebulonSeen.Add(pair.Value);
            if (!chancebulonFirstSeen.ContainsKey(pair.Value))
            {
                chancebulonFirstSeen.Add(pair.Value, now);
                Projectile projectile = pair.Key;
                Dictionary<string, object> sighting = ChancebulonObject("worldId", pair.Value, "firstSeenAt", now,
                    "prefab", projectile == null ? null : projectile.name,
                    "sprite", projectile == null || projectile.sprite == null ? null : projectile.sprite.name,
                    "material", projectile == null || projectile.sprite == null || projectile.sprite.renderer == null
                        || projectile.sprite.renderer.sharedMaterial == null ? null : projectile.sprite.renderer.sharedMaterial.name,
                    "width", projectile == null || projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.x,
                    "height", projectile == null || projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.y,
                    "visible", projectile != null && projectile.sprite != null && projectile.sprite.renderer != null
                        && projectile.sprite.renderer.enabled);
                if (ChancebulonRingMode)
                {
                    sighting.Add("hasRigidbody", projectile != null && projectile.specRigidbody != null);
                    sighting.Add("rigidbodyEnabled", projectile != null && projectile.specRigidbody != null && projectile.specRigidbody.enabled);
                    sighting.Add("collidesWithPlayer", projectile != null && projectile.collidesWithPlayer);
                    sighting.Add("collidesWithTileMap", projectile != null && projectile.specRigidbody != null && projectile.specRigidbody.CollideWithTileMap);
                    sighting.Add("collidesWithOthers", projectile != null && projectile.specRigidbody != null && projectile.specRigidbody.CollideWithOthers);
                    sighting.Add("endedAt", 0L);
                    if (projectile != null) projectile.OnDestruction += delegate(Projectile ending) {
                        if (chancebulonRunning) sighting["endedAt"] = Stopwatch.GetTimestamp();
                    };
                }
                chancebulonSightings.Add(sighting);
            }
            if (role == "A" || !chancebulonMotion || pair.Key == null || pair.Key.specRigidbody == null) continue;
            if (chancebulonRows.Count >= 200000) { chancebulonRowsDropped++; continue; }
            Vector2 point = pair.Key.specRigidbody.UnitCenter;
            chancebulonRows.Add(new ChancebulonRow { tick = now, frame = Time.frameCount, id = pair.Value,
                logicalTick = -1, group = -1, ordinal = -1, x = point.x, y = point.y, scriptX = point.x, scriptY = point.y });
        }
    }

    private void ChancebulonCheck(bool passed, string name)
    {
        chancebulonChecks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        Log("CHANCEBULON-CHECK " + passed + " " + name);
    }
    private static Vector2 ChancebulonRingDesiredOffset(int ordinal)
    {
        if (ordinal >= 0 && ordinal < 18) return BraveMathCollege.DegreesToVector(ordinal * 20f, 1.8f);
        if (ordinal == 18) return new Vector2(-.7f, .7f);
        if (ordinal == 20) return new Vector2(.7f, .7f);
        throw new ArgumentOutOfRangeException("ordinal", "The original mouth occupies ordinal 19.");
    }
    private void ValidateChancebulonRingGroup(ChancebulonGroup group)
    {
        HashSet<int> ordinals = new HashSet<int>(); HashSet<uint> ids = new HashSet<uint>();
        foreach (ChancebulonShot shot in group.children)
        {
            ChancebulonCheck(shot.worldId != 0 && ids.Add(shot.worldId),
                "ring group keeps every child, including mouth, on an independent ID, group " + group.index + " ordinal " + shot.ordinal);
            if (shot.bankKey != "bouncingRing") continue;
            bool ringOrdinal = (shot.ordinal >= 0 && shot.ordinal <= 18) || shot.ordinal == 20;
            ChancebulonCheck(ringOrdinal && ordinals.Add(shot.ordinal)
                && Vector2.Distance(shot.desired, ChancebulonRingDesiredOffset(shot.ordinal)) < .001f,
                "ring original 18 circle points at radius 1.8 plus left/right side points, group " + group.index + " ordinal " + shot.ordinal);
            ChancebulonCheck(!String.IsNullOrEmpty(shot.prefab) && !String.IsNullOrEmpty(shot.sprite)
                && !String.IsNullOrEmpty(shot.material) && shot.width > 0f && shot.height > 0f && shot.visible
                && shot.damage > 0f && shot.hitsPlayer && shot.hasBody && shot.bodyEnabled && shot.hitsOthers,
                "ring real resource, visible dimensions and enabled normal source collision, group " + group.index + " ordinal " + shot.ordinal);
            ChancebulonCheck(Mathf.Abs(shot.speed - 8f) < .001f,
                "ring original center speed 8, group " + group.index + " ordinal " + shot.ordinal);
            if (chancebulonMotion)
                ChancebulonCheck(shot.expected != null && shot.expected.Count == 330 && shot.sampledTicks > 0 && shot.mismatches == 0,
                    "ring native path matches 300 outer waits plus 30 compression waits until actual termination, group " + group.index + " ordinal " + shot.ordinal);
        }
        ChancebulonCheck(ordinals.Count == 20 && ids.Count == 21,
            "ring group has all 18 circle and 2 side IDs with one separate mouth, group " + group.index);
    }
    private void ValidateChancebulonMouth()
    {
        ChancebulonCheck(chancebulonSeen.Count == chancebulonGroups * 21, "all original ring and mouth world IDs observed");
        ChancebulonCheck(projectileCaseMap != null && projectileCaseMap.Count == 0, "native world channel drained before cleanup");
        ChancebulonCheck(chancebulonRowsDropped == 0 && projectileCaseFrameDrops == 0, "bounded evidence has no dropped rows or frames");
        if (role == "A")
        {
            ChancebulonCheck(chancebulonRoots.Count == chancebulonGroups && chancebulonUnbound == 0 && chancebulonDuplicates == 0,
                "one bound original root per group, no duplicate or unbound native child");
            foreach (ChancebulonGroup group in chancebulonRoots.Values)
            {
                int ring = 0, mouth = 0;
                foreach (ChancebulonShot shot in group.children)
                {
                    if (shot.bankKey == "bouncingRing") ring++;
                    if (shot.bankKey == "bouncingMouth")
                    {
                        mouth++;
                        ChancebulonCheck(Vector2.Distance(shot.desired, new Vector2(0f, .4f)) < .001f,
                            "mouth original desired offset (0,0.4), group " + group.index);
                        ChancebulonCheck(shot.prefab != null && shot.sprite != null && shot.material != null
                            && shot.width > 0f && shot.height > 0f && shot.visible && shot.damage > 0f && shot.hitsPlayer,
                            "mouth independent real resource, visible dimensions and normal damage/collision, group " + group.index);
                    }
                    ChancebulonCheck(shot.bullet.GetType() == typeof(ChancebulonBouncingRing1.BouncingRingBullet)
                        && shot.worldId != 0 && shot.endedAt != 0 && shot.endTick >= 0,
                        "original child and independently observed native termination group " + group.index + " ordinal " + shot.ordinal);
                    if (chancebulonMotion)
                        ChancebulonCheck(shot.sampledTicks > 0 && shot.mismatches == 0,
                            "original expansion/vertical/squish including inner waits until native termination, group " + group.index + " ordinal " + shot.ordinal);
                }
                ChancebulonCheck(ring == 20 && mouth == 1 && group.children.Count == 21,
                    "original full group retains exactly 20 ring plus one independent mouth, group " + group.index);
                if (ChancebulonRingMode) ValidateChancebulonRingGroup(group);
            }
        }
        else ChancebulonCheck(chancebulonRoots.Count == 0 && chancebulonShots.Count == 0, "client does not execute another random original root");
        chancebulonValidated = true; chancebulonPassed = true;
        foreach (Dictionary<string, object> item in chancebulonChecks) if (!(bool)item["passed"]) chancebulonPassed = false;
    }

    private IEnumerator ChancebulonMouthChecks()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        float maximum = player.healthHaver.GetMaxHealth(), health = player.healthHaver.GetCurrentHealth();
        bool adjusted = false; int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        try
        {
            projectileInstanceIssue = ChancebulonRingMode ? 34 : 35;
            int requested = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
            if (requested < 21 || requested % 21 != 0) throw new InvalidOperationException("Chancebulon requires whole original 21-shot groups.");
            chancebulonGroups = requested / 21;
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture); QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom; string problem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk) throw new InvalidOperationException("Chancebulon fixture arena is not established.");
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            if (player.healthHaver.PreventAllDamage) throw new InvalidOperationException("Normal damage must remain enabled.");
            player.healthHaver.SetHealthMaximum(1000f); player.healthHaver.ForceSetCurrentHealth(1000f); adjusted = true;
            Vector2 center = room.area.UnitCenter;
            player.WarpToPoint(center + new Vector2(17f, role == "A" ? 10f : 7f), false, true);
            if (role == "A")
            {
                AIActor prefab = EnemyDatabase.GetOrLoadByGuid(ChancebulonGuid);
                if (prefab == null) throw new InvalidOperationException("Original Chancebulon prefab missing.");
                chancebulonActor = AIActor.Spawn(prefab, center + new Vector2(-16f, -10f), room, false, AIActor.AwakenAnimationType.Default, false);
                if (chancebulonActor == null || chancebulonActor.bulletBank == null) throw new InvalidOperationException("Original Chancebulon actor/bank missing.");
                if (chancebulonActor.behaviorSpeculator != null) chancebulonActor.behaviorSpeculator.enabled = false;
                if (chancebulonActor.aiShooter != null) chancebulonActor.aiShooter.enabled = false;
                chancebulonActor.State = AIActor.ActorState.Normal; chancebulonActor.IsGone = false;
                chancebulonBank = chancebulonActor.bulletBank;
                foreach (string key in new string[] { "bouncingRing", "bouncingMouth" })
                {
                    bool found = false;
                    foreach (AIBulletBank.Entry entry in chancebulonBank.Bullets)
                        if (entry != null && entry.Name == key && entry.BulletObject != null) found = true;
                    if (!found) throw new InvalidOperationException("Actual Chancebulon bank lacks exact resource " + key);
                }
                chancebulonBank.OnBulletSpawned += OnChancebulonSpawned;
                yield return Wait("Chancebulon native source registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == chancebulonActor) return true;
                    return false;
                }, 10f);
            }
            yield return Barrier("chancebulon-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000); projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1); yield return new WaitForSeconds(2f);
            yield return Barrier("chancebulon-idle");
            BeginProjectileCasePhase(2); chancebulonRunning = true; chancebulonStarted = Time.realtimeSinceStartup;
            yield return Barrier("chancebulon-observers-ready");
            Log("CHANCEBULON begin groups=" + chancebulonGroups + " requested=" + requested + " measurement="
                + (chancebulonMotion ? "Motion" : "Performance") + " health=1000 normal-damage=true full-ring-and-mouth=true");
            if (role == "A") for (int group = 0; group < chancebulonGroups; group++)
            {
                GameObject obj = new GameObject("etgm-chancebulon-source-" + group); chancebulonSources.Add(obj);
                obj.transform.position = chancebulonActor.transform.position;
                BulletScriptSource source = obj.AddComponent<BulletScriptSource>(); source.BulletManager = chancebulonBank;
                source.BulletScript = new BulletScriptSelector { scriptTypeName = typeof(ChancebulonBouncingRing1).AssemblyQualifiedName };
                chancebulonInitializing = source; chancebulonPendingGroup = new ChancebulonGroup { index = group };
                try { source.Initialize(); }
                finally { chancebulonInitializing = null; chancebulonPendingGroup = null; }
            }
            while (Time.realtimeSinceStartup - chancebulonStarted < seconds) yield return null;
            chancebulonObservedSeconds = Time.realtimeSinceStartup - chancebulonStarted;
            BeginProjectileCasePhase(3); yield return new WaitForSeconds(3f); ObserveChancebulonMouthFrame();
            ValidateChancebulonMouth(); WriteChancebulonMouthEvidence();
            yield return Barrier("chancebulon-evidence");
            Check(chancebulonPassed, ChancebulonRingMode
                ? "original Chancebulon ring/full-group observations recorded" : "original Chancebulon mouth/full-group observations recorded");
            yield return Barrier("chancebulon-complete");
        }
        finally
        {
            chancebulonRunning = false; BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps; QualitySettings.vSyncCount = oldVsync;
            if (chancebulonBank != null) chancebulonBank.OnBulletSpawned -= OnChancebulonSpawned;
            // Actual endings were validated and written before this owned teardown.
            foreach (ChancebulonShot shot in chancebulonShots.Values) if (shot.projectile != null) shot.projectile.DieInAir();
            foreach (GameObject obj in chancebulonSources) if (obj != null) UnityEngine.Object.Destroy(obj);
            if (chancebulonActor != null) UnityEngine.Object.Destroy(chancebulonActor.gameObject);
            if (adjusted && player != null && player.healthHaver != null && player.healthHaver.IsAlive)
            { player.healthHaver.SetHealthMaximum(maximum); player.healthHaver.ForceSetCurrentHealth(Mathf.Min(health, player.healthHaver.GetCurrentHealth())); }
            WriteChancebulonMouthEvidence();
        }
    }

    private static Dictionary<string, object> ChancebulonObject(params object[] fields)
    {
        Dictionary<string, object> value = new Dictionary<string, object>();
        for (int i = 0; i < fields.Length; i += 2) value.Add((string)fields[i], fields[i + 1]);
        return value;
    }
    private static fsData ChancebulonPlainJson(fsData data)
    {
        // Object-valued dictionaries otherwise carry FullSerializer's $content/$type wrappers.
        // Publish plain JSON so the independent PowerShell reader sees numbers and arrays.
        if (data.IsDictionary)
        {
            Dictionary<string, fsData> fields = data.AsDictionary;
            if (fields.ContainsKey("$content") && fields.ContainsKey("$type")) return ChancebulonPlainJson(fields["$content"]);
            foreach (string key in new List<string>(fields.Keys)) fields[key] = ChancebulonPlainJson(fields[key]);
        }
        else if (data.IsList)
        {
            List<fsData> values = data.AsList;
            for (int i = 0; i < values.Count; i++) values[i] = ChancebulonPlainJson(values[i]);
        }
        return data;
    }
    private void WriteChancebulonMouthEvidence()
    {
        List<Dictionary<string, object>> groups = new List<Dictionary<string, object>>();
        foreach (ChancebulonGroup group in chancebulonRoots.Values)
        {
            List<Dictionary<string, object>> children = new List<Dictionary<string, object>>();
            foreach (ChancebulonShot shot in group.children)
            {
                Dictionary<string, object> child = ChancebulonObject("ordinal", shot.ordinal, "bankKey", shot.bankKey, "worldId", shot.worldId,
                    "desiredX", shot.desired.x, "desiredY", shot.desired.y, "direction", shot.direction, "speed", shot.speed,
                    "prefab", shot.prefab, "sprite", shot.sprite, "material", shot.material, "components", shot.components,
                    "width", shot.width, "height", shot.height, "visible", shot.visible, "damage", shot.damage,
                    "collidesWithPlayer", shot.hitsPlayer, "collidesWithTileMap", shot.hitsTiles,
                    "spawnedAt", shot.spawnedAt, "endedAt", shot.endedAt, "endTick", shot.endTick,
                    "termination", shot.termination, "sampledTicks", shot.sampledTicks, "mismatches", shot.mismatches, "maxError", shot.maxError,
                    "observedCompleteSquishRecoveries", shot.sampledTicks < 66 ? 0 : shot.sampledTicks < 166 ? 1 : shot.sampledTicks < 266 ? 2 : 3,
                    "full330WaitPositionsObserved", shot.sampledTicks == 330);
                if (ChancebulonRingMode)
                {
                    child.Add("pointKind", shot.bankKey == "bouncingMouth" ? "mouth" : shot.ordinal < 18 ? "circle" : shot.ordinal == 18 ? "left-side" : "right-side");
                    child.Add("hasRigidbody", shot.hasBody); child.Add("rigidbodyEnabled", shot.bodyEnabled); child.Add("collidesWithOthers", shot.hitsOthers);
                    child.Add("expansionTicksObserved", Math.Min(30, shot.sampledTicks));
                    child.Add("innerWaitTicksObserved", Math.Min(10, Math.Max(0, shot.sampledTicks - 45))
                        + Math.Min(10, Math.Max(0, shot.sampledTicks - 145)) + Math.Min(10, Math.Max(0, shot.sampledTicks - 245)));
                }
                children.Add(child);
            }
            groups.Add(ChancebulonObject("group", group.index, "rootType", group.root.GetType().FullName, "children", children));
        }
        List<Dictionary<string, object>> sightings = chancebulonSightings;
        List<float> times = new List<float>(); int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "chancebulon-frames.tsv")))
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
        if (chancebulonMotion) using (StreamWriter writer = new StreamWriter(Path.Combine(output, "chancebulon-motion.tsv")))
        {
            writer.WriteLine("stopwatchTick\tframe\tworldId\tlogicalTick\tgroup\tordinal\tx\ty\tscriptX\tscriptY\terror");
            foreach (ChancebulonRow row in chancebulonRows)
                writer.WriteLine(row.tick + "\t" + row.frame + "\t" + row.id + "\t" + row.logicalTick + "\t" + row.group + "\t" + row.ordinal
                    + "\t" + row.x.ToString("R", CultureInfo.InvariantCulture) + "\t" + row.y.ToString("R", CultureInfo.InvariantCulture)
                    + "\t" + row.scriptX.ToString("R", CultureInfo.InvariantCulture) + "\t" + row.scriptY.ToString("R", CultureInfo.InvariantCulture)
                    + "\t" + row.error.ToString("R", CultureInfo.InvariantCulture));
        }
        Dictionary<string, object> evidence = ChancebulonObject("schema", 1, "issue", ChancebulonRingMode ? 34 : 35,
            "instanceId", ChancebulonRingMode ? ChancebulonRingInstanceId : ChancebulonMouthInstanceId,
            "projectileId", ChancebulonRingMode ? "PRJ-ENEMY-CHANCEBULON-RING" : "PRJ-ENEMY-CHANCEBULON-MOUTH",
            "role", role, "validated", chancebulonValidated, "passed", chancebulonPassed,
            "status", chancebulonPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "selector", typeof(ChancebulonBouncingRing1).FullName, "selectorPath", "fixture-stock-type;original-native-actor-bank",
            "actorGuid", ChancebulonGuid, "measurement", chancebulonMotion ? "Motion" : "Performance",
            "groups", chancebulonGroups, "requestedCount", chancebulonGroups * 21, "emitted", chancebulonShots.Count,
            "roots", groups, "worldIds", new List<uint>(chancebulonSeen), "sightings", sightings, "peakCount", chancebulonPeak,
            "sourcePeak", chancebulonSourcePeak, "peakSourceAwaitingWorldId", chancebulonPendingPeak,
            "unbound", chancebulonUnbound, "duplicates", chancebulonDuplicates, "checks", chancebulonChecks,
            "rows", chancebulonRows.Count, "rowDrops", chancebulonRowsDropped, "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", chancebulonObservedSeconds, "frames", times.Count, "p50Ms", ProjectileCasePercentile(times, .5f),
            "p95Ms", ProjectileCasePercentile(times, .95f), "p99Ms", ProjectileCasePercentile(times, .99f),
            "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1], "framesOver50", over50, "framesOver100", over100,
            "gc0", firstGc < 0 ? 0 : lastGc - firstGc, "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity, "arenaLayoutHash", instanceArenaLayoutHash,
            "arenaRoomIndex", instanceArenaRoomIndex, "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "fixtureHealth", 1000f, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "boundary", "Original full 20 ring plus one independently identified mouth. Motion compares actual native script positions until real collision/termination; shorter children do not prove later squish phases. Client IDs/first-seen timestamps and motion are retained for same-machine peer comparison. Performance never records per-projectile motion. This is #35 evidence only, not acceptance of #34.");
        if (ChancebulonRingMode)
        {
            evidence.Add("stopwatchFrequency", Stopwatch.Frequency);
            evidence.Add("clockDomain", "same-machine-stopwatch");
            evidence.Add("motionSampling", chancebulonMotion ? "LateUpdate-rigidbody;native-script-tick-reference-checks-separate" : "disabled");
            evidence.Add("sameTimeGeometryCompared", false);
            evidence.Add("issueClosureEligible", false);
            evidence["boundary"] = "Issue #34 only. Original 18 circle points plus two side points, with the sibling mouth retained. Motion checks original expansion, vertical oscillation and all inner waits only until each native termination; shorter lifetimes leave later phases unobserved. A/B per-ID rigidbody rows share the machine Stopwatch clock, but ID correspondence is not a same-time geometry comparison. Performance retains all original groups without per-projectile motion capture; frame timings are observations, not a performance pass. Source and client collision flags have different authority roles and are recorded, not forced to match.";
        }
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("Chancebulon evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }
}
